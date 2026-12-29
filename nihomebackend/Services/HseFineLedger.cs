using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public static class HseFineLedger
{
    public static IQueryable<HseFine> WithHistory(AppDbContext db) => db.HseFines
        .Include(x => x.Events).ThenInclude(x => x.PaymentRequest);

    // A return, cancellation, reversal or new revision releases the allocation by changing
    // its request. The original line stays intact for history and reversal cash flows.
    public static decimal Received(HseFine fine) => fine.Events.Where(x =>
        x.Action is HseFineAction.Collect or HseFineAction.Reverse ||
        x.PaymentRequest is { Status: PaymentRequestStatus.Paid } payment &&
        payment.RevisionNumber == x.RevisionNumber).Sum(x => x.Amount ?? 0m);

    // The same receipt can be used again after reversal. Only later reversals cancel a collection.
    public static bool Reversed(HseFine fine, HseFineEvent entry) =>
        entry.Action == HseFineAction.Collect &&
        fine.Events.Any(x => x.Action == HseFineAction.Reverse &&
            x.DocumentId == entry.DocumentId &&
            x.Id > entry.Id);

    public static bool HasLiveAllocation(HseFine fine) => fine.Events.Any(x =>
        x.Action == HseFineAction.Allocate &&
        x.PaymentRequest is { } payment &&
        payment.RevisionNumber == x.RevisionNumber &&
        payment.Status is PaymentRequestStatus.ReadyForApproval
            or PaymentRequestStatus.Approved
            or PaymentRequestStatus.Paid);

    public static decimal Outstanding(HseFine fine) => (fine.ResolvedAmount ?? fine.Amount) - Received(fine);

    public static decimal Available(HseFine fine, int? excludingPaymentId = null)
    {
        var due = Outstanding(fine);
        var held = fine.Events.Where(x => (excludingPaymentId == null || x.PaymentRequestId != excludingPaymentId) &&
            x.DisputeRound == fine.DisputeRound &&
            x.PaymentRequest is { Status: PaymentRequestStatus.ReadyForApproval or PaymentRequestStatus.Approved } payment &&
            payment.RevisionNumber == x.RevisionNumber && Math.Sign(x.Amount ?? 0) == Math.Sign(due))
            .Sum(x => x.Amount ?? 0m);
        return due >= 0 ? Math.Max(0, due - held) : Math.Min(0, due - held);
    }

    public static bool Open(HseFine fine) => fine.Status switch
    {
        HseFineStatus.Rejected or HseFineStatus.Cancelled => false,
        HseFineStatus.Approved => Outstanding(fine) != 0,
        _ => true,
    };

    public static async Task<bool> HasOpenAsync(IQueryable<HseFine> fines, CancellationToken ct) =>
        (await fines.AsNoTracking().ToListAsync(ct)).Any(Open);

    public static bool Eligible(HseFine fine, DateOnly today) => fine.Status == HseFineStatus.Approved &&
        (Outstanding(fine) < 0 || fine.NotifiedOn <= today && (fine.ConsentDocumentId != null || fine.ReplyDueOn < today));

    /// <summary>What one fine takes from a payment with this much invoice left: in its own currency and the payment's.</summary>
    private static (decimal Amount, decimal Applied) Take(HseFine fine, decimal remaining, string currency, decimal rate)
    {
        var due = Available(fine);
        if (due == 0 || due > 0 && remaining == 0) return default;
        var amount = MoneyDisplay.ConvertExact(due, fine.Currency, currency, rate) > remaining
            ? decimal.Round(MoneyDisplay.ConvertExact(remaining, currency, fine.Currency, rate), 2, MidpointRounding.ToZero)
            : due;
        return (amount, decimal.Round(MoneyDisplay.ConvertExact(amount, fine.Currency, currency, rate),
            2, MidpointRounding.AwayFromZero));
    }

    public static async Task AllocateAsync(AppDbContext db, PaymentRequest payment, FinanceTransitionRequest request,
        int userId, CancellationToken ct)
    {
        var fines = await WithHistory(db).Where(x => x.ContractId == payment.ContractId &&
            x.VendorId == payment.VendorId && x.Status == HseFineStatus.Approved)
            .OrderBy(x => x.ApprovedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var rate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;
        var remaining = request.FineDeductionLimit ?? payment.InvoiceAmount;
        if (remaining < 0 || remaining > payment.InvoiceAmount || !CashRules.ValidAmount(remaining) ||
            remaining < payment.InvoiceAmount && !(request.FineReductionReason?.Trim().Length >= 3))
            throw new FinanceOperationException(
                "Nhập hạn mức từ 0 đến giá trị hóa đơn và lý do giảm trừ ít nhất 3 ký tự.", "HSE_FINE_LIMIT_INVALID");

        foreach (var fine in fines.Where(x => Eligible(x, today)))
        {
            var (amount, applied) = Take(fine, remaining, payment.Currency, rate);
            if (applied == 0) continue;
            if (applied > 0) remaining -= applied;
            payment.FineDeduction += applied;
            fine.UpdatedAt = DateTime.UtcNow;
            fine.Events.Add(new HseFineEvent
            {
                Action = HseFineAction.Allocate,
                Amount = amount,
                PaymentAmount = applied,
                PaymentRequest = payment,
                RevisionNumber = payment.RevisionNumber,
                DisputeRound = fine.DisputeRound,
                UserId = userId,
            });
        }
        if (!CashRules.ValidAmount(payment.InvoiceAmount - payment.FineDeduction) || payment.FineDeduction > payment.InvoiceAmount)
            throw new FinanceOperationException("Số thực chi vượt giới hạn lưu trữ. Kiểm tra khoản hoàn.", "HSE_FINE_OVERFLOW");
    }

    public static async Task AttachDueAsync(AppDbContext db, IReadOnlyCollection<PaymentRequestResponse> payments,
        CancellationToken ct)
    {
        var waiting = payments.Where(x => x.Status == nameof(PaymentRequestStatus.UnderValidation)).ToList();
        if (waiting.Count == 0) return;
        var contracts = waiting.Select(x => x.ContractId).Distinct().ToArray();
        var fines = await WithHistory(db).AsNoTracking()
            .Where(x => contracts.Contains(x.ContractId) && x.Status == HseFineStatus.Approved)
            .OrderBy(x => x.ApprovedAt).ThenBy(x => x.Id).ToListAsync(ct);
        if (fines.Count == 0) return;
        var today = await DisplaySettings.TodayAsync(db, ct);
        var rate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;
        foreach (var payment in waiting)
        {
            decimal remaining = payment.InvoiceAmount, refunds = 0;
            foreach (var fine in fines.Where(x => x.ContractId == payment.ContractId &&
                x.VendorId == payment.VendorId && Eligible(x, today)))
            {
                var applied = Take(fine, remaining, payment.Currency, rate).Applied;
                if (applied > 0) remaining -= applied;
                else refunds -= applied;
            }
            payment.EligibleFineAmount = payment.InvoiceAmount - remaining;
            payment.EligibleRefundAmount = refunds;
        }
    }

    /// <summary>The refunds inside each payment's net deduction, so both can be shown (FR-024a rule 6).</summary>
    public static async Task AttachRefundsAsync(AppDbContext db, IReadOnlyCollection<PaymentRequestResponse> payments,
        CancellationToken ct)
    {
        var ids = payments.Select(x => x.Id).ToArray();
        var lines = await db.HseFineEvents.AsNoTracking()
            .Where(x => x.PaymentRequestId.HasValue && ids.Contains(x.PaymentRequestId.Value) && x.PaymentAmount < 0)
            .Select(x => new { x.PaymentRequestId, x.RevisionNumber, x.PaymentAmount }).ToListAsync(ct);
        foreach (var payment in payments)
            payment.FineRefund = -lines
                .Where(x => x.PaymentRequestId == payment.Id && x.RevisionNumber == payment.RevisionNumber)
                .Sum(x => x.PaymentAmount ?? 0m);
    }

    public static async Task<HashSet<int>> BlockedIdsAsync(AppDbContext db, int[] ids, CancellationToken ct)
    {
        var blocked = new HashSet<int>();
        if (ids.Length == 0) return blocked;
        var fines = await WithHistory(db).AsNoTracking().Where(x => x.Events.Any(e =>
            e.PaymentRequestId.HasValue && ids.Contains(e.PaymentRequestId.Value))).ToListAsync(ct);
        foreach (var fine in fines)
        {
            foreach (var line in fine.Events)
            {
                if (line.PaymentRequest is not { Status: PaymentRequestStatus.ReadyForApproval or PaymentRequestStatus.Approved } payment ||
                    payment.RevisionNumber != line.RevisionNumber || !ids.Contains(payment.Id)) continue;
                // An intervening reversal can invalidate a deduction or a refund.
                var available = Available(fine, payment.Id);
                if (fine.Status != HseFineStatus.Approved || line.DisputeRound != fine.DisputeRound ||
                    (line.Amount > 0 ? line.Amount > available : line.Amount < available))
                    blocked.Add(payment.Id);
            }
        }
        return blocked;
    }

    public static async Task<bool> BlockedAsync(AppDbContext db, PaymentRequest payment, CancellationToken ct) =>
        (await BlockedIdsAsync(db, [payment.Id], ct)).Contains(payment.Id);

    public static async Task EnsurePayableAsync(AppDbContext db, PaymentRequest payment, CancellationToken ct)
    {
        if (await BlockedAsync(db, payment, ct))
            throw new FinanceOperationException(
                "Khoản phạt đang tranh chấp hoặc đã thay đổi. Kế toán phụ trách cần tạo phiên bản mới để kiểm tra lại.",
                "HSE_FINE_RECHECK_REQUIRED");
    }
}
