using System.Collections.Concurrent;
using Google;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services.GoogleDrive;

public sealed record DriveFolderAccessItem(
    long Id,
    string ProjectCode,
    string ProjectName,
    string UserName,
    string Email,
    string FolderPath,
    string? FolderLink,
    string Status,
    string Reason,
    bool CanRetry);

public static class DriveAccessReasons
{
    public const string EmailDomain = "emailDomain";
    public const string EmailIsGroup = "emailIsGroup";
    public const string UnknownSubfolder = "unknownSubfolder";
    public const string PermissionDenied = "permissionDenied";
    public const string NotFound = "notFound";
    public const string Configuration = "configuration";
    public const string Transient = "transient";
    public const string StillShared = "stillShared";
    public const string FolderMissing = "folderMissing";
    public const string RevokePending = "revokePending";
    public const string DriveOff = "driveOff";
}

/// <summary>
/// One writer of a Project's folder access at a time, so a pass cannot share a folder while a file is being
/// classified into it (FR-028).
/// </summary>
// shortcut: locks one process only, move to a database lease if the app runs on several instances.
public static class ProjectDriveAccessLock
{
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> Gates = new();

    public static async Task<IDisposable> AcquireAsync(int projectId, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(projectId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        return new Holder(gate);
    }

    private sealed class Holder(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}

/// <summary>
/// Where a round of passes resumes: the last Project each phase finished, null when that phase is over (FR-032).
/// </summary>
public sealed record DriveAccessPosition(int? RevokeAfter = null, int? GrantAfter = null, bool RetryPending = false)
{
    public bool IsOpen => RevokeAfter is not null || GrantAfter is not null || RetryPending;

    /// <summary>
    /// A new revoke sweep when it is due, even while the last round is still granting; a retry that fell due
    /// opens a round only when none is open.
    /// </summary>
    public DriveAccessPosition Start(bool sweepDue, bool retryDue) =>
        RevokeAfter is null && (sweepDue || !IsOpen && retryDue)
            ? this with { RevokeAfter = 0, GrantAfter = GrantAfter ?? 0 }
            : this;
}

/// <summary>Keeps Viewer access on project folders in step with project teams (FR-025 to FR-032).</summary>
public interface IProjectDriveAccessSync
{
    /// <summary>One pass of a round, Project by Project until the budget is spent.</summary>
    Task<DriveAccessPosition> RunAsync(DriveAccessPosition position, TimeSpan budget, CancellationToken ct = default);

    /// <summary>The earliest time a row asks to be tried again, null when none waits.</summary>
    Task<DateTime?> NextDueAsync(CancellationToken ct = default);

    /// <summary>
    /// Takes away access of people who cannot read a file before it reaches a folder.
    /// False while one of those permissions may still be active.
    /// Throws ProjectDriveFolderMisplacedException when the destination path cannot be verified.
    /// </summary>
    Task<bool> ClearForUploadAsync(ProjectDocument document, ProjectDriveFolder target, CancellationToken ct = default);

    Task<IReadOnlyList<DriveFolderAccessItem>> ListProblemsAsync(CancellationToken ct = default);

    Task<bool> RetryAsync(long id, CancellationToken ct = default);
}

public sealed class ProjectDriveAccessSync(
    AppDbContext db,
    IGoogleDriveAdapter drive,
    IGoogleDriveSettingsStore settingsStore,
    ProjectDocumentService documents,
    CompanyEmailRule companyEmail,
    IAuditLogger audit,
    INotificationService notifications,
    ILogger<ProjectDriveAccessSync> logger) : IProjectDriveAccessSync
{
    private const string ReaderRole = "reader";
    private const string PersonType = "user";
    private const string GroupType = "group";
    private const string FolderMimeType = "application/vnd.google-apps.folder";
    private static readonly TimeSpan UnknownShareRecheck = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan UnconfirmedRemovalRetry = TimeSpan.FromMinutes(1);
    private const string NoticeTitle = "Quyền thư mục Drive cần xử lý";
    private const string NoticeBody =
        "Có quyền thư mục dự án trên Drive chưa thu hồi được. Xem danh sách trong Cài đặt → Google Drive.";
    private const string OldFolderNoticeTitle = "Quyền thư mục Drive cũ cần gỡ tay";
    private const string OldFolderNoticeBody =
        "Không mở được thư mục Drive cũ để thu hồi quyền. Xem Nhật ký hệ thống và gỡ quyền trên Drive.";

    private sealed record Folder(int ProjectId, ProjectDocumentCategory Category, string DriveFolderId);

    private sealed record Key(string FolderId, int UserId, string Email);

    private enum AccessPhase { DueRevocations, Revoke, Grant }

    /// <summary>One person who may open one folder; Blocked names why access still cannot be given.</summary>
    private sealed record Wanted(
        Folder Folder, string ProjectCode, string ProjectName, int UserId, string UserName, string Email,
        IReadOnlySet<string> ParentFolderIds, string? Blocked, DateTime? RetryAt = null);

    private GoogleDriveOptions options = new();

    public async Task<DriveAccessPosition> RunAsync(
        DriveAccessPosition position, TimeSpan budget, CancellationToken ct = default)
    {
        options = await settingsStore.GetRuntimeAsync(ct);
        if (!options.Enabled) return new();
        if (!options.SyncFolderAccess && !await db.ProjectDriveAccessGrants.AnyAsync(ct)) return new();
        // With another account connected every lookup answers "not found", which would read as revoked.
        if (!(await drive.CheckConnectionAsync(ct)).IsWritableRoot) return new();
        var deadline = DateTime.UtcNow + budget;

        var checkedThrough = DateTime.UtcNow;
        await WalkDueRevocationsAsync(DateTime.MinValue, checkedThrough, ct);

        // Revocations across every Project that has a row come before any new grant.
        if (position.RevokeAfter is int revoked)
        {
            var withRows = await db.ProjectDriveAccessGrants.Where(row => row.OperationalProjectId > revoked)
                .Select(row => row.OperationalProjectId).Distinct().OrderBy(id => id).ToListAsync(ct);
            var resume = await WalkAsync(withRows, AccessPhase.Revoke, deadline, null, ct);
            if (resume is not null) return position with { RevokeAfter = resume };
            position = position with { RevokeAfter = null };
        }
        // The scan may have crossed another retry time, including for a Project behind its cursor.
        var now = DateTime.UtcNow;
        await WalkDueRevocationsAsync(checkedThrough, now, ct);
        var nextRevokeAt = await RevocationRetries()
            .Where(row => row.NextAttemptAt > now).MinAsync(row => row.NextAttemptAt, ct);
        var due = await DueProjectsAsync(db.ProjectDriveAccessGrants.Where(row => row.NextAttemptAt <= now), ct);
        var retryPhase = options.SyncFolderAccess ? AccessPhase.Grant : AccessPhase.Revoke;
        if (await WalkAsync(due, retryPhase, deadline, nextRevokeAt, ct) is not null)
            return position with { RetryPending = true };
        if (!options.SyncFolderAccess) return new();
        if (position.GrantAfter is not int granted) return new();
        var withFolders = await db.ProjectDriveFolders
            .Where(folder => folder.MissingSince == null && folder.OperationalProjectId > granted)
            .Select(folder => folder.OperationalProjectId).Distinct().OrderBy(id => id).ToListAsync(ct);
        return new(null, await WalkAsync(withFolders, AccessPhase.Grant, deadline, nextRevokeAt, ct));
    }

    private IQueryable<ProjectDriveAccessGrant> RevocationRetries() =>
        db.ProjectDriveAccessGrants.Where(row => row.Status == DriveAccessStatus.Revoking ||
            row.Status == DriveAccessStatus.Granted ||
            row.Status == DriveAccessStatus.Granting && row.PermissionId != null);

    private static Task<List<int>> DueProjectsAsync(IQueryable<ProjectDriveAccessGrant> rows, CancellationToken ct) =>
        rows.GroupBy(row => row.OperationalProjectId)
            .OrderBy(group => group.Min(row => row.NextAttemptAt)).ThenBy(group => group.Key)
            .Select(group => group.Key).ToListAsync(ct);

    private async Task WalkDueRevocationsAsync(DateTime after, DateTime through, CancellationToken ct)
    {
        var projects = await DueProjectsAsync(
            RevocationRetries().Where(row => row.NextAttemptAt > after && row.NextAttemptAt <= through), ct);
        await WalkAsync(projects, AccessPhase.DueRevocations, through, null, ct);
    }

    /// <summary>
    /// Handles Projects one at a time and releases each before the next. Returns the Project to resume after
    /// when the budget is spent, null when the list is done. At least one is handled, so a walk never stalls.
    /// </summary>
    private async Task<int?> WalkAsync(
        IReadOnlyList<int> projectIds, AccessPhase phase, DateTime deadline, DateTime? nextRevokeAt, CancellationToken ct)
    {
        for (var index = 0; index < projectIds.Count; index++)
        {
            if (phase == AccessPhase.Grant && nextRevokeAt <= DateTime.UtcNow) return projectIds[index] - 1;
            using var hold = await ProjectDriveAccessLock.AcquireAsync(projectIds[index], ct);
            var finished = true;
            try
            {
                finished = await SyncProjectAsync(projectIds[index], phase, deadline, nextRevokeAt, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                logger.LogError(exception, "Drive folder access of project {ProjectId} failed, others continue",
                    projectIds[index]);
                await PostponeAsync(projectIds[index], ct);
            }
            db.ChangeTracker.Clear();
            // Left part way: the next pass takes the same Project again.
            if (!finished) return projectIds[index] - 1;
            if (phase != AccessPhase.DueRevocations && DateTime.UtcNow >= deadline && index < projectIds.Count - 1)
                return projectIds[index];
        }
        return null;
    }

    // Its overdue rows would otherwise open a new round on every loop without getting anywhere.
    private async Task PostponeAsync(int projectId, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var now = DateTime.UtcNow;
        var overdue = await db.ProjectDriveAccessGrants
            .Where(row => row.OperationalProjectId == projectId && row.NextAttemptAt <= now).ToListAsync(ct);
        foreach (var row in overdue) row.NextAttemptAt = now.AddMinutes(5);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Takes back what a Project's people may no longer open and, with grant, gives what is missing.
    /// False when the budget ran out or a revocation retry became due before a grant.
    /// </summary>
    private async Task<bool> SyncProjectAsync(
        int projectId, AccessPhase phase, DateTime deadline, DateTime? nextRevokeAt, CancellationToken ct)
    {
        var grant = phase == AccessPhase.Grant;
        var query = phase == AccessPhase.DueRevocations
            ? RevocationRetries().Where(row => row.NextAttemptAt <= deadline)
            : db.ProjectDriveAccessGrants;
        var rows = await query.Where(row => row.OperationalProjectId == projectId).ToListAsync(ct);
        var folders = await db.ProjectDriveFolders.AsNoTracking()
            .Where(folder => folder.OperationalProjectId == projectId && folder.MissingSince == null)
            .Select(folder => new Folder(folder.OperationalProjectId, folder.Category, folder.DriveFolderId))
            .ToListAsync(ct);
        // People who could not be judged because Drive would not list a folder.
        var unread = new Dictionary<Key, Wanted>();
        var wanted = options.SyncFolderAccess
            ? await BuildWantedAsync(folders, unread, grant ? null : rows.Select(row => row.UserId).ToHashSet(), ct)
            : new Dictionary<Key, Wanted>();

        var rechecks = new List<ProjectDriveAccessGrant>();
        var lookedUp = false;
        var finished = true;
        foreach (var row in rows.OrderBy(IsUnconfirmedGrant)
            .ThenBy(row => IsUnconfirmedGrant(row) ? row.NextAttemptAt ?? row.CreatedAt : DateTime.MinValue)
            .ThenBy(row => Depth(row.Category)))
        {
            if (IsGroupRefused(row))
            {
                await DropStaleRefusalAsync(row, ct);
                continue;
            }
            // Taking back a group's share is a revocation: it waits for neither the grant phase nor the
            // folder listing.
            if (row is { Status: DriveAccessStatus.Granting, PermissionId: not null })
            {
                if (!(row.NextAttemptAt > DateTime.UtcNow))
                    await SafelyAsync(row, revoking: true, () => GrantAsync(row, ct), ct);
                continue;
            }
            if (unread.ContainsKey(KeyOf(row))) continue;
            var entry = wanted.GetValueOrDefault(KeyOf(row));
            if (entry is { Blocked: null }) continue;
            if (entry is not null && row.Status == DriveAccessStatus.Failed)
            {
                // Also drops the due time of a Retry, which would otherwise run a pass on every loop.
                if (row.Error != entry.Blocked || row.NextAttemptAt is not null)
                {
                    var changed = row.Error != entry.Blocked;
                    row.Error = entry.Blocked;
                    row.NextAttemptAt = null;
                    await SafelyAsync(row, revoking: true, () => SaveAsync(row, ct), ct);
                    if (changed) AuditBlocked(row);
                }
                continue;
            }
            if (IsUnconfirmedGrant(row))
            {
                if (row.NextAttemptAt > DateTime.UtcNow) continue;
                // At least one per pass, or a folder listing that eats the budget would stall every later Project.
                if (lookedUp && DateTime.UtcNow >= deadline)
                {
                    finished = false;
                    break;
                }
                lookedUp = true;
            }
            await SafelyAsync(row, revoking: true, () => RemoveAsync(row, rechecks, ct), ct);
        }
        await ConfirmRemovedAsync(rechecks, ct);
        if (!finished) return false;
        if (!grant) return true;

        var current = (await db.ProjectDriveAccessGrants.Where(row => row.OperationalProjectId == projectId)
            .ToListAsync(ct)).ToDictionary(KeyOf);
        var made = lookedUp;
        foreach (var (key, entry) in wanted.OrderBy(item => Depth(item.Value.Folder.Category)))
        {
            var row = current.GetValueOrDefault(key);
            if (entry.Blocked is not null)
            {
                if (row is null) await AddBlockedAsync(entry, ct);
                continue;
            }
            if (row is null && HasGrantedParent(entry, current.Values)) continue;
            // A large Project stops part way. A new grant leaves a row and a due retry is rescheduled, so the
            // next pass moves on.
            // An interrupted grant has no due time but still calls Drive.
            if (row is null || row.NextAttemptAt <= DateTime.UtcNow || AwaitsChange(row) ||
                row is { Status: DriveAccessStatus.Granting or DriveAccessStatus.Revoking, NextAttemptAt: null })
            {
                var now = DateTime.UtcNow;
                if (nextRevokeAt <= now || made && now >= deadline) return false;
                made = true;
            }
            if (row is null)
            {
                row = NewRow(entry);
                db.ProjectDriveAccessGrants.Add(row);
                current[key] = row;
                await SafelyAsync(row, revoking: false, () => GrantAsync(row, ct, nextRevokeAt), ct);
            }
            else await SafelyAsync(row, revoking: false, () => KeepAsync(row, entry, current.Values, nextRevokeAt, ct), ct);
            if (nextRevokeAt <= DateTime.UtcNow) return false;
        }
        // Their existing access stays as it is; those still waiting are shown why.
        foreach (var (key, entry) in unread)
        {
            if (!current.TryGetValue(key, out var row))
            {
                if (!HasGrantedParent(entry, current.Values)) await AddBlockedAsync(entry, ct);
            }
            // A due row would otherwise start a pass on every loop while the listing fails.
            else if (row.NextAttemptAt <= DateTime.UtcNow ||
                row is { Status: DriveAccessStatus.Failed, NextAttemptAt: null } && !IsGroupRefused(row))
            {
                var changed = row.Status == DriveAccessStatus.Failed && !IsGroupRefused(row) && row.Error != entry.Blocked;
                var exhausted = row is { Status: DriveAccessStatus.Failed, NextAttemptAt: null } &&
                    row.Attempts >= ProjectDocumentService.MaxSyncAttempts;
                if (exhausted && !changed) continue;
                if (changed) row.Error = entry.Blocked;
                if (!exhausted) row.NextAttemptAt = entry.RetryAt;
                await SafelyAsync(row, revoking: false, () => SaveAsync(row, ct), ct);
                if (changed) AuditBlocked(row);
            }
        }
        return true;
    }

    private static bool IsUnconfirmedGrant(ProjectDriveAccessGrant row) =>
        row is { Status: DriveAccessStatus.Granting, PermissionId: null };

    public async Task<DateTime?> NextDueAsync(CancellationToken ct = default) =>
        await db.ProjectDriveAccessGrants.MinAsync(row => row.NextAttemptAt, ct);

    public async Task<bool> ClearForUploadAsync(
        ProjectDocument document, ProjectDriveFolder target, CancellationToken ct = default)
    {
        options = await settingsStore.GetRuntimeAsync(ct);
        // With the switch off and nothing of the system's still out, there is no access to take back.
        if (!options.SyncFolderAccess && !await db.ProjectDriveAccessGrants.AnyAsync(row =>
                row.Status == DriveAccessStatus.Granting || row.Status == DriveAccessStatus.Granted ||
                row.Status == DriveAccessStatus.Revoking, ct)) return true;
        var affected = await DestinationAncestryAsync(target.DriveFolderId, ct);
        // The caller holds this Project's gate. A folder under another Project needs manual correction.
        if (affected is null || await db.ProjectDriveFolders.AnyAsync(folder =>
                affected.Contains(folder.DriveFolderId) &&
                folder.OperationalProjectId != document.OperationalProjectId, ct))
        {
            await NotifyMisplacedFolderAsync(document.OperationalProjectId, target, ct);
            throw new ProjectDriveFolderMisplacedException();
        }
        var rows = await db.ProjectDriveAccessGrants
            .Where(row => affected.Contains(row.DriveFolderId) && row.Status != DriveAccessStatus.Failed)
            .ToListAsync(ct);
        if (rows.Count == 0) return true;
        if (rows.Any(row => row.OperationalProjectId != document.OperationalProjectId && HoldsAccess(row))) return false;

        var userIds = rows.Select(row => row.UserId).Distinct().ToList();
        var emails = (await db.Users.AsNoTracking()
                .Where(user => userIds.Contains(user.Id) && user.IsActive)
                .Select(user => new { user.Id, user.Email }).ToListAsync(ct))
            .ToDictionary(user => user.Id, user => Normalize(user.Email));
        var domain = (await companyEmail.GetAsync(ct)).Domain;
        var outsiders = new List<ProjectDriveAccessGrant>();
        foreach (var group in rows.Where(row => row.OperationalProjectId == document.OperationalProjectId)
            .GroupBy(row => row.UserId))
        {
            var allowed = emails.TryGetValue(group.Key, out var email) && CompanyEmailRule.Matches(email, domain) &&
                (await documents.ReadScopeAsync(document.OperationalProjectId, group.Key, ct))
                .DocumentIds.Contains(document.Id);
            // A permission for an address the person no longer has keeps opening the folder (FR-028).
            // So does one being made or taken back: it may be a group's, whose members were never judged.
            outsiders.AddRange(group.Where(row => !allowed || row.Email != email ||
                row.Status is DriveAccessStatus.Granting or DriveAccessStatus.Revoking));
        }
        var rechecks = new List<ProjectDriveAccessGrant>();
        // A row someone else changed meanwhile was not finished, so the file waits for the next try.
        var finished = true;
        foreach (var row in outsiders)
            finished &= await SafelyAsync(row, revoking: true, () => RemoveAsync(row, rechecks, ct), ct);
        finished &= await ConfirmRemovedAsync(rechecks, ct);

        return finished && !outsiders.Any(row => db.Entry(row).State != EntityState.Detached && HoldsAccess(row));
    }

    private async Task<HashSet<string>?> DestinationAncestryAsync(string folderId, CancellationToken ct)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(folderId);
        try
        {
            // Resolves the "root" alias of My Drive too.
            var rootId = (await drive.GetMetadataAsync(options.RootFolderId, ct))?.Id;
            while (pending.TryPop(out var id))
            {
                if (string.IsNullOrWhiteSpace(id) || !seen.Add(id)) return null;
                var folder = await drive.GetMetadataAsync(id, ct);
                if (folder is not { MimeType: FolderMimeType, IsTrashed: false, Parents: not null }) return null;
                // Nothing is shared above the configured root, and the account may not read what is there.
                if (id == rootId) continue;
                foreach (var parent in folder.Parents) pending.Push(parent);
            }
            return rootId is not null && seen.Contains(rootId) ? seen : null;
        }
        // An outage or a lost sign-in is not a misplaced folder: the caller reports it as what it is.
        catch (Exception exception) when (!ct.IsCancellationRequested &&
            GoogleDriveFailure.Classify(exception) == GoogleDriveFailureKind.Permanent)
        {
            logger.LogWarning(exception, "Could not verify the Drive ancestry of folder {FolderId}", folderId);
            return null;
        }
    }

    private async Task NotifyMisplacedFolderAsync(int projectId, ProjectDriveFolder target, CancellationToken ct)
    {
        var code = await db.OperationalProjects.Where(project => project.Id == projectId)
            .Select(project => project.Code).SingleOrDefaultAsync(ct);
        await DriveAdminNotices.SendDailyAsync(db, notifications, logger, $"Thư mục Drive của dự án {code} sai chỗ",
            $"Chưa xác minh được thư mục \"{options.Folders.For(target.Category)}\" nằm trong thư mục gốc và ngoài " +
            "thư mục dự án khác, nên tệp đang chờ. Hãy đưa thư mục về đúng chỗ trên Google Drive.", ct);
    }

    public async Task<IReadOnlyList<DriveFolderAccessItem>> ListProblemsAsync(CancellationToken ct = default)
    {
        var settings = await settingsStore.GetAdminAsync(ct);
        // With the switch off or Drive unusable, every permission still out is shown, not only the failed ones.
        var driveOff = !settings.Enabled || !settings.HasRefreshToken ||
            await db.ProjectDriveAccessGrants.AnyAsync(ct) && !await IsDriveUsableAsync(ct);
        var showAll = driveOff || !settings.SyncFolderAccess;
        var rows = await db.ProjectDriveAccessGrants.AsNoTracking()
            // A refused grant holds nothing, and with Drive off nothing can be retried.
            .Where(row => row.Error != null && !(driveOff && row.Status == DriveAccessStatus.Failed) || showAll &&
                (row.Status == DriveAccessStatus.Granting || row.Status == DriveAccessStatus.Granted ||
                 row.Status == DriveAccessStatus.Revoking))
            .OrderBy(row => row.ProjectCode).ThenBy(row => row.UserName).ThenBy(row => row.Id)
            .ToListAsync(ct);
        var folderIds = rows.Select(row => row.DriveFolderId).Distinct().ToList();
        var links = await db.ProjectDriveFolders.AsNoTracking()
            .Where(folder => folderIds.Contains(folder.DriveFolderId))
            .ToDictionaryAsync(folder => folder.DriveFolderId, folder => folder.DriveWebViewLink, ct);
        return rows.Select(row => new DriveFolderAccessItem(
            row.Id, row.ProjectCode, row.ProjectName, row.UserName, row.Email,
            settings.Folders.For(row.Category), links.GetValueOrDefault(row.DriveFolderId),
            row.Status.ToString(),
            driveOff && HoldsAccess(row) ? DriveAccessReasons.DriveOff : row.Error ?? DriveAccessReasons.RevokePending,
            !driveOff && row.Error != null && !IsGroupRefused(row))).ToList();
    }

    /// <summary>The same test as the worker's: without it nothing is given or taken back.</summary>
    private async Task<bool> IsDriveUsableAsync(CancellationToken ct)
    {
        try
        {
            return (await drive.CheckConnectionAsync(ct)).IsWritableRoot;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Drive cannot be used ({ExceptionType}), listing all folder access still out",
                exception.GetType().Name);
            return false;
        }
    }

    public async Task<bool> RetryAsync(long id, CancellationToken ct = default)
    {
        var row = await db.ProjectDriveAccessGrants.SingleOrDefaultAsync(item => item.Id == id, ct);
        // Only a row on the problem list can be retried. A retry of a group address would share it again.
        if (row?.Error is null || IsGroupRefused(row)) return false;
        row.Attempts = 0;
        row.NextAttemptAt = DateTime.UtcNow;
        await SaveAsync(row, ct);
        return true;
    }

    private async Task<Dictionary<Key, Wanted>> BuildWantedAsync(
        IReadOnlyList<Folder> folders, Dictionary<Key, Wanted> unread, IReadOnlySet<int>? only,
        CancellationToken ct)
    {
        var projectIds = folders.Select(folder => folder.ProjectId).Distinct().ToList();
        var projects = await db.OperationalProjects.AsNoTracking()
            .Where(project => projectIds.Contains(project.Id))
            .Select(project => new { project.Id, project.Code, project.Name, project.ProjectManagerUserId })
            .ToListAsync(ct);
        var now = DateTime.UtcNow;
        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Where(member => projectIds.Contains(member.OperationalProjectId) && member.DesignProjectId == null &&
                member.StartedAt <= now && member.EndedAt == null)
            .Select(member => new { member.OperationalProjectId, member.UserId })
            .ToListAsync(ct);
        var userIds = members.Select(member => member.UserId)
            .Concat(projects.Select(project => project.ProjectManagerUserId ?? 0)).Distinct().ToList();
        var users = await db.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && user.IsActive)
            .Select(user => new { user.Id, user.FullName, user.Email })
            .ToDictionaryAsync(user => user.Id, ct);
        var domain = (await companyEmail.GetAsync(ct)).Domain;
        var wanted = new Dictionary<Key, Wanted>();

        foreach (var project in projects)
        {
            var candidates = members.Where(member => member.OperationalProjectId == project.Id)
                .Select(member => member.UserId)
                .Append(project.ProjectManagerUserId ?? 0)
                .Where(userId => users.ContainsKey(userId) && only?.Contains(userId) != false).Distinct().ToList();
            if (candidates.Count == 0) continue;
            var projectFolders = folders.Where(folder => folder.ProjectId == project.Id).ToList();
            var files = await db.ProjectDocuments.AsNoTracking()
                .Where(item => item.OperationalProjectId == project.Id)
                .Select(item => new { item.Id, item.Category, item.DriveFolderId })
                .ToListAsync(ct);

            var (children, failure, retryAt) = await TryListSubfoldersAsync(projectFolders, ct);

            // shortcut: every round reads each member's documents, fine for hundreds of people;
            // narrow it to changed projects if a revoke sweep takes minutes.
            foreach (var userId in candidates)
            {
                var user = users[userId];
                var email = Normalize(user.Email);
                var scope = await documents.ReadScopeAsync(project.Id, userId, ct);
                foreach (var folder in projectFolders)
                {
                    var subtree = Subtree(folder.Category);
                    if (!subtree.All(scope.Categories.Contains)) continue;
                    var inside = projectFolders.Where(item => subtree.Contains(item.Category))
                        .Select(item => item.DriveFolderId).ToHashSet();
                    // A file still sitting in the folder counts even after it was moved to another category.
                    if (files.Any(file => !scope.DocumentIds.Contains(file.Id) &&
                            (subtree.Contains(file.Category) ||
                             file.DriveFolderId != null && inside.Contains(file.DriveFolderId)))) continue;

                    string? blocked = null;
                    if (!CompanyEmailRule.Matches(email, domain)) blocked = DriveAccessReasons.EmailDomain;
                    else if (children is null) blocked = failure;
                    else if (children.Any(child => inside.Contains(child.ParentId) && !inside.Contains(child.Id)))
                        blocked = DriveAccessReasons.UnknownSubfolder;
                    var judged = children is not null || blocked == DriveAccessReasons.EmailDomain;
                    (judged ? wanted : unread)[new Key(folder.DriveFolderId, userId, email)] = new Wanted(
                        folder, project.Code, project.Name, userId, user.FullName ?? email, email,
                        ParentFolderIds(projectFolders, folder.Category).ToHashSet(), blocked, judged ? null : retryAt);
                }
            }
        }
        return wanted;
    }

    /// <summary>
    /// A folder below that is not a current category folder (an old path, or one made by hand) would
    /// inherit the access. Null when Drive could not be read, with the time to try again.
    /// </summary>
    private async Task<(IReadOnlyList<DriveSubfolder>? Children, string? Failure, DateTime? RetryAt)>
        TryListSubfoldersAsync(
        IReadOnlyList<Folder> folders, CancellationToken ct)
    {
        try
        {
            var ids = folders.Select(folder => folder.DriveFolderId).ToList();
            return (await drive.ListSubfoldersAsync(ids, ct), null, null);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Drive folders of project {ProjectId} could not be listed for access sync",
                folders.FirstOrDefault()?.ProjectId);
            var minutes = GoogleDriveFailure.Classify(exception) == GoogleDriveFailureKind.Transient ? 1 : 5;
            return (null, ReasonOf(exception), DateTime.UtcNow.AddMinutes(minutes));
        }
    }

