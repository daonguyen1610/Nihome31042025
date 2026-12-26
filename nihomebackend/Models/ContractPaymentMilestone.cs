namespace NihomeBackend.Models;

/// <summary>
/// One line in a <see cref="Contract"/>'s payment schedule. The percent
/// splits total contract value into ordered milestones so accounting can
/// track billing and receipt separately from the master record.
///
/// NIH-103 scope: create + edit the milestone list along with the contract.
/// Milestone status transitions (Pending → Requested → Paid) and overdue
/// highlighting live on the contract detail page (NIH-104).
/// </summary>
public class ContractPaymentMilestone
{
    public int Id { get; set; }

    /// <summary>Owning contract. Cascade-delete when the parent is removed.</summary>
    public int ContractId { get; set; }
    public Contract Contract { get; set; } = null!;

    /// <summary>1-based order within the schedule. Unique per contract.</summary>
    public int Order { get; set; }

    /// <summary>Short display name, e.g. "Đợt 1 - Tạm ứng".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Percent of the contract Value this milestone represents.</summary>
    public decimal PercentValue { get; set; }

    /// <summary>Planned billing / payment date.</summary>
    public DateTime? DueDate { get; set; }

    /// <summary>User-confirmed date on which this milestone was paid.</summary>
    public DateTime? ActualPaymentDate { get; set; }

    public int? ResponsibleAccountantUserId { get; set; }
    public ApplicationUser? ResponsibleAccountant { get; set; }
    public DateTime? RequestedAt { get; set; }

    /// <summary>Set atomically after the one-time due-date reminder is emitted.</summary>
    public DateTime? DueNotificationSentAt { get; set; }

    public PaymentMilestoneStatus Status { get; set; } = PaymentMilestoneStatus.Pending;
    /// <summary>
    /// M-05: the design stage whose signed client acceptance (BB-02) opens this
    /// customer milestone. Null when the milestone does not depend on design.
    /// </summary>
    public DesignReviewStage? OpensOnDesignStage { get; set; }
    /// <summary>When the BB-02 of <see cref="OpensOnDesignStage"/> opened this milestone.</summary>
    public DateTime? OpenedAt { get; set; }
    /// <summary>The design review whose BB-02 opened this milestone.</summary>
    public int? OpenedByDesignReviewId { get; set; }

    public string? Note { get; set; }

    public ICollection<ContractReceipt> Receipts { get; set; } = [];
    public ICollection<PaymentDemandDocument> DemandDocuments { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class ContractPaymentMilestoneEvent
{
    public long Id { get; set; }
    public int ContractPaymentMilestoneId { get; set; }
    public ContractPaymentMilestone Milestone { get; set; } = null!;
    public PaymentMilestoneStatus FromStatus { get; set; }
    public PaymentMilestoneStatus ToStatus { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    public int ChangedByUserId { get; set; }
    public ApplicationUser ChangedByUser { get; set; } = null!;
    public string? Note { get; set; }
}

public enum PaymentMilestoneStatus
{
    /// <summary>Planned but not yet requested from the customer.</summary>
    Pending = 0,
    /// <summary>Invoice / payment request sent, awaiting funds.</summary>
    Requested = 1,
    /// <summary>Funds received in full for this milestone.</summary>
    Paid = 2,
}
