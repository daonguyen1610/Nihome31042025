using System.Text.Json;
using NihomeBackend.Data;

namespace nihomebackend.tests.Data;

/// <summary>The change history of a project shows a plain sentence for every kind of row the server writes (issue #681).</summary>
public class ProjectHistoryTextTests
{
    private static readonly string[] Languages = ["vi", "en", "zh", "ja"];

    // The EntityType and Action values written to operational_project_team_history; a new one needs its texts here and in design-projects.json.
    private static readonly string[] Entities = ["Project", "ProjectCode", "Member", "Assignment", "LegacyTeamSync", "MemberPermissions"];
    private static readonly string[] Actions = ["Created", "Updated", "Reassigned", "Ended", "Synchronized", "Renamed", "Reopened"];

    [Fact]
    public void EveryEntityAndActionOfTheHistoryHasATextInEveryLanguage()
    {
        using var stream = typeof(AppDbContext).Assembly.GetManifestResourceStream("nihomebackend.Data.Seeds.i18n.design-projects.json")!;
        using var json = JsonDocument.Parse(stream);
        var texts = json.RootElement.EnumerateArray().ToDictionary(item => item.GetProperty("key").GetString()!);
        var missing = Entities.Select(entity => $"designProjects.team.history.entity.{entity}")
            .Concat(Actions.Select(action => $"designProjects.team.history.action.{action}"))
            .SelectMany(key => Languages.Select(language => (key, language)))
            .Where(item => !texts.TryGetValue(item.key, out var entry) ||
                !entry.TryGetProperty(item.language, out var value) || string.IsNullOrWhiteSpace(value.GetString()))
            .Select(item => $"{item.key} [{item.language}]")
            .ToList();

        Assert.Empty(missing);
    }
}
