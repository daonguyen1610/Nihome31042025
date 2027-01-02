using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed class CmScheduleException(string code, object? values = null) : Exception(code)
{
    public string Code { get; } = code;
    /// <summary>What changed, for errors the screen explains.</summary>
    public object? Values { get; } = values;
}

public sealed class CmScheduleService(AppDbContext db, IConstructionTaskService constructionTasks, IPermissionService permissions, CmScheduleNotifier mail)
{
    private static void Require(bool valid, string code) { if (!valid) throw new CmScheduleException(code); }
    private static List<CmScheduleLine> Lines(CmScheduleBaseline baseline) => JsonSerializer.Deserialize<List<CmScheduleLine>>(baseline.ItemsJson)!;
    private static CmScheduleCalendar Calendar(CmScheduleBaseline baseline) => new(
        JsonSerializer.Deserialize<int[]>(baseline.WorkingDaysOfWeekJson)!,
        JsonSerializer.Deserialize<DateOnly[]>(baseline.NonWorkingDatesJson)!);
    private IQueryable<ConstructionTask> Tasks(int projectId) => db.ConstructionTasks.Where(x => x.ArchivedAt == null && x.OperationalProjectId == projectId && x.Status != ConstructionTaskStatus.Cancelled);
    private IQueryable<OperationalProjectMember> Members(int projectId) => db.OperationalProjectMembers.Where(x =>
        x.OperationalProjectId == projectId && x.StartedAt <= DateTime.UtcNow && x.EndedAt == null && x.User.IsActive);

    /// <summary>CM plans only under a signed upstream construction contract.</summary>
    private Task<bool> HasSignedContractAsync(int projectId, CancellationToken ct) =>
        db.Contracts.AnyAsync(x => x.OperationalProjectId == projectId && x.Direction == ContractDirection.Upstream &&
            (x.Type == ContractType.Construction || x.Type == ContractType.DesignAndBuild || x.Type == ContractType.PermitAndConstruction || x.Type == ContractType.DesignPermitAndConstruction) &&
            (x.Status == ContractStatus.Signed || x.Status == ContractStatus.InProgress || x.Status == ContractStatus.OnHold), ct);

    private static CmScheduleBaseline? PreviousPublished(IEnumerable<CmScheduleBaseline> baselines, int version) =>
        baselines.Where(x => x.Status == "Published" && x.Version < version).MaxBy(x => x.Version);

    /// <summary>In construction, a version that adds or drops scope against the published one needs an approved VO.</summary>
    private async Task RequireVariationOrderAsync(int projectId, int? variationOrderId, IReadOnlyCollection<CmScheduleLine> lines, CancellationToken ct)
    {
        if (variationOrderId is { } id && await BaselineVariationOrder.IsUsableAsync(db, projectId, id, ct)) return;
        var scope = await ChangedScopeAsync(projectId, lines, ct);
        if (variationOrderId != null) throw new CmScheduleException("variationOrderInvalid", scope);
        if (scope != null) throw new CmScheduleException("variationOrderRequired", scope);
    }

