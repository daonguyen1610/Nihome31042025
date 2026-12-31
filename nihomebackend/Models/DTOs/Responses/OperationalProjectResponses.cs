namespace NihomeBackend.Models.DTOs.Responses;

public sealed class OperationalProjectCodeSuggestionResponse
{
    public string Code { get; set; } = string.Empty;
}

public class OperationalProjectListItemResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public bool CustomerArchived { get; set; }
    public int? ProjectManagerUserId { get; set; }
    public string? ProjectManagerName { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? SiteAddress { get; set; }
    public ProjectConstructionKind? ConstructionKind { get; set; }
    public string? BusinessSectorCode { get; set; }
    public decimal? SiteAreaM2 { get; set; }
    public int? FinalProjectBoqRevisionId { get; set; }
    public int OpportunityCount { get; set; }
    public int QuoteCount { get; set; }
    public int ContractCount { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class OperationalProjectListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<OperationalProjectListItemResponse> Items { get; set; } = new();
}

public class OperationalProjectResponse : OperationalProjectListItemResponse
{
    public string? Note { get; set; }
    /// <summary>The sector's name in the user's language (also for one switched off).</summary>
    public string? BusinessSectorName { get; set; }
    public int? DesignProjectId { get; set; }
    public string? DesignProjectCode { get; set; }
    public List<OperationalProjectDesignResponse> DesignProjects { get; set; } = new();
    public string RowVersion { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public ProjectDriveRenameResponse? LatestCodeChange { get; set; }
    /// <summary>Every category folder of the project tree exists on Drive; null while Drive is off.</summary>
    public bool? DriveFoldersReady { get; set; }
    /// <summary>A bound folder was found trashed or removed on Drive.</summary>
    public bool? DriveFoldersDeleted { get; set; }
    /// <summary>The caller may edit and delete (all-projects view, manager or creator); null outside the detail read.</summary>
    public bool? CanManage { get; set; }
    /// <summary>The caller may assign work on the project; null outside the detail read.</summary>
    public bool? CanAssignWork { get; set; }
    /// <summary>A contract is signed (gate 3), so the project code can no longer change.</summary>
    public bool CodeLocked { get; set; }
    /// <summary>The start or end date comes from the signed sale contracts (M-04), so the form shows it read-only.</summary>
    public bool StartFromContracts { get; set; }
    public bool EndFromContracts { get; set; }
    public OperationalProjectContractSummaryResponse ContractSummary { get; set; } = new();
    public List<OperationalProjectOpportunityResponse> Opportunities { get; set; } = new();
    public List<OperationalProjectQuoteResponse> Quotes { get; set; } = new();
    public List<OperationalProjectContractResponse> Contracts { get; set; } = new();
}

public sealed class OperationalProjectDesignResponse
{
    public int Id { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int? ContractId { get; set; }
    public string Status { get; set; } = string.Empty;
}

public sealed class ProjectDriveRenameResponse
{
    public long Id { get; set; }
    public string OldCode { get; set; } = string.Empty;
    public string NewCode { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int AttemptCount { get; set; }
    public string? Error { get; set; }
    public DateTime ChangedAt { get; set; }
    public DateTime? RenamedAt { get; set; }
}

public class OperationalProjectContractSummaryResponse
{
    public int ActiveContractCount { get; set; }
    public int UpstreamContractCount { get; set; }
    public decimal UpstreamCurrentValue { get; set; }
    public int DownstreamContractCount { get; set; }
    public decimal DownstreamCurrentValue { get; set; }
    public decimal ScheduledPaymentAmount { get; set; }
    public decimal PaidPaymentAmount { get; set; }
    public decimal PaymentProgressPercent { get; set; }
}

public class OperationalProjectOpportunityResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Stage { get; set; } = string.Empty;
    public decimal EstimatedValue { get; set; }
    public string Currency { get; set; } = string.Empty;
    public int WinProbability { get; set; }
    public DateTime? ExpectedCloseDate { get; set; }
    public string? CustomerName { get; set; }
    public string? OwnerName { get; set; }
    public string? LostReasonCode { get; set; }
}

public class OperationalProjectQuoteResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public int Version { get; set; }
    public decimal? AreaSqm { get; set; }
    public decimal? UnitPricePerSqm { get; set; }
    public string? PackageDescription { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal VatPercent { get; set; }
    public decimal GrandTotal { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateTime? ValidUntil { get; set; }
    public bool IsExpired { get; set; }
    public string? Note { get; set; }
    public string? CustomerName { get; set; }
    public string? OwnerName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<OperationalProjectQuoteItemResponse> Items { get; set; } = new();
}

public class OperationalProjectQuoteItemResponse
{
    public int Id { get; set; }
    public string? ItemCode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public string? SheetName { get; set; }
    public bool PriceMissing { get; set; }
}

public class OperationalProjectContractResponse
{
    public int Id { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public ContractDirection Direction { get; set; }
    public ContractType Type { get; set; }
    public int? VendorId { get; set; }
    public string? VendorCode { get; set; }
    public string? VendorName { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public string Currency { get; set; } = string.Empty;
    public decimal ApprovedVoTotal { get; set; }
    public decimal CurrentValue { get; set; }
    public int PaymentMilestoneCount { get; set; }
    public int PaidMilestoneCount { get; set; }
    public decimal ScheduledPaymentAmount { get; set; }
    public decimal PaidPaymentAmount { get; set; }
    public decimal PaymentProgressPercent { get; set; }
    public DateTime? SignedDate { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? ScopeOfWork { get; set; }
    public string? Note { get; set; }
    public string? CustomerName { get; set; }
    public string? OwnerName { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class OperationalProjectContractAttachmentResponse
{
    public int Id { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public string? Label { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class OperationalProjectPaymentMilestoneResponse
{
    public int Id { get; set; }
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal PercentValue { get; set; }
    public decimal Amount { get; set; }
    public DateTime? DueDate { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class OperationalProjectTimelineItemResponse
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal PercentValue { get; set; }
    public decimal Amount { get; set; }
    public DateTime? PlannedDate { get; set; }
    public DateTime? ActualDate { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; }
}
