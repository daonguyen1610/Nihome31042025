using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The work rows that pick a master-schedule item and still count: one query per source,
/// shared by the publication check and the cross-department progress.
/// </summary>
public static class ProjectScheduleLinkedWork
{
    // Open work can still be edited, so it has a state against its item and can be warned about (spec 001 FR-078).
    public static bool IsOpen(WorkTaskStatus status, WorkPackageStatus package) =>
        status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress &&
        package is not (WorkPackageStatus.Completed or WorkPackageStatus.Cancelled);

    public static bool IsOpen(DesignScheduleStatus status, DesignTaskApprovalStatus approval, DesignProjectStatus dossier) =>
        status != DesignScheduleStatus.Completed &&
        approval is not (DesignTaskApprovalStatus.Pending or DesignTaskApprovalStatus.Approved) &&
        dossier != DesignProjectStatus.Cancelled;

    public static bool IsOpen(ConstructionTaskStatus status) =>
        status is not (ConstructionTaskStatus.Completed or ConstructionTaskStatus.Cancelled);

    public static IQueryable<DepartmentWorkTask> DepartmentTasks(AppDbContext db, int projectId) =>
        db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.WorkPackage.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue &&
                task.Status != WorkTaskStatus.Cancelled && task.Status != WorkTaskStatus.Disabled);

    public static IQueryable<DesignScheduleTask> DesignTasks(AppDbContext db, int projectId) =>
        db.DesignScheduleTasks.AsNoTracking()
            .Where(task => task.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue);

    public static IQueryable<ConstructionTask> ConstructionTasks(AppDbContext db, int projectId) =>
        db.ConstructionTasks.AsNoTracking()
            .Where(task => task.ArchivedAt == null && task.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue &&
                task.Status != ConstructionTaskStatus.Cancelled);
}
