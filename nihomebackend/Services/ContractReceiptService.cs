using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IContractReceiptService
{
    Task<List<ContractReceiptResponse>> ListAsync(int contractId, CancellationToken ct);
    Task<ContractReceiptResponse?> RecordAsync(int contractId, RecordReceiptRequest request, int userId, Func<CancellationToken, Task<bool>> canChange, CancellationToken ct);
    Task<ContractReceiptResponse?> ReverseAsync(int contractId, int id, CashReversalRequest request, int userId, Func<CancellationToken, Task<bool>> canChange, CancellationToken ct);
    Task<ContractReceiptResponse?> VerifyAsync(int contractId, int id, VerifyReceiptRequest request, int userId, Func<CancellationToken, Task<bool>> canChange, CancellationToken ct);
}

public sealed class ContractReceiptService(AppDbContext db, IPermissionService permissions) : IContractReceiptService
{
    public async Task<List<ContractReceiptResponse>> ListAsync(int contractId, CancellationToken ct) =>
        (await db.ContractReceipts.AsNoTracking().Where(x => x.Milestone.ContractId == contractId)
            .OrderByDescending(x => x.ReceivedOn).ThenByDescending(x => x.Id).ToListAsync(ct)).Select(Map).ToList();

    public async Task<ContractReceiptResponse?> RecordAsync(int contractId, RecordReceiptRequest request,
        int userId, Func<CancellationToken, Task<bool>> canChange, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        if (!await canChange(ct)) return null;
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == contractId, ct);
        if (contract is null) return null;
        var schedule = await ScheduleAsync(db, contractId, ct);
        var milestone = schedule.Find(x => x.Id == request.ContractPaymentMilestoneId);
        if (milestone is null) return null;
        if (contract.Direction != ContractDirection.Upstream ||
            !ContractStatuses.Signed.Contains(contract.Status) &&
            !(contract.Status == ContractStatus.Cancelled && schedule.Any(x => x.Receipts.Count > 0)))
            throw new FinanceOperationException("Chọn hợp đồng đầu ra đã ký để ghi thu.", "RECEIPT_CONTRACT_INVALID");
        if (request.Amount <= 0 || !CashRules.ValidAmount(request.Amount))
            throw new FinanceOperationException("Nhập số tiền thu dương, tối đa 16 chữ số nguyên và 2 số lẻ.", "RECEIPT_AMOUNT_INVALID");
        if (request.Note?.Length > 500)
            throw new FinanceOperationException("Rút gọn ghi chú còn tối đa 500 ký tự.", "RECEIPT_NOTE_INVALID");
        if (request.ReceivedOn == default || request.ReceivedOn > await DisplaySettings.TodayAsync(db, ct))
            throw new FinanceOperationException("Chọn ngày thu không sau hôm nay.", "RECEIPT_DATE_INVALID");
        await CashRules.EnsureOpenAsync(db, request.ReceivedOn, ct);
        var limit = await CashRules.LimitAsync(db, contract, ct);
        var remaining = Math.Max(0, limit - schedule.Sum(CashRules.Received));
        if (request.Amount > remaining)
            throw new FinanceOperationException($"Hợp đồng chỉ còn được thu {remaining:#,##0.##} {contract.Currency}. Giảm số tiền thu.",
                "RECEIPT_EXCEEDS_CONTRACT", values: new Dictionary<string, object>
                {
                    ["remaining"] = remaining.ToString("#,##0.##", System.Globalization.CultureInfo.InvariantCulture),
                    ["currency"] = contract.Currency,
                });

        var receipt = new ContractReceipt
        {
            Milestone = milestone,
            Amount = request.Amount,
            Currency = contract.Currency,
            ExchangeRateToVnd = await CashRules.RateAsync(db, contract.Currency, request.ExchangeRateToVnd, ct),
            Reference = Reference(request.Reference),
            ReceivedOn = request.ReceivedOn,
            Note = request.Note?.Trim(),
            RecordedByUserId = userId,
            RecordedAt = DateTime.UtcNow,
        };
        if (milestone.ResponsibleAccountantUserId is null)
        {
            if (!await permissions.HasAsync(userId, FinanceService.AccountantPermission, ct))
                throw new FinanceOperationException("Chọn kế toán phụ trách đợt trước khi ghi thu.", "RECEIPT_ACCOUNTANT_REQUIRED");
            milestone.ResponsibleAccountantUserId = userId;
        }
        db.ContractReceipts.Add(receipt);
        await RecomputeAsync(db, contract, schedule, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(receipt);
    }

