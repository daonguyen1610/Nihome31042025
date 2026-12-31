using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Data;

/// <summary>
/// Idempotent RBAC bootstrap. Runs on every startup and:
///   1. Upserts the effective permission catalog (JSON base ∪ discovered
///      [RequirePermission] attributes) into the <c>permissions</c> table.
///   2. Ensures the 3 system roles + business roles from the JSON seed exist.
///      New roles can ONLY be introduced by editing the JSON seed — there is
///      no API to create roles.
///   3. Force-syncs all SYSTEM roles (SUPER_ADMIN/ADMIN/USER) to the catalog
///      every boot. System roles are deterministic by design — admins cannot
///      customise them and new catalog codes must propagate automatically.
///   4. Seeds the initial permission set for each business role exactly once
///      (tracked by <c>Role.InitialPermissionsSeeded</c>). Subsequent admin
///      edits in the matrix editor are preserved on restart.
///   5. Backfills <c>users.RoleEntityId</c> for any user whose enum role maps
///      to an existing system role row.
/// All seed defaults (base catalog, business roles, role × permission
/// patterns) come from <c>Data/Rbac/rbac-defaults.json</c> via
/// <see cref="RbacSeedData"/>.
/// </summary>
public static class RbacSeeder
{
    public static void Seed(AppDbContext db) => Seed(db, assemblies: null, seedData: null);

    /// <summary>Startup entry: also logs each change of the one-time 16-role conversion (N-05).</summary>
    public static void Seed(AppDbContext db, ILogger? logger) => Seed(db, assemblies: null, seedData: null, logger);

