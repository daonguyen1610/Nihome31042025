using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>A refused archive, restore or purge of a construction record.</summary>
public class RecordArchiveException(string message, string code, int status = StatusCodes.Status400BadRequest, object? parameters = null)
    : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
    public object? Parameters { get; } = parameters;
}

/// <summary>
/// Rules shared by the archive, restore and purge of acceptance, as-built and handover records
/// (005-construction FR-073 to FR-075; 010-platform FR-022, FR-027, FR-028).
/// </summary>
public static class RecordArchiving
{
    public const int MaxBulk = 100;
    private const int MinReason = 3;
    private const int MaxReason = 500;

    public const string ReasonCode = "RECORD_ARCHIVE_REASON_INVALID";
    public const string AlreadyArchivedCode = "RECORD_ALREADY_ARCHIVED";
    public const string NotArchivedCode = "RECORD_NOT_ARCHIVED";
    public const string ArchivedCode = "RECORD_ARCHIVED";
    public const string RestoreExpiredCode = "RECORD_RESTORE_EXPIRED";
    public const string LockedCode = "RECORD_ARCHIVE_NEEDS_APPROVE";
    public const string GateEvidenceCode = "RECORD_IS_GATE_EVIDENCE";
    public const string PlanChangedCode = "RECORD_DELETION_PLAN_CHANGED";
    public const string PurgeBlockedCode = "RECORD_PURGE_BLOCKED";
    public const string SiteBlockedCode = "RECORD_SITE_ARCHIVE_BLOCKED";
    public const string PredecessorCode = "RECORD_SITE_PREDECESSOR_ARCHIVED";
    public const string BulkConflictCode = "RECORD_ARCHIVE_CONFLICT";

    public static bool ReservesResourceBoq(ConstructionReviewStatus status) =>
        status is ConstructionReviewStatus.PendingCmReview or ConstructionReviewStatus.PendingResourceSiteCheck
            or ConstructionReviewStatus.PendingResourceApproval or ConstructionReviewStatus.CmApproved
            or ConstructionReviewStatus.ResourceApproved or ConstructionReviewStatus.MaterialRequestSubmitted;

    public static bool ReservesQsBoq(ConstructionReviewStatus status) =>
        status is ConstructionReviewStatus.PendingCmReview or ConstructionReviewStatus.PendingQsPmApproval
            or ConstructionReviewStatus.CmApproved;

    public static RecordArchiveException SiteBlocked(List<string> records) =>
        new($"Hồ sơ liên quan: {string.Join(", ", records)}.", SiteBlockedCode,
            StatusCodes.Status409Conflict, new { records = string.Join(", ", records) });

    public static RecordArchiveException QsBatchArchived(string batchCode) =>
        new($"Đợt QS {batchCode} đã lưu trữ. Khôi phục đợt QS trước.", "RECORD_QS_BATCH_ARCHIVED",
            StatusCodes.Status409Conflict, new { records = batchCode });

    public static RecordArchiveException QsBatchDispatched(string batchCode) =>
        new($"Đợt QS {batchCode} đã ghi nhận gửi chủ đầu tư nên không lưu trữ được. Lập đợt điều chỉnh hoặc đảo để sửa.",
            "RECORD_QS_BATCH_DISPATCHED", StatusCodes.Status409Conflict, new { records = batchCode });

    public static string RequireReason(string? reason)
    {
        var text = reason?.Trim() ?? string.Empty;
        return text.Length is >= MinReason and <= MaxReason
            ? text
            : throw new RecordArchiveException($"Ghi lý do lưu trữ, từ {MinReason} đến {MaxReason} ký tự.", ReasonCode);
    }

    /// <summary>The archive time and the last moment the record may still be restored (ADMIN setting).</summary>
    public static async Task<(DateTime ArchivedAt, DateTime RestoreUntil)> WindowAsync(AppDbContext db, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return (now, now.AddDays(await SiteSettingsService.GetArchiveRetentionDaysAsync(db, ct)));
    }

    /// <summary>What one kind of record adds to archiving and restoring.</summary>
    internal interface IArchiveRules<in T> where T : class, IArchivableRecord
    {
        /// <summary>The review permission also needed to archive or restore this row, or null.</summary>
        string? ApprovalPermission(T row);
        string StatusOf(T row);
        /// <summary>Checks that hold for both moves.</summary>
        Task EnsureMovableAsync(T row, CancellationToken ct);
        Task EnsureArchivableAsync(T row, int userId, CancellationToken ct);
        Task EnsureRestorableAsync(T row, CancellationToken ct);
    }

