using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>A planned row of the site register: a drawing NICON or a subcontractor will submit.</summary>
public sealed class SiteSubmittalCreateRequest
{
    [Required, MaxLength(300)] public string WorkItem { get; set; } = string.Empty;
    /// <summary>Nicon or Subcontractor.</summary>
    [Required, MaxLength(20)] public string Source { get; set; } = string.Empty;
    public DateOnly? ContractStartDate { get; set; }
    public DateOnly? PlannedSubmitDate { get; set; }
    [Range(1, int.MaxValue)] public int ResponsibleUserId { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
}

/// <summary>
/// Edits a row. While the row is Planned every field of the plan changes; afterwards only the note
/// and the responsible person do, and the other fields must be sent unchanged.
/// </summary>
public sealed class SiteSubmittalUpdateRequest : IConcurrencyRequest
{
    [MaxLength(300)] public string? WorkItem { get; set; }
    [MaxLength(20)] public string? Source { get; set; }
    public DateOnly? ContractStartDate { get; set; }
    public DateOnly? PlannedSubmitDate { get; set; }
    [Range(1, int.MaxValue)] public int ResponsibleUserId { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
    public string? RowVersion { get; set; }
}

/// <summary>A drawing the owner (CĐT) or consultant (TVGS) issued; the row goes straight to Approved. Multipart.</summary>
public sealed class SiteSubmittalIssuedRequest
{
    [Required, MaxLength(300)] public string WorkItem { get; set; } = string.Empty;
    /// <summary>Owner or Consultant.</summary>
    [Required, MaxLength(20)] public string Source { get; set; } = string.Empty;
    public DateOnly? ReceivedDate { get; set; }
    /// <summary>Who issued the drawing.</summary>
    [MaxLength(200)] public string? Issuer { get; set; }
    [Range(1, int.MaxValue)] public int ResponsibleUserId { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
    public IFormFile? File { get; set; }
}

/// <summary>Submits a row, or submits it again after a change request or a recall. Multipart.</summary>
public sealed class SiteSubmittalSubmitRequest : IConcurrencyRequest
{
    public DateOnly? SubmittedDate { get; set; }
    [MaxLength(200)] public string? Recipient { get; set; }
    public DateOnly? ApprovalRequiredDate { get; set; }
    public IFormFile? File { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class SiteSubmittalChangesRequest : IConcurrencyRequest
{
    [MaxLength(2000)] public string? ReviewComment { get; set; }
    public DateOnly? ReviewedAt { get; set; }
    public string? RowVersion { get; set; }
}

/// <summary>Records the approval with the copy confirmed by the owner or consultant. Multipart.</summary>
public sealed class SiteSubmittalApproveRequest : IConcurrencyRequest
{
    public DateOnly? ReviewedAt { get; set; }
    public IFormFile? ApprovedFile { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class SiteSubmittalDistributeRequest : IConcurrencyRequest
{
    public List<int> RecipientUserIds { get; set; } = [];
    public string? RowVersion { get; set; }
}

/// <summary>A recall or a cancellation, both need a reason.</summary>
public sealed class SiteSubmittalReasonRequest : IConcurrencyRequest
{
    [MaxLength(1000)] public string? Reason { get; set; }
    public string? RowVersion { get; set; }
}
