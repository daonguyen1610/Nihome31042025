using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Gate 7 (#529): the project closes only through the gate, with every condition met and the lessons written.</summary>
public sealed class ProjectCloseGateServiceTests : IDisposable
{
    private const int Creator = 1, Bgd = 2, Pm = 3;
    private const ProjectClosureGateKind Close = ProjectClosureGateKind.ProjectClose;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IOperationalProjectService> _projects = new();
    private readonly ProjectClosureService _sut;
    private OperationalProject _project = null!;
    private DateOnly _today;

    public ProjectCloseGateServiceTests()
    {
        HashSet<(int User, string Code)> grants =
        [
            (Pm, ProjectClosureService.SubmitPermission), (Bgd, ProjectClosureService.ApprovePermission),
            (Creator, ProjectClosureService.ApprovePermission),
            (Pm, "crm.contracts.view"), (Pm, "finance.payments.view"),
        ];
        _permissions.Setup(x => x.HasAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int user, string code, CancellationToken _) => grants.Contains((user, code)));
        _permissions.Setup(x => x.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string code, CancellationToken _) =>
                (IReadOnlySet<int>)ids.Where(id => grants.Contains((id, code))).ToHashSet());
        var access = new Mock<IProjectAccessService>();
        access.Setup(x => x.CanViewOperationalProjectAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        access.Setup(x => x.GetAccessibleOperationalProjectIdsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new HashSet<int> { _project.Id });
        var complaints = new Mock<IProjectComplaintService>();
        complaints.Setup(x => x.CanViewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _projects.Setup(x => x.CompleteAsync(It.IsAny<OperationalProject>(), It.IsAny<CancellationToken>()))
            .Callback((OperationalProject project, CancellationToken _) => project.Status = OperationalProjectStatus.Completed)
            .Returns(Task.CompletedTask);
        _projects.Setup(x => x.CompletionBlockersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _sut = new ProjectClosureService(_db, _permissions.Object, access.Object, _projects.Object,
            ProjectClosureEmailsFactory.Create(_db), HandoverRecordServiceFactory.Create(_db),
            complaints.Object);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_project_with_everything_settled_lists_nothing_missing_and_can_be_submitted()
    {
        var state = await _sut.GetAsync(_project.Id, Close, Pm, default);

        Assert.Empty(state!.Missing);
        Assert.True(state.CanSubmit);
    }

    [Fact]
    public async Task Without_an_approved_gate_6_the_project_cannot_close()
    {
        _db.ProjectClosureGates.RemoveRange(_db.ProjectClosureGates);
        await _db.SaveChangesAsync();

        Assert.Equal([ProjectClosureConditions.GateSixNotApproved], await MissingCodesAsync());
        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", (await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync())).Code);
    }

    [Fact]
    public async Task Open_money_and_complaints_block_the_gate_and_each_has_a_link()
    {
        var contractId = _db.Contracts.Select(x => x.Id).First();
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone { ContractId = contractId, Order = 1, Name = "Đợt 1", Status = PaymentMilestoneStatus.Requested });
        _db.PaymentRequests.Add(new PaymentRequest { Code = "DNTT-01", ContractId = contractId, Status = PaymentRequestStatus.Approved });
        _db.ProjectComplaints.Add(new ProjectComplaint { OperationalProjectId = _project.Id, Number = 1, Status = ComplaintStatus.InProgress });
        await _db.SaveChangesAsync();

        var missing = (await _sut.GetAsync(_project.Id, Close, Pm, default))!.Missing;

        Assert.Equal(
            [ProjectClosureConditions.ReceivableOpen, ProjectClosureConditions.PaymentRequestOpen, ProjectClosureConditions.ComplaintOpen],
            missing.Select(x => x.Code));
        Assert.All(missing, item => Assert.False(string.IsNullOrEmpty(item.LinkUrl)));
        Assert.Contains(missing, x => x.Reference == "KN-01");
    }

    [Fact]
    public async Task A_settled_contract_is_not_enough_and_the_general_contract_line_is_not_repeated()
    {
        _db.Contracts.Single().Status = ContractStatus.Settled;
        await _db.SaveChangesAsync();
        _projects.Setup(x => x.CompletionBlockersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CompletionBlocker(OperationalProjectService.ContractsOpenBlockerCode, "", "/admin/contracts")]);

        Assert.Equal([ProjectClosureConditions.ContractNotLiquidated], await MissingCodesAsync());
    }

    [Fact]
    public async Task An_unpaid_instalment_of_a_purchase_contract_blocks_the_gate()
    {
        var sale = _db.Contracts.Single();
        var purchase = new Contract
        {
            ContractNumber = "HDM-01",
            Direction = ContractDirection.Downstream,
            Type = ContractType.Supply,
            Status = ContractStatus.Liquidated,
            OperationalProjectId = _project.Id,
            CustomerId = sale.CustomerId,
        };
        _db.Contracts.Add(purchase);
        await _db.SaveChangesAsync();
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
        {
            ContractId = purchase.Id,
            Order = 1,
            Name = "Đợt cuối",
            Status = PaymentMilestoneStatus.Pending,
        });
        await _db.SaveChangesAsync();

        Assert.Equal([ProjectClosureConditions.PayableOpen], await MissingCodesAsync());
        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", (await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync())).Code);
    }

    [Fact]
    public async Task A_design_only_project_closes_without_gate_6()
    {
        _db.ProjectClosureGates.RemoveRange(_db.ProjectClosureGates);
        _db.Contracts.Single().Type = ContractType.Design;
        await _db.SaveChangesAsync();

        Assert.Empty(await MissingCodesAsync());
        var gateSix = await _sut.GetAsync(_project.Id, ProjectClosureGateKind.HandoverSettlement, Pm, default);
        Assert.Equal([ProjectClosureConditions.GateSixNotApplicable], gateSix!.Missing.Select(x => x.Code));

        var done = await DecideAsync((await SubmitAsync())!.Pending!, Bgd, approve: true);

        Assert.Equal(nameof(OperationalProjectStatus.Completed), done!.ProjectStatus);
        var checkedItems = JsonNode.Parse(_db.ProjectClosureGates.Single().EvidenceJson)!["approval"]!["checkedItems"]!
            .AsArray().Select(x => x!.GetValue<string>()).ToList();
        Assert.Contains(ProjectClosureConditions.GateSixNotApplicable, checkedItems);
        Assert.DoesNotContain(ProjectClosureConditions.GateSixNotApproved, checkedItems);
        Assert.DoesNotContain(ProjectClosureConditions.WarrantyNotOver, checkedItems);
    }

    [Theory]
    [InlineData("handover", true)]
    [InlineData("acceptance", true)]
    [InlineData("diary", true)]
    [InlineData("startedConstruction", true)]
    [InlineData("readyToStart", false)]
    [InlineData("cancelledHandover", false)]
    [InlineData("submittedAcceptance", false)]
    [InlineData("draftDiary", false)]
    public async Task Removing_the_construction_contract_keeps_gate_6_once_site_work_is_recorded(string record, bool gateSixStays)
    {
        _db.ProjectClosureGates.RemoveRange(_db.ProjectClosureGates);
        var construction = _db.Contracts.Single();
        construction.Status = ContractStatus.Cancelled;
        _db.Contracts.Add(new Contract
        {
            ContractNumber = "HDTK-01",
            Direction = ContractDirection.Upstream,
            Type = ContractType.Design,
            Status = ContractStatus.Liquidated,
            OperationalProjectId = _project.Id,
            CustomerId = construction.CustomerId,
        });
        _db.Add((object)(record switch
        {
            "handover" => new HandoverRecord { OperationalProjectId = _project.Id, Status = HandoverStatus.Draft },
            "cancelledHandover" => new HandoverRecord { OperationalProjectId = _project.Id, Status = HandoverStatus.Cancelled },
            "acceptance" => new AcceptanceRecord { OperationalProjectId = _project.Id, Status = AcceptanceStatus.Approved },
            "submittedAcceptance" => new AcceptanceRecord { OperationalProjectId = _project.Id, Status = AcceptanceStatus.Submitted },
            "startedConstruction" => new ConstructionPreparation { OperationalProjectId = _project.Id, Status = ConstructionPreparationStatus.InConstruction },
            "readyToStart" => new ConstructionPreparation { OperationalProjectId = _project.Id, Status = ConstructionPreparationStatus.ReadyToStart },
            "diary" => new SiteDiary { OperationalProjectId = _project.Id, Status = SiteDiaryStatus.Confirmed },
            _ => new SiteDiary { OperationalProjectId = _project.Id, Status = SiteDiaryStatus.Draft },
        }));
        await _db.SaveChangesAsync();

        var gateSix = await _sut.GetAsync(_project.Id, ProjectClosureGateKind.HandoverSettlement, Pm, default);
        var codes = gateSix!.Missing.Select(x => x.Code).ToList();

        Assert.Equal(!gateSixStays, codes.Contains(ProjectClosureConditions.GateSixNotApplicable));
        Assert.Equal(gateSixStays, codes.Contains(ProjectClosureConditions.ContractMissing));
        Assert.Equal(gateSixStays, (await MissingCodesAsync()).Contains(ProjectClosureConditions.GateSixNotApproved));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_or_a_contract_reopened_after_submitting_blocks_the_approval(bool instalment)
    {
        var sale = _db.Contracts.Single();
        var paid = new ContractPaymentMilestone { ContractId = sale.Id, Order = 1, Name = "Đợt 1", Status = PaymentMilestoneStatus.Paid };
        _db.ContractPaymentMilestones.Add(paid);
        await _db.SaveChangesAsync();
        var pending = (await SubmitAsync())!.Pending!;
        if (instalment)
        {
            paid.Status = PaymentMilestoneStatus.Requested;
        }
        else
        {
            _db.Contracts.Add(new Contract
            {
                ContractNumber = "HDM-02",
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Status = ContractStatus.InProgress,
                OperationalProjectId = _project.Id,
                CustomerId = sale.CustomerId,
            });
        }
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: true));

        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
        Assert.Equal(OperationalProjectStatus.Active, _db.OperationalProjects.Single().Status);
    }

    [Fact]
    public async Task A_project_whose_contracts_are_all_cancelled_still_shows_the_contract_blocker()
    {
        _db.Contracts.Single().Status = ContractStatus.Cancelled;
        await _db.SaveChangesAsync();
        _projects.Setup(x => x.CompletionBlockersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CompletionBlocker(OperationalProjectService.ContractsOpenBlockerCode, "", "/admin/contracts")]);

        Assert.Equal([OperationalProjectService.ContractsOpenBlockerCode], await MissingCodesAsync());
    }

    [Fact]
    public async Task A_warranty_that_has_not_ended_blocks_the_gate()
    {
        _db.ProjectClosureGates.Single().WarrantyEndsOn = _today.AddDays(10);
        await _db.SaveChangesAsync();

        Assert.Equal([ProjectClosureConditions.WarrantyNotOver], await MissingCodesAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")]
    public async Task The_lessons_learned_are_required(string? lessons)
    {
        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(lessons));

        Assert.Equal("CLOSURE_LESSONS_REQUIRED", error.Code);
        Assert.DoesNotContain(_db.ProjectClosureGates, x => x.Gate == Close);
    }

    [Fact]
    public async Task Every_open_item_that_stops_the_project_from_completing_is_listed_with_its_link_and_blocks_the_submit()
    {
        _projects.Setup(x => x.CompletionBlockersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new CompletionBlocker("completionMaterialRequestsOpen", "Dự án còn yêu cầu vật tư chưa hoàn tất.", "/admin/procurement-control"),
                new CompletionBlocker("completionHandoverOpen", "Hồ sơ bàn giao của Dự án chưa hoàn tất.", "/admin/construction/handover"),
            ]);

        var missing = (await _sut.GetAsync(_project.Id, Close, Pm, default))!.Missing;
        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync());

        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
        Assert.Equal(["completionMaterialRequestsOpen", "completionHandoverOpen"], missing.Select(x => x.Code));
        Assert.Equal("/admin/procurement-control", missing[0].LinkUrl);
        Assert.Null(missing[0].Reference);
        Assert.DoesNotContain(_db.ProjectClosureGates, x => x.Gate == Close);
    }

    [Fact]
    public async Task Approving_closes_the_project_keeps_the_lessons_and_a_second_submit_is_refused()
    {
        var pending = (await SubmitAsync())!.Pending!;
        Assert.Equal("Bê tông móng cần thử mẫu sớm.", pending.LessonsLearned);
        Assert.Contains(_db.Notifications, x => x.UserId == Bgd && x.Title == "projectClosure.notice.approval");

        var done = await DecideAsync(pending, Bgd, approve: true);

        Assert.Equal(nameof(OperationalProjectStatus.Completed), done!.ProjectStatus);
        Assert.Equal(OperationalProjectStatus.Completed, _db.OperationalProjects.Single().Status);
        Assert.False(done.CanSubmit);
        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync());
        Assert.Equal("CLOSURE_GATE_ALREADY_OPEN", error.Code);

        // A project closed under the older rules stays closed: the new conditions are not asked again.
        _db.Contracts.Single().Status = ContractStatus.Settled;
        await _db.SaveChangesAsync();
        var later = await _sut.GetAsync(_project.Id, Close, Pm, default);
        Assert.False(later!.CanSubmit);
        Assert.Single(later.History, x => x.Status == "Approved");
    }

    [Fact]
    public async Task Approving_stores_what_gate_7_checked_at_approval()
    {
        var pending = (await SubmitAsync())!.Pending!;
        _db.ProjectComplaints.Add(new ProjectComplaint { OperationalProjectId = _project.Id, Number = 1, Status = ComplaintStatus.Closed });
        await _db.SaveChangesAsync();

        await DecideAsync(pending, Bgd, approve: true);

        var evidence = JsonNode.Parse(_db.ProjectClosureGates.Single(x => x.Gate == Close).EvidenceJson)!;
        Assert.Empty(evidence["complaints"]!.AsArray());
        var approval = evidence["approval"]!;
        Assert.Single(approval["complaints"]!.AsArray());
        Assert.NotNull(approval["warrantyEndsOn"]);
        Assert.NotNull(approval["receivables"]);
        Assert.NotNull(approval["payments"]);
        Assert.NotNull(approval["payables"]);
        Assert.Single(approval["contracts"]!.AsArray());
        Assert.Contains(ProjectClosureConditions.ProjectCompletion,
            approval["checkedItems"]!.AsArray().Select(x => x!.GetValue<string>()));
    }

    [Fact]
    public async Task A_return_keeps_the_project_open_and_needs_a_reason()
    {
        var pending = (await SubmitAsync())!.Pending!;

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: false));
        Assert.Equal("CLOSURE_REASON_REQUIRED", error.Code);
        var returned = await DecideAsync(pending, Bgd, approve: false, note: "Còn một khiếu nại chưa rõ.");

        Assert.Equal(nameof(OperationalProjectStatus.Active), returned!.ProjectStatus);
        Assert.True((await _sut.GetAsync(_project.Id, Close, Pm, default))!.CanSubmit);
    }

    [Fact]
    public async Task Approving_is_refused_when_the_project_can_no_longer_complete_and_stays_pending()
    {
        var pending = (await SubmitAsync())!.Pending!;
        _projects.Setup(x => x.CompleteAsync(It.IsAny<OperationalProject>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationalProjectOperationException("Dự án còn công việc phân công chưa hoàn tất."));

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: true));

        Assert.Equal("CLOSURE_COMPLETION_BLOCKED", error.Code);
        Assert.Equal(OperationalProjectStatus.Active, _db.OperationalProjects.Single().Status);
        Assert.Equal(ProjectClosureGateStatus.Pending, _db.ProjectClosureGates.Single(x => x.Gate == Close).Status);
    }

    [Fact]
    public async Task A_reopened_project_can_be_closed_again_through_a_new_request()
    {
        var first = (await SubmitAsync())!.Pending!;
        await DecideAsync(first, Bgd, approve: true);
        _db.OperationalProjects.Single().Status = OperationalProjectStatus.Active;
        await _db.SaveChangesAsync();

        var state = await _sut.GetAsync(_project.Id, Close, Pm, default);
        Assert.True(state!.CanSubmit);
        var second = (await SubmitAsync())!.Pending!;

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, _db.ProjectClosureGates.Count(x => x.Gate == Close));
    }

    [Fact]
    public async Task Only_the_chosen_approver_decides_gate_7()
    {
        var pending = (await SubmitAsync())!.Pending!;

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Creator, approve: true));

        Assert.Equal("CLOSURE_NOT_APPROVER", error.Code);
    }

    private async Task<List<string>> MissingCodesAsync() =>
        (await _sut.GetAsync(_project.Id, Close, Pm, default))!.Missing.Select(x => x.Code).ToList();

    private Task<NihomeBackend.Models.DTOs.Responses.ProjectClosureResponse?> SubmitAsync(string? lessons = "Bê tông móng cần thử mẫu sớm.") =>
        _sut.SubmitAsync(_project.Id, new ClosureSubmitRequest { Gate = Close, ApproverUserId = Bgd, LessonsLearned = lessons }, Pm, default);

    private Task<NihomeBackend.Models.DTOs.Responses.ProjectClosureResponse?> DecideAsync(
        NihomeBackend.Models.DTOs.Responses.ClosureGateRequestResponse pending, int actor, bool approve, string? note = null) =>
        _sut.DecideAsync(_project.Id, pending.Id,
            new ClosureDecisionRequest { Approve = approve, Note = note, RowVersion = pending.RowVersion }, actor, default);

    private void Seed()
    {
        foreach (var id in new[] { Creator, Bgd, Pm })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", FullName = $"User {id}", IsActive = true });
        var customer = new Customer { Name = "Cơ khí Hòa Bình", Type = CustomerType.Company, SourceCode = "referral" };
        _project = new OperationalProject
        {
            Code = "PJ-DD",
            Name = "Nhà xưởng",
            Customer = customer,
            ProjectManagerUserId = Pm,
            CreatedByUserId = Creator,
            Status = OperationalProjectStatus.Active,
        };
        _db.OperationalProjects.Add(_project);
        _db.SaveChanges();
        _today = DisplaySettings.TodayAsync(_db, default).GetAwaiter().GetResult();
        _db.Contracts.Add(new Contract
        {
            ContractNumber = "HD-01",
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Liquidated,
            WarrantyMonths = 12,
            OperationalProjectId = _project.Id,
            CustomerId = customer.Id,
        });
        _db.ProjectClosureGates.Add(new ProjectClosureGate
        {
            OperationalProjectId = _project.Id,
            Gate = ProjectClosureGateKind.HandoverSettlement,
            Status = ProjectClosureGateStatus.Approved,
            SubmittedByUserId = Pm,
            ApproverUserId = Bgd,
            DecidedByUserId = Bgd,
            DecidedAt = DateTime.UtcNow,
            WarrantyEndsOn = _today.AddDays(-1),
        });
        _db.SaveChanges();
    }
}
