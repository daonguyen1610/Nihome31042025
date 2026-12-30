using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IProjectScheduleProgressService
{
    /// <summary>Live plan against actual; null when the caller cannot read the schedule, status NotPublished while none is published.</summary>
    Task<ProjectScheduleProgressResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct);

    Task<IReadOnlyList<ProjectScheduleLinkedWorkResponse>?> GetLinkedWorkAsync(
        int projectId, int version, Guid nodeId, int callerUserId, CancellationToken ct);

    /// <summary>
    /// The Project's progress, or one sub-plan's when <paramref name="subPlanKey"/> is given; null while no master
    /// schedule is published. The caller checks permission and scope (009-reports-kpi FR-027).
    /// </summary>
    Task<ProjectProgress?> SubPlanProgressAsync(int projectId, string? subPlanKey, DateOnly today, CancellationToken ct);

    /// <summary>Writes today's snapshot for an active Project and tells the PM when it turns late.</summary>
    Task CaptureAsync(int projectId, DateOnly today, CancellationToken ct);
}

public sealed class ProjectScheduleProgressService(
    AppDbContext db,
    IProjectScheduleService schedules,
    IPermissionService permissions,
    IProjectAccessService projectAccess,
    IDepartmentWorkPackageService workPackages,
    INotificationService notifications,
    IBoqComparisonService boqComparison) : IProjectScheduleProgressService
{
    public const string NotPublishedStatus = "NotPublished";
    public const string DelayedTemplateCode = "project.schedule.delayed";
    private const string QsViewPermission = "construction.qs.view";

    public const string DesignKey = "design";
    public const string ConstructionKey = "construction";
    public const string DesignSubPlan = "Design";
    public const string ConstructionSubPlan = "Construction";
    public const string DepartmentSubPlan = "Department";

    private sealed record Loaded(ProjectScheduleRevision Revision, ProjectProgress Progress, decimal Threshold,
        IReadOnlyList<ProgressItem> Items, IReadOnlyList<SubPlanWork> Work);

    /// <summary>One piece of work of a sub-plan, linked to a master-schedule item or not.</summary>
    private sealed record SubPlanWork(string Key, Guid? NodeId, int Percent, DateOnly PlannedEnd, bool IsOpen);

    public static string DepartmentKey(int departmentRoleGroupId) => $"department:{departmentRoleGroupId}";

    public async Task<ProjectScheduleProgressResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await schedules.CanReadAsync(projectId, callerUserId, ct)) return null;
        var today = await DisplaySettings.TodayAsync(db, ct);
        var loaded = await LoadAsync(projectId, today, ct);
        if (loaded is null) return new ProjectScheduleProgressResponse { AsOfDate = today, Status = NotPublishedStatus };

        var progress = loaded.Progress;
        var states = await FrameStatesAsync(projectId, ct);
        var overruns = states.Where(entry => entry.State.OverrunState != ProjectScheduleFrame.Inside).ToList();
        var overrunsByNode = overruns.ToLookup(entry => entry.NodeId);
        var keysByNode = loaded.Work.Where(row => row.NodeId.HasValue).ToLookup(row => row.NodeId!.Value, row => row.Key);
        return new ProjectScheduleProgressResponse
        {
            AsOfDate = today,
            RevisionVersion = loaded.Revision.Version,
            ThresholdPercent = loaded.Threshold,
            LeafCount = progress.LeafCount,
            LinkedLeafCount = progress.LinkedLeafCount,
            UncountedWorkCount = progress.UncountedWorkCount,
            PlanPercent = progress.PlanPercent,
            ActualPercent = progress.ActualPercent,
            DelayPercent = progress.DelayPercent,
            Status = progress.Status.ToString(),
            Quantity = await QuantityAsync(projectId, callerUserId, ct),
            Contract = await ContractAsync(projectId, loaded.Revision, ct),
            OverrunTaskCount = overruns.Count,
            NeedsActionCount = states.Count(entry => entry.State.StartsBeforeItem ||
                entry.State.OverrunState is ProjectScheduleFrame.Unexplained or ProjectScheduleFrame.OutsideFrame),
            Rows = progress.Leaves.OrderBy(row => row.PlannedStart).ThenBy(row => row.WbsCode, StringComparer.OrdinalIgnoreCase)
                .Select(row => new ProjectScheduleProgressRowResponse
                {
                    NodeId = row.NodeId,
                    WbsCode = row.WbsCode,
                    Title = row.Title,
                    PlannedStart = row.PlannedStart,
                    PlannedEnd = row.PlannedEnd,
                    PlanPercent = row.PlanPercent,
                    ActualPercent = row.ActualPercent,
                    DelayPercent = row.DelayPercent,
                    Status = row.Status.ToString(),
                    LinkedCount = row.LinkedCount,
                    OverrunCount = overrunsByNode[row.NodeId].Count(),
                    SubPlanKeys = keysByNode[row.NodeId].Distinct().Order().ToList(),
                }).ToList(),
            SubPlans = await SubPlansAsync(projectId, loaded, today, ct),
        };
    }

    public async Task<ProjectProgress?> SubPlanProgressAsync(int projectId, string? subPlanKey, DateOnly today,
        CancellationToken ct)
    {
        if (await LoadAsync(projectId, today, ct) is not { } loaded) return null;
        return subPlanKey is null
            ? loaded.Progress
            : ProjectScheduleProgressMath.Calculate(loaded.Items,
                Linked(loaded.Work.Where(row => row.Key == subPlanKey)), today, loaded.Threshold);
    }

    public async Task CaptureAsync(int projectId, DateOnly today, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => new { item.Code, item.ProjectManagerUserId, item.Status }).SingleOrDefaultAsync(ct);
        if (project is null || project.Status != OperationalProjectStatus.Active) return;

        var loaded = await LoadAsync(projectId, today, ct);
        if (loaded is null || loaded.Progress.LinkedLeafCount == 0) return;

        // The lock covers only the snapshot read and write, not the task and settings reads above.
        // The late notice is saved in the same transaction, so a failed notice rolls the snapshot back
        // and the next run sees the project as newly late again.
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var progress = loaded.Progress;
        var isDelayed = progress.Status == ProjectProgressStatus.Delayed;
        var latest = await db.ProjectScheduleProgressSnapshots.Where(item => item.OperationalProjectId == projectId)
            .OrderByDescending(item => item.AsOfDate).FirstOrDefaultAsync(ct);
        var turnedLate = isDelayed && (latest is null || !latest.IsDelayed);

        var snapshot = latest is not null && latest.AsOfDate == today ? latest : null;
        if (snapshot is null)
        {
            snapshot = new ProjectScheduleProgressSnapshot { OperationalProjectId = projectId, AsOfDate = today };
            db.ProjectScheduleProgressSnapshots.Add(snapshot);
        }
        snapshot.RevisionId = loaded.Revision.Id;
        snapshot.ProjectManagerUserId = project.ProjectManagerUserId;
        snapshot.PlanPercent = progress.PlanPercent!.Value;
        snapshot.ActualPercent = progress.ActualPercent!.Value;
        snapshot.DelayPercent = progress.DelayPercent!.Value;
        snapshot.ThresholdPercent = loaded.Threshold;
        snapshot.IsDelayed = isDelayed;
        snapshot.LeafCount = progress.LeafCount;
        snapshot.LinkedLeafCount = progress.LinkedLeafCount;
        snapshot.CapturedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (turnedLate) await NotifyLateAsync(projectId, project.Code, project.ProjectManagerUserId, loaded, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<ProjectScheduleLinkedWorkResponse>?> GetLinkedWorkAsync(
        int projectId, int version, Guid nodeId, int callerUserId, CancellationToken ct)
    {
        if (!await schedules.CanReadAsync(projectId, callerUserId, ct)) return null;
        var publishedVersion = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(item => item.Version).Select(item => new
            {
                item.Version,
                IsLeaf = item.Items.Any(row => row.NodeId == nodeId && !row.IsMilestone &&
                    row.PlannedEnd >= row.PlannedStart && !item.Items.Any(child => child.ParentNodeId == nodeId)),
            }).FirstOrDefaultAsync(ct);
        if (publishedVersion is null || publishedVersion.Version != version || !publishedVersion.IsLeaf) return null;

        var canOpenProject = await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct);
        var work = new List<ProjectScheduleLinkedWorkResponse>();
        if (await permissions.HasAsync(callerUserId, "work.packages.view", ct))
        {
            var scopedTasks = DepartmentProgressTasks(projectId).Where(task => task.ProjectScheduleNodeId == nodeId);
            if (!canOpenProject)
            {
                var packageIds = await scopedTasks.Select(task => task.WorkPackageId).Distinct().ToListAsync(ct);
                var visibleIds = await workPackages.VisiblePackageIdsAsync(packageIds, callerUserId, ct);
                scopedTasks = scopedTasks.Where(task => visibleIds.Contains(task.WorkPackageId));
            }
            var tasks = await scopedTasks
                .Select(task => new
                {
                    task.Id,
                    task.Title,
                    task.WorkPackageId,
                    task.Status,
                    task.PlannedStart,
                    task.PlannedEnd,
                    ParentId = task.ParentTaskId,
                    PackageStatus = task.WorkPackage.Status,
                    Owner = task.AssigneeUser.FullName ?? task.AssigneeUser.Email,
                    Percent = task.Status == WorkTaskStatus.Completed || task.Status == WorkTaskStatus.Verified ? 100 : task.ProgressPercent,
                }).ToListAsync(ct);
            var states = await ProjectScheduleFrame.StatesAsync(db, TaskPrioritySources.WorkTask, tasks.Select(task =>
                new FrameRow(task.Id, projectId, nodeId, DateOnly.FromDateTime(task.PlannedStart),
                    DateOnly.FromDateTime(task.PlannedEnd),
                    ProjectScheduleLinkedWork.IsOpen(task.Status, task.PackageStatus))).ToList(), ct);
            work.AddRange(tasks.Select(task => new ProjectScheduleLinkedWorkResponse("WorkPackage", task.Id,
                task.Title, task.Owner, task.Percent, task.Status.ToString(),
                $"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}",
                DateOnly.FromDateTime(task.PlannedStart), DateOnly.FromDateTime(task.PlannedEnd), task.ParentId,
                states.GetValueOrDefault(task.Id))));
        }
        if (canOpenProject && await permissions.HasAsync(callerUserId, "design.projects.view", ct))
        {
            var scopedTasks = DesignProgressTasks(projectId).Where(task => task.ProjectScheduleNodeId == nodeId);
            var designIds = await scopedTasks.Select(task => task.DesignProjectId).Distinct().ToListAsync(ct);
            var directlyAccessible = await projectAccess.GetAccessibleDesignProjectIdsAsync(callerUserId, ct);
            var visibleIds = new List<int>();
            foreach (var designId in designIds)
            {
                if (directlyAccessible.Contains(designId) || await projectAccess.ReachesDelegatedRecordAsync(
                        callerUserId, entry => entry.DesignProjectId == designId, ct))
                    visibleIds.Add(designId);
            }
            var tasks = await scopedTasks.Where(task => visibleIds.Contains(task.DesignProjectId))
                .Select(task => new
                {
                    task.Id,
                    task.Name,
                    task.DesignProjectId,
                    task.Status,
                    task.ApprovalStatus,
                    DossierStatus = task.DesignProject.Status,
                    task.PlannedStart,
                    task.PlannedEnd,
                    ParentId = task.ParentTaskId,
                    Owner = task.AssigneeMember.User.FullName ?? task.AssigneeMember.User.Email,
                    Percent = task.Status == DesignScheduleStatus.Completed ? 100 : task.ProgressPercent,
                }).ToListAsync(ct);
            var states = await ProjectScheduleFrame.StatesAsync(db, TaskPrioritySources.DesignTask, tasks.Select(task =>
                new FrameRow(task.Id, projectId, nodeId, task.PlannedStart, task.PlannedEnd,
                    ProjectScheduleLinkedWork.IsOpen(task.Status, task.ApprovalStatus, task.DossierStatus))).ToList(), ct);
            work.AddRange(tasks.Select(task => new ProjectScheduleLinkedWorkResponse("Design", task.Id,
                task.Name, task.Owner, task.Percent, task.Status.ToString(),
                $"/admin/design-projects/{task.DesignProjectId}?tab=schedule&taskId={task.Id}",
                task.PlannedStart, task.PlannedEnd, task.ParentId, states.GetValueOrDefault(task.Id))));
        }
        if (await permissions.HasAsync(callerUserId, "construction.tasks.view", ct) &&
            await projectAccess.CanAccessConstructionProjectsAsync(callerUserId, [projectId], ct,
                ConstructionProjectKey.ViewAllPermission(ConstructionRecordType.ConstructionTask)) &&
            (await projectAccess.GetAccessibleOperationalProjectIdsAsync(callerUserId, ct)).Contains(projectId))
        {
            var tasks = await ProjectScheduleLinkedWork.ConstructionTasks(db, projectId)
                .Where(task => task.ProjectScheduleNodeId == nodeId)
                .Select(task => new
                {
                    task.Id,
                    task.Name,
                    task.Status,
                    task.PlannedStart,
                    task.PlannedEnd,
                    Owner = task.Owner == null ? null : task.Owner.FullName ?? task.Owner.Email,
                    Percent = task.Status == ConstructionTaskStatus.Completed ? 100 : task.ProgressPercent,
                }).ToListAsync(ct);
            var states = await ProjectScheduleFrame.StatesAsync(db, TaskPrioritySources.ConstructionTask,
                tasks.Select(task => new FrameRow(task.Id, projectId, nodeId, task.PlannedStart, task.PlannedEnd,
                    ProjectScheduleLinkedWork.IsOpen(task.Status))).ToList(), ct);
            work.AddRange(tasks.Select(task => new ProjectScheduleLinkedWorkResponse("Construction", task.Id,
                task.Name, task.Owner, task.Percent, task.Status.ToString(),
                ConstructionTaskLinks.Of(projectId, task.Id),
                task.PlannedStart, task.PlannedEnd, null, states.GetValueOrDefault(task.Id))));
        }
        return work.OrderBy(task => task.Source).ThenBy(task => task.Title).ThenBy(task => task.Id).ToList();
    }

    private async Task<Loaded?> LoadAsync(int projectId, DateOnly today, CancellationToken ct)
    {
        var revision = await db.ProjectScheduleRevisions.AsNoTracking().Include(item => item.Items)
            .Where(item => item.OperationalProjectId == projectId && item.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(item => item.Version).FirstOrDefaultAsync(ct);
        if (revision is null) return null;

        var items = revision.Items.Select(item => new ProgressItem(item.NodeId, item.ParentNodeId, item.WbsCode, item.Title,
            item.PlannedStart, item.PlannedEnd, item.IsMilestone)).ToList();
        var threshold = await CmScheduleService.ReadDelayThresholdAsync(db, ct);
        var work = await WorkAsync(projectId, ct);
        return new(revision, ProjectScheduleProgressMath.Calculate(items, Linked(work), today, threshold), threshold,
            items, work);
    }

    private static List<WorkProgress> Linked(IEnumerable<SubPlanWork> work) =>
        work.Where(row => row.NodeId.HasValue).Select(row => new WorkProgress(row.NodeId!.Value, row.Percent)).ToList();

    /// <summary>Design and site work always have a row; a department has one per Project work package it owns.</summary>
    private async Task<List<ProjectScheduleSubPlanResponse>> SubPlansAsync(int projectId, Loaded loaded, DateOnly today,
        CancellationToken ct)
    {
        var departments = await db.DepartmentWorkPackages.AsNoTracking()
            .Where(package => package.OperationalProjectId == projectId && package.Status != WorkPackageStatus.Cancelled)
            .Select(package => new
            {
                package.DepartmentRoleGroupId,
                package.DepartmentRoleGroup.LabelKey,
                package.DepartmentRoleGroup.SortOrder,
            })
            .Distinct().ToListAsync(ct);
        var rows = new List<(string Key, string Kind, string? LabelKey)>
        {
            (DesignKey, DesignSubPlan, null),
            (ConstructionKey, ConstructionSubPlan, null),
        };
        rows.AddRange(departments.OrderBy(item => item.SortOrder).ThenBy(item => item.DepartmentRoleGroupId)
            .Select(item => (DepartmentKey(item.DepartmentRoleGroupId), DepartmentSubPlan, (string?)item.LabelKey)));
        var workByKey = loaded.Work.ToLookup(row => row.Key);

        return rows.Select(row =>
        {
            var work = workByKey[row.Key].ToList();
            // The Project's own math on one sub-plan's work, so both read the same way (FR-065, FR-066).
            var progress = ProjectScheduleProgressMath.Calculate(loaded.Items, Linked(work), today, loaded.Threshold);
            return new ProjectScheduleSubPlanResponse
            {
                Key = row.Key,
                Kind = row.Kind,
                DepartmentLabelKey = row.LabelKey,
                LinkedCount = progress.Leaves.Sum(leaf => leaf.LinkedCount),
                ActualPercent = progress.ActualPercent,
                UncountedCount = progress.UncountedWorkCount,
                OverdueCount = work.Count(item => item.IsOpen && item.PlannedEnd < today),
                UnlinkedOpenCount = work.Count(item => item.IsOpen && !item.NodeId.HasValue),
            };
        }).ToList();
    }

    private async Task<List<SubPlanWork>> WorkAsync(int projectId, CancellationToken ct)
    {
        var result = new List<SubPlanWork>();
        foreach (var linked in new[] { true, false })
        {
            var department = await DepartmentProgressTasks(projectId, linked).Select(task => new
            {
                Node = task.ProjectScheduleNodeId,
                task.Status,
                task.ProgressPercent,
                task.PlannedEnd,
                PackageStatus = task.WorkPackage.Status,
                task.WorkPackage.DepartmentRoleGroupId,
            }).ToListAsync(ct);
            var design = await DesignProgressTasks(projectId, linked).Select(task => new
            {
                Node = task.ProjectScheduleNodeId,
                task.Status,
                task.ProgressPercent,
                task.PlannedEnd,
                task.ApprovalStatus,
                DossierStatus = task.DesignProject.Status,
            }).ToListAsync(ct);
            var construction = await ProjectScheduleLinkedWork.ConstructionTasks(db, projectId, linked).Select(task => new
            {
                Node = task.ProjectScheduleNodeId,
                task.Status,
                task.ProgressPercent,
                task.PlannedEnd,
            }).ToListAsync(ct);

            result.AddRange(department.Select(row => new SubPlanWork(DepartmentKey(row.DepartmentRoleGroupId), row.Node,
                row.Status is WorkTaskStatus.Completed or WorkTaskStatus.Verified ? 100 : row.ProgressPercent,
                DateOnly.FromDateTime(row.PlannedEnd), ProjectScheduleLinkedWork.IsOpen(row.Status, row.PackageStatus))));
            result.AddRange(design.Select(row => new SubPlanWork(DesignKey, row.Node,
                row.Status == DesignScheduleStatus.Completed ? 100 : row.ProgressPercent, row.PlannedEnd,
                ProjectScheduleLinkedWork.IsOpen(row.Status, row.ApprovalStatus, row.DossierStatus))));
            result.AddRange(construction.Select(row => new SubPlanWork(ConstructionKey, row.Node,
                row.Status == ConstructionTaskStatus.Completed ? 100 : row.ProgressPercent, row.PlannedEnd,
                ProjectScheduleLinkedWork.IsOpen(row.Status))));
        }
        return result;
    }

    /// <summary>The frame state of every open linked task, for the counts.</summary>
    private async Task<List<(Guid NodeId, ScheduleFrameResponse State)>> FrameStatesAsync(int projectId, CancellationToken ct)
    {
        var department = (await DepartmentProgressTasks(projectId).Select(task => new
        {
            task.Id,
            Node = task.ProjectScheduleNodeId!.Value,
            task.Status,
            task.PlannedStart,
            task.PlannedEnd,
            PackageStatus = task.WorkPackage.Status,
        }).ToListAsync(ct))
            .Select(task => new FrameRow(task.Id, projectId, task.Node, DateOnly.FromDateTime(task.PlannedStart),
                DateOnly.FromDateTime(task.PlannedEnd),
                ProjectScheduleLinkedWork.IsOpen(task.Status, task.PackageStatus))).ToList();
        var design = (await DesignProgressTasks(projectId).Select(task => new
        {
            task.Id,
            Node = task.ProjectScheduleNodeId!.Value,
            task.Status,
            task.ApprovalStatus,
            task.PlannedStart,
            task.PlannedEnd,
            DossierStatus = task.DesignProject.Status,
        }).ToListAsync(ct))
            .Select(task => new FrameRow(task.Id, projectId, task.Node, task.PlannedStart, task.PlannedEnd,
                ProjectScheduleLinkedWork.IsOpen(task.Status, task.ApprovalStatus, task.DossierStatus))).ToList();
        var construction = (await ProjectScheduleLinkedWork.ConstructionTasks(db, projectId).Select(task => new
        {
            task.Id,
            Node = task.ProjectScheduleNodeId!.Value,
            task.Status,
            task.PlannedStart,
            task.PlannedEnd,
        }).ToListAsync(ct))
            .Select(task => new FrameRow(task.Id, projectId, task.Node, task.PlannedStart, task.PlannedEnd,
                ProjectScheduleLinkedWork.IsOpen(task.Status))).ToList();

        var result = new List<(Guid, ScheduleFrameResponse)>();
        foreach (var (source, rows) in new[]
                 {
                     (TaskPrioritySources.WorkTask, department), (TaskPrioritySources.DesignTask, design),
                     (TaskPrioritySources.ConstructionTask, construction),
                 })
        {
            var states = await ProjectScheduleFrame.StatesAsync(db, source, rows, ct);
            result.AddRange(rows.Where(row => states.ContainsKey(row.TaskId))
                .Select(row => (row.NodeId, states[row.TaskId])));
        }
        return result;
    }

    private IQueryable<DepartmentWorkTask> DepartmentProgressTasks(int projectId, bool linked = true) =>
        ProjectScheduleLinkedWork.DepartmentTasks(db, projectId, linked)
            .Where(task => task.WorkPackage.Status != WorkPackageStatus.Cancelled);

    private IQueryable<DesignScheduleTask> DesignProgressTasks(int projectId, bool linked = true) =>
        ProjectScheduleLinkedWork.DesignTasks(db, projectId, linked)
            .Where(task => task.DesignProject.Status != DesignProjectStatus.Cancelled);

    private async Task<ProjectScheduleQuantityResponse> QuantityAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(callerUserId, QsViewPermission, ct) ||
            !await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct))
            return new() { State = "Hidden" };

        return await boqComparison.QuantityAsync(projectId, ct);
    }

    private async Task<ProjectScheduleContractComparisonResponse> ContractAsync(
        int projectId, ProjectScheduleRevision revision, CancellationToken ct)
    {
        var scheduleEnd = revision.Items.Max(item => item.PlannedEnd);
        var (_, frameEnd) = await OperationalProjectService.ContractFrameAsync(db, projectId, ct);
        var contractEnd = frameEnd.HasValue ? DateOnly.FromDateTime(frameEnd.Value) : (DateOnly?)null;
        return new()
        {
            ScheduleEndDate = scheduleEnd,
            ProjectEndDate = contractEnd,
            DaysDifference = contractEnd.HasValue ? scheduleEnd.DayNumber - contractEnd.Value.DayNumber : null,
        };
    }

    private async Task NotifyLateAsync(int projectId, string projectCode, int? projectManagerUserId, Loaded loaded, CancellationToken ct)
    {
        var candidates = new[] { projectManagerUserId, loaded.Revision.SubmittedByUserId }
            .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        var recipients = await db.Users.AsNoTracking().Where(user => candidates.Contains(user.Id) && user.IsActive)
            .Select(user => user.Id).ToListAsync(ct);
        var progress = loaded.Progress;
        // view=progress opens the published version even while a newer draft is being edited.
        await notifications.NotifyManyFromTemplateAsync(recipients, DelayedTemplateCode, new Dictionary<string, string>
        {
            ["projectCode"] = projectCode,
            ["plan"] = Number(progress.PlanPercent!.Value),
            ["actual"] = Number(progress.ActualPercent!.Value),
            ["delay"] = Number(progress.DelayPercent!.Value),
            ["threshold"] = Number(loaded.Threshold),
        }, nameof(OperationalProject), projectId, $"/admin/operational-projects/{projectId}?tab=schedule&view=progress");
    }

    private static string Number(decimal value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
