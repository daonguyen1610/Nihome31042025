using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Slice-1 implementation of <see cref="IConstructionTaskService"/> for
/// the M4 Gantt (NIH-141) feature. Handles validation, cycle detection
/// in the predecessor graph, planned-vs-actual date rules and the
/// overdue roll-up used by the Gantt list header.
/// </summary>
public partial class ConstructionTaskService(
    AppDbContext db,
    ILogger<ConstructionTaskService> logger,
    IProjectAccessService access) : IConstructionTaskService
{
    private const int MaxPageSize = 200;
    private const int MaxBulkDelete = 100;

    public async Task<ConstructionTaskListResponse> ListAsync(
        ConstructionTaskListParams p,
        CancellationToken ct = default,
        IReadOnlySet<int>? accessibleProjectIds = null)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 50 : p.PageSize, 1, MaxPageSize);

        var q = db.ConstructionTasks
            .AsNoTracking()
            .Include(t => t.DesignProject)
            .Include(t => t.OperationalProject)
            .Include(t => t.Owner)
            .Include(t => t.Predecessors)
                .ThenInclude(pd => pd.PredecessorTask)
            .Where(t => (t.ArchivedAt != null) == p.Archived);

        if (accessibleProjectIds is not null)
            q = q.Where(t => accessibleProjectIds.Contains(t.OperationalProjectId));
        if (p.OperationalProjectId.HasValue) q = q.Where(t => t.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) q = q.Where(t => t.DesignProjectId == p.DesignProjectId.Value);
        if (p.OwnerUserId.HasValue) q = q.Where(t => t.OwnerUserId == p.OwnerUserId.Value);
        if (!string.IsNullOrWhiteSpace(p.Priority))
        {
            var priorities = p.Priority.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(value => ReadPriority(value, TaskPriority.Medium))
                .ToList();
            q = q.Where(t => priorities.Contains(t.Priority));
        }
        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            q = q.Where(t => EF.Functions.Like(t.Name, $"%{term}%")
                          || EF.Functions.Like(t.TaskCode, $"%{term}%")
                          || (t.Wbs != null && EF.Functions.Like(t.Wbs, $"%{term}%")));
        }

        var today = await DisplaySettings.TodayAsync(db, ct);

        // Quick views show what each would hold, so count before applying the chosen one.
        var statusCounts = await q
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status.ToString(), x => x.Count, ct);
        var overdueCount = await q.CountAsync(t => t.PlannedEnd < today
            && t.Status != ConstructionTaskStatus.Completed
            && t.Status != ConstructionTaskStatus.Cancelled, ct);

        if (!string.IsNullOrWhiteSpace(p.Status))
        {
            var statuses = p.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<ConstructionTaskStatus>(s, true, out var v) ? (ConstructionTaskStatus?)v : null)
                .Where(v => v.HasValue)
                .Select(v => v!.Value)
                .ToList();
            if (statuses.Count > 0) q = q.Where(t => statuses.Contains(t.Status));
        }
        if (p.OverdueOnly == true)
        {
            q = q.Where(t => t.PlannedEnd < today
                          && t.Status != ConstructionTaskStatus.Completed
                          && t.Status != ConstructionTaskStatus.Cancelled);
        }

        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderBy(t => t.PlannedStart)
            .ThenBy(t => t.TaskCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new ConstructionTaskListResponse
        {
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = await MapWithFramesAsync(rows, today, ct),
            StatusCounts = statusCounts,
            OverdueCount = overdueCount,
        };
    }

    public async Task<ConstructionTaskResponse?> GetAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.ConstructionTasks
            .AsNoTracking()
            .Include(t => t.DesignProject)
            .Include(t => t.OperationalProject)
            .Include(t => t.Owner)
            .Include(t => t.Predecessors)
                .ThenInclude(pd => pd.PredecessorTask)
            .FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null) return null;
        var response = (await MapWithFramesAsync([entity], await DisplaySettings.TodayAsync(db, ct), ct))[0];
        response.ProgressReporterUserId = await PublishedSiteManagerAsync(entity.OperationalProjectId, ct);
        return response;
    }

    public async Task<ConstructionTaskResponse> CreateAsync(CreateConstructionTaskRequest request, int callerUserId, CancellationToken ct = default)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ConstructionTaskOperationException("Tên công việc là bắt buộc.");
        }
        if (request.PlannedEnd < request.PlannedStart)
        {
            throw new ConstructionTaskOperationException("Ngày kết thúc dự kiến phải sau hoặc bằng ngày bắt đầu.");
        }

        var dossier = await ConstructionProjectKey.FindDossierAsync(db, request.DesignProjectId, ct);
        var operationalProjectId = await ConstructionProjectKey.ResolveAsync(db, request.OperationalProjectId, dossier, ct);
        await using var transaction = await BeginFrameTransactionAsync(request.PredecessorTaskIds is { Count: > 0 }, ct);
        await ValidateProjectScheduleNodeAsync(operationalProjectId, request.ProjectScheduleNodeId,
            request.PlannedStart, request.PlannedEnd, null, ct);

        if (request.OwnerUserId.HasValue &&
            !await db.Users.AnyAsync(u => u.Id == request.OwnerUserId.Value, ct))
        {
            throw new ConstructionTaskOperationException($"Người phụ trách #{request.OwnerUserId} không tồn tại.");
        }
        await RequireTaskOwnerAsync(request.OwnerUserId, operationalProjectId, ct);

        var code = (request.TaskCode ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(code))
        {
            code = await AllocateTaskCodeAsync(operationalProjectId, ct);
        }
        else if (await db.ConstructionTasks.AnyAsync(t => t.OperationalProjectId == operationalProjectId && t.TaskCode == code, ct))
        {
            throw new ConstructionTaskOperationException($"Mã công việc '{code}' đã được dùng trong dự án này.");
        }

        var entity = new ConstructionTask
        {
            DesignProjectId = request.DesignProjectId,
            OperationalProjectId = operationalProjectId,
            ProjectScheduleNodeId = request.ProjectScheduleNodeId,
            TaskCode = code,
            Wbs = TrimOrNull(request.Wbs),
            Name = name,
            Description = TrimOrNull(request.Description),
            PlannedStart = request.PlannedStart,
            PlannedEnd = request.PlannedEnd,
            ProgressPercent = 0,
            OwnerUserId = request.OwnerUserId,
            Status = ConstructionTaskStatus.Planned,
            Priority = ReadPriority(request.Priority, TaskPriority.Medium),
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        db.ConstructionTasks.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            throw new ConstructionCodeConflictException();
        }
        if (request.PredecessorTaskIds is { Count: > 0 })
        {
            await ReplacePredecessorsAsync(entity, request.PredecessorTaskIds, ct);
        }
        if (transaction is not null) await transaction.CommitAsync(ct);

        logger.LogInformation("ConstructionTask {Id} ({Code}) created on project {ProjectId}",
            entity.Id, entity.TaskCode, entity.OperationalProjectId);
        return (await GetAsync(entity.Id, ct))!;
    }

    public async Task<ConstructionTaskResponse?> UpdateAsync(int id, UpdateConstructionTaskRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.ConstructionTasks.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        // shortcut: checked only when the caller sends it (the UI always does), require it once no client omits it.
        if (request.ExpectedUpdatedAt.HasValue && request.ExpectedUpdatedAt.Value != entity.UpdatedAt)
            throw new CrmConcurrencyException("Công việc đã đổi sau khi bạn mở. Tải lại rồi sửa tiếp.");

        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ConstructionTaskOperationException("Tên công việc là bắt buộc.");
        }
        if (request.PlannedEnd < request.PlannedStart)
        {
            throw new ConstructionTaskOperationException("Ngày kết thúc dự kiến phải sau hoặc bằng ngày bắt đầu.");
        }
        if (request.ActualStart.HasValue && request.ActualEnd.HasValue
            && request.ActualEnd.Value < request.ActualStart.Value)
        {
            throw new ConstructionTaskOperationException("Ngày kết thúc thực tế phải sau hoặc bằng ngày bắt đầu thực tế.");
        }
        if (request.ProgressPercent < 0 || request.ProgressPercent > 100)
        {
            throw new ConstructionTaskOperationException("Tiến độ hoàn thành phải từ 0 đến 100.");
        }
        if (!Enum.TryParse<ConstructionTaskStatus>(request.Status, true, out var nextStatus))
        {
            throw new ConstructionTaskOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
        }
        if (request.OwnerUserId.HasValue &&
            !await db.Users.AnyAsync(u => u.Id == request.OwnerUserId.Value, ct))
        {
            throw new ConstructionTaskOperationException($"Người phụ trách #{request.OwnerUserId} không tồn tại.");
        }
        // Only a new owner is checked, so a task whose owner left the team can still be edited.
        if (request.OwnerUserId != entity.OwnerUserId)
            await RequireTaskOwnerAsync(request.OwnerUserId, entity.OperationalProjectId, ct);
        await using var transaction = await BeginFrameTransactionAsync(true, ct);
        await ValidateProjectScheduleNodeAsync(entity.OperationalProjectId, request.ProjectScheduleNodeId,
            request.PlannedStart, request.PlannedEnd, entity, ct);

        var progressPercent = ProgressFor(entity.Status, nextStatus, request.ProgressPercent);
        var (resolvedStatus, resolvedActualEnd) = ApplyStatusRules(
            nextStatus, request.ActualStart, request.ActualEnd, progressPercent,
            await DisplaySettings.TodayAsync(db, ct));
        var progressChanged = entity.ProgressPercent != progressPercent;
        // Completed counts as 100% in the Project schedule, so it follows the same reporter as the percent (005 FR-082).
        if (progressChanged || entity.ActualStart != request.ActualStart || entity.ActualEnd != resolvedActualEnd ||
            (entity.Status == ConstructionTaskStatus.Completed) != (resolvedStatus == ConstructionTaskStatus.Completed))
            await EnsureProgressReporterAsync(entity.Id, callerUserId, ct);
        entity.Wbs = TrimOrNull(request.Wbs);
        entity.ProjectScheduleNodeId = request.ProjectScheduleNodeId;
        entity.Name = name;
        entity.Description = TrimOrNull(request.Description);
        entity.PlannedStart = request.PlannedStart;
        entity.PlannedEnd = request.PlannedEnd;
        entity.ActualStart = request.ActualStart;
        entity.ProgressPercent = progressPercent;
        entity.OwnerUserId = request.OwnerUserId;
        entity.Priority = await TaskPriorityHistory.ChangeAsync(db, TaskPrioritySources.ConstructionTask, entity.Id,
            entity.Priority, request.Priority, request.PriorityReason, callerUserId,
            message => new ConstructionTaskOperationException(message), ct);
        entity.Status = resolvedStatus;
        entity.ActualEnd = resolvedActualEnd;
        // Saved with the task, so a refused dependency leaves nothing half saved. Replacing refuses archived ones.
        if (request.PredecessorTaskIds is not null)
            await ReplacePredecessorsAsync(entity, request.PredecessorTaskIds, ct);
        // Checked whatever status was read: another request may have cancelled the task and archived a predecessor.
        else if (resolvedStatus != ConstructionTaskStatus.Cancelled)
            await RecordArchiving.EnsurePredecessorsActiveAsync(db, entity.Id, ct);
        if (progressChanged)
        {
            entity.ProgressReportedAt = DateTime.UtcNow;
            entity.ProgressReportedByUserId = callerUserId;
        }
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("ConstructionTask {Id} updated (status={Status}, progress={Progress}%)",
            id, entity.Status, entity.ProgressPercent);
        return await GetAsync(id, ct);
    }

    public async Task<ConstructionTaskResponse?> UpdateProgressAsync(int id, UpdateConstructionTaskProgressRequest request, int callerUserId, CancellationToken ct = default)
    {
        if (request.ProgressPercent < 0 || request.ProgressPercent > 100)
        {
            throw new ConstructionTaskOperationException("Tiến độ hoàn thành phải từ 0 đến 100.");
        }
        var entity = await db.ConstructionTasks.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);

        await EnsureProgressReporterAsync(entity.Id, callerUserId, ct);
        await using var transaction = await BeginFrameTransactionAsync(true, ct);

        entity.ProgressPercent = request.ProgressPercent;
        entity.ProgressReportedAt = DateTime.UtcNow;
        entity.ProgressReportedByUserId = callerUserId;
        if (request.ActualStart.HasValue) entity.ActualStart = request.ActualStart;
        if (request.ActualEnd.HasValue) entity.ActualEnd = request.ActualEnd;

        var requestedStatus = entity.Status;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!Enum.TryParse<ConstructionTaskStatus>(request.Status, true, out var st))
            {
                throw new ConstructionTaskOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
            }
            requestedStatus = st;
        }
        entity.ProgressPercent = ProgressFor(entity.Status, requestedStatus, entity.ProgressPercent);
        var (resolvedStatus, resolvedActualEnd) = ApplyStatusRules(
            requestedStatus, entity.ActualStart, entity.ActualEnd, entity.ProgressPercent,
            await DisplaySettings.TodayAsync(db, ct));
        entity.Status = resolvedStatus;
        entity.ActualEnd = resolvedActualEnd;

        if (entity.ActualStart.HasValue && entity.ActualEnd.HasValue
            && entity.ActualEnd.Value < entity.ActualStart.Value)
        {
            throw new ConstructionTaskOperationException("Ngày kết thúc thực tế phải sau hoặc bằng ngày bắt đầu thực tế.");
        }
        if (entity.Status != ConstructionTaskStatus.Cancelled)
            await RecordArchiving.EnsurePredecessorsActiveAsync(db, entity.Id, ct);

        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<ConstructionTaskResponse?> SetPriorityAsync(int id, SetTaskPriorityRequest request, int callerUserId,
        bool callerCanManage, CancellationToken ct = default)
    {
        var entity = await db.ConstructionTasks.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (entity.OwnerUserId != callerUserId && !callerCanManage)
            throw new ConstructionTaskOperationException(
                "Chỉ người phụ trách hoặc người quản lý công việc công trường mới đổi được mức ưu tiên.");
        if (entity.Status is ConstructionTaskStatus.Completed or ConstructionTaskStatus.Cancelled)
            throw new ConstructionTaskOperationException("Công việc đã kết thúc nên không đổi mức ưu tiên được.");
        var priority = await TaskPriorityHistory.ChangeAsync(db, TaskPrioritySources.ConstructionTask, entity.Id,
            entity.Priority, request.Priority, request.Reason, callerUserId,
            message => new ConstructionTaskOperationException(message), ct);
        if (entity.Priority == priority) return await GetAsync(id, ct);
        entity.Priority = priority;
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public Task<IReadOnlyList<TaskPriorityChangeResponse>> GetPriorityHistoryAsync(int id, CancellationToken ct = default) =>
        TaskPriorityHistory.ListAsync(db, TaskPrioritySources.ConstructionTask, id, ct);

    private static TaskPriority ReadPriority(string? value, TaskPriority current) =>
        TaskPriorityRules.TryRead(value, current, out var priority)
            ? priority
            : throw new ConstructionTaskOperationException(TaskPriorityRules.InvalidMessage);

    /// <summary>A new owner must be on the Project and be able to open the task (001 FR-106).</summary>
    private async Task RequireTaskOwnerAsync(int? userId, int operationalProjectId, CancellationToken ct)
    {
        await ConstructionProjectKey.RequireAssigneeAsync(access, userId, operationalProjectId, "ownerUserId", ct);
        if (userId is { } id && !(await access.GetConstructionTaskAssigneeIdsAsync(operationalProjectId, ct)).Contains(id))
            throw new ConstructionProjectKeyException(ConstructionProjectKey.AssigneeWithoutTaskViewCode, "ownerUserId",
                "Người này chưa có quyền Xem công việc thi công (construction.tasks.view). Nhờ Quản trị cấp quyền, hoặc chọn người khác.");
    }

    /// <summary>The only account that reports actuals once a baseline is published; null before that.</summary>
    private Task<int?> PublishedSiteManagerAsync(int projectId, CancellationToken ct) =>
        db.CmScheduleBaselines.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == "Published")
            .OrderByDescending(x => x.Version).Select(x => (int?)x.SiteManagerUserId).FirstOrDefaultAsync(ct);

    private async Task EnsureProgressReporterAsync(int taskId, int callerUserId, CancellationToken ct)
    {
        var projectId = await db.ConstructionTasks.AsNoTracking().Where(x => x.Id == taskId)
            .Select(x => (int?)x.OperationalProjectId).SingleOrDefaultAsync(ct);
        if (!projectId.HasValue) return;
        var siteManagerId = await PublishedSiteManagerAsync(projectId.Value, ct);
        if (siteManagerId.HasValue && (siteManagerId.Value != callerUserId ||
            !await db.OperationalProjectMembers.AnyAsync(x => x.OperationalProjectId == projectId &&
                x.UserId == callerUserId && x.StartedAt <= DateTime.UtcNow && x.EndedAt == null && x.User.IsActive, ct)))
            throw new ConstructionTaskOperationException(
                "Chỉ Chỉ huy trưởng được phân công mới được báo cáo tiến độ thực tế của công trường.",
                "CONSTRUCTION_PROGRESS_REPORTER_ONLY");
    }

    public async Task<ConstructionTaskResponse> SetPredecessorsAsync(int id, SetConstructionTaskPredecessorsRequest request, int callerUserId, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await db.ConstructionTasks
            .Include(t => t.Predecessors)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new ConstructionTaskOperationException($"Công việc #{id} không tồn tại.");

        RecordArchiving.EnsureActive(entity.ArchivedAt);
        await ReplacePredecessorsAsync(entity, request.PredecessorTaskIds ?? new List<int>(), ct);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetAsync(id, ct))!;
    }

    // ------------------------------ Helpers ---------------------------------

    private async Task<string> AllocateTaskCodeAsync(int projectId, CancellationToken ct)
    {
        var used = await db.ConstructionTasks
            .Where(t => t.OperationalProjectId == projectId)
            .Select(t => t.TaskCode)
            .ToListAsync(ct);
        var maxSeq = used
            .Select(c =>
            {
                var idx = c.LastIndexOf('-');
                if (idx < 0 || idx == c.Length - 1) return 0;
                return int.TryParse(c[(idx + 1)..], out var n) ? n : 0;
            })
            .DefaultIfEmpty(0)
            .Max();
        return $"T-{maxSeq + 1:D3}";
    }

    /// <summary>A task that becomes Completed is 100% done, so the Project schedule and CM count the same.</summary>
    private static int ProgressFor(ConstructionTaskStatus current, ConstructionTaskStatus requested, int progress) =>
        current != ConstructionTaskStatus.Completed && requested == ConstructionTaskStatus.Completed ? 100 : progress;

    /// <summary>
    /// Slice-1 status/date rules — kept intentionally permissive so the
    /// owner can correct a mistake, but auto-derives obvious edges from
    /// the numeric fields so the Gantt chart never contradicts them.
    /// Returns the resolved <c>(status, actualEnd)</c> pair so the
    /// caller can persist both without duplicating the branching.
    /// </summary>
    private static (ConstructionTaskStatus Status, DateOnly? ActualEnd) ApplyStatusRules(
        ConstructionTaskStatus requested,
        DateOnly? actualStart,
        DateOnly? actualEnd,
        int progress,
        DateOnly today)
    {
        // 100% progress => Completed, and auto-fill actualEnd to today
        // if the user didn't supply one. Without this, we'd be left with
        // an ambiguous "100% but still InProgress" state that the Gantt
        // header would silently misclassify.
        if (progress >= 100)
        {
            // Today is the business date; a start recorded after it must not end before it begins.
            return (ConstructionTaskStatus.Completed, actualEnd ?? (actualStart > today ? actualStart : today));
        }
        // Actual start set + not yet Completed/Cancelled => at least
        // InProgress. Preserve an already-InProgress request.
        if (actualStart.HasValue && requested == ConstructionTaskStatus.Planned)
        {
            return (ConstructionTaskStatus.InProgress, actualEnd);
        }
        return (requested, actualEnd);
    }

    private async Task ReplacePredecessorsAsync(ConstructionTask task, List<int> predecessorIds, CancellationToken ct)
    {
        var cleanIds = predecessorIds
            .Where(id => id > 0 && id != task.Id)
            .Distinct()
            .ToList();

        if (cleanIds.Count > 0)
        {
            var candidates = await db.ConstructionTasks
                .AsNoTracking()
                .Where(t => t.ArchivedAt == null && cleanIds.Contains(t.Id))
                .Select(t => new { t.Id, t.OperationalProjectId })
                .ToListAsync(ct);
            var missing = cleanIds.Except(candidates.Select(c => c.Id)).ToList();
            if (missing.Count > 0)
            {
                throw new ConstructionTaskOperationException(
                    $"Công việc tiền nhiệm không tồn tại: {string.Join(", ", missing)}.");
            }
            var crossProject = candidates.Where(c => c.OperationalProjectId != task.OperationalProjectId).ToList();
            if (crossProject.Count > 0)
            {
                throw new ConstructionTaskOperationException(
                    "Tiền nhiệm phải cùng dự án với công việc hiện tại.");
            }
            // Cycle check: pretend to add each edge, then DFS from `task`
            // and verify we don't loop back to it through the existing graph.
            await EnsureNoCycleAsync(task.Id, cleanIds, ct);
        }

        // Diff against the existing edges instead of blindly delete+insert.
        // Keeps the audit trail readable ("no-op saves" no longer flip
        // dependency rows) and cuts a round-trip when nothing changed.
        var existing = await db.ConstructionTaskDependencies
            .Where(d => d.TaskId == task.Id)
            .ToListAsync(ct);
        var wantedSet = cleanIds.ToHashSet();
        var existingSet = existing.Select(e => e.PredecessorTaskId).ToHashSet();

        var toRemove = existing.Where(e => !wantedSet.Contains(e.PredecessorTaskId)).ToList();
        var toAdd = cleanIds.Where(id => !existingSet.Contains(id)).ToList();

        if (toRemove.Count > 0)
        {
            db.ConstructionTaskDependencies.RemoveRange(toRemove);
        }
        foreach (var pid in toAdd)
        {
            db.ConstructionTaskDependencies.Add(new ConstructionTaskDependency
            {
                TaskId = task.Id,
                PredecessorTaskId = pid,
            });
        }
        if (toRemove.Count > 0 || toAdd.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task EnsureNoCycleAsync(int taskId, List<int> newPredecessorIds, CancellationToken ct)
    {
        // Build the adjacency map (successor -> predecessors) for the same
        // project so DFS stays small even on large graphs.
        var project = await db.ConstructionTasks
            .Where(t => t.Id == taskId)
            .Select(t => t.OperationalProjectId)
            .FirstAsync(ct);
        var edges = await db.ConstructionTaskDependencies
            .AsNoTracking()
            .Where(d => d.Task.OperationalProjectId == project)
            .Select(d => new { d.TaskId, d.PredecessorTaskId })
            .ToListAsync(ct);

        var adj = edges
            .GroupBy(e => e.TaskId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.PredecessorTaskId).ToHashSet());
        adj[taskId] = new HashSet<int>(newPredecessorIds); // simulate replacement

        // DFS: starting from taskId, follow predecessors — if we come back
        // to taskId we've formed a cycle.
        var visited = new HashSet<int>();
        var stack = new Stack<int>();
        foreach (var start in newPredecessorIds) stack.Push(start);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node == taskId)
            {
                throw new ConstructionTaskOperationException(
                    "Cấu hình tiền nhiệm tạo vòng lặp phụ thuộc.");
            }
            if (!visited.Add(node)) continue;
            if (adj.TryGetValue(node, out var preds))
            {
                foreach (var p in preds) stack.Push(p);
            }
        }
    }

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>
    /// Holds the schedule lock of the frame check until the task is written. A write that relies on another
    /// task staying active reads it under Serializable, so an archive cannot slip in between.
    /// </summary>
    private async Task<IDbContextTransaction?> BeginFrameTransactionAsync(bool readsPredecessors, CancellationToken ct) =>
        db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(
                readsPredecessors ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, ct) : null;

    /// <summary>Construction work stays inside its item; an extension goes through PH-09.</summary>

    private async Task ValidateProjectScheduleNodeAsync(int projectId, Guid? nodeId,
        DateOnly plannedStart, DateOnly plannedEnd, ConstructionTask? existing, CancellationToken ct) =>
        await ProjectScheduleFrame.EvaluateAsync(db, projectId, TaskPrioritySources.ConstructionTask, existing?.Id,
            new FrameInput(nodeId, plannedStart, plannedEnd, existing?.ProjectScheduleNodeId,
                existing?.PlannedStart, existing?.PlannedEnd, AllowOverrun: false),
            (refusal, frame) => new ConstructionTaskOperationException(refusal switch
            {
                FrameRefusal.NoPublishedSchedule => "Chưa có tiến độ tổng thể đã phát hành để liên kết đầu việc.",
                FrameRefusal.NodeRequired => "Cần liên kết đầu việc thi công với mốc WBS đang phát hành.",
                FrameRefusal.NodeNotPublished => "Mốc WBS không còn trong tiến độ đang phát hành. Hãy chọn lại mốc hiện hành.",
                _ => $"Ngày thi công phải nằm trong khung WBS {frame!.WbsCode} ({frame.ItemStart:yyyy-MM-dd} đến {frame.ItemEnd:yyyy-MM-dd}).",
            }), ct);

    private async Task<List<ConstructionTaskResponse>> MapWithFramesAsync(
        IReadOnlyList<ConstructionTask> tasks, DateOnly today, CancellationToken ct)
    {
        var rows = tasks.Where(task => task.ProjectScheduleNodeId.HasValue)
            .Select(task => new FrameRow(task.Id, task.OperationalProjectId, task.ProjectScheduleNodeId!.Value,
                task.PlannedStart, task.PlannedEnd, ProjectScheduleLinkedWork.IsOpen(task.Status)))
            .ToList();
        var states = await ProjectScheduleFrame.StatesAsync(db, TaskPrioritySources.ConstructionTask, rows, ct);
        return tasks.Select(task =>
        {
            var response = Map(task, today);
            response.ScheduleFrame = states.GetValueOrDefault(task.Id);
            return response;
        }).ToList();
    }

    private static ConstructionTaskResponse Map(ConstructionTask t, DateOnly today) => new()
    {
        ArchivedAt = t.ArchivedAt,
        ArchivedByUserId = t.ArchivedByUserId,
        ArchiveReason = t.ArchiveReason,
        RestoreUntil = t.RestoreUntil,
        Id = t.Id,
        OperationalProjectId = t.OperationalProjectId,
        OperationalProjectCode = t.OperationalProject?.Code,
        OperationalProjectName = t.OperationalProject?.Name,
        DesignProjectId = t.DesignProjectId,
        DesignProjectCode = t.DesignProject?.ProjectCode,
        DesignProjectName = t.DesignProject?.Name,
        TaskCode = t.TaskCode,
        Wbs = t.Wbs,
        Name = t.Name,
        Description = t.Description,
        PlannedStart = t.PlannedStart,
        PlannedEnd = t.PlannedEnd,
        ActualStart = t.ActualStart,
        ActualEnd = t.ActualEnd,
        ProgressPercent = t.ProgressPercent,
        ProgressReportedAt = t.ProgressReportedAt,
        ProgressReportedByUserId = t.ProgressReportedByUserId,
        OwnerUserId = t.OwnerUserId,
        OwnerName = t.Owner?.FullName,
        ProjectScheduleNodeId = t.ProjectScheduleNodeId,
        Status = t.Status.ToString(),
        Priority = t.Priority.ToString(),
        IsOverdue = t.PlannedEnd < today
                    && t.Status != ConstructionTaskStatus.Completed
                    && t.Status != ConstructionTaskStatus.Cancelled,
        Predecessors = t.Predecessors
            .OrderBy(pd => pd.PredecessorTask?.TaskCode)
            .Select(pd => new ConstructionTaskDependencyResponse
            {
                Id = pd.Id,
                PredecessorTaskId = pd.PredecessorTaskId,
                PredecessorTaskCode = pd.PredecessorTask?.TaskCode,
                PredecessorTaskName = pd.PredecessorTask?.Name,
                PredecessorStatus = pd.PredecessorTask?.Status.ToString(),
            }).ToList(),
        CreatedAt = t.CreatedAt,
        UpdatedAt = t.UpdatedAt,
    };
}
