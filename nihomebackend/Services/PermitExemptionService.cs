using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Infrastructure;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class PermitExemptionException(string code, string message, int status = StatusCodes.Status400BadRequest)
    : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;

    public static PermitExemptionException InvalidReason() => new("PERMIT_EXEMPTION_REASON_REQUIRED",
        "Nhập lý do hoặc ghi chú từ 1 đến 1.000 ký tự.");
    public static PermitExemptionException Forbidden() => new("PERMIT_EXEMPTION_FORBIDDEN",
        "Bạn không có quyền thực hiện thao tác miễn giấy phép này.", StatusCodes.Status403Forbidden);
    public static PermitExemptionException AlreadyOpen() => new("PERMIT_EXEMPTION_ALREADY_OPEN",
        "Giấy phép đã có yêu cầu miễn đang chờ duyệt hoặc đã được duyệt.", StatusCodes.Status409Conflict);
}

public interface IPermitExemptionService
{
    Task<PermitExemptionResponse?> GetAsync(int permitId, int userId, CancellationToken ct = default);
    Task<PermitExemptionResponse?> RequestAsync(int permitId, string? reason, int userId, CancellationToken ct = default);
    Task<PermitExemptionResponse?> DecideAsync(int permitId, int exemptionId, bool approve, string? note, int userId, CancellationToken ct = default);
    Task<PermitExemptionResponse?> RevokeAsync(int permitId, int exemptionId, string? note, int userId, CancellationToken ct = default);
}

