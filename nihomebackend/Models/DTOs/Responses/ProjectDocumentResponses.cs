namespace NihomeBackend.Models.DTOs.Responses;

public sealed class ProjectDocumentCategoryResponse
{
    public bool CanUpload { get; set; }
    public string Value { get; set; } = string.Empty;
    public string FolderPath { get; set; } = string.Empty;
    public string TranslationKey { get; set; } = string.Empty;
}

public sealed class ProjectDocumentResponse
{
    public long Id { get; set; }
    public int OperationalProjectId { get; set; }
    public string Category { get; set; } = string.Empty;
    public string SourceModule { get; set; } = string.Empty;
    public string SourceType { get; set; } = string.Empty;
    public string? SourceEntityType { get; set; }
    public string? SourceSlot { get; set; }
    public long? SourceRecordId { get; set; }
    public int? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public bool CustomerArchived { get; set; }
    public int? ContractId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long Size { get; set; }
    public string Sha256 { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public long Generation { get; set; }
    public string DesiredOperation { get; set; } = string.Empty;
    public string SyncStatus { get; set; } = string.Empty;
    public int SyncAttemptCount { get; set; }
    public int MaxSyncAttempts { get; set; }
    public string? SyncError { get; set; }
    public DateTime? NextSyncAttemptAt { get; set; }
    public string? DriveWebViewLink { get; set; }
    public DateTime? DriveModifiedAt { get; set; }
    /// <summary>When the background job last confirmed the file on Drive.</summary>
    public DateTime? DriveCheckedAt { get; set; }
    /// <summary>The server still holds the original, so it can be downloaded or sent to Drive again.</summary>
    public bool HasServerCopy { get; set; }
    /// <summary>Host-relative path of a file that another record owns, so that record's screen can find its Drive state. Empty for uploaded files.</summary>
    public string? ManagedPath { get; set; }
    public bool IsDownloadable { get; set; }
    public string? UnsupportedReason { get; set; }
    public string ConflictState { get; set; } = string.Empty;
    public long? ConflictWithDocumentId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
