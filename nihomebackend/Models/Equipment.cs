namespace NihomeBackend.Models;

/// <summary>The three kinds of equipment NICON tracks (M-12). Surveying equipment is calibrated; the others are maintained.</summary>
public enum EquipmentKind
{
    Machinery = 0,
    Surveying = 1,
    Tool = 2,
}

public enum EquipmentStatus
{
    Active = 0,
    /// <summary>Being repaired or calibrated; it cannot move to another place.</summary>
    InService = 1,
    /// <summary>No longer used. It stays on record and is never deleted.</summary>
    Retired = 2,
}

public enum EquipmentTransferStatus
{
    Pending = 0,
    Confirmed = 1,
    Cancelled = 2,
}

public enum EquipmentRequestKind
{
    Repair = 0,
    /// <summary>The "yêu cầu trắc đạc" of PH-13: only for surveying equipment.</summary>
    Calibration = 1,
}

public enum EquipmentRequestStatus
{
    Open = 0,
    InProgress = 1,
    Done = 2,
    Cancelled = 3,
}

public enum EquipmentReminderKind
{
    DueSoon = 0,
    Overdue = 1,
}

public enum EquipmentServiceKind
{
    Maintenance = 0,
    Calibration = 1,
}

/// <summary>
/// One machine, tool or surveying instrument with its history card (lý lịch máy). The place is a project
/// (a construction site) or, when <see cref="CurrentProjectId"/> is empty, the company warehouse.
/// </summary>
public sealed class Equipment : IConcurrencyTracked
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public EquipmentKind Kind { get; set; }
    public string? SerialNumber { get; set; }
    public DateOnly? PurchasedOn { get; set; }
    public string? Condition { get; set; }
    public EquipmentStatus Status { get; set; } = EquipmentStatus.Active;
    public int? CurrentProjectId { get; set; }
    public OperationalProject? CurrentProject { get; set; }
    public int HolderUserId { get; set; }
    public ApplicationUser Holder { get; set; } = null!;
    /// <summary>Months between two services. Empty when the item has no schedule.</summary>
    public int? ServiceCycleMonths { get; set; }
    public DateOnly? NextServiceDueOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];

    public EquipmentServiceKind ServiceKind => Kind == EquipmentKind.Surveying ? EquipmentServiceKind.Calibration : EquipmentServiceKind.Maintenance;
}

/// <summary>BB-09: a move to another place. The place changes only when the chosen receiver confirms.</summary>
public sealed class EquipmentTransfer : IConcurrencyTracked
{
    public int Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public int? FromProjectId { get; set; }
    public OperationalProject? FromProject { get; set; }
    public int? ToProjectId { get; set; }
    public OperationalProject? ToProject { get; set; }
    public EquipmentTransferStatus Status { get; set; } = EquipmentTransferStatus.Pending;
    public string? Note { get; set; }
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int ConfirmerUserId { get; set; }
    public ApplicationUser Confirmer { get; set; } = null!;
    /// <summary>The condition the receiver wrote on receipt.</summary>
    public string? ConditionOnReceipt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>PH-13: a repair or calibration request. The site raises it, procurement handles it, the raiser confirms it is done.</summary>
public sealed class EquipmentServiceRequest : IConcurrencyTracked
{
    public int Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public EquipmentRequestKind Kind { get; set; }
    public EquipmentRequestStatus Status { get; set; } = EquipmentRequestStatus.Open;
    public string Description { get; set; } = string.Empty;
    public int RequestedByUserId { get; set; }
    public ApplicationUser RequestedBy { get; set; } = null!;
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public int? HandlerUserId { get; set; }
    public ApplicationUser? Handler { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public string? ConditionAfter { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// A reminder already sent for one due day. It lives apart from the machine so the reminder job never changes the
/// machine's row version under someone who is editing it. A new due day has no row, so it is reminded again.
/// </summary>
public sealed class EquipmentReminder
{
    public int Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public DateOnly DueOn { get; set; }
    public EquipmentReminderKind Kind { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One finished maintenance or calibration. The history is kept and never edited.</summary>
public sealed class EquipmentServiceLog
{
    public int Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public EquipmentServiceKind Kind { get; set; }
    public DateOnly DoneOn { get; set; }
    public string? Note { get; set; }
    public int RecordedByUserId { get; set; }
    public ApplicationUser RecordedBy { get; set; } = null!;
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Set when a finished calibration request produced the log.</summary>
    public int? RequestId { get; set; }
}

/// <summary>A paper kept with a machine's history card: an inspection certificate, a manual, a photo (M-12).</summary>
public sealed class EquipmentAttachment
{
    public long Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public string Path { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime? DeletedAt { get; set; }
    public DateTime? StorageDeletedAt { get; set; }
}
