using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>The unit of a BOQ item and how much of it an upstream QS batch may still bill the client.</summary>
public sealed record QsItemAllowance(string Unit, decimal Remaining);

/// <summary>
/// Whose VOs and batches a contract BOQ reads, and whether only the contract's own BOQ may be picked. The billing
/// limit (005 FR-025) and the comparison (006 FR-048) scope this differently.
/// </summary>
public sealed record BoqScope(IReadOnlyCollection<int> ExcludedContractIds, bool OwnBoqOnly = false);

public sealed record ContractBoqLine(string ItemCode, string Description, string Unit, decimal Quantity,
    decimal BudgetUnitPrice, bool PriceMissing, int SortOrder);

public sealed record ContractBoqChange(string ItemCode, string Description, string Unit, decimal QuantityDelta,
    decimal UnitPrice, string Currency, bool Confirmed)
{
    /// <summary>Every approved reduction counts; an increase only once the client confirmed it.</summary>
    public bool Counted => QuantityDelta < 0 || Confirmed;
}

public sealed record ContractBoq(string Currency, bool Frozen, IReadOnlyList<ContractBoqLine> Lines,
    IReadOnlyList<ContractBoqChange> Changes);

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
        var scope = new BoqScope(await ContractsWithOwnBoqAsync(db, projectId, contractId, ct));
        return (await BaselineAsync(db, projectId, contractId, scope, ct))?.Id;
    }

    private static async Task<(int Id, string Currency, bool Frozen)?> BaselineAsync(
        AppDbContext db, int projectId, int contractId, BoqScope scope, CancellationToken ct)
    {
        var excluded = scope.ExcludedContractIds;
        var firstVariation = await db.VariationOrders.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == VariationOrderStatus.Approved &&
                !excluded.Contains(x.ContractId))
            .MinAsync(x => x.ApprovedAt, ct);
        var firstSent = await db.ConstructionQsBatches.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Direction == ConstructionQsDirection.Upstream &&
                !excluded.Contains(x.ContractId))
            .MinAsync(x => x.SubmittedAt, ct);
        var frozenAt = new[] { firstVariation, firstSent }.Min();

        // VO result revisions already hold VO quantities, which are counted on their own.
        var ownOnly = scope.OwnBoqOnly;
        var candidates = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved &&
                (x.UpstreamContractId == contractId || !ownOnly && x.UpstreamContractId == null) &&
                x.TemplateCode != ProjectBoqRevision.KeptFileTemplateCode && x.Lines.Any() &&
                !db.VariationOrders.Any(order => order.ResultBoqRevisionId == x.Id))
            .OrderBy(x => x.ApprovedAt).ThenBy(x => x.RevisionNumber)
            .Select(x => new { x.Id, x.ApprovedAt, x.Currency }).ToListAsync(ct);
        if (candidates.Count == 0) return null;
        var chosen = frozenAt is null
            ? candidates[^1]
            : candidates.LastOrDefault(x => x.ApprovedAt <= frozenAt) ?? candidates[0];
        return (chosen.Id, chosen.Currency, frozenAt is not null);
    }

    /// <summary>The frozen BOQ lines and the approved VO lines on top of them, or null when there is no contract BOQ.</summary>
    public static async Task<ContractBoq?> LoadContractBoqAsync(
        AppDbContext db, int projectId, int contractId, BoqScope scope, CancellationToken ct)
    {
        if (await BaselineAsync(db, projectId, contractId, scope, ct) is not { } baseline) return null;
        var lines = await db.ProjectBoqLines.AsNoTracking().Where(x => x.ProjectBoqRevisionId == baseline.Id)
            .Select(x => new ContractBoqLine(x.ItemCode, x.Description, x.Unit, x.ApprovedQuantity, x.BudgetUnitPrice,
                x.PriceMissing, x.SortOrder))
            .ToListAsync(ct);
        var excluded = scope.ExcludedContractIds;
        var ordered = await db.VariationOrders.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == VariationOrderStatus.Approved &&
                !excluded.Contains(x.ContractId))
            .SelectMany(x => x.Lines.Select(line => new
            {
                line.ItemCode,
                line.Description,
                line.Unit,
                line.QuantityDelta,
                line.UnitPrice,
                x.SourceBoqRevisionId,
                Confirmed = x.ChangesContractPrice && x.ClientConfirmedOn != null,
            }))
            .ToListAsync(ct);
        // A VO line is priced in the currency of the BOQ it was written against.
        var sources = ordered.Select(x => x.SourceBoqRevisionId).Distinct().ToList();
        var currencies = await db.ProjectBoqRevisions.AsNoTracking().Where(x => sources.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Currency, ct);
        var changes = ordered.Select(x => new ContractBoqChange(x.ItemCode, x.Description, x.Unit, x.QuantityDelta,
            x.UnitPrice, currencies.GetValueOrDefault(x.SourceBoqRevisionId, baseline.Currency), x.Confirmed)).ToList();
        return new ContractBoq(baseline.Currency, baseline.Frozen, lines, changes);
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
        var separate = await ContractsWithOwnBoqAsync(db, projectId, contractId, ct);
        if (await LoadContractBoqAsync(db, projectId, contractId, new BoqScope(separate), ct) is not { } boq) return null;
        var allowance = boq.Lines.GroupBy(x => Key(x.ItemCode)).ToDictionary(x => x.Key,
            x => new QsItemAllowance(x.First().Unit, x.Sum(line => line.Quantity)));

        foreach (var change in boq.Changes.Where(x => x.Counted))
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
