using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class OpportunityAssessmentServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly OpportunityAssessmentService _sut;
    private readonly HashSet<int> _canViewOpportunities = [];
    private int _owner, _manager, _director, _outsider, _opportunityId;

    public OpportunityAssessmentServiceTests()
    {
        var opportunities = new OpportunityService(_db, _notifications.Object, Mock.Of<IQuoteDocumentService>(),
            NullLogger<OpportunityService>.Instance, Mock.Of<IProjectDocumentStagingService>(),
            new OpportunityClosureInvariantService(_db), Mock.Of<IDesignProjectService>(), Mock.Of<IProjectAccessService>());
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(p => p.FilterByRolePermissionsAsync(It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, IReadOnlyCollection<string> _, CancellationToken _) =>
                ids.Where(_canViewOpportunities.Contains).ToHashSet());
        _sut = new OpportunityAssessmentService(_db, permissions.Object, opportunities, _notifications.Object,
            NullLogger<OpportunityAssessmentService>.Instance);

        var sales = new Role { Code = "SALE", Name = "Sales" };
        var reviewer = new Role { Code = "GATE_REVIEWER", Name = "Gate reviewer" };
        var approver = new Role { Code = "GATE_APPROVER", Name = "Gate approver" };
        ApplicationUser User(string name, Role role) => new()
        {
            FullName = name,
            Email = $"{name.Replace(" ", "").ToLowerInvariant()}@nicon.vn",
            PhoneNumber = "0900000000",
            PasswordHash = "x",
            RoleEntity = role,
        };
        var owner = User("Nguyen Soan", sales);
        var manager = User("Tran Kiem Tra", reviewer);
        var director = User("Le Duyet", approver);
        var outsider = User("Pham Ngoai", sales);
        var customer = new Customer
        {
            Name = "Cong ty Minh Long",
            Type = CustomerType.Company,
            Contacts = [new CustomerContact { FullName = "Minh", Phone = "0912345678", IsPrimary = true }],
        };
        _db.AddRange(sales, reviewer, approver, owner, manager, director, outsider, customer);
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = OpportunityAssessmentService.Module,
            Action = OpportunityAssessmentService.Action,
            Name = "Cong 1",
            IsActive = true,
            StepsJson = """[{"order":1,"name":"Truong bo phan kiem tra","approverRoleCode":"GATE_REVIEWER","slaHours":24,"requireAllApprovers":false},{"order":2,"name":"Ban Giam doc duyet","approverRoleCode":"GATE_APPROVER","slaHours":48,"requireAllApprovers":false}]""",
        });
        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "opportunity_lost_reason",
            Code = "price",
            Name = "price",
            SortOrder = 1,
            IsActive = true,
        });
        _db.SaveChanges();
        var project = new OperationalProject
        {
            Code = "PJ-GATE-1",
            Name = "Xuong Long Thanh",
            CustomerId = customer.Id,
            SiteAddress = "Long Thanh, Dong Nai",
            SiteAreaM2 = 2_000m,
        };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        var opportunity = new Opportunity
        {
            Name = "Mo rong nha xuong",
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            OwnerUserId = owner.Id,
            Stage = OpportunityStage.Qualification,
        };
        _db.Opportunities.Add(opportunity);
        _db.SaveChanges();
        _db.Surveys.Add(new Survey
        {
            Code = "KS-GATE-1",
            Location = "Long Thanh",
            SurveyDate = DateTime.UtcNow.Date,
            Status = SurveyStatus.Completed,
            OperationalProjectId = project.Id,
            LinkedOpportunityId = opportunity.Id,
        });
        _db.SaveChanges();
        (_owner, _manager, _director, _outsider, _opportunityId) =
            (owner.Id, manager.Id, director.Id, outsider.Id, opportunity.Id);
        _canViewOpportunities.UnionWith([_owner, _manager, _director, _outsider]);
    }

    public void Dispose() => _db.Dispose();

    private static SaveOpportunityAssessmentRequest Complete(string? rowVersion = null) => new()
    {
        RowVersion = rowVersion,
        ExpectedContract = OpportunityExpectedContract.DesignBuildQuoted,
        CustomerRequirements = "Mo rong xuong 2.000 m2, giao trong 6 thang",
        LegalRisk = AssessmentRisk.Low,
        CustomerFinanceRisk = AssessmentRisk.Medium,
        TechnicalRisk = AssessmentRisk.Low,
        CompanyCapacityRisk = AssessmentRisk.Low,
    };

    private async Task<NihomeBackend.Models.DTOs.Responses.OpportunityAssessmentResponse?> SaveAndSubmitAsync()
    {
        await _sut.SaveAsync(_opportunityId, Complete(), _owner, CancellationToken.None);
        var saved = await _sut.GetAsync(_opportunityId, _owner, canSeeAll: false, CancellationToken.None);
        return await _sut.SubmitAsync(_opportunityId,
            new SubmitOpportunityAssessmentRequest { RowVersion = saved!.RowVersion, ApproverUserIds = [_manager, _director] },
            _owner, CancellationToken.None);
    }

    private Task<NihomeBackend.Models.DTOs.Responses.OpportunityAssessmentResponse?> Approve(int caller, string rowVersion) =>
        _sut.ApproveAsync(_opportunityId, new OpportunityAssessmentDecisionRequest { RowVersion = rowVersion },
            caller, CancellationToken.None);

    private static async Task<string?> CodeOf(Func<Task> act) =>
        (await Assert.ThrowsAsync<OpportunityOperationException>(act)).Code;

    [Fact]
    public async Task Submit_WithMissingParts_IsRejectedWithTheListOfWhatIsMissing()
    {
        await _sut.SaveAsync(_opportunityId, new SaveOpportunityAssessmentRequest { CustomerRequirements = "Can xuong moi" },
            _owner, CancellationToken.None);
        var saved = await _sut.GetAsync(_opportunityId, _owner, canSeeAll: false, CancellationToken.None);

        Assert.Equal(["EXPECTED_CONTRACT", "RISKS"], saved!.Missing.Select(item => item.Code));
        Assert.Equal(OpportunityAssessmentService.IncompleteCode, await CodeOf(() => _sut.SubmitAsync(_opportunityId,
            new SubmitOpportunityAssessmentRequest { RowVersion = saved.RowVersion, ApproverUserIds = [_manager, _director] },
            _owner, CancellationToken.None)));
        Assert.False(await OpportunityAssessmentService.PassedAsync(_db, _opportunityId, CancellationToken.None));
    }

    [Fact]
    public async Task Save_IsForTheOwnerOnly_AndAHighRiskNeedsANote()
    {
        Assert.Equal("OPPORTUNITY_ASSESSMENT_OWNER_ONLY", await CodeOf(() =>
            _sut.SaveAsync(_opportunityId, Complete(), _outsider, CancellationToken.None)));

        var request = Complete();
        request.LegalRisk = AssessmentRisk.High;
        Assert.Equal("OPPORTUNITY_ASSESSMENT_NOTE_REQUIRED", await CodeOf(() =>
            _sut.SaveAsync(_opportunityId, request, _owner, CancellationToken.None)));

        request.LegalRiskNote = "Dieu khoan phat nang";
        var saved = await _sut.SaveAsync(_opportunityId, request, _owner, CancellationToken.None);
        Assert.Equal(AssessmentRisk.High, saved!.LegalRisk);
        Assert.Empty(saved.Missing);
    }

    [Fact]
    public async Task Approval_AdvancesStepByStep_AndOnlyTheLastApprovalPassesTheGate()
    {
        var sent = await SaveAndSubmitAsync();

        Assert.Equal(OpportunityAssessmentStatus.PendingApproval, sent!.Status);
        Assert.Equal([_manager, _director], sent.Steps.Select(step => step.ApproverUserId));
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_manager, "opportunity.assessment-requested",
            It.IsAny<IDictionary<string, string>>(), "Opportunity", _opportunityId, It.IsAny<string>(), "vi"));

        // The next approver cannot jump ahead, and the owner never approves.
        Assert.Equal("OPPORTUNITY_ASSESSMENT_NOT_YOUR_TURN", await CodeOf(() => Approve(_director, sent.RowVersion)));
        Assert.Null(await Approve(_owner, sent.RowVersion));
        Assert.False(await OpportunityAssessmentService.PassedAsync(_db, _opportunityId, CancellationToken.None));

        var afterFirst = await Approve(_manager, sent.RowVersion);
        Assert.Equal(OpportunityAssessmentStatus.PendingApproval, afterFirst!.Status);
        Assert.Equal(1, afterFirst.StepIndex);
        Assert.False(await OpportunityAssessmentService.PassedAsync(_db, _opportunityId, CancellationToken.None));

        var approved = await Approve(_director, afterFirst.RowVersion);
        Assert.Equal(OpportunityAssessmentStatus.Approved, approved!.Status);
        Assert.True(await OpportunityAssessmentService.PassedAsync(_db, _opportunityId, CancellationToken.None));
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_owner, "opportunity.assessment-approved",
            It.IsAny<IDictionary<string, string>>(), "Opportunity", _opportunityId, It.IsAny<string>(), "vi"));
    }

    [Fact]
    public async Task Return_NeedsAReason_SendsTheAssessmentBackToDraft_AndKeepsTheGateClosed()
    {
        var sent = await SaveAndSubmitAsync();

        Assert.Equal("OPPORTUNITY_ASSESSMENT_REASON_REQUIRED", await CodeOf(() => _sut.ReturnAsync(_opportunityId,
            new OpportunityAssessmentDecisionRequest { RowVersion = sent!.RowVersion }, _manager, CancellationToken.None)));

        var returned = await _sut.ReturnAsync(_opportunityId,
            new OpportunityAssessmentDecisionRequest { RowVersion = sent!.RowVersion, Note = "Bo sung khao sat hien truong" },
            _manager, CancellationToken.None);

        Assert.Equal(OpportunityAssessmentStatus.Draft, returned!.Status);
        Assert.Equal("Bo sung khao sat hien truong", returned.ReturnReason);
        Assert.Empty(returned.Steps);
        Assert.False(await OpportunityAssessmentService.PassedAsync(_db, _opportunityId, CancellationToken.None));
    }

    [Fact]
    public async Task Stop_IsForTheLastStepOnly_AndMakesTheOpportunityLost()
    {
        var sent = await SaveAndSubmitAsync();
        var stop = new OpportunityAssessmentDecisionRequest
        {
            RowVersion = sent!.RowVersion,
            LostReasonCode = "price",
            Note = "Khach chon don vi re hon",
        };

        Assert.Equal("OPPORTUNITY_ASSESSMENT_STOP_NOT_LAST", await CodeOf(() =>
            _sut.StopAsync(_opportunityId, stop, _manager, CancellationToken.None)));

        var afterFirst = await Approve(_manager, sent.RowVersion);
        stop.RowVersion = afterFirst!.RowVersion;
        stop.LostReasonCode = null;
        Assert.Equal("OPPORTUNITY_ASSESSMENT_STOP_REASON_REQUIRED", await CodeOf(() =>
            _sut.StopAsync(_opportunityId, stop, _director, CancellationToken.None)));

        stop.LostReasonCode = "price";
        var stopped = await _sut.StopAsync(_opportunityId, stop, _director, CancellationToken.None);

        Assert.Equal(OpportunityAssessmentStatus.Stopped, stopped!.Status);
        var opportunity = await _db.Opportunities.FindAsync(_opportunityId);
        Assert.Equal(OpportunityStage.Lost, opportunity!.Stage);
        Assert.Equal("price", opportunity.LostReasonCode);
        Assert.False(await OpportunityAssessmentService.PassedAsync(_db, _opportunityId, CancellationToken.None));
    }
}
