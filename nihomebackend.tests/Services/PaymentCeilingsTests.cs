using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>#743: the ceilings of payment requests on a purchase contract (007-finance FR-035, FR-036, FR-039).</summary>
public sealed class PaymentCeilingsTests : IDisposable
{
    private const int ContractId = 1;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private int _nextId;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task OneDongOverTheContract_IsRefused_AndAnApprovedAppendixOpensIt()
    {
        await SeedContractAsync(1_000_000_000m);
        await AddRequestAsync(700_000_000m, PaymentRequestStatus.Paid);
        var request = await AddRequestAsync(300_000_001m, PaymentRequestStatus.UnderValidation);

        Assert.Equal("PAYMENT_OVER_CONTRACT", await RefusalAsync(request));

        _db.ContractAppendices.Add(new ContractAppendix
        {
            ContractId = ContractId,
            ValueDelta = 1m,
            Status = ContractAppendixStatus.Approved,
        });
        await _db.SaveChangesAsync();
        Assert.Null(await RefusalAsync(request));
    }

    [Fact]
    public async Task ALowerSettlement_BecomesTheCeiling()
    {
        await SeedContractAsync(1000m, settlement: 800m);
        var request = await AddRequestAsync(801m, PaymentRequestStatus.UnderValidation);

        Assert.Equal("PAYMENT_OVER_SETTLEMENT", await RefusalAsync(request));
    }

    [Fact]
    public async Task AmountsInTheContractCurrency_AreNotConverted()
    {
        await SeedContractAsync(100m, currency: "USD");
        await AddRequestAsync(33.33m, PaymentRequestStatus.Paid, currency: "USD");
        await AddRequestAsync(33.33m, PaymentRequestStatus.Approved, currency: "USD");
        var request = await AddRequestAsync(33.34m, PaymentRequestStatus.UnderValidation, currency: "USD");

        Assert.Null(await RefusalAsync(request));
    }

    [Fact]
    public async Task RequestsOnAReplacedQs_ShareTheCertifiedAmountOfTheReplacement()
    {
        await SeedContractAsync(10_000m);
        await AddQsAsync(1, 100m, ConstructionQsRecordState.Superseded);
        await AddQsAsync(2, 120m, supersedes: 1);
        await AddRequestAsync(100m, PaymentRequestStatus.Paid, qs: 1);
        var request = await AddRequestAsync(21m, PaymentRequestStatus.UnderValidation, qs: 2);

        Assert.Equal("PAYMENT_OVER_QS", await RefusalAsync(request));
        request.InvoiceAmount = 20m;
        Assert.Null(await RefusalAsync(request));
    }

    [Fact]
    public async Task MoneyPaidOnAReversedQs_StillCountsAgainstTheContractsQsTotal()
    {
        await SeedContractAsync(10_000m);
        await AddQsAsync(1, 100m, ConstructionQsRecordState.Reversed);
        await AddQsAsync(2, 100m, kind: ConstructionQsAdjustmentKind.Reversal);
        await AddQsAsync(3, 150m);
        await AddRequestAsync(100m, PaymentRequestStatus.Paid, qs: 1);
        var request = await AddRequestAsync(51m, PaymentRequestStatus.UnderValidation, qs: 3);

        Assert.Equal("PAYMENT_OVER_QS_CONTRACT", await RefusalAsync(request));
    }

    [Theory]
    [InlineData(ContractAppendixStatus.Draft)]
    [InlineData(ContractAppendixStatus.Submitted)]
    [InlineData(ContractAppendixStatus.Rejected)]
    public async Task AnAppendixNotApproved_DoesNotRaiseTheCeiling(ContractAppendixStatus status)
    {
        await SeedContractAsync(1000m);
        _db.ContractAppendices.Add(new ContractAppendix { ContractId = ContractId, ValueDelta = 500m, Status = status });
        var request = await AddRequestAsync(1001m, PaymentRequestStatus.UnderValidation);

        Assert.Equal("PAYMENT_OVER_CONTRACT", await RefusalAsync(request));
    }

