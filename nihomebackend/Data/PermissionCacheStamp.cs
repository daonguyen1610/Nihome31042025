using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Data;

/// <summary>
/// Marks every cached permission set stale. <see cref="AppDbContext"/> calls
/// <see cref="Invalidate"/> after a save that touched a row <c>PermissionService.GetForUserAsync</c>
/// reads (keep <see cref="Watched"/> in step with that method). The stamp is static so any context, including one built outside DI, evicts the cache;
/// a stamp shared by several hosts only evicts more than needed.
/// </summary>
public static class PermissionCacheStamp
{
    // The rows GetForUserAsync reads. A value lists the properties that matter on an update;
    // null means any change counts. An added or deleted row always counts.
    private static readonly Dictionary<Type, string[]?> Watched = new()
    {
        [typeof(ApplicationUser)] =
        [
            nameof(ApplicationUser.IsActive), nameof(ApplicationUser.Role),
            nameof(ApplicationUser.RoleEntityId), nameof(ApplicationUser.DepartmentRoleGroupId),
        ],
        [typeof(Role)] = null,
        [typeof(RolePermission)] = null,
        [typeof(Permission)] = null,
        [typeof(OperationalProject)] =
            [nameof(OperationalProject.ProjectManagerUserId), nameof(OperationalProject.CreatedByUserId)],
        [typeof(OperationalProjectMember)] = null,
        [typeof(OperationalProjectMemberRole)] = null,
        [typeof(DesignProject)] =
        [
            nameof(DesignProject.ProjectManagerUserId), nameof(DesignProject.DesignLeadUserId),
            nameof(DesignProject.OperationalProjectId),
        ],
        [typeof(ProjectScheduleRevision)] =
            [nameof(ProjectScheduleRevision.Status), nameof(ProjectScheduleRevision.ApproverUserId)],
    };

    private static CancellationTokenSource stale = new();

    public static CancellationToken Token => stale.Token;

    public static void Invalidate() => Interlocked.Exchange(ref stale, new CancellationTokenSource()).Cancel();

    public static bool IsAffectedBy(ChangeTracker tracker) =>
        tracker.Entries().Any(entry => entry.State != EntityState.Unchanged && entry.State != EntityState.Detached &&
            Watched.TryGetValue(entry.Metadata.ClrType, out var properties) && Matters(entry, properties));

    private static bool Matters(EntityEntry entry, string[]? properties) =>
        entry.State != EntityState.Modified || properties is null ||
        entry.Properties.Any(property => property.IsModified && properties.Contains(property.Metadata.Name));
}
