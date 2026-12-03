using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Security-critical: RoleService is the write surface for the runtime RBAC
/// matrix. Tests must cover every refusal branch (system-role immunity,
/// privilege escalation, unknown codes, deactivating system roles) so a
/// regression cannot silently grant excess privileges.
/// </summary>
public class RoleServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly RoleService _svc;
    private readonly PermissionService _permSvc;
    private readonly Mock<IAuditLogger> _audit = new();
    private readonly Mock<INotificationService> _notif = new();

    public RoleServiceTests()
    {
        _db = DbContextFactory.Create();
        RbacSeeder.Seed(_db);
        _permSvc = new PermissionService(_db);
        _svc = new RoleService(_db, _permSvc, _audit.Object, _notif.Object,
            new TranslationService(_db, new Microsoft.Extensions.Caching.Memory.MemoryCache(
                new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions())));
        _notif.Setup(n => n.CreateForAdminsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync(0);
    }

    public void Dispose() => _db.Dispose();

    private ApplicationUser AddUser(string phone, UserRole legacyRole, int? roleEntityId = null, bool isActive = true)
    {
        var u = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = phone,
            PasswordHash = "x",
            Role = legacyRole,
            RoleEntityId = roleEntityId,
            IsActive = isActive,
        };
        _db.Users.Add(u);
        _db.SaveChanges();
        return u;
    }

    private int SuperAdminUserId()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        return AddUser($"09{Random.Shared.Next(10000000, 99999999)}", UserRole.SUPER_ADMIN, sa.Id).Id;
    }

    private int AdminUserId()
    {
        var admin = _db.Roles.Single(r => r.Code == SystemRoleCodes.Admin);
        return AddUser($"09{Random.Shared.Next(10000000, 99999999)}", UserRole.ADMIN, admin.Id).Id;
    }

    // ---------- Reads ----------

    [Fact]
    public async Task ListRoles_ReturnsAllSeededRoles_WithSystemRolesFirst()
    {
        var list = await _svc.ListRolesAsync();

        Assert.Contains(list, r => r.Code == SystemRoleCodes.SuperAdmin && r.IsSystem);
        Assert.Contains(list, r => r.Code == SystemRoleCodes.Admin && r.IsSystem);
        Assert.Contains(list, r => r.Code == SystemRoleCodes.User && r.IsSystem);
        // System roles ordered before business roles.
        var firstNonSystem = list.FindIndex(r => !r.IsSystem);
        if (firstNonSystem >= 0)
            Assert.All(list.Take(firstNonSystem), r => Assert.True(r.IsSystem));
    }

    [Fact]
    public async Task ListPermissions_ReturnsActiveCatalog()
    {
        var list = await _svc.ListPermissionsAsync();
        Assert.NotEmpty(list);
        Assert.All(list, p => Assert.False(string.IsNullOrWhiteSpace(p.Code)));
        Assert.Contains(list, p => p.Code == "rbac.roles.manage");
    }

    [Fact]
    public async Task GetRolePermissions_NullForUnknownRole()
    {
        var rp = await _svc.GetRolePermissionsAsync(999_999);
        Assert.Null(rp);
    }

    [Fact]
    public async Task GetRolePermissions_ReturnsRoleAndPermissionsForSuperAdmin()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var rp = await _svc.GetRolePermissionsAsync(sa.Id);
        Assert.NotNull(rp);
        Assert.Equal(SystemRoleCodes.SuperAdmin, rp!.Role.Code);
        Assert.Equal(_db.Permissions.Count(), rp.Permissions.Count);
    }

    [Fact]
    public async Task ListRoleGroups_ReturnsSeededNiconRoleMemberships_WithPermissionDefaults()
    {
        var groups = await _svc.ListRoleGroupsAsync();

        Assert.Equal(new[] { "CRM", "HR", "PROCUREMENT", "CONSTRUCTION", "DESIGN", "FINANCE" },
            groups.Select(group => group.Code));
        Assert.All(groups, group => Assert.NotEmpty(group.BaselinePermissions));
        // N-05: DEPT_HEAD has no group (one role for every department); QS is SITE_QS and TENDER_QS.
        Assert.Equal(new[] { 1, 1, 2, 6, 4, 1 }, groups.Select(group => group.RoleCount));
    }

    // ---------- UpdateRole ----------

    [Fact]
    public async Task UpdateRole_NotFound_WhenIdMissing()
    {
        var result = await _svc.UpdateRoleAsync(999_999, new UpdateRoleRequest { Name = "x" }, SuperAdminUserId());
        Assert.Equal(RoleWriteStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task UpdateRole_SuperAdminIsImmune()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var result = await _svc.UpdateRoleAsync(sa.Id, new UpdateRoleRequest { Name = "Hacked" }, SuperAdminUserId());
        Assert.Equal(RoleWriteStatus.ForbiddenSystemRole, result.Status);
        Assert.NotEqual("Hacked", _db.Roles.AsNoTracking().Single(r => r.Id == sa.Id).Name);
    }

    [Fact]
    public async Task UpdateRole_CannotDeactivateSystemRole()
    {
        var admin = _db.Roles.Single(r => r.Code == SystemRoleCodes.Admin);
        var result = await _svc.UpdateRoleAsync(admin.Id, new UpdateRoleRequest { IsActive = false }, SuperAdminUserId());
        Assert.Equal(RoleWriteStatus.InvalidRequest, result.Status);
        Assert.True(_db.Roles.AsNoTracking().Single(r => r.Id == admin.Id).IsActive);
    }

    [Fact]
    public async Task UpdateRole_BusinessRole_AppliesLabelChangesAndEmitsAudit()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        var actor = SuperAdminUserId();

        var result = await _svc.UpdateRoleAsync(biz.Id, new UpdateRoleRequest
        {
            Name = "Renamed",
            LabelKey = "rbac.role.x.label",
        }, actor);

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal("Renamed", result.Value!.Name);
        _audit.Verify(a => a.Log(It.Is<AuditEvent>(e =>
            e.ResourceType == "rbac.role" && e.ResourceId == biz.Code && e.Status == "success")), Times.Once);
        _notif.Verify(n => n.CreateForAdminsAsync("rbac", It.IsAny<string>(), biz.Code, It.IsAny<string?>()), Times.Once);
    }

    [Fact]
    public async Task UpdateRole_NoChanges_DoesNotEmitAuditOrNotification()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        var result = await _svc.UpdateRoleAsync(biz.Id, new UpdateRoleRequest(), SuperAdminUserId());
        Assert.Equal(RoleWriteStatus.Success, result.Status);
        _audit.Verify(a => a.Log(It.IsAny<AuditEvent>()), Times.Never);
        _notif.Verify(n => n.CreateForAdminsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    // ---------- UpdateRolePermissions ----------

    [Fact]
    public async Task UpdatePermissions_NotFound_WhenIdMissing()
    {
        var result = await _svc.UpdateRolePermissionsAsync(
            999_999, new UpdateRolePermissionsRequest { Permissions = ["dashboard.view"] }, SuperAdminUserId());
        Assert.Equal(RoleWriteStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task UpdatePermissions_SuperAdminIsImmune()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var before = _db.RolePermissions.Count(rp => rp.RoleId == sa.Id);

        var result = await _svc.UpdateRolePermissionsAsync(
            sa.Id, new UpdateRolePermissionsRequest { Permissions = ["dashboard.view"] }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.ForbiddenSystemRole, result.Status);
        Assert.Equal(before, _db.RolePermissions.Count(rp => rp.RoleId == sa.Id));
    }

    [Theory]
    [InlineData("ADMIN")]
    [InlineData("USER")]
    public async Task UpdatePermissions_AnySystemRoleIsImmune_PreventsSelfLockout(string roleCode)
    {
        // ADMIN and USER matrices are sized by the seeder so an admin cannot
        // accidentally drop rbac.roles.manage (self-lockout) or strip USER's
        // profile.me.* (locks every non-admin user out of their own profile).
        var sys = _db.Roles.Single(r => r.Code == roleCode);
        var before = _db.RolePermissions.Where(rp => rp.RoleId == sys.Id)
            .Select(rp => rp.PermissionId).OrderBy(id => id).ToList();

        var result = await _svc.UpdateRolePermissionsAsync(
            sys.Id, new UpdateRolePermissionsRequest { Permissions = ["dashboard.view"] }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.ForbiddenSystemRole, result.Status);
        var after = _db.RolePermissions.Where(rp => rp.RoleId == sys.Id)
            .Select(rp => rp.PermissionId).OrderBy(id => id).ToList();
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task UpdatePermissions_RejectsUnknownCodes_AndPersistsNothing()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        var before = _db.RolePermissions.Where(rp => rp.RoleId == biz.Id).Select(rp => rp.PermissionId).ToHashSet();

        var result = await _svc.UpdateRolePermissionsAsync(biz.Id, new UpdateRolePermissionsRequest
        {
            Permissions = ["dashboard.view", "does.not.exist", "also.bogus"],
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.InvalidPermissionCodes, result.Status);
        Assert.Equal(new[] { "also.bogus", "does.not.exist" }, result.OffendingCodes);
        var after = _db.RolePermissions.Where(rp => rp.RoleId == biz.Id).Select(rp => rp.PermissionId).ToHashSet();
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task UpdatePermissions_BlocksEscalationByNonSuperAdmin()
    {
        // Admin (default policy) does NOT have users.manage. They must not be
        // able to grant it to any role — including business roles they can
        // otherwise edit.
        var biz = _db.Roles.First(r => !r.IsSystem);
        var actor = AdminUserId();

        var result = await _svc.UpdateRolePermissionsAsync(biz.Id, new UpdateRolePermissionsRequest
        {
            Permissions = ["rbac.roles.view", "rbac.roles.manage", "users.manage"],
        }, actor);

        Assert.Equal(RoleWriteStatus.ForbiddenEscalation, result.Status);
        Assert.Contains("users.manage", result.OffendingCodes!);
        Assert.DoesNotContain(_db.RolePermissions.Include(rp => rp.Permission)
            .Where(rp => rp.RoleId == biz.Id)
            .Select(rp => rp.Permission.Module + "." + rp.Permission.Action),
            c => c == "users.manage");
    }

    [Fact]
    public async Task UpdatePermissions_SuperAdminCanGrantAnything()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        var actor = SuperAdminUserId();

        var result = await _svc.UpdateRolePermissionsAsync(biz.Id, new UpdateRolePermissionsRequest
        {
            Permissions = ["dashboard.view", "users.manage"],
        }, actor);

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Contains("users.manage", result.Value!.Permissions);
    }

    [Fact]
    public async Task UpdatePermissions_ReplacesSet_AddsRemovedDiffAudited()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        // Pre-set to a known small subset.
        var allPerms = _db.Permissions.ToList();
        var dash = allPerms.Single(p => p.Module == "dashboard" && p.Action == "view");
        var meView = allPerms.Single(p => p.Module == "profile.me" && p.Action == "view");
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(rp => rp.RoleId == biz.Id));
        _db.RolePermissions.Add(new RolePermission { RoleId = biz.Id, PermissionId = dash.Id });
        _db.RolePermissions.Add(new RolePermission { RoleId = biz.Id, PermissionId = meView.Id });
        _db.SaveChanges();

        var result = await _svc.UpdateRolePermissionsAsync(biz.Id, new UpdateRolePermissionsRequest
        {
            // Drop profile.me.view, keep dashboard.view, add profile.me.update.
            Permissions = ["dashboard.view", "profile.me.update"],
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal(new[] { "dashboard.view", "profile.me.update" }, result.Value!.Permissions);
        _audit.Verify(a => a.Log(It.Is<AuditEvent>(e =>
            e.Action == "rbac.role.permissions.update" &&
            e.ResourceId == biz.Code &&
            e.Status == "success")), Times.Once);
    }

    [Fact]
    public async Task UpdatePermissions_NoChange_DoesNotEmitAuditOrNotification()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        var current = _db.RolePermissions.Include(rp => rp.Permission)
            .Where(rp => rp.RoleId == biz.Id)
            .Select(rp => rp.Permission.Module + "." + rp.Permission.Action)
            .ToList();

        var result = await _svc.UpdateRolePermissionsAsync(biz.Id,
            new UpdateRolePermissionsRequest { Permissions = current }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        _audit.Verify(a => a.Log(It.IsAny<AuditEvent>()), Times.Never);
        _notif.Verify(n => n.CreateForAdminsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task UpdatePermissions_TrimsAndDeduplicatesInput()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        var result = await _svc.UpdateRolePermissionsAsync(biz.Id, new UpdateRolePermissionsRequest
        {
            Permissions = ["  dashboard.view  ", "DASHBOARD.VIEW", "dashboard.view"],
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal(new[] { "dashboard.view" }, result.Value!.Permissions);
    }

    // ---------- Role groups and baselines ----------

    [Fact]
    public async Task UpdateRoleGroupBaseline_PersistsAllowedPermissions()
    {
        var group = _db.RoleGroups.Single(item => item.Code == "DESIGN");

        var result = await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["dashboard.view", "design.projects.view"] },
            SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal(new[] { "dashboard.view", "design.projects.view" }, result.Value!.BaselinePermissions);
        _audit.Verify(logger => logger.Log(It.Is<AuditEvent>(entry =>
            entry.Action == "rbac.role-group.baseline.update" && entry.ResourceId == "DESIGN")), Times.Once);
    }

    [Fact]
    public async Task UpdateRoleGroupBaseline_BlocksPrivilegeEscalation()
    {
        var group = _db.RoleGroups.Single(item => item.Code == "DESIGN");
        var before = _db.RoleGroupPermissions.Where(item => item.RoleGroupId == group.Id)
            .Select(item => item.PermissionId).OrderBy(id => id).ToList();

        var result = await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["users.manage"] },
            AdminUserId());

        Assert.Equal(RoleWriteStatus.ForbiddenEscalation, result.Status);
        Assert.Equal(before, _db.RoleGroupPermissions.Where(item => item.RoleGroupId == group.Id)
            .Select(item => item.PermissionId).OrderBy(id => id).ToList());
    }

    [Fact]
    public async Task UpdateRoleGroupBaseline_RejectsUnknownPermissionCode()
    {
        var group = _db.RoleGroups.Single(item => item.Code == "DESIGN");
        var before = _db.RoleGroupPermissions.Where(item => item.RoleGroupId == group.Id)
            .Select(item => item.PermissionId).OrderBy(id => id).ToList();

        var result = await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["does.not.exist"] },
            SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.InvalidPermissionCodes, result.Status);
        Assert.Equal(before, _db.RoleGroupPermissions.Where(item => item.RoleGroupId == group.Id)
            .Select(item => item.PermissionId).OrderBy(id => id).ToList());
    }

    [Fact]
    public async Task UpdateRoleGroupBaseline_AllowsNarrowingWithoutRegrantingExistingPermission()
    {
        var group = _db.RoleGroups.Single(item => item.Code == "DESIGN");
        await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["dashboard.view", "users.manage"] },
            SuperAdminUserId());

        var result = await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["users.manage"] },
            AdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal(new[] { "users.manage" }, result.Value!.BaselinePermissions);
    }

    [Fact]
    public async Task SetRoleGroup_AssignsBusinessRole_AndRejectsSystemRole()
    {
        var group = _db.RoleGroups.Single(item => item.Code == "CRM");
        var businessRole = _db.Roles.Single(item => item.Code == "BGD");
        var systemRole = _db.Roles.Single(item => item.Code == SystemRoleCodes.Admin);

        var assigned = await _svc.SetRoleGroupAsync(businessRole.Id,
            new SetRoleGroupRequest { RoleGroupId = group.Id }, SuperAdminUserId());
        var rejected = await _svc.SetRoleGroupAsync(systemRole.Id,
            new SetRoleGroupRequest { RoleGroupId = group.Id }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, assigned.Status);
        Assert.Equal(group.Id, assigned.Value!.RoleGroupId);
        Assert.Equal(RoleWriteStatus.ForbiddenSystemRole, rejected.Status);
    }

    [Fact]
    public async Task SetRoleGroup_RejectsUnknownGroup()
    {
        var businessRole = _db.Roles.Single(item => item.Code == "BGD");

        var result = await _svc.SetRoleGroupAsync(businessRole.Id,
            new SetRoleGroupRequest { RoleGroupId = 999_999 }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.InvalidRequest, result.Status);
        Assert.Null(_db.Roles.AsNoTracking().Single(item => item.Id == businessRole.Id).RoleGroupId);
    }

    [Fact]
    public async Task SetRoleGroup_RefusesRoleThatGrantsByDepartment()
    {
        var deptHead = _db.Roles.Single(item => item.GrantsByDepartment);
        var group = _db.RoleGroups.First(item => item.IsActive);
        var before = deptHead.RoleGroupId;

        var result = await _svc.SetRoleGroupAsync(deptHead.Id,
            new SetRoleGroupRequest { RoleGroupId = group.Id }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.InvalidRequest, result.Status);
        Assert.Equal(RoleService.ErrorRoleGroupByDepartment, result.ErrorCode);
        Assert.Equal(before, _db.Roles.AsNoTracking().Single(item => item.Id == deptHead.Id).RoleGroupId);
    }

    [Fact]
    public async Task ListRoles_CountsDepartmentHeadsPerDepartment()
    {
        var deptHead = _db.Roles.Single(item => item.GrantsByDepartment);
        var groups = _db.RoleGroups.Where(item => item.IsActive).OrderBy(item => item.Id).Take(2).ToList();
        AddUser("0900000001", UserRole.USER, deptHead.Id).DepartmentRoleGroupId = groups[0].Id;
        AddUser("0900000002", UserRole.USER, deptHead.Id).DepartmentRoleGroupId = groups[0].Id;
        AddUser("0900000003", UserRole.USER, deptHead.Id).DepartmentRoleGroupId = groups[1].Id;
        await _db.SaveChangesAsync();

        var row = (await _svc.ListRolesAsync()).Single(item => item.Id == deptHead.Id);

        Assert.Equal(2, row.DepartmentUserCounts[groups[0].Id]);
        Assert.Equal(1, row.DepartmentUserCounts[groups[1].Id]);
        Assert.Empty((await _svc.ListRolesAsync()).Single(item => item.Code == "BGD").DepartmentUserCounts);
    }

    [Fact]
    public async Task UpdatePermissions_AuditsAndLinksTheDepartment()
    {
        var deptHead = _db.Roles.Single(item => item.GrantsByDepartment);
        var group = _db.RoleGroups.First(item => item.IsActive);
        var current = (await _svc.GetRolePermissionsAsync(deptHead.Id, default, group.Id))!.Permissions;
        var next = current.Contains("dashboard.view")
            ? current.Where(code => code != "dashboard.view").ToList()
            : current.Append("dashboard.view").ToList();

        var result = await _svc.UpdateRolePermissionsAsync(deptHead.Id,
            new UpdateRolePermissionsRequest { Permissions = next }, SuperAdminUserId(), default, group.Id);

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        _audit.Verify(a => a.Log(It.Is<AuditEvent>(e =>
            e.Action == "rbac.role.permissions.update" &&
            e.Message!.Contains(group.Code) &&
            System.Text.Json.JsonSerializer.Serialize(e.Metadata, (System.Text.Json.JsonSerializerOptions?)null)
                .Contains($"\"departmentCode\":\"{group.Code}\""))), Times.Once);
        _notif.Verify(n => n.CreateForAdminsAsync("rbac", It.IsAny<string>(), It.IsAny<string?>(),
            $"/admin/roles/{deptHead.Id}?department={group.Code}"), Times.Once);
    }

    [Fact]
    public async Task GetPermissions_NewDepartmentStartsWithAnEmptySet()
    {
        var deptHead = _db.Roles.Single(item => item.GrantsByDepartment);
        var group = new RoleGroup { Code = "QA_NEW", LabelKey = "x", SortOrder = 999, IsActive = true };
        _db.RoleGroups.Add(group);
        await _db.SaveChangesAsync();

        var result = await _svc.GetRolePermissionsAsync(deptHead.Id, default, group.Id);

        Assert.NotNull(result);
        Assert.Empty(result!.Permissions);
    }

    // ---------- CreateRole ----------

    [Fact]
    public async Task CreateRole_Succeeds_WithoutInitialPermissions()
    {
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "MARKETING",
            Name = "Marketing",
            LabelKey = "rbac.role.marketing.label",
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal("MARKETING", result.Value!.Code);
        Assert.False(result.Value.IsSystem);
        Assert.Equal(0, result.Value.PermissionCount);
        Assert.True(_db.Roles.AsNoTracking().Single(r => r.Code == "MARKETING").InitialPermissionsSeeded);
        _audit.Verify(a => a.Log(It.Is<AuditEvent>(e => e.Action == "rbac.role.create")), Times.Once);
    }

    [Fact]
    public async Task CreateRole_RejectsBaselineImportWithoutGroup()
    {
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "NO_GROUP",
            Name = "No group",
            ImportGroupBaseline = true,
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.InvalidRequest, result.Status);
        Assert.False(_db.Roles.AsNoTracking().Any(role => role.Code == "NO_GROUP"));
    }

    [Fact]
    public async Task CreateRole_NormalisesCodeToUpperCase()
    {
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "marketing",
            Name = "Marketing",
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal("MARKETING", result.Value!.Code);
    }

    [Theory]
    [InlineData("SUPER_ADMIN")]
    [InlineData("ADMIN")]
    [InlineData("USER")]
    public async Task CreateRole_RejectsReservedSystemCodes(string code)
    {
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = code,
            Name = "x",
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task CreateRole_RejectsDuplicateCode()
    {
        var existing = _db.Roles.First(r => !r.IsSystem).Code;
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = existing,
            Name = "Dup",
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task CreateRole_RejectsUnknownPermissionCodes()
    {
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "MARKETING",
            Name = "Marketing",
            Permissions = ["dashboard.view", "does.not.exist"],
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.InvalidPermissionCodes, result.Status);
        Assert.False(_db.Roles.AsNoTracking().Any(r => r.Code == "MARKETING"));
    }

    [Fact]
    public async Task CreateRole_BlocksEscalationOnInitialPermissions()
    {
        // ADMIN doesn't have users.manage; cannot seed it onto a new role.
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "MARKETING",
            Name = "Marketing",
            Permissions = ["dashboard.view", "users.manage"],
        }, AdminUserId());

        Assert.Equal(RoleWriteStatus.ForbiddenEscalation, result.Status);
        Assert.Contains("users.manage", result.OffendingCodes!);
        Assert.False(_db.Roles.AsNoTracking().Any(r => r.Code == "MARKETING"));
    }

    [Fact]
    public async Task CreateRole_PersistsInitialPermissions_WhenAllowed()
    {
        var result = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "MARKETING",
            Name = "Marketing",
            Permissions = ["dashboard.view", "profile.me.view"],
        }, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        var roleId = _db.Roles.Single(r => r.Code == "MARKETING").Id;
        var codes = _db.RolePermissions.Include(rp => rp.Permission)
            .Where(rp => rp.RoleId == roleId)
            .Select(rp => rp.Permission.Module + "." + rp.Permission.Action)
            .OrderBy(c => c).ToList();
        Assert.Equal(new[] { "dashboard.view", "profile.me.view" }, codes);
    }

    [Fact]
    public async Task CreateRole_ImportsGroupBaseline_AsOneTimeSnapshot()
    {
        var group = _db.RoleGroups.Single(item => item.Code == "DESIGN");
        var actor = SuperAdminUserId();
        await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["dashboard.view", "design.projects.view"] }, actor);

        var created = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "DESIGN_REVIEWER",
            Name = "Design reviewer",
            RoleGroupId = group.Id,
            ImportGroupBaseline = true,
        }, actor);
        await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["dashboard.view"] }, actor);

        Assert.Equal(RoleWriteStatus.Success, created.Status);
        Assert.Equal(group.Id, created.Value!.RoleGroupId);
        var rolePermissions = await _svc.GetRolePermissionsAsync(created.Value.Id);
        Assert.Equal(new[] { "dashboard.view", "design.projects.view" }, rolePermissions!.Permissions);
    }

    [Fact]
    public async Task CreateRole_ExplicitPermissionsOverrideGroupBaseline()
    {
        var group = _db.RoleGroups.Single(item => item.Code == "CRM");
        var actor = SuperAdminUserId();
        await _svc.UpdateRoleGroupBaselineAsync(group.Id,
            new UpdateRolePermissionsRequest { Permissions = ["dashboard.view"] }, actor);

        var created = await _svc.CreateRoleAsync(new CreateRoleRequest
        {
            Code = "CRM_EMPTY",
            Name = "CRM empty",
            RoleGroupId = group.Id,
            ImportGroupBaseline = true,
            Permissions = [],
        }, actor);

        Assert.Equal(RoleWriteStatus.Success, created.Status);
        Assert.Equal(0, created.Value!.PermissionCount);
    }

    // ---------- DeleteRole ----------

    [Fact]
    public async Task DeleteRole_NotFound_WhenIdMissing()
    {
        var result = await _svc.DeleteRoleAsync(999_999, SuperAdminUserId());
        Assert.Equal(RoleWriteStatus.NotFound, result.Status);
    }

    [Theory]
    [InlineData("SUPER_ADMIN")]
    [InlineData("ADMIN")]
    [InlineData("USER")]
    public async Task DeleteRole_AnySystemRole_Forbidden(string code)
    {
        var sys = _db.Roles.Single(r => r.Code == code);
        var result = await _svc.DeleteRoleAsync(sys.Id, SuperAdminUserId());
        Assert.Equal(RoleWriteStatus.ForbiddenSystemRole, result.Status);
        Assert.True(_db.Roles.AsNoTracking().Any(r => r.Id == sys.Id));
    }

    [Fact]
    public async Task DeleteRole_Blocked_WhenUsersAssigned()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        AddUser("0900000099", UserRole.USER, biz.Id);

        var result = await _svc.DeleteRoleAsync(biz.Id, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.InUse, result.Status);
        Assert.Equal(1, result.UserCount);
        Assert.True(_db.Roles.AsNoTracking().Any(r => r.Id == biz.Id));
    }

    [Fact]
    public async Task DeleteRole_Succeeds_AndCascadesRolePermissions()
    {
        var biz = _db.Roles.First(r => !r.IsSystem);
        var beforePerms = _db.RolePermissions.Count(rp => rp.RoleId == biz.Id);
        Assert.True(beforePerms > 0, "seed expectation");

        var result = await _svc.DeleteRoleAsync(biz.Id, SuperAdminUserId());

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.False(_db.Roles.AsNoTracking().Any(r => r.Id == biz.Id));
        // EF InMemory honours FK cascades configured via Fluent API.
        Assert.Equal(0, _db.RolePermissions.Count(rp => rp.RoleId == biz.Id));
        _audit.Verify(a => a.Log(It.Is<AuditEvent>(e => e.Action == "rbac.role.delete")), Times.Once);
        _notif.Verify(n => n.CreateForAdminsAsync("rbac", "rbac.notification.role-deleted.title", biz.Code, It.IsAny<string?>()), Times.Once);
    }
}
