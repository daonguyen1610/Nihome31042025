using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public interface IPermitRemovalService
{
    Task<bool> RemoveAsync(int id, string? reason, int actor, CancellationToken ct = default);
}

public sealed class PermitRemovalService(AppDbContext db) : IPermitRemovalService
{
    private const string GatesStart = "LEGAL_PERMIT_REMOVE_BLOCKS_START";
    private const string Started = "LEGAL_PERMIT_REMOVE_STARTED";
    private const string Closed = "LEGAL_PACKAGE_CLOSED";

    private static string? Blocker(PermitChecklistItem permit, DepartmentWorkPackage? package,
        bool hasRequired, bool hasExemption, bool hasTaskEvidence)
    {
        if (PermitStartGate.GatesStart(permit.IsRequired, hasRequired)) return GatesStart;
        if (package is null) return Started;
        if (package.Status is WorkPackageStatus.Completed or WorkPackageStatus.Cancelled) return Closed;
        if (permit.Status != PermitStatus.NotStarted || hasExemption || hasTaskEvidence ||
            !string.IsNullOrWhiteSpace(permit.SubmittedFilePath) || !string.IsNullOrWhiteSpace(permit.IssuedFilePath))
            return Started;
        if (permit.WorkTaskId.HasValue && (permit.WorkTask is not { Status: WorkTaskStatus.Planned or WorkTaskStatus.Cancelled, ProgressPercent: 0 } ||
            permit.WorkTask.WorkPackageId != package.Id))
            return Started;
        return null;
    }

    internal static async Task<HashSet<int>> RemovableIdsAsync(
        AppDbContext db, IReadOnlyList<PermitChecklistItem> permits, CancellationToken ct)
    {
        if (permits.Count == 0) return [];
        var projects = permits.Select(p => p.OperationalProjectId).Distinct().ToList();
        var ids = permits.Select(p => p.Id).ToList();
        var packages = await db.DepartmentWorkPackages.AsNoTracking()
            .Where(p => p.Purpose == WorkPackagePurpose.LegalPermitting &&
                p.OperationalProjectId.HasValue && projects.Contains(p.OperationalProjectId.Value))
            .Select(p => new
            {
                Package = p,
                HasRequired = db.PermitChecklistItems.Any(x => x.OperationalProjectId == p.OperationalProjectId && x.IsRequired),
            }).ToDictionaryAsync(x => x.Package.OperationalProjectId!.Value, ct);
        var exemptions = (await db.PermitExemptions.Where(x => ids.Contains(x.PermitChecklistItemId))
            .Select(x => x.PermitChecklistItemId).Distinct().ToListAsync(ct)).ToHashSet();
        var taskIds = permits.Where(p => p.WorkTaskId.HasValue).Select(p => p.WorkTaskId!.Value).ToList();
        var tasksWithEvidence = (await db.DepartmentWorkTaskAttachments
            .Where(x => taskIds.Contains(x.WorkTaskId) && x.StorageDeletedAt == null)
            .Select(x => x.WorkTaskId).Distinct().ToListAsync(ct)).ToHashSet();
        return permits.Where(p => packages.TryGetValue(p.OperationalProjectId, out var state) &&
            Blocker(p, state.Package, state.HasRequired, exemptions.Contains(p.Id),
                p.WorkTaskId.HasValue && tasksWithEvidence.Contains(p.WorkTaskId.Value)) is null).Select(p => p.Id).ToHashSet();
    }

    public async Task<bool> RemoveAsync(int id, string? reason, int actor, CancellationToken ct = default)
    {
        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 1000)
            throw new LegalActivationException("LEGAL_REASON_REQUIRED", "Nhập lý do từ 1 đến 1.000 ký tự.");

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var permit = await db.PermitChecklistItems.Include(p => p.WorkTask).Include(p => p.History)
            .SingleOrDefaultAsync(p => p.Id == id, ct);
        if (permit is null) return false;
        var package = await db.DepartmentWorkPackages.SingleOrDefaultAsync(p =>
            p.OperationalProjectId == permit.OperationalProjectId && p.Purpose == WorkPackagePurpose.LegalPermitting, ct);
        var hasRequired = await db.PermitChecklistItems.AnyAsync(p =>
            p.OperationalProjectId == permit.OperationalProjectId && p.IsRequired, ct);
        var hasExemption = await db.PermitExemptions.AnyAsync(x => x.PermitChecklistItemId == id, ct);
        var hasTaskEvidence = permit.WorkTaskId.HasValue && await db.DepartmentWorkTaskAttachments
            .AnyAsync(x => x.WorkTaskId == permit.WorkTaskId && x.StorageDeletedAt == null, ct);
        var blocker = Blocker(permit, package, hasRequired, hasExemption, hasTaskEvidence);
        if (blocker == GatesStart)
            throw new LegalActivationException(GatesStart, "Giấy phép này chặn khởi công. Hãy yêu cầu miễn áp dụng.");
        if (blocker == Closed)
            throw new LegalActivationException(Closed, "Nhóm Pháp lý đã hoàn thành hoặc đã hủy.");
        if (blocker is not null || package is null)
            throw new LegalActivationException(Started, "Chỉ bỏ được giấy phép chưa bắt đầu, chưa có tệp hoặc yêu cầu miễn trong nhóm Pháp lý.");

        var now = DateTime.UtcNow;
        List<DepartmentWorkTaskDependency> dependencies = [];
        if (permit.WorkTask is { } task)
        {
            task.Status = WorkTaskStatus.Cancelled;
            task.UpdatedAt = now;
            task.UpdatedByUserId = actor;
            dependencies = await db.DepartmentWorkTaskDependencies
                .Where(d => d.WorkTaskId == task.Id || d.PredecessorTaskId == task.Id).ToListAsync(ct);
            db.DepartmentWorkTaskDependencies.RemoveRange(dependencies);
        }
        package.UpdatedAt = now;
        package.UpdatedByUserId = actor;
        // Copy scalar fields only. Tracked navigations include users and back references.
        var snapshot = JsonSerializer.Serialize(new
        {
            permit = db.Entry(permit).CurrentValues.ToObject(),
            history = permit.History.Select(h => db.Entry(h).CurrentValues.ToObject()),
            dependencies = dependencies.Select(d => new { d.WorkTaskId, d.PredecessorTaskId }),
            reason,
        });
        db.DepartmentWorkPackageHistory.Add(new DepartmentWorkPackageHistory
        {
            WorkPackageId = package.Id,
            EntityType = nameof(PermitChecklistItem),
            EntityId = id,
            Action = "LegalPermitRemoved",
            SnapshotJson = snapshot,
            ChangedAt = now,
            ChangedByUserId = actor,
        });
        db.AuditLogs.Add(new AuditLog
        {
            AuditId = Guid.NewGuid().ToString("N"),
            CreatedAt = now,
            ActorUserId = actor,
            Action = "LegalPermitRemoved",
            ResourceType = nameof(PermitChecklistItem),
            ResourceId = id.ToString(),
            Message = permit.PermitTypeCode,
            OldValueJson = JsonSerializer.Serialize(new
            {
                permit.Id,
                permit.OperationalProjectId,
                WorkPackageId = package.Id,
                permit.WorkTaskId,
                reason,
            }),
        });
        db.PermitChecklistItems.Remove(permit);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }
}
