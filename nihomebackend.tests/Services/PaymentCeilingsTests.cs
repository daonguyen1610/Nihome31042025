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
        ConstructionQsAdjustmentKind kind = ConstructionQsAdjustmentKind.Original)
    {
        _db.ConstructionQsBatches.Add(new ConstructionQsBatch
        {
            Id = id,
            Code = $"QS-{id}",
            ContractId = ContractId,
            Direction = ConstructionQsDirection.Downstream,
            Status = ConstructionReviewStatus.CmApproved,
            RecordState = state,
            AdjustmentKind = kind,
            SupersedesBatchId = supersedes,
            CertifiedAmount = certified,
        });
        await _db.SaveChangesAsync();
    }
}
