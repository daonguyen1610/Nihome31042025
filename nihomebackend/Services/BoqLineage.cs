using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// A BOQ item keeps its commitments across revisions (M-10): an approved VO creates a new
/// revision with new line ids, and material requests already raised against the previous
/// revision must still count against the same item. Lines are the same item when they share
/// the project and item code (unique within a revision).
/// </summary>
public static class BoqLineage
{
    /// <summary>The approved BOQ revision of the project that is in force now, or null when none is approved.</summary>
    public static async Task<int?> CurrentApprovedRevisionIdAsync(AppDbContext db, int projectId, CancellationToken ct) =>
        await db.ProjectBoqRevisions.AsNoTracking().Where(item => item.OperationalProjectId == projectId &&
                item.Status == ProjectBoqRevisionStatus.Approved)
            .OrderByDescending(item => item.ApprovedAt).ThenByDescending(item => item.RevisionNumber)
            .Select(item => (int?)item.Id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// The owner contracts of the project that have a contract BOQ of their own: an approved upload with lines, not
    /// a VO result and not a kept file.
    /// </summary>
    public static IQueryable<int> ContractBoqOwners(AppDbContext db, int projectId) =>
        db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved &&
                x.UpstreamContractId != null && x.TemplateCode != ProjectBoqRevision.KeptFileTemplateCode &&
                x.Lines.Any() && !db.VariationOrders.Any(order => order.ResultBoqRevisionId == x.Id))
            .Select(x => x.UpstreamContractId!.Value).Distinct();

    /// <summary>
    /// Maps every line of the same project and item code, in any revision, to the requested
    /// line it belongs to. Each requested line maps to itself.
    /// </summary>
    public static async Task<Dictionary<int, int>> SameItemLinesAsync(
        AppDbContext db, IReadOnlyCollection<int> lineIds, CancellationToken ct)
    {
        if (lineIds.Count == 0) return [];
        var requested = await db.ProjectBoqLines.AsNoTracking()
            .Where(line => lineIds.Contains(line.Id))
            .Select(line => new { line.Id, line.ItemCode, ProjectId = line.ProjectBoqRevision.OperationalProjectId })
            .ToListAsync(ct);
        var projectIds = requested.Select(line => line.ProjectId).Distinct().ToList();
        var codes = requested.Select(line => line.ItemCode).Distinct().ToList();
        var siblings = await db.ProjectBoqLines.AsNoTracking()
            .Where(line => projectIds.Contains(line.ProjectBoqRevision.OperationalProjectId) && codes.Contains(line.ItemCode))
            .Select(line => new { line.Id, line.ItemCode, ProjectId = line.ProjectBoqRevision.OperationalProjectId })
            .ToListAsync(ct);
        var owners = requested.GroupBy(line => (line.ProjectId, line.ItemCode))
            .ToDictionary(group => group.Key, group => group.Select(line => line.Id).ToList());
        var map = new Dictionary<int, int>();
        foreach (var line in siblings)
        {
            if (!owners.TryGetValue((line.ProjectId, line.ItemCode), out var ids)) continue;
            // A requested line always counts as itself; other revisions count for the first requested line.
            map[line.Id] = ids.Contains(line.Id) ? line.Id : ids[0];
        }
        return map;
    }

    /// <summary>Sums quantities recorded per line into the requested line of the same item.</summary>
    public static Dictionary<int, decimal> Fold(IEnumerable<(int LineId, decimal Quantity)> rows, Dictionary<int, int> map)
    {
        var result = new Dictionary<int, decimal>();
        foreach (var (lineId, quantity) in rows)
        {
            if (!map.TryGetValue(lineId, out var owner)) continue;
            result[owner] = result.GetValueOrDefault(owner) + quantity;
        }
        return result;
    }
}
