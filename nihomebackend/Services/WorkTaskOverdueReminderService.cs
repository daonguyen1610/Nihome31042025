using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// QT-08 step 6: reminds the assignee of an open work task once it is past its planned end, then
/// again every <see cref="SiteSettings.WorkTaskOverdueReminderIntervalDays"/> days. The second
/// reminder for the same deadline also goes to the person who assigned the task and to everyone who holds
/// <see cref="EscalationPermission"/>, whatever their department (decision D2, RBAC decision 13/12/2026).
/// </summary>
public sealed class WorkTaskOverdueReminderService(AppDbContext db, INotificationService notifications,
    IPermissionService permissions, ILogger<WorkTaskOverdueReminderService> logger)
{
    public const string EscalationPermission = "work.packages.receive-overdue";
    public const string ReminderTemplate = "work-task.overdue";
    public const string EscalationTemplate = "work-task.overdue-escalated";

    /// <summary>
    /// Reminder n is due on overdue day 1 + (n - 1) × interval, counted from the first day after the
    /// planned end. After downtime a late reminder is still sent, but never more than one a day.
    /// </summary>
    public static bool IsDue(int sequence, DateOnly firstOverdueDay, DateOnly? lastSentOn, DateOnly today, int intervalDays) =>
        firstOverdueDay.AddDays((sequence - 1) * intervalDays) <= today && (lastSentOn is null || lastSentOn < today);

    public static bool Escalates(int sequence) => sequence == 2;

    public async Task SendDueAsync(DateOnly today, CancellationToken ct)
    {
        var interval = await SiteSettingsService.GetWorkTaskOverdueReminderIntervalDaysAsync(db, ct);
        var todayStart = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var tasks = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => (task.Status == WorkTaskStatus.Planned || task.Status == WorkTaskStatus.InProgress)
                && task.PlannedEnd < todayStart
                && task.WorkPackage.Status != WorkPackageStatus.Cancelled
                && task.WorkPackage.Status != WorkPackageStatus.Completed
                // A parent task follows its subtasks, which are reminded themselves.
                && !task.Subtasks.Any(sub => sub.Status != WorkTaskStatus.Cancelled && sub.Status != WorkTaskStatus.Disabled))
            .Select(task => new
            {
                task.Id,
                task.WorkPackageId,
                task.Title,
                task.PlannedEnd,
                task.AssigneeUserId,
                task.CreatedByUserId,
                AssigneeName = task.AssigneeUser.FullName ?? task.AssigneeUser.Email,
                PackageName = task.WorkPackage.Name,
                task.WorkPackage.Purpose,
            }).ToListAsync(ct);
        if (tasks.Count == 0) return;

        var ids = tasks.Select(task => task.Id).ToList();
        var sent = (await db.WorkTaskOverdueReminders.AsNoTracking().Where(item => ids.Contains(item.WorkTaskId))
                .Select(item => new { item.WorkTaskId, item.PlannedEnd, item.Sequence, item.SentOn }).ToListAsync(ct))
            .GroupBy(item => (item.WorkTaskId, item.PlannedEnd))
            .ToDictionary(group => group.Key, group => group.MaxBy(item => item.Sequence)!);
        var due = tasks.Select(task =>
            {
                var last = sent.GetValueOrDefault((task.Id, task.PlannedEnd));
                return new { Task = task, Sequence = (last?.Sequence ?? 0) + 1, LastSentOn = last?.SentOn };
            })
            .Where(item => IsDue(item.Sequence, DateOnly.FromDateTime(item.Task.PlannedEnd).AddDays(1), item.LastSentOn,
                today, interval)).ToList();
        if (due.Count == 0) return;

        IReadOnlyCollection<int> escalationHolders = due.Any(item => Escalates(item.Sequence))
            ? await permissions.ActiveHoldersAsync(db, EscalationPermission, ct)
            : [];
        // A tax task title must not reach someone who cannot open the task (007-finance FR-074).
        var escalatesTax = due.Any(item => Escalates(item.Sequence) && item.Task.Purpose == WorkPackagePurpose.Tax);
        IReadOnlyCollection<int> taxViewers = escalatesTax
            ? await permissions.ActiveHoldersAsync(db, DepartmentWorkPackageService.TaxViewPermission, ct)
            : [];
        IReadOnlyCollection<int> taxEscalationHolders = escalatesTax
            ? await permissions.FilterByRolePermissionAsync(
                escalationHolders, DepartmentWorkPackageService.TaxViewPermission, ct)
            : [];
        var people = due.SelectMany(item => new[] { item.Task.AssigneeUserId, item.Task.CreatedByUserId }).Distinct().ToList();
        var active = (await db.Users.AsNoTracking().Where(user => people.Contains(user.Id) && user.IsActive)
            .Select(user => user.Id).ToListAsync(ct)).ToHashSet();

        foreach (var item in due)
        {
            var task = item.Task;
            db.WorkTaskOverdueReminders.Add(new WorkTaskOverdueReminder
            {
                WorkTaskId = task.Id,
                PlannedEnd = task.PlannedEnd,
                Sequence = item.Sequence,
                SentOn = today,
            });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Another pass recorded this reminder first; it sends the notifications.
                db.ChangeTracker.Clear();
                continue;
            }

            var data = new Dictionary<string, string>
            {
                ["taskTitle"] = task.Title,
                ["packageName"] = task.PackageName,
                ["assigneeName"] = task.AssigneeName ?? string.Empty,
                ["days"] = (today.DayNumber - DateOnly.FromDateTime(task.PlannedEnd).DayNumber).ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture),
            };
            var link = $"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}";
            var others = Escalates(item.Sequence)
                ? new[] { task.CreatedByUserId }.Where(id => active.Contains(id) &&
                        (task.Purpose != WorkPackagePurpose.Tax || taxViewers.Contains(id)))
                    .Concat(task.Purpose == WorkPackagePurpose.Tax ? taxEscalationHolders : escalationHolders)
                    .Where(id => id != task.AssigneeUserId).Distinct().ToList()
                : [];
            try
            {
                if (active.Contains(task.AssigneeUserId))
                    await notifications.NotifyFromTemplateAsync(task.AssigneeUserId, ReminderTemplate, data,
                        "DepartmentWorkTask", task.Id, link);
                if (others.Count > 0)
                    await notifications.NotifyManyFromTemplateAsync(others, EscalationTemplate, data,
                        "DepartmentWorkTask", task.Id, link);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogWarning(error, "Overdue reminder {Sequence} for work task {TaskId} was recorded but not delivered.",
                    item.Sequence, task.Id);
            }
        }
    }
}
