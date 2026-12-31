using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IEquipmentTransferService
{
    Task<EquipmentDetailResponse?> CreateAsync(int equipmentId, EquipmentTransferCreateRequest request, int userId, CancellationToken ct);
    /// <param name="userId">Whose decision this is: the picked person, also when a delegate acts for them.</param>
    /// <param name="callerId">Who is signed in, when a delegate acts; the answer is shown with that person's rights.</param>
    Task<EquipmentDetailResponse?> ConfirmAsync(int transferId, EquipmentTransferConfirmRequest request, int userId, CancellationToken ct, int? callerId = null);
    Task<bool> CanReplayConfirmationAsync(int id, CancellationToken ct);
    Task<bool> CanCancelAsync(int id, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> CancelAsync(int transferId, EquipmentVersionRequest request, int userId, CancellationToken ct);
}

/// <summary>BB-09: a machine changes place only when the receiver the sender picked confirms the move (issue #524).</summary>
public sealed class EquipmentTransferService(
    AppDbContext db, IPermissionService permissions, IEquipmentService equipment,
    ILockedRecordPdfService? lockedPdfs = null) : IEquipmentTransferService
{
    private const string RefType = nameof(EquipmentTransfer);

    public async Task<EquipmentDetailResponse?> CreateAsync(int equipmentId, EquipmentTransferCreateRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var item = await db.Equipment.SingleOrDefaultAsync(x => x.Id == equipmentId, ct);
        if (item is null) return null;
        await EnsureCanMoveAsync(item, ct);
        if (request.ToProjectId == item.CurrentProjectId)
            throw EquipmentRules.Error("EQUIPMENT_SAME_PLACE", "Máy đang ở nơi này. Hãy chọn nơi nhận khác.");
        await EquipmentRules.EnsureOpenPlaceAsync(db, request.ToProjectId, ct);
        var confirmers = await EquipmentRules.ConfirmersAsync(db, permissions, ct);
        if (request.ConfirmerUserId == userId || !confirmers.Contains(request.ConfirmerUserId))
            throw EquipmentRules.Error("EQUIPMENT_CONFIRMER_INVALID",
                "Người xác nhận phải đang hoạt động, giữ quyền xác nhận nhận máy và không phải người lập phiếu. ADMIN cần cấp quyền \"Xác nhận nhận máy\" cho một vai trò nếu danh sách trống.");

        var transfer = new EquipmentTransfer
        {
            EquipmentId = equipmentId,
            FromProjectId = item.CurrentProjectId,
            ToProjectId = request.ToProjectId,
            ConfirmerUserId = request.ConfirmerUserId,
            CreatedByUserId = userId,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
        };
        db.EquipmentTransfers.Add(transfer);
        // Touching the machine makes two people raising a paper at once clash on its row version.
        item.UpdatedAt = DateTime.UtcNow;
        await EquipmentRules.SaveAsync(db, "EQUIPMENT_TRANSFER_PENDING", "Máy đã có một phiếu điều chuyển đang chờ xác nhận.", ct);
        EquipmentRules.AddNotice(db, transfer.ConfirmerUserId, "equipment.notice.transferRequested", item, RefType, transfer.Id);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await equipment.GetAsync(equipmentId, userId, ct);
    }

    public async Task<EquipmentDetailResponse?> ConfirmAsync(int transferId, EquipmentTransferConfirmRequest request, int userId, CancellationToken ct, int? callerId = null)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var transfer = await db.EquipmentTransfers.Include(x => x.Equipment).SingleOrDefaultAsync(x => x.Id == transferId, ct);
        if (transfer is null) return null;
        if (transfer.Status != EquipmentTransferStatus.Pending)
            throw EquipmentRules.Error("EQUIPMENT_STATE_INVALID", "Phiếu điều chuyển này đã xong hoặc đã hủy.");
        if (!await CanConfirmAsync(transfer, userId, ct))
            throw EquipmentRules.Error("EQUIPMENT_NOT_CONFIRMER", "Chỉ người được chọn xác nhận phiếu này mới xác nhận được.");
        if (transfer.Equipment.Status != EquipmentStatus.Active || await EquipmentRules.OpenRequests(db).AnyAsync(x => x.EquipmentId == transfer.EquipmentId, ct))
            throw EquipmentRules.Error("EQUIPMENT_REQUEST_OPEN", "Máy đang sửa, đã ngừng dùng hoặc còn phiếu sửa chữa chưa xong nên chưa xác nhận nhận máy được.");
        // The project may have closed while the move waited, and only a new transfer can change the place.
        if (transfer.ToProjectId is int place && !await EquipmentRules.OpenProjects(db).AnyAsync(x => x.Id == place, ct))
            throw EquipmentRules.Error("EQUIPMENT_TRANSFER_PLACE_CLOSED", "Dự án nhận đã hoàn thành hoặc đã hủy. Hãy nhờ người lập phiếu hủy phiếu này và lập phiếu mới.");
        CrmConcurrency.Apply(db, transfer, request.RowVersion);

        var item = transfer.Equipment;
        item.CurrentProjectId = transfer.ToProjectId;
        item.HolderUserId = userId;
        item.Condition = request.ConditionOnReceipt.Trim();
        item.UpdatedAt = DateTime.UtcNow;
        transfer.Status = EquipmentTransferStatus.Confirmed;
        transfer.ConditionOnReceipt = item.Condition;
        transfer.ConfirmedAt = DateTime.UtcNow;
        EquipmentRules.AddNotice(db, transfer.CreatedByUserId, "equipment.notice.transferConfirmed", item, RefType, transfer.Id);
        using var pdf = lockedPdfs is null
            ? null
            : await lockedPdfs.StageAsync(transfer, userId, callerId ?? userId, ct);
        // The PDF is staged: a client that leaves now must not split the commit from its file.
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        return await equipment.GetAsync(item.Id, callerId ?? userId, ct);
    }

    public async Task<bool> CanReplayConfirmationAsync(int id, CancellationToken ct) =>
        await db.EquipmentTransfers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            is { Status: EquipmentTransferStatus.Confirmed } transfer &&
        await CanConfirmAsync(transfer, transfer.ConfirmerUserId, ct);

    private async Task<bool> CanConfirmAsync(EquipmentTransfer transfer, int userId, CancellationToken ct) =>
        transfer.ConfirmerUserId == userId && transfer.CreatedByUserId != userId &&
        await permissions.HasAsync(userId, EquipmentRules.ConfirmPermission, ct);

    public async Task<bool> CanCancelAsync(int id, int userId, CancellationToken ct) =>
        await db.EquipmentTransfers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } transfer &&
        await CanCancelAsync(transfer, userId, ct);

    private async Task<bool> CanCancelAsync(EquipmentTransfer transfer, int userId, CancellationToken ct) =>
        transfer.CreatedByUserId == userId || await permissions.HasAsync(userId, EquipmentRules.ManagePermission, ct);

    public async Task<EquipmentDetailResponse?> CancelAsync(int transferId, EquipmentVersionRequest request, int userId, CancellationToken ct)
    {
        var transfer = await db.EquipmentTransfers.Include(x => x.Equipment).SingleOrDefaultAsync(x => x.Id == transferId, ct);
        if (transfer is null) return null;
        if (transfer.Status != EquipmentTransferStatus.Pending)
            throw EquipmentRules.Error("EQUIPMENT_STATE_INVALID", "Phiếu điều chuyển này đã xong hoặc đã hủy.");
        if (!await CanCancelAsync(transfer, userId, ct))
            throw EquipmentRules.Error("EQUIPMENT_NOT_OWNER", "Chỉ người lập phiếu hoặc người quản lý máy mới hủy được phiếu này.");
        CrmConcurrency.Apply(db, transfer, request.RowVersion);
        transfer.Status = EquipmentTransferStatus.Cancelled;
        transfer.CancelledAt = DateTime.UtcNow;
        EquipmentRules.AddNotice(db, transfer.ConfirmerUserId, "equipment.notice.transferCancelled", transfer.Equipment, RefType, transfer.Id);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await equipment.GetAsync(transfer.EquipmentId, userId, ct);
    }

    /// <summary>A machine moves only when it is in use with no other open paper (FR-024).</summary>
    private async Task EnsureCanMoveAsync(Equipment item, CancellationToken ct)
    {
        if (item.Status == EquipmentStatus.Retired)
            throw EquipmentRules.Error("EQUIPMENT_RETIRED", "Máy đã ngừng dùng nên không điều chuyển được.");
        if (item.Status == EquipmentStatus.InService)
            throw EquipmentRules.Error("EQUIPMENT_IN_SERVICE", "Máy đang sửa hoặc hiệu chuẩn nên chưa điều chuyển được.");
        if (await db.EquipmentTransfers.AnyAsync(x => x.EquipmentId == item.Id && x.Status == EquipmentTransferStatus.Pending, ct))
            throw EquipmentRules.Error("EQUIPMENT_TRANSFER_PENDING", "Máy đã có một phiếu điều chuyển đang chờ xác nhận.");
        if (await EquipmentRules.OpenRequests(db).AnyAsync(x => x.EquipmentId == item.Id, ct))
            throw EquipmentRules.Error("EQUIPMENT_REQUEST_OPEN", "Máy còn phiếu sửa chữa hoặc hiệu chuẩn chưa xong nên chưa điều chuyển được.");
    }
}