    /// <summary>
    /// Test hook: pass custom assemblies (for [RequirePermission] discovery)
    /// and/or a custom <see cref="RbacSeedData.Bundle"/> so tests can isolate
    /// from the shipped defaults.
    /// </summary>
    public static void Seed(AppDbContext db, IEnumerable<Assembly>? assemblies, RbacSeedData.Bundle? seedData = null,
        ILogger? logger = null)
    {
        // A catalog entry marks its one-time grants as seeded on the next startup.
        using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? db.Database.BeginTransaction()
            : null;
        var bundle = seedData ?? RbacSeedData.Default;
        var discovered = PermissionDiscovery.Discover(assemblies);
        var catalog = PermissionCatalog.Resolve(bundle.BaseCatalog, discovered);
        var newLegalTemplateActions = catalog.Where(entry => entry.Module == "permit.templates")
            .Select(entry => entry.Action).Except(db.Permissions.Where(permission => permission.Module == "permit.templates")
                .Select(permission => permission.Action)).ToHashSet();
        // Grant these defaults only when new, so a revocation survives a restart.
        var existingGrantOnceCodes = db.Permissions
            .Where(permission => permission.Module.StartsWith(ApprovalRecordPermissions.CodePrefix) ||
                permission.Module == TwoFactorPermissions.Module ||
                permission.Module == PermitExemptionModule ||
                permission.Module.StartsWith(HrModulePrefix) ||
                permission.Module == CashFlowModule ||
                permission.Module == ProfitModule ||
                permission.Module == TaxModule ||
                permission.Module == LoansModule ||
                permission.Module == HseModule ||
                permission.Module == QsModule)
            .Select(permission => permission.Module + RbacConventions.CodeSeparator + permission.Action)
            .ToList();
        var newGrantOnceCodes = catalog.Select(entry => entry.Code)
            .Where(IsGrantOnceCode)
            .Except(existingGrantOnceCodes, StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var closingDossiersIsNew = !db.Permissions.Any(permission =>
            permission.Module == "design.projects" && permission.Action == "close");
        var peopleDirectoryIsNew = !db.Permissions.Any(permission =>
            permission.Module == PeopleDirectoryModule && permission.Action == "view");
        var contentTranslationIsNew = !db.Permissions.Any(permission =>
            permission.Module == EntityTypes.PermissionModule);
        var diaryArchiveIsNew = !db.Permissions.Any(permission =>
            permission.Module == DiaryModule && permission.Action == "archive");
        var appendixArchiveIsNew = !db.Permissions.Any(permission =>
            permission.Module == "crm.contracts" && permission.Action == "appendix-archive");

        var hrRequestsAreNew = !db.Permissions.Any(permission => permission.Module == HrRequestModule);

        var newRecordArchiveModules = RecordArchiveModules.Where(module => !db.Permissions.Any(permission =>
            permission.Module == module && permission.Action == "archive")).ToList();
        var workRightsAreNew = !db.Permissions.Any(permission =>
            permission.Module == WorkPackagesModule && permission.Action == "purge");

        var customerArchiveIsNew = !db.Permissions.Any(permission =>
            permission.Module == "crm.customers" && permission.Action == "archive");

        SeedPermissions(db, catalog);
        RemoveRetiredPermissions(db, catalog);
        SeedRoleGroups(db, bundle);
        SeedInitialRoleGroupPermissionsIfMissing(db, catalog, bundle);
        SeedRoles(db, bundle);
        SeedInitialBusinessRoleGroupsIfMissing(db, bundle);
        foreach (var line in RbacRoleConsolidation.Apply(db))
            logger?.LogInformation("RBAC 16-role conversion (N-05): {Change}", line);
        ForceSyncSystemRolePermissions(db, catalog, bundle);
        if (customerArchiveIsNew) CopyGrants(db, "crm.customers", "manage", "archive", "restore");
        SeedInitialBusinessRolePermissionsIfMissing(db, catalog, bundle, newGrantOnceCodes);
        RemoveAccidentalDesignLeadDeletionGrant(db);
        SeedNewLegalTemplatePermissions(db, newLegalTemplateActions);
        if (closingDossiersIsNew) GrantDossierClosingToDesignHead(db);
        // Every NICON position assigns or receives work, so each starts with the staff directory.
        if (peopleDirectoryIsNew) GrantToAllStaff(db, PeopleDirectoryModule, "view");
        // Every position files leave and resignation requests (PH-14).
        if (hrRequestsAreNew)
        {
            GrantToAllStaff(db, HrRequestModule, "view", "create");
            GrantMyWorkToHr(db);
        }
        // Owner decision 2026-12-13: every position translates content.
        if (contentTranslationIsNew) GrantToAllStaff(db, EntityTypes.PermissionModule, "view", "manage");
        // Whoever could delete a diary yesterday, by any grant, may archive and restore it (010-platform FR-027).
        if (diaryArchiveIsNew) CopyGrants(db, DiaryModule, "manage", "archive", "restore");
        if (appendixArchiveIsNew) CopyGrants(db, "crm.contracts", "manage", "appendix-archive", "appendix-restore");
        foreach (var module in newRecordArchiveModules)
        {
            if (module is "construction.qa-qc" or "construction.resource-request" or "construction.qs")
            {
                CopyGrants(db, module, "create", "archive", "restore");
                CopyGrants(db, module, "cm-review", "archive", "restore");
            }
            else CopyGrants(db, module, "manage", "archive", "restore");
        }
        if (workRightsAreNew)
        {
            GrantNewWorkRights(db, logger);
        }
        BackfillUserRoleEntityIds(db);
        transaction?.Commit();
    }

    private const string WorkPackagesModule = "work.packages";

    // Site staff rights (001-projects FR-097) and price approval (FR-099). Granted once, never by role patterns.
    private static readonly (string Role, string? Department, string[] Actions)[] NewWorkRights =
    [
        (RbacRoleCodes.SiteCommander, null, ["view", "progress", "verify"]),
        (RbacRoleCodes.SiteQaQc, null, ["view", "progress"]),
        (RbacRoleCodes.ProjectManager, null, ["approve-price"]),
        (RbacRoleCodes.DepartmentHead, RoleGroupCodes.Procurement, ["approve-price"]),
    ];

    /// <summary>Newest first: the last edit that names a right says whether ADMIN took it away.</summary>
    private static List<string?> PermissionEdits(AppDbContext db, string roleCode) => db.AuditLogs.AsNoTracking()
        .Where(item => item.Action == RoleService.ActionUpdatePermissions &&
            item.ResourceType == RoleService.ResourceType && item.ResourceId == roleCode)
        .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
        .Select(item => item.MetadataJson).ToList();

    /// <summary>Grants <see cref="NewWorkRights"/> and the lifecycle rights of package managers,
    /// with one audit row per role; a right ADMIN removed stays removed.</summary>
    private static void GrantNewWorkRights(AppDbContext db, ILogger? logger)
    {
        var permissionIds = db.Permissions.Where(item => item.Module == WorkPackagesModule)
            .ToDictionary(item => item.Action, item => item.Id);
        var now = DateTime.UtcNow;
        // Archive and restore come from manage, not progress: archiving drops a task from KPI and reminders
        // and later deletes it. A manage right ADMIN took away, then re-added by the startup pass, gives neither.
        var manageCode = RbacConventions.BuildCode(WorkPackagesModule, "manage");
        // Department templates, used for roles created later, follow their manage right.
        foreach (var groupId in db.RoleGroupPermissions.Where(item => item.PermissionId == permissionIds["manage"])
                     .Select(item => item.RoleGroupId).ToList())
            foreach (var permissionId in new[] { permissionIds["archive"], permissionIds["restore"] })
                if (!db.RoleGroupPermissions.Any(item => item.RoleGroupId == groupId && item.PermissionId == permissionId))
                    db.RoleGroupPermissions.Add(new RoleGroupPermission
                    {
                        RoleGroupId = groupId,
                        PermissionId = permissionId,
                        CreatedAt = now,
                    });
        var managers = db.RolePermissions.Where(item => item.PermissionId == permissionIds["manage"])
            .Select(item => new
            {
                RoleCode = item.Role.Code,
                DepartmentCode = db.RoleGroups.Where(group => group.Id == item.RoleGroupId).Select(group => group.Code)
                    .FirstOrDefault(),
                item.RoleGroupId,
            })
            .ToList()
            .Where(item => !WasRemovedByAdmin(PermissionEdits(db, item.RoleCode), manageCode, item.RoleGroupId, logger))
            .Select(item => (item.RoleCode, item.DepartmentCode, Actions: new[] { "archive", "restore" }));
        foreach (var (roleCode, departmentCode, actions) in managers.Concat(NewWorkRights).ToList())
        {
            var role = db.Roles.SingleOrDefault(item => item.Code == roleCode);
            var groupId = db.RoleGroups.Where(item => item.Code == departmentCode).Select(item => (int?)item.Id).SingleOrDefault();
            if (role is null || departmentCode is not null && groupId is null) continue;
            var edits = PermissionEdits(db, roleCode);
            var added = new List<string>();
            foreach (var action in actions)
            {
                var code = RbacConventions.BuildCode(WorkPackagesModule, action);
                if (!permissionIds.TryGetValue(action, out var permissionId) ||
                    db.RolePermissions.Any(item => item.RoleId == role.Id && item.RoleGroupId == groupId &&
                        item.PermissionId == permissionId) ||
                    WasRemovedByAdmin(edits, code, groupId, logger))
                    continue;
                db.RolePermissions.Add(new RolePermission
                {
                    RoleId = role.Id,
                    RoleGroupId = groupId,
                    PermissionId = permissionId,
                    CreatedAt = now,
                });
                added.Add(code);
            }
            if (added.Count == 0) continue;
            db.AuditLogs.Add(new AuditLog
            {
                AuditId = Guid.NewGuid().ToString("N"),
                CreatedAt = now,
                ActorType = AuditActorType.System,
                Channel = "job",
                Action = RoleService.ActionUpdatePermissions,
                ResourceType = RoleService.ResourceType,
                ResourceId = roleCode,
                Message = $"Granted new default permissions to role '{roleCode}' (+{added.Count} / -0).",
                MetadataJson = SensitiveDataMasker.Serialize(new
                {
                    added,
                    removed = Array.Empty<string>(),
                    roleGroupId = groupId,
                    departmentCode,
                }),
            });
        }
        db.SaveChanges();
    }

    private static bool WasRemovedByAdmin(IReadOnlyList<string?> edits, string code, int? roleGroupId, ILogger? logger)
    {
        foreach (var metadata in edits)
        {
            if (metadata is null) continue;
            try
            {
                using var document = JsonDocument.Parse(metadata);
                var root = document.RootElement;
                int? editedGroup = root.TryGetProperty("roleGroupId", out var group) && group.ValueKind == JsonValueKind.Number
                    ? group.GetInt32()
                    : null;
                if (editedGroup != roleGroupId) continue;
                if (Lists(root, "removed", code)) return true;
                if (Lists(root, "added", code)) return false;
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException)
            {
                // A cut or broken entry that names the right: leave it to ADMIN instead of guessing.
                if (!metadata.Contains($"\"{code}\"", StringComparison.Ordinal)) continue;
                logger?.LogWarning("RBAC default grant skipped: unreadable audit metadata names permission {Permission}", code);
                return true;
            }
        }
        return false;
    }

    private static bool Lists(JsonElement metadata, string property, string code) =>
        metadata.TryGetProperty(property, out var list) && list.EnumerateArray().Any(item => item.GetString() == code);

    private const string DiaryModule = "construction.diary";

    // Site records (005-construction FR-073) and sales records (002-crm-sales FR-046) are archived like diaries.
    private static readonly string[] RecordArchiveModules =
        ["construction.acceptance", "construction.asbuilt", "construction.handover",
         "construction.tasks", "construction.punch", "construction.hse", "construction.qa-qc",
         "construction.resource-request", "construction.qs",
         "crm.leads", "crm.opportunities", "crm.quotes",
         "crm.surveys", "crm.tenders", "crm.capability-docs"];

    /// <summary>
    /// Gives new actions of a module to every live role, department and group grant of an existing action.
    /// Runs once. A role whose defaults also list the new action gets it back from the grow-only pass.
    /// </summary>
    private static void CopyGrants(AppDbContext db, string module, string source, params string[] actions)
    {
        var sourceId = db.Permissions.Where(item => item.Module == module && item.Action == source)
            .Select(item => item.Id).SingleOrDefault();
        var targetIds = db.Permissions.Where(item => item.Module == module && actions.Contains(item.Action))
            .Select(item => item.Id).ToList();
        var now = DateTime.UtcNow;
        var roleGrants = db.RolePermissions.Where(item => item.PermissionId == sourceId)
            .Select(item => new { item.RoleId, item.RoleGroupId }).ToList();
        var groupIds = db.RoleGroupPermissions.Where(item => item.PermissionId == sourceId)
            .Select(item => item.RoleGroupId).ToList();
        foreach (var targetId in targetIds)
        {
            foreach (var grant in roleGrants)
                if (!db.RolePermissions.Any(item => item.RoleId == grant.RoleId && item.PermissionId == targetId &&
                        item.RoleGroupId == grant.RoleGroupId))
                    db.RolePermissions.Add(new RolePermission
                    {
                        RoleId = grant.RoleId,
                        RoleGroupId = grant.RoleGroupId,
                        PermissionId = targetId,
                        CreatedAt = now,
                    });
            foreach (var groupId in groupIds)
                if (!db.RoleGroupPermissions.Any(item => item.RoleGroupId == groupId && item.PermissionId == targetId))
                    db.RoleGroupPermissions.Add(new RoleGroupPermission { RoleGroupId = groupId, PermissionId = targetId, CreatedAt = now });
        }
        db.SaveChanges();
    }

    private const string PeopleDirectoryModule = "people.directory";

    /// <summary>
    /// Gives every business role and department template a permission that is new in the catalog.
    /// Runs once, so a later revoke by an administrator stays. Website accounts (USER) never get it.
    /// </summary>
    private static void GrantToAllStaff(AppDbContext db, string module, params string[] actions)
    {
        var permissionIds = db.Permissions
            .Where(item => item.Module == module && actions.Contains(item.Action))
            .Select(item => item.Id).ToList();
        var roles = db.Roles.Where(role => !role.IsSystem)
            .Select(role => new { role.Id, role.GrantsByDepartment }).ToList();
        var groupIds = db.RoleGroups.Select(group => group.Id).ToList();
        var now = DateTime.UtcNow;
        foreach (var permissionId in permissionIds)
        {
            foreach (var role in roles)
                // A department head holds one set per department: each gets its own row, which
                // the role matrix shows and can revoke.
                foreach (var departmentId in role.GrantsByDepartment ? groupIds.Cast<int?>() : [null])
                    if (!db.RolePermissions.Any(item => item.RoleId == role.Id &&
                            item.PermissionId == permissionId && item.RoleGroupId == departmentId))
                        db.RolePermissions.Add(new RolePermission
                        {
                            RoleId = role.Id,
                            RoleGroupId = departmentId,
                            PermissionId = permissionId,
                            CreatedAt = now,
                        });
            foreach (var groupId in groupIds)
                if (!db.RoleGroupPermissions.Any(item => item.RoleGroupId == groupId && item.PermissionId == permissionId))
                    db.RoleGroupPermissions.Add(new RoleGroupPermission { RoleGroupId = groupId, PermissionId = permissionId, CreatedAt = now });
        }
        db.SaveChanges();
    }

    private static void RemoveAccidentalDesignLeadDeletionGrant(AppDbContext db)
    {
        // Earlier design.** defaults granted this destructive capability to the
        // head of Design (Design Lead, now DEPT_HEAD of Thiết kế). Correct that
        // specific unsafe default; preserve every other grant.
        var designId = db.RoleGroups.Where(g => g.Code == RoleGroupCodes.Design).Select(g => (int?)g.Id).FirstOrDefault();
        var grants = db.RolePermissions.Where(item => item.Role.Code == RbacRoleCodes.DepartmentHead &&
            item.RoleGroupId == designId &&
            item.Permission.Module == "design.records" && item.Permission.Action == "hard-delete").ToList();
        if (grants.Count == 0) return;
        db.RolePermissions.RemoveRange(grants);
        db.SaveChanges();
    }

    /// <summary>
    /// HCNS approves HR requests, so it opens My work and approval delegation, and it plans its own work
    /// (009-reports-kpi FR-032). Granted once, so a later revocation stays.
    /// </summary>
    private static void GrantMyWorkToHr(AppDbContext db)
    {
        var role = db.Roles.SingleOrDefault(item => item.Code == RbacRoleCodes.HumanResources);
        if (role is null) return;
        var missing = db.Permissions
            .Where(item => item.Module == "work.packages" && (item.Action == "view" || item.Action == "progress") &&
                !db.RolePermissions.Any(grant => grant.RoleId == role.Id && grant.PermissionId == item.Id))
            .Select(item => item.Id)
            .ToList();
        db.RolePermissions.AddRange(missing.Select(id =>
            new RolePermission { RoleId = role.Id, PermissionId = id, CreatedAt = DateTime.UtcNow }));
        db.SaveChanges();
    }

    private static void GrantDossierClosingToDesignHead(AppDbContext db)
    {
        // Closing a dossier belongs to the head of Design (DEPT_HEAD of Thiết kế). Granted once,
        // so a later revocation stays.
        var permission = db.Permissions.SingleOrDefault(item =>
            item.Module == "design.projects" && item.Action == "close");
        var role = db.Roles.SingleOrDefault(item => item.Code == RbacRoleCodes.DepartmentHead);
        var designId = db.RoleGroups.Where(g => g.Code == RoleGroupCodes.Design).Select(g => (int?)g.Id).FirstOrDefault();
        if (permission is null || role is null || designId is null ||
            db.RolePermissions.Any(item => item.RoleId == role.Id && item.RoleGroupId == designId && item.PermissionId == permission.Id))
            return;
        db.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = permission.Id,
            RoleGroupId = designId,
            CreatedAt = DateTime.UtcNow,
        });
        db.SaveChanges();
    }

    private static void SeedNewLegalTemplatePermissions(AppDbContext db, HashSet<string> newActions)
    {
        // Introduce only newly discovered permissions once. Later administrator revocations stay revoked.
        if (newActions.Count == 0) return;
        var permissions = db.Permissions.Where(x => x.Module == "permit.templates").ToList();
        foreach (var role in db.Roles.Where(x => x.Code == RbacRoleCodes.ProjectManager || x.Code == RbacRoleCodes.LegalOfficer).ToList())
        {
            var actions = role.Code == RbacRoleCodes.ProjectManager ? new[] { "view", "publish" } : new[] { "view", "manage" };
            foreach (var permission in permissions.Where(x => newActions.Contains(x.Action) && actions.Contains(x.Action)))
                if (!db.RolePermissions.Any(x => x.RoleId == role.Id && x.PermissionId == permission.Id))
                    db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id, CreatedAt = DateTime.UtcNow });
        }
        db.SaveChanges();
    }

    private static void SeedRoleGroups(AppDbContext db, RbacSeedData.Bundle bundle)
    {
        var existing = db.RoleGroups.ToDictionary(g => g.Code, StringComparer.OrdinalIgnoreCase);
        var now = DateTime.UtcNow;

        foreach (var definition in bundle.RoleGroups)
        {
            if (existing.TryGetValue(definition.Code, out var group))
            {
                // Runtime edits to a department's label and order are authoritative.
                // Seeded groups remain active because they are core RBAC defaults.
                group.IsActive = true;
                continue;
            }

            db.RoleGroups.Add(new RoleGroup
            {
                Code = definition.Code,
                LabelKey = definition.LabelKey,
                SortOrder = definition.SortOrder,
                IsActive = true,
                CreatedAt = now,
            });
        }

        db.SaveChanges();
    }

    private static void SeedInitialRoleGroupPermissionsIfMissing(
        AppDbContext db,
        IReadOnlyList<PermissionCatalog.Entry> catalog,
        RbacSeedData.Bundle bundle)
    {
        var permissionIdByCode = db.Permissions.ToDictionary(
            permission => RbacConventions.BuildCode(permission.Module, permission.Action),
            permission => permission.Id,
            StringComparer.OrdinalIgnoreCase);
        var allCodes = catalog.Select(entry => entry.Code).ToList();
        var defaultsByCode = bundle.RoleGroups.ToDictionary(
            group => group.Code,
            StringComparer.OrdinalIgnoreCase);
        var groups = db.RoleGroups
            .Where(group => group.IsActive && !group.InitialPermissionsSeeded)
            .Include(group => group.BaselinePermissions)
            .ToList();
        var now = DateTime.UtcNow;

        foreach (var group in groups)
        {
            // A populated legacy/runtime baseline is an administrator choice.
            // Mark it initialized without adding newly shipped defaults.
            if (group.BaselinePermissions.Count == 0 &&
                defaultsByCode.TryGetValue(group.Code, out var defaults))
            {
                var codes = PermissionCatalog.ExpandPatterns(defaults.Patterns, allCodes);
                group.BaselinePermissions = codes
                    .Where(permissionIdByCode.ContainsKey)
                    .Select(code => new RoleGroupPermission
                    {
                        RoleGroupId = group.Id,
                        PermissionId = permissionIdByCode[code],
                        CreatedAt = now,
                    })
                    .ToList();
            }

            group.InitialPermissionsSeeded = true;
            group.UpdatedAt = now;
        }

        if (groups.Count > 0) db.SaveChanges();
    }

    private static void SeedPermissions(AppDbContext db, IReadOnlyList<PermissionCatalog.Entry> catalog)
    {
        var existing = db.Permissions
            .Select(p => new { p.Module, p.Action })
            .ToHashSet();

        var toInsert = catalog
            .Where(e => !existing.Contains(new { e.Module, e.Action }))
            .Select(e => new Permission
            {
                Module = e.Module,
                Action = e.Action,
                DescriptionKey = e.DescriptionKey,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
            })
            .ToList();

        if (toInsert.Count == 0) return;

        db.Permissions.AddRange(toInsert);
        db.SaveChanges();
    }

    /// <summary>
    /// Workflow steps name roles, not <c>approval.*</c> permissions, so the step permissions that
    /// the catalog no longer lists go, with every grant of them.
    /// </summary>
    private static void RemoveRetiredPermissions(AppDbContext db, IReadOnlyList<PermissionCatalog.Entry> catalog)
    {
        var listed = catalog.Select(entry => entry.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retired = db.Permissions.Where(permission => permission.Module.StartsWith(ApprovalRecordPermissions.CodePrefix) ||
                permission.Module == "construction.hse" && permission.Action == "delete")
            .AsEnumerable().Where(permission => !listed.Contains(permission.Module + RbacConventions.CodeSeparator + permission.Action))
            .ToList();
        if (retired.Count == 0) return;
        var ids = retired.Select(permission => permission.Id).ToList();
        db.RolePermissions.RemoveRange(db.RolePermissions.Where(grant => ids.Contains(grant.PermissionId)));
        db.RoleGroupPermissions.RemoveRange(db.RoleGroupPermissions.Where(grant => ids.Contains(grant.PermissionId)));
        db.Permissions.RemoveRange(retired);
        db.SaveChanges();
    }

    private static void SeedRoles(AppDbContext db, RbacSeedData.Bundle bundle)
    {
        var existingCodes = db.Roles.Select(r => r.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groupIdByCode = db.RoleGroups.ToDictionary(g => g.Code, g => g.Id, StringComparer.OrdinalIgnoreCase);
        var unknownGroupCode = bundle.BusinessRoles
            .Select(role => role.GroupCode)
            .FirstOrDefault(code => code != null && !groupIdByCode.ContainsKey(code));
        if (unknownGroupCode != null)
            throw new InvalidOperationException($"RBAC defaults reference unknown group '{unknownGroupCode}'.");
        var now = DateTime.UtcNow;
        var toAdd = new List<Role>();

        foreach (var code in SystemRoleCodes.All)
        {
            if (existingCodes.Contains(code)) continue;
            toAdd.Add(new Role
            {
                Code = code,
                Name = code,
                LabelKey = $"rbac.role.{code}.label",
                DescriptionKey = $"rbac.role.{code}.description",
                IsSystem = true,
                IsActive = true,
                InitialGroupSeeded = true,
                CreatedAt = now,
            });
        }

        // GrantsByDepartment is a property of the role's design, not an admin choice: keep it in step.
        var flags = bundle.BusinessRoles.ToDictionary(br => br.Code, br => br.GrantsByDepartment, StringComparer.OrdinalIgnoreCase);
        foreach (var role in db.Roles.Where(r => !r.IsSystem).ToList())
            if (flags.TryGetValue(role.Code, out var byDepartment)) role.GrantsByDepartment = byDepartment;

        foreach (var br in bundle.BusinessRoles)
        {
            if (existingCodes.Contains(br.Code)) continue;
            toAdd.Add(new Role
            {
                Code = br.Code,
                Name = br.Name,
                LabelKey = br.LabelKey,
                DescriptionKey = br.DescriptionKey,
                IsSystem = false,
                IsActive = true,
                RoleGroupId = br.GroupCode != null && groupIdByCode.TryGetValue(br.GroupCode, out var groupId)
                    ? groupId
                    : null,
                GrantsByDepartment = br.GrantsByDepartment,
                InitialGroupSeeded = true,
                CreatedAt = now,
            });
        }

        if (toAdd.Count > 0) db.Roles.AddRange(toAdd);
        db.SaveChanges();
    }

    private static void SeedInitialBusinessRoleGroupsIfMissing(AppDbContext db, RbacSeedData.Bundle bundle)
    {
        var defaultsByRoleCode = bundle.BusinessRoles.ToDictionary(
            role => role.Code,
            role => role.GroupCode,
            StringComparer.OrdinalIgnoreCase);
        var groupIdByCode = db.RoleGroups.ToDictionary(
            group => group.Code,
            group => group.Id,
            StringComparer.OrdinalIgnoreCase);
        var roles = db.Roles
            .Where(role => !role.IsSystem && !role.InitialGroupSeeded)
            .ToList();

        foreach (var role in roles)
        {
            if (defaultsByRoleCode.TryGetValue(role.Code, out var groupCode) && groupCode != null)
            {
                if (!groupIdByCode.TryGetValue(groupCode, out var groupId))
                    throw new InvalidOperationException(
                        $"RBAC role '{role.Code}' references unknown group '{groupCode}'.");
                role.RoleGroupId = groupId;
            }

            role.InitialGroupSeeded = true;
        }

        if (roles.Count > 0) db.SaveChanges();
    }

    private static void ForceSyncSystemRolePermissions(
        AppDbContext db,
        IReadOnlyList<PermissionCatalog.Entry> catalog,
        RbacSeedData.Bundle bundle)
    {
        var permissionIdByCode = db.Permissions.ToDictionary(
            p => RbacConventions.BuildCode(p.Module, p.Action),
            p => p.Id,
            StringComparer.OrdinalIgnoreCase);
        var allCodes = catalog.Select(e => e.Code).ToList();

        var systemRoles = db.Roles
            .Where(r => r.IsSystem)
            .ToList();

        foreach (var role in systemRoles)
        {
            // SUPER_ADMIN bypasses pattern expansion — always gets the full
            // catalog so an empty/missing pattern entry can never lock it out.
            HashSet<int> desiredIds;
            if (string.Equals(role.Code, SystemRoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase))
            {
                desiredIds = permissionIdByCode.Values.ToHashSet();
            }
            else if (bundle.RolePermissions.TryGetValue(role.Code, out var defaults))
            {
                var codes = PermissionCatalog.ExpandPatterns(defaults.Patterns, allCodes, defaults.Deny);
                desiredIds = codes
                    .Where(permissionIdByCode.ContainsKey)
                    .Select(c => permissionIdByCode[c])
                    .ToHashSet();
            }
            else
            {
                continue;
            }

            var currentIds = db.RolePermissions
                .Where(rp => rp.RoleId == role.Id)
                .Select(rp => rp.PermissionId)
                .ToHashSet();

            var toAdd = desiredIds.Except(currentIds)
                .Select(id => new RolePermission { RoleId = role.Id, PermissionId = id, CreatedAt = DateTime.UtcNow });
            var toRemove = db.RolePermissions
                .Where(rp => rp.RoleId == role.Id && !desiredIds.Contains(rp.PermissionId))
                .ToList();

            db.RolePermissions.AddRange(toAdd);
            if (toRemove.Count > 0) db.RolePermissions.RemoveRange(toRemove);

            // System roles are deterministic: mark seeded so the business-role
            // initial-seed pass below skips them (it filters by IsSystem too,
            // but this keeps the flag truthful for any tooling that reads it).
            role.InitialPermissionsSeeded = true;
        }

        db.SaveChanges();
    }

    private static void SeedInitialBusinessRolePermissionsIfMissing(
        AppDbContext db,
        IReadOnlyList<PermissionCatalog.Entry> catalog,
        RbacSeedData.Bundle bundle,
        IReadOnlySet<string> newGrantOnceCodes)
    {
        var permissionIdByCode = db.Permissions
            .ToDictionary(p => RbacConventions.BuildCode(p.Module, p.Action), p => p.Id, StringComparer.OrdinalIgnoreCase);
        var allCodes = catalog.Select(e => e.Code).ToList();

        // System roles are handled by ForceSyncSystemRolePermissions.
        var businessRoles = db.Roles.Where(r => !r.IsSystem).ToList();

        var groupIdByCode = db.RoleGroups.ToDictionary(g => g.Code, g => g.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var role in businessRoles)
        {
            if (!bundle.RolePermissions.TryGetValue(role.Code, out var defaults)) continue;
            if (role.GrantsByDepartment)
            {
                SeedDepartmentGrants(db, role, defaults, allCodes, permissionIdByCode, groupIdByCode, newGrantOnceCodes);
                continue;
            }

            var declaredCodes = PermissionCatalog
                .ExpandPatterns(defaults.Patterns, allCodes, defaults.Deny)
                .Where(permissionIdByCode.ContainsKey)
                .ToList();

            if (!role.InitialPermissionsSeeded)
            {
                // A role can already have part of its default matrix when an
                // earlier seed was interrupted. Add only the missing pairs so
                // the unique (RoleId, PermissionId) index is never violated.
                var existingIds = db.RolePermissions
                    .Where(rp => rp.RoleId == role.Id)
                    .Select(rp => rp.PermissionId)
                    .ToHashSet();
                var rows = declaredCodes
                    .Select(c => permissionIdByCode[c])
                    .Where(id => !existingIds.Contains(id))
                    .Select(id => new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionId = id,
                        CreatedAt = DateTime.UtcNow,
                    });
                db.RolePermissions.AddRange(rows);
                role.InitialPermissionsSeeded = true;
            }
            else
            {
                // Grow-only reconciliation: when a new permission is added to
                // the catalog AFTER the role was first seeded, a role whose
                // declared patterns match the new code stops receiving it
                // (admins would have to grant it by hand for every environment).
                // Add-only avoids silently un-doing admin overrides while
                // still letting new-catalog additions flow through.
                var existingIds = db.RolePermissions
                    .Where(rp => rp.RoleId == role.Id)
                    .Select(rp => rp.PermissionId)
                    .ToHashSet();
                var toAdd = declaredCodes
                    // Legal template grants are introduced once by SeedNewLegalTemplatePermissions.
                    // Do not re-grant them after an administrator explicitly revokes them.
                    .Where(code => !code.StartsWith("permit.templates.", StringComparison.OrdinalIgnoreCase))
                    .Where(code => !IsRevocableGrant(code, newGrantOnceCodes) ||
                        role.Code == RbacRoleCodes.Accountant &&
                        code == HseModule + ".view" &&
                        newGrantOnceCodes.Contains(HseModule + ".fine.approve"))
                    .Where(code => !IsArchiveGrantCopiedOnce(code))
                    .Select(c => permissionIdByCode[c])
                    .Where(id => !existingIds.Contains(id))
                    .Select(id => new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionId = id,
                        CreatedAt = DateTime.UtcNow,
                    })
                    .ToList();
                if (toAdd.Count > 0) db.RolePermissions.AddRange(toAdd);
            }
        }

        db.SaveChanges();
    }

    /// <summary>
    /// A department-scoped role (DEPT_HEAD) gets each department's declared set on first seed, then
    /// only newly shipped codes, the same grow-only rule as other business roles.
    /// </summary>
    private static void SeedDepartmentGrants(
        AppDbContext db,
        Role role,
        RbacSeedData.RolePermissionDefaults defaults,
        IReadOnlyList<string> allCodes,
        IReadOnlyDictionary<string, int> permissionIdByCode,
        IReadOnlyDictionary<string, int> groupIdByCode,
        IReadOnlySet<string> newGrantOnceCodes)
    {
        foreach (var (groupCode, department) in defaults.Departments ?? new Dictionary<string, RbacSeedData.RolePermissionDefaults>())
        {
            if (!groupIdByCode.TryGetValue(groupCode, out var groupId))
                throw new InvalidOperationException($"RBAC role '{role.Code}' references unknown group '{groupCode}'.");
            var existingIds = db.RolePermissions
                .Where(rp => rp.RoleId == role.Id && rp.RoleGroupId == groupId)
                .Select(rp => rp.PermissionId)
                .ToHashSet();
            var rows = PermissionCatalog.ExpandPatterns(department.Patterns, allCodes, department.Deny)
                .Where(permissionIdByCode.ContainsKey)
                .Where(code => !role.InitialPermissionsSeeded ||
                    !code.StartsWith("permit.templates.", StringComparison.OrdinalIgnoreCase) &&
                    !IsRevocableGrant(code, newGrantOnceCodes) && !IsArchiveGrantCopiedOnce(code) &&
                    !IsSiteTaskGrantOnce(role.Code, groupCode, code))
                .Select(code => permissionIdByCode[code])
                .Where(id => !existingIds.Contains(id))
                .Select(id => new RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = id,
                    RoleGroupId = groupId,
                    CreatedAt = DateTime.UtcNow,
                });
            db.RolePermissions.AddRange(rows);
        }
        role.InitialPermissionsSeeded = true;
    }

    private const string PermitExemptionModule = "permit.exemptions";
    private const string HrModulePrefix = "hr.";
    private const string HrRequestModule = "hr.requests";
    private const string CashFlowModule = "finance.cashflow";
    private const string ProfitModule = "finance.profit";
    private const string TaxModule = "finance.tax";
    private const string LoansModule = "finance.loans";
    private const string HseModule = "construction.hse";
    private const string QsModule = "construction.qs";
    private const string QsManageCode = "construction.qs.manage";

    private static bool IsGrantOnceCode(string code) =>
        code.StartsWith(ApprovalRecordPermissions.CodePrefix, StringComparison.OrdinalIgnoreCase) ||
        code.StartsWith(PermitExemptionModule + RbacConventions.CodeSeparator, StringComparison.OrdinalIgnoreCase) ||
        code.StartsWith(HrModulePrefix, StringComparison.OrdinalIgnoreCase) ||
        code.StartsWith(CashFlowModule + RbacConventions.CodeSeparator, StringComparison.OrdinalIgnoreCase) ||
        code.StartsWith(ProfitModule + RbacConventions.CodeSeparator, StringComparison.OrdinalIgnoreCase) ||
        code.StartsWith(TaxModule + RbacConventions.CodeSeparator, StringComparison.OrdinalIgnoreCase) ||
        code.StartsWith(LoansModule + RbacConventions.CodeSeparator, StringComparison.OrdinalIgnoreCase) ||
        code.StartsWith(HseModule + RbacConventions.CodeSeparator, StringComparison.OrdinalIgnoreCase) ||
        code.Equals(QsManageCode, StringComparison.OrdinalIgnoreCase) ||
        // construction.qa-qc.plan and plan-approve (005 FR-024): an ADMIN revoke sticks.
        code.StartsWith("construction.qa-qc.plan", StringComparison.OrdinalIgnoreCase) ||
        code.Equals(TwoFactorPermissions.Required, StringComparison.OrdinalIgnoreCase);

    private static bool IsRevocableGrant(string code, IReadOnlySet<string> newGrantOnceCodes) =>
        IsGrantOnceCode(code) && !newGrantOnceCodes.Contains(code);

    private static bool IsArchiveGrantCopiedOnce(string code) =>
        code is "crm.contracts.appendix-archive" or "crm.contracts.appendix-restore"
            or "crm.customers.archive" or "crm.customers.restore";

    // The head of Construction got these later (005 FR-082). Existing databases get them once from the
    // GrantConstructionHeadTaskRights migration, so an ADMIN revoke is not undone at the next start.
    private static bool IsSiteTaskGrantOnce(string roleCode, string groupCode, string code) =>
        roleCode == RbacRoleCodes.DepartmentHead && groupCode == RoleGroupCodes.Construction &&
        code is "construction.tasks.manage" or "construction.tasks.archive" or "construction.tasks.restore";

    private static void BackfillUserRoleEntityIds(AppDbContext db)
    {
        var roleIdByCode = db.Roles
            .Where(r => r.IsSystem)
            .ToDictionary(r => r.Code, r => r.Id, StringComparer.OrdinalIgnoreCase);

        var users = db.Users.Where(u => u.RoleEntityId == null).ToList();
        if (users.Count == 0) return;

        foreach (var u in users)
        {
            if (roleIdByCode.TryGetValue(UserRoleCodeMapper.ToCode(u.Role), out var id))
            {
                u.RoleEntityId = id;
            }
        }

        db.SaveChanges();
    }
}
