using System.ComponentModel.DataAnnotations;
using NihomeBackend.Services;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>The history-card fields shared by registering and editing a machine.</summary>
public abstract class EquipmentFieldsRequest
{
    [Required, StringLength(EquipmentRules.MaxCodeLength, MinimumLength = EquipmentRules.MinCodeLength)]
    public string Code { get; set; } = string.Empty;
    [Required, MaxLength(EquipmentRules.MaxNameLength)] public string Name { get; set; } = string.Empty;
    [EnumDataType(typeof(EquipmentKind))] public EquipmentKind Kind { get; set; }
    [MaxLength(EquipmentRules.MaxSerialLength)] public string? SerialNumber { get; set; }
    public DateOnly? PurchasedOn { get; set; }
    [MaxLength(EquipmentRules.MaxNoteLength)] public string? Condition { get; set; }
    [Range(1, int.MaxValue)] public int HolderUserId { get; set; }
    public int? ServiceCycleMonths { get; set; }
    public DateOnly? NextServiceDueOn { get; set; }
}

public sealed class EquipmentCreateRequest : EquipmentFieldsRequest
{
    /// <summary>The project (site) that holds the machine; empty means the company warehouse.</summary>
    public int? ProjectId { get; set; }
}

/// <summary>The place changes only through a transfer, so editing never carries it.</summary>
public sealed class EquipmentUpdateRequest : EquipmentFieldsRequest, IConcurrencyRequest
{
    public string? RowVersion { get; set; }
}

public sealed class EquipmentVersionRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }
}

public sealed class EquipmentServiceLogRequest : IConcurrencyRequest
{
    public DateOnly DoneOn { get; set; }
    [MaxLength(EquipmentRules.MaxNoteLength)] public string? Note { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class EquipmentTransferCreateRequest
{
    /// <summary>The destination project; empty means the company warehouse.</summary>
    public int? ToProjectId { get; set; }
    [Range(1, int.MaxValue)] public int ConfirmerUserId { get; set; }
    [MaxLength(EquipmentRules.MaxNoteLength)] public string? Note { get; set; }
}

public sealed class EquipmentTransferConfirmRequest : IConcurrencyRequest
{
    [Required, MaxLength(EquipmentRules.MaxNoteLength)] public string ConditionOnReceipt { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

public sealed class EquipmentRequestCreateRequest
{
    [EnumDataType(typeof(EquipmentRequestKind))] public EquipmentRequestKind Kind { get; set; }
    [Required, MaxLength(EquipmentRules.MaxDescriptionLength)] public string Description { get; set; } = string.Empty;
}

public sealed class EquipmentRequestCompleteRequest : IConcurrencyRequest
{
    [Required, MaxLength(EquipmentRules.MaxNoteLength)] public string ConditionAfter { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

public sealed class EquipmentListParams
{
    [MaxLength(200)] public string? Search { get; set; }
    public int? ProjectId { get; set; }
    /// <summary>Only the machines in the company warehouse.</summary>
    public bool AtCompany { get; set; }
    public EquipmentKind? Kind { get; set; }
    public EquipmentStatus? Status { get; set; }
    /// <summary>Only the machines whose service day has passed.</summary>
    public bool Overdue { get; set; }
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
}