    private async Task AddBlockedAsync(Wanted entry, CancellationToken ct)
    {
        var row = NewRow(entry);
        row.Error = entry.Blocked;
        // Only a folder that could not be listed is worth trying again on its own.
        row.NextAttemptAt = entry.RetryAt;
        db.ProjectDriveAccessGrants.Add(row);
        await SaveAsync(row, ct);
        AuditBlocked(row);
    }

    private void AuditBlocked(ProjectDriveAccessGrant row) =>
        Audit("drive.folder-access.failed", row, $"Folder access grant blocked: {row.Error}", AuditStatus.Failure);

    private static bool IsGroupRefused(ProjectDriveAccessGrant row) =>
        row is { Status: DriveAccessStatus.Failed, Error: DriveAccessReasons.EmailIsGroup };

    // A refusal is kept while the person still has that address; after that nothing else would remove it.
    private async Task DropStaleRefusalAsync(ProjectDriveAccessGrant row, CancellationToken ct)
    {
        var email = await db.Users.AsNoTracking().Where(user => user.Id == row.UserId)
            .Select(user => user.Email).SingleOrDefaultAsync(ct);
        if (email is null || Normalize(email) != row.Email) await DeleteAsync(row, ct);
    }

    // Refused only until something else changed, so every pass tries it.
    private static bool AwaitsChange(ProjectDriveAccessGrant row) => row.Status == DriveAccessStatus.Failed &&
        row.Error is DriveAccessReasons.EmailDomain or DriveAccessReasons.UnknownSubfolder;

