using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models;

public class SiteSettings
{
    public DateTime? CashReceiptsBackfilledAt { get; set; }
    public DateTime? ComplaintDaysBackfilledAt { get; set; }

    public const int DefaultContractMaxFileSizeMb = 100;
    public const int DefaultDesignMaxFileSizeMb = 100;
    public const int DefaultTenderMaxFileSizeMb = 20;
    public const int DefaultCapabilityMaxFileSizeMb = 20;
    public const int DefaultQuoteMaxFileSizeMb = 20;
    public const int DefaultRfqMaxFileSizeMb = 20;
    public const int DefaultCustomerMaxFileSizeMb = 20;
    public const int DefaultWorkTaskMaxFileSizeMb = 20;
    public const int DefaultProjectDocumentMaxFileSizeMb = 100;
    public const int DefaultPaymentNoticeOverdueDays = 1;
    public const int DefaultPaymentLetterOverdueDays = 15;
    public const int MaxPaymentDemandOverdueDays = 365;
    public const int DefaultWarrantyReminderDays = 30;
    public const int MaxWarrantyReminderDays = 365;
    public const int DefaultArchiveRetentionDays = 30;
    public const int MaxArchiveRetentionDays = 365;
    public const int DefaultEquipmentReminderDays = 7;
    public const int MaxEquipmentReminderDays = 365;
    public const int MinResourceRequestLeadDays = 7;
    public const int DefaultResourceRequestLeadDays = MinResourceRequestLeadDays;
    public const int MaxResourceRequestLeadDays = 90;
    public const string DefaultTimeZoneId = "Asia/Ho_Chi_Minh";
    public const string DefaultCompanyEmailDomain = "nicon.vn";
    public const int MaxCompanyEmailDomainLength = 253;
    public const string DefaultCurrencyCode = "VND";
    public const decimal DefaultUsdVndRate = 25_000m;

    public int Id { get; set; }

    [MaxLength(MaxCompanyEmailDomainLength)]
    public string CompanyEmailDomain { get; set; } = DefaultCompanyEmailDomain;
    public bool RestrictToCompanyEmailDomain { get; set; }

    /// <summary>IANA time zone used for every displayed date and time.</summary>
    public string DisplayTimeZoneId { get; set; } = DefaultTimeZoneId;

    /// <summary>ISO 4217 code applied to every money value in the system.</summary>
    public string CurrencyCode { get; set; } = DefaultCurrencyCode;

    /// <summary>VND per 1 USD, used to convert recorded amounts for display.</summary>
    public decimal UsdVndRate { get; set; } = DefaultUsdVndRate;

    public decimal CmScheduleDelayThresholdPercent { get; set; } = 5m;
    /// <summary>Columns of the accounting export as JSON; null keeps the initial layout (FR-062).</summary>
    public string? AccountingExportLayout { get; set; }
    public static readonly TimeOnly DefaultWeeklySummaryTime = new(7, 0);
    /// <summary>Time on Monday, in the display time zone, when the weekly meeting summary is sent (QT-08 step 5).</summary>
    public TimeOnly WeeklySummaryTime { get; set; } = DefaultWeeklySummaryTime;

    /// <summary>Days past due before a payment notice, and later an official letter, is created.</summary>
    public int PaymentNoticeOverdueDays { get; set; } = DefaultPaymentNoticeOverdueDays;
    public int PaymentLetterOverdueDays { get; set; } = DefaultPaymentLetterOverdueDays;

    /// <summary>Days before a project's warranty ends when its manager and contract owners are reminded.</summary>
    public int WarrantyReminderDays { get; set; } = DefaultWarrantyReminderDays;
    /// <summary>Days an archived record can still be restored (#615 N2). Each record keeps the deadline it got.</summary>
    public int ArchiveRetentionDays { get; set; } = DefaultArchiveRetentionDays;

    /// <summary>How many days before a service due day the holder and procurement are reminded (#524).</summary>
    public int EquipmentReminderDays { get; set; } = DefaultEquipmentReminderDays;

    /// <summary>FR-052: a resource request sent with fewer days than this needs a reason.</summary>
    public int ResourceRequestLeadDays { get; set; } = DefaultResourceRequestLeadDays;

    /// <summary>
    /// Limit B of the NICON approval matrix (VND before VAT): a VO up to this value is approved by
    /// the PM, above it by BGĐ. Null until BGĐ sets it, so every VO goes to BGĐ.
    /// </summary>
    public decimal? VariationOrderApprovalLimit { get; set; }

    /// <summary>
    /// Limit A of the NICON approval matrix (VND before VAT): a material request up to this value is
    /// approved by the project's PM, above it by BGĐ. Null means BGĐ approves every request.
    /// </summary>
    public decimal? ProcurementApprovalLimit { get; set; }
    /// <summary>
    /// What happens when a supply or subcontract contract, or an RFQ award, goes over the contract BOQ
    /// (unit price or cumulative quantity, #643). ADMIN chooses; the default only warns.
    /// </summary>
    public BoqCeilingMode ContractBoqCeilingMode { get; set; } = BoqCeilingMode.Warn;

    /// <summary>
    /// Lowest expected margin (percent) a quote may have to be sent for approval. Set by ADMIN;
    /// null means no minimum.
    /// </summary>
    public decimal? QuoteMinMarginPercent { get; set; }

