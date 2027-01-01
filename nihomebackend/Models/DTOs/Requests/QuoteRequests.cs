using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace NihomeBackend.Models.DTOs.Requests;

public class QuoteItemInput
{
    [StringLength(60)]
    public string? ItemCode { get; set; }

    [Required]
    [StringLength(300, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(30, MinimumLength = 1)]
    public string Unit { get; set; } = string.Empty;

    [Range(0, double.MaxValue)]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal Quantity { get; set; }

    [Range(0, double.MaxValue)]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal UnitPrice { get; set; }

    public int SortOrder { get; set; }
}

public class CreateQuoteRequest
{
    /// <summary>Create an unpriced draft for the Procurement handoff.</summary>
    public bool DraftOnly { get; set; }

    public int? OpportunityId { get; set; }

    public int? CustomerId { get; set; }
    public int? OperationalProjectId { get; set; }

    public int? OwnerUserId { get; set; }

    // Basic drafts omit the output method; legacy priced creates default to UnitCost.
    public QuoteMethod? Method { get; set; }

    /// <summary>Design, Construction or DesignAndBuild; required to send for approval.</summary>
    public ContractType? Type { get; set; }

    /// <summary>Expected cost before VAT; required to send for approval.</summary>
    [Range(0, double.MaxValue)]
    public decimal? ExpectedCost { get; set; }

    // --- Unit-cost mode (required when Method=UnitCost) ---
    [Range(0, double.MaxValue)]
    public decimal? AreaSqm { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? UnitPricePerSqm { get; set; }

    public int? MaterialRateCatalogId { get; set; }
    public int? InputPriceOfferId { get; set; }
    public DateOnly? PricingEffectiveDate { get; set; }

    [StringLength(500, MinimumLength = 10)]
    public string? RateOverrideReason { get; set; }

    [StringLength(2000)]
    public string? PackageDescription { get; set; }

    // --- BOQ mode: lines come from the project's latest approved BOQ revision ---
    public int? ProjectBoqRevisionId { get; set; }

    // Price before discount and VAT, typed by Sales when the BOQ is a kept file with no lines (FR-004b).
    public decimal? BoqManualSubtotal { get; set; }

    // Rejected for BOQ quotes; kept so a client still sending lines gets a clear error.
    public List<QuoteItemInput> Items { get; set; } = new();

    [Range(0, 100)]
    public decimal DiscountPercent { get; set; }

    [Range(0, 100)]
    public decimal? VatPercent { get; set; }

    /// <summary>Optional; defaults to CreatedAt + 30 days when omitted.</summary>
    public DateTime? ValidUntil { get; set; }

    /// <summary>Days before ValidUntil to remind the owner (0 = on the day). Omit to keep the current value.</summary>
    [Range(0, ReminderDefaults.MaxDaysBefore)]
    public int? ExpiryReminderDays { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }
}

public sealed class CreateFileQuoteRequest
{
    [Range(1, int.MaxValue)]
    public int CustomerId { get; set; }

    public int? OpportunityId { get; set; }
    public int? OperationalProjectId { get; set; }

    [StringLength(300)]
    public string? ProjectNameText { get; set; }

