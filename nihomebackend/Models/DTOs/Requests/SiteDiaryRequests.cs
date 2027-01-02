namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>
/// List/filter parameters for <c>GET /api/site-diaries</c> — matches the
/// NIH-142 slice-1 DoD (project + date range + weather + status +
/// text search + pagination).
/// </summary>
public class SiteDiaryListParams
{
    public int? OperationalProjectId { get; set; }
    public int? DesignProjectId { get; set; }
    public string? WeatherCode { get; set; }
    /// <summary>Comma-separated status names (Draft,Submitted,Confirmed).</summary>
    public string? Status { get; set; }
    public DateOnly? DateFrom { get; set; }
    public DateOnly? DateTo { get; set; }
    /// <summary>Matches work-performed / incidents / materials text.</summary>
    public string? Search { get; set; }
    /// <summary>True lists the archived diaries instead of the active ones.</summary>
    public bool Archived { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public class CreateSiteDiaryRequest
{
    /// <summary>The Project the record belongs to; taken from the source dossier when left out.</summary>
    public int? OperationalProjectId { get; set; }
    /// <summary>Optional source design dossier; it must belong to the same Project.</summary>
    public int? DesignProjectId { get; set; }
    public DateOnly DiaryDate { get; set; }
    public string WeatherCode { get; set; } = string.Empty;
    public string? WeatherNote { get; set; }
    public int HeadcountLabor { get; set; }
    public int HeadcountEngineers { get; set; }
    public int HeadcountSupervisors { get; set; }
    public int HeadcountSubcontractors { get; set; }
    public string? MachinesSummary { get; set; }
    public string? MaterialsReceived { get; set; }
    public string WorkPerformed { get; set; } = string.Empty;
    public string? Incidents { get; set; }
    public string? Note { get; set; }
}

public class UpdateSiteDiaryRequest
{
    public DateOnly DiaryDate { get; set; }
    public string WeatherCode { get; set; } = string.Empty;
    public string? WeatherNote { get; set; }
    public int HeadcountLabor { get; set; }
    public int HeadcountEngineers { get; set; }
    public int HeadcountSupervisors { get; set; }
    public int HeadcountSubcontractors { get; set; }
    public string? MachinesSummary { get; set; }
    public string? MaterialsReceived { get; set; }
    public string WorkPerformed { get; set; } = string.Empty;
    public string? Incidents { get; set; }
    public string? Note { get; set; }
}

public class BulkArchiveSiteDiariesRequest
{
    public List<int> Ids { get; set; } = new();
    public string Reason { get; set; } = string.Empty;
}

public class ArchiveSiteDiaryRequest
{
    public string Reason { get; set; } = string.Empty;
}

public sealed class UploadSiteDiaryPhotoRequest
{
    public IFormFile? File { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(500)]
    public string? Caption { get; set; }

    public int? ConstructionTaskId { get; set; }
    public Guid RetryKey { get; set; }
}
