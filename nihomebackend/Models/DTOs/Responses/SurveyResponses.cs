namespace NihomeBackend.Models.DTOs.Responses;

public record SurveyArchiveActionsResponse(bool CanArchive, bool CanRestore, bool CanPurge);

public class SurveyResponse
{
    public DateTime? ArchivedAt { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }
    public SurveyArchiveActionsResponse ArchiveActions { get; set; } = new(false, false, false);
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;

    public string? ConstructionTypeCode { get; set; }
    /// <summary>Resolved label for <see cref="ConstructionTypeCode"/> from master data.</summary>
    public string? ConstructionTypeLabel { get; set; }

    public DateTime SurveyDate { get; set; }
    public TimeOnly? SurveyTime { get; set; }
    /// <summary>Planned or Completed.</summary>
    public string Status { get; set; } = "Planned";
    public DateTime? CompletedAt { get; set; }
    public string? CompletedByName { get; set; }

    public int? SurveyorUserId { get; set; }
    public string? SurveyorName { get; set; }
    public List<SurveyParticipantResponse> Participants { get; set; } = new();

    public int? LinkedProjectId { get; set; }
    public string? LinkedProjectName { get; set; }

    public int? LinkedOpportunityId { get; set; }
    public string? LinkedOpportunityName { get; set; }
    public bool LinkedOpportunityArchived { get; set; }

    public int OperationalProjectId { get; set; }
    public string? OperationalProjectName { get; set; }
    /// <summary>Set only when the caller can open the customer.</summary>
    public int? CustomerId { get; set; }
    public string? CustomerName { get; set; }

    public string? Note { get; set; }

    public string DriveSyncStatus { get; set; } = string.Empty;
    public string? DriveSyncError { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public string? DriveFolderLink { get; set; }
    public List<SurveyMediaResponse> Media { get; set; } = new();
    public List<SurveyChecklistResultResponse> ChecklistResults { get; set; } = new();
    public List<SurveySiteConditionResponse> SiteConditions { get; set; } = new();

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Slimmed-down row used by the NIH-99 list view.</summary>
public class SurveyListItemResponse
{
    public DateTime? ArchivedAt { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }
    public SurveyArchiveActionsResponse ArchiveActions { get; set; } = new(false, false, false);
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;

    public string? ConstructionTypeCode { get; set; }
    public string? ConstructionTypeLabel { get; set; }

    public DateTime SurveyDate { get; set; }
    public TimeOnly? SurveyTime { get; set; }
    /// <summary>Planned or Completed.</summary>
    public string Status { get; set; } = "Planned";
    public DateTime? CompletedAt { get; set; }
    public string? CompletedByName { get; set; }

    public int? SurveyorUserId { get; set; }
    public string? SurveyorName { get; set; }
    public List<SurveyParticipantResponse> Participants { get; set; } = new();

    public int? LinkedProjectId { get; set; }
    public string? LinkedProjectName { get; set; }

    public int? LinkedOpportunityId { get; set; }
    public string? LinkedOpportunityName { get; set; }
    public bool LinkedOpportunityArchived { get; set; }

    public int OperationalProjectId { get; set; }
    public string? OperationalProjectName { get; set; }
    /// <summary>Set only when the caller can open the customer.</summary>
    public int? CustomerId { get; set; }
    public string? CustomerName { get; set; }

    public string DriveSyncStatus { get; set; } = string.Empty;
    public string? DriveSyncError { get; set; }
    public DateTime? LastSyncedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

public class SurveyListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<SurveyListItemResponse> Items { get; set; } = new();
}

/// <summary>
/// One row of the NIH-101 detail-page History tab. Sourced from the audit
/// log stream filtered by <c>ResourceType == EntityTypes.Survey</c> and the
/// row id.
/// </summary>
public class SurveyTimelineEvent
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? Message { get; set; }
    public int? UserId { get; set; }
    public string? UserName { get; set; }
}

public class SurveyMediaResponse
{
    public long Id { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public long Size { get; set; }
    public string? Note { get; set; }
    public DateTime? CapturedAt { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string SyncStatus { get; set; } = string.Empty;
    public int SyncAttemptCount { get; set; }
    public int MaxSyncAttempts { get; set; }
    public string? SyncError { get; set; }
    public DateTime? NextSyncAttemptAt { get; set; }
    public DateTime? LastSyncAttemptAt { get; set; }
    public DateTime? SyncedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public string ContentUrl { get; set; } = string.Empty;
}

public class SurveyChecklistResultResponse
{
    public long Id { get; set; }
    public string TemplateCode { get; set; } = string.Empty;
    public string TemplateTitle { get; set; } = string.Empty;
    public string? Status { get; set; }
    public string? Note { get; set; }
    public int SortOrder { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class SurveySyncLogResponse
{
    public long MediaId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; }
    public string? Error { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? SyncedAt { get; set; }
}

public class SurveyDriveConnectionStatusResponse
{
    public string Status { get; set; } = string.Empty;
    public string SyncMode { get; set; } = "PushOnly";
    public string? AccountEmail { get; set; }
    public string? StorageType { get; set; }
    public string? RootFolderName { get; set; }
    public string? RootFolderLink { get; set; }
    public string? Error { get; set; }
}

public sealed class SurveySiteConditionResponse
{
    public long Id { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string StatusCode { get; set; } = string.Empty;
    public decimal? NumericValue { get; set; }
    public string? UnitCode { get; set; }
    public string? ReferenceCode { get; set; }
    public string? Description { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class SurveySiteConditionImportResponse
{
    public List<SurveySiteConditionResponse> Conditions { get; set; } = [];
    public List<CsvImportError> Errors { get; set; } = [];
}

public class SurveyParticipantResponse
{
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
}
