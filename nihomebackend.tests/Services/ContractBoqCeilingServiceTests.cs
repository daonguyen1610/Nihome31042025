using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;
using Xunit;

namespace nihomebackend.tests.Services;

public sealed class BoqCeilingRulesTests
{
    private static BoqCeilingLine Line(decimal quantity, decimal elsewhere, decimal boqQuantity,
        decimal price, decimal? budget) =>
        new("STEEL-01", "Thép", "kg", quantity, elsewhere, boqQuantity, price, budget);

    [Theory]
    [InlineData(100, 100, false)]
    [InlineData(100.01, 100, true)]
    [InlineData(99, 100, false)]
    public void PriceExceeded_ComparesWithBudgetUnitPrice(double negotiated, double budget, bool expected) =>
        Assert.Equal(expected, BoqCeilingRules.PriceExceeded(Line(1, 0, 10, (decimal)negotiated, (decimal)budget)));

    [Fact]
    public void PriceExceeded_IsFalseWhenTheBoqHasNoPrice() =>
        Assert.False(BoqCeilingRules.PriceExceeded(Line(1, 0, 10, 999_999m, null)));

    [Theory]
    [InlineData(6, 4, 10, false)]
    [InlineData(6, 4.5, 10, true)]
    [InlineData(10.5, 0, 10, true)]
    public void QuantityExceeded_AddsWhatOtherContractsHold(double quantity, double elsewhere, double boq, bool expected) =>
        Assert.Equal(expected, BoqCeilingRules.QuantityExceeded(Line((decimal)quantity, (decimal)elsewhere, (decimal)boq, 1, 1)));

    [Fact]
    public void Check_ReturnsNothingWhenWithinBothCeilings() =>
        Assert.Null(BoqCeilingRules.Check(Line(5, 5, 10, 100, 100), [], 0));
}