    public const int MinMyWorkDueSoonDays = 1;
    public const int MaxMyWorkDueSoonDays = 90;

    /// <summary>
    /// How many days before the planned end a task shows as "sắp đến hạn" in Việc của tôi.
    /// Set by ADMIN, from <see cref="MinMyWorkDueSoonDays"/> to <see cref="MaxMyWorkDueSoonDays"/>.
    /// </summary>
    public int MyWorkDueSoonDays { get; set; } = ReminderDefaults.DaysBefore;

    /// <summary>Zero means no deadline, so no overdue reminder.</summary>
    public const int MaxComplaintHandlingDays = 365;

    /// <summary>Days to handle a PH-12 complaint, counted from the day it was received (#748).</summary>
    public int ComplaintHandlingDays { get; set; }

    /// <summary>Days to handle a PH-12 warranty ticket, counted from the day it was received (#748).</summary>
    public int WarrantyHandlingDays { get; set; }

    public const int MinWorkTaskOverdueReminderIntervalDays = 1;
    public const int MaxWorkTaskOverdueReminderIntervalDays = 30;

    /// <summary>
    /// Days between overdue reminders of one work task (QT-08 step 6). Set by ADMIN, from
    /// <see cref="MinWorkTaskOverdueReminderIntervalDays"/> to <see cref="MaxWorkTaskOverdueReminderIntervalDays"/>.
    /// </summary>
    public int WorkTaskOverdueReminderIntervalDays { get; set; } = 1;

    public const int DefaultRfqMinimumQuotedVendors = 3;
    public const int MinRfqMinimumQuotedVendors = 1;
    public const int MaxRfqMinimumQuotedVendors = 20;

    /// <summary>Quotes an RFQ award needs before it must state why there are fewer (QT-09 step 2). Set by ADMIN (#893).</summary>
    public int RfqMinimumQuotedVendors { get; set; } = DefaultRfqMinimumQuotedVendors;

    public string SiteName { get; set; } = "Nihome";

    public string? SiteDescription { get; set; }

    public string? PrimaryEmail { get; set; }

    public string? SecondaryEmail { get; set; }

    public string? PrimaryPhone { get; set; }

    public string? SecondaryPhone { get; set; }

    public string? Address { get; set; }

    public string? MapEmbedUrl { get; set; }

    public bool EnableOtpForRegistration { get; set; } = true;

    public bool EnableOtpForForgotPassword { get; set; } = true;

    public string? OtpEmailSubjectTemplate { get; set; }

    public string? OtpEmailBodyTemplate { get; set; }

    public string? NewApplicationEmailSubjectTemplate { get; set; }

    public string? NewApplicationEmailBodyTemplate { get; set; }

    public string? QuoteEmailSubjectTemplate { get; set; }

    public string? QuoteEmailBodyTemplate { get; set; }

    public string? ContractRenewalEmailSubjectTemplate { get; set; }
    public string? ContractRenewalEmailBodyTemplate { get; set; }
    public string? ContractEndEmailSubjectTemplate { get; set; }
    public string? ContractEndEmailBodyTemplate { get; set; }

    public string? NotificationEmail { get; set; }

    /// <summary>0 keeps every row; ADMIN may set a period (#867 item 21).</summary>
    public int AuditLogRetentionMinutes { get; set; }

    public int ContractMaxFileSizeMb { get; set; } = DefaultContractMaxFileSizeMb;

    /// <summary>Largest file staff may attach to a basic design document or shop drawing.</summary>
    public int DesignMaxFileSizeMb { get; set; } = DefaultDesignMaxFileSizeMb;

    /// <summary>Largest file attached to a tender (invitation documents, checklist items).</summary>
    public int TenderMaxFileSizeMb { get; set; } = DefaultTenderMaxFileSizeMb;

    /// <summary>Largest file attached to a capability document.</summary>
    public int CapabilityMaxFileSizeMb { get; set; } = DefaultCapabilityMaxFileSizeMb;

    /// <summary>Largest file attached to a quote (proposals, technical sheets, signed copies).</summary>
    public int QuoteMaxFileSizeMb { get; set; } = DefaultQuoteMaxFileSizeMb;

    /// <summary>Largest RFQ evidence file (supplier quotations, drawings, specifications).</summary>
    public int RfqMaxFileSizeMb { get; set; } = DefaultRfqMaxFileSizeMb;

    /// <summary>Largest file attached to a customer (business licence, ID, signed papers).</summary>
    public int CustomerMaxFileSizeMb { get; set; } = DefaultCustomerMaxFileSizeMb;

    /// <summary>Largest file attached to a work package task.</summary>
    public int WorkTaskMaxFileSizeMb { get; set; } = DefaultWorkTaskMaxFileSizeMb;

    /// <summary>Largest project document (project files, CM preparation records).</summary>
    public int ProjectDocumentMaxFileSizeMb { get; set; } = DefaultProjectDocumentMaxFileSizeMb;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>Modules whose per-file upload limit is an administrator setting.</summary>
public enum UploadLimitKind
{
    Design,
    Tenders,
    Capability,
    /// <summary>Contract files; stored as ContractMaxFileSizeMb with its own 5 GB ceiling.</summary>
    Contracts,
    Quotes,
    Rfqs,
    Customers,
    WorkTasks,
    ProjectDocuments,
}

public enum BoqCeilingMode
{
    Warn = 0,
    Block = 1,
}
