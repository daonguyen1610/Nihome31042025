using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Responses;

public enum ContractPhase
{
    Negotiation,
    Execution,
    Completion,
    Liquidation,
}

public class ContractSourceLeadResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime ConvertedAt { get; set; }
    public bool Archived { get; set; }
}

public class ContractResponse
{
    public bool CreatedDirectlyWithoutRfq { get; set; }
    public ContractPhase? Phase { get; set; }
    public DateOnly? WarrantyEndsOn { get; set; }
    public bool GateSixNotApplicable { get; set; }
    public bool HasOutstandingHseFines { get; set; }
    public int? SourceContractId { get; set; }
    public string? ContinuationKind { get; set; }
    public string? ContinuationReason { get; set; }


    public int Id { get; set; }
    public string ContractNumber { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public bool CustomerArchived { get; set; }

    public ContractDirection Direction { get; set; }
    public ContractType Type { get; set; }
    public int? VendorId { get; set; }
    public string? VendorCode { get; set; }
    public string? VendorName { get; set; }

    public int? OperationalProjectId { get; set; }
    public string? OperationalProjectCode { get; set; }
    public string? OperationalProjectName { get; set; }

    /// <summary>
    /// The project's site details, read from the project. Null when not provided: in lists, and
    /// for callers who may not view projects. A present value with empty fields means the
    /// project still lacks them.
    /// </summary>
    public ContractProjectSiteResponse? ProjectSite { get; set; }

    public int? OpportunityId { get; set; }
    public string? OpportunityTitle { get; set; }

    /// <summary>Stage of the linked opportunity, so the page can warn when it is Lost. Detail only.</summary>
    public OpportunityStage? OpportunityStage { get; set; }

    /// <summary>
    /// Tender that produced the linked opportunity, when the contract follows a won tender.
    /// Derived from Tender.WonOpportunityId; no duplicate relationship is persisted on Contract.
    /// The most recently closed tender wins when legacy data contains multiple matches.
    /// </summary>
    public int? SourceTenderId { get; set; }
    public string? SourceTenderCode { get; set; }
    public bool SourceTenderArchived { get; set; }
    public string? SourceTenderName { get; set; }

    public int? QuoteId { get; set; }
    public string? QuoteCode { get; set; }

    /// <summary>
    /// Design project attached to this contract, when one exists. These four are
    /// derived — read from design_projects, not columns on contracts. The relation
    /// is one-to-one thanks to the filtered unique index on
    /// DesignProject.ContractId.
    /// </summary>
    public int? DesignProjectId { get; set; }
    public string? DesignProjectCode { get; set; }
    public string? DesignProjectName { get; set; }
    public string? DesignProjectCurrentStage { get; set; }

    public int? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }

    public ContractStatus Status { get; set; }

    /// <summary>The internal review chain, in order; empty before the contract is sent for review.</summary>
    public List<QuoteApprovalStepResponse> ReviewSteps { get; set; } = [];
    /// <summary>Index of the step deciding now, while <see cref="Status"/> is UnderReview.</summary>
    public int? ReviewStepIndex { get; set; }
    public int? ReviewSubmittedByUserId { get; set; }

