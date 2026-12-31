using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IQuoteDocumentService
{
    Task<List<QuoteDocumentResponse>?> ListAsync(
        int quoteId, int callerUserId, bool canSeeAll, CancellationToken ct = default);

    Task<QuoteDocumentResponse?> UploadAsync(
        int quoteId,
        IFormFile? file,
        string? label,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default,
        bool isMain = false,
        string? rowVersion = null);

    Task<QuoteDocumentContent?> GetContentAsync(
        int quoteId,
        int documentId,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default);

    Task<bool> DeleteAsync(
        int quoteId,
        int documentId,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default,
        string? rowVersion = null);

    Task StageProjectLinkAsync(int quoteId, int projectId, int customerId, int callerUserId, CancellationToken ct);

    void DeleteQuoteFiles(int quoteId);
}

public sealed record QuoteDocumentContent(
    string FullPath,
    string OriginalFileName,
    string ContentType);

public sealed class QuoteDocumentException(string message, string? code = null, int status = 400, string? field = null)
    : InvalidOperationException(message)
{
    public string? Code { get; } = code;
    public int Status { get; } = status;
    public string? Field { get; } = field;
}
