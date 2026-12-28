using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>FR-052: when a downstream payment may go on without a QS batch, and what the people checking it see.</summary>
public static class PaymentQsRules
{
    public const int MinReasonLength = 3;

    public static bool Applies(Contract contract) => contract.Type != ContractType.Supply;

    public static bool IsReason(string? reason) => reason?.Trim().Length >= MinReasonLength;

    /// <summary>The reason given since the request was last back in draft. Needs the contract and events loaded.</summary>
    public static string? NoQsReason(PaymentRequest request)
    {
        if (!Applies(request.Contract) || request.ConstructionQsBatchId is not null) return null;
        return request.Events.OrderByDescending(item => item.ChangedAt).ThenByDescending(item => item.Id)
            .TakeWhile(item => item.ToStatus != PaymentRequestStatus.Draft)
            .FirstOrDefault(item => item.ToStatus is PaymentRequestStatus.UnderValidation or PaymentRequestStatus.ReadyForApproval &&
                IsReason(item.Reason))?.Reason?.Trim();
    }

    /// <summary>Downstream batches of these contracts that are live, whatever their review state.</summary>
    public static IQueryable<ConstructionQsBatch> ForContracts(AppDbContext db, IReadOnlyCollection<int> contractIds) =>
        db.ConstructionQsBatches.AsNoTracking().Where(item => item.ArchivedAt == null &&
            contractIds.Contains(item.ContractId) && db.Contracts.Any(contract => contract.Id == item.ContractId &&
                contract.OperationalProjectId == item.OperationalProjectId) &&
            item.Direction == ConstructionQsDirection.Downstream &&
            item.RecordState == ConstructionQsRecordState.Active &&
            item.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal);

    public static async Task<ILookup<int, string>> PendingCodesAsync(
        AppDbContext db, IReadOnlyCollection<int> contractIds, CancellationToken ct) =>
        (await ForContracts(db, contractIds)
            .Where(item => item.Status == ConstructionReviewStatus.PendingCmReview ||
                item.Status == ConstructionReviewStatus.PendingQsPmApproval)
            .OrderBy(item => item.Code).Select(item => new { item.ContractId, item.Code }).ToListAsync(ct))
        .ToLookup(item => item.ContractId, item => item.Code);

    /// <summary>Money already counted on each contract, split by whether it named a QS batch.</summary>
    public static async Task<ILookup<(int ContractId, bool HasQs), PaymentOtherBasisTotal>> CountedTotalsAsync(
        AppDbContext db, IReadOnlyCollection<int> contractIds, CancellationToken ct)
    {
        var rows = await db.PaymentRequests.AsNoTracking()
            .Where(item => contractIds.Contains(item.ContractId) && PaymentCeilings.CountedAtValidation.Contains(item.Status))
            .Select(item => new { item.ContractId, HasQs = item.ConstructionQsBatchId != null, item.Currency, item.InvoiceAmount })
            .ToListAsync(ct);
        return rows.GroupBy(item => new { item.ContractId, item.HasQs, item.Currency }).OrderBy(group => group.Key.Currency)
            .ToLookup(group => (group.Key.ContractId, group.Key.HasQs),
                group => new PaymentOtherBasisTotal(group.Key.Currency, group.Sum(item => item.InvoiceAmount)));
    }
}
