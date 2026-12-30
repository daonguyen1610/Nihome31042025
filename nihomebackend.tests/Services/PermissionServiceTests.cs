using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Security-critical: PermissionService is what every authorization check will
/// ultimately consult. Tests must cover every fail-closed branch so a regression
/// cannot accidentally grant privileges.
/// </summary>
public class PermissionServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly PermissionService _svc;

    public PermissionServiceTests()
    {
        _db = DbContextFactory.Create();
        RbacSeeder.Seed(_db);
        _svc = new PermissionService(_db);
    }

    public void Dispose() => _db.Dispose();

    private ApplicationUser AddUser(string phone, UserRole legacyRole, int? roleEntityId = null, bool isActive = true)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = phone,
            PasswordHash = "x",
            Role = legacyRole,
            RoleEntityId = roleEntityId,
            IsActive = isActive,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    private OperationalProject AddOperationalProject(int? projectManagerUserId = null)
    {
        var customer = new Customer { Name = "Membership customer", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();
        var project = new OperationalProject
        {
            Code = $"OP-{Guid.NewGuid():N}"[..12],
            Name = "Membership project",
            CustomerId = customer.Id,
            ProjectManagerUserId = projectManagerUserId,
        };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        return project;
    }

    private DesignProject AddDesignProject(OperationalProject project)
    {
        var design = new DesignProject
        {
            OperationalProjectId = project.Id,
            ProjectCode = $"DP-{Guid.NewGuid():N}"[..12],
            Name = "Membership design project",
            CustomerId = project.CustomerId,
        };
        _db.DesignProjects.Add(design);
        _db.SaveChanges();
        return design;
    }

    private void AddMember(
        OperationalProject project,
        ApplicationUser user,
        int? designProjectId,
        DateTime? endedAt = null,
        ProjectTeamRoleCode? roleCode = null,
        ProjectRoleScope scope = ProjectRoleScope.Project,
        string? scopeValue = null)
    {
        var member = new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            DesignProjectId = designProjectId,
            UserId = user.Id,
            Position = "Site Engineer",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            EndedAt = endedAt,
            CreatedByUserId = user.Id,
            UpdatedByUserId = user.Id,
        };
        if (roleCode.HasValue)
        {
            member.Roles.Add(new OperationalProjectMemberRole
            {
                RoleCode = roleCode.Value,
                Scope = scope,
                ScopeValue = scopeValue,
                StartedAt = DateTime.UtcNow.AddDays(-1),
            });
        }
        _db.OperationalProjectMembers.Add(member);
        _db.SaveChanges();
    }

    [Fact]
    public async Task BatchRolePermissions_KeepsOnlyUsersWhoseRoleHoldsEveryCode()
    {
        var both = new NihomeBackend.Models.Rbac.Role { Code = "QUOTE_DECIDER", Name = "Quote decider", IsActive = true };
        var viewOnly = new NihomeBackend.Models.Rbac.Role { Code = "QUOTE_READER", Name = "Quote reader", IsActive = true };
        _db.Roles.AddRange(both, viewOnly);
        var view = new NihomeBackend.Models.Rbac.Permission { Module = "crm.quotes", Action = "view" };
        var approve = new NihomeBackend.Models.Rbac.Permission { Module = "crm.quotes", Action = "approve" };
        _db.Permissions.AddRange(view, approve);
        _db.SaveChanges();
        _db.RolePermissions.AddRange(
            new NihomeBackend.Models.Rbac.RolePermission { RoleId = both.Id, PermissionId = view.Id },
            new NihomeBackend.Models.Rbac.RolePermission { RoleId = both.Id, PermissionId = approve.Id },
            new NihomeBackend.Models.Rbac.RolePermission { RoleId = viewOnly.Id, PermissionId = view.Id });
        _db.SaveChanges();
        var decider = AddUser("0900000094", UserRole.USER, both.Id);
        var reader = AddUser("0900000095", UserRole.USER, viewOnly.Id);

        var allowed = await _svc.FilterByRolePermissionsAsync([decider.Id, reader.Id],
            ["crm.quotes.view", "crm.quotes.approve"]);

        Assert.Equal([decider.Id], allowed.ToList());
        // The one-code form reads through the same rule.
        Assert.Equal(new[] { decider.Id, reader.Id }.Order(),
            (await _svc.FilterByRolePermissionAsync([decider.Id, reader.Id], "crm.quotes.view")).Order());
    }

    [Fact]
    public async Task BatchRolePermission_MatchesSingleUserResolutionAfterRoleChanges()
    {
        var legacy = AddUser("0900000091", UserRole.SUPER_ADMIN);
        var procurement = _db.Roles.Single(r => r.Code == "PROCUREMENT");
        var custom = new NihomeBackend.Models.Rbac.Role { Code = "IFC_RECEIVER", Name = "IFC receiver", IsActive = true };
        _db.Roles.Add(custom);
        _db.SaveChanges();
        var permission = _db.Permissions.Single(p => p.Module == "proc.ifc" && p.Action == "view");
        _db.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission { RoleId = custom.Id, PermissionId = permission.Id });
        _db.SaveChanges();
        var receiver = AddUser("0900000092", UserRole.USER, custom.Id);
        var inactive = AddUser("0900000093", UserRole.SUPER_ADMIN, procurement.Id);
        procurement.IsActive = false;
        _db.SaveChanges();
        var ids = new[] { legacy.Id, receiver.Id, inactive.Id };
        var allowed = await _svc.FilterByRolePermissionAsync(ids, "proc.ifc.view");
        Assert.Contains(legacy.Id, allowed);
        Assert.Contains(receiver.Id, allowed);
        Assert.DoesNotContain(inactive.Id, allowed);
        foreach (var id in ids) Assert.Equal(await _svc.HasAsync(id, "proc.ifc.view"), allowed.Contains(id));
        _db.RolePermissions.Remove(_db.RolePermissions.Single(p => p.RoleId == custom.Id));
        _db.SaveChanges();
        Assert.DoesNotContain(receiver.Id, await _svc.FilterByRolePermissionAsync(ids, "proc.ifc.view"));
    }

    [Fact]
    public async Task BatchRolePermission_AModuleReadRightAnswersForItsViewCodesOnly()
    {
        var role = new NihomeBackend.Models.Rbac.Role { Code = "SITE_READER", Name = "Site reader", IsActive = true };
        _db.Roles.Add(role);
        _db.SaveChanges();
        var module = _db.Permissions.Single(p => p.Module == "construction" && p.Action == "view");
        _db.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission { RoleId = role.Id, PermissionId = module.Id });
        _db.SaveChanges();
        var reader = AddUser("0900000096", UserRole.USER, role.Id);

        Assert.Contains(reader.Id, await _svc.FilterByRolePermissionAsync([reader.Id], "construction.tasks.view"));
        Assert.DoesNotContain(reader.Id, await _svc.FilterByRolePermissionAsync([reader.Id], "construction.tasks.manage"));
        Assert.DoesNotContain(reader.Id, await _svc.FilterByRolePermissionAsync([reader.Id], "proc.ifc.view"));
    }

    [Fact]
    public async Task SuperAdmin_ResolvesToFullCatalog()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var user = AddUser("0900000001", UserRole.SUPER_ADMIN, sa.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Equal(_db.Permissions.Count(), perms.Count);
        Assert.Contains("users.manage", perms);
    }

    [Fact]
    public async Task Admin_DoesNotIncludeUsersManageByDefaultPolicy()
    {
        var admin = _db.Roles.Single(r => r.Code == SystemRoleCodes.Admin);
        var user = AddUser("0900000002", UserRole.ADMIN, admin.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Contains("rbac.roles.manage", perms);
        Assert.DoesNotContain("users.manage", perms);
    }

    [Fact]
    public async Task User_OnlyGetsProfileMePermissions()
    {
        var userRole = _db.Roles.Single(r => r.Code == SystemRoleCodes.User);
        var user = AddUser("0900000003", UserRole.USER, userRole.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Equal(new HashSet<string> { "profile.me.view", "profile.me.update" }, perms);
    }

    [Fact]
    public async Task InactiveUser_ResolvesToEmpty_EvenIfRoleIsSuperAdmin()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var user = AddUser("0900000004", UserRole.SUPER_ADMIN, sa.Id, isActive: false);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Empty(perms);
    }

    [Fact]
    public async Task InactiveRole_ResolvesToEmpty_AndDoesNotFallBackToEnum()
    {
        // Security guarantee: if admin deactivates a role, the user must NOT
        // silently inherit privileges via the legacy enum fallback.
        var admin = _db.Roles.Single(r => r.Code == SystemRoleCodes.Admin);
        admin.IsActive = false;
        _db.SaveChanges();

        var user = AddUser("0900000005", UserRole.ADMIN, admin.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Empty(perms);
    }

    [Fact]
    public async Task NoRoleEntityId_FallsBackToActiveSystemRoleMatchingEnum()
    {
        var user = AddUser("0900000006", UserRole.ADMIN, roleEntityId: null);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.NotEmpty(perms);
        Assert.Contains("rbac.roles.view", perms);
        Assert.DoesNotContain("users.manage", perms);
    }

    [Fact]
    public async Task NoRoleEntityId_AndEnumIsCustom_ResolvesToEmpty()
    {
        // A user could be stored with RoleEntityId=null and an enum value that
        // does not map to any SYSTEM role (e.g. corrupted legacy data).
        // Must fail closed.
        var user = new ApplicationUser
        {
            PhoneNumber = "0900000007",
            FullName = "x",
            PasswordHash = "x",
            // Force a non-system role via reflection-free trick: set enum to USER
            // then null the FK and rename the user's role at runtime. We can
            // simulate "unmapped" by setting RoleEntityId to null and changing
            // the role to a value that's not in SystemRoleCodes — but the enum
            // only has USER/ADMIN/SUPER_ADMIN, all of which are system. So this
            // tests the realistic path: NO FK + legacy enum still works
            // (covered above). Here we make the system role inactive so the
            // lookup yields null.
            Role = UserRole.USER,
            RoleEntityId = null,
            IsActive = true,
        };
        _db.Users.Add(user);
        _db.SaveChanges();

        var userRole = _db.Roles.Single(r => r.Code == SystemRoleCodes.User);
        userRole.IsActive = false;
        _db.SaveChanges();

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Empty(perms);
    }

    [Fact]
    public async Task UnknownUserId_ResolvesToEmpty()
    {
        var perms = await _svc.GetForUserAsync(999_999);
        Assert.Empty(perms);
    }

    [Fact]
    public async Task ZeroOrNegativeUserId_ResolvesToEmpty()
    {
        Assert.Empty(await _svc.GetForUserAsync(0));
        Assert.Empty(await _svc.GetForUserAsync(-1));
    }

    [Fact]
    public async Task InactivePermissionRow_IsExcluded()
    {
        // Deactivating a permission catalog entry must immediately revoke it
        // for every role that had it via role_permissions.
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var perm = _db.Permissions.Single(p => p.Module == "users" && p.Action == "manage");
        perm.IsActive = false;
        _db.SaveChanges();

        var user = AddUser("0900000008", UserRole.SUPER_ADMIN, sa.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.DoesNotContain("users.manage", perms);
        Assert.Contains("dashboard.view", perms);
    }

    [Fact]
    public async Task HasAsync_ReturnsTrue_WhenCodeInSet()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var user = AddUser("0900000009", UserRole.SUPER_ADMIN, sa.Id);

        Assert.True(await _svc.HasAsync(user.Id, "users.manage"));
    }

    [Fact]
    public async Task HasAsync_ReturnsFalse_ForUnknownCode()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var user = AddUser("0900000010", UserRole.SUPER_ADMIN, sa.Id);

        Assert.False(await _svc.HasAsync(user.Id, "does.not.exist"));
    }

    [Fact]
    public async Task HasAsync_FailsClosed_OnEmptyOrWhitespaceCode()
    {
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var user = AddUser("0900000011", UserRole.SUPER_ADMIN, sa.Id);

        Assert.False(await _svc.HasAsync(user.Id, ""));
        Assert.False(await _svc.HasAsync(user.Id, "   "));
        Assert.False(await _svc.HasAsync(user.Id, null!));
    }

    [Fact]
    public async Task RoleEntityIdTakesPrecedenceOverLegacyEnum()
    {
        // Bob's enum says USER but he has been promoted to ADMIN by setting
        // RoleEntityId. The new FK wins — he must NOT be capped to USER scope.
        var admin = _db.Roles.Single(r => r.Code == SystemRoleCodes.Admin);
        var user = AddUser("0900000012", UserRole.USER, admin.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Contains("rbac.roles.manage", perms);
    }

    [Fact]
    public async Task OperationalProjectMember_GainsOperationalProjectViewOnly()
    {
        var userRole = _db.Roles.Single(r => r.Code == SystemRoleCodes.User);
        var user = AddUser("0900000014", UserRole.USER, userRole.Id);
        var project = AddOperationalProject();
        AddMember(project, user, designProjectId: null);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Contains("operations.projects.view", perms);
        Assert.DoesNotContain("design.projects.view", perms);
        Assert.Contains("profile.me.view", perms);
    }

    [Fact]
    public async Task DesignProjectMember_GainsDesignViewPermissions()
    {
        var userRole = _db.Roles.Single(r => r.Code == SystemRoleCodes.User);
        var user = AddUser("0900000015", UserRole.USER, userRole.Id);
        var project = AddOperationalProject();
        var design = AddDesignProject(project);
        AddMember(project, user, design.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Contains("design.projects.view", perms);
        Assert.Contains("design.concepts.view", perms);
        Assert.Contains("design.basic.view", perms);
        Assert.Contains("design.shop.view", perms);
        Assert.Contains("design.revisions.view", perms);
        Assert.Contains("design.ifc.view", perms);
        // Membership derives read access only.
        Assert.DoesNotContain("design.projects.manage", perms);
        Assert.DoesNotContain("design.basic.manage", perms);
    }

    [Fact]
    public async Task RootProjectManager_GainsDesignViewPermissions()
    {
        var userRole = _db.Roles.Single(r => r.Code == SystemRoleCodes.User);
        var user = AddUser("0900000016", UserRole.USER, userRole.Id);
        var project = AddOperationalProject(projectManagerUserId: user.Id);
        AddDesignProject(project);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Contains("operations.projects.view", perms);
        Assert.Contains("design.projects.view", perms);
        // Root project management does not imply design-dossier write access.
        Assert.DoesNotContain("design.projects.manage", perms);
    }

    [Theory]
    [InlineData(ProjectTeamRoleCode.SiteEngineer)]
    [InlineData(ProjectTeamRoleCode.QuantitySurveyor)]
    [InlineData(ProjectTeamRoleCode.Observer)]
    public async Task NonDesignRoleMember_DoesNotGainManagePermissions(ProjectTeamRoleCode roleCode)
    {
        var userRole = _db.Roles.Single(r => r.Code == SystemRoleCodes.User);
        var user = AddUser("0900000019", UserRole.USER, userRole.Id);
        var project = AddOperationalProject();
        var design = AddDesignProject(project);
        AddMember(project, user, design.Id, roleCode: roleCode);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Contains("design.projects.view", perms);
        Assert.DoesNotContain("design.projects.manage", perms);
        Assert.DoesNotContain("design.basic.manage", perms);
    }

    [Fact]
    public async Task EndedMembership_DoesNotGrantViewPermissions()
    {
        var userRole = _db.Roles.Single(r => r.Code == SystemRoleCodes.User);
        var user = AddUser("0900000017", UserRole.USER, userRole.Id);
        var project = AddOperationalProject();
        var design = AddDesignProject(project);
        AddMember(project, user, design.Id, endedAt: DateTime.UtcNow);

        var perms = await _svc.GetForUserAsync(user.Id);

        Assert.Equal(new HashSet<string> { "profile.me.view", "profile.me.update" }, perms);
    }

    [Fact]
    public async Task AdminEditOfMatrix_IsReflectedImmediately()
    {
        // Strip rbac.roles.manage from ADMIN at runtime and verify the next
        // call reflects the change (no stale caching).
        var admin = _db.Roles.Single(r => r.Code == SystemRoleCodes.Admin);
        var user = AddUser("0900000013", UserRole.ADMIN, admin.Id);
        Assert.Contains("rbac.roles.manage", await _svc.GetForUserAsync(user.Id));

        var perm = _db.Permissions.Single(p => p.Module == "rbac.roles" && p.Action == "manage");
        var row = _db.RolePermissions.Single(rp => rp.RoleId == admin.Id && rp.PermissionId == perm.Id);
        _db.RolePermissions.Remove(row);
        _db.SaveChanges();

        Assert.DoesNotContain("rbac.roles.manage", await _svc.GetForUserAsync(user.Id));
    }

    [Theory]
    [InlineData("finance", "finance.payments.view", "finance.payments.manage")]
    [InlineData("permit", "permit.checklists.view", "permit.templates.publish")]
    [InlineData("proc", "proc.boq.view", "proc.warehouse.post")]
    [InlineData("construction", "construction.qa-qc.view", "construction.qa-qc.create")]
    public async Task ModuleView_GrantsEveryViewOfItsModuleButNoWrite(string module, string read, string write)
    {
        var role = new NihomeBackend.Models.Rbac.Role { Code = $"{module.ToUpperInvariant()}_VIEWER", Name = "Module viewer", IsActive = true };
        _db.Roles.Add(role);
        _db.SaveChanges();
        var moduleView = _db.Permissions.Single(p => p.Module == module && p.Action == "view");
        _db.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission { RoleId = role.Id, PermissionId = moduleView.Id });
        _db.SaveChanges();
        var user = AddUser("0900000096", UserRole.USER, role.Id);

        var perms = await _svc.GetForUserAsync(user.Id);

        var moduleViews = _db.Permissions.Where(p => p.Module.StartsWith(module + ".") && p.Action == "view")
            .Select(p => p.Module + "." + p.Action).ToList();
        Assert.Contains(read, moduleViews);
        Assert.All(moduleViews, code => Assert.Contains(code, perms));
        Assert.DoesNotContain(write, perms);
        Assert.All(perms, code => Assert.True(code == $"{module}.view" || code.StartsWith(module + ".") && code.EndsWith(".view"), code));
    }
}
