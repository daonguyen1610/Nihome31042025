using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>The photo and video rules that site records share when they take evidence.</summary>
public static class SiteEvidenceFiles
{
    public const string AllowedMessage =
        "Chỉ nhận ảnh JPG, PNG hoặc video MP4, MOV còn nguyên vẹn, tối đa 100 MB mỗi tệp.";

    public static readonly IReadOnlyDictionary<string, string> MediaTypes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".mp4"] = "video/mp4",
            [".mov"] = "video/quicktime",
        };

    public static async Task<bool> IsAllowedAsync(IFormFile? file, CancellationToken ct)
    {
        var extension = Path.GetExtension(file?.FileName ?? string.Empty).ToLowerInvariant();
        return file is { Length: > 0 and <= ProjectDocumentStorageService.MaxFileSize } &&
            MediaTypes.ContainsKey(extension) &&
            await SurveyMediaStorageService.HasExpectedSignatureAsync(file, extension, ct);
    }

    /// <summary>Declarations and investigation minutes are papers, so a caller may also take them as PDF.</summary>
    public static async Task<bool> IsPdfAsync(IFormFile? file, CancellationToken ct) =>
        file is { Length: > 0 and <= ProjectDocumentStorageService.MaxFileSize } &&
        Path.GetExtension(file.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase) &&
        await SurveyMediaStorageService.HasExpectedSignatureAsync(file, ".pdf", ct);

    /// <summary>
    /// Removes the file this request stored once its document row is known not to exist. A commit that may have
    /// succeeded, or a database that cannot answer, keeps the file: an orphan is recoverable, a lost file is not.
    /// </summary>
    public static async Task DiscardUncommittedAsync(AppDbContext db, IProjectDocumentStorageService storage,
        ILogger logger, IDbContextTransaction transaction, int projectId, long documentId, string localPath)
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
            logger.LogError(cleanup, "Evidence upload for Project {ProjectId} failed and its file {LocalPath} was left in storage. Remove it if no document refers to it.", projectId, localPath);
        }
    }
}
