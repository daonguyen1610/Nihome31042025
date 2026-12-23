using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IWeeklySummaryService
{
    /// <summary>What the caller may see of one Project's week, or null when the Project is not visible.</summary>
    Task<WeeklySummaryResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct = default);
    /// <summary>Sends the notices that are due and returns how many went out.</summary>
    Task<int> SendDueAsync(DateTime utcNow, CancellationToken ct = default);
}

/// <summary>
/// QT-08 step 5: before the weekly meeting the system gathers last week's finished work, the overdue work and
/// what waits for the reader's approval. From Monday at the ADMIN time, each person who runs the meeting of an
/// Active Project gets one notice with the counts; a missed Monday is caught up later in the same week.
/// </summary>
public sealed class WeeklySummaryService(
    AppDbContext db,
    IPermissionService permissions,
    IProjectAccessService projectAccess,
    IDepartmentWorkPackageService packages,
    PendingApprovalService approvals,
    INotificationService notifications,
    ILogger<WeeklySummaryService> logger) : IWeeklySummaryService
{
    public const string TemplateCode = "project-meeting.weekly-summary";

    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static bool IsDue(DateTime localNow, TimeOnly sendTime) =>
        localNow.DayOfWeek != DayOfWeek.Monday || TimeOnly.FromDateTime(localNow) >= sendTime;

    public async Task<WeeklySummaryResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct = default)
    {
        if (!await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct)) return null;
        if (!await db.OperationalProjects.AsNoTracking().AnyAsync(project => project.Id == projectId, ct)) return null;
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        return await BuildAsync(projectId, callerUserId, zone, DateOnly.FromDateTime(DisplaySettings.TodayIn(zone)), ct);
    }

    public async Task<int> SendDueAsync(DateTime utcNow, CancellationToken ct = default)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, zone);
        var sendTime = await SiteSettingsService.GetWeeklySummaryTimeAsync(db, ct);
        if (!IsDue(localNow, sendTime)) return 0;
        var today = DateOnly.FromDateTime(localNow);
        var week = MondayOf(today);
        var projects = await db.OperationalProjects.AsNoTracking()
            .Where(project => project.Status == OperationalProjectStatus.Active)
            .Select(project => new ActiveProject(project.Id, project.Code, project.Name, project.ProjectManagerUserId))
            .ToListAsync(ct);
        if (projects.Count == 0) return 0;
        var managers = await permissions.ActiveHoldersAsync(db, ProjectMeetingService.ManagePermission, ct);

        var sent = 0;
        foreach (var project in projects)
        {
            // One project or person that fails must not stop the notices of the others.
            try
            {
                var team = await ProjectMeetingService.TeamIdsAsync(db, project.Id, project.ProjectManagerUserId, ct);
                var done = await db.ProjectWeeklySummarySends.AsNoTracking()
                    .Where(row => row.OperationalProjectId == project.Id && row.WeekStart == week)
                    .Select(row => row.UserId).ToListAsync(ct);
                foreach (var userId in team.Where(managers.Contains).Except(done))
                {
                    try
                    {
                        if (await SendOneAsync(project, userId, zone, today, utcNow, ct)) sent++;
                    }
                    catch (Exception error) when (error is not OperationCanceledException)
                    {
                        logger.LogError(error, "Weekly summary of project {ProjectId} failed for user {UserId}.",
                            project.Id, userId);
                        db.ChangeTracker.Clear();
                    }
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogError(error, "Weekly summaries of project {ProjectId} failed.", project.Id);
                db.ChangeTracker.Clear();
            }
        }
        return sent;
    }

    private sealed record ActiveProject(int Id, string Code, string Name, int? ProjectManagerUserId);

    private async Task<bool> SendOneAsync(
        ActiveProject project, int userId, TimeZoneInfo zone, DateOnly today, DateTime utcNow, CancellationToken ct)
    {
        if (!await projectAccess.CanViewOperationalProjectAsync(userId, project.Id, ct)) return false;
        var summary = await BuildAsync(project.Id, userId, zone, today, ct);
        // Recorded even with nothing to report, so the week is judged once per person.
        // Saved before the notice: the unique index lets only one pass send it.
        var record = new ProjectWeeklySummarySend
        {
            OperationalProjectId = project.Id,
            UserId = userId,
            WeekStart = MondayOf(today),
            SentAt = utcNow,
        };
        db.ProjectWeeklySummarySends.Add(record);
        await db.SaveChangesAsync(ct);
        if (summary.Completed.Count + summary.Overdue.Count + summary.PendingApprovals.Count == 0) return false;
        try
        {
            await notifications.NotifyFromTemplateAsync(userId, TemplateCode, new Dictionary<string, string>
            {
                ["projectCode"] = project.Code,
                ["projectName"] = project.Name,
                ["completed"] = Count(summary.Completed.Count),
                ["overdue"] = Count(summary.Overdue.Count),
                ["pending"] = Count(summary.PendingApprovals.Count),
            }, "OperationalProject", project.Id, $"/admin/operational-projects/{project.Id}?tab=meetings");
        }
        catch
        {
            // Nothing was delivered: forget the record so a later pass tries again this week.
            db.ChangeTracker.Clear();
            db.ProjectWeeklySummarySends.Remove(record);
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        return true;
    }

    private static string Count(int value) => value.ToString("#,##0", CultureInfo.InvariantCulture);

    private async Task<WeeklySummaryResponse> BuildAsync(
        int projectId, int userId, TimeZoneInfo zone, DateOnly today, CancellationToken ct)
    {
        var from = MondayOf(today).AddDays(-7);
        var to = from.AddDays(6);
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), zone);
        var toUtc = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
        // Planned dates are stored as UTC midnight of the business date.
        var todayStart = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var seesWork = await permissions.HasAsync(userId, "work.packages.view", ct);
        var rows = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => seesWork && task.WorkPackage.OperationalProjectId == projectId)
            // A parent task follows its subtasks, which are listed themselves.
            .Where(task => !task.Subtasks.Any(sub => sub.Status != WorkTaskStatus.Cancelled && sub.Status != WorkTaskStatus.Disabled))
            .Where(task =>
                (task.Status == WorkTaskStatus.Completed || task.Status == WorkTaskStatus.Verified)
                    && task.CompletedAt >= fromUtc && task.CompletedAt < toUtc
                || (task.Status == WorkTaskStatus.Planned || task.Status == WorkTaskStatus.InProgress)
                    && task.PlannedEnd < todayStart
                    && task.WorkPackage.Status != WorkPackageStatus.Cancelled
                    && task.WorkPackage.Status != WorkPackageStatus.Completed)
            .OrderBy(task => task.PlannedEnd).ThenBy(task => task.Id)
            .Select(task => new
            {
                task.Id,
                task.WorkPackageId,
                task.Title,
                Assignee = task.AssigneeUser.FullName ?? task.AssigneeUser.PhoneNumber,
                task.PlannedEnd,
                task.Status,
            }).ToListAsync(ct);
        var visible = (await packages.VisiblePackageIdsAsync(
            rows.Select(row => row.WorkPackageId).Distinct().ToList(), userId, ct)).ToHashSet();
        var tasks = rows.Where(row => visible.Contains(row.WorkPackageId)).Select(row => new WeeklySummaryTaskResponse(
            row.Id, row.WorkPackageId, row.Title, row.Assignee, DateOnly.FromDateTime(row.PlannedEnd), row.Status.ToString())).ToList();

        var pending = (await approvals.ListAsync(userId, ct, projectId)).Items;
        bool IsOpen(WeeklySummaryTaskResponse task) =>
            task.Status is nameof(WorkTaskStatus.Planned) or nameof(WorkTaskStatus.InProgress);
        return new WeeklySummaryResponse(from, to,
            tasks.Where(task => !IsOpen(task)).ToList(), tasks.Where(IsOpen).ToList(), pending);
    }
}
