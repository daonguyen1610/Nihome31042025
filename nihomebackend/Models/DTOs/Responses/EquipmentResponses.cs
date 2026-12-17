namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>A place a machine can be: a project, or the company warehouse when every field is empty.</summary>
public sealed record EquipmentPlaceResponse(int? ProjectId, string? ProjectCode, string? ProjectName);

public sealed record EquipmentListItemResponse(
    int Id, string Code, string Name, string Kind, string Status, string? SerialNumber, EquipmentPlaceResponse Place,
    int HolderUserId, string HolderName, string ServiceKind, DateOnly? NextServiceDueOn, bool ServiceOverdue,
    bool HasPendingTransfer, string? OpenRequestKind, string RowVersion);

public sealed class EquipmentListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<EquipmentListItemResponse> Items { get; set; } = [];
    /// <summary>Machines past their service day, and of those the surveying instruments, across the whole register (not only this page).</summary>
    public int OverdueCount { get; set; }
    public int OverdueCalibrationCount { get; set; }
}

public sealed record EquipmentTransferResponse(
    int Id, string Status, EquipmentPlaceResponse From, EquipmentPlaceResponse To, string? Note,
    int CreatedByUserId, string CreatedByName, DateTime CreatedAt, int ConfirmerUserId, string ConfirmerName,
    string? ConditionOnReceipt, DateTime? ConfirmedAt, DateTime? CancelledAt, bool CanConfirm, bool CanCancel, string RowVersion);

public sealed record EquipmentRequestResponse(
    int Id, string Kind, string Status, string Description, int RequestedByUserId, string RequestedByName, DateTime RequestedAt,
    string? HandlerName, DateTime? AcceptedAt, string? ConditionAfter, DateTime? CompletedAt, DateTime? CancelledAt,
    bool CanAccept, bool CanComplete, bool CanCancel, string RowVersion);

public sealed record EquipmentServiceLogResponse(
    int Id, string Kind, DateOnly DoneOn, string? Note, string RecordedByName, DateTime RecordedAt, int? RequestId);

public sealed record EquipmentDetailResponse(
    EquipmentListItemResponse Item, DateOnly? PurchasedOn, string? Condition, int? ServiceCycleMonths,
    IReadOnlyList<EquipmentTransferResponse> Transfers, IReadOnlyList<EquipmentRequestResponse> Requests,
    IReadOnlyList<EquipmentServiceLogResponse> ServiceLogs, IReadOnlyList<EquipmentAttachmentResponse> Documents);

public sealed record EquipmentAttachmentResponse(
    long Id, string FileName, long FileSize, string AddedByName, DateTime CreatedAt);

public sealed record EquipmentPersonResponse(int UserId, string Name, string? RoleLabelKey, string? RoleName);

public sealed record EquipmentProjectOptionResponse(int Id, string Code, string Name);
