using NihomeBackend.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>
/// Internal contract review (NICON feedback rows 8–9): Draft → UnderReview → Approved.
/// The chain is the people tagged by name, then the "contracts / sign" workflow in
/// Cấu hình → Luồng duyệt, decided one step at a time with the quote chain mechanism.
/// A purchase contract (Downstream) follows the approval matrix instead (PRD v2 section 4, QT-09 step 3,
/// spec 002 FR-024): Trưởng bộ phận Cung ứng checks, then PM approves when the value is within limit A and
/// Ban Giám đốc when it is above or A is blank. Only the current step's reviewer advances it; the author never reviews.
/// </summary>
public sealed class ContractReviewService(AppDbContext db, IPermissionService permissions,
    IContractService contracts, INotificationService notifications, ApprovalEmailService emails,
    IHttpContextAccessor httpContext, ILogger<ContractReviewService> logger, IContractBoqCeilingService ceilings,
    IAuditLogger? audit = null)
{
    public const string Module = "contracts";
    private const string ReviewRequested = "contract.review-requested";
    public const string Action = "sign";
    public const string PurchaseWithinLimitAction = "purchase-within-limit";
    public const string PurchaseOverLimitAction = "purchase-over-limit";
    private const string TaggedStepName = "Review nội bộ";
    public static readonly string[] ReviewPermissions = ["crm.contracts.view"];

    /// <summary>Used when ADMIN has not configured the purchase workflow: procurement checks, then project or board approval by limit A.</summary>
    private static IReadOnlyList<QuoteWorkflowStep> DefaultPurchaseSteps(bool overLimit) =>
    [
        new(1, "Trưởng bộ phận Cung ứng kiểm tra", DefaultApproverRules.ProcurementHead.Key, 24),
        overLimit
            ? new(2, "Ban Giám đốc duyệt", DefaultApproverRules.Board.Key, 48)
            : new(2, "Quản lý dự án duyệt", DefaultApproverRules.ProjectManager.Key, 48),
    ];

    /// <summary>Limit A is read when the contract is sent, so a later change of the limit does not move a sent contract.</summary>
    private async Task<IReadOnlyList<QuoteWorkflowStep>> WorkflowStepsAsync(Contract contract, CancellationToken ct)
    {
        if (contract.Direction == ContractDirection.Upstream)
            return await QuoteApprovalChain.ConfiguredAsync(db, Module, Action, ct);
        var settings = await db.SiteSettings.AsNoTracking()
            .Select(s => new { s.ProcurementApprovalLimit, s.UsdVndRate }).FirstOrDefaultAsync(ct);
        var valueInVnd = MoneyDisplay.Convert(contract.Value, contract.Currency, "VND", settings?.UsdVndRate ?? 0);
        var overLimit = ApprovalDecisionRules.RequiresBoardApproval(valueInVnd, settings?.ProcurementApprovalLimit);
        var configured = await QuoteApprovalChain.ConfiguredAsync(db, Module,
            overLimit ? PurchaseOverLimitAction : PurchaseWithinLimitAction, ct);
        return configured.Count > 0 ? configured : DefaultPurchaseSteps(overLimit);
    }

    public async Task<ContractReviewChainResponse> ChainAsync(int contractId, int callerId, CancellationToken ct)
    {
        var contract = await db.Contracts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contractId, ct);
        var ownerId = contract?.OwnerUserId;
        int[] excluded = ownerId is int owner ? [callerId, owner] : [callerId];
        var steps = await QuoteApprovalChain.WithCandidatesAsync(db, permissions,
            contract is null ? [] : await WorkflowStepsAsync(contract, ct), excluded, ReviewPermissions, ct);
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && !excluded.Contains(u.Id) && u.RoleEntity != null && u.RoleEntity.IsActive)
            .Select(u => new { u.Id, u.FullName, u.Email, u.RoleEntity!.Name, u.RoleEntity.LabelKey })
            .ToListAsync(ct);
        var permitted = await permissions.FilterByRolePermissionsAsync(users.Select(u => u.Id).ToList(),
            ReviewPermissions, ct);
        var reviewers = users.Where(u => permitted.Contains(u.Id)).OrderBy(u => u.FullName ?? u.Email)
            .Select(u => new QuoteApprovalCandidateResponse(u.Id, u.FullName ?? u.Email, u.Email, u.Name,
                u.LabelKey, null, null)).ToList();
        return new ContractReviewChainResponse(steps, reviewers);
    }

    public async Task<ContractResponse?> SubmitAsync(int id, SubmitContractReviewRequest req, int callerId,
        bool canSeeAll, CancellationToken ct, bool downstreamOnly = false)
    {
        var current = await db.Contracts.AsNoTracking()
            .Where(contract => contract.Id == id && (canSeeAll || contract.OwnerUserId == callerId) &&
                (!downstreamOnly || contract.Direction == ContractDirection.Downstream && contract.OwnerUserId == callerId))
            .Select(contract => new { contract.OperationalProjectId })
            .SingleOrDefaultAsync(ct);
        if (current is null) return null;
        await using var transaction = current.OperationalProjectId is int projectId
            ? await ProjectMutationLock.BeginAsync(db, projectId, ct)
            : null;
        var entity = await db.Contracts.SingleOrDefaultAsync(contract => contract.Id == id, ct);
        if (entity is null || !canSeeAll && entity.OwnerUserId != callerId) return null;
        if (downstreamOnly && !ContractDraftAccess.CanManage(entity, callerId)) return null;
        if (entity.OperationalProjectId != current.OperationalProjectId)
            throw ContractService.ContractProjectChanged();
        CrmConcurrency.Apply(db, entity, req.RowVersion);
        if (entity.Status != ContractStatus.Draft)
            throw new ContractValidationException("Chỉ gửi xem xét Hợp đồng đang Nháp.", "CONTRACT_REVIEW_NOT_DRAFT");
        if (entity.Type == ContractType.Unclassified)
            throw new ContractValidationException("Vui lòng phân loại Hợp đồng trước khi chuyển trạng thái.");

        await ContractService.EnsureCustomerReadyAsync(db, entity.CustomerId, "Chưa gửi xem xét được Hợp đồng",
            "gửi lại", ct);
        await ContractService.EnsureVendorApprovedAsync(db, entity, ct);
        var ceiling = await ceilings.CheckForSubmitAsync(entity, ct);
        if (ceiling is { Blocks: true })
            throw new ContractValidationException(
                $"Hợp đồng có {ceiling.Violations.Count} dòng vượt mức trần BOQ (mã hạng mục: " +
                $"{ContractBoqCeilingService.ItemCodesPreview(ceiling.Violations)}). " +
                "Sửa các dòng về trong mức trần rồi gửi lại. Hợp đồng tạo từ trao thầu RFQ không sửa được dòng: hãy hủy hợp đồng rồi trao thầu lại.",
                ContractBoqCeilingService.ExceededCode);
        var chain = await ChainAsync(id, callerId, ct);
        var steps = new List<QuoteApprovalStep>();
        foreach (var reviewerId in req.ReviewerUserIds)
        {
            var person = chain.Reviewers.FirstOrDefault(r => r.Id == reviewerId)
                ?? throw new ContractValidationException(
                    "Người được tag review phải đang hoạt động, có quyền xem hợp đồng và khác người gửi, người phụ trách.",
                    "CONTRACT_REVIEW_INVALID_REVIEWER");
            steps.Add(new QuoteApprovalStep(steps.Count + 1, TaggedStepName, "", 24, person.Id, person.Name,
                null, null));
        }
        var picks = new Queue<int>(req.ApproverUserIds);
        for (var index = 0; index < chain.Steps.Count; index++)
        {
            var step = chain.Steps[index];
            if (!picks.TryDequeue(out var chosen) || step.Candidates.FirstOrDefault(c => c.Id == chosen) is not { } approver)
                throw new ContractValidationException(
                    $"Bước {step.Name} cần một người duyệt đang hoạt động, có quyền duyệt bước đó và khác người gửi.",
                    "CONTRACT_REVIEW_STEP_UNCHOSEN", new { stepName = step.Name });
            steps.Add(new QuoteApprovalStep(step.Order, step.Name, step.RuleKey, step.SlaHours, approver.Id,
                approver.Name, null, null));
        }
        if (steps.Count == 0)
            throw new ContractValidationException(
                "Chọn ít nhất một người review, hoặc nhờ quản trị bật luồng \"Ký hợp đồng\" trong Cấu hình → Luồng duyệt.",
                "CONTRACT_REVIEW_EMPTY");
        if (steps.GroupBy(s => s.ApproverUserId).Any(g => g.Count() > 1))
            throw new ContractValidationException("Mỗi người chỉ duyệt một bước. Chọn người khác cho các bước còn lại.",
                "CONTRACT_REVIEW_PERSON_TWICE");

        await EnsureEmailsAsync(steps.Select(s => s.ApproverUserId), ct);
        steps[0] = steps[0] with { StartedAt = DateTime.UtcNow };
        entity.ReviewStepsJson = QuoteApprovalChain.Write(steps);
        entity.ReviewStepIndex = 0;
        entity.ReviewSubmittedByUserId = callerId;
        entity.Status = ContractStatus.UnderReview;
        ContractBoqCeilingService.Record(entity, ceiling);
        Touch(entity, callerId);
        await EnqueueRequestAsync(entity, steps[0].ApproverUserId, callerId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await NotifyAsync(steps[0].ApproverUserId, "contract.review-requested", entity, null);
        return await contracts.GetAsync(id, callerId, canSeeAll: true, ct);
    }

    /// <summary>The current reviewer approves: the next step starts, or the last one approves the contract.</summary>
    public async Task<ContractResponse?> ApproveAsync(int id, ContractReviewDecisionRequest req, int callerId,
        CancellationToken ct, int? actedByUserId = null)
    {
        var (entity, steps, index) = await CurrentStepAsync(id, req.RowVersion, callerId, ct);
        if (entity is null) return null;
        // The next approver must be reachable by email before this step is decided (FR-042).
        if (index < steps.Count - 1) await EnsureEmailsAsync([steps[index + 1].ApproverUserId], ct);
        var now = DateTime.UtcNow;
        steps[index] = steps[index] with { DecidedAt = now };
        var last = index == steps.Count - 1;
        if (!last) steps[index + 1] = steps[index + 1] with { StartedAt = now };
        entity.ReviewStepsJson = QuoteApprovalChain.Write(steps);
        entity.ReviewStepIndex = last ? null : index + 1;
        if (last) entity.Status = ContractStatus.Approved;
        Touch(entity, callerId);
        if (last)
            await EnqueueResultAsync("contract.review-approved", entity, callerId, actedByUserId, null, ct);
        else
            await EnqueueRequestAsync(entity, steps[index + 1].ApproverUserId, entity.ReviewSubmittedByUserId ?? callerId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (last)
            await NotifyAsync(entity.ReviewSubmittedByUserId, "contract.review-approved", entity, null);
        else
            await NotifyAsync(steps[index + 1].ApproverUserId, "contract.review-requested", entity, null);
        return await contracts.GetAsync(id, callerId, canSeeAll: true, ct);
    }

    /// <summary>The current reviewer sends the contract back to Draft with a reason; the chain ends.</summary>
    public async Task<ContractResponse?> RejectAsync(int id, ContractReviewDecisionRequest req, int callerId,
        CancellationToken ct, int? actedByUserId = null)
    {
        var reason = req.Note?.Trim();
        if (string.IsNullOrEmpty(reason))
            throw new ContractValidationException("Nhập lý do trả lại để người soạn biết cần sửa gì.",
                "CONTRACT_REVIEW_REASON_REQUIRED");
        var (entity, _, _) = await CurrentStepAsync(id, req.RowVersion, callerId, ct);
        if (entity is null) return null;
        var submitter = entity.ReviewSubmittedByUserId;
        await EnqueueResultAsync("contract.review-rejected", entity, callerId, actedByUserId, reason, ct);
        var dropped = ContractBoqCeilingService.DroppedRecordEvent(entity);
        ClearReview(entity);
        entity.Status = ContractStatus.Draft;
        Touch(entity, callerId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (dropped is not null) audit?.Log(dropped);
        await NotifyAsync(submitter, "contract.review-rejected", entity, reason);
        return await contracts.GetAsync(id, callerId, canSeeAll: true, ct);
    }

    public static void ClearReview(Contract entity)
    {
        entity.ReviewStepsJson = null;
        entity.ReviewStepIndex = null;
        entity.ReviewSubmittedByUserId = null;
        ContractBoqCeilingService.ClearRecord(entity);
    }

    /// <summary>Whether the user is anywhere in the contract's review chain, so they may read it.</summary>
    public static bool InChain(string? stepsJson, int userId) =>
        QuoteApprovalChain.Read(stepsJson).Any(step => step.ApproverUserId == userId);

    private async Task<(Contract? Entity, List<QuoteApprovalStep> Steps, int Index)> CurrentStepAsync(int id,
        string? rowVersion, int callerId, CancellationToken ct)
    {
        var entity = await db.Contracts.FindAsync([id], ct);
        if (entity is null || !InChain(entity.ReviewStepsJson, callerId)) return (null, [], 0);
        CrmConcurrency.Apply(db, entity, rowVersion);
        var steps = QuoteApprovalChain.Read(entity.ReviewStepsJson);
        var turn = ApprovalDecisionRules.ContractReviewTurnOf(entity.Status == ContractStatus.UnderReview,
            entity.ReviewStepIndex, steps, entity.ReviewSubmittedByUserId, entity.OwnerUserId, callerId);
        if (turn == ContractReviewTurn.NotPending)
            throw new ContractValidationException("Hợp đồng không còn chờ xem xét. Tải lại trang.",
                "CONTRACT_REVIEW_NOT_PENDING");
        if (turn == ContractReviewTurn.NotYourTurn)
            throw new ContractValidationException("Chưa đến lượt bạn: bước này đang chờ người khác xem xét.",
                "CONTRACT_REVIEW_NOT_YOUR_TURN");
        var index = entity.ReviewStepIndex!.Value;
        // The author never reviews their own contract, even if they joined the role later.
        if (turn == ContractReviewTurn.Author ||
            (await QuoteApprovalChain.CanDecideAsync(db, permissions, [(callerId, steps[index].RuleKey)],
                ReviewPermissions, ct)).Count == 0)
            throw new ContractValidationException(
                "Bạn không còn đủ điều kiện xem xét bước này (quyền duyệt hoặc quyền xem hợp đồng đã đổi).",
                "CONTRACT_REVIEW_NOT_ALLOWED");
        return (entity, steps, index);
    }

    private static void Touch(Contract entity, int callerId)
    {
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerId;
    }

    private async Task EnsureEmailsAsync(IEnumerable<int> approverIds, CancellationToken ct)
    {
        await emails.EnsureReachableAsync(ReviewRequested, approverIds, ct);
    }

    /// <summary>Adds the request rows to the context; the caller's save commits them with the step.</summary>
    private async Task EnqueueRequestAsync(Contract entity, int approverId, int submitterId, CancellationToken ct)
    {
        if (LinkOf(entity) is not { } link) return;
        var authors = new HashSet<int> { submitterId };
        if (entity.OwnerUserId is int owner) authors.Add(owner);
        await emails.EnqueueRequestAsync(ReviewRequested, "Contract", entity.Id, approverId, submitterId,
            authors, Values(entity, await NameAsync(submitterId, ct), null), link, ct);
    }

    private async Task EnqueueResultAsync(string code, Contract entity, int callerId, int? actedByUserId, string? reason,
        CancellationToken ct)
    {
        if (entity.ReviewSubmittedByUserId is not int submitter || LinkOf(entity) is not { } link) return;
        var deciders = new[] { callerId, actedByUserId ?? callerId }.Distinct().ToList();
        await emails.EnqueueResultAsync(code, "Contract", entity.Id, submitter, deciders,
            Values(entity, await NameAsync(actedByUserId ?? callerId, ct), reason), link, ct);
    }

    private static Dictionary<string, string> Values(Contract entity, string sender, string? reason) => new()
    {
        ["contractNumber"] = entity.ContractNumber,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };

    private async Task<string> NameAsync(int userId, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync(ct) ?? "";

    /// <summary>The absolute link of the record; without a request (no known address) no email is queued and the decision still saves.</summary>
    private string? LinkOf(Contract entity)
    {
        var origin = PublicOrigin.FromRequest(httpContext.HttpContext?.Request);
        if (origin is null)
            logger.LogWarning("Approval email skipped: operation=enqueue outcome=no-origin contractId={ContractId}", entity.Id);
        return origin is null ? null : $"{origin}/admin/contracts/{entity.Id}";
    }

    private async Task NotifyAsync(int? userId, string template, Contract entity, string? reason)
    {
        if (userId is not int recipient) return;
        try
        {
            await notifications.NotifyFromTemplateAsync(recipient, template,
                new Dictionary<string, string>
                {
                    ["contractNumber"] = entity.ContractNumber,
                    ["reason"] = reason ?? "",
                },
                "Contract", entity.Id, $"/admin/contracts/{entity.Id}");
        }
        catch (Exception ex)
        {
            // The decision is saved; a failed notice must not undo it.
            logger.LogWarning(ex, "Contract {ContractId} notification {Template} failed.", entity.Id, template);
        }
    }
}
