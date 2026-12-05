using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>A step of the quote workflow as configured in /admin/workflows.</summary>
public sealed record QuoteWorkflowStep(int Order, string Name, string RoleCode, int SlaHours, bool EveryoneApproves);

/// <summary>
/// One decision in a quote's approval chain, fixed when the quote is sent for approval.
/// A step where everyone in the role approves becomes one entry per person.
/// </summary>
public sealed record QuoteApprovalStep(int Order, string Name, string RoleCode, string? RoleLabelKey,
    int SlaHours, int ApproverUserId, string ApproverName, DateTime? StartedAt, DateTime? DecidedAt,
    string? DepartmentLabelKey = null);

/// <summary>
/// The quote approval chain comes from the "quotes / approve" workflow. Without an active
/// workflow with steps, a member of Kinh doanh checks and BGĐ approves (NICON approval matrix,
/// 05/12/2026). A quote sent before chains existed keeps the Procurement Manager.
/// </summary>
public static class QuoteApprovalChain
{
    public const string Module = "quotes";
    public const string Action = "approve";
    public const string AnyMemberRoleLabelKey = "workflow.anyMemberRole";
    private const string AnyMemberRoleName = "Thành viên";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The head of Cung ứng (DEPT_HEAD of PROCUREMENT) approves a quote sent before approval chains existed.</summary>
    // Declared before Default: static fields initialise in textual order.
    public static readonly string DefaultApproverRole = RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Procurement);

    // shortcut: equals the seeded "quotes|approve" workflow (a test locks them), so an ADMIN edit never reaches here.
    private static readonly QuoteWorkflowStep[] Default =
    [
        new(1, "Phòng Kinh doanh kiểm tra", RoleReference.Format(RoleReference.AnyRole, RoleGroupCodes.Crm), 24, false),
        new(2, "Ban Giám đốc phê duyệt", RbacRoleCodes.BoardOfDirectors, 48, false),
    ];

    public static async Task<IReadOnlyList<QuoteWorkflowStep>> ConfiguredAsync(AppDbContext db, CancellationToken ct)
    {
        var configured = await ConfiguredAsync(db, Module, Action, ct);
        return configured.Count > 0 ? configured : Default;
    }

    /// <summary>
    /// The steps of an active workflow in Cấu hình → Luồng duyệt, in order; empty when the
    /// workflow is missing, inactive or has no usable step. Contract review reads "contracts / sign".
    /// </summary>
    public static async Task<IReadOnlyList<QuoteWorkflowStep>> ConfiguredAsync(AppDbContext db, string module,
        string action, CancellationToken ct)
    {
        var stepsJson = await db.WorkflowConfigs.AsNoTracking()
            .Where(w => w.Module == module && w.Action == action && w.IsActive)
            .Select(w => w.StepsJson).FirstOrDefaultAsync(ct);
        List<WorkflowStepResponse>? steps = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(stepsJson))
                steps = JsonSerializer.Deserialize<List<WorkflowStepResponse>>(stepsJson, Json);
        }
        catch (JsonException)
        {
            steps = null;
        }
        return (steps ?? [])
            .Where(step => !string.IsNullOrWhiteSpace(step.ApproverRoleCode))
            .OrderBy(step => step.Order)
            // A step with co-approver roles becomes one entry per role, in order, under the same
            // step: each role's person decides in turn before the chain moves on.
            .SelectMany(step => StepRoles(step.ApproverRoleCode, step.AdditionalApproverRoleCodes)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(code => new QuoteWorkflowStep(step.Order, (step.Name ?? "").Trim(), code,
                    step.SlaHours, step.RequireAllApprovers)))
            .ToList();
    }

    /// <summary>A step's role, then its co-approver roles, trimmed, without blanks (repeats kept).</summary>
    public static List<string> StepRoles(string? approverRoleCode, IEnumerable<string?>? additionalRoleCodes) =>
        new[] { approverRoleCode }.Concat(additionalRoleCodes ?? [])
            .Select(code => (code ?? "").Trim()).Where(code => code.Length > 0).ToList();

    /// <summary>
    /// Each step with the people who may decide it: active, in the step's active role, holding
    /// every permission code, and not one of <paramref name="excludedUserIds"/> (the sender and the owner).
    /// A step <c>*:CRM</c> takes every active member of that department, in any active role.
    /// </summary>
    public static async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> WithCandidatesAsync(AppDbContext db,
        IPermissionService permissions, IReadOnlyList<QuoteWorkflowStep> steps, IReadOnlyCollection<int> excludedUserIds,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct)
    {
        // A step names a role, or a department role with its department (DEPT_HEAD:PROCUREMENT),
        // or every member of a department (*:CRM).
        var references = steps.Select(step => RoleReference.Parse(step.RoleCode)).ToList();
        var codes = references.Select(reference => reference.RoleCode).Distinct().ToList();
        var anyRole = references.Any(reference => reference.IsAnyRole);
        var roles = await db.Roles.AsNoTracking().Where(r => r.IsActive && (anyRole || codes.Contains(r.Code)))
            .Select(r => new
            {
                r.Id,
                r.Code,
                r.Name,
                r.LabelKey,
                DepartmentId = r.RoleGroup != null && r.RoleGroup.IsActive ? r.RoleGroupId : null,
                DepartmentLabelKey = r.RoleGroup != null && r.RoleGroup.IsActive ? r.RoleGroup.LabelKey : null
            }).ToListAsync(ct);
        var departmentCodes = references.Select(reference => reference.DepartmentCode).OfType<string>().Distinct().ToList();
        var departmentLabels = await db.RoleGroups.AsNoTracking().Where(g => g.IsActive && departmentCodes.Contains(g.Code))
            .ToDictionaryAsync(g => g.Code, g => g.LabelKey, StringComparer.OrdinalIgnoreCase, ct);
        var roleIds = roles.Select(role => role.Id).ToList();
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && !excludedUserIds.Contains(u.Id) && u.RoleEntityId != null &&
                roleIds.Contains(u.RoleEntityId.Value))
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                RoleId = u.RoleEntityId!.Value,
                DepartmentId = u.Department != null && u.Department.IsActive ? u.DepartmentRoleGroupId : null,
                DepartmentCode = u.Department != null && u.Department.IsActive ? u.Department.Code : null,
                DepartmentLabelKey = u.Department != null && u.Department.IsActive ? u.Department.LabelKey : null,
            }).ToListAsync(ct);
        var roleOf = (RoleReference reference) => reference.IsAnyRole ? null :
            roles.FirstOrDefault(item => string.Equals(item.Code, reference.RoleCode, StringComparison.OrdinalIgnoreCase));
        var matches = steps.Distinct().SelectMany(step =>
        {
            var reference = RoleReference.Parse(step.RoleCode);
            if (reference.IsAnyRole)
                return users.Where(user => reference.Matches(reference.RoleCode, user.DepartmentCode))
                    .Select(user => (Step: step.RoleCode, Role: roles.First(item => item.Id == user.RoleId), User: user));
            var role = roleOf(reference);
            return role is null
                ? []
                : users.Where(user => user.RoleId == role.Id && reference.Matches(role.Code, user.DepartmentCode))
                    .Select(user => (Step: step.RoleCode, Role: role, User: user));
        }).ToList();
        var canDecide = await CanDecideAsync(db, permissions,
            matches.Select(match => (match.User.Id, match.Step)).Distinct().ToList(), permissionCodes, ct);
        return steps.Select(step =>
        {
            var reference = RoleReference.Parse(step.RoleCode);
            var role = roleOf(reference);
            var people = matches.Where(match => match.Step == step.RoleCode && canDecide.Contains((match.User.Id, step.RoleCode)))
                .Select(match => new QuoteApprovalCandidateResponse(match.User.Id, match.User.FullName ?? match.User.Email,
                    match.User.Email, step.RoleCode, match.Role.Name, match.Role.LabelKey,
                    match.Role.DepartmentId ?? match.User.DepartmentId, match.Role.DepartmentLabelKey ?? match.User.DepartmentLabelKey))
                .DistinctBy(person => person.Id)
                .OrderBy(person => person.Name).ToList();
            return new QuoteApprovalChainStepResponse(step.Order, step.Name, step.RoleCode,
                reference.IsAnyRole ? AnyMemberRoleName : role?.Name ?? step.RoleCode,
                reference.IsAnyRole ? AnyMemberRoleLabelKey : role?.LabelKey, step.SlaHours, step.EveryoneApproves, people,
                reference.DepartmentCode is { } department ? departmentLabels.GetValueOrDefault(department) : null);
        }).ToList();
    }

    /// <summary>
    /// Of the given approvers (each with the role their step needs), those who can decide that
    /// step now: active, in that active role, holding every permission code. An empty role code
    /// is a person tagged by name, who needs only to be active with the permissions.
    /// </summary>
    public static async Task<IReadOnlySet<(int UserId, string RoleCode)>> CanDecideAsync(AppDbContext db,
        IPermissionService permissions, IReadOnlyCollection<(int UserId, string RoleCode)> approvers,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct)
    {
        var result = new HashSet<(int UserId, string RoleCode)>();
        if (approvers.Count == 0) return result;
        var ids = approvers.Select(approver => approver.UserId).Distinct().ToList();
        var roles = await db.Users.AsNoTracking()
            .Where(user => ids.Contains(user.Id) && user.IsActive && user.RoleEntity != null && user.RoleEntity.IsActive)
            .Select(user => new
            {
                user.Id,
                user.RoleEntity!.Code,
                Department = user.Department != null && user.Department.IsActive ? user.Department.Code : null,
            }).ToListAsync(ct);
        var permitted = await permissions.FilterByRolePermissionsAsync(ids, permissionCodes, ct);
        foreach (var approver in approvers)
        {
            if (permitted.Contains(approver.UserId) &&
                roles.Any(role => role.Id == approver.UserId && (approver.RoleCode.Length == 0 ||
                    RoleReference.Parse(approver.RoleCode).Matches(role.Code, role.Department))))
                result.Add(approver);
        }
        return result;
    }

    public static List<QuoteApprovalStep> Read(string? stepsJson)
    {
        if (string.IsNullOrWhiteSpace(stepsJson)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<QuoteApprovalStep>>(stepsJson, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Each step with its state (Approved, Current or Waiting) and deadline.</summary>
    public static List<QuoteApprovalStepResponse> MapSteps(string? stepsJson, bool waiting, int? currentIndex) =>
        Read(stepsJson).Select((step, index) => new QuoteApprovalStepResponse(step.Order, step.Name, step.RoleCode,
            step.RoleLabelKey, step.ApproverUserId, step.ApproverName,
            step.DecidedAt is not null ? "Approved" : waiting && index == currentIndex ? "Current" : "Waiting",
            step.DecidedAt, step.StartedAt?.AddHours(step.SlaHours), DepartmentLabelKey: step.DepartmentLabelKey)).ToList();

    public static string Write(IEnumerable<QuoteApprovalStep> steps) => JsonSerializer.Serialize(steps, Json);

    /// <summary>
    /// Who may read a quote without permission to see every quote: its owner, its current
    /// approver, and everyone in its approval chain, before, at and after their turn
    /// (<see cref="QuoteChainApprover"/>). Changes stay with the owner.
    /// </summary>
    public static async Task<bool> CanReadAsync(AppDbContext db, int quoteId, int? ownerUserId,
        int? approverUserId, int userId, CancellationToken ct) =>
        ownerUserId == userId || approverUserId == userId ||
        await db.QuoteChainApprovers.AsNoTracking()
            .AnyAsync(item => item.QuoteId == quoteId && item.UserId == userId, ct);

    /// <summary>Records everyone in a chain just sent, replacing any earlier chain of the quote.</summary>
    public static async Task SetApproversAsync(AppDbContext db, Quote quote, IEnumerable<QuoteApprovalStep> steps,
        CancellationToken ct)
    {
        await ClearApproversAsync(db, quote.Id, ct);
        foreach (var userId in steps.Select(step => step.ApproverUserId).Distinct())
            db.QuoteChainApprovers.Add(new QuoteChainApprover { QuoteId = quote.Id, UserId = userId });
    }

    /// <summary>Stages removing a quote's chain members, saved with the change that ends the chain.</summary>
    public static async Task ClearApproversAsync(AppDbContext db, int quoteId, CancellationToken ct) =>
        db.QuoteChainApprovers.RemoveRange(
            await db.QuoteChainApprovers.Where(item => item.QuoteId == quoteId).ToListAsync(ct));

    /// <summary>The role that decides now: the current step's, or the Procurement Manager for a quote sent before chains.</summary>
    public static string CurrentRoleCode(string? stepsJson, int? stepIndex)
    {
        var steps = Read(stepsJson);
        return stepIndex is int index && index >= 0 && index < steps.Count
            ? steps[index].RoleCode
            : DefaultApproverRole;
    }
}