    public async Task<ContractReceiptResponse?> ReverseAsync(int contractId, int id, CashReversalRequest request,
        int userId, Func<CancellationToken, Task<bool>> canChange, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        if (!await canChange(ct)) return null;
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == contractId, ct);
        if (contract is null) return null;
        var schedule = await ScheduleAsync(db, contractId, ct);
        var receipt = schedule.SelectMany(x => x.Receipts).SingleOrDefault(x => x.Id == id);
        if (receipt is null) return null;
        if (receipt.ReversedOn != null)
            throw new FinanceOperationException("Khoản thu đã đảo. Hãy kiểm tra lịch sử thu.", "RECEIPT_ALREADY_REVERSED");
        CrmConcurrency.Apply(db, receipt, request.RowVersion);
        receipt.ReversalReason = await CashRules.ReversalReasonAsync(db, request, receipt.ReceivedOn, ct);
        receipt.ReversedAt = DateTime.UtcNow;
        receipt.ReversedByUserId = userId;
        receipt.ReversedOn = request.ReversedOn;
        await RecomputeAsync(db, contract, schedule, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(receipt);
    }

    public async Task<ContractReceiptResponse?> VerifyAsync(int contractId, int id, VerifyReceiptRequest request,
        int userId, Func<CancellationToken, Task<bool>> canChange, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        if (!await canChange(ct)) return null;
        var receipt = await db.ContractReceipts.SingleOrDefaultAsync(x => x.Id == id && x.Milestone.ContractId == contractId, ct);
        if (receipt is null) return null;
        if (!receipt.IsUnverified || receipt.ReversedOn != null)
            throw new FinanceOperationException("Chọn khoản thu chưa xác minh và chưa đảo.", "RECEIPT_NOT_VERIFIABLE");
        CrmConcurrency.Apply(db, receipt, request.RowVersion);
        receipt.Reference = Reference(request.Reference);
        receipt.IsUnverified = false;
        receipt.VerifiedAt = DateTime.UtcNow;
        receipt.VerifiedByUserId = userId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(receipt);
    }

    internal static Task<List<ContractPaymentMilestone>> ScheduleAsync(AppDbContext db, int contractId, CancellationToken ct) =>
        db.ContractPaymentMilestones.Include(x => x.Receipts).Where(x => x.ContractId == contractId).ToListAsync(ct);

    internal static async Task RecomputeAsync(AppDbContext db, Contract contract,
        List<ContractPaymentMilestone> schedule, int userId, CancellationToken ct)
    {
        var active = schedule.SelectMany(x => x.Receipts).Where(x => x.ReversedOn == null).ToList();
        var limit = await CashRules.LimitAsync(db, contract, ct);
        // Everything collectable is in: no instalment can receive more, so all of them close.
        var settled = limit > 0 && active.Sum(x => x.Amount) >= limit;
        var outstanding = CashRules.Outstanding(contract, schedule, limit);
        var latest = active.MaxBy(x => x.ReceivedOn);
        foreach (var item in schedule)
        {
            var share = CashRules.Share(contract.Value, item.PercentValue, contract.Currency);
            var covered = share > 0 && CashRules.Received(item) >= share;
            var paid = settled || covered && outstanding[item.Id] == 0;
            if (!paid && item.Status != PaymentMilestoneStatus.Paid) continue;

            var last = covered ? item.Receipts.Where(x => x.ReversedOn == null).MaxBy(x => x.ReceivedOn) : latest;
            var date = paid ? last?.ReceivedOn.ToDateTime(TimeOnly.MinValue) : null;
            var status = paid ? PaymentMilestoneStatus.Paid : PaymentMilestoneStatus.Requested;
            if (item.Status == status && item.ActualPaymentDate == date) continue;
            if (item.Status != status)
                db.ContractPaymentMilestoneEvents.Add(new ContractPaymentMilestoneEvent
                {
                    ContractPaymentMilestoneId = item.Id,
                    FromStatus = item.Status,
                    ToStatus = status,
                    ChangedByUserId = userId,
                });
            item.ResponsibleAccountantUserId ??= last?.Milestone.ResponsibleAccountantUserId;
            item.Status = status;
            item.ActualPaymentDate = date;
            if (!paid) item.RequestedAt ??= DateTime.UtcNow;
            item.UpdatedAt = DateTime.UtcNow;
        }
        contract.UpdatedAt = DateTime.UtcNow;
        contract.UpdatedByUserId = userId;
        await ContractService.DiscardUnsentDemandsAsync(db, contract.Id, ct);
    }

    private static string Reference(string? value) => value?.Trim() is { Length: > 0 and <= 100 } reference
        ? reference : throw new FinanceOperationException("Nhập số chứng từ từ 1 đến 100 ký tự.", "RECEIPT_REFERENCE_INVALID");

    private static ContractReceiptResponse Map(ContractReceipt x) => new(x.Id, x.ContractPaymentMilestoneId,
        x.Amount, x.Currency, x.ExchangeRateToVnd, x.ReceivedOn, x.Reference, x.Note, x.IsUnverified,
        x.RecordedByUserId, x.RecordedAt, x.VerifiedByUserId, x.VerifiedAt, x.ReversedOn, x.ReversedByUserId,
        x.ReversedAt, x.ReversalReason, CrmConcurrency.Encode(x.RowVersion));
}
