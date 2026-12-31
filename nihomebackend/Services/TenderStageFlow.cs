using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Who approves finishing each tender stage comes from the "tenders / advance-stage" workflow in
/// Luồng duyệt: its steps, in order, are the stages Nhận thông tin, Lập kế hoạch đấu thầu,
/// Triển khai lập hồ sơ thầu and Đánh giá hồ sơ thầu. Kết quả ends with Mark Won/Lost, so it needs no
/// approval. Nộp thầu opens with Cổng 2: the "tenders / submit" workflow, Trưởng phòng Kinh doanh checks
/// and then Ban Giám đốc approves, and only then can the bid be submitted (BQT QT-00).
/// </summary>
public static class TenderStageFlow
{
    public const string Module = "tenders";
    public const string Action = "advance-stage";
    public const string SubmitAction = "submit";
    public const string GateTwoCheckLabel = "Cổng 2: Trưởng phòng Kinh doanh kiểm tra";
    public const string GateTwoApproveLabel = "Cổng 2: Ban Giám đốc phê duyệt";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public const string DeadlineRequiredCode = "TENDER_SUBMISSION_DEADLINE_REQUIRED";

    public static bool GateTwoChecklistLocked(Tender tender) =>
        tender.Status == TenderStatus.Preparing && AwaitsGateTwo(tender) &&
        (tender.StageApproverUserId.HasValue || tender.GateTwoCheckedAt.HasValue);

    public static bool IsAuthor(Tender tender, int userId) =>
        tender.CreatedByUserId == userId ||
        ApprovalDecisionRules.IsTenderStageAuthor(tender.StageRequestedByUserId, tender.PreparerUserId, userId);

    public static bool NeedsApproval(TenderStage stage) => stage <= TenderStage.Submission;

    /// <summary>Cổng 2 is waiting: the tender is at Nộp thầu and Ban Giám đốc has not approved yet.</summary>
    public static bool AwaitsGateTwo(Tender tender) =>
        tender.Stage == TenderStage.Submission && tender.GateTwoApprovedAt is null;

    /// <summary>
    /// The rule key of the step that approves finishing <paramref name="stage"/>, or null when Luồng duyệt has no active step for it.
    /// At Nộp thầu this is Cổng 2: the first step of "tenders / submit" until <paramref name="gateTwoChecked"/>, then the second.
    /// </summary>
    public static async Task<string?> ApproverRuleKeyAsync(AppDbContext db, TenderStage stage, bool gateTwoChecked, CancellationToken ct)
    {
        if (!NeedsApproval(stage)) return null;
        var gateTwo = stage == TenderStage.Submission;
        var action = gateTwo ? SubmitAction : Action;
        var stepsJson = await db.WorkflowConfigs.AsNoTracking()
            .Where(w => w.Module == Module && w.Action == action && w.IsActive)
            .Select(w => w.StepsJson).FirstOrDefaultAsync(ct);
        List<WorkflowStepResponse>? steps;
        try
        {
            steps = string.IsNullOrWhiteSpace(stepsJson)
                ? null
                : JsonSerializer.Deserialize<List<WorkflowStepResponse>>(stepsJson, Json);
        }
        catch (JsonException)
        {
            steps = null;
        }
        var index = gateTwo ? (gateTwoChecked ? 1 : 0) : (int)stage;
        var step = steps?.OrderBy(item => item.Order).ElementAtOrDefault(index);
        var rule = step is null ? ApproverRule.None : new ApproverRule(step.ApproverRoles, step.ApproverRoleGroups);
        return rule.IsEmpty ? null : rule.Key;
    }

    /// <summary>The step now waiting for approval: a stage, or at Nộp thầu the Cổng 2 check or approval.</summary>
    public static string StepLabel(Tender tender) => tender.Stage != TenderStage.Submission
        ? Label(tender.Stage)
        : tender.GateTwoCheckedAt is null ? GateTwoCheckLabel : GateTwoApproveLabel;

    /// <summary>Vietnamese stage names for notifications, which render in Vietnamese.</summary>
    public static string Label(TenderStage stage) => stage switch
    {
        TenderStage.Received => "Nhận thông tin",
        TenderStage.Planning => "Lập kế hoạch đấu thầu",
        TenderStage.Preparing => "Triển khai lập hồ sơ thầu",
        TenderStage.Evaluating => "Đánh giá hồ sơ thầu",
        TenderStage.Submission => "Nộp thầu",
        _ => "Kết quả đấu thầu",
    };
}
