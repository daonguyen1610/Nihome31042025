using Microsoft.EntityFrameworkCore;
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
    private readonly Dictionary<string, HashSet<int>> _holders = [];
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
        permissions.Setup(p => p.FilterByApproverRuleAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<ApproverRule>(),
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, ApproverRule rule, IReadOnlyCollection<string> _, CancellationToken _) =>
                ids.Where(id => _canViewOpportunities.Contains(id) && _holders.TryGetValue(rule.Key, out var people) &&
                    people.Contains(id)).ToHashSet());
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new Microsoft.AspNetCore.Http.HostString("nihome.test");
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        var approvalEmails = new OpportunityAssessmentEmails(_db,
            new ApprovalEmailService(_db, Mock.Of<IEmailService>(), _notifications.Object,
                NullLogger<ApprovalEmailService>.Instance),
            Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>(a => a.HttpContext == http),
            NullLogger<OpportunityAssessmentEmails>.Instance);
        _sut = new OpportunityAssessmentService(_db, permissions.Object, opportunities, _notifications.Object,
            approvalEmails, NullLogger<OpportunityAssessmentService>.Instance);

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
            StepsJson = """[{"order":1,"name":"Truong bo phan kiem tra","approverPermission":"approval.opportunities.sales-check","slaHours":24,"requireAllApprovers":false},{"order":2,"name":"Ban Giam doc duyet","approverPermission":"approval.opportunities.board","slaHours":48,"requireAllApprovers":false}]""",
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
        _holders[DefaultApproverRules.CrmHead.Key] = [_manager];
        _holders[DefaultApproverRules.Board.Key] = [_director];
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
    public async Task OnlyAnArchivedSurvey_LeavesADraftIncomplete_ButNotADecidedAssessment()
    {
        await _sut.SaveAsync(_opportunityId, Complete(), _owner, CancellationToken.None);
        var survey = await _db.Surveys.SingleAsync();
        survey.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var draft = await _sut.GetAsync(_opportunityId, _owner, canSeeAll: false, CancellationToken.None);
        Assert.Equal(["SURVEY_COMPLETED"], draft!.Missing.Select(item => item.Code));

        var row = await _db.OpportunityAssessments.SingleAsync();
        row.Status = OpportunityAssessmentStatus.Approved;
        await _db.SaveChangesAsync();

        var decided = await _sut.GetAsync(_opportunityId, _owner, canSeeAll: false, CancellationToken.None);
        Assert.Empty(decided!.Missing);
        Assert.True(Assert.Single(decided.Surveys).Archived);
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
    public async Task SaveAndSubmit_AreOpenToWhoMayViewAllOpportunities_ButNotToOtherPeople()
    {
        var saved = await _sut.SaveAsync(_opportunityId, Complete(), _outsider, CancellationToken.None, canSeeAll: true);
        var request = new SubmitOpportunityAssessmentRequest
        {
            RowVersion = saved!.RowVersion,
            ApproverUserIds = [_manager, _director],
        };

        Assert.Equal("OPPORTUNITY_ASSESSMENT_OWNER_ONLY", await CodeOf(() =>
            _sut.SubmitAsync(_opportunityId, request, _outsider, CancellationToken.None)));
        var sent = await _sut.SubmitAsync(_opportunityId, request, _outsider, CancellationToken.None, canSeeAll: true);

        Assert.Equal(OpportunityAssessmentStatus.PendingApproval, sent!.Status);
        // The sender never approves their own assessment, even as a view.all holder.
        Assert.Null(await Approve(_outsider, sent.RowVersion));
    }

    [Fact]
    public async Task SubmittedGateOne_PreventsReopeningOrUnlinkingItsOnlyCompletedSurvey()
    {
        var survey = await _db.Surveys.SingleAsync();
        survey.SurveyorUserId = _owner;
        await _db.SaveChangesAsync();
        var surveys = new SurveyService(_db, NullLogger<SurveyService>.Instance, Mock.Of<IProjectDocumentStagingService>(),
            _notifications.Object, new PermissionService(_db));
        var sent = await SaveAndSubmitAsync();

        await Assert.ThrowsAsync<SurveyOperationException>(() => surveys.SetCompletedAsync(survey.Id, false, _owner));
        await Assert.ThrowsAsync<SurveyOperationException>(() => surveys.UpdateAsync(survey.Id, new UpdateSurveyRequest
        {
            Location = survey.Location,
            SurveyDate = survey.SurveyDate,
            OperationalProjectId = survey.OperationalProjectId,
            SurveyorUserId = _owner,
        }, _owner));
        Assert.Equal(_opportunityId, survey.LinkedOpportunityId);
        Assert.Equal(SurveyStatus.Completed, survey.Status);

        var checkedAssessment = await Approve(_manager, sent!.RowVersion);
        var approved = await Approve(_director, checkedAssessment!.RowVersion);
        Assert.Equal(OpportunityAssessmentStatus.Approved, approved!.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinalApproval_RejectsEvidenceAlreadyLostByAPendingAssessment(bool archived)
    {
        var sent = await SaveAndSubmitAsync();
        var checkedAssessment = await Approve(_manager, sent!.RowVersion);
        // A pending assessment saved before the evidence guard can already be missing its survey.
        var survey = await _db.Surveys.SingleAsync();
        if (archived) survey.ArchivedAt = DateTime.UtcNow;
        else survey.Status = SurveyStatus.Planned;
        await _db.SaveChangesAsync();

        Assert.Equal(OpportunityAssessmentService.SurveyRequiredCode,
            await CodeOf(() => Approve(_director, checkedAssessment!.RowVersion)));
        Assert.False(await OpportunityAssessmentService.PassedAsync(_db, _opportunityId, CancellationToken.None));
        Assert.Equal(OpportunityAssessmentStatus.PendingApproval, (await _db.OpportunityAssessments.SingleAsync()).Status);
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
    public async Task Return_OnAnArchivedOpportunity_SaysArchivedBeforeAskingForAReason()
    {
        var sent = await SaveAndSubmitAsync();
        var opportunity = await _db.Opportunities.SingleAsync(o => o.Id == _opportunityId);
        opportunity.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() => _sut.ReturnAsync(_opportunityId,
            new OpportunityAssessmentDecisionRequest { RowVersion = sent!.RowVersion }, _manager, CancellationToken.None));

        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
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

    [Fact]
    public async Task LastApproval_TurnsTheTemporaryProjectCodeIntoThePjCode_AndRecordsWhy()
    {
        var project = await _db.OperationalProjects.SingleAsync();
        project.Code = $"TMP-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-0001";
        await _db.SaveChangesAsync();
        var sent = await SaveAndSubmitAsync();

        var afterFirst = await Approve(_manager, sent!.RowVersion);
        Assert.StartsWith("TMP-", (await _db.OperationalProjects.AsNoTracking().SingleAsync()).Code);

        await Approve(_director, afterFirst!.RowVersion);

        var issued = await _db.OperationalProjects.AsNoTracking().SingleAsync();
        Assert.Equal($"PJ-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-0001", issued.Code);
        var change = await _db.OperationalProjectCodeChanges.AsNoTracking().SingleAsync();
        Assert.Equal(($"TMP-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-0001", issued.Code, _director),
            (change.OldCode, change.NewCode, change.ChangedByUserId));
        Assert.Equal(OperationalProjectCodeAllocator.GateOneReason, change.Reason);
    }

    [Fact]
    public async Task LastApproval_KeepsARealProjectCode()
    {
        var sent = await SaveAndSubmitAsync();
        var afterFirst = await Approve(_manager, sent!.RowVersion);

        await Approve(_director, afterFirst!.RowVersion);

        Assert.Equal("PJ-GATE-1", (await _db.OperationalProjects.AsNoTracking().SingleAsync()).Code);
        Assert.Empty(_db.OperationalProjectCodeChanges);
    }

    private List<ApprovalEmail> Emails() => [.. _db.ApprovalEmails.AsNoTracking().OrderBy(e => e.Id)];

    [Fact]
    public async Task Emails_FollowTheChain_RequestToEachApproverThenTheResultToTheSender()
    {
        var sent = await SaveAndSubmitAsync();
        Assert.Equal([(_manager, OpportunityAssessmentEmails.Requested)], Emails().Select(e => (e.ToUserId, e.TemplateCode)));
        Assert.Contains($"https://nihome.test/admin/opportunities/{_opportunityId}", Emails()[0].Body);

        var afterFirst = await Approve(_manager, sent!.RowVersion);
        await Approve(_director, afterFirst!.RowVersion);

        Assert.Equal(
            [(_manager, OpportunityAssessmentEmails.Requested), (_director, OpportunityAssessmentEmails.Requested),
                (_owner, OpportunityAssessmentEmails.Approved)],
            Emails().Select(e => (e.ToUserId, e.TemplateCode)));
        Assert.Contains("duyet@nicon.vn", Emails()[2].CcEmailsJson);
    }

    [Fact]
    public async Task Emails_ReturnAndStopCarryTheirReasonToTheSender()
    {
        var sent = await SaveAndSubmitAsync();
        await _sut.ReturnAsync(_opportunityId,
            new OpportunityAssessmentDecisionRequest { RowVersion = sent!.RowVersion, Note = "Bo sung khao sat" },
            _manager, CancellationToken.None);
        var returned = Emails().Single(e => e.TemplateCode == OpportunityAssessmentEmails.Returned);
        Assert.Equal(_owner, returned.ToUserId);
        Assert.Contains("Bo sung khao sat", returned.Body);

        var again = await SaveAndSubmitAsync();
        var afterFirst = await Approve(_manager, again!.RowVersion);
        await _sut.StopAsync(_opportunityId, new OpportunityAssessmentDecisionRequest
        {
            RowVersion = afterFirst!.RowVersion,
            LostReasonCode = "price",
            Note = "Khach chon don vi re hon",
        }, _director, CancellationToken.None);
        var stopped = Emails().Single(e => e.TemplateCode == OpportunityAssessmentEmails.Stopped);
        Assert.Equal(_owner, stopped.ToUserId);
        Assert.Contains("Khach chon don vi re hon", stopped.Body);
    }

    [Fact]
    public async Task Submit_IsBlockedByNameWhenAnApproverHasNoEmail_AndNothingIsQueued()
    {
        (await _db.Users.FindAsync(_director))!.Email = "";
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ApprovalEmailMissingException>(SaveAndSubmitAsync);

        Assert.Contains("Le Duyet", ex.Message);
        Assert.Empty(Emails());
        Assert.Equal(OpportunityAssessmentStatus.Draft,
            (await _db.OpportunityAssessments.AsNoTracking().SingleAsync()).Status);
    }

    /// <summary>
    /// The "any member of a department" form (<c>*:CRM</c>) is new for quotes only. Contract review keeps the
    /// two older forms: a department role names one department, a plain role code names that role anywhere.
    /// </summary>

}
