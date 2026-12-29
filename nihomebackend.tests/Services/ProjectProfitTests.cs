using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Project profit and cost against the BOQ (#753, 007-finance FR-054 to FR-059).</summary>
public sealed class ProjectProfitTests
{
    private const int Accountant = 7;
    private const int Manager = 5;

    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Customer _customer = new() { Name = "Công ty Tân Phúc" };
    private readonly Vendor _vendor = new() { VendorCode = "V-1", CompanyName = "Thép Việt" };
    private readonly OperationalProject _project;
    private readonly ProjectBoqLine _concrete = BoqLine("CONCRETE", "m3", 10m, 6_000_000m);
    private readonly ProjectBoqLine _steel = BoqLine("STEEL", "kg", 100m, 25_000m);

    public ProjectProfitTests()
    {
        _permissions.Setup(x => x.HasAsync(Accountant, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _project = new OperationalProject { Code = "PJ-A", Name = "Nhà xưởng", Customer = _customer, ProjectManagerUserId = Manager };
        _db.ProjectBoqRevisions.Add(new ProjectBoqRevision
        {
            OperationalProject = _project,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = new DateTime(2026, 6, 1),
            Lines = [_concrete, _steel],
        });
        _db.SaveChanges();
    }

    private ProjectProfitService Service => new(_db, _permissions.Object, new BoqComparisonService(_db));

    private static ProjectBoqLine BoqLine(string code, string unit, decimal quantity, decimal price) => new()
    {
        ItemCode = code,
        Description = code,
        Unit = unit,
        ApprovedQuantity = quantity,
        BudgetUnitPrice = price,
    };

    private Contract AddContract(string number, ContractDirection direction, ContractType type, decimal value,
        params (ProjectBoqLine Line, decimal Quantity, decimal Price)[] lines)
    {
        var contract = new Contract
        {
            ContractNumber = number,
            Customer = _customer,
            Vendor = direction == ContractDirection.Downstream ? _vendor : null,
            OperationalProject = _project,
            Direction = direction,
            Type = type,
            Status = ContractStatus.InProgress,
            Value = value,
            Currency = "VND",
        };
        _db.Contracts.Add(contract);
        _db.ContractLines.AddRange(lines.Select(x => new ContractLine
        {
            Contract = contract,
            ProjectBoqLine = x.Line,
            Quantity = x.Quantity,
            NegotiatedUnitPrice = x.Price,
        }));
        _db.SaveChanges();
        return contract;
    }

    private void AddBatch(Contract contract, int month, ConstructionReviewStatus status,
        params (string Code, decimal Quantity, decimal Price)[] lines)
    {
        _db.ConstructionQsBatches.Add(new ConstructionQsBatch
        {
            OperationalProjectId = _project.Id,
            Code = $"QS-{contract.ContractNumber}-{month}",
            Direction = contract.Direction == ContractDirection.Upstream
                ? ConstructionQsDirection.Upstream : ConstructionQsDirection.Downstream,
            Status = status,
            ContractId = contract.Id,
            PeriodFrom = new DateTime(2026, month, 1),
            PeriodTo = new DateTime(2026, month, 28),
            IsActiveLineage = true,
            CertifiedAmount = lines.Sum(x => x.Quantity * x.Price),
            Lines = [.. lines.Select(x => new ConstructionQsBatchLine
            {
                ItemCode = x.Code, Description = x.Code, Unit = "m3", Quantity = x.Quantity, UnitPrice = x.Price,
                Amount = x.Quantity * x.Price,
            })],
        });
        _db.SaveChanges();
    }

    private void AddReceipt(int day, ProjectBoqLine line, decimal quantity, Contract? contract)
    {
        var contractLine = contract == null ? null : _db.ContractLines.Single(x => x.ContractId == contract.Id);
        _db.WarehouseReceipts.Add(new WarehouseReceipt
        {
            OperationalProjectId = _project.Id,
            Code = $"WR-{day}",
            Status = WarehouseLedgerStatus.Posted,
            PostedAt = new DateTime(2026, 8, day, 3, 0, 0, DateTimeKind.Utc),
            Lines =
            [
                new WarehouseReceiptLine
                {
                    MaterialRequestLine = new MaterialRequestLine
                    {
                        MaterialRequest = new MaterialRequest { OperationalProjectId = _project.Id, Code = $"MR-{day}" },
                        ProjectBoqLine = line,
                        RequestedQuantity = quantity,
                    },
                    ContractLine = contractLine,
                    ReceivedQuantity = quantity,
                },
            ],
        });
        _db.SaveChanges();
    }

    private void AddIssue(int day, ProjectBoqLine line, decimal quantity)
    {
        _db.WarehouseIssues.Add(new WarehouseIssue
        {
            OperationalProjectId = _project.Id,
            Code = $"WI-{day}",
            Status = WarehouseLedgerStatus.Posted,
            PostedAt = new DateTime(2026, 8, day, 3, 0, 0, DateTimeKind.Utc),
            Lines = [new WarehouseIssueLine { ProjectBoqLine = line, IssuedQuantity = quantity }],
        });
        _db.SaveChanges();
    }

    private void SeedWork()
    {
        var sale = AddContract("HD-BAN", ContractDirection.Upstream, ContractType.Construction, 900_000_000m);
        AddBatch(sale, 8, ConstructionReviewStatus.CmApproved, ("CONCRETE", 10m, 10_000_000m));
        AddBatch(sale, 9, ConstructionReviewStatus.PendingCmReview, ("CONCRETE", 1m, 10_000_000m));
        var subcontract = AddContract("HD-TP", ContractDirection.Downstream, ContractType.Subcontract, 54_000_000m,
            (_concrete, 10m, 5_000_000m));
        // 5,400,000 includes VAT; EXTRA is not on the contract, so only its VAT-inclusive amount is known.
        AddBatch(subcontract, 7, ConstructionReviewStatus.CmApproved, ("CONCRETE", 4m, 5_400_000m), ("EXTRA", 1m, 1_080_000m));
        var first = AddContract("HD-V1", ContractDirection.Downstream, ContractType.Supply, 2_160_000m, (_steel, 100m, 20_000m));
        var second = AddContract("HD-V2", ContractDirection.Downstream, ContractType.Supply, 1_620_000m, (_steel, 50m, 30_000m));
        AddReceipt(3, _steel, 50m, first);
        AddReceipt(4, _steel, 50m, second);
        AddIssue(5, _steel, 60m);
    }

    [Fact]
    public async Task Profit_UsesCertifiedWorkAndIssuedMaterial_BeforeVat()
    {
        SeedWork();

        var report = (await Service.GetAsync(_project.Id, 2026, Accountant, default))!;

        var year = report.Project.Year;
        Assert.Equal(100_000_000m, year.Revenue);
        Assert.Equal(21_080_000m, year.SubcontractCost);
        Assert.Equal(1_080_000m, year.VatInclusiveCost);
        Assert.Equal(1_500_000m, year.MaterialCost);
        Assert.Equal(77_420_000m, year.GrossProfit);
        Assert.Equal(77.42m, year.MarginPercent);
        Assert.Equal(-21_080_000m, report.Months[6].Totals.GrossProfit);
        Assert.Null(report.Months[6].Totals.MarginPercent);
        Assert.False(report.Months[5].Totals.HasDocuments);
        // The subcontract batch shows its firm part and its VAT-inclusive part apart.
        Assert.Equal([CostBasis.Contract, CostBasis.VatInclusive], report.Documents
            .Where(x => x.Kind == ProfitDocumentKind.SubcontractCost).Select(x => x.Basis).Order());
        Assert.Empty(report.Gaps);
    }

    [Fact]
    public async Task Profit_NamesMoneyThatIsNeitherRevenueNorCost()
    {
        AddContract("HD-TK", ContractDirection.Upstream, ContractType.Design, 200_000_000m);
        var subcontract = AddContract("HD-TP", ContractDirection.Downstream, ContractType.Subcontract, 50_000_000m);
        _db.PaymentRequests.Add(new PaymentRequest
        {
            Code = "PAY-1",
            Contract = subcontract,
            Vendor = _vendor,
            SupplierInvoiceNumber = "INV-1",
            InvoiceAmount = 5_000_000m,
            Status = PaymentRequestStatus.Paid,
            PaidAt = new DateTime(2026, 8, 15, 3, 0, 0, DateTimeKind.Utc),
        });
        await _db.SaveChangesAsync();

        var report = (await Service.GetAsync(_project.Id, 2026, Accountant, default))!;

        Assert.False(report.Project.ToDate.HasDocuments);
        Assert.Equal(0m, report.Project.ToDate.Cost);
        Assert.Equal([ProfitGapKind.SaleContractWithoutQs, ProfitGapKind.PaymentWithoutQs], report.Gaps.Select(x => x.Kind));
        Assert.Equal(5_000_000m, report.Gaps[1].AmountVnd);
    }

    [Fact]
    public async Task Cost_ComparesBudgetCommitmentAndActualPerItem()
    {
        SeedWork();
        AddContract("HD-TP2", ContractDirection.Downstream, ContractType.Subcontract, 30_000_000m);

        var report = (await Service.GetCostAsync(_project.Id, Accountant, default))!;

        var concrete = report.Lines.Single(x => x.ItemCode == "CONCRETE");
        Assert.Equal(60_000_000m, concrete.CurrentBudget);
        Assert.Equal(50_000_000m, concrete.Committed);
        Assert.Equal(20_000_000m, concrete.Actual);
        Assert.Equal(50_000_000m, concrete.Projected);
        Assert.Equal(10_000_000m, concrete.Remaining);
        var steel = report.Lines.Single(x => x.ItemCode == "STEEL");
        Assert.Equal(3_500_000m, steel.Committed);
        Assert.Equal(1_500_000m, steel.Actual);
        Assert.Equal(1_000_000m, steel.InStock);
        Assert.Equal(-1_000_000m, steel.Remaining);
        var extra = report.Lines.Single(x => x.ItemCode == "EXTRA");
        Assert.False(extra.InBoq);
        Assert.Equal(CostBasis.VatInclusive, extra.Basis);
        Assert.Null(extra.Remaining);
        Assert.Equal(54_580_000m, report.Totals.Projected);
        Assert.Equal(1, report.Totals.OverBudgetLineCount);
        var unallocated = Assert.Single(report.Unallocated);
        Assert.Equal(("HD-TP2", false, 30_000_000m), (unallocated.ContractNumber, unallocated.HasLines, unallocated.AmountVnd));
    }

    [Fact]
    public async Task Cost_OfASettledContract_IsWhatItDelivered()
    {
        SeedWork();
        _db.Contracts.Single(x => x.ContractNumber == "HD-TP").Status = ContractStatus.Settled;
        await _db.SaveChangesAsync();

        var report = (await Service.GetCostAsync(_project.Id, Accountant, default))!;

        Assert.Equal(20_000_000m, report.Lines.Single(x => x.ItemCode == "CONCRETE").Projected);
    }

    [Fact]
    public async Task Reports_WithoutViewAll_CoverOnlyManagedProjects()
    {
        var other = new OperationalProject { Code = "PJ-B", Name = "Khác", Customer = _customer, ProjectManagerUserId = Accountant };
        _db.OperationalProjects.Add(other);
        await _db.SaveChangesAsync();

        Assert.Equal("PJ-A", Assert.Single(await Service.ListAsync(2026, Manager, default)).ProjectCode);
        Assert.Null(await Service.GetAsync(other.Id, 2026, Manager, default));
        Assert.Null(await Service.GetCostAsync(other.Id, Manager, default));
        Assert.Equal(2, (await Service.ListAsync(2026, Accountant, default)).Count);
    }

    [Fact]
    public void Issues_ArePricedAtTheMovingAverage_AndFlagWeakPrices()
    {
        static StockMove Move(bool receipt, int day, decimal quantity, decimal price, CostBasis basis) =>
            new(receipt, new DateTime(2026, 8, day), "STEEL", "Thép", "kg", quantity, price, basis, null, day, $"W-{day}");

        var issues = ProjectCostMath.CostIssues(
        [
            Move(true, 1, 10m, 100m, CostBasis.Contract),
            Move(false, 2, 5m, 999m, CostBasis.BoqEstimate),
            Move(true, 3, 5m, 200m, CostBasis.BoqEstimate),
            Move(false, 4, 10m, 999m, CostBasis.BoqEstimate),
            Move(false, 5, 1m, 0m, CostBasis.Unpriced),
        ]);

        Assert.Equal([500m, 1_500m, 0m], issues.Select(x => x.Cost));
        Assert.Equal([CostBasis.Contract, CostBasis.BoqEstimate, CostBasis.Unpriced], issues.Select(x => x.Basis));
    }
}
