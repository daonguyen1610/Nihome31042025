namespace NihomeBackend.Models;

/// <summary>
/// CRM Quote (báo giá trực tiếp) — a priced proposal against an existing
/// <see cref="Opportunity"/>. Sits between Opportunity and Contract in the
/// sales funnel. Supports two pricing methods: <see cref="QuoteMethod.UnitCost"/>
/// (suất đầu tư: area × unit price) and <see cref="QuoteMethod.Boq"/>
/// (bill of quantities: itemised lines).
/// </summary>
public class Quote : IConcurrencyTracked, IReadOnlyWhenArchived
{
    public DateTime? ArchivedAt { get; set; }
    public int? ArchivedByUserId { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }

    public int Id { get; set; }

    /// <summary>Human-friendly code (e.g. QT-2026-0001) — unique, auto-generated on create.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Owning opportunity — hard FK, quote cannot exist without it.</summary>
    public int OpportunityId { get; set; }
    public Opportunity Opportunity { get; set; } = null!;

    /// <summary>Project context copied from the opportunity and validated server-side.</summary>
    public int? OperationalProjectId { get; set; }
    public OperationalProject? OperationalProject { get; set; }

    /// <summary>Sales owner. Nullable while unassigned; SetNull on user delete.</summary>
    public int? OwnerUserId { get; set; }
    public ApplicationUser? Owner { get; set; }

    public QuoteMethod Method { get; set; } = QuoteMethod.UnitCost;

    /// <summary>Design, Construction or DesignAndBuild. Required to send for approval; pre-fills the contract form.</summary>
    public ContractType? Type { get; set; }

    /// <summary>Expected cost before VAT, in <see cref="Currency"/>. Required to send for approval. Internal: never shown to the customer.</summary>
    public decimal? ExpectedCost { get; set; }

    /// <summary>Version number; starts at 1, bumps whenever the quote is edited after Approved.</summary>
    public int Version { get; set; } = 1;

    /// <summary>ISO 4217 code captured when the quote was created; all amounts are stored in it.</summary>
    public string Currency { get; set; } = SiteSettings.DefaultCurrencyCode;

    // --- Unit-cost mode fields (nullable when Method=Boq) ---
    public decimal? AreaSqm { get; set; }
    public decimal? UnitPricePerSqm { get; set; }
    public string? PackageDescription { get; set; }
    public int? MaterialRateRevisionId { get; set; }
    public MaterialRateRevision? MaterialRateRevision { get; set; }
    // BOQ quotes copy their lines from the project's approved root BOQ revision.
    public int? ProjectBoqRevisionId { get; set; }
    public ProjectBoqRevision? ProjectBoqRevision { get; set; }
    public DateOnly? PricingEffectiveDate { get; set; }
    public decimal? CatalogUnitPricePerSqm { get; set; }
    public QuoteRateSource RateSource { get; set; } = QuoteRateSource.Override;
    public int? InputPriceOfferId { get; set; }
    public ProcurementInputPriceOffer? InputPriceOffer { get; set; }
    public string? InputPriceSnapshotJson { get; set; }
    public string? RateOverrideReason { get; set; }
    public int? RateOverrideByUserId { get; set; }
    public DateTime? RateOverrideAt { get; set; }

