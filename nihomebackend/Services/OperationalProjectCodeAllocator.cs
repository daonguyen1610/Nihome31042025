using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Allocates PJ-{year}-{seq} codes. Shared by the project screen, by the lead
/// conversion that opens a project together with its opportunity, and by the Cổng 1
/// approval that issues the real code, so all paths serialize on the same SQL Server
/// application lock. A project opened from a lead carries a TMP-{year}-{seq} code
/// until its opportunity passes Cổng 1 (NICON answer 1, 19/11/2026).
/// </summary>
internal static class OperationalProjectCodeAllocator
{
    public static bool IsSqlServer(AppDbContext db) => string.Equals(
        db.Database.ProviderName,
        "Microsoft.EntityFrameworkCore.SqlServer",
        StringComparison.Ordinal);

    /// <summary>
    /// Takes the per-year allocation lock inside the caller's open transaction.
    /// The lock is owned by that transaction and released when it ends.
    /// </summary>
    public static async Task AcquireLockAsync(AppDbContext db, int year, CancellationToken ct)
    {
        if (!IsSqlServer(db) || db.Database.CurrentTransaction is null) return;

        var resource = $"operational-project-code-{year}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = {resource},
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 15000;
            IF @result < 0
                THROW 51000, 'Unable to acquire the project code allocation lock.', 1;
            """, ct);
    }

    public const string TemporaryPrefix = "TMP-";
    public const string GateOneReason = "Cấp mã dự án khi cơ hội qua Cổng 1";

    public static bool IsTemporary(string code) => code.StartsWith(TemporaryPrefix, StringComparison.Ordinal);

    public static Task<string> NextCodeAsync(AppDbContext db, int year, CancellationToken ct) =>
        SequentialCodes.NextAsync(db.OperationalProjects.Select(project => project.Code), $"PJ-{year}-", 4, ct);

    public static Task<string> NextTemporaryCodeAsync(AppDbContext db, int year, CancellationToken ct) =>
        SequentialCodes.NextAsync(db.OperationalProjects.Select(project => project.Code), $"{TemporaryPrefix}{year}-", 4, ct);

    /// <summary>
    /// Replaces a temporary code with the next PJ code and records the change like an administrator's
    /// rename (the Drive folders follow through the same pending rename). Does nothing for a project that
    /// already has a real code. The caller holds the allocation lock and saves.
    /// </summary>
    public static async Task IssueGateOneCodeAsync(AppDbContext db, int projectId, int decidedByUserId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.FirstOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null || !IsTemporary(project.Code)) return;
        var now = DateTime.UtcNow;
        var oldCode = project.Code;
        project.Code = await NextCodeAsync(db, await DisplaySettings.YearAsync(db, ct), ct);
        project.UpdatedAt = now;
        project.UpdatedByUserId = decidedByUserId;
        var hasDriveFolders = await db.ProjectDriveFolders.AsNoTracking()
            .AnyAsync(item => item.OperationalProjectId == projectId, ct);
        db.OperationalProjectCodeChanges.Add(new OperationalProjectCodeChange
        {
            OperationalProjectId = projectId,
            OldCode = oldCode,
            NewCode = project.Code,
            Reason = GateOneReason,
            DriveRenameStatus = hasDriveFolders ? ProjectDriveRenameStatus.Pending : ProjectDriveRenameStatus.NotRequired,
            ChangedByUserId = decidedByUserId,
            ChangedAt = now,
        });
    }
}
