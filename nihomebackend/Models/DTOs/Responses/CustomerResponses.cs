using System.Text.Json.Serialization;

namespace NihomeBackend.Models.DTOs.Responses;

public enum CustomerGroup
{
    NoOpportunity,
    Opportunity,
    Quoted,
    Signed,
    ProjectCompleted,
}

public class CustomerContactResponse
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Position { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public bool IsPrimary { get; set; }
    public bool IsLegalRepresentative { get; set; }
    public DateTime? LegalRepresentativeSince { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class CustomerActivityResponse
{
    public int Id { get; set; }
    public CustomerActivityType Type { get; set; }
    public DateTime OccurredAt { get; set; }
    /// <summary>Set when the entry has a date but no time; show this date, not OccurredAt.</summary>
    public DateOnly? OccurredOn { get; set; }
    public string Content { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateOnly? FollowUpDate { get; set; }
}

public class CustomerDocumentResponse
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public string? Label { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? UploadedByUserId { get; set; }
    public string? UploadedByName { get; set; }
}

public class CustomerResponse
{
    public int Id { get; set; }
    public CustomerType Type { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? TaxId { get; set; }
    public string? Address { get; set; }
    public string? RepresentativeName { get; set; }
    public int? RepresentativeBirthYear { get; set; }
    public string? RepresentativeAddress { get; set; }
    public string? EnglishName { get; set; }
    public int? LegalRepresentativeContactId { get; set; }
    public string SourceCode { get; set; } = string.Empty;
    public string? BusinessSectorCode { get; set; }
    public string? BusinessDetail { get; set; }
    public CustomerRelationshipStatus RelationshipStatus { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CustomerGroup? Group { get; set; }
    public int? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public DateTime? ArchivedAt { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }
    public List<CustomerContactResponse> Contacts { get; set; } = new();
    public List<CustomerActivityResponse> Activities { get; set; } = new();
}

public class CustomerListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<CustomerResponse> Items { get; set; } = new();

    /// <summary>Records per status under every other filter, for the list quick views.</summary>
    public Dictionary<string, int> StatusCounts { get; set; } = new();

    /// <summary>Records per group under every other filter, including relationship status.</summary>
    public Dictionary<string, int> GroupCounts { get; set; } = new();
}

/// <summary>
/// Returned when a caller tries to save a customer whose TaxId (Company)
/// or primary Phone (Individual) already exists and no
/// <c>DuplicateOverrideReason</c> was supplied. Mapped to HTTP 409 so the
/// FE can show the collision + prompt for a reason before retrying.
/// </summary>
public class CustomerDuplicateResponse
{
    public string Field { get; set; } = string.Empty;   // "TaxId" | "Phone"
    public string Value { get; set; } = string.Empty;
    public int? ExistingCustomerId { get; set; }
    public string? ExistingCustomerName { get; set; }
    public bool ExistingCustomerArchived { get; set; }
    public bool ExistingCustomerPurgeBlocking { get; set; }
    public string Message { get; set; } = string.Empty;
}
