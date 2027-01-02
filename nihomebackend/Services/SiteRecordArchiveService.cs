using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.GoogleDrive;
using static NihomeBackend.Services.DeletionImpactPlanner;

namespace NihomeBackend.Services;

public interface ISiteRecordArchiveService
{
    Task<bool> ArchiveAsync<T>(int? projectId, int id, int userId, string reason, CancellationToken ct)
        where T : class, ISiteArchivableRecord;
    Task<bool> RestoreAsync<T>(int? projectId, int id, int userId, CancellationToken ct)
        where T : class, ISiteArchivableRecord;
    Task<DeletionImpactResponse?> ImpactAsync<T>(int? projectId, int id, CancellationToken ct)
        where T : class, ISiteArchivableRecord;
    Task<bool> PurgeAsync<T>(int? projectId, int id, int userId, ConfirmDeletionRequest request, CancellationToken ct)
        where T : class, ISiteArchivableRecord;
    Task<BulkArchiveRecordsResponse> BulkArchiveAsync<T>(int userId, BulkArchiveRecordsRequest request, CancellationToken ct)
        where T : class, ISiteArchivableRecord;
}

internal sealed class SiteRecordArchiveService(
    AppDbContext db, IPermissionService permissions, IAuditLogger audit,
    IEnumerable<ISiteArchivePolicy> policies, ILockedRecordPdfService? lockedPdfs = null,
    IGoogleDriveSettingsStore? driveSettings = null) : ISiteRecordArchiveService
{
    private ISiteArchivePolicy PolicyFor(ISiteArchivableRecord row) => PolicyFor(row.GetType());
    private ISiteArchivePolicy PolicyFor(Type type) => policies.Single(x => x.RecordType == type);

    public Task<bool> ArchiveAsync<T>(int? projectId, int id, int userId, string reason, CancellationToken ct)
        where T : class, ISiteArchivableRecord =>
        MoveAsync<T>(projectId, id, userId, RecordArchiving.RequireReason(reason), ct);

    public Task<bool> RestoreAsync<T>(int? projectId, int id, int userId, CancellationToken ct)
        where T : class, ISiteArchivableRecord =>
        MoveAsync<T>(projectId, id, userId, null, ct);

    private Task<bool> MoveAsync<T>(int? projectId, int id, int userId, string? reason, CancellationToken ct)
        where T : class, ISiteArchivableRecord
    {
        var policy = PolicyFor(typeof(T));
        return RecordArchiving.MoveAsync(db, permissions, async () =>
            {
                if (projectId is int lockedProjectId) await policy.LockAsync(lockedProjectId, ct);
                return await LoadAsync<T>(projectId, id, ct);
            }, new SiteRules<T>(db, policy), userId, reason,
            (row, before, after) => Log(row, reason is null ? "restore" : "archive", before, after), ct);
    }

    private sealed class SiteRules<T>(AppDbContext db, ISiteArchivePolicy policy)
        : RecordArchiving.IArchiveRules<T> where T : class, ISiteArchivableRecord
    {
        public string? ApprovalPermission(T row) => policy.ApprovalPermission(row);
        public string StatusOf(T row) => policy.Identity(row).Status;

        public Task EnsureMovableAsync(T row, CancellationToken ct) => policy.IsGateEvidence(row)
            ? RecordArchiving.EnsureNotGateEvidenceAsync(db, row.OperationalProjectId, ct)
            : Task.CompletedTask;

        public async Task EnsureArchivableAsync(T row, int userId, CancellationToken ct)
        {
            var blockers = await policy.ArchiveBlockersAsync(row, ct);
            if (blockers.Count != 0) throw RecordArchiving.SiteBlocked(blockers);
        }

        public async Task EnsureRestorableAsync(T row, CancellationToken ct)
        {
            await RecordArchiving.EnsureScheduleItemPublishedAsync(db, row, ct);
            await policy.EnsureRestorableAsync(row, ct);
        }
    }

    public async Task<BulkArchiveRecordsResponse> BulkArchiveAsync<T>(
        int userId, BulkArchiveRecordsRequest request, CancellationToken ct) where T : class, ISiteArchivableRecord
    {
        var ids = request.Ids.Distinct().ToList();
        var reason = RecordArchiving.RequireReason(request.Reason);
        if (ids.Count is 0 or > RecordArchiving.MaxBulk)
            throw new RecordArchiveException("Chọn từ 1 đến 100 hồ sơ.", "RECORD_ARCHIVE_BULK_LIMIT");
        var response = new BulkArchiveRecordsResponse { Requested = ids.Count };
        // A predecessor is refused while its successor is active, so refused ids are retried while a pass moves something.
        // Lists sort by planned start, so walking backwards takes successors first and a chain needs one pass.
        var pending = Enumerable.Reverse(ids).ToList();
        while (pending.Count != 0)
        {
            var blocked = new List<BulkArchiveRecordFailure>();
            var archivedBefore = response.ArchivedIds.Count;
            foreach (var id in pending)
            {
                try
                {
                    if (await ArchiveAsync<T>(null, id, userId, reason, ct)) response.ArchivedIds.Add(id);
                    else response.Failures.Add(new() { Id = id, Code = "RECORD_NOT_FOUND" });
                }
                catch (RecordArchiveException ex)
                {
                    var failure = new BulkArchiveRecordFailure { Id = id, Code = ex.Code, Message = ex.Message, Parameters = ex.Parameters };
                    (ex.Code == RecordArchiving.SiteBlockedCode ? blocked : response.Failures).Add(failure);
                }
                catch (Exception ex) when (ex is DbUpdateConcurrencyException || SqlErrors.IsDeadlock(ex))
                {
                    response.Failures.Add(new() { Id = id, Code = RecordArchiving.BulkConflictCode });
                }
            }
            if (response.ArchivedIds.Count == archivedBefore)
            {
                response.Failures.AddRange(blocked);
                break;
            }
            pending = blocked.Select(x => x.Id).ToList();
        }
        return response;
    }

    public async Task<DeletionImpactResponse?> ImpactAsync<T>(int? projectId, int id, CancellationToken ct)
        where T : class, ISiteArchivableRecord
    {
        var row = await db.Set<T>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && (!projectId.HasValue || x.OperationalProjectId == projectId), ct);
        return row is null ? null : await ImpactAsync(row, ct);
    }

    public async Task<bool> PurgeAsync<T>(int? projectId, int id, int userId, ConfirmDeletionRequest request, CancellationToken ct)
        where T : class, ISiteArchivableRecord
    {
        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        var row = await LoadAsync<T>(projectId, id, ct);
        if (row is null) return false;
        RecordArchiving.EnsureConfirmed(await ImpactAsync(row, ct), request.PlanToken, request.Confirmation);
        var before = Snapshot(row, userId);
        var deletePdfs = lockedPdfs is null
            ? null
            : await lockedPdfs.StageDeleteAsync(row.GetType().Name, row.Id, userId, ct);
        await PolicyFor(row).UnlinkAsync(row, ct);
        foreach (var document in await SourceDocuments(row).ToListAsync(ct))
        {
            document.SourceEntityType = null;
            document.SourceRecordId = null;
        }
        db.EntityTranslations.RemoveRange(await Translations(row).ToListAsync(ct));
        if (row is ConstructionResourceRequest resource)
            db.ConstructionResourceRequestLines.RemoveRange(await db.ConstructionResourceRequestLines
                .Where(x => x.ConstructionResourceRequestId == resource.Id).ToListAsync(ct));
        db.Remove(row);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        deletePdfs?.Invoke();
        Log(row, "purge", before, null);
        return true;
    }

    private Task<T?> LoadAsync<T>(int? projectId, int id, CancellationToken ct) where T : class, ISiteArchivableRecord =>
        db.Set<T>().SingleOrDefaultAsync(x => x.Id == id && (!projectId.HasValue || x.OperationalProjectId == projectId), ct);

    private async Task<DeletionImpactResponse> ImpactAsync(ISiteArchivableRecord row, CancellationToken ct)
    {
        RecordArchiving.EnsureArchived(row.ArchivedAt);
        var policy = PolicyFor(row);
        var items = new List<PlanItem>();
        await AddAsync(items, "design.translations", DeletionImpactActions.Delete, Translations(row), x => x.Id, x => x.FieldName, ct);
        await AddAsync(items, "construction.siteArchive.documents", DeletionImpactActions.Unlink, SourceDocuments(row),
            x => x.Id, x => x.OriginalFileName, ct);
        await DeletionImpactPlanner.AddLockedPdfsAsync(items, db, row.GetType().Name, row.Id, driveSettings, ct);
        await policy.AddImpactAsync(row, items, ct);

        var (code, status) = policy.Identity(row);
        var version = row is IConcurrencyTracked tracked ? CrmConcurrency.Encode(tracked.RowVersion) : "";
        return RecordArchiving.Stamp(Build(row.GetType().Name, row.Id, code, code, items), row.ArchivedAt, $"{status}:{version}");
    }

    private IQueryable<ProjectDocument> SourceDocuments(ISiteArchivableRecord row) =>
        db.ProjectDocuments.Where(x => x.SourceEntityType == row.GetType().Name && x.SourceRecordId == row.Id &&
            x.SourceSlot != LockedRecordPdfs.Slot);

    private IQueryable<EntityTranslation> Translations(ISiteArchivableRecord row) =>
        db.EntityTranslations.Where(x => x.EntityType == row.GetType().Name && x.EntityId == row.Id);

    private object Snapshot(ISiteArchivableRecord row, int userId) =>
        RecordArchiving.Snapshot(row, PolicyFor(row).Identity(row).Status, userId);

    private void Log(ISiteArchivableRecord row, string action, object before, object? after) =>
        audit.Log(new AuditEvent
        {
            Action = $"construction.site-record.{action}",
            ResourceType = row.GetType().Name,
            ResourceId = row.Id.ToString(),
            Message = $"{PolicyFor(row).Identity(row).Code}: {action}.",
            OldValue = before,
            NewValue = after,
        });
}
