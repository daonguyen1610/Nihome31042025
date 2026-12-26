using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class RollingPlanService(AppDbContext db, IProjectAccessService access, TimeProvider? clock = null) : IRollingPlanService
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    private sealed record LineState(RollingPlanLine Line, int? Actual, decimal? Deviation, bool IsLate, bool Cancelled)
    {
        public bool NeedsCause => IsLate && string.IsNullOrWhiteSpace(Line.LateCause);
    }

    public async Task<List<RollingPlanSummaryResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        await FreezeDueAsync(projectId, ct);
        var query = db.RollingPlans.AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.Task)
            .Where(x => x.OperationalProjectId == projectId);
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        var ordered = query.OrderByDescending(x => x.WeekStart);
        var plans = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        var siteManagers = await SiteManagersAsync(plans, ct);
        var names = await UserNamesAsync(plans.Select(x => x.CreatedByUserId), ct);
        var liveThreshold = plans.Any(x => !x.IsClosed) ? await CmScheduleService.ReadDelayThresholdAsync(db, ct) : 0;
        return plans.Select(plan => new RollingPlanSummaryResponse(plan.Id, plan.WeekStart, plan.IsClosed, plan.Lines.Count,
            StatesOf(plan, siteManagers[plan.BaselineId], liveThreshold).Count(x => x.IsLate), names.GetValueOrDefault(plan.CreatedByUserId))).ToList();
    }

    public async Task<RollingPlanPrefillResponse> PrefillAsync(int projectId, DateOnly? requestedWeek, CancellationToken ct)
    {
        await FreezeDueAsync(projectId, ct);
        var weekStart = requestedWeek ?? RollingPlanMath.MondayOf(await TodayAsync(ct));
        await RequireCurrentWeekAsync(weekStart, ct);
        var baseline = await PublishedBaselineAsync(projectId, ct);
        var baselineLines = LeafLines(baseline);
        var previous = await PreviousPlanAsync(projectId, weekStart, ct);
        var taskIds = RollingPlanMath.TasksInWindow(baselineLines.Values, weekStart).ToHashSet();
        var carried = previous?.Lines.Select(x => x.TaskId).Where(baselineLines.ContainsKey).ToHashSet() ?? [];
        var tasks = await db.ConstructionTasks.AsNoTracking()
            .Where(x => x.ArchivedAt == null && x.OperationalProjectId == projectId && x.Status != ConstructionTaskStatus.Cancelled && (taskIds.Contains(x.Id) || carried.Contains(x.Id)))
            .ToDictionaryAsync(x => x.Id, ct);
        var lines = tasks.Values
            .Where(task => taskIds.Contains(task.Id) || task.ProgressPercent < 100)
            .OrderBy(task => baselineLines[task.Id].PlannedStart).ThenBy(task => baselineLines[task.Id].Wbs, StringComparer.Ordinal)
            .Select(task => new RollingPlanSuggestedLine(task.Id, baselineLines[task.Id].Wbs, baselineLines[task.Id].Name,
                baselineLines[task.Id].PlannedStart, baselineLines[task.Id].PlannedEnd, task.ProgressPercent, !taskIds.Contains(task.Id)))
            .ToList();
        var threshold = await CmScheduleService.ReadDelayThresholdAsync(db, ct);
        var assigneeIds = await access.GetConstructionAssigneeIdsAsync(projectId, ct);
        var names = await UserNamesAsync(assigneeIds, ct);
        var members = assigneeIds.Select(id => new RollingPlanMember(id, names.GetValueOrDefault(id) ?? string.Empty)).OrderBy(x => x.Name).ToList();
        return new RollingPlanPrefillResponse(weekStart, threshold, lines, members, previous is null ? [] : await MissingCausesAsync(previous, ct));
    }

    public async Task<RollingPlanResponse?> GetAsync(int projectId, int id, CancellationToken ct)
    {
        await FreezeDueAsync(projectId, ct);
        var plan = await db.RollingPlans.AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.Task)
            .Include(x => x.Lines).ThenInclude(x => x.Changes)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        return plan is null ? null : await ToResponseAsync(plan, ct);
    }

    public async Task<RollingPlanResponse> CreateAsync(int projectId, RollingPlanCreateRequest request, int userId, CancellationToken ct)
    {
        await using var archiveTransaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        await FreezeDueAsync(projectId, ct);
        await RequireCurrentWeekAsync(request.WeekStart, ct);
        var baseline = await PublishedBaselineAsync(projectId, ct);
        var existingId = await db.RollingPlans.Where(x => x.OperationalProjectId == projectId && x.WeekStart == request.WeekStart)
            .Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (existingId.HasValue)
            throw new RollingPlanException(RollingPlanCodes.Exists, "Tuần này đã có kế hoạch. Mở kế hoạch đó để sửa.", parameters: new { existingId });
        var previous = await PreviousPlanAsync(projectId, request.WeekStart, ct);
        if (previous is not null && (await MissingCausesAsync(previous, ct)).Count > 0)
            throw new RollingPlanException(RollingPlanCodes.CauseRequired, "Còn dòng chậm của kế hoạch trước chưa ghi nguyên nhân. Ghi nguyên nhân rồi lập lại.");
        var now = time.GetUtcNow().UtcDateTime;
        var plan = new RollingPlan
        {
            OperationalProjectId = projectId,
            WeekStart = request.WeekStart,
            BaselineId = baseline.Id,
            CreatedByUserId = userId,
            CreatedAt = now,
            UpdatedByUserId = userId,
            UpdatedAt = now,
        };
        // A new plan has no late line yet, so a cause is only written through Update or SetLateCause.
        request.Lines.ForEach(x => x.LateCause = null);
        foreach (var line in await ValidatedLinesAsync(projectId, baseline, request.Lines, ct))
            plan.Lines.Add(new RollingPlanLine { TaskId = line.TaskId }.Fill(line, userId, now));
        db.RollingPlans.Add(plan);
        try { await db.SaveChangesAsync(ct); }
        // The unique index stops a second plan for the same week that slipped past the check above.
        catch (DbUpdateException ex) when (!SqlErrors.IsDeadlock(ex))
        {
            db.ChangeTracker.Clear();
            var winner = await db.RollingPlans.Where(x => x.OperationalProjectId == projectId && x.WeekStart == request.WeekStart)
                .Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
            if (winner is null) throw;
            throw new RollingPlanException(RollingPlanCodes.Exists, "Tuần này đã có kế hoạch. Mở kế hoạch đó để sửa.", parameters: new { existingId = winner });
        }
        if (archiveTransaction is not null) await archiveTransaction.CommitAsync(ct);
        return await GetAsync(projectId, plan.Id, ct) ?? throw new InvalidOperationException("The saved rolling plan could not be read back.");
    }

    public async Task<RollingPlanResponse?> UpdateAsync(int projectId, int id, RollingPlanUpdateRequest request, int userId, CancellationToken ct)
    {
        await using var archiveTransaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        await FreezeDueAsync(projectId, ct);
        var plan = await db.RollingPlans.Include(x => x.Lines).ThenInclude(x => x.Task)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (plan is null) return null;
        if (plan.IsClosed)
            throw new RollingPlanException(RollingPlanCodes.Closed, "Tuần này đã đóng nên chỉ xem được. Chỉ ghi bổ sung nguyên nhân chậm.");
        CrmConcurrency.Apply(db, plan, request.RowVersion);
        var baseline = await db.CmScheduleBaselines.AsNoTracking().SingleAsync(x => x.Id == plan.BaselineId, ct);
        var requested = await ValidatedLinesAsync(projectId, baseline, request.Lines, ct);
        var lateTaskIds = StatesOf(plan, await SiteManagerAsync(plan.BaselineId, ct), await ThresholdOfAsync(plan, ct))
            .Where(x => x.IsLate).Select(x => x.Line.TaskId).ToHashSet();
        // A cause may change only on a line that is late now, the same rule as SetLateCause.
        if (requested.Any(line => !lateTaskIds.Contains(line.TaskId) && line.LateCause != plan.Lines.FirstOrDefault(x => x.TaskId == line.TaskId)?.LateCause))
            throw new RollingPlanException(RollingPlanCodes.CauseNotAllowed, "Không ghi được nguyên nhân: dòng này không chậm.");
        var dropped = plan.Lines.Where(x => requested.All(line => line.TaskId != x.TaskId)).ToList();
        // A late line, or one with logged changes, stays until the week closes: deleting it would dodge the cause rule (FR-055) or erase its history (FR-059).
        var loggedLineIds = await db.RollingPlanLineChanges.Where(x => x.Line.RollingPlanId == plan.Id).Select(x => x.RollingPlanLineId).Distinct().ToListAsync(ct);
        var lockedNames = dropped.Where(x => lateTaskIds.Contains(x.TaskId) || loggedLineIds.Contains(x.Id)).Select(x => x.Task.Name).ToList();
        if (lockedNames.Count > 0)
            throw new RollingPlanException(RollingPlanCodes.LineLocked, "Dòng đang chậm hoặc đã có lịch sử thay đổi không bỏ khỏi kế hoạch được. Giữ dòng đến hết tuần.", "lines", new { names = string.Join(", ", lockedNames) });
        var now = time.GetUtcNow().UtcDateTime;
        db.RollingPlanLines.RemoveRange(dropped);
        foreach (var line in requested)
        {
            var row = plan.Lines.FirstOrDefault(x => x.TaskId == line.TaskId);
            if (row is null) plan.Lines.Add(row = new RollingPlanLine { TaskId = line.TaskId });
            row.Fill(line, userId, now);
        }
        plan.UpdatedByUserId = userId; plan.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (archiveTransaction is not null) await archiveTransaction.CommitAsync(ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<RollingPlanResponse?> SetLateCauseAsync(int projectId, int id, int lineId, RollingPlanLateCauseRequest request, int userId, CancellationToken ct)
    {
        await FreezeDueAsync(projectId, ct);
        var plan = await db.RollingPlans.Include(x => x.Lines).ThenInclude(x => x.Task)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        var line = plan?.Lines.FirstOrDefault(x => x.Id == lineId);
        if (plan is null || line is null) return null;
        CrmConcurrency.Apply(db, plan, request.RowVersion);
        var cause = Text(request.LateCause, "lateCause");
        if (cause is null) throw LineInvalid("lateCause", "Nguyên nhân chậm không được để trống.");
        var siteManager = await SiteManagerAsync(plan.BaselineId, ct);
        var state = StatesOf(plan, siteManager, await ThresholdOfAsync(plan, ct)).Single(x => x.Line.Id == lineId);
        if (!state.IsLate || await NextWeekPlanExistsAsync(plan, ct))
            throw new RollingPlanException(RollingPlanCodes.CauseNotAllowed, "Không ghi được nguyên nhân: dòng này không chậm, hoặc kế hoạch tuần sau đã được lập.");
        var now = time.GetUtcNow().UtcDateTime;
        line.Record(RollingPlanLineChange.LateCause, line.LateCause, cause, userId, now);
        line.LateCause = cause; line.LateCauseByUserId = userId; line.LateCauseAt = now;
        plan.UpdatedByUserId = userId; plan.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task FreezeDueAsync(int? projectId, CancellationToken ct)
    {
        var today = await TodayAsync(ct);
        var lastClosedWeek = today.AddDays(-RollingPlanMath.WeekDays);
        var due = await db.RollingPlans.Include(x => x.Lines).ThenInclude(x => x.Task)
            .Where(x => x.FrozenAt == null && x.WeekStart <= lastClosedWeek && (projectId == null || x.OperationalProjectId == projectId)).ToListAsync(ct);
        if (due.Count == 0) return;
        var threshold = await CmScheduleService.ReadDelayThresholdAsync(db, ct);
        var siteManagers = await SiteManagersAsync(due, ct);
        var now = time.GetUtcNow().UtcDateTime;
        foreach (var plan in due)
        {
            foreach (var line in plan.Lines) line.ActualPercentFrozen = RollingPlanMath.ActualOf(line.Task, siteManagers[plan.BaselineId]);
            plan.ThresholdPercent = threshold; plan.FrozenAt = now;
        }
        try { await db.SaveChangesAsync(ct); }
        // The worker or another request froze the same plan first; the numbers it wrote are the ones to keep.
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
    }

    private async Task<DateOnly> TodayAsync(CancellationToken ct)
    {
        var zoneId = await db.SiteSettings.Select(x => x.DisplayTimeZoneId).FirstOrDefaultAsync(ct);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, DisplaySettings.ResolveTimeZone(zoneId)));
    }

    private async Task RequireCurrentWeekAsync(DateOnly weekStart, CancellationToken ct)
    {
        if (weekStart != RollingPlanMath.MondayOf(await TodayAsync(ct)))
            throw new RollingPlanException(RollingPlanCodes.WeekInvalid, "Chỉ lập được kế hoạch cho tuần hiện tại, bắt đầu từ Thứ Hai.", "weekStart");
    }

    private async Task<CmScheduleBaseline> PublishedBaselineAsync(int projectId, CancellationToken ct) =>
        await db.CmScheduleBaselines.AsNoTracking().Where(x => x.OperationalProjectId == projectId && x.Status == "Published")
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct)
        ?? throw new RollingPlanException(RollingPlanCodes.NoBaseline, "Dự án chưa có tiến độ CM đã công bố. Nhờ Phòng CM công bố tiến độ rồi lập lại.");

    private static Dictionary<int, CmScheduleLine> LeafLines(CmScheduleBaseline baseline) =>
        JsonSerializer.Deserialize<List<CmScheduleLine>>(baseline.ItemsJson)!.Where(x => x.IsLeaf && !x.IsMilestone).ToDictionary(x => x.TaskId);

    private Task<RollingPlan?> PreviousPlanAsync(int projectId, DateOnly weekStart, CancellationToken ct) =>
        db.RollingPlans.AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.Task)
            .Where(x => x.OperationalProjectId == projectId && x.WeekStart < weekStart).OrderByDescending(x => x.WeekStart).FirstOrDefaultAsync(ct);

    private Task<bool> NextWeekPlanExistsAsync(RollingPlan plan, CancellationToken ct) =>
        db.RollingPlans.AnyAsync(x => x.OperationalProjectId == plan.OperationalProjectId && x.WeekStart > plan.WeekStart, ct);

    private async Task<List<RollingPlanMissingCause>> MissingCausesAsync(RollingPlan plan, CancellationToken ct)
    {
        var states = StatesOf(plan, await SiteManagerAsync(plan.BaselineId, ct), await ThresholdOfAsync(plan, ct));
        return states.Where(x => x.NeedsCause).Select(x => new RollingPlanMissingCause(x.Line.Id, x.Line.Task.Name, x.Deviation!.Value)).ToList();
    }

    private static List<LineState> StatesOf(RollingPlan plan, int siteManagerUserId, decimal liveThreshold)
    {
        var threshold = plan.ThresholdPercent ?? liveThreshold;
        return plan.Lines.Select(line =>
        {
            var cancelled = line.Task.Status == ConstructionTaskStatus.Cancelled;
            var actual = plan.IsClosed ? line.ActualPercentFrozen : RollingPlanMath.ActualOf(line.Task, siteManagerUserId);
            var deviation = RollingPlanMath.Deviation(actual, line.ExpectedWeek1Percent);
            return new LineState(line, actual, deviation, RollingPlanMath.IsLate(deviation, threshold, cancelled), cancelled);
        }).ToList();
    }

    private async Task<decimal> ThresholdOfAsync(RollingPlan plan, CancellationToken ct) =>
        plan.ThresholdPercent ?? await CmScheduleService.ReadDelayThresholdAsync(db, ct);

    private Task<int> SiteManagerAsync(int baselineId, CancellationToken ct) =>
        db.CmScheduleBaselines.AsNoTracking().Where(x => x.Id == baselineId).Select(x => x.SiteManagerUserId).SingleAsync(ct);

    private Task<Dictionary<int, int>> SiteManagersAsync(IEnumerable<RollingPlan> plans, CancellationToken ct)
    {
        var ids = plans.Select(x => x.BaselineId).Distinct().ToList();
        return db.CmScheduleBaselines.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.SiteManagerUserId, ct);
    }

    private async Task<Dictionary<int, string>> UserNamesAsync(IEnumerable<int> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.FullName }).ToListAsync(ct);
        return users.ToDictionary(x => x.Id, x => x.FullName ?? string.Empty);
    }

    private async Task<RollingPlanResponse> ToResponseAsync(RollingPlan plan, CancellationToken ct)
    {
        var threshold = await ThresholdOfAsync(plan, ct);
        var states = StatesOf(plan, await SiteManagerAsync(plan.BaselineId, ct), threshold);
        var names = await UserNamesAsync(plan.Lines.Select(x => x.ResponsibleUserId).Concat(plan.Lines.SelectMany(x => x.Changes).Select(x => x.ChangedByUserId)), ct);
        var lines = states.OrderBy(x => x.Line.Task.Wbs ?? x.Line.Task.TaskCode, StringComparer.Ordinal).Select(x => new RollingPlanLineResponse(
            x.Line.Id, x.Line.TaskId, x.Line.Task.Wbs ?? x.Line.Task.TaskCode, x.Line.Task.Name, x.Line.ResponsibleUserId, names.GetValueOrDefault(x.Line.ResponsibleUserId),
            x.Line.ExpectedWeek1Percent, x.Line.ExpectedWeek2Percent, x.Line.Obstacle, x.Line.LateCause,
            x.Actual, plan.IsClosed, x.Actual.HasValue, x.Deviation, x.IsLate, x.NeedsCause, x.Cancelled,
            x.Line.Changes.OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id)
                .Select(c => new RollingPlanChangeResponse(c.Field, c.OldValue, c.NewValue, names.GetValueOrDefault(c.ChangedByUserId), c.ChangedAt)).ToList())).ToList();
        return new RollingPlanResponse(plan.Id, plan.OperationalProjectId, plan.WeekStart, RollingPlanMath.WindowEnd(plan.WeekStart), plan.IsClosed,
            threshold, CrmConcurrency.Encode(plan.RowVersion), await NextWeekPlanExistsAsync(plan, ct), lines);
    }

    private async Task<List<RollingPlanLineRequest>> ValidatedLinesAsync(int projectId, CmScheduleBaseline baseline, List<RollingPlanLineRequest> lines, CancellationToken ct)
    {
        if (lines.Count == 0) throw LineInvalid("lines", "Kế hoạch cần ít nhất một dòng công việc.");
        var allowed = LeafLines(baseline);
        var taskIds = lines.Select(x => x.TaskId).ToList();
        var existing = await db.ConstructionTasks.AsNoTracking().Where(x => x.ArchivedAt == null && x.OperationalProjectId == projectId && taskIds.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var field = $"lines[{i}]";
            if (!allowed.ContainsKey(line.TaskId) || !existing.Contains(line.TaskId) || taskIds.Count(x => x == line.TaskId) > 1)
                throw LineInvalid($"{field}.taskId", "Công việc không thuộc tiến độ CM đã công bố của Dự án, hoặc bị chọn hai lần.");
            RequirePercent(line.ExpectedWeek1Percent, $"{field}.expectedWeek1Percent");
            RequirePercent(line.ExpectedWeek2Percent, $"{field}.expectedWeek2Percent");
            if (line.ResponsibleUserId is null) throw LineInvalid($"{field}.responsibleUserId", "Chọn người phụ trách cho mỗi dòng.");
            line.Obstacle = Text(line.Obstacle, $"{field}.obstacle");
            line.LateCause = Text(line.LateCause, $"{field}.lateCause");
        }
        foreach (var user in lines.Select(x => x.ResponsibleUserId!.Value).Distinct())
            await ConstructionProjectKey.RequireAssigneeAsync(access, user, projectId, "responsibleUserId", ct);
        return lines;
    }

    private static void RequirePercent(decimal? value, string field)
    {
        if (value is not >= 0 or not <= 100) throw LineInvalid(field, "Nhập % dự kiến từ 0 đến 100, ví dụ 60.");
    }

    private static string? Text(string? value, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length <= RollingPlan.MaxTextLength ? text
            : throw LineInvalid(field, $"Ghi chú tối đa {RollingPlan.MaxTextLength:#,##0} ký tự.");
    }

    private static RollingPlanException LineInvalid(string field, string message) => new(RollingPlanCodes.LineInvalid, message, field);
}

