using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>The cost plan screen (#951, 006-procurement-boq FR-066 to FR-071).</summary>
public sealed class CostPlanServiceTests
{
    private const int Buyer = 3;
    private const int Manager = 5;

    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IProjectProfitService> _costs = new();
    private readonly OperationalProject _project;

    public CostPlanServiceTests()
    {
        _permissions.Setup(x => x.HasAsync(Manager, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _project = new OperationalProject
        {
            Code = "PJ-A",
            Name = "Nhà xưởng",
            Customer = new Customer { Name = "Công ty Tân Phúc" },
        };
        _db.ProjectBoqRevisions.Add(new ProjectBoqRevision
        {
            OperationalProject = _project,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = new DateTime(2026, 6, 1),
            Lines = [BoqLine("STEEL", 100m), BoqLine("EMPTY", 0m)],
        });
        _db.SaveChanges();
    }

    private static ProjectBoqLine BoqLine(string code, decimal quantity) => new()
    {
        ItemCode = code,
        Description = code,
        Unit = "kg",
        SheetName = "Kết cấu",
        ApprovedQuantity = quantity,
    };

    private static ProjectCostLine Line(string code, decimal current, decimal bought, decimal? amount = 1_000_000m,
        decimal projected = 0m, bool inBoq = true, bool partial = false, params ContractType[] suppliers) =>
        new(code, code, "kg", inBoq, amount, amount, null, 0m, 0m, 0m, projected, default, partial)
        {
            OriginalQuantity = current,
            CurrentQuantity = current,
            BoughtQuantity = bought,
            Sources = suppliers.Select((type, i) =>
                new CostSource(i + 1, $"HD-{i + 1}", "Thép Việt", type, true, bought, 0m)).ToList(),
        };

    private Task<CostPlanReport> PlanAsync(int userId, params ProjectCostLine[] lines) =>
        PlanAsync(userId, true, lines);

    private Task<CostPlanReport> PlanAsync(int userId, bool hasBoq) => PlanAsync(userId, hasBoq, []);

    private async Task<CostPlanReport> PlanAsync(int userId, bool hasBoq, ProjectCostLine[] lines)
    {
        var totals = new ProjectCostTotals(1m, 1m, 0m, 0m, 0m, 1m, 0m, 0, 0, 0);
        _costs.Setup(x => x.CostAsync(_project.Id, _project.Code, _project.Name, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProjectCostReport(_project.Id, _project.Code, _project.Name, hasBoq, totals,
                lines.ToList(), [new UnallocatedCommitment(9, "HD-9", "Thép Việt", false, 5m)], 25_000m));
        return (await new CostPlanService(_db, _permissions.Object, _costs.Object)
            .GetAsync(_project.Id, userId, default))!;
    }

    [Fact]
    public async Task OverPlan_ComparesUnroundedQuantitiesAndPlansCutToZero()
    {
        var plan = await PlanAsync(Buyer,
            Line("JUST-OVER", 100_000m, 100_040m), Line("EXACT", 100m, 100m), Line("CUT", 0m, 5m),
            Line("UNPLANNED", 0m, 1m, amount: null, inBoq: false));

        Assert.Equal(new[] { "CUT", "JUST-OVER", "UNPLANNED" },
            plan.Lines.Where(x => x.OverPlan).Select(x => x.ItemCode).Order());
        Assert.Equal(CostPlanLineKinds.Outside, plan.Lines.Single(x => x.ItemCode == "UNPLANNED").Kind);
    }

    [Fact]
    public async Task Kind_SeparatesVariationItemsFromBoqLinesWithoutQuantity()
    {
        var plan = await PlanAsync(Buyer, Line("EMPTY", 0m, 0m), Line("ADDED", 0m, 0m));

        Assert.Equal(CostPlanLineKinds.Boq, plan.Lines.Single(x => x.ItemCode == "EMPTY").Kind);
        Assert.Equal(CostPlanLineKinds.Variation, plan.Lines.Single(x => x.ItemCode == "ADDED").Kind);
    }

    [Fact]
    public async Task Money_AndContracts_NeedTheirOwnRights()
    {
        var line = Line("STEEL", 100m, 10m, projected: 2_000_000m);

        var hidden = await PlanAsync(Buyer, line);
        var shown = await PlanAsync(Manager, line);

        // The projected cost is over the amount, but without the right the warning follows quantities only.
        Assert.Null(hidden.ProjectedAmount);
        Assert.Null(hidden.Lines.Single().ProjectedAmount);
        Assert.False(hidden.Lines.Single().OverPlan);
        Assert.Null(hidden.Lines.Single().Contracts);
        var unallocated = hidden.Unallocated.Single();
        Assert.Null(unallocated.ContractId);
        Assert.Null(unallocated.ContractNumber);
        Assert.Null(unallocated.Counterparty);
        Assert.Null(unallocated.Amount);
        Assert.True(shown.Lines.Single().OverPlan);
        Assert.Equal(2_000_000m, shown.Lines.Single().ProjectedAmount);
        Assert.Equal("HD-9", shown.Unallocated.Single().ContractNumber);
    }

    [Fact]
    public async Task PartlyPricedItem_IsNotComparedByMoney()
    {
        var plan = await PlanAsync(Manager, Line("STEEL", 100m, 10m, projected: 2_000_000m, partial: true));

        var line = plan.Lines.Single();
        Assert.True(line.PartialPrice);
        Assert.False(line.OverPlan);
        Assert.Null(line.UnitPrice);
    }

    [Fact]
    public async Task Percent_IsBoughtAgainstPlan_AndEmptyWithoutAPlan()
    {
        var plan = await PlanAsync(Buyer, Line("STEEL", 100m, 60m), Line("ADDED", 0m, 5m, inBoq: false));

        Assert.Equal(60m, plan.Lines.Single(x => x.ItemCode == "STEEL").Percent);
        Assert.Null(plan.Lines.Single(x => x.ItemCode == "ADDED").Percent);
    }

    [Theory]
    [InlineData(false, false, "NoContract")]
    [InlineData(true, false, "NoApprovedBoq")]
    [InlineData(true, true, "OtherTemplate")]
    public async Task State_NamesWhatIsMissing(bool signed, bool keptFile, string expected)
    {
        if (signed)
            _db.Contracts.Add(new Contract
            {
                ContractNumber = "HD-BAN",
                Customer = _project.Customer,
                OperationalProject = _project,
                Direction = ContractDirection.Upstream,
                Type = ContractType.Construction,
                Status = ContractStatus.Signed,
                Value = 1m,
                Currency = "VND",
            });
        if (keptFile)
            _db.ProjectBoqRevisions.Add(new ProjectBoqRevision
            {
                OperationalProject = _project,
                RevisionNumber = 2,
                Status = ProjectBoqRevisionStatus.Approved,
                TemplateCode = ProjectBoqRevision.KeptFileTemplateCode,
            });
        await _db.SaveChangesAsync();

        var plan = await PlanAsync(Buyer, false);

        Assert.Equal(expected, plan.State);
    }

    [Fact]
    public async Task DiscountLine_IsNotOverPlanWhenNothingWasBought()
    {
        var plan = await PlanAsync(Manager, Line("STEEL", -1m, 0m, amount: -500_000m));

        Assert.False(plan.Lines.Single().OverPlan);
    }

    [Fact]
    public async Task MixedSources_MeansSupplyAndSubcontract()
    {
        var plan = await PlanAsync(Manager,
            Line("BOTH", 100m, 10m, suppliers: [ContractType.Supply, ContractType.Subcontract]),
            Line("ONE", 100m, 10m, suppliers: [ContractType.Supply, ContractType.Unclassified]));

        Assert.Equal("BOTH", Assert.Single(plan.Lines, x => x.MixedSources).ItemCode);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(80, true)]
    public async Task StaleMrBoq_WhenRequestsAreLimitedByOtherQuantities(int planned, bool stale)
    {
        var plan = await PlanAsync(Buyer, Line("STEEL", planned, 0m), Line("EMPTY", 0m, 0m));

        Assert.Equal(stale, plan.StaleMrBoq);
    }
}
