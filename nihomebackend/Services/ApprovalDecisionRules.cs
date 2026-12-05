using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>Where a contract's internal review stands for one person.</summary>
public enum ContractReviewTurn
{
    /// <summary>The contract is not waiting for review, or the step is out of range.</summary>
    NotPending,
    /// <summary>The contract waits for someone else's step.</summary>
    NotYourTurn,
    /// <summary>It is the person's step, but they sent or own the contract.</summary>
    Author,
    Yours,
}

/// <summary>Why a person may not decide a checked variation order (phát sinh), if they may not.</summary>
public enum VariationOrderDecisionBlock
{
    None,
    /// <summary>They prepared or checked it.</summary>
    Involved,
    /// <summary>It is above limit B, so only holders of the over-limit right decide.</summary>
    BoardOnly,
    /// <summary>It is within limit B, so only the project's PM (or a board member) decides.</summary>
    ProjectManagerOnly,
}

/// <summary>Why a person may not decide a project's material request or BOQ revision, if they may not.</summary>
public enum ProjectRecordDecisionBlock
{
    None,
    /// <summary>They made the record.</summary>
    Author,
    /// <summary>They are neither the project's PM nor a member of BGĐ.</summary>
    NotProjectManagerOrBoard,
    /// <summary>The material request is above limit A and they are not a member of BGĐ.</summary>
    BoardOnly,
}

/// <summary>Why a person may not decide the current step of an IFC release, if they may not.</summary>
public enum IfcDecisionBlock
{
    None,
    /// <summary>Someone else holds the step.</summary>
    NotYourTurn,
    /// <summary>They hold the step, but they made or sent the release.</summary>
    Author,
}

/// <summary>Who holds a step of the IFC release chain.</summary>
public enum IfcStepKind
{
    /// <summary>Chủ nhiệm of the design project, read live.</summary>
    DesignManager,
    /// <summary>PM chính of the operational project, read live.</summary>
    ProjectManager,
    /// <summary>A step of another role: the sender picks the person.</summary>
    Chosen,
}

/// <summary>A configured step of the IFC release chain with the person who holds it, if known.</summary>
public sealed record IfcChainStep(QuoteWorkflowStep Configured, IfcStepKind Kind, int? ApproverUserId, bool Skipped);

/// <summary>Why a chain cannot be sent: a stable code, the step and the person it names.</summary>
public sealed record IfcChainProblem(string Code, string? StepName = null, int? PersonUserId = null);

public sealed record IfcChain(IReadOnlyList<IfcChainStep> Steps, IReadOnlyList<IfcChainProblem> Problems);

/// <summary>
/// "Who decides this record now": one definition per flow. The decide action enforces it and the
/// "Chờ tôi duyệt" list in Việc của tôi shows the records it lets through. A work package record's
/// decide action checks the named approver and the author in two steps, to give each its own message;
/// <see cref="WorkPackageRecordMayBeDecidedBy"/> is the same rule in one call for the list.
/// Permissions are checked next to the call, because that needs the database.
/// </summary>
public static class ApprovalDecisionRules
{
    /// <summary>The person chosen for the current step of a quote, and never the person who made, sent or owns it.</summary>
    public static bool QuoteApproverMayDecide(int? stepApproverUserId, int? submittedByUserId, int? ownerUserId,
        int? createdByUserId, int userId) =>
        stepApproverUserId == userId && submittedByUserId != userId && ownerUserId != userId &&
        createdByUserId != userId;

    /// <summary>Where a contract review stands for <paramref name="userId"/>: only the current step's reviewer, never the sender or owner.</summary>
    public static ContractReviewTurn ContractReviewTurnOf(bool underReview, int? stepIndex, IReadOnlyList<QuoteApprovalStep> steps,
        int? submittedByUserId, int? ownerUserId, int userId)
    {
        if (!underReview || stepIndex is not int index || index < 0 || index >= steps.Count) return ContractReviewTurn.NotPending;
        if (steps[index].ApproverUserId != userId) return ContractReviewTurn.NotYourTurn;
        return userId == submittedByUserId || userId == ownerUserId ? ContractReviewTurn.Author : ContractReviewTurn.Yours;
    }

