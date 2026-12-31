using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Moq;
using NihomeBackend.Extensions;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ReplayRecordGuardTests
{
    private const int User = 5;
    private const int Record = 8;
    private static readonly IServiceProvider RequestServices = new ServiceCollection()
        .AddOpenApiServices().BuildServiceProvider();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LeadRechecksCurrentOwnerScope(bool allowed)
    {
        var leads = new Mock<ILeadService>();
        leads.Setup(service => service.GetAsync(Record, User, false, default))
            .ReturnsAsync(allowed ? new NihomeBackend.Models.DTOs.Responses.LeadResponse() : null);
        return Check(new LeadReplayGuard(leads.Object, Mock.Of<IPermissionService>()), allowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QuoteUsesWriteScopeEvenForAUserWhoCanReadTheQuote(bool allowed)
    {
        await using var db = DbContextFactory.Create();
        var documents = new Mock<IQuoteDocumentService>();
        documents.Setup(service => service.CanWriteAsync(Record, User, false, default)).ReturnsAsync(allowed);
        await Check(new QuoteReplayGuard(db, documents.Object, Mock.Of<IPermissionService>()), allowed);
    }

    [Fact]
    public async Task QuoteCreateRechecksTheSourceOpportunityOwner()
    {
        await using var db = DbContextFactory.Create();
        var opportunity = new Opportunity { Id = Record, OwnerUserId = User };
        db.Opportunities.Add(opportunity);
        await db.SaveChangesAsync();
        var guard = new QuoteReplayGuard(db, Mock.Of<IQuoteDocumentService>(), Mock.Of<IPermissionService>());
        var http = Request(guard, idKey: null, body: """{"opportunityId":8}""");
        Assert.Null(await guard.ValidateAsync(http));
        opportunity.OwnerUserId = 6;
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await guard.ValidateAsync(http));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task OpportunityCreateRechecksTheCustomerAndProject(bool allowed)
    {
        var opportunities = new Mock<IOpportunityService>();
        opportunities.Setup(service => service.CanUseReferencesAsync(8, 9, User, false, default))
            .ReturnsAsync(allowed);
        return Check(new OpportunityReplayGuard(opportunities.Object, Mock.Of<IPermissionService>()), allowed,
            idKey: null, operation: "References", body: """{"customerId":8,"operationalProjectId":9}""");
    }

    [Fact]
    public async Task ContractUploadRechecksOwnershipAndDoesNotUseGeneralProjectVisibility()
    {
        await using var db = DbContextFactory.Create();
        var contract = new Contract { Id = Record, OwnerUserId = User };
        db.Contracts.Add(contract);
        await db.SaveChangesAsync();
        var guard = new ContractReplayGuard(db, Mock.Of<IContractService>(),
            Mock.Of<IPermissionService>(), Mock.Of<IProjectAccessService>());
        await Check(guard, true);
        contract.OwnerUserId = 6;
        await db.SaveChangesAsync();
        await Check(guard, false);
    }

    [Fact]
    public async Task LinkingAQuoteRechecksItsContinuationOpportunity()
    {
        await using var db = DbContextFactory.Create();
        db.Contracts.Add(new Contract { Id = Record, OwnerUserId = User });
        await db.SaveChangesAsync();
        var contracts = new Mock<IContractService>();
        var guard = new ContractReplayGuard(db, contracts.Object,
            Mock.Of<IPermissionService>(), Mock.Of<IProjectAccessService>());
        var http = Request(guard, operation: "LinkQuote", body: """{"quoteId":9}""");
        Assert.IsType<NotFoundResult>(await guard.ValidateAsync(http));
        contracts.Setup(service => service.CanUseLinkedQuoteAsync(9, User, default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PaymentUpdateRechecksThePaymentAndRequestedContract(bool allowed)
    {
        var finance = new Mock<IFinanceService>();
        finance.Setup(service => service.CanAccessPaymentRequestAsync(Record, User, default)).ReturnsAsync(true);
        finance.Setup(service => service.CanUsePaymentContractAsync(9, 10, User, default)).ReturnsAsync(allowed);
        return Check(new PaymentRequestReplayGuard(finance.Object), allowed,
            operation: "Contract", body: """{"contractId":9,"vendorId":10}""");
    }

    [Fact]
    public async Task PaymentDecisionWithoutAPermissionFilterRechecksTheSavedActorsPermission()
    {
        var batches = new Mock<IPaymentBatchService>();
        var guard = new PaymentBatchReplayGuard(batches.Object);
        var http = Request(guard);
        http.Request.RouteValues["itemId"] = 9;
        Assert.IsType<ForbidResult>(await guard.ValidateAsync(http));
        batches.Setup(service => service.CanReplayDecisionAsync(Record, 9, User, default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComplaintUploadRechecksAccessForTheOriginalFileKind(bool allowed)
    {
        var complaints = new Mock<IProjectComplaintService>();
        complaints.Setup(service => service.CanChangeAsync(Record, User, "Upload", "CustomerConfirmation", default))
            .ReturnsAsync(allowed);
        var guard = new ComplaintReplayGuard(complaints.Object);
        var http = Request(guard, operation: "Upload");
        http.Request.ContentType = "multipart/form-data; boundary=test";
        http.Request.Form = new FormCollection(new Dictionary<string, StringValues> { ["kind"] = "CustomerConfirmation" });
        AssertScope(await guard.ValidateAsync(http), allowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TenderUsesTheSameScopeForEstimates(bool allowed)
    {
        var tenders = new Mock<ITenderService>();
        tenders.Setup(service => service.IsActiveAsync(Record, default)).ReturnsAsync(allowed);
        return Check(new TenderReplayGuard(tenders.Object), allowed, idKey: "tenderId");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SurveyRequiresManageScope(bool allowed)
    {
        var surveys = new Mock<ISurveyService>();
        surveys.Setup(service => service.CanAccessAsync(Record, User, true, default)).ReturnsAsync(allowed);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(User, "crm.surveys.manage.all", default)).ReturnsAsync(true);
        return Check(new SurveyReplayGuard(surveys.Object, permissions.Object), allowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task BasicDesignUploadRechecksUpdatePermission(bool allowed)
    {
        var access = new Mock<IProjectAccessService>();
        access.Setup(service => service.CanWriteDesignResourceAsync(User, DesignProjectResourceType.BasicDesignDoc,
            Record, DesignProjectAction.Update, default)).ReturnsAsync(allowed);
        return Check(new BasicDesignDocReplayGuard(access.Object), allowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ShopDrawingUploadRechecksUpdatePermission(bool allowed)
    {
        var access = new Mock<IProjectAccessService>();
        access.Setup(service => service.CanWriteDesignResourceAsync(User, DesignProjectResourceType.ShopDrawing,
            Record, DesignProjectAction.Update, default)).ReturnsAsync(allowed);
        return Check(new ShopDrawingReplayGuard(access.Object), allowed);
    }

    [Theory]
    [InlineData("Create", DesignProjectAction.Create)]
    [InlineData(null, DesignProjectAction.Update)]
    public async Task ConceptOptionUsesTheDossierActionsDesignPermission(string? operation, DesignProjectAction action)
    {
        var access = new Mock<IProjectAccessService>();
        access.Setup(service => service.ResolveDesignProjectIdAsync(DesignProjectResourceType.ConceptOption, Record, default))
            .ReturnsAsync(3);
        var guard = new ConceptOptionReplayGuard(access.Object);
        await Check(guard, false, operation: operation);
        access.Setup(service => service.HasDesignProjectPermissionAsync(User, 3, action, default, null)).ReturnsAsync(true);
        await Check(guard, true, operation: operation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PunchEvidenceRechecksConstructionRecordScope(bool allowed)
    {
        var access = new Mock<IProjectAccessService>();
        access.Setup(service => service.CanAccessConstructionRecordsAsync(User, ConstructionRecordType.PunchItem,
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { Record })), default)).ReturnsAsync(allowed);
        return Check(new PunchItemReplayGuard(access.Object), allowed);
    }

    [Fact]
    public async Task AnIssuedPermitUploadStillRequiresMarkIssued()
    {
        await using var db = DbContextFactory.Create();
        db.PermitChecklistItems.Add(new PermitChecklistItem { Id = Record, OperationalProjectId = 3 });
        await db.SaveChangesAsync();
        var access = new Mock<IProjectAccessService>();
        access.Setup(service => service.CanViewOperationalProjectAsync(User, 3, default)).ReturnsAsync(true);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(User, "permit.all-checklists.manage", default)).ReturnsAsync(true);
        var guard = new PermitReplayGuard(db, access.Object, permissions.Object);
        var http = Request(guard);
        http.Request.RouteValues["kind"] = nameof(PermitDocumentKind.IssuedPermit);
        Assert.IsType<ForbidResult>(await guard.ValidateAsync(http));
        permissions.Setup(service => service.HasAsync(User, "permit.checklists.mark-issued", default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RfiAssignmentRechecksTheQueueOwner(bool allowed)
    {
        var rfis = new Mock<IRfiService>();
        rfis.Setup(service => service.CanAssignAsync(Record, User, default)).ReturnsAsync(allowed);
        return Check(new RfiAssignmentReplayGuard(rfis.Object), allowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PermitDesignAssignmentRechecksTheQueueOwner(bool allowed)
    {
        var tasks = new Mock<IPermitDesignTaskService>();
        tasks.Setup(service => service.CanAssignAsync(Record, User, default)).ReturnsAsync(allowed);
        return Check(new PermitDesignAssignmentReplayGuard(tasks.Object), allowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EquipmentRequestUsesTheRequesterScopeWhenCompleting(bool allowed)
    {
        var requests = new Mock<IEquipmentRequestService>();
        requests.Setup(service => service.CanActAsync(Record, User, "Complete", default)).ReturnsAsync(allowed);
        return Check(new EquipmentRequestReplayGuard(requests.Object), allowed, "requestId", "Complete");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EquipmentTransferRechecksCancellationScope(bool allowed)
    {
        var transfers = new Mock<IEquipmentTransferService>();
        transfers.Setup(service => service.CanCancelAsync(Record, User, default)).ReturnsAsync(allowed);
        return Check(new EquipmentTransferReplayGuard(transfers.Object), allowed, "transferId");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EquipmentTransferConfirmationRechecksTheConfirmersPermission(bool allowed)
    {
        var transfers = new Mock<IEquipmentTransferService>();
        transfers.Setup(service => service.CanReplayConfirmationAsync(Record, default)).ReturnsAsync(allowed);
        return Check(new EquipmentTransferReplayGuard(transfers.Object), allowed, "transferId", "Confirm");
    }

    [Fact]
    public async Task RfqWithdrawalRechecksMembershipAndManagePermission()
    {
        var access = new Mock<IProjectAccessService>();
        var permissions = new Mock<IPermissionService>();
        var guard = new RfqSelectionReplayGuard(new RfqIdempotencyGuard(access.Object), permissions.Object);
        var http = Request(guard, idKey: "projectId", body: """{"decision":"Withdraw"}""");
        Assert.IsType<NotFoundResult>(await guard.ValidateAsync(http));
        access.Setup(service => service.CanViewOperationalProjectAsync(User, Record, default)).ReturnsAsync(true);
        Assert.IsType<ForbidResult>(await guard.ValidateAsync(http));
        permissions.Setup(service => service.HasAsync(User, "proc.rfqs.manage", default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
        access.Setup(service => service.CanViewOperationalProjectAsync(User, Record, default)).ReturnsAsync(false);
        var approval = Request(guard, idKey: "projectId", body: """{"decision":"Approve"}""");
        Assert.Null(await guard.ValidateAsync(approval));
    }

    [Fact]
    public async Task MasterScheduleReplayUsesTheSavedReviewersPermissionWithoutProjectMembership()
    {
        var schedule = new Mock<IProjectScheduleService>();
        var guard = new ProjectScheduleReplayGuard(schedule.Object, Mock.Of<IProjectAccessService>());
        var http = Request(guard, idKey: "projectId", operation: "Review");
        http.Request.RouteValues["revisionId"] = 9;
        Assert.IsType<ForbidResult>(await guard.ValidateAsync(http));
        schedule.Setup(service => service.CanReplayReviewAsync(Record, 9, default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    [Fact]
    public async Task ProjectClosureReplayChecksTheSavedDecider()
    {
        var closure = new Mock<IProjectClosureService>();
        var guard = new ProjectClosureReplayGuard(closure.Object);
        var http = Request(guard, idKey: "projectId");
        http.Request.RouteValues["gateId"] = 9;
        Assert.IsType<ForbidResult>(await guard.ValidateAsync(http));
        closure.Setup(service => service.CanReplayDecisionAsync(Record, 9, default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    [Fact]
    public async Task DesignReviewUpdateUsesTheTeamWriteRule()
    {
        var reviews = new Mock<IDesignReviewService>();
        var guard = new DesignReviewCommentIdempotencyGuard(reviews.Object);
        var http = Request(guard, idKey: "projectId", operation: "Update");
        http.Request.RouteValues["reviewId"] = 9;
        Assert.IsType<NotFoundResult>(await guard.ValidateAsync(http));
        reviews.Setup(service => service.CanWriteAsync(Record, 9, User, DesignProjectAction.Update, default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task WorkPackageFinancialReviewRechecksBusinessScope(bool allowed)
    {
        var packages = new Mock<IDepartmentWorkPackageService>();
        packages.Setup(service => service.CanWritePackageAsync(Record, User, "Finance", default)).ReturnsAsync(allowed);
        return Check(new WorkPackageReplayGuard(packages.Object), allowed, operation: "Finance");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkTaskPriorityRechecksTaskScopeWithinThePackage(bool allowed)
    {
        var packages = new Mock<IDepartmentWorkPackageService>();
        packages.Setup(service => service.CanWriteTaskAsync(Record, 9, User, "Priority", default)).ReturnsAsync(allowed);
        var guard = new WorkTaskReplayGuard(packages.Object);
        var http = Request(guard, operation: "Priority");
        http.Request.RouteValues["taskId"] = 9;
        AssertScope(await guard.ValidateAsync(http), allowed);
    }

    [Fact]
    public async Task KpiRechecksTheRequestedPersonsPeriod()
    {
        var kpi = new Mock<IKpiService>();
        var guard = new KpiReplayGuard(kpi.Object);
        var http = Request(guard, idKey: null, body: """{"year":2026,"month":12,"userId":9}""");
        Assert.IsType<ForbidResult>(await guard.ValidateAsync(http));
        kpi.Setup(service => service.CanViewAsync(2026, 12, User, 9, default)).ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    [Fact]
    public async Task VendorPortalRejectsTheSameInvitationAfterItExpires()
    {
        await using var db = DbContextFactory.Create();
        const string token = "test-invitation";
        var invitation = new RfqInvitation
        {
            Rfq = new Rfq { Status = RfqStatus.Issued },
            Vendor = new Vendor { IsActive = true, ApprovedAt = DateTime.UtcNow },
            PortalTokenExpiresAt = DateTime.UtcNow.AddDays(1),
            PortalTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
        };
        db.RfqInvitations.Add(invitation);
        await db.SaveChangesAsync();
        var service = new RfqService(db, null!, null!, NullLogger<RfqService>.Instance, null!, null!, null!, null!, null!);
        var guard = new VendorRfqReplayGuard(service);
        var http = Request(guard, idKey: null);
        http.User = new ClaimsPrincipal();
        http.Request.Headers["X-RFQ-Portal-Token"] = token;
        Assert.Null(await guard.ValidateAsync(http));
        invitation.PortalTokenExpiresAt = DateTime.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await guard.ValidateAsync(http));
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
    }

    private static DefaultHttpContext Request(IIdempotencyRequestGuard guard, string? idKey = "id",
        string? operation = null, string? body = null)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = RequestServices,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, User.ToString())])),
        };
        http.SetEndpoint(new Endpoint(null,
            new EndpointMetadataCollection(new ReplayGuardAttribute(guard.GetType()) { Operation = operation }), null));
        if (idKey is not null) http.Request.RouteValues[idKey] = Record;
        if (body is not null) http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return http;
    }

    private static async Task Check(IIdempotencyRequestGuard guard, bool allowed, string? idKey = "id",
        string? operation = null, string? body = null) =>
        AssertScope(await guard.ValidateAsync(Request(guard, idKey, operation, body)), allowed);

    private static void AssertScope(IActionResult? result, bool allowed)
    {
        if (allowed) Assert.Null(result);
        else Assert.IsType<NotFoundResult>(result);
    }
}