    /// <summary>
    /// Archives the row when a reason is given, restores it otherwise, in one serializable transaction.
    /// <paramref name="load"/> takes any lock and applies the caller's data scope; false means not found.
    /// </summary>
    internal static async Task<bool> MoveAsync<T>(
        AppDbContext db, IPermissionService permissions, Func<Task<T?>> load, IArchiveRules<T> rules,
        int userId, string? reason, Action<T, object, object>? log, CancellationToken ct,
        Action<T, object, object>? beforeSave = null)
        where T : class, IArchivableRecord
    {
        await using var tx = await BeginSerializableAsync(db, ct);
        var row = await load();
        if (row is null) return false;
        try
        {
            if (reason is null) EnsureRestorable(row.ArchivedAt, row.RestoreUntil);
            else EnsureNotYetArchived(row.ArchivedAt);

            var approval = rules.ApprovalPermission(row);
            if (approval is not null) EnsureApprover(true, await permissions.HasAsync(userId, approval, ct));
            await rules.EnsureMovableAsync(row, ct);

            var before = Snapshot(row, rules.StatusOf(row), userId);
            if (reason is not null)
            {
                await rules.EnsureArchivableAsync(row, userId, ct);
                if (row is Customer)
                {
                    row.ArchivedAt = DateTime.UtcNow;
                    row.RestoreUntil = null;
                }
                else
                {
                    var window = await WindowAsync(db, ct);
                    row.ArchivedAt = window.ArchivedAt;
                    row.RestoreUntil = window.RestoreUntil;
                }
                row.ArchivedByUserId = userId;
                row.ArchiveReason = reason;
            }
            else
            {
                await rules.EnsureRestorableAsync(row, ct);
                row.ArchivedAt = null;
                row.RestoreUntil = null;
                row.ArchivedByUserId = null;
                row.ArchiveReason = null;
            }

            var after = Snapshot(row, rules.StatusOf(row), userId);
            beforeSave?.Invoke(row, before, after);
            using (db.AllowArchivedChanges()) await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            log?.Invoke(row, before, after);
            return true;
        }
        finally
        {
            db.Entry(row).State = EntityState.Detached;
        }
    }

    internal static object Snapshot(IArchivableRecord row, string status, int userId) =>
        new { Status = status, row.ArchivedAt, row.ArchivedByUserId, row.ArchiveReason, row.RestoreUntil, UserId = userId };