    // A new row starts as Failed: it may only be adopted as ours once a create was actually attempted.
    private static ProjectDriveAccessGrant NewRow(Wanted entry) => new()
    {
        OperationalProjectId = entry.Folder.ProjectId,
        ProjectCode = entry.ProjectCode,
        ProjectName = entry.ProjectName,
        UserId = entry.UserId,
        UserName = entry.UserName,
        Category = entry.Folder.Category,
        DriveFolderId = entry.Folder.DriveFolderId,
        Email = entry.Email,
        Status = DriveAccessStatus.Failed,
    };

    private static bool HasGrantedParent(Wanted entry, IEnumerable<ProjectDriveAccessGrant> rows) =>
        rows.Any(row => row.UserId == entry.UserId && row.Email == entry.Email &&
            row.Status == DriveAccessStatus.Granted && entry.ParentFolderIds.Contains(row.DriveFolderId));

    /// <summary>The person may open the folder and a row already exists.</summary>
    private async Task KeepAsync(
        ProjectDriveAccessGrant row, Wanted entry, IEnumerable<ProjectDriveAccessGrant> rows,
        DateTime? nextRevokeAt, CancellationToken ct)
    {
        var due = row.NextAttemptAt <= DateTime.UtcNow;
        var waiting = row.NextAttemptAt > DateTime.UtcNow;
        switch (row.Status)
        {
            case DriveAccessStatus.Granting when !waiting:
                await GrantAsync(row, ct, nextRevokeAt);
                break;
            case DriveAccessStatus.Failed when due || AwaitsChange(row):
                if (HasGrantedParent(entry, rows)) await DeleteAsync(row, ct);
                else await GrantAsync(row, ct, nextRevokeAt);
                break;
            case DriveAccessStatus.External when due:
                if ((await drive.ListPermissionsAsync(row.DriveFolderId, ct)).Any(item => IsFor(item, row.Email)))
                {
                    Set(row, DriveAccessStatus.External);
                    await ScheduleRecheckAsync(row, ct);
                }
                else await DeleteAsync(row, ct);
                break;
            case DriveAccessStatus.Revoking when !waiting:
                var ours = await FindOursAsync(row, ct);
                if (ours?.Role != ReaderRole)
                {
                    await DeleteAsync(row, ct);
                    break;
                }
                Set(row, DriveAccessStatus.Granting);
                await AcceptAsync(row, ours, ct);
                break;
            case DriveAccessStatus.StillEffective:
                await DeleteAsync(row, ct);
                break;
        }
    }

