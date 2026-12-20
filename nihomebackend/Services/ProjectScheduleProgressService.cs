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

    /// <summary>Writes today's snapshot for an active Project and tells the PM when it turns late.</summary>
    Task CaptureAsync(int projectId, DateOnly today, CancellationToken ct);
}

public sealed class ProjectScheduleProgressService(
    AppDbContext db,
    IProjectScheduleService schedules,
    IPermissionService permissions,
    IProjectAccessService projectAccess,
    INotificationService notifications,
    ILogger<ProjectScheduleProgressService> logger) : IProjectScheduleProgressService
{
    public const string NotPublishedStatus = "NotPublished";
    public const string DelayedTemplateCode = "project.schedule.delayed";
    private const string QsViewPermission = "construction.qs.view";

    private sealed record Loaded(ProjectScheduleRevision Revision, ProjectProgress Progress, decimal Threshold);

    public async Task<ProjectScheduleProgressResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await schedules.CanReadAsync(projectId, callerUserId, ct)) return null;
        var today = await DisplaySettings.TodayAsync(db, ct);
        var loaded = await LoadAsync(projectId, today, ct);
        if (loaded is null) return new ProjectScheduleProgressResponse { AsOfDate = today, Status = NotPublishedStatus };

        var progress = loaded.Progress;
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
                }).ToList(),
        };
    }

    public async Task CaptureAsync(int projectId, DateOnly today, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => new { item.Code, item.ProjectManagerUserId, item.Status }).SingleOrDefaultAsync(ct);
        if (project is null || project.Status != OperationalProjectStatus.Active) return;

        var loaded = await LoadAsync(projectId, today, ct);
        if (loaded is null || loaded.Progress.LinkedLeafCount == 0) return;

        // The lock covers only the snapshot read and write, not the task and settings reads above.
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
        if (transaction is not null) await transaction.CommitAsync(ct);

        if (turnedLate) await NotifyLateAsync(projectId, project.Code, project.ProjectManagerUserId, loaded, ct);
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
        return new(revision, ProjectScheduleProgressMath.Calculate(items, await WorkAsync(projectId, ct), today, threshold), threshold);
    }

    private async Task<List<WorkProgress>> WorkAsync(int projectId, CancellationToken ct)
    {
        var department = await ProjectScheduleLinkedWork.DepartmentTasks(db, projectId)
            .Where(task => task.WorkPackage.Status != WorkPackageStatus.Cancelled)
            .Select(task => new { Node = task.ProjectScheduleNodeId!.Value, task.Status, task.ProgressPercent }).ToListAsync(ct);
        var design = await ProjectScheduleLinkedWork.DesignTasks(db, projectId)
            .Where(task => task.DesignProject.Status != DesignProjectStatus.Cancelled)
            .Select(task => new { Node = task.ProjectScheduleNodeId!.Value, task.Status, task.ProgressPercent }).ToListAsync(ct);
        var construction = await ProjectScheduleLinkedWork.ConstructionTasks(db, projectId)
            .Select(task => new { Node = task.ProjectScheduleNodeId!.Value, task.Status, task.ProgressPercent }).ToListAsync(ct);

        return department.Select(row => new WorkProgress(row.Node,
                row.Status is WorkTaskStatus.Completed or WorkTaskStatus.Verified ? 100 : row.ProgressPercent))
            .Concat(design.Select(row => new WorkProgress(row.Node,
                row.Status == DesignScheduleStatus.Completed ? 100 : row.ProgressPercent)))
            .Concat(construction.Select(row => new WorkProgress(row.Node,
                row.Status == ConstructionTaskStatus.Completed ? 100 : row.ProgressPercent)))
            .ToList();
    }

    private async Task<ProjectScheduleQuantityResponse> QuantityAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(callerUserId, QsViewPermission, ct) ||
            !await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct))
            return new() { State = "Hidden" };

        var boqRevisionId = await BoqLineage.CurrentApprovedRevisionIdAsync(db, projectId, ct);
        if (boqRevisionId is null) return new() { State = "NoApprovedBoq" };

        var lines = await db.ProjectBoqLines.AsNoTracking().Where(line => line.ProjectBoqRevisionId == boqRevisionId)
            .Select(line => new BoqQuantityLine(line.ItemCode, line.ApprovedQuantity, line.BudgetUnitPrice)).ToListAsync(ct);
        var done = await db.ConstructionQsBatchLines.AsNoTracking()
            .Where(line => line.ConstructionQsBatch.OperationalProjectId == projectId &&
                line.ConstructionQsBatch.Direction == ConstructionQsDirection.Upstream &&
                line.ConstructionQsBatch.Status == ConstructionReviewStatus.CmApproved &&
                line.ConstructionQsBatch.RecordState == ConstructionQsRecordState.Active &&
                line.ConstructionQsBatch.IsActiveLineage &&
                line.ConstructionQsBatch.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal)
            .GroupBy(line => line.ItemCode).Select(group => new { Code = group.Key, Quantity = group.Sum(line => line.Quantity) })
            .ToDictionaryAsync(row => row.Code, row => row.Quantity, ct);

        var result = BoqQuantityProgressMath.Calculate(lines, done);
        return result.Percent is null
            ? new() { State = "NoApprovedBoq" }
            : new() { State = "Ready", Percent = result.Percent, UnmatchedCodeCount = result.UnmatchedCodes.Count };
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
        try
        {
            var candidates = new[] { projectManagerUserId, loaded.Revision.SubmittedByUserId }
                .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
            var recipients = await db.Users.AsNoTracking().Where(user => candidates.Contains(user.Id) && user.IsActive)
                .Select(user => user.Id).ToListAsync(ct);
            var progress = loaded.Progress;
            await notifications.NotifyManyFromTemplateAsync(recipients, DelayedTemplateCode, new Dictionary<string, string>
            {
                ["projectCode"] = projectCode,
                ["plan"] = Number(progress.PlanPercent!.Value),
                ["actual"] = Number(progress.ActualPercent!.Value),
                ["delay"] = Number(progress.DelayPercent!.Value),
                ["threshold"] = Number(loaded.Threshold),
            }, nameof(OperationalProject), projectId, $"/admin/operational-projects/{projectId}?tab=progress");
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogError(error, "Late-schedule notice for project {ProjectId} was not sent. The snapshot is saved; tell the PM from the Project page", projectId);
        }
    }

    private static string Number(decimal value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
