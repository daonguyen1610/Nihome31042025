using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public class QuoteDocumentService(
    AppDbContext db,
    IWebHostEnvironment env,
    ILogger<QuoteDocumentService> logger,
    IProjectDocumentStagingService projectDocuments) : IQuoteDocumentService
{
    // The Settings limit is checked by the controller; this is the storage ceiling.
    private const long MaxFileSizeBytes = BusinessFileRules.MaxAllowedMb * 1024L * 1024;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".png", ".jpg", ".jpeg",
    };

    public async Task<List<QuoteDocumentResponse>?> ListAsync(
        int quoteId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await QuoteExistsForCallerAsync(quoteId, callerUserId, canSeeAll, ct)) return null;

        var approvedAt = await GetLatestFinalApprovalAsync(quoteId, ct);
        return await db.QuoteDocuments
            .AsNoTracking()
            .Where(document => document.QuoteId == quoteId)
            .OrderByDescending(document => document.CreatedAt)
            .ThenByDescending(document => document.Id)
            .Select(document => new QuoteDocumentResponse
            {
                Id = document.Id,
                IsMain = document.IsMain,
                AddedAfterApproval = !document.IsMain && approvedAt.HasValue && document.CreatedAt > approvedAt,
                QuoteId = document.QuoteId,
                FilePath = document.FilePath,
                OriginalFileName = document.OriginalFileName,
                FileSize = document.FileSize,
                ContentType = document.ContentType,
                Label = document.Label,
                CreatedAt = document.CreatedAt,
                UploadedByUserId = document.UploadedByUserId,
                UploadedByName = document.UploadedBy != null ? document.UploadedBy.FullName : null,
            })
            .ToListAsync(ct);
    }

    public async Task<QuoteDocumentResponse?> UploadAsync(
        int quoteId,
        IFormFile? file,
        string? label,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default,
        bool isMain = false,
        string? rowVersion = null)
    {
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await RecordArchiving.BeginSerializableAsync(db, ct)
            : null;
        var quote = await LoadForWriteAsync(quoteId, callerUserId, canSeeAll, rowVersion, ct);
        if (quote is null) return null;
        EnsureMainDocumentMutable(quote, isMain, deleting: false);
        ValidateFile(file, label);

        var extension = Path.GetExtension(file!.FileName).ToLowerInvariant();
        var storageRoot = GetQuoteDirectory(quoteId);
        Directory.CreateDirectory(storageRoot);
        var storedName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(storageRoot, storedName);

        QuoteDocument? entity = null;
        try
        {
            var now = DateTime.UtcNow;
            if (isMain)
            {
                if (quote.Status != QuoteStatus.Draft)
                    await QuoteService.OpenDraftVersionAsync(db, quote, callerUserId, now, ct);
                var previousMain = await db.QuoteDocuments
                    .SingleOrDefaultAsync(document => document.QuoteId == quoteId && document.IsMain, ct);
                if (previousMain is not null)
                {
                    previousMain.IsMain = false;
                    // The quote goes in this save too, so a stale version is refused before anything is written.
                    quote.UpdatedAt = now;
                    quote.UpdatedByUserId = callerUserId;
                    await CrmConcurrency.SaveChangesAsync(db, ct);
                }
            }

            await using (var stream = new FileStream(fullPath, FileMode.CreateNew))
            {
                await file.CopyToAsync(stream, ct);
            }

            entity = new QuoteDocument
            {
                QuoteId = quoteId,
                IsMain = isMain,
                FilePath = $"/files/quotes/{quoteId}/{storedName}",
                OriginalFileName = Path.GetFileName(file.FileName),
                FileSize = file.Length,
                ContentType = string.IsNullOrWhiteSpace(file.ContentType)
                    ? "application/octet-stream"
                    : file.ContentType.Trim(),
                Label = string.IsNullOrWhiteSpace(label) ? null : label.Trim(),
                CreatedAt = now,
                UploadedByUserId = callerUserId,
            };
            quote.UpdatedAt = now;
            quote.UpdatedByUserId = callerUserId;
            db.QuoteDocuments.Add(entity);
            await CrmConcurrency.SaveChangesAsync(db, ct);
            if (quote.OperationalProjectId is int projectId)
            {
                await projectDocuments.StageExistingManagedFileAsync(
                    projectId, ProjectDocumentCategory.CrmPreDesign,
                    ProjectDocumentSourceModule.Crm, nameof(QuoteDocument), "file", entity.Id,
                    entity.FilePath, entity.OriginalFileName, quote.CustomerId, null, callerUserId, ct);
                await db.SaveChangesAsync(ct);
            }
            var uploaderName = await db.Users.AsNoTracking()
                .Where(user => user.Id == callerUserId)
                .Select(user => user.FullName)
                .FirstOrDefaultAsync(ct);
            var approvedAt = isMain ? null : await GetLatestFinalApprovalAsync(quoteId, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            logger.LogInformation("Uploaded quote document {DocumentId} for quote {QuoteId}", entity.Id, quoteId);
            return Map(entity, uploaderName, approvedAt);
        }
        catch
        {
            DeleteManagedFile(fullPath);
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            else if (db.Database.CurrentTransaction is null && entity?.Id > 0)
            {
                db.QuoteDocuments.Remove(entity);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            throw;
        }

    }

    public async Task<QuoteDocumentContent?> GetContentAsync(
        int quoteId,
        int documentId,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        if (!await QuoteExistsForCallerAsync(quoteId, callerUserId, canSeeAll, ct)) return null;

        var document = await db.QuoteDocuments.AsNoTracking()
            .Where(item => item.Id == documentId && item.QuoteId == quoteId)
            .Select(item => new { item.FilePath, item.OriginalFileName, item.ContentType })
            .SingleOrDefaultAsync(ct);
        if (document is null) return null;

        var fullPath = ToManagedFullPath(document.FilePath, quoteId);
        return fullPath is not null && File.Exists(fullPath)
            ? new QuoteDocumentContent(fullPath, document.OriginalFileName, document.ContentType)
            : null;
    }

    public async Task<bool> DeleteAsync(
        int quoteId,
        int documentId,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default,
        string? rowVersion = null)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var quote = await LoadForWriteAsync(quoteId, callerUserId, canSeeAll, rowVersion, ct);
        if (quote is null) return false;

        var entity = await db.QuoteDocuments
            .FirstOrDefaultAsync(document => document.Id == documentId && document.QuoteId == quoteId, ct);
        if (entity is null) return false;

        EnsureMainDocumentMutable(quote, entity.IsMain, deleting: true);
        var submit = await GetLatestSubmitAsync(quoteId, ct);
        if (submit is not null && entity.CreatedAt <= submit.CreatedAt)
            throw new QuoteDocumentException("QUOTE_DOCUMENT_SUBMITTED_LOCKED",
                "QUOTE_DOCUMENT_SUBMITTED_LOCKED", 409, "documentId");

        if (quote.OperationalProjectId is int projectId)
        {
            await projectDocuments.StageExistingManagedFileDeleteAsync(
                projectId, ProjectDocumentSourceModule.Crm, nameof(QuoteDocument), "file",
                entity.Id, entity.FilePath, callerUserId, ct);
        }
        quote.UpdatedAt = DateTime.UtcNow;
        quote.UpdatedByUserId = callerUserId;
        db.QuoteDocuments.Remove(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        DeleteManagedFile(ToManagedFullPath(entity.FilePath, quoteId));
        logger.LogInformation("Deleted quote document {DocumentId} for quote {QuoteId}", documentId, quoteId);
        return true;
    }

    public async Task StageProjectLinkAsync(int quoteId, int projectId, int customerId, int callerUserId, CancellationToken ct)
    {
        var files = await db.QuoteDocuments.AsNoTracking().Where(document => document.QuoteId == quoteId)
            .Select(document => new ProjectDocumentMoveDescriptor(ProjectDocumentCategory.CrmPreDesign,
                ProjectDocumentSourceModule.Crm, nameof(QuoteDocument), "file", document.Id,
                document.FilePath, document.OriginalFileName, customerId, null)).ToListAsync(ct);
        await projectDocuments.StageExistingManagedFilesMoveAsync(null, projectId, files, callerUserId, ct);
    }

    public void DeleteQuoteFiles(int quoteId)
    {
        var quoteDirectory = GetQuoteDirectory(quoteId);
        try
        {
            if (Directory.Exists(quoteDirectory)) Directory.Delete(quoteDirectory, recursive: true);
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Could not delete document storage for quote {QuoteId}", quoteId);
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning(ex, "Could not delete document storage for quote {QuoteId}", quoteId);
        }
    }

    private async Task<Quote?> LoadForWriteAsync(int quoteId, int caller, bool canSeeAll, string? rowVersion,
        CancellationToken ct)
    {
        var quote = await ArchivedRecordGuard.Locked<Quote>(db).SingleOrDefaultAsync(item => item.Id == quoteId, ct);
        if (quote is null || !canSeeAll && quote.OwnerUserId != caller) return null;
        RecordArchiving.EnsureActive(quote.ArchivedAt);
        if (quote.Status == QuoteStatus.PendingApproval)
            throw new QuoteDocumentException("QUOTE_PENDING_LOCKED", "QUOTE_PENDING_LOCKED", field: "status");
        CrmConcurrency.Apply(db, quote, rowVersion);
        return quote;
    }

    private static void EnsureMainDocumentMutable(Quote quote, bool isMain, bool deleting)
    {
        if (!isMain) return;
        if (quote.Method != QuoteMethod.File || (deleting
            ? quote.Status != QuoteStatus.Draft
            : quote.Status is not (QuoteStatus.Draft or QuoteStatus.Approved or QuoteStatus.SentToCustomer or QuoteStatus.Expired)))
            throw new QuoteDocumentException("QUOTE_FILE_EDIT_LOCKED", "QUOTE_FILE_EDIT_LOCKED", field: "status");
    }

    private Task<QuoteApprovalLog?> GetLatestSubmitAsync(int quoteId, CancellationToken ct) =>
        db.QuoteApprovalLogs.AsNoTracking().Where(log => log.QuoteId == quoteId && log.Action == QuoteWorkflowAction.Submit)
            .OrderByDescending(log => log.CreatedAt).ThenByDescending(log => log.Id).FirstOrDefaultAsync(ct);

    private async Task<DateTime?> GetLatestFinalApprovalAsync(int quoteId, CancellationToken ct)
    {
        var submit = await GetLatestSubmitAsync(quoteId, ct);
        if (submit is null) return null;
        return await db.QuoteApprovalLogs.AsNoTracking()
            .Where(log => log.QuoteId == quoteId && log.Action == QuoteWorkflowAction.Approve &&
                (log.CreatedAt > submit.CreatedAt || log.CreatedAt == submit.CreatedAt && log.Id > submit.Id))
            .OrderByDescending(log => log.CreatedAt).ThenByDescending(log => log.Id)
            .Select(log => (DateTime?)log.CreatedAt).FirstOrDefaultAsync(ct);
    }

    private async Task<bool> QuoteExistsForCallerAsync(
        int quoteId, int callerUserId, bool canSeeAll, CancellationToken ct)
    {
        var quote = await db.Quotes.AsNoTracking()
            .Where(item => item.Id == quoteId)
            .Select(item => new { item.OwnerUserId, item.ApprovalApproverUserId })
            .SingleOrDefaultAsync(ct);
        return quote is not null && (canSeeAll ||
            await QuoteApprovalChain.CanReadAsync(db, quoteId, quote.OwnerUserId, quote.ApprovalApproverUserId,
                callerUserId, ct));
    }

    private static void ValidateFile(IFormFile? file, string? label)
    {
        if (file is null || file.Length == 0) throw new QuoteDocumentException("Chưa chọn file.");
        if (file.Length > MaxFileSizeBytes) throw new QuoteDocumentException($"File quá lớn (tối đa {BusinessFileRules.MaxAllowedMb:#,##0} MB).");
        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            throw new QuoteDocumentException("Định dạng file không được hỗ trợ (PDF/DOC/DOCX/XLS/XLSX/PNG/JPG).");
        }
        if (Path.GetFileName(file.FileName).Length > 300) throw new QuoteDocumentException("Tên file quá dài.");
        if (label?.Trim().Length > 300) throw new QuoteDocumentException("Nhãn tài liệu quá dài.");
    }

    private string? ToManagedFullPath(string filePath, int quoteId)
    {
        var expectedPrefix = $"/files/quotes/{quoteId}/";
        if (!filePath.StartsWith(expectedPrefix, StringComparison.Ordinal)) return null;
        var fileName = Path.GetFileName(filePath);
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        return Path.Combine(GetQuoteDirectory(quoteId), fileName);
    }

    private string GetQuoteDirectory(int quoteId) =>
        Path.Combine(env.ContentRootPath, "wwwroot", "files", "quotes", quoteId.ToString());

    private static void DeleteManagedFile(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return;
        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static QuoteDocumentResponse Map(QuoteDocument document, string? uploaderName, DateTime? approvedAt) => new()
    {
        Id = document.Id,
        IsMain = document.IsMain,
        AddedAfterApproval = !document.IsMain && approvedAt.HasValue && document.CreatedAt > approvedAt,
        QuoteId = document.QuoteId,
        FilePath = document.FilePath,
        OriginalFileName = document.OriginalFileName,
        FileSize = document.FileSize,
        ContentType = document.ContentType,
        Label = document.Label,
        CreatedAt = document.CreatedAt,
        UploadedByUserId = document.UploadedByUserId,
        UploadedByName = uploaderName,
    };
}
