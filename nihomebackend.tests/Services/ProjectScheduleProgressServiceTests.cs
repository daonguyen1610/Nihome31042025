using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class ProjectScheduleProgressServiceTests
{
    private const int ProjectId = 42;
    private const int ManagerId = 11;
    private const int SenderId = 12;

    [Fact]
    public async Task Capture_saves_one_snapshot_per_day_and_tells_the_pm_and_sender_once()
    {
        var (db, notifications, service, today) = await SeedLateProjectAsync();

        await service.CaptureAsync(ProjectId, today, default);
        await service.CaptureAsync(ProjectId, today, default);

        var snapshot = await db.ProjectScheduleProgressSnapshots.AsNoTracking().SingleAsync();
        Assert.Equal(ManagerId, snapshot.ProjectManagerUserId);
        Assert.True(snapshot.IsDelayed);
        Assert.Equal(50m, snapshot.PlanPercent);
        Assert.Equal(20m, snapshot.ActualPercent);
        Assert.Equal(30m, snapshot.DelayPercent);
        Assert.Equal(5m, snapshot.ThresholdPercent);
        VerifyNotified(notifications, Times.Once());
    }

    [Fact]
    public async Task Capture_does_not_repeat_the_notice_while_the_project_stays_late()
    {
        var (_, notifications, service, today) = await SeedLateProjectAsync();

        await service.CaptureAsync(ProjectId, today, default);
        await service.CaptureAsync(ProjectId, today.AddDays(1), default);

        VerifyNotified(notifications, Times.Once());
    }

    [Fact]
    public async Task Capture_notifies_again_when_the_project_recovers_and_turns_late_again()
    {
        var (db, notifications, service, today) = await SeedLateProjectAsync();
        await service.CaptureAsync(ProjectId, today, default);

        var task = await db.DepartmentWorkTasks.SingleAsync();
        task.ProgressPercent = 70;
        await db.SaveChangesAsync();
        await service.CaptureAsync(ProjectId, today.AddDays(1), default);
        task.ProgressPercent = 10;
        await db.SaveChangesAsync();
        await service.CaptureAsync(ProjectId, today.AddDays(2), default);

        VerifyNotified(notifications, Times.Exactly(2));
    }

    [Fact]
    public async Task Capture_surfaces_a_failed_notice_so_the_run_is_retried()
    {
        var (_, notifications, service, today) = await SeedLateProjectAsync();
        notifications.Setup(item => item.NotifyManyFromTemplateAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>?>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("mail down"));

        // On SQL Server the snapshot sits in the same transaction and rolls back with the notice;
        // the next hourly run then finds the project newly late and tells the people again.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CaptureAsync(ProjectId, today, default));
    }

    [Fact]
    public async Task Capture_writes_nothing_while_no_work_is_linked()
    {
        var (db, notifications, service, today) = await SeedLateProjectAsync();
        db.DepartmentWorkTasks.RemoveRange(db.DepartmentWorkTasks);
        await db.SaveChangesAsync();

        await service.CaptureAsync(ProjectId, today, default);

        Assert.Empty(db.ProjectScheduleProgressSnapshots);
        VerifyNotified(notifications, Times.Never());
    }

    [Fact]
    public async Task Capture_skips_a_project_that_is_not_active()
    {
        var (db, notifications, service, today) = await SeedLateProjectAsync();
        (await db.OperationalProjects.SingleAsync()).Status = OperationalProjectStatus.OnHold;
        await db.SaveChangesAsync();

        await service.CaptureAsync(ProjectId, today, default);

        Assert.Empty(db.ProjectScheduleProgressSnapshots);
        VerifyNotified(notifications, Times.Never());
    }

    [Fact]
    public async Task Get_says_not_published_while_no_schedule_is_published()
    {
        var (db, _, service, _) = await SeedLateProjectAsync();
        (await db.ProjectScheduleRevisions.SingleAsync()).Status = ProjectScheduleRevisionStatus.Draft;
        await db.SaveChangesAsync();

        var response = await service.GetAsync(ProjectId, ManagerId, default);

        Assert.Equal(ProjectScheduleProgressService.NotPublishedStatus, response!.Status);
        Assert.Empty(response.Rows);
    }

    [Fact]
    public async Task Get_separates_parent_and_unlinked_site_work_from_the_department_leaf()
    {
        var (db, _, service, today) = await SeedLateProjectAsync();
        var revision = await db.ProjectScheduleRevisions.Include(x => x.Items).SingleAsync();
        var leaf = revision.Items.Single();
        var parent = Guid.NewGuid();
        db.ProjectScheduleNodes.Add(new ProjectScheduleNode { Id = parent, OperationalProjectId = ProjectId });
        leaf.ParentNodeId = parent;
        leaf.WbsCode = "1.1";
        revision.Items.Add(new ProjectScheduleItem
        {
            NodeId = parent,
            WbsCode = "1",
            Title = "Phần móng",
            PlannedStart = leaf.PlannedStart,
            PlannedEnd = leaf.PlannedEnd,
        });
        db.ConstructionTasks.AddRange(
            new ConstructionTask
            {
                OperationalProjectId = ProjectId,
                TaskCode = "CT-01",
                Name = "Đổ bê tông",
                ProjectScheduleNodeId = parent,
                PlannedStart = leaf.PlannedStart,
                PlannedEnd = today,
                Status = ConstructionTaskStatus.InProgress,
                ProgressPercent = 60,
            },
            new ConstructionTask
            {
                OperationalProjectId = ProjectId,
                TaskCode = "CT-02",
                Name = "Lắp cốt thép",
                PlannedStart = leaf.PlannedStart,
                PlannedEnd = today.AddDays(-1),
            });
        await db.SaveChangesAsync();

        var result = await service.GetAsync(ProjectId, ManagerId, default);

        var site = Assert.Single(result!.SubPlans, row => row.Key == "construction");
        Assert.Equal(1, site.UncountedCount);
        Assert.Null(site.ActualPercent);
        Assert.Equal(0, site.LinkedCount);
        Assert.Equal(1, site.OverdueCount);
        Assert.Equal(1, site.UnlinkedOpenCount);
        var department = Assert.Single(result.SubPlans, row => row.Kind == "Department");
        Assert.Equal(20m, department.ActualPercent);
        Assert.Equal(department.Key, Assert.Single(Assert.Single(result.Rows).SubPlanKeys));
        Assert.Equal(20m, result.ActualPercent);
    }

    [Fact]
    public async Task Get_returns_nothing_when_the_caller_cannot_read_the_schedule()
    {
        var (_, _, service, _) = await SeedLateProjectAsync(canRead: false);

        Assert.Null(await service.GetAsync(ProjectId, ManagerId, default));
    }

    [Fact]
    public async Task Get_hides_quantity_from_a_caller_without_the_QS_view_permission()
    {
        var (_, _, service, _) = await SeedLateProjectAsync(canViewQs: false);

        var response = await service.GetAsync(ProjectId, ManagerId, default);

        Assert.Equal("Hidden", response!.Quantity.State);
        Assert.Equal("Delayed", response.Status);
        Assert.Equal(30m, response.DelayPercent);
        Assert.Equal("Delayed", Assert.Single(response.Rows).Status);
    }

    private static void VerifyNotified(Mock<INotificationService> notifications, Times times) =>
        notifications.Verify(service => service.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.OrderBy(id => id).SequenceEqual(new[] { ManagerId, SenderId })),
            ProjectScheduleProgressService.DelayedTemplateCode, It.IsAny<IDictionary<string, string>>(),
            nameof(OperationalProject), ProjectId, It.IsAny<string>(), It.IsAny<string>()), times);

    /// <summary>A 10-day leaf item, 5 days in, so the plan is 50%; one linked task is at 20%.</summary>
    [Fact]
    public async Task Get_counts_quantity_waiting_for_a_VO_only_once_it_is_billed()
    {
        var (db, _, service, _) = await SeedLateProjectAsync();
        db.ProjectBoqRevisions.Add(new ProjectBoqRevision
        {
            Id = 1,
            OperationalProjectId = ProjectId,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            Lines = [new ProjectBoqLine { ItemCode = "STEEL", Unit = "tấn", ApprovedQuantity = 1000m, BudgetUnitPrice = 1m }],
        });
        db.ConstructionQsBatches.Add(new ConstructionQsBatch
        {
            OperationalProjectId = ProjectId,
            Code = "QS-1",
            Direction = ConstructionQsDirection.Upstream,
            Status = ConstructionReviewStatus.CmApproved,
            RecordState = ConstructionQsRecordState.Active,
            IsActiveLineage = true,
            Lines = [new ConstructionQsBatchLine { ItemCode = "STEEL", Unit = "tấn", Quantity = 500m, PendingVoQuantity = 100m }],
        });
        // The waiting 100 is billed in a later batch once the client confirms the VO.
        db.ConstructionQsBatches.Add(new ConstructionQsBatch
        {
            OperationalProjectId = ProjectId,
            Code = "QS-2",
            Direction = ConstructionQsDirection.Upstream,
            Status = ConstructionReviewStatus.CmApproved,
            RecordState = ConstructionQsRecordState.Active,
            IsActiveLineage = true,
            Lines = [new ConstructionQsBatchLine { ItemCode = "STEEL", Unit = "tấn", Quantity = 100m }],
        });
        await db.SaveChangesAsync();

        var response = await service.GetAsync(ProjectId, ManagerId, default);

        Assert.Equal(60m, response!.Quantity.Percent);
    }

    private static async Task<(AppDbContext Db, Mock<INotificationService> Notifications, ProjectScheduleProgressService Service, DateOnly Today)>
        SeedLateProjectAsync(bool canRead = true, bool canViewQs = true)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"project-schedule-progress-{Guid.NewGuid()}").Options);
        db.SiteSettings.Add(new SiteSettings
        {
            SiteName = "Nihome",
            PrimaryEmail = "n@n.vn",
            NotificationEmail = "n@n.vn",
            CmScheduleDelayThresholdPercent = 5m,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        var today = await DisplaySettings.TodayAsync(db, default);
        db.Users.AddRange(User(ManagerId, "0900000011"), User(SenderId, "0900000012"));
        db.OperationalProjects.Add(new OperationalProject
        {
            Id = ProjectId,
            Code = "PJ-644",
            Name = "Dự án kiểm thử",
            CustomerId = 1,
            CreatedByUserId = SenderId,
            Status = OperationalProjectStatus.Active,
            ProjectManagerUserId = ManagerId,
        });
        var node = Guid.NewGuid();
        db.ProjectScheduleNodes.Add(new ProjectScheduleNode { Id = node, OperationalProjectId = ProjectId });
        db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision
        {
            Id = 1,
            OperationalProjectId = ProjectId,
            Version = 3,
            Status = ProjectScheduleRevisionStatus.Published,
            CreatedByUserId = SenderId,
            SubmittedByUserId = SenderId,
            RowVersion = [1],
            Items =
            [
                new ProjectScheduleItem
                {
                    NodeId = node, WbsCode = "1", Title = "Thi công móng",
                    PlannedStart = today.AddDays(-4), PlannedEnd = today.AddDays(5),
                },
            ],
        });
        db.DepartmentWorkPackages.Add(new DepartmentWorkPackage
        {
            Id = 1,
            Code = "WP-1",
            Name = "Gói việc",
            DepartmentRoleGroup = new() { Code = "PROCUREMENT", LabelKey = "rbac.group.procurement" },
            OperationalProjectId = ProjectId,
            Status = WorkPackageStatus.Active,
            Tasks = [new DepartmentWorkTask { Id = 1, Title = "Ép cọc", ProjectScheduleNodeId = node, Status = WorkTaskStatus.InProgress, ProgressPercent = 20 }],
        });
        await db.SaveChangesAsync();

        var schedules = new Mock<IProjectScheduleService>();
        schedules.Setup(service => service.CanReadAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(canRead);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(It.IsAny<int>(), "construction.qs.view", It.IsAny<CancellationToken>()))
            .ReturnsAsync(canViewQs);
        var access = new Mock<IProjectAccessService>();
        access.Setup(service => service.CanViewOperationalProjectAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var notifications = new Mock<INotificationService>();
        var service = new ProjectScheduleProgressService(db, schedules.Object, permissions.Object, access.Object,
            Mock.Of<IDepartmentWorkPackageService>(), notifications.Object,
            new BoqComparisonService(db));
        return (db, notifications, service, today);
    }

    private static ApplicationUser User(int id, string phone) => new()
    {
        Id = id,
        PhoneNumber = phone,
        FullName = $"User {id}",
        Email = $"u{id}@example.com",
        Role = UserRole.USER,
        IsActive = true,
        PasswordHash = "x",
    };
}