    private async Task GrantAsync(ProjectDriveAccessGrant row, CancellationToken ct, DateTime? nextRevokeAt = null)
    {
        // A group share of the system's still to go: take it back, never create it again.
        if (row is { Status: DriveAccessStatus.Granting, PermissionId: not null })
        {
            await EndGroupShareAsync(row, ct);
            return;
        }
        var outcomeUnknown = row.Status == DriveAccessStatus.Granting;
        var refusedAddress = await db.ProjectDriveAccessGrants.AnyAsync(other => other.Email == row.Email &&
            other.Status == DriveAccessStatus.Failed && other.Error == DriveAccessReasons.EmailIsGroup, ct);
        if (!outcomeUnknown && refusedAddress)
        {
            await RefuseGroupAsync(row, ct);
            return;
        }
        var existing = await drive.ListPermissionsAsync(row.DriveFolderId, ct);
        var present = existing.FirstOrDefault(item => IsFor(item, row.Email));
        if (present is not null)
        {
            if (outcomeUnknown && present.Role == ReaderRole && !present.InheritedOnly && !WasThere(row, present.Id))
            {
                await AcceptAsync(row, present, ct);
                return;
            }
            Set(row, DriveAccessStatus.External);
            row.PermissionId = null;
            await ScheduleRecheckAsync(row, ct);
            return;
        }
        if (refusedAddress)
        {
            if (await HasUnknownShareAsync(row, existing, ct))
                await KeepWaitingAsync(row, UnknownShareRecheck, "An unknown share may belong to this address", ct);
            else await RefuseGroupAsync(row, ct);
            return;
        }

        if (nextRevokeAt <= DateTime.UtcNow) return;
        // Recorded before the call, so a permission created just before a crash is still known to be ours,
        // and one that was already there is never taken for ours, however many retries it takes.
        if (!outcomeUnknown)
            row.IdsBeforeGrant = string.Join(' ', existing.Where(item => !item.InheritedOnly).Select(item => item.Id));
        Set(row, DriveAccessStatus.Granting);
        await SaveAsync(row, ct);
        DrivePermission made;
        try
        {
            made = await drive.GrantReaderAsync(row.DriveFolderId, row.Email, ct);
        }
        catch (Exception exception) when (!outcomeUnknown &&
            GoogleDriveFailure.Classify(exception) != GoogleDriveFailureKind.Transient)
        {
            // Drive refused the first create, so there is nothing of ours on the folder.
            row.Status = DriveAccessStatus.Failed;
            throw;
        }
        // Drive answered with a share that was already there, under another address of the same account.
        if (WasThere(row, made.Id))
        {
            Set(row, DriveAccessStatus.External);
            row.PermissionId = null;
            await ScheduleRecheckAsync(row, ct);
            return;
        }
        await AcceptAsync(row, made, ct);
    }