    [Fact]
    public async Task APaymentOnAQsOverTheContract_NamesTheLinesOverIt()
    {
        await SeedContractAsync(1000m);
        _db.ProjectBoqLines.Add(new ProjectBoqLine { Id = 1, ItemCode = "BT-01", Unit = "m3" });
        _db.ContractLines.Add(new ContractLine { ContractId = ContractId, ProjectBoqLineId = 1, Quantity = 10m });
        await AddQsAsync(1, 800m, lines: Concrete(8m));
        await AddQsAsync(2, 700m, lines: Concrete(7m));
        var request = await AddRequestAsync(1001m, PaymentRequestStatus.UnderValidation, qs: 2);

        var refused = await Assert.ThrowsAsync<FinanceOperationException>(() =>
            PaymentCeilings.EnsureAsync(_db, request, PaymentCeilings.CountedAtValidation, default));

        Assert.Equal("PAYMENT_OVER_CONTRACT_QS", refused.Code);
        Assert.Equal("BT-01 5 m3 = 500 VND", refused.Values!["lines"]);
    }

    [Fact]
    public async Task APaymentOnAQs_WithoutContractLines_NamesTheExcessAmount()
    {
        await SeedContractAsync(1000m);
        await AddQsAsync(1, 1500m, lines: Concrete(15m));
        var request = await AddRequestAsync(1001m, PaymentRequestStatus.UnderValidation, qs: 1);

        var refused = await Assert.ThrowsAsync<FinanceOperationException>(() =>
            PaymentCeilings.EnsureAsync(_db, request, PaymentCeilings.CountedAtValidation, default));

        Assert.Equal("500 VND", refused.Values!["lines"]);
    }

    [Fact]
    public async Task AReplacedQs_IsNotCountedAgainstTheContractTwice()
    {
        await SeedContractAsync(1000m);
        await AddQsAsync(1, 900m);
        var replacement = new ConstructionQsBatch
        {
            Id = 2,
            ContractId = ContractId,
            Direction = ConstructionQsDirection.Downstream,
            SupersedesBatchId = 1,
            CertifiedAmount = 1000m,
        };

        var check = await PaymentCeilings.QsContractExcessAsync(_db, [ContractId], default);

        Assert.Null(check(replacement));
        replacement.CertifiedAmount = 1001m;
        Assert.Equal(1m, check(replacement)!.Amount);
    }

    [Fact]
    public async Task AContractAlreadyPaidOverItsValue_RefusesMoreAndKeepsThePaidOnes()
    {
        await SeedContractAsync(1000m);
        var paid = await AddRequestAsync(1200m, PaymentRequestStatus.Paid);
        var request = await AddRequestAsync(1m, PaymentRequestStatus.UnderValidation);

        Assert.Equal("PAYMENT_OVER_CONTRACT", await RefusalAsync(request));
        Assert.Equal(PaymentRequestStatus.Paid, paid.Status);
    }

    [Fact]
    public async Task ALowerSettlement_MarksTheQsExcessAsOneNoAppendixCanLift()
    {
        await SeedContractAsync(1000m, settlement: 900m);
        await AddQsAsync(1, 950m);
        var batch = await _db.ConstructionQsBatches.FindAsync(1);

        var excess = (await PaymentCeilings.QsContractExcessAsync(_db, [ContractId], default))(batch!);

        Assert.Equal(50m, excess!.Amount);
        Assert.True(excess.Settled);
    }

    [Fact]
    public async Task ASettlementAboveTheContractValue_DoesNotRaiseTheCeiling()
    {
        await SeedContractAsync(1000m, settlement: 2000m);
        var request = await AddRequestAsync(1001m, PaymentRequestStatus.UnderValidation);

        Assert.Equal("PAYMENT_OVER_CONTRACT", await RefusalAsync(request));
    }

    [Theory]
    [InlineData(PaymentRequestStatus.Draft)]
    [InlineData(PaymentRequestStatus.UnderValidation)]
    [InlineData(PaymentRequestStatus.Rejected)]
    [InlineData(PaymentRequestStatus.Cancelled)]
    public async Task ARequestNotYetAccepted_UsesNoneOfTheCeiling(PaymentRequestStatus status)
    {
        await SeedContractAsync(1000m);
        await AddRequestAsync(900m, status);
        var request = await AddRequestAsync(1000m, PaymentRequestStatus.UnderValidation);

        Assert.Null(await RefusalAsync(request));
    }

