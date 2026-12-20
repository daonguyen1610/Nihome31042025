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
    public static IQueryable<DepartmentWorkTask> DepartmentTasks(AppDbContext db, int projectId) =>
        db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.WorkPackage.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue &&
                task.Status != WorkTaskStatus.Cancelled && task.Status != WorkTaskStatus.Disabled);

    public static IQueryable<DesignScheduleTask> DesignTasks(AppDbContext db, int projectId) =>
        db.DesignScheduleTasks.AsNoTracking()
            .Where(task => task.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue);

    public static IQueryable<ConstructionTask> ConstructionTasks(AppDbContext db, int projectId) =>
        db.ConstructionTasks.AsNoTracking()
            .Where(task => task.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue &&
                task.Status != ConstructionTaskStatus.Cancelled);
}
