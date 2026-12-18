using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>A step of the quote workflow as configured in /admin/workflows; <c>RuleKey</c> is its <see cref="ApproverRule.Key"/>.</summary>
public sealed record QuoteWorkflowStep(int Order, string Name, string RuleKey, int SlaHours);

/// <summary>
/// One decision in a quote's approval chain, fixed when the quote is sent for approval: the person
/// the submitter picked for the step. <c>RuleKey</c> is the step's <see cref="ApproverRule.Key"/>; its JSON name stays
/// "roleCode" so stored chains stay readable.
/// </summary>
public sealed record QuoteApprovalStep(int Order, string Name,
    [property: JsonPropertyName("roleCode")] string RuleKey,
    int SlaHours, int ApproverUserId, string ApproverName, DateTime? StartedAt, DateTime? DecidedAt);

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
        new(1, "Phòng Kinh doanh kiểm tra", DefaultApproverRules.CrmHead.Key, 24),
        new(2, "Ban Giám đốc phê duyệt", DefaultApproverRules.Board.Key, 48),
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
            .Select(step => (step, rule: new ApproverRule(step.ApproverRoles, step.ApproverRoleGroups)))
            .Where(item => !item.rule.IsEmpty)
            .OrderBy(item => item.step.Order)
            .Select(item => new QuoteWorkflowStep(item.step.Order, (item.step.Name ?? "").Trim(), item.rule.Key,
                item.step.SlaHours))
            .ToList();
    }

    /// <summary>
    /// Each step with the people who may decide it: active, in one of the step's roles or role
    /// groups, holding every permission code that opens the record, and not one of
    /// <paramref name="excludedUserIds"/> (the sender and the owner). Departments never filter the list.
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
        var userIds = users.Select(user => user.Id).ToList();
        var eligible = new Dictionary<string, IReadOnlySet<int>>();
        foreach (var key in steps.Select(step => step.RuleKey).Distinct())
            eligible[key] = await permissions.FilterByApproverRuleAsync(userIds,
                ApproverRule.FromKey(key) ?? ApproverRule.None, permissionCodes, ct);
        return steps.Select(step =>
        {
            var people = users.Where(user => eligible[step.RuleKey].Contains(user.Id))
                .Select(user => new QuoteApprovalCandidateResponse(user.Id, user.FullName ?? user.Email,
                    user.Email, user.RoleName, user.RoleLabelKey, user.DepartmentId, user.DepartmentLabelKey))
                .OrderBy(person => person.Name).ToList();
            return new QuoteApprovalChainStepResponse(step.Order, step.Name, step.RuleKey, step.SlaHours, people);
        }).ToList();
    }

    /// <summary>
    /// Of the given approvers (each with the rule key their step needs), those who can decide that
    /// step now: active, in the step's roles or role groups, and holding every permission code. An
    /// empty key is a person tagged by name, or a chain sent before steps named
    /// roles: it needs only the permission codes.
    /// </summary>
    public static async Task<IReadOnlySet<(int UserId, string RuleKey)>> CanDecideAsync(AppDbContext db,
        IPermissionService permissions, IReadOnlyCollection<(int UserId, string RuleKey)> approvers,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct)
    {
        var result = new HashSet<(int UserId, string RuleKey)>();
        if (approvers.Count == 0) return result;
        var ids = approvers.Select(approver => approver.UserId).Distinct().ToList();
        foreach (var step in approvers.GroupBy(approver => approver.RuleKey))
        {
            var holders = ApproverRule.FromKey(step.Key) is { } rule
                ? await permissions.FilterByApproverRuleAsync(ids, rule, permissionCodes, ct)
                : await permissions.FilterByRolePermissionsAsync(ids, permissionCodes, ct);
            result.UnionWith(step.Where(approver => holders.Contains(approver.UserId)));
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
        Read(stepsJson).Select((step, index) => new QuoteApprovalStepResponse(step.Order, step.Name,
            step.RuleKey, step.ApproverUserId, step.ApproverName,
            step.DecidedAt is not null ? "Approved" : waiting && index == currentIndex ? "Current" : "Waiting",
            step.DecidedAt, step.StartedAt?.AddHours(step.SlaHours))).ToList();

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

    /// <summary>The rule key of the step in progress; empty for a quote sent before chains existed.</summary>
    public static string CurrentRuleKey(string? stepsJson, int? stepIndex)
    {
        var steps = Read(stepsJson);
        return stepIndex is int index && index >= 0 && index < steps.Count ? steps[index].RuleKey : "";
    }
}
