using Moq;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using nihomebackend.tests.Helpers;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class ResourceApprovalChainTests
{
    private static QuoteApprovalChainStepResponse Step(int order, int id) =>
        new(order, $"Step {order}", $"rule-{order}", 24,
            [new QuoteApprovalCandidateResponse(id, $"User {id}", "", "", null, null, null)]);

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task LegacyMaterialRequest_DeniesIneligibleApproversInInboxDetailAndDecision(
        bool onProject, bool canView, bool requiresBoard)
    {
        await using var db = DbContextFactory.Create();
        var role = new Role { Code = "MR_TEST", Name = "MR test" };
        void Grant(string module, string action) => role.RolePermissions.Add(
            new RolePermission { Permission = new Permission { Module = module, Action = action } });
        Grant("proc.material-requests", "approve");
        // Within limit A the board may decide too, so that case uses someone who is neither PM nor board.
        if (requiresBoard) Grant("approval.material-requests", "over-limit");
        if (canView) Grant("proc.material-requests", "view");
        var approver = new ApplicationUser { Email = "approver@nicon.vn", RoleEntity = role };
        db.Users.Add(approver);
        await db.SaveChangesAsync();
        var request = new MaterialRequest
        {
            OperationalProject = new OperationalProject { ProjectManagerUserId = 99, CreatedByUserId = onProject ? approver.Id : 99 },
            SiteRequesterUserId = 99,
            Status = MaterialRequestStatus.Submitted,
            RequiresBoardApproval = requiresBoard,
        };
        db.MaterialRequests.Add(request);
        await db.SaveChangesAsync();
        var permissions = new PermissionService(db);
        var inbox = new PendingApprovalService(db, permissions, null!, null!, null!);
        var service = new ProcurementService(db, Mock.Of<INotificationService>(), Mock.Of<IMaterialAlertService>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProcurementService>.Instance, permissions);

        Assert.Empty(await inbox.WaitingForAsync(approver.Id, [PendingApprovalSources.MaterialRequest], default));
        Assert.False(await service.MayDecideStoredMaterialRequestAsync(request.OperationalProjectId, request.Id, approver.Id, default));
        var error = await Assert.ThrowsAsync<ProcurementOperationException>(() => service.DecideMaterialRequestAsync(
            request.OperationalProjectId, request.Id, new ProcurementDecisionRequest { Approved = true }, approver.Id));
        Assert.Equal(requiresBoard ? "RESOURCE_APPROVAL_WRONG_DECIDER" : "PROJECT_RECORD_PM_OR_BOARD_ONLY", error.Code);
        Assert.Equal(MaterialRequestStatus.Submitted, request.Status);
    }

    [Fact]
    public void Pick_StartsOnlyTheSiteCheckAndKeepsSelections()
    {
        var now = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
        var steps = ResourceApprovalChain.Pick([Step(1, 20), Step(2, 30)], [20, 30], now);

        Assert.Equal(20, steps[0].ApproverUserId);
        Assert.Equal(now, steps[0].StartedAt);
        Assert.Equal(30, steps[1].ApproverUserId);
        Assert.Null(steps[1].StartedAt);
        Assert.All(steps, step => Assert.Null(step.DecidedAt));
    }

    [Theory]
    [InlineData(20, 20, "RESOURCE_APPROVAL_DISTINCT_APPROVERS_REQUIRED")]
    [InlineData(21, 30, "RESOURCE_APPROVAL_CANDIDATE_REQUIRED")]
    [InlineData(20, 31, "RESOURCE_APPROVAL_CANDIDATE_REQUIRED")]
    public void Pick_RejectsSamePersonOrSomeoneOutsideTheStep(int site, int final, string code)
    {
        var ex = Assert.Throws<ProcurementOperationException>(() =>
            ResourceApprovalChain.Pick([Step(1, 20), Step(2, 30)], [site, final], DateTime.UtcNow));
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public void Pick_NamesTheStepNobodyCanTake_BeforeAskingForTwoPeople()
    {
        var empty = new QuoteApprovalChainStepResponse(2, "PM duyệt", "rule-2", 48, []);

        var ex = Assert.Throws<ProcurementOperationException>(() =>
            ResourceApprovalChain.Pick([Step(1, 20), empty], [20], DateTime.UtcNow));

        Assert.Equal("RESOURCE_APPROVAL_CANDIDATE_REQUIRED", ex.Code);
        Assert.Contains("PM duyệt", ex.Message);
    }

    [Fact]
    public async Task SharedBoq_ReservesAcrossTypes_AndDoesNotCountTransferredSourceTwice()
    {
        await using var db = DbContextFactory.Create();
        var revision = new ProjectBoqRevision { OperationalProjectId = 1, RevisionNumber = 1, Status = ProjectBoqRevisionStatus.Approved };
        var line = new ProjectBoqLine { ProjectBoqRevision = revision, ItemCode = "SHARED", Unit = "set", ApprovedQuantity = 10 };
        var mr = new MaterialRequest
        {
            OperationalProjectId = 1,
            Status = MaterialRequestStatus.Submitted,
            Lines = [new MaterialRequestLine { ProjectBoqLine = line, RequestedQuantity = 4 }]
        };
        db.MaterialRequests.Add(mr);
        await db.SaveChangesAsync();
        var machine = new ConstructionResourceRequest
        {
            Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = line.Id, Quantity = 3 }],
            OperationalProjectId = 1,
            Type = ConstructionResourceType.Equipment,
            Status = ConstructionReviewStatus.PendingResourceSiteCheck
        };
        db.ConstructionResourceRequests.AddRange(machine,
            new ConstructionResourceRequest
            {
                Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = line.Id, Quantity = 2 }],
                OperationalProjectId = 1,
                Type = ConstructionResourceType.Labour,
                Status = ConstructionReviewStatus.ResourceApproved
            },
            new ConstructionResourceRequest
            {
                Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = line.Id, Quantity = 4 }],
                OperationalProjectId = 1,
                Type = ConstructionResourceType.Material,
                Status = ConstructionReviewStatus.MaterialRequestSubmitted
            });
        await db.SaveChangesAsync();

        Assert.Equal(9, (await ResourceBoqCommitments.ReadAsync(db, [line.Id], default))[line.Id]);
        Assert.Equal(6, (await ResourceBoqCommitments.ReadAsync(db, [line.Id], default, excludeResourceRequestId: machine.Id))[line.Id]);
        Assert.Equal(5, (await ResourceBoqCommitments.ReadAsync(db, [line.Id], default, excludeMaterialRequestId: mr.Id))[line.Id]);
    }

    [Theory]
    [InlineData(14.99, BoqUsageLevel.Normal)]
    [InlineData(15, BoqUsageLevel.Yellow)]
    [InlineData(25, BoqUsageLevel.Orange)]
    [InlineData(30, BoqUsageLevel.Orange)]
    [InlineData(30.01, BoqUsageLevel.Red)]
    public async Task MrPicker_CountsSiteChecksAcrossRevisions_AndKeepsTheApprovedBalance(
        decimal pending, BoqUsageLevel expected)
    {
        await using var db = DbContextFactory.Create();
        ProjectBoqLine AddLine(int project, int version, decimal quantity)
        {
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = project,
                RevisionNumber = version,
                Status = ProjectBoqRevisionStatus.Approved,
                ApprovedAt = DateTime.UnixEpoch.AddDays(version),
            };
            var line = new ProjectBoqLine { ProjectBoqRevision = revision, ItemCode = "STEEL", Unit = "kg", ApprovedQuantity = quantity };
            db.ProjectBoqLines.Add(line);
            return line;
        }

        db.OperationalProjects.AddRange(
            new OperationalProject { Id = 1, Code = "P1", Name = "Site 1", ProjectManagerUserId = 1 },
            new OperationalProject { Id = 2, Code = "P2", Name = "Site 2", ProjectManagerUserId = 2 });
        var previous = AddLine(1, 1, 80);
        var current = AddLine(1, 2, 100);
        var other = AddLine(2, 1, 100);
        await db.SaveChangesAsync();

        void Request(ProjectBoqLine line, decimal quantity, MaterialRequestStatus status) =>
            db.MaterialRequests.Add(new MaterialRequest
            {
                OperationalProjectId = line.ProjectBoqRevision.OperationalProjectId,
                Status = status,
                Lines = [new MaterialRequestLine { ProjectBoqLine = line, RequestedQuantity = quantity }]
            });
        Request(previous, 50, MaterialRequestStatus.Approved);
        Request(previous, 10, MaterialRequestStatus.Submitted);
        Request(current, pending, MaterialRequestStatus.PendingSiteCheck);
        Request(current, 40, MaterialRequestStatus.ReturnedForRevision);
        Request(current, 50, MaterialRequestStatus.Draft);
        Request(other, 60, MaterialRequestStatus.Submitted);
        db.ConstructionResourceRequests.Add(new ConstructionResourceRequest
        {
            Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = current.Id, Quantity = 10 }],
            OperationalProjectId = 1,
            Type = ConstructionResourceType.Material,
            Status = ConstructionReviewStatus.PendingResourceSiteCheck
        });
        await db.SaveChangesAsync();

        var service = new ProcurementService(db, Mock.Of<INotificationService>(), Mock.Of<IMaterialAlertService>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProcurementService>.Instance, Mock.Of<IPermissionService>());
        var list = await service.ListMaterialRequestsAsync(1, new MaterialRequestListParams { Status = MaterialRequestStatus.Fulfilled });
        var option = Assert.Single(list.CurrentApprovedBoq!.Lines);
        Assert.Equal(current.Id, option.Id);
        Assert.Equal(expected, option.BoqUsageLevel);
        Assert.Equal(50m, option.RemainingQuantity);
    }
}
