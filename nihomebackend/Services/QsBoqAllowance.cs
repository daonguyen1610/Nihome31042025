using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>The unit of a BOQ item and how much of it an upstream QS batch may still bill the client.</summary>
public sealed record QsItemAllowance(string Unit, decimal Remaining);

/// <summary>
/// 005-construction FR-025 (#743): an upstream QS batch bills the client only what the contract BOQ plus
/// client-confirmed VOs allow. The excess stays on the line as "chờ VO" and carries no money.
/// </summary>
public static class QsBoqAllowance
{
    public static bool AppliesTo(ConstructionQsDirection direction, ConstructionQsAdjustmentKind kind, ContractType contractType) =>
        direction == ConstructionQsDirection.Upstream && kind != ConstructionQsAdjustmentKind.Reversal &&
        ContractTypes.WithConstructionScope.Contains(contractType);

    public static string Key(string itemCode) => itemCode.Trim().ToUpperInvariant();

    /// <summary>
    /// The contract BOQ this project is measured against, or null when none has lines. It is fixed at the first
    /// approved VO or the first upstream batch sent to Phòng CM, so a later upload does not raise the limit.
    /// </summary>
    public static async Task<int?> BaselineIdAsync(AppDbContext db, int projectId, int contractId, CancellationToken ct)
    {
        var separate = await ContractsWithOwnBoqAsync(db, projectId, contractId, ct);
        var firstVariation = await db.VariationOrders.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == VariationOrderStatus.Approved &&
                !separate.Contains(x.ContractId))
            .MinAsync(x => x.ApprovedAt, ct);
        var firstSent = await db.ConstructionQsBatches.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Direction == ConstructionQsDirection.Upstream &&
                !separate.Contains(x.ContractId))
            .MinAsync(x => x.SubmittedAt, ct);
        var frozenAt = new[] { firstVariation, firstSent }.Min();

        // VO result revisions already hold VO quantities, which are counted on their own.
        var candidates = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved &&
                (x.UpstreamContractId == null || x.UpstreamContractId == contractId) &&
                x.TemplateCode != ProjectBoqRevision.KeptFileTemplateCode && x.Lines.Any() &&
                !db.VariationOrders.Any(order => order.ResultBoqRevisionId == x.Id))
            .OrderBy(x => x.ApprovedAt).ThenBy(x => x.RevisionNumber)
            .Select(x => new { x.Id, x.ApprovedAt }).ToListAsync(ct);
        if (candidates.Count == 0) return null;
        if (frozenAt is null) return candidates[^1].Id;
        return (candidates.LastOrDefault(x => x.ApprovedAt <= frozenAt) ?? candidates[0]).Id;
    }

    /// <summary>Other contracts with their own BOQ: their VOs and batches count there, not here.</summary>
    private static Task<List<int>> ContractsWithOwnBoqAsync(AppDbContext db, int projectId, int contractId, CancellationToken ct) =>
        db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved &&
                x.UpstreamContractId != null && x.UpstreamContractId != contractId &&
                !db.VariationOrders.Any(order => order.ResultBoqRevisionId == x.Id))
            .Select(x => x.UpstreamContractId!.Value).Distinct().ToListAsync(ct);

    /// <summary>What is left per item code, or null when there is no contract BOQ to check against.</summary>
    public static async Task<Dictionary<string, QsItemAllowance>?> LoadAsync(AppDbContext db, int projectId, int contractId,
        IReadOnlyCollection<int> excludedBatchIds, CancellationToken ct)
    {
        if (await BaselineIdAsync(db, projectId, contractId, ct) is not int baselineId) return null;
        var baseline = await db.ProjectBoqLines.AsNoTracking().Where(x => x.ProjectBoqRevisionId == baselineId)
            .Select(x => new { x.ItemCode, x.Unit, x.ApprovedQuantity }).ToListAsync(ct);
        var allowance = baseline.GroupBy(x => Key(x.ItemCode)).ToDictionary(x => x.Key,
            x => new QsItemAllowance(x.First().Unit, x.Sum(line => line.ApprovedQuantity)));

        var separate = await ContractsWithOwnBoqAsync(db, projectId, contractId, ct);
        var changes = await db.VariationOrders.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == VariationOrderStatus.Approved &&
                !separate.Contains(x.ContractId))
            .SelectMany(x => x.Lines.Select(line => new
            {
                line.ItemCode,
                line.Unit,
                line.QuantityDelta,
                Confirmed = x.ChangesContractPrice && x.ClientConfirmedOn != null,
            })).ToListAsync(ct);
        foreach (var change in changes.Where(x => x.QuantityDelta < 0 || x.Confirmed))
        {
            var key = Key(change.ItemCode);
            var current = allowance.GetValueOrDefault(key) ?? new QsItemAllowance(change.Unit, 0);
            allowance[key] = current with { Remaining = current.Remaining + change.QuantityDelta };
        }

        // A pending replacement is not counted: its predecessor still holds the quantity.
        var billed = await db.ConstructionQsBatchLines.AsNoTracking()
            .Where(x => x.ConstructionQsBatch.OperationalProjectId == projectId &&
                x.ConstructionQsBatch.Direction == ConstructionQsDirection.Upstream &&
                (x.ConstructionQsBatch.Status == ConstructionReviewStatus.CmApproved ||
                 x.ConstructionQsBatch.Status == ConstructionReviewStatus.PendingCmReview &&
                 x.ConstructionQsBatch.SupersedesBatchId == null) &&
                !separate.Contains(x.ConstructionQsBatch.ContractId) &&
                x.ConstructionQsBatch.RecordState == ConstructionQsRecordState.Active &&
                x.ConstructionQsBatch.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal &&
                !excludedBatchIds.Contains(x.ConstructionQsBatchId))
            .Select(x => new { x.ItemCode, x.Quantity }).ToListAsync(ct);
        var used = billed.GroupBy(x => Key(x.ItemCode)).ToDictionary(x => x.Key, x => x.Sum(line => line.Quantity));

        return allowance.ToDictionary(x => x.Key,
            x => x.Value with { Remaining = Math.Max(0, x.Value.Remaining - used.GetValueOrDefault(x.Key)) });
    }

    /// <summary>Divides each measured quantity into the billable part and the part waiting for a VO.</summary>
    public static void Split(IEnumerable<ConstructionQsBatchLine> lines, IReadOnlyDictionary<string, QsItemAllowance> allowance)
    {
        var remaining = allowance.ToDictionary(x => x.Key, x => x.Value.Remaining);
        foreach (var line in lines.OrderBy(x => x.SortOrder))
        {
            var measured = line.Quantity + line.PendingVoQuantity;
            var billable = 0m;
            var key = Key(line.ItemCode);
            if (allowance.TryGetValue(key, out var item))
            {
                EnsureSameUnit(line, item);
                billable = Math.Min(measured, remaining[key]);
                remaining[key] -= billable;
            }
            line.Quantity = billable;
            line.PendingVoQuantity = measured - billable;
            line.Amount = billable * line.UnitPrice;
        }
    }

    /// <summary>The billable quantities still fit: checked again when the batch is sent and approved.</summary>
    public static void EnsureFits(IEnumerable<ConstructionQsBatchLine> lines, IReadOnlyDictionary<string, QsItemAllowance> allowance)
    {
        foreach (var group in lines.Where(x => x.Quantity > 0).GroupBy(x => Key(x.ItemCode)))
        {
            var item = allowance.GetValueOrDefault(group.Key);
            if (item is not null)
                foreach (var line in group) EnsureSameUnit(line, item);
            var excess = group.Sum(x => x.Quantity) - (item?.Remaining ?? 0);
            if (excess <= 0) continue;
            var first = group.First();
            var shown = excess.ToString("#,##0.######", CultureInfo.InvariantCulture);
            throw new ConstructionOperationException(
                $"Hạng mục {first.ItemCode} vượt mức còn được gửi chủ đầu tư {shown} {first.Unit}. Cần VO được chủ đầu tư xác nhận, rồi lưu lại đợt nháp hoặc lập đợt mới.",
                "QS_OVER_BOQ",
                new Dictionary<string, object> { ["itemCode"] = first.ItemCode, ["excess"] = shown, ["unit"] = first.Unit });
        }
    }

    private static void EnsureSameUnit(ConstructionQsBatchLine line, QsItemAllowance item)
    {
        if (string.Equals(line.Unit.Trim(), item.Unit.Trim(), StringComparison.OrdinalIgnoreCase)) return;
        throw new ConstructionOperationException(
            $"Hạng mục {line.ItemCode} đang dùng đơn vị {line.Unit}, khác BOQ ({item.Unit}). Sửa đơn vị thành {item.Unit}.",
            "QS_UNIT_MISMATCH",
            new Dictionary<string, object> { ["itemCode"] = line.ItemCode, ["expected"] = item.Unit, ["actual"] = line.Unit });
    }
}
