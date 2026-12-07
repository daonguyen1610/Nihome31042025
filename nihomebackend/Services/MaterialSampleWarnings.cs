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
            .Where(x => x.MaterialSample.Status != MaterialSampleStatus.Cancelled &&
                projectIds.Contains(x.MaterialSample.OperationalProjectId) && codes.Contains(x.ProjectBoqLine.ItemCode))
            .Select(x => new
            {
                ProjectId = x.MaterialSample.OperationalProjectId,
                x.ProjectBoqLine.ItemCode,
                SampleId = x.MaterialSampleId,
                x.MaterialSample.Number,
                x.MaterialSample.Name,
                x.MaterialSample.Status,
            }).ToListAsync(ct);
        var wantedSet = wanted.ToHashSet();
        var result = new Dictionary<(int, string), List<MaterialSampleWarning>>();
        foreach (var group in rows.Where(x => wantedSet.Contains((x.ProjectId, x.ItemCode))).GroupBy(x => (x.ProjectId, x.ItemCode)))
        {
            if (group.Any(x => x.Status is MaterialSampleStatus.Passed or MaterialSampleStatus.PassedWithComments)) continue;
            result[group.Key] = group.GroupBy(x => x.SampleId).Select(x => x.First()).OrderBy(x => x.Number)
                .Select(x => new MaterialSampleWarning(x.SampleId, MaterialSampleService.Code(x.Number), x.Name, x.Status.ToString())).ToList();
        }
        return result;
    }
}