    public ContractType? Type { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? SubtotalBeforeTax { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? ExpectedCost { get; set; }

    [Range(0, 100)]
    public decimal? VatPercent { get; set; }

    public DateTime? ValidUntil { get; set; }
    public int? InputPriceOfferId { get; set; }
    public IFormFile? File { get; set; }
}

public class UpdateQuoteRequest : IConcurrencyRequest
{
    private string? _note;
    private readonly HashSet<string> _specifiedFields = [];
    private ContractType? _type;
    private decimal? _expectedCost;
    private int? _inputPriceOfferId;
    private decimal? _vatPercent;
    private DateTime? _validUntil;
    private decimal? _subtotalBeforeTax;
    private string? _projectNameText;
    private int? _customerId;
    private int? _opportunityId;
    private int? _operationalProjectId;

    public bool IsSpecified(string propertyName) => _specifiedFields.Contains(propertyName);

    public string? RowVersion { get; set; }

    public int? OwnerUserId { get; set; }

    [Range(0, double.MaxValue)]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal? SubtotalBeforeTax
    {
        get => _subtotalBeforeTax;
        set
        {
            _subtotalBeforeTax = value;
            _specifiedFields.Add(nameof(SubtotalBeforeTax));
        }
    }

    [StringLength(300)]
    public string? ProjectNameText
    {
        get => _projectNameText;
        set
        {
            _projectNameText = value;
            _specifiedFields.Add(nameof(ProjectNameText));
        }
    }

    public int? CustomerId
    {
        get => _customerId;
        set
        {
            _customerId = value;
            _specifiedFields.Add(nameof(CustomerId));
        }
    }
    public int? OpportunityId
    {
        get => _opportunityId;
        set
        {
            _opportunityId = value;
            _specifiedFields.Add(nameof(OpportunityId));
        }
    }
    public int? OperationalProjectId
    {
        get => _operationalProjectId;
        set
        {
            _operationalProjectId = value;
            _specifiedFields.Add(nameof(OperationalProjectId));
        }
    }

    // A basic, unpriced draft selects its output method on the first pricing update.
    // Once priced, the method remains immutable for compatibility with quote versions.
    public QuoteMethod? Method { get; set; }

    /// <summary>Omit to keep the current type.</summary>
    public ContractType? Type
    {
        get => _type;
        set
        {
            _type = value;
            _specifiedFields.Add(nameof(Type));
        }
    }

    /// <summary>Omit to keep the current cost.</summary>
    [Range(0, double.MaxValue)]
    public decimal? ExpectedCost
    {
        get => _expectedCost;
        set
        {
            _expectedCost = value;
            _specifiedFields.Add(nameof(ExpectedCost));
        }
    }

    public decimal? AreaSqm { get; set; }
    public decimal? UnitPricePerSqm { get; set; }
    public int? MaterialRateCatalogId { get; set; }
    public int? InputPriceOfferId
    {
        get => _inputPriceOfferId;
        set
        {
            _inputPriceOfferId = value;
            _specifiedFields.Add(nameof(InputPriceOfferId));
        }
    }
    public DateOnly? PricingEffectiveDate { get; set; }

    [StringLength(500, MinimumLength = 10)]
    public string? RateOverrideReason { get; set; }

    [StringLength(2000)]
    public string? PackageDescription { get; set; }

    public int? ProjectBoqRevisionId { get; set; }

    // Price before discount and VAT, typed by Sales when the BOQ is a kept file with no lines (FR-004b).
    public decimal? BoqManualSubtotal { get; set; }

    public List<QuoteItemInput> Items { get; set; } = new();

    [Range(0, 100)]
    public decimal DiscountPercent { get; set; }

    [Range(0, 100)]
    public decimal? VatPercent
    {
        get => _vatPercent;
        set
        {
            _vatPercent = value;
            _specifiedFields.Add(nameof(VatPercent));
        }
    }

    public DateTime? ValidUntil
    {
        get => _validUntil;
        set
        {
            _validUntil = value;
            _specifiedFields.Add(nameof(ValidUntil));
        }
    }

    /// <summary>Days before ValidUntil to remind the owner (0 = on the day). Omit to keep the current value.</summary>
    [Range(0, ReminderDefaults.MaxDaysBefore)]
    public int? ExpiryReminderDays { get; set; }

    [StringLength(4000)]
    public string? Note
    {
        get => _note;
        set
        {
            _note = value;
            _specifiedFields.Add(nameof(Note));
        }
    }
}

public sealed class LinkQuoteProjectRequest : IConcurrencyRequest
{
    [Range(1, int.MaxValue)]
    public int OperationalProjectId { get; set; }
    public string? RowVersion { get; set; }
}

public class QuoteWorkflowRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [StringLength(2000)]
    public string? Note { get; set; }
    public int? ApproverUserId { get; set; }

    /// <summary>
    /// The person chosen for each step of the approval chain that needs a choice, in step
    /// order. A single-step chain may send <see cref="ApproverUserId"/> instead.
    /// </summary>
    [MaxLength(20)]
    public List<int>? ApproverUserIds { get; set; }
    public string? PreviewToken { get; set; }

    public IReadOnlyList<int> ChosenApprovers() =>
        ApproverUserIds is { Count: > 0 } ids ? ids : ApproverUserId is int id ? [id] : [];
}

public sealed class QuoteApprovalPreviewRequest
{
    public int? ApproverUserId { get; set; }

    /// <summary>The person chosen for each step that needs a choice, in step order.</summary>
    [MaxLength(20)]
    public List<int>? ApproverUserIds { get; set; }
    public string? RowVersion { get; set; }

    public IReadOnlyList<int> ChosenApprovers() =>
        ApproverUserIds is { Count: > 0 } ids ? ids : ApproverUserId is int id ? [id] : [];
}

public class SendQuoteEmailRequest : QuoteWorkflowRequest
{
    [Required, StringLength(150)]
    public string ToEmail { get; set; } = string.Empty;

    [Required, StringLength(200)]
    public string Subject { get; set; } = string.Empty;

    [Required, StringLength(8000)]
    public string Body { get; set; } = string.Empty;

    [RegularExpression("^(vi|en|zh|ja)$")]
    public string LanguageCode { get; set; } = "vi";
}

public class ExtendQuoteValidityRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [Required]
    public DateTime NewValidUntil { get; set; }

    [StringLength(1900)]
    public string? Note { get; set; }
}
