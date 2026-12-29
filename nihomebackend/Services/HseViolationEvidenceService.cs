using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public interface IHseViolationEvidenceService
{
    Task<bool?> AddAsync(int projectId, int violationId, IFormFile? file, int? seenRound, string? requestedKind, int callerUserId, CancellationToken ct = default);
    Task<ProjectDocumentDownload?> DownloadAsync(int projectId, int violationId, long documentId, int callerUserId, CancellationToken ct = default);
}

/// <summary>
/// Photos and videos of an HSE violation and of its fix. The caller must already have checked that the user
/// may see the Project. Files are never removed one by one: they are the record of what was found and fixed.
/// </summary>
public sealed class HseViolationEvidenceService(
    AppDbContext db,
    IProjectDocumentService documents,
    IProjectDocumentStorageService storage,
    ILogger<HseViolationEvidenceService> logger) : IHseViolationEvidenceService
{
    public const string FileInvalidCode = "HSE_EVIDENCE_INVALID";
    public const string PaperInvalidCode = "HSE_DUTY_FILE_INVALID";
    private const string PaperAllowedMessage =
        "Chỉ nhận PDF, ảnh JPG, PNG hoặc video MP4, MOV còn nguyên vẹn, tối đa 100 MB mỗi tệp.";
    public const string StatusCode = "HSE_EVIDENCE_STATUS";
    public const string RoundChangedCode = "HSE_EVIDENCE_ROUND_CHANGED";
    private const string DeduplicationIndex = "IX_hse_violation_evidence_HseViolationId_Kind_Round_Sha256";

    public async Task<bool?> AddAsync(
        int projectId, int violationId, IFormFile? file, int? seenRound, string? requestedKind, int callerUserId,
        CancellationToken ct = default)
    {
        var violation = await db.HseViolations.FirstOrDefaultAsync(x =>
            x.OperationalProjectId == projectId && x.Id == violationId, ct);
        if (violation is null) return null;
        RecordArchiving.EnsureActive(violation.ArchivedAt);
        var kind = KindFor(violation, requestedKind);
        // Only proof of a fix belongs to a remediation round; every other kind is kept once per record.
        var round = kind == HseEvidenceKind.Remediation ? violation.RemediationRound : 0;
        // A screen opened before the fix was rejected must not add proof to the new round.
        if (seenRound != violation.RemediationRound)
            throw new HseViolationOperationException(
                "Hồ sơ đã chuyển sang lần khắc phục khác sau khi bạn mở màn hình. Tải lại trang rồi gửi lại.", RoundChangedCode);
        var paper = kind is not (HseEvidenceKind.Violation or HseEvidenceKind.Remediation);
        var pdfPaper = paper && await SiteEvidenceFiles.IsPdfAsync(file, ct);
        if (!pdfPaper && !await SiteEvidenceFiles.IsAllowedAsync(file, ct))
            throw paper
                ? new HseViolationOperationException(PaperAllowedMessage, PaperInvalidCode)
                : new HseViolationOperationException(SiteEvidenceFiles.AllowedMessage, FileInvalidCode);

        string sha256;
        await using (var stream = file!.OpenReadStream())
            sha256 = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        // A retry after a lost response sends the same bytes again.
        if (await db.HseViolationEvidences.AnyAsync(x => x.HseViolationId == violation.Id && x.Kind == kind &&
            x.Round == round && x.Sha256 == sha256, ct)) return false;

        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        (long Id, string LocalPath)? uploaded = null;
        try
        {
            var document = await documents.UploadAsync(projectId, new ProjectDocumentUploadRequest
            {
                File = file,
                Category = ProjectDocumentCategory.Hse,
                SourceModule = ProjectDocumentSourceModule.Construction,
                SourceRecordId = violation.Id,
            }, callerUserId, canSeeAll: true, ct);
            if (document is null) return null;
            // Read from the tracked row: a query here could be cancelled and leave the stored file behind.
            var stored = db.ProjectDocuments.Local.Single(x => x.Id == document.Id);
            // The browser declares the type; a preview must never open the file as a page.
            stored.ContentType = pdfPaper
                ? "application/pdf"
                : SiteEvidenceFiles.MediaTypes[Path.GetExtension(file.FileName).ToLowerInvariant()];
            uploaded = (document.Id, stored.LocalPath);
            db.HseViolationEvidences.Add(new HseViolationEvidence
            {
                HseViolationId = violation.Id,
                ProjectDocumentId = document.Id,
                Sha256 = sha256,
                Kind = kind,
                Round = round,
                CreatedByUserId = callerUserId,
            });
            // Touching the record makes a remediate or close that ran meanwhile win over this upload.
            violation.UpdatedAt = DateTime.UtcNow;
            violation.UpdatedByUserId = callerUserId;
            await CrmConcurrency.SaveChangesAsync(db, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return true;
        }
        catch (Exception exception)
        {
            if (transaction is not null && uploaded is { } orphan)
                await SiteEvidenceFiles.DiscardUncommittedAsync(db, storage, logger, transaction,
                    projectId, orphan.Id, orphan.LocalPath);
            // Only the same file winning the race counts as done; any other violation is a real failure.
            if (exception is DbUpdateException update && SequentialCodes.IsUniqueViolation(update) &&
                update.InnerException!.Message.Contains(DeduplicationIndex))
            {
                // The rolled-back rows must not be saved again by whatever uses this context next.
                db.ChangeTracker.Clear();
                return false;
            }
            throw;
        }
    }

    public async Task<ProjectDocumentDownload?> DownloadAsync(
        int projectId, int violationId, long documentId, int callerUserId, CancellationToken ct = default) =>
        await db.HseViolationEvidences.AsNoTracking().AnyAsync(x => x.ProjectDocumentId == documentId &&
            x.HseViolationId == violationId && x.HseViolation.OperationalProjectId == projectId, ct)
            ? await documents.DownloadAsync(projectId, documentId, callerUserId, canSeeAll: true, ct)
            : null;

    private static HseEvidenceKind KindFor(HseViolation violation, string? requested)
    {
        var open = violation.Status is not (HseViolationStatus.Rejected or HseViolationStatus.Cancelled);
        if (!string.IsNullOrWhiteSpace(requested))
        {
            if (!Enum.TryParse<HseEvidenceKind>(requested, true, out var kind) || !Enum.IsDefined(kind))
                throw new HseViolationOperationException("Loại tệp không hợp lệ.", FileInvalidCode);
            if (kind == HseEvidenceKind.FineDocument && violation.RecordType == HseRecordType.Violation &&
                violation.Status is HseViolationStatus.Confirmed or HseViolationStatus.Remediated or HseViolationStatus.Closed)
                return kind;
            // Scene photos of a serious incident arrive after it is reported, as it never waits as a draft.
            if (kind == HseEvidenceKind.Violation && violation.IsSerious && open && violation.Status != HseViolationStatus.Closed)
                return kind;
            if (Enum.TryParse<HseIncidentDuty>(kind.ToString(), out var duty) && open &&
                HseIncidentRules.RequiredDuties(violation.IncidentKinds, violation.SeriouslyInjuredCount).Contains(duty))
                return kind;
            throw new HseViolationOperationException("Hồ sơ không nhận loại tệp này ở trạng thái hiện tại.", StatusCode);
        }
        return violation.Status switch
        {
            HseViolationStatus.Draft => HseEvidenceKind.Violation,
            HseViolationStatus.Confirmed => HseEvidenceKind.Remediation,
            _ => throw new HseViolationOperationException(
                "Chỉ thêm ảnh khi vi phạm còn Nháp, hoặc thêm chứng minh khắc phục khi vi phạm Đã xác nhận.", StatusCode),
        };
    }
}
