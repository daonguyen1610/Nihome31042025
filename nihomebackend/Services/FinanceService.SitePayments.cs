using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed partial class FinanceService
{
    public const string SiteRequestPermission = "finance.payments.request";
    private const string ViewPaymentPermission = "finance.payments.view";
    private const int AttachmentLimit = 20;

    public async Task<IReadOnlyList<SitePaymentProjectOption>> ListSitePaymentProjectsAsync(int userId, CancellationToken ct)
    {
        var ids = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
        return await db.OperationalProjects.AsNoTracking().Where(item => ids.Contains(item.Id))
            .OrderBy(item => item.Code).Select(item => new SitePaymentProjectOption(item.Id, item.Code, item.Name)).ToListAsync(ct);
    }

    public async Task<PaymentReferencesResponse?> GetSitePaymentReferencesAsync(int projectId, int userId, CancellationToken ct) =>
        await CanAccessProjectAsync(projectId, userId, ct)
            ? await BuildPaymentReferencesAsync(userId, [projectId], projectId, ct) : null;

    public async Task<IReadOnlyList<PaymentRequestResponse>?> ListSitePaymentsAsync(int projectId, int userId, CancellationToken ct)
    {
        if (!await CanAccessProjectAsync(projectId, userId, ct)) return null;
        var rows = (await (await SitePaymentQueryAsync(projectId, userId, ct))
            .OrderByDescending(item => item.CreatedAt).ToListAsync(ct)).Select(MapPayment).ToList();
        await AttachPendingQsAsync(rows, ct);
        return rows;
    }

    public async Task<PaymentRequestResponse?> GetSitePaymentAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        if (!await CanAccessProjectAsync(projectId, userId, ct)) return null;
        var row = await (await SitePaymentQueryAsync(projectId, userId, ct)).SingleOrDefaultAsync(item => item.Id == id, ct);
        if (row is null) return null;
        var response = MapPayment(row);
        await AttachPendingQsAsync([response], ct);
        return response;
    }

    public async Task<PaymentRequestResponse?> CreateSitePaymentAsync(
        int projectId, PaymentRequestUpsertRequest request, int userId, CancellationToken ct) =>
        await CanAccessProjectAsync(projectId, userId, ct) ? await CreatePaymentAsync(request, userId, projectId, ct) : null;

    public Task<PaymentRequestResponse?> UpdateSitePaymentAsync(
        int projectId, int id, PaymentRequestUpsertRequest request, int userId, CancellationToken ct) =>
        UpdatePaymentAsync(id, request, userId, projectId, ct);

    public Task<PaymentRequestResponse?> SubmitSitePaymentAsync(
        int projectId, int id, FinanceTransitionRequest request, int userId, CancellationToken ct) =>
        TransitionPaymentAsync(id, request, userId, PaymentRequestStatus.UnderValidation, ct, projectId);

    public async Task<PaymentRequestResponse?> UploadSitePaymentAttachmentAsync(
        int projectId, int id, PaymentAttachmentUploadRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = await BeginPaymentWriteAsync(id, null, userId, ct);
        var payment = await FindSiteAttachmentDraftAsync(projectId, id, userId, ct);
        if (payment is null) return null;
        if (payment.Attachments.Any(item => item.RetryKey == request.RetryKey))
            return await GetPaymentAsync(id, ct);
        CrmConcurrency.EnsureMatches(payment.RowVersion, request.RowVersion);
        if (payment.Attachments.Count >= AttachmentLimit)
            throw new FinanceOperationException("Remove a document before uploading another.", "PAYMENT_FILE_LIMIT");
        var maxMb = await siteSettings!.GetUploadLimitMbAsync(UploadLimitKind.ProjectDocuments, ct);
        if (request.RetryKey == Guid.Empty || request.File is not { Length: > 0 } file || file.Length > maxMb * 1024L * 1024L)
            throw new FinanceOperationException("Choose a document within the project upload limit.", "PAYMENT_FILE_INVALID");

        ProjectDocument? stored = null;
        try
        {
            var document = await projectDocuments!.UploadAsync(projectId, new ProjectDocumentUploadRequest
            {
                File = file,
                Category = ProjectDocumentCategory.Finance,
                SourceModule = ProjectDocumentSourceModule.General,
                SourceRecordId = id,
            }, userId, canSeeAll: true, ct);
            if (document is null) return null;
            stored = db.ProjectDocuments.Local.Single(item => item.Id == document.Id);
            stored.SourceEntityType = nameof(PaymentRequestAttachment);
            // The shared Finance folder has broader readers than the payment record.
            stored.DesiredOperation = ProjectDocumentDesiredOperation.None;
            stored.NextSyncAttemptAt = null;
            payment.Attachments.Add(new PaymentRequestAttachment
            {
                FileName = document.OriginalFileName,
                ProjectDocumentId = document.Id,
                RetryKey = request.RetryKey,
            });
            payment.IsSiteRequest = true;
            payment.UpdatedAt = DateTime.UtcNow;
            await CrmConcurrency.SaveChangesAsync(db, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null && stored is not null)
                await SiteEvidenceFiles.DiscardUncommittedAsync(db, documentStorage!, logger!, transaction,
                    projectId, stored.Id, stored.LocalPath);
            throw;
        }
        return await GetPaymentAsync(id, ct);
    }

    public async Task<PaymentRequestResponse?> RemoveSitePaymentAttachmentAsync(
        int projectId, int id, int attachmentId, string rowVersion, int userId, CancellationToken ct)
    {
        await using var transaction = await BeginPaymentWriteAsync(id, null, userId, ct);
        var payment = await FindSiteAttachmentDraftAsync(projectId, id, userId, ct);
        if (payment is null) return null;
        CrmConcurrency.Apply(db, payment, rowVersion);
        var attachment = payment.Attachments.SingleOrDefault(item => item.Id == attachmentId && item.ProjectDocumentId.HasValue);
        if (attachment?.ProjectDocument is not { } document) return null;
        db.PaymentRequestAttachments.Remove(attachment);
        payment.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var retain = PaymentEvidence.Revisions(payment).Any(revision =>
            revision.Attachments.Any(item => item.ProjectDocumentId == document.Id));
        if (!retain)
        {
            await documentStaging!.StageExistingManagedFileDeleteAsync(projectId, document.SourceModule,
                nameof(PaymentRequestAttachment), document.SourceSlot!, id, document.LocalPath, userId, ct);
            await db.SaveChangesAsync(ct);
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (!retain && string.IsNullOrWhiteSpace(document.DriveFileId))
        {
            try { documentStorage!.DeleteOwned(projectId, document.LocalPath); }
            catch (IOException exception)
            {
                logger!.LogWarning(exception, "Cleanup of payment document {DocumentId} remains queued.", document.Id);
            }
            catch (UnauthorizedAccessException exception)
            {
                logger!.LogWarning(exception, "Cleanup of payment document {DocumentId} remains queued.", document.Id);
            }
        }
        return await GetPaymentAsync(id, ct);
    }

    public async Task<ProjectDocumentDownload?> DownloadPaymentAttachmentAsync(
        int id, int attachmentId, int? revisionNumber, int userId, CancellationToken ct)
    {
        var payment = await db.PaymentRequests.AsNoTracking().Include(item => item.Contract)
            .Include(item => item.Attachments).SingleOrDefaultAsync(item => item.Id == id, ct);
        if (payment?.Contract.OperationalProjectId is not int projectId || !await CanAccessProjectAsync(projectId, userId, ct))
            return null;
        var revision = revisionNumber.HasValue
            ? PaymentEvidence.Revisions(payment).SingleOrDefault(item => item.RevisionNumber == revisionNumber)
            : null;
        if (revisionNumber.HasValue && revision is null) return null;
        var accountant = revision is null ? payment.AssignedAccountantUserId : revision.AssignedAccountantUserId;
        var assigned = userId == accountant || userId == payment.AssignedAccountantUserId;
        if (!await permissions.HasAsync(userId, ViewPaymentPermission, ct) &&
            !await CanMutateSitePaymentAsync(payment, userId, ct) &&
            !(assigned && await permissions.HasAsync(userId, AccountantPermission, ct)))
            return null;

        var documentId = revision is null
            ? payment.Attachments.SingleOrDefault(item => item.Id == attachmentId)?.ProjectDocumentId
            : revision.Attachments.SingleOrDefault(item => item.Id == attachmentId)?.ProjectDocumentId;
        if (!documentId.HasValue || !await db.ProjectDocuments.AnyAsync(item => item.Id == documentId &&
                item.OperationalProjectId == projectId && item.SourceEntityType == nameof(PaymentRequestAttachment) &&
                item.SourceRecordId == id && item.DeletedAt == null, ct)) return null;
        return await projectDocuments!.DownloadLinkedAsync(projectId, documentId.Value, userId, ct);
    }

    private async Task<PaymentRequest?> FindSiteAttachmentDraftAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        if (!await CanAccessProjectAsync(projectId, userId, ct)) return null;
        var payment = await db.PaymentRequests.Include(item => item.Attachments).ThenInclude(item => item.ProjectDocument)
            .SingleOrDefaultAsync(item => item.Id == id && item.Contract.OperationalProjectId == projectId &&
                item.CreatedByUserId == userId, ct);
        if (payment is not null && payment.Status != PaymentRequestStatus.Draft)
            throw new FinanceOperationException("Only drafts can change documents.", "PAYMENT_FILE_DRAFT_ONLY", 409);
        return payment;
    }

    private async Task<IQueryable<PaymentRequest>> SitePaymentQueryAsync(int projectId, int userId, CancellationToken ct)
    {
        var query = PaymentQuery().Where(item => item.Contract.OperationalProjectId == projectId &&
            item.Contract.Direction == ContractDirection.Downstream);
        return await permissions.HasAsync(userId, ViewPaymentPermission, ct)
            ? query : query.Where(item => item.CreatedByUserId == userId);
    }

    private async Task<bool> CanAccessProjectAsync(int projectId, int userId, CancellationToken ct) =>
        (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).Contains(projectId);

    private async Task<bool> CanMutateSitePaymentAsync(PaymentRequest payment, int userId, CancellationToken ct) =>
        payment.CreatedByUserId == userId && await permissions.HasAsync(userId, SiteRequestPermission, ct);

    private async Task<IReadOnlySet<int>> SiteAccountantsAsync(int projectId, CancellationToken ct)
    {
        var candidates = await projectAccess.GetConstructionAssigneeIdsAsync(projectId, ct, "operations.projects.view.all");
        return (await permissions.FilterByRolePermissionsAsync(candidates.ToArray(),
            [AccountantPermission, "finance.payments.manage"], ct)).ToHashSet();
    }

    private async Task EnsureSiteSubmissionAsync(PaymentRequest payment, int userId, CancellationToken ct)
    {
        if (PaymentQsRules.Applies(payment.Contract) && payment.ConstructionQsBatchId is null) throw SiteQsRequired();
        if (payment.ConstructionQsBatchId is int qsId && !await ValidPaymentQsAsync(qsId, payment.ContractId, ct))
            throw new FinanceOperationException("Choose an active approved QS batch.", "QS_BATCH_INACTIVE");
        if (payment.AssignedAccountantUserId == userId || payment.Contract.OperationalProjectId is not int projectId ||
            !(await SiteAccountantsAsync(projectId, ct)).Contains(payment.AssignedAccountantUserId))
            throw SiteAccountantInvalid();
        if (!await db.PaymentRequestAttachments.AnyAsync(item => item.PaymentRequestId == payment.Id &&
                item.ProjectDocumentId.HasValue && item.ProjectDocument!.DeletedAt == null &&
                item.ProjectDocument.OperationalProjectId == payment.Contract.OperationalProjectId &&
                item.ProjectDocument.SourceRecordId == payment.Id &&
                item.ProjectDocument.SourceEntityType == nameof(PaymentRequestAttachment) &&
                item.ProjectDocument.SyncStatus != ProjectDocumentSyncStatus.Deleted &&
                item.ProjectDocument.SyncStatus != ProjectDocumentSyncStatus.Missing &&
                item.ProjectDocument.SyncStatus != ProjectDocumentSyncStatus.Damaged, ct))
            throw new FinanceOperationException("Upload at least one available document before submitting.", "PAYMENT_SITE_FILE_REQUIRED");
    }

    private static FinanceOperationException SiteQsRequired() =>
        new("Choose an active approved QS batch.", "PAYMENT_SITE_QS_REQUIRED");

    private static FinanceOperationException SiteAccountantInvalid() =>
        new("Choose an eligible accountant other than yourself.", "PAYMENT_SITE_ACCOUNTANT_INVALID");

    private static FinanceOperationException InternalAttachment() =>
        new("Upload documents through the attachment endpoint.", "PAYMENT_FILE_INTERNAL_PATH");
}

internal static class PaymentEvidence
{
    internal static IReadOnlyList<PaymentRequestRevisionResponse> Revisions(PaymentRequest payment) =>
        JsonSerializer.Deserialize<List<PaymentRequestRevisionResponse>>(payment.RevisionHistoryJson) ?? [];

    internal static async Task<bool> IsLinkedAsync(AppDbContext db, long documentId, CancellationToken ct)
    {
        if (await db.PaymentRequestAttachments.AnyAsync(item => item.ProjectDocumentId == documentId, ct)) return true;
        var paymentId = await db.ProjectDocuments.Where(item => item.Id == documentId &&
            item.SourceEntityType == nameof(PaymentRequestAttachment)).Select(item => item.SourceRecordId).SingleOrDefaultAsync(ct);
        if (!paymentId.HasValue) return false;
        var payment = await db.PaymentRequests.AsNoTracking().SingleOrDefaultAsync(item => item.Id == paymentId, ct);
        return payment is not null && Revisions(payment).Any(revision =>
            revision.Attachments.Any(item => item.ProjectDocumentId == documentId));
    }
}