public sealed class ContractBoqCeilingServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly ContractBoqCeilingService _sut;
    private int _projectId;
    private int _lineR1;
    private int _lineR2;

    public ContractBoqCeilingServiceTests()
    {
        _sut = new ContractBoqCeilingService(_db);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    private void Seed()
    {
        _db.SiteSettings.Add(new SiteSettings());
        _db.Users.Add(new ApplicationUser { Id = 1, PhoneNumber = "0900000001", FullName = "Cung ứng", IsActive = true });
        var project = new OperationalProject { Code = "PJ-CEIL", Name = "Nhà máy Minh Long" };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        _projectId = project.Id;
        _lineR1 = AddRevision(1, DateTime.UtcNow.AddDays(-2), quantity: 10, price: 100);
        _lineR2 = AddRevision(2, DateTime.UtcNow.AddDays(-1), quantity: 15, price: 120);
    }

    private int AddRevision(int number, DateTime approvedAt, decimal quantity, decimal price, string currency = "VND")
    {
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = _projectId,
            RevisionNumber = number,
            Currency = currency,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = approvedAt,
            PreparedByUserId = 1,
            Lines = [new ProjectBoqLine
            {
                ItemCode = "STEEL-01", Description = "Thép D16", Unit = "kg", ApprovedQuantity = quantity,
                BudgetUnitPrice = price, SortOrder = 1,
            }],
        };
        _db.ProjectBoqRevisions.Add(revision);
        _db.SaveChanges();
        return revision.Lines[0].Id;
    }

    private Contract AddContract(string number, int boqLineId, decimal quantity, decimal price,
        ContractStatus status = ContractStatus.Draft, ContractType type = ContractType.Supply,
        ContractDirection direction = ContractDirection.Downstream)
    {
        var contract = new Contract
        {
            ContractNumber = number,
            Direction = direction,
            Type = type,
            Status = status,
            OperationalProjectId = _projectId,
        };
        _db.Contracts.Add(contract);
        _db.SaveChanges();
        _db.ContractLines.Add(new ContractLine
        {
            ContractId = contract.Id,
            ProjectBoqLineId = boqLineId,
            ProcurementOwnerUserId = 1,
            Quantity = quantity,
            NegotiatedUnitPrice = price,
        });
        _db.SaveChanges();
        return contract;
    }

    [Fact]
    public async Task Evaluate_AddsQuantityOfOtherContractsOfTheProject()
    {
        AddContract("HDMV-1", _lineR2, 8, 100);

        var result = await _sut.EvaluateAsync(_projectId, [new(_lineR2, 8, 100)], null, default);

        var violation = Assert.Single(result);
        Assert.True(violation.QuantityExceeded);
        Assert.False(violation.PriceExceeded);
        Assert.Equal(8, violation.CommittedElsewhere);
        Assert.Equal(15, violation.BoqQuantity);
        Assert.Equal(["HDMV-1"], violation.OtherContractNumbers);
    }

    [Fact]
    public async Task Evaluate_AllowsQuantityEqualToTheBoq()
    {
        AddContract("HDMV-1", _lineR2, 7, 100);

        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(_lineR2, 8, 100)], null, default));
    }

    [Fact]
    public async Task Evaluate_IgnoresCancelledContracts()
    {
        AddContract("HDMV-1", _lineR2, 14, 100, ContractStatus.Cancelled);

        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(_lineR2, 15, 100)], null, default));
    }

    [Fact]
    public async Task Evaluate_LeavesOutTheContractBeingChecked()
    {
        var own = AddContract("HDMV-1", _lineR2, 15, 100);

        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(_lineR2, 15, 100)], own.Id, default));
    }

    [Fact]
    public async Task Evaluate_CountsQuantityBoughtAgainstAnOlderRevisionOfTheSameItem()
    {
        AddContract("HDMV-OLD", _lineR1, 8, 100);

        var result = await _sut.EvaluateAsync(_projectId, [new(_lineR2, 8, 100)], null, default);

        Assert.Equal(8, Assert.Single(result).CommittedElsewhere);
    }

    [Fact]
    public async Task Evaluate_JudgesAnOldRevisionLineByTheRevisionInForce()
    {
        // R1 budget price is 100, R2 (current) is 120: a 110 price passes only because R2 applies.
        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(_lineR1, 5, 110)], null, default));
        var result = await _sut.EvaluateAsync(_projectId, [new(_lineR1, 5, 121)], null, default);
        Assert.True(Assert.Single(result).PriceExceeded);
    }

    [Fact]
    public async Task Evaluate_AnItemTheCurrentRevisionDroppedHasNothingLeftToBuy()
    {
        AddRevisionWithLine(3, "CABLE-09", "Cáp điện", quantity: 5, price: 100);

        var result = await _sut.EvaluateAsync(_projectId, [new(_lineR2, 1, 100)], null, default);

        var violation = Assert.Single(result);
        Assert.True(violation.RemovedFromBoq);
        Assert.True(violation.QuantityExceeded);
        Assert.Equal(0, violation.BoqQuantity);
    }

    [Fact]
    public async Task Evaluate_LeavesOutALineWhoseBoqQuantityIsNotPositive()
    {
        AddRevisionWithLine(3, "STEEL-01", "Giảm giá theo công văn", quantity: -1, price: 500);

        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(_lineR2, 1, 999)], null, default));
    }

    [Fact]
    public async Task Evaluate_HasNoCeilingBeforeAnyBoqIsApproved()
    {
        foreach (var revision in _db.ProjectBoqRevisions) revision.Status = ProjectBoqRevisionStatus.Draft;
        _db.SaveChanges();

        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(_lineR2, 999, 999)], null, default));
    }

    [Fact]
    public async Task CheckForSubmit_IsNullBeforeAnyBoqIsApproved()
    {
        var contract = AddContract("HD-NOBOQ", _lineR2, 999, 999);
        foreach (var revision in _db.ProjectBoqRevisions) revision.Status = ProjectBoqRevisionStatus.Draft;
        _db.SaveChanges();

        Assert.Null(await _sut.CheckForSubmitAsync(contract, default));
        Assert.False((await _sut.GetForContractAsync(contract.Id, true, default))!.Applies);
    }

    [Fact]
    public async Task CheckForSubmit_IsNullWhenTheCurrentBoqIsAFileWithoutLines()
    {
        var contract = AddContract("HD-FILEONLY", _lineR2, 999, 999);
        _db.ProjectBoqRevisions.Add(new ProjectBoqRevision
        {
            OperationalProjectId = _projectId,
            RevisionNumber = 3,
            Currency = "VND",
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = 1,
        });
        _db.SaveChanges();

        Assert.Null(await _sut.CheckForSubmitAsync(contract, default));
    }

    [Fact]
    public void DroppedRecordEvent_KeepsWhatTheApproversSaw_AndIsNullWithoutARecord()
    {
        var contract = AddContract("HD-AUDIT", _lineR2, 20, 100);
        Assert.Null(ContractBoqCeilingService.DroppedRecordEvent(contract));

        ContractBoqCeilingService.Record(contract, new BoqCeilingCheck(BoqCeilingMode.Warn, []));
        var evt = ContractBoqCeilingService.DroppedRecordEvent(contract);

        Assert.NotNull(evt);
        Assert.Equal("contract.boq-ceiling-record-dropped", evt!.Action);
        Assert.Equal(contract.Id.ToString(), evt.ResourceId);
    }

    private void AddRevisionWithLine(int number, string itemCode, string description, decimal quantity, decimal price)
    {
        _db.ProjectBoqRevisions.Add(new ProjectBoqRevision
        {
            OperationalProjectId = _projectId,
            RevisionNumber = number,
            Currency = "VND",
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = 1,
            Lines = [new ProjectBoqLine
            {
                ItemCode = itemCode, Description = description, Unit = "kg", ApprovedQuantity = quantity,
                BudgetUnitPrice = price, SortOrder = 1,
            }],
        });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Evaluate_IgnoresContractsOfOtherProjects()
    {
        var other = new OperationalProject { Code = "PJ-OTHER", Name = "Dự án khác" };
        _db.OperationalProjects.Add(other);
        _db.SaveChanges();
        var contract = AddContract("HDMV-X", _lineR2, 15, 100);
        contract.OperationalProjectId = other.Id;
        _db.SaveChanges();

        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(_lineR2, 15, 100)], null, default));
    }

    [Fact]
    public async Task Evaluate_ConvertsAUsdBudgetToVndWithTheAdminRate()
    {
        var usdLine = AddRevision(3, DateTime.UtcNow, quantity: 10, price: 2, currency: "USD");
        var rate = _db.SiteSettings.Single().UsdVndRate;

        Assert.Empty(await _sut.EvaluateAsync(_projectId, [new(usdLine, 1, 2 * rate)], null, default));
        var result = await _sut.EvaluateAsync(_projectId, [new(usdLine, 1, 2 * rate + 1)], null, default);
        Assert.Equal(2 * rate, Assert.Single(result).BudgetUnitPrice);
    }

    [Fact]
    public async Task CheckForSubmit_SkipsContractsTheCeilingDoesNotCover()
    {
        var upstream = AddContract("HDMR-1", _lineR2, 99, 999, direction: ContractDirection.Upstream);
        var design = AddContract("HDMV-D", _lineR2, 99, 999, type: ContractType.Design);

        Assert.Null(await _sut.CheckForSubmitAsync(upstream, default));
        Assert.Null(await _sut.CheckForSubmitAsync(design, default));
    }

    [Fact]
    public async Task CheckForSubmit_ReadsTheModeAdminChose()
    {
        var contract = AddContract("HDMV-1", _lineR2, 16, 100);

        Assert.False((await _sut.CheckForSubmitAsync(contract, default))!.Blocks);

        _db.SiteSettings.Single().ContractBoqCeilingMode = BoqCeilingMode.Block;
        _db.SaveChanges();
        var blocked = await _sut.CheckForSubmitAsync(contract, default);
        Assert.True(blocked!.Blocks);
    }

    [Fact]
    public async Task CheckForSubmit_DoesNotBlockWithinTheCeiling()
    {
        _db.SiteSettings.Single().ContractBoqCeilingMode = BoqCeilingMode.Block;
        _db.SaveChanges();
        var contract = AddContract("HDMV-1", _lineR2, 15, 120);

        var check = await _sut.CheckForSubmitAsync(contract, default);

        Assert.False(check!.Blocks);
        Assert.Empty(check.Violations);
    }

    [Fact]
    public async Task GetForContract_ShowsTheRecordedCheckOnceTheContractWentToReview()
    {
        var contract = AddContract("HDMV-1", _lineR2, 16, 100);
        var check = await _sut.CheckForSubmitAsync(contract, default);
        ContractBoqCeilingService.Record(contract, check);
        contract.Status = ContractStatus.UnderReview;
        _db.SiteSettings.Single().ContractBoqCeilingMode = BoqCeilingMode.Block;
        _db.ContractLines.Single(l => l.ContractId == contract.Id).Quantity = 1;
        _db.SaveChanges();

        var response = await _sut.GetForContractAsync(contract.Id, true, default);

        Assert.True(response!.Applies);
        Assert.True(response.Recorded);
        Assert.Equal("Warn", response.Mode);
        Assert.Single(response.Violations);
    }

    [Fact]
    public async Task GetForContract_HidesOtherContractNumbersFromAReaderWithoutWiderScope()
    {
        AddContract("HDMV-1", _lineR2, 10, 100);
        var contract = AddContract("HDMV-2", _lineR2, 10, 100);

        var narrow = await _sut.GetForContractAsync(contract.Id, false, default);
        var wide = await _sut.GetForContractAsync(contract.Id, true, default);

        var violation = Assert.Single(narrow!.Violations);
        Assert.Empty(violation.OtherContractNumbers);
        Assert.Equal(1, violation.OtherContractCount);
        Assert.Equal(["HDMV-1"], Assert.Single(wide!.Violations).OtherContractNumbers);
    }

    [Fact]
    public async Task GetForContract_IsHiddenForADraftWithoutLines()
    {
        var empty = new Contract
        {
            ContractNumber = "HDMV-E",
            Direction = ContractDirection.Downstream,
            Type = ContractType.Supply,
            OperationalProjectId = _projectId,
        };
        _db.Contracts.Add(empty);
        _db.SaveChanges();

        Assert.False((await _sut.GetForContractAsync(empty.Id, true, default))!.Applies);
    }
}
