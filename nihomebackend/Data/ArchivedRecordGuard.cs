using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Data;

/// <summary>
/// Refuses writes to an archived record, to its children and new links to it (002-crm-sales FR-047).
/// Checked while saving because controllers, other services and background jobs all write these tables.
/// </summary>
internal static class ArchivedRecordGuard
{
    // Links the model keeps as plain columns, with no foreign key to find them by.
    private static readonly (Type Owner, string Property, Type Target)[] PlainLinks =
    [
        (typeof(Lead), nameof(Lead.ConvertedOpportunityId), typeof(Opportunity)),
        (typeof(Opportunity), nameof(Opportunity.WonQuoteId), typeof(Quote)),
        (typeof(Tender), nameof(Tender.WonOpportunityId), typeof(Opportunity)),
    ];

    /// <summary>
    /// The records this save depends on, by type. A change to an archived record itself is refused at once;
    /// its <c>ArchivedAt</c> concurrency token covers an archive made after it was loaded.
    /// </summary>
    public static Dictionary<Type, HashSet<int>> Collect(DbContext db)
    {
        var targets = new Dictionary<Type, HashSet<int>>();
        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (entry.Entity is IReadOnlyWhenArchived && entry.State != EntityState.Added)
                RecordArchiving.EnsureActive((DateTime?)entry.Property(nameof(IArchivableRecord.ArchivedAt)).OriginalValue);

            foreach (var key in entry.Metadata.GetForeignKeys())
            {
                var target = key.PrincipalEntityType.ClrType;
                if (!typeof(IReadOnlyWhenArchived).IsAssignableFrom(target)) continue;
                // A cascading key makes the row part of that record, so every change counts.
                Add(targets, target, entry, entry.Property(key.Properties[0].Name),
                    isChild: key.DeleteBehavior == DeleteBehavior.Cascade);
            }

            foreach (var link in PlainLinks)
                if (link.Owner == entry.Metadata.ClrType)
                    Add(targets, link.Target, entry, entry.Property(link.Property), isChild: false);
        }

        return targets;
    }

    private static void Add(
        Dictionary<Type, HashSet<int>> targets, Type target, EntityEntry entry, PropertyEntry property, bool isChild)
    {
        var isNewLink = entry.State == EntityState.Added || property.IsModified;
        if (!isChild && (entry.State == EntityState.Deleted || !isNewLink)) return;

        if (!targets.TryGetValue(target, out var ids)) targets[target] = ids = [];
        if (property.CurrentValue is int current) ids.Add(current);
        if (isChild && entry.State != EntityState.Added && property.OriginalValue is int original) ids.Add(original);
    }

    public static async Task VerifyAsync(AppDbContext db, Dictionary<Type, HashSet<int>> targets, CancellationToken ct)
    {
        foreach (var (type, ids) in targets)
        {
            if (ids.Count == 0) continue;
            if (type == typeof(Lead)) await EnsureActiveAsync<Lead>(db, ids, ct);
            else if (type == typeof(Opportunity)) await EnsureActiveAsync<Opportunity>(db, ids, ct);
            else await EnsureActiveAsync<Quote>(db, ids, ct);
        }
    }

    private static async Task EnsureActiveAsync<T>(AppDbContext db, HashSet<int> ids, CancellationToken ct)
        where T : class, IReadOnlyWhenArchived
    {
        IQueryable<T> rows = db.Set<T>();
        if (db.Database.IsSqlServer())
        {
            // Held to the end of the transaction, the caller's included, so no archive slips in before the commit.
            var table = db.Model.FindEntityType(typeof(T))!.GetTableName();
            var sql = string.Concat("SELECT * FROM [", table, "] WITH (UPDLOCK, HOLDLOCK)");
            rows = db.Set<T>().FromSqlRaw(sql);
        }

        RecordArchiving.EnsureActive(await rows.Where(x => ids.Contains(x.Id) && x.ArchivedAt != null)
            .Select(x => x.ArchivedAt).FirstOrDefaultAsync(ct));
    }
}
