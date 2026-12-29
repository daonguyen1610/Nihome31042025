using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace NihomeBackend.Tests.Services;

public sealed class HseFineLedgerTests
{
    private static readonly DateOnly Today = new(2026, 12, 29);

    private static HseFine Fine(decimal amount, int order = 1) => new()
    {
        ContractId = 1,
        VendorId = 2,
        Currency = "VND",
        Amount = amount,
        Status = HseFineStatus.Approved,
        ApprovedAt = DateTime.UtcNow.Date.AddDays(-10).AddHours(order),
        NotifiedOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-7)),
        ConsentDocumentId = 10,
    };

    [Fact]
    public void DeductionNeedsNoticeAndConsentOrAnExpiredDeadline()
    {
        var fine = Fine(100);
        fine.NotifiedOn = null;
        Assert.False(HseFineLedger.Eligible(fine, Today));
        fine.NotifiedOn = Today;
        Assert.True(HseFineLedger.Eligible(fine, Today));
        fine.ConsentDocumentId = null;
        fine.ReplyDueOn = Today;
        Assert.False(HseFineLedger.Eligible(fine, Today));
        Assert.True(HseFineLedger.Eligible(fine, Today.AddDays(1)));
        fine.Status = HseFineStatus.Disputed;
        Assert.False(HseFineLedger.Eligible(fine, Today.AddDays(1)));
    }

    [Theory]
    [InlineData(PaymentRequestStatus.Rejected)]
    [InlineData(PaymentRequestStatus.Cancelled)]
    [InlineData(PaymentRequestStatus.Reversed)]
    public void ReleaseIsIdempotentAndPreservesTheOriginalLine(PaymentRequestStatus status)
    {
        var fine = Fine(100);
        var payment = Payment(80);
        fine.Events.Add(new HseFineEvent { PaymentRequest = payment, RevisionNumber = 1, Amount = 80 });
        Assert.Equal(20, HseFineLedger.Available(fine));
        Assert.Equal(100, HseFineLedger.Outstanding(fine));
        payment.Status = status;
        Assert.Equal(100, HseFineLedger.Available(fine));
        Assert.Equal(100, HseFineLedger.Available(fine));
        Assert.Equal(80m, fine.Events.Single().Amount);
    }

    private static PaymentRequest Payment(decimal invoice) => new()
    {
        InvoiceAmount = invoice,
        ContractId = 1,
        VendorId = 2,
        Status = PaymentRequestStatus.ReadyForApproval,
    };

    [Theory]
    [InlineData(null)]
    [InlineData(40)]
    public async Task FullyCollectedFineStillBlocksViolationCancellation(int? resolvedAmount)
    {
        using var db = DbContextFactory.CreateVersioned();
        var violation = new HseViolation { OperationalProjectId = 1, Status = HseViolationStatus.Confirmed };
        var fine = Fine(100);
        fine.HseViolation = violation;
        fine.ResolvedAmount = resolvedAmount;
        var payment = Payment(100);
        payment.Status = PaymentRequestStatus.Paid;
        fine.Events.Add(new HseFineEvent
        {
            Action = HseFineAction.Allocate,
            Amount = fine.ResolvedAmount ?? fine.Amount,
            PaymentRequest = payment,
            RevisionNumber = payment.RevisionNumber,
        });
        db.HseFines.Add(fine);
        await db.SaveChangesAsync();
        Assert.False(HseFineLedger.Open(fine));

        var error = await Assert.ThrowsAsync<HseViolationOperationException>(() =>
            new HseViolationService(db).TransitionAsync(1, violation.Id, HseViolationStatus.Cancelled,
                new TransitionHseViolationRequest { Reason = "Duplicate report" }, 3));

        Assert.Equal("HSE_FINE_OPEN", error.Code);
        Assert.Equal(HseViolationStatus.Confirmed, violation.Status);
    }

    [Fact]
    public async Task PreviewCapsDeductionsBeforeApplyingRefunds()
    {
        using var db = DbContextFactory.CreateVersioned();
        var overpaid = Fine(100);
        overpaid.Events.Add(new HseFineEvent { Action = HseFineAction.Collect, Amount = 100 });
        overpaid.ResolvedAmount = 40;
        db.HseFines.AddRange(Fine(150), overpaid);
        await db.SaveChangesAsync();
        var payment = Payment(100);
        var preview = new PaymentRequestResponse
        {
            ContractId = payment.ContractId,
            VendorId = payment.VendorId,
            InvoiceAmount = payment.InvoiceAmount,
            Currency = payment.Currency,
            Status = nameof(PaymentRequestStatus.UnderValidation),
        };

        await HseFineLedger.AttachDueAsync(db, [preview], default);
        await HseFineLedger.AllocateAsync(db, payment, new FinanceTransitionRequest(), 3, default);

        Assert.Equal(100m, preview.EligibleFineAmount);
        Assert.Equal(60m, preview.EligibleRefundAmount);
        Assert.Equal(preview.EligibleFineAmount - preview.EligibleRefundAmount, payment.FineDeduction);
    }

    [Fact]
    public async Task ValidationReservesOldestFirstAndCarriesOnlyUnusedAmounts()
    {
        using var db = DbContextFactory.CreateVersioned();
        var first = Fine(60);
        var second = Fine(90, 2);
        var other = Fine(200);
        other.ContractId++;
        var disputed = Fine(100);
        disputed.Status = HseFineStatus.Disputed;
        db.HseFines.AddRange(second, other, disputed, first);
        await db.SaveChangesAsync();

        async Task<PaymentRequest> Validate(decimal invoice, FinanceTransitionRequest request)
        {
            var payment = Payment(invoice);
            db.PaymentRequests.Add(payment);
            await HseFineLedger.AllocateAsync(db, payment, request, 3, default);
            await db.SaveChangesAsync();
            return payment;
        }

        var limited = await Validate(100, new() { FineDeductionLimit = 80, FineReductionReason = "Partial recovery" });
        Assert.Equal(80, limited.FineDeduction);
        Assert.Equal(0, HseFineLedger.Available(first));
        Assert.Equal(70, HseFineLedger.Available(second));
        Assert.Empty(other.Events);
        Assert.Empty(disputed.Events);
        Assert.Equal(50, (await Validate(50, new())).FineDeduction);
        Assert.Equal(20, (await Validate(100, new())).FineDeduction);
        Assert.Equal(0, (await Validate(100, new())).FineDeduction);
        limited.RevisionNumber++;
        Assert.Equal(80, (await Validate(100, new())).FineDeduction);
    }

    [Fact]
    public async Task PartialVndLimitReservesOnlyWholeUsdCents()
    {
        using var db = DbContextFactory.CreateVersioned();
        db.SiteSettings.Add(new SiteSettings { UsdVndRate = 26_000m });
        var fine = Fine(10m);
        fine.Currency = "USD";
        db.HseFines.Add(fine);
        await db.SaveChangesAsync();
        var payment = Payment(300_000m);
        payment.Currency = "VND";
        db.PaymentRequests.Add(payment);
        var request = new FinanceTransitionRequest
        {
            FineDeductionLimit = 104_259m,
            FineReductionReason = "Partial recovery",
        };

        await HseFineLedger.AllocateAsync(db, payment, request, 3, default);
        await db.SaveChangesAsync();

        var allocation = Assert.Single(fine.Events);
        Assert.Equal(4m, allocation.Amount);
        Assert.Equal(104_000m, allocation.PaymentAmount);
        Assert.Equal(104_000m, payment.FineDeduction);
        Assert.Equal(6m, HseFineLedger.Available(fine));
    }

    [Fact]
    public async Task ReducedLimitRequiresAReason()
    {
        using var db = DbContextFactory.Create();
        var error = await Assert.ThrowsAsync<FinanceOperationException>(() =>
            HseFineLedger.AllocateAsync(db, Payment(100), new() { FineDeductionLimit = 0 }, 1, default));
        Assert.Equal("HSE_FINE_LIMIT_INVALID", error.Code);
    }

    [Fact]
    public async Task ReversingARefundBlocksANewDeductionThatWouldOvercollect()
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = Fine(100);
        var paid = Payment(100);
        var refund = Payment(50);
        paid.Status = refund.Status = PaymentRequestStatus.Paid;
        fine.Events.Add(new HseFineEvent { Action = HseFineAction.Allocate, Amount = 100, PaymentRequest = paid, RevisionNumber = 1 });
        fine.Events.Add(new HseFineEvent { Action = HseFineAction.Allocate, Amount = -50, PaymentRequest = refund, RevisionNumber = 1 });
        db.HseFines.Add(fine);
        await db.SaveChangesAsync();
        var pending = Payment(100);
        db.PaymentRequests.Add(pending);
        await HseFineLedger.AllocateAsync(db, pending, new(), 3, default);
        await db.SaveChangesAsync();
        Assert.Equal(50, pending.FineDeduction);
        refund.Status = PaymentRequestStatus.Reversed;
        await db.SaveChangesAsync();
        Assert.True(await HseFineLedger.BlockedAsync(db, pending, default));
    }

    [Fact]
    public async Task ResolutionRefundsPaidExcessOnceAndReversalInvalidatesPendingRefund()
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = Fine(100);
        var paid = Payment(100);
        paid.Status = PaymentRequestStatus.Paid;
        fine.Events.Add(new HseFineEvent
        {
            Action = HseFineAction.Allocate,
            Amount = 100,
            PaymentRequest = paid,
            RevisionNumber = 1,
        });
        fine.ResolvedAmount = 40;
        fine.DisputeRound = 1;
        db.HseFines.Add(fine);
        await db.SaveChangesAsync();
        var refund = Payment(20);
        db.PaymentRequests.Add(refund);
        await HseFineLedger.AllocateAsync(db, refund, new(), 3, default);
        await db.SaveChangesAsync();
        Assert.Equal(-60, refund.FineDeduction);
        Assert.Equal(0, HseFineLedger.Available(fine));
        Assert.False(await HseFineLedger.BlockedAsync(db, refund, default));
        paid.Status = PaymentRequestStatus.Reversed;
        await db.SaveChangesAsync();
        Assert.True(await HseFineLedger.BlockedAsync(db, refund, default));
    }
}
