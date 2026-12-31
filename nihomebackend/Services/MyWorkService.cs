using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public static class MyWorkSources
{
    public const string WorkTask = "WorkTask";
    public const string DesignTask = "DesignTask";
    public const string ConstructionTask = "ConstructionTask";

    public static bool IsKnown(string? source) => source is WorkTask or DesignTask or ConstructionTask;
}

/// <summary>How the caller is linked to an item of "Việc của tôi".</summary>
public static class MyWorkRelations
{
    public const string Assigned = "Assigned";
    public const string Created = "Created";

    /// <summary>Copied (CC) on a work task, or assignee of a task linked to it before or after.</summary>
    public const string Related = "Related";
}

/// <summary>
/// "Việc của tôi": the work-package and design-schedule tasks a person is assigned
/// or created, read from the existing task records, plus the work tasks related to them
/// (CC, or a predecessor or successor of a task they do).
/// </summary>
public sealed class MyWorkService(AppDbContext db, IPermissionService permissions)
{
    /// <summary>
    /// Without a range: open work only (the attention lists). With a range: every
    /// non-cancelled item whose planned dates overlap it (the day/week/month/year plan).
    /// </summary>
    public async Task<MyWorkResponse> GetAsync(int userId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        if (from.HasValue != to.HasValue || from > to)
            throw new ArgumentException("Khoảng ngày không hợp lệ: cần cả ngày bắt đầu và ngày kết thúc, theo đúng thứ tự.");
        var today = await DisplaySettings.TodayAsync(db, ct);
        var dueSoonDays = await SiteSettingsService.GetMyWorkDueSoonDaysAsync(db, ct);

        // Having created a tax task shows it only while the creator may still see tax work (007-finance FR-073).
        var seesTax = await permissions.HasAsync(userId, DepartmentWorkPackageService.TaxViewPermission, ct);
        var workTasks = db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.AssigneeUserId == userId
                || task.CreatedByUserId == userId && (seesTax || task.WorkPackage.Purpose != WorkPackagePurpose.Tax)
                || task.CcUsers.Any(cc => cc.UserId == userId)
                || task.Predecessors.Any(link => link.PredecessorTask.AssigneeUserId == userId
                    && link.PredecessorTask.Status != WorkTaskStatus.Disabled)
                || task.Successors.Any(link => link.WorkTask.AssigneeUserId == userId
                    && link.WorkTask.Status != WorkTaskStatus.Disabled))
            .Where(task => task.Status != WorkTaskStatus.Cancelled && task.Status != WorkTaskStatus.Disabled);
        var designTasks = db.DesignScheduleTasks.AsNoTracking()
            .Where(task => task.AssigneeMember.UserId == userId || task.CreatedByUserId == userId);
        // Site work of a closed Project can no longer be reported, so it leaves the list (spec 001 FR-106).
        var constructionTasks = db.ConstructionTasks.AsNoTracking()
            .Where(task => task.OwnerUserId == userId && task.ArchivedAt == null &&
                task.Status != ConstructionTaskStatus.Cancelled &&
                task.OperationalProject.Status != OperationalProjectStatus.Completed &&
                task.OperationalProject.Status != OperationalProjectStatus.Cancelled);
        if (from.HasValue && to.HasValue)
        {
            var fromAt = from.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var toAt = to.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            workTasks = workTasks.Where(task => task.PlannedStart <= toAt && task.PlannedEnd >= fromAt);
            designTasks = designTasks.Where(task => task.PlannedStart <= to.Value && task.PlannedEnd >= from.Value);
            constructionTasks = constructionTasks.Where(task => task.PlannedStart <= to.Value && task.PlannedEnd >= from.Value);
        }
        else
        {
            workTasks = workTasks.Where(task =>
                task.Status == WorkTaskStatus.Planned || task.Status == WorkTaskStatus.InProgress);
            // Nobody can act on a closed dossier, so its unfinished tasks leave the to-do list.
            designTasks = designTasks.Where(task => task.Status != DesignScheduleStatus.Completed &&
                task.DesignProject.Status != DesignProjectStatus.Cancelled);
            constructionTasks = constructionTasks.Where(task => task.Status != ConstructionTaskStatus.Completed);
        }

