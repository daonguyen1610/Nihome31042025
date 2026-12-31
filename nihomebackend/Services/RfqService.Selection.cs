using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed partial class RfqService
{
    internal const string SelectionModule = "proc.rfqs";
    internal const string SelectionWithinAction = "approve-within-limit";
    internal const string SelectionOverAction = "approve-over-limit";
    internal const string SelectionView = SelectionModule + ".view";
    private const string SelectionManage = SelectionModule + ".manage";
    internal const string SelectionCheck = "approval.rfq-selection.check";
    internal const string SelectionWithin = "approval.rfq-selection.approve";
    internal const string SelectionOver = SelectionModule + ".award";
    private const string SelectionNotApprover = "RFQ_SELECTION_NOT_APPROVER";
    private static readonly JsonSerializerOptions SelectionJson = new(JsonSerializerDefaults.Web);

    internal sealed record PendingSelection(RfqBatchAwardRequest Proposal, int SubmittedBy, int? CreatedBy,
        decimal AmountVnd, decimal? LimitVnd, QuoteApprovalStep Check, QuoteApprovalStep Approval,
        IReadOnlyList<RfqSelectionLineResponse> Lines, IReadOnlyList<RfqFileResponse> Evidence,
        int? CheckedBy = null, int? MinimumQuotedVendors = null)
    {
        public QuoteApprovalStep Current => CheckedBy.HasValue ? Approval : Check;
        public bool IsExcluded(int actor, int ownerId) => actor == SubmittedBy || actor == CreatedBy || actor == ownerId ||
            (CheckedBy.HasValue ? actor == CheckedBy || actor == Check.ApproverUserId
                // The final approver cannot check for the checker: nobody could then approve.
                : actor == Approval.ApproverUserId);
    }

    private sealed record SelectionHistory(PendingSelection? Active, IReadOnlyList<PendingSelection> Prior);

    private static SelectionHistory History(string? snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot)) return new(null, []);
        try
        {
            // Legacy award snapshots have no active proposal or selection history.
            var history = JsonSerializer.Deserialize<SelectionHistory>(snapshot, SelectionJson);
            return new(history?.Active, history?.Prior ?? []);
        }
        catch (JsonException)
        {
            return new(null, []);
        }
    }

    internal static PendingSelection? Pending(RfqStatus status, string? snapshot) =>
        status == RfqStatus.UnderEvaluation ? History(snapshot).Active : null;

    private static PendingSelection? Pending(Rfq entity) => Pending(entity.Status, entity.AwardSnapshotJson);

    public async Task<RfqSelectionPreviewResponse?> PreviewSelectionAsync(int projectId, int id,
        RfqBatchAwardRequest request, int actor, CancellationToken ct)
    {
        await EnsureMutableProjectAsync(projectId, ct);
        var entity = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        CrmConcurrency.EnsureMatches(entity.RowVersion, request.RowVersion);
        return (await PrepareSelectionAsync(entity, request, actor, ct)).Preview;
    }

    public async Task<RfqDetailResponse?> SubmitSelectionAsync(int projectId, int id,
        RfqBatchAwardRequest request, int actor, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct);
        await AcquireMaterialRequestAllocationLockAsync(projectId, ct);
        await EnsureMutableProjectAsync(projectId, ct);
        var entity = await LoadMutableAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        var (plan, preview) = await PrepareSelectionAsync(entity, request, actor, ct);
        var picks = request.ApproverUserIds;
        Require(picks.Count == 2 && picks[0] != picks[1], "Pick a different person for each step.", "RFQ_SELECTION_PICK_TWO");
        var now = DateTime.UtcNow;
        var check = Pick(preview.Steps[0], picks[0], now, "RFQ_SELECTION_CHECK_UNAVAILABLE");
        var approval = Pick(preview.Steps[1], picks[1], null, "RFQ_SELECTION_FINAL_UNAVAILABLE");
        request.RowVersion = null;
        if (plan.Evidence.Count == 0)
        {
            request.FewQuotesReasonType = null;
            request.FewQuotesExplanation = null;
            request.FewQuotesDocumentIds = null;
        }
        var selection = new PendingSelection(request, actor, AuthorOf(entity), plan.AmountVnd, preview.LimitVnd, check, approval,
            request.Lines.Select(line => new RfqSelectionLineResponse(line.RfqLineId, line.BidId, line.ContractType,
                line.Quantity, line.MaterialRequestAllocations.Select(allocation => new RfqMaterialRequestAllocationResponse(
                    allocation.MaterialRequestLineId, plan.MaterialRequests[allocation.MaterialRequestLineId].MaterialRequest.Code,
                    allocation.Quantity)).ToList())).ToList(),
            plan.Evidence.Select(document => new RfqFileResponse(document.Id, null, document.OriginalFileName)).ToList(),
            MinimumQuotedVendors: plan.MinimumQuotedVendors);
        SavePending(entity, selection);
        Event(entity, "selection-submitted", actor, request.Reason.Trim());
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await NotifyBestEffortAsync(entity, "selection-pending", ct, [check.ApproverUserId]);
        return await GetAsync(projectId, id, ct, actor);
    }

    public async Task<RfqDetailResponse?> DecideSelectionAsync(int projectId, int id,
        RfqSelectionDecisionRequest request, int approver, int actor, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct, awardProjectId: projectId);
        await AcquireMaterialRequestAllocationLockAsync(projectId, ct);
        if (request.Decision == RfqSelectionDecision.Approve &&
            await ProjectMutationLock.CancelledCodeAsync(db, projectId, ct) is { } cancelledCode)
            throw ProjectCancelledException.Contract(cancelledCode);
        await EnsureMutableProjectAsync(projectId, ct);
        var entity = await LoadMutableAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        var selection = Pending(entity) ?? throw new ProcurementOperationException(
            "Reload the RFQ. There is no supplier selection awaiting a decision.", "RFQ_SELECTION_NOT_PENDING");
        var note = Trim(request.Note);
        var checkedSelection = false;
        var isFinal = selection.CheckedBy.HasValue;
        if (request.Decision == RfqSelectionDecision.Withdraw)
        {
            Require(await CanWithdrawSelectionAsync(entity, selection, actor, ct), "Only the submitter can withdraw this selection.",
                "RFQ_SELECTION_NOT_SUBMITTER");
        }
        else
        {
            Require(await CanActForSelectionAsync(entity, selection, approver, actor, ct),
                "Only an eligible approver for the current step can decide this selection.", SelectionNotApprover);
        }

        if (request.Decision is RfqSelectionDecision.Check or RfqSelectionDecision.Approve)
        {
            Require(isFinal == (request.Decision == RfqSelectionDecision.Approve),
                "The selection is at a different step. Reload the RFQ.", "RFQ_SELECTION_STEP_CHANGED");
            var plan = await ValidatePendingAwardAsync(entity, selection, ct);
            if (isFinal)
                CompleteAward(entity, selection, plan, actor, note);
            else
            {
                var now = DateTime.UtcNow;
                selection = selection with
                {
                    CheckedBy = actor,
                    Check = selection.Check with { DecidedAt = now },
                    Approval = selection.Approval with { StartedAt = now },
                };
                Require(await MayDecideSelectionAsync(db, permissions, entity, selection, selection.Approval.ApproverUserId, ct),
                    "The selected final approver cannot act. Return the selection and pick an eligible approver.",
                    "RFQ_SELECTION_FINAL_UNAVAILABLE");
                SavePending(entity, selection);
                Event(entity, "selection-checked", actor, note);
                checkedSelection = true;
            }
        }
        else
        {
            Require(note?.Length >= 3, "Enter a reason of at least three characters.", "RFQ_SELECTION_REASON_REQUIRED");
            ArchivePending(entity, selection);
            Event(entity, request.Decision == RfqSelectionDecision.Withdraw ? "selection-withdrawn" : "selection-returned", actor, note);
        }

        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (entity.Status == RfqStatus.Awarded) await NotifyBestEffortAsync(entity, "awarded", ct);
        if (checkedSelection) await NotifyBestEffortAsync(entity, "selection-pending", ct, [selection.Approval.ApproverUserId]);
        if (request.Decision == RfqSelectionDecision.Return)
            await NotifyBestEffortAsync(entity, "selection-returned", ct,
                new[] { selection.SubmittedBy, entity.OwnerUserId }.Distinct().ToList());
        return await GetAsync(projectId, id, ct, actor);
    }

    private static void SavePending(Rfq entity, PendingSelection selection) =>
        entity.AwardSnapshotJson = JsonSerializer.Serialize(History(entity.AwardSnapshotJson) with { Active = selection }, SelectionJson);

    private static void ArchivePending(Rfq entity, PendingSelection selection)
    {
        var history = History(entity.AwardSnapshotJson);
        entity.AwardSnapshotJson = JsonSerializer.Serialize(new SelectionHistory(null, [.. history.Prior, selection]), SelectionJson);
    }

    private static int? AuthorOf(Rfq entity) => entity.Events.FirstOrDefault(item => item.Action == "created")?.ActorUserId;

    internal static string[] DecisionPermissions(bool final, bool board) =>
        [SelectionView, !final ? SelectionCheck : board ? SelectionOver : SelectionWithin];

    internal static async Task<bool> MayDecideSelectionAsync(AppDbContext db, IPermissionService permissions,
        Rfq entity, PendingSelection selection, int approver, CancellationToken ct)
    {
        var board = ApprovalDecisionRules.RequiresBoardApproval(selection.AmountVnd, selection.LimitVnd);
        return approver == selection.Current.ApproverUserId && !selection.IsExcluded(approver, entity.OwnerUserId) &&
            (!selection.CheckedBy.HasValue || board || entity.OperationalProject.ProjectManagerUserId == approver) &&
            await new ProjectAccessService(db, permissions).CanViewOperationalProjectAsync(approver, entity.OperationalProjectId, ct) &&
            (await QuoteApprovalChain.CanDecideAsync(db, permissions, [(approver, selection.Current.RuleKey)],
                DecisionPermissions(selection.CheckedBy.HasValue, board), ct)).Count != 0;
    }

    private async Task<bool> CanActForSelectionAsync(Rfq entity, PendingSelection selection, int approver, int actor, CancellationToken ct) =>
        await MayDecideSelectionAsync(db, permissions, entity, selection, approver, ct) &&
        await CanRepresentApproverAsync(entity, selection, approver, actor, ct);

    private async Task<bool> CanRepresentApproverAsync(Rfq entity, PendingSelection selection, int approver, int actor, CancellationToken ct) =>
        !selection.IsExcluded(actor, entity.OwnerUserId) &&
        (actor == approver ||
            await new ProjectAccessService(db, permissions).CanViewOperationalProjectAsync(actor, entity.OperationalProjectId, ct) &&
            await permissions.HasAsync(actor, SelectionView, ct) &&
            (await ApprovalDelegationRules.ActiveForDelegateAsync(db, actor, DateOnly.FromDateTime(await TodayAsync(ct)), ct))
                .Any(link => link.DelegatorUserId == approver && link.Covers(PendingApprovalSources.RfqSelection)));

    private async Task<(AwardPlan Plan, RfqSelectionPreviewResponse Preview)> PrepareSelectionAsync(Rfq entity,
        RfqBatchAwardRequest request, int actor, CancellationToken ct)
    {
        Require(Pending(entity) is null, "A supplier selection is already pending.", "RFQ_SELECTION_PENDING");
        var plan = await ValidateAwardAsync(entity, request, ct);
        var limit = await SiteSettingsService.GetProcurementApprovalLimitAsync(db, ct);
        var board = ApprovalDecisionRules.RequiresBoardApproval(plan.AmountVnd, limit);
        var steps = await QuoteApprovalChain.ConfiguredAsync(db, SelectionModule,
            board ? SelectionOverAction : SelectionWithinAction, ct);
        Require(steps.Count == 2 && steps[0].Order != steps[1].Order,
            "Configure the two supplier selection steps in Approval Workflows.",
            "RFQ_SELECTION_WORKFLOW_REQUIRED");
        var excluded = new[] { actor, entity.OwnerUserId, AuthorOf(entity) ?? 0 };
        var check = await ScopedCandidatesAsync(steps[0], entity, excluded, final: false, board, ct);
        var approval = await ScopedCandidatesAsync(steps[1], entity, excluded, final: true, board, ct);
        return (plan, new(plan.AmountVnd, limit, [check, approval]));
    }

    private async Task<QuoteApprovalChainStepResponse> ScopedCandidatesAsync(QuoteWorkflowStep step, Rfq entity,
        IReadOnlyCollection<int> excluded, bool final, bool board, CancellationToken ct)
    {
        var candidateStep = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, [step], excluded,
            DecisionPermissions(final, board), ct))[0];
        var candidates = new List<QuoteApprovalCandidateResponse>();
        foreach (var candidate in candidateStep.Candidates)
        {
            if ((!final || board || candidate.Id == entity.OperationalProject.ProjectManagerUserId) &&
                await projectAccess.CanViewOperationalProjectAsync(candidate.Id, entity.OperationalProjectId, ct))
                candidates.Add(candidate);
        }
        return candidateStep with { Candidates = candidates };
    }

    private static QuoteApprovalStep Pick(QuoteApprovalChainStepResponse step, int userId, DateTime? startedAt, string code)
    {
        var candidate = step.Candidates.SingleOrDefault(person => person.Id == userId) ?? throw new ProcurementOperationException(
            $"Pick an eligible approver for {step.Name}.", code);
        return new(step.Order, step.Name, step.RuleKey, step.SlaHours, candidate.Id, candidate.Name, startedAt, null);
    }

    // Any RFQ manager may withdraw once the assignee can no longer act, so a departed submitter cannot strand it.
    private async Task<bool> CanWithdrawSelectionAsync(Rfq entity, PendingSelection selection, int actor,
        CancellationToken ct) =>
        await HasSelectionManageAsync(permissions, actor, ct) && (actor == selection.SubmittedBy ||
            !await MayDecideSelectionAsync(db, permissions, entity, selection, selection.Current.ApproverUserId, ct));

    internal static Task<bool> HasSelectionManageAsync(IPermissionService permissions, int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, SelectionManage, ct);

    private async Task<RfqSelectionResponse?> SelectionResponseAsync(Rfq entity, int actor, CancellationToken ct)
    {
        if (Pending(entity) is not { } selection) return null;
        var closedProject = entity.OperationalProject.Status is OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled;
        var approver = selection.Current.ApproverUserId;
        var eligible = !closedProject && await MayDecideSelectionAsync(db, permissions, entity, selection, approver, ct);
        var canDecide = eligible && await CanRepresentApproverAsync(entity, selection, approver, actor, ct);
        var canWithdraw = !closedProject && await CanWithdrawSelectionAsync(entity, selection, actor, ct);
        var blocked = closedProject ? "RFQ_SELECTION_PROJECT_READ_ONLY" :
            !eligible ? "RFQ_SELECTION_ASSIGNEE_INELIGIBLE" : canDecide ? null : SelectionNotApprover;
        string? advanceBlocked = null;
        object? advanceBlockedParams = null;
        if (canDecide)
        {
            if (!selection.CheckedBy.HasValue &&
                !await MayDecideSelectionAsync(db, permissions, entity, selection with { CheckedBy = actor },
                    selection.Approval.ApproverUserId, ct))
                advanceBlocked = "RFQ_SELECTION_FINAL_UNAVAILABLE";
            else
            {
                try { await ValidatePendingAwardAsync(entity, selection, ct); }
                catch (ProcurementOperationException error)
                {
                    advanceBlocked = error.Code;
                    advanceBlockedParams = error.Values;
                }
            }
        }
        return new(selection.AmountVnd, selection.LimitVnd, selection.CheckedBy.HasValue,
            selection.Proposal.Reason.Trim(), Trim(selection.Proposal.OverrideReason), Trim(selection.Proposal.FewQuotesExplanation),
            selection.Proposal.FewQuotesReasonType, selection.Lines, selection.Evidence, selection.Current.ApproverName,
            canDecide, canWithdraw, blocked, advanceBlocked, advanceBlockedParams);
    }

    private async Task<AwardPlan> ValidatePendingAwardAsync(Rfq entity, PendingSelection selection, CancellationToken ct)
    {
        var plan = await ValidateAwardAsync(entity, selection.Proposal, ct, submitted: true,
            lockedMinimum: LockedMinimum(selection));
        Require(plan.AmountVnd == selection.AmountVnd, "The selected amount changed. Return the selection and submit it again.",
            "RFQ_SELECTION_AMOUNT_CHANGED");
        return plan;
    }

    public async Task<bool> HasDocumentAsync(int projectId, int id, long documentId, CancellationToken ct)
    {
        if (await db.RfqDocuments.AnyAsync(link => link.RfqId == id && link.Rfq.OperationalProjectId == projectId &&
            link.ProjectDocumentId == documentId, ct)) return true;
        var snapshot = await db.Rfqs.AsNoTracking().Where(rfq => rfq.Id == id && rfq.OperationalProjectId == projectId &&
            rfq.Status == RfqStatus.UnderEvaluation).Select(rfq => rfq.AwardSnapshotJson).SingleOrDefaultAsync(ct);
        return Pending(RfqStatus.UnderEvaluation, snapshot)?.Evidence.Any(file => file.Id == documentId) == true;
    }
}