    [Fact]
    public async Task ApprovalCountsApprovedAndPaid_PaymentCountsPaidOnly()
    {
        await SeedContractAsync(1000m);
        await AddRequestAsync(600m, PaymentRequestStatus.ReadyForApproval);
        var approved = await AddRequestAsync(600m, PaymentRequestStatus.Approved);
        var request = await AddRequestAsync(500m, PaymentRequestStatus.ReadyForApproval);

        await Assert.ThrowsAsync<FinanceOperationException>(() =>
            PaymentCeilings.EnsureAsync(_db, request, PaymentCeilings.CountedAtApproval, default));
        await PaymentCeilings.EnsureAsync(_db, request, PaymentCeilings.CountedAtPayment, default);
        Assert.Equal(PaymentRequestStatus.Approved, approved.Status);
    }

    [Fact]
    public async Task AmountsInTwoCurrencies_AreComparedInVnd()
    {
        await SeedContractAsync(100m, currency: "USD");
        var request = await AddRequestAsync(1_000_000_000m, PaymentRequestStatus.UnderValidation);

        var refused = await Assert.ThrowsAsync<FinanceOperationException>(() =>
            PaymentCeilings.EnsureAsync(_db, request, PaymentCeilings.CountedAtValidation, default));

        Assert.Equal("VND", refused.Values!["currency"]);
    }

    [Fact]
    public async Task APendingReplacementQs_LeavesTheCertifiedAmountOfTheChain()
    {
        await SeedContractAsync(10_000m);
        await AddQsAsync(1, 100m);
        await AddQsAsync(2, 500m, supersedes: 1, status: ConstructionReviewStatus.PendingCmReview);
        var request = await AddRequestAsync(101m, PaymentRequestStatus.UnderValidation, qs: 1);

        Assert.Equal("PAYMENT_OVER_QS", await RefusalAsync(request));
    }

    [Theory]
    [InlineData(ConstructionQsAdjustmentKind.Original, true)]
    [InlineData(ConstructionQsAdjustmentKind.Reversal, false)]
    public async Task APayment_CanLinkAnApprovedQs_ButNotAReversal(ConstructionQsAdjustmentKind kind, bool allowed)
    {
        await SeedContractAsync(1000m);
        await AddQsAsync(1, 100m, kind: kind);
        var batch = await _db.ConstructionQsBatches.FindAsync(1);
        batch!.IsActiveLineage = true;
        batch.OperationalProjectId = 3;
        (await _db.Contracts.FindAsync(ContractId))!.OperationalProjectId = 3;
        await _db.SaveChangesAsync();

        Assert.Equal(allowed, await FinanceService.IsPaymentQsValidAsync(_db, 1, ContractId, default));
    }

    [Fact]
    public async Task AnApprovedAppendix_ClearsTheQsWarning()
    {
        await SeedContractAsync(1000m);
        await AddQsAsync(1, 1200m);
        _db.ContractAppendices.Add(new ContractAppendix
        {
            ContractId = ContractId,
            ValueDelta = 200m,
            Status = ContractAppendixStatus.Approved,
        });
        await _db.SaveChangesAsync();
        var batch = await _db.ConstructionQsBatches.FindAsync(1);

        Assert.Null((await PaymentCeilings.QsContractExcessAsync(_db, [ContractId], default))(batch!));
    }

    [Theory]
    [InlineData(ConstructionQsDirection.Upstream, ConstructionQsAdjustmentKind.Original,
        ConstructionReviewStatus.PendingCmReview, ConstructionQsRecordState.Active)]
    [InlineData(ConstructionQsDirection.Downstream, ConstructionQsAdjustmentKind.Reversal,
        ConstructionReviewStatus.PendingCmReview, ConstructionQsRecordState.Active)]
    [InlineData(ConstructionQsDirection.Downstream, ConstructionQsAdjustmentKind.Original,
        ConstructionReviewStatus.CmRejected, ConstructionQsRecordState.Active)]
    [InlineData(ConstructionQsDirection.Downstream, ConstructionQsAdjustmentKind.Original,
        ConstructionReviewStatus.CmApproved, ConstructionQsRecordState.Superseded)]
    public async Task NoQsWarning_ForABatchThatDoesNotCountAgainstThePurchaseContract(ConstructionQsDirection direction,
        ConstructionQsAdjustmentKind kind, ConstructionReviewStatus status, ConstructionQsRecordState state)
    {
        await SeedContractAsync(1000m);
        var batch = new ConstructionQsBatch
        {
            Id = 1,
            ContractId = ContractId,
            Direction = direction,
            AdjustmentKind = kind,
            Status = status,
            RecordState = state,
            CertifiedAmount = 2000m,
        };

        Assert.Null((await PaymentCeilings.QsContractExcessAsync(_db, [ContractId], default))(batch));
    }

