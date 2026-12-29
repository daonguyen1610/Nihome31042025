using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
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
        var site = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, [steps[0]], excluded,
            [$"{module}.view", $"{module}.site-check"], ct))[0];
        var final = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, [steps[1]], excluded,
            FinalPermissions(finalModule ?? module, overLimit), ct))[0];
        var eligible = await InProjectAsync(db, permissions, projectId, overLimit, final.Candidates.Select(x => x.Id), ct);
        return [
            site with { Candidates = site.Candidates.Where(x => x.Id == siteManager).ToList() },
            final with { Candidates = final.Candidates.Where(x => eligible.Contains(x.Id)).ToList() },
        ];
    }

    private static string[] FinalPermissions(string module, bool overLimit) => overLimit
        ? [$"{module}.view", $"{module}.approve", ApprovalDecisionRules.OverLimitPermission]
        : [$"{module}.view", $"{module}.approve"];

    private static async Task<HashSet<int>> InProjectAsync(AppDbContext db, IPermissionService permissions,
        int projectId, bool overLimit, IEnumerable<int> candidates, CancellationToken ct)
    {
        var manager = overLimit ? null : await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => x.ProjectManagerUserId).SingleOrDefaultAsync(ct);
        var access = new ProjectAccessService(db, permissions);
        var eligible = new HashSet<int>();
        foreach (var id in candidates.Where(id => overLimit || id == manager))
            if (await access.CanViewOperationalProjectAsync(id, projectId, ct))
                eligible.Add(id);
        return eligible;
    }

    public static Task<bool> CanViewMaterialRequestAsync(IPermissionService permissions, int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, MaterialModule + ".view", ct);

    public static async Task<List<int>> MaterialRequestDeciderIdsAsync(AppDbContext db, IPermissionService permissions,
        MaterialRequest request, CancellationToken ct, int? candidateId = null)
    {
        var steps = QuoteApprovalChain.Read(request.ApprovalStepsJson);
        if (request.ApprovalStepsJson is not null)
        {
            if (steps.Count != 2 || candidateId.HasValue && steps[1].ApproverUserId != candidateId) return [];
            var step = steps[1];
            return await MayDecideAsync(db, permissions, MaterialModule, request.OperationalProjectId,
                step.ApproverUserId, request.RequiresBoardApproval, step.RuleKey, [request.SiteRequesterUserId], ct)
                ? [step.ApproverUserId] : [];
        }

        // Legacy requests have no configured step to match. Keep the branch saved at submission.
        if (candidateId == request.SiteRequesterUserId) return [];
        List<int> candidates = candidateId is int id ? [id] : await db.Users.AsNoTracking()
            .Where(u => u.IsActive && u.Id != request.SiteRequesterUserId)
            .Select(u => u.Id).ToListAsync(ct);
        var holders = await permissions.FilterByRolePermissionsAsync(candidates,
            FinalPermissions(MaterialModule, request.RequiresBoardApproval), ct);
        var eligible = await InProjectAsync(db, permissions, request.OperationalProjectId, request.RequiresBoardApproval, holders, ct);
        // Within limit A the board may also decide these, in the PM's place.
        if (!request.RequiresBoardApproval)
        {
            var board = await permissions.FilterByRolePermissionsAsync(candidates, FinalPermissions(MaterialModule, true), ct);
            eligible.UnionWith(await InProjectAsync(db, permissions, request.OperationalProjectId, true, board, ct));
        }
        return eligible.ToList();
    }

    /// <summary>
    /// Whether the person picked for the spending step may still decide it: not an author, still the project's PM
    /// within limit A, and still within the stored step's rule, permissions and project scope.
    /// </summary>
    public static async Task<bool> MayDecideAsync(AppDbContext db, IPermissionService permissions,
        string module, int projectId, int userId, bool overLimit, string ruleKey, IReadOnlyCollection<int> excluded,
        CancellationToken ct)
    {
        if (excluded.Contains(userId)) return false;
        var codes = FinalPermissions(module, overLimit);
        // CanDecideAsync also drops inactive accounts and people without the permissions.
        return (await QuoteApprovalChain.CanDecideAsync(db, permissions, [(userId, ruleKey)], codes, ct)).Count > 0 &&
            (await InProjectAsync(db, permissions, projectId, overLimit, [userId], ct)).Count > 0;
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
