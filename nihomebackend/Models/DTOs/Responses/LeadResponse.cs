namespace NihomeBackend.Models.DTOs.Responses;

public class LeadResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string SourceCode { get; set; } = string.Empty;
    public string SegmentCode { get; set; } = "unclassified";
    public LeadStatus Status { get; set; }
    public int? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }
    public string? Note { get; set; }
    public DateOnly? ResponseDueDate { get; set; }
    /// <summary>The lead is still open and its response date has passed (Vietnam date).</summary>
    public bool ResponseOverdue { get; set; }
    public DateTime? ConvertedAt { get; set; }
    public int? ConvertedCustomerId { get; set; }
    public string? ConvertedCustomerName { get; set; }
    public bool CustomerArchived { get; set; }
    public int? ConvertedOpportunityId { get; set; }
    /// <summary>Set on the detail only.</summary>
    public bool ConvertedOpportunityArchived { get; set; }
    public DateTime? ArchivedAt { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<LeadActivityResponse> Activities { get; set; } = new();
}

public class LeadActivityResponse
{
    public int Id { get; set; }
    public LeadActivityType Type { get; set; }
    public string Content { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; }
}
