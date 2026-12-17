using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IEquipmentService
{
    Task<EquipmentListResponse> ListAsync(EquipmentListParams query, CancellationToken ct);
    Task<EquipmentDetailResponse?> GetAsync(int id, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse> CreateAsync(EquipmentCreateRequest request, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> UpdateAsync(int id, EquipmentUpdateRequest request, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> RetireAsync(int id, EquipmentVersionRequest request, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> ReactivateAsync(int id, EquipmentVersionRequest request, int userId, CancellationToken ct);
    Task<EquipmentDetailResponse?> RecordServiceAsync(int id, EquipmentServiceLogRequest request, int userId, CancellationToken ct);
    Task<IReadOnlyList<EquipmentPersonResponse>> ListHoldersAsync(CancellationToken ct);
    Task<IReadOnlyList<EquipmentPersonResponse>> ListConfirmersAsync(int senderUserId, CancellationToken ct);
    Task<IReadOnlyList<EquipmentProjectOptionResponse>> ListPlacesAsync(CancellationToken ct);
}

/// <summary>The machine register: history card, list, edit, stop using, and finished maintenance (M-12, issue #524).</summary>
public sealed class EquipmentService(AppDbContext db, IPermissionService permissions) : IEquipmentService
{
    public async Task<EquipmentListResponse> ListAsync(EquipmentListParams query, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var filtered = db.Equipment.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            filtered = filtered.Where(x => x.Code.Contains(term) || x.Name.Contains(term) || (x.SerialNumber != null && x.SerialNumber.Contains(term)));
        }
        if (query.AtCompany) filtered = filtered.Where(x => x.CurrentProjectId == null);
        else if (query.ProjectId is { } projectId) filtered = filtered.Where(x => x.CurrentProjectId == projectId);
        if (query.Kind is { } kind) filtered = filtered.Where(x => x.Kind == kind);
        if (query.Status is { } status) filtered = filtered.Where(x => x.Status == status);
        if (query.Overdue) filtered = filtered.Where(x => x.Status != EquipmentStatus.Retired && x.NextServiceDueOn < today);

        var rows = await filtered.OrderBy(x => x.Code).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(x => new
            {
                Equipment = x,
                ProjectCode = x.CurrentProject == null ? null : x.CurrentProject.Code,
                ProjectName = x.CurrentProject == null ? null : x.CurrentProject.Name,
                HolderName = x.Holder.FullName ?? x.Holder.PhoneNumber,
                HasPendingTransfer = db.EquipmentTransfers.Any(t => t.EquipmentId == x.Id && t.Status == EquipmentTransferStatus.Pending),
                OpenRequestKind = EquipmentRules.OpenRequests(db).Where(r => r.EquipmentId == x.Id)
                    .Select(r => (EquipmentRequestKind?)r.Kind).FirstOrDefault(),
            }).ToListAsync(ct);

        return new EquipmentListResponse
        {
            Total = await filtered.CountAsync(ct),
            Page = query.Page,
            PageSize = query.PageSize,
            Items = rows.Select(x => ToListItem(x.Equipment, x.ProjectCode, x.ProjectName, x.HolderName, x.HasPendingTransfer, x.OpenRequestKind, today)).ToList(),
            OverdueCount = await db.Equipment.AsNoTracking().CountAsync(x => x.Status != EquipmentStatus.Retired && x.NextServiceDueOn < today, ct),
            OverdueCalibrationCount = await db.Equipment.AsNoTracking().CountAsync(x =>
                x.Kind == EquipmentKind.Surveying && x.Status != EquipmentStatus.Retired && x.NextServiceDueOn < today, ct),
        };
    }

    public async Task<EquipmentDetailResponse?> GetAsync(int id, int userId, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var equipment = await db.Equipment.AsNoTracking().Include(x => x.CurrentProject).Include(x => x.Holder)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (equipment is null) return null;

        var canManage = await permissions.HasAsync(userId, EquipmentRules.ManagePermission, ct);
        var canConfirm = await permissions.HasAsync(userId, EquipmentRules.ConfirmPermission, ct);
        var canHandle = await permissions.HasAsync(userId, EquipmentRules.HandlePermission, ct);
        var transfers = await db.EquipmentTransfers.AsNoTracking().Include(x => x.FromProject).Include(x => x.ToProject)
            .Include(x => x.CreatedBy).Include(x => x.Confirmer)
            .Where(x => x.EquipmentId == id).OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        var requests = await db.EquipmentServiceRequests.AsNoTracking().Include(x => x.RequestedBy).Include(x => x.Handler)
            .Where(x => x.EquipmentId == id).OrderByDescending(x => x.RequestedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        var logs = await db.EquipmentServiceLogs.AsNoTracking().Include(x => x.RecordedBy)
            .Where(x => x.EquipmentId == id).OrderByDescending(x => x.DoneOn).ThenByDescending(x => x.Id).ToListAsync(ct);

        var documents = await db.EquipmentAttachments.AsNoTracking().Include(x => x.CreatedBy)
            .Where(x => x.EquipmentId == id && x.DeletedAt == null).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        return new EquipmentDetailResponse(
            await ItemAsync(equipment, today, ct), equipment.PurchasedOn, equipment.Condition, equipment.ServiceCycleMonths,
            transfers.Select(x => MapTransfer(x, userId, canConfirm, canManage)).ToList(),
            requests.Select(x => MapRequest(x, userId, canHandle, canManage)).ToList(),
            logs.Select(x => new EquipmentServiceLogResponse(x.Id, x.Kind.ToString(), x.DoneOn, x.Note, EquipmentRules.PersonName(x.RecordedBy),
                DateTime.SpecifyKind(x.RecordedAt, DateTimeKind.Utc), x.RequestId)).ToList(),
            documents.Select(x => new EquipmentAttachmentResponse(x.Id, x.OriginalFileName, x.FileSize, EquipmentRules.PersonName(x.CreatedBy),
                DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc))).ToList());
    }

    public async Task<EquipmentDetailResponse> CreateAsync(EquipmentCreateRequest request, int userId, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var fields = Normalize(request);
        await ValidateAsync(fields, today, null, ct);
        await EquipmentRules.EnsureOpenPlaceAsync(db, request.ProjectId, ct);
        var equipment = new Equipment { CurrentProjectId = request.ProjectId, CreatedByUserId = userId };
        Apply(equipment, fields);
        db.Equipment.Add(equipment);
        await EquipmentRules.SaveAsync(db, "EQUIPMENT_CODE_DUPLICATE", $"Mã máy \"{fields.Code}\" đã có. Hãy dùng mã khác.", ct);
        return (await GetAsync(equipment.Id, userId, ct))!;
    }

    public async Task<EquipmentDetailResponse?> UpdateAsync(int id, EquipmentUpdateRequest request, int userId, CancellationToken ct)
    {
        var equipment = await db.Equipment.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (equipment is null) return null;
        if (equipment.Status == EquipmentStatus.Retired)
            throw EquipmentRules.Error("EQUIPMENT_RETIRED", "Máy đã ngừng dùng. Hãy dùng lại máy trước khi sửa.");
        var fields = Normalize(request);
        await ValidateAsync(fields, await DisplaySettings.TodayAsync(db, ct), id, ct);
        if (fields.Kind != equipment.Kind && await HasOpenRequestAsync(id, ct))
            throw EquipmentRules.Error("EQUIPMENT_REQUEST_OPEN", "Máy còn phiếu sửa chữa hoặc hiệu chuẩn chưa xong nên chưa đổi loại được.");
        CrmConcurrency.Apply(db, equipment, request.RowVersion);
        Apply(equipment, fields);
        await EquipmentRules.SaveAsync(db, "EQUIPMENT_CODE_DUPLICATE", $"Mã máy \"{fields.Code}\" đã có. Hãy dùng mã khác.", ct);
        return await GetAsync(id, userId, ct);
    }

    public Task<EquipmentDetailResponse?> RetireAsync(int id, EquipmentVersionRequest request, int userId, CancellationToken ct) =>
        ChangeStatusAsync(id, request, userId, EquipmentStatus.Retired, ct);

    public Task<EquipmentDetailResponse?> ReactivateAsync(int id, EquipmentVersionRequest request, int userId, CancellationToken ct) =>
        ChangeStatusAsync(id, request, userId, EquipmentStatus.Active, ct);

    public async Task<EquipmentDetailResponse?> RecordServiceAsync(int id, EquipmentServiceLogRequest request, int userId, CancellationToken ct)
    {
        var equipment = await db.Equipment.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (equipment is null) return null;
        if (equipment.Status == EquipmentStatus.Retired)
            throw EquipmentRules.Error("EQUIPMENT_RETIRED", "Máy đã ngừng dùng nên không ghi bảo trì được.");
        if (request.DoneOn > await DisplaySettings.TodayAsync(db, ct) || request.DoneOn < EquipmentRules.MinDate)
            throw EquipmentRules.Error("EQUIPMENT_DATE_INVALID", "Ngày làm xong không được ở tương lai và phải từ năm 2000 trở đi.");
        CrmConcurrency.Apply(db, equipment, request.RowVersion);
        var latestDone = await db.EquipmentServiceLogs.Where(x => x.EquipmentId == id).MaxAsync(x => (DateOnly?)x.DoneOn, ct);
        db.EquipmentServiceLogs.Add(new EquipmentServiceLog
        {
            EquipmentId = id,
            Kind = equipment.ServiceKind,
            DoneOn = request.DoneOn,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            RecordedByUserId = userId,
        });
        if (latestDone is null)
        {
            // The due day was typed at registration: filling in an old entry must not bring it forward.
            var typed = equipment.NextServiceDueOn;
            ScheduleNext(equipment, request.DoneOn);
            if (typed > equipment.NextServiceDueOn) equipment.NextServiceDueOn = typed;
        }
        // A back-dated entry goes to the history but must not pull the due day back before a later entry.
        else if (request.DoneOn >= latestDone) ScheduleNext(equipment, request.DoneOn);
        equipment.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(id, userId, ct);
    }

    /// <summary>Every active staff member: anyone may carry a tool.</summary>
    public async Task<IReadOnlyList<EquipmentPersonResponse>> ListHoldersAsync(CancellationToken ct) =>
        await PeopleAsync(await EquipmentRules.ActiveStaff(db).Select(x => x.Id).ToListAsync(ct), ct);

    public async Task<IReadOnlyList<EquipmentPersonResponse>> ListConfirmersAsync(int senderUserId, CancellationToken ct) =>
        await PeopleAsync((await EquipmentRules.ConfirmersAsync(db, permissions, ct)).Where(id => id != senderUserId).ToList(), ct);

    public async Task<IReadOnlyList<EquipmentProjectOptionResponse>> ListPlacesAsync(CancellationToken ct) =>
        await EquipmentRules.OpenProjects(db).OrderBy(x => x.Code)
            .Select(x => new EquipmentProjectOptionResponse(x.Id, x.Code, x.Name)).ToListAsync(ct);

    private async Task<IReadOnlyList<EquipmentPersonResponse>> PeopleAsync(List<int> ids, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).OrderBy(x => x.FullName ?? x.PhoneNumber)
            .Select(x => new EquipmentPersonResponse(x.Id, x.FullName ?? x.PhoneNumber,
                x.RoleEntity == null ? null : x.RoleEntity.LabelKey, x.RoleEntity == null ? null : x.RoleEntity.Name)).ToListAsync(ct);

    private async Task<bool> IsActiveUserAsync(int userId, CancellationToken ct) =>
        await EquipmentRules.ActiveStaff(db).AnyAsync(x => x.Id == userId, ct);

    private async Task<EquipmentDetailResponse?> ChangeStatusAsync(int id, EquipmentVersionRequest request, int userId, EquipmentStatus target, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var equipment = await db.Equipment.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (equipment is null) return null;
        if (target == EquipmentStatus.Retired)
        {
            if (equipment.Status == EquipmentStatus.Retired) throw EquipmentRules.Error("EQUIPMENT_RETIRED", "Máy đã ngừng dùng.");
            if (await HasOpenDocumentAsync(id, ct))
                throw EquipmentRules.Error("EQUIPMENT_HAS_OPEN_DOCUMENT", "Máy còn phiếu điều chuyển hoặc phiếu sửa chữa chưa xong. Hãy xử lý các phiếu đó trước khi ngừng dùng.");
        }
        else if (equipment.Status != EquipmentStatus.Retired)
            throw EquipmentRules.Error("EQUIPMENT_STATE_INVALID", "Máy này đang dùng.");
        CrmConcurrency.Apply(db, equipment, request.RowVersion);
        equipment.Status = target;
        equipment.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(id, userId, ct);
    }

    private async Task<bool> HasOpenDocumentAsync(int id, CancellationToken ct) =>
        await db.EquipmentTransfers.AnyAsync(x => x.EquipmentId == id && x.Status == EquipmentTransferStatus.Pending, ct)
        || await HasOpenRequestAsync(id, ct);

    private async Task<bool> HasOpenRequestAsync(int id, CancellationToken ct) =>
        await EquipmentRules.OpenRequests(db).AnyAsync(x => x.EquipmentId == id, ct);

    private async Task ValidateAsync(EquipmentFieldsRequest fields, DateOnly today, int? ownId, CancellationToken ct)
    {
        if (fields.PurchasedOn > today || fields.PurchasedOn < EquipmentRules.MinDate || fields.NextServiceDueOn < EquipmentRules.MinDate)
            throw EquipmentRules.Error("EQUIPMENT_DATE_INVALID", "Ngày mua không được ở tương lai và các ngày phải từ năm 2000 trở đi.");
        if ((fields.ServiceCycleMonths is null) != (fields.NextServiceDueOn is null))
            throw EquipmentRules.Error("EQUIPMENT_CYCLE_INCOMPLETE", "Hãy nhập cả chu kỳ (số tháng) và hạn kế tiếp, hoặc để trống cả hai.");
        if (fields.ServiceCycleMonths is { } months && (months < EquipmentRules.MinCycleMonths || months > EquipmentRules.MaxCycleMonths))
            throw EquipmentRules.Error("EQUIPMENT_CYCLE_INVALID",
                $"Chu kỳ phải là số tháng nguyên từ {EquipmentRules.MinCycleMonths} đến {EquipmentRules.MaxCycleMonths}, ví dụ 6.");
        if (!await IsActiveUserAsync(fields.HolderUserId, ct))
            throw EquipmentRules.Error("EQUIPMENT_HOLDER_INVALID", "Người giữ máy phải là người dùng đang hoạt động.");
        if (fields.Code.Length < EquipmentRules.MinCodeLength || fields.Code.Length > EquipmentRules.MaxCodeLength)
            throw EquipmentRules.Error("EQUIPMENT_CODE_INVALID", $"Mã máy phải từ {EquipmentRules.MinCodeLength} đến {EquipmentRules.MaxCodeLength} ký tự, ví dụ MTC-014.");
        var code = fields.Code.ToLower();
        if (await db.Equipment.AsNoTracking().AnyAsync(x => x.Code.ToLower() == code && x.Id != ownId, ct))
            throw EquipmentRules.Error("EQUIPMENT_CODE_DUPLICATE", $"Mã máy \"{fields.Code}\" đã có. Hãy dùng mã khác.");
    }

    private static T Normalize<T>(T request) where T : EquipmentFieldsRequest
    {
        request.Code = request.Code.Trim();
        request.Name = request.Name.Trim();
        request.SerialNumber = string.IsNullOrWhiteSpace(request.SerialNumber) ? null : request.SerialNumber.Trim();
        request.Condition = string.IsNullOrWhiteSpace(request.Condition) ? null : request.Condition.Trim();
        return request;
    }

    private static void Apply(Equipment equipment, EquipmentFieldsRequest fields)
    {
        equipment.Code = fields.Code;
        equipment.Name = fields.Name;
        equipment.Kind = fields.Kind;
        equipment.SerialNumber = fields.SerialNumber;
        equipment.PurchasedOn = fields.PurchasedOn;
        equipment.Condition = fields.Condition;
        equipment.HolderUserId = fields.HolderUserId;
        equipment.ServiceCycleMonths = fields.ServiceCycleMonths;
        equipment.NextServiceDueOn = fields.NextServiceDueOn;
        equipment.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>The due day follows the cycle from the day the work was done (FR-027).</summary>
    internal static void ScheduleNext(Equipment equipment, DateOnly doneOn)
    {
        if (equipment.ServiceCycleMonths is { } months) equipment.NextServiceDueOn = EquipmentRules.NextDue(doneOn, months);
    }

    private async Task<EquipmentListItemResponse> ItemAsync(Equipment equipment, DateOnly today, CancellationToken ct) =>
        ToListItem(equipment, equipment.CurrentProject?.Code, equipment.CurrentProject?.Name, EquipmentRules.PersonName(equipment.Holder),
            await db.EquipmentTransfers.AnyAsync(t => t.EquipmentId == equipment.Id && t.Status == EquipmentTransferStatus.Pending, ct),
            await EquipmentRules.OpenRequests(db).Where(r => r.EquipmentId == equipment.Id)
                .Select(r => (EquipmentRequestKind?)r.Kind).FirstOrDefaultAsync(ct), today);

    private static EquipmentListItemResponse ToListItem(Equipment x, string? projectCode, string? projectName, string holderName,
        bool hasPendingTransfer, EquipmentRequestKind? openRequestKind, DateOnly today) => new(
        x.Id, x.Code, x.Name, x.Kind.ToString(), x.Status.ToString(), x.SerialNumber,
        new EquipmentPlaceResponse(x.CurrentProjectId, projectCode, projectName), x.HolderUserId, holderName,
        x.ServiceKind.ToString(), x.NextServiceDueOn, EquipmentRules.IsOverdue(x.Status, x.NextServiceDueOn, today),
        hasPendingTransfer, openRequestKind?.ToString(), CrmConcurrency.Encode(x.RowVersion));

    private static EquipmentPlaceResponse Place(OperationalProject? project) => new(project?.Id, project?.Code, project?.Name);

    private static EquipmentTransferResponse MapTransfer(EquipmentTransfer x, int userId, bool canConfirmPermission, bool canManage) => new(
        x.Id, x.Status.ToString(), Place(x.FromProject), Place(x.ToProject), x.Note, x.CreatedByUserId, EquipmentRules.PersonName(x.CreatedBy),
        DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc), x.ConfirmerUserId, EquipmentRules.PersonName(x.Confirmer), x.ConditionOnReceipt,
        x.ConfirmedAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
        x.CancelledAt is { } cancelled ? DateTime.SpecifyKind(cancelled, DateTimeKind.Utc) : null,
        x.Status == EquipmentTransferStatus.Pending && x.ConfirmerUserId == userId && x.CreatedByUserId != userId && canConfirmPermission,
        x.Status == EquipmentTransferStatus.Pending && (x.CreatedByUserId == userId || canManage), CrmConcurrency.Encode(x.RowVersion));

    private static EquipmentRequestResponse MapRequest(EquipmentServiceRequest x, int userId, bool canHandle, bool canManage)
    {
        var open = x.Status is EquipmentRequestStatus.Open or EquipmentRequestStatus.InProgress;
        return new(
            x.Id, x.Kind.ToString(), x.Status.ToString(), x.Description, x.RequestedByUserId, EquipmentRules.PersonName(x.RequestedBy),
            DateTime.SpecifyKind(x.RequestedAt, DateTimeKind.Utc), x.Handler is null ? null : EquipmentRules.PersonName(x.Handler),
            x.AcceptedAt is { } accepted ? DateTime.SpecifyKind(accepted, DateTimeKind.Utc) : null, x.ConditionAfter,
            x.CompletedAt is { } done ? DateTime.SpecifyKind(done, DateTimeKind.Utc) : null,
            x.CancelledAt is { } cancelled ? DateTime.SpecifyKind(cancelled, DateTimeKind.Utc) : null,
            x.Status == EquipmentRequestStatus.Open && canHandle && x.RequestedByUserId != userId,
            x.Status == EquipmentRequestStatus.InProgress && x.RequestedByUserId == userId,
            open && (x.RequestedByUserId == userId || canManage), CrmConcurrency.Encode(x.RowVersion));
    }
}
