using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public partial class SiteDiaryService
{
    private static IQueryable<DiaryPhoto> PhotoResponses(IQueryable<SiteDiaryPhoto> query) => query.AsNoTracking().OrderBy(x => x.Id).Select(x =>
        new DiaryPhoto(x.SiteDiaryId, new SiteDiaryPhotoResponse(x.Id, x.ProjectDocument.OriginalFileName,
            x.Caption, x.ConstructionTaskId, x.ConstructionTask == null ? null : x.ConstructionTask.Name)));

    private sealed record DiaryPhoto(int DiaryId, SiteDiaryPhotoResponse Photo);

    public async Task<SiteDiaryPhotoResponse?> UploadPhotoAsync(int id, UploadSiteDiaryPhotoRequest request, int actor, CancellationToken ct)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var diary = await FindActiveAsync(id, ct);
        if (diary is null) return null;
        var existing = await db.SiteDiaryPhotos.AsNoTracking().Where(x => x.SiteDiaryId == id && x.RetryKey == request.RetryKey)
            .Select(x => new SiteDiaryPhotoResponse(x.Id, x.ProjectDocument.OriginalFileName,
                x.Caption, x.ConstructionTaskId, x.ConstructionTask == null ? null : x.ConstructionTask.Name))
            .FirstOrDefaultAsync(ct);
        if (existing is not null) return existing;
        EnsureDraftPhoto(diary);

        var file = request.File;
        var extension = Path.GetExtension(file?.FileName ?? "").ToLowerInvariant();
        var limit = await siteSettings!.GetUploadLimitMbAsync(UploadLimitKind.ProjectDocuments, ct);
        if (request.RetryKey == Guid.Empty || request.Caption?.Length > 500 ||
            extension is not (".jpg" or ".jpeg" or ".png") ||
            !await SiteEvidenceFiles.IsAllowedAsync(file, ct) || file!.Length > limit * 1024L * 1024L)
            throw new SiteDiaryOperationException("Chọn ảnh JPG hoặc PNG hợp lệ trong giới hạn dung lượng.", "SITE_DIARY_PHOTO_INVALID");

        string? taskName = null;
        if (request.ConstructionTaskId is int taskId)
            taskName = await db.ConstructionTasks.AsNoTracking()
                .Where(x => x.Id == taskId && x.OperationalProjectId == diary.OperationalProjectId)
                .Select(x => x.Name).SingleOrDefaultAsync(ct)
                ?? throw new SiteDiaryOperationException("Công việc phải thuộc dự án của nhật ký.", "SITE_DIARY_PHOTO_TASK_INVALID");

        (long Id, string Path)? uploaded = null;
        try
        {
            var document = await projectDocuments!.UploadAsync(diary.OperationalProjectId, new ProjectDocumentUploadRequest
            {
                File = file,
                Category = ProjectDocumentCategory.ConstructionDiary,
                SourceModule = ProjectDocumentSourceModule.Construction,
                SourceRecordId = id,
            }, actor, canSeeAll: true, ct);
            if (document is null) return null;
            var stored = db.ProjectDocuments.Local.Single(x => x.Id == document.Id);
            uploaded = (document.Id, stored.LocalPath);
            stored.SourceEntityType = nameof(SiteDiaryPhoto);
            stored.ContentType = SiteEvidenceFiles.MediaTypes[extension];
            var photo = new SiteDiaryPhoto
            {
                SiteDiaryId = id, ProjectDocumentId = document.Id, RetryKey = request.RetryKey,
                Caption = TrimOrNull(request.Caption), ConstructionTaskId = request.ConstructionTaskId,
            };
            db.SiteDiaryPhotos.Add(photo);
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return new SiteDiaryPhotoResponse(photo.Id, document.OriginalFileName, photo.Caption, photo.ConstructionTaskId, taskName);
        }
        catch
        {
            if (transaction is not null && uploaded is { } stored)
                await SiteEvidenceFiles.DiscardUncommittedAsync(db, documentStorage!, logger, transaction,
                    diary.OperationalProjectId, stored.Id, stored.Path);
            throw;
        }
    }

    public async Task<ProjectDocumentDownload?> DownloadPhotoAsync(int id, int photoId, int actor, CancellationToken ct)
    {
        var photo = await db.SiteDiaryPhotos.AsNoTracking().Where(x => x.SiteDiaryId == id && x.Id == photoId &&
                x.ProjectDocument.OperationalProjectId == x.SiteDiary.OperationalProjectId)
            .Select(x => new { x.ProjectDocumentId, x.SiteDiary.OperationalProjectId }).SingleOrDefaultAsync(ct);
        return photo is null ? null : await projectDocuments!.DownloadLinkedAsync(photo.OperationalProjectId, photo.ProjectDocumentId, actor, ct);
    }

    public async Task<bool> RemovePhotoAsync(int id, int photoId, int actor, CancellationToken ct)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var diary = await FindActiveAsync(id, ct);
        if (diary is null) return false;
        EnsureDraftPhoto(diary);
        var removed = await RemovePhotosAsync(id, photoId, actor, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        DeleteLocalPhotoCopies(removed);
        return removed.Count != 0;
    }

    private static void EnsureDraftPhoto(SiteDiary diary)
    {
        if (diary.Status != SiteDiaryStatus.Draft)
            throw new SiteDiaryOperationException("Chỉ sửa ảnh khi nhật ký còn nháp.", "SITE_DIARY_PHOTO_DRAFT_ONLY");
    }

    private async Task<List<ProjectDocument>> RemovePhotosAsync(int id, int? photoId, int actor, CancellationToken ct)
    {
        var photos = await db.SiteDiaryPhotos.Include(x => x.ProjectDocument)
            .Where(x => x.SiteDiaryId == id && (!photoId.HasValue || x.Id == photoId)).ToListAsync(ct);
        if (photos.Count == 0) return [];
        db.SiteDiaryPhotos.RemoveRange(photos);
        await db.SaveChangesAsync(ct);
        foreach (var photo in photos)
        {
            var file = photo.ProjectDocument;
            if (!await documentStaging!.StageExistingManagedFileDeleteAsync(file.OperationalProjectId, file.SourceModule,
                    nameof(SiteDiaryPhoto), file.SourceSlot!, id, file.LocalPath, actor, ct))
                throw new ProjectDocumentConflictException("Không tìm thấy tài liệu của ảnh nhật ký.");
        }
        await db.SaveChangesAsync(ct);
        return photos.Select(x => x.ProjectDocument).ToList();
    }

    private void DeleteLocalPhotoCopies(List<ProjectDocument> documents)
    {
        foreach (var file in documents.Where(x => string.IsNullOrWhiteSpace(x.DriveFileId)))
        {
            try { documentStorage!.DeleteOwned(file.OperationalProjectId, file.LocalPath); }
            catch (Exception ex) { logger.LogError(ex, "Local diary photo {DocumentId} could not be removed.", file.Id); }
        }
    }
}
