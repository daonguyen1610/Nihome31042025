using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class ProjectScheduleDelayKpiTests
{
    private const int ManagerId = 11;
    private const int OtherManagerId = 12;

    [Fact]
    public async Task Metric_uses_the_last_snapshot_of_the_month_for_each_project_the_user_managed()
    {
        await using var db = CreateDb();
        AddProject(db, 1, "PJ-A");
        AddProject(db, 2, "PJ-B");
        AddSnapshot(db, 1, ManagerId, new DateOnly(2026, 8, 10), plan: 40, actual: 30);
        AddSnapshot(db, 1, ManagerId, new DateOnly(2026, 8, 28), plan: 60, actual: 50);
        AddSnapshot(db, 2, ManagerId, new DateOnly(2026, 8, 20), plan: 50, actual: 45);
        await db.SaveChangesAsync();

        var source = await LoadAsync(db, ManagerId, 2026, 8);

        Assert.Equal(new[] { 5m, 10m }, source.Records.Select(record => record.Value).Order().ToArray());
        Assert.All(source.Records, record => Assert.Equal(nameof(ProjectScheduleProgressSnapshot), record.Type));
    }

    [Fact]
    public async Task Metric_counts_a_project_that_is_ahead_of_plan_as_no_delay()
    {
        await using var db = CreateDb();
        AddProject(db, 1, "PJ-A");
        AddSnapshot(db, 1, ManagerId, new DateOnly(2026, 8, 28), plan: 40, actual: 55);
        await db.SaveChangesAsync();

        var source = await LoadAsync(db, ManagerId, 2026, 8);

        Assert.Equal(0m, Assert.Single(source.Records).Value);
    }

    [Fact]
    public async Task Metric_follows_the_manager_recorded_at_capture_not_the_current_one()
    {
        await using var db = CreateDb();
        AddProject(db, 1, "PJ-A");
        AddSnapshot(db, 1, ManagerId, new DateOnly(2026, 8, 28), plan: 60, actual: 50);
        await db.SaveChangesAsync();
        (await db.OperationalProjects.SingleAsync()).ProjectManagerUserId = OtherManagerId;
        await db.SaveChangesAsync();

        Assert.Single((await LoadAsync(db, ManagerId, 2026, 8)).Records);
        Assert.Empty((await LoadAsync(db, OtherManagerId, 2026, 8)).Records);
    }

    [Fact]
    public async Task Metric_after_a_hand_over_counts_only_for_the_manager_on_the_last_snapshot()
    {
        await using var db = CreateDb();
        AddProject(db, 1, "PJ-A");
        AddSnapshot(db, 1, ManagerId, new DateOnly(2026, 8, 10), plan: 40, actual: 30);
        AddSnapshot(db, 1, OtherManagerId, new DateOnly(2026, 8, 28), plan: 60, actual: 55);
        await db.SaveChangesAsync();

        Assert.Empty((await LoadAsync(db, ManagerId, 2026, 8)).Records);
        Assert.Equal(5m, Assert.Single((await LoadAsync(db, OtherManagerId, 2026, 8)).Records).Value);
    }

    [Fact]
    public async Task Metric_has_no_record_for_a_month_without_a_snapshot()
    {
        await using var db = CreateDb();
        AddProject(db, 1, "PJ-A");
        AddSnapshot(db, 1, ManagerId, new DateOnly(2026, 7, 31), plan: 60, actual: 50);
        await db.SaveChangesAsync();

        Assert.Empty((await LoadAsync(db, ManagerId, 2026, 8)).Records);
    }

    private static Task<KpiSource> LoadAsync(AppDbContext db, int userId, int year, int month) =>
        KpiMetrics.All["ProjectScheduleDelay"].Load!(new KpiMetricContext(db, userId, 1,
            new KpiPeriod { UserId = userId, Year = year, Month = month }, new KpiSettings(), TimeZoneInfo.Utc, default));

    private static void AddProject(AppDbContext db, int id, string code) =>
        db.OperationalProjects.Add(new OperationalProject
        {
            Id = id,
            Code = code,
            Name = $"Dự án {code}",
            CustomerId = 1,
            CreatedByUserId = ManagerId,
            ProjectManagerUserId = ManagerId,
            Status = OperationalProjectStatus.Active,
        });

    private static void AddSnapshot(AppDbContext db, int projectId, int managerId, DateOnly day, decimal plan, decimal actual) =>
        db.ProjectScheduleProgressSnapshots.Add(new ProjectScheduleProgressSnapshot
        {
            OperationalProjectId = projectId,
            RevisionId = 1,
            ProjectManagerUserId = managerId,
            AsOfDate = day,
            PlanPercent = plan,
            ActualPercent = actual,
            DelayPercent = plan - actual,
            RowVersion = [1],
        });

    private static AppDbContext CreateDb() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"project-schedule-kpi-{Guid.NewGuid()}").Options);
}
