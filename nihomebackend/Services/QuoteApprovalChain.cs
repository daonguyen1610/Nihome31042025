using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>A step of the quote workflow as configured in /admin/workflows.</summary>
public sealed record QuoteWorkflowStep(int Order, string Name, string Permission, int SlaHours, bool EveryoneApproves);

/// <summary>
/// One decision in a quote's approval chain, fixed when the quote is sent for approval.
/// A step where every holder of the permission approves becomes one entry per person.
/// <c>Permission</c> keeps the JSON name of the role reference it replaced, so chains already in
/// progress stay readable; <c>RoleLabelKey</c> is the translation key of the step's permission.
/// </summary>
public sealed record QuoteApprovalStep(int Order, string Name,
    [property: JsonPropertyName("roleCode")] string Permission, string? RoleLabelKey,
    int SlaHours, int ApproverUserId, string ApproverName, DateTime? StartedAt, DateTime? DecidedAt,
    string? DepartmentLabelKey = null);

/// <summary>
/// The quote approval chain comes from the "quotes / approve" workflow. Without an active
/// workflow with steps, the sales check and then the board approval apply (NICON approval
/// matrix, 05/12/2026).
/// </summary>
public static class QuoteApprovalChain
{
    public const string Module = "quotes";
    public const string Action = "approve";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // shortcut: equals the seeded "quotes|approve" workflow (a test locks them), so an ADMIN edit never reaches here.
    private static readonly QuoteWorkflowStep[] Default =
    [
        new(1, "Phòng Kinh doanh kiểm tra", ApprovalPermissions.QuoteSalesCheck, 24, false),
        new(2, "Ban Giám đốc phê duyệt", ApprovalPermissions.QuoteBoard, 48, false),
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
            .Where(step => !string.IsNullOrWhiteSpace(step.ApproverPermission))
            .OrderBy(step => step.Order)
            // A step with co-approver permissions becomes one entry per permission, in order, under
            // the same step: each permission's person decides in turn before the chain moves on.
            .SelectMany(step => StepPermissions(step.ApproverPermission, step.AdditionalApproverPermissions)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(code => new QuoteWorkflowStep(step.Order, (step.Name ?? "").Trim(), code,
                    step.SlaHours, step.RequireAllApprovers)))
            .ToList();
    }

    /// <summary>A step's permission, then its co-approver permissions, trimmed, without blanks (repeats kept).</summary>
    public static List<string> StepPermissions(string? approverPermission, IEnumerable<string?>? additionalPermissions) =>
        new[] { approverPermission }.Concat(additionalPermissions ?? [])
            .Select(code => (code ?? "").Trim()).Where(code => code.Length > 0).ToList();

    /// <summary>
    /// Each step with the people who may decide it: active, holding the step's permission and every
    /// permission code, and not one of <paramref name="excludedUserIds"/> (the sender and the owner).
    /// Departments never filter the list. A step that names no known permission has nobody.
    /// </summary>
    public static async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> WithCandidatesAsync(AppDbContext db,
        IPermissionService permissions, IReadOnlyList<QuoteWorkflowStep> steps, IReadOnlyCollection<int> excludedUserIds,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && !excludedUserIds.Contains(u.Id))
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                RoleName = u.RoleEntity != null ? u.RoleEntity.Name : "",
                RoleLabelKey = u.RoleEntity != null ? u.RoleEntity.LabelKey : null,
                DepartmentId = u.Department != null && u.Department.IsActive ? u.DepartmentRoleGroupId : null,
                DepartmentLabelKey = u.Department != null && u.Department.IsActive ? u.Department.LabelKey : null,
            }).ToListAsync(ct);
        var canDecide = await CanDecideAsync(db, permissions, steps.Select(step => step.Permission)
            .Where(ApprovalPermissions.IsStepPermission).Distinct()
            .SelectMany(permission => users.Select(user => (user.Id, permission))).ToList(), permissionCodes, ct);
        return steps.Select(step =>
        {
            var people = users.Where(user => canDecide.Contains((user.Id, step.Permission)))
                .Select(user => new QuoteApprovalCandidateResponse(user.Id, user.FullName ?? user.Email,
                    user.Email, step.Permission, user.RoleName, user.RoleLabelKey,
                    user.DepartmentId, user.DepartmentLabelKey))
                .OrderBy(person => person.Name).ToList();
            return new QuoteApprovalChainStepResponse(step.Order, step.Name, step.Permission, step.Permission,
                ApprovalPermissions.LabelKey(step.Permission), step.SlaHours, step.EveryoneApproves, people, null);
        }).ToList();
    }

    /// <summary>
    /// Of the given approvers (each with the permission their step needs), those who can decide that
    /// step now: active and holding it and every permission code. An empty permission is a person
    /// tagged by name, and a chain sent before steps named a permission stored a role reference:
    /// both need only the permission codes.
    /// </summary>
    public static async Task<IReadOnlySet<(int UserId, string Permission)>> CanDecideAsync(AppDbContext db,
        IPermissionService permissions, IReadOnlyCollection<(int UserId, string Permission)> approvers,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct)
    {
        var result = new HashSet<(int UserId, string Permission)>();
        if (approvers.Count == 0) return result;
        var ids = approvers.Select(approver => approver.UserId).Distinct().ToList();
        var permitted = await permissions.FilterByRolePermissionsAsync(ids, permissionCodes, ct);
        foreach (var step in approvers.GroupBy(approver => approver.Permission))
        {
            var holders = step.Key.Length == 0 || ApprovalPermissions.IsLegacyRoleReference(step.Key)
                ? permitted
                : await permissions.FilterByRolePermissionAsync(ids, step.Key, ct);
            result.UnionWith(step.Where(approver =>
                permitted.Contains(approver.UserId) && holders.Contains(approver.UserId)));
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
        Read(stepsJson).Select((step, index) => new QuoteApprovalStepResponse(step.Order, step.Name, step.Permission,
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
    /// <summary>The permission of the step in progress; empty for a quote sent before chains existed.</summary>
    public static string CurrentPermission(string? stepsJson, int? stepIndex)
    {
        var steps = Read(stepsJson);
        return stepIndex is int index && index >= 0 && index < steps.Count ? steps[index].Permission : "";
    }
}