    /// <summary>The tasks that make this version need a VO, or null when it needs none.</summary>
    private async Task<object?> ChangedScopeAsync(int projectId, IReadOnlyCollection<CmScheduleLine> lines,
        CancellationToken ct)
    {
        if (!await BaselineVariationOrder.InConstructionAsync(db, projectId, ct)) return null;
        var published = await db.CmScheduleBaselines.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == "Published")
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        if (published is null) return null;
        var change = CmScheduleScope.Diff(Lines(published), lines);
        return change.RequiresVariationOrder
            ? new
            {
                addedTasks = change.AddedTasks.Select(x => $"{x.Wbs} {x.Name}").ToList(),
                removedTasks = change.RemovedTasks.Select(x => $"{x.Wbs} {x.Name}").ToList()
            }
            : null;
    }

    public async Task<object> WorkspaceAsync(int projectId, int actor, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().SingleAsync(x => x.Id == projectId, ct);
        var crm = await db.ProjectScheduleRevisions.AsNoTracking().Include(x => x.Items)
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        var tasks = await Tasks(projectId).AsNoTracking().Include(x => x.Predecessors).ToListAsync(ct);
        var canSeeDrafts = project.ProjectManagerUserId == actor || await permissions.HasAsync(actor, "construction.cm-preparation.manage", ct);
        var baselines = await db.CmScheduleBaselines.AsNoTracking().Where(x => x.OperationalProjectId == projectId && (canSeeDrafts || x.Status == "Published"))
            .OrderByDescending(x => x.Version).ToListAsync(ct);
        var snapshots = await db.CmProgressSnapshots.AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            .OrderByDescending(x => x.CapturedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        var baselineIds = baselines.Select(x => x.Id).ToList();
        var emailDeliveries = await db.ApprovalEmails.AsNoTracking()
            .Where(x => x.RefEntityType == CmScheduleNotifier.RefType && baselineIds.Contains(x.RefEntityId))
            .Select(x => new { x.Id, baselineId = x.RefEntityId, x.Status, x.AttemptCount }).ToListAsync(ct);
        var crmNodes = crm?.Items.ToDictionary(x => x.NodeId) ?? [];
        var eligible = tasks.Where(x => x.ProjectScheduleNodeId.HasValue && crmNodes.ContainsKey(x.ProjectScheduleNodeId.Value)).ToList();
        var proposed = eligible.Select(x =>
        {
            var node = crmNodes[x.ProjectScheduleNodeId!.Value];
            var leaf = !tasks.Any(child => !string.IsNullOrWhiteSpace(x.Wbs) &&
                child.Id != x.Id && child.Wbs != null && child.Wbs.StartsWith(x.Wbs + ".", StringComparison.Ordinal));
            return new CmScheduleLine(x.Id, x.DesignProjectId, node.NodeId, x.Wbs ?? x.TaskCode, x.Name,
                node.PlannedStart, node.PlannedEnd, x.PlannedStart, x.PlannedEnd,
                0, leaf,
                x.Predecessors.Select(p => p.PredecessorTaskId).ToList());
        }).ToList();
        var candidates = await Members(projectId).Select(x => x.UserId).Distinct().ToListAsync(ct);
        var eligibleMembers = await permissions.FilterByRolePermissionAsync(candidates, "construction.tasks.view", ct);
        var members = await Members(projectId).Where(x => eligibleMembers.Contains(x.UserId)).Select(x => new { x.UserId, Name = x.User.FullName ?? x.User.PhoneNumber }).Distinct().OrderBy(x => x.Name).ToListAsync(ct);
        var extensionRequests = await db.ScheduleExtensionRequests.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ScheduleExtensionStatus.Approved)
            .OrderByDescending(x => x.Number)
            .Select(x => new { x.Id, x.Number, taskName = x.ConstructionTask.Name, x.ExtraDays }).ToListAsync(ct);
        return new
        {
            asOfDate = await DisplaySettings.TodayAsync(db, ct),
            projectManagerUserId = project.ProjectManagerUserId,
            crmRevisionId = crm?.Id,
            crmVersion = crm?.Version,
            hasSignedContract = await HasSignedContractAsync(projectId, ct),
            thresholdPercent = await ThresholdAsync(ct),
            proposed,
            members,
            extensionRequests = extensionRequests.Select(x => new { x.Id, code = ScheduleExtensionService.Code(x.Number), x.taskName, x.ExtraDays }),
            emailDeliveries,
            unlinked = tasks.Where(x => !eligible.Any(e => e.Id == x.Id)).Select(x => new { x.Id, x.TaskCode, x.Name, x.DesignProjectId }),
            actualInputs = tasks.Select(x => new { taskId = x.Id, x.ProgressPercent, x.ActualStart, x.ActualEnd, updatedAt = Utc(x.UpdatedAt), progressReportedAt = Utc(x.ProgressReportedAt), x.ProgressReportedByUserId }),
            inConstruction = await BaselineVariationOrder.InConstructionAsync(db, projectId, ct),
            variationOrders = canSeeDrafts ? await BaselineVariationOrder.OptionsAsync(db, projectId, ct) : [],
            baselines = baselines.Select(x => MapBaseline(x, PreviousPublished(baselines, x.Version))),
            snapshots = snapshots.Select(MapSnapshot)
        };
    }

    public async Task<object> CreateAsync(int projectId, CmScheduleDraftRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var project = await db.OperationalProjects.SingleAsync(x => x.Id == projectId, ct);
        Require(project.ProjectManagerUserId.HasValue && await permissions.HasAsync(project.ProjectManagerUserId.Value, "construction.cm-preparation.view", ct) && await permissions.HasAsync(project.ProjectManagerUserId.Value, "construction.tasks.view", ct), "pmRequired");
        Require(await Members(projectId).AnyAsync(x => x.UserId == request.SiteManagerUserId, ct) && await permissions.HasAsync(request.SiteManagerUserId, "construction.tasks.view", ct), "siteManagerRequired");
        Require(request.ChangeReason.Trim().Length >= 3, "reasonRequired");
        Require(request.WeightBasisNote.Trim().Length >= 3, "weightBasisInvalid");
        Require(await HasSignedContractAsync(projectId, ct), "signedContractRequired");
        Require(!await db.CmScheduleBaselines.AnyAsync(x => x.OperationalProjectId == projectId && (x.Status == "Draft" || x.Status == "PendingApproval"), ct), "draftExists");
        var crm = await db.ProjectScheduleRevisions.AsNoTracking().Include(x => x.Items)
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        Require(crm is not null, "crmRequired");
        var tasks = await Tasks(projectId).Include(x => x.Predecessors).ToListAsync(ct);
        Require(tasks.Count != 0 && tasks.Count <= 2000 && request.Items.Count == tasks.Count && request.Items.Select(x => x.TaskId).Distinct().Count() == tasks.Count, "taskSetInvalid");
        // Parents are found by WBS across the whole Project (owner decision 07/12/2026), so each WBS is used once.
        Require(tasks.GroupBy(x => x.Wbs ?? x.TaskCode).All(x => x.Count() == 1), "wbsDuplicate");
        var workingDays = request.WorkingDaysOfWeek.Distinct().ToArray();
        var nonWorkingDates = request.NonWorkingDates.Distinct().Order().ToArray();
        Require(workingDays.Length == request.WorkingDaysOfWeek.Count && workingDays.All(x => x is >= 0 and <= 6) && workingDays.Length > 0 &&
            nonWorkingDates.Length == request.NonWorkingDates.Count, "calendarInvalid");
        var calendar = new CmScheduleCalendar(workingDays, nonWorkingDates);
        var nodes = crm!.Items.ToDictionary(x => x.NodeId);
        var lines = new List<CmScheduleLine>();
        foreach (var task in tasks)
        {
            Require(task.ProjectScheduleNodeId.HasValue && nodes.ContainsKey(task.ProjectScheduleNodeId.Value), "unlinkedTasks");
            var node = nodes[task.ProjectScheduleNodeId!.Value];
            var input = request.Items.SingleOrDefault(x => x.TaskId == task.Id);
            Require(input is not null, "taskSetInvalid");
            Require(input!.PlannedStart != default && input.PlannedEnd >= input.PlannedStart && input.PlannedStart >= node.PlannedStart && input.PlannedEnd <= node.PlannedEnd, "outsideCrm");
            Require(input.Weight is >= 0 and <= 100, "weightInvalid");
            var leaf = !tasks.Any(x => !string.IsNullOrWhiteSpace(task.Wbs) &&
                x.Id != task.Id && x.Wbs != null && x.Wbs.StartsWith(task.Wbs + ".", StringComparison.Ordinal));
            Require(!input.IsMilestone || leaf, "milestoneInvalid");
            Require(leaf && !input.IsMilestone ? input.Weight > 0 : input.Weight == 0, "weightInvalid");
            if (leaf && !input.IsMilestone)
                Require(calendar.WorkingDaysBetween(node.PlannedStart, node.PlannedEnd) > 0 && calendar.WorkingDaysBetween(input.PlannedStart, input.PlannedEnd) > 0, "calendarRangeInvalid");
            lines.Add(new(task.Id, task.DesignProjectId, node.NodeId, task.Wbs ?? task.TaskCode, task.Name,
                node.PlannedStart, node.PlannedEnd, input.PlannedStart, input.PlannedEnd, input.Weight, leaf,
                task.Predecessors.Select(x => x.PredecessorTaskId).ToList(), input.IsMilestone));
        }
        var totalWeight = lines.Where(x => x.IsLeaf && !x.IsMilestone).Sum(x => x.Weight);
        Require(totalWeight >= 99.9999m && totalWeight <= 100.0001m, "weightTotalInvalid");
        foreach (var line in lines)
        {
            var parents = lines.Where(x => line.Wbs.StartsWith(x.Wbs + ".", StringComparison.Ordinal));
            Require(parents.All(x => x.PlannedStart <= line.PlannedStart && x.PlannedEnd >= line.PlannedEnd), "outsideCrm");
        }
        var resolved = new HashSet<int>();
        while (resolved.Count < lines.Count)
        {
            var next = lines.Where(x => !resolved.Contains(x.TaskId) && x.PredecessorIds.All(resolved.Contains)).ToList();
            Require(next.Count > 0, "predecessorInvalid");
            foreach (var line in next) resolved.Add(line.TaskId);
        }
        foreach (var line in lines)
            foreach (var predecessor in line.PredecessorIds)
            {
                var before = lines.SingleOrDefault(x => x.TaskId == predecessor);
                Require(before is not null && line.PlannedStart >= before.PlannedEnd, "predecessorInvalid");
            }
        if (request.ScheduleExtensionRequestId is { } extensionId)
            Require(await db.ScheduleExtensionRequests.AnyAsync(x => x.Id == extensionId && x.OperationalProjectId == projectId
                && x.Status == ScheduleExtensionStatus.Approved, ct), "extensionRequestInvalid");
        await RequireVariationOrderAsync(projectId, request.VariationOrderId, lines, ct);
        var baseline = new CmScheduleBaseline
        {
            VariationOrderId = request.VariationOrderId,
            OperationalProjectId = projectId,
            Version = (await db.CmScheduleBaselines.Where(x => x.OperationalProjectId == projectId).Select(x => (int?)x.Version).MaxAsync(ct) ?? 0) + 1,
            CrmRevisionId = crm.Id,
            SiteManagerUserId = request.SiteManagerUserId,
            ApproverUserId = project.ProjectManagerUserId!.Value,
            ScheduleExtensionRequestId = request.ScheduleExtensionRequestId,
            ChangeReason = request.ChangeReason.Trim(),
            WeightBasisNote = request.WeightBasisNote.Trim(),
            WorkingDaysOfWeekJson = JsonSerializer.Serialize(workingDays.Order().ToArray()),
            NonWorkingDatesJson = JsonSerializer.Serialize(nonWorkingDates),
            CreatedByUserId = userId,
            ItemsJson = JsonSerializer.Serialize(lines)
        };
        db.CmScheduleBaselines.Add(baseline);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return MapBaseline(baseline);
    }

    public async Task<object> CancelDraftAsync(int projectId, int id, string token, int actor, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var row = await BaselineAsync(projectId, id, ct);
        Require(row.Status == "Draft" || row.Status == "PendingApproval", "stateInvalid");
        CrmConcurrency.Apply(db, row, token);
        if (row.Status == "PendingApproval") await mail.QueueWithdrawnAsync(row, ct);
        row.Status = "Cancelled";
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return MapBaseline(row);
    }

    public async Task<object> PreviewEmailAsync(int projectId, int id, int actor, CancellationToken ct)
    {
        var row = await BaselineAsync(projectId, id, ct);
        Require(row.Status == "Draft", "stateInvalid");
        return await mail.PreviewAsync(row, actor, ct);
    }
    public async Task<object> SubmitAsync(int projectId, int id, string token, string previewToken, int actor, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var row = await BaselineAsync(projectId, id, ct);
        Require(row.Status == "Draft", "stateInvalid");
        // The endpoint permission decides who may send; the sender, like the author, never reviews.
        Require(row.CreatedByUserId != row.ApproverUserId && actor != row.ApproverUserId, "independentReview");
        Require(await Members(projectId).AnyAsync(x => x.UserId == row.SiteManagerUserId, ct) && await permissions.HasAsync(row.SiteManagerUserId, "construction.tasks.view", ct), "siteManagerRequired");
        var currentPm = await db.OperationalProjects.Where(x => x.Id == projectId).Select(x => x.ProjectManagerUserId).SingleAsync(ct);
        await mail.EnsurePmAsync(currentPm, ct);
        Require(currentPm == row.ApproverUserId && await db.Users.AnyAsync(x => x.Id == currentPm && x.IsActive, ct), "pmRequired");
        await RequireVariationOrderAsync(projectId, row.VariationOrderId, Lines(row), ct);
        CrmConcurrency.Apply(db, row, token);
        await mail.QueueAsync(row, actor, previewToken, ct);
        row.Status = "PendingApproval";
        row.SubmittedByUserId = actor;
        await QueueNotificationAsync(row.ApproverUserId, projectId, "cmSchedule.notice.approval", row.Version.ToString(CultureInfo.InvariantCulture), ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return MapBaseline(row);
    }

    public async Task<object> DecideAsync(int projectId, int id, CmScheduleDecisionRequest request, int actor, CancellationToken ct,
        int? actedByUserId = null)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var row = await BaselineAsync(projectId, id, ct);
        var pm = await db.OperationalProjects.Where(x => x.Id == projectId).Select(x => x.ProjectManagerUserId).SingleAsync(ct);
        Require(ApprovalDecisionRules.CmBaselineApproverMayDecide(row.ApproverUserId, pm, row.CreatedByUserId, actor, row.SubmittedByUserId), "independentReview");
        Require(row.Status == "PendingApproval", "stateInvalid");
        Require(request.Approve || request.Note?.Trim().Length >= 3, "reasonRequired");
        if (request.Approve)
        {
            Require(await Members(projectId).AnyAsync(x => x.UserId == row.SiteManagerUserId, ct) && await permissions.HasAsync(row.SiteManagerUserId, "construction.tasks.view", ct), "siteManagerRequired");
            var latestCrm = await db.ProjectScheduleRevisions.Where(x => x.OperationalProjectId == projectId && x.Status == ProjectScheduleRevisionStatus.Published)
                .OrderByDescending(x => x.Version).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
            Require(latestCrm == row.CrmRevisionId, "crmChanged");
            var tasks = await Tasks(projectId).AsNoTracking().Include(x => x.Predecessors).ToListAsync(ct);
            var frozen = Lines(row);
            Require(CmScheduleScope.Matches(frozen, tasks), "taskSetInvalid");
            await RequireVariationOrderAsync(projectId, row.VariationOrderId, frozen, ct);
        }
        CrmConcurrency.Apply(db, row, request.RowVersion);
        row.Status = request.Approve ? "Published" : "Rejected";
        row.ReviewedByUserId = actor; row.ReviewNote = request.Note?.Trim();
        if (request.Approve) row.PublishedAt = DateTime.UtcNow;
        await mail.QueueResultAsync(row, request.Approve, row.ReviewNote, actor, actedByUserId, ct);
        foreach (var recipient in (request.Approve ? new[] { row.CreatedByUserId, row.SubmittedByUserId ?? row.CreatedByUserId, row.SiteManagerUserId }
                     : new[] { row.CreatedByUserId, row.SubmittedByUserId ?? row.CreatedByUserId }).Distinct())
            await QueueNotificationAsync(recipient, projectId, request.Approve ? "cmSchedule.notice.published" : "cmSchedule.notice.rejected", row.Version.ToString(CultureInfo.InvariantCulture), ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return MapBaseline(row);
    }

    public async Task<object> CaptureAsync(int projectId, int? actor, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var baseline = await db.CmScheduleBaselines.AsNoTracking().Where(x => x.OperationalProjectId == projectId && x.Status == "Published")
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        Require(baseline is not null, "baselineRequired");
        var lines = Lines(baseline!);
        var currentTasks = await Tasks(projectId).AsNoTracking().Include(x => x.Predecessors).ToListAsync(ct);
        Require(CmScheduleScope.Matches(lines, currentTasks), "actualIncomplete");
        Require(currentTasks.All(x => x.ProgressPercent >= 0 && x.ProgressPercent <= 100), "actualIncomplete");
        var weightedTaskIds = lines.Where(x => x.IsLeaf && !x.IsMilestone).Select(x => x.TaskId).ToHashSet();
        if (currentTasks.Where(x => weightedTaskIds.Contains(x.Id)).Any(x => !x.ProgressReportedAt.HasValue || x.ProgressReportedByUserId != baseline!.SiteManagerUserId))
            return new { baselineId = baseline!.Id, asOfDate = today, isDataComplete = false };
        var tasks = currentTasks.Select(x => new CmActualInput(x.Id, x.ProgressPercent, x.UpdatedAt, x.Status.ToString(), x.ProgressReportedAt, x.ProgressReportedByUserId)).ToList();
        var totals = CmScheduleMath.Calculate(lines, tasks, today, Calendar(baseline!));
        var threshold = await ThresholdAsync(ct);
        var inputsJson = JsonSerializer.Serialize(tasks.OrderBy(x => x.TaskId));
        var existing = await db.CmProgressSnapshots.AsNoTracking().Where(x => x.BaselineId == baseline!.Id && x.AsOfDate == today && x.InputsJson == inputsJson && x.ThresholdPercent == threshold)
            .OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        if (existing is not null) return MapSnapshot(existing);
        var snapshot = new CmProgressSnapshot
        {
            OperationalProjectId = projectId,
            BaselineId = baseline!.Id,
            AsOfDate = today,
            CapturedByUserId = actor,
            InputsJson = inputsJson,
            CrmPercent = totals.Crm,
            PlanPercent = totals.Plan,
            ActualPercent = totals.Actual,
            DelayPercent = totals.Delay,
            ThresholdPercent = threshold,
            IsDelayed = totals.Delay > threshold
        };
        db.CmProgressSnapshots.Add(snapshot);
        if (snapshot.IsDelayed && !await db.CmProgressSnapshots.AnyAsync(x => x.BaselineId == baseline.Id && x.AsOfDate == today && x.IsDelayed, ct))
        {
            Require(await Members(projectId).AnyAsync(x => x.UserId == baseline.SiteManagerUserId, ct), "siteManagerRequired");
            await QueueNotificationAsync(baseline.SiteManagerUserId, projectId, "cmSchedule.notice.delay", baseline.Version.ToString(CultureInfo.InvariantCulture), ct);
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return MapSnapshot(snapshot);
    }

    internal static async Task<NihomeBackend.Models.DTOs.Responses.SiteDiaryReportProgress> DiaryPeriodProgressAsync(
        AppDbContext db, int projectId, DateOnly end, CancellationToken ct)
    {
        var endUtc = DisplaySettings.UtcEndOf(end, await DisplaySettings.ZoneAsync(db, ct));
        var baseline = await db.CmScheduleBaselines.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == "Published" && x.PublishedAt < endUtc)
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        if (baseline is null) return new(null, null);
        var lines = Lines(baseline);
        if (!lines.Any(x => x.IsLeaf && !x.IsMilestone)) return new(null, null);
        var inputs = lines.Where(x => x.IsLeaf && !x.IsMilestone)
            .Select(x => new CmActualInput(x.TaskId, 0, default, "")).ToList();
        var plan = CmScheduleMath.Calculate(lines, inputs, end, Calendar(baseline)).Plan;
        var actual = await db.CmProgressSnapshots.AsNoTracking()
            .Where(x => x.BaselineId == baseline.Id && x.AsOfDate == end)
            .OrderByDescending(x => x.CapturedAt).ThenByDescending(x => x.Id)
            .Select(x => (decimal?)x.ActualPercent).FirstOrDefaultAsync(ct);
        return new(plan, actual);
    }

    public async Task<object> ReportAsync(int projectId, int baselineId, string period, DateOnly? throughDate, int actor, CancellationToken ct)
    {
        Require(period is "day" or "month" or "year", "periodInvalid");
        var baseline = await BaselineAsync(projectId, baselineId, ct);
        var canManage = await permissions.HasAsync(actor, "construction.cm-preparation.manage", ct);
        var projectManager = await db.OperationalProjects.Where(x => x.Id == projectId).Select(x => x.ProjectManagerUserId).SingleAsync(ct);
        Require(baseline.Status == "Published" || canManage || projectManager == actor, "baselineRequired");
        var lines = Lines(baseline);
        var calendar = Calendar(baseline);
        var weightedLines = lines.Where(x => x.IsLeaf && !x.IsMilestone).ToList();
        Require(weightedLines.Count > 0, "weightTotalInvalid");
        var earliest = weightedLines.Min(x => x.CrmStart < x.PlannedStart ? x.CrmStart : x.PlannedStart).AddDays(-1);
        var through = throughDate ?? await DisplaySettings.TodayAsync(db, ct);
        var from = through < earliest ? through : earliest;
        var span = period switch
        {
            "day" => through.DayNumber - from.DayNumber + 1,
            "month" => (through.Year - from.Year) * 12 + through.Month - from.Month + 1,
            _ => through.Year - from.Year + 1
        };
        Require(span is > 0 and <= 3660, "periodTooWide");
        var dates = ReportDates(from, through, period);
        var firstDate = dates[0];
        var lastDate = dates[dates.Count - 1];
        var snapshots = await db.CmProgressSnapshots.AsNoTracking()
            .Where(x => x.BaselineId == baselineId && x.AsOfDate >= firstDate && x.AsOfDate <= lastDate)
            .OrderBy(x => x.AsOfDate).ThenBy(x => x.CapturedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var actualByDate = snapshots.GroupBy(x => x.AsOfDate).ToDictionary(x => x.Key, x => x.Last());
        var emptyActual = weightedLines.Select(x => new CmActualInput(x.TaskId, 0, default, "")).ToList();
        var points = dates.Select(day =>
        {
            var totals = CmScheduleMath.Calculate(lines, emptyActual, day, calendar);
            var snapshot = actualByDate.GetValueOrDefault(day);
            return new
            {
                date = day,
                crmPercent = totals.Crm,
                planPercent = totals.Plan,
                actualPercent = snapshot?.ActualPercent,
                delayPercent = snapshot?.DelayPercent,
                isDataComplete = snapshot is not null,
                snapshotId = snapshot?.Id
            };
        }).ToList();
        return new { baselineId, period, throughDate = through, points };
    }

    private static List<DateOnly> ReportDates(DateOnly from, DateOnly through, string period)
    {
        var dates = new List<DateOnly>();
        if (period == "day")
        {
            for (var day = from; ; day = day.AddDays(1))
            {
                dates.Add(day);
                if (day == through) break;
            }
            return dates;
        }
        if (period == "month")
        {
            var month = new DateOnly(from.Year, from.Month, 1);
            while (true)
            {
                var end = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
                dates.Add(end < through ? end : through);
                if (month.Year == through.Year && month.Month == through.Month) break;
                month = month.AddMonths(1);
            }
            return dates;
        }
        var year = new DateOnly(from.Year, 1, 1);
        while (true)
        {
            var end = new DateOnly(year.Year, 12, 31);
            dates.Add(end < through ? end : through);
            if (year.Year == through.Year) break;
            year = year.AddYears(1);
        }
        return dates;
    }

    public async Task<object> UpdateActualAsync(int projectId, int taskId, CmActualUpdateRequest request, int actor, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var baseline = await db.CmScheduleBaselines.AsNoTracking().Where(x => x.OperationalProjectId == projectId && x.Status == "Published")
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        Require(baseline is not null, "baselineRequired");
        Require(baseline!.SiteManagerUserId == actor && await Members(projectId).AnyAsync(x => x.UserId == actor, ct), "siteManagerRequired");
        Require(Lines(baseline).Any(x => x.TaskId == taskId && x.IsLeaf), "taskSetInvalid");
        var task = await Tasks(projectId).SingleOrDefaultAsync(x => x.Id == taskId, ct);
        Require(task is not null, "actualIncomplete");
        Require(request.ProgressPercent.HasValue && request.ProgressPercent >= 0 && request.ProgressPercent <= 100, "actualIncomplete");
        Require(request.ExpectedUpdatedAt.HasValue, "actualIncomplete");
        if (request.ExpectedUpdatedAt != task!.UpdatedAt) throw new CrmConcurrencyException("Dữ liệu đã đổi. Tải lại tiến độ BCH trước khi gửi lại.");
        var actualStart = request.ActualStart ?? task.ActualStart ?? today;
        var actualEnd = request.ProgressPercent == 100 ? request.ActualEnd : null;
        Require((request.ActualStart ?? today) <= today && (actualEnd ?? today) <= today &&
            !(request.ProgressPercent == 100 && (actualEnd ?? task.ActualEnd) < actualStart), "actualDateInvalid");
        if (request.ProgressPercent < 100 && task.Status == ConstructionTaskStatus.Completed) task.ActualEnd = null;
        await constructionTasks.UpdateProgressAsync(taskId, new UpdateConstructionTaskProgressRequest
        {
            ProgressPercent = request.ProgressPercent!.Value,
            ActualStart = request.ProgressPercent > 0 ? actualStart : null,
            ActualEnd = actualEnd,
            Status = request.ProgressPercent < 100 && task.Status == ConstructionTaskStatus.Completed ? nameof(ConstructionTaskStatus.InProgress) : null
        }, actor, ct);
        await CaptureAsync(projectId, actor, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await WorkspaceAsync(projectId, actor, ct);
    }

    public async Task<object> RecoverAsync(int projectId, int id, CmRecoveryRequest request, int actor, CancellationToken ct)
    {
        var row = await db.CmProgressSnapshots.Include(x => x.Baseline).SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        Require(row is not null, "snapshotRequired");
        Require(row!.IsDelayed && row.RecoveryAt is null, "stateInvalid");
        Require(row.Baseline.SiteManagerUserId == actor && await Members(projectId).AnyAsync(x => x.UserId == actor, ct), "siteManagerRequired");
        Require(request.Explanation.Trim().Length >= 3 && request.RecoveryPlan.Trim().Length >= 3 && request.DueDate >= await DisplaySettings.TodayAsync(db, ct), "recoveryRequired");
        CrmConcurrency.Apply(db, row, request.RowVersion);
        row.Explanation = request.Explanation.Trim(); row.RecoveryPlan = request.RecoveryPlan.Trim(); row.RecoveryDueDate = request.DueDate;
        row.RecoveryByUserId = actor; row.RecoveryAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return MapSnapshot(row);
    }

    public async Task<object> ReviewRecoveryAsync(int projectId, int id, string token, int actor, CancellationToken ct)
    {
        var row = await db.CmProgressSnapshots.SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        Require(row is not null, "snapshotRequired");
        Require(row!.RecoveryAt.HasValue && !row.ReviewedAt.HasValue, "stateInvalid");
        Require(row.RecoveryByUserId != actor, "independentReview");
        CrmConcurrency.Apply(db, row, token);
        row.ReviewedAt = DateTime.UtcNow; row.ReviewedByUserId = actor;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return MapSnapshot(row);
    }

    private Task<decimal> ThresholdAsync(CancellationToken ct) => ReadDelayThresholdAsync(db, ct);
    /// <summary>The delay threshold ADMIN configured; also used by the look-ahead plan so both read one value.</summary>
    public static async Task<decimal> ReadDelayThresholdAsync(AppDbContext db, CancellationToken ct)
    {
        var value = await db.SiteSettings.Select(x => (decimal?)x.CmScheduleDelayThresholdPercent).FirstOrDefaultAsync(ct);
        Require(value.HasValue && value >= 0 && value <= 100, "policyRequired");
        return value!.Value;
    }
    private async Task<CmScheduleBaseline> BaselineAsync(int projectId, int id, CancellationToken ct) =>
        await db.CmScheduleBaselines.SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct) ?? throw new CmScheduleException("baselineRequired");
    private async Task QueueNotificationAsync(int userId, int projectId, string key, string version, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var projectCode = await db.OperationalProjects.Where(x => x.Id == projectId).Select(x => x.Code).SingleAsync(ct);
        db.Notifications.Add(new Notification
        {
            UserId = userId,
            Module = "construction.cm-preparation",
            Title = key,
            Body = projectCode + " · v" + version,
            // The recovery plan for a delay is entered on the control tab.
            LinkUrl = $"/admin/construction/progress?projectId={projectId}" + (key == "cmSchedule.notice.delay" ? "&tab=tasks" : ""),
            RefEntityType = nameof(OperationalProject),
            RefEntityId = projectId
        });
    }
    private static object Curve(CmScheduleBaseline baseline)
    {
        var lines = Lines(baseline);
        var actual = lines.Where(x => x.IsLeaf && !x.IsMilestone).Select(x => new CmActualInput(x.TaskId, 0, default, "")).ToList();
        var days = lines.Where(x => x.IsLeaf).SelectMany(x => new[] { x.CrmStart == DateOnly.MinValue ? x.CrmStart : x.CrmStart.AddDays(-1), x.CrmEnd,
            x.PlannedStart == DateOnly.MinValue ? x.PlannedStart : x.PlannedStart.AddDays(-1), x.PlannedEnd }).Distinct().Order();
        return days.Select(day => { var totals = CmScheduleMath.Calculate(lines, actual, day, Calendar(baseline)); return new { day, crmPercent = totals.Crm, planPercent = totals.Plan }; }).ToList();
    }
    private static DateTime? Utc(DateTime? value) => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null;
    private static object MapBaseline(CmScheduleBaseline x) => MapBaseline(x, null);

    private static object MapBaseline(CmScheduleBaseline x, CmScheduleBaseline? previous) => new
    {
        scopeChange = previous is null ? null : CmScheduleScope.Diff(Lines(previous), Lines(x)),
        x.VariationOrderId,
        x.Id,
        x.Version,
        x.CrmRevisionId,
        x.Status,
        x.ChangeReason,
        x.WeightBasisNote,
        workingDaysOfWeek = JsonSerializer.Deserialize<int[]>(x.WorkingDaysOfWeekJson),
        nonWorkingDates = JsonSerializer.Deserialize<DateOnly[]>(x.NonWorkingDatesJson),
        items = Lines(x),
        curve = Curve(x),
        x.SiteManagerUserId,
        x.ApproverUserId,
        x.ScheduleExtensionRequestId,
        x.CreatedByUserId,
        x.ReviewedByUserId,
        x.ReviewNote,
        createdAt = Utc(x.CreatedAt),
        publishedAt = Utc(x.PublishedAt),
        rowVersion = CrmConcurrency.Encode(x.RowVersion)
    };
    private static object MapSnapshot(CmProgressSnapshot x) => new
    {
        x.Id,
        x.BaselineId,
        x.AsOfDate,
        capturedAt = Utc(x.CapturedAt),
        x.CapturedByUserId,
        x.CrmPercent,
        x.PlanPercent,
        x.ActualPercent,
        x.DelayPercent,
        x.ThresholdPercent,
        x.IsDelayed,
        x.Explanation,
        x.RecoveryPlan,
        x.RecoveryDueDate,
        x.RecoveryByUserId,
        recoveryAt = Utc(x.RecoveryAt),
        x.ReviewedByUserId,
        reviewedAt = Utc(x.ReviewedAt),
        rowVersion = CrmConcurrency.Encode(x.RowVersion)
    };
}
