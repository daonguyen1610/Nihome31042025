using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed record FrameWindow(Guid NodeId, int RevisionVersion, string WbsCode,
    DateOnly ItemStart, DateOnly ItemEnd, DateOnly? ContractEnd);

public sealed record FrameExplanation(Guid NodeId, DateOnly ItemEnd, DateOnly TaskEnd);

/// <summary>The values before the save are null for a new task.</summary>
public sealed record FrameInput(Guid? NodeId, DateOnly Start, DateOnly End,
    Guid? OldNodeId = null, DateOnly? OldStart = null, DateOnly? OldEnd = null,
    bool AllowOverrun = true, string? Reason = null);

public sealed record FrameCheck(FrameWindow Frame, FrameInput Input, IReadOnlyList<FrameExplanation> Explanations);

public enum FrameRefusal { None, NodeRequired, NoPublishedSchedule, NodeNotPublished, StartsBeforeItem, EndsAfterItem, ReasonRequired }

public sealed record FrameDecision(FrameRefusal Refusal, int DaysOver, int ContractDaysOver, bool RecordReason);

public sealed record FrameEvaluation(FrameCheck Check, FrameDecision Decision);

/// <summary>A task whose state against its item is read; closed tasks have no state.</summary>
public sealed record FrameRow(int TaskId, int ProjectId, Guid NodeId, DateOnly Start, DateOnly End, bool IsOpen);

/// <summary>An open task outside its item in one schedule version (FR-077). Stored as JSON at publication.</summary>
public sealed record ScheduleFrameWarning(string Source, int TaskId, string Reference, string WbsCode,
    DateOnly TaskStart, DateOnly TaskEnd, DateOnly ItemStart, DateOnly ItemEnd, bool StartsBeforeItem, bool EndsAfterItem);

/// <summary>The explanation is missing for a task that ends after its item.</summary>
public sealed class ProjectScheduleOverrunException(IReadOnlyDictionary<string, object> parameters)
    : Exception("Công việc kết thúc sau mục WBS. Hãy nhập lý do.")
{
    public const string Code = "SCHEDULE_OVERRUN_REASON_REQUIRED";
    public IReadOnlyDictionary<string, object> Params { get; } = parameters;
}

/// <summary>
/// The one rule for a task against its master-schedule item (FR-019, FR-073), shared by the three task kinds.
/// Department and design tasks may end late with a reason; construction tasks may not.
/// </summary>
public static class ProjectScheduleFrame
{
    public const string OverrunTemplateCode = "project.schedule.overrun";
    private const int MaxNotifiedReasonLength = 300;

    public const string Inside = "Inside";
    public const string Explained = "OverrunExplained";
    public const string Unexplained = "OverrunUnexplained";
    public const string OutsideFrame = "OutsideFrame";

    public static FrameDecision Decide(FrameCheck check)
    {
        var (frame, input, explanations) = check;
        var isNew = input.OldEnd is null;
        var nodeChanged = !isNew && input.OldNodeId != input.NodeId;
        var startMovedEarlier = isNew || nodeChanged || input.Start < input.OldStart;
        var daysOver = Math.Max(0, input.End.DayNumber - frame.ItemEnd.DayNumber);
        var contractDaysOver = frame.ContractEnd is { } contractEnd
            ? Math.Max(0, input.End.DayNumber - contractEnd.DayNumber)
            : 0;
        FrameDecision Result(FrameRefusal refusal, bool record = false) => new(refusal, daysOver, contractDaysOver, record);

        // No overrun allowed: a save that moves either date must end up inside the item.
        if (!input.AllowOverrun && (isNew || nodeChanged || input.Start != input.OldStart || input.End != input.OldEnd))
            return Result(input.Start < frame.ItemStart ? FrameRefusal.StartsBeforeItem
                : daysOver > 0 ? FrameRefusal.EndsAfterItem
                : FrameRefusal.None);
        if (!input.AllowOverrun) return Result(FrameRefusal.None);
        if (input.Start < frame.ItemStart && startMovedEarlier) return Result(FrameRefusal.StartsBeforeItem);
        if (daysOver == 0) return Result(FrameRefusal.None);
        if (IsCovered(explanations, frame.NodeId, input.End, frame.ItemEnd)) return Result(FrameRefusal.None);
        if (!string.IsNullOrWhiteSpace(input.Reason)) return Result(FrameRefusal.None, record: true);
        return Result(isNew || nodeChanged || input.End > input.OldEnd ? FrameRefusal.ReasonRequired : FrameRefusal.None);
    }

