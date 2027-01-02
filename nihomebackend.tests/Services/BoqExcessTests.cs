using System.Globalization;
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
        // A repeated line, or a line with no quantity on an exhausted row, is not a confirmation.
        Assert.True(BoqExcess.NeedsConfirmation(rows,
            [new() { BoqLineId = 1, Sent = 10 }, new() { BoqLineId = 1, Sent = 10 }]));
        Assert.True(BoqExcess.NeedsConfirmation(rows, [null!]));
        Assert.True(BoqExcess.NeedsConfirmation([new(1, "VT-1", "m3", 2, 0, 2)], [new() { BoqLineId = 1 }]));
    }

    // A need date counts to the end of its day in Vietnam (UTC+7), whatever time it carries.
    [Theory]
    [InlineData("2026-12-22T00:00:00", "2026-12-22T00:00:01", true)] // 07:00 on the chosen day, sent after it
    [InlineData("2026-12-22T00:00:00", "2026-12-22T16:59:59", true)] // 23:59 on the chosen day
    [InlineData("2026-12-22T00:00:00", "2026-12-22T17:00:00", false)] // 00:00 the next day
    [InlineData("2026-12-21T17:00:00", "2026-12-22T10:00:00", true)] // company midnight sent by site screens
    [InlineData("2026-12-23T00:00:00", "2026-12-22T00:00:00", true)]
    public void A_need_date_counts_until_its_day_ends(string needBy, string nowUtc, bool ahead) =>
        Assert.Equal(ahead, ProcurementService.IsNeedDateAhead(
            DateTime.Parse(needBy, CultureInfo.InvariantCulture), DateTime.Parse(nowUtc, CultureInfo.InvariantCulture),
            TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh")));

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
            Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = lineId }],
            Code = code,
            OperationalProjectId = 5,
            Type = ConstructionResourceType.Material,
            Status = ConstructionReviewStatus.Draft,
            CreatedByUserId = 7,
            ApprovalHistoryJson = waiting,
        };
        var moved = Request("RR-2", 1);
        var unitChanged = Request("RR-3", 2);
        db.ConstructionResourceRequests.AddRange(moved, unitChanged);
        await db.SaveChangesAsync();

        var released = await BoqExcess.RelinkAsync(db, 5, 2, CancellationToken.None);

        Assert.Equal(3, moved.Lines.Single().ProjectBoqLineId);
        Assert.Equal(2, unitChanged.Lines.Single().ProjectBoqLineId);
        Assert.Equal("RR-2", Assert.Single(released).Code);
    }

    [Fact]
    public async Task A_typed_reason_that_mentions_the_split_moves_nothing()
    {
        using var db = DbContextFactory.Create();
        db.ProjectBoqLines.AddRange(
            new() { Id = 1, ProjectBoqRevisionId = 1, ItemCode = "STEEL", Unit = "tan", ApprovedQuantity = 10 },
            new() { Id = 2, ProjectBoqRevisionId = 2, ItemCode = "STEEL", Unit = "tan", ApprovedQuantity = 12 });
        var typed = ResourceApprovalChain.Record(
            null, 7, "ResourceReturned", $"Trả lại, xem {BoqExcess.SplitState}", DateTime.UtcNow);
        var held = ResourceApprovalChain.Record(null, 7, BoqExcess.WaitingState, "MR-0", DateTime.UtcNow);
        MaterialRequest Material(string code, string history) => new()
        {
            Code = code,
            OperationalProjectId = 5,
            Status = MaterialRequestStatus.Draft,
            SiteRequesterUserId = 7,
            ApprovalHistoryJson = history,
            Lines = [new() { ProjectBoqLineId = 1, RequestedQuantity = 1 }],
        };
        var plain = Material("MR-1", typed);
        var waiting = Material("MR-2", held);
        var site = new ConstructionResourceRequest
        {
            Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = 1 }],
            Code = "RR-1",
            OperationalProjectId = 5,
            Type = ConstructionResourceType.Material,
            Status = ConstructionReviewStatus.ResourceReturned,
            CreatedByUserId = 7,
            ApprovalHistoryJson = typed,
        };
        db.AddRange(plain, waiting, site);
        await db.SaveChangesAsync();

        var released = await BoqExcess.RelinkAsync(db, 5, 2, CancellationToken.None);

        Assert.Equal(1, plain.Lines.Single().ProjectBoqLineId);
        Assert.Equal(1, site.Lines.Single().ProjectBoqLineId);
        Assert.Equal(2, waiting.Lines.Single().ProjectBoqLineId);
        Assert.Equal("MR-2", Assert.Single(released).Code);
    }

    [Fact]
    public async Task A_release_notice_reaches_only_creators_who_can_still_open_the_project()
    {
        using var db = DbContextFactory.Create();
        const int manager = 1, member = 2, leaver = 3;
        db.OperationalProjects.Add(new OperationalProject { Id = 5, Code = "PJ-5", ProjectManagerUserId = manager });
        db.OperationalProjectMembers.AddRange(
            new OperationalProjectMember { OperationalProjectId = 5, UserId = member, StartedAt = DateTime.UtcNow.AddDays(-2) },
            new OperationalProjectMember
            {
                OperationalProjectId = 5,
                UserId = leaver,
                StartedAt = DateTime.UtcNow.AddDays(-2),
                EndedAt = DateTime.UtcNow.AddDays(-1),
            });
        await db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        var notifications = new Mock<INotificationService>();
        // The first delivery that is allowed fails: the next creator is still told.
        notifications.Setup(x => x.NotifyFromTemplateAsync(manager, BoqLimitNotices.ReleasedTemplate,
                It.IsAny<IDictionary<string, string>>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("delivery"));
        BoqExcess.Released Release(int creator) => new(
            $"MR-{creator}", creator, EntityTypes.MaterialRequest, creator, "/request", "request.view");

        await BoqLimitNotices.SendReleasedAsync(db, permissions.Object, notifications.Object, null, 5,
            [Release(leaver), Release(manager), Release(member)]);

        Assert.Equal([manager, member], notifications.Invocations.Select(x => (int)x.Arguments[0]));
        // No right to open the request: told without a link.
        Assert.Null(notifications.Invocations[1].Arguments[5]);
    }

    [Fact]
    public async Task The_person_who_records_the_forecast_hears_Orange_and_lands_on_the_BOQ()
    {
        using var db = DbContextFactory.Create();
        const int manager = 1, siteQs = 2, forecastOnly = 3;
        db.OperationalProjects.Add(new OperationalProject { Id = 5, Code = "PJ-5", ProjectManagerUserId = manager });
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = 5,
            UserId = siteQs,
            StartedAt = DateTime.UtcNow.AddDays(-2),
        });
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = 5,
            UserId = forecastOnly,
            StartedAt = DateTime.UtcNow.AddDays(-2),
        });
        db.Users.AddRange(
            new ApplicationUser { Id = manager, IsActive = true, PhoneNumber = "0900000001" },
            new ApplicationUser { Id = siteQs, IsActive = true, PhoneNumber = "0900000002" },
            new ApplicationUser { Id = forecastOnly, IsActive = true, PhoneNumber = "0900000003" });
        var line = new ProjectBoqLine
        {
            Id = 1,
            ProjectBoqRevision = new ProjectBoqRevision { Id = 3, OperationalProjectId = 5 },
            ItemCode = "STEEL",
            Unit = "tan",
            ApprovedQuantity = 100m,
        };
        db.MaterialRequests.Add(new MaterialRequest
        {
            OperationalProjectId = 5,
            Code = "MR-1",
            Status = MaterialRequestStatus.Submitted,
            Lines = [new MaterialRequestLine { ProjectBoqLine = line, RequestedQuantity = 96m }],
        });
        await db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                ProcurementService.ForecastPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) =>
                ids.Where(id => id is siteQs or forecastOnly).ToHashSet());
        foreach (var code in new[] { BoqLimitNotices.BoqViewPermission, BoqLimitNotices.VariationViewPermission })
            permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                    code, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) =>
                    ids.Where(id => id == siteQs).ToHashSet());
        var notifications = new Mock<INotificationService>();

        await BoqLimitNotices.SendAsync(db, permissions.Object, notifications.Object, null, 5, [1]);

        var call = Assert.Single(notifications.Invocations,
            x => x.Method.Name == nameof(INotificationService.NotifyManyFromTemplateAsync) &&
                ((IEnumerable<int>)x.Arguments[0]).Contains(siteQs));
        Assert.Contains("/admin/procurement-control/projects/5/boq/3", call.Arguments);
        Assert.DoesNotContain(notifications.Invocations,
            x => x.Arguments[0] is IEnumerable<int> told && told.Contains(forecastOnly));
    }

    [Fact]
    public async Task A_failed_delivery_group_is_not_counted_as_told()
    {
        using var db = DbContextFactory.Create();
        const int manager = 1, member = 2;
        db.OperationalProjects.Add(new OperationalProject { Id = 5, Code = "PJ-5", ProjectManagerUserId = manager });
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = 5,
            UserId = member,
            StartedAt = DateTime.UtcNow.AddDays(-2),
        });
        db.Users.AddRange(
            new ApplicationUser { Id = manager, IsActive = true, PhoneNumber = "0900000001" },
            new ApplicationUser { Id = member, IsActive = true, PhoneNumber = "0900000002" });
        db.ProjectBoqLines.Add(new() { Id = 1, ProjectBoqRevisionId = 3, ItemCode = "STEEL", Unit = "tan" });
        db.NotificationTemplates.Add(new() { Code = BoqLimitNotices.RedTemplate });
        await db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                BoqLimitNotices.CmReviewPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { manager, member });
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "request.view", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { manager });
        var notifications = new Mock<INotificationService>();
        // The group with a link to the request is delivered; the group without a link fails.
        notifications.Setup(x => x.NotifyManyFromTemplateAsync(It.IsAny<IEnumerable<int>>(), BoqLimitNotices.RedTemplate,
                It.IsAny<IDictionary<string, string>>(), It.IsAny<string>(), It.IsAny<int?>(), null,
                It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("delivery"));

        var told = await BoqLimitNotices.SendRedAsync(db, permissions.Object, notifications.Object, null, 5,
            EntityTypes.MaterialRequest, 9, "MR-9", [1], "/request", "request.view");

        Assert.Equal([manager], told);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_reviewer_outside_the_project_gets_no_notice_and_nobody_gets_a_link_they_cannot_open(bool templateOn)
    {
        using var db = DbContextFactory.Create();
        const int manager = 1, outsider = 2;
        db.OperationalProjects.Add(new OperationalProject { Id = 5, Code = "PJ-5", ProjectManagerUserId = manager });
        db.Users.AddRange(
            new ApplicationUser { Id = manager, IsActive = true, PhoneNumber = "0900000001" },
            new ApplicationUser { Id = outsider, IsActive = true, PhoneNumber = "0900000002" });
        db.ProjectBoqLines.Add(new() { Id = 1, ProjectBoqRevisionId = 3, ItemCode = "STEEL", Unit = "tan" });
        db.NotificationTemplates.Add(new() { Code = BoqLimitNotices.RedTemplate, IsActive = templateOn });
        // A membership that is ending no longer opens the project, so it gets no code either.
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = 5,
            UserId = outsider,
            StartedAt = DateTime.UtcNow.AddDays(-2),
            EndedAt = DateTime.UtcNow.AddDays(1),
        });
        await db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                BoqLimitNotices.CmReviewPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { manager, outsider });
        permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                BoqLimitNotices.SiteTeamPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { outsider });
        foreach (var code in new[] { ProcurementService.BuyerPermission, ProcurementService.ForecastPermission,
                     BoqLimitNotices.VariationViewPermission, BoqLimitNotices.BoqViewPermission, "request.view" })
            permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                    code, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HashSet<int>());
        var notifications = new Mock<INotificationService>();

        var told = await BoqLimitNotices.SendRedAsync(db, permissions.Object, notifications.Object, null, 5,
            EntityTypes.MaterialRequest, 9, "MR-9", [1], "/request", "request.view");

        // A switched-off template tells nobody, so the Orange notice is not suppressed.
        if (!templateOn)
        {
            Assert.Empty(told);
            return;
        }

        Assert.Equal([manager], told);
        var call = Assert.Single(notifications.Invocations,
            x => x.Method.Name == nameof(INotificationService.NotifyManyFromTemplateAsync) &&
                ((IEnumerable<int>)x.Arguments[0]).Any());
        // May open nothing: told, with no link to a refusal.
        Assert.DoesNotContain(call.Arguments, x => x is string text && text.StartsWith('/'));
    }
}
