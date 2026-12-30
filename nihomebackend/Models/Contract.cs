namespace NihomeBackend.Models;

/// <summary>
/// CRM Contract (hợp đồng) — the signed commitment sitting at the end of the
/// sales funnel (<see cref="Lead"/> → <see cref="Customer"/> →
/// <see cref="Opportunity"/> → <see cref="Quote"/> → <see cref="Contract"/>).
///
/// NIH-102 scope covers the header record + list surface. Payment milestones,
/// variation orders, and the tabbed detail page are follow-up stories
/// (NIH-103, NIH-104). Runtime routing of the seeded <c>contracts/sign</c>
/// approval workflow is out of scope here as well.
/// </summary>
public class Contract : IConcurrencyTracked
{
    public int Id { get; set; }

    public int? SourceContractId { get; set; }
    public string? ContinuationKind { get; set; }
    public string? ContinuationReason { get; set; }


    /// <summary>Human-friendly contract number (e.g. HD-2026-0001) — unique.</summary>
    public string ContractNumber { get; set; } = string.Empty;

    /// <summary>Owning customer — hard FK. Every contract must be tied to a customer.</summary>
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public ContractDirection Direction { get; set; } = ContractDirection.Upstream;

    /// <summary>
    /// New writes must use a business type compatible with <see cref="Direction"/>.
    /// Unclassified records cannot progress until corrected.
    /// </summary>
    public ContractType Type { get; set; } = ContractType.Unclassified;

    /// <summary>Required counterparty for downstream supplier/subcontract contracts.</summary>
    public int? VendorId { get; set; }
    public Vendor? Vendor { get; set; }

    /// <summary>Operational project that groups this contract with all M1-M8 work.</summary>
    public int? OperationalProjectId { get; set; }
    public OperationalProject? OperationalProject { get; set; }

    /// <summary>Optional source opportunity; downstream contracts need no CRM opportunity.</summary>
    public int? OpportunityId { get; set; }
    public Opportunity? Opportunity { get; set; }

    /// <summary>
    /// Optional source quotation. When set it must be an approved, still-valid
    /// customer quote for the same customer, opportunity and project. Downstream
    /// supplier/subcontract contracts never reference a CRM customer quote.
    /// </summary>
    public int? QuoteId { get; set; }
    public Quote? Quote { get; set; }

    /// <summary>Sales owner — Sales role sees only rows owned by their user unless view.all.</summary>
    public int? OwnerUserId { get; set; }
    public ApplicationUser? Owner { get; set; }

    public ContractStatus Status { get; set; } = ContractStatus.Draft;

    /// <summary>
    /// Internal review chain fixed when the contract is sent for review (status UnderReview):
    /// the people tagged by name, then the steps of the "contracts / sign" workflow in
    /// Cấu hình → Luồng duyệt. Kept after approval as the record of who approved.
    /// </summary>
    public string? ReviewStepsJson { get; set; }
    /// <summary>Index into <see cref="ReviewStepsJson"/> of the step deciding now.</summary>
    public int? ReviewStepIndex { get; set; }
    /// <summary>Who sent the contract for review; never one of its reviewers.</summary>
    public int? ReviewSubmittedByUserId { get; set; }

    /// <summary>Date the contract was signed. Null until moved out of Draft.</summary>
    public DateTime? SignedDate { get; set; }

    /// <summary>Planned execution window.</summary>
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    /// <summary>Face value in <see cref="Currency"/> (base amount, before VO adjustments).</summary>
    public decimal Value { get; set; }

    /// <summary>Quyết toán: date the final account (HD-04) was approved. Set with <see cref="SettlementValue"/>.</summary>
    public DateTime? SettledDate { get; set; }
    /// <summary>Quyết toán: final account value in <see cref="Currency"/>, replacing the planned value for closing.</summary>
    public decimal? SettlementValue { get; set; }
    /// <summary>Thanh lý: date the liquidation minutes (HD-05) were signed; the contract is then closed.</summary>
    public DateTime? LiquidatedDate { get; set; }

    /// <summary>ISO 4217 code captured when the contract was created; all amounts are stored in it.</summary>
    public string Currency { get; set; } = SiteSettings.DefaultCurrencyCode;

    /// <summary>Free-text scope of work (rich-text HTML is fine — sanitised at render time).</summary>
    public string? ScopeOfWork { get; set; }

    public string? Note { get; set; }

