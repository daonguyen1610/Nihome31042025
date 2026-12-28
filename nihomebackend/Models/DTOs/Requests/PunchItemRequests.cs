using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
namespace NihomeBackend.Models.DTOs.Requests;

public class SetPunchPinRequest
{
    public int IfcReleaseItemId { get; set; }
    /// <summary>The reopen cycle the screen showed; a stale screen is refused.</summary>
    [JsonRequired]
    public int ReopenCycle { get; set; }
    /// <summary>The newest pin the screen showed, to tell a resend from pinning an old spot again.</summary>
    public int? LastPinId { get; set; }
    [JsonRequired]
    public int Page { get; set; } = 1;
    [JsonRequired]
    public decimal X { get; set; }
    [JsonRequired]
    public decimal Y { get; set; }
}

public class PunchItemListParams
{
    public bool Archived { get; set; }
    public int? OperationalProjectId { get; set; }
    public int? DesignProjectId { get; set; }
    public int? AssigneeUserId { get; set; }
    /// <summary>Comma-separated status names.</summary>
    public string? Status { get; set; }
    /// <summary>Comma-separated severity names.</summary>
    public string? Severity { get; set; }
    public bool? OverdueOnly { get; set; }
    /// <summary>Deadline range, both ends included.</summary>
    public DateOnly? DueFrom { get; set; }
    public DateOnly? DueTo { get; set; }
    /// <summary>When true, hides Verified + Cancelled.</summary>
    public bool? OpenOnly { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public class CreatePunchItemRequest
{
    /// <summary>The Project the record belongs to; taken from the source dossier when left out.</summary>
    public int? OperationalProjectId { get; set; }
    /// <summary>Optional source design dossier; it must belong to the same Project.</summary>
    public int? DesignProjectId { get; set; }
    public string? PunchCode { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Location { get; set; }
    public string Severity { get; set; } = "Medium";
    public string RootCause { get; set; } = "Unclassified";
    public int? ResponsibleDesignUserId { get; set; }
    public string? RootCauseNote { get; set; }
    public int? AssigneeUserId { get; set; }
    public DateOnly? Deadline { get; set; }
    public string? Note { get; set; }
}

public class UpdatePunchItemRequest
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Location { get; set; }
    public string Severity { get; set; } = "Medium";
    public string RootCause { get; set; } = "Unclassified";
    public int? ResponsibleDesignUserId { get; set; }
    public string? RootCauseNote { get; set; }
    public int? AssigneeUserId { get; set; }
    public DateOnly? Deadline { get; set; }
    [StringLength(2000)]
    public string? ResolutionNote { get; set; }
    public string? Note { get; set; }
}

public class TransitionPunchStatusRequest
{
    public string Status { get; set; } = string.Empty;
    /// <summary>Optional note captured with the transition (audit trail).</summary>
    [StringLength(2000)]
    public string? ResolutionNote { get; set; }
    public string? RootCause { get; set; }
    public int? ResponsibleDesignUserId { get; set; }
    public string? RootCauseNote { get; set; }
    /// <summary>Verify only: the source design dossier, set once when the item has none (same Project).</summary>
    public int? DesignProjectId { get; set; }
}
