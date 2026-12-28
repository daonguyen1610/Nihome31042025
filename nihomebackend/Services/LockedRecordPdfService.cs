using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed partial class LockedRecordPdfService(
    AppDbContext db,
    IBusinessDocumentStorageService storage,
    IProjectDocumentStagingService projectDocuments,
    ILogger<LockedRecordPdfService> logger) : ILockedRecordPdfService
{
    private sealed record Target(
        string FormCode, ProjectDocumentSourceModule Module, ProjectDocumentCategory Category,
        string EntityType, int RecordId, int ProjectId, string RecordCode);

    public async Task<Action> StageDeleteAsync(string entityType, int recordId, int userId, CancellationToken ct)
    {
        var documents = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.SourceEntityType == entityType && item.SourceRecordId == recordId &&
                item.SourceSlot == LockedRecordPdfs.Slot && item.SyncStatus != ProjectDocumentSyncStatus.Deleted)
            .ToListAsync(ct);
        foreach (var document in documents)
        {
            var neverSent = string.IsNullOrEmpty(document.DriveFileId) && document.SyncAttemptCount == 0;
            await projectDocuments.StageExistingManagedFileDeleteAsync(document.OperationalProjectId,
                document.SourceModule, entityType, LockedRecordPdfs.Slot, recordId, document.LocalPath, userId, ct);
            // Never on Drive: the worker has nothing to do, and with Drive off the row would stay listed.
            var staged = db.ProjectDocuments.Local.FirstOrDefault(item => item.Id == document.Id);
            if (staged is null || !neverSent) continue;
            staged.SyncStatus = ProjectDocumentSyncStatus.Deleted;
            staged.DesiredOperation = ProjectDocumentDesiredOperation.None;
        }
        return () =>
        {
            foreach (var document in documents)
                if (!storage.Delete(document.LocalPath, BusinessDocumentArea.Construction))
                    logger.LogError(
                        "Locked PDF file of document {DocumentId} was not removed. Delete it from file storage.",
                        document.Id);
        };
    }

    public Task<LockedRecordPdfFile> StageAsync(SiteDiary diary, int userId, CancellationToken ct) =>
        GuardAsync(nameof(SiteDiary), diary.Id, () => DiaryCopyAsync(diary, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(AcceptanceRecord record, int userId, CancellationToken ct) =>
        GuardAsync(nameof(AcceptanceRecord), record.Id, () => AcceptanceCopyAsync(record, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(HandoverRecord record, int userId, CancellationToken ct) =>
        GuardAsync(nameof(HandoverRecord), record.Id, () => HandoverCopyAsync(record, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(QaQcDossier dossier, int userId, CancellationToken ct) =>
        GuardAsync(nameof(QaQcDossier), dossier.Id, () => QaQcCopyAsync(dossier, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(HseViolation violation, int userId, CancellationToken ct) =>
        GuardAsync(nameof(HseViolation), violation.Id, () => HseCopyAsync(violation, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(ConstructionQsBatch batch, int userId, CancellationToken ct) =>
        GuardAsync(nameof(ConstructionQsBatch), batch.Id, () => QsCopyAsync(batch, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(WarehouseReceipt receipt, int userId, CancellationToken ct) =>
        GuardAsync(nameof(WarehouseReceipt), receipt.Id, () => ReceiptCopyAsync(receipt, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(WarehouseIssue issue, int userId, CancellationToken ct) =>
        GuardAsync(nameof(WarehouseIssue), issue.Id, () => IssueCopyAsync(issue, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(VendorRating rating, int userId, CancellationToken ct) =>
        GuardAsync(nameof(VendorRating), rating.Id, () => RatingCopyAsync(rating, userId, ct));

    public Task<LockedRecordPdfFile> StageAsync(
        EquipmentTransfer transfer, int userId, int signedInUserId, CancellationToken ct) =>
        GuardAsync(nameof(EquipmentTransfer), transfer.Id,
            () => TransferCopiesAsync(transfer, userId, signedInUserId, ct));

    private async Task<LockedRecordPdfFile> GuardAsync(
        string entityType, int recordId, Func<Task<LockedRecordPdfFile>> stage)
    {
        try
        {
            return await stage();
        }
        // A deadlock keeps its own answer (retry), not "check file storage".
        catch (Exception exception) when (exception is not OperationCanceledException && !SqlErrors.IsDeadlock(exception))
        {
            logger.LogError(exception, "Locked PDF failed for {EntityType} {RecordId}. Check fonts and file storage.",
                entityType, recordId);
            throw new LockedRecordPdfException(exception);
        }
    }

    private async Task<LockedRecordPdfFile> StoreAsync(
        Target target, LockedRecordPdfDocument document, int userId, CancellationToken ct)
    {
        string? path = null;
        try
        {
            var project = await db.OperationalProjects.AsNoTracking()
                .Where(item => item.Id == target.ProjectId).Select(item => new { item.Code, item.Name }).SingleAsync(ct);
            // Project and module first, so the count seeks on the index inside the locking transactions.
            var version = 1 + await db.ProjectDocuments.CountAsync(item =>
                item.OperationalProjectId == target.ProjectId && item.SourceModule == target.Module &&
                item.SourceEntityType == target.EntityType && item.SourceRecordId == target.RecordId &&
                item.SourceSlot == LockedRecordPdfs.Slot, ct);
            var fileName = string.Create(CultureInfo.InvariantCulture,
                $"{project.Code}_{target.FormCode}_{target.RecordCode}_v{version}.pdf");
            var bytes = LockedRecordPdfRenderer.Render(
                document with { Fields = [new("Dự án", $"{project.Code} - {project.Name}"), .. document.Fields] },
                $"{target.FormCode} · {project.Code} · v{version}", logger);

            using var content = new MemoryStream(bytes);
            // Storage reads the content type, which a FormFile without headers cannot answer.
            var upload = new FormFile(content, 0, bytes.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf",
            };
            var stored = await storage.StoreAsync(upload, BusinessDocumentArea.Construction, ct);
            path = stored.Path;
            var row = await projectDocuments.StageExistingManagedFileAsync(
                target.ProjectId, target.Category, target.Module, target.EntityType, LockedRecordPdfs.Slot,
                target.RecordId, path, fileName, customerId: null, contractId: null, userId, ct);
            // An existing file is filed as octet-stream; a locked record must open as a PDF, here and on Drive.
            row.ContentType = "application/pdf";
            return new LockedRecordPdfFile(() => storage.Delete(path, BusinessDocumentArea.Construction));
        }
        catch
        {
            // Cancelled or failed, nothing may stay on disk: the caller has no handle to discard it yet.
            if (path is not null) storage.Delete(path, BusinessDocumentArea.Construction);
            throw;
        }
    }
}
