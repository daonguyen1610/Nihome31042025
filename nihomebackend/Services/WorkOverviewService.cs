using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>The work overview of the home page (009-reports-kpi FR-025 to FR-030). Null means the caller may not see it.</summary>
public interface IWorkOverviewService
{
    Task<WorkOverviewResponse?> ProjectsAsync(WorkOverviewScope scope, string? department, int userId, CancellationToken ct);
    Task<WorkOverviewResponse?> ProgressAsync(WorkOverviewScope scope, string? department, int userId, CancellationToken ct);
    Task<WorkOverviewResponse?> QuantityAsync(WorkOverviewScope scope, int userId, CancellationToken ct);
    Task<WorkOverviewResponse?> CostAsync(WorkOverviewScope scope, int userId, CancellationToken ct);
    Task<IReadOnlyList<OverviewDepartment>> DepartmentsAsync(int userId, CancellationToken ct);
}

public sealed class WorkOverviewService(
    AppDbContext db,
    IPermissionService permissions,
    IProjectAccessService projectAccess,
    IProjectScheduleProgressService scheduleProgress,
    IBoqComparisonService boq,
    IProjectProfitService profit) : IWorkOverviewService
{
    public const string NoPublishedSchedule = "NoPublishedSchedule";
    public const string NoLinkedWork = "NoLinkedWork";
    public const string StaleSnapshot = "StaleSnapshot";
    public const string NoContractBoq = "NoContractBoq";
    public const string NoApprovedQs = "NoApprovedQs";
    public const string NoCostPlan = "NoCostPlan";
    public const string NoCountableLine = "NoCountableLine";
    public const string NoSnapshot = "NoSnapshot";
    public const string NoTasks = "NoTasks";

    private const string ProjectsViewAll = "operations.projects.view.all";

    private sealed record ProjectHead(int Id, string Code, string Name, OperationalProjectStatus Status)
    {
        public OverviewRow Row() => new(Id, Code, Name);
    }

    private sealed record TaskState(int ProjectId, string Segment);

    public async Task<WorkOverviewResponse?> ProjectsAsync(WorkOverviewScope scope, string? department, int userId,
        CancellationToken ct)
    {
        if (await ScopeAsync(scope, userId, ct) is not { } visible) return null;
        if (scope == WorkOverviewScope.Department) return await TaskStatusAsync(visible, department, ct);

        var projects = await ListAsync(visible.Where(item => item.Status != OperationalProjectStatus.Cancelled), ct);
        var counts = projects.GroupBy(item => item.Status).ToDictionary(group => group.Key, group => group.Count());
        return new()
        {
            State = projects.Count == 0 ? WorkOverviewResponse.NoProjects : WorkOverviewResponse.Ready,
            Segments = new[]
            {
                OperationalProjectStatus.Planning, OperationalProjectStatus.Active,
                OperationalProjectStatus.OnHold, OperationalProjectStatus.Completed,
            }.Select(status => new OverviewSegment(status.ToString(), counts.GetValueOrDefault(status))).ToList(),
            IncludedCount = projects.Count,
            TotalCount = projects.Count,
            ContractCount = await ContractCountAsync(scope, userId, ct),
            Rows = projects.Select(item => item.Row() with { Status = item.Status.ToString() }).ToList(),
        };
    }

    public async Task<WorkOverviewResponse?> ProgressAsync(WorkOverviewScope scope, string? department, int userId,
        CancellationToken ct)
    {
        if (await ScopeAsync(scope, userId, ct) is not { } visible) return null;
        var projects = await ActiveAsync(visible, ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var rows = scope == WorkOverviewScope.Department
            ? await LiveProgressAsync(projects, department, today, ct)
            : await SnapshotProgressAsync(projects, today, ct);

        var included = rows.Where(row => row.Reason is null).ToList();
        if (included.Count == 0) return Empty(rows);
        var (actual, plan, delay) = WorkOverviewMath.Progress(included);
        return new()
        {
            State = WorkOverviewResponse.Ready,
            Percent = actual,
            PlanPercent = plan,
            DelayPercent = delay,
            Segments = WorkOverviewMath.ProgressSegments(actual, delay),
            IncludedCount = included.Count,
            TotalCount = rows.Count,
            DelayedCount = included.Count(row => row.IsDelayed),
            OldestSnapshot = included.Min(row => row.SnapshotDate),
            Rows = rows,
        };
    }

    public async Task<WorkOverviewResponse?> QuantityAsync(WorkOverviewScope scope, int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "construction.qs.view", ct) ||
            await ScopeAsync(scope, userId, ct) is not { } visible) return null;

        var rows = new List<OverviewRow>();
        // shortcut: quantity, cost and department progress query project by project (about 0.5 s at 30 running
        // projects); batch the loads if the company reaches a few hundred.
        foreach (var project in await ActiveAsync(visible, ct))
        {
            var quantity = await boq.QuantityAsync(project.Id, ct);
            var row = project.Row() with { UnmatchedCodeCount = quantity.UnmatchedCodeCount };
            rows.Add(quantity.Percent is { } percent
                ? row with { Percent = percent }
                : row with
                {
                    Reason = quantity.State == "NoApprovedBoq" ? NoContractBoq
                        : quantity.HasApprovedWork ? NoCountableLine : NoApprovedQs,
                });
        }

        var included = rows.Where(row => row.Reason is null).ToList();
        if (included.Count == 0) return Empty(rows);
        var done = WorkOverviewMath.Round(included.Average(row => row.Percent!.Value));
        return new()
        {
            State = WorkOverviewResponse.Ready,
            Percent = done,
            Segments = WorkOverviewMath.DoneSegments(done),
            IncludedCount = included.Count,
            TotalCount = rows.Count,
            Rows = rows,
        };
    }

    public async Task<WorkOverviewResponse?> CostAsync(WorkOverviewScope scope, int userId, CancellationToken ct)
    {
        // Money is scoped by the cost report's own rule, not by which projects the user may open (FR-029).
        var projects = db.OperationalProjects.AsNoTracking();
        if (scope == WorkOverviewScope.Company)
        {
            if (!await permissions.HasAsync(userId, "finance.profit.view.all", ct) ||
                await ScopeAsync(scope, userId, ct) is null) return null;
        }
        else
        {
            if (!await permissions.HasAsync(userId, "finance.profit.view", ct)) return null;
            projects = projects.Where(CashRules.ManagedBy(userId));
        }

        var rows = new List<OverviewRow>();
        var unpriced = 0;
        foreach (var project in await ActiveAsync(projects, ct))
        {
            var report = await profit.CostAsync(project.Id, project.Code, project.Name, false, ct);
            if (report.Totals.NoBudgetPriceLineCount > 0) unpriced++;
            rows.Add(report is { HasApprovedBoq: true, Totals.CurrentBudget: > 0 and { } budget }
                ? project.Row() with
                {
                    Actual = report.Totals.Actual,
                    Budget = budget,
                    Percent = WorkOverviewMath.Round(report.Totals.Actual * 100 / budget),
                }
                : project.Row() with { Reason = NoCostPlan });
        }

        var included = rows.Where(row => row.Reason is null).ToList();
        if (included.Count == 0) return Empty(rows) with { UnpricedProjectCount = unpriced };
        var actual = included.Sum(row => row.Actual!.Value);
        var total = included.Sum(row => row.Budget!.Value);
        var used = WorkOverviewMath.Round(actual * 100 / total);
        return new()
        {
            State = WorkOverviewResponse.Ready,
            Percent = used,
            Segments = WorkOverviewMath.CostSegments(used),
            IncludedCount = included.Count,
            TotalCount = rows.Count,
            UnpricedProjectCount = unpriced,
            ActualTotal = actual,
            BudgetTotal = total,
            Rows = rows,
        };
    }

    public async Task<IReadOnlyList<OverviewDepartment>> DepartmentsAsync(int userId, CancellationToken ct)
    {
        if (await ScopeAsync(WorkOverviewScope.Department, userId, ct) is not { } visible) return [];
        var projectIds = visible.Where(item => item.Status == OperationalProjectStatus.Active).Select(item => item.Id);
        var groups = await db.DepartmentWorkPackages.AsNoTracking()
            .Where(package => package.OperationalProjectId != null &&
                projectIds.Contains(package.OperationalProjectId.Value) && package.Status != WorkPackageStatus.Cancelled)
            .Select(package => new
            {
                package.DepartmentRoleGroupId,
                package.DepartmentRoleGroup.LabelKey,
                package.DepartmentRoleGroup.SortOrder,
            })
            .Distinct().ToListAsync(ct);

        return new List<OverviewDepartment>
        {
            new(ProjectScheduleProgressService.DesignKey, ProjectScheduleProgressService.DesignSubPlan, null),
            new(ProjectScheduleProgressService.ConstructionKey, ProjectScheduleProgressService.ConstructionSubPlan, null),
        }.Concat(groups.OrderBy(item => item.SortOrder).ThenBy(item => item.DepartmentRoleGroupId)
            .Select(item => new OverviewDepartment(
                ProjectScheduleProgressService.DepartmentKey(item.DepartmentRoleGroupId),
                ProjectScheduleProgressService.DepartmentSubPlan, item.LabelKey))).ToList();
    }

    /// <summary>The projects one group of the overview counts, or null when the caller may not open the group.</summary>
    private async Task<IQueryable<OperationalProject>?> ScopeAsync(WorkOverviewScope scope, int userId,
        CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "operations.projects.view", ct)) return null;
        var projects = db.OperationalProjects.AsNoTracking();
        if (scope == WorkOverviewScope.Mine)
        {
            var mine = ProjectAccessService.TeamProjects(db, userId).Select(item => item.Id);
            return projects.Where(item => mine.Contains(item.Id));
        }

        var all = await permissions.HasAsync(userId, ProjectsViewAll, ct);
        if (scope == WorkOverviewScope.Company) return all ? projects : null;
        if (all) return projects;
        var accessible = await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct);
        return projects.Where(item => accessible.Contains(item.Id));
    }

    private static Task<List<ProjectHead>> ListAsync(IQueryable<OperationalProject> projects, CancellationToken ct) =>
        projects.OrderBy(item => item.Code)
            .Select(item => new ProjectHead(item.Id, item.Code, item.Name, item.Status)).ToListAsync(ct);

    private static Task<List<ProjectHead>> ActiveAsync(IQueryable<OperationalProject> projects, CancellationToken ct) =>
        ListAsync(projects.Where(item => item.Status == OperationalProjectStatus.Active), ct);

    private static WorkOverviewResponse Empty(IReadOnlyList<OverviewRow> rows) => new()
    {
        State = rows.Count == 0 ? WorkOverviewResponse.NoProjects : WorkOverviewResponse.NoData,
        TotalCount = rows.Count,
        Rows = rows,
    };

    /// <summary>Contracts with the owner that are being performed; never mixed into the project ring (FR-026).</summary>
    private async Task<int?> ContractCountAsync(WorkOverviewScope scope, int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "crm.contracts.view", ct)) return null;
        var contracts = db.Contracts.AsNoTracking().Where(item =>
            item.Direction == ContractDirection.Upstream && item.Status == ContractStatus.InProgress);
        if (scope == WorkOverviewScope.Mine) return await contracts.CountAsync(item => item.OwnerUserId == userId, ct);
        return await permissions.HasAsync(userId, "crm.contracts.view.all", ct) ||
            await permissions.HasAsync(userId, "crm.contracts.view.upstream.all", ct)
            ? await contracts.CountAsync(ct)
            : null;
    }

    private async Task<List<OverviewRow>> SnapshotProgressAsync(IReadOnlyList<ProjectHead> projects, DateOnly today,
        CancellationToken ct)
    {
        var ids = projects.Select(item => item.Id).ToList();
        var fresh = today.AddDays(-1);
        var snapshots = (await db.ProjectScheduleProgressSnapshots.AsNoTracking()
                .Where(item => ids.Contains(item.OperationalProjectId) && item.AsOfDate >= fresh)
                .ToListAsync(ct))
            .GroupBy(item => item.OperationalProjectId)
            .ToDictionary(group => group.Key, group => group.MaxBy(item => item.AsOfDate)!);

        var rows = new List<OverviewRow>();
        foreach (var project in projects)
        {
            if (snapshots.TryGetValue(project.Id, out var snapshot))
            {
                rows.Add(project.Row() with
                {
                    Percent = snapshot.ActualPercent,
                    PlanPercent = snapshot.PlanPercent,
                    DelayPercent = snapshot.DelayPercent,
                    IsDelayed = snapshot.IsDelayed,
                    SnapshotDate = snapshot.AsOfDate,
                });
                continue;
            }

            // A snapshot is only written for published, linked schedules, so say which of the three is missing.
            var live = await scheduleProgress.SubPlanProgressAsync(project.Id, null, today, ct);
            if (live?.ActualPercent is null)
            {
                rows.Add(project.Row() with { Reason = live is null ? NoPublishedSchedule : NoLinkedWork });
                continue;
            }

            var last = await db.ProjectScheduleProgressSnapshots
                .Where(item => item.OperationalProjectId == project.Id)
                .MaxAsync(item => (DateOnly?)item.AsOfDate, ct);
            rows.Add(project.Row() with { Reason = last is null ? NoSnapshot : StaleSnapshot, SnapshotDate = last });
        }

        return rows;
    }

    private async Task<List<OverviewRow>> LiveProgressAsync(IReadOnlyList<ProjectHead> projects, string? department,
        DateOnly today, CancellationToken ct)
    {
        var rows = new List<OverviewRow>();
        foreach (var project in projects)
        {
            var progress = await scheduleProgress.SubPlanProgressAsync(project.Id, department, today, ct);
            rows.Add(progress?.ActualPercent is { } actual
                ? project.Row() with
                {
                    Percent = actual,
                    PlanPercent = progress.PlanPercent,
                    DelayPercent = progress.DelayPercent,
                    IsDelayed = progress.Status == ProjectProgressStatus.Delayed,
                }
                : project.Row() with { Reason = progress is null ? NoPublishedSchedule : NoLinkedWork });
        }

        return rows;
    }

    private async Task<WorkOverviewResponse> TaskStatusAsync(IQueryable<OperationalProject> visible, string? department,
        CancellationToken ct)
    {
        var projects = await ActiveAsync(visible, ct);
        var tasks = await TasksAsync(projects.Select(item => item.Id).ToList(), department, ct);
        var byProject = tasks.ToLookup(item => item.ProjectId, item => item.Segment);
        return new()
        {
            State = projects.Count == 0 ? WorkOverviewResponse.NoProjects
                : tasks.Count == 0 ? WorkOverviewResponse.NoData : WorkOverviewResponse.Ready,
            Segments = WorkOverviewMath.StatusSegments(tasks.Select(item => item.Segment)),
            IncludedCount = byProject.Count,
            TotalCount = projects.Count,
            Rows = projects.Select(item => item.Row() with
            {
                Segments = WorkOverviewMath.StatusSegments(byProject[item.Id]),
                Reason = byProject.Contains(item.Id) ? null : NoTasks,
            }).ToList(),
        };
    }

    /// <summary>Leaf tasks of the sub-plans: a parent only rolls its children up, so counting it would count twice.</summary>
    private async Task<List<TaskState>> TasksAsync(List<int> projectIds, string? department, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var result = new List<TaskState>();
        if (department is null || department.StartsWith("department:", StringComparison.Ordinal))
        {
            var work = await db.DepartmentWorkTasks.AsNoTracking()
                .Where(task => task.WorkPackage.OperationalProjectId != null &&
                    projectIds.Contains(task.WorkPackage.OperationalProjectId.Value) &&
                    task.WorkPackage.Status != WorkPackageStatus.Cancelled &&
                    task.Status != WorkTaskStatus.Cancelled && task.Status != WorkTaskStatus.Disabled &&
                    !db.DepartmentWorkTasks.Any(child => child.ParentTaskId == task.Id &&
                        child.Status != WorkTaskStatus.Cancelled && child.Status != WorkTaskStatus.Disabled))
                .Select(task => new
                {
                    ProjectId = task.WorkPackage.OperationalProjectId!.Value,
                    task.WorkPackage.DepartmentRoleGroupId,
                    task.Status,
                    task.PlannedEnd,
                })
                .ToListAsync(ct);
            result.AddRange(work
                .Where(task => department is null ||
                    department == ProjectScheduleProgressService.DepartmentKey(task.DepartmentRoleGroupId))
                .Select(task => new TaskState(task.ProjectId,
                    WorkOverviewMath.TaskSegment(task.Status, DateOnly.FromDateTime(task.PlannedEnd), today))));
        }

        if (department is null or ProjectScheduleProgressService.DesignKey)
        {
            var design = await db.DesignScheduleTasks.AsNoTracking()
                .Where(task => projectIds.Contains(task.OperationalProjectId) &&
                    task.DesignProject.Status != DesignProjectStatus.Cancelled &&
                    !db.DesignScheduleTasks.Any(child => child.ParentTaskId == task.Id))
                .Select(task => new { task.OperationalProjectId, task.Status, task.ApprovalStatus, task.PlannedEnd })
                .ToListAsync(ct);
            result.AddRange(design.Select(task => new TaskState(task.OperationalProjectId,
                WorkOverviewMath.TaskSegment(task.Status, task.ApprovalStatus, task.PlannedEnd, today))));
        }

        if (department is null or ProjectScheduleProgressService.ConstructionKey)
        {
            var construction = await db.ConstructionTasks.AsNoTracking()
                .Where(task => projectIds.Contains(task.OperationalProjectId) && task.ArchivedAt == null &&
                    task.Status != ConstructionTaskStatus.Cancelled)
                .Select(task => new { task.OperationalProjectId, task.Status, task.PlannedEnd })
                .ToListAsync(ct);
            result.AddRange(construction.Select(task => new TaskState(task.OperationalProjectId,
                WorkOverviewMath.TaskSegment(task.Status, task.PlannedEnd, today))));
        }

        return result;
    }
}
