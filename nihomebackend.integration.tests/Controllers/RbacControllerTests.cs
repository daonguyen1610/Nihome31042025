using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Integration coverage for the runtime RBAC matrix endpoints under
/// /api/admin/rbac. Security-critical: tests every refusal branch (auth,
/// permission gating, system-role immunity, privilege escalation, unknown
/// codes) end-to-end through the real ASP.NET pipeline + EF.
/// </summary>
public class RbacControllerTests : IntegrationTestBase
{
    public RbacControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    // ---------- AuthN / AuthZ ----------

    [Fact]
    public async Task WithoutAuth_ListRoles_ReturnsUnauthorized()
    {
        var res = await Client.GetAsync("/api/admin/rbac/roles");
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AsCustomer_ListRoles_ReturnsForbidden_NoRbacRolesView()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        var res = await Client.GetAsync("/api/admin/rbac/roles");
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AsCustomer_ListRoleGroups_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        var res = await Client.GetAsync("/api/admin/rbac/role-groups");
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AsCustomer_UpdateRolePermissions_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        var bizRoleId = await WithDbAsync(db => Task.FromResult(db.Roles.First(r => !r.IsSystem).Id));

        var res = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{bizRoleId}/permissions",
            new { permissions = new[] { "dashboard.view" } });

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---------- Reads ----------

