using System.Collections.Frozen;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed class PermissionService(AppDbContext db) : IPermissionService
{
    private const string OperationalProjectViewCode = "operations.projects.view";

    /// <summary>
    /// Route-level <c>[RequirePermission]</c> runs before the membership check
    /// inside each design endpoint, so a project member whose role lacks the
    /// design view codes would get 403 even though the endpoint would admit
    /// them.
    /// </summary>
    private static readonly string[] DesignViewCodes =
    [
        "design.projects.view",
        "design.concepts.view",
        "design.basic.view",
        "design.shop.view",
        "design.revisions.view",
        "design.ifc.view",
    ];

    /// <summary>
    /// Module-wide read rights (NICON N-05): each grants every
    /// <c>{module}.*.view</c> code of its module, never manage/approve or
    /// the <c>view.all</c> scope widening.
    /// </summary>
    private static readonly string[] ModuleViewCodes =
    [
        "finance.view",
        "permit.view",
        "proc.view",
        "construction.view",
    ];

    private static readonly FrozenSet<string> Empty =
        FrozenSet<string>.Empty.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // Every table read below must be listed in PermissionCacheStamp.Watched, or CachedPermissionService
    // keeps serving the old answer after that table changes.
    public async Task<IReadOnlySet<string>> GetForUserAsync(int userId, CancellationToken ct = default)
    {
        if (userId <= 0) return Empty;

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.IsActive, u.Role, u.RoleEntityId, u.DepartmentRoleGroupId })
            .FirstOrDefaultAsync(ct);

        if (user == null || !user.IsActive) return Empty;

        var roleId = await ResolveActiveRoleIdAsync(user.RoleEntityId, UserRoleCodeMapper.ToCode(user.Role), ct);
        if (roleId == null) return Empty;

        var codes = await db.RolePermissions.AsNoTracking()
            .Where(rp => rp.RoleId == roleId && rp.Permission.IsActive &&
                (rp.RoleGroupId == null || rp.RoleGroupId == user.DepartmentRoleGroupId))
            .Select(rp => rp.Permission.Module + RbacConventions.CodeSeparator + rp.Permission.Action)
            .ToListAsync(ct);

        var granted = codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        await AddModuleViewPermissionsAsync(granted, ct);
        await AddMembershipPermissionsAsync(user.Id, granted, ct);
        return granted.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    private async Task AddModuleViewPermissionsAsync(HashSet<string> granted, CancellationToken ct)
    {
        var prefixes = ModuleViewCodes.Where(granted.Contains)
            .Select(code => code[..(code.LastIndexOf(RbacConventions.CodeSeparator, StringComparison.Ordinal) + 1)])
            .ToList();
        if (prefixes.Count == 0) return;

        var viewCodes = await db.Permissions.AsNoTracking()
            .Where(permission => permission.IsActive && permission.Action == "view")
            .Select(permission => permission.Module + RbacConventions.CodeSeparator + permission.Action)
            .ToListAsync(ct);
        granted.UnionWith(viewCodes.Where(code =>
            prefixes.Any(prefix => code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>
    /// Project membership grants access to that project's module even when the
    /// user's role does not carry the module's codes (the endpoint still checks
    /// the specific project before acting). Approvals, finalize and IFC release
    /// stay role-based.
    /// </summary>
    private async Task AddMembershipPermissionsAsync(
        int userId, HashSet<string> granted, CancellationToken ct)
    {
        if (!granted.Contains(OperationalProjectViewCode) &&
            await db.OperationalProjects.AsNoTracking().AnyAsync(project =>
                project.ProjectManagerUserId == userId ||
                project.CreatedByUserId == userId ||
                project.TeamMembers.Any(member => member.UserId == userId && member.EndedAt == null) ||
                project.ScheduleRevisions.Any(revision =>
                    revision.Status == ProjectScheduleRevisionStatus.PendingApproval &&
                    revision.ApproverUserId == userId), ct))
        {
            granted.Add(OperationalProjectViewCode);
        }

        if (!DesignViewCodes.All(granted.Contains) && await CanViewAnyDesignProjectAsync(userId, ct))
        {
            foreach (var code in DesignViewCodes) granted.Add(code);
        }
    }

    private Task<bool> CanViewAnyDesignProjectAsync(int userId, CancellationToken ct) =>
        db.DesignProjects.AsNoTracking().AnyAsync(project =>
            project.ProjectManagerUserId == userId ||
            project.DesignLeadUserId == userId ||
            project.OperationalProject != null &&
            (project.OperationalProject.ProjectManagerUserId == userId ||
             project.OperationalProject.CreatedByUserId == userId ||
             project.OperationalProject.TeamMembers.Any(member =>
                 member.UserId == userId && member.EndedAt == null &&
                 (member.DesignProjectId == project.Id ||
                  member.DesignProjectId == null &&
                  member.Roles.Any(role => role.EndedAt == null &&
                      role.Scope == ProjectRoleScope.Project)))), ct);

    public Task<bool> HasAsync(int userId, string permissionCode, CancellationToken ct = default) =>
        HasCodeAsync(this, userId, permissionCode, ct);

    // Shared with CachedPermissionService so both answer the same way.
    internal static async Task<bool> HasCodeAsync(
        IPermissionService permissions, int userId, string permissionCode, CancellationToken ct)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(permissionCode)) return false;
        return (await permissions.GetForUserAsync(userId, ct)).Contains(permissionCode.Trim());
    }

    private sealed record RoleState(int Id, string Code, bool IsActive, bool IsSystem);

    private static int? ResolveActiveRoleId(int? assignedId, string legacyCode, IReadOnlyCollection<RoleState> roles)
    {
        var assigned = roles.FirstOrDefault(role => role.Id == assignedId);
        if (assigned is not null) return assigned.IsActive ? assigned.Id : null;
        if (!SystemRoleCodes.IsSystem(legacyCode)) return null;
        return roles.FirstOrDefault(role => role.Code == legacyCode && role.IsActive && role.IsSystem)?.Id;
    }

    private async Task<int?> ResolveActiveRoleIdAsync(int? roleEntityId, string legacyRoleCode, CancellationToken ct)
    {
        var roles = await db.Roles.AsNoTracking()
            .Where(role => role.Id == roleEntityId || role.Code == legacyRoleCode)
            .Select(role => new RoleState(role.Id, role.Code, role.IsActive, role.IsSystem)).ToListAsync(ct);
        return ResolveActiveRoleId(roleEntityId, legacyRoleCode, roles);
    }

    public Task<IReadOnlySet<int>> FilterByRolePermissionAsync(IReadOnlyCollection<int> userIds,
        string permissionCode, CancellationToken ct = default) =>
        FilterByRolePermissionsAsync(userIds, [permissionCode], ct);

    public Task<IReadOnlySet<int>> FilterByRolePermissionsAsync(IReadOnlyCollection<int> userIds,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct = default) =>
        FilterByAssignedRoleAsync(db, userIds, permissionCodes, activeOnly: true, ct);

    internal static async Task<IReadOnlySet<int>> FilterByAssignedRoleAsync(AppDbContext db,
        IReadOnlyCollection<int> userIds, IReadOnlyCollection<string> permissionCodes, bool activeOnly, CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking().Where(user => userIds.Contains(user.Id) && (!activeOnly || user.IsActive))
            .Select(user => new { user.Id, user.RoleEntityId, user.Role, user.DepartmentRoleGroupId }).ToListAsync(ct);
        var roles = await db.Roles.AsNoTracking()
            .Select(role => new RoleState(role.Id, role.Code, role.IsActive, role.IsSystem)).ToListAsync(ct);
        // A module-wide read right answers for its module's view codes, as in GetForUserAsync.
        var accepted = permissionCodes.ToDictionary(code => code, code => ModuleViewCodes
            .Where(module => code.EndsWith(".view", StringComparison.Ordinal) &&
                code.StartsWith(module[..^"view".Length], StringComparison.Ordinal))
            .Append(code).ToList());
        var wanted = accepted.Values.SelectMany(codes => codes).Distinct().ToList();
        var grants = await db.RolePermissions.AsNoTracking()
            .Where(grant => grant.Permission.IsActive && wanted.Contains(
                grant.Permission.Module + RbacConventions.CodeSeparator + grant.Permission.Action))
            .Select(grant => new
            {
                grant.RoleId,
                grant.RoleGroupId,
                Code = grant.Permission.Module + RbacConventions.CodeSeparator + grant.Permission.Action,
            }).ToListAsync(ct);
        // A department-scoped grant counts only for users of that department.
        return users.Where(user => ResolveActiveRoleId(user.RoleEntityId, UserRoleCodeMapper.ToCode(user.Role), roles) is int roleId &&
                accepted.Values.All(codes => grants.Any(grant => grant.RoleId == roleId && codes.Contains(grant.Code) &&
                    (grant.RoleGroupId == null || grant.RoleGroupId == user.DepartmentRoleGroupId))))
            .Select(user => user.Id).ToHashSet();
    }

    public async Task<IReadOnlySet<int>> FilterByApproverRuleAsync(IReadOnlyCollection<int> userIds,
        ApproverRule rule, IReadOnlyCollection<string> recordPermissions, CancellationToken ct = default)
    {
        if (rule.IsEmpty) return new HashSet<int>();
        var canOpenRecord = await FilterByRolePermissionsAsync(userIds, recordPermissions, ct);
        if (canOpenRecord.Count == 0) return canOpenRecord;
        var users = await db.Users.AsNoTracking().Where(user => canOpenRecord.Contains(user.Id) && user.IsActive)
            .Select(user => new { user.Id, user.RoleEntityId, user.Role, user.DepartmentRoleGroupId }).ToListAsync(ct);
        var seats = await db.Roles.AsNoTracking()
            .Select(role => new { role.Id, role.Code, role.IsActive, role.IsSystem, role.RoleGroupId }).ToListAsync(ct);
        var roles = seats.Select(seat => new RoleState(seat.Id, seat.Code, seat.IsActive, seat.IsSystem)).ToList();
        var groupCodes = (await db.RoleGroups.AsNoTracking().Where(group => group.IsActive)
            .Select(group => new { group.Id, group.Code }).ToListAsync(ct))
            .ToDictionary(group => group.Id, group => group.Code);
        var wantedRoles = rule.Roles.Select(ApproverRule.SplitRole)
            .Select(entry => (Role: entry.RoleCode.ToUpperInvariant(), Group: entry.GroupCode?.ToUpperInvariant()))
            .ToHashSet();
        var wantedGroups = rule.RoleGroups.Select(code => code.Trim().ToUpperInvariant()).ToHashSet();
        bool InWantedGroup(int? groupId) =>
            groupId is int id && groupCodes.TryGetValue(id, out var code) && wantedGroups.Contains(code.ToUpperInvariant());

        return users.Where(user =>
        {
            if (ResolveActiveRoleId(user.RoleEntityId, UserRoleCodeMapper.ToCode(user.Role), roles) is not int roleId) return false;
            var seat = seats.First(item => item.Id == roleId);
            var department = user.DepartmentRoleGroupId is int departmentId && groupCodes.TryGetValue(departmentId, out var code)
                ? code.ToUpperInvariant() : null;
            var role = seat.Code.ToUpperInvariant();
            return wantedRoles.Contains((role, null)) || department is not null && wantedRoles.Contains((role, department)) ||
                   InWantedGroup(user.DepartmentRoleGroupId) || InWantedGroup(seat.RoleGroupId);
        }).Select(user => user.Id).ToHashSet();
    }
}
