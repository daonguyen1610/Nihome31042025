using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.Services;

public sealed class ProjectDocumentService(
    AppDbContext db,
    IProjectDocumentStorageService storage,
    IGoogleDriveAdapter drive,
    IProjectDriveFolderService folders,
    IGoogleDriveSettingsStore driveSettings,
    IPermissionService? permissions = null,
    IProjectAccessService? access = null) : IProjectDocumentService, IProjectDocumentStagingService
{
    public const int MaxSyncAttempts = 3;
    private readonly IPermissionService permissionService = permissions ?? new PermissionService(db);
    private readonly IProjectAccessService projectAccess = access ?? new ProjectAccessService(db, permissions ?? new PermissionService(db));

    public async Task<IReadOnlyList<ProjectDocumentResponse>?> ListAsync(
        int projectId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var readable = await ReadableDocumentsAsync(projectId, callerUserId, canSeeAll, ct);
        if (readable is null) return null;
        var documents = await readable
            .OrderBy(document => document.Category).ThenByDescending(document => document.UpdatedAt).ToListAsync(ct);
        return documents.Select(Describe).ToList();
    }

    public async Task<IReadOnlyList<ProjectDocumentResponse>?> ListForDesignAsync(
        int projectId, int designProjectId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await db.DesignProjects.AsNoTracking().AnyAsync(design =>
            design.Id == designProjectId && design.OperationalProjectId == projectId, ct)) return null;
        if (!await projectAccess.CanViewDesignProjectAsync(callerUserId, designProjectId, ct)) return null;
        var readable = await ReadableDocumentsAsync(projectId, callerUserId, canSeeAll, ct);
        if (readable is null) return null;
        var hasSingleDesign = await db.DesignProjects.CountAsync(design => design.OperationalProjectId == projectId, ct) == 1;
        var disciplines = await projectAccess.GetAccessibleDesignDisciplinesAsync(callerUserId, designProjectId, ct);
        var documents = await ForDesignDossier(readable, designProjectId, hasSingleDesign, disciplines)
            .OrderBy(document => document.Category).ThenByDescending(document => document.UpdatedAt).ToListAsync(ct);
        return documents.Select(Describe).ToList();
    }

    private IQueryable<ProjectDocument> ForDesignDossier(IQueryable<ProjectDocument> documents, int dossierId,
        bool hasSingleDesign, IReadOnlySet<string>? disciplines)
    {
        var wholeDossier = disciplines is null;
        var codes = disciplines?.ToArray() ?? [];
        return documents.Where(document => document.SourceModule == ProjectDocumentSourceModule.Design &&
            (wholeDossier && document.SourceEntityType == null && hasSingleDesign ||
             wholeDossier && document.SourceEntityType == nameof(ConceptOption) && db.ConceptOptions.Any(source =>
                 source.Id == document.SourceRecordId && source.DesignProjectId == dossierId) ||
             document.SourceEntityType == nameof(BasicDesignDoc) && db.BasicDesignDocs.Any(source =>
                 source.Id == document.SourceRecordId && source.DesignProjectId == dossierId &&
                 (wholeDossier || codes.Contains(source.DisciplineCode))) ||
             document.SourceEntityType == nameof(ShopDrawing) && db.ShopDrawings.Any(source =>
                 source.Id == document.SourceRecordId && source.DesignProjectId == dossierId &&
                 (wholeDossier || codes.Contains(source.DisciplineCode)))));
    }

    private async Task<(IQueryable<long> Ids, bool WholeDossiers)> ReadableDesignDocumentIdsAsync(int projectId, int userId,
        IReadOnlyList<int> dossierIds, bool singleDossier, CancellationToken ct)
    {
        var documents = db.ProjectDocuments.Where(document => document.OperationalProjectId == projectId);
        var allowedIds = documents.Where(_ => false).Select(document => document.Id);
        var wholeDossiers = true;
        foreach (var dossierId in dossierIds)
        {
            var disciplines = await projectAccess.GetAccessibleDesignDisciplinesAsync(userId, dossierId, ct);
            wholeDossiers &= disciplines is null;
            allowedIds = allowedIds.Concat(ForDesignDossier(documents, dossierId, singleDossier, disciplines)
                .Select(document => document.Id));
        }
        return (allowedIds, wholeDossiers);
    }

    public async Task<ProjectDocumentResponse?> UploadAsync(
        int projectId, ProjectDocumentUploadRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await CanAccessProjectAsync(projectId, callerUserId, canSeeAll, ct)) return null;
        ValidateCategory(request.Category, allowUnclassified: false);
        if (request.CustomerId is int customerId)
            await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, customerId, ct);
        await ValidateMetadataAsync(projectId, request.SourceModule, request.SourceRecordId, request.CustomerId, request.ContractId, ct);
        await ValidateManualDesignSourceAsync(projectId, request, ct);
        var stored = await storage.StoreAsync(projectId, request.File, ct);
        try
        {
            var document = CreateDocument(projectId, request.Category, request.SourceModule,
                ProjectDocumentSourceType.ManualUpload, request.SourceRecordId, request.CustomerId,
                request.ContractId, stored, ProjectDocumentOrigin.Nicon, callerUserId);
            document.SourceEntityType = string.IsNullOrWhiteSpace(request.SourceEntityType)
                ? null
                : request.SourceEntityType.Trim();
            // A manual upload is a distinct file, even when several files share
            // one source record and have no local path (Drive-only storage).
            document.SourceSlot = $"manual-upload:{Guid.NewGuid():N}";
            document.NextSyncAttemptAt = (await driveSettings.GetRuntimeAsync(ct)).Enabled ? DateTime.UtcNow : null;
            db.ProjectDocuments.Add(document);
            await db.SaveChangesAsync(ct);
            return Map(document);
        }
        catch
        {
            storage.DeleteOwned(projectId, stored.LocalPath);
            throw;
        }
    }

    public async Task<ProjectDocument> StageExistingManagedFileAsync(
        int projectId, ProjectDocumentCategory category, ProjectDocumentSourceModule sourceModule,
        string sourceEntityType, string sourceSlot, long sourceRecordId, string localPath,
        string originalFileName, int? customerId, int? contractId, int? userId, CancellationToken ct = default)
    {
        ValidateCategory(category, allowUnclassified: false);
        if (string.IsNullOrWhiteSpace(sourceEntityType) || string.IsNullOrWhiteSpace(sourceSlot) || sourceRecordId <= 0)
            throw new ProjectDocumentValidationException("Định danh nguồn nội bộ của tệp dự án không hợp lệ.");
        if (customerId is int linkedCustomerId && await ArchivedRecordGuard.Locked<Customer>(db)
                .AnyAsync(x => x.Id == linkedCustomerId && x.ArchivedAt != null, ct))
            customerId = null;
        await ValidateMetadataAsync(projectId, sourceModule, sourceRecordId, customerId, contractId, ct);
        var stored = await storage.InspectExistingAsync(sourceModule, localPath.Trim(), originalFileName, ct);
        var normalizedEntityType = sourceEntityType.Trim();
        var normalizedSlot = sourceSlot.Trim();
        var existing = db.ProjectDocuments.Local.FirstOrDefault(document =>
            document.OperationalProjectId == projectId && document.SourceModule == sourceModule &&
            document.SourceEntityType == normalizedEntityType && document.SourceSlot == normalizedSlot &&
            document.SourceRecordId == sourceRecordId && document.LocalPath == stored.LocalPath)
            ?? await db.ProjectDocuments.FirstOrDefaultAsync(document =>
                document.OperationalProjectId == projectId && document.SourceModule == sourceModule &&
                document.SourceEntityType == normalizedEntityType && document.SourceSlot == normalizedSlot &&
                document.SourceRecordId == sourceRecordId && document.LocalPath == stored.LocalPath, ct);
        if (existing is not null)
        {
            if (existing.SyncStatus == ProjectDocumentSyncStatus.Deleted || existing.DesiredOperation == ProjectDocumentDesiredOperation.Delete)
            {
                existing.Category = category;
                existing.Generation++;
                existing.DesiredOperation = ProjectDocumentDesiredOperation.Upsert;
                existing.SyncStatus = ProjectDocumentSyncStatus.Pending;
                existing.SyncAttemptCount = 0;
                existing.NextSyncAttemptAt = DateTime.UtcNow;
                existing.SyncError = null;
                existing.DeletedAt = null;
                existing.DeletedByUserId = null;
                existing.UpdatedAt = DateTime.UtcNow;
                existing.UpdatedByUserId = userId;
            }
            return existing;
        }

        var document = CreateDocument(projectId, category, sourceModule,
            ProjectDocumentSourceType.ExistingManagedFile, sourceRecordId, customerId,
            contractId, stored, ProjectDocumentOrigin.Nicon, userId);
        document.SourceEntityType = normalizedEntityType;
        document.SourceSlot = normalizedSlot;
        db.ProjectDocuments.Add(document);
        return document;
    }

    public async Task<bool> StageExistingManagedFileDeleteAsync(int projectId, ProjectDocumentSourceModule sourceModule,
        string sourceEntityType, string sourceSlot, long sourceRecordId, string localPath, int? userId,
        CancellationToken ct = default)
    {
        var normalizedEntityType = sourceEntityType.Trim();
        var normalizedSlot = sourceSlot.Trim();
        var normalizedPath = localPath.Trim();
        var document = db.ProjectDocuments.Local.FirstOrDefault(item => item.OperationalProjectId == projectId &&
            item.SourceModule == sourceModule && item.SourceEntityType == normalizedEntityType &&
            item.SourceSlot == normalizedSlot && item.SourceRecordId == sourceRecordId && item.LocalPath == normalizedPath)
            ?? await db.ProjectDocuments.FirstOrDefaultAsync(item => item.OperationalProjectId == projectId &&
                item.SourceModule == sourceModule && item.SourceEntityType == normalizedEntityType &&
                item.SourceSlot == normalizedSlot && item.SourceRecordId == sourceRecordId &&
                item.LocalPath == normalizedPath, ct);
        if (document?.SyncStatus == ProjectDocumentSyncStatus.Processing)
            throw new ProjectDocumentConflictException("Tệp đang được đồng bộ. Vui lòng chờ lần xử lý hiện tại hoàn tất trước khi xoá.");
        if (document is null || document.DesiredOperation == ProjectDocumentDesiredOperation.Delete ||
            document.SyncStatus == ProjectDocumentSyncStatus.Deleted) return document is not null;
        if (sourceModule == ProjectDocumentSourceModule.Design && normalizedSlot == "file" &&
            normalizedEntityType is nameof(BasicDesignDoc) or nameof(ShopDrawing) &&
            await db.DesignReviews.AnyAsync(review => review.Status == DesignReviewStatus.SubmittedToClient &&
                review.Documents.Any(item => item.ProjectDocumentId == document.Id), ct))
            throw await LinkedEvidenceErrorAsync("DESIGN_REVIEW_DOCUMENT_SUBMITTED", ct);
        await EnsureConstructionEvidenceIsUnlinkedAsync(projectId, document.Id, ct);
        if (await db.ConstructionResourceRequests.AnyAsync(x => x.SupplyDocumentId == document.Id, ct))
            throw new ProjectDocumentValidationException("This document is supply evidence for a construction resource request and cannot be deleted.");
        document.DesiredOperation = ProjectDocumentDesiredOperation.Delete;
        document.SyncStatus = ProjectDocumentSyncStatus.Pending;
        document.SyncAttemptCount = 0;
        document.NextSyncAttemptAt = DateTime.UtcNow;
        document.SyncError = null;
        document.DeletedAt = DateTime.UtcNow;
        document.DeletedByUserId = userId;
        document.UpdatedAt = DateTime.UtcNow;
        document.UpdatedByUserId = userId;
        return true;
    }

    public async Task<bool> RetryExistingManagedFileAsync(int projectId, ProjectDocumentSourceModule sourceModule,
        string sourceEntityType, string sourceSlot, long sourceRecordId, string localPath, int? userId,
        CancellationToken ct = default)
    {
        var normalizedEntityType = sourceEntityType.Trim();
        var normalizedSlot = sourceSlot.Trim();
        var normalizedPath = localPath.Trim();
        var document = await db.ProjectDocuments.FirstOrDefaultAsync(item => item.OperationalProjectId == projectId &&
            item.SourceModule == sourceModule && item.SourceEntityType == normalizedEntityType &&
            item.SourceSlot == normalizedSlot && item.SourceRecordId == sourceRecordId &&
            item.LocalPath == normalizedPath, ct);
        if (document is null) return false;
        if (document.SyncStatus == ProjectDocumentSyncStatus.Processing)
            throw new ProjectDocumentConflictException("Tệp đang được đồng bộ. Vui lòng chờ lần xử lý hiện tại hoàn tất trước khi thử lại.");
        if (document.SyncStatus == ProjectDocumentSyncStatus.Missing && HasServerCopy(document))
        {
            PrepareNewDriveCopy(document);
            document.SyncAttemptCount = 0;
        }
        else if (document.DesiredOperation != ProjectDocumentDesiredOperation.Upsert ||
            document.SyncStatus is not (ProjectDocumentSyncStatus.Failed or ProjectDocumentSyncStatus.Pending) ||
            document.SyncAttemptCount >= MaxSyncAttempts)
            throw new ProjectDocumentValidationException("Tệp không thể được đưa lại vào hàng đợi đồng bộ dự án.");
        document.SyncStatus = ProjectDocumentSyncStatus.Pending;
        document.NextSyncAttemptAt = DateTime.UtcNow;
        document.SyncError = null;
        document.ClaimToken = null;
        document.ClaimExpiresAt = null;
        document.UpdatedAt = DateTime.UtcNow;
        document.UpdatedByUserId = userId;
        return true;
    }

    public async Task StageExistingManagedFilesMoveAsync(
        int? oldProjectId, int? newProjectId,
        IReadOnlyCollection<ProjectDocumentMoveDescriptor> files,
        int? userId, CancellationToken ct = default)
    {
        if (oldProjectId == newProjectId || files.Count == 0) return;

        foreach (var file in files)
        {
            if (newProjectId.HasValue)
            {
                await StageExistingManagedFileAsync(
                    newProjectId.Value, file.Category, file.SourceModule,
                    file.SourceEntityType, file.SourceSlot, file.SourceRecordId,
                    file.LocalPath, file.OriginalFileName, file.CustomerId,
                    file.ContractId, userId, ct);
            }

            if (oldProjectId.HasValue)
            {
                await StageExistingManagedFileDeleteAsync(
                    oldProjectId.Value, file.SourceModule, file.SourceEntityType,
                    file.SourceSlot, file.SourceRecordId, file.LocalPath, userId, ct);
            }
        }
    }

    public async Task<ProjectDocumentDownload?> DownloadAsync(
        int projectId, long documentId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var readable = await ReadableDocumentsAsync(projectId, callerUserId, canSeeAll, ct);
        return await DownloadFromAsync(readable, projectId, documentId, ct);
    }

    public async Task<ProjectDocumentDownload?> DownloadLinkedAsync(
        int projectId, long documentId, int callerUserId, CancellationToken ct = default)
    {
        var readable = await ReadableDocumentsAsync(projectId, callerUserId, canSeeAll: true, ct, linkedRecord: true);
        return await DownloadFromAsync(readable, projectId, documentId, ct);
    }

    private async Task<ProjectDocumentDownload?> DownloadFromAsync(
        IQueryable<ProjectDocument>? readable, int projectId, long documentId, CancellationToken ct)
    {
        if (readable is null) return null;
        var document = await readable.SingleOrDefaultAsync(item => item.Id == documentId, ct);
        if (document is null || !document.IsDownloadable) return null;
        var lost = document.SyncStatus is ProjectDocumentSyncStatus.Missing or ProjectDocumentSyncStatus.Damaged;
        // A locked PDF is always the server original: the Drive copy may have been edited.
        if ((lost || document.SourceSlot == LockedRecordPdfs.Slot) && HasServerCopy(document))
            return ServerCopy(projectId, document);
        if (document.SyncStatus == ProjectDocumentSyncStatus.Missing) throw new ProjectDocumentFileMissingException();
        var stagedManualUpload = document.SourceType == ProjectDocumentSourceType.ManualUpload &&
            document.DesiredOperation == ProjectDocumentDesiredOperation.Upsert &&
            !string.IsNullOrWhiteSpace(document.LocalPath);
        if (!stagedManualUpload && !string.IsNullOrWhiteSpace(document.DriveFileId))
        {
            return new ProjectDocumentDownload(
                document.OriginalFileName,
                document.ContentType,
                (destination, cancellationToken) => drive.DownloadAsync(document.DriveFileId, destination, cancellationToken));
        }
        return string.IsNullOrWhiteSpace(document.LocalPath) ? null : ServerCopy(projectId, document);
    }

    public async Task<ProjectDocumentResponse?> ClassifyAsync(
        int projectId, long documentId, ClassifyProjectDocumentRequest request, int callerUserId, bool canSeeAll,
        ClearDriveFolderAccess clearAccess, CancellationToken ct = default)
    {
        if (!await CanAccessProjectAsync(projectId, callerUserId, canSeeAll, ct)) return null;
        ValidateCategory(request.Category, allowUnclassified: false);
        if (IsFinanceFolder(request.Category) && !await CanOpenFinanceFoldersAsync(projectId, callerUserId, ct))
            throw new ProjectDocumentValidationException(FinanceFolderMessage, FinanceFolderCode);
        var document = await FindAsync(projectId, documentId, ct);
        if (document is null) return null;
        if (document.Category != ProjectDocumentCategory.Unclassified)
            throw new ProjectDocumentValidationException("Chỉ tệp chưa phân loại mới có thể được phân loại bằng thao tác này.");
        if (string.IsNullOrWhiteSpace(document.DriveFileId))
            throw new ProjectDocumentValidationException("Tệp chưa có trên Google Drive nên không thể phân loại.");
        var project = await db.OperationalProjects.SingleAsync(item => item.Id == projectId, ct);
        var destination = await folders.EnsureAsync(project, request.Category, callerUserId, ct);
        var previousFolderId = document.DriveFolderId;
        // Nobody who cannot read the file may still have the folder open when it arrives (FR-028). The lock is
        // held until the new category is saved, so no pass shares the folder in between.
        using var hold = await ProjectDriveAccessLock.AcquireAsync(projectId, ct);
        if (!await clearAccess(document, destination, ct))
            throw new ProjectDocumentValidationException(
                "Đang thu hồi quyền thư mục trên Drive. Hãy phân loại lại sau ít phút, nếu vẫn bị thì xem Cài đặt → Google Drive.");
        await drive.MoveAsync(document.DriveFileId, destination.DriveFolderId, ct);
        try
        {
            document.Category = request.Category;
            document.DriveFolderId = destination.DriveFolderId;
            document.DesiredOperation = ProjectDocumentDesiredOperation.None;
            document.SyncStatus = ProjectDocumentSyncStatus.Synced;
            document.SyncAttemptCount = 0;
            document.SyncError = null;
            document.UpdatedAt = DateTime.UtcNow;
            document.UpdatedByUserId = callerUserId;
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (!string.IsNullOrWhiteSpace(previousFolderId))
                await drive.MoveAsync(document.DriveFileId, previousFolderId, CancellationToken.None);
            throw;
        }
        return Map(document);
    }

    public async Task<ProjectDocumentResponse?> ResolveConflictAsync(
        int projectId, long documentId, ResolveProjectDocumentConflictRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await CanAccessProjectAsync(projectId, callerUserId, canSeeAll, ct)) return null;
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var document = await FindAsync(projectId, documentId, ct);
        if (document is null || !await CanChangeAsync(document, callerUserId, ct)) return null;
        if (document.ConflictState != ProjectDocumentConflictState.PendingConfirmation)
            throw new ProjectDocumentValidationException("Tệp không có xung đột đang chờ xác nhận.");
        if (!request.ConfirmKeepBoth)
            throw new ProjectDocumentValidationException("Phải xác nhận giữ cả hai phiên bản để giải quyết xung đột an toàn.");
        var linkedId = document.ConflictWithDocumentId ?? document.Id;
        var conflictDocuments = await db.ProjectDocuments.Where(item =>
            item.Id == document.Id || item.Id == linkedId || item.ConflictWithDocumentId == linkedId).ToListAsync(ct);
        if (conflictDocuments.Any(item => item.OperationalProjectId != projectId ||
            item.SourceModule != document.SourceModule || item.SourceEntityType != document.SourceEntityType ||
            item.SourceRecordId != document.SourceRecordId))
            throw new ProjectDocumentValidationException("Các phiên bản xung đột không thuộc cùng hồ sơ nguồn; hãy liên hệ quản trị viên để kiểm tra liên kết.");
        await EnsureSourceSurveyActiveAsync(document, ct);
        var now = DateTime.UtcNow;
        foreach (var conflictDocument in conflictDocuments)
        {
            conflictDocument.ConflictState = ProjectDocumentConflictState.None;
            if (conflictDocument.ConflictWithDocumentId.HasValue)
            {
                conflictDocument.SyncStatus = ProjectDocumentSyncStatus.Synced;
                conflictDocument.DesiredOperation = ProjectDocumentDesiredOperation.None;
            }
            else if (conflictDocument.SyncStatus == ProjectDocumentSyncStatus.Conflict)
            {
                conflictDocument.SyncStatus = conflictDocument.DesiredOperation == ProjectDocumentDesiredOperation.Upsert
                    ? ProjectDocumentSyncStatus.Pending
                    : ProjectDocumentSyncStatus.Synced;
            }
            conflictDocument.UpdatedAt = now;
            conflictDocument.UpdatedByUserId = callerUserId;
        }
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(document);
    }

    public async Task<bool> DeleteAsync(
        int projectId, long documentId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await CanAccessProjectAsync(projectId, callerUserId, canSeeAll, ct)) return false;
        var optionId = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.Id == documentId && item.OperationalProjectId == projectId &&
                item.SourceEntityType == nameof(ConceptOption))
            .Select(item => item.SourceRecordId).SingleOrDefaultAsync(ct);
        await using var transaction = optionId.HasValue
            ? await ConceptDossierTransaction.BeginAsync(db, checked((int)optionId.Value), ct)
            : db.Database.CurrentTransaction == null ? await RecordArchiving.BeginSerializableAsync(db, ct) : null;
        if (!optionId.HasValue) await ProjectMutationLock.AcquireAsync(db, projectId, ct);
        var document = await FindAsync(projectId, documentId, ct);
        if (document is null || !await CanChangeAsync(document, callerUserId, ct)) return false;
        await EnsureConstructionEvidenceIsUnlinkedAsync(projectId, documentId, ct);
        if (await db.DesignReviews.AnyAsync(review => review.ClientAcceptanceDocumentId == documentId, ct))
            throw await LinkedEvidenceErrorAsync("DESIGN_ACCEPTANCE_DOCUMENT_LINKED", ct);
        if (await db.ConceptArtifacts.AnyAsync(item => item.ProjectDocumentId == documentId &&
                item.ConceptRevision.FrozenAt != null, ct) ||
            await db.DesignReviews.AnyAsync(review => review.Stage == DesignReviewStage.Concept &&
                review.ClientSubmittedAt != null && review.Documents.Any(item => item.ProjectDocumentId == documentId), ct))
            throw new ProjectDocumentValidationException("Hồ sơ Concept đã trình và biên bản nghiệm thu phải được giữ nguyên; hãy tạo revision mới.");
        if (await db.ConstructionResourceRequests.AnyAsync(x => x.SupplyDocumentId == documentId, ct))
            throw new ProjectDocumentValidationException("This document is supply evidence for a construction resource request and cannot be deleted.");
        if (await db.RfqDocuments.AnyAsync(link => link.ProjectDocumentId == documentId, ct))
            throw new ProjectDocumentValidationException("Tệp là bằng chứng RFQ/báo giá; không thể xoá tài liệu đã liên kết.");
        if (document.SourceType == ProjectDocumentSourceType.ExistingManagedFile)
            throw new ProjectDocumentValidationException(
                "Tệp thuộc bản ghi nghiệp vụ nguồn; vui lòng xoá hoặc thay thế tệp tại chức năng đã tạo tệp.");
        if (document.SyncStatus == ProjectDocumentSyncStatus.Processing)
            throw new ProjectDocumentConflictException("Tệp đang được đồng bộ. Vui lòng chờ lần xử lý hiện tại hoàn tất trước khi xoá.");
        document.DesiredOperation = ProjectDocumentDesiredOperation.Delete;
        document.SyncStatus = ProjectDocumentSyncStatus.Pending;
        document.SyncAttemptCount = 0;
        document.NextSyncAttemptAt = DateTime.UtcNow;
        document.SyncError = null;
        document.DeletedAt = DateTime.UtcNow;
        document.DeletedByUserId = callerUserId;
        document.UpdatedAt = DateTime.UtcNow;
        document.UpdatedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (string.IsNullOrWhiteSpace(document.DriveFileId))
        {
            try
            {
                storage.DeleteOwned(projectId, document.LocalPath);
                document.LocalPath = string.Empty;
                document.SyncStatus = ProjectDocumentSyncStatus.Deleted;
                document.DesiredOperation = ProjectDocumentDesiredOperation.None;
                document.NextSyncAttemptAt = null;
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                // Keep the durable delete intent visible and retryable.
                document.SyncStatus = ProjectDocumentSyncStatus.Failed;
                document.DesiredOperation = ProjectDocumentDesiredOperation.Delete;
                document.SyncError = "Không xóa được bản lưu trên host; hãy thử xóa lại.";
                await db.SaveChangesAsync(CancellationToken.None);
                throw;
            }
        }
        return true;
    }

    public async Task<ProjectDocumentResponse?> RetryAsync(
        int projectId, long documentId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await CanAccessProjectAsync(projectId, callerUserId, canSeeAll, ct)) return null;
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var readable = await ReadableDocumentsAsync(projectId, callerUserId, canSeeAll, ct);
        if (readable is null) return null;
        var document = await readable.AsTracking().SingleOrDefaultAsync(item => item.Id == documentId, ct);
        if (document is null) return null;
        await EnsureSourceSurveyActiveAsync(document, ct);
        if (document.SyncStatus == ProjectDocumentSyncStatus.Processing)
            throw new ProjectDocumentConflictException("Tệp đang được đồng bộ. Vui lòng chờ trước khi thử lại.");
        if (document.SyncStatus == ProjectDocumentSyncStatus.Missing)
        {
            if (!HasServerCopy(document)) throw new ProjectDocumentFileMissingException();
            PrepareNewDriveCopy(document);
        }
        else if (document.SyncStatus is not
            (ProjectDocumentSyncStatus.Failed or ProjectDocumentSyncStatus.Pending))
            throw new ProjectDocumentValidationException(
                "Chỉ tệp đang chờ, đồng bộ lỗi hoặc không còn trên Drive mà máy chủ còn bản gốc mới có thể gửi lại.");
        document.SyncStatus = ProjectDocumentSyncStatus.Pending;
        document.SyncAttemptCount = 0;
        document.NextSyncAttemptAt = DateTime.UtcNow;
        document.SyncError = null;
        document.ClaimToken = null;
        document.ClaimExpiresAt = null;
        document.UpdatedAt = DateTime.UtcNow;
        document.UpdatedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(document);
    }

    // Survey files are written through SourceRecordId, which the archive save guard cannot follow.
    private async Task EnsureSourceSurveyActiveAsync(ProjectDocument document, CancellationToken ct)
    {
        if (document.SourceModule != ProjectDocumentSourceModule.Survey ||
            document.SourceEntityType != EntityTypes.SurveyMedia) return;
        RecordArchiving.EnsureActive(await db.SurveyMedia.Where(media => media.Id == document.SourceRecordId)
            .Select(media => media.Survey.ArchivedAt).SingleOrDefaultAsync(ct));
    }

    private async Task EnsureConstructionEvidenceIsUnlinkedAsync(int projectId, long documentId, CancellationToken ct)
    {
        if (await IsConstructionEvidenceAsync(db, projectId, documentId, ct))
            throw await LinkedEvidenceErrorAsync("CONSTRUCTION_EVIDENCE_LINKED", ct);
    }

    private async Task<ProjectDocumentValidationException> LinkedEvidenceErrorAsync(string code, CancellationToken ct)
    {
        var message = await db.Translations.Where(x => x.Key == "error." + code && x.LanguageCode == "vi")
            .Select(x => x.Value).FirstOrDefaultAsync(ct);
        return new ProjectDocumentValidationException(message ?? code, code);
    }

    internal static async Task<bool> IsDeletionEvidenceAsync(AppDbContext db, int projectId, long documentId, CancellationToken ct) =>
        await IsConstructionEvidenceAsync(db, projectId, documentId, ct) ||
        await db.ConstructionResourceRequests.AnyAsync(item => item.SupplyDocumentId == documentId, ct) ||
        await db.QaQcDossierReviews.AnyAsync(item => item.SignedDocumentId == documentId, ct) ||
        await db.ConstructionPreparations.AnyAsync(item => item.OperationalProjectId == projectId &&
            (item.WbsBaselineDocumentId == documentId || item.ScheduleBaselineDocumentId == documentId ||
             item.SCurveBaselineDocumentId == documentId || item.BchOrganizationDocumentId == documentId ||
             item.ResourcePlanDocumentId == documentId || item.BudgetBaselineDocumentId == documentId ||
             item.SiteHandoverDocumentId == documentId || item.MethodStatementDocumentId == documentId ||
             item.HsePlanDocumentId == documentId || item.QualityPlanDocumentId == documentId), ct);

    private static async Task<bool> IsConstructionEvidenceAsync(AppDbContext db, int projectId, long documentId, CancellationToken ct) =>
        await db.QaQcDossierEvidence.AnyAsync(item => item.ProjectDocumentId == documentId, ct) ||
        await db.PunchEvidence.AnyAsync(item => item.ProjectDocumentId == documentId, ct) ||
        await db.SiteDiaryPhotos.AnyAsync(item => item.ProjectDocumentId == documentId, ct) ||
        await PaymentEvidence.IsLinkedAsync(db, documentId, ct) ||
        await db.HseViolationEvidences.AnyAsync(item => item.ProjectDocumentId == documentId, ct) ||
        await db.ConstructionQsBatchEvidence.AnyAsync(item => item.ProjectDocumentId == documentId, ct) ||
        await IsPreparationChangeEvidenceAsync(db, projectId, documentId, ct) ||
        await IsScheduleExtensionEvidenceAsync(db, projectId, documentId, ct) ||
        await db.VariationOrders.AnyAsync(item => item.ClientConfirmationDocumentId == documentId, ct);

    private static async Task<bool> IsPreparationChangeEvidenceAsync(AppDbContext db, int projectId,
        long documentId, CancellationToken ct)
    {
        var pending = await db.ConstructionPreparationChanges.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OperationalProjectId == projectId && x.Status == ConstructionPreparationChange.Pending, ct);
        return pending != null &&
            ConstructionOperationsService.PreparationDocumentIds(pending.Proposal()).Contains(documentId);
    }

    // Extension requests keep their evidence ids as JSON, so the match runs in memory over one project's requests.
    private static async Task<bool> IsScheduleExtensionEvidenceAsync(AppDbContext db, int projectId, long documentId, CancellationToken ct) =>
        (await db.ScheduleExtensionRequests.AsNoTracking().Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.EvidenceDocumentIdsJson).ToListAsync(ct))
        .Any(json => JsonSerializer.Deserialize<List<long>>(json)!.Contains(documentId));

    private async Task<bool> CanAccessProjectAsync(int projectId, int callerUserId, bool canSeeAll, CancellationToken ct) =>
        await db.OperationalProjects.AsNoTracking().AnyAsync(project => project.Id == projectId &&
            (canSeeAll || project.ProjectManagerUserId == callerUserId || project.CreatedByUserId == callerUserId), ct);

    internal static readonly ProjectDocumentCategory[] FinanceFolders =
        [ProjectDocumentCategory.FinanceContracts, ProjectDocumentCategory.Finance];

    internal const string FinanceFolderCode = "PROJECT_DOCUMENT_FINANCE_FOLDER";
    internal const string FinanceFolderMessage =
        "Cần quyền xem thanh toán để đưa tệp vào thư mục hợp đồng hoặc tài chính. Đính tệp ở màn hình Hợp đồng hoặc hồ sơ nguồn.";

    private static bool IsFinanceFolder(ProjectDocumentCategory category) => FinanceFolders.Contains(category);

    // 02_HopDong and 07_TaiChinh need the payment permission or being the Project's PM (FR-010).
    // Creating the Project or seeing every Project does not open them.
    public async Task<bool> CanOpenFinanceFoldersAsync(int projectId, int userId, CancellationToken ct = default) =>
        (await permissionService.GetForUserAsync(userId, ct)).Contains("finance.payments.view") ||
        await db.OperationalProjects.AsNoTracking().AnyAsync(
            project => project.Id == projectId && project.ProjectManagerUserId == userId, ct);

    private async Task<bool> CanChangeAsync(ProjectDocument document, int userId, CancellationToken ct) =>
        !IsFinanceFolder(document.Category) ||
        await CanOpenFinanceFoldersAsync(document.OperationalProjectId, userId, ct);

    /// <summary>
    /// What one person reads in a project on the web, deleted rows included because their
    /// files may still sit on Drive (FR-026). Empty for someone with no access.
    /// </summary>
    public async Task<(IReadOnlySet<ProjectDocumentCategory> Categories, IReadOnlySet<long> DocumentIds)> ReadScopeAsync(
        int projectId, int userId, CancellationToken ct = default)
    {
        var codes = await permissionService.GetForUserAsync(userId, ct);
        // The web opens Project documents only with this permission, so Drive asks for it too (FR-026).
        var readable = codes.Contains("operations.projects.view")
            ? await ReadableDocumentsAsync(projectId, userId, canSeeAll: false, ct, includeDeleted: true)
            : null;
        if (readable is null) return (new HashSet<ProjectDocumentCategory>(), new HashSet<long>());
        IEnumerable<ProjectDocumentCategory> categories = await CanAccessProjectAsync(projectId, userId, canSeeAll: false, ct)
            ? Enum.GetValues<ProjectDocumentCategory>()
            : ReadableCategories(codes);
        if (!await CanOpenFinanceFoldersAsync(projectId, userId, ct))
            categories = categories.Where(category => !IsFinanceFolder(category));
        return (categories.ToHashSet(), (await readable.Select(item => item.Id).ToListAsync(ct)).ToHashSet());
    }

    private static List<ProjectDocumentCategory> ReadableCategories(IReadOnlySet<string> codes)
    {
        bool Has(params string[] required) => required.Any(codes.Contains);
        var categories = new List<ProjectDocumentCategory>();
        if (Has("crm.opportunities.view")) categories.Add(ProjectDocumentCategory.CrmPreDesign);
        if (Has("crm.surveys.view")) categories.Add(ProjectDocumentCategory.Survey);
        if (Has("design.concepts.view")) categories.Add(ProjectDocumentCategory.DesignConcept);
        if (Has("design.basic.view")) categories.Add(ProjectDocumentCategory.DesignBasic);
        if (Has("design.shop.view")) categories.Add(ProjectDocumentCategory.DesignShopDrawing);
        if (Has("permit.checklists.view")) categories.Add(ProjectDocumentCategory.LegalPermits);
        var acceptanceViewer = Has("construction.acceptance.view", "construction.qa-qc.view", "construction.qs.view");
        if (acceptanceViewer) categories.Add(ProjectDocumentCategory.ConstructionAcceptance);
        if (acceptanceViewer || Has("construction.handover.view", "construction.asbuilt.view", "operations.complaints.view", "operations.complaints.view.all"))
            categories.Add(ProjectDocumentCategory.Handover);
        if (acceptanceViewer || Has("construction.cm-preparation.view"))
            categories.Add(ProjectDocumentCategory.ConstructionPreparation);
        if (Has("design.ifc.view")) categories.Add(ProjectDocumentCategory.DesignIfc);
        if (Has("construction.diary.view")) categories.Add(ProjectDocumentCategory.ConstructionDiary);
        if (Has("construction.hse.view")) categories.Add(ProjectDocumentCategory.Hse);
        if (Has("construction.qs.view")) categories.Add(ProjectDocumentCategory.QuantitySurvey);
        if (Has("proc.material-requests.view", "proc.resource-requests.view")) categories.Add(ProjectDocumentCategory.Procurement);
        if (Has("finance.payments.view"))
        {
            categories.Add(ProjectDocumentCategory.FinanceContracts);
            categories.Add(ProjectDocumentCategory.Finance);
        }
        return categories;
    }

    private async Task<IQueryable<ProjectDocument>?> ReadableDocumentsAsync(
        int projectId, int userId, bool canSeeAll, CancellationToken ct, bool includeDeleted = false,
        bool linkedRecord = false)
    {
        var query = db.ProjectDocuments.AsNoTracking()
            .Include(item => item.OperationalProject).ThenInclude(project => project.Customer)
            .Where(item => item.OperationalProjectId == projectId &&
            (includeDeleted || item.SyncStatus != ProjectDocumentSyncStatus.Deleted));
        if (!linkedRecord) query = query.Where(item => item.SourceEntityType != nameof(SiteDiaryPhoto) &&
            item.SourceEntityType != nameof(PaymentRequestAttachment));
        var codes = await permissionService.GetForUserAsync(userId, ct);
        if (!HseFineService.CanRead(codes))
            query = query.Where(item => !db.HseViolationEvidences.Any(e => e.ProjectDocumentId == item.Id &&
                e.Kind == HseEvidenceKind.FineDocument));
        // A locked record's PDF needs that record's own view permission, whoever asks (FR-022).
        var lockedTypes = LockedRecordPdfs.ViewPermissions.Where(pair => codes.Contains(pair.Value))
            .Select(pair => pair.Key).ToList();
        if (await CanAccessProjectAsync(projectId, userId, canSeeAll, ct))
        {
            // A file attached to a record the caller already may open stays readable through that record.
            if (!linkedRecord && !await CanOpenFinanceFoldersAsync(projectId, userId, ct))
                query = query.Where(item => item.SourceSlot == LockedRecordPdfs.Slot ||
                    item.Category != ProjectDocumentCategory.FinanceContracts &&
                    item.Category != ProjectDocumentCategory.Finance);
            return query.Where(item => item.SourceSlot != LockedRecordPdfs.Slot ||
                lockedTypes.Contains(item.SourceEntityType!));
        }
        var now = DateTime.UtcNow;
        var isOperationalMember = await db.OperationalProjectMembers.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId && item.UserId == userId && item.User.IsActive &&
            item.DesignProjectId == null &&
            item.StartedAt <= now && item.EndedAt == null, ct);
        if (!isOperationalMember)
        {
            var assignedDesignIds = await db.DesignProjects.Where(design => design.OperationalProjectId == projectId &&
                (design.ProjectManagerUserId == userId || design.DesignLeadUserId == userId ||
                 db.OperationalProjectMembers.Any(member => member.DesignProjectId == design.Id &&
                     member.UserId == userId && member.StartedAt <= now && member.EndedAt == null && member.User.IsActive)))
                .Select(design => design.Id).ToListAsync(ct);
            if (assignedDesignIds.Count == 0) return null;
            var hasSingleDesign = await db.DesignProjects.CountAsync(design => design.OperationalProjectId == projectId, ct) == 1;
            var (allowedIds, _) = await ReadableDesignDocumentIdsAsync(projectId, userId, assignedDesignIds, hasSingleDesign, ct);
            return query.Where(item => allowedIds.Contains(item.Id) &&
                (item.Category == ProjectDocumentCategory.DesignConcept ||
                 item.Category == ProjectDocumentCategory.DesignBasic ||
                 item.Category == ProjectDocumentCategory.DesignShopDrawing));
        }

        bool Has(params string[] required) => required.Any(codes.Contains);
        var categories = ReadableCategories(codes);

        var sources = new List<ProjectDocumentSourceModule> { ProjectDocumentSourceModule.General };
        if (Has("crm.opportunities.view", "crm.contracts.view")) sources.Add(ProjectDocumentSourceModule.Crm);
        if (Has("crm.surveys.view")) sources.Add(ProjectDocumentSourceModule.Survey);
        if (Has("design.concepts.view", "design.basic.view", "design.shop.view")) sources.Add(ProjectDocumentSourceModule.Design);
        if (Has("permit.checklists.view")) sources.Add(ProjectDocumentSourceModule.Legal);
        if (Has("construction.qa-qc.view", "construction.qs.view", "construction.diary.view"))
            sources.Add(ProjectDocumentSourceModule.Construction);
        if (Has("construction.acceptance.view")) sources.Add(ProjectDocumentSourceModule.Acceptance);
        if (Has("construction.handover.view")) sources.Add(ProjectDocumentSourceModule.Handover);
        if (Has("operations.complaints.view", "operations.complaints.view.all")) sources.Add(ProjectDocumentSourceModule.Complaint);
        query = query.Where(item => item.SourceSlot == LockedRecordPdfs.Slot
            ? lockedTypes.Contains(item.SourceEntityType!)
            : categories.Contains(item.Category) && sources.Contains(item.SourceModule));
        var allowedDesignIds = (await projectAccess.GetAccessibleDesignProjectIdsAsync(userId, ct)).ToArray();
        var projectDesignIds = await db.DesignProjects.Where(design => design.OperationalProjectId == projectId)
            .Select(design => design.Id).ToListAsync(ct);
        var (readableDesignIds, wholeDossiers) = await ReadableDesignDocumentIdsAsync(projectId, userId,
            projectDesignIds.Where(allowedDesignIds.Contains).ToArray(), projectDesignIds.Count == 1, ct);
        // A deleted row may point at a dossier that no longer exists. Someone who may open
        // every dossier of the project keeps it readable, so it does not close the folder forever.
        var allDossiers = includeDeleted && wholeDossiers && projectDesignIds.All(allowedDesignIds.Contains);
        return query.Where(item => item.SourceModule != ProjectDocumentSourceModule.Design ||
            allDossiers && item.SyncStatus == ProjectDocumentSyncStatus.Deleted && item.SourceEntityType != null ||
            readableDesignIds.Contains(item.Id));
    }

    private async Task ValidateMetadataAsync(int projectId, ProjectDocumentSourceModule sourceModule,
        long? sourceRecordId, int? customerId, int? contractId, CancellationToken ct)
    {
        if (!Enum.IsDefined(sourceModule)) throw new ProjectDocumentValidationException("Phân hệ nguồn không hợp lệ.");
        if (sourceModule != ProjectDocumentSourceModule.General && !sourceRecordId.HasValue)
            throw new ProjectDocumentValidationException("Mã bản ghi nguồn là bắt buộc khi chọn phân hệ nguồn.");
        var project = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => new { item.CustomerId }).SingleAsync(ct);
        if (customerId.HasValue && customerId.Value != project.CustomerId)
            throw new ProjectDocumentValidationException("Khách hàng nguồn không thuộc dự án đã chọn.");
        var trackedContract = contractId.HasValue
            ? db.Contracts.Local.FirstOrDefault(contract => contract.Id == contractId.Value)
            : null;
        if (contractId.HasValue &&
            (trackedContract is not null
                ? trackedContract.OperationalProjectId != projectId
                : !await db.Contracts.AsNoTracking().AnyAsync(contract =>
                    contract.Id == contractId && contract.OperationalProjectId == projectId, ct)))
            throw new ProjectDocumentValidationException("Hợp đồng nguồn không thuộc dự án đã chọn.");
    }

    private async Task ValidateManualDesignSourceAsync(
        int projectId, ProjectDocumentUploadRequest request, CancellationToken ct)
    {
        if (request.SourceModule != ProjectDocumentSourceModule.Design)
        {
            if (!string.IsNullOrWhiteSpace(request.SourceEntityType))
                throw new ProjectDocumentValidationException(
                    "Loại bản ghi nguồn chỉ được khai báo cho tài liệu phân hệ Thiết kế.");
            return;
        }

        var sourceType = request.SourceEntityType?.Trim();
        if (string.IsNullOrWhiteSpace(sourceType) || !request.SourceRecordId.HasValue)
            throw new ProjectDocumentValidationException(
                "Tài liệu Thiết kế phải gắn với đúng hồ sơ nguồn Thiết kế ý tưởng, Thiết kế cơ sở hoặc Thiết kế chi tiết.");

        if (!await db.DesignProjects.AnyAsync(item => item.OperationalProjectId == projectId, ct))
            throw new ProjectDocumentValidationException("Dự án chưa có Dự án Thiết kế liên kết.");

        if (request.SourceRecordId.Value > int.MaxValue)
            throw new ProjectDocumentValidationException("Mã hồ sơ nguồn Thiết kế không hợp lệ.");
        var recordId = (int)request.SourceRecordId.Value;
        var valid = sourceType switch
        {
            nameof(ConceptOption) => request.Category == ProjectDocumentCategory.DesignConcept &&
                await db.ConceptOptions.AsNoTracking().AnyAsync(item =>
                    item.Id == recordId && item.DesignProject.OperationalProjectId == projectId, ct),
            nameof(BasicDesignDoc) => request.Category == ProjectDocumentCategory.DesignBasic &&
                await db.BasicDesignDocs.AsNoTracking().AnyAsync(item =>
                    item.Id == recordId && item.DesignProject.OperationalProjectId == projectId, ct),
            nameof(ShopDrawing) => request.Category == ProjectDocumentCategory.DesignShopDrawing &&
                await db.ShopDrawings.AsNoTracking().AnyAsync(item =>
                    item.Id == recordId && item.DesignProject.OperationalProjectId == projectId, ct),
            _ => false,
        };
        if (!valid)
            throw new ProjectDocumentValidationException(
                "Hồ sơ nguồn không thuộc đúng Dự án hoặc category giai đoạn Thiết kế.");
    }

    private Task<ProjectDocument?> FindAsync(int projectId, long documentId, CancellationToken ct) =>
        db.ProjectDocuments.FirstOrDefaultAsync(document => document.Id == documentId &&
            document.OperationalProjectId == projectId && document.SyncStatus != ProjectDocumentSyncStatus.Deleted, ct);

    private static void ValidateCategory(ProjectDocumentCategory category, bool allowUnclassified)
    {
        if (!Enum.IsDefined(category) || !allowUnclassified && category == ProjectDocumentCategory.Unclassified)
            throw new ProjectDocumentValidationException("Danh mục tệp không hợp lệ; vui lòng chọn một trong chín danh mục dự án.");
    }

    private static ProjectDocument CreateDocument(int projectId, ProjectDocumentCategory category,
        ProjectDocumentSourceModule sourceModule, ProjectDocumentSourceType sourceType, long? sourceRecordId,
        int? customerId, int? contractId, StoredProjectDocument stored, ProjectDocumentOrigin origin, int? userId)
    {
        var now = DateTime.UtcNow;
        return new ProjectDocument
        {
            OperationalProjectId = projectId,
            Category = category,
            SourceModule = sourceModule,
            SourceType = sourceType,
            SourceRecordId = sourceRecordId,
            CustomerId = customerId,
            ContractId = contractId,
            LocalPath = stored.LocalPath,
            OriginalFileName = stored.OriginalFileName,
            ContentType = stored.ContentType,
            Size = stored.Size,
            Sha256 = stored.Sha256,
            Origin = origin,
            Generation = 1,
            DesiredOperation = ProjectDocumentDesiredOperation.Upsert,
            SyncStatus = ProjectDocumentSyncStatus.Pending,
            NextSyncAttemptAt = now,
            CreatedAt = now,
            CreatedByUserId = userId,
            UpdatedAt = now,
            UpdatedByUserId = userId,
        };
    }

    // The screen offers Download and Send again for a lost file, so the server file must really be there.
    private ProjectDocumentResponse Describe(ProjectDocument document)
    {
        var response = Map(document);
        if (document.SyncStatus is ProjectDocumentSyncStatus.Missing or ProjectDocumentSyncStatus.Damaged)
            response.HasServerCopy = HasServerCopy(document);
        return response;
    }

    // A new copy: the lost Drive file stays where it is, so restoring it later destroys nothing.
    private static void PrepareNewDriveCopy(ProjectDocument document)
    {
        document.DesiredOperation = ProjectDocumentDesiredOperation.Upsert;
        document.Generation++;
        document.DriveFileId = null;
        document.DriveFolderId = null;
        document.DriveWebViewLink = null;
        document.DriveVersion = null;
        document.DriveModifiedAt = null;
    }

    private ProjectDocumentDownload ServerCopy(int projectId, ProjectDocument document) => new(
        document.OriginalFileName,
        document.ContentType,
        async (destination, cancellationToken) =>
        {
            await using var source = storage.OpenRead(projectId, document.LocalPath);
            await source.CopyToAsync(destination, cancellationToken);
        });

    private bool HasServerCopy(ProjectDocument document)
    {
        if (string.IsNullOrWhiteSpace(document.LocalPath)) return false;
        try
        {
            using var content = storage.OpenRead(document.OperationalProjectId, document.LocalPath);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            ProjectDocumentValidationException)
        {
            return false;
        }
    }

    internal static ProjectDocumentResponse Map(ProjectDocument document) => new()
    {
        Id = document.Id,
        OperationalProjectId = document.OperationalProjectId,
        Category = document.Category.ToString(),
        SourceModule = document.SourceModule.ToString(),
        SourceType = document.SourceType.ToString(),
        SourceEntityType = document.SourceEntityType,
        SourceSlot = document.SourceSlot,
        SourceRecordId = document.SourceRecordId,
        CustomerId = document.CustomerId,
        // The name belongs to the document's own link, which is always the project's customer when set.
        // A file added after the archive carries no link, so the project's archived customer is named.
        CustomerName = document.CustomerId is null && document.OperationalProject?.Customer?.ArchivedAt == null
            ? null
            : document.OperationalProject?.Customer?.Name,
        CustomerArchived = document.OperationalProject?.Customer?.ArchivedAt != null,
        ContractId = document.ContractId,
        OriginalFileName = document.OriginalFileName,
        ContentType = document.ContentType,
        Size = document.Size,
        Sha256 = document.Sha256,
        Origin = document.Origin.ToString(),
        Generation = document.Generation,
        DesiredOperation = document.DesiredOperation.ToString(),
        SyncStatus = document.SyncStatus.ToString(),
        SyncAttemptCount = document.SyncAttemptCount,
        MaxSyncAttempts = MaxSyncAttempts,
        SyncError = document.SyncError,
        NextSyncAttemptAt = document.NextSyncAttemptAt,
        DriveWebViewLink = document.DriveWebViewLink,
        DriveModifiedAt = document.DriveModifiedAt,
        DriveCheckedAt = document.DriveCheckedAt,
        HasServerCopy = !string.IsNullOrWhiteSpace(document.LocalPath),
        ManagedPath = document.SourceType == ProjectDocumentSourceType.ExistingManagedFile ? document.LocalPath : null,
        IsDownloadable = document.IsDownloadable,
        UnsupportedReason = document.UnsupportedReason,
        ConflictState = document.ConflictState.ToString(),
        ConflictWithDocumentId = document.ConflictWithDocumentId,
        CreatedAt = document.CreatedAt,
        UpdatedAt = document.UpdatedAt,
    };
}