    /// <summary>Who sent a tender stage for approval, or prepares the tender, cannot approve it.</summary>
    public static bool IsTenderStageAuthor(int? requestedByUserId, int? preparerUserId, int userId) =>
        requestedByUserId == userId || preparerUserId == userId;

    /// <summary>The person asked to approve a tender stage who is neither its sender nor its preparer.</summary>
    public static bool TenderStageApproverMayApprove(int? stageApproverUserId, int? requestedByUserId, int? preparerUserId, int userId) =>
        stageApproverUserId == userId && !IsTenderStageAuthor(requestedByUserId, preparerUserId, userId);

    /// <summary>
    /// The person the sender chose decides a record of a work package; the package lead decides one
    /// sent before that choice existed.
    /// </summary>
    public static bool IsNamedApprover(int? chosenApproverUserId, int fallbackApproverUserId, int userId) =>
        (chosenApproverUserId ?? fallbackApproverUserId) == userId;

    /// <summary>
    /// The PM named on a CM schedule baseline decides it, only while they are still the project's PM
    /// and never when they wrote it.
    /// </summary>
    public static bool CmBaselineApproverMayDecide(int approverUserId, int? projectManagerUserId, int createdByUserId, int userId) =>
        approverUserId == userId && projectManagerUserId == userId && createdByUserId != userId;

    /// <summary>Phòng CM checks a submitted variation order; the person who prepared it never does.</summary>
    public static bool VariationOrderMayBeChecked(int preparedByUserId, int userId) => preparedByUserId != userId;

    /// <summary>
    /// Whether <paramref name="userId"/> may decide a checked variation order: not the preparer or the checker;
    /// above limit B only holders of the over-limit right; within it the project's PM or such a holder.
    /// </summary>
    public static VariationOrderDecisionBlock VariationOrderDecisionBlockOf(int preparedByUserId, int? checkedByUserId,
        bool requiresBoardApproval, bool holdsOverLimitRight, int? projectManagerUserId, int userId)
    {
        if (preparedByUserId == userId || checkedByUserId == userId) return VariationOrderDecisionBlock.Involved;
        if (requiresBoardApproval && !holdsOverLimitRight) return VariationOrderDecisionBlock.BoardOnly;
        if (!requiresBoardApproval && !holdsOverLimitRight && userId != projectManagerUserId)
            return VariationOrderDecisionBlock.ProjectManagerOnly;
        return VariationOrderDecisionBlock.None;
    }

    /// <summary>
    /// A project's material request or BOQ revision is decided by the project's PM or a member of BGĐ
    /// (NICON approval matrix: "PM nếu ≤ A; BGĐ nếu > A"), and never by the person who made it or sent it for
    /// approval: both stand on the "Lập" side of Lập → Kiểm tra → Phê duyệt.
    /// </summary>
    /// <remarks>A material request above limit A (<paramref name="boardOnly"/>) is decided by BGĐ only.</remarks>
    public static ProjectRecordDecisionBlock ProjectRecordDecisionBlockOf(int? projectManagerUserId, bool isBoardMember,
        int authorUserId, int? submittedByUserId, bool boardOnly, int userId)
    {
        if (authorUserId == userId || submittedByUserId == userId) return ProjectRecordDecisionBlock.Author;
        if (boardOnly && !isBoardMember) return ProjectRecordDecisionBlock.BoardOnly;
        return projectManagerUserId == userId || isBoardMember
            ? ProjectRecordDecisionBlock.None
            : ProjectRecordDecisionBlock.NotProjectManagerOrBoard;
    }

