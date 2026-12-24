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
        BusinessDocumentArea Area, string EntityType, int RecordId, int ProjectId, string RecordCode);

    public async Task<Action> StageDeleteAsync(string entityType, int recordId, int userId, CancellationToken ct)
    {
        var documents = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.SourceEntityType == entityType && item.SourceRecordId == recordId &&
                item.SourceSlot == LockedRecordPdfs.Slot && item.SyncStatus != ProjectDocumentSyncStatus.Deleted)
            .ToListAsync(ct);
        foreach (var document in documents)
            await projectDocuments.StageExistingManagedFileDeleteAsync(document.OperationalProjectId,
                document.SourceModule, entityType, LockedRecordPdfs.Slot, recordId, document.LocalPath, userId, ct);
        return () =>
        {
            foreach (var document in documents)
                storage.Delete(document.LocalPath, AreaOf(document.SourceModule));
        };
    }

    private static BusinessDocumentArea AreaOf(ProjectDocumentSourceModule module) => module switch
    {
        ProjectDocumentSourceModule.Acceptance => BusinessDocumentArea.Acceptance,
        ProjectDocumentSourceModule.Handover => BusinessDocumentArea.Handover,
        _ => BusinessDocumentArea.Construction,
    };

    private async Task<LockedRecordPdfFile> StoreAsync(
        Target target, LockedRecordPdfDocument document, int userId, CancellationToken ct)
    {
        string? path = null;
        try
        {
            var project = await db.OperationalProjects.AsNoTracking()
                .Where(item => item.Id == target.ProjectId).Select(item => new { item.Code, item.Name }).SingleAsync(ct);
            var version = 1 + await db.ProjectDocuments.CountAsync(item =>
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
            var stored = await storage.StoreAsync(upload, target.Area, ct);
            path = stored.Path;
            await projectDocuments.StageExistingManagedFileAsync(
                target.ProjectId, target.Category, target.Module, target.EntityType, LockedRecordPdfs.Slot,
                target.RecordId, path, fileName, customerId: null, contractId: null, userId, ct);
            return new LockedRecordPdfFile(() => storage.Delete(path, target.Area));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (path is not null) storage.Delete(path, target.Area);
            logger.LogError(exception, "Locked PDF failed for {EntityType} {RecordId}. Check fonts and file storage.",
                target.EntityType, target.RecordId);
            throw new LockedRecordPdfException(exception);
        }
    }
}
