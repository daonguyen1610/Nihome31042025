using Moq;
using NihomeBackend.Data;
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

    private static async Task<HseFine> SavedFineAsync(AppDbContext db)
    {
        var fine = Fine(100);
        fine.Contract = new Contract { Id = fine.ContractId };
        fine.HseViolation = new HseViolation
        {
            OperationalProjectId = 1,
            Status = HseViolationStatus.Confirmed,
            Evidences = [new HseViolationEvidence { Kind = HseEvidenceKind.FineDocument, ProjectDocumentId = 5 }],
        };
        db.HseFines.Add(fine);
        await db.SaveChangesAsync();
        return fine;
    }

    private static Task<HseFineResponse?> ActAsync(
        AppDbContext db,
        HseFine fine,
        HseFineAction action,
        HseFineActionRequest request)
    {
        request.RowVersion = CrmConcurrency.Encode(fine.RowVersion);
        if (action is HseFineAction.Collect or HseFineAction.Reverse)
            request.BookedOn ??= DateOnly.FromDateTime(DateTime.UtcNow);
        if (action == HseFineAction.Collect) request.Reference ??= "PT-01";
        var service = new HseFineService(db, Mock.Of<IPermissionService>(), Mock.Of<IProjectAccessService>());
        return service.ActAsync(1, fine.HseViolationId, fine.Id, action, request, 3, 3, default);
    }

    [Fact]
    public async Task ReversingACollectionRestoresTheBalanceAndReleasesOnlyThatUseOfTheReceipt()
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = await SavedFineAsync(db);
        var receipt = new HseFineActionRequest { DocumentId = 5, Amount = 40 };
        await ActAsync(db, fine, HseFineAction.Collect, receipt);
        var original = Assert.Single(fine.Events);
        var reverse = new HseFineActionRequest { CollectionId = original.Id, Reason = "Wrong amount" };
        await ActAsync(db, fine, HseFineAction.Reverse, reverse);
        Assert.Equal(0m, HseFineLedger.Received(fine));
        Assert.Equal(40m, original.Amount);
        Assert.True(HseFineLedger.Reversed(fine, original));

        receipt.Amount = 25;
        var corrected = await ActAsync(db, fine, HseFineAction.Collect, receipt);
        Assert.Equal(25m, HseFineLedger.Received(fine));
        Assert.False(corrected!.Events.Last().Reversed);
        var duplicate = await Assert.ThrowsAsync<HseViolationOperationException>(() =>
            ActAsync(db, fine, HseFineAction.Collect, receipt));
        Assert.Equal("HSE_FINE_RECEIPT_USED", duplicate.Code);
    }

    [Theory]
    [InlineData(1, "PT-01", "HSE_FINE_RECEIPT_DATE")]
    [InlineData(0, "  ", "HSE_FINE_RECEIPT_REFERENCE")]
    public async Task CollectionRefusesAFutureDateOrAMissingVoucherNumber(int daysAhead, string reference, string code)
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = await SavedFineAsync(db);
        var request = new HseFineActionRequest
        {
            DocumentId = 5,
            Amount = 40,
            Reference = reference,
            // Two days ahead of UTC is in the future in every company time zone.
            BookedOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(daysAhead * 2),
        };

        var error = await Assert.ThrowsAsync<HseViolationOperationException>(() =>
            ActAsync(db, fine, HseFineAction.Collect, request));

        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task CollectionIsRefusedInAClosedPeriod()
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = await SavedFineAsync(db);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        db.AccountingPeriods.Add(new AccountingPeriod
        {
            Year = today.Year,
            Month = today.Month,
            Status = AccountingPeriodStatus.Closed,
        });
        await db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<FinanceOperationException>(() => ActAsync(db, fine,
            HseFineAction.Collect, new() { DocumentId = 5, Amount = 40, BookedOn = today }));

        Assert.Equal("CASH_PERIOD_CLOSED", error.Code);
    }

    [Fact]
    public async Task ReversingAForeignCollectionKeepsItsOriginalRate()
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = await SavedFineAsync(db);
        fine.Currency = "USD";
        await db.SaveChangesAsync();
        await ActAsync(db, fine, HseFineAction.Collect,
            new() { DocumentId = 5, Amount = 40, ExchangeRateToVnd = 24000 });

        await ActAsync(db, fine, HseFineAction.Reverse,
            new() { CollectionId = fine.Events.Single().Id, Reason = "Wrong amount" });

        Assert.All(fine.Events, x => Assert.Equal(24000m, x.ExchangeRateToVnd));
        Assert.Equal(2, fine.Events.Count);
    }

    [Fact]
    public async Task ReversalCannotBeDatedBeforeTheCollection()
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = await SavedFineAsync(db);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await ActAsync(db, fine, HseFineAction.Collect, new() { DocumentId = 5, Amount = 40, BookedOn = today });

        var error = await Assert.ThrowsAsync<FinanceOperationException>(() => ActAsync(db, fine, HseFineAction.Reverse,
            new() { CollectionId = fine.Events.Single().Id, Reason = "Wrong date", BookedOn = today.AddDays(-1) }));

        Assert.Equal("CASH_REVERSAL_DATE_INVALID", error.Code);
    }

    [Theory]
    [InlineData(HseViolationStatus.Confirmed, HseFineStatus.Disputed, false)]
    [InlineData(HseViolationStatus.Cancelled, HseFineStatus.Approved, false)]
    [InlineData(HseViolationStatus.Closed, HseFineStatus.Approved, true)]
    public async Task ReversalRequiresAnActiveViolationAndAnUndisputedFine(
        HseViolationStatus violationStatus,
        HseFineStatus fineStatus,
        bool archived)
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = await SavedFineAsync(db);
        await ActAsync(db, fine, HseFineAction.Collect, new() { DocumentId = 5, Amount = 100 });
        fine.Status = fineStatus;
        fine.HseViolation.Status = violationStatus;
        if (archived) fine.HseViolation.ArchivedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var request = new HseFineActionRequest { CollectionId = fine.Events.Single().Id, Reason = "Wrong receipt" };
        Task Reverse() => ActAsync(db, fine, HseFineAction.Reverse, request);
        if (archived)
        {
            var error = await Assert.ThrowsAsync<RecordArchiveException>(Reverse);
            Assert.Equal(RecordArchiving.ArchivedCode, error.Code);
        }
        else
        {
            var error = await Assert.ThrowsAsync<HseViolationOperationException>(Reverse);
            Assert.Equal("HSE_FINE_STATE", error.Code);
        }
        Assert.Single(fine.Events);
        Assert.Equal(100m, HseFineLedger.Received(fine));
    }

    [Theory]
    [InlineData(PaymentRequestStatus.ReadyForApproval)]
    [InlineData(PaymentRequestStatus.Approved)]
    [InlineData(PaymentRequestStatus.Paid)]
    public async Task NoticeCannotBeReplacedUntilTheAllocationIsSuperseded(PaymentRequestStatus status)
    {
        using var db = DbContextFactory.CreateVersioned();
        var fine = await SavedFineAsync(db);
        var payment = Payment(40);
        payment.Status = status;
        fine.Events.Add(new HseFineEvent
        {
            Action = HseFineAction.Allocate,
            PaymentRequest = payment,
            RevisionNumber = payment.RevisionNumber,
            Amount = 40,
        });
        await db.SaveChangesAsync();
        var today = await DisplaySettings.TodayAsync(db, default);
        var notice = new HseFineActionRequest
        {
            DocumentId = 5,
            NotifiedOn = today,
            ReplyDueOn = today.AddDays(2),
            Reason = "Wrong deadline",
        };

        var locked = await Assert.ThrowsAsync<HseViolationOperationException>(() =>
            ActAsync(db, fine, HseFineAction.Notify, notice));
        Assert.Equal("HSE_FINE_NOTICE_LOCKED", locked.Code);
        Assert.Equal(10L, fine.ConsentDocumentId);

        payment.RevisionNumber++;
        await db.SaveChangesAsync();
        notice.Reason = " ";
        var missing = await Assert.ThrowsAsync<HseViolationOperationException>(() =>
            ActAsync(db, fine, HseFineAction.Notify, notice));
        Assert.Equal("HSE_FINE_REASON", missing.Code);
        notice.Reason = "Wrong deadline";
        var result = await ActAsync(db, fine, HseFineAction.Notify, notice);
        Assert.Null(result!.ConsentDocumentId);
        Assert.False(result.Eligible);
        Assert.Equal(notice.ReplyDueOn, result.ReplyDueOn);
    }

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

        db.PaymentRequests.Add(payment);
        await db.SaveChangesAsync();
        preview.Id = payment.Id;
        preview.RevisionNumber = payment.RevisionNumber;
        await HseFineLedger.AttachRefundsAsync(db, [preview], default);
        Assert.Equal(60m, preview.FineRefund);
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

        var preview = new PaymentRequestResponse
        {
            ContractId = payment.ContractId,
            VendorId = payment.VendorId,
            InvoiceAmount = 104_259m,
            Currency = payment.Currency,
            Status = nameof(PaymentRequestStatus.UnderValidation),
        };
        await HseFineLedger.AttachDueAsync(db, [preview], default);
        Assert.Equal(104_000m, preview.EligibleFineAmount);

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
