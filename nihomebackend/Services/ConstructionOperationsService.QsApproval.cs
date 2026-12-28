using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed partial class ConstructionOperationsService
{
    internal const string QsModule = "construction.qs";
    private const string QsView = "construction.qs.view";
    private const string QsCheck = "construction.qs.cm-review";
    private const string QsApprove = "construction.qs.approve";
    private const string QsCreate = "construction.qs.create";
    private const string QsDispatch = "construction.qs.owner-dispatch";
    private const string QsManage = "construction.qs.manage";
    private const string QsTakenOver = "QsTakenOver";

    public async Task<IReadOnlyList<QuoteApprovalChainStepResponse>?> QsApprovalCandidatesAsync(
        int projectId, int id, int userId, CancellationToken ct)
    {
        var item = await db.ConstructionQsBatches.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        await EnsureQsCanSubmitAsync(item, userId, ct);
        return await QsCandidatesAsync(item, ct);
    }

    public async Task<ConstructionQsBatchResponse?> SubmitQsAsync(int projectId, int id,
        SubmitConstructionQsRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var item = await Qs().SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        await EnsureQsCanSubmitAsync(item, userId, ct);
        CrmConcurrency.Apply(db, item, request.RowVersion);

        if (item.Lines.All(x => x.Quantity == 0))
            throw new ConstructionOperationException(
                "Mọi khối lượng của đợt đang chờ VO nên chưa gửi được. Ghi xác nhận của chủ đầu tư trên VO rồi lưu lại đợt.",
                "QS_ALL_PENDING_VO");
        await EnsureQsFitsAsync(item, ct);

        var candidates = await QsCandidatesAsync(item, ct);
        var now = DateTime.UtcNow;
        item.ApprovalStepsJson = QuoteApprovalChain.Write(PickQsApprovers(candidates, request.ApproverUserIds, now));
        item.Status = ConstructionReviewStatus.PendingCmReview;
        item.SubmittedAt ??= now;
        item.UpdatedAt = now;
        RecordQsStep(item, userId, "QsSubmitted", item.Description, now);
        item.CmReviewedByUserId = null;
        item.CmReviewedAt = null;
        item.CmDecisionReason = null;

        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        await NotifyQsAsync(item, userId, request.ApproverUserIds[0]);
        return await MapQsAsync(item, ct, userId);
    }

    public async Task<ConstructionQsBatchResponse?> DecideQsAsync(int projectId, int id,
        CmDecisionRequest request, int userId, CancellationToken ct, bool pm = false, int? callerUserId = null)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var item = await Qs().SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        RecordArchiving.EnsureActive(item.ArchivedAt);
        CrmConcurrency.Apply(db, item, request.RowVersion);

        if (NeedsQsResubmission(item))
            throw QsError("QS_RESUBMIT_REQUIRED");
        var expected = pm ? ConstructionReviewStatus.PendingQsPmApproval : ConstructionReviewStatus.PendingCmReview;
        if (item.Status != expected || CurrentQsStep(item) is not { } current)
            throw QsError("QS_STEP_NOT_PENDING");
        if (await QsDecisionBlockAsync(item, current, userId, ct, callerUserId) is { } block)
            throw QsError(block);
        var caller = callerUserId ?? userId;
        var note = QsNote(request.Reason);
        var now = DateTime.UtcNow;
        if (request.Approved) await EnsureQsFitsAsync(item, ct);

        if (!pm)
        {
            item.CmReviewedAt = now;
            item.CmReviewedByUserId = caller;
            item.CmDecisionReason = note;
        }

        if (pm && request.Approved)
            await FinalizeQsLineageAsync(item, now, ct);

        var steps = QuoteApprovalChain.Read(item.ApprovalStepsJson);
        if (request.Approved)
        {
            var index = pm ? 1 : 0;
            steps[index] = current with { DecidedAt = now };
            if (!pm) steps[1] = steps[1] with { StartedAt = now };
            item.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
        }

        item.Status = !request.Approved ? ConstructionReviewStatus.CmRejected
            : pm ? ConstructionReviewStatus.CmApproved : ConstructionReviewStatus.PendingQsPmApproval;
        item.UpdatedAt = now;
        var action = pm
            ? (request.Approved ? "QsPmApproved" : "QsPmReturned")
            : (request.Approved ? "QsCmChecked" : "QsCmReturned");
        RecordQsStep(item, caller, action, note, now);

        using var pdf = lockedPdfs is not null && pm && request.Approved
            ? await lockedPdfs.StageAsync(item, caller, ct)
            : null;
        var saveToken = pdf is null ? ct : CancellationToken.None;
        await CrmConcurrency.SaveChangesAsync(db, saveToken);
        if (tx is not null) await tx.CommitAsync(saveToken);
        pdf?.Keep();
        // The next approver after the check; the creator once the batch is approved or returned.
        await NotifyQsAsync(item, caller,
            item.Status == ConstructionReviewStatus.PendingQsPmApproval ? steps[1].ApproverUserId : item.CreatedByUserId);
        return await MapQsAsync(item, ct, caller);
    }

    public async Task<ConstructionQsBatchResponse?> RecordQsOwnerDispatchAsync(int projectId, int id,
        QsOwnerDispatchRequest request, int userId, CancellationToken ct)
    {
        var item = await Qs().SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        if (!await permissions.HasAsync(userId, QsDispatch, ct))
            throw QsError("QS_NOT_ASSIGNED");
        RecordArchiving.EnsureActive(item.ArchivedAt);
        if (item.Direction != ConstructionQsDirection.Upstream)
            throw QsError("QS_OWNER_DISPATCH_UPSTREAM_ONLY");
        if (QsUseBlock(item) is { } block) throw QsError(block);
        if (QsDispatched(item))
            throw QsError("QS_OWNER_DISPATCH_ALREADY_RECORDED");
        CrmConcurrency.Apply(db, item, request.RowVersion);
        item.UpdatedAt = DateTime.UtcNow;
        RecordQsStep(item, userId, "QsOwnerDispatchRecorded", QsNote(request.Note), item.UpdatedAt);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await MapQsAsync(item, ct, userId);
    }

    /// <summary>Returns a waiting batch to draft, so people can be picked again.</summary>
    public async Task<ConstructionQsBatchResponse?> WithdrawQsAsync(int projectId, int id,
        QsReasonRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var item = await Qs().SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        // A stale screen gets a conflict, not a misleading "not allowed".
        if (!string.IsNullOrWhiteSpace(request.RowVersion))
            CrmConcurrency.EnsureMatches(item.RowVersion, request.RowVersion);
        RecordArchiving.EnsureActive(item.ArchivedAt);
        if (!await CanWithdrawQsAsync(item, userId, ct)) throw QsError("QS_WITHDRAW_NOT_ALLOWED");
        CrmConcurrency.Apply(db, item, request.RowVersion);
        var reason = QsNote(request.Reason);
        var now = DateTime.UtcNow;
        var steps = QuoteApprovalChain.Read(item.ApprovalStepsJson);
        var waiting = item.Status == ConstructionReviewStatus.PendingQsPmApproval ? 1 : 0;
        int?[] recipients = [steps[waiting].ApproverUserId, item.CmReviewedByUserId, item.CreatedByUserId];

        RecordQsStep(item, userId, "QsWithdrawn", reason, now);
        item.Status = ConstructionReviewStatus.Draft;
        item.ApprovalStepsJson = null;
        item.CmReviewedByUserId = null;
        item.CmReviewedAt = null;
        item.CmDecisionReason = null;
        item.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        await NotifyQsChangeAsync(item, userId, "construction.qs-batch.withdrawn", reason, recipients, ct);
        return await MapQsAsync(item, ct, userId);
    }

    /// <summary>Gives a batch whose creator can no longer act to another QS.</summary>
    public async Task<ConstructionQsBatchResponse?> TakeOverQsAsync(int projectId, int id,
        QsReasonRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var item = await Qs().SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        // A stale screen gets a conflict, not a misleading "not allowed".
        if (!string.IsNullOrWhiteSpace(request.RowVersion))
            CrmConcurrency.EnsureMatches(item.RowVersion, request.RowVersion);
        RecordArchiving.EnsureActive(item.ArchivedAt);
        if (!await CanTakeOverQsAsync(item, userId, ct)) throw QsError("QS_TAKEOVER_NOT_ALLOWED");
        CrmConcurrency.Apply(db, item, request.RowVersion);
        var reason = QsNote(request.Reason);
        var now = DateTime.UtcNow;
        var previous = item.CreatedByUserId;

        // History first: it keeps the original creator, who must stay barred from approving.
        RecordQsStep(item, userId, QsTakenOver, reason, now);
        item.CreatedByUserId = userId;
        item.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        await NotifyQsChangeAsync(item, userId, "construction.qs-batch.taken-over", reason, [previous], ct);
        return await MapQsAsync(item, ct, userId);
    }

    private async Task<bool> CanWithdrawQsAsync(ConstructionQsBatch item, int userId, CancellationToken ct,
        Dictionary<(int, string, int), bool>? picks = null)
    {
        if (item.ArchivedAt is not null || CurrentQsStep(item) is null) return false;
        var mine = item.CreatedByUserId == userId;
        if (!mine && !(await permissions.HasAsync(userId, QsManage, ct) && await permissions.HasAsync(userId, QsView, ct)))
            return false;
        if (!await new ProjectAccessService(db, permissions)
            .CanViewOperationalProjectAsync(userId, item.OperationalProjectId, ct)) return false;
        if (mine) return true;

        var steps = QuoteApprovalChain.Read(item.ApprovalStepsJson);
        for (var index = 0; index < steps.Count; index++)
        {
            if (steps[index].DecidedAt is not null) continue;
            var key = (steps[index].ApproverUserId, steps[index].RuleKey, index);
            if (picks is null || !picks.TryGetValue(key, out var canAct))
            {
                canAct = await QsPickCanActAsync(item, steps[index], index, ct);
                picks?.Add(key, canAct);
            }
            if (!canAct) return true;
        }
        return false;
    }

    private async Task<bool> CanTakeOverQsAsync(ConstructionQsBatch item, int userId, CancellationToken ct)
    {
        if (item.ArchivedAt is not null || item.CreatedByUserId == userId ||
            (!IsEditableQs(item.Status) && !NeedsQsResubmission(item)))
            return false;
        var access = new ProjectAccessService(db, permissions);
        async Task<bool> CanAuthor(int person) =>
            await permissions.HasAsync(person, QsView, ct) && await permissions.HasAsync(person, QsCreate, ct) &&
            await access.CanViewOperationalProjectAsync(person, item.OperationalProjectId, ct);

        // The project manager decides the last step, so a batch of theirs could never be approved.
        return await CanAuthor(userId) && !await CanAuthor(item.CreatedByUserId) &&
            userId != await QsProjectManagerAsync(item.OperationalProjectId, ct);
    }

    /// <summary>Whether a picked person may still decide their step. Delegation does not count.</summary>
    private async Task<bool> QsPickCanActAsync(ConstructionQsBatch item, QuoteApprovalStep step, int index,
        CancellationToken ct)
    {
        var person = step.ApproverUserId;
        if (!await new ProjectAccessService(db, permissions)
            .CanViewOperationalProjectAsync(person, item.OperationalProjectId, ct)) return false;
        if (index == 1 && person != await QsProjectManagerAsync(item.OperationalProjectId, ct)) return false;
        var eligible = await QuoteApprovalChain.CanDecideAsync(db, permissions,
            [(person, step.RuleKey)], [QsView, index == 0 ? QsCheck : QsApprove], ct);
        return eligible.Count > 0;
    }

    /// <summary>Everyone who created or took over the batch. None of them may check or approve it.</summary>
    internal static IReadOnlyList<int> QsAuthors(ConstructionQsBatch item) =>
        QsAuthorsIn(QsHistory(item)).Append(item.CreatedByUserId).Distinct().ToList();

    internal static IEnumerable<int> QsAuthorsIn(IEnumerable<ResourceApprovalHistoryItem> history) =>
        history.Where(step => step.State is "QsCreated" or QsTakenOver).Select(step => step.UserId);

    internal static bool QsDispatched(ConstructionQsBatch item) =>
        QsHistory(item).Any(step => step.State == "QsOwnerDispatchRecorded");

    private async Task NotifyQsChangeAsync(ConstructionQsBatch item, int actor, string template, string reason,
        IReadOnlyList<int?> recipients, CancellationToken ct)
    {
        if (notifications is null) return;
        var variables = new Dictionary<string, string>
        {
            ["batchCode"] = item.Code,
            ["actorName"] = await db.Users.Where(x => x.Id == actor).Select(x => x.FullName ?? x.Email)
                .FirstOrDefaultAsync(ct) ?? string.Empty,
            ["reason"] = reason,
        };
        var access = new ProjectAccessService(db, permissions);
        // Inactive people hold no permission, so the permission check also drops them.
        foreach (var recipient in recipients.OfType<int>().Distinct())
            if (await permissions.HasAsync(recipient, QsView, ct) &&
                await access.CanViewOperationalProjectAsync(recipient, item.OperationalProjectId, ct))
                await NotifyQsAsync(item, actor, recipient, template, variables);
    }

    private async Task NotifyQsAsync(ConstructionQsBatch item, int actor, int recipient,
        string template = "construction.qs-batch.changed", Dictionary<string, string>? variables = null)
    {
        if (notifications is null || actor == recipient) return;
        try
        {
            await notifications.NotifyFromTemplateAsync(recipient, template,
                variables ?? new Dictionary<string, string> { ["batchCode"] = item.Code },
                EntityTypes.ConstructionQsBatch, item.Id,
                $"/admin/construction/bch/qs?projectId={item.OperationalProjectId}&batchId={item.Id}");
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Could not notify user {UserId} for QS batch {BatchId}", recipient, item.Id);
        }
    }

    private async Task EnsureQsCanSubmitAsync(ConstructionQsBatch item, int userId, CancellationToken ct)
    {
        RecordArchiving.EnsureActive(item.ArchivedAt);
        if (item.CreatedByUserId != userId || !await permissions.HasAsync(userId, QsCreate, ct))
            throw QsError("QS_CREATOR_MUST_SUBMIT");
        if (!IsEditableQs(item.Status) && !NeedsQsResubmission(item))
            throw QsError("QS_STEP_NOT_PENDING");
    }

    private async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> QsCandidatesAsync(
        ConstructionQsBatch item, CancellationToken ct)
    {
        var steps = await QuoteApprovalChain.ConfiguredAsync(db, QsModule, "approve", ct);
        if (steps.Count != 2 || steps[0].Order == steps[1].Order)
            throw QsError("QS_APPROVAL_WORKFLOW_REQUIRED");

        int[] excluded = [.. QsAuthors(item), item.LastEditedByUserId];
        var cm = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, [steps[0]], excluded, [QsView, QsCheck], ct))[0];
        var pm = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, [steps[1]], excluded, [QsView, QsApprove], ct))[0];
        var projectManager = await QsProjectManagerAsync(item.OperationalProjectId, ct);
        var access = new ProjectAccessService(db, permissions);
        var checkers = new List<QuoteApprovalCandidateResponse>();
        foreach (var candidate in cm.Candidates.Where(x => x.Id != projectManager))
        {
            if (await access.CanViewOperationalProjectAsync(candidate.Id, item.OperationalProjectId, ct))
                checkers.Add(candidate);
        }
        return [
            cm with { Candidates = checkers },
            pm with { Candidates = pm.Candidates.Where(x => x.Id == projectManager).ToList() },
        ];
    }

    internal static IReadOnlyList<QuoteApprovalStep> PickQsApprovers(
        IReadOnlyList<QuoteApprovalChainStepResponse> candidates, IReadOnlyList<int> picks, DateTime now)
    {
        if (picks.Count != 2 || picks[0] == picks[1])
            throw QsError("QS_DISTINCT_APPROVERS_REQUIRED");

        return candidates.Select((step, index) =>
        {
            var person = step.Candidates.SingleOrDefault(x => x.Id == picks[index]);
            if (person is null)
                throw QsError(index == 0 ? "QS_CM_CANDIDATE_REQUIRED" : "QS_PM_CANDIDATE_REQUIRED");
            return new QuoteApprovalStep(step.Order, step.Name, step.RuleKey, step.SlaHours,
                person.Id, person.Name, index == 0 ? now : null, null);
        }).ToList();
    }

    private Task<int?> QsProjectManagerAsync(int projectId, CancellationToken ct) =>
        db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => x.ProjectManagerUserId).SingleAsync(ct);

    private async Task<string?> QsDecisionBlockAsync(ConstructionQsBatch item, QuoteApprovalStep step, int userId,
        CancellationToken ct, int? callerUserId = null)
    {
        var pm = item.Status == ConstructionReviewStatus.PendingQsPmApproval;
        if (!pm && (callerUserId ?? userId) == QuoteApprovalChain.Read(item.ApprovalStepsJson)[1].ApproverUserId)
            return "QS_PM_CANNOT_CHECK";
        var authors = QsAuthors(item);
        bool IsIndependent(int actor) => !authors.Contains(actor) && ApprovalDecisionRules.QsActorIsIndependent(
            item.CreatedByUserId, item.LastEditedByUserId, item.CmReviewedByUserId, actor);
        if (!IsIndependent(userId) || (callerUserId is int caller && !IsIndependent(caller)))
            return "QS_INDEPENDENT_DECISION_REQUIRED";

        return userId != step.ApproverUserId || !await QsPickCanActAsync(item, step, pm ? 1 : 0, ct)
            ? "QS_NOT_ASSIGNED"
            : null;
    }

    private async Task FinalizeQsLineageAsync(ConstructionQsBatch item, DateTime now, CancellationToken ct)
    {
        if ((item.SupersedesBatchId ?? item.ReversesBatchId) is int predecessorId)
        {
            var predecessor = await db.ConstructionQsBatches.SingleAsync(x => x.Id == predecessorId, ct);
            RecordArchiving.EnsureActive(predecessor.ArchivedAt);
            if (predecessor.RecordState != ConstructionQsRecordState.Active)
                throw QsError("QS_PREDECESSOR_CHANGED");
            predecessor.RecordState = item.AdjustmentKind == ConstructionQsAdjustmentKind.Reversal
                ? ConstructionQsRecordState.Reversed
                : ConstructionQsRecordState.Superseded;
            predecessor.UpdatedAt = now;
        }
        item.IsActiveLineage = true;
    }

    private static QuoteApprovalStep? CurrentQsStep(ConstructionQsBatch item)
    {
        var index = item.Status switch
        {
            ConstructionReviewStatus.PendingCmReview => 0,
            ConstructionReviewStatus.PendingQsPmApproval => 1,
            _ => -1,
        };
        var steps = QuoteApprovalChain.Read(item.ApprovalStepsJson);
        return index >= 0 && steps.Count == 2 ? steps[index] : null;
    }

    private static bool NeedsQsResubmission(ConstructionQsBatch item) =>
        item.Status == ConstructionReviewStatus.PendingCmReview && item.ApprovalStepsJson is null;

    private static bool IsEditableQs(ConstructionReviewStatus status) =>
        status is ConstructionReviewStatus.Draft or ConstructionReviewStatus.CmRejected;

    internal static string? QsUseBlock(ConstructionQsBatch item) =>
        item.ArchivedAt is not null || item.RecordState != ConstructionQsRecordState.Active ? "QS_BATCH_INACTIVE" :
        // CmApproved is the existing final status. New batches reach it only through the PM decision.
        item.Status != ConstructionReviewStatus.CmApproved ? "QS_PM_APPROVAL_REQUIRED" : null;

    private static IReadOnlyList<ResourceApprovalHistoryItem> QsHistory(ConstructionQsBatch item) =>
        item.ApprovalHistoryJson is not null
            ? ResourceApprovalChain.History(item.ApprovalHistoryJson)
            : item.CmReviewedByUserId is int actor && item.CmReviewedAt is DateTime at
                ? [new(item.CreatedByUserId, "QsCreated", item.Description, item.CreatedAt),
                   new(actor, item.Status == ConstructionReviewStatus.CmApproved ? "QsLegacyApproved" : "QsCmReturned", item.CmDecisionReason, at)]
                : [new(item.CreatedByUserId, "QsCreated", item.Description, item.CreatedAt)];

    private static void RecordQsStep(ConstructionQsBatch item, int actor, string state, string note, DateTime at)
    {
        if (item.ApprovalHistoryJson is null)
        {
            foreach (var step in QsHistory(item).Where(step => step.State != "QsCreated" || state != "QsCreated"))
                item.ApprovalHistoryJson = ResourceApprovalChain.Record(item.ApprovalHistoryJson,
                    step.UserId, step.State, step.Reason, step.At);
        }
        item.ApprovalHistoryJson = ResourceApprovalChain.Record(item.ApprovalHistoryJson, actor, state, note, at);
    }

    private static string QsNote(string? value) =>
        value?.Trim() is { Length: > 0 and <= 2000 } note ? note : throw QsError("QS_NOTE_REQUIRED");

    private static ConstructionOperationException QsError(string code) =>
        new("Không thể thực hiện bước này cho đợt QS.", code);
}