    /// <summary>Keeps a permission the system made for a person; one made for a group is taken back.</summary>
    private async Task AcceptAsync(ProjectDriveAccessGrant row, DrivePermission made, CancellationToken ct)
    {
        if (made.Type == PersonType)
        {
            await MarkGrantedAsync(row, made.Id, ct);
            return;
        }
        // The id stays on the row until Drive confirms, so a failed revoke is tried again.
        row.PermissionId = made.Id;
        await SaveAsync(row, ct);
        await TakeBackGroupAsync(row, made.Id, ct);
    }

    // By id: Drive may show a group's share under another address than the one recorded.
    private async Task EndGroupShareAsync(ProjectDriveAccessGrant row, CancellationToken ct)
    {
        var listed = await drive.ListPermissionsAsync(row.DriveFolderId, ct);
        // Listed only as inherited, the system's own share is gone: what is left is someone else's (FR-029).
        var share = listed.FirstOrDefault(item => item.Id == row.PermissionId && !item.InheritedOnly);
        if (share is not null && share.Role != ReaderRole) await MarkStillSharedAsync(row, ct);
        else await TakeBackGroupAsync(row, share?.Id, ct);
    }

    private async Task TakeBackGroupAsync(ProjectDriveAccessGrant row, string? permissionId, CancellationToken ct)
    {
        if (permissionId is not null)
        {
            await drive.RevokePermissionAsync(row.DriveFolderId, permissionId, ct);
            // Drive answers "not found" for a removal it did not make too; the next try looks again.
            if ((await drive.ListPermissionsAsync(row.DriveFolderId, ct))
                .Any(item => item.Id == row.PermissionId && !item.InheritedOnly))
            {
                await KeepWaitingAsync(row, UnconfirmedRemovalRetry, "Group access removal not confirmed", ct);
                return;
            }
        }
        await RefuseGroupAsync(row, ct);
        Audit("drive.folder-access.revoke", row, "Group access removed");
    }