    /// <summary>
    /// What the archive holds about a record about to be purged, for its completion audit (010 FR-027).
    /// Null for a resource that has no archive.
    /// </summary>
    internal static async Task<string?> PurgeSnapshotAsync(
        AppDbContext db, string resourceType, string resourceId, string requestedBy, CancellationToken ct)
    {
        var type = db.Model.GetEntityTypes().Select(entity => entity.ClrType)
            .FirstOrDefault(clr => clr.Name == resourceType && clr.IsAssignableTo(typeof(IReadOnlyWhenArchived)));
        if (type is null || !int.TryParse(resourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || await db.FindAsync(type, [id], ct) is not IReadOnlyWhenArchived row) return null;
        db.Entry(row).State = EntityState.Detached;
        _ = int.TryParse(requestedBy, NumberStyles.None, CultureInfo.InvariantCulture, out var userId);
        return SensitiveDataMasker.Serialize(Snapshot(row, row.ArchiveStatus, userId));
    }

    /// <summary>An archived record is read only until it is restored.</summary>
    public static void EnsureActive(DateTime? archivedAt)
    {
        if (archivedAt is not null)
            throw new RecordArchiveException("Hồ sơ đã được lưu trữ. Hãy khôi phục trước khi thay đổi.",
                ArchivedCode, StatusCodes.Status409Conflict);
    }

    public static void EnsureNotYetArchived(DateTime? archivedAt)
    {
        if (archivedAt is not null)
            throw new RecordArchiveException("Hồ sơ này đã được lưu trữ.",
                AlreadyArchivedCode, StatusCodes.Status409Conflict);
    }

    public static void EnsureRestorable(DateTime? archivedAt, DateTime? restoreUntil)
    {
        if (archivedAt is null)
            throw new RecordArchiveException("Hồ sơ này không nằm trong lưu trữ.", NotArchivedCode);
        if (restoreUntil <= DateTime.UtcNow)
            throw new RecordArchiveException("Đã hết thời hạn khôi phục hồ sơ này.",
                RestoreExpiredCode, StatusCodes.Status409Conflict);
    }

    public static void EnsureApprover(bool locked, bool canApprove)
    {
        if (locked && !canApprove)
            throw new RecordArchiveException(
                "Bạn cần thêm quyền duyệt hoặc xác nhận loại hồ sơ này.",
                LockedCode, StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// Approved evidence stays while the project is handed over, or while gate 6 or 7 is pending or approved.
    /// Call inside a serializable transaction: gate submission is serializable too.
    /// </summary>
    public static async Task EnsureNotGateEvidenceAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        if (await HoldsGateEvidenceAsync(db, projectId, ct))
            throw new RecordArchiveException(
                "Hồ sơ đang là bằng chứng bàn giao hoặc đóng dự án (cổng 6, cổng 7) nên không lưu trữ, hủy hay mở lại được.",
                GateEvidenceCode, StatusCodes.Status409Conflict);
    }

    public static async Task<bool> HoldsGateEvidenceAsync(AppDbContext db, int projectId, CancellationToken ct) =>
        await db.HandoverRecords.AnyAsync(x => x.OperationalProjectId == projectId &&
            x.ArchivedAt == null && x.Status == HandoverStatus.HandedOver, ct)
        || await db.ProjectClosureGates.AnyAsync(x => x.OperationalProjectId == projectId &&
            x.Status != ProjectClosureGateStatus.Rejected, ct);

    /// <summary>
    /// Cancelling or reopening approved evidence needs what archiving it needs, or the archive rule is bypassed.
    /// Call inside a serializable transaction.
    /// </summary>
    public static async Task EnsureEvidenceMayLeaveApprovedAsync(
        AppDbContext db, int projectId, bool canApprove, CancellationToken ct)
    {
        EnsureApprover(true, canApprove);
        await EnsureNotGateEvidenceAsync(db, projectId, ct);
    }

    /// <summary>Only an archived record can be purged.</summary>
    public static void EnsureArchived(DateTime? archivedAt)
    {
        if (archivedAt is null)
            throw new RecordArchiveException("Chỉ xoá vĩnh viễn được hồ sơ đã lưu trữ. Hãy lưu trữ trước.",
                NotArchivedCode);
    }

    /// <summary>A restore and a new archive make an open deletion preview stale.</summary>
    public static DeletionImpactResponse Stamp(DeletionImpactResponse impact, DateTime? archivedAt, string status)
    {
        impact.PlanToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{impact.PlanToken}:{archivedAt?.Ticks}:{status}"))).ToLowerInvariant();
        return impact;
    }

    public static void EnsureConfirmed(DeletionImpactResponse impact, string? planToken, string? confirmation,
        int blockedStatusCode = StatusCodes.Status409Conflict)
    {
        if (!string.Equals(planToken?.Trim(), impact.PlanToken, StringComparison.Ordinal))
            throw new RecordArchiveException(
                "Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.",
                PlanChangedCode, StatusCodes.Status409Conflict);
        if (!impact.CanDelete)
            throw new RecordArchiveException(
                "Còn tệp đang đồng bộ hoặc hồ sơ liên kết nên chưa xoá được.",
                PurgeBlockedCode, blockedStatusCode);
        if (!string.Equals(confirmation, impact.RequiredConfirmation, StringComparison.Ordinal))
            throw new RecordArchiveException(
                $"Mã xác nhận không đúng. Vui lòng nhập chính xác '{impact.RequiredConfirmation}'.",
                "RECORD_CONFIRMATION_MISMATCH");
    }

    /// <summary>An active task never depends on an archived one, on restore or when a cancelled task is reopened.</summary>
    public static async Task EnsurePredecessorsActiveAsync(AppDbContext db, int taskId, CancellationToken ct)
    {
        var missing = await db.ConstructionTaskDependencies
            .Where(x => x.TaskId == taskId && x.PredecessorTask.ArchivedAt != null)
            .Select(x => x.PredecessorTask.TaskCode).ToListAsync(ct);
        if (missing.Count != 0)
            throw new RecordArchiveException("Khôi phục công việc trước.", PredecessorCode,
                StatusCodes.Status409Conflict, new { records = string.Join(", ", missing) });
    }

    /// <summary>A restored link to a dropped WBS item would block the next publication.</summary>
    public static async Task EnsureScheduleItemPublishedAsync(
        AppDbContext db, ISiteArchivableRecord row, CancellationToken ct)
    {
        if (row is not IScheduleLinkedRecord { LinkedNodeId: Guid node }) return;
        var published = await db.ProjectScheduleRevisions
            .Where(x => x.OperationalProjectId == row.OperationalProjectId &&
                x.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(x => x.Version).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (published is int revision &&
            !await db.ProjectScheduleItems.AnyAsync(x => x.RevisionId == revision && x.NodeId == node, ct))
            throw new RecordArchiveException("Hạng mục WBS đã gỡ khỏi tiến độ.", "RECORD_RESTORE_WBS_REMOVED",
                StatusCodes.Status409Conflict);
    }

    public static Task<IDbContextTransaction?> BeginSerializableAsync(AppDbContext db, CancellationToken ct) =>
        db.Database.IsRelational()
            ? BeginAsync(db, ct)
            : Task.FromResult<IDbContextTransaction?>(null);

    private static async Task<IDbContextTransaction?> BeginAsync(AppDbContext db, CancellationToken ct) =>
        await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
}