    /// <summary>Warranty in months counted from the day gate 6 is approved. Upstream contracts only; null until entered (#529).</summary>
    public int? WarrantyMonths { get; set; }
    /// <summary>The BOQ ceiling mode in force when a purchase contract was sent for review (#643). Null for other contracts.</summary>
    public BoqCeilingMode? BoqCeilingMode { get; set; }
    /// <summary>The lines over the BOQ ceiling when the contract was sent for review, as JSON. Null when none was recorded.</summary>
    public string? BoqCeilingSnapshotJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }

    public byte[] RowVersion { get; set; } = [];
}

public enum ContractStatus
{
    /// <summary>Being drafted. No obligations yet.</summary>
    Draft = 0,
    /// <summary>Signed by both sides but execution has not started.</summary>
    Signed = 1,
    /// <summary>Execution in progress — the operational status where deadline warnings apply.</summary>
    InProgress = 2,
    /// <summary>Temporarily paused by mutual agreement.</summary>
    OnHold = 3,
    /// <summary>
    /// Đã quyết toán: execution finished and the final account (HD-04) is approved. The
    /// settlement payment can still be due. Replaced the former "Completed" (NICON PRD v2).
    /// </summary>
    Settled = 4,
    /// <summary>Cancelled before or during execution.</summary>
    Cancelled = 5,
    /// <summary>Đang xem xét: the review chain decides step by step; the contract is read-only.</summary>
    UnderReview = 6,
    /// <summary>Đã duyệt: every reviewer approved; the contract can be signed.</summary>
    Approved = 7,
    /// <summary>Đã thanh lý: liquidation minutes (HD-05) signed, every payment made; terminal.</summary>
    Liquidated = 8,
}

public static class ContractStatuses
{
    /// <summary>A contract in one of these states has been signed and still stands.</summary>
    public static readonly IReadOnlyList<ContractStatus> Signed =
        [ContractStatus.Signed, ContractStatus.InProgress, ContractStatus.OnHold, ContractStatus.Settled,
            ContractStatus.Liquidated];

    /// <summary>Still being prepared or approved: not signed yet and not cancelled.</summary>
    public static readonly IReadOnlyList<ContractStatus> Pending =
        [ContractStatus.Draft, ContractStatus.UnderReview, ContractStatus.Approved];

    /// <summary>Execution is over: the final account is approved, or the contract is liquidated.</summary>
    public static readonly IReadOnlyList<ContractStatus> Closed = [ContractStatus.Settled, ContractStatus.Liquidated];
}

public enum ContractDirection
{
    Upstream = 0,
    Downstream = 1,
}

public static class ContractWarranty
{
    public const int MinMonths = 0;
    public const int MaxMonths = 120;
}

public static class ContractTypes
{
    /// <summary>Upstream types whose scope includes construction: the ones that own the project's contract BOQ.</summary>
    public static readonly IReadOnlyList<ContractType> WithConstructionScope =
    [
        ContractType.Construction,
        ContractType.DesignAndBuild,
        ContractType.PermitAndConstruction,
        ContractType.DesignPermitAndConstruction,
    ];

    /// <summary>Upstream types with nothing to build, hand over or warrant (gate 6 does not apply, #742).</summary>
    public static readonly IReadOnlyList<ContractType> WithoutConstructionScope =
    [
        ContractType.Design,
        ContractType.Permit,
        ContractType.DesignAndPermit,
        ContractType.Consulting,
        ContractType.Supply,
    ];

    /// <summary>
    /// Upstream types with design, permit or construction scope: signing one sets up
    /// Legal work through the activation step before the contract can start.
    /// </summary>
    public static readonly IReadOnlyList<ContractType> RequiringLegalActivation =
    [
        ContractType.Design,
        ContractType.Permit,
        ContractType.Construction,
        ContractType.DesignAndPermit,
        ContractType.DesignAndBuild,
        ContractType.PermitAndConstruction,
        ContractType.DesignPermitAndConstruction,
    ];
}

public enum ContractType
{
    Unclassified = 0,
    Design = 1,
    Construction = 2,
    DesignAndBuild = 3,
    Supply = 4,
    Subcontract = 5,
    Permit = 6,
    DesignAndPermit = 7,
    PermitAndConstruction = 8,
    DesignPermitAndConstruction = 9,
    /// <summary>Advisory work only: no design, permit or construction scope to set up.</summary>
    Consulting = 10,
}