    private async Task RefuseGroupAsync(ProjectDriveAccessGrant row, CancellationToken ct)
    {
        row.PermissionId = null;
        Set(row, DriveAccessStatus.Failed, DriveAccessReasons.EmailIsGroup);
        await SaveAsync(row, ct);
        AuditBlocked(row);
    }

    private async Task MarkGrantedAsync(ProjectDriveAccessGrant row, string permissionId, CancellationToken ct)
    {
        Set(row, DriveAccessStatus.Granted);
        row.PermissionId = permissionId;
        row.Attempts = 0;
        await SaveAsync(row, ct);
        Audit("drive.folder-access.grant", row, "Viewer access granted");
    }

    /// <summary>The person may not open the folder: take back only what the system gave.</summary>
    private async Task RemoveAsync(
        ProjectDriveAccessGrant row, List<ProjectDriveAccessGrant> rechecks, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        switch (row.Status)
        {
            case DriveAccessStatus.Failed:
                await DeleteAsync(row, ct);
                return;
            case DriveAccessStatus.External:
                if ((await drive.ListPermissionsAsync(row.DriveFolderId, ct)).Any(item => IsFor(item, row.Email)))
                    await MarkStillSharedAsync(row, ct);
                else await DeleteAsync(row, ct);
                return;
            case DriveAccessStatus.StillEffective:
                if (row.NextAttemptAt > now) return;
                // By id too: a raised share may be listed under another address.
                if ((await drive.ListPermissionsAsync(row.DriveFolderId, ct)).Any(item =>
                        Opens(item, row.Email) || item.Id == row.PermissionId))
                {
                    Set(row, DriveAccessStatus.StillEffective, DriveAccessReasons.StillShared);
                    await ScheduleRecheckAsync(row, ct);
                }
                else await DeleteAsync(row, ct);
                return;
            case DriveAccessStatus.Granting when row.PermissionId is not null:
                // A failed removal waits for its retry.
                if (row.NextAttemptAt > now) return;
                await EndGroupShareAsync(row, ct);
                return;
            case DriveAccessStatus.Granting:
                if (row.NextAttemptAt > now) return;
                var listed = await drive.ListPermissionsAsync(row.DriveFolderId, ct);
                var made = listed.FirstOrDefault(item => IsFor(item, row.Email) && item.Role == ReaderRole &&
                    !item.InheritedOnly && !WasThere(row, item.Id));
                if (made is null)
                {
                    if (await HasUnknownShareAsync(row, listed, ct))
                        await KeepWaitingAsync(row, UnknownShareRecheck, "An unknown share may be this person's", ct);
                    else await DeleteAsync(row, ct);
                    return;
                }
                // Revoking at once: a Granting row with an id means a group share.
                row.PermissionId = made.Id;
                row.Status = DriveAccessStatus.Revoking;
                break;
            case DriveAccessStatus.Revoking when row.NextAttemptAt > now:
                return;
        }

        var ours = await FindOursAsync(row, ct);
        // A role raised by hand is someone's decision; it stays and Admin is told.
        if (ours is not null && ours.Role != ReaderRole)
        {
            await MarkStillSharedAsync(row, ct);
            return;
        }
        // A removal Drive has not confirmed keeps its reason, so it is not reported again on every try.
        if (row.Status != DriveAccessStatus.Revoking) Set(row, DriveAccessStatus.Revoking);
        row.NextAttemptAt = null;
        await SaveAsync(row, ct);
        if (ours is not null) await drive.RevokePermissionAsync(row.DriveFolderId, ours.Id, ct);
        rechecks.Add(row);
    }

