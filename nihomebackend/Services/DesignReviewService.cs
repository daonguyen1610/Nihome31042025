using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed class DesignReviewOperationException(
    string message, string code = "VALIDATION_FAILED", int status = 400, string? field = null, object? details = null)
    : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
    public string? Field { get; } = field;
    public object? Details { get; } = details;
}
public sealed record DesignReviewDocumentAccess(int OperationalProjectId, string Sha256);

public interface IDesignReviewService
{
    Task<IReadOnlyList<DesignReviewResponse>?> ListAsync(int projectId, int callerUserId, CancellationToken ct);
    Task<DesignReviewResponse> CreateAsync(int projectId, CreateDesignReviewRequest request, int callerUserId, CancellationToken ct);
    Task<DesignReviewResponse?> SubmitInternalAsync(int projectId, int reviewId, string rowVersion, int callerUserId, CancellationToken ct);
    Task<DesignReviewResponse?> AddCommentAsync(int projectId, int reviewId, AddDesignReviewCommentRequest request, int callerUserId, CancellationToken ct);
    Task<DesignReviewResponse?> ConsolidateAsync(int projectId, int reviewId, ConsolidateDesignReviewRequest request, int callerUserId, CancellationToken ct);
    Task<DesignReviewResponse?> SubmitClientAsync(int projectId, int reviewId, string rowVersion, int callerUserId, CancellationToken ct);
    Task<DesignReviewResponse?> ReturnInternallyAsync(int projectId, int reviewId, ReturnDesignReviewRequest request, int callerUserId, CancellationToken ct);
    Task<DesignReviewResponse?> RecordClientDecisionAsync(int projectId, int reviewId, RecordDesignClientDecisionRequest request, int callerUserId, CancellationToken ct);
    Task<DesignReviewDocumentAccess?> ResolveAccessibleDocumentAsync(int projectId, int reviewId, long documentId, int callerUserId, CancellationToken ct);
    Task<IReadOnlyList<DesignReviewRecipientResponse>> ListRecipientCandidatesAsync(int projectId, int callerUserId, CancellationToken ct);
    Task<CompleteDesignStagePreview?> PreviewStageAsync(int projectId, string? stage, int? optionId, int callerUserId, CancellationToken ct);
    Task<CompleteDesignStageResult?> CompleteStageAsync(int projectId, CompleteDesignStageRequest request, int callerUserId, CancellationToken ct);
}

