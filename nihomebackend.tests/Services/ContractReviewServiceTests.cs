using Microsoft.AspNetCore.Http;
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

public class ContractReviewServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly ContractService _contracts;
    private readonly ContractReviewService _sut;
    private readonly HashSet<int> _canViewContracts = [];
    private int _author, _tagged, _legal, _otherLegal, _contractId;

    public ContractReviewServiceTests()
    {
        _contracts = new ContractService(_db, NullLogger<ContractService>.Instance,
            Mock.Of<IProjectDocumentStagingService>(), new OpportunityClosureInvariantService(_db));
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(p => p.FilterByRolePermissionsAsync(It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, IReadOnlyCollection<string> _, CancellationToken _) =>
                ids.Where(_canViewContracts.Contains).ToHashSet());
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("nihome.test");
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        _sut = new ContractReviewService(_db, permissions.Object, _contracts, _notifications.Object,
            new ApprovalEmailService(_db, Mock.Of<IEmailService>(), _notifications.Object,
                NullLogger<ApprovalEmailService>.Instance),
            Mock.Of<IHttpContextAccessor>(a => a.HttpContext == http), NullLogger<ContractReviewService>.Instance);

        var sales = new Role { Code = "SALE", Name = "Sales" };
        var legal = new Role { Code = "LEGAL_OFFICER", Name = "Legal Officer" };
        ApplicationUser User(string name, Role role) => new()
        {
            FullName = name,
            Email = $"{name.Replace(" ", "").ToLowerInvariant()}@nicon.vn",
            PhoneNumber = "0900000000",
            PasswordHash = "x",
            RoleEntity = role,
        };
        var author = User("Nguyen Soan", sales);
        var tagged = User("Tran Review", sales);
        var legalUser = User("Le Phap Che", legal);
        var otherLegal = User("Pham Phap Che", legal);
        var customer = new Customer { Name = "Công ty Minh Long", Type = CustomerType.Company };
        _db.AddRange(sales, legal, author, tagged, legalUser, otherLegal, customer);
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "contracts",
            Action = "sign",
            Name = "Ký hợp đồng",
            IsActive = true,
            StepsJson = """[{"order":1,"name":"Pháp chế soát xét","approverRoleCode":"LEGAL_OFFICER","slaHours":24,"requireAllApprovers":false}]""",
        });
        _db.SaveChanges();
        var contract = new Contract
        {
            ContractNumber = "HD-2026-0801",
            CustomerId = customer.Id,
            Type = ContractType.Construction,
            OwnerUserId = author.Id,
            Value = 1_000_000_000m,
        };
        _db.Contracts.Add(contract);
        _db.SaveChanges();
        (_author, _tagged, _legal, _otherLegal, _contractId) =
            (author.Id, tagged.Id, legalUser.Id, otherLegal.Id, contract.Id);
        _canViewContracts.UnionWith([_author, _tagged, _legal, _otherLegal]);
    }

    public void Dispose() => _db.Dispose();

    private Task<NihomeBackend.Models.DTOs.Responses.ContractResponse?> Submit(params int[] tagged) =>
        _sut.SubmitAsync(_contractId, new SubmitContractReviewRequest
        {
            ReviewerUserIds = [.. tagged],
            ApproverUserIds = [_legal],
        }, _author, canSeeAll: false, CancellationToken.None);

    private Task<NihomeBackend.Models.DTOs.Responses.ContractResponse?> Approve(int caller) =>
        _sut.ApproveAsync(_contractId, new ContractReviewDecisionRequest(), caller, CancellationToken.None);

    private static async Task<string?> CodeOf(Func<Task> act) =>
        (await Assert.ThrowsAsync<ContractValidationException>(act)).Code;

    private async Task<int> PurchaseContractAsync(decimal value, string currency = "VND")
    {
        var contract = new Contract
        {
            ContractNumber = $"HDMV-{value}-{currency}",
            CustomerId = _db.Customers.Select(c => c.Id).First(),
            Direction = ContractDirection.Downstream,
            Type = ContractType.Supply,
            OwnerUserId = _author,
            Value = value,
            Currency = currency,
        };
        _db.Contracts.Add(contract);
        await _db.SaveChangesAsync();
        return contract.Id;
    }

    private async Task<string[]> StepRolesAsync(int contractId) =>
        [.. (await _sut.ChainAsync(contractId, _author, CancellationToken.None)).Steps.Select(s => s.RoleCode)];

    [Theory]
    [InlineData(500_000_000, "VND", "PM")]
    [InlineData(2_000_000_000, "VND", "BGD")]
    [InlineData(1_000_000_000, "VND", "PM")]
    [InlineData(100_000, "USD", "BGD")]
    public async Task PurchaseContract_ChainEndsWithPmWithinLimitAndBoardAbove(decimal value, string currency, string lastRole)
    {
        _db.SiteSettings.Add(new SiteSettings { ProcurementApprovalLimit = 1_000_000_000m });
        await _db.SaveChangesAsync();

        var roles = await StepRolesAsync(await PurchaseContractAsync(value, currency));

        Assert.Equal(["DEPT_HEAD:PROCUREMENT", lastRole], roles);
    }

    [Fact]
    public async Task PurchaseContract_WithoutALimit_GoesToThePm_AndAnAdminWorkflowOverridesTheDefault()
    {
        var id = await PurchaseContractAsync(5_000_000_000m);
        Assert.Equal(["DEPT_HEAD:PROCUREMENT", "PM"], await StepRolesAsync(id));

        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = ContractReviewService.Module,
            Action = ContractReviewService.PurchaseWithinLimitAction,
            Name = "Mua vào trong hạn mức",
            IsActive = true,
            StepsJson = """[{"order":1,"name":"Kế toán","approverRoleCode":"ACCOUNTANT","slaHours":24,"requireAllApprovers":false}]""",
        });
        await _db.SaveChangesAsync();

        Assert.Equal(["ACCOUNTANT"], await StepRolesAsync(id));
    }

    [Fact]
    public async Task Review_AdvancesOnlyWhenTheAssignedReviewerApproves_ThenApproves()
    {
        var sent = await Submit(_tagged);

        Assert.Equal(ContractStatus.UnderReview, sent!.Status);
        Assert.Equal([_tagged, _legal], sent.ReviewSteps.Select(s => s.ApproverUserId));
        Assert.Equal("Current", sent.ReviewSteps[0].State);
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_tagged, "contract.review-requested",
            It.IsAny<IDictionary<string, string>>(), "Contract", _contractId, It.IsAny<string>(), "vi"));

        // The workflow approver cannot jump ahead of the tagged reviewer, and the author never decides.
        Assert.Equal("CONTRACT_REVIEW_NOT_YOUR_TURN", await CodeOf(() => Approve(_legal)));
        Assert.Null(await Approve(_author));

        var afterTagged = await Approve(_tagged);
        Assert.Equal(ContractStatus.UnderReview, afterTagged!.Status);
        Assert.Equal(1, afterTagged.ReviewStepIndex);
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_legal, "contract.review-requested",
            It.IsAny<IDictionary<string, string>>(), "Contract", _contractId, It.IsAny<string>(), "vi"));

        var approved = await Approve(_legal);
        Assert.Equal(ContractStatus.Approved, approved!.Status);
        Assert.All(approved.ReviewSteps, s => Assert.Equal("Approved", s.State));
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_author, "contract.review-approved",
            It.IsAny<IDictionary<string, string>>(), "Contract", _contractId, It.IsAny<string>(), "vi"));
    }

    [Fact]
    public async Task Submit_QueuesTheRequestEmail_ForTheFirstReviewerWithTheSubmitterInCc()
    {
        await Submit(_tagged);

        var mail = Assert.Single(_db.ApprovalEmails);
        Assert.Equal((_tagged, "contract.review-requested", ApprovalEmail.Pending), (mail.ToUserId, mail.TemplateCode, mail.Status));
        Assert.Contains("https://nihome.test/admin/contracts/" + _contractId, mail.Body);
        Assert.Contains("nguyensoan@nicon.vn", mail.CcEmailsJson);
    }

    [Fact]
    public async Task Submit_BlocksAReviewerWithoutEmail_AndQueuesNothing()
    {
        _db.Users.Single(u => u.Id == _tagged).Email = "";
        _db.SaveChanges();

        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => Submit(_tagged));

        Assert.Equal("APPROVAL_EMAIL_MISSING", error.Code);
        Assert.Equal(_tagged, Assert.Single(error.People).UserId);
        Assert.Equal(ContractStatus.Draft, _db.Contracts.Single().Status);
        Assert.Empty(_db.ApprovalEmails);
    }

    [Fact]
    public async Task Approve_BlocksWhenTheNextApproverHasNoEmail_AndKeepsTheStep()
    {
        await Submit(_tagged);
        _db.Users.Single(u => u.Id == _legal).Email = "";
        _db.SaveChanges();

        await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => Approve(_tagged));

        Assert.Equal(0, _db.Contracts.Single().ReviewStepIndex);
        Assert.Single(_db.ApprovalEmails);
    }

    [Fact]
    public async Task Approve_QueuesTheNextRequest_ThenTheResultForTheSubmitter()
    {
        await Submit(_tagged);
        await Approve(_tagged);
        await Approve(_legal);

        var mails = _db.ApprovalEmails.OrderBy(m => m.Id).ToList();
        Assert.Equal([(_tagged, "contract.review-requested"), (_legal, "contract.review-requested"), (_author, "contract.review-approved")],
            mails.Select(m => (m.ToUserId, m.TemplateCode)));
        Assert.Contains("lephapche@nicon.vn", mails[2].CcEmailsJson);
    }

    [Fact]
    public async Task Reject_QueuesTheResultWithTheReasonHtmlEncoded()
    {
        await Submit();
        await _sut.RejectAsync(_contractId, new ContractReviewDecisionRequest { Note = "<b>x</b>" }, _legal,
            CancellationToken.None);

        var mail = _db.ApprovalEmails.Single(m => m.TemplateCode == "contract.review-rejected");
        Assert.Equal(_author, mail.ToUserId);
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;", mail.Body);
        Assert.DoesNotContain("<b>x</b>", mail.Body);
        Assert.DoesNotContain("<b>x</b>", mail.Subject);
    }

    [Fact]
    public async Task Submit_RefusesTheAuthorAsReviewer_AndAPersonTwice()
    {
        Assert.Equal("CONTRACT_REVIEW_INVALID_REVIEWER", await CodeOf(() => Submit(_author)));
        Assert.Equal("CONTRACT_REVIEW_PERSON_TWICE", await CodeOf(() => Submit(_legal)));
        Assert.Equal(ContractStatus.Draft, _db.Contracts.Single().Status);
    }

    [Fact]
    public async Task Approve_RefusesAReviewerWhoLostContractAccess()
    {
        await Submit();
        _canViewContracts.Remove(_legal);

        Assert.Equal("CONTRACT_REVIEW_NOT_ALLOWED", await CodeOf(() => Approve(_legal)));
    }

    [Fact]
    public async Task Reject_NeedsAReason_AndReturnsToDraftWithoutAChain()
    {
        await Submit();
        Assert.Equal("CONTRACT_REVIEW_REASON_REQUIRED", await CodeOf(() =>
            _sut.RejectAsync(_contractId, new ContractReviewDecisionRequest { Note = " " }, _legal, CancellationToken.None)));

        var rejected = await _sut.RejectAsync(_contractId,
            new ContractReviewDecisionRequest { Note = "Điều khoản thanh toán chưa khớp báo giá" }, _legal,
            CancellationToken.None);

        Assert.Equal(ContractStatus.Draft, rejected!.Status);
        Assert.Empty(rejected.ReviewSteps);
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_author, "contract.review-rejected",
            It.Is<IDictionary<string, string>>(d => d["reason"] == "Điều khoản thanh toán chưa khớp báo giá"),
            "Contract", _contractId, It.IsAny<string>(), "vi"));
    }

    [Fact]
    public async Task UnderReview_IsReadOnly_CannotBeApprovedByTransition_AndWithdrawsToDraft()
    {
        await Submit();
        Assert.Contains("Illegal", (await Assert.ThrowsAsync<ContractValidationException>(() =>
            _contracts.TransitionStatusAsync(_contractId, ContractStatus.Approved, _author, canSeeAll: false))).Message);
        var contract = _db.Contracts.Single();
        Assert.Equal("CONTRACT_REVIEW_LOCKED", await CodeOf(() => _contracts.UpdateAsync(_contractId,
            new UpsertContractRequest
            {
                ContractNumber = contract.ContractNumber,
                CustomerId = contract.CustomerId,
                Type = contract.Type,
                Status = ContractStatus.UnderReview,
                Value = 2m,
            }, _author, canSeeAll: false, canReassignOwner: false)));

        var withdrawn = await _contracts.TransitionStatusAsync(_contractId, ContractStatus.Draft, _author, canSeeAll: false);

        Assert.Equal(ContractStatus.Draft, withdrawn!.Status);
        Assert.Empty(withdrawn.ReviewSteps);
        Assert.Null(_db.Contracts.Single().ReviewSubmittedByUserId);
    }

    /// <summary>
    /// The "any member of a department" form (<c>*:CRM</c>) is new for quotes only. Contract review keeps the
    /// two older forms: a department role names one department, a plain role code names that role anywhere.
    /// </summary>
    [Fact]
    public async Task Chain_KeepsTheMeaningOfDepartmentRoleAndPlainRoleSteps()
    {
        var crm = new RoleGroup { Code = "CRM", LabelKey = "rbac.group.crm" };
        var procurement = new RoleGroup { Code = "PROCUREMENT", LabelKey = "rbac.group.procurement" };
        var head = new Role { Code = "DEPT_HEAD", Name = "Trưởng bộ phận", GrantsByDepartment = true };
        ApplicationUser Head(string name, RoleGroup department) => new()
        {
            FullName = name,
            Email = $"{name}@nicon.vn",
            PhoneNumber = "0900000000",
            PasswordHash = "x",
            RoleEntity = head,
            Department = department,
        };
        var crmHead = Head("truong-kd", crm);
        var procurementHead = Head("truong-cung-ung", procurement);
        _db.AddRange(crm, procurement, head, crmHead, procurementHead);
        _db.WorkflowConfigs.Single(config => config.Module == "contracts" && config.Action == "sign").StepsJson =
            """[{"order":1,"name":"Kinh doanh kiểm tra","approverRoleCode":"DEPT_HEAD:CRM","slaHours":24,"requireAllApprovers":false},{"order":2,"name":"Trưởng bộ phận duyệt","approverRoleCode":"DEPT_HEAD","slaHours":24,"requireAllApprovers":false},{"order":3,"name":"Pháp chế soát xét","approverRoleCode":"LEGAL_OFFICER","slaHours":24,"requireAllApprovers":false}]""";
        _db.SaveChanges();
        _canViewContracts.UnionWith([crmHead.Id, procurementHead.Id]);

        var chain = await _sut.ChainAsync(_contractId, _author, CancellationToken.None);

        Assert.Equal([crmHead.Id], chain.Steps[0].Candidates.Select(person => person.Id));
        Assert.Equal("rbac.group.crm", chain.Steps[0].DepartmentLabelKey);
        Assert.Equal(new[] { crmHead.Id, procurementHead.Id }.Order(), chain.Steps[1].Candidates.Select(person => person.Id).Order());
        Assert.Null(chain.Steps[1].DepartmentLabelKey);
        Assert.Equal(new[] { _legal, _otherLegal }.Order(), chain.Steps[2].Candidates.Select(person => person.Id).Order());
        Assert.All(chain.Steps, step => Assert.NotEqual("workflow.anyMemberRole", step.RoleLabelKey));
    }
}
