using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models;
using nihomebackend.tests.Helpers;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class ResourceApprovalChainTests
{
    private static QuoteApprovalChainStepResponse Step(int order, int id) =>
        new(order, $"Step {order}", $"rule-{order}", 24,
            [new QuoteApprovalCandidateResponse(id, $"User {id}", "", "", null, null, null)]);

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
            OperationalProjectId = 1,
            ProjectBoqLineId = line.Id,
            Type = ConstructionResourceType.Equipment,
            Quantity = 3,
            Status = ConstructionReviewStatus.PendingResourceSiteCheck
        };
        db.ConstructionResourceRequests.AddRange(machine,
            new ConstructionResourceRequest
            {
                OperationalProjectId = 1,
                ProjectBoqLineId = line.Id,
                Type = ConstructionResourceType.Labour,
                Quantity = 2,
                Status = ConstructionReviewStatus.ResourceApproved
            },
            new ConstructionResourceRequest
            {
                OperationalProjectId = 1,
                ProjectBoqLineId = line.Id,
                Type = ConstructionResourceType.Material,
                Quantity = 4,
                Status = ConstructionReviewStatus.MaterialRequestSubmitted
            });
        await db.SaveChangesAsync();

        Assert.Equal(9, (await ResourceBoqCommitments.ReadAsync(db, [line.Id], default))[line.Id]);
        Assert.Equal(6, (await ResourceBoqCommitments.ReadAsync(db, [line.Id], default, excludeResourceRequestId: machine.Id))[line.Id]);
        Assert.Equal(5, (await ResourceBoqCommitments.ReadAsync(db, [line.Id], default, excludeMaterialRequestId: mr.Id))[line.Id]);
    }
}