    [Fact]
    public async Task LinesMissingFromTheContract_CountInFull_AndTheMessageNamesThreeOfThem()
    {
        await SeedContractAsync(100m);
        _db.ProjectBoqLines.Add(new ProjectBoqLine { Id = 1, ItemCode = "BT-01", Unit = "kg" });
        _db.ContractLines.Add(new ContractLine { ContractId = ContractId, ProjectBoqLineId = 1, Quantity = 10m });
        await AddQsAsync(1, 400m, lines:
        [
            .. new[] { "BT-01", "BT-02", "BT-03", "BT-04" }.Select(code =>
                new ConstructionQsBatchLine { ItemCode = code, Unit = "m3", Quantity = 1m, UnitPrice = 100m }),
        ]);
        var request = await AddRequestAsync(101m, PaymentRequestStatus.UnderValidation, qs: 1);

        var refused = await Assert.ThrowsAsync<FinanceOperationException>(() =>
            PaymentCeilings.EnsureAsync(_db, request, PaymentCeilings.CountedAtValidation, default));

        Assert.Equal("BT-01 1 m3 = 100 VND; BT-02 1 m3 = 100 VND; BT-03 1 m3 = 100 VND", refused.Values!["lines"]);
    }

    [Fact]
    public async Task APaymentOnAQsWithinTheContract_KeepsTheContractRefusal()
    {
        await SeedContractAsync(1000m);
        await AddQsAsync(1, 500m);
        await AddRequestAsync(900m, PaymentRequestStatus.Paid);
        var request = await AddRequestAsync(200m, PaymentRequestStatus.UnderValidation, qs: 1);

        Assert.Equal("PAYMENT_OVER_CONTRACT", await RefusalAsync(request));
    }

    private static List<ConstructionQsBatchLine> Concrete(decimal quantity) =>
        [new() { ItemCode = "bt-01 ", Unit = "M3", Quantity = quantity, UnitPrice = 100m }];

    private async Task<string?> RefusalAsync(PaymentRequest request)
    {
        try
        {
            await PaymentCeilings.EnsureAsync(_db, request, PaymentCeilings.CountedAtValidation, default);
            return null;
        }
        catch (FinanceOperationException refused)
        {
            return refused.Code;
        }
    }

    private async Task SeedContractAsync(decimal value, decimal? settlement = null, string currency = "VND")
    {
        _db.Contracts.Add(new Contract
        {
            Id = ContractId,
            ContractNumber = "HD-1",
            Direction = ContractDirection.Downstream,
            Value = value,
            SettlementValue = settlement,
            Currency = currency,
        });
        await _db.SaveChangesAsync();
    }

    private async Task<PaymentRequest> AddRequestAsync(
        decimal amount, PaymentRequestStatus status, string currency = "VND", int? qs = null)
    {
        var id = ++_nextId;
        var request = new PaymentRequest
        {
            Id = id,
            Code = $"PAY-{id}",
            ContractId = ContractId,
            SupplierInvoiceNumber = $"INV-{id}",
            InvoiceAmount = amount,
            Currency = currency,
            Status = status,
            ConstructionQsBatchId = qs,
        };
        _db.PaymentRequests.Add(request);
        await _db.SaveChangesAsync();
        return request;
    }

    private async Task AddQsAsync(int id, decimal certified,
        ConstructionQsRecordState state = ConstructionQsRecordState.Active, int? supersedes = null,
        ConstructionQsAdjustmentKind kind = ConstructionQsAdjustmentKind.Original,
        List<ConstructionQsBatchLine>? lines = null,
        ConstructionReviewStatus status = ConstructionReviewStatus.CmApproved)
    {
        _db.ConstructionQsBatches.Add(new ConstructionQsBatch
        {
            Id = id,
            Code = $"QS-{id}",
            ContractId = ContractId,
            Direction = ConstructionQsDirection.Downstream,
            Status = status,
            RecordState = state,
            AdjustmentKind = kind,
            SupersedesBatchId = supersedes,
            CertifiedAmount = certified,
            Lines = lines ?? [],
        });
        await _db.SaveChangesAsync();
    }
}
