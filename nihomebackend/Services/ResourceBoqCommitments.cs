using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal static class ResourceBoqCommitments
{
    // Once a BCH material proposal becomes an MR, only the MR reserves the quantity.
    public static async Task<Dictionary<int, decimal>> ReadAsync(
        AppDbContext db, List<int> lineIds, CancellationToken ct, int? excludeResourceRequestId = null, int? excludeMaterialRequestId = null)
    {
        // M-10: requests raised on an earlier BOQ revision still count for the same item.
        var lineage = await BoqLineage.SameItemLinesAsync(db, lineIds, ct);
        var sameItemIds = lineage.Keys.ToList();
        var procurement = await db.MaterialRequestLines.AsNoTracking()
            .Where(x => sameItemIds.Contains(x.ProjectBoqLineId) && x.MaterialRequestId != excludeMaterialRequestId &&
                (x.MaterialRequest.Status == MaterialRequestStatus.Submitted ||
                 x.MaterialRequest.Status == MaterialRequestStatus.PendingSiteCheck ||
                 x.MaterialRequest.Status == MaterialRequestStatus.Approved ||
                 x.MaterialRequest.Status == MaterialRequestStatus.PartiallyFulfilled ||
                 x.MaterialRequest.Status == MaterialRequestStatus.Fulfilled))
            .GroupBy(x => x.ProjectBoqLineId)
            .Select(group => new { ProjectBoqLineId = group.Key, Quantity = group.Sum(x => x.RequestedQuantity) })
            .ToListAsync(ct);
        var site = await db.ConstructionResourceRequests.AsNoTracking()
            .Where(x => x.ArchivedAt == null && x.ProjectBoqLineId.HasValue && sameItemIds.Contains(x.ProjectBoqLineId.Value) &&
                x.Id != excludeResourceRequestId &&
                (x.Status == ConstructionReviewStatus.PendingCmReview ||
                 x.Status == ConstructionReviewStatus.PendingResourceSiteCheck ||
                 x.Status == ConstructionReviewStatus.PendingResourceApproval ||
                 x.Type != ConstructionResourceType.Material &&
                     (x.Status == ConstructionReviewStatus.ResourceApproved || x.Status == ConstructionReviewStatus.CmApproved)))
            .GroupBy(x => x.ProjectBoqLineId!.Value)
            .Select(group => new { ProjectBoqLineId = group.Key, Quantity = group.Sum(x => x.Quantity) })
            .ToListAsync(ct);
        return BoqLineage.Fold(procurement.Concat(site).Select(x => (x.ProjectBoqLineId, x.Quantity)), lineage);
    }
}
