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
    /// One query for a whole batch of lines, keyed by project and BOQ item code like <see cref="BoqLineage"/>
    /// so a slip still counts after a new BOQ revision. An item is in the result only while no slip of it passed.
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
                LineId = x.MaterialSampleLineId,
                x.MaterialSampleLine.LineNumber,
                x.MaterialSampleLine.MaterialCode,
                x.MaterialSampleLine.Name,
                // An answer belongs to the material that was sent: a line edited to another one has none yet.
                LatestResult = db.MaterialSampleRoundLines
                    .Where(l => l.Round.MaterialSampleId == x.MaterialSampleLine.MaterialSampleId &&
                        l.LineNumber == x.MaterialSampleLine.LineNumber && l.Result != null &&
                        l.MaterialCode == x.MaterialSampleLine.MaterialCode &&
                        l.Name == x.MaterialSampleLine.Name && l.Specification == x.MaterialSampleLine.Specification &&
                        l.Brand == x.MaterialSampleLine.Brand && l.Origin == x.MaterialSampleLine.Origin)
                    .OrderByDescending(l => l.Round.Round).Select(l => l.Result).FirstOrDefault(),
                x.MaterialSampleLine.MaterialSample.Status,
            }).ToListAsync(ct);
        var wantedSet = wanted.ToHashSet();
        var result = new Dictionary<(int, string), List<MaterialSampleWarning>>();
        foreach (var group in rows.Where(x => wantedSet.Contains((x.ProjectId, x.ItemCode))).GroupBy(x => (x.ProjectId, x.ItemCode)))
        {
            if (group.Any(x => x.Status is MaterialSampleStatus.Passed or MaterialSampleStatus.PassedWithComments)) continue;
            result[group.Key] = group.DistinctBy(x => x.LineId).OrderBy(x => x.Number).ThenBy(x => x.LineNumber)
                .Select(x => new MaterialSampleWarning(x.SampleId, MaterialSampleService.Code(x.Number), x.Status.ToString(),
                    x.LineId, x.LineNumber, x.MaterialCode, x.Name, x.LatestResult?.ToString())).ToList();
        }
        return result;
    }
}
