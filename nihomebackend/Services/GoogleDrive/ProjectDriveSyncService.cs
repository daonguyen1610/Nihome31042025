using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services.GoogleDrive;

public interface IProjectDriveSyncProcessor
{
    Task<bool> ProcessNextProjectRenameAsync(CancellationToken ct = default);
    Task<bool> ProcessNextOutboundAsync(CancellationToken ct = default);
    Task ReconcileProjectAsync(int projectId, CancellationToken ct = default);
    Task ReconcileBoundProjectsAsync(CancellationToken ct = default);
    /// <summary>Checks the Drive files that are due again; returns how many were checked.</summary>
    Task<int> VerifyDriveFilesAsync(CancellationToken ct = default);
    /// <summary>Checks one document now. Returns false when Drive cannot be asked, leaving its status alone.</summary>
    Task<bool> VerifyDocumentAsync(long documentId, CancellationToken ct = default);
    Task<int> InitializeProjectFoldersAsync(int afterProjectId, CancellationToken ct = default);
}

public sealed partial class ProjectDriveSyncProcessor(
    AppDbContext db,
    IProjectDocumentStorageService storage,
    IGoogleDriveAdapter drive,
    IProjectDriveFolderService folderService,
    IGoogleDriveSettingsStore settingsStore,
    IProjectDriveClaimLease claimLease,
    IAuditLogger audit,
    INotificationService notifications,
    ILogger<ProjectDriveSyncProcessor> logger,
    IProjectDriveAccessSync? accessSync = null) : IProjectDriveSyncProcessor
{
    private static readonly TimeSpan ReconciliationLease = TimeSpan.FromMinutes(5);
    private const string StoppedSyncTitle = "Google Drive đã ngừng đồng bộ";
    private const string NativeMimePrefix = "application/vnd.google-apps.";
    private const string UnsupportedNativeReason = "Tệp Google Workspace gốc chưa hỗ trợ tải xuống; có thể mở bằng liên kết Google Drive.";
    private string currentInstanceId = string.Empty;

    public async Task<int> InitializeProjectFoldersAsync(int afterProjectId, CancellationToken ct = default)
    {
        var options = await settingsStore.GetRuntimeAsync(ct);
        if (!options.Enabled) return afterProjectId;
        var categoryCount = Enum.GetValues<ProjectDocumentCategory>().Length - 1; // all but Unclassified
        // Every project has its PJ code from creation, so a missing category binding is the
        // durable intent to build its folder tree; no remote call runs inside project creation.
        var projects = await db.OperationalProjects.AsNoTracking()
            .Where(project => project.Id > afterProjectId &&
                db.ProjectDriveFolders.Count(folder => folder.OperationalProjectId == project.Id) < categoryCount &&
                !db.HardDeleteOperations.Any(operation => operation.ResourceType == EntityTypes.OperationalProject &&
                    operation.ResourceId == project.Id.ToString() && operation.Status != HardDeleteOperationStatus.Completed &&
                    operation.Status != HardDeleteOperationStatus.Cancelled))
            .OrderBy(project => project.Id).Take(5).ToListAsync(ct);
        if (projects.Count == 0) return 0;
        if (!await HasWritableConnectionAsync(ct)) return afterProjectId;
        foreach (var project in projects)
        {
            try
            {
                await folderService.EnsureTreeAsync(project, project.CreatedByUserId, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Drive folders for project {ProjectId} remain pending and will retry", project.Id);
            }
        }
        // Rotate past failures as well, so an inaccessible project cannot starve
        // later handoffs. Missing bindings remain eligible on the next pass.
        return projects[^1].Id;
    }

    public async Task<bool> ProcessNextProjectRenameAsync(CancellationToken ct = default)
    {
        var options = await settingsStore.GetRuntimeAsync(ct);
        currentInstanceId = options.InstanceId;
        if (!options.Enabled) return false;
        var now = DateTime.UtcNow;
        var candidate = await db.OperationalProjectCodeChanges
            .Where(item =>
                (item.DriveRenameStatus == ProjectDriveRenameStatus.Pending ||
                 item.DriveRenameStatus == ProjectDriveRenameStatus.Failed ||
                 item.DriveRenameStatus == ProjectDriveRenameStatus.Processing) &&
                (!item.NextDriveRenameAttemptAt.HasValue || item.NextDriveRenameAttemptAt <= now))
            .OrderBy(item => item.ChangedAt).ThenBy(item => item.Id)
            .FirstOrDefaultAsync(ct);
        if (candidate is null || !await HasWritableConnectionAsync(ct)) return false;

        candidate.DriveRenameStatus = ProjectDriveRenameStatus.Processing;
        candidate.DriveRenameAttemptCount++;
        candidate.DriveRenameError = null;
        candidate.NextDriveRenameAttemptAt = now.AddMinutes(5);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(candidate).State = EntityState.Detached;
            return false;
        }

        var claimedAttempt = candidate.DriveRenameAttemptCount;
        await using var renameTransaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct) : null;
        if (db.Database.IsSqlServer())
        {
            var resource = $"project-drive-rename-{candidate.OperationalProjectId}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource={resource},
                    @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000;
                IF @result < 0 THROW 51000, 'Project Drive rename is already running.', 1;
                """, ct);
        }
        var change = await db.OperationalProjectCodeChanges
            .Include(item => item.OperationalProject)
            .SingleAsync(item => item.Id == candidate.Id, ct);
        await db.Entry(change).ReloadAsync(ct);
        if (change.DriveRenameStatus != ProjectDriveRenameStatus.Processing ||
            change.DriveRenameAttemptCount != claimedAttempt) return true;
        try
        {
            // A retry for an older code must not rename the current folder
            // back after a more recent change has already been synchronized.
            var currentCode = await db.OperationalProjects.AsNoTracking()
                .Where(item => item.Id == change.OperationalProjectId)
                .Select(item => item.Code).SingleAsync(ct);
            if (!string.Equals(currentCode, change.NewCode, StringComparison.Ordinal))
            {
                change.DriveRenameStatus = ProjectDriveRenameStatus.NotRequired;
                change.NextDriveRenameAttemptAt = null;
                await db.SaveChangesAsync(ct);
                if (renameTransaction is not null) await renameTransaction.CommitAsync(ct);
                return true;
            }
            var folderId = await FindProjectRootFolderIdAsync(change.OperationalProjectId, ct);
            if (folderId is null)
            {
                change.DriveRenameStatus = ProjectDriveRenameStatus.NotRequired;
            }
            else
            {
                var desiredName = ProjectDriveFolderService.SafeFolderName(
                    $"{change.NewCode}_{change.OperationalProject.Name}");
                await drive.UpdateFileNameAsync(folderId, desiredName, ct);
                change.DriveRenameStatus = ProjectDriveRenameStatus.Succeeded;
                change.DriveRenamedAt = DateTime.UtcNow;
            }
            change.NextDriveRenameAttemptAt = null;
            await db.SaveChangesAsync(ct);
            audit.Log(new AuditEvent
            {
                Action = "project-drive.folder-rename",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = change.OperationalProjectId.ToString(),
                Message = $"Project Drive folder renamed for code {change.NewCode}.",
            });
        }
        catch (Exception exception)
        {
            change.DriveRenameStatus = ProjectDriveRenameStatus.Failed;
            change.DriveRenameError = exception.Message.Length <= 1000
                ? exception.Message
                : exception.Message[..1000];
            change.NextDriveRenameAttemptAt = DateTime.UtcNow.Add(
                change.DriveRenameAttemptCount <= 1 ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(5));
            await db.SaveChangesAsync(ct);
            logger.LogWarning(exception,
                "Project Drive rename {CodeChangeId} failed and will be retried", change.Id);
        }
        if (renameTransaction is not null) await renameTransaction.CommitAsync(ct);
        return true;
    }

    private async Task<string?> FindProjectRootFolderIdAsync(int projectId, CancellationToken ct)
    {
        var currentId = await db.ProjectDriveFolders.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .OrderBy(item => item.Id)
            .Select(item => item.DriveFolderId)
            .FirstOrDefaultAsync(ct);
        for (var depth = 0; currentId is not null && depth < 12; depth++)
        {
            var metadata = await drive.GetMetadataAsync(currentId, ct);
            if (metadata is null || metadata.IsTrashed)
                throw new InvalidOperationException("Không tìm thấy thư mục Google Drive đã liên kết của Dự án.");
            if (metadata.AppProperties.TryGetValue("niconFolderKind", out var kind) && kind == "project" &&
                metadata.AppProperties.TryGetValue("niconProjectId", out var remoteProjectId) &&
                remoteProjectId == projectId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                return metadata.Id;
            currentId = metadata.Parents?.FirstOrDefault();
        }
        throw new InvalidOperationException("Không xác định được thư mục gốc Google Drive của Dự án từ binding hiện tại.");
    }

    public async Task<bool> ProcessNextOutboundAsync(CancellationToken ct = default)
    {
        var options = await settingsStore.GetRuntimeAsync(ct);
        currentInstanceId = options.InstanceId;
        if (!options.Enabled) return false;
        var localReplica = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.SourceType == ProjectDocumentSourceType.ManualUpload &&
                item.Origin == ProjectDocumentOrigin.Nicon && item.SyncStatus == ProjectDocumentSyncStatus.Synced &&
                item.LocalPath != "" && item.DriveFileId != null &&
                (!item.NextSyncAttemptAt.HasValue || item.NextSyncAttemptAt <= DateTime.UtcNow))
            .OrderBy(item => item.Id).FirstOrDefaultAsync(ct);
        if (localReplica is not null && await HasWritableConnectionAsync(ct))
        {
            try
            {
                var remote = await drive.GetMetadataAsync(localReplica.DriveFileId!, ct);
                if (remote is null || remote.IsTrashed)
                {
                    await KeepServerCopyOfLostReplicaAsync(localReplica.Id, remote is null ? "notFound" : "trashed", ct);
                    return true;
                }
                await VerifyRemoteContentAsync(localReplica, localReplica.DriveFileId!, ct);
                await PurgeLocalReplicaAsync(localReplica, ct);
                return true;
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Local replica cleanup deferred for document {DocumentId}", localReplica.Id);
                await db.ProjectDocuments.Where(item => item.Id == localReplica.Id &&
                    item.Generation == localReplica.Generation && item.SyncStatus == ProjectDocumentSyncStatus.Synced)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(item => item.NextSyncAttemptAt, DateTime.UtcNow.AddMinutes(5))
                        .SetProperty(item => item.SyncError, "operationalProjects.documents.cleanupDeferred"), ct);
            }
        }
        var now = DateTime.UtcNow;
        var candidates = await NotUnderSurveyPurge(db.ProjectDocuments.AsNoTracking()).Where(IsDueForClaim(now))
            .OrderBy(document => document.NextSyncAttemptAt ?? document.CreatedAt)
            .ThenBy(document => document.Id)
            .Select(document => new { document.Id, document.DesiredOperation })
            .Take(10).ToListAsync(ct);
        if (candidates.Count == 0) return false;
        var requiresDrive = candidates.Any(candidate =>
            candidate.DesiredOperation != ProjectDocumentDesiredOperation.Delete ||
            options.DeleteDriveFilesOnWebDelete);
        var driveAvailable = !requiresDrive || await HasWritableConnectionAsync(ct);
        foreach (var candidate in candidates)
        {
            var candidateRequiresDrive = candidate.DesiredOperation != ProjectDocumentDesiredOperation.Delete ||
                options.DeleteDriveFilesOnWebDelete;
            if (candidateRequiresDrive && !driveAvailable) continue;
            var token = Guid.NewGuid();
            await using var claimTransaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;
            var generation = await TryClaimAsync(candidate.Id, token, now, ct);
            if (!generation.HasValue) continue;
            await PropagateSurveyClaimAsync(candidate.Id, now, ct);
            if (claimTransaction is not null) await claimTransaction.CommitAsync(ct);
            await ProcessClaimAsync(
                candidate.Id, token, generation.Value, options.DeleteDriveFilesOnWebDelete, ct);
            return true;
        }
        return false;
    }

    private async Task<bool> HasWritableConnectionAsync(CancellationToken ct)
    {
        try
        {
            var connection = await drive.CheckConnectionAsync(ct);
            if (connection.IsWritableRoot) return true;
            logger.LogWarning(
                "Project Drive synchronization paused because the configured root is not writable");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Project Drive synchronization paused because connection validation failed");
            if (GoogleDriveFailure.Classify(exception) == GoogleDriveFailureKind.Transient) return false;
        }
        await NotifyAdminsOfStoppedSyncAsync(ct);
        return false;
    }

    public async Task ReconcileBoundProjectsAsync(CancellationToken ct = default)
    {
        var options = await settingsStore.GetRuntimeAsync(ct);
        currentInstanceId = options.InstanceId;
        if (!options.Enabled) return;
        var now = DateTime.UtcNow;
        // Lease acquisition/release touches UpdatedAt even when remote I/O fails.
        // Oldest-touch ordering rotates failed folders behind waiting work.
        var folders = await db.ProjectDriveFolders
            .Where(folder => (!folder.LastReconciledAt.HasValue || folder.LastReconciledAt < now.AddMinutes(-1)) &&
                (!folder.ReconciliationClaimToken.HasValue ||
                 !folder.ReconciliationClaimExpiresAt.HasValue || folder.ReconciliationClaimExpiresAt <= now))
            .OrderBy(folder => folder.UpdatedAt).ThenBy(folder => folder.Id)
            .Take(10).ToListAsync(ct);
        foreach (var folder in folders)
            await ReconcileFolderWithLeaseAsync(folder, options.DeleteWebRecordsOnDriveDelete, ct);
    }

    public async Task ReconcileProjectAsync(int projectId, CancellationToken ct = default)
    {
        var options = await settingsStore.GetRuntimeAsync(ct);
        currentInstanceId = options.InstanceId;
        if (!options.Enabled) return;
        var folders = await db.ProjectDriveFolders.Where(folder => folder.OperationalProjectId == projectId)
            .OrderBy(folder => folder.Category).ThenBy(folder => folder.Id).ToListAsync(ct);
        foreach (var folder in folders)
            await ReconcileFolderWithLeaseAsync(folder, options.DeleteWebRecordsOnDriveDelete, ct);
    }

    private async Task ReconcileFolderWithLeaseAsync(
        ProjectDriveFolder folder,
        bool deleteWebRecordsOnDriveDelete,
        CancellationToken ct)
    {
        var leaseToken = Guid.NewGuid();
        if (!await TryAcquireReconciliationLeaseAsync(folder, leaseToken, ct)) return;
        var completed = false;
        try
        {
            await ReconcileFolderAsync(
                folder.OperationalProjectId, folder, deleteWebRecordsOnDriveDelete, ct);
            completed = true;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // Unsaved status changes must not be audited or announced by the next folder's save.
            driveStateChanges.Clear();
            logger.LogWarning(exception, "Project Drive folder {FolderId} reconciliation failed; remaining folders will continue", folder.Id);
        }
        finally
        {
            await ReleaseReconciliationLeaseAsync(folder, leaseToken, completed, ct);
        }
    }

    private async Task ReconcileFolderAsync(
        int projectId,
        ProjectDriveFolder folder,
        bool deleteWebRecordsOnDriveDelete,
        CancellationToken ct)
    {
        var remoteItems = await drive.ListChildrenAsync(folder.DriveFolderId, ct);
        var remoteFiles = remoteItems.Where(item => !item.IsTrashed &&
                !item.MimeType.Equals("application/vnd.google-apps.folder", StringComparison.Ordinal))
            .OrderBy(item => item.Name, StringComparer.Ordinal).ThenBy(item => item.Id, StringComparer.Ordinal).ToList();
        var known = await db.ProjectDocuments.Where(document => document.OperationalProjectId == projectId &&
                document.DriveFolderId == folder.DriveFolderId && document.DriveFileId != null &&
                document.SyncStatus != ProjectDocumentSyncStatus.Deleted)
            .OrderBy(document => document.Id).ToListAsync(ct);
        await RemoveDuplicateManagedReplicasAsync(remoteFiles, known, ct);
        var remoteById = remoteFiles.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var now = DateTime.UtcNow;

        foreach (var document in known)
        {
            if (IsProtectedFromReconciliation(document, now))
            {
                remoteById.Remove(document.DriveFileId!);
                continue;
            }
            if (!remoteById.TryGetValue(document.DriveFileId!, out var remote))
            {
                // With the delete-sync setting off the record stays, but it must stop saying "Synced".
                // The PDF of a locked record always stays (FR-021).
                var keepRecord = !deleteWebRecordsOnDriveDelete || IsLockedPdf(document);
                if (keepRecord && document.SyncStatus is not
                    (ProjectDocumentSyncStatus.Synced or ProjectDocumentSyncStatus.Damaged)) continue;
                var currentRemote = await drive.GetMetadataAsync(document.DriveFileId!, ct);
                if (currentRemote is not null && !currentRemote.IsTrashed) continue;
                if (keepRecord)
                {
                    MarkDriveProblem(document, ProjectDocumentSyncStatus.Missing,
                        currentRemote is null ? "notFound" : "trashed");
                    continue;
                }
                document.DesiredOperation = ProjectDocumentDesiredOperation.None;
                document.SyncStatus = ProjectDocumentSyncStatus.Deleted;
                document.DriveFileId = null;
                document.DriveWebViewLink = null;
                document.DriveVersion = null;
                document.DriveModifiedAt = null;
                document.DeletedAt = now;
                document.UpdatedAt = now;
                continue;
            }

            if (IsDrivePrimary(document))
            {
                // An emptied file is not an edit to accept: keep what was recorded and flag it.
                if (IsEmptiedOnDrive(document, remote))
                {
                    if (document.SyncStatus is ProjectDocumentSyncStatus.Synced or ProjectDocumentSyncStatus.Missing)
                        MarkDriveProblem(document, ProjectDocumentSyncStatus.Damaged, "empty");
                    remoteById.Remove(remote.Id);
                    continue;
                }
                MarkDriveHealthy(document);
                document.OriginalFileName = remote.Name;
                document.ContentType = remote.MimeType;
                document.Size = remote.Size ?? 0;
                if (HasRemoteChanged(document, remote)) document.Sha256 = string.Empty;
                document.DriveWebViewLink = remote.Link;
                document.DriveVersion = remote.Version;
                document.DriveModifiedAt = remote.ModifiedAt;
                document.IsDownloadable = !IsNativeGoogleFile(remote);
                document.UnsupportedReason = document.IsDownloadable ? null : UnsupportedNativeReason;
                document.UpdatedAt = now;
                remoteById.Remove(remote.Id);
                continue;
            }

            // A changed copy of a locked PDF is only flagged: importing it would show the record to people
            // who may not read it.
            if (HasRemoteChanged(document, remote) && IsLockedPdf(document))
                MarkDriveProblem(document, ProjectDocumentSyncStatus.Damaged, "edited");
            else if (HasRemoteChanged(document, remote) && document.ConflictState == ProjectDocumentConflictState.None)
                await ImportConflictAsync(document, remote, ct);
            else if (!HasRemoteChanged(document, remote) && !IsEmptiedOnDrive(document, remote))
                MarkDriveHealthy(document);
            remoteById.Remove(remote.Id);
        }

        foreach (var remote in remoteById.Values)
        {
            try
            {
                var existingBinding = await db.ProjectDocuments.FirstOrDefaultAsync(document =>
                    document.DriveFileId == remote.Id, ct);
                if (existingBinding is not null)
                {
                    if (existingBinding.DeletedAt.HasValue)
                    {
                        existingBinding.SyncStatus = ProjectDocumentSyncStatus.Deleted;
                        existingBinding.DesiredOperation = ProjectDocumentDesiredOperation.None;
                        existingBinding.DriveFileId = null;
                        existingBinding.DriveWebViewLink = null;
                        existingBinding.DriveVersion = null;
                        existingBinding.DriveModifiedAt = null;
                        existingBinding.UpdatedAt = DateTime.UtcNow;
                        continue;
                    }
                    if (existingBinding.OperationalProjectId == projectId && IsDrivePrimary(existingBinding) &&
                        existingBinding.DesiredOperation != ProjectDocumentDesiredOperation.Delete)
                    {
                        existingBinding.Category = folder.Category;
                        existingBinding.DriveFolderId = folder.DriveFolderId;
                        existingBinding.DriveWebViewLink = remote.Link;
                        existingBinding.DriveVersion = remote.Version;
                        existingBinding.DriveModifiedAt = remote.ModifiedAt;
                        existingBinding.OriginalFileName = remote.Name;
                        existingBinding.ContentType = remote.MimeType;
                        existingBinding.Size = remote.Size ?? 0;
                        existingBinding.Sha256 = string.Empty;
                        existingBinding.IsDownloadable = !IsNativeGoogleFile(remote);
                        existingBinding.UnsupportedReason = existingBinding.IsDownloadable ? null : UnsupportedNativeReason;
                        existingBinding.SyncStatus = ProjectDocumentSyncStatus.Synced;
                        existingBinding.DeletedAt = null;
                        existingBinding.DeletedByUserId = null;
                        existingBinding.UpdatedAt = DateTime.UtcNow;
                    }
                    continue;
                }
                if (TryReadManagedReplica(remote, out var managedDocumentId, out var generation))
                {
                    var managedDocument = await db.ProjectDocuments.FirstOrDefaultAsync(document =>
                        document.Id == managedDocumentId && document.OperationalProjectId == projectId &&
                        document.Generation == generation, ct);
                    if (managedDocument?.DeletedAt is not null) continue;
                    if (managedDocument is not null && !IsProtectedFromReconciliation(managedDocument, DateTime.UtcNow))
                    {
                        managedDocument.DriveFileId = remote.Id;
                        managedDocument.DriveFolderId = folder.DriveFolderId;
                        managedDocument.DriveWebViewLink = remote.Link;
                        managedDocument.DriveVersion = remote.Version;
                        managedDocument.DriveModifiedAt = remote.ModifiedAt;
                        managedDocument.DesiredOperation = ProjectDocumentDesiredOperation.None;
                        managedDocument.SyncStatus = ProjectDocumentSyncStatus.Synced;
                        managedDocument.SyncError = null;
                        managedDocument.ClaimToken = null;
                        managedDocument.ClaimExpiresAt = null;
                        managedDocument.UpdatedAt = DateTime.UtcNow;
                        continue;
                    }
                    if (managedDocument is not null) continue;
                    // An old copy of a locked PDF, restored from the Drive trash, is not a new general document.
                    if (await db.ProjectDocuments.AnyAsync(document => document.Id == managedDocumentId &&
                            document.SourceSlot == LockedRecordPdfs.Slot, ct)) continue;
                }
                await ImportUnknownAsync(projectId, folder, remote, ct);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Remote Drive item {DriveFileId} could not be reconciled; processing will continue", remote.Id);
            }
        }
        await db.SaveChangesAsync(ct);
        await CompleteDriveStateChangesAsync(ct);
    }

    private async Task KeepServerCopyOfLostReplicaAsync(long documentId, string reason, CancellationToken ct)
    {
        var document = await db.ProjectDocuments.SingleAsync(item => item.Id == documentId, ct);
        await db.Entry(document).ReloadAsync(ct);
        if (document.SyncStatus != ProjectDocumentSyncStatus.Synced) return;
        MarkDriveProblem(document, ProjectDocumentSyncStatus.Missing, reason);
        if (await TrySaveCheckAsync(document, ct)) await CompleteDriveStateChangesAsync(ct);
    }

    private async Task RemoveDuplicateManagedReplicasAsync(
        List<DriveItem> remoteFiles, IReadOnlyCollection<ProjectDocument> known, CancellationToken ct)
    {
        var groups = new Dictionary<(long DocumentId, long Generation), List<DriveItem>>();
        foreach (var remote in remoteFiles)
        {
            if (!TryReadManagedReplica(remote, out var documentId, out var generation)) continue;
            var key = (documentId, generation);
            if (!groups.TryGetValue(key, out var replicas)) groups[key] = replicas = [];
            replicas.Add(remote);
        }

        foreach (var (key, replicas) in groups.Where(group => group.Value.Count > 1))
        {
            var boundFileId = known.FirstOrDefault(document =>
                document.Id == key.DocumentId && document.Generation == key.Generation)?.DriveFileId;
            var canonical = replicas.FirstOrDefault(replica => replica.Id == boundFileId) ??
                replicas.OrderBy(replica => replica.Id, StringComparer.Ordinal).First();
            foreach (var duplicate in replicas.Where(replica => replica.Id != canonical.Id))
            {
                await drive.DeleteAsync(duplicate.Id, ct);
                remoteFiles.Remove(duplicate);
                logger.LogWarning(
                    "Moved duplicate Drive replica {DriveFileId} for project document {DocumentId} generation {Generation} to trash",
                    duplicate.Id, key.DocumentId, key.Generation);
            }
        }
    }

    internal static bool IsProtectedFromReconciliation(ProjectDocument document, DateTime now) =>
        document.DesiredOperation == ProjectDocumentDesiredOperation.Delete ||
        document.ClaimToken.HasValue && document.ClaimExpiresAt > now;

    internal static Expression<Func<ProjectDocument, bool>> IsDueForClaim(DateTime now) => document =>
        ((document.SyncStatus == ProjectDocumentSyncStatus.Pending && document.SyncAttemptCount < ProjectDocumentService.MaxSyncAttempts) ||
         (document.SyncStatus == ProjectDocumentSyncStatus.Processing && document.SyncAttemptCount <= ProjectDocumentService.MaxSyncAttempts &&
          document.ClaimExpiresAt <= now)) &&
        (!document.NextSyncAttemptAt.HasValue || document.NextSyncAttemptAt <= now) &&
        (document.DesiredOperation == ProjectDocumentDesiredOperation.Upsert ||
         document.DesiredOperation == ProjectDocumentDesiredOperation.Delete);

    // A survey file is not uploaded while its survey, or the whole project, is being purged.
    private IQueryable<ProjectDocument> NotUnderSurveyPurge(IQueryable<ProjectDocument> documents) =>
        documents.Where(document => document.DesiredOperation == ProjectDocumentDesiredOperation.Delete ||
            document.SourceEntityType != EntityTypes.SurveyMedia ||
            !db.SurveyMedia.Any(media => media.Id == document.SourceRecordId && db.HardDeleteOperations.Any(operation =>
                operation.Status == HardDeleteOperationStatus.Processing &&
                (operation.ResourceType == EntityTypes.Survey && operation.ResourceId == media.SurveyId.ToString() ||
                 operation.ResourceType == EntityTypes.OperationalProject &&
                 operation.ResourceId == media.Survey.OperationalProjectId.ToString()))));

    internal async Task<long?> TryClaimAsync(long documentId, Guid token, DateTime now, CancellationToken ct = default)
    {
        var generation = await db.ProjectDocuments.AsNoTracking().Where(document => document.Id == documentId)
            .Select(document => (long?)document.Generation).SingleOrDefaultAsync(ct);
        if (!generation.HasValue) return null;
        var affected = await NotUnderSurveyPurge(db.ProjectDocuments)
            .Where(document => document.Id == documentId && document.Generation == generation.Value)
            .Where(IsDueForClaim(now)).ExecuteUpdateAsync(setters => setters
                .SetProperty(document => document.SyncStatus, ProjectDocumentSyncStatus.Processing)
                .SetProperty(document => document.SyncAttemptCount, document =>
                    document.SyncStatus == ProjectDocumentSyncStatus.Pending ? document.SyncAttemptCount + 1 : document.SyncAttemptCount)
                .SetProperty(document => document.LastSyncAttemptAt, now)
                .SetProperty(document => document.NextSyncAttemptAt, (DateTime?)null)
                .SetProperty(document => document.SyncError, (string?)null)
                .SetProperty(document => document.ClaimToken, token)
                .SetProperty(document => document.ClaimExpiresAt, now.Add(ProjectDriveClaimLease.ClaimDuration))
                .SetProperty(document => document.UpdatedAt, now), ct);
        return affected == 1 ? generation : null;
    }

    private async Task VerifyRemoteContentAsync(ProjectDocument document, string fileId, CancellationToken ct)
    {
        var readback = await storage.StoreDriveImportAsync(document.OperationalProjectId,
            document.OriginalFileName, document.ContentType, document.Size,
            (destination, token) => drive.DownloadAsync(fileId, destination, token), ct);
        try
        {
            if (readback.Size != document.Size ||
                !string.Equals(readback.Sha256, document.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Nội dung trên Drive chưa khớp tệp gốc; giữ nguyên tệp trên host để thử lại.");
        }
        finally { storage.DeleteOwned(document.OperationalProjectId, readback.LocalPath); }
    }

    private async Task PurgeLocalReplicaAsync(ProjectDocument document, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
        var current = await db.ProjectDocuments.SingleOrDefaultAsync(item => item.Id == document.Id &&
            item.Generation == document.Generation && item.SyncStatus == ProjectDocumentSyncStatus.Synced &&
            item.LocalPath == document.LocalPath, ct);
        if (current is null) return;
        storage.DeleteOwned(current.OperationalProjectId, current.LocalPath);
        current.LocalPath = string.Empty;
        current.SyncError = null;
        current.NextSyncAttemptAt = null;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task ProcessClaimAsync(
        long documentId,
        Guid token,
        long generation,
        bool deleteDriveFilesOnWebDelete,
        CancellationToken ct)
    {
        var document = await db.ProjectDocuments.AsNoTracking().Include(item => item.OperationalProject)
            .SingleAsync(item => item.Id == documentId && item.ClaimToken == token && item.Generation == generation, ct);
        try
        {
            if (document.DesiredOperation == ProjectDocumentDesiredOperation.Delete)
            {
                if (deleteDriveFilesOnWebDelete &&
                    !await CanDeleteRemoteAsync(document, token, generation, ct)) return;
                if (deleteDriveFilesOnWebDelete && !string.IsNullOrWhiteSpace(document.DriveFileId))
                    await drive.DeleteAsync(document.DriveFileId, ct);
                await using var deleteTransaction = db.Database.IsRelational()
                    ? await db.Database.BeginTransactionAsync(ct)
                    : null;
                if (!string.IsNullOrWhiteSpace(document.LocalPath) &&
                    document.SourceType != ProjectDocumentSourceType.ExistingManagedFile)
                    storage.DeleteOwned(document.OperationalProjectId, document.LocalPath);
                var deleted = await CompleteDeleteAsync(document, token, generation, ct);
                if (deleted) await PropagateSurveyDeleteAsync(document, ct);
                if (deleteTransaction is not null) await deleteTransaction.CommitAsync(ct);
                return;
            }

            var folder = await folderService.EnsureAsync(document.OperationalProject, document.Category, document.UpdatedByUserId, ct);
            using (await ProjectDriveAccessLock.AcquireAsync(document.OperationalProjectId, ct))
            {
                if (accessSync is not null && !await accessSync.ClearForUploadAsync(document, folder, ct))
                    throw new DriveAccessPendingException();
                if (!await RenewClaimAsync(documentId, token, generation, ct)) return;
                await MoveToFolderIfNeededAsync(document, folder, ct);
            }
            // The grant pass already checks pending documents. Let it revoke access during the transfer.
            await using var content = storage.OpenRead(document.OperationalProjectId, document.LocalPath);
            var upload = await claimLease.RunAsync(documentId, token, generation,
                operationCt => drive.UploadAsync(folder.DriveFolderId, ReplicaKey(document.Id), generation,
                    document.OriginalFileName, document.ContentType, content, operationCt), ct);
            if (document.SourceType == ProjectDocumentSourceType.ManualUpload)
            {
                // Keep the remote receipt even if readback fails, so a later delete
                // can clean the replica without discarding the staged source.
                var recorded = await db.ProjectDocuments.Where(MatchesFence(documentId, token, generation))
                    .Where(item => item.SyncStatus == ProjectDocumentSyncStatus.Processing)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(item => item.DriveFileId, upload.FileId)
                        .SetProperty(item => item.DriveFolderId, folder.DriveFolderId)
                        .SetProperty(item => item.DriveWebViewLink, upload.Link)
                        .SetProperty(item => item.DriveVersion, upload.Version)
                        .SetProperty(item => item.DriveModifiedAt, upload.ModifiedAt), ct);
                if (recorded == 0) return;
                await VerifyRemoteContentAsync(document, upload.FileId, ct);
            }
            var completedAt = DateTime.UtcNow;
            await using var completionTransaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;
            var completed = await db.ProjectDocuments.Where(MatchesFence(documentId, token, generation))
                .Where(item => item.SyncStatus == ProjectDocumentSyncStatus.Processing)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.DriveFileId, upload.FileId)
                    .SetProperty(item => item.DriveFolderId, folder.DriveFolderId)
                    .SetProperty(item => item.DriveWebViewLink, upload.Link)
                    .SetProperty(item => item.DriveVersion, upload.Version)
                    .SetProperty(item => item.DriveModifiedAt, upload.ModifiedAt)
                    .SetProperty(item => item.DesiredOperation, ProjectDocumentDesiredOperation.None)
                    .SetProperty(item => item.SyncStatus, ProjectDocumentSyncStatus.Synced)
                    .SetProperty(item => item.SyncError, (string?)null)
                    .SetProperty(item => item.ClaimToken, (Guid?)null)
                    .SetProperty(item => item.ClaimExpiresAt, (DateTime?)null)
                    .SetProperty(item => item.UpdatedAt, completedAt), ct);
            if (completed == 0)
                logger.LogWarning("Project document {DocumentId} upload completed remotely but SQL fencing rejected token/generation", documentId);
            else
            {
                await PropagateSurveySuccessAsync(document, folder, upload, completedAt, ct);
                if (completionTransaction is not null)
                {
                    await completionTransaction.CommitAsync(ct);
                    await completionTransaction.DisposeAsync();
                }
                if (document.Origin == ProjectDocumentOrigin.GoogleDrive &&
                    !string.IsNullOrWhiteSpace(document.DriveFileId) &&
                    !string.Equals(document.DriveFileId, upload.FileId, StringComparison.Ordinal) &&
                    !await db.ProjectDocuments.AsNoTracking().AnyAsync(item =>
                        item.ConflictWithDocumentId == document.Id && item.DriveFileId == document.DriveFileId, ct))
                    await drive.DeleteAsync(document.DriveFileId, ct);
                if (document.SourceType == ProjectDocumentSourceType.ManualUpload)
                    await PurgeLocalReplicaAsync(document, ct);
                audit.Log(new AuditEvent
                {
                    Action = "project-document.sync_success",
                    ResourceType = EntityTypes.ProjectDocument,
                    ResourceId = documentId.ToString(),
                    Message = $"Project document #{documentId} synced to Google Drive.",
                    TargetSystem = "GoogleDrive",
                });
            }
        }
        // A request cancelled by shutdown is not a Drive failure: the claim expires and is taken again.
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            await RecordFailureAsync(document, token, generation, exception, ct);
        }
    }

    internal async Task MoveToFolderIfNeededAsync(
        ProjectDocument document, ProjectDriveFolder folder, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(document.DriveFileId) &&
            !string.Equals(document.DriveFolderId, folder.DriveFolderId, StringComparison.Ordinal))
        {
            await drive.MoveAsync(document.DriveFileId, folder.DriveFolderId, ct);
        }
    }

    internal async Task<bool> CanDeleteRemoteAsync(
        ProjectDocument document, Guid token, long generation, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(document.DriveFileId)) return true;
        // A confirmed permanent deletion removes the Drive copy of a locked PDF even if someone edited it.
        if (IsDrivePrimary(document) || IsLockedPdf(document)) return true;

        var remote = await drive.GetMetadataAsync(document.DriveFileId, ct);
        if (remote is null || remote.IsTrashed || !HasRemoteChanged(document, remote)) return true;

        var authoritative = await db.ProjectDocuments
            .SingleOrDefaultAsync(item => item.Id == document.Id &&
                item.ClaimToken == token && item.Generation == generation &&
                item.SyncStatus == ProjectDocumentSyncStatus.Processing &&
                item.DesiredOperation == ProjectDocumentDesiredOperation.Delete, ct);
        if (authoritative is null) return false;

        await ImportConflictAsync(authoritative, remote, ct);
        return false;
    }

    private async Task<bool> CompleteDeleteAsync(ProjectDocument document, Guid token, long generation, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return await db.ProjectDocuments.Where(MatchesFence(document.Id, token, generation))
            .Where(item => item.SyncStatus == ProjectDocumentSyncStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.SyncStatus, ProjectDocumentSyncStatus.Deleted)
                .SetProperty(item => item.DesiredOperation, ProjectDocumentDesiredOperation.None)
                .SetProperty(item => item.DriveFileId, (string?)null)
                .SetProperty(item => item.LocalPath, item =>
                    item.SourceType == ProjectDocumentSourceType.ExistingManagedFile ? item.LocalPath : string.Empty)
                .SetProperty(item => item.ClaimToken, (Guid?)null)
                .SetProperty(item => item.ClaimExpiresAt, (DateTime?)null)
                .SetProperty(item => item.UpdatedAt, now), ct) == 1;
    }

    private async Task RecordFailureAsync(
        ProjectDocument document, Guid token, long generation, Exception exception, CancellationToken ct)
    {
        var documentId = document.Id;
        var attempt = await db.ProjectDocuments.AsNoTracking().Where(item => item.Id == documentId && item.ClaimToken == token)
            .Select(item => item.SyncAttemptCount).SingleOrDefaultAsync(ct);
        var accessPending = exception is DriveAccessPendingException;
        var kind = accessPending ? GoogleDriveFailureKind.Transient : GoogleDriveFailure.Classify(exception);
        // Only a problem with the file itself uses up an attempt; anything else keeps it queued.
        var permanent = kind == GoogleDriveFailureKind.Permanent;
        var countedAttempts = permanent ? attempt : Math.Max(attempt - 1, 0);
        var terminal = permanent && attempt >= ProjectDocumentService.MaxSyncAttempts;
        var now = DateTime.UtcNow;
        var (safeError, retryDelay) = kind switch
        {
            GoogleDriveFailureKind.Transient => (
                "Google Drive tạm thời không phản hồi. Hệ thống sẽ tự thử lại.", TimeSpan.FromMinutes(1)),
            GoogleDriveFailureKind.Connection => (
                "Google Drive cần kiểm tra cấu hình hoặc kết nối lại. Tệp sẽ tự đồng bộ sau khi kết nối lại.",
                TimeSpan.FromMinutes(5)),
            _ => ("Không thể đồng bộ Google Drive. Vui lòng kiểm tra kết nối hoặc thử lại sau.", Backoff(attempt)),
        };
        var folderMissing = exception is ProjectDriveFolderMissingException;
        if (folderMissing) safeError = DriveProblemKey + "folderMissing";
        if (accessPending) safeError = DriveProblemKey + "waitingAccessRevoke";
        var folderMisplaced = exception is ProjectDriveFolderMisplacedException;
        if (folderMisplaced) safeError = DriveProblemKey + "folderMisplaced";
        DateTime? nextAttemptAt = terminal ? null : now.Add(retryDelay);
        await using var failureTransaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        var failed = await db.ProjectDocuments.Where(MatchesFence(documentId, token, generation))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.SyncStatus, terminal ? ProjectDocumentSyncStatus.Failed : ProjectDocumentSyncStatus.Pending)
                .SetProperty(item => item.SyncAttemptCount, countedAttempts)
                .SetProperty(item => item.SyncError, safeError)
                .SetProperty(item => item.NextSyncAttemptAt, nextAttemptAt)
                .SetProperty(item => item.ClaimToken, (Guid?)null)
                .SetProperty(item => item.ClaimExpiresAt, (DateTime?)null)
                .SetProperty(item => item.UpdatedAt, now), ct);
        if (failed == 1)
        {
            await PropagateSurveyFailureAsync(documentId, countedAttempts, terminal, safeError, now, ct);
            if (failureTransaction is not null) await failureTransaction.CommitAsync(ct);
            if (terminal) await NotifyAdminsOfFailedSyncAsync(document, safeError);
            if (folderMissing) await NotifyAdminsOfMissingFolderAsync(document, ct);
            else if (kind == GoogleDriveFailureKind.Connection && !folderMisplaced)
                await NotifyAdminsOfStoppedSyncAsync(ct);
        }
        logger.LogWarning(exception, "Project document {DocumentId} Drive sync attempt {Attempt} failed", documentId, attempt);
        audit.Log(new AuditEvent
        {
            Action = "project-document.sync_failure",
            ResourceType = EntityTypes.ProjectDocument,
            ResourceId = documentId.ToString(),
            Message = $"Project document #{documentId} Drive sync failed.",
            Status = AuditStatus.Failure,
            FailureReason = safeError,
            TargetSystem = "GoogleDrive",
        });
    }

    private async Task NotifyAdminsOfFailedSyncAsync(ProjectDocument document, string safeError)
    {
        var title = $"Đồng bộ Google Drive thất bại: {document.OriginalFileName}";
        try
        {
            await notifications.CreateForAdminsAsync("GoogleDrive",
                title.Length <= 200 ? title : title[..200], // notification title column limit
                $"{document.OperationalProject.Code} · {safeError}",
                $"/admin/operational-projects/{document.OperationalProjectId}");
        }
        catch (Exception exception)
        {
            DiscardUnsavedNotifications();
            logger.LogWarning(exception,
                "Could not notify administrators that project document {DocumentId} failed to sync", document.Id);
        }
    }

    // Only a person can restart sync. At most one alert a day, judged from the stored rows
    // so that a restart does not repeat it.
    private async Task NotifyAdminsOfStoppedSyncAsync(CancellationToken ct)
    {
        try
        {
            // No stored sign-in means someone disconnected Drive on purpose.
            if (!(await settingsStore.GetAdminAsync(ct)).HasRefreshToken) return;
            await DriveAdminNotices.SendDailyAsync(db, notifications, logger, StoppedSyncTitle,
                "Cần kiểm tra cấu hình hoặc kết nối lại trong Cài đặt → Google Drive. Tệp đang chờ sẽ tự đồng bộ sau khi sửa.", ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(exception,
                "Could not notify administrators that Google Drive synchronization stopped");
        }
    }

    // Unsaved rows left in the shared context would break the worker's next save.
    private void DiscardUnsavedNotifications()
    {
        foreach (var entry in db.ChangeTracker.Entries<Notification>().ToList())
            entry.State = EntityState.Detached;
    }

    private async Task PropagateSurveyClaimAsync(long documentId, DateTime claimedAt, CancellationToken ct)
    {
        var source = await GetSurveySourceAsync(documentId, ct);
        if (source is null) return;
        var media = await db.SurveyMedia.FirstOrDefaultAsync(item => item.Id == source.MediaId, ct);
        if (media is null) return;
        media.SyncStatus = SurveyMediaSyncStatus.Processing;
        media.SyncAttemptCount = source.SyncAttemptCount;
        media.SyncError = null;
        media.NextSyncAttemptAt = null;
        media.SyncStartedAt = claimedAt;
        media.LastSyncAttemptAt = claimedAt;
        media.UpdatedAt = claimedAt;
        await RecalculateSurveyAggregateAsync(media, ct);
    }

    internal async Task PropagateSurveySuccessAsync(ProjectDocument document, ProjectDriveFolder folder,
        DriveUpload upload, DateTime completedAt, CancellationToken ct)
    {
        if (!IsSurveyMedia(document)) return;
        var media = await db.SurveyMedia.FirstOrDefaultAsync(item => item.Id == document.SourceRecordId, ct);
        if (media is null) return;
        media.DriveFileId = upload.FileId;
        media.DriveFolderId = folder.DriveFolderId;
        media.DriveFolderLink = folder.DriveWebViewLink;
        media.SyncStatus = SurveyMediaSyncStatus.Synced;
        media.SyncAttemptCount = document.SyncAttemptCount;
        media.SyncError = null;
        media.NextSyncAttemptAt = null;
        media.LastSyncAttemptAt = document.LastSyncAttemptAt;
        media.SyncedAt = completedAt;
        media.UpdatedAt = completedAt;
        await RecalculateSurveyAggregateAsync(media, ct);
    }

    internal async Task PropagateSurveyFailureAsync(long documentId, int attempt, bool terminal,
        string safeError, DateTime failedAt, CancellationToken ct)
    {
        var source = await GetSurveySourceAsync(documentId, ct);
        if (source is null) return;
        var media = await db.SurveyMedia.FirstOrDefaultAsync(item => item.Id == source.MediaId, ct);
        if (media is null) return;
        media.SyncStatus = terminal ? SurveyMediaSyncStatus.Failed : SurveyMediaSyncStatus.Pending;
        media.SyncAttemptCount = attempt;
        media.SyncError = safeError;
        media.NextSyncAttemptAt = terminal ? null : source.NextSyncAttemptAt;
        media.LastSyncAttemptAt = source.LastSyncAttemptAt;
        media.UpdatedAt = failedAt;
        await RecalculateSurveyAggregateAsync(media, ct);
    }

    internal async Task PropagateSurveyDeleteAsync(ProjectDocument document, CancellationToken ct)
    {
        if (!IsSurveyMedia(document)) return;
        var now = DateTime.UtcNow;
        var media = await db.SurveyMedia
            .Include(item => item.Survey)
            .FirstOrDefaultAsync(item => item.Id == document.SourceRecordId, ct);
        if (media is null) return;
        var currentProjectId = media.Survey.OperationalProjectId;
        if (currentProjectId != document.OperationalProjectId) return;
        if (!string.IsNullOrWhiteSpace(media.DriveFileId) &&
            !string.Equals(media.DriveFileId, document.DriveFileId, StringComparison.Ordinal)) return;
        media.DriveFileId = null;
        media.DriveFolderId = null;
        media.DriveFolderLink = null;
        media.SyncStatus = SurveyMediaSyncStatus.Pending;
        media.SyncError = null;
        media.NextSyncAttemptAt = null;
        media.SyncStartedAt = null;
        media.SyncedAt = null;
        media.UpdatedAt = now;
        await RecalculateSurveyAggregateAsync(media, ct);
    }

    private async Task RecalculateSurveyAggregateAsync(SurveyMedia changedMedia, CancellationToken ct)
    {
        var media = await db.SurveyMedia.Where(item => item.SurveyId == changedMedia.SurveyId).ToListAsync(ct);
        if (media.Count == 0) return;
        var status = media.Any(item => item.SyncStatus == SurveyMediaSyncStatus.Processing)
            ? SurveyDriveSyncStatus.Syncing
            : media.Any(item => item.SyncStatus == SurveyMediaSyncStatus.Failed)
                ? SurveyDriveSyncStatus.Failed
                : media.All(item => item.SyncStatus == SurveyMediaSyncStatus.Synced)
                    ? SurveyDriveSyncStatus.Synced
                    : SurveyDriveSyncStatus.NotSynced;
        var error = media.Where(item => item.SyncStatus == SurveyMediaSyncStatus.Failed)
            .OrderByDescending(item => item.LastSyncAttemptAt).Select(item => item.SyncError).FirstOrDefault();
        var lastSyncedAt = media.Where(item => item.SyncedAt.HasValue).Max(item => item.SyncedAt);
        var survey = await db.Surveys.FirstAsync(item => item.Id == changedMedia.SurveyId, ct);
        // The survey may have been restored or archived since it was tracked, which would fail this save.
        await db.Entry(survey).ReloadAsync(ct);
        survey.DriveSyncStatus = status;
        survey.DriveSyncError = error;
        survey.LastSyncedAt = lastSyncedAt;
        survey.UpdatedAt = DateTime.UtcNow;
        // Sync state follows the files of an archived survey too; nothing else on it changes.
        using (db.AllowArchivedChanges()) await db.SaveChangesAsync(ct);
    }

    private async Task<SurveySource?> GetSurveySourceAsync(long documentId, CancellationToken ct) =>
        await db.ProjectDocuments.AsNoTracking()
            .Where(document => document.Id == documentId && document.SourceModule == ProjectDocumentSourceModule.Survey &&
                document.SourceEntityType == EntityTypes.SurveyMedia && document.SourceRecordId.HasValue)
            .Select(document => new SurveySource(
                document.SourceRecordId!.Value,
                document.SyncAttemptCount,
                document.LastSyncAttemptAt,
                document.NextSyncAttemptAt))
            .SingleOrDefaultAsync(ct);

    private static bool IsSurveyMedia(ProjectDocument document) =>
        document.SourceModule == ProjectDocumentSourceModule.Survey &&
        document.SourceEntityType == EntityTypes.SurveyMedia &&
        document.SourceRecordId.HasValue;

    private sealed record SurveySource(
        long MediaId, int SyncAttemptCount, DateTime? LastSyncAttemptAt, DateTime? NextSyncAttemptAt);

    private async Task ImportUnknownAsync(int projectId, ProjectDriveFolder folder, DriveItem remote, CancellationToken ct)
    {
        var imported = NewImport(projectId, folder, remote, null);
        try
        {
            db.ProjectDocuments.Add(imported);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(imported).State = EntityState.Detached;
            if (!await db.ProjectDocuments.AsNoTracking().AnyAsync(document => document.DriveFileId == remote.Id, ct))
                throw;
        }
    }

    private async Task ImportConflictAsync(ProjectDocument authoritative, DriveItem remote, CancellationToken ct)
    {
        var observedVersion = ObservedVersionIdentity(remote);
        if (await db.ProjectDocuments.AnyAsync(document => document.ConflictWithDocumentId == authoritative.Id &&
            document.ConflictObservedDriveFileId == remote.Id && document.ConflictObservedDriveVersion == observedVersion, ct)) return;
        var conflictName = $"{Path.GetFileNameWithoutExtension(remote.Name)}_drive-conflict{Path.GetExtension(remote.Name)}";
        var conflict = NewImport(authoritative.OperationalProjectId,
            new ProjectDriveFolder { Category = authoritative.Category, DriveFolderId = authoritative.DriveFolderId! },
            remote with { Name = conflictName }, authoritative.Id);
        try
        {
            conflict.Category = authoritative.Category;
            conflict.SyncStatus = ProjectDocumentSyncStatus.Conflict;
            conflict.ConflictState = ProjectDocumentConflictState.PendingConfirmation;
            conflict.ConflictObservedDriveFileId = remote.Id;
            conflict.ConflictObservedDriveVersion = observedVersion;
            db.ProjectDocuments.Add(conflict);
            authoritative.DriveFileId = null;
            authoritative.DriveWebViewLink = null;
            authoritative.DriveVersion = null;
            authoritative.DriveModifiedAt = null;
            authoritative.Generation++;
            authoritative.DesiredOperation = ProjectDocumentDesiredOperation.Upsert;
            authoritative.ConflictState = ProjectDocumentConflictState.PendingConfirmation;
            authoritative.SyncStatus = ProjectDocumentSyncStatus.Pending;
            authoritative.SyncAttemptCount = 0;
            authoritative.NextSyncAttemptAt = DateTime.UtcNow;
            authoritative.SyncError = null;
            authoritative.ClaimToken = null;
            authoritative.ClaimExpiresAt = null;
            authoritative.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(conflict).State = EntityState.Detached;
            await db.Entry(authoritative).ReloadAsync(ct);
            if (!await db.ProjectDocuments.AsNoTracking().AnyAsync(document =>
                    document.ConflictWithDocumentId == authoritative.Id &&
                    document.ConflictObservedDriveFileId == remote.Id &&
                    document.ConflictObservedDriveVersion == observedVersion, ct))
                throw;
        }
    }

    private static ProjectDocument NewImport(
        int projectId,
        ProjectDriveFolder folder,
        DriveItem remote,
        long? conflictWithId) => new()
        {
            OperationalProjectId = projectId,
            Category = folder.Category,
            SourceModule = ProjectDocumentSourceModule.General,
            SourceType = ProjectDocumentSourceType.GoogleDriveImport,
            LocalPath = string.Empty,
            OriginalFileName = remote.Name,
            ContentType = remote.MimeType,
            Size = remote.Size ?? 0,
            Sha256 = string.Empty,
            Origin = ProjectDocumentOrigin.GoogleDrive,
            Generation = 1,
            DesiredOperation = ProjectDocumentDesiredOperation.None,
            SyncStatus = ProjectDocumentSyncStatus.Synced,
            DriveFileId = string.IsNullOrWhiteSpace(remote.Id) ? null : remote.Id,
            DriveFolderId = folder.DriveFolderId,
            DriveWebViewLink = remote.Link,
            DriveVersion = remote.Version,
            DriveModifiedAt = remote.ModifiedAt,
            IsDownloadable = !IsNativeGoogleFile(remote),
            UnsupportedReason = IsNativeGoogleFile(remote) ? UnsupportedNativeReason : null,
            ConflictWithDocumentId = conflictWithId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

    private static bool HasRemoteChanged(ProjectDocument document, DriveItem remote) =>
        !string.IsNullOrWhiteSpace(document.DriveVersion) &&
        !string.Equals(document.DriveVersion, remote.Version, StringComparison.Ordinal) &&
        (!document.DriveModifiedAt.HasValue || remote.ModifiedAt > document.DriveModifiedAt);

    internal static string ReplicaKey(long documentId) => $"project-document:{documentId}";

    private async Task<bool> RenewClaimAsync(long documentId, Guid token, long generation, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return await db.ProjectDocuments.Where(MatchesFence(documentId, token, generation))
            .Where(document => document.SyncStatus == ProjectDocumentSyncStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(document => document.ClaimExpiresAt, now.Add(ProjectDriveClaimLease.ClaimDuration))
                .SetProperty(document => document.UpdatedAt, now), ct) == 1;
    }

    private async Task<bool> TryAcquireReconciliationLeaseAsync(ProjectDriveFolder folder, Guid token, CancellationToken ct)
    {
        await db.Entry(folder).ReloadAsync(ct);
        var now = DateTime.UtcNow;
        if (folder.ReconciliationClaimToken.HasValue && folder.ReconciliationClaimExpiresAt > now) return false;
        folder.ReconciliationClaimToken = token;
        folder.ReconciliationClaimExpiresAt = now.Add(ReconciliationLease);
        folder.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(folder).State = EntityState.Detached;
            return false;
        }
    }

    private async Task ReleaseReconciliationLeaseAsync(ProjectDriveFolder folder, Guid token, bool completed, CancellationToken ct)
    {
        if (db.Entry(folder).State == EntityState.Detached)
            folder = await db.ProjectDriveFolders.SingleAsync(item => item.Id == folder.Id, ct);
        else
            await db.Entry(folder).ReloadAsync(ct);
        if (folder.ReconciliationClaimToken != token) return;
        folder.ReconciliationClaimToken = null;
        folder.ReconciliationClaimExpiresAt = null;
        if (completed) folder.LastReconciledAt = DateTime.UtcNow;
        folder.UpdatedAt = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(folder).State = EntityState.Detached;
        }
    }

    private static bool IsNativeGoogleFile(DriveItem remote) =>
        remote.MimeType.StartsWith(NativeMimePrefix, StringComparison.Ordinal);

    private static string ObservedVersionIdentity(DriveItem remote) => remote.Version ??
        remote.ModifiedAt?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown";

    private bool TryReadManagedReplica(DriveItem remote, out long documentId, out long generation)
    {
        documentId = 0;
        generation = 0;
        return TryGetNiconProperty(remote.AppProperties, "Instance", out var instance) &&
            string.Equals(instance, currentInstanceId, StringComparison.Ordinal) &&
            TryGetNiconProperty(remote.AppProperties, "ReplicaKey", out var replicaKey) &&
            replicaKey.StartsWith("project-document:", StringComparison.Ordinal) &&
            long.TryParse(replicaKey["project-document:".Length..], out documentId) &&
            TryGetNiconProperty(remote.AppProperties, "Generation", out var generationValue) &&
            long.TryParse(generationValue, out generation);
    }

    private static bool TryGetNiconProperty(
        IReadOnlyDictionary<string, string> properties,
        string suffix,
        out string value) =>
        properties.TryGetValue($"nicon{suffix}", out value!) ||
        properties.TryGetValue($"nihome{suffix}", out value!);

    private static bool IsLockedPdf(ProjectDocument document) => document.SourceSlot == LockedRecordPdfs.Slot;

    private static bool IsDrivePrimary(ProjectDocument document) =>
        string.IsNullOrWhiteSpace(document.LocalPath) ||
        document.SourceType == ProjectDocumentSourceType.GoogleDriveImport;

    internal static Expression<Func<ProjectDocument, bool>> MatchesFence(long documentId, Guid token, long generation) =>
        document => document.Id == documentId && document.ClaimToken == token && document.Generation == generation;
    internal static TimeSpan Backoff(int attempt) => attempt <= 1 ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(5);
}

/// <summary>A file waits until folder access of people who cannot read it is taken away.</summary>
public sealed class DriveAccessPendingException()
    : InvalidOperationException("Folder access is still being revoked.");

public sealed class ProjectDriveSyncService(
    IServiceScopeFactory scopeFactory,
    ILogger<ProjectDriveSyncService> logger) : BackgroundService
{
    private static readonly TimeSpan AccessPassInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AccessPassBudget = TimeSpan.FromMinutes(1);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(RunFilesAsync(stoppingToken), RunAccessAsync(stoppingToken));

    private async Task RunFilesAsync(CancellationToken stoppingToken)
    {
        var projectFolderCursor = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(15);
            try
            {
                using var scope = scopeFactory.CreateScope();
                var settings = scope.ServiceProvider.GetRequiredService<IGoogleDriveSettingsStore>();
                var options = await settings.GetRuntimeAsync(stoppingToken);
                delay = TimeSpan.FromSeconds(Math.Clamp(options.PollIntervalSeconds, 5, 300));
                if (!options.Enabled)
                {
                    await Task.Delay(delay, stoppingToken);
                    continue;
                }
                var processor = scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>();
                projectFolderCursor = await processor.InitializeProjectFoldersAsync(projectFolderCursor, stoppingToken);
                var renamed = await processor.ProcessNextProjectRenameAsync(stoppingToken);
                var processed = await processor.ProcessNextOutboundAsync(stoppingToken);
                await processor.ReconcileBoundProjectsAsync(stoppingToken);
                await processor.VerifyDriveFilesAsync(stoppingToken);
                if (renamed || processed) continue;
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Project Drive synchronization failed; polling will resume.");
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private async Task RunAccessAsync(CancellationToken stoppingToken)
    {
        var lastSweep = DateTime.MinValue;
        var round = new DriveAccessPosition();
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(15);
            try
            {
                using var scope = scopeFactory.CreateScope();
                var settings = scope.ServiceProvider.GetRequiredService<IGoogleDriveSettingsStore>();
                var options = await settings.GetRuntimeAsync(stoppingToken);
                delay = TimeSpan.FromSeconds(Math.Clamp(options.PollIntervalSeconds, 5, 300));
                if (!options.Enabled)
                {
                    round = new();
                    lastSweep = DateTime.MinValue;
                    await Task.Delay(delay, stoppingToken);
                    continue;
                }
                var access = scope.ServiceProvider.GetRequiredService<IProjectDriveAccessSync>();
                var startedAt = DateTime.UtcNow;
                var dueBefore = await access.NextDueAsync(stoppingToken);
                var sweepDue = startedAt - lastSweep >= AccessPassInterval;
                var started = round.Start(sweepDue, dueBefore <= startedAt);
                if (sweepDue && round.RevokeAfter is null) lastSweep = startedAt;
                round = started.IsOpen ? await access.RunAsync(started, AccessPassBudget, stoppingToken) : started;
                if (round.IsOpen) continue;
                // Wake for the next sweep or retry, so neither waits out a long poll interval.
                var retry = await access.NextDueAsync(stoppingToken);
                var now = DateTime.UtcNow;
                // An unchanged overdue row can mean Drive is unreachable. Poll again without a busy loop.
                if (lastSweep + AccessPassInterval <= now ||
                    retry <= now && (retry != dueBefore || dueBefore > startedAt)) continue;
                foreach (var at in new[] { lastSweep + AccessPassInterval, retry ?? DateTime.MaxValue })
                    if (at > now && at - now < delay) delay = at - now;
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Project Drive folder access synchronization failed; polling will resume.");
                await Task.Delay(delay, stoppingToken);
            }
        }
    }
}
