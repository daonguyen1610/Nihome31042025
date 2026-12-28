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
    private readonly Dictionary<string, HashSet<int>> _holders = [];
    private static string RuleOf(params string[] roles) => new ApproverRule(roles, []).Key;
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
        permissions.Setup(p => p.FilterByApproverRuleAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<ApproverRule>(),
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, ApproverRule rule, IReadOnlyCollection<string> _, CancellationToken _) =>
                ids.Where(id => _canViewContracts.Contains(id) && _holders.TryGetValue(rule.Key, out var people) &&
                    people.Contains(id)).ToHashSet());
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
            Mock.Of<IHttpContextAccessor>(a => a.HttpContext == http), NullLogger<ContractReviewService>.Instance,
            new ContractBoqCeilingService(_db));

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
        var customer = new Customer
        {
            Name = "Công ty Minh Long",
            Type = CustomerType.Company,
            TaxId = "0312345678",
            Contacts = [new CustomerContact { FullName = "Lê Minh Long", IsLegalRepresentative = true }],
        };
        _db.AddRange(sales, legal, author, tagged, legalUser, otherLegal, customer);
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "contracts",
            Action = "sign",
            Name = "Ký hợp đồng",
            IsActive = true,
            StepsJson = """[{"order":1,"name":"Pháp chế soát xét","approverRoles":["LEGAL_OFFICER"],"slaHours":24}]""",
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
        _holders[RuleOf("LEGAL_OFFICER")] = [_legal, _otherLegal];
    }

    public void Dispose() => _db.Dispose();

    private Task<NihomeBackend.Models.DTOs.Responses.ContractResponse?> Submit(params int[] tagged) =>
        _sut.SubmitAsync(_contractId, new SubmitContractReviewRequest
        {
            ReviewerUserIds = [.. tagged],
            ApproverUserIds = [_legal],
        }, _author, canSeeAll: false, CancellationToken.None);

    [Fact]
    public async Task Submit_CompanyCustomerWithoutALegalRepresentative_IsRefusedBeforeAnyoneIsAsked()
    {
        var customer = await _db.Customers.Include(item => item.Contacts).SingleAsync();
        customer.Contacts.Clear();
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ContractValidationException>(() => Submit());

        Assert.Equal("CONTRACT_CUSTOMER_NOT_READY", error.Code);
        Assert.Contains("người đại diện theo pháp luật", error.Message);
        Assert.Equal(ContractStatus.Draft, (await _db.Contracts.AsNoTracking().SingleAsync()).Status);
    }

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

    [Fact]
    public async Task Submit_PurchaseContractOverTheBoqCeiling_IsRefusedInBlockModeAndStaysDraft()
    {
        var project = new OperationalProject { Code = "PJ-CEIL", Name = "Nhà máy Minh Long" };
        var revision = new ProjectBoqRevision
        {
            OperationalProject = project,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = _author,
            Lines = [new ProjectBoqLine { ItemCode = "STEEL-01", Description = "Thép", Unit = "kg", ApprovedQuantity = 10, BudgetUnitPrice = 100 }],
        };
        _db.ProjectBoqRevisions.Add(revision);
        _db.SiteSettings.Add(new SiteSettings { ContractBoqCeilingMode = BoqCeilingMode.Block });
        await _db.SaveChangesAsync();
        var id = await PurchaseContractAsync(1_000m);
        var contract = await _db.Contracts.SingleAsync(c => c.Id == id);
        contract.OperationalProjectId = project.Id;
        _db.ContractLines.Add(new ContractLine
        {
            ContractId = id,
            ProjectBoqLineId = revision.Lines[0].Id,
            ProcurementOwnerUserId = _author,
            Quantity = 11,
            NegotiatedUnitPrice = 100,
        });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ContractValidationException>(() => _sut.SubmitAsync(id,
            new SubmitContractReviewRequest { ReviewerUserIds = [_tagged] }, _author, canSeeAll: true, CancellationToken.None));

        Assert.Equal("CONTRACT_BOQ_CEILING_EXCEEDED", error.Code);
        Assert.Contains("STEEL-01", error.Message);
        var after = await _db.Contracts.AsNoTracking().SingleAsync(c => c.Id == id);
        Assert.Equal(ContractStatus.Draft, after.Status);
        Assert.Null(after.BoqCeilingSnapshotJson);
    }

    [Fact]
    public async Task Submit_PurchaseContractWithASupplierNotApproved_IsRefusedAndStaysDraft()
    {
        var vendor = new Vendor { VendorCode = "SUP-REVOKED", CompanyName = "Revoked supplier", IsActive = true };
        _db.Vendors.Add(vendor);
        var id = await PurchaseContractAsync(2_000m);
        (await _db.Contracts.SingleAsync(c => c.Id == id)).VendorId = vendor.Id;
        await _db.SaveChangesAsync();

        Assert.Equal("CONTRACT_VENDOR_UNUSABLE", await CodeOf(() => _sut.SubmitAsync(id,
            new SubmitContractReviewRequest { ReviewerUserIds = [_tagged] }, _author, canSeeAll: true, CancellationToken.None)));

        Assert.Equal(ContractStatus.Draft, (await _db.Contracts.AsNoTracking().SingleAsync(c => c.Id == id)).Status);
    }

    private async Task<string[]> StepRolesAsync(int contractId) =>
        [.. (await _sut.ChainAsync(contractId, _author, CancellationToken.None)).Steps.Select(s => s.RuleKey)];

    [Theory]
    [InlineData(500_000_000, "VND", "PM")]
    [InlineData(2_000_000_000, "VND", "BGD")]
    [InlineData(1_000_000_000, "VND", "PM")]
    [InlineData(100_000, "USD", "BGD")]
    [InlineData(40_000, "USD", "PM")]
    [InlineData(40_001, "USD", "BGD")]
    public async Task PurchaseContract_ChainEndsWithPmWithinLimitAndBoardAbove(decimal value, string currency, string lastRole)
    {
        _db.SiteSettings.Add(new SiteSettings { ProcurementApprovalLimit = 1_000_000_000m });
        await _db.SaveChangesAsync();

        var roles = await StepRolesAsync(await PurchaseContractAsync(value, currency));

        Assert.Equal([DefaultApproverRules.ProcurementHead.Key, RuleOf(lastRole)], roles);
    }

    [Fact]
    public async Task PurchaseContract_WithoutALimit_GoesToTheBoard_AndAnAdminWorkflowOverridesTheDefault()
    {
        var id = await PurchaseContractAsync(1_000m);
        Assert.Equal([DefaultApproverRules.ProcurementHead.Key, DefaultApproverRules.Board.Key], await StepRolesAsync(id));

        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = ContractReviewService.Module,
            Action = ContractReviewService.PurchaseOverLimitAction,
            Name = "Mua vào vượt hạn mức",
            IsActive = true,
            StepsJson = """[{"order":1,"name":"Kế toán","approverRoles":["ACCOUNTANT"],"slaHours":24}]""",
        });
        await _db.SaveChangesAsync();

        Assert.Equal([RuleOf("ACCOUNTANT")], await StepRolesAsync(id));
    }

    [Fact]
    public async Task PurchaseContract_UnderReviewKeepsItsSteps_AndAResendReadsLimitAAgain()
    {
        _holders[DefaultApproverRules.ProcurementHead.Key] = [_tagged];
        _holders[DefaultApproverRules.ProjectManager.Key] = [_legal];
        _holders[DefaultApproverRules.Board.Key] = [_otherLegal];
        var settings = new SiteSettings { ProcurementApprovalLimit = 1_000_000_000m };
        _db.SiteSettings.Add(settings);
        await _db.SaveChangesAsync();
        var id = await PurchaseContractAsync(500m);
        Task Send(int spendApprover) => _sut.SubmitAsync(id,
            new SubmitContractReviewRequest { ApproverUserIds = [_tagged, spendApprover] }, _author, canSeeAll: true,
            CancellationToken.None);

        await Send(_legal);
        settings.ProcurementApprovalLimit = null;
        await _db.SaveChangesAsync();
        var kept = await _db.Contracts.AsNoTracking().SingleAsync(c => c.Id == id);
        Assert.Equal([_tagged, _legal], QuoteApprovalChain.Read(kept.ReviewStepsJson).Select(s => s.ApproverUserId));

        await _contracts.TransitionStatusAsync(id, ContractStatus.Draft, _author, canSeeAll: true);
        Assert.Equal("CONTRACT_REVIEW_STEP_UNCHOSEN", await CodeOf(() => Send(_legal)));
        await Send(_otherLegal);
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
}
