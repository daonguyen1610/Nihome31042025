using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// The warning a material request or a resource request shows for a BOQ item whose sample the owner or
/// consultant has not approved (PH-06). It never blocks. An item with no slip gets no warning, because
/// nothing says it needs a sample; a cancelled slip is not a slip; a draft slip is.
/// </summary>
public static class MaterialSampleWarnings
{
    /// <summary>
    /// Two queries for a whole batch of lines, keyed by project and BOQ item code like <see cref="BoqLineage"/>
    /// so a slip still counts after a new BOQ revision. An item is in the result only while no slip has
    /// approved every line linked to it.
    /// </summary>
    public static async Task<Dictionary<(int ProjectId, string ItemCode), List<MaterialSampleWarning>>> ForItemsAsync(
        AppDbContext db, IEnumerable<(int ProjectId, string ItemCode)> items, CancellationToken ct)
    {
        var wanted = items.Distinct().ToList();
        if (wanted.Count == 0) return [];
        var projectIds = wanted.Select(x => x.ProjectId).Distinct().ToList();
        var codes = wanted.Select(x => x.ItemCode).Distinct().ToList();
        var rows = await db.MaterialSampleBoqLines.AsNoTracking()
            .Where(x => x.MaterialSampleLine.MaterialSample.Status != MaterialSampleStatus.Cancelled &&
                projectIds.Contains(x.MaterialSampleLine.MaterialSample.OperationalProjectId) && codes.Contains(x.ProjectBoqLine.ItemCode))
            .Select(x => new
            {
                ProjectId = x.MaterialSampleLine.MaterialSample.OperationalProjectId,
                x.ProjectBoqLine.ItemCode,
                SampleId = x.MaterialSampleLine.MaterialSampleId,
                x.MaterialSampleLine.MaterialSample.Number,
                x.MaterialSampleLine.MaterialSample.Status,
                Line = x.MaterialSampleLine,
            }).ToListAsync(ct);
        var sampleIds = rows.Select(x => x.SampleId).Distinct().ToList();
        var rounds = (await db.MaterialSampleRounds.AsNoTracking().Include(x => x.Lines)
            .Where(x => sampleIds.Contains(x.MaterialSampleId)).ToListAsync(ct)).ToLookup(x => x.MaterialSampleId);
        var latest = sampleIds.ToDictionary(id => id, id => MaterialSampleApproval.LatestAnswers(rounds[id]));
        var wantedSet = wanted.ToHashSet();
        var result = new Dictionary<(int, string), List<MaterialSampleWarning>>();
        foreach (var group in rows.Where(x => wantedSet.Contains((x.ProjectId, x.ItemCode))).GroupBy(x => (x.ProjectId, x.ItemCode)))
        {
            // A slip clears the item once every line it links to the item is approved, even while other lines failed.
            var cleared = group.GroupBy(x => x.SampleId).Any(slip =>
                slip.First().Status is MaterialSampleStatus.Passed or MaterialSampleStatus.PassedWithComments ||
                slip.All(x => MaterialSampleApproval.IsPassed(x.Line, latest[x.SampleId])));
            if (cleared) continue;
            result[group.Key] = group.Where(x => !MaterialSampleApproval.IsPassed(x.Line, latest[x.SampleId]))
                .DistinctBy(x => x.Line.Id).OrderBy(x => x.Number).ThenBy(x => x.Line.LineNumber)
                .Select(x => new MaterialSampleWarning(x.SampleId, MaterialSampleService.Code(x.Number), x.Status.ToString(),
                    x.Line.Id, x.Line.LineNumber, x.Line.MaterialCode, x.Line.Name,
                    LatestResult(rounds[x.SampleId], x.Line)?.ToString())).ToList();
        }
        return result;
    }

    /// <summary>The last answer given for this material: a line edited to another one has none yet.</summary>
    private static MaterialSampleResult? LatestResult(IEnumerable<MaterialSampleRound> rounds, MaterialSampleLine line) =>
        rounds.OrderByDescending(x => x.Round).SelectMany(x => x.Lines)
            .Where(x => x.LineNumber == line.LineNumber && x.Result != null && MaterialSampleApproval.IsSameMaterial(line, x))
            .Select(x => x.Result).FirstOrDefault();
}
