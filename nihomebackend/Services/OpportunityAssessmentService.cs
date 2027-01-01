using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Cổng 1 (PH-01, M-01): the sales owner assesses an opportunity, the department head checks it and
/// BGĐ decides to go on (the opportunity passes) or to stop (it becomes Lost). Until it passes, an
/// opportunity at Prospecting or Qualification gets no quote, no move to Proposal and no contract.
/// The chain is the "opportunities / gate1" workflow in Cấu hình → Luồng duyệt, decided one step at a
/// time like the contract review. Only the current step's approver advances it; the sender and the
/// owner never approve.
/// </summary>
public sealed class OpportunityAssessmentService(AppDbContext db, IPermissionService permissions,
    IOpportunityService opportunities, INotificationService notifications, OpportunityAssessmentEmails approvalEmails,
    ILogger<OpportunityAssessmentService> logger)
{
    public const string Module = "opportunities";
    public const string Action = "gate1";
    public const string GateRequiredCode = "OPPORTUNITY_GATE1_REQUIRED";
    public const string GateRequiredMessage =
        "Cơ hội chưa qua Cổng 1. Hoàn tất phiếu đánh giá cơ hội và chờ Ban Giám đốc duyệt đi tiếp.";
    public const string IncompleteCode = "OPPORTUNITY_ASSESSMENT_INCOMPLETE";
    public const string SurveyRequiredCode = "OPPORTUNITY_ASSESSMENT_SURVEY_REQUIRED";
    public static readonly string[] ReviewPermissions = ["crm.opportunities.view"];

    /// <summary>The chain when no "opportunities / gate1" workflow is active: department head, then BGĐ.</summary>
    private static readonly QuoteWorkflowStep[] DefaultSteps =
    [
        new(1, "Trưởng bộ phận Kinh doanh kiểm tra", DefaultApproverRules.CrmHead.Key, 24),
        new(2, "Ban Giám đốc duyệt", DefaultApproverRules.Board.Key, 48),
    ];

    private static bool BeforeGate(OpportunityStage stage) =>
        stage is OpportunityStage.Prospecting or OpportunityStage.Qualification;

    /// <summary>
    /// The one gate check the three blocks (quote, move to Proposal, contract) call: an opportunity from
    /// Proposal on, or one that does not exist, passes; before that, and once Lost, it needs an Approved
    /// assessment (a stopped opportunity never passed the gate).
    /// </summary>
    public static async Task<bool> PassedAsync(AppDbContext db, int opportunityId, CancellationToken ct)
    {
        var stage = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => (OpportunityStage?)o.Stage).FirstOrDefaultAsync(ct);
        return stage is not OpportunityStage stageValue || PassesGate(stageValue, false) ||
            await db.OpportunityAssessments.AsNoTracking().AnyAsync(a =>
                a.OpportunityId == opportunityId && a.Status == OpportunityAssessmentStatus.Approved, ct);
    }

    internal static bool PassesGate(OpportunityStage stage, bool approved) =>
        approved || !(BeforeGate(stage) || stage is OpportunityStage.Lost);

    public async Task<OpportunityAssessmentResponse?> GetAsync(int opportunityId, int callerId, bool canSeeAll,
        CancellationToken ct)
    {
        var owner = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => new { o.OwnerUserId }).FirstOrDefaultAsync(ct);
        if (owner is null || !canSeeAll && owner.OwnerUserId != callerId) return null;
        return await ReadAsync(opportunityId, ct);
    }

    public async Task<OpportunityAssessmentChainResponse?> ChainAsync(int opportunityId, int callerId, bool canSeeAll,
        CancellationToken ct)
    {
        var owner = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => new { o.OwnerUserId }).FirstOrDefaultAsync(ct);
        if (owner is null || !canSeeAll && owner.OwnerUserId != callerId) return null;
        return new(await StepsWithCandidatesAsync(callerId, owner.OwnerUserId, ct));
    }

    /// <summary>Who prepares and sends the assessment: the opportunity owner, or a holder of view.all (heads, admins).</summary>
    public async Task<OpportunityAssessmentResponse?> SaveAsync(int opportunityId, SaveOpportunityAssessmentRequest req,
        int callerId, CancellationToken ct, bool canSeeAll = false)
    {
        var opportunity = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => new { o.OwnerUserId, o.ArchivedAt }).FirstOrDefaultAsync(ct);
        if (opportunity is null) return null;
        if (opportunity.OwnerUserId != callerId && !canSeeAll)
            throw new OpportunityOperationException(
                "Chỉ người phụ trách cơ hội hoặc người được xem mọi cơ hội được lập phiếu đánh giá.",
                "OPPORTUNITY_ASSESSMENT_OWNER_ONLY");
        RecordArchiving.EnsureActive(opportunity.ArchivedAt);
        var entity = await db.OpportunityAssessments.FirstOrDefaultAsync(a => a.OpportunityId == opportunityId, ct);
        if (entity is null)
        {
            entity = new OpportunityAssessment { OpportunityId = opportunityId };
            db.OpportunityAssessments.Add(entity);
        }
        else
        {
            CrmConcurrency.Apply(db, entity, req.RowVersion);
            if (entity.Status != OpportunityAssessmentStatus.Draft)
                throw new OpportunityOperationException("Phiếu đang chờ duyệt hoặc đã duyệt chỉ được xem.",
                    "OPPORTUNITY_ASSESSMENT_NOT_DRAFT");
        }
        foreach (var (risk, note) in new[]
        {
            (req.LegalRisk, req.LegalRiskNote), (req.CustomerFinanceRisk, req.CustomerFinanceRiskNote),
            (req.TechnicalRisk, req.TechnicalRiskNote), (req.CompanyCapacityRisk, req.CompanyCapacityRiskNote),
        })
            if (risk == AssessmentRisk.High && string.IsNullOrWhiteSpace(note))
                throw new OpportunityOperationException("Rủi ro mức Cao phải ghi chú lý do.",
                    "OPPORTUNITY_ASSESSMENT_NOTE_REQUIRED");

        entity.ExpectedContract = req.ExpectedContract;
        entity.CustomerRequirements = Trim(req.CustomerRequirements);
        entity.LegalRisk = req.LegalRisk;
        entity.LegalRiskNote = Trim(req.LegalRiskNote);
        entity.CustomerFinanceRisk = req.CustomerFinanceRisk;
        entity.CustomerFinanceRiskNote = Trim(req.CustomerFinanceRiskNote);
        entity.TechnicalRisk = req.TechnicalRisk;
        entity.TechnicalRiskNote = Trim(req.TechnicalRiskNote);
        entity.CompanyCapacityRisk = req.CompanyCapacityRisk;
        entity.CompanyCapacityRiskNote = Trim(req.CompanyCapacityRiskNote);
        Touch(entity, callerId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await ReadAsync(opportunityId, ct);
    }

    public async Task<OpportunityAssessmentResponse?> SubmitAsync(int opportunityId, SubmitOpportunityAssessmentRequest req,
        int callerId, CancellationToken ct, bool canSeeAll = false)
    {
        // Serializable: a survey this submit counts must not be archived before the commit (FR-048).
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var opportunity = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => new { o.OwnerUserId, o.Stage, o.ArchivedAt }).FirstOrDefaultAsync(ct);
        if (opportunity is null) return null;
        if (opportunity.OwnerUserId != callerId && !canSeeAll)
            throw new OpportunityOperationException(
                "Chỉ người phụ trách cơ hội hoặc người được xem mọi cơ hội được gửi duyệt phiếu đánh giá.",
                "OPPORTUNITY_ASSESSMENT_OWNER_ONLY");
        RecordArchiving.EnsureActive(opportunity.ArchivedAt);
        if (!BeforeGate(opportunity.Stage))
            throw new OpportunityOperationException("Cơ hội đã qua giai đoạn Khảo sát nên không cần duyệt Cổng 1.",
                "OPPORTUNITY_ASSESSMENT_NOT_NEEDED");
        var entity = await db.OpportunityAssessments.FirstOrDefaultAsync(a => a.OpportunityId == opportunityId, ct);
        if (entity is not null) CrmConcurrency.Apply(db, entity, req.RowVersion);
        if (entity is null || entity.Status != OpportunityAssessmentStatus.Draft)
            throw new OpportunityOperationException("Chỉ gửi duyệt phiếu đang Nháp. Lưu phiếu trước khi gửi.",
                "OPPORTUNITY_ASSESSMENT_NOT_DRAFT");
        if ((await ReadAsync(opportunityId, ct))!.Missing.Count > 0)
            throw new OpportunityOperationException("Phiếu còn thiếu mục. Bổ sung đủ rồi gửi lại.", IncompleteCode);

        var chain = await StepsWithCandidatesAsync(callerId, opportunity.OwnerUserId, ct);
        var steps = new List<QuoteApprovalStep>();
        var picks = new Queue<int>(req.ApproverUserIds);
        foreach (var step in chain)
        {
            if (!picks.TryDequeue(out var chosen) || step.Candidates.FirstOrDefault(c => c.Id == chosen) is not { } approver)
                throw new OpportunityOperationException(
                    "Mỗi bước của luồng Cổng 1 cần một người duyệt đang hoạt động, có quyền duyệt bước đó và khác người gửi.",
                    "OPPORTUNITY_ASSESSMENT_STEP_UNCHOSEN");
            steps.Add(new QuoteApprovalStep(step.Order, step.Name, step.RuleKey, step.SlaHours, approver.Id,
                approver.Name, null, null));
        }
        if (steps.GroupBy(s => s.ApproverUserId).Any(g => g.Count() > 1))
            throw new OpportunityOperationException("Mỗi người chỉ duyệt một bước. Chọn người khác cho các bước còn lại.",
                "OPPORTUNITY_ASSESSMENT_PERSON_TWICE");

        await approvalEmails.EnsureReachableAsync(steps.Select(s => s.ApproverUserId), ct);
        steps[0] = steps[0] with { StartedAt = DateTime.UtcNow };
        entity.StepsJson = QuoteApprovalChain.Write(steps);
        entity.StepIndex = 0;
        entity.SubmittedByUserId = callerId;
        entity.ReturnReason = null;
        entity.Status = OpportunityAssessmentStatus.PendingApproval;
        Touch(entity, callerId);
        await approvalEmails.EnqueueRequestAsync(opportunityId, steps[0].ApproverUserId, callerId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await NotifyAsync(steps[0].ApproverUserId, "opportunity.assessment-requested", opportunityId, null);
        return await ReadAsync(opportunityId, ct);
    }

    /// <summary>The current approver approves: the next step starts, or the last one lets the opportunity go on.</summary>
    public async Task<OpportunityAssessmentResponse?> ApproveAsync(int opportunityId,
        OpportunityAssessmentDecisionRequest req, int callerId, CancellationToken ct, int? actedByUserId = null)
    {
        var (entity, steps, index) = await CurrentStepAsync(opportunityId, req.RowVersion, callerId, ct);
        if (entity is null) return null;
        // The next approver must be reachable by email before this step is decided (FR-042).
        if (index < steps.Count - 1) await approvalEmails.EnsureReachableAsync([steps[index + 1].ApproverUserId], ct);
        var now = DateTime.UtcNow;
        steps[index] = steps[index] with { DecidedAt = now };
        var last = index == steps.Count - 1;
        await using var transaction = last ? await RecordArchiving.BeginSerializableAsync(db, ct) : null;
        if (last)
        {
            if (!await db.Surveys.AnyAsync(s => s.LinkedOpportunityId == opportunityId &&
                    s.Status == SurveyStatus.Completed && s.ArchivedAt == null, ct))
                throw new OpportunityOperationException(
                    "Cổng 1 cần ít nhất một khảo sát đã hoàn thành và chưa lưu trữ. Hãy trả lại phiếu để bổ sung.",
                    SurveyRequiredCode);
            await IssueProjectCodeAsync(opportunityId, callerId, now, ct);
        }
        if (!last) steps[index + 1] = steps[index + 1] with { StartedAt = now };
        entity.StepsJson = QuoteApprovalChain.Write(steps);
        entity.StepIndex = last ? null : index + 1;
        if (last) entity.Status = OpportunityAssessmentStatus.Approved;
        Touch(entity, callerId);
        if (last)
            await approvalEmails.EnqueueResultAsync(OpportunityAssessmentEmails.Approved, opportunityId,
                entity.SubmittedByUserId, callerId, actedByUserId, null, ct);
        else
            await approvalEmails.EnqueueRequestAsync(opportunityId, steps[index + 1].ApproverUserId,
                entity.SubmittedByUserId ?? callerId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (last)
            await NotifyAsync(await OwnerOfAsync(opportunityId, ct), "opportunity.assessment-approved", opportunityId, null);
        else
            await NotifyAsync(steps[index + 1].ApproverUserId, "opportunity.assessment-requested", opportunityId, null);
        return await ReadAsync(opportunityId, ct);
    }

    /// <summary>Passing Cổng 1 turns the temporary project code into the real PJ code (NICON answer 1, 19/11/2026).</summary>
    private async Task IssueProjectCodeAsync(int opportunityId, int decidedByUserId, DateTime now, CancellationToken ct)
    {
        var projectId = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => o.OperationalProjectId).FirstOrDefaultAsync(ct);
        if (projectId is not int id) return;
        await OperationalProjectCodeAllocator.AcquireLockAsync(db, await DisplaySettings.YearAsync(db, ct), ct);
        await OperationalProjectCodeAllocator.IssueGateOneCodeAsync(db, id, decidedByUserId, ct);
    }

    /// <summary>The current approver sends the assessment back to Draft with a reason; the chain ends.</summary>
    public async Task<OpportunityAssessmentResponse?> ReturnAsync(int opportunityId,
        OpportunityAssessmentDecisionRequest req, int callerId, CancellationToken ct, int? actedByUserId = null)
    {
        var reason = req.Note?.Trim();
        var (entity, _, _) = await CurrentStepAsync(opportunityId, req.RowVersion, callerId, ct);
        if (entity is null) return null;
        if (string.IsNullOrEmpty(reason))
            throw new OpportunityOperationException("Nhập lý do trả lại để người phụ trách biết cần sửa gì.",
                "OPPORTUNITY_ASSESSMENT_REASON_REQUIRED");
        await approvalEmails.EnqueueResultAsync(OpportunityAssessmentEmails.Returned, opportunityId,
            entity.SubmittedByUserId, callerId, actedByUserId, reason, ct);
        entity.StepsJson = null;
        entity.StepIndex = null;
        entity.SubmittedByUserId = null;
        entity.ReturnReason = reason;
        entity.Status = OpportunityAssessmentStatus.Draft;
        Touch(entity, callerId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyAsync(await OwnerOfAsync(opportunityId, ct), "opportunity.assessment-returned", opportunityId, reason);
        return await ReadAsync(opportunityId, ct);
    }

    /// <summary>
    /// BGĐ (the last step) stops the pursuit: the assessment is Stopped and the opportunity becomes Lost
    /// with the lost reason and note, saved together. The owner is told by the stage-change notice.
    /// </summary>
    public async Task<OpportunityAssessmentResponse?> StopAsync(int opportunityId,
        OpportunityAssessmentDecisionRequest req, int callerId, CancellationToken ct, int? actedByUserId = null)
    {
        var note = req.Note?.Trim();
        var (entity, steps, index) = await CurrentStepAsync(opportunityId, req.RowVersion, callerId, ct);
        if (entity is null) return null;
        if (string.IsNullOrWhiteSpace(req.LostReasonCode) || string.IsNullOrEmpty(note))
            throw new OpportunityOperationException("Dừng cơ hội phải chọn lý do thua và ghi chú.",
                "OPPORTUNITY_ASSESSMENT_STOP_REASON_REQUIRED");
        if (index != steps.Count - 1)
            throw new OpportunityOperationException("Chỉ bước cuối (Ban Giám đốc) được Dừng cơ hội.",
                "OPPORTUNITY_ASSESSMENT_STOP_NOT_LAST");
        steps[index] = steps[index] with { DecidedAt = DateTime.UtcNow };
        entity.StepsJson = QuoteApprovalChain.Write(steps);
        entity.StepIndex = null;
        entity.Status = OpportunityAssessmentStatus.Stopped;
        Touch(entity, callerId);
        await approvalEmails.EnqueueResultAsync(OpportunityAssessmentEmails.Stopped, opportunityId,
            entity.SubmittedByUserId, callerId, actedByUserId, note, ct);
        // ChangeStageAsync saves the tracked assessment together with the stage change. An opportunity
        // that is already Lost returns early without saving, so save again (a no-op otherwise).
        await opportunities.ChangeStageAsync(opportunityId, new ChangeOpportunityStageRequest
        {
            TargetStage = OpportunityStage.Lost,
            LostReasonCode = req.LostReasonCode,
            LostNote = note,
        }, callerId, canManage: true, canSeeAll: true, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await ReadAsync(opportunityId, ct);
    }

    /// <summary>Whether the user is anywhere in the assessment's chain, so they may read the record.</summary>
    public static bool InChain(string? stepsJson, int userId) =>
        QuoteApprovalChain.Read(stepsJson).Any(step => step.ApproverUserId == userId);

    public async Task<bool> IsReviewerAsync(int opportunityId, int userId, CancellationToken ct) =>
        InChain(await db.OpportunityAssessments.AsNoTracking().Where(a => a.OpportunityId == opportunityId)
            .Select(a => a.StepsJson).FirstOrDefaultAsync(ct), userId);

    internal async Task<bool> CanReadAcrossOwnersAsync(
        int userId, int opportunityId, IProjectAccessService projectAccess, CancellationToken ct) =>
        await permissions.HasAsync(userId, "crm.opportunities.view.all", ct)
        || await IsReviewerAsync(opportunityId, userId, ct)
        || await projectAccess.ReachesDelegatedRecordAsync(userId, entry =>
            entry.Item.Source == PendingApprovalSources.OpportunityAssessment && entry.Key == opportunityId, ct);

    private async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> StepsWithCandidatesAsync(int callerId,
        int? ownerUserId, CancellationToken ct)
    {
        int[] excluded = ownerUserId is int owner ? [callerId, owner] : [callerId];
        var configured = await QuoteApprovalChain.ConfiguredAsync(db, Module, Action, ct);
        return await QuoteApprovalChain.WithCandidatesAsync(db, permissions, configured.Count > 0 ? configured : DefaultSteps,
            excluded, ReviewPermissions, ct);
    }

    private async Task<int?> OwnerOfAsync(int opportunityId, CancellationToken ct) =>
        await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => o.OwnerUserId).FirstOrDefaultAsync(ct);

    private async Task<(OpportunityAssessment? Entity, List<QuoteApprovalStep> Steps, int Index)> CurrentStepAsync(
        int opportunityId, string? rowVersion, int callerId, CancellationToken ct)
    {
        var entity = await db.OpportunityAssessments.FirstOrDefaultAsync(a => a.OpportunityId == opportunityId, ct);
        if (entity is null || !InChain(entity.StepsJson, callerId)) return (null, [], 0);
        RecordArchiving.EnsureActive(await db.Opportunities.Where(o => o.Id == opportunityId).Select(o => o.ArchivedAt)
            .FirstOrDefaultAsync(ct));
        CrmConcurrency.Apply(db, entity, rowVersion);
        var steps = QuoteApprovalChain.Read(entity.StepsJson);
        var turn = ApprovalDecisionRules.ContractReviewTurnOf(entity.Status == OpportunityAssessmentStatus.PendingApproval,
            entity.StepIndex, steps, entity.SubmittedByUserId, await OwnerOfAsync(opportunityId, ct), callerId);
        if (turn == ContractReviewTurn.NotPending)
            throw new OpportunityOperationException("Phiếu không còn chờ duyệt. Tải lại trang.",
                "OPPORTUNITY_ASSESSMENT_NOT_PENDING");
        if (turn == ContractReviewTurn.NotYourTurn)
            throw new OpportunityOperationException("Chưa đến lượt bạn: bước này đang chờ người khác duyệt.",
                "OPPORTUNITY_ASSESSMENT_NOT_YOUR_TURN");
        var index = entity.StepIndex!.Value;
        // The sender and the owner never approve, even if they joined the role later.
        if (turn == ContractReviewTurn.Author ||
            (await QuoteApprovalChain.CanDecideAsync(db, permissions, [(callerId, steps[index].RuleKey)],
                ReviewPermissions, ct)).Count == 0)
            throw new OpportunityOperationException(
                "Bạn không còn đủ điều kiện duyệt bước này (vai trò hoặc quyền xem cơ hội đã đổi).",
                "OPPORTUNITY_ASSESSMENT_NOT_ALLOWED");
        return (entity, steps, index);
    }

    private async Task<OpportunityAssessmentResponse?> ReadAsync(int opportunityId, CancellationToken ct)
    {
        var opportunity = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => new
            {
                o.Id,
                o.Stage,
                o.OwnerUserId,
                o.CustomerId,
                CustomerName = o.Customer.Name,
                Contacts = o.Customer.Contacts.Select(c => new { c.FullName, c.Phone, c.Email, c.IsPrimary }).ToList(),
                o.OperationalProjectId,
                ProjectCode = o.OperationalProject != null ? o.OperationalProject.Code : null,
                SiteAddress = o.OperationalProject != null ? o.OperationalProject.SiteAddress : null,
                SiteAreaM2 = o.OperationalProject != null ? o.OperationalProject.SiteAreaM2 : null,
            }).FirstOrDefaultAsync(ct);
        if (opportunity is null) return null;
        var row = await db.OpportunityAssessments.AsNoTracking().FirstOrDefaultAsync(a => a.OpportunityId == opportunityId, ct);
        var surveys = await db.Surveys.AsNoTracking().Where(s => s.LinkedOpportunityId == opportunityId)
            .OrderBy(s => s.SurveyDate).ThenBy(s => s.Id)
            .Select(s => new OpportunityAssessmentSurveyResponse(s.Id, s.Code, s.Status, s.SurveyDate, s.ArchivedAt != null))
            .ToListAsync(ct);
        static bool Reachable(string? phone, string? email) =>
            !string.IsNullOrWhiteSpace(phone) || !string.IsNullOrWhiteSpace(email);
        var contact = opportunity.Contacts.Where(c => Reachable(c.Phone, c.Email)).OrderByDescending(c => c.IsPrimary)
            .FirstOrDefault() ?? opportunity.Contacts.OrderByDescending(c => c.IsPrimary).FirstOrDefault();

        var response = new OpportunityAssessmentResponse
        {
            OpportunityId = opportunity.Id,
            OpportunityStage = opportunity.Stage,
            OwnerUserId = opportunity.OwnerUserId,
            CustomerId = opportunity.CustomerId,
            CustomerName = opportunity.CustomerName,
            ContactName = contact?.FullName,
            ContactPhone = contact?.Phone,
            ContactEmail = contact?.Email,
            OperationalProjectId = opportunity.OperationalProjectId,
            ProjectCode = opportunity.ProjectCode,
            SiteAddress = opportunity.SiteAddress,
            SiteAreaM2 = opportunity.SiteAreaM2,
            Surveys = surveys,
            ExpectedContract = row?.ExpectedContract,
            CustomerRequirements = row?.CustomerRequirements,
            LegalRisk = row?.LegalRisk,
            LegalRiskNote = row?.LegalRiskNote,
            CustomerFinanceRisk = row?.CustomerFinanceRisk,
            CustomerFinanceRiskNote = row?.CustomerFinanceRiskNote,
            TechnicalRisk = row?.TechnicalRisk,
            TechnicalRiskNote = row?.TechnicalRiskNote,
            CompanyCapacityRisk = row?.CompanyCapacityRisk,
            CompanyCapacityRiskNote = row?.CompanyCapacityRiskNote,
            Status = row?.Status ?? OpportunityAssessmentStatus.Draft,
            StepIndex = row?.StepIndex,
            SubmittedByUserId = row?.SubmittedByUserId,
            ReturnReason = row?.ReturnReason,
            RowVersion = row is null ? string.Empty : CrmConcurrency.Encode(row.RowVersion),
        };
        response.Steps = QuoteApprovalChain.MapSteps(row?.StepsJson, row?.Status == OpportunityAssessmentStatus.PendingApproval,
            row?.StepIndex);

        var customerLink = "/admin/customers";
        var projectLink = opportunity.OperationalProjectId is int projectId
            ? $"/admin/operational-projects/{projectId}"
            : $"/admin/operational-projects?create=1&customerId={opportunity.CustomerId}&returnOpportunity={opportunity.Id}&returnMode=link";
        if (!Reachable(contact?.Phone, contact?.Email))
            response.Missing.Add(new("CUSTOMER_CONTACT", customerLink));
        if (opportunity.OperationalProjectId is null)
            response.Missing.Add(new("PROJECT_MISSING", projectLink));
        else
        {
            if (string.IsNullOrWhiteSpace(opportunity.SiteAddress)) response.Missing.Add(new("PROJECT_ADDRESS", projectLink));
            if (opportunity.SiteAreaM2 is not > 0) response.Missing.Add(new("PROJECT_AREA", projectLink));
        }
        // An approved assessment keeps the survey it was judged on, archived or not (FR-048).
        var decided = row?.Status is OpportunityAssessmentStatus.Approved or OpportunityAssessmentStatus.Stopped;
        if (!surveys.Any(s => s.Status == SurveyStatus.Completed && (decided || !s.Archived)))
            response.Missing.Add(new("SURVEY_COMPLETED", "/admin/surveys"));
        if (row?.ExpectedContract is null) response.Missing.Add(new("EXPECTED_CONTRACT", null));
        if (string.IsNullOrWhiteSpace(row?.CustomerRequirements)) response.Missing.Add(new("CUSTOMER_REQUIREMENTS", null));
        if (row is null || row.LegalRisk is null || row.CustomerFinanceRisk is null || row.TechnicalRisk is null ||
            row.CompanyCapacityRisk is null)
            response.Missing.Add(new("RISKS", null));
        return response;
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Touch(OpportunityAssessment entity, int callerId)
    {
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerId;
    }

    private async Task NotifyAsync(int? userId, string template, int opportunityId, string? reason)
    {
        if (userId is not int recipient) return;
        try
        {
            var name = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
                .Select(o => o.Name).FirstOrDefaultAsync() ?? "";
            await notifications.NotifyFromTemplateAsync(recipient, template,
                new Dictionary<string, string>
                {
                    ["opportunityName"] = name,
                    ["reason"] = reason ?? "",
                },
                EntityTypes.Opportunity, opportunityId, $"/admin/opportunities/{opportunityId}");
        }
        catch (Exception ex)
        {
            // The decision is saved; a failed notice must not undo it.
            logger.LogWarning(ex, "Opportunity {OpportunityId} notification {Template} failed.", opportunityId, template);
        }
    }
}