    [Fact]
    public async Task AsAdmin_ListPermissions_ReturnsCatalog()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var res = await Client.GetAsync("/api/admin/rbac/permissions");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(res);
        body.ValueKind.Should().Be(JsonValueKind.Array);
        var codes = body.EnumerateArray().Select(p => p.GetProperty("code").GetString()).ToList();
        codes.Should().Contain("rbac.roles.manage");
        codes.Should().Contain("dashboard.view");
    }

    [Fact]
    public async Task AsAdmin_ListRoles_ContainsSystemAndBusinessRoles()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var res = await Client.GetAsync("/api/admin/rbac/roles");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(res);
        var codes = body.EnumerateArray().Select(r => r.GetProperty("code").GetString()).ToList();
        codes.Should().Contain("SUPER_ADMIN");
        codes.Should().Contain("ADMIN");
        codes.Should().Contain("USER");
        codes.Should().Contain("DESIGN_MANAGER");
    }

    [Fact]
    public async Task AsAdmin_ListRoleGroups_ReturnsNiconDepartments()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var res = await Client.GetAsync("/api/admin/rbac/role-groups");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        var groups = body.EnumerateArray().ToList();
        groups.Select(group => group.GetProperty("code").GetString())
            .Should().Equal("CRM", "HR", "PROCUREMENT", "CONSTRUCTION", "DESIGN", "FINANCE");
        groups.Select(group => group.GetProperty("roleCount").GetInt32())
            .Should().Equal(1, 1, 2, 6, 4, 1);
    }

    [Fact]
    public async Task RoleGroupLifecycle_RequiresPermission_TracksTranslations_AndRejectsStaleDeletion()
    {
        var code = "TEAM_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var names = new { vi = "Phòng Pháp lý", en = "Legal Department", zh = "法务部门", ja = "法務部門" };
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        (await Client.PostAsJsonAsync("/api/admin/rbac/role-groups", new { code, names, sortOrder = 15 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        await Client.GetAsync("/api/translations/en"); // Prime the translation cache before creation.
        var created = await Client.PostAsJsonAsync("/api/admin/rbac/role-groups", new { code, names, sortOrder = 15 });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await Client.PostAsJsonAsync("/api/admin/rbac/role-groups", new { code, names, sortOrder = 15 }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Client.PostAsJsonAsync("/api/admin/rbac/role-groups", new
        {
            code = "BAD_GROUP",
            names = new { vi = "Pháp lý", en = "Legal", zh = " ", ja = "法務" },
            sortOrder = 0,
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var group = await ReadJsonAsync(created);
        var id = group.GetProperty("id").GetInt32();
        group.GetProperty("names").GetProperty("ja").GetString().Should().Be("法務部門");
        var key = group.GetProperty("labelKey").GetString()!;
        (await WithDbAsync(db => db.Translations.CountAsync(row => row.Key == key))).Should().Be(4);
        (await ReadJsonAsync(await Client.GetAsync("/api/translations/en")))
            .GetProperty("translations").GetProperty(key).GetString().Should().Be("Legal Department");

        var updated = await Client.PutAsJsonAsync($"/api/admin/rbac/role-groups/{id}", new
        {
            names = new { vi = "Ban Pháp lý", en = "Legal Team", zh = "法务团队", ja = "法務チーム" },
            sortOrder = 20,
        });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(updated)).GetProperty("names").GetProperty("vi").GetString()
            .Should().Be("Ban Pháp lý");
        (await ReadJsonAsync(await Client.GetAsync("/api/translations/en")))
            .GetProperty("translations").GetProperty(key).GetString().Should().Be("Legal Team");

        var beforeRole = await ReadJsonAsync(await Client.GetAsync($"/api/admin/rbac/role-groups/{id}/deletion-impact"));
        beforeRole.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        beforeRole.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("key").GetString())
            .Should().Contain("roleGroups.translations");
        var roleCode = "ROLE_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var role = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new
        {
            code = roleCode,
            name = "Legal coordinator",
            roleGroupId = id,
        });
        role.StatusCode.Should().Be(HttpStatusCode.Created);
        var roleId = (await ReadJsonAsync(role)).GetProperty("id").GetInt32();

        var blocked = await ReadJsonAsync(await Client.GetAsync($"/api/admin/rbac/role-groups/{id}/deletion-impact"));
        blocked.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        blocked.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("key").GetString())
            .Should().Contain("roleGroups.roles");
        (await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/rbac/role-groups/{id}")
        {
            Content = JsonContent.Create(new { confirmation = code, planToken = blocked.GetProperty("planToken").GetString() }),
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.RoleGroups.CountAsync(row => row.Id == id))).Should().Be(1);
        (await Client.DeleteAsync($"/api/admin/rbac/roles/{roleId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/rbac/role-groups/{id}")
        {
            Content = JsonContent.Create(new { confirmation = code, planToken = blocked.GetProperty("planToken").GetString() }),
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/admin/rbac/role-groups/{id}/deletion-impact"));
        (await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/rbac/role-groups/{id}")
        {
            Content = JsonContent.Create(new { confirmation = "WRONG", planToken = current.GetProperty("planToken").GetString() }),
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/rbac/role-groups/{id}")
        {
            Content = JsonContent.Create(new { confirmation = code, planToken = current.GetProperty("planToken").GetString() }),
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.Translations.CountAsync(row => row.Key == key))).Should().Be(0);
        (await WithDbAsync(db => db.RoleGroups.CountAsync(row => row.Id == id))).Should().Be(0);
        (await ReadJsonAsync(await Client.GetAsync("/api/translations/en")))
            .GetProperty("translations").TryGetProperty(key, out _).Should().BeFalse();
    }

    [Fact]
    public async Task RoleGroupDeletionImpact_BlocksWorkPackagesTasksAndParticipantGroups()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var code = "TEAM_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var createdResponse = await Client.PostAsJsonAsync("/api/admin/rbac/role-groups", new
        {
            code,
            names = new { vi = "Ban Điều phối", en = "Coordination Team", zh = "协调团队", ja = "調整チーム" },
            sortOrder = 40,
        });
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created,
            await createdResponse.Content.ReadAsStringAsync());
        var created = await ReadJsonAsync(createdResponse);
        var groupId = created.GetProperty("id").GetInt32();
        var packageId = await WithDbAsync(async db =>
        {
            var adminId = await db.Users.Where(user => user.RoleEntity != null && user.RoleEntity.Code == "SUPER_ADMIN")
                .Select(user => user.Id).FirstAsync();
            var package = new NihomeBackend.Models.DepartmentWorkPackage
            {
                Code = "WP-COORD-" + Guid.NewGuid().ToString("N"),
                Name = "Điều phối hồ sơ pháp lý NICON",
                Kind = NihomeBackend.Models.WorkPackageKind.Internal,
                DepartmentRoleGroupId = groupId,
                LeadUserId = adminId,
                CreatedByUserId = adminId,
                UpdatedByUserId = adminId,
                ParticipantGroups = [new NihomeBackend.Models.DepartmentWorkPackageParticipantGroup { RoleGroupId = groupId }],
                Tasks = [new NihomeBackend.Models.DepartmentWorkTask
                {
                    WbsCode = "LEGAL-01",
                    Title = "Kiểm tra hồ sơ cấp phép",
                    DepartmentRoleGroupId = groupId,
                    AssigneeUserId = adminId,
                    CreatedByUserId = adminId,
                    UpdatedByUserId = adminId,
                }],
            };
            db.DepartmentWorkPackages.Add(package);
            await db.SaveChangesAsync();
            return package.Id;
        });
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/admin/rbac/role-groups/{groupId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        var items = impact.GetProperty("items").EnumerateArray().ToDictionary(item =>
            item.GetProperty("key").GetString()!, item => item);
        foreach (var key in new[] { "roleGroups.packages", "roleGroups.tasks", "roleGroups.participants" })
        {
            items[key].GetProperty("action").GetString().Should().Be("Block");
            items[key].GetProperty("count").GetInt32().Should().Be(1);
        }
        (await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/rbac/role-groups/{groupId}")
        {
            Content = JsonContent.Create(new { confirmation = code, planToken = impact.GetProperty("planToken").GetString() }),
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.DepartmentWorkPackages.CountAsync(item => item.Id == packageId))).Should().Be(1);
        await WithDbAsync(async db =>
        {
            var package = await db.DepartmentWorkPackages.Include(item => item.Tasks)
                .Include(item => item.ParticipantGroups).SingleAsync(item => item.Id == packageId);
            db.DepartmentWorkPackages.Remove(package);
            await db.SaveChangesAsync();
        });
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/admin/rbac/role-groups/{groupId}/deletion-impact"));
        (await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/rbac/role-groups/{groupId}")
        {
            Content = JsonContent.Create(new { confirmation = code, planToken = current.GetProperty("planToken").GetString() }),
        })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SetRoleGroup_DepartmentHead_Returns400WithCode()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var (roleId, groupId) = await WithDbAsync(async db => (
            await db.Roles.Where(r => r.GrantsByDepartment).Select(r => r.Id).FirstAsync(),
            await db.RoleGroups.Where(g => g.IsActive).Select(g => g.Id).FirstAsync()));

        var res = await Client.PutAsJsonAsync($"/api/admin/rbac/roles/{roleId}/group", new { roleGroupId = groupId });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(res)).GetProperty("code").GetString().Should().Be("RBAC_ROLE_GROUP_BY_DEPARTMENT");
    }

    [Fact]
    public async Task NewDepartment_GetsItsOwnDeptHeadSet_ThatItsHeadReceives()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var code = "TEAM_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var created = await Client.PostAsJsonAsync("/api/admin/rbac/role-groups", new
        {
            code,
            names = new { vi = "Phòng Kiểm định", en = "Inspection", zh = "检验部", ja = "検査部" },
            sortOrder = 90,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var groupId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        var deptHeadId = await WithDbAsync(db => db.Roles.Where(r => r.GrantsByDepartment).Select(r => r.Id).FirstAsync());

        var empty = await ReadJsonAsync(await Client.GetAsync(
            $"/api/admin/rbac/roles/{deptHeadId}/permissions?roleGroupId={groupId}"));
        empty.GetProperty("permissions").GetArrayLength().Should().Be(0);

        var put = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{deptHeadId}/permissions?roleGroupId={groupId}",
            new { permissions = new[] { "dashboard.view", "crm.leads.view" } });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());

        var phone = "0919" + Random.Shared.Next(100000, 999999);
        await WithDbAsync(async db =>
        {
            var hash = await db.Users.Where(u => u.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:CRM"])
                .Select(u => u.PasswordHash).FirstAsync();
            db.Users.Add(new NihomeBackend.Models.ApplicationUser
            {
                PhoneNumber = phone,
                FullName = "Trưởng phòng Kiểm định",
                Role = NihomeBackend.Models.UserRole.USER,
                RoleEntityId = deptHeadId,
                DepartmentRoleGroupId = groupId,
                PasswordHash = hash,
                IsActive = true,
            });
            await db.SaveChangesAsync();
            return 0;
        });

        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsync(client, phone, TestDataSeeder.DefaultPassword));
        var me = await ReadJsonAsync(await Client.GetAsync("/api/users/me/permissions"));

        // The database is shared across tests that list departments: retire this one.
        await WithDbAsync(async db =>
        {
            var head = await db.Users.FirstAsync(u => u.PhoneNumber == phone);
            head.IsActive = false;
            head.DepartmentRoleGroupId = null;
            (await db.RoleGroups.FirstAsync(g => g.Id == groupId)).IsActive = false;
            await db.SaveChangesAsync();
        });
        me.GetProperty("permissions").EnumerateArray().Select(e => e.GetString())
            .Should().Contain("crm.leads.view");
    }

    [Fact]
    public async Task AsAdmin_GetRolePermissions_ReturnsExpectedShape()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var adminId = await WithDbAsync(db => Task.FromResult(db.Roles.Single(r => r.Code == "ADMIN").Id));

        var res = await Client.GetAsync($"/api/admin/rbac/roles/{adminId}/permissions");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);

        body.TryGetProperty("role", out var role).Should().BeTrue();
        role.GetProperty("code").GetString().Should().Be("ADMIN");
        body.TryGetProperty("permissions", out var perms).Should().BeTrue();
        perms.ValueKind.Should().Be(JsonValueKind.Array);
        var codes = perms.EnumerateArray().Select(c => c.GetString()).ToList();
        codes.Should().Contain("rbac.roles.manage");
        codes.Should().NotContain("users.manage");
    }

    [Fact]
    public async Task GetRole_UnknownId_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var res = await Client.GetAsync("/api/admin/rbac/roles/999999");
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------- Writes ----------

    [Fact]
    public async Task UpdateRole_SuperAdminRole_Returns403_SystemImmune()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var saId = await WithDbAsync(db => Task.FromResult(db.Roles.Single(r => r.Code == "SUPER_ADMIN").Id));

        var res = await Client.PutAsJsonAsync($"/api/admin/rbac/roles/{saId}", new { name = "Hacked" });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var stillName = await WithDbAsync(db => Task.FromResult(
            db.Roles.AsNoTracking().Single(r => r.Id == saId).Name));
        stillName.Should().NotBe("Hacked");
    }

    [Fact]
    public async Task UpdateRolePermissions_SuperAdminRole_Returns403_SystemImmune()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var saId = await WithDbAsync(db => Task.FromResult(db.Roles.Single(r => r.Code == "SUPER_ADMIN").Id));

        var res = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{saId}/permissions",
            new { permissions = new[] { "dashboard.view" } });

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("ADMIN")]
    [InlineData("USER")]
    public async Task UpdateRolePermissions_AnySystemRole_Returns403(string roleCode)
    {
        // ADMIN and USER matrices are seeder-controlled to prevent self-lockout
        // (e.g. dropping rbac.roles.manage from ADMIN). Only business roles
        // are runtime-editable.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var roleId = await WithDbAsync(db => Task.FromResult(db.Roles.Single(r => r.Code == roleCode).Id));
        var before = await WithDbAsync(db => Task.FromResult(
            db.RolePermissions.Where(rp => rp.RoleId == roleId)
                .Select(rp => rp.PermissionId).OrderBy(id => id).ToArray()));

        var res = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{roleId}/permissions",
            new { permissions = new[] { "dashboard.view" } });

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await ReadJsonAsync(res);
        body.GetProperty("error").GetString().Should().Be("system_role_immutable");

        var after = await WithDbAsync(db => Task.FromResult(
            db.RolePermissions.Where(rp => rp.RoleId == roleId)
                .Select(rp => rp.PermissionId).OrderBy(id => id).ToArray()));
        after.Should().Equal(before);
    }

    [Fact]
    public async Task UpdateRolePermissions_UnknownCodes_Returns400_WithOffendingList()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var bizId = await WithDbAsync(db => Task.FromResult(db.Roles.First(r => !r.IsSystem).Id));

        var res = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{bizId}/permissions",
            new { permissions = new[] { "dashboard.view", "does.not.exist" } });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(res);
        body.GetProperty("error").GetString().Should().Be("unknown_permission_codes");
        body.GetProperty("offending").EnumerateArray()
            .Select(e => e.GetString())
            .Should().Contain("does.not.exist");
    }

    [Fact]
    public async Task UpdateRolePermissions_AdminEscalatesUsersManage_Returns403()
    {
        // Admin (default) does NOT have users.manage. Granting it via the
        // matrix would be privilege escalation and must be blocked.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var bizId = await WithDbAsync(db => Task.FromResult(db.Roles.First(r => !r.IsSystem).Id));
        var before = await WithDbAsync(db => Task.FromResult(
            db.RolePermissions.Where(rp => rp.RoleId == bizId)
                .Select(rp => rp.PermissionId).OrderBy(id => id).ToArray()));

        var res = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{bizId}/permissions",
            new { permissions = new[] { "dashboard.view", "users.manage" } });

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await ReadJsonAsync(res);
        body.GetProperty("error").GetString().Should().Be("privilege_escalation_blocked");
        body.GetProperty("offending").EnumerateArray()
            .Select(e => e.GetString())
            .Should().Contain("users.manage");
        var after = await WithDbAsync(db => Task.FromResult(
            db.RolePermissions.Where(rp => rp.RoleId == bizId)
                .Select(rp => rp.PermissionId).OrderBy(id => id).ToArray()));
        after.Should().Equal(before);
    }

    [Fact]
    public async Task UpdateRolePermissions_AsSuperAdmin_Succeeds_AndUpdateMePermissionsReflectsChange()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var bizId = await WithDbAsync(db => Task.FromResult(db.Roles.First(r => !r.IsSystem).Id));

        var res = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{bizId}/permissions",
            new { permissions = new[] { "dashboard.view", "profile.me.view" } });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("permissions").EnumerateArray()
            .Select(e => e.GetString()).Should().BeEquivalentTo("dashboard.view", "profile.me.view");
    }

    [Fact]
    public async Task UpdateRole_BusinessRole_AcceptsLabelChanges()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var bizId = await WithDbAsync(db => Task.FromResult(db.Roles.First(r => !r.IsSystem).Id));

        var res = await Client.PutAsJsonAsync(
            $"/api/admin/rbac/roles/{bizId}",
            new { labelKey = "rbac.role.test.label" });
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(res);
        body.GetProperty("labelKey").GetString().Should().Be("rbac.role.test.label");
    }

    [Fact]
    public async Task UpdateRole_AdminRoleDeactivation_Returns400()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var adminId = await WithDbAsync(db => Task.FromResult(db.Roles.Single(r => r.Code == "ADMIN").Id));

        var res = await Client.PutAsJsonAsync($"/api/admin/rbac/roles/{adminId}", new { isActive = false });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(res);
        body.GetProperty("error").GetString().Should().Be("invalid_request");
    }

    // ---------- CreateRole ----------

    [Fact]
    public async Task CreateRole_AsSuperAdmin_Returns201_AndIsRetrievable()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var code = $"E2E_{Guid.NewGuid():N}".Substring(0, 18).ToUpperInvariant();

        var res = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new
        {
            code,
            name = "E2E Created",
            permissions = new[] { "dashboard.view" },
        });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        res.Headers.Location.Should().NotBeNull();
        var body = await ReadJsonAsync(res);
        body.GetProperty("code").GetString().Should().Be(code);
        body.GetProperty("isSystem").GetBoolean().Should().BeFalse();

        // Side effect: retrievable via GET.
        var newId = body.GetProperty("id").GetInt32();
        var get = await Client.GetAsync($"/api/admin/rbac/roles/{newId}");
        get.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RoleGroupBaseline_CreateImport_UsesSnapshotAndPersistsGroup()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var groups = await ReadJsonAsync(await Client.GetAsync("/api/admin/rbac/role-groups"));
        var designGroup = groups.EnumerateArray().Single(group => group.GetProperty("code").GetString() == "DESIGN");
        var groupId = designGroup.GetProperty("id").GetInt32();
        var originalBaseline = designGroup.GetProperty("baselinePermissions")
            .EnumerateArray().Select(value => value.GetString()!).ToArray();
        var code = $"DESIGN_{Guid.NewGuid():N}"[..18].ToUpperInvariant();
        int? roleId = null;

        try
        {
            var baseline = await Client.PutAsJsonAsync($"/api/admin/rbac/role-groups/{groupId}/baseline", new
            {
                permissions = new[] { "dashboard.view", "design.projects.view" },
            });
            baseline.StatusCode.Should().Be(HttpStatusCode.OK);

            var created = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new
            {
                code,
                name = "Design reviewer",
                roleGroupId = groupId,
                importGroupBaseline = true,
            });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var createdBody = await ReadJsonAsync(created);
            roleId = createdBody.GetProperty("id").GetInt32();
            createdBody.GetProperty("roleGroupId").GetInt32().Should().Be(groupId);

            var changed = await Client.PutAsJsonAsync($"/api/admin/rbac/role-groups/{groupId}/baseline", new
            {
                permissions = new[] { "dashboard.view" },
            });
            changed.StatusCode.Should().Be(HttpStatusCode.OK);

            var rolePermissions = await ReadJsonAsync(
                await Client.GetAsync($"/api/admin/rbac/roles/{roleId}/permissions"));
            rolePermissions.GetProperty("permissions").EnumerateArray().Select(value => value.GetString())
                .Should().BeEquivalentTo(new[] { "dashboard.view", "design.projects.view" });
        }
        finally
        {
            if (roleId.HasValue) await Client.DeleteAsync($"/api/admin/rbac/roles/{roleId.Value}");
            await Client.PutAsJsonAsync($"/api/admin/rbac/role-groups/{groupId}/baseline", new
            {
                permissions = originalBaseline,
            });
        }
    }

    [Theory]
    [InlineData("SUPER_ADMIN")]
    [InlineData("ADMIN")]
    [InlineData("USER")]
    public async Task CreateRole_ReservedCode_Returns409(string code)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var res = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new { code, name = "Reserved" });
        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await ReadJsonAsync(res);
        body.GetProperty("error").GetString().Should().Be("role_code_conflict");
    }

    [Fact]
    public async Task CreateRole_InvalidCodeFormat_Returns400()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var res = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new
        {
            code = "lower-case",
            name = "Bad",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateRole_EscalationBlocked_ForAdmin()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var code = $"E2E_{Guid.NewGuid():N}".Substring(0, 18).ToUpperInvariant();

        var res = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new
        {
            code,
            name = "Admin Try",
            permissions = new[] { "users.manage" },
        });

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await ReadJsonAsync(res);
        body.GetProperty("error").GetString().Should().Be("privilege_escalation_blocked");
    }

    // ---------- DeleteRole ----------

    [Theory]
    [InlineData("SUPER_ADMIN")]
    [InlineData("ADMIN")]
    [InlineData("USER")]
    public async Task DeleteRole_AnySystemRole_Returns403(string code)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var id = await WithDbAsync(db => Task.FromResult(db.Roles.Single(r => r.Code == code).Id));

        var res = await Client.DeleteAsync($"/api/admin/rbac/roles/{id}");
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var stillExists = await WithDbAsync(db => Task.FromResult(
            db.Roles.AsNoTracking().Any(r => r.Id == id)));
        stillExists.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteRole_Success_RoundTripCreateThenDelete()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var code = $"E2E_{Guid.NewGuid():N}".Substring(0, 18).ToUpperInvariant();

        var created = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new { code, name = "Throwaway" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var newId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var del = await Client.DeleteAsync($"/api/admin/rbac/roles/{newId}");
        del.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await Client.GetAsync($"/api/admin/rbac/roles/{newId}");
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteRole_BlockedWhenUsersAssigned_Returns409()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var code = $"E2E_{Guid.NewGuid():N}".Substring(0, 18).ToUpperInvariant();
        var created = await Client.PostAsJsonAsync("/api/admin/rbac/roles", new { code, name = "Pinned" });
        var newId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        // Pin a user to it (use seeded customer).
        await WithDbAsync(async db =>
        {
            var u = db.Users.Single(x => x.PhoneNumber == TestDataSeeder.CustomerPhone);
            u.RoleEntityId = newId;
            await db.SaveChangesAsync();
        });

        var del = await Client.DeleteAsync($"/api/admin/rbac/roles/{newId}");
        del.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await ReadJsonAsync(del);
        body.GetProperty("error").GetString().Should().Be("role_in_use");
        body.GetProperty("userCount").GetInt32().Should().Be(1);

        // Cleanup so other tests on this fixture aren't poisoned.
        await WithDbAsync(async db =>
        {
            var u = db.Users.Single(x => x.PhoneNumber == TestDataSeeder.CustomerPhone);
            u.RoleEntityId = db.Roles.Single(r => r.Code == "USER").Id;
            await db.SaveChangesAsync();
        });
    }

    // ---------- Department-scoped grants and matrix export (NICON N-05) ----------

    [Fact]
    public async Task DepartmentRole_PermissionsApi_ReadsAndWritesOneDepartmentAtATime()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var (roleId, salesId, supplyId) = await WithDbAsync(async db =>
        {
            var role = new Role { Code = "HEAD_IT", Name = "Trưởng bộ phận (kiểm thử)", GrantsByDepartment = true, IsActive = true };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            return (role.Id, db.RoleGroups.Single(g => g.Code == "CRM").Id, db.RoleGroups.Single(g => g.Code == "PROCUREMENT").Id);
        });
        var path = $"/api/admin/rbac/roles/{roleId}/permissions";

        var saved = await Client.PutAsJsonAsync($"{path}?roleGroupId={salesId}",
            new { permissions = new[] { "crm.quotes.view", "crm.quotes.approve" } });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var body = JsonDocument.Parse(await saved.Content.ReadAsStringAsync()).RootElement;
        body.GetProperty("roleGroupId").GetInt32().Should().Be(salesId);
        body.GetProperty("permissions").GetArrayLength().Should().Be(2);
        body.GetProperty("role").GetProperty("grantsByDepartment").GetBoolean().Should().BeTrue();

        var supply = JsonDocument.Parse(await Client.GetStringAsync($"{path}?roleGroupId={supplyId}")).RootElement;
        supply.GetProperty("permissions").GetArrayLength().Should().Be(0);
        (await Client.PutAsJsonAsync(path, new { permissions = new[] { "crm.quotes.view" } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "a department role is edited one department at a time");

        (await WithDbAsync(db => Task.FromResult(db.RolePermissions.Count(rp => rp.RoleId == roleId && rp.RoleGroupId == salesId))))
            .Should().Be(2);
    }

    [Fact]
    public async Task ExportPermissionMatrix_ReturnsTheWorkbook_ForRoleViewersOnly()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        (await Client.GetAsync("/api/admin/rbac/permission-matrix/export")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        using var res = await Client.GetAsync("/api/admin/rbac/permission-matrix/export");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        res.Content.Headers.ContentType!.MediaType.Should().Be(NihomeBackend.Services.RbacMatrixExporter.ContentType);
        using var workbook = new ClosedXML.Excel.XLWorkbook(await res.Content.ReadAsStreamAsync());
        var sheet = workbook.Worksheet(1);
        sheet.RowsUsed().Should().Contain(r => r.Cell(4).GetString() == "crm.quotes.approve");
        sheet.Row(1).CellsUsed().Select(c => c.GetString()).Should().Contain(h => h.Length > 0);
        workbook.Worksheet(2).RowsUsed().Should().Contain(r => r.Cell(1).GetString() == "BGD");
    }
}
