using System.Text.Json.Serialization;
using NihomeBackend.Infrastructure.Serialization;

namespace NihomeBackend.Models.DTOs.Responses;

public sealed record QuotePickerOption(int Id, string Name, string? Code = null);
public sealed record QuotePickerOpportunity(int Id, string Name, int? ProjectId, string? ProjectName, string? ProjectCode);
public sealed record QuotePickerBlocker(int Id, string Name);
public sealed record QuoteCreationWarning(string Code, string Field);
public sealed record QuoteCreationOptions(
    IReadOnlyList<QuotePickerOption> Customers,
    IReadOnlyList<QuotePickerOption> Projects,
    IReadOnlyList<QuotePickerOpportunity> Opportunities,
    QuotePickerOption? Customer = null,
    string? EmptyReason = null,
    IReadOnlyList<QuotePickerBlocker>? Blockers = null,
    bool CanCreateOpportunity = false,
    IReadOnlyList<QuoteCreationWarning>? Warnings = null);

public class QuoteDocumentResponse
{
    public int Id { get; set; }
    public int QuoteId { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public string? Label { get; set; }
    public bool IsMain { get; set; }
    public bool AddedAfterApproval { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? UploadedByUserId { get; set; }
    public string? UploadedByName { get; set; }
}

public class QuoteItemResponse
{
    public int Id { get; set; }
    public string? ItemCode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    [JsonConverter(typeof(DecimalStringJsonConverter))]
    public decimal Quantity { get; set; }
    [JsonConverter(typeof(DecimalStringJsonConverter))]
    public decimal UnitPrice { get; set; }
    [JsonConverter(typeof(DecimalStringJsonConverter))]
    public decimal Amount { get; set; }
    public int SortOrder { get; set; }
    public string? SheetName { get; set; }
    public bool PriceMissing { get; set; }
}

public sealed record QuoteEvidenceApprover(int Step, int UserId);
public sealed record QuoteApprovalEvidence(
    int SchemaVersion,
    int QuoteVersion,
    int? MainDocumentId,
    IReadOnlyList<int> AttachmentDocumentIds,
    decimal SubtotalBeforeTax,
    decimal GrandTotal,
    decimal? ExpectedCost,
    int? SubmittedByUserId,
    DateTime SubmittedAt,
    IReadOnlyList<QuoteEvidenceApprover> SelectedApprovers,
    ContractType? QuoteType = null);

public class QuoteApprovalLogResponse
{
    public int Id { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public int? ByUserId { get; set; }
    public string? ByUserName { get; set; }
    public string? Note { get; set; }
    public QuoteApprovalEvidence? Evidence { get; set; }
    public int? SubmitLogId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class QuoteVersionResponse
{
    public int Version { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public string? Type { get; set; }
    public decimal? ExpectedCost { get; set; }
    public decimal? ExpectedMarginPercent { get; set; }
    public decimal? AreaSqm { get; set; }
    public decimal? UnitPricePerSqm { get; set; }
    public string? PackageDescription { get; set; }
    public int? MaterialRateRevisionId { get; set; }
    public int? InputPriceOfferId { get; set; }
    public string? InputPriceVendorName { get; set; }
    public string? InputPriceSupplierReference { get; set; }
    public string? InputPriceSnapshotJson { get; set; }
    public int? MaterialRateCatalogId { get; set; }
    public string? MaterialRateCatalogCode { get; set; }
    public string? MaterialRateCatalogName { get; set; }
    public int? MaterialRateRevisionVersion { get; set; }
    public DateOnly? PricingEffectiveDate { get; set; }
    public decimal? CatalogUnitPricePerSqm { get; set; }
    public string RateSource { get; set; } = QuoteRateSource.Override.ToString();
    public string? RateOverrideReason { get; set; }
    public int? RateOverrideByUserId { get; set; }
    public DateTime? RateOverrideAt { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal VatPercent { get; set; }
    public decimal GrandTotal { get; set; }
    public List<QuoteItemResponse> Items { get; set; } = new();
    public DateTime CapturedAt { get; set; }
    public bool IsCurrent { get; set; }
}

public class QuoteResponse
{
    public DateTime? ArchivedAt { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }
    public int? CreatedByUserId { get; set; }
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int? OpportunityId { get; set; }
    public string? OpportunityName { get; set; }
    public int CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public bool CustomerArchived { get; set; }
    public int? OperationalProjectId { get; set; }
    public string? ProjectNameText { get; set; }
    public string? ProjectName { get; set; }
    public int? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }

    public string Method { get; set; } = string.Empty;
    public int Version { get; set; }
    public string Currency { get; set; } = string.Empty;

    public string? Type { get; set; }
    public decimal? ExpectedCost { get; set; }
    /// <summary>Null while the price or the cost is missing, or the price is 0.</summary>
    public decimal? ExpectedMarginPercent { get; set; }

    public decimal? AreaSqm { get; set; }
    public decimal? UnitPricePerSqm { get; set; }
    public string? PackageDescription { get; set; }
    public int? MaterialRateRevisionId { get; set; }
    public int? InputPriceOfferId { get; set; }
    public string? InputPriceVendorName { get; set; }
    public string? InputPriceSupplierReference { get; set; }
    public string? InputPriceSnapshotJson { get; set; }
    public int? MaterialRateCatalogId { get; set; }
    public string? MaterialRateCatalogCode { get; set; }
    public string? MaterialRateCatalogName { get; set; }
    public int? MaterialRateRevisionVersion { get; set; }
    public int? ProjectBoqRevisionId { get; set; }
    public int? ProjectBoqRevisionNumber { get; set; }
    public DateOnly? PricingEffectiveDate { get; set; }
    public decimal? CatalogUnitPricePerSqm { get; set; }
    public string RateSource { get; set; } = QuoteRateSource.Override.ToString();
    public string? RateOverrideReason { get; set; }
    public int? RateOverrideByUserId { get; set; }
    public DateTime? RateOverrideAt { get; set; }

    public decimal Subtotal { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal VatPercent { get; set; }
    public decimal GrandTotal { get; set; }
    public string GrandTotalInWords { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;
    public DateTime? ValidUntil { get; set; }
    public int ExpiryReminderDays { get; set; }
    /// <summary>Effective flag — true when Status non-terminal and ValidUntil &lt; now.</summary>
    public bool IsExpired { get; set; }
    public string? Note { get; set; }

    public DateTime? SubmittedAt { get; set; }
    public int? ApprovalApproverUserId { get; set; }
    public string? ApprovalApproverName { get; set; }

    /// <summary>
    /// While waiting for approval: false when the person it is with can no longer approve it,
    /// so Sales may withdraw it. Null otherwise.
    /// </summary>
    public bool? ApprovalApproverAvailable { get; set; }
    public string? ApprovalEmailStatus { get; set; }
    public DateTime? ApprovalEmailSentAt { get; set; }

    /// <summary>The contract already raised from this quote (any status but Cancelled), so the page does not offer a second one.</summary>
    public int? ContractId { get; set; }
    public string? ContractNumber { get; set; }
    /// <summary>True when Finance &amp; Accounting approved the commercial review for the current quote version.</summary>
    public bool FinanceReviewApproved { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;

    public List<QuoteItemResponse> Items { get; set; } = new();
    public List<QuoteApprovalLogResponse> ApprovalLogs { get; set; } = new();

    /// <summary>The approval chain fixed when the quote was sent, with each step's state.</summary>
    public List<QuoteApprovalStepResponse> ApprovalSteps { get; set; } = new();
}

/// <param name="State">Approved, Current or Waiting.</param>
/// <param name="Available">False when this approver can no longer approve (deactivated, other role, no permission).</param>
public sealed record QuoteApprovalStepResponse(int Order, string Name,
    [property: System.Text.Json.Serialization.JsonIgnore] string RuleKey, int ApproverUserId, string ApproverName,
    string State, DateTime? DecidedAt, DateTime? DueAt, bool Available = true)
{
    /// <summary>A person tagged by name, not picked from the workflow's roles.</summary>
    public bool Tagged => RuleKey.Length == 0;
}

/// <summary>
/// A step of an approval workflow as it applies to the next submission, with the people who can
/// approve it: those in the step's roles or role groups. The submitter picks one. <c>RuleKey</c>
/// is stored on the chain and never sent to the client.
/// </summary>
public sealed record QuoteApprovalChainStepResponse(int Order, string Name,
    [property: System.Text.Json.Serialization.JsonIgnore] string RuleKey, int SlaHours,
    IReadOnlyList<QuoteApprovalCandidateResponse> Candidates);

public class QuoteEmailPreviewResponse
{
    public string ToEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool CanEdit { get; set; }
    public string AttachmentFileName { get; set; } = string.Empty;
    public string AttachmentContentType { get; set; } = string.Empty;
}

public sealed record QuoteApprovalPreviewResponse(string PreviewToken, int ApproverUserId,
    string ApproverName, string ToEmail, IReadOnlyList<string> CcEmails, string Subject, string Body, bool EmailEnabled = true);

public sealed record QuoteApprovalCandidateResponse(int Id, string Name, string Email,
    string RoleName, string? RoleLabelKey, int? DepartmentId, string? DepartmentLabelKey);

public class QuoteListItemResponse
{
    public DateTime? ArchivedAt { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int? OpportunityId { get; set; }
    public string? OpportunityName { get; set; }
    public int CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public bool CustomerArchived { get; set; }
    public int? OperationalProjectId { get; set; }
    public string? ProjectNameText { get; set; }
    public string? ProjectName { get; set; }
    public int? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }
    public int? ApprovalApproverUserId { get; set; }
    public int Version { get; set; }
    public string Method { get; set; } = string.Empty;
    public string? Type { get; set; }
    public string Currency { get; set; } = string.Empty;
    public decimal GrandTotal { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? ValidUntil { get; set; }
    public int ExpiryReminderDays { get; set; }
    public bool IsExpiringSoon { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class QuoteListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<QuoteListItemResponse> Items { get; set; } = new();

    /// <summary>Records per status under every other filter, for the list quick views.</summary>
    public Dictionary<string, int> StatusCounts { get; set; } = new();
}

public class QuoteVersionsResponse
{
    public int QuoteId { get; set; }
    public List<QuoteVersionResponse> Versions { get; set; } = new();
}

/// <summary>The project BOQ a BOQ quote can take its lines from: the latest approved revision.</summary>
public class QuoteProjectBoqResponse
{
    public int RevisionId { get; set; }
    public int RevisionNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public int LineCount { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? UpstreamContractNumber { get; set; }
    public string? SourceFileName { get; set; }
    public string? TemplateCode { get; set; }
}

public class QuoteProjectBoqLookupResponse
{
    public QuoteProjectBoqResponse? Latest { get; set; }
}
