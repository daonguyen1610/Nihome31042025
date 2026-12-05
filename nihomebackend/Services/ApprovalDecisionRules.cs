using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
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

    /// <summary>The named approver of a submitted work package record, other than the person who made it.</summary>
    public static bool WorkPackageRecordMayBeDecidedBy(int? chosenApproverUserId, int leadUserId, int authorUserId, int userId) =>
        IsNamedApprover(chosenApproverUserId, leadUserId, userId) && authorUserId != userId;
}
