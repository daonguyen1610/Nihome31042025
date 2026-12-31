using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>007-finance FR-071 and FR-072: which contracts start a voucher, and who sees the budget.</summary>
public sealed class VoucherServiceTests : IDisposable
{
    private const int Accountant = 7;

    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IProjectAccessService> _projects = new();
    private readonly Customer _customer = new() { Name = "Công ty Tân Phúc" };
    private readonly Vendor _vendor = new() { VendorCode = "V-1", CompanyName = "Thép Việt" };
    private readonly OperationalProject _project = new() { Code = "DA-1", Name = "Nhà xưởng" };

    public VoucherServiceTests()
    {
        _db.OperationalProjects.Add(_project);
        _db.SaveChanges();
        _projects.Setup(x => x.GetAccessibleOperationalProjectIdsAsync(Accountant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { _project.Id });
    }

    public void Dispose() => _db.Dispose();

    private VoucherService Service =>
        new(_db, _permissions.Object, _projects.Object, new CashFlowService(_db, _permissions.Object));

    private Contract Purchase(ContractStatus status, int? projectId)
    {
        var contract = new Contract
        {
            ContractNumber = $"HD-{_db.Contracts.Count() + 1}",
            Customer = _customer,
            Vendor = _vendor,
            Direction = ContractDirection.Downstream,
            Status = status,
            Value = 1000,
            Currency = "VND",
            OperationalProjectId = projectId,
        };
        _db.Contracts.Add(contract);
        _db.SaveChanges();
        return contract;
    }

    [Fact]
    public async Task APaymentStartsFromASignedContract_OrALiquidatedOneOwingAfterAReversal()
    {
        var signed = Purchase(ContractStatus.InProgress, _project.Id);
        Purchase(ContractStatus.Draft, _project.Id);
        Purchase(ContractStatus.Liquidated, _project.Id);
        var reversed = Purchase(ContractStatus.Liquidated, _project.Id);
        Purchase(ContractStatus.InProgress, null);
        _db.PaymentRequests.Add(new PaymentRequest
        {
            Code = "DN-1",
            ContractId = reversed.Id,
            Vendor = _vendor,
            InvoiceAmount = 1000,
            Currency = "VND",
            Status = PaymentRequestStatus.Reversed,
        });
        _db.SaveChanges();

        var options = await Service.EntryContractsAsync(ContractDirection.Downstream, Accountant, default);

        Assert.Equal([signed.Id, reversed.Id], options.Select(x => x.ContractId));
    }

    [Fact]
    public async Task AReceiptPickerUsesTheWriteScopeForOtherOwnersAndTheCallersOwnContracts()
    {
        _project.ProjectManagerUserId = Accountant;
        var linked = Purchase(ContractStatus.InProgress, _project.Id);
        var outside = Purchase(ContractStatus.InProgress, null);
        var owned = Purchase(ContractStatus.InProgress, null);
        foreach (var contract in new[] { linked, outside, owned })
        {
            contract.Direction = ContractDirection.Upstream;
            contract.OwnerUserId = contract == owned ? Accountant : 99;
        }
        _db.SaveChanges();
        var access = new ProjectAccessService(_db, _permissions.Object);
        var service = new VoucherService(_db, _permissions.Object, access, new CashFlowService(_db, _permissions.Object));

        var options = await service.EntryContractsAsync(ContractDirection.Upstream, Accountant, default);
        Assert.Equal([linked.Id], options.Select(option => option.ContractId));

        _permissions.Setup(x => x.HasAsync(Accountant, "crm.contracts.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        options = await service.EntryContractsAsync(ContractDirection.Upstream, Accountant, default);
        Assert.Equal([linked.Id, owned.Id], options.Select(option => option.ContractId));
    }

    [Fact]
    public async Task BudgetPosition_SaysWhyThereAreNoFigures()
    {
        var unlinked = Purchase(ContractStatus.InProgress, null);
        var linked = Purchase(ContractStatus.InProgress, _project.Id);
        var profit = new ProjectProfitService(_db, _permissions.Object, Mock.Of<IBoqComparisonService>());

        var none = await profit.BudgetPositionAsync(unlinked.Id, Accountant, default);
        var forbidden = await profit.BudgetPositionAsync(linked.Id, Accountant, default);

        Assert.Equal(BudgetPositionResponse.NotLinked, none!.State);
        Assert.Equal(BudgetPositionResponse.NoPermission, forbidden!.State);
        Assert.Empty(forbidden.Rows);
        Assert.Null(await profit.BudgetPositionAsync(999, Accountant, default));
    }
}
