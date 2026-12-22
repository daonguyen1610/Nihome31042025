using Moq;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace NihomeBackend.Tests.Services;

public sealed class BoqExcessTests
{
    [Theory]
    [InlineData(12, 10, 10, 2)]
    [InlineData(12, 0, 0, 12)]
    [InlineData(12, -3, 0, 12)]
    [InlineData(10, 10, 10, 0)]
    public void Split_sends_only_what_the_boq_still_allows(decimal requested, decimal remaining, decimal sent, decimal waiting) =>
        Assert.Equal((sent, waiting), BoqExcess.Split(requested, remaining));

    [Fact]
    public void Submit_needs_the_exact_split_the_server_computes()
    {
        List<BoqExcessRow> rows = [new(1, "VT-1", "m3", 12, 10, 2)];

        Assert.True(BoqExcess.NeedsConfirmation(rows, null));
        Assert.False(BoqExcess.NeedsConfirmation(rows, [new() { BoqLineId = 1, Sent = 10.0m }]));
        Assert.True(BoqExcess.NeedsConfirmation(rows, [new() { BoqLineId = 1, Sent = 4 }]));
        // A variation order freed the quantity after the preview: the old confirmation no longer applies.
        Assert.True(BoqExcess.NeedsConfirmation([], [new() { BoqLineId = 1, Sent = 10 }]));
        Assert.False(BoqExcess.NeedsConfirmation([], null));
    }

    [Fact]
    public void A_request_stops_waiting_once_it_is_sent()
    {
        var now = DateTime.UtcNow;
        var split = ResourceApprovalChain.Record(null, 1, BoqExcess.SplitState, "MR-2", now);
        var waiting = ResourceApprovalChain.Record(null, 1, BoqExcess.WaitingState, "MR-1", now);

        Assert.Null(BoqExcess.WaitingSource(null));
        Assert.Null(BoqExcess.WaitingSource(split));
        Assert.Equal("MR-1", BoqExcess.WaitingSource(waiting));
        Assert.Equal(string.Empty, BoqExcess.WaitingSource(
            ResourceApprovalChain.Record(null, 1, BoqExcess.WaitingState, null, now)));
        Assert.Null(BoqExcess.WaitingSource(ResourceApprovalChain.Record(waiting, 1, "PendingSiteCheck", null, now)));
        Assert.Null(BoqExcess.WaitingSource(ResourceApprovalChain.Record(waiting, 1, "PendingResourceSiteCheck", null, now)));
    }

    [Fact]
    public async Task A_variation_moves_waiting_site_requests_to_the_same_item_with_the_same_unit()
    {
        using var db = DbContextFactory.Create();
        ProjectBoqLine Line(int id, int revision, string item, string unit, decimal quantity) => new()
        {
            Id = id,
            ProjectBoqRevisionId = revision,
            ItemCode = item,
            Unit = unit,
            ApprovedQuantity = quantity,
        };
        db.ProjectBoqLines.AddRange(
            Line(1, 1, "STEEL", "tan", 10), Line(2, 1, "SAND", "m3", 10),
            Line(3, 2, "STEEL", "tan", 12), Line(4, 2, "SAND", "kg", 10));
        var waiting = ResourceApprovalChain.Record(null, 7, BoqExcess.WaitingState, "RR-1", DateTime.UtcNow);
        ConstructionResourceRequest Request(string code, int lineId) => new()
        {
            Code = code,
            OperationalProjectId = 5,
            Type = ConstructionResourceType.Material,
            Status = ConstructionReviewStatus.Draft,
            ProjectBoqLineId = lineId,
            CreatedByUserId = 7,
            ApprovalHistoryJson = waiting,
        };
        var moved = Request("RR-2", 1);
        var unitChanged = Request("RR-3", 2);
        db.ConstructionResourceRequests.AddRange(moved, unitChanged);
        await db.SaveChangesAsync();

        var released = await BoqExcess.RelinkAsync(db, 5, 2, CancellationToken.None);

        Assert.Equal(3, moved.ProjectBoqLineId);
        Assert.Equal(2, unitChanged.ProjectBoqLineId);
        Assert.Equal("RR-2", Assert.Single(released).Code);
    }

    [Fact]
    public async Task A_reviewer_outside_the_project_gets_no_notice_and_nobody_gets_a_link_they_cannot_open()
    {
        using var db = DbContextFactory.Create();
        const int manager = 1, outsider = 2;
        db.OperationalProjects.Add(new OperationalProject { Id = 5, Code = "PJ-5", ProjectManagerUserId = manager });
        db.Users.AddRange(
            new ApplicationUser { Id = manager, IsActive = true, PhoneNumber = "0900000001" },
            new ApplicationUser { Id = outsider, IsActive = true, PhoneNumber = "0900000002" });
        db.ProjectBoqLines.Add(new() { Id = 1, ProjectBoqRevisionId = 3, ItemCode = "STEEL", Unit = "tan" });
        await db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                BoqLimitNotices.CmReviewPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { manager, outsider });
        foreach (var code in new[] { BoqLimitNotices.SiteTeamPermission, ProcurementService.BuyerPermission,
                     BoqLimitNotices.VariationViewPermission, BoqLimitNotices.BoqViewPermission, "request.view" })
            permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                    code, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HashSet<int>());
        var notifications = new Mock<INotificationService>();

        var told = await BoqLimitNotices.SendRedAsync(db, permissions.Object, notifications.Object, null, 5,
            EntityTypes.MaterialRequest, 9, "MR-9", [1], "/request", "request.view");

        Assert.Equal([manager], told);
        var call = Assert.Single(notifications.Invocations,
            x => x.Method.Name == nameof(INotificationService.NotifyManyFromTemplateAsync) &&
                ((IEnumerable<int>)x.Arguments[0]).Any());
        // May open nothing: told, with no link to a refusal.
        Assert.DoesNotContain(call.Arguments, x => x is string text && text.StartsWith('/'));
    }
}