    /// <summary>An earlier explanation covers the date while the item has not been shortened since.</summary>
    public static bool IsCovered(IEnumerable<FrameExplanation> explanations, Guid nodeId, DateOnly taskEnd, DateOnly itemEnd) =>
        explanations.Any(row => row.NodeId == nodeId && row.TaskEnd >= taskEnd && row.ItemEnd <= itemEnd);

    /// <summary>
    /// Orders task saves and publication of one project, so a save cannot pass against a schedule that is being
    /// replaced. Held until the caller's transaction ends; does nothing without one or outside SQL Server.
    /// </summary>
    public static async Task LockAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null ||
            db.Database.ProviderName != "Microsoft.EntityFrameworkCore.SqlServer") return;
        var resource = $"project-schedule-frame-{projectId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0
                THROW 51000, 'Unable to acquire the project schedule lock.', 1;
            """, ct);
    }

    /// <summary>
    /// Applies the rule before a save. Returns null when the project has no published schedule and the task picks
    /// no item. <paramref name="refuse"/> keeps each task kind's own error type and wording.
    /// </summary>
    public static async Task<FrameEvaluation?> EvaluateAsync(
        AppDbContext db, int projectId, string source, int? taskId, FrameInput input,
        Func<FrameRefusal, FrameWindow?, Exception> refuse, CancellationToken ct)
    {
        await LockAsync(db, projectId, ct);
        var revision = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(row => row.OperationalProjectId == projectId && row.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(row => row.Version)
            .Select(row => new { row.Id, row.Version })
            .FirstOrDefaultAsync(ct);
        if (revision is null)
        {
            if (input.NodeId.HasValue) throw refuse(FrameRefusal.NoPublishedSchedule, null);
            return null;
        }
        if (!input.NodeId.HasValue) throw refuse(FrameRefusal.NodeRequired, null);
        var nodeId = input.NodeId.Value;
        var item = await db.ProjectScheduleItems.AsNoTracking()
            .SingleOrDefaultAsync(row => row.RevisionId == revision.Id && row.NodeId == nodeId, ct)
            ?? throw refuse(FrameRefusal.NodeNotPublished, null);

        var (_, contractEnd) = await OperationalProjectService.ContractFrameAsync(db, projectId, ct);
        var frame = new FrameWindow(nodeId, revision.Version, item.WbsCode, item.PlannedStart, item.PlannedEnd,
            contractEnd.HasValue ? DateOnly.FromDateTime(contractEnd.Value) : null);
        var explanations = taskId is null
            ? []
            : await db.ProjectScheduleOverruns.AsNoTracking()
                .Where(row => row.Source == source && row.TaskId == taskId)
                .Select(row => new FrameExplanation(row.NodeId, row.ItemEnd, row.TaskEnd))
                .ToListAsync(ct);

        var check = new FrameCheck(frame, input, explanations);
        var decision = Decide(check);
        if (decision.Refusal == FrameRefusal.ReasonRequired)
            throw new ProjectScheduleOverrunException(new Dictionary<string, object>
            {
                ["wbsCode"] = frame.WbsCode,
                ["itemEnd"] = Iso(frame.ItemEnd),
                ["taskEnd"] = Iso(input.End),
                ["daysOver"] = decision.DaysOver,
                ["contractDaysOver"] = decision.ContractDaysOver,
            });
        if (decision.Refusal != FrameRefusal.None) throw refuse(decision.Refusal, frame);
        return new FrameEvaluation(check, decision);
    }

    /// <summary>Adds the history row when the save carries a needed reason. The caller saves it.</summary>
    public static async Task<ProjectScheduleOverrun?> RecordAsync(
        AppDbContext db, FrameEvaluation? evaluation, int projectId, string source, int taskId, int userId,
        CancellationToken ct)
    {
        if (evaluation is null || !evaluation.Decision.RecordReason) return null;
        var (frame, input, _) = evaluation.Check;
        var name = await db.Users.Where(user => user.Id == userId)
            .Select(user => user.FullName ?? user.Email).SingleOrDefaultAsync(ct);
        var row = new ProjectScheduleOverrun
        {
            OperationalProjectId = projectId,
            Source = source,
            TaskId = taskId,
            NodeId = frame.NodeId,
            RevisionVersion = frame.RevisionVersion,
            WbsCode = frame.WbsCode,
            ItemEnd = frame.ItemEnd,
            PreviousTaskEnd = input.OldEnd,
            TaskEnd = input.End,
            DaysOver = evaluation.Decision.DaysOver,
            Reason = input.Reason!.Trim(),
            RecordedByUserId = userId,
            RecordedByName = name ?? string.Empty,
            RecordedAt = DateTime.UtcNow,
        };
        db.ProjectScheduleOverruns.Add(row);
        return row;
    }

    /// <summary>Newest first. The caller checks that the user may see the task.</summary>
    public static async Task<IReadOnlyList<ScheduleOverrunResponse>> ListAsync(
        AppDbContext db, string source, int taskId, CancellationToken ct) =>
        await db.ProjectScheduleOverruns.AsNoTracking()
            .Where(row => row.Source == source && row.TaskId == taskId)
            .OrderByDescending(row => row.Id)
            .Select(row => new ScheduleOverrunResponse
            {
                Id = row.Id,
                WbsCode = row.WbsCode,
                RevisionVersion = row.RevisionVersion,
                ItemEnd = row.ItemEnd,
                PreviousTaskEnd = row.PreviousTaskEnd,
                TaskEnd = row.TaskEnd,
                DaysOver = row.DaysOver,
                Reason = row.Reason,
                RecordedByName = row.RecordedByName,
                RecordedAt = row.RecordedAt,
            })
            .ToListAsync(ct);

    /// <summary>The state of each open task against the published schedule, keyed by task id.</summary>
    public static async Task<IReadOnlyDictionary<int, ScheduleFrameResponse>> StatesAsync(
        AppDbContext db, string source, IReadOnlyCollection<FrameRow> rows, CancellationToken ct)
    {
        var open = rows.Where(row => row.IsOpen).ToList();
        var states = new Dictionary<int, ScheduleFrameResponse>();
        if (open.Count == 0) return states;

        var projectIds = open.Select(row => row.ProjectId).Distinct().ToList();
        var revisions = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(row => projectIds.Contains(row.OperationalProjectId) &&
                row.Status == ProjectScheduleRevisionStatus.Published)
            .Select(row => new { row.Id, row.OperationalProjectId, row.Version })
            .ToListAsync(ct);
        var currentIds = revisions.GroupBy(row => row.OperationalProjectId)
            .Select(group => group.OrderByDescending(row => row.Version).First().Id).ToList();
        var nodeIds = open.Select(row => row.NodeId).Distinct().ToList();
        var items = (await db.ProjectScheduleItems.AsNoTracking()
                .Where(row => currentIds.Contains(row.RevisionId) && nodeIds.Contains(row.NodeId))
                .ToListAsync(ct))
            .ToDictionary(row => row.NodeId);
        var taskIds = open.Select(row => row.TaskId).ToList();
        var explanations = (await db.ProjectScheduleOverruns.AsNoTracking()
                .Where(row => row.Source == source && taskIds.Contains(row.TaskId))
                .OrderBy(row => row.Id)
                .ToListAsync(ct))
            .ToLookup(row => row.TaskId);

        foreach (var row in open)
        {
            if (!items.TryGetValue(row.NodeId, out var item)) continue;
            var daysOver = Math.Max(0, row.End.DayNumber - item.PlannedEnd.DayNumber);
            var history = explanations[row.TaskId];
            var state = daysOver == 0 ? Inside
                : source == TaskPrioritySources.ConstructionTask ? OutsideFrame
                : IsCovered(history.Select(entry => new FrameExplanation(entry.NodeId, entry.ItemEnd, entry.TaskEnd)),
                    row.NodeId, row.End, item.PlannedEnd) ? Explained
                : Unexplained;
            states[row.TaskId] = new ScheduleFrameResponse
            {
                WbsCode = item.WbsCode,
                ItemStart = item.PlannedStart,
                ItemEnd = item.PlannedEnd,
                StartsBeforeItem = row.Start < item.PlannedStart,
                OverrunState = state,
                DaysOver = daysOver,
                LastReason = history.LastOrDefault()?.Reason,
            };
        }
        return states;
    }

    /// <summary>Tells the Project manager, the schedule author and the source's lead, never the actor (FR-074).</summary>
    public static async Task NotifyAsync(
        AppDbContext db, INotificationService notifications, ILogger logger, ProjectScheduleOverrun? row,
        string taskTitle, int? leadUserId, int actorUserId, CancellationToken ct)
    {
        if (row is null) return;
        try
        {
            var project = await db.OperationalProjects.AsNoTracking()
                .Where(item => item.Id == row.OperationalProjectId)
                .Select(item => new { item.Code, item.ProjectManagerUserId }).SingleAsync(ct);
            var author = await db.ProjectScheduleRevisions.AsNoTracking()
                .Where(item => item.OperationalProjectId == row.OperationalProjectId &&
                    item.Version == row.RevisionVersion)
                .Select(item => (int?)(item.SubmittedByUserId ?? item.CreatedByUserId)).FirstOrDefaultAsync(ct);
            var candidates = new[] { project.ProjectManagerUserId, author, leadUserId }
                .Where(id => id.HasValue && id != actorUserId).Select(id => id!.Value).Distinct().ToList();
            var recipients = await db.Users.AsNoTracking()
                .Where(user => candidates.Contains(user.Id) && user.IsActive)
                .Select(user => user.Id).ToListAsync(ct);
            var reason = row.Reason.Length > MaxNotifiedReasonLength
                ? string.Concat(row.Reason.AsSpan(0, MaxNotifiedReasonLength), "...")
                : row.Reason;
            await notifications.NotifyManyFromTemplateAsync(recipients, OverrunTemplateCode, new Dictionary<string, string>
            {
                ["projectCode"] = project.Code,
                ["wbsCode"] = row.WbsCode,
                ["taskTitle"] = taskTitle,
                ["daysOver"] = row.DaysOver.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["taskEnd"] = Iso(row.TaskEnd),
                ["itemEnd"] = Iso(row.ItemEnd),
                // Quoted so a typed reason is never read as a translation key.
                ["reason"] = $"“{reason}”",
                ["actorName"] = row.RecordedByName,
            }, nameof(OperationalProject), row.OperationalProjectId,
                $"/admin/operational-projects/{row.OperationalProjectId}?tab=schedule&view=progress");
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The task and its explanation are already committed; a failed notice must not look like a failed save.
            logger.LogError(error, "Schedule overrun notice failed. ProjectId={ProjectId} Source={Source} TaskId={TaskId}",
                row.OperationalProjectId, row.Source, row.TaskId);
        }
    }

    private static string Iso(DateOnly value) => value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