    /// <summary>Whether the user is active and holds the active BGĐ role, which approval chains name as "BGD".</summary>
    public static Task<bool> IsBoardMemberAsync(AppDbContext db, int userId, CancellationToken ct) =>
        db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive && user.RoleEntity != null &&
            user.RoleEntity.IsActive && user.RoleEntity.Code == RbacRoleCodes.BoardOfDirectors, ct);

    /// <summary>The person who submitted a contract appendix never approves or rejects it.</summary>
    public static bool ContractAppendixMayBeDecidedBy(int? submittedByUserId, int userId) => submittedByUserId != userId;

    /// <summary>The workflow in Cấu hình → Luồng duyệt that an IFC release follows.</summary>
    public const string IfcModule = "design.shop";
    public const string IfcAction = "issue-for-construction";

    public static IfcStepKind IfcStepKindOf(string roleCode) => RoleReference.Parse(roleCode).RoleCode.ToUpperInvariant() switch
    {
        RbacRoleCodes.DesignManager => IfcStepKind.DesignManager,
        RbacRoleCodes.ProjectManager => IfcStepKind.ProjectManager,
        _ => IfcStepKind.Chosen,
    };

    /// <summary>
    /// The IFC release flow ends with the PM, and each of its steps resolves to one person: no co-approver roles
    /// (two entries under one step) and no "everyone approves" step.
    /// </summary>
    public static bool IfcFlowIsValid(IReadOnlyList<QuoteWorkflowStep> configured) =>
        configured.Count > 0 &&
        IfcStepKindOf(configured[^1].RoleCode) == IfcStepKind.ProjectManager &&
        configured.All(step => !step.EveryoneApproves) &&
        configured.Select(step => step.Order).Distinct().Count() == configured.Count;

    /// <summary>
    /// The chain of an IFC release and what stops it from being sent. Chủ nhiệm's step is skipped when they are an
    /// author; the PM step never is. <paramref name="chosen"/> holds one person per <see cref="IfcStepKind.Chosen"/>
    /// step, in order; null previews the chain before anyone is picked. <paramref name="holdsRole"/> says whether a
    /// picked person holds a step's role.
    /// </summary>
    public static IfcChain IfcBuildChain(IReadOnlyList<QuoteWorkflowStep> configured, int? designManagerUserId,
        int? projectManagerUserId, IReadOnlyCollection<int> authors, IReadOnlyList<int>? chosen,
        Func<string, int, bool> holdsRole)
    {
        if (configured.Count == 0) return new([], [new("IFC_APPROVAL_FLOW_MISSING")]);
        if (!IfcFlowIsValid(configured)) return new([], [new("IFC_APPROVAL_FLOW_INVALID")]);

        var picks = new Queue<int>(chosen ?? []);
        var steps = configured.Select(step =>
        {
            var kind = IfcStepKindOf(step.RoleCode);
            int? holder = kind switch
            {
                IfcStepKind.DesignManager => designManagerUserId,
                IfcStepKind.ProjectManager => projectManagerUserId,
                _ => picks.TryDequeue(out var pick) ? pick : null,
            };
            var skipped = kind == IfcStepKind.DesignManager && holder is int manager && authors.Contains(manager);
            return new IfcChainStep(step, kind, holder, skipped);
        }).ToList();

        var problems = new List<IfcChainProblem>();
        var projectManagerStep = steps[^1];
        if (projectManagerStep.ApproverUserId is null)
            problems.Add(new("IFC_PM_MISSING", projectManagerStep.Configured.Name));
        if (steps.FirstOrDefault(s => s.Kind == IfcStepKind.DesignManager && s.ApproverUserId is null) is { } unmanaged)
            problems.Add(new("IFC_DESIGN_MANAGER_MISSING", unmanaged.Configured.Name));
        if (problems.Count > 0) return new(steps, problems);

        var projectManager = projectManagerStep.ApproverUserId!.Value;
        // Nobody but an author would be left to decide.
        if (steps.All(s => s.Kind != IfcStepKind.Chosen && authors.Contains(s.ApproverUserId!.Value)))
            return new(steps, [new("IFC_APPROVAL_CHAIN_EMPTY", PersonUserId: projectManager)]);
        if (authors.Contains(projectManager))
            return new(steps, [new("IFC_AUTHOR_IS_APPROVER", projectManagerStep.Configured.Name, projectManager)]);
        if (steps.Any(s => s.Kind == IfcStepKind.DesignManager && s.ApproverUserId == projectManager))
            return new(steps, [new("IFC_APPROVERS_SAME_PERSON", PersonUserId: projectManager)]);
        if (chosen is null) return new(steps, []);

        foreach (var step in steps.Where(s => s.Kind == IfcStepKind.Chosen))
        {
            if (step.ApproverUserId is not int person || !holdsRole(step.Configured.RoleCode, person))
                return new(steps, [new("IFC_APPROVER_NOT_CHOSEN", step.Configured.Name)]);
            if (authors.Contains(person))
                return new(steps, [new("IFC_AUTHOR_IS_APPROVER", step.Configured.Name, person)]);
        }
        if (picks.Count > 0) return new(steps, [new("IFC_APPROVER_NOT_CHOSEN")]);
        var repeated = steps.Where(s => !s.Skipped).GroupBy(s => s.ApproverUserId!.Value)
            .FirstOrDefault(group => group.Count() > 1);
        return repeated is null
            ? new(steps, [])
            : new(steps, [new("IFC_APPROVER_TWICE", repeated.Last().Configured.Name, repeated.Key)]);
    }

    /// <summary>A release waits for checking while a later step remains, and for approval at the last one.</summary>
    public static IfcReleaseStatus IfcStatusAt(int stepIndex, int stepCount) =>
        stepIndex < stepCount - 1 ? IfcReleaseStatus.PendingCheck : IfcReleaseStatus.PendingApproval;

    /// <summary>Who holds a step now: Chủ nhiệm and PM chính are read live, a chosen person stays as sent.</summary>
    public static int? IfcHolderOf(QuoteApprovalStep step, int? designManagerUserId, int? projectManagerUserId) =>
        IfcStepKindOf(step.RoleCode) switch
        {
            IfcStepKind.DesignManager => designManagerUserId,
            IfcStepKind.ProjectManager => projectManagerUserId,
            _ => step.ApproverUserId,
        };

    /// <summary>Only the holder of the current step decides it, never the person who made or last sent the release.</summary>
    public static IfcDecisionBlock IfcDecisionBlockOf(int? holderUserId, int? createdByUserId, int? submittedByUserId,
        int userId)
    {
        if (holderUserId != userId) return IfcDecisionBlock.NotYourTurn;
        return userId == createdByUserId || userId == submittedByUserId ? IfcDecisionBlock.Author : IfcDecisionBlock.None;
    }

    /// <summary>
    /// One person decides one step of a send, directly or through delegation: whether any of
    /// <paramref name="people"/> (who clicks, and whom they decide for) already approved a step since the last send.
    /// </summary>
    public static bool IfcPersonAlreadyDecided(IEnumerable<IfcReleaseDecision> decisions, params int[] people) =>
        IfcDecidersSinceLastSend(decisions).Any(people.Contains);

    /// <summary>Everyone who approved a step since the last send, whether they clicked or were decided for.</summary>
    public static IEnumerable<int> IfcDecidersSinceLastSend(IEnumerable<IfcReleaseDecision> decisions) =>
        decisions.OrderByDescending(d => d.Id)
            .TakeWhile(d => d.Action != IfcReleaseDecisionActions.Submit)
            .Where(d => d.Action == IfcReleaseDecisionActions.Approve)
            .SelectMany(d => d.OnBehalfOfUserId is int other ? new[] { d.ActorUserId, other } : new[] { d.ActorUserId });

    /// <summary>Whether a waiting step has passed its SLA.</summary>
    public static bool IfcIsOverdue(DateTime? startedAt, int slaHours, DateTime now) =>
        startedAt is DateTime start && slaHours > 0 && start.AddHours(slaHours) < now;

    /// <summary>The named approver of a submitted work package record, other than the person who made it.</summary>
    public static bool WorkPackageRecordMayBeDecidedBy(int? chosenApproverUserId, int leadUserId, int authorUserId, int userId) =>
        IsNamedApprover(chosenApproverUserId, leadUserId, userId) && authorUserId != userId;
}
