using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed record PunchPlanFile(Stream Content, string ContentType, string FileName);

public interface IPunchEvidenceService
{
    Task<PunchEvidenceResponse?> GetAsync(int punchId, IReadOnlySet<int> visibleDossierIds, CancellationToken ct = default);
    Task<bool?> AddAsync(int punchId, IFormFile? file, int? seenCycle, int callerUserId, CancellationToken ct = default);
    Task<ProjectDocumentDownload?> DownloadAsync(int punchId, int evidenceId, int callerUserId, CancellationToken ct = default);
    Task<bool?> PinAsync(int punchId, SetPunchPinRequest request, int callerUserId, IReadOnlySet<int> visibleDossierIds, CancellationToken ct = default);
    Task<PunchPlanFile?> OpenPlanAsync(int punchId, int ifcReleaseItemId, IReadOnlySet<int> visibleDossierIds, CancellationToken ct = default);
}

/// <summary>
/// Photos, videos and drawing pins of a punch item. The caller must already have checked that the user
/// may see the punch item; this service only keeps every file and drawing inside the item's Project.
/// </summary>
public class PunchEvidenceService(
    AppDbContext db,
    IProjectDocumentService documents,
    IProjectDocumentStorageService storage,
    IShopDrawingService drawings,
    ILogger<PunchEvidenceService> logger) : IPunchEvidenceService
{
    public const string FileInvalidCode = "PUNCH_EVIDENCE_INVALID";
    public const string PinInvalidCode = "PUNCH_PIN_INVALID";
    private const string DeduplicationIndex = "IX_punch_evidence_PunchItemId_ReopenCycle_Sha256";
    public const string LockedCode = "PUNCH_LOCKED";
    public const string CycleChangedCode = "PUNCH_CYCLE_CHANGED";

    private static readonly IReadOnlyDictionary<string, string> MediaTypes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".mp4"] = "video/mp4",
            [".mov"] = "video/quicktime",
        };

    public async Task<PunchEvidenceResponse?> GetAsync(int punchId, IReadOnlySet<int> visibleDossierIds, CancellationToken ct = default)
    {
        var punch = await db.PunchItems.AsNoTracking().FirstOrDefaultAsync(x => x.Id == punchId, ct);
        if (punch is null) return null;
        var files = await db.PunchEvidence.AsNoTracking().Where(x => x.PunchItemId == punchId)
            .OrderByDescending(x => x.Id)
            .Select(x => new PunchEvidenceFileResponse
            {
                Id = x.Id,
                FileName = x.ProjectDocument.OriginalFileName,
                ContentType = x.ProjectDocument.ContentType,
                Size = x.ProjectDocument.Size,
                ReopenCycle = x.ReopenCycle,
                CreatedAt = x.CreatedAt,
                CreatedByName = x.CreatedBy!.FullName ?? x.CreatedBy.Email,
                SyncStatus = x.ProjectDocument.SyncStatus.ToString(),
            }).ToListAsync(ct);
        // Every released version of the Project, so a pin on a replaced Rev still names its drawing.
        var released = await ConstructionTaskService
            .ReleasedDrawings(db, punch.OperationalProjectId, visibleDossierIds).ToListAsync(ct);
        var pins = await db.PunchPins.AsNoTracking().Where(x => x.PunchItemId == punchId)
            .OrderByDescending(x => x.Id)
            .Select(x => new PunchPinResponse
            {
                Id = x.Id,
                IfcReleaseItemId = x.IfcReleaseItemId,
                Page = x.Page,
                X = x.X,
                Y = x.Y,
                ReopenCycle = x.ReopenCycle,
                CreatedAt = x.CreatedAt,
                CreatedByName = x.CreatedBy!.FullName ?? x.CreatedBy.Email,
            }).ToListAsync(ct);
        foreach (var pin in pins)
            pin.Drawing = released.FirstOrDefault(x => x.IfcReleaseItemId == pin.IfcReleaseItemId);
        var pinnable = (await Pinnable(punch.OperationalProjectId, visibleDossierIds)
            .Select(x => x.IfcReleaseItemId).ToListAsync(ct)).ToHashSet();
        return new PunchEvidenceResponse
        {
            Locked = punch.ArchivedAt != null || IsLocked(punch),
            Files = files,
            Pins = pins,
            Drawings = released.Where(x => pinnable.Contains(x.IfcReleaseItemId)).ToList(),
        };
    }

    public async Task<bool?> AddAsync(
        int punchId, IFormFile? file, int? seenCycle, int callerUserId, CancellationToken ct = default)
    {
        var punch = await db.PunchItems.FirstOrDefaultAsync(x => x.Id == punchId, ct);
        if (punch is null) return null;
        RecordArchiving.EnsureActive(punch.ArchivedAt);
        EnsureOpen(punch);
        EnsureSameCycle(punch, seenCycle);
        await ValidateFileAsync(file, ct);

        string sha256;
        await using (var stream = file!.OpenReadStream())
            sha256 = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        // A retry after a lost response sends the same bytes again.
        if (await IsAttachedAsync(punch, sha256, ct)) return false;

        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        (long Id, string LocalPath)? uploaded = null;
        try
        {
            var document = await documents.UploadAsync(punch.OperationalProjectId, new ProjectDocumentUploadRequest
            {
                File = file,
                Category = ProjectDocumentCategory.ConstructionAcceptance,
                SourceModule = ProjectDocumentSourceModule.Construction,
                SourceRecordId = punch.Id,
            }, callerUserId, canSeeAll: true, ct);
            if (document is null) return null;
            // Read from the tracked row: a query here could be cancelled and leave the stored file behind.
            var stored = db.ProjectDocuments.Local.Single(x => x.Id == document.Id);
            // The browser declares the type; a preview must never open the file as a page.
            stored.ContentType = MediaTypes[Path.GetExtension(file.FileName).ToLowerInvariant()];
            uploaded = (document.Id, stored.LocalPath);
            db.PunchEvidence.Add(new PunchEvidence
            {
                PunchItemId = punch.Id,
                ProjectDocumentId = document.Id,
                Sha256 = sha256,
                ReopenCycle = punch.ReopenCount,
                CreatedByUserId = callerUserId,
            });
            // Touching the item makes a verify or cancel that ran meanwhile win over this upload.
            Touch(punch, callerUserId);
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return true;
        }
        catch (Exception exception)
        {
            if (transaction is not null && uploaded is { } stored)
                await DiscardUncommittedAsync(transaction, punch.OperationalProjectId, stored.Id, stored.LocalPath);
            // Only the same file winning the race counts as done; any other violation is a real failure.
            if (exception is DbUpdateException update && SequentialCodes.IsUniqueViolation(update) &&
                update.InnerException!.Message.Contains(DeduplicationIndex) &&
                await IsAttachedAsync(punch, sha256, CancellationToken.None))
            {
                // The rolled-back rows must not be saved again by whatever uses this context next.
                db.ChangeTracker.Clear();
                return false;
            }
            throw;
        }
    }

    /// <summary>
    /// Removes the file this request stored once its document row is known not to exist. A commit that may have
    /// succeeded, or a database that cannot answer, keeps the file: an orphan is recoverable, a lost file is not.
    /// </summary>
    private async Task DiscardUncommittedAsync(IDbContextTransaction transaction, int projectId, long documentId, string localPath)
    {
        try
        {
            try { await transaction.RollbackAsync(CancellationToken.None); }
            catch (InvalidOperationException) { /* The commit already ended the transaction. */ }
            await transaction.DisposeAsync();
            if (!await db.ProjectDocuments.AsNoTracking().AnyAsync(x => x.Id == documentId))
                storage.DeleteOwned(projectId, localPath);
        }
        catch (Exception cleanup)
        {
            logger.LogError(cleanup, "Punch evidence upload for Project {ProjectId} failed and its file {LocalPath} was left in storage. Remove it if no document refers to it.", projectId, localPath);
        }
    }

    public async Task<ProjectDocumentDownload?> DownloadAsync(int punchId, int evidenceId, int callerUserId, CancellationToken ct = default)
    {
        var link = await db.PunchEvidence.AsNoTracking()
            .Where(x => x.Id == evidenceId && x.PunchItemId == punchId)
            .Select(x => new { x.ProjectDocumentId, x.PunchItem.OperationalProjectId })
            .FirstOrDefaultAsync(ct);
        return link is null ? null : await documents.DownloadAsync(
            link.OperationalProjectId, link.ProjectDocumentId, callerUserId, canSeeAll: true, ct);
    }

    public async Task<bool?> PinAsync(int punchId, SetPunchPinRequest request, int callerUserId,
        IReadOnlySet<int> visibleDossierIds, CancellationToken ct = default)
    {
        if (!db.Database.IsSqlServer()) return await SavePinAsync(punchId, request, callerUserId, visibleDossierIds, ct);

        // Pins on one punch item take turns, so a double submit cannot save the same pin twice.
        var resource = $"punch-pin-{punchId}";
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Session';
                IF @result < 0 THROW 50000, 'The punch pin lock was not granted.', 1;
                """, ct);
            return await SavePinAsync(punchId, request, callerUserId, visibleDossierIds, ct);
        }
        finally
        {
            // A pooled connection keeps a session lock until it is reused, so release it here.
            await db.Database.ExecuteSqlAsync($"""
                IF APPLOCK_MODE('public', {resource}, 'Session') <> 'NoLock'
                    EXEC sp_releaseapplock @Resource = {resource}, @LockOwner = 'Session';
                """, CancellationToken.None);
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<bool?> SavePinAsync(int punchId, SetPunchPinRequest request, int callerUserId,
        IReadOnlySet<int> visibleDossierIds, CancellationToken ct)
    {
        var punch = await db.PunchItems.FirstOrDefaultAsync(x => x.Id == punchId, ct);
        if (punch is null) return null;
        RecordArchiving.EnsureActive(punch.ArchivedAt);
        EnsureOpen(punch);
        EnsureSameCycle(punch, request.ReopenCycle);
        if (request.Page < 1 || request.X is < 0 or > 1 || request.Y is < 0 or > 1)
            throw new PunchItemOperationException("Vị trí ghim phải nằm trong trang bản vẽ.", PinInvalidCode);
        // The columns keep six decimals, so a retry is compared at that precision.
        var x = Math.Round(request.X, 6, MidpointRounding.AwayFromZero);
        var y = Math.Round(request.Y, 6, MidpointRounding.AwayFromZero);
        // Read outside the transaction below: serializable range locks on the pins would deadlock two punches
        // pinned at the same moment.
        // A resend repeats a pin that is either the newest one or was saved after the screen was loaded,
        // even when someone else pinned in between. Pinning an older spot again is a new pin.
        var seenPinId = request.LastPinId ?? 0;
        if (await db.PunchPins.AnyAsync(pin => pin.PunchItemId == punchId && pin.ReopenCycle == punch.ReopenCount &&
                pin.IfcReleaseItemId == request.IfcReleaseItemId && pin.Page == request.Page &&
                pin.X == x && pin.Y == y &&
                (pin.Id > seenPinId ||
                    pin.Id == db.PunchPins.Where(other => other.PunchItemId == punchId).Max(other => other.Id)), ct))
            return false;

        // Serializable keeps a new Rev from replacing the drawing between this check and the save.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
        var drawing = await Pinnable(punch.OperationalProjectId, visibleDossierIds)
            .Where(x => x.IfcReleaseItemId == request.IfcReleaseItemId)
            .Select(x => new { x.FileName }).FirstOrDefaultAsync(ct)
            ?? throw new PunchItemOperationException(
                "Chỉ ghim được trên bản vẽ IFC đang hiệu lực của dự án này. Tải lại danh sách bản vẽ rồi chọn lại.",
                PinInvalidCode);
        // Only a PDF has a second page; the viewer shows an image as one.
        if (request.Page > 1 && drawing.FileName?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == false)
            throw new PunchItemOperationException("Bản vẽ dạng ảnh chỉ có một trang.", PinInvalidCode);

        db.PunchPins.Add(new PunchPin
        {
            PunchItemId = punch.Id,
            IfcReleaseItemId = request.IfcReleaseItemId,
            Page = request.Page,
            X = x,
            Y = y,
            ReopenCycle = punch.ReopenCount,
            CreatedByUserId = callerUserId,
        });
        Touch(punch, callerUserId);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }

    /// <summary>Current released drawings that can show a pin: a file that is not DWG, with its release checksum.</summary>
    private IQueryable<ConstructionDrawingResponse> Pinnable(int projectId, IReadOnlySet<int>? visibleDossierIds) =>
        ConstructionTaskService.ReleasedDrawings(db, projectId, visibleDossierIds)
            .Where(x => x.SupersededAt == null && x.HasFile &&
                (x.FileName == null || !x.FileName.ToLower().EndsWith(".dwg")) &&
                db.IfcReleaseItems.Any(item => item.Id == x.IfcReleaseItemId && item.ReleasedFileSha256 != null));

    public async Task<PunchPlanFile?> OpenPlanAsync(int punchId, int ifcReleaseItemId,
        IReadOnlySet<int> visibleDossierIds, CancellationToken ct = default)
    {
        var projectId = await db.PunchItems.Where(x => x.Id == punchId)
            .Select(x => (int?)x.OperationalProjectId).FirstOrDefaultAsync(ct);
        if (projectId is null) return null;
        var drawing = await ConstructionTaskService.ReleasedDrawings(db, projectId.Value, visibleDossierIds)
            .Where(x => x.IfcReleaseItemId == ifcReleaseItemId).FirstOrDefaultAsync(ct);
        if (drawing is null) return null;
        var content = await drawings.GetContentAsync(drawing.ShopDrawingId, ct);
        if (content is null) return null;
        var sha256 = await db.IfcReleaseItems.Where(x => x.Id == ifcReleaseItemId)
            .Select(x => x.ReleasedFileSha256).FirstOrDefaultAsync(ct);
        var stream = await ReleasedIfcFile.OpenVerifiedAsync(content.FullPath, sha256, ct);
        if (stream is null)
        {
            logger.LogWarning("Punch {PunchId}: the file of IFC release item {ItemId} is not the released one.", punchId, ifcReleaseItemId);
            throw new PunchItemOperationException(ReleasedIfcFile.ChangedMessage, ReleasedIfcFile.ChangedCode);
        }
        return new PunchPlanFile(stream, content.ContentType, content.OriginalFileName);
    }

    private static async Task ValidateFileAsync(IFormFile? file, CancellationToken ct)
    {
        var extension = Path.GetExtension(file?.FileName ?? string.Empty).ToLowerInvariant();
        if (file is null || file.Length == 0 || file.Length > ProjectDocumentStorageService.MaxFileSize ||
            !MediaTypes.ContainsKey(extension) ||
            !await SurveyMediaStorageService.HasExpectedSignatureAsync(file, extension, ct))
            throw new PunchItemOperationException(
                "Chỉ nhận ảnh JPG, PNG hoặc video MP4, MOV còn nguyên vẹn, tối đa 100 MB mỗi tệp.", FileInvalidCode);
    }

    private Task<bool> IsAttachedAsync(PunchItem punch, string sha256, CancellationToken ct) =>
        db.PunchEvidence.AnyAsync(x => x.PunchItemId == punch.Id && x.ReopenCycle == punch.ReopenCount &&
            x.Sha256 == sha256, ct);

    private static bool IsLocked(PunchItem punch) => punch.Status is PunchStatus.Verified or PunchStatus.Cancelled;

    private static void EnsureOpen(PunchItem punch)
    {
        if (IsLocked(punch))
            throw new PunchItemOperationException(
                "Lỗi đã xác nhận hoặc đã huỷ nên không thêm ảnh, video hay ghim được. Lỗi đã xác nhận thì mở lại trước, lỗi đã huỷ thì tạo lỗi mới.", LockedCode);
    }

    /// <summary>A screen opened before a reopen must not add to the new cycle.</summary>
    private static void EnsureSameCycle(PunchItem punch, int? seenCycle)
    {
        if (seenCycle != punch.ReopenCount)
            throw new PunchItemOperationException(
                "Lỗi này đã được mở lại sau khi bạn mở màn hình. Tải lại trang rồi gửi lại.", CycleChangedCode);
    }

    private static void Touch(PunchItem punch, int callerUserId)
    {
        punch.UpdatedAt = DateTime.UtcNow;
        punch.UpdatedByUserId = callerUserId;
    }
}
