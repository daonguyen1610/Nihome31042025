using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>007-finance FR-066 and FR-067: the company figures behind the finance overview.</summary>
public sealed class FinanceOverviewServiceTests : IDisposable
{
    private const int Accountant = 7;
    private const int DesignManager = 8;

    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Customer _customer = new() { Name = "Công ty Tân Phúc" };
    private readonly Vendor _vendor = new() { VendorCode = "V-1", CompanyName = "Thép Việt" };

    public FinanceOverviewServiceTests()
    {
        _permissions.Setup(x => x.HasAsync(Accountant, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        // Sees every downstream contract of a project, but not every project.
        _permissions.Setup(x => x.HasAsync(DesignManager, "crm.contracts.view.downstream.all",
            It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    public void Dispose() => _db.Dispose();

    private FinanceOverviewService Service =>
        new(_db, _permissions.Object, new CashFlowService(_db, _permissions.Object));

    private Contract Contract(ContractDirection direction, decimal value, decimal appendix = 0,
        ContractStatus status = ContractStatus.InProgress)
    {
        var contract = new Contract
        {
            ContractNumber = $"HD-{_db.Contracts.Count() + 1}",
            Customer = _customer,
            Vendor = direction == ContractDirection.Downstream ? _vendor : null,
            Direction = direction,
            Status = status,
            Value = value,
            Currency = "VND",
        };
        _db.Contracts.Add(contract);
        _db.SaveChanges();
        if (appendix != 0)
        {
            _db.ContractAppendices.Add(new ContractAppendix
                { ContractId = contract.Id, ValueDelta = appendix, Status = ContractAppendixStatus.Approved });
            _db.ContractAppendices.Add(new ContractAppendix
                { ContractId = contract.Id, ValueDelta = 50, Status = ContractAppendixStatus.Draft });
            _db.SaveChanges();
        }
        return contract;
    }

    private PaymentRequest Request(Contract contract, decimal amount, PaymentRequestStatus status, decimal fine = 0)
    {
        var request = new PaymentRequest
        {
            Code = $"DN-{_db.PaymentRequests.Count() + 1}",
            ContractId = contract.Id,
            Vendor = _vendor,
            InvoiceAmount = amount,
            FineDeduction = fine,
            Currency = "VND",
            Status = status,
        };
        _db.PaymentRequests.Add(request);
        _db.SaveChanges();
        return request;
    }

    private async Task<NihomeBackend.Models.DTOs.Responses.FinanceContractRow> Row(Contract contract) =>
        (await Service.ContractsAsync(Accountant, default))!.Directions
        .SelectMany(x => x.Rows).Single(x => x.ContractId == contract.Id);

    [Fact]
    public async Task Payable_IsCeilingLessPaid_AndAReversalBringsItBack()
    {
        var contract = Contract(ContractDirection.Downstream, 1000, appendix: 200);
        var paid = Request(contract, 300, PaymentRequestStatus.Paid);
        Request(contract, 120, PaymentRequestStatus.Approved, fine: 20);
        Request(contract, 80, PaymentRequestStatus.Draft);

        var row = await Row(contract);
        Assert.Equal(1200, row.SignedValueVnd);
        Assert.Equal(900, row.RemainingVnd);
        Assert.Equal(100, row.PendingApprovedVnd);
        Assert.Equal(0, row.PendingReadyVnd);

        paid.Status = PaymentRequestStatus.Reversed;
        _db.SaveChanges();
        Assert.Equal(1200, (await Row(contract)).RemainingVnd);
    }

    [Fact]
    public async Task Receivable_CountsAnAppendixTheScheduleDoesNotAskForYet()
    {
        var contract = Contract(ContractDirection.Upstream, 1000, appendix: 200);
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
            { ContractId = contract.Id, Order = 1, Name = "Đợt 1", PercentValue = 100 });
        _db.SaveChanges();

        var row = await Row(contract);

        Assert.Equal(1200, row.RemainingVnd);
        Assert.Equal(200, row.NotScheduledVnd);
    }

    [Fact]
    public async Task Payable_UsesALowerSettlementValue()
    {
        var contract = Contract(ContractDirection.Downstream, 1000);
        contract.SettlementValue = 800;
        _db.SaveChanges();

        Assert.Equal(800, (await Row(contract)).RemainingVnd);
    }

    [Fact]
    public async Task Liquidated_OwesOnlyAfterAReversal()
    {
        var contract = Contract(ContractDirection.Downstream, 1000, status: ContractStatus.Liquidated);
        Assert.Null((await Row(contract)).RemainingVnd);

        Request(contract, 1000, PaymentRequestStatus.Reversed);
        var row = await Row(contract);

        Assert.Equal(1000, row.RemainingVnd);
        Assert.True(row.LiquidatedWithMoney);
    }

    [Fact]
    public async Task UnsignedContracts_CarryNoValue()
    {
        var contract = Contract(ContractDirection.Upstream, 1000, status: ContractStatus.Draft);

        var row = await Row(contract);

        Assert.Null(row.SignedValueVnd);
        Assert.Null(row.RemainingVnd);
    }

    [Fact]
    public async Task ADirectionWithoutEveryProject_IsNotCompanyWide() =>
        Assert.Null(await Service.ContractsAsync(DesignManager, default));
}
