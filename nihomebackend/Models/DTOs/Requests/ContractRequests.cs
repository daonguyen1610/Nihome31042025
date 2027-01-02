using System.ComponentModel.DataAnnotations;
using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>Payload used by both create and update. Number is optional on
/// create (server auto-generates) but must round-trip on update.</summary>
public class UpsertContractRequest : IConcurrencyRequest
{
    public bool FromPurchasing { get; set; }
    [Range(1, int.MaxValue)]
    public int? SourceContractId { get; set; }
    [RegularExpression("^(Renewal|Expansion)$")]
    public string? ContinuationKind { get; set; }
    [StringLength(2000, MinimumLength = 1)]
    public string? ContinuationReason { get; set; }
    [StringLength(24)]
    public string? SourceContractRowVersion { get; set; }


    public string? RowVersion { get; set; }

    /// <summary>Human-friendly contract number. Optional on create — the
    /// server generates <c>HD-YYYY-NNNN</c> when empty.</summary>
    [StringLength(40)]
    public string? ContractNumber { get; set; }

    [Required]
    public int CustomerId { get; set; }

    public ContractDirection Direction { get; set; } = ContractDirection.Upstream;

    public ContractType Type { get; set; } = ContractType.Unclassified;

    public int? VendorId { get; set; }

    public int? OperationalProjectId { get; set; }

    public int? OpportunityId { get; set; }
    public int? QuoteId { get; set; }
    public int? OwnerUserId { get; set; }

    public ContractStatus Status { get; set; } = ContractStatus.Draft;

    public DateTime? SignedDate { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    [Range(0, double.MaxValue)]
    public decimal Value { get; set; }

    [StringLength(20000)]
    public string? ScopeOfWork { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }

    [Range(ContractWarranty.MinMonths, ContractWarranty.MaxMonths,
        ErrorMessage = "Số tháng bảo hành phải là số nguyên từ 0 đến 120; ví dụ: 12.")]
    public int? WarrantyMonths { get; set; }

    /// <summary>
    /// Ordered payment schedule. When null the milestones list is left
    /// untouched by the server (useful for a status-only patch); when an
    /// empty list is sent the existing schedule is fully wiped; when a
    /// list is sent every existing milestone is replaced by it and Σ%
    /// must equal 100 (validated server-side).
    /// </summary>
    public List<ContractPaymentMilestoneRequest>? PaymentMilestones { get; set; }
}

/// <summary>One line in a contract's payment schedule.</summary>
public class ContractPaymentMilestoneRequest
{
    /// <summary>
    /// Existing milestone identity on update. Omit when creating a new line.
    /// Preserving this identity keeps finance references and status history intact.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int? Id { get; set; }

    [Range(1, 99)]
    public int Order { get; set; }

    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 100)]
    public decimal PercentValue { get; set; }

    public DateTime? DueDate { get; set; }

    public DateTime? ActualPaymentDate { get; set; }

    public int? ResponsibleAccountantUserId { get; set; }

    public DateTime? RequestedAt { get; set; }

    public PaymentMilestoneStatus Status { get; set; } = PaymentMilestoneStatus.Pending;

    [StringLength(500)]
    public string? Note { get; set; }

    /// <summary>Customer milestone opened by the signed BB-02 of this design stage (M-05).</summary>
    public DesignReviewStage? OpensOnDesignStage { get; set; }
}

/// <summary>
/// Finance-owned update of a Contract's collection/payment schedule. This
/// deliberately excludes Contract header fields so financial access cannot be
/// used to mutate CRM master data.
/// </summary>
public class UpdateContractPaymentScheduleRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [Required]
    public List<ContractPaymentMilestoneRequest> PaymentMilestones { get; set; } = [];
}
