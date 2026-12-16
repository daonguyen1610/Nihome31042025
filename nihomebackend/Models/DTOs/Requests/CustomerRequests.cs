using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public class UpsertCustomerContactRequest
{
    /// <summary>When present, updates the existing contact; otherwise creates a new one.</summary>
    public int? Id { get; set; }

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string FullName { get; set; } = string.Empty;

    [StringLength(150)]
    public string? Position { get; set; }

    [StringLength(30)]
    public string? Phone { get; set; }

    [StringLength(150)]
    [EmailAddress]
    public string? Email { get; set; }

    public bool IsPrimary { get; set; }

    public bool IsLegalRepresentative { get; set; }

    /// <summary>The language emails to this person are written in; left out, a new contact gets Vietnamese and an existing one keeps its language.</summary>
    [RegularExpression("^(vi|en|zh|ja)$", ErrorMessage = "Ngôn ngữ nhận email chỉ là vi, en, zh hoặc ja. Ví dụ: en.")]
    public string? EmailLanguage { get; set; }
}

public class CreateCustomerRequest
{
    [Required]
    public CustomerType Type { get; set; } = CustomerType.Individual;

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [StringLength(30)]
    public string? TaxId { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(200)]
    public string? RepresentativeName { get; set; }

    /// <summary>Companies only; checked in the service (1900 to this year) with a clear message.</summary>
    public int? RepresentativeBirthYear { get; set; }

    [StringLength(500)]
    public string? RepresentativeAddress { get; set; }

    [StringLength(200)]
    public string? EnglishName { get; set; }

    [Required]
    [StringLength(60, MinimumLength = 1)]
    public string SourceCode { get; set; } = string.Empty;

    /// <summary>Optional master-data code from <c>business_sector</c>.</summary>
    [StringLength(60)]
    public string? BusinessSectorCode { get; set; }

    [StringLength(500)]
    public string? BusinessDetail { get; set; }

    /// <summary>Optional explicit owner. If null, service assigns caller (when sales) or leaves unassigned.</summary>
    public int? OwnerUserId { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }

    /// <summary>
    /// Initial primary contact — required so a customer always has ≥1 contact
    /// with a primary flag. Additional contacts can be added via
    /// <see cref="UpsertCustomerContactRequest"/> on the customer detail.
    /// </summary>
    [Required]
    public UpsertCustomerContactRequest PrimaryContact { get; set; } = new();

    /// <summary>
    /// Optional caller-supplied reason for saving despite a detected duplicate
    /// (matching TaxId for Company or matching primary phone for Individual).
    /// When null and a duplicate exists the service returns a 409-style
    /// error with the collision detail.
    /// </summary>
    [StringLength(500)]
    public string? DuplicateOverrideReason { get; set; }
}

public class UpdateCustomerRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [Required]
    public CustomerType Type { get; set; } = CustomerType.Individual;

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [StringLength(30)]
    public string? TaxId { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(200)]
    public string? RepresentativeName { get; set; }

    /// <summary>Companies only; checked in the service (1900 to this year) with a clear message.</summary>
    public int? RepresentativeBirthYear { get; set; }

    [StringLength(500)]
    public string? RepresentativeAddress { get; set; }

    [StringLength(200)]
    public string? EnglishName { get; set; }

    [Required]
    [StringLength(60, MinimumLength = 1)]
    public string SourceCode { get; set; } = string.Empty;

    /// <summary>Optional master-data code from <c>business_sector</c>.</summary>
    [StringLength(60)]
    public string? BusinessSectorCode { get; set; }

    [StringLength(500)]
    public string? BusinessDetail { get; set; }

    [Required]
    public CustomerRelationshipStatus RelationshipStatus { get; set; }

    public int? OwnerUserId { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }

    [StringLength(500)]
    public string? DuplicateOverrideReason { get; set; }
}

public class CreateCustomerActivityRequest
{
    [Required]
    public CustomerActivityType Type { get; set; }

    [Required]
    [StringLength(4000, MinimumLength = 1)]
    public string Content { get; set; } = string.Empty;

    /// <summary>Optional back-dated occurrence time; defaults to now on the server.</summary>
    public DateTime? OccurredAt { get; set; }

    /// <summary>Optional care date with no time (today or earlier); takes precedence over OccurredAt.</summary>
    public DateOnly? OccurredOn { get; set; }

    /// <summary>Optional date to call back or visit; the author is reminded on that day.</summary>
    public DateOnly? FollowUpDate { get; set; }
}
