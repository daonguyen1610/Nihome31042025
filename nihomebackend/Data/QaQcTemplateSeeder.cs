using System.Text.Encodings.Web;
using System.Text.Json;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

/// <summary>
/// Seeds the released BB-07 QA/QC templates of <c>Data/Seeds/qaqc/iso-templates.json</c> (the 19 NICON
/// internal-acceptance forms I010-01 to I010-19) in every environment. A template is added only when
/// no row has its code in any version, so a restart never duplicates it and never touches a template
/// or a version that Phòng CM created or edited.
/// </summary>
public static class QaQcTemplateSeeder
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    internal sealed record Catalog(List<TemplateSeed> Templates);

    internal sealed record TemplateSeed(
        string Code, string SourceForm, string NameVi, string Name, string NameZh, string NameJa, List<ItemSeed> Items);

    internal sealed record ItemSeed(string Code, string Title);

    internal static Catalog Load()
    {
        var assembly = typeof(QaQcTemplateSeeder).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".qaqc.iso-templates.json", StringComparison.OrdinalIgnoreCase));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        return JsonSerializer.Deserialize<Catalog>(stream, ReadOptions)
            ?? throw new InvalidOperationException("QA/QC template seed is empty.");
    }

    public static void Seed(AppDbContext db)
    {
        var existing = db.QaQcTemplates.Select(item => item.Code).ToHashSet();
        var now = DateTime.UtcNow;
        foreach (var seed in Load().Templates.Where(item => !existing.Contains(item.Code)))
        {
            db.QaQcTemplates.Add(new QaQcTemplate
            {
                Code = seed.Code,
                Version = 1,
                NameVi = seed.NameVi,
                Name = seed.Name,
                NameZh = seed.NameZh,
                NameJa = seed.NameJa,
                SchemaJson = JsonSerializer.Serialize(
                    new { schemaVersion = 1, sourceForm = seed.SourceForm, items = seed.Items }, WriteOptions),
                IsPublished = true,
                PublishedAt = now,
                // System-created: the column has no foreign key and the API does not expose it.
                CreatedByUserId = 0,
                CreatedAt = now,
            });
        }

        db.SaveChanges();
    }
}