    private static bool WasThere(ProjectDriveAccessGrant row, string permissionId) =>
        row.IdsBeforeGrant?.Split(' ').Contains(permissionId) == true;

    // A create that got no answer may sit under the account's other address, which the email cannot find.
    private async Task<bool> HasUnknownShareAsync(
        ProjectDriveAccessGrant row, IReadOnlyList<DrivePermission> listed, CancellationToken ct)
    {
        var others = await db.ProjectDriveAccessGrants.AsNoTracking()
            .Where(other => other.DriveFolderId == row.DriveFolderId && other.Id != row.Id &&
                other.PermissionId != null)
            .Select(other => other.PermissionId).ToListAsync(ct);
        return listed.Any(item => item.Type is PersonType or GroupType && item.Role == ReaderRole &&
            !item.InheritedOnly &&
            !WasThere(row, item.Id) &&
            !others.Contains(item.Id));
    }

    // The row stays, so files wait, until Drive stops listing the share.
    private async Task KeepWaitingAsync(
        ProjectDriveAccessGrant row, TimeSpan delay, string message, CancellationToken ct)
    {
        var changed = row.Error != DriveAccessReasons.StillShared;
        Set(row, row.Status, DriveAccessReasons.StillShared);
        row.NextAttemptAt = DateTime.UtcNow + delay;
        await SaveAsync(row, ct);
        if (!changed) return;
        Audit("drive.folder-access.still-shared", row, message, AuditStatus.Failure);
        await DriveAdminNotices.SendDailyAsync(db, notifications, logger, NoticeTitle, NoticeBody, ct);
    }

    private async Task<DrivePermission?> FindOursAsync(ProjectDriveAccessGrant row, CancellationToken ct) =>
        (await drive.ListPermissionsAsync(row.DriveFolderId, ct))
            .FirstOrDefault(item => item.Id == row.PermissionId && !item.InheritedOnly);

    // After every revoke of the pass, so access inherited from a parent folder is already gone.
    private async Task<bool> ConfirmRemovedAsync(IEnumerable<ProjectDriveAccessGrant> rows, CancellationToken ct)
    {
        var finished = true;
        foreach (var row in rows)
        {
            finished &= await SafelyAsync(row, revoking: true, async () =>
            {
                var listed = await drive.ListPermissionsAsync(row.DriveFolderId, ct);
                // Drive answers "not found" for a removal it did not make too, and may list the share under
                // another address.
                if (listed.Any(item => item.Id == row.PermissionId && !item.InheritedOnly))
                {
                    await KeepWaitingAsync(row, UnconfirmedRemovalRetry, "Access removal not confirmed", ct);
                    return;
                }
                var stillOpens = listed.Any(item => Opens(item, row.Email) || item.Id == row.PermissionId);
                Audit("drive.folder-access.revoke", row, "System access revoked");
                if (stillOpens) await MarkStillSharedAsync(row, ct);
                else await DeleteAsync(row, ct);
            }, ct);
        }
        return finished;
    }

    private async Task MarkStillSharedAsync(ProjectDriveAccessGrant row, CancellationToken ct)
    {
        var changed = row.Status != DriveAccessStatus.StillEffective;
        Set(row, DriveAccessStatus.StillEffective, DriveAccessReasons.StillShared);
        await ScheduleRecheckAsync(row, ct);
        if (changed)
            Audit("drive.folder-access.still-shared", row, "Access is still effective", AuditStatus.Failure);
        await DriveAdminNotices.SendDailyAsync(db, notifications, logger, NoticeTitle, NoticeBody, ct);
    }

    private async Task ScheduleRecheckAsync(ProjectDriveAccessGrant row, CancellationToken ct)
    {
        row.NextAttemptAt = DateTime.UtcNow.AddHours(options.FileCheckIntervalHours);
        await SaveAsync(row, ct);
    }

