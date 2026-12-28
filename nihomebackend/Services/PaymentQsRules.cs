using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>FR-052: when a downstream payment may go on without a QS batch, and what the people checking it see.</summary>
public static class PaymentQsRules
{
    public const int MinReasonLength = 3;

    public static bool Applies(ContractType type) => type != ContractType.Supply;

    public static bool Applies(Contract contract) => Applies(contract.Type);

    public static bool IsReason(string? reason) => reason?.Trim().Length >= MinReasonLength;

    /// <summary>
    /// The reason given since the request was last back in draft: the sender's, else the one the accountant filled in.
    /// Needs the contract and events loaded.
    /// </summary>
    public static string? NoQsReason(PaymentRequest request)
    {
        if (!Applies(request.Contract) || request.ConstructionQsBatchId is not null) return null;
        var given = request.Events.OrderByDescending(item => item.ChangedAt).ThenByDescending(item => item.Id)
            .TakeWhile(item => item.ToStatus != PaymentRequestStatus.Draft)
            .Where(item => IsReason(item.Reason)).ToList();
        return (given.FirstOrDefault(item => item.ToStatus == PaymentRequestStatus.UnderValidation) ??
            given.FirstOrDefault(item => item.ToStatus == PaymentRequestStatus.ReadyForApproval))?.Reason!.Trim();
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
            .GroupBy(item => new { item.ContractId, HasQs = item.ConstructionQsBatchId != null, item.Currency })
            .Select(group => new { group.Key.ContractId, group.Key.HasQs, group.Key.Currency, Amount = group.Sum(item => item.InvoiceAmount) })
            .ToListAsync(ct);
        return rows.OrderBy(row => row.Currency).ToLookup(row => (row.ContractId, row.HasQs),
            row => new PaymentOtherBasisTotal(row.Currency, row.Amount));
    }
}
