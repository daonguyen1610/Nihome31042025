using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IEquipmentRequestService
{
    Task<bool> CanActAsync(int id, int userId, string? operation, CancellationToken ct);
    Task<EquipmentDetailResponse?> CreateAsync(int equipmentId, EquipmentRequestCreateRequest request, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> AcceptAsync(int requestId, EquipmentVersionRequest request, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> CompleteAsync(int requestId, EquipmentRequestCompleteRequest request, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> CancelAsync(int requestId, EquipmentVersionRequest request, int userId, CancellationToken ct);
}

/// <summary>PH-13: the site raises a repair or calibration request, procurement handles it, the raiser confirms it is done (issue #524).</summary>
public sealed class EquipmentRequestService(AppDbContext db, IPermissionService permissions, IEquipmentService equipment) : IEquipmentRequestService
{
    private const string RefType = nameof(EquipmentServiceRequest);

    public async Task<EquipmentDetailResponse?> CreateAsync(int equipmentId, EquipmentRequestCreateRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var item = await db.Equipment.SingleOrDefaultAsync(x => x.Id == equipmentId, ct);
        if (item is null) return null;
        if (item.Status == EquipmentStatus.Retired)
            throw EquipmentRules.Error("EQUIPMENT_RETIRED", "Máy đã ngừng dùng nên không lập phiếu được.");
        if (request.Kind == EquipmentRequestKind.Calibration && item.Kind != EquipmentKind.Surveying)
            throw EquipmentRules.Error("EQUIPMENT_CALIBRATION_NOT_SURVEYING", "Chỉ thiết bị trắc đạc mới lập phiếu hiệu chuẩn. Với máy này hãy lập phiếu sửa chữa.");
        if (await EquipmentRules.OpenRequests(db).AnyAsync(x => x.EquipmentId == equipmentId, ct))
            throw EquipmentRules.Error("EQUIPMENT_REQUEST_OPEN", "Máy đã có một phiếu sửa chữa hoặc hiệu chuẩn chưa xong.");
        if (await db.EquipmentTransfers.AnyAsync(x => x.EquipmentId == equipmentId && x.Status == EquipmentTransferStatus.Pending, ct))
            throw EquipmentRules.Error("EQUIPMENT_TRANSFER_PENDING", "Máy đang chờ xác nhận điều chuyển. Hãy xử lý phiếu điều chuyển trước.");

        var row = new EquipmentServiceRequest
        {
            EquipmentId = equipmentId,
            Kind = request.Kind,
            Description = request.Description.Trim(),
            RequestedByUserId = userId,
        };
        db.EquipmentServiceRequests.Add(row);
        // Touching the machine makes two people raising a paper at once clash on its row version.
        item.UpdatedAt = DateTime.UtcNow;
        await EquipmentRules.SaveAsync(db, "EQUIPMENT_REQUEST_OPEN", "Máy đã có một phiếu sửa chữa hoặc hiệu chuẩn chưa xong.", ct);
        foreach (var handler in (await permissions.ActiveHoldersAsync(db, EquipmentRules.HandlePermission, ct)).Where(id => id != userId))
            EquipmentRules.AddNotice(db, handler, "equipment.notice.requestCreated", item, RefType, row.Id);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await equipment.GetAsync(equipmentId, userId, ct);
    }

    public async Task<EquipmentDetailResponse?> AcceptAsync(int requestId, EquipmentVersionRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var row = await db.EquipmentServiceRequests.Include(x => x.Equipment).SingleOrDefaultAsync(x => x.Id == requestId, ct);
        if (row is null) return null;
        if (row.Status != EquipmentRequestStatus.Open)
            throw EquipmentRules.Error("EQUIPMENT_STATE_INVALID", "Phiếu này đã có người nhận xử lý, đã xong hoặc đã hủy.");
        if (IsRequester(row, userId))
            throw EquipmentRules.Error("EQUIPMENT_HANDLER_IS_REQUESTER", "Người lập phiếu không tự nhận xử lý phiếu của mình.");
        if (row.Equipment.Status != EquipmentStatus.Active
            || await db.EquipmentTransfers.AnyAsync(x => x.EquipmentId == row.EquipmentId && x.Status == EquipmentTransferStatus.Pending, ct))
            throw EquipmentRules.Error("EQUIPMENT_STATE_INVALID", "Máy đang chờ xác nhận điều chuyển hoặc đã ngừng dùng nên chưa nhận xử lý phiếu được.");
        CrmConcurrency.Apply(db, row, request.RowVersion);
        row.Status = EquipmentRequestStatus.InProgress;
        row.HandlerUserId = userId;
        row.AcceptedAt = DateTime.UtcNow;
        row.Equipment.Status = EquipmentStatus.InService;
        row.Equipment.UpdatedAt = DateTime.UtcNow;
        EquipmentRules.AddNotice(db, row.RequestedByUserId, "equipment.notice.requestAccepted", row.Equipment, RefType, row.Id);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await equipment.GetAsync(row.EquipmentId, userId, ct);
    }

    public async Task<bool> CanActAsync(int id, int userId, string? operation, CancellationToken ct)
    {
        var row = await db.EquipmentServiceRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return false;
        return operation switch
        {
            "Accept" => !IsRequester(row, userId),
            "Complete" => IsRequester(row, userId),
            _ => await CanCancelAsync(row, userId, ct),
        };
    }

    private static bool IsRequester(EquipmentServiceRequest row, int userId) => row.RequestedByUserId == userId;

    private async Task<bool> CanCancelAsync(EquipmentServiceRequest row, int userId, CancellationToken ct) =>
        IsRequester(row, userId) || await permissions.HasAsync(userId, EquipmentRules.ManagePermission, ct);

    public async Task<EquipmentDetailResponse?> CompleteAsync(int requestId, EquipmentRequestCompleteRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var row = await db.EquipmentServiceRequests.Include(x => x.Equipment).SingleOrDefaultAsync(x => x.Id == requestId, ct);
        if (row is null) return null;
        if (row.Status != EquipmentRequestStatus.InProgress)
            throw EquipmentRules.Error("EQUIPMENT_STATE_INVALID", "Chỉ xác nhận xong được phiếu đang xử lý.");
        if (!IsRequester(row, userId))
            throw EquipmentRules.Error("EQUIPMENT_NOT_REQUESTER", "Chỉ người lập phiếu mới xác nhận xong được phiếu này.");
        CrmConcurrency.Apply(db, row, request.RowVersion);

        var item = row.Equipment;
        var today = await DisplaySettings.TodayAsync(db, ct);
        row.Status = EquipmentRequestStatus.Done;
        row.ConditionAfter = request.ConditionAfter.Trim();
        row.CompletedAt = DateTime.UtcNow;
        item.Status = EquipmentStatus.Active;
        item.Condition = row.ConditionAfter;
        item.UpdatedAt = DateTime.UtcNow;
        if (row.Kind == EquipmentRequestKind.Calibration)
        {
            db.EquipmentServiceLogs.Add(new EquipmentServiceLog
            {
                EquipmentId = item.Id,
                Kind = EquipmentServiceKind.Calibration,
                DoneOn = today,
                Note = row.ConditionAfter,
                RecordedByUserId = userId,
                RequestId = row.Id,
            });
            EquipmentService.ScheduleNext(item, today);
        }
        if (row.HandlerUserId is { } handler) EquipmentRules.AddNotice(db, handler, "equipment.notice.requestDone", item, RefType, row.Id);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await equipment.GetAsync(item.Id, userId, ct);
    }

    public async Task<EquipmentDetailResponse?> CancelAsync(int requestId, EquipmentVersionRequest request, int userId, CancellationToken ct)
    {
        var row = await db.EquipmentServiceRequests.Include(x => x.Equipment).SingleOrDefaultAsync(x => x.Id == requestId, ct);
        if (row is null) return null;
        if (row.Status is not (EquipmentRequestStatus.Open or EquipmentRequestStatus.InProgress))
            throw EquipmentRules.Error("EQUIPMENT_STATE_INVALID", "Phiếu này đã xong hoặc đã hủy.");
        if (!await CanCancelAsync(row, userId, ct))
            throw EquipmentRules.Error("EQUIPMENT_NOT_OWNER", "Chỉ người lập phiếu hoặc người quản lý máy mới hủy được phiếu này.");
        CrmConcurrency.Apply(db, row, request.RowVersion);
        if (row.Status == EquipmentRequestStatus.InProgress)
        {
            row.Equipment.Status = EquipmentStatus.Active;
            row.Equipment.UpdatedAt = DateTime.UtcNow;
            if (row.HandlerUserId is { } handler) EquipmentRules.AddNotice(db, handler, "equipment.notice.requestCancelled", row.Equipment, RefType, row.Id);
        }
        row.Status = EquipmentRequestStatus.Cancelled;
        row.CancelledAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await equipment.GetAsync(row.EquipmentId, userId, ct);
    }
}