    /// <summary>False when someone else changed the row (Retry); the next pass reads it again.</summary>
    private async Task<bool> SafelyAsync(
        ProjectDriveAccessGrant row, bool revoking, Func<Task> action, CancellationToken ct)
    {
        try
        {
            await action();
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(row).State = EntityState.Detached;
            return false;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            try
            {
                await RecordFailureAsync(row, revoking, exception, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(row).State = EntityState.Detached;
                return false;
            }
        }
        return true;
    }

    private static string ReasonOf(Exception exception) => GoogleDriveFailure.Classify(exception) switch
    {
        GoogleDriveFailureKind.Transient => DriveAccessReasons.Transient,
        GoogleDriveFailureKind.Connection => DriveAccessReasons.Configuration,
        _ => (exception as GoogleApiException)?.HttpStatusCode switch
        {
            System.Net.HttpStatusCode.Forbidden => DriveAccessReasons.PermissionDenied,
            System.Net.HttpStatusCode.NotFound => DriveAccessReasons.FolderMissing,
            System.Net.HttpStatusCode.BadRequest => DriveAccessReasons.NotFound,
            _ => DriveAccessReasons.Configuration,
        },
    };

    private async Task RecordFailureAsync(
        ProjectDriveAccessGrant row, bool revoking, Exception exception, CancellationToken ct)
    {
        var status = (exception as GoogleApiException)?.HttpStatusCode;
        // Drive answers 404 both for a folder that is gone and for one this account can no longer see. A bound
        // folder keeps its row and is retried below. An unbound one (an old root, or one kept when its Project
        // was deleted) has nothing left to retry from, so it is closed and Admin removes the access by hand.
        if (revoking && status == System.Net.HttpStatusCode.NotFound &&
            !await db.ProjectDriveFolders.AnyAsync(folder => folder.DriveFolderId == row.DriveFolderId, ct))
        {
            var gone = await db.HardDeleteItems.AnyAsync(item => item.Kind == HardDeleteItemKind.DriveFolder &&
                item.Status == HardDeleteItemStatus.Completed && item.ActionIdentifier == row.DriveFolderId &&
                item.LastErrorCode != HardDeleteItem.DriveNotFoundCode, ct);
            Audit("drive.folder-access.revoke", row,
                gone ? "Folder is gone, record closed"
                    : $"Old folder {row.DriveFolderId} cannot be opened, remove the access on Drive by hand",
                gone ? AuditStatus.Success : AuditStatus.Failure);
            await DeleteAsync(row, ct);
            if (!gone)
                await DriveAdminNotices.SendDailyAsync(
                    db, notifications, logger, OldFolderNoticeTitle, OldFolderNoticeBody, ct);
            return;
        }

        var kind = GoogleDriveFailure.Classify(exception);
        logger.LogWarning(exception, "Drive folder access {Action} failed for row {RowId} ({Kind})",
            revoking ? "revoke" : "grant", row.Id, kind);
        row.Error = ReasonOf(exception);
        if (kind == GoogleDriveFailureKind.Permanent) row.Attempts++;
        var delay = kind switch
        {
            GoogleDriveFailureKind.Transient => TimeSpan.FromMinutes(1),
            GoogleDriveFailureKind.Connection => TimeSpan.FromMinutes(5),
            _ => ProjectDriveSyncProcessor.Backoff(row.Attempts),
        };
        row.NextAttemptAt = DateTime.UtcNow.Add(delay);
        if (revoking && row.Status == DriveAccessStatus.Granted) row.Status = DriveAccessStatus.Revoking;
        // A grant the folder refuses stops after three tries. A row that may hold a permission
        // (Granting or a revoke) is never given up.
        if (!revoking && row.Status == DriveAccessStatus.Failed && kind == GoogleDriveFailureKind.Permanent &&
            row.Attempts >= ProjectDocumentService.MaxSyncAttempts) row.NextAttemptAt = null;
        await SaveAsync(row, ct);
        Audit("drive.folder-access.failed", row, $"Folder access {(revoking ? "revoke" : "grant")} failed: {row.Error}",
            AuditStatus.Failure);
        if (revoking && kind != GoogleDriveFailureKind.Transient)
            await DriveAdminNotices.SendDailyAsync(db, notifications, logger, NoticeTitle, NoticeBody, ct);
    }

    private async Task SaveAsync(ProjectDriveAccessGrant row, CancellationToken ct)
    {
        row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task DeleteAsync(ProjectDriveAccessGrant row, CancellationToken ct)
    {
        // A row that was never saved only needs to be forgotten.
        if (db.Entry(row).State == EntityState.Added) db.Entry(row).State = EntityState.Detached;
        else db.ProjectDriveAccessGrants.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    private void Audit(string action, ProjectDriveAccessGrant row, string message, string status = AuditStatus.Success) =>
        audit.Log(new AuditEvent
        {
            Action = action,
            ResourceType = EntityTypes.OperationalProject,
            ResourceId = row.OperationalProjectId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Message = $"{message}: user #{row.UserId}, {row.Category}, project {row.ProjectCode}.",
            Status = status,
            TargetSystem = "GoogleDrive",
            Channel = "worker",
        });

    private static void Set(ProjectDriveAccessGrant row, DriveAccessStatus status, string? error = null)
    {
        row.Status = status;
        row.Error = error;
        row.NextAttemptAt = null;
    }

    /// <summary>Whether a permission the system made may be on the folder.</summary>
    private static bool HoldsAccess(ProjectDriveAccessGrant row) =>
        row.Status is DriveAccessStatus.Granting or DriveAccessStatus.Granted or DriveAccessStatus.Revoking;

    private static Key KeyOf(ProjectDriveAccessGrant row) => new(row.DriveFolderId, row.UserId, row.Email);

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();

    private static bool IsFor(DrivePermission permission, string email) =>
        string.Equals(permission.Email, email, StringComparison.OrdinalIgnoreCase);

    private static bool Opens(DrivePermission permission, string email) =>
        permission.Type is "anyone" or "domain" || IsFor(permission, email);

    private int Depth(ProjectDocumentCategory category) => options.Folders.SegmentsFor(category).Count;

    /// <summary>The category and every category whose configured folder sits inside its folder.</summary>
    private IReadOnlySet<ProjectDocumentCategory> Subtree(ProjectDocumentCategory category)
    {
        var path = options.Folders.PathFor(category);
        return Enum.GetValues<ProjectDocumentCategory>()
            .Where(other => other != ProjectDocumentCategory.Unclassified && (other == category ||
                options.Folders.PathFor(other).StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)))
            .ToHashSet();
    }

    private IEnumerable<string> ParentFolderIds(IEnumerable<Folder> folders, ProjectDocumentCategory category)
    {
        var path = options.Folders.PathFor(category);
        return folders.Where(folder => folder.Category != category &&
                path.StartsWith(options.Folders.PathFor(folder.Category) + "/", StringComparison.OrdinalIgnoreCase))
            .Select(folder => folder.DriveFolderId);
    }
}
