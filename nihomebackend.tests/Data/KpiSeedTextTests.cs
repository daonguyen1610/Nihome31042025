using System.Text.Json;
using System.Text.RegularExpressions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>KPI page text and the columns that copy names from source records.</summary>
public class KpiSeedTextTests
{
    private static readonly string[] Languages = ["vi", "en", "zh", "ja"];

    /// <summary>The web app's t() fills {name}; a {{name}} left in the text shows braces on screen.</summary>
    [Fact]
    public void KpiTexts_UseSingleBracePlaceholders_AndTheSameOnesInEveryLanguage()
    {
        using var stream = typeof(AppDbContext).Assembly.GetManifestResourceStream("nihomebackend.Data.Seeds.i18n.kpi.json")!;
        using var json = JsonDocument.Parse(stream);
        var problems = new List<string>();
        foreach (var entry in json.RootElement.EnumerateArray())
        {
            var key = entry.GetProperty("key").GetString()!;
            var placeholders = Languages.ToDictionary(lang => lang, lang =>
            {
                var text = entry.TryGetProperty(lang, out var value) ? value.GetString() ?? "" : "";
                if (text.Contains("{{")) problems.Add($"{key} [{lang}] uses {{{{ }}}}");
                return string.Join(",", Regex.Matches(text, @"\{(\w+)\}").Select(match => match.Groups[1].Value).Order());
            });
            if (placeholders.Values.Distinct().Count() > 1) problems.Add($"{key} has different placeholders per language");
        }

        Assert.Empty(problems);
    }

    /// <summary>Record names and codes come from many tables; the exclusion keeps them whole.</summary>
    [Fact]
    public void ExclusionRecordNameAndCode_AreNotShorterThanTheSourceFields()
    {
        using var db = DbContextFactory.Create();
        var exclusion = db.Model.FindEntityType(typeof(KpiExclusion))!;

        Assert.Null(exclusion.FindProperty(nameof(KpiExclusion.RecordName))!.GetMaxLength());
        Assert.Null(exclusion.FindProperty(nameof(KpiExclusion.RecordCode))!.GetMaxLength());
    }
}