internal static class RollingPlanLineMapping
{
    private static string Show(decimal percent) => percent.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Copies a validated request line and logs each change to the expected % and the late cause; the cause keeps its author and time only when the text changes.</summary>
    public static RollingPlanLine Fill(this RollingPlanLine row, RollingPlanLineRequest line, int userId, DateTime now)
    {
        row.ResponsibleUserId = line.ResponsibleUserId!.Value;
        row.Record(RollingPlanLineChange.ExpectedWeek1, Show(row.ExpectedWeek1Percent), Show(line.ExpectedWeek1Percent!.Value), userId, now);
        row.Record(RollingPlanLineChange.ExpectedWeek2, Show(row.ExpectedWeek2Percent), Show(line.ExpectedWeek2Percent!.Value), userId, now);
        row.ExpectedWeek1Percent = line.ExpectedWeek1Percent!.Value;
        row.ExpectedWeek2Percent = line.ExpectedWeek2Percent!.Value;
        row.Obstacle = line.Obstacle;
        if (line.LateCause != row.LateCause)
        {
            row.Record(RollingPlanLineChange.LateCause, row.LateCause, line.LateCause, userId, now);
            row.LateCause = line.LateCause;
            row.LateCauseByUserId = line.LateCause is null ? null : userId;
            row.LateCauseAt = line.LateCause is null ? null : now;
        }
        return row;
    }
}
