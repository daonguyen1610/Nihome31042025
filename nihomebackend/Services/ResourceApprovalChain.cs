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

    public static async Task<bool> MayDecideAsync(AppDbContext db, IPermissionService permissions,
        string module, int projectId, int userId, bool overLimit, CancellationToken ct) =>
        await db.Users.AsNoTracking().AnyAsync(x => x.Id == userId && x.IsActive, ct) &&
        await permissions.HasAsync(userId, $"{module}.view", ct) &&
        await permissions.HasAsync(userId, $"{module}.approve", ct) &&
        (!overLimit || await permissions.HasAsync(userId, ApprovalDecisionRules.OverLimitPermission, ct)) &&
        await new ProjectAccessService(db, permissions).CanViewOperationalProjectAsync(userId, projectId, ct);

    public static decimal Amount(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    public static List<QuoteApprovalStep> Pick(
        IReadOnlyList<QuoteApprovalChainStepResponse> steps, IReadOnlyList<int> picks, DateTime now)
    {
        if (picks.Count != 2 || picks[0] == picks[1])
            throw new ProcurementOperationException("Chọn hai người khác nhau cho bước kiểm tra hiện trường và bước duyệt chi.",
                "RESOURCE_APPROVAL_DISTINCT_APPROVERS_REQUIRED");

        var snapshot = new List<QuoteApprovalStep>(2);
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var approver = step.Candidates.SingleOrDefault(x => x.Id == picks[index]);
            if (approver is null)
                throw new ProcurementOperationException($"Chọn người đủ điều kiện cho bước {step.Name}.",
                    "RESOURCE_APPROVAL_CANDIDATE_REQUIRED", new { stepName = step.Name });
            snapshot.Add(new QuoteApprovalStep(step.Order, step.Name, step.RuleKey, step.SlaHours,
                approver.Id, approver.Name, index == 0 ? now : null, null));
        }
        return snapshot;
    }
}
