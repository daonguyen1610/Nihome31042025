using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// #740: a material request over the remaining BOQ quantity is split. The part inside the BOQ goes on;
/// the excess waits for an approved variation order.
/// </summary>
public static class BoqExcess
{
    /// <summary>A request whose excess may be submitted now that a variation order added quantity.</summary>
    public sealed record Released(string Code, int CreatorUserId, string EntityType, int EntityId, string Url,
        string ViewPermission);

    public const string ConfirmRequiredCode = "BOQ_EXCESS_CONFIRM_REQUIRED";
    public const string ConfirmRequiredMessage =
        "Có khối lượng vượt hạn mức BOQ còn lại. Phần vượt chờ phát sinh (VO) được duyệt. Xác nhận để gửi phần trong BOQ.";
    private const string MarkerPrefix = "BoqExcess";
    public const string SplitState = "BoqExcessSplit";
    public const string WaitingState = "BoqExcessWaiting";

    public static (decimal Sent, decimal Waiting) Split(decimal requested, decimal remaining)
    {
        var sent = Math.Clamp(remaining, 0m, requested);
        return (sent, requested - sent);
    }

    /// <summary>The lines of a request that do not fit the remaining BOQ quantity; the request itself is excluded.</summary>
    public static async Task<List<BoqExcessRow>> RowsAsync(AppDbContext db,
        IReadOnlyCollection<(ProjectBoqLine Line, decimal Quantity)> lines, CancellationToken ct,
        int? excludeResourceRequestId = null, int? excludeMaterialRequestId = null)
    {
        var committed = await ResourceBoqCommitments.ReadAsync(db, lines.Select(x => x.Line.Id).ToList(), ct,
            excludeResourceRequestId, excludeMaterialRequestId);
        return lines
            .Select(x =>
            {
                var (sent, waiting) = Split(x.Quantity, x.Line.ApprovedQuantity - committed.GetValueOrDefault(x.Line.Id));
                return new BoqExcessRow(x.Line.Id, x.Line.ItemCode, x.Line.Unit, x.Quantity, sent, waiting);
            })
            .Where(x => x.Waiting > 0)
            .ToList();
    }

    /// <summary>True when the submitter has not confirmed exactly the split the server computes now.</summary>
    public static bool NeedsConfirmation(IReadOnlyCollection<BoqExcessRow> rows,
        IReadOnlyCollection<ConfirmedBoqSplitLine>? confirmed) =>
        confirmed is null
            ? rows.Count > 0
            : confirmed.Count != rows.Count || confirmed.Any(x => x is null) || !rows.Select(x => (x.BoqLineId, x.Sent)).ToHashSet()
                .SetEquals(confirmed.Select(x => (x.BoqLineId, x.Sent.GetValueOrDefault(-1))));

    /// <summary>
    /// Null when the request does not wait for a variation order. Otherwise the code of the request it was
    /// split from, empty when the whole request waits.
    /// </summary>
    public static string? WaitingSource(string? historyJson)
    {
        var history = ResourceApprovalChain.History(historyJson).ToList();
        var waiting = history.FindLastIndex(x => x.State == WaitingState);
        if (waiting < 0 || history.Skip(waiting + 1).Any(x =>
                x.State is nameof(MaterialRequestStatus.PendingSiteCheck)
                    or nameof(ConstructionReviewStatus.PendingResourceSiteCheck)))
            return null;
        return history[waiting].Reason ?? string.Empty;
    }

    /// <summary>Split or held by the server. A typed reason that mentions the marker is neither.</summary>
    private static bool WasSplit(string? historyJson) =>
        ResourceApprovalChain.History(historyJson).Any(x => x.State is SplitState or WaitingState);