public sealed partial class DesignReviewService(
    AppDbContext db,
    IConceptDossierService dossier,
    IProjectAccessService access,
    INotificationService notifications,
    ILogger<DesignReviewService> logger,
    IConceptOptionService conceptOptions,
    IBasicDesignDocService basicDesign,
    IPermissionService permissions,
    IDesignAcceptanceMilestoneService acceptanceMilestones,
    DesignReviewEmails? approvalEmails = null,
    IHttpContextAccessor? httpContext = null) : IDesignReviewService
{
    private const string RecipientPermissionModule = "design.reviews";

    public async Task<IReadOnlyList<DesignReviewRecipientResponse>> ListRecipientCandidatesAsync(
        int projectId, int callerUserId, CancellationToken ct)
    {
        await RequireTeamAsync(projectId, callerUserId, DesignProjectAction.Create, ct);
        return await db.Users.AsNoTracking()
            .Where(item => item.IsActive && item.Id != callerUserId &&
                item.RoleEntity != null && item.RoleEntity.IsActive && item.RoleEntity.RolePermissions.Any(grant =>
                    (grant.RoleGroupId == null || grant.RoleGroupId == item.DepartmentRoleGroupId) &&
                    grant.Permission.IsActive && grant.Permission.Module == RecipientPermissionModule && grant.Permission.Action == "receive"))
            .OrderBy(item => item.FullName).ThenBy(item => item.Email)
            .Select(item => new DesignReviewRecipientResponse
            {
                UserId = item.Id,
                Name = item.FullName ?? item.Email,
                Email = item.Email,
                RoleCode = item.RoleEntity!.Code,
                RoleName = item.RoleEntity.Name,
                RoleLabelKey = item.RoleEntity.LabelKey,
                DepartmentId = item.Department != null && item.Department.IsActive ? item.DepartmentRoleGroupId : null,
                DepartmentLabelKey = item.Department != null && item.Department.IsActive ? item.Department.LabelKey : null,
            }).ToListAsync(ct);
    }

    public async Task<DesignReviewDocumentAccess?> ResolveAccessibleDocumentAsync(
        int projectId, int reviewId, long documentId, int callerUserId, CancellationToken ct)
    {
        var canManage = await CanManageAsync(projectId, callerUserId, ct);
        return await db.DesignReviews.AsNoTracking()
            .Where(review => review.Id == reviewId && review.DesignProjectId == projectId &&
                review.DesignProject.OperationalProjectId != null &&
                review.Documents.Any(document => document.ProjectDocumentId == documentId) &&
                (canManage || review.Recipients.Any(recipient => recipient.UserId == callerUserId)))
            .Select(review => new DesignReviewDocumentAccess(review.DesignProject.OperationalProjectId!.Value,
                review.Documents.Where(document => document.ProjectDocumentId == documentId)
                    .Select(document => document.Sha256Snapshot).Single()))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<DesignReviewResponse>?> ListAsync(
        int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await CanViewProjectOrAssignedReviewAsync(projectId, callerUserId, ct)) return null;
        var canManage = await CanManageAsync(projectId, callerUserId, ct);
        var rows = await Query(projectId)
            .Where(item => canManage || item.Recipients.Any(recipient => recipient.UserId == callerUserId))
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(item => Map(item, callerUserId, canManage)).ToList();
    }

    public async Task<DesignReviewResponse> CreateAsync(
        int projectId, CreateDesignReviewRequest request, int callerUserId, CancellationToken ct)
    {
        await using var projectTransaction = await LockDesignProjectAsync(projectId, ct);
        var conceptOptionId = request.ConceptRevisionId.HasValue
            ? await db.ConceptRevisions.AsNoTracking().Where(item => item.Id == request.ConceptRevisionId.Value)
                .Select(item => (int?)item.ConceptOptionId).SingleOrDefaultAsync(ct)
            : null;
        await using var transaction = conceptOptionId.HasValue
            ? await ConceptDossierTransaction.BeginAsync(db, conceptOptionId.Value, ct) : null;
        var project = await RequireTeamAsync(projectId, callerUserId, DesignProjectAction.Create, ct);
        if (!Enum.TryParse<DesignReviewStage>(request.Stage?.Trim(), true, out var stage) || !Enum.IsDefined(stage))
            throw new DesignReviewOperationException("Giai đoạn trình duyệt không hợp lệ.");
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length == 0) throw new DesignReviewOperationException("Tiêu đề hồ sơ trình là bắt buộc.");
        var departmentIds = request.RecipientDepartmentRoleGroupIds.Distinct().ToList();
        var documentIds = request.ProjectDocumentIds.Distinct().ToList();
        if (request.RecipientUserIds.Count == 0 && departmentIds.Count == 0)
            throw new DesignReviewOperationException("Phải chỉ định ít nhất một người nhận hoặc một phòng ban.");
        if (documentIds.Count == 0) throw new DesignReviewOperationException("Phải đính kèm ít nhất một tài liệu dự án.");
        var recipientIds = await ExpandRecipientsAsync(
            request.RecipientUserIds.Distinct().ToList(), departmentIds, callerUserId, ct);
        await ValidateRecipientsAsync(recipientIds, callerUserId, ct);
        var documents = await ValidateDocumentsAsync(project, stage, documentIds, ct);
        if (stage == DesignReviewStage.Concept)
        {
            if (!request.ConceptRevisionId.HasValue)
                throw new DesignReviewOperationException("Hồ sơ Concept phải chọn revision của một phương án.");
            var optionId = await db.ConceptRevisions.AsNoTracking()
                .Where(item => item.Id == request.ConceptRevisionId.Value)
                .Select(item => (int?)item.ConceptOptionId).SingleOrDefaultAsync(ct);
            if (!optionId.HasValue || documents.Any(item => item.SourceRecordId != optionId.Value))
                throw new DesignReviewOperationException("Hồ sơ trình chỉ được chứa một phương án Concept đúng revision.");
            await dossier.ValidateForReviewAsync(request.ConceptRevisionId.Value, documentIds, ct);
        }
        else if (request.ConceptRevisionId.HasValue)
            throw new DesignReviewOperationException("Revision Concept chỉ áp dụng cho giai đoạn Concept.");

        var revision = await db.DesignReviews
            .Where(item => item.DesignProjectId == projectId && item.Stage == stage)
            .Select(item => (int?)item.RevisionNumber).MaxAsync(ct) ?? 0;
        var now = DateTime.UtcNow;
        var review = new DesignReview
        {
            DesignProjectId = projectId,
            Stage = stage,
            ConceptRevisionId = request.ConceptRevisionId,
            RevisionNumber = revision + 1,
            Title = title,
            DesignManagerUserId = callerUserId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
            Recipients = recipientIds.Select(userId => new DesignReviewRecipient { UserId = userId }).ToList(),
            Documents = documents.Select(document => new DesignReviewDocument
            {
                ProjectDocumentId = document.Id,
                SourceEntityTypeSnapshot = document.SourceEntityType!,
                SourceRecordIdSnapshot = document.SourceRecordId!.Value,
                Sha256Snapshot = document.Sha256,
            }).ToList(),
        };
        db.DesignReviews.Add(review);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        return Map(await LoadAsync(projectId, review.Id, ct), callerUserId, true);
    }

    public async Task<DesignReviewResponse?> SubmitInternalAsync(
        int projectId, int reviewId, string rowVersion, int callerUserId, CancellationToken ct)
    {
        await using var projectTransaction = await LockDesignProjectAsync(projectId, ct);
        await using var transaction = await ConceptDossierTransaction.BeginForReviewAsync(db, projectId, reviewId, ct);
        var project = await RequireTeamAsync(projectId, callerUserId, DesignProjectAction.Update, ct);
        var review = await QueryTracked(projectId).SingleOrDefaultAsync(item => item.Id == reviewId, ct);
        if (review is null) return null;
        EnsureManager(review, project, callerUserId);
        if (review.Status != DesignReviewStatus.Draft)
            throw new DesignReviewOperationException("Chỉ hồ sơ nháp mới có thể trình nội bộ.");
        if (review.Recipients.Count == 0 || review.Documents.Count == 0)
            throw new DesignReviewOperationException("Hồ sơ trình phải có người nhận và tài liệu.");
        await EnsureEvidenceUnchangedAsync(review, ct);
        if (approvalEmails is not null)
            await approvalEmails.EnsureReachableAsync(review.Recipients.Select(item => item.UserId), ct);
        if (review.ConceptRevisionId.HasValue)
        {
            await dossier.ValidateForReviewAsync(review.ConceptRevisionId.Value,
                review.Documents.Select(item => item.ProjectDocumentId).ToArray(), ct);
            var revision = await db.ConceptRevisions.SingleAsync(item => item.Id == review.ConceptRevisionId.Value, ct);
            revision.FrozenAt = DateTime.UtcNow;
            var option = await db.ConceptOptions.SingleAsync(item => item.Id == revision.ConceptOptionId, ct);
            option.Status = ConceptOptionStatus.PendingInternalReview;
            option.UpdatedAt = DateTime.UtcNow;
            option.UpdatedByUserId = callerUserId;
        }
        ApplyVersion(review, rowVersion);
        review.Status = DesignReviewStatus.InternalReview;
        review.InternalSubmittedAt = DateTime.UtcNow;
        Touch(review, callerUserId);
        if (approvalEmails is not null) await approvalEmails.EnqueueRequestAsync(review, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        await NotifyAsync(review.Recipients.Select(item => item.UserId), "design-review.internal", review, ct);
        return Map(await LoadAsync(projectId, reviewId, ct), callerUserId, true);
    }

    public async Task<DesignReviewResponse?> AddCommentAsync(
        int projectId, int reviewId, AddDesignReviewCommentRequest request, int callerUserId, CancellationToken ct)
    {
        var review = await QueryTracked(projectId).SingleOrDefaultAsync(item => item.Id == reviewId, ct);
        if (review is null) return null;
        var canManage = await CanManageAsync(projectId, callerUserId, ct);
        var isRecipient = review.Recipients.Any(item => item.UserId == callerUserId);
        if (!canManage && !isRecipient) return null;
        EnsureDossierOpen(await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == projectId).Select(item => item.Status).SingleAsync(ct));
        if (review.Status != DesignReviewStatus.InternalReview)
            throw new DesignReviewOperationException("Chỉ bình luận được khi hồ sơ đang trình nội bộ.");
        var body = request.Body?.Trim() ?? string.Empty;
        if (body.Length == 0) throw new DesignReviewOperationException("Nội dung bình luận là bắt buộc.");
        if (request.ProjectDocumentId.HasValue &&
            !review.Documents.Any(document => document.ProjectDocumentId == request.ProjectDocumentId.Value))
            throw new DesignReviewOperationException("Tài liệu bình luận phải thuộc hồ sơ trình nội bộ này.");
        review.Comments.Add(new DesignReviewComment
        {
            AuthorUserId = callerUserId,
            Body = body,
            ProjectDocumentId = request.ProjectDocumentId,
        });
        Touch(review, callerUserId);
        await db.SaveChangesAsync(ct);
        return Map(await LoadAsync(projectId, reviewId, ct), callerUserId, canManage);
    }

    public async Task<DesignReviewResponse?> ConsolidateAsync(
        int projectId, int reviewId, ConsolidateDesignReviewRequest request, int callerUserId, CancellationToken ct)
    {
        await using var projectTransaction = await LockDesignProjectAsync(projectId, ct);
        var project = await RequireTeamAsync(projectId, callerUserId, DesignProjectAction.Update, ct);
        var review = await QueryTracked(projectId).SingleOrDefaultAsync(item => item.Id == reviewId, ct);
        if (review is null) return null;
        EnsureManager(review, project, callerUserId);
        if (review.Status != DesignReviewStatus.InternalReview)
            throw new DesignReviewOperationException("Chỉ tổng hợp được hồ sơ đang trình nội bộ.");
        var summary = request.InternalSummary?.Trim() ?? string.Empty;
        if (summary.Length == 0) throw new DesignReviewOperationException("Nội dung tổng hợp ý kiến là bắt buộc.");
        await EnsureEvidenceUnchangedAsync(review, ct);
        ApplyVersion(review, request.RowVersion!);
        review.InternalSummary = summary;
        review.Status = DesignReviewStatus.ReadyForClient;
        Touch(review, callerUserId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        return Map(await LoadAsync(projectId, reviewId, ct), callerUserId, true);
    }

    public async Task<DesignReviewResponse?> SubmitClientAsync(
        int projectId, int reviewId, string rowVersion, int callerUserId, CancellationToken ct)
    {
        await using var projectTransaction = await LockDesignProjectAsync(projectId, ct);
        await using var transaction = await ConceptDossierTransaction.BeginForReviewAsync(db, projectId, reviewId, ct);
        var project = await RequireTeamAsync(projectId, callerUserId, DesignProjectAction.Update, ct);
        var review = await QueryTracked(projectId).SingleOrDefaultAsync(item => item.Id == reviewId, ct);
        if (review is null) return null;
        EnsureManager(review, project, callerUserId);
        if (review.Status != DesignReviewStatus.ReadyForClient)
            throw new DesignReviewOperationException("Phải tổng hợp ý kiến nội bộ trước khi trình khách hàng.");
        await EnsureEvidenceUnchangedAsync(review, ct);
        if (review.ConceptRevisionId is { } revisionId)
        {
            var revision = await db.ConceptRevisions.AsNoTracking().SingleAsync(item => item.Id == revisionId, ct);
            if (await ConceptDossierService.HasUnansweredFeedbackAsync(db, revision.ConceptOptionId, revision.Number, ct))
                throw StageFeedbackOpen();
        }
        ApplyVersion(review, rowVersion);
        review.Status = DesignReviewStatus.SubmittedToClient;
        review.ClientSubmittedAt = DateTime.UtcNow;
        if (review.ConceptRevisionId.HasValue)
        {
            var option = await db.ConceptOptions.SingleAsync(item =>
                db.ConceptRevisions.Any(revision => revision.Id == review.ConceptRevisionId &&
                    revision.ConceptOptionId == item.Id), ct);
            option.Status = ConceptOptionStatus.PresentedToClient;
            option.PresentedAt = review.ClientSubmittedAt;
            option.UpdatedAt = DateTime.UtcNow;
            option.UpdatedByUserId = callerUserId;
        }
        Touch(review, callerUserId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        await NotifyAsync(review.Recipients.Select(item => item.UserId), "design-review.client-submitted", review, ct);
        return Map(await LoadAsync(projectId, reviewId, ct), callerUserId, true);
    }

    /// <summary>
    /// The dossier failed the internal round, before the client saw it. It keeps its record and comments;
    /// the fix is a new revision (NICON feedback v2, section 7).
    /// </summary>
    public async Task<DesignReviewResponse?> ReturnInternallyAsync(
        int projectId, int reviewId, ReturnDesignReviewRequest request, int callerUserId, CancellationToken ct)
    {
        await using var projectTransaction = await LockDesignProjectAsync(projectId, ct);
        await using var transaction = await ConceptDossierTransaction.BeginForReviewAsync(db, projectId, reviewId, ct);
        var project = await RequireTeamAsync(projectId, callerUserId, DesignProjectAction.Update, ct);
        var review = await QueryTracked(projectId).SingleOrDefaultAsync(item => item.Id == reviewId, ct);
        if (review is null) return null;
        EnsureManager(review, project, callerUserId);
        if (review.Status is not (DesignReviewStatus.InternalReview or DesignReviewStatus.ReadyForClient))
            throw new DesignReviewOperationException(
                "Chỉ trả lại được hồ sơ đang trình nội bộ và chưa gửi khách hàng.");
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0) throw new DesignReviewOperationException("Phải ghi lý do trả lại.");
        ApplyVersion(review, request.RowVersion!);
        review.Status = DesignReviewStatus.ReturnedInternally;
        review.InternalReturnReason = reason;
        review.InternalReturnedAt = DateTime.UtcNow;
        review.InternalReturnedByUserId = callerUserId;
        if (review.ConceptRevisionId.HasValue)
        {
            var optionId = await db.ConceptRevisions.AsNoTracking()
                .Where(item => item.Id == review.ConceptRevisionId.Value)
                .Select(item => item.ConceptOptionId).SingleAsync(ct);
            var option = await db.ConceptOptions.SingleAsync(item => item.Id == optionId, ct);
            // The submitted version stays frozen; the option is back in the designers' hands.
            if (option.Status == ConceptOptionStatus.PendingInternalReview)
            {
                option.Status = ConceptOptionStatus.Drafting;
                option.UpdatedAt = DateTime.UtcNow;
                option.UpdatedByUserId = callerUserId;
            }
        }
        Touch(review, callerUserId);
        if (approvalEmails is not null) await approvalEmails.EnqueueReturnedAsync(review, callerUserId, reason, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        await NotifyAsync(review.Recipients.Select(item => item.UserId), "design-review.internal-returned", review, ct);
        return Map(await LoadAsync(projectId, reviewId, ct), callerUserId, true);
    }

    public async Task<DesignReviewResponse?> RecordClientDecisionAsync(
        int projectId, int reviewId, RecordDesignClientDecisionRequest request, int callerUserId, CancellationToken ct)
    {
        await using var projectTransaction = await LockDesignProjectAsync(projectId, ct);
        await using var transaction = await ConceptDossierTransaction.BeginForReviewAsync(db, projectId, reviewId, ct);
        var project = await RequireTeamAsync(projectId, callerUserId, DesignProjectAction.Update, ct);
        var review = await QueryTracked(projectId).SingleOrDefaultAsync(item => item.Id == reviewId, ct);
        if (review is null) return null;
        EnsureManager(review, project, callerUserId);
        if (review.Status != DesignReviewStatus.SubmittedToClient)
            throw new DesignReviewOperationException("Chỉ ghi nhận quyết định khi hồ sơ đã trình khách hàng.");
        // A negative decision can close the historical review after a primary file was replaced.
        if (review.Stage == DesignReviewStage.Concept ||
            !Enum.TryParse<DesignReviewStatus>(request.Decision, true, out var decision) ||
            decision is not (DesignReviewStatus.ClientChangesRequested or DesignReviewStatus.Rejected))
            await EnsureEvidenceUnchangedAsync(review, ct);
        await ApplySigningDateAsync(request, ct);
        ApplyVersion(review, request.RowVersion!);
        var opened = await PersistDecisionAsync(review, project, request, callerUserId, ct);
        if (review.Status == DesignReviewStatus.ClientApproved)
            await AdvanceStageAsync(review, callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        await NotifyDecisionAsync(review, opened, ct);
        return Map(await LoadAsync(projectId, reviewId, ct), callerUserId, true);
    }

    private async Task<IReadOnlyList<OpenedDesignMilestone>> PersistDecisionAsync(
        DesignReview review, DesignProject project, RecordDesignClientDecisionRequest request,
        int callerUserId, CancellationToken ct)
    {
        if (!Enum.TryParse<DesignReviewStatus>(request.Decision, true, out var decision) ||
            decision is not (DesignReviewStatus.ClientApproved or DesignReviewStatus.ClientChangesRequested or DesignReviewStatus.Rejected))
            throw InvalidDecision("decision");
        var note = NullIfEmpty(request.Note);
        if (note?.Length > 4000)
            throw InvalidDecision(request is CompleteDesignStageRequest ? "reason" : "note");
        if (decision != DesignReviewStatus.ClientApproved)
            note = RequiredDecisionValue(note, 4000, request is CompleteDesignStageRequest ? "reason" : "note");
        if (decision == DesignReviewStatus.ClientApproved)
            await RecordClientAcceptanceAsync(review, project, request, ct);
        review.Status = decision;
        review.ClientDecisionNote = note;
        if (decision != DesignReviewStatus.ClientApproved)
        {
            review.ClientDecisionSpeaker = RequiredDecisionValue(request.ClientDecisionSpeaker, 200, "clientDecisionSpeaker");
            review.ClientDecisionChannel = RequiredDecisionValue(request.ClientDecisionChannel, 80, "clientDecisionChannel");
            if (!DateOnly.TryParseExact(request.ClientDecisionStatedOn, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var statedOn) ||
                statedOn > await DisplaySettings.TodayAsync(db, ct))
                throw InvalidDecision("clientDecisionStatedOn");
            review.ClientDecisionStatedOn = statedOn;
            review.ClientDecisionEvidenceSource = NullIfEmpty(request.ClientDecisionEvidenceSource);
            if (review.ClientDecisionEvidenceSource?.Length > 1000) throw InvalidDecision("clientDecisionEvidenceSource");
        }
        review.ClientDecidedAt = DateTime.UtcNow;
        review.ClientDecisionRecordedByUserId = callerUserId;
        if (review.ConceptRevisionId.HasValue && decision == DesignReviewStatus.ClientChangesRequested)
        {
            var optionId = await db.ConceptRevisions.AsNoTracking()
                .Where(item => item.Id == review.ConceptRevisionId.Value)
                .Select(item => item.ConceptOptionId).SingleAsync(ct);
            var option = await db.ConceptOptions.SingleAsync(item => item.Id == optionId, ct);
            option.Status = ConceptOptionStatus.ClientRequestedChanges;
            option.UpdatedAt = DateTime.UtcNow;
            option.UpdatedByUserId = callerUserId;
        }
        Touch(review, callerUserId);

        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (decision != DesignReviewStatus.ClientApproved) return [];
        var opened = await acceptanceMilestones.OpenAsync(review, project.OperationalProjectId!.Value, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return opened;
    }

    private Task NotifyDecisionAsync(DesignReview review, IReadOnlyList<OpenedDesignMilestone> opened, CancellationToken ct) =>
        IdempotencyAttribute.AfterCommitAsync(httpContext?.HttpContext, async () =>
        {
            if (review.Recipients.Count > 0)
                await NotifyAsync(review.Recipients.Select(item => item.UserId), "design-review.client-decision", review, ct);
            await acceptanceMilestones.NotifyAsync(opened, ct);
        });

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string RequiredDecisionValue(string? value, int maximum, string field)
    {
        var trimmed = NullIfEmpty(value);
        return trimmed is not null && trimmed.Length <= maximum ? trimmed : throw InvalidDecision(field);
    }

    private static DesignReviewOperationException InvalidDecision(string field) =>
        new("Kiểm tra thông tin quyết định của khách hàng.", "DESIGN_STAGE_DECISION_INVALID", 400, field);

    private async Task ApplySigningDateAsync(RecordDesignClientDecisionRequest request, CancellationToken ct)
    {
        if (request.ClientAcceptanceSignedOn is not { } date) return;
        if (date == default || request.ClientAcceptanceSignedAt.HasValue)
            throw InvalidDecision("clientAcceptanceSignedOn");
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        if (date > DateOnly.FromDateTime(DisplaySettings.TodayIn(zone)))
            throw InvalidDecision("clientAcceptanceSignedOn");
        request.ClientAcceptanceSignedAt = DisplaySettings.UtcStartOf(date, zone);
    }

    internal static bool HasCurrentClientAcceptance(DesignReview? review) =>
        review is
        {
            Status: DesignReviewStatus.ClientApproved, ClientAcceptanceSignedAt: not null,
            ClientAcceptanceDocument: { DeletedAt: null, SyncStatus: ProjectDocumentSyncStatus.Synced }
        } &&
        !string.IsNullOrWhiteSpace(review.ClientAcceptanceSignedBy);

    /// <summary>
    /// The client's signed acceptance of the stage: TK-M03 for Concept, BB-02 for Basic and
    /// Detail design (QT-04). A separate synced PDF/image of the same dossier record as the
    /// submitted files, with the signer and the signing date.
    /// </summary>
    private async Task RecordClientAcceptanceAsync(
        DesignReview review, DesignProject project, RecordDesignClientDecisionRequest request, CancellationToken ct)
    {
        var form = review.Stage == DesignReviewStage.Concept ? "TK-M03" : "BB-02";
        DesignReviewOperationException MissingAcceptance(string message, string field) =>
            new(message, "DESIGN_STAGE_ACCEPTANCE_REQUIRED", request is CompleteDesignStageRequest ? 422 : 400,
                field, new { form });
        if (!request.ClientAcceptanceDocumentId.HasValue ||
            review.Stage == DesignReviewStage.Concept && !review.ConceptRevisionId.HasValue)
            throw MissingAcceptance(
                $"Khách duyệt cần biên bản nghiệm thu {form} đã ký. Tải biên bản lên rồi chọn ở ô Biên bản.",
                "clientAcceptanceDocumentId");
        var signer = request.ClientAcceptanceSignedBy?.Trim() ?? string.Empty;
        if (signer.Length is 0 or > 200)
            throw MissingAcceptance($"Biên bản {form} cần tên người ký phía khách.", "clientAcceptanceSignedBy");
        if (request.ClientAcceptanceSignedAt is null || request.ClientAcceptanceSignedAt.Value == default ||
            request.ClientAcceptanceSignedAt.Value > DateTime.UtcNow.AddMinutes(5))
            throw MissingAcceptance($"Biên bản {form} cần ngày ký không ở tương lai.", "clientAcceptanceSignedAt");

        var candidates = db.ProjectDocuments.AsNoTracking().Where(item =>
            item.Id == request.ClientAcceptanceDocumentId &&
            item.OperationalProjectId == project.OperationalProjectId &&
            item.SourceModule == ProjectDocumentSourceModule.Design &&
            item.DeletedAt == null &&
            (item.ContentType == "application/pdf" || item.ContentType == "image/jpeg" ||
             item.ContentType == "image/png"));
        ProjectDocument? acceptance;
        if (review.Stage == DesignReviewStage.Concept)
        {
            var optionId = await db.ConceptRevisions.AsNoTracking()
                .Where(item => item.Id == review.ConceptRevisionId!.Value)
                .Select(item => item.ConceptOptionId).SingleAsync(ct);
            acceptance = await candidates.SingleOrDefaultAsync(item =>
                item.Category == ProjectDocumentCategory.DesignConcept &&
                item.SourceEntityType == nameof(ConceptOption) && item.SourceRecordId == optionId, ct);
        }
        else
        {
            var category = review.Stage == DesignReviewStage.BasicDesign
                ? ProjectDocumentCategory.DesignBasic
                : ProjectDocumentCategory.DesignShopDrawing;
            var sources = review.Documents
                .Select(item => new { item.SourceEntityTypeSnapshot, item.SourceRecordIdSnapshot }).Distinct().ToList();
            var document = await candidates.SingleOrDefaultAsync(item => item.Category == category, ct);
            acceptance = document is not null && sources.Any(source =>
                source.SourceEntityTypeSnapshot == document.SourceEntityType &&
                source.SourceRecordIdSnapshot == document.SourceRecordId)
                ? document
                : null;
        }
        if (acceptance is null)
            throw MissingAcceptance($"Biên bản {form} phải là PDF hoặc ảnh thuộc đúng hồ sơ đã trình.",
                "clientAcceptanceDocumentId");
        if (acceptance.SyncStatus != ProjectDocumentSyncStatus.Synced)
            throw new DesignReviewOperationException("Biên bản chưa đồng bộ.", "DESIGN_STAGE_ACCEPTANCE_NOT_SYNCED",
                409, "clientAcceptanceDocumentId", new { syncStatus = acceptance.SyncStatus.ToString() });
        if (review.Documents.Any(item => item.ProjectDocumentId == acceptance.Id))
            throw MissingAcceptance($"Biên bản {form} cần được tải riêng.", "clientAcceptanceDocumentId");
        review.ClientAcceptanceDocumentId = acceptance.Id;
        review.ClientAcceptanceSignedBy = signer;
        review.ClientAcceptanceSignedAt = request.ClientAcceptanceSignedAt.Value.ToUniversalTime();
    }

    private async Task<DesignProject> RequireTeamAsync(
        int projectId, int callerUserId, DesignProjectAction action, CancellationToken ct)
    {
        var project = await db.DesignProjects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == projectId, ct)
            ?? throw new DesignReviewOperationException("Dự án thiết kế không tồn tại.");
        EnsureDossierOpen(project.Status);
        // The dossier team holds the rights the Chủ nhiệm or Chủ trì grants per member; approving stays role-based.
        if (!await HasTeamRightAsync(projectId, callerUserId, action, ct))
            throw new DesignReviewOperationException(
                "Chỉ thành viên đội ngũ thiết kế có quyền trên hồ sơ mới được quản lý hồ sơ trình.");
        if (!project.OperationalProjectId.HasValue)
            throw new DesignReviewOperationException("Dự án thiết kế chưa liên kết Dự án.");
        return project;
    }

    private static void EnsureDossierOpen(DesignProjectStatus status)
    {
        if (status == DesignProjectStatus.Cancelled)
            throw new DesignReviewOperationException("Hồ sơ thiết kế đã đóng, chỉ xem được.");
    }

    private Task<bool> CanManageAsync(int projectId, int callerUserId, CancellationToken ct) =>
        HasTeamRightAsync(projectId, callerUserId, DesignProjectAction.Update, ct);

    private async Task<bool> HasTeamRightAsync(
        int projectId, int callerUserId, DesignProjectAction action, CancellationToken ct) =>
        await HasReviewAdministrativeBypassAsync(callerUserId, ct) ||
        await access.HasDesignTeamPermissionAsync(callerUserId, projectId, action, ct);

    private Task<bool> HasReviewAdministrativeBypassAsync(int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, DesignProjectGrants.ManageAll, ct);

    private async Task<bool> CanViewProjectOrAssignedReviewAsync(int projectId, int callerUserId, CancellationToken ct) =>
        await access.CanViewDesignProjectAsync(callerUserId, projectId, ct) ||
        await db.DesignReviewRecipients.AsNoTracking().AnyAsync(item =>
            item.DesignReview.DesignProjectId == projectId && item.UserId == callerUserId, ct);

    private async Task<List<int>> ExpandRecipientsAsync(
        IReadOnlyCollection<int> directIds, IReadOnlyCollection<int> departmentIds, int managerId, CancellationToken ct)
    {
        var recipients = directIds.ToList();
        if (departmentIds.Count == 0) return recipients;

        var activeDepartmentIds = await db.RoleGroups.AsNoTracking()
            .Where(group => group.IsActive && departmentIds.Contains(group.Id))
            .Select(group => group.Id)
            .ToListAsync(ct);
        if (activeDepartmentIds.Count != departmentIds.Count)
            throw new DesignReviewOperationException("Phòng ban nhận hồ sơ không tồn tại hoặc đã ngừng hoạt động.");

        var departmentRecipients = await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.Id != managerId &&
                user.RoleEntity != null && user.RoleEntity.IsActive && user.DepartmentRoleGroupId != null &&
                activeDepartmentIds.Contains(user.DepartmentRoleGroupId.Value) &&
                user.RoleEntity.RolePermissions.Any(grant =>
                    (grant.RoleGroupId == null || grant.RoleGroupId == user.DepartmentRoleGroupId) && grant.Permission.IsActive &&
                    grant.Permission.Module == RecipientPermissionModule && grant.Permission.Action == "receive"))
            .Select(user => new { user.Id, RoleGroupId = user.DepartmentRoleGroupId!.Value })
            .ToListAsync(ct);

        foreach (var departmentId in departmentIds)
        {
            if (!departmentRecipients.Any(user => user.RoleGroupId == departmentId))
                throw new DesignReviewOperationException(
                    "Phòng ban đã chọn không có người nhận khả dụng cho hồ sơ trình nội bộ Thiết kế.");
        }

        recipients.AddRange(departmentRecipients.Select(user => user.Id));
        return recipients.Distinct().ToList();
    }

    private async Task ValidateRecipientsAsync(IReadOnlyCollection<int> ids, int managerId, CancellationToken ct)
    {
        if (ids.Contains(managerId)) throw new DesignReviewOperationException("Chủ nhiệm thiết kế không cần nằm trong danh sách người nhận.");
        var count = await db.Users.AsNoTracking().CountAsync(item =>
            ids.Contains(item.Id) && item.IsActive &&
            item.RoleEntity != null && item.RoleEntity.IsActive && item.RoleEntity.RolePermissions.Any(grant =>
                (grant.RoleGroupId == null || grant.RoleGroupId == item.DepartmentRoleGroupId) &&
                grant.Permission.IsActive && grant.Permission.Module == RecipientPermissionModule && grant.Permission.Action == "receive"), ct);
        if (count != ids.Count) throw new DesignReviewOperationException("Người nhận phải đang hoạt động và có quyền nhận hồ sơ trình nội bộ Thiết kế.");
    }

    private async Task<List<ProjectDocument>> ValidateDocumentsAsync(
        DesignProject project, DesignReviewStage stage, IReadOnlyCollection<long> ids, CancellationToken ct)
    {
        var category = stage switch
        {
            DesignReviewStage.Concept => ProjectDocumentCategory.DesignConcept,
            DesignReviewStage.BasicDesign => ProjectDocumentCategory.DesignBasic,
            _ => ProjectDocumentCategory.DesignShopDrawing,
        };
        var sourceType = stage switch
        {
            DesignReviewStage.Concept => nameof(ConceptOption),
            DesignReviewStage.BasicDesign => nameof(BasicDesignDoc),
            _ => nameof(ShopDrawing),
        };
        var documents = await db.ProjectDocuments.AsNoTracking().Where(item =>
            ids.Contains(item.Id) && item.OperationalProjectId == project.OperationalProjectId &&
            item.Category == category && item.SourceModule == ProjectDocumentSourceModule.Design &&
            item.SourceEntityType == sourceType && item.SourceRecordId != null &&
            item.DeletedAt == null && item.SyncStatus == ProjectDocumentSyncStatus.Synced &&
            item.Sha256.Length == 64).ToListAsync(ct);
        if (documents.Count != ids.Count)
            throw new DesignReviewOperationException(
                "Tài liệu trình phải đã đồng bộ Google Drive và gắn đúng hồ sơ nguồn của Dự án/giai đoạn Thiết kế.");

        var recordIds = documents.Select(item => (int)item.SourceRecordId!.Value).Distinct().ToList();
        var validRecordCount = stage switch
        {
            DesignReviewStage.Concept => await db.ConceptOptions.AsNoTracking().CountAsync(item =>
                recordIds.Contains(item.Id) && item.DesignProjectId == project.Id, ct),
            DesignReviewStage.BasicDesign => await db.BasicDesignDocs.AsNoTracking().CountAsync(item =>
                recordIds.Contains(item.Id) && item.DesignProjectId == project.Id, ct),
            _ => await db.ShopDrawings.AsNoTracking().CountAsync(item =>
                recordIds.Contains(item.Id) && item.DesignProjectId == project.Id, ct),
        };
        if (validRecordCount != recordIds.Count)
            throw new DesignReviewOperationException("Hồ sơ nguồn của tài liệu trình không thuộc Dự án Thiết kế.");
        return documents;
    }

    private IQueryable<DesignReview> Query(int projectId) => db.DesignReviews.AsNoTracking()
        .Where(item => item.DesignProjectId == projectId)
        .Include(item => item.DesignManager)
        .Include(item => item.ConceptRevision)
        .Include(item => item.Recipients).ThenInclude(item => item.User).ThenInclude(user => user.RoleEntity)
        .Include(item => item.Recipients).ThenInclude(item => item.User).ThenInclude(user => user.Department)
        .Include(item => item.Comments).ThenInclude(item => item.Author)
        .Include(item => item.Documents).ThenInclude(item => item.ProjectDocument);

    private IQueryable<DesignReview> QueryTracked(int projectId) => db.DesignReviews
        .Where(item => item.DesignProjectId == projectId)
        .Include(item => item.Recipients)
        .Include(item => item.ConceptRevision)
        .Include(item => item.Comments)
        .Include(item => item.Documents).ThenInclude(item => item.ProjectDocument);

    private Task<DesignReview> LoadAsync(int projectId, int reviewId, CancellationToken ct) =>
        Query(projectId).SingleAsync(item => item.Id == reviewId, ct);

    private static void EnsureManager(DesignReview review, DesignProject project, int callerUserId)
    {
        if (project.ProjectManagerUserId == callerUserId && review.DesignManagerUserId != callerUserId)
            review.DesignManagerUserId = callerUserId;
    }

    /// <summary>
    /// Client approval signs off the stage, so move the dossier to the next stage through the same guarded
    /// action a person would use. Without that right, or while the stage gate is unmet, the manual button stays.
    /// </summary>
    private async Task AdvanceStageAsync(DesignReview review, int callerUserId, CancellationToken ct, bool strict = false)
    {
        if (!await access.CanApproveDesignProjectAsync(callerUserId, review.DesignProjectId, ct)) return;
        try
        {
            if (review.Stage == DesignReviewStage.BasicDesign &&
                await permissions.HasAsync(callerUserId, "design.basic.approve", ct))
                await basicDesign.UnlockShopDrawingAsync(review.DesignProjectId, callerUserId, ct);
            else if (review.Stage == DesignReviewStage.Concept && review.ConceptRevisionId.HasValue &&
                     await permissions.HasAsync(callerUserId, "design.concepts.finalize", ct))
            {
                var optionId = await db.ConceptRevisions.AsNoTracking()
                    .Where(item => item.Id == review.ConceptRevisionId.Value)
                    .Select(item => item.ConceptOptionId).SingleAsync(ct);
                await conceptOptions.TransitionStatusAsync(optionId,
                    new TransitionConceptOptionStatusRequest { Status = nameof(ConceptOptionStatus.Finalized) },
                    callerUserId, ct);
            }
        }
        catch (Exception exception) when (exception is BasicDesignDocOperationException or ConceptOptionOperationException)
        {
            if (strict)
                throw new DesignReviewOperationException(exception.Message, "DESIGN_STAGE_FILES_MISSING", 422);
            logger.LogWarning(exception, "Design project {ProjectId} stays in its stage after client approval",
                review.DesignProjectId);
        }
    }

    public async Task<CompleteDesignStagePreview?> PreviewStageAsync(
        int projectId, string? stage, int? optionId, int callerUserId, CancellationToken ct)
    {
        var project = await GetVisibleProjectAsync(projectId, callerUserId, ct);
        if (project is null) return null;
        return await BuildStagePreviewAsync(project, ParseStage(stage), optionId, callerUserId, ct);
    }

    public async Task<CompleteDesignStageResult?> CompleteStageAsync(
        int projectId, CompleteDesignStageRequest request, int callerUserId, CancellationToken ct)
    {
        var stage = ParseStage(request.Stage);
        if (Enum.TryParse<DesignReviewStatus>(request.Decision, true, out var decision) &&
            decision is DesignReviewStatus.ClientApproved or DesignReviewStatus.ClientChangesRequested or DesignReviewStatus.Rejected)
            request.Decision = decision.ToString();
        if (NullIfEmpty(request.Reason)?.Length > 4000) throw InvalidDecision("reason");
        if (NullIfEmpty(request.Note)?.Length > 4000) throw InvalidDecision("note");
        if (await GetVisibleProjectAsync(projectId, callerUserId, ct) is null) return null;
        await using var transaction = await LockDesignProjectAsync(projectId, ct);
        var project = await GetVisibleProjectAsync(projectId, callerUserId, ct);
        if (project is null) return null;
        if (project.Status == DesignProjectStatus.Cancelled || project.CurrentStage.ToString() != stage.ToString())
            throw new DesignReviewOperationException("Giai đoạn đã thay đổi. Hãy tải lại hồ sơ.",
                "DESIGN_STAGE_NOT_CURRENT", 409, details: new { currentStage = project.CurrentStage.ToString() });

        var optionId = request.ConceptRevisionId is { } revisionId
            ? await db.ConceptRevisions.AsNoTracking().Where(item => item.Id == revisionId &&
                item.ConceptOption.DesignProjectId == projectId).Select(item => (int?)item.ConceptOptionId)
                .SingleOrDefaultAsync(ct)
            : null;
        if (stage == DesignReviewStage.Concept && !optionId.HasValue ||
            stage != DesignReviewStage.Concept && request.ConceptRevisionId.HasValue)
            throw InvalidDecision("conceptRevisionId");

        await using var conceptTransaction = optionId.HasValue
            ? await ConceptDossierTransaction.BeginAsync(db, optionId.Value, ct) : null;
        var preview = await BuildStagePreviewAsync(project, stage, optionId, callerUserId, ct);
        var advancing = request.Decision is "AdvanceOnly" or nameof(DesignReviewStatus.ClientApproved);
        if (!preview.CanEdit || advancing && !preview.CanFinalize)
            throw new DesignReviewOperationException("Bạn chưa có quyền ghi quyết định này.", "DESIGN_STAGE_FORBIDDEN", 403);
        await ApplySigningDateAsync(request, ct);
        if (preview.OpenReview is { } open)
            throw new DesignReviewOperationException("Hãy xử lý đợt trình đang mở.", "DESIGN_STAGE_REVIEW_OPEN", 409,
                details: new { reviewId = open.Id });
        if (request.Files is null || request.Files.Any(file => file is null))
            throw InvalidDecision("files");
        if (preview.ConceptRevisionId != request.ConceptRevisionId ||
            !preview.Files.Select(file => (file.Id, file.Sha256)).OrderBy(file => file.Id)
                .SequenceEqual(request.Files.Select(file => (file.Id, file.Sha256)).OrderBy(file => file.Id)))
            throw StageFilesChanged();

        var mostRecent = await QueryTracked(projectId).Include(item => item.ClientAcceptanceDocument)
            .Where(item => item.Stage == stage && item.Status != DesignReviewStatus.Draft)
            .OrderByDescending(item => item.RevisionNumber).FirstOrDefaultAsync(ct);
        if (stage == DesignReviewStage.ShopDrawing && mostRecent is not null &&
            request.Decision == mostRecent.Status.ToString() &&
            (mostRecent.Status != DesignReviewStatus.ClientApproved || HasCurrentClientAcceptance(mostRecent)) &&
            mostRecent.Documents.Select(file => (Id: file.ProjectDocumentId, Sha256: file.Sha256Snapshot)).OrderBy(file => file.Id)
                .SequenceEqual(request.Files.Select(file => (file.Id, file.Sha256)).OrderBy(file => file.Id)))
        {
            if (request.LatestNonDraftReviewId == mostRecent.Id &&
                mostRecent.Status == DesignReviewStatus.ClientApproved)
                return StageResult(mostRecent, project.CurrentStage.ToString(), true);
            if (mostRecent.CreatedByUserId == callerUserId && MatchesStageDecision(mostRecent, request))
            {
                var predecessorId = await db.DesignReviews.Where(item => item.DesignProjectId == projectId &&
                        item.Stage == stage && item.Status != DesignReviewStatus.Draft &&
                        item.RevisionNumber < mostRecent.RevisionNumber)
                    .OrderByDescending(item => item.RevisionNumber).Select(item => (int?)item.Id).FirstOrDefaultAsync(ct);
                if (request.LatestNonDraftReviewId == predecessorId)
                    return StageResult(mostRecent, project.CurrentStage.ToString(), true);
            }
        }
        if (preview.LatestNonDraftReviewId != request.LatestNonDraftReviewId) throw StageFilesChanged();

        if (preview.ReusableReview is not null)
        {
            if (request.Decision != "AdvanceOnly" || !string.IsNullOrWhiteSpace(request.Reason) ||
                request.ClientAcceptanceDocumentId.HasValue || request.ClientAcceptanceSignedAt.HasValue ||
                !string.IsNullOrWhiteSpace(request.ClientAcceptanceSignedBy) ||
                !string.IsNullOrWhiteSpace(request.ClientDecisionSpeaker) ||
                !string.IsNullOrWhiteSpace(request.ClientDecisionChannel) ||
                !string.IsNullOrWhiteSpace(request.ClientDecisionStatedOn) ||
                !string.IsNullOrWhiteSpace(request.ClientDecisionEvidenceSource))
                throw new DesignReviewOperationException(
                    "Chọn phương án khác ở Ý tưởng, thay tệp ở Cơ sở hoặc chuyển tiếp rồi ghi yêu cầu ở giai đoạn sau.",
                    "DESIGN_STAGE_DECISION_INVALID", 400, "decision", new { reuseOnly = true });
            if (preview.MissingItems.Any(item => item.Kind == "feedback")) throw StageFeedbackOpen();
            var reusable = await QueryTracked(projectId).SingleAsync(item => item.Id == preview.ReusableReview.Id, ct);
            await AdvanceStageAsync(reusable, callerUserId, ct, strict: true);
            if (conceptTransaction is not null) await conceptTransaction.CommitAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return StageResult(reusable, NextStage(stage), true);
        }
        if (request.Decision == "AdvanceOnly") throw InvalidDecision("decision");
        if (preview.MissingItems.Any(item => item.Kind == "feedback")) throw StageFeedbackOpen();
        if (preview.Files.Count == 0 || preview.MissingItems.Any(item => item.Kind == "checklist" ||
            item.Kind == "primaryFile" && stage == DesignReviewStage.Concept || item.Kind == "discipline" && advancing))
            throw new DesignReviewOperationException("Bộ tệp chưa đủ điều kiện trình khách.",
                "DESIGN_STAGE_FILES_MISSING", 422, details: new { missingItems = preview.MissingItems });

        var docs = await ValidateDocumentsAsync(project, stage, request.Files.Select(file => file.Id).ToArray(), ct);
        if (stage == DesignReviewStage.Concept)
        {
            await dossier.ValidateForReviewAsync(request.ConceptRevisionId!.Value, docs.Select(item => item.Id).ToArray(), ct);
            var revision = await db.ConceptRevisions.Include(item => item.ConceptOption)
                .SingleAsync(item => item.Id == request.ConceptRevisionId.Value, ct);
            revision.FrozenAt = DateTime.UtcNow;
            revision.ConceptOption.Status = ConceptOptionStatus.PresentedToClient;
            revision.ConceptOption.PresentedAt = revision.FrozenAt;
            revision.ConceptOption.UpdatedAt = revision.FrozenAt.Value;
            revision.ConceptOption.UpdatedByUserId = callerUserId;
        }

        var number = (await db.DesignReviews.Where(item => item.DesignProjectId == projectId && item.Stage == stage)
            .MaxAsync(item => (int?)item.RevisionNumber, ct) ?? 0) + 1;
        var now = DateTime.UtcNow;
        var review = new DesignReview
        {
            DesignProjectId = projectId,
            Stage = stage,
            RevisionNumber = number,
            Title = $"{project.ProjectCode} / R{number}",
            ConceptRevisionId = request.ConceptRevisionId,
            DesignManagerUserId = callerUserId,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
            CreatedAt = now,
            UpdatedAt = now,
            ClientSubmittedAt = now,
            Documents = docs.Select(document => new DesignReviewDocument
            {
                ProjectDocumentId = document.Id,
                SourceEntityTypeSnapshot = document.SourceEntityType!,
                SourceRecordIdSnapshot = document.SourceRecordId!.Value,
                Sha256Snapshot = document.Sha256,
            }).ToList(),
        };
        request.Note = request.Reason;
        db.DesignReviews.Add(review);
        var opened = await PersistDecisionAsync(review, project, request, callerUserId, ct);
        if (review.Status == DesignReviewStatus.ClientApproved) await AdvanceStageAsync(review, callerUserId, ct, strict: true);
        if (conceptTransaction is not null) await conceptTransaction.CommitAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await NotifyDecisionAsync(review, opened, ct);
        return StageResult(review, review.Status == DesignReviewStatus.ClientApproved ? NextStage(stage) : stage.ToString(), false);
    }

    private static bool MatchesStageDecision(DesignReview review, CompleteDesignStageRequest request) =>
        review.Status == DesignReviewStatus.ClientApproved
            ? review.ClientAcceptanceDocumentId == request.ClientAcceptanceDocumentId &&
              review.ClientAcceptanceSignedBy == NullIfEmpty(request.ClientAcceptanceSignedBy) &&
              review.ClientAcceptanceSignedAt == request.ClientAcceptanceSignedAt?.ToUniversalTime()
            : review.ClientDecisionNote == NullIfEmpty(request.Reason) &&
              review.ClientDecisionSpeaker == NullIfEmpty(request.ClientDecisionSpeaker) &&
              review.ClientDecisionChannel == NullIfEmpty(request.ClientDecisionChannel) &&
              review.ClientDecisionStatedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == NullIfEmpty(request.ClientDecisionStatedOn) &&
              review.ClientDecisionEvidenceSource == NullIfEmpty(request.ClientDecisionEvidenceSource);

    private async Task<CompleteDesignStagePreview> BuildStagePreviewAsync(
        DesignProject project, DesignReviewStage stage, int? requestedOptionId, int userId, CancellationToken ct)
    {
        if (await access.GetAccessibleDesignDisciplinesAsync(userId, project.Id, ct) is not null)
            throw new DesignReviewOperationException("Cần quyền xem toàn bộ hồ sơ thiết kế.", "DESIGN_STAGE_FORBIDDEN", 403);
        var open = await db.DesignReviews.AsNoTracking()
            .Where(item => item.DesignProjectId == project.Id && item.Stage == stage &&
                (item.Status == DesignReviewStatus.InternalReview || item.Status == DesignReviewStatus.ReadyForClient ||
                 item.Status == DesignReviewStatus.SubmittedToClient))
            .OrderByDescending(item => item.RevisionNumber)
            .Select(item => new StageOpenReviewResponse(item.Id, item.Stage.ToString(), item.Status.ToString()))
            .FirstOrDefaultAsync(ct);
        var options = stage == DesignReviewStage.Concept
            ? await db.ConceptOptions.AsNoTracking()
                .Where(item => item.DesignProjectId == project.Id && item.Status != ConceptOptionStatus.Discarded)
                .OrderBy(item => item.Id)
                .Select(item => new StageConceptOptionResponse(item.Id, item.Name,
                    db.ConceptRevisions.Where(rev => rev.ConceptOptionId == item.Id)
                        .OrderByDescending(rev => rev.Number).Select(rev => (int?)rev.Id).FirstOrDefault(),
                    db.ConceptRevisions.Where(rev => rev.ConceptOptionId == item.Id)
                        .Max(rev => (int?)rev.Number)))
                .ToListAsync(ct)
            : [];
        var chosen = requestedOptionId ?? (options.Count == 1 ? options[0].Id : null);
        var option = options.SingleOrDefault(item => item.Id == chosen);
        var selectedRevisionId = option?.LatestRevisionId;
        var latest = await Query(project.Id).Where(item => item.Stage == stage && item.Status != DesignReviewStatus.Draft &&
                (stage != DesignReviewStage.Concept || selectedRevisionId.HasValue && item.ConceptRevisionId == selectedRevisionId))
            .Include(item => item.ClientAcceptanceDocument)
            .OrderByDescending(item => item.RevisionNumber).FirstOrDefaultAsync(ct);
        if (requestedOptionId.HasValue && option is null)
            throw new DesignReviewOperationException("Không tìm thấy phương án trong hồ sơ này.", "NOT_FOUND", 404);
        var missing = new List<StageMissingResponse>();
        var skipped = new List<StageSkippedDrawingResponse>();
        var files = new List<StageFileResponse>();
        var required = new[] { "architecture", "structure", "mep" };
        var fileDisciplines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<int, string> basicById = [];
        if (stage == DesignReviewStage.Concept && option?.LatestRevisionId is { } selectedRevision)
        {
            var rev = (await dossier.ListAsync(option.Id, ct)).Single(item => item.Id == selectedRevision);
            var ids = rev.Artifacts.Select(artifact => artifact.ProjectDocumentId).ToArray();
            files = await db.ProjectDocuments.AsNoTracking().Where(doc => ids.Contains(doc.Id) && doc.DeletedAt == null &&
                doc.SyncStatus == ProjectDocumentSyncStatus.Synced && doc.Sha256.Length == 64)
                .Select(doc => new StageFileResponse(doc.Id, doc.Sha256, doc.OriginalFileName)).ToListAsync(ct);
            foreach (var kind in rev.Readiness?.MissingKinds ?? [])
                missing.Add(new("checklist", kind, option.Id, selectedRevision, kind));
            if (rev.Readiness?.NeedsVisual == true)
                missing.Add(new("checklist", "Model3D", option.Id, selectedRevision, "Model3D"));
            if (rev.FrozenAt.HasValue && (latest?.Status != DesignReviewStatus.ClientApproved ||
                latest.ConceptRevisionId != selectedRevision))
                missing.Add(new("checklist", "newRevision", option.Id, selectedRevision, option.Name));
            var syncedIds = files.Select(file => file.Id).ToHashSet();
            foreach (var artifact in rev.Artifacts.DistinctBy(item => item.ProjectDocumentId))
                if (!syncedIds.Contains(artifact.ProjectDocumentId))
                    missing.Add(new("primaryFile", "primaryFileNotSynced", option.Id, selectedRevision,
                        option.Name, artifact.ProjectDocumentId));
            if (await ConceptDossierService.HasUnansweredFeedbackAsync(db, option.Id, rev.Number, ct))
                missing.Add(new("feedback", "DESIGN_STAGE_FEEDBACK_OPEN", option.Id, selectedRevision, option.Name));
        }
        else if (stage != DesignReviewStage.Concept)
        {
            var records = stage == DesignReviewStage.BasicDesign
                ? await db.BasicDesignDocs.AsNoTracking().Where(item => item.DesignProjectId == project.Id &&
                    item.Status != BasicDesignDocStatus.Cancelled && item.Status != BasicDesignDocStatus.Rejected)
                    .Select(item => new StageRecord(item.Id, "", item.Title, 0, item.DisciplineCode,
                        item.Status == BasicDesignDocStatus.InternallyApproved ||
                        item.Status == BasicDesignDocStatus.SubmittedForPermit || item.Status == BasicDesignDocStatus.PermitApproved))
                    .ToListAsync(ct)
                : await db.ShopDrawings.AsNoTracking().Where(item => item.DesignProjectId == project.Id &&
                    item.Status != ShopDrawingStatus.Cancelled && item.Status != ShopDrawingStatus.Rejected &&
                    item.Status != ShopDrawingStatus.Released)
                    .Select(item => new StageRecord(item.Id, item.DrawingCode, item.Title, item.RevisionNumber,
                        item.DisciplineCode, item.Status == ShopDrawingStatus.Approved || item.Status == ShopDrawingStatus.PendingIfc))
                    .ToListAsync(ct);
            var ids = records.Select(item => (long)item.Id).ToArray();
            var source = stage == DesignReviewStage.BasicDesign ? nameof(BasicDesignDoc) : nameof(ShopDrawing);
            var documents = await db.ProjectDocuments.AsNoTracking()
                .Where(item => item.OperationalProjectId == project.OperationalProjectId && item.SourceModule == ProjectDocumentSourceModule.Design &&
                    item.SourceEntityType == source && item.SourceSlot == "file" && item.DeletedAt == null &&
                    item.SourceRecordId.HasValue && ids.Contains(item.SourceRecordId.Value))
                .OrderByDescending(item => item.Id).ToListAsync(ct);
            var main = documents.ToLookup(item => item.SourceRecordId!.Value);
            foreach (var record in records)
            {
                var doc = main[record.Id].FirstOrDefault();
                var reason = !record.Approved ? "status" : doc is null ? "primaryFileMissing" :
                    doc.SyncStatus != ProjectDocumentSyncStatus.Synced || doc.Sha256.Length != 64 ? "primaryFileNotSynced" : null;
                if (reason is not null)
                {
                    missing.Add(new(record.Approved ? "primaryFile" : "approval", reason, record.Id, null, record.Name,
                        record.Approved ? doc?.Id : null));
                    if (stage == DesignReviewStage.ShopDrawing)
                        skipped.Add(new(record.Id, record.Code, record.Name, record.Revision, reason));
                    continue;
                }
                files.Add(new(doc!.Id, doc.Sha256, doc.OriginalFileName));
                fileDisciplines.Add(record.Discipline);
                basicById[record.Id] = record.Discipline;
            }
            if (stage == DesignReviewStage.BasicDesign)
                foreach (var code in required.Where(code => !fileDisciplines.Contains(code)))
                    missing.Add(new("discipline", code, null, null, code));
        }

        StageReusableReviewResponse? reused = null;
        if (latest?.ClientAcceptanceDocumentId is { } acceptanceId && HasCurrentClientAcceptance(latest) &&
            (stage == DesignReviewStage.Concept && option?.LatestRevisionId == latest.ConceptRevisionId ||
             stage == DesignReviewStage.BasicDesign && required.All(code => latest.Documents.Any(doc =>
                 basicById.TryGetValue((int)doc.SourceRecordIdSnapshot, out var discipline) &&
                 string.Equals(discipline, code, StringComparison.OrdinalIgnoreCase)))))
        {
            var eligible = files.ToDictionary(file => file.Id);
            if (latest.Documents.Count > 0 && latest.Documents.All(doc =>
                eligible.TryGetValue(doc.ProjectDocumentId, out var file) && file.Sha256 == doc.Sha256Snapshot))
            {
                reused = new(latest.Id, acceptanceId);
                files = latest.Documents.Select(doc => eligible[doc.ProjectDocumentId]).ToList();
            }
        }

        if (stage == DesignReviewStage.Concept && reused is null && latest?.Status == DesignReviewStatus.ClientApproved &&
            option?.LatestRevisionId is { } latestRevisionId && latest.ConceptRevisionId == latestRevisionId &&
            await db.ConceptRevisions.AnyAsync(revision => revision.Id == latestRevisionId && revision.FrozenAt != null, ct))
            missing.Add(new("checklist", "newRevision", option.Id, latestRevisionId, option.Name));

        var canEdit = project.Status != DesignProjectStatus.Cancelled &&
            await HasTeamRightAsync(project.Id, userId, DesignProjectAction.Update, ct);
        var canFinalize = canEdit && await access.CanApproveDesignProjectAsync(userId, project.Id, ct) &&
            await permissions.HasAsync(userId, ApprovalPermission(stage), ct);
        var leadIds = await db.OperationalProjectMemberRoles.AsNoTracking()
            .Where(role => role.Member.DesignProjectId == project.Id && role.Member.EndedAt == null &&
                role.EndedAt == null && role.RoleCode == ProjectTeamRoleCode.DesignLead &&
                (role.Scope == ProjectRoleScope.Project || role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design"))
            .Select(role => role.Member.UserId).ToListAsync(ct);
        if (project.DesignLeadUserId is { } mainLead) leadIds.Add(mainLead);
        var leadNames = await db.Users.AsNoTracking().Where(user => leadIds.Contains(user.Id) && user.IsActive)
            .OrderBy(user => user.FullName).Select(user => user.FullName ?? user.Email ?? "").ToListAsync(ct);
        return new(stage.ToString(), project.CurrentStage.ToString(), chosen, option?.LatestRevisionId,
            options, options.Where(item => item.Id != chosen).Select(item => new StageDiscardedOptionResponse(item.Id, item.Name)).ToList(),
            files.OrderBy(item => item.Id).ToList(), missing, skipped, open, reused, canEdit, canFinalize, leadNames, latest?.Id);
    }

    private sealed record StageRecord(int Id, string Code, string Name, int Revision, string Discipline, bool Approved);

    private async Task<DesignProject?> GetVisibleProjectAsync(int id, int userId, CancellationToken ct) =>
        await access.CanViewDesignProjectAsync(userId, id, ct)
            ? await db.DesignProjects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct)
            : null;

    private Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> LockDesignProjectAsync(int id, CancellationToken ct) =>
        ProjectMutationLock.BeginForDesignAsync(db, id, ct);

    private static DesignReviewStage ParseStage(string? stage) =>
        Enum.TryParse<DesignReviewStage>(stage, true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed : throw InvalidDecision("stage");

    private static string ApprovalPermission(DesignReviewStage stage) => stage switch
    {
        DesignReviewStage.Concept => "design.concepts.finalize",
        DesignReviewStage.BasicDesign => "design.basic.approve",
        _ => "design.shop.approve",
    };

    private static string NextStage(DesignReviewStage stage) =>
        stage == DesignReviewStage.Concept ? nameof(DesignProjectStage.BasicDesign) : nameof(DesignProjectStage.ShopDrawing);

    private static CompleteDesignStageResult StageResult(DesignReview review, string current, bool reused) =>
        new(new(review.Id, review.Stage.ToString(), review.Status.ToString(), review.RevisionNumber), current, reused);

    private static DesignReviewOperationException StageFilesChanged() =>
        new("Bộ tệp đã thay đổi. Hãy tải lại và kiểm tra.", "DESIGN_STAGE_FILES_CHANGED", 409);

    private static DesignReviewOperationException StageFeedbackOpen() =>
        new("Hãy trả lời các ý kiến cũ trước khi trình hoặc chốt.", "DESIGN_STAGE_FEEDBACK_OPEN", 422);

    private async Task EnsureEvidenceUnchangedAsync(DesignReview review, CancellationToken ct)
    {
        var documentIds = review.Documents.Select(item => item.ProjectDocumentId).ToList();
        var current = await db.ProjectDocuments.AsNoTracking().Where(item => documentIds.Contains(item.Id))
            .Select(item => new
            {
                item.Id,
                item.SourceEntityType,
                item.SourceRecordId,
                item.Sha256,
                item.SyncStatus,
                item.DeletedAt,
            }).ToListAsync(ct);
        var unchanged = current.Count == review.Documents.Count && review.Documents.All(snapshot =>
        {
            var document = current.SingleOrDefault(item => item.Id == snapshot.ProjectDocumentId);
            return document is not null && document.DeletedAt == null &&
                document.SyncStatus == ProjectDocumentSyncStatus.Synced &&
                document.SourceEntityType == snapshot.SourceEntityTypeSnapshot &&
                document.SourceRecordId == snapshot.SourceRecordIdSnapshot &&
                document.Sha256 == snapshot.Sha256Snapshot;
        });
        if (!unchanged)
            throw new DesignReviewOperationException(
                "Tài liệu trình đã thay đổi, bị xóa hoặc chưa đồng bộ; hãy tạo revision hồ sơ trình mới.");
    }

    private void ApplyVersion(DesignReview review, string version) =>
        CrmConcurrency.Apply(db, review, version);

    private static void Touch(DesignReview review, int userId)
    {
        review.UpdatedAt = DateTime.UtcNow;
        review.UpdatedByUserId = userId;
    }

    private async Task NotifyAsync(IEnumerable<int> userIds, string template, DesignReview review, CancellationToken ct)
    {
        try
        {
            await notifications.NotifyManyFromTemplateAsync(userIds, template,
                new Dictionary<string, string>
                {
                    ["title"] = review.Title,
                    ["stage"] = NotificationService.Label($"designProjects.stage.{review.Stage}"),
                    ["status"] = NotificationService.Label($"designProjects.reviews.status.{review.Status}"),
                }, "DesignReview", review.Id, $"/admin/design-reviews/{review.DesignProjectId}?reviewId={review.Id}");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to notify design review {ReviewId}", review.Id);
        }
    }

    private static DesignReviewResponse Map(DesignReview item, int callerUserId, bool canManage) => new()
    {
        Id = item.Id,
        DesignProjectId = item.DesignProjectId,
        Stage = item.Stage.ToString(),
        RevisionNumber = item.RevisionNumber,
        Title = item.Title,
        Status = item.Status.ToString(),
        DesignManagerUserId = item.DesignManagerUserId,
        DesignManagerName = item.DesignManager?.FullName ?? item.DesignManager?.Email,
        InternalSummary = item.InternalSummary,
        InternalSubmittedAt = item.InternalSubmittedAt,
        InternalReturnReason = item.InternalReturnReason,
        InternalReturnedAt = item.InternalReturnedAt.HasValue
            ? DateTime.SpecifyKind(item.InternalReturnedAt.Value, DateTimeKind.Utc) : null,
        ClientSubmittedAt = item.ClientSubmittedAt,
        ClientDecisionNote = item.ClientDecisionNote,
        ClientDecisionSpeaker = item.ClientDecisionSpeaker,
        ClientDecisionChannel = item.ClientDecisionChannel,
        ClientDecisionStatedOn = item.ClientDecisionStatedOn,
        ClientDecisionEvidenceSource = item.ClientDecisionEvidenceSource,
        ClientDecidedAt = item.ClientDecidedAt,
        ConceptRevisionId = item.ConceptRevisionId,
        ConceptOptionId = item.ConceptRevision?.ConceptOptionId,
        ClientAcceptanceDocumentId = item.ClientAcceptanceDocumentId,
        ClientAcceptanceSignedBy = item.ClientAcceptanceSignedBy,
        ClientAcceptanceSignedAt = item.ClientAcceptanceSignedAt.HasValue
            ? DateTime.SpecifyKind(item.ClientAcceptanceSignedAt.Value, DateTimeKind.Utc) : null,
        CanManage = canManage,
        CanComment = item.Status == DesignReviewStatus.InternalReview &&
            (canManage || item.Recipients.Any(recipient => recipient.UserId == callerUserId)),
        Recipients = item.Recipients.Select(recipient => new DesignReviewRecipientResponse
        {
            UserId = recipient.UserId,
            Name = recipient.User.FullName ?? recipient.User.Email,
            RoleCode = recipient.User.RoleEntity?.Code ?? recipient.User.Role.ToString(),
            RoleName = recipient.User.RoleEntity?.Name ?? recipient.User.Role.ToString(),
            RoleLabelKey = recipient.User.RoleEntity?.LabelKey,
            DepartmentId = recipient.User.Department is { IsActive: true } group ? group.Id : null,
            DepartmentLabelKey = recipient.User.Department is { IsActive: true } department ? department.LabelKey : null,
        }).ToList(),
        Comments = item.Comments.OrderBy(comment => comment.CreatedAt).Select(comment => new DesignReviewCommentResponse
        {
            Id = comment.Id,
            ProjectDocumentId = comment.ProjectDocumentId,
            AuthorUserId = comment.AuthorUserId,
            AuthorName = comment.Author.FullName ?? comment.Author.Email,
            Body = comment.Body,
            CreatedAt = comment.CreatedAt,
        }).ToList(),
        ProjectDocumentIds = item.Documents.Select(document => document.ProjectDocumentId).ToList(),
        Documents = item.Documents.Select(document => new DesignReviewDocumentResponse
        {
            ProjectDocumentId = document.ProjectDocumentId,
            OriginalFileName = document.ProjectDocument.OriginalFileName,
            SourceEntityType = document.SourceEntityTypeSnapshot,
            SourceRecordId = document.SourceRecordIdSnapshot,
            Sha256 = document.Sha256Snapshot,
        }).ToList(),
        RowVersion = Convert.ToBase64String(item.RowVersion),
    };
}