public sealed class PermitExemptionService(AppDbContext db, IPermissionService permissions, IProjectAccessService access,
    PermitExemptionEmails emails)
    : IPermitExemptionService
{
    public const string ApprovePermission = "permit.exemptions.approve";
    public const string ViewPermission = "permit.checklists.view";

    private sealed record State(PermitChecklistItem Permit, PermitExemption? Latest, bool GatesStart, bool Valid,
        ConstructionPreparation? Preparation, bool Manage, bool Approve, bool MayRevoke, int UserId, int? OwnerId)
    {
        private bool Started => Preparation?.Status == ConstructionPreparationStatus.InConstruction;
        public bool Open => Latest?.Status is PermitExemptionStatus.Pending or PermitExemptionStatus.Approved;
        public bool Needed => !Started && GatesStart && !Valid;
        public bool CanRequest => Manage && Needed && !Open;
        public bool SelfApproval => Latest?.RequestedByUserId == UserId || OwnerId == UserId;
        public bool CanApprove => Approve && Needed && Latest?.Status == PermitExemptionStatus.Pending && !SelfApproval;
        public bool CanRevoke => MayRevoke && !Started && Open;

        public void EnsureNotStarted()
        {
            if (Started) throw new PermitExemptionException("PERMIT_EXEMPTION_STARTED", "Dự án đã khởi công.", StatusCodes.Status409Conflict);
        }

        public void EnsureNeeded()
        {
            EnsureNotStarted();
            if (!GatesStart) throw new PermitExemptionException("PERMIT_EXEMPTION_NOT_GATING",
                "Giấy phép này không phải là điều kiện khởi công.");
            if (Valid) throw new PermitExemptionException("PERMIT_EXEMPTION_NOT_NEEDED",
                "Giấy phép đã được cấp và còn hiệu lực.");
        }
    }

    private async Task<State?> LoadAsync(int permitId, int userId, bool readOnly, CancellationToken ct)
    {
        var permits = db.PermitChecklistItems.Where(x => x.Id == permitId);
        if (readOnly) permits = permits.AsNoTracking();
        var item = await permits
            .Select(x => new
            {
                Permit = x,
                OwnerId = x.WorkTask != null ? x.WorkTask.AssigneeUserId : x.OwnerUserId,
                HasRequired = db.PermitChecklistItems.Any(p => p.OperationalProjectId == x.OperationalProjectId && p.IsRequired),
                Preparation = db.ConstructionPreparations.Where(p => p.OperationalProjectId == x.OperationalProjectId)
                    .OrderByDescending(p => p.Version).FirstOrDefault(),
            }).SingleOrDefaultAsync(ct);
        if (item is null || !await access.CanViewOperationalProjectAsync(userId, item.Permit.OperationalProjectId, ct))
            return null;
        var rows = db.PermitExemptions.Where(x => x.PermitChecklistItemId == permitId);
        if (readOnly)
            rows = rows.AsNoTracking().Include(x => x.RequestedByUser).Include(x => x.DecidedByUser).Include(x => x.RevokedByUser);
        var latest = await rows.OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        var grants = await permissions.GetForUserAsync(userId, ct);
        var manage = grants.Contains("permit.checklists.manage");
        var approve = grants.Contains(ApprovePermission);
        var view = grants.Contains(ViewPermission);
        var mayRevoke = view &&
            (manage || (approve && latest?.Status == PermitExemptionStatus.Approved));
        return new(item.Permit, latest, PermitStartGate.GatesStart(item.Permit.IsRequired, item.HasRequired),
            PermitStartGate.IsValid(item.Permit, await DisplaySettings.TodayAsync(db, ct)),
            item.Preparation, manage, approve && view && await access.CanOpenProjectPageAsync(userId, item.Permit.OperationalProjectId, ct),
            mayRevoke, userId, item.OwnerId);
    }

    public async Task<PermitExemptionResponse?> GetAsync(int permitId, int userId, CancellationToken ct = default)
    {
        var state = await LoadAsync(permitId, userId, true, ct);
        if (state is null) return null;
        var row = state.Latest;
        var detail = row is null ? null : new PermitExemptionDetail(row.Id, row.Status.ToString(), row.Reason,
            row.RequestedByUser.FullName ?? row.RequestedByUser.Email, row.RequestedAt,
            row.DecidedByUser?.FullName ?? row.DecidedByUser?.Email, row.DecidedAt, row.DecisionNote,
            row.RevokedByUser?.FullName ?? row.RevokedByUser?.Email, row.RevokedAt, row.RevokeNote);
        return new(detail, state.CanRequest, state.CanApprove, state.CanRevoke, state.GatesStart);
    }

    public async Task<PermitExemptionResponse?> RequestAsync(int permitId, string? reason, int userId, CancellationToken ct = default)
    {
        var state = await LoadAsync(permitId, userId, false, ct);
        if (state is null) return null;
        if (!state.Manage) throw PermitExemptionException.Forbidden();
        state.EnsureNeeded();
        if (state.Open) throw PermitExemptionException.AlreadyOpen();
        var row = new PermitExemption
        {
            PermitChecklistItemId = permitId,
            RequestedByUserId = userId,
            Reason = Note(reason, required: true)!,
        };
        var deciders = await emails.EnsureDecidersAsync(state.Permit.OperationalProjectId, userId, state.OwnerId, ct);
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        db.PermitExemptions.Add(row);
        AddHistory(db, state.Permit, row, "ExemptionRequested", userId);
        try
        {
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        catch (DbUpdateException ex) when (SequentialCodes.IsUniqueViolation(ex) || GlobalExceptionHandler.IsUniqueConstraintViolation(ex))
        {
            throw PermitExemptionException.AlreadyOpen();
        }
        await emails.EnqueueRequestsAsync(row, deciders, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return await GetAsync(permitId, userId, ct);
    }

    public async Task<PermitExemptionResponse?> DecideAsync(int permitId, int exemptionId, bool approve, string? note,
        int userId, CancellationToken ct = default)
    {
        var state = await LoadAsync(permitId, userId, false, ct);
        if (state is null) return null;
        if (!state.Approve) throw PermitExemptionException.Forbidden();
        state.EnsureNotStarted();
        var row = state.Latest;
        if (row is null || row.Id != exemptionId || row.Status != PermitExemptionStatus.Pending)
            throw new PermitExemptionException("PERMIT_EXEMPTION_NOT_PENDING", "Yêu cầu miễn không còn chờ duyệt.");
        if (state.SelfApproval)
            throw new PermitExemptionException("PERMIT_EXEMPTION_SELF_APPROVAL",
                "Người gửi yêu cầu và người phụ trách giấy phép không được duyệt yêu cầu miễn.", StatusCodes.Status403Forbidden);
        state.EnsureNeeded();
        row.DecisionNote = Note(note, required: !approve);
        row.DecidedAt = DateTime.UtcNow;
        row.DecidedByUserId = userId;
        row.Status = approve ? PermitExemptionStatus.Approved : PermitExemptionStatus.Rejected;
        return await SaveAsync(state, row, approve ? "ExemptionApproved" : "ExemptionRejected", ct);
    }

    public async Task<PermitExemptionResponse?> RevokeAsync(int permitId, int exemptionId, string? note,
        int userId, CancellationToken ct = default)
    {
        var state = await LoadAsync(permitId, userId, false, ct);
        if (state is null) return null;
        if (!state.MayRevoke) throw PermitExemptionException.Forbidden();
        state.EnsureNotStarted();
        var row = state.Latest;
        if (row is null || row.Id != exemptionId || !state.Open)
            throw new PermitExemptionException("PERMIT_EXEMPTION_NOT_OPEN", "Yêu cầu miễn đã đóng.");
        var action = row.Status == PermitExemptionStatus.Pending ? "ExemptionWithdrawn" : "ExemptionRevoked";
        row.RevokeNote = Note(note, required: row.Status == PermitExemptionStatus.Approved);
        row.RevokedAt = DateTime.UtcNow;
        row.RevokedByUserId = userId;
        row.Status = PermitExemptionStatus.Revoked;
        // A concurrent start must recheck the gate against the new preparation version.
        if (state.Preparation is { } preparation)
        {
            preparation.UpdatedAt = row.RevokedAt.Value;
            preparation.UpdatedByUserId = userId;
        }
        return await SaveAsync(state, row, action, ct);
    }

    private static string? Note(string? value, bool required)
    {
        if (value?.Length > 1000 || (required && string.IsNullOrWhiteSpace(value)))
            throw PermitExemptionException.InvalidReason();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private async Task<PermitExemptionResponse?> SaveAsync(State state, PermitExemption row, string action, CancellationToken ct)
    {
        AddHistory(db, state.Permit, row, action, state.UserId);
        await emails.EnqueueResultAsync(row, state.UserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(state.Permit.Id, state.UserId, ct);
    }

    internal static void AddHistory(AppDbContext db, PermitChecklistItem permit, PermitExemption row, string action, int userId)
    {
        db.PermitChecklistHistory.Add(new PermitChecklistHistory
        {
            PermitChecklistItemId = permit.Id,
            FromStatus = permit.Status,
            ToStatus = permit.Status,
            Action = action,
            SnapshotJson = JsonSerializer.Serialize(new
            {
                Status = row.Status.ToString(),
                row.Reason,
                row.RequestedByUserId,
                row.RequestedAt,
                row.DecidedByUserId,
                row.DecidedAt,
                row.DecisionNote,
                row.RevokedByUserId,
                row.RevokedAt,
                row.RevokeNote,
            }),
            ChangedByUserId = userId,
        });
    }
}