    public DateTime? SignedDate { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    /// <summary>Quyết toán date and value; set when the contract is Settled or Liquidated.</summary>
    public DateTime? SettledDate { get; set; }
    public decimal? SettlementValue { get; set; }
    /// <summary>Thanh lý date; set when the contract is Liquidated.</summary>
    public DateTime? LiquidatedDate { get; set; }

    public decimal Value { get; set; }
    public string Currency { get; set; } = string.Empty;

    /// <summary>Sum of <see cref="ContractAppendixStatus.Approved"/> VO
    /// deltas. Computed by the service — never persisted.</summary>
    public decimal ApprovedVoTotal { get; set; }

    /// <summary><c>Value + ApprovedVoTotal</c>. Displayed in the detail
    /// header and used everywhere "current" contract value is needed.</summary>
    public decimal CurrentValue { get; set; }

    /// <summary>Nearest unpaid payment milestone, derived for list views.</summary>
    public DateTime? NextPaymentDueDate { get; set; }
    public decimal? NextPaymentAmount { get; set; }
    public decimal? OutstandingScheduledAmount { get; set; }
    /// <summary>Still to collect or pay by contract (007 FR-067); lists only.</summary>
    public decimal? ContractRemaining { get; set; }
    /// <summary>The part of the sale remainder no instalment asks for yet; lists only.</summary>
    public decimal? NotScheduledAmount { get; set; }
    public int OverduePaymentMilestoneCount { get; set; }
    /// <summary>Overdue milestones for which no payment request was made yet.</summary>
    public int OverdueUnrequestedCount { get; set; }

    /// <summary>Convenience flag for the FE gate:
    /// Signed → InProgress requires at least one SignedScan attachment.</summary>
    public bool HasSignedScan { get; set; }
    /// <summary>A legal dossier was attached to this contract. Optional; it never gates a status.</summary>
    public bool HasLegalSetup { get; set; }

    /// <summary>Total number of attachments (scan + supporting).</summary>
    public int AttachmentCount { get; set; }

    /// <summary>Total number of appendices regardless of status.</summary>
    public int AppendixCount { get; set; }

    public string? ScopeOfWork { get; set; }
    public string? Note { get; set; }
    public int? WarrantyMonths { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;

    public List<ContractPaymentMilestoneResponse> PaymentMilestones { get; set; } = new();
}

public class ContractPaymentMilestoneResponse
{
    public int Id { get; set; }
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal PercentValue { get; set; }
    /// <summary>Server-derived: Contract.Value × PercentValue / 100.</summary>
    public decimal Amount { get; set; }
    public decimal? ReceivedAmount { get; set; }
    public decimal? RemainingAmount { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? ActualPaymentDate { get; set; }
    public int? ResponsibleAccountantUserId { get; set; }
    public string? ResponsibleAccountantName { get; set; }
    public DateTime? RequestedAt { get; set; }
    public PaymentMilestoneStatus Status { get; set; }
    public string? Note { get; set; }
    /// <summary>Design stage whose BB-02 opens this milestone, and when it did.</summary>
    public DesignReviewStage? OpensOnDesignStage { get; set; }
    public DateTime? OpenedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class ContractListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<ContractResponse> Items { get; set; } = new();
    public decimal TotalCurrentValue { get; set; }
    public int OverdueContractCount { get; set; }
    public int DueSoonContractCount { get; set; }

    /// <summary>Contracts per status under every filter except the status and overdue tabs.</summary>
    public Dictionary<string, int> StatusCounts { get; set; } = new();
    public Dictionary<string, int> PhaseCounts { get; set; } = new();

    /// <summary>The overdue tab's count, under the same filters as <see cref="StatusCounts"/>.</summary>
    public int AllOverdueCount { get; set; }
}

public class ContractFilterOptionsResponse
{
    public List<ContractFilterOwnerOption> Owners { get; set; } = new();
    public List<ContractFilterCustomerOption> Customers { get; set; } = new();
    public List<ContractFilterProjectOption> Projects { get; set; } = new();
}

public class ContractFilterOwnerOption
{
    public string RoleCode { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public string? RoleLabelKey { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentLabelKey { get; set; }

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ContractFilterCustomerOption
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ContractFilterProjectOption
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int CustomerId { get; set; }
}

public sealed record ContractProjectSiteResponse(
    string? SiteAddress,
    ProjectConstructionKind? ConstructionKind,
    string? BusinessSectorCode,
    decimal? SiteAreaM2,
    string? BusinessSectorName = null);

/// <summary>
/// Who a contract can be sent to for internal review: the "contracts / sign" workflow steps
/// with the people who may decide each, and everyone who may be tagged as an extra reviewer.
/// </summary>
public sealed record ContractReviewChainResponse(IReadOnlyList<QuoteApprovalChainStepResponse> Steps,
    IReadOnlyList<QuoteApprovalCandidateResponse> Reviewers);
