using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Responses;

using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>A delegation in force today seen from the delegator: who may decide in their place.</summary>
public sealed record ActiveDelegateOf(int Id, int DelegateUserId, string? Sources);
/// <summary>A delegation in force today, as the decide, list and access paths need it.</summary>
public sealed record ActiveApprovalDelegation(int Id, int DelegatorUserId, string DelegatorName, string? Sources)
{
    public bool Covers(string source) => ApprovalDelegationRules.Covers(Sources, source);
}

/// <summary>Status of a delegation against today in the company time zone.</summary>
public static class ApprovalDelegationStatuses
{
    public const string Upcoming = "Upcoming";
    public const string Active = "Active";
    public const string Ended = "Ended";
    public const string Revoked = "Revoked";
}

/// <summary>
/// The rules of approval delegation (Ủy quyền duyệt) that the delegation, pending-approval and
/// project-access services share. Depends on the database only, so those services do not depend
/// on each other through it.
/// </summary>
public static class ApprovalDelegationRules
{
    /// <summary>A right to decide something: an approval step, the concept finalise step, an equipment receipt or an approve action.</summary>
    public static bool IsApprovalRight(string code) =>
        code.StartsWith(ApprovalRecordPermissions.CodePrefix, StringComparison.OrdinalIgnoreCase) ||
        code.Equals(RfqService.SelectionOver, StringComparison.OrdinalIgnoreCase) ||
        code.Equals("design.concepts.finalize", StringComparison.OrdinalIgnoreCase) ||
        code.Equals(EquipmentRules.ConfirmPermission, StringComparison.OrdinalIgnoreCase) ||
        code.Equals("construction.qs.cm-review", StringComparison.OrdinalIgnoreCase) ||
        code.EndsWith(".approve", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Sources a delegate can decide, each with the permission that lets a person see the record's
    /// history. Design reviews are left out: their recipients write comments, they do not decide.
    /// </summary>
    private static readonly (string Source, string ViewPermission)[] Delegable =
    [
        (PendingApprovalSources.Quote, "crm.quotes.view"),
        (PendingApprovalSources.ContractReview, "crm.contracts.view"),
        (PendingApprovalSources.OpportunityAssessment, "crm.opportunities.view"),
        (PendingApprovalSources.ContractAppendix, "crm.contracts.view"),
        (PendingApprovalSources.TenderStage, "crm.tenders.view"),
        (PendingApprovalSources.InputPriceOffer, "work.packages.view"),
        (PendingApprovalSources.FinanceReview, "work.packages.view"),
        (PendingApprovalSources.WorkPackageBoq, "work.packages.view"),
        (PendingApprovalSources.TaskConfirmation, "work.packages.view"),
        (PendingApprovalSources.BoqRevision, "proc.boq.view"),
        (PendingApprovalSources.MaterialRequest, "proc.material-requests.view"),
        (PendingApprovalSources.RfqSelection, RfqService.SelectionView),
        (PendingApprovalSources.VariationOrderCheck, "construction.variation-orders.view"),
        (PendingApprovalSources.VariationOrder, "construction.variation-orders.view"),
        (PendingApprovalSources.ScheduleExtension, "construction.schedule-extensions.view"),
        (PendingApprovalSources.DesignTask, "operations.projects.view"),
        (PendingApprovalSources.QuantityPlan, "construction.qs.view"),
        (PendingApprovalSources.QsBatch, "construction.qs.view"),
        (PendingApprovalSources.CmPreparationChange, ConstructionPreparationChangeService.View),
        (PendingApprovalSources.HseFine, "construction.hse.view"),
        (PendingApprovalSources.CmSchedule, "construction.tasks.view"),
        (PendingApprovalSources.ProjectSchedule, "operations.projects.view"),
        (PendingApprovalSources.IfcRelease, "design.ifc.view"),
        (PendingApprovalSources.ProjectClosure, "operations.projects.view"),
        (PendingApprovalSources.PaymentBatch, "finance.payments.view"),
        (PendingApprovalSources.EquipmentTransfer, EquipmentRules.ViewPermission),
        (PendingApprovalSources.Complaint, ProjectComplaintService.ViewPermission),
        (PendingApprovalSources.HrRequest, HrRequestService.ViewPermission),
    ];

    public static readonly IReadOnlyList<string> DelegableSources = Delegable.Select(item => item.Source).ToList();

    /// <summary>The permission that lets a person see <paramref name="source"/> records, or null when it is not delegable.</summary>
    public static string? ViewPermissionOf(string source) =>
        Delegable.Where(item => item.Source == source).Select(item => item.ViewPermission).FirstOrDefault();

    /// <summary>
    /// What a delegation without a stored scope covers: every approval. Handling a complaint is not an
    /// approval, so a delegation must name it (#748).
    /// </summary>
    public static readonly IReadOnlyList<string> ApprovalSources =
        DelegableSources.Where(source => source != PendingApprovalSources.Complaint).ToList();

    /// <summary>A delegation with stored scope <paramref name="sources"/> (null is every approval) lets its delegate act on <paramref name="source"/>.</summary>
    public static bool Covers(string? sources, string source) =>
        DelegableSources.Contains(source) && Split(sources).Contains(source);

    /// <summary>The sources a stored scope names (null is every approval source).</summary>
    public static IReadOnlyList<string> Split(string? sources) =>
        sources is null ? ApprovalSources : sources.Split(',', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Of <paramref name="userIds"/>, those who hold every approval right the delegator has. A delegator
    /// whose approving comes from the role of a workflow step holds no such permission: their
    /// delegates are the people in the same role.
    /// </summary>
    public static async Task<IReadOnlySet<int>> HoldersOfSameRightsAsync(AppDbContext db, IPermissionService permissions,
        int delegatorId, IReadOnlyCollection<int> userIds, CancellationToken ct)
    {
        var rights = (await permissions.GetForUserAsync(delegatorId, ct)).Where(IsApprovalRight).ToList();
        if (rights.Count > 0) return await permissions.FilterByRolePermissionsAsync(userIds, rights, ct);
        if (await StepRoleIdAsync(db, delegatorId, ct) is not { } roleId) return new HashSet<int>();
        return (await db.Users.AsNoTracking().Where(user => userIds.Contains(user.Id) && user.RoleEntityId == roleId)
            .Select(user => user.Id).ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Whether the person decides anything: by an approval right or by a role an active workflow step names.</summary>
    public static async Task<bool> HoldsApprovalRightAsync(AppDbContext db, IPermissionService permissions, int userId,
        CancellationToken ct) =>
        (await permissions.GetForUserAsync(userId, ct)).Any(IsApprovalRight)
        || await StepRoleIdAsync(db, userId, ct) is not null;

    /// <summary>The person's role when an active workflow step lists it, alone or for one department (`ROLE:GROUP`).</summary>
    private static async Task<int?> StepRoleIdAsync(AppDbContext db, int userId, CancellationToken ct)
    {
        var role = await db.Users.AsNoTracking().Where(user => user.Id == userId)
            .Select(user => new { user.RoleEntityId, Code = user.RoleEntity!.Code }).FirstOrDefaultAsync(ct);
        if (role?.RoleEntityId is not { } roleId) return null;
        var listed = (await db.WorkflowConfigs.AsNoTracking().Where(workflow => workflow.IsActive)
                .Select(workflow => workflow.StepsJson).ToListAsync(ct))
            .Any(steps => steps.Contains($"\"{role.Code}\"") || steps.Contains($"\"{role.Code}:"));
        return listed ? roleId : null;
    }

    /// <summary>Two scopes share a source.</summary>
    public static bool ScopesOverlap(string? left, string? right) => Split(left).Intersect(Split(right)).Any();

    public static string StatusOf(DateOnly start, DateOnly end, DateTime? revokedAt, DateOnly today) =>
        revokedAt is not null ? ApprovalDelegationStatuses.Revoked
        : today < start ? ApprovalDelegationStatuses.Upcoming
        : today > end ? ApprovalDelegationStatuses.Ended
        : ApprovalDelegationStatuses.Active;

    /// <summary>
    /// The delegations <paramref name="delegateUserId"/> holds on <paramref name="today"/>: not revoked,
    /// in range, and both people still active.
    /// </summary>
    public static async Task<List<ActiveApprovalDelegation>> ActiveForDelegateAsync(
        AppDbContext db, int delegateUserId, DateOnly today, CancellationToken ct) =>
        await db.ApprovalDelegations.AsNoTracking()
            .Where(item => item.DelegateUserId == delegateUserId && item.RevokedAt == null
                && item.StartDate <= today && item.EndDate >= today
                && item.DelegatorUser.IsActive && item.DelegateUser.IsActive)
            .OrderBy(item => item.Id)
            .Select(item => new ActiveApprovalDelegation(item.Id, item.DelegatorUserId,
                item.DelegatorUser.FullName ?? item.DelegatorUser.Email, item.Sources))
            .ToListAsync(ct);

    /// <summary>The delegates who may decide <paramref name="delegatorUserId"/>'s approvals today: not revoked, dates in range, both people active.</summary>
    public static async Task<List<ActiveDelegateOf>> ActiveForDelegatorAsync(
        AppDbContext db, int delegatorUserId, DateOnly today, CancellationToken ct) =>
        await db.ApprovalDelegations.AsNoTracking()
            .Where(item => item.DelegatorUserId == delegatorUserId && item.RevokedAt == null
                && item.StartDate <= today && item.EndDate >= today
                && item.DelegatorUser.IsActive && item.DelegateUser.IsActive)
            .OrderBy(item => item.Id)
            .Select(item => new ActiveDelegateOf(item.Id, item.DelegateUserId, item.Sources))
            .ToListAsync(ct);
}

/// <summary>
/// Marks an endpoint that decides a record of <see cref="Source"/>. A delegate may reach such an
/// endpoint in a project of the person they decide for; see <c>ProjectAccessService</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class DelegableDecisionAttribute(string source) : Attribute
{
    public string Source { get; } = source;
}

/// <summary>The decide actions an on-behalf record names, which the history shows ("duyệt", "từ chối", ...).</summary>
public static class ApprovalDelegationActions
{
    public const string Approve = "approve";
    public const string Reject = "reject";
    public const string Return = "return";
    public const string Confirm = "confirm";
    // The steps a delegate takes on a complaint ticket (#748).
    public const string Resolve = "resolve";
    public const string Close = "close";
    public const string Reopen = "reopen";
    public const string Upload = "upload";

    public static string Of(bool approved) => approved ? Approve : Reject;

    /// <summary>For requests that name the decision as text ("Approve" or "Reject").</summary>
    public static string Of(string? decision) =>
        Of(string.Equals(decision?.Trim(), "Approve", StringComparison.OrdinalIgnoreCase));
}