    /// <summary>
    /// Call inside the variation order approval, after the new BOQ revision is saved. Moves the lines of
    /// split requests that are still open to the same item of that revision, so nobody has to pick them again.
    /// A line whose item is gone or changed unit stays; its owner has to reselect. The caller saves.
    /// </summary>
    public static async Task<List<Released>> RelinkAsync(AppDbContext db, int projectId, int revisionId, CancellationToken ct)
    {
        var current = (await db.ProjectBoqLines.AsNoTracking().Where(x => x.ProjectBoqRevisionId == revisionId).ToListAsync(ct))
            .GroupBy(x => x.ItemCode).Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.Single());
        ProjectBoqLine? SameItem(ProjectBoqLine old) =>
            current.TryGetValue(old.ItemCode, out var next) && next.Id != old.Id &&
            string.Equals(next.Unit.Trim(), old.Unit.Trim(), StringComparison.OrdinalIgnoreCase) ? next : null;
        var released = new List<Released>();

        var materials = await db.MaterialRequests.Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .Where(x => x.OperationalProjectId == projectId && x.ApprovalHistoryJson != null &&
                x.ApprovalHistoryJson.Contains(MarkerPrefix) &&
                (x.Status == MaterialRequestStatus.Draft || x.Status == MaterialRequestStatus.ReturnedForRevision ||
                 x.Status == MaterialRequestStatus.PendingSiteCheck || x.Status == MaterialRequestStatus.Submitted))
            .ToListAsync(ct);
        foreach (var request in materials.Where(x => WasSplit(x.ApprovalHistoryJson)))
        {
            var grew = false;
            foreach (var line in request.Lines)
            {
                if (SameItem(line.ProjectBoqLine) is not { } next) continue;
                grew |= next.ApprovedQuantity > line.ProjectBoqLine.ApprovedQuantity;
                line.ProjectBoqLineId = next.Id;
                // Moves the request's version too, so an edit opened before the VO cannot put the old lines back.
                request.UpdatedAt = DateTime.UtcNow;
            }
            if (grew && request.Status is MaterialRequestStatus.Draft or MaterialRequestStatus.ReturnedForRevision &&
                WaitingSource(request.ApprovalHistoryJson) is not null)
                released.Add(new Released(request.Code, request.SiteRequesterUserId, EntityTypes.MaterialRequest, request.Id,
                    $"/admin/procurement-control/projects/{projectId}/material-requests/{request.Id}",
                    BoqLimitNotices.MaterialViewPermission));
        }

        var resources = await db.ConstructionResourceRequests.Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .Where(x => x.ArchivedAt == null && x.OperationalProjectId == projectId && x.Type == ConstructionResourceType.Material &&
                x.HandoffStatus == ConstructionHandoffStatus.NotReady && x.ApprovalHistoryJson != null &&
                x.ApprovalHistoryJson.Contains(MarkerPrefix) &&
                (x.Status == ConstructionReviewStatus.Draft || x.Status == ConstructionReviewStatus.ResourceReturned ||
                 x.Status == ConstructionReviewStatus.CmRejected || x.Status == ConstructionReviewStatus.PendingResourceSiteCheck ||
                 x.Status == ConstructionReviewStatus.PendingResourceApproval))
            .ToListAsync(ct);
        foreach (var row in resources.Where(x => WasSplit(x.ApprovalHistoryJson)))
        {
            var grew = false;
            foreach (var child in row.Lines)
            {
                if (child.ProjectBoqLine is not { } line || SameItem(line) is not { } next)
                    continue;
                child.ProjectBoqLineId = next.Id;
                row.UpdatedAt = DateTime.UtcNow;
                grew |= next.ApprovedQuantity > line.ApprovedQuantity;
            }
            if (grew && row.Status is ConstructionReviewStatus.Draft or ConstructionReviewStatus.ResourceReturned
                    or ConstructionReviewStatus.CmRejected &&
                WaitingSource(row.ApprovalHistoryJson) is not null)
                released.Add(new Released(row.Code, row.CreatedByUserId, EntityTypes.ConstructionResourceRequest, row.Id,
                    $"/admin/construction/bch/resource-requests?projectId={projectId}&resourceId={row.Id}",
                    BoqLimitNotices.ResourceViewPermission));
        }
        return released;
    }
}
