using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

internal static class ResourceApprovalChain
{
    public const string MaterialModule = "proc.material-requests";
    public const string ConstructionModule = "construction.resource-request";

    private static readonly JsonSerializerOptions HistoryJson = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<ResourceApprovalHistoryItem> History(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<ResourceApprovalHistoryItem>>(json, HistoryJson) ?? [];

    public static string Record(string? json, int actor, string state, string? reason, DateTime when,
        int? daysLeft = null, int? requiredDays = null) =>
        JsonSerializer.Serialize(History(json).Append(
            new ResourceApprovalHistoryItem(actor, state, reason, when, daysLeft, requiredDays)), HistoryJson);

    public static async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> CandidatesAsync(
        AppDbContext db, IPermissionService permissions, string module, int projectId,
        bool overLimit, IReadOnlyCollection<int> excluded, CancellationToken ct, string? finalModule = null)
    {
        var steps = await QuoteApprovalChain.ConfiguredAsync(db, module,
            overLimit ? "approve-over-limit" : "approve-within-limit", ct);
        if (steps.Count != 2)
            throw new ProcurementOperationException("Thiết lập luồng nguồn lực gồm bước kiểm tra và bước duyệt chi trong Cấu hình → Luồng duyệt.",
                "RESOURCE_APPROVAL_WORKFLOW_REQUIRED");

        var siteManager = await QaQcAcceptanceService.SiteManagerOfAsync(db, projectId, ct);
        var projectManager = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => x.ProjectManagerUserId).SingleAsync(ct);
        var site = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, [steps[0]], excluded,
            [$"{module}.view", $"{module}.site-check"], ct))[0];
        finalModule ??= module;
        var finalPermissions = overLimit
            ? new[] { $"{finalModule}.view", $"{finalModule}.approve", ApprovalDecisionRules.OverLimitPermission }
            : new[] { $"{finalModule}.view", $"{finalModule}.approve" };
        var final = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, [steps[1]], excluded,
            finalPermissions, ct))[0];
        var projectAccess = new ProjectAccessService(db, permissions);
        var finalCandidates = new List<QuoteApprovalCandidateResponse>();
        foreach (var candidate in final.Candidates.Where(x => overLimit || x.Id == projectManager))
        {
            if (await projectAccess.CanViewOperationalProjectAsync(candidate.Id, projectId, ct))
                finalCandidates.Add(candidate);
        }
        return [
            site with { Candidates = site.Candidates.Where(x => x.Id == siteManager).ToList() },
            final with { Candidates = finalCandidates },
        ];
    }

    /// <summary>
    /// Whether the person picked for the spending step may still decide it: not an author, still the project's PM
    /// within limit A, and still within the stored step's rule, permissions and project scope.
    /// </summary>
    public static async Task<bool> MayDecideAsync(AppDbContext db, IPermissionService permissions,
        string module, int projectId, int userId, bool overLimit, string ruleKey, IReadOnlyCollection<int> excluded,
        CancellationToken ct)
    {
        if (excluded.Contains(userId) || !overLimit && !await db.OperationalProjects.AsNoTracking()
                .AnyAsync(x => x.Id == projectId && x.ProjectManagerUserId == userId, ct))
            return false;
        string[] codes = overLimit
            ? [$"{module}.view", $"{module}.approve", ApprovalDecisionRules.OverLimitPermission]
            : [$"{module}.view", $"{module}.approve"];
        // CanDecideAsync also drops inactive accounts and people without the permissions.
        return (await QuoteApprovalChain.CanDecideAsync(db, permissions, [(userId, ruleKey)], codes, ct)).Count > 0 &&
            await new ProjectAccessService(db, permissions).CanViewOperationalProjectAsync(userId, projectId, ct);
    }

    /// <summary>Whether the person picked for the site check still meets the stored step's rule and permissions.</summary>
    public static async Task<bool> MaySiteCheckAsync(AppDbContext db, IPermissionService permissions,
        string module, int userId, string ruleKey, CancellationToken ct) =>
        (await QuoteApprovalChain.CanDecideAsync(db, permissions, [(userId, ruleKey)],
            [$"{module}.view", $"{module}.site-check"], ct)).Count > 0;

    public static decimal Amount(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    public static List<QuoteApprovalStep> Pick(
        IReadOnlyList<QuoteApprovalChainStepResponse> steps, IReadOnlyList<int> picks, DateTime now)
    {
        static ProcurementOperationException Unfilled(string stepName) => new(
            $"Bước {stepName} cần người đủ điều kiện. Kiểm tra phân công Chỉ huy trưởng hoặc Quản lý dự án theo bước và cấu hình Luồng duyệt.",
            "RESOURCE_APPROVAL_CANDIDATE_REQUIRED", new { stepName });

        if (steps.FirstOrDefault(x => x.Candidates.Count == 0) is { } empty) throw Unfilled(empty.Name);
        if (picks.Count != 2 || picks[0] == picks[1])
            throw new ProcurementOperationException("Chọn hai người khác nhau cho bước kiểm tra hiện trường và bước duyệt chi.",
                "RESOURCE_APPROVAL_DISTINCT_APPROVERS_REQUIRED");

        var snapshot = new List<QuoteApprovalStep>(2);
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var approver = step.Candidates.SingleOrDefault(x => x.Id == picks[index]);
            if (approver is null) throw Unfilled(step.Name);
            snapshot.Add(new QuoteApprovalStep(step.Order, step.Name, step.RuleKey, step.SlaHours,
                approver.Id, approver.Name, index == 0 ? now : null, null));
        }
        return snapshot;
    }
}