    // --- Totals (always populated, derived from Method) ---
    public decimal Subtotal { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal VatPercent { get; set; } = 8m;
    public decimal GrandTotal { get; set; }

    public QuoteStatus Status { get; set; } = QuoteStatus.Draft;
    public string ArchiveStatus => Status.ToString();

    /// <summary>Expiry timestamp; when passed and not terminal, quote surfaces as Expired.</summary>
    public DateTime ValidUntil { get; set; } = DateTime.UtcNow.AddDays(30);

    /// <summary>How many days before <see cref="ValidUntil"/> the owner is reminded; 0 = on the day.</summary>
    public int ExpiryReminderDays { get; set; } = ReminderDefaults.DaysBefore;

    public string? Note { get; set; }

    // --- Workflow timestamps ---
    public DateTime? SubmittedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public int? ApprovalApproverUserId { get; set; }
    public ApplicationUser? ApprovalApprover { get; set; }

    /// <summary>
    /// The approval chain taken from the quote workflow when the quote was sent for
    /// approval, with the person approving each step (see <c>QuoteApprovalChain</c>).
    /// Changing the workflow later does not change a chain already sent. Null for a
    /// quote sent before chains existed: its one approver is <see cref="ApprovalApproverUserId"/>.
    /// </summary>
    public string? ApprovalStepsJson { get; set; }

    /// <summary>Index in <see cref="ApprovalStepsJson"/> of the step waiting for a decision.</summary>
    public int? ApprovalStepIndex { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? SentAt { get; set; }
    public int? SentByUserId { get; set; }
    public DateTime? ClosedAt { get; set; }

    // --- Audit ---
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public List<QuoteItem> Items { get; set; } = new();
    public List<QuoteApprovalLog> ApprovalLogs { get; set; } = new();

    /// <summary>Everyone in the approval chain sent with this quote, so they can find and read it.</summary>
    public List<QuoteChainApprover> ChainApprovers { get; set; } = new();
    public List<QuoteVersionSnapshot> VersionSnapshots { get; set; } = new();
    public List<QuoteDocument> Documents { get; set; } = new();
}

/// <summary>Line item in a Boq quote. Ignored when Method=UnitCost.</summary>
public class QuoteItem
{
    public int Id { get; set; }
    public int QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;

    public string? ItemCode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public int SortOrder { get; set; }
    // Copied from the project BOQ line so the quote can show one sub-tab per Excel sheet.
    public string? SheetName { get; set; }
    public bool PriceMissing { get; set; }
}

/// <summary>Immutable audit entry of a workflow action (submit/approve/reject/send/...).</summary>
/// <summary>
/// A person in a quote's approval chain (any step, before or after their turn). Kept beside the
/// chain JSON so finding the quotes a person is part of is an indexed lookup.
/// </summary>
public class QuoteChainApprover
{
    public int Id { get; set; }
    public int QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;
    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
}

public class QuoteApprovalLog
{
    public int Id { get; set; }
    public int QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;

    public QuoteWorkflowAction Action { get; set; }
    public QuoteStatus? FromStatus { get; set; }
    public QuoteStatus ToStatus { get; set; }

    public int? ByUserId { get; set; }
    public ApplicationUser? By { get; set; }

    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Frozen snapshot of a quote's headline fields at the moment a new version
/// is spawned (i.e. before an edit-after-approval mutation). Supports the
/// "compare 2 versions" acceptance criterion.
/// </summary>
public class QuoteVersionSnapshot
{
    public int Id { get; set; }
    public int QuoteId { get; set; }
    public Quote Quote { get; set; } = null!;

    public int VersionNumber { get; set; }
    public QuoteMethod Method { get; set; }
    public ContractType? Type { get; set; }
    public decimal? ExpectedCost { get; set; }
    public decimal? AreaSqm { get; set; }
    public decimal? UnitPricePerSqm { get; set; }
    public string? PackageDescription { get; set; }
    public int? MaterialRateRevisionId { get; set; }
    public int? ProjectBoqRevisionId { get; set; }
    public DateOnly? PricingEffectiveDate { get; set; }
    public decimal? CatalogUnitPricePerSqm { get; set; }
    public QuoteRateSource RateSource { get; set; } = QuoteRateSource.Override;
    public int? InputPriceOfferId { get; set; }
    public string? InputPriceSnapshotJson { get; set; }
    public string? RateOverrideReason { get; set; }
    public int? RateOverrideByUserId { get; set; }
    public DateTime? RateOverrideAt { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal VatPercent { get; set; }
    public decimal GrandTotal { get; set; }

    /// <summary>Serialised list of <see cref="QuoteItem"/> at snapshot time (JSON).</summary>
    public string ItemsJson { get; set; } = "[]";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
}

public enum QuoteMethod
{
    UnitCost = 0,
    Boq = 1,
}

public enum QuoteRateSource
{
    Catalog = 1,
    Override = 2,
    CatalogReference = 3,
}

public enum QuoteStatus
{
    Draft = 0,
    PendingApproval = 1,
    Approved = 2,
    SentToCustomer = 3,
    CustomerApproved = 4,
    Rejected = 5,
    Expired = 6,
    Cancelled = 7,
}

public enum QuoteWorkflowAction
{
    Create = 0,
    Update = 1,
    Submit = 2,
    Approve = 3,
    RejectInternal = 4,
    Send = 5,
    CustomerApprove = 6,
    CustomerReject = 7,
    Cancel = 8,
    ExtendValidity = 9,
    NewVersion = 10,
    /// <summary>A step of the approval chain approved; the quote waits for the next step.</summary>
    ApproveStep = 11,
    /// <summary>Sales took a waiting quote back because its approver can no longer decide it.</summary>
    WithdrawApproval = 12,
}
