using Microsoft.EntityFrameworkCore;
using System.Data;
using NihomeBackend.Data;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

public sealed class RoleService(
    AppDbContext db,
    IPermissionService permissions,
    IAuditLogger audit,
    INotificationService notifications,
    TranslationService translations) : IRoleService
{
    private const string ResourceType = "rbac.role";
    private const string ActionUpdateRole = "rbac.role.update";
    private const string ActionUpdatePermissions = "rbac.role.permissions.update";
    public const string ErrorRoleGroupByDepartment = "RBAC_ROLE_GROUP_BY_DEPARTMENT";

    public async Task<List<RoleResponse>> ListRolesAsync(CancellationToken ct = default)
    {
        var roles = await db.Roles.AsNoTracking()
            .OrderByDescending(r => r.IsSystem)
            .ThenBy(r => r.Code)
            .Select(r => new
            {
                r.Id,
                r.Code,
                r.Name,
                r.LabelKey,
                r.DescriptionKey,
                r.IsSystem,
                r.IsActive,
                r.RoleGroupId,
                RoleGroupCode = r.RoleGroup != null ? r.RoleGroup.Code : null,
                RoleGroupLabelKey = r.RoleGroup != null ? r.RoleGroup.LabelKey : null,
                r.GrantsByDepartment,
            })
            .ToListAsync(ct);

        if (roles.Count == 0) return [];

        var ids = roles.Select(r => r.Id).ToList();

        var userCounts = await db.Users.AsNoTracking()
            .Where(u => u.RoleEntityId != null && ids.Contains(u.RoleEntityId.Value))
            .GroupBy(u => u.RoleEntityId!.Value)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, ct);

        var departmentRoleIds = roles.Where(r => r.GrantsByDepartment).Select(r => r.Id).ToList();
        var departmentCounts = await db.Users.AsNoTracking()
            .Where(u => u.RoleEntityId != null && departmentRoleIds.Contains(u.RoleEntityId.Value) &&
                u.DepartmentRoleGroupId != null)
            .GroupBy(u => new { RoleId = u.RoleEntityId!.Value, GroupId = u.DepartmentRoleGroupId!.Value })
            .Select(g => new { g.Key.RoleId, g.Key.GroupId, Count = g.Count() })
            .ToListAsync(ct);

        var permCounts = await db.RolePermissions.AsNoTracking()
            .Where(rp => ids.Contains(rp.RoleId))
            .GroupBy(rp => rp.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, ct);

        return roles.Select(r => new RoleResponse
        {
            Id = r.Id,
            Code = r.Code,
            Name = r.Name,
            LabelKey = r.LabelKey,
            DescriptionKey = r.DescriptionKey,
            IsSystem = r.IsSystem,
            IsActive = r.IsActive,
            UserCount = userCounts.GetValueOrDefault(r.Id, 0),
            PermissionCount = permCounts.GetValueOrDefault(r.Id, 0),
            RoleGroupId = r.RoleGroupId,
            RoleGroupCode = r.RoleGroupCode,
            RoleGroupLabelKey = r.RoleGroupLabelKey,
            GrantsByDepartment = r.GrantsByDepartment,
            DepartmentUserCounts = departmentCounts.Where(c => c.RoleId == r.Id)
                .ToDictionary(c => c.GroupId, c => c.Count),
        }).ToList();
    }

    public async Task<RoleResponse?> GetRoleAsync(int id, CancellationToken ct = default)
    {
        return await db.Roles.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new RoleResponse
            {
                Id = r.Id,
                Code = r.Code,
                Name = r.Name,
                LabelKey = r.LabelKey,
                DescriptionKey = r.DescriptionKey,
                IsSystem = r.IsSystem,
                IsActive = r.IsActive,
                UserCount = db.Users.Count(u => u.RoleEntityId == r.Id),
                PermissionCount = db.RolePermissions.Count(rp => rp.RoleId == r.Id),
                RoleGroupId = r.RoleGroupId,
                RoleGroupCode = r.RoleGroup != null ? r.RoleGroup.Code : null,
                RoleGroupLabelKey = r.RoleGroup != null ? r.RoleGroup.LabelKey : null,
                GrantsByDepartment = r.GrantsByDepartment,
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<RoleGroupResponse>> ListRoleGroupsAsync(CancellationToken ct = default)
    {
        var groups = await db.RoleGroups.AsNoTracking()
            .Where(g => g.IsActive)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Code)
            .Select(g => new RoleGroupResponse
            {
                Id = g.Id,
                Code = g.Code,
                LabelKey = g.LabelKey,
                SortOrder = g.SortOrder,
                RoleCount = g.Roles.Count,
                BaselinePermissions = g.BaselinePermissions
                    .Where(gp => gp.Permission.IsActive)
                    .Select(gp => gp.Permission.Module + RbacConventions.CodeSeparator + gp.Permission.Action)
                    .OrderBy(code => code)
                    .ToList(),
            })
            .ToListAsync(ct);
        var keys = groups.Select(group => group.LabelKey).ToList();
        var names = await db.Translations.AsNoTracking()
            .Where(row => keys.Contains(row.Key))
            .Select(row => new { row.Key, row.LanguageCode, row.Value })
            .ToListAsync(ct);
        var byKey = names.GroupBy(row => row.Key).ToDictionary(
            group => group.Key,
            group => group.ToDictionary(row => row.LanguageCode, row => row.Value));
        foreach (var group in groups)
            group.Names = byKey.GetValueOrDefault(group.LabelKey) ?? [];
        return groups;
    }

    public async Task<List<PermissionResponse>> ListPermissionsAsync(CancellationToken ct = default)
    {
        return await db.Permissions.AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.Module).ThenBy(p => p.Action)
            .Select(p => new PermissionResponse
            {
                Id = p.Id,
                Module = p.Module,
                Action = p.Action,
                Code = p.Module + RbacConventions.CodeSeparator + p.Action,
                DescriptionKey = p.DescriptionKey,
            })
            .ToListAsync(ct);
    }

    public async Task<RolePermissionsResponse?> GetRolePermissionsAsync(int id, CancellationToken ct = default, int? roleGroupId = null)
    {
        var role = await GetRoleAsync(id, ct);
        if (role == null) return null;
        // A department-scoped role is read one department at a time; without one, show no grants.
        var scope = role.GrantsByDepartment ? roleGroupId : null;

        var codes = role.GrantsByDepartment && scope is null
            ? []
            : await db.RolePermissions.AsNoTracking()
                .Where(rp => rp.RoleId == id && rp.Permission.IsActive && rp.RoleGroupId == scope)
                .Select(rp => rp.Permission.Module + RbacConventions.CodeSeparator + rp.Permission.Action)
                .OrderBy(c => c)
                .ToListAsync(ct);

        return new RolePermissionsResponse { Role = role, Permissions = codes, RoleGroupId = scope };
    }

    public async Task<RoleWriteResult<RoleResponse>> UpdateRoleAsync(
        int id, UpdateRoleRequest req, int actorUserId, CancellationToken ct = default)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (role == null) return RoleWriteResult<RoleResponse>.NotFound();
        if (string.Equals(role.Code, SystemRoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase))
            return RoleWriteResult<RoleResponse>.SystemRole();

        var oldSnapshot = new { role.Name, role.LabelKey, role.DescriptionKey, role.IsActive };
        var changed = false;

        if (req.Name is { } name && !string.Equals(role.Name, name, StringComparison.Ordinal))
        {
            role.Name = name.Trim();
            changed = true;
        }
        if (req.LabelKey is { } label && !string.Equals(role.LabelKey, label, StringComparison.Ordinal))
        {
            role.LabelKey = label.Trim();
            changed = true;
        }
        if (req.DescriptionKey is { } desc && !string.Equals(role.DescriptionKey, desc, StringComparison.Ordinal))
        {
            role.DescriptionKey = desc.Trim();
            changed = true;
        }
        if (req.IsActive.HasValue && req.IsActive.Value != role.IsActive)
        {
            // Block deactivating any system role — could lock out admins/users.
            if (role.IsSystem && req.IsActive.Value == false)
                return RoleWriteResult<RoleResponse>.Invalid("System roles cannot be deactivated.");
            role.IsActive = req.IsActive.Value;
            changed = true;
        }

        if (!changed)
        {
            var current = await GetRoleAsync(id, ct);
            return RoleWriteResult<RoleResponse>.Ok(current!);
        }

        role.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var response = (await GetRoleAsync(id, ct))!;

        audit.Log(new AuditEvent
        {
            Action = ActionUpdateRole,
            ResourceType = ResourceType,
            ResourceId = role.Code,
            Message = $"Updated role '{role.Code}'.",
            Status = "success",
            OldValue = oldSnapshot,
            NewValue = new { role.Name, role.LabelKey, role.DescriptionKey, role.IsActive },
        });

        await notifications.CreateForAdminsAsync(
            module: "rbac",
            title: "rbac.notification.role-updated.title",
            body: role.Code,
            linkUrl: $"/admin/roles/{role.Id}");

        return RoleWriteResult<RoleResponse>.Ok(response);
    }

    public async Task<RoleWriteResult<RolePermissionsResponse>> UpdateRolePermissionsAsync(
        int id, UpdateRolePermissionsRequest req, int actorUserId, CancellationToken ct = default, int? roleGroupId = null)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (role == null) return RoleWriteResult<RolePermissionsResponse>.NotFound();
        if (role.GrantsByDepartment != roleGroupId.HasValue)
            return RoleWriteResult<RolePermissionsResponse>.Invalid(role.GrantsByDepartment
                ? "Choose the department whose permissions you are changing."
                : "This role does not keep permissions by department.");
        var departmentCode = roleGroupId.HasValue
            ? await db.RoleGroups.Where(g => g.Id == roleGroupId && g.IsActive).Select(g => g.Code).FirstOrDefaultAsync(ct)
            : null;
        if (roleGroupId.HasValue && departmentCode == null)
            return RoleWriteResult<RolePermissionsResponse>.Invalid("Role group does not exist.");
        // All 3 system roles (SUPER_ADMIN, ADMIN, USER) have an immutable
        // matrix: SUPER_ADMIN is re-synced to the full catalog every boot,
        // ADMIN and USER are sized by the seeder to guarantee no self-lockout
        // (an admin cannot accidentally drop rbac.roles.manage from ADMIN).
        // Custom matrices live only on business roles.
        if (role.IsSystem)
            return RoleWriteResult<RolePermissionsResponse>.SystemRole();

        var requested = (req.Permissions ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Resolve requested codes -> permission ids; reject unknown.
        var catalog = await db.Permissions.AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => new { p.Id, Code = p.Module + RbacConventions.CodeSeparator + p.Action })
            .ToListAsync(ct);
        var idByCode = catalog.ToDictionary(x => x.Code, x => x.Id, StringComparer.OrdinalIgnoreCase);

        var unknown = requested.Where(c => !idByCode.ContainsKey(c)).OrderBy(c => c).ToList();
        if (unknown.Count > 0)
            return RoleWriteResult<RolePermissionsResponse>.UnknownCodes(unknown);

        // Anti-escalation: a non-SUPER_ADMIN actor cannot grant any permission
        // they do not themselves hold. Computed against the *current* effective
        // set so changes are atomic from the actor's perspective. Note this
        // check is self-correcting for SUPER_ADMIN — their effective set is
        // the full catalog, so escalations is always empty for them.
        var actorPerms = await permissions.GetForUserAsync(actorUserId, ct);
        var existingCodes = await db.RolePermissions.AsNoTracking()
            .Where(rp => rp.RoleId == id && rp.RoleGroupId == roleGroupId)
            .Select(rp => rp.Permission.Module + RbacConventions.CodeSeparator + rp.Permission.Action)
            .ToListAsync(ct);
        var existingSet = existingCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var newlyGranted = requested.Where(c => !existingSet.Contains(c)).ToList();
        var escalations = newlyGranted.Where(c => !actorPerms.Contains(c)).OrderBy(c => c).ToList();
        if (escalations.Count > 0)
            return RoleWriteResult<RolePermissionsResponse>.Escalation(escalations);

        // Diff: compute added/removed for audit + change detection. Reuse the
        // existingSet computed above where possible — but we need the tracked
        // entities (with Permission nav) to actually remove rows.
        var existing = await db.RolePermissions
            .Where(rp => rp.RoleId == id && rp.RoleGroupId == roleGroupId)
            .Include(rp => rp.Permission)
            .ToListAsync(ct);
        var existingByCode = existing.ToDictionary(
            rp => RbacConventions.BuildCode(rp.Permission.Module, rp.Permission.Action),
            rp => rp,
            StringComparer.OrdinalIgnoreCase);

        var toRemove = existingByCode.Where(kv => !requested.Contains(kv.Key)).Select(kv => kv.Value).ToList();
        var toAdd = requested.Where(c => !existingByCode.ContainsKey(c))
            .Select(c => new RolePermission
            {
                RoleId = id,
                PermissionId = idByCode[c],
                RoleGroupId = roleGroupId,
                CreatedAt = DateTime.UtcNow,
            })
            .ToList();

        if (toRemove.Count == 0 && toAdd.Count == 0)
        {
            var unchanged = (await GetRolePermissionsAsync(id, ct, roleGroupId))!;
            return RoleWriteResult<RolePermissionsResponse>.Ok(unchanged);
        }

        if (toRemove.Count > 0) db.RolePermissions.RemoveRange(toRemove);
        if (toAdd.Count > 0) db.RolePermissions.AddRange(toAdd);
        role.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var response = (await GetRolePermissionsAsync(id, ct, roleGroupId))!;

        var added = toAdd.Select(rp => catalog.First(p => p.Id == rp.PermissionId).Code)
            .OrderBy(c => c).ToList();
        var removed = toRemove.Select(rp => RbacConventions.BuildCode(rp.Permission.Module, rp.Permission.Action))
            .OrderBy(c => c).ToList();

        audit.Log(new AuditEvent
        {
            Action = ActionUpdatePermissions,
            ResourceType = ResourceType,
            ResourceId = role.Code,
            Message = departmentCode == null
                ? $"Updated permissions for role '{role.Code}' (+{added.Count} / -{removed.Count})."
                : $"Updated permissions for role '{role.Code}' in department '{departmentCode}' (+{added.Count} / -{removed.Count}).",
            Status = "success",
            OldValue = new { permissions = existingByCode.Keys.OrderBy(c => c).ToList() },
            NewValue = new { permissions = response.Permissions },
            Metadata = new { added, removed, roleGroupId, departmentCode },
        });

        await notifications.CreateForAdminsAsync(
            module: "rbac",
            title: "rbac.notification.role-permissions-updated.title",
            body: role.Code,
            linkUrl: departmentCode == null
                ? $"/admin/roles/{role.Id}"
                : $"/admin/roles/{role.Id}?department={Uri.EscapeDataString(departmentCode)}");

        return RoleWriteResult<RolePermissionsResponse>.Ok(response);
    }

    public async Task<RoleWriteResult<RoleGroupResponse>> UpdateRoleGroupBaselineAsync(
        int id, UpdateRolePermissionsRequest req, int actorUserId, CancellationToken ct = default)
    {
        var group = await db.RoleGroups.FirstOrDefaultAsync(g => g.Id == id && g.IsActive, ct);
        if (group == null) return RoleWriteResult<RoleGroupResponse>.NotFound();

        var requested = (req.Permissions ?? [])
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var catalog = await db.Permissions.AsNoTracking()
            .Where(permission => permission.IsActive)
            .Select(permission => new
            {
                permission.Id,
                Code = permission.Module + RbacConventions.CodeSeparator + permission.Action,
            })
            .ToListAsync(ct);
        var idByCode = catalog.ToDictionary(item => item.Code, item => item.Id, StringComparer.OrdinalIgnoreCase);
        var unknown = requested.Where(code => !idByCode.ContainsKey(code)).OrderBy(code => code).ToList();
        if (unknown.Count > 0) return RoleWriteResult<RoleGroupResponse>.UnknownCodes(unknown);

        var existing = await db.RoleGroupPermissions
            .Where(item => item.RoleGroupId == id)
            .Include(item => item.Permission)
            .ToListAsync(ct);
        var existingByCode = existing.ToDictionary(
            item => RbacConventions.BuildCode(item.Permission.Module, item.Permission.Action),
            item => item,
            StringComparer.OrdinalIgnoreCase);
        var actorPermissions = await permissions.GetForUserAsync(actorUserId, ct);
        var escalations = requested
            .Where(code => !existingByCode.ContainsKey(code) && !actorPermissions.Contains(code))
            .OrderBy(code => code)
            .ToList();
        if (escalations.Count > 0) return RoleWriteResult<RoleGroupResponse>.Escalation(escalations);

        var toRemove = existingByCode.Where(item => !requested.Contains(item.Key)).Select(item => item.Value).ToList();
        var toAdd = requested.Where(code => !existingByCode.ContainsKey(code))
            .Select(code => new RoleGroupPermission
            {
                RoleGroupId = id,
                PermissionId = idByCode[code],
                CreatedAt = DateTime.UtcNow,
            })
            .ToList();

        if (toRemove.Count == 0 && toAdd.Count == 0)
        {
            var unchanged = (await ListRoleGroupsAsync(ct)).Single(item => item.Id == id);
            return RoleWriteResult<RoleGroupResponse>.Ok(unchanged);
        }

        if (toRemove.Count > 0) db.RoleGroupPermissions.RemoveRange(toRemove);
        if (toAdd.Count > 0) db.RoleGroupPermissions.AddRange(toAdd);
        group.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var response = (await ListRoleGroupsAsync(ct)).Single(item => item.Id == id);
        audit.Log(new AuditEvent
        {
            Action = "rbac.role-group.baseline.update",
            ResourceType = "rbac.role-group",
            ResourceId = group.Code,
            Message = $"Updated baseline permissions for role group '{group.Code}'.",
            Status = "success",
            OldValue = new { permissions = existingByCode.Keys.OrderBy(code => code).ToList() },
            NewValue = new { permissions = response.BaselinePermissions },
        });
        return RoleWriteResult<RoleGroupResponse>.Ok(response);
    }

    public async Task<RoleWriteResult<RoleResponse>> SetRoleGroupAsync(
        int id, SetRoleGroupRequest req, int actorUserId, CancellationToken ct = default)
    {
        var role = await db.Roles.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (role == null) return RoleWriteResult<RoleResponse>.NotFound();
        if (role.IsSystem) return RoleWriteResult<RoleResponse>.SystemRole();
        // A department head's department comes from the user, not the role. Moving the role
        // into one group would re-file every department head under that group.
        if (role.GrantsByDepartment)
            return RoleWriteResult<RoleResponse>.Invalid(
                "This role keeps one permission set per department and cannot join a role group.",
                ErrorRoleGroupByDepartment);
        if (req.RoleGroupId.HasValue)
        {
            var exists = await db.RoleGroups.AsNoTracking()
                .AnyAsync(group => group.Id == req.RoleGroupId.Value && group.IsActive, ct);
            if (!exists) return RoleWriteResult<RoleResponse>.Invalid("Role group does not exist.");
        }
        if (role.RoleGroupId == req.RoleGroupId)
            return RoleWriteResult<RoleResponse>.Ok((await GetRoleAsync(id, ct))!);

        var oldGroupId = role.RoleGroupId;
        role.RoleGroupId = req.RoleGroupId;
        role.InitialGroupSeeded = true;
        role.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        var response = (await GetRoleAsync(id, ct))!;
        audit.Log(new AuditEvent
        {
            Action = "rbac.role.group.update",
            ResourceType = ResourceType,
            ResourceId = role.Code,
            Message = $"Updated role group for '{role.Code}'.",
            Status = "success",
            OldValue = new { roleGroupId = oldGroupId },
            NewValue = new { roleGroupId = role.RoleGroupId },
        });
        return RoleWriteResult<RoleResponse>.Ok(response);
    }

    public async Task<RoleWriteResult<RoleResponse>> CreateRoleAsync(
        CreateRoleRequest req, int actorUserId, CancellationToken ct = default)
    {
        var code = (req.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (SystemRoleCodes.IsSystem(code))
            return RoleWriteResult<RoleResponse>.Conflict($"Code '{code}' is reserved for a system role.");

        var codeTaken = await db.Roles.AsNoTracking().AnyAsync(r => r.Code == code, ct);
        if (codeTaken)
            return RoleWriteResult<RoleResponse>.Conflict($"Role code '{code}' already exists.");

        RoleGroup? selectedGroup = null;
        if (req.RoleGroupId.HasValue)
        {
            selectedGroup = await db.RoleGroups.AsNoTracking()
                .FirstOrDefaultAsync(group => group.Id == req.RoleGroupId.Value && group.IsActive, ct);
            if (selectedGroup == null)
                return RoleWriteResult<RoleResponse>.Invalid("Role group does not exist.");
        }
        if (req.ImportGroupBaseline && selectedGroup == null)
            return RoleWriteResult<RoleResponse>.Invalid("Select a role group before importing its baseline.");

        var initialPermissions = req.Permissions;
        if (initialPermissions == null && req.ImportGroupBaseline && selectedGroup != null)
        {
            initialPermissions = await db.RoleGroupPermissions.AsNoTracking()
                .Where(item => item.RoleGroupId == selectedGroup.Id && item.Permission.IsActive)
                .Select(item => item.Permission.Module + RbacConventions.CodeSeparator + item.Permission.Action)
                .ToListAsync(ct);
        }

        // Resolve initial permissions (optional) + anti-escalation, same rules
        // as UpdateRolePermissionsAsync but with an empty "existing" set.
        var requested = (initialPermissions ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> idByCode;
        if (requested.Count > 0)
        {
            var catalog = await db.Permissions.AsNoTracking()
                .Where(p => p.IsActive)
                .Select(p => new { p.Id, Code = p.Module + RbacConventions.CodeSeparator + p.Action })
                .ToListAsync(ct);
            idByCode = catalog.ToDictionary(x => x.Code, x => x.Id, StringComparer.OrdinalIgnoreCase);

            var unknown = requested.Where(c => !idByCode.ContainsKey(c)).OrderBy(c => c).ToList();
            if (unknown.Count > 0)
                return RoleWriteResult<RoleResponse>.UnknownCodes(unknown);

            var actorPerms = await permissions.GetForUserAsync(actorUserId, ct);
            var escalations = requested.Where(c => !actorPerms.Contains(c)).OrderBy(c => c).ToList();
            if (escalations.Count > 0)
                return RoleWriteResult<RoleResponse>.Escalation(escalations);
        }
        else
        {
            idByCode = new(StringComparer.OrdinalIgnoreCase);
        }

        var now = DateTime.UtcNow;
        var entity = new Role
        {
            Code = code,
            Name = req.Name.Trim(),
            LabelKey = req.LabelKey?.Trim(),
            DescriptionKey = req.DescriptionKey?.Trim(),
            IsSystem = false,
            IsActive = true,
            RoleGroupId = selectedGroup?.Id,
            InitialGroupSeeded = true,
            InitialPermissionsSeeded = true, // RbacSeeder must not retro-seed defaults.
            CreatedAt = now,
        };
        db.Roles.Add(entity);
        await db.SaveChangesAsync(ct);

        if (requested.Count > 0)
        {
            db.RolePermissions.AddRange(requested.Select(c => new RolePermission
            {
                RoleId = entity.Id,
                PermissionId = idByCode[c],
                CreatedAt = now,
            }));
            await db.SaveChangesAsync(ct);
        }

        var response = (await GetRoleAsync(entity.Id, ct))!;

        audit.Log(new AuditEvent
        {
            Action = "rbac.role.create",
            ResourceType = ResourceType,
            ResourceId = entity.Code,
            Message = $"Created role '{entity.Code}' with {requested.Count} permission(s).",
            Status = "success",
            NewValue = new { entity.Code, entity.Name, entity.LabelKey, entity.DescriptionKey, entity.RoleGroupId },
            Metadata = new
            {
                permissions = requested.OrderBy(c => c).ToList(),
                importedGroupBaseline = req.ImportGroupBaseline && req.Permissions == null,
            },
        });

        await notifications.CreateForAdminsAsync(
            module: "rbac",
            title: "rbac.notification.role-created.title",
            body: entity.Code,
            linkUrl: $"/admin/roles/{entity.Id}");

        return RoleWriteResult<RoleResponse>.Ok(response);
    }

    public async Task<RoleWriteResult<RoleResponse>> DeleteRoleAsync(
        int id, int actorUserId, CancellationToken ct = default)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (role == null) return RoleWriteResult<RoleResponse>.NotFound();
        if (role.IsSystem) return RoleWriteResult<RoleResponse>.SystemRole();

        var userCount = await db.Users.CountAsync(u => u.RoleEntityId == id, ct);
        if (userCount > 0) return RoleWriteResult<RoleResponse>.InUseBy(userCount);

        // Snapshot for audit BEFORE deletion. role_permissions cascade-deletes
        // via FK config (see AppDbContext) so we don't remove them explicitly.
        var permCodes = await db.RolePermissions.AsNoTracking()
            .Where(rp => rp.RoleId == id)
            .Select(rp => rp.Permission.Module + RbacConventions.CodeSeparator + rp.Permission.Action)
            .OrderBy(c => c)
            .ToListAsync(ct);
        var snapshot = new { role.Code, role.Name, role.LabelKey, role.DescriptionKey };

        db.Roles.Remove(role);
        await db.SaveChangesAsync(ct);

        audit.Log(new AuditEvent
        {
            Action = "rbac.role.delete",
            ResourceType = ResourceType,
            ResourceId = role.Code,
            Message = $"Deleted role '{role.Code}'.",
            Status = "success",
            OldValue = snapshot,
            Metadata = new { permissions = permCodes },
        });

        await notifications.CreateForAdminsAsync(
            module: "rbac",
            title: "rbac.notification.role-deleted.title",
            body: role.Code,
            linkUrl: "/admin/roles");

        return RoleWriteResult<RoleResponse>.Ok(new RoleResponse
        {
            Id = role.Id,
            Code = role.Code,
            Name = role.Name,
            LabelKey = role.LabelKey,
            DescriptionKey = role.DescriptionKey,
            IsSystem = role.IsSystem,
            IsActive = role.IsActive,
            UserCount = 0,
            PermissionCount = 0,
            RoleGroupId = role.RoleGroupId,
        });
    }

    public async Task<RoleWriteResult<RoleGroupResponse>> CreateRoleGroupAsync(
        CreateRoleGroupRequest req, int actorUserId, CancellationToken ct = default)
    {
        var validation = ValidateGroupNames(req.Names);
        if (validation is not null) return RoleWriteResult<RoleGroupResponse>.Invalid(validation);
        var code = req.Code.Trim();
        if (await db.RoleGroups.AnyAsync(item => item.Code == code, ct))
            return RoleWriteResult<RoleGroupResponse>.Conflict("Group code already exists.");
        var now = DateTime.UtcNow;
        // This runtime key is created together with all four translations below.
        var labelKey = $"rbac.group.custom.{code}";
        var group = new RoleGroup
        {
            Code = code,
            LabelKey = labelKey,
            SortOrder = req.SortOrder,
            IsActive = true,
            InitialPermissionsSeeded = true,
            CreatedAt = now,
        };
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct) : null;
        db.RoleGroups.Add(group);
        await db.SaveChangesAsync(ct);
        await WriteGroupNamesAsync(group, req.Names, ct, create: true);
        if (transaction is not null) await transaction.CommitAsync(ct);
        translations.InvalidateAllCaches();
        audit.Log(new AuditEvent
        {
            Action = "rbac.roleGroup.create",
            ResourceType = "rbac.roleGroup",
            ResourceId = code,
            Message = $"Created role group '{code}'.",
            NewValue = new { group.SortOrder, req.Names }
        });
        return RoleWriteResult<RoleGroupResponse>.Ok((await ListRoleGroupsAsync(ct)).Single(item => item.Id == group.Id));
    }

    public async Task<RoleWriteResult<RoleGroupResponse>> UpdateRoleGroupAsync(
        int id, UpdateRoleGroupRequest req, int actorUserId, CancellationToken ct = default)
    {
        var validation = ValidateGroupNames(req.Names);
        if (validation is not null) return RoleWriteResult<RoleGroupResponse>.Invalid(validation);
        var group = await db.RoleGroups.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (group is null) return RoleWriteResult<RoleGroupResponse>.NotFound();
        var old = new { group.SortOrder, group.UpdatedAt };
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct) : null;
        group.SortOrder = req.SortOrder;
        group.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await WriteGroupNamesAsync(group, req.Names, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        translations.InvalidateAllCaches();
        audit.Log(new AuditEvent
        {
            Action = "rbac.roleGroup.update",
            ResourceType = "rbac.roleGroup",
            ResourceId = group.Code,
            Message = $"Updated role group '{group.Code}'.",
            OldValue = old,
            NewValue = new { group.SortOrder, req.Names }
        });
        return RoleWriteResult<RoleGroupResponse>.Ok((await ListRoleGroupsAsync(ct)).Single(item => item.Id == id));
    }

    public Task<DeletionImpactResponse?> GetRoleGroupDeletionImpactAsync(int id, CancellationToken ct = default) =>
        DeletionImpactPlanner.ForRoleGroupAsync(db, id, ct);

    public async Task<RoleWriteResult<RoleGroupResponse>> DeleteRoleGroupAsync(
        int id, ConfirmDeletionRequest req, int actorUserId, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var impact = await DeletionImpactPlanner.ForRoleGroupAsync(db, id, ct);
        if (impact is null) return RoleWriteResult<RoleGroupResponse>.NotFound();
        if (req.Confirmation != impact.RequiredConfirmation)
            return RoleWriteResult<RoleGroupResponse>.Invalid("Group code confirmation does not match.");
        if (!string.Equals(req.PlanToken, impact.PlanToken, StringComparison.Ordinal))
            return RoleWriteResult<RoleGroupResponse>.Conflict("Deletion impact changed. Refresh the preview.");
        if (!impact.CanDelete)
            return RoleWriteResult<RoleGroupResponse>.Conflict("Group is referenced or seeded. Resolve blockers before deleting.");
        var group = await db.RoleGroups.SingleAsync(item => item.Id == id, ct);
        var response = (await ListRoleGroupsAsync(ct)).Single(item => item.Id == id);
        var rows = await db.Translations.Where(item => item.Key == group.LabelKey).ToListAsync(ct);
        db.Translations.RemoveRange(rows);
        var entityRows = await db.EntityTranslations.Where(item => item.EntityType == EntityTypes.RoleGroup && item.EntityId == id).ToListAsync(ct);
        db.EntityTranslations.RemoveRange(entityRows);
        var baseline = await db.RoleGroupPermissions.Where(item => item.RoleGroupId == id).ToListAsync(ct);
        db.RoleGroupPermissions.RemoveRange(baseline);
        // Department-scoped grants (DEPT_HEAD) have no cascade from role_groups; remove them here.
        db.RolePermissions.RemoveRange(await db.RolePermissions.Where(item => item.RoleGroupId == id).ToListAsync(ct));
        db.RoleGroups.Remove(group);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        translations.InvalidateAllCaches();
        audit.Log(new AuditEvent
        {
            Action = "rbac.roleGroup.delete",
            ResourceType = "rbac.roleGroup",
            ResourceId = group.Code,
            Message = $"Deleted role group '{group.Code}'.",
            OldValue = response
        });
        return RoleWriteResult<RoleGroupResponse>.Ok(response);
    }

    private static string? ValidateGroupNames(RoleGroupNamesRequest? names)
    {
        if (names is null || string.IsNullOrWhiteSpace(names.Vi)) return "A Vietnamese group name is required.";
        foreach (var (language, value) in new[] { ("vi", names.Vi), ("en", names.En), ("zh", names.Zh), ("ja", names.Ja) })
            if (value is not null && (string.IsNullOrWhiteSpace(value) || value.Trim().Length is < 2 or > 100))
                return $"Group name {language} must contain 2-100 characters (example: Design).";
        return null;
    }

    private async Task WriteGroupNamesAsync(RoleGroup group, RoleGroupNamesRequest names, CancellationToken ct, bool create = false)
    {
        ct.ThrowIfCancellationRequested();
        var targetNames = new Dictionary<string, string>();
        var placeholders = await db.EntityTranslations.Where(row => row.EntityType == EntityTypes.RoleGroup &&
            row.EntityId == group.Id && row.FieldName == RoleGroup.TranslationPlaceholderField).ToListAsync(ct);
        foreach (var (language, value) in new[] { ("en", names.En), ("zh", names.Zh), ("ja", names.Ja) })
        {
            var placeholder = placeholders.FirstOrDefault(row => row.LanguageCode == language);
            if (value is not null)
            {
                targetNames[language] = value.Trim();
                if (placeholder != null) db.EntityTranslations.Remove(placeholder);
            }
            else if (create)
            {
                targetNames[language] = names.Vi.Trim();
                db.EntityTranslations.Add(new NihomeBackend.Models.EntityTranslation
                {
                    EntityType = EntityTypes.RoleGroup,
                    EntityId = group.Id,
                    FieldName = RoleGroup.TranslationPlaceholderField,
                    LanguageCode = language,
                    Value = names.Vi.Trim(),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                });
            }
            else if (placeholder != null)
            {
                targetNames[language] = names.Vi.Trim();
                placeholder.Value = names.Vi.Trim();
                placeholder.UpdatedAt = DateTime.UtcNow;
            }
        }
        await translations.UpsertPairAsync(group.LabelKey, names.Vi.Trim(), targetNames, "rbac");
    }
}
