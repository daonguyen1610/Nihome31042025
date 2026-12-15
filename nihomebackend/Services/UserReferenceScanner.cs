using System.Reflection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Finds every row that points at a user, read from the foreign keys of the model so a new table
/// is covered without touching this file. A user is referenced from over a hundred tables
/// (who created, owns or approved a record), so the preview groups them by business area.
/// </summary>
internal static class UserReferenceScanner
{
    // Names that read as a code, a number or a title; these hold statuses, units and the like.
    private static readonly string[] NotLabels =
        ["Status", "Unit", "Type", "Category", "Reference", "Role", "Currency", "Language", "Email", "Phone"];

    private static readonly MethodInfo QueryMethod = typeof(UserReferenceScanner)
        .GetMethod(nameof(QueryAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    internal sealed record Reference(string Entity, string Property, DeleteBehavior Behavior, int Count, List<string> Examples);

    public static async Task<List<Reference>> ScanAsync(AppDbContext db, int userId, CancellationToken ct)
    {
        var found = new List<Reference>();
        var keys = db.Model.GetEntityTypes()
            .Where(entity => !entity.IsOwned() && !entity.HasSharedClrType)
            .SelectMany(entity => entity.GetForeignKeys())
            .Where(key => key.PrincipalEntityType.ClrType == typeof(ApplicationUser) && key.Properties.Count == 1);
        foreach (var key in keys)
        {
            var entity = key.DeclaringEntityType;
            var property = key.Properties[0].Name;
            var label = LabelOf(entity);
            var (count, examples) = await (Task<(int, List<string>)>)QueryMethod.MakeGenericMethod(entity.ClrType)
                .Invoke(null, [db, property, label, userId, ct])!;
            if (count > 0) found.Add(new Reference(entity.ClrType.Name, property, key.DeleteBehavior, count, examples));
        }
        return found;
    }

    private static string? LabelOf(Microsoft.EntityFrameworkCore.Metadata.IEntityType entity)
    {
        var names = entity.GetProperties().Where(property => property.ClrType == typeof(string))
            .Select(property => property.Name).Where(name => !NotLabels.Any(name.Contains)).ToList();
        var own = entity.ClrType.Name;
        return new[] { "Code", $"{own}Code", $"{own}Number", "Number" }.FirstOrDefault(names.Contains)
            ?? names.FirstOrDefault(name => name.EndsWith("Code", StringComparison.Ordinal))
            ?? names.FirstOrDefault(name => name.EndsWith("Number", StringComparison.Ordinal))
            ?? names.FirstOrDefault(name => name is "Title" or "FullName" || name.EndsWith("Name", StringComparison.Ordinal));
    }

    private static async Task<(int, List<string>)> QueryAsync<T>(
        AppDbContext db, string property, string? label, int userId, CancellationToken ct) where T : class
    {
        var rows = db.Set<T>().AsNoTracking().Where(row => EF.Property<int?>(row, property) == userId);
        var count = await rows.CountAsync(ct);
        if (count == 0 || label is null) return (count, []);
        var examples = await rows.Select(row => EF.Property<string?>(row, label))
            .Where(value => value != null && value != "").Distinct().Take(3).ToListAsync(ct);
        return (count, examples.OfType<string>().ToList());
    }
}