        var items = new List<MyWorkItemResponse>();
        foreach (var task in await workTasks.Select(task => new
        {
            task.Id,
            task.WorkPackageId,
            task.RowVersion,
            task.WbsCode,
            task.Title,
            task.Status,
            task.ProgressPercent,
            task.PlannedStart,
            task.PlannedEnd,
            task.Priority,
            task.AssigneeUserId,
            task.CreatedByUserId,
            task.Description,
            AssigneeName = task.AssigneeUser.FullName ?? task.AssigneeUser.Email,
            PackageCode = task.WorkPackage.Code,
            PackageName = task.WorkPackage.Name,
            IsInternal = task.WorkPackage.Kind == WorkPackageKind.Internal,
            task.KpiDefinitionId,
            task.ApproverUserId,
            task.WorkPackage.Kind,
            task.WorkPackage.Purpose,
            task.WorkPackage.SourceTenderId,
            task.WorkPackage.LeadUserId,
        }).ToListAsync(ct))
        {
            var item = Item(today, dueSoonDays, MyWorkSources.WorkTask, task.Id, task.WbsCode, task.Title,
                task.PackageCode, task.PackageName, task.IsInternal,
                task.AssigneeUserId == userId ? MyWorkRelations.Assigned
                    : task.CreatedByUserId == userId ? MyWorkRelations.Created : MyWorkRelations.Related,
                task.AssigneeName,
                task.Status.ToString(), task.Status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress,
                task.ProgressPercent, DateOnly.FromDateTime(task.PlannedStart), DateOnly.FromDateTime(task.PlannedEnd),
                task.Priority, task.Priority.IsRaised(), $"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}",
                task.WorkPackageId, Convert.ToBase64String(task.RowVersion),
                DepartmentWorkPackageService.RequiresConfirmation(task.Kind, task.Purpose, task.SourceTenderId,
                    task.LeadUserId, task.KpiDefinitionId, task.ApproverUserId, task.AssigneeUserId),
                ApprovalDecisionRules.IsNamedApprover(task.ApproverUserId, task.LeadUserId, userId));
            item.IsPersonal = task.AssigneeUserId == userId && task.CreatedByUserId == userId &&
                PersonalTaskService.IsPersonalOf(task.PackageCode, userId);
            if (item.IsPersonal) item.Note = task.Description;
            items.Add(item);
        }
        foreach (var task in await designTasks.Select(task => new
        {
            task.Id,
            task.DesignProjectId,
            task.Code,
            task.Name,
            task.Status,
            task.ProgressPercent,
            task.PlannedStart,
            task.PlannedEnd,
            task.IsCritical,
            task.Priority,
            AssigneeUserId = task.AssigneeMember.UserId,
            AssigneeName = task.AssigneeMember.User.FullName ?? task.AssigneeMember.User.Email,
            ProjectCode = task.DesignProject.ProjectCode,
            ProjectName = task.DesignProject.Name,
        }).ToListAsync(ct))
        {
            items.Add(Item(today, dueSoonDays, MyWorkSources.DesignTask, task.Id, task.Code, task.Name,
                task.ProjectCode, task.ProjectName, false,
                task.AssigneeUserId == userId ? MyWorkRelations.Assigned : MyWorkRelations.Created, task.AssigneeName,
                task.Status.ToString(), task.Status != DesignScheduleStatus.Completed,
                task.ProgressPercent, task.PlannedStart, task.PlannedEnd,
                task.Priority, task.IsCritical || task.Priority.IsRaised(), $"/admin/design-projects/{task.DesignProjectId}?tab=schedule"));
        }

        foreach (var task in await constructionTasks.Select(task => new
        {
            task.Id,
            task.OperationalProjectId,
            task.TaskCode,
            task.Name,
            task.Status,
            task.ProgressPercent,
            task.PlannedStart,
            task.PlannedEnd,
            task.Priority,
            AssigneeName = task.Owner == null ? null : task.Owner.FullName ?? task.Owner.Email,
            ProjectCode = task.OperationalProject.Code,
            ProjectName = task.OperationalProject.Name,
        }).ToListAsync(ct))
        {
            items.Add(Item(today, dueSoonDays, MyWorkSources.ConstructionTask, task.Id, task.TaskCode, task.Name,
                task.ProjectCode, task.ProjectName, false, MyWorkRelations.Assigned, task.AssigneeName,
                task.Status.ToString(), task.Status != ConstructionTaskStatus.Completed,
                task.ProgressPercent, task.PlannedStart, task.PlannedEnd, task.Priority, task.Priority.IsRaised(),
                ConstructionTaskLinks.Of(task.OperationalProjectId, task.Id)));
        }

        return new MyWorkResponse
        {
            Today = today,
            DueSoonDays = dueSoonDays,
            Items = items.OrderBy(item => item.PlannedEnd).ThenBy(item => item.Code).ToList(),
        };
    }

    private static MyWorkItemResponse Item(
        DateOnly today, int dueSoonDays, string source, int id, string code, string title, string? containerCode, string? containerName,
        bool isInternal, string relation, string? assigneeName, string status, bool isOpen, int progress,
        DateOnly start, DateOnly end, TaskPriority priority, bool isPriority, string link, int? containerId = null, string? rowVersion = null,
        bool requiresVerification = false, bool canVerify = false)
    {
        var daysLate = today.DayNumber - end.DayNumber;
        return new MyWorkItemResponse
        {
            Source = source,
            Id = id,
            Code = code,
            Title = title,
            ContainerCode = containerCode,
            ContainerName = containerName,
            ContainerId = containerId,
            RowVersion = rowVersion,
            RequiresVerification = requiresVerification,
            CanVerify = canVerify,
            IsInternal = isInternal,
            Relation = relation,
            AssigneeName = assigneeName,
            Status = status,
            IsOpen = isOpen,
            ProgressPercent = progress,
            PlannedStart = start,
            PlannedEnd = end,
            IsToday = isOpen && start <= today && end >= today,
            IsDueToday = isOpen && daysLate == 0,
            // Ahead of the plan for today (009-reports-kpi FR-030); a milestone day or a late task is never early.
            IsEarly = isOpen && daysLate <= 0 && end >= start && progress >
                WorkOverviewMath.Round(CmScheduleMath.Planned(start, end, today, ProjectScheduleProgressMath.AllDays)),
            IsDueSoon = isOpen && daysLate < 0 && -daysLate <= dueSoonDays,
            IsOverdue = isOpen && daysLate > 0,
            OverdueDays = isOpen && daysLate > 0 ? daysLate : null,
            Priority = priority.ToString(),
            IsPriority = isOpen && isPriority,
            LinkUrl = link,
        };
    }
}
