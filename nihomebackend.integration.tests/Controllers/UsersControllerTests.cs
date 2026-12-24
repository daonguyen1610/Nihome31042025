using System.Net;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.IntegrationTests.Controllers;

public class UsersControllerTests : IntegrationTestBase
{
    public UsersControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/users")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsAdmin_ReturnsOk()
    {
        // ADMIN has users.view (system role: full catalog minus
        // users.manage + system.audit.manage) so listing must succeed; the
        // ability to mutate users is covered by Create_AsAdmin_ReturnsForbidden.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await Client.GetAsync("/api/users")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Create_AsAdmin_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var resp = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = "0900000099",
            fullName = "Blocked",
            password = "P@ssword1",
            role = "ADMIN",
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_AsSuperAdmin_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        (await Client.GetAsync("/api/users")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetRoles_AsSuperAdmin_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        (await Client.GetAsync("/api/users/roles")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task FullRoundTrip_Create_Update_Delete_AsSuperAdmin()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var phone = "0987" + new Random().Next(100000, 999999).ToString();
        var created = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "Test User",
            email = "tu@example.com",
            password = "P@ssword1",
            role = "ADMIN",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var updated = await Client.PutAsJsonAsync($"/api/users/{id}", new
        {
            fullName = "Test User v2",
            role = "ADMIN",
            isActive = false,
        });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);

        (await Client.DeleteAsync($"/api/users/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private async Task<int> CreateUserAsync(string suffix)
    {
        var created = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = "0987" + new Random().Next(100000, 999999),
            fullName = "Hard delete " + suffix,
            email = $"hd-{suffix}-{Guid.NewGuid():N}@example.com",
            password = "P@ssword1",
            role = "ADMIN",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
    }

    private Task<HttpResponseMessage> HardDeleteAsync(int id, object body) =>
        Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/users/{id}/hard")
        {
            Content = JsonContent.Create(body),
        });

    [Fact]
    public async Task HardDelete_PreviewThenConfirm_RemovesTheAccount()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var id = await CreateUserAsync("clean");

        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/users/{id}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        var response = await HardDeleteAsync(id, new
        {
            planToken = impact.GetProperty("planToken").GetString(),
            confirmation = impact.GetProperty("requiredConfirmation").GetString(),
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"/api/users/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task HardDelete_WithoutThePreviewToken_IsRejectedAndKeepsTheAccount()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var id = await CreateUserAsync("untokened");

        (await HardDeleteAsync(id, new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.GetAsync($"/api/users/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task HardDelete_AccountWithRecords_ListsThemAndRefusesToDelete()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var id = await CreateUserAsync("owner");
        await WithDbAsync(async db =>
        {
            db.Vendors.Add(new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = $"HD-{Guid.NewGuid():N}"[..20],
                CompanyName = "Vendor of the account",
                VendorType = VendorType.Supplier,
                CreatedByUserId = id,
            });
            await db.SaveChangesAsync();
        });

        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/users/{id}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "user.records.procurementFinance" &&
            item.GetProperty("action").GetString() == "Block");
        var response = await HardDeleteAsync(id, new
        {
            planToken = impact.GetProperty("planToken").GetString(),
            confirmation = impact.GetProperty("requiredConfirmation").GetString(),
        });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("USER_DELETE_BLOCKED");
        (await Client.GetAsync($"/api/users/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GlobalExceptionHandler_ReturnsProblemDetailsWithTraceId_OnDuplicatePhone()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var phone = "0987" + new Random().Next(100000, 999999).ToString();
        var first = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "First User",
            email = $"first-{Guid.NewGuid():N}@example.com",
            password = "P@ssword1",
            role = "USER",
        });
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var duplicate = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "Dup User",
            email = $"dup-{Guid.NewGuid():N}@example.com",
            password = "P@ssword1",
            role = "USER",
        });

        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        duplicate.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

        var body = await ReadJsonAsync(duplicate);
        // RFC-7807 ProblemDetails shape: status, detail (human-readable), and
        // a traceId extension that matches the server's HttpContext.TraceIdentifier.
        body.GetProperty("status").GetInt32().Should().Be(409);
        body.GetProperty("detail").GetString().Should().Contain("Phone");
        body.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
        // The legacy "message" mirror was removed; clients must read "detail".
        body.TryGetProperty("message", out _).Should().BeFalse();
    }

    // -------------------- Custom RBAC role assignment --------------------

    [Fact]
    public async Task Create_WithCustomBusinessRole_AssignsRoleEntityId()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var customCode = $"BIZ_{Guid.NewGuid():N}".Substring(0, 12).ToUpperInvariant();
        await SeedCustomRole(customCode, "Custom Business Role");

        var phone = "0987" + new Random().Next(100000, 999999).ToString();
        var created = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "Custom Role User",
            email = $"custom-{Guid.NewGuid():N}@example.com",
            password = "P@ssword1",
            role = customCode,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await ReadJsonAsync(created);
        var newId = body.GetProperty("id").GetInt32();
        body.GetProperty("role").GetString().Should().Be(customCode);
        body.GetProperty("roleName").GetString().Should().Be("Custom Business Role");
        body.GetProperty("roleId").GetInt32().Should().BeGreaterThan(0);

        // Verify persistence: RoleEntityId is set; legacy enum mirrors as USER
        // (custom roles never auto-elevate via the enum-based gates).
        await WithDbAsync(async db =>
        {
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == newId);
            user.RoleEntityId.Should().NotBeNull();
            user.Role.Should().Be(UserRole.USER);
        });

        // Cleanup so fixture isn't polluted for later tests.
        (await Client.DeleteAsync($"/api/users/{newId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Update_FromSystemRoleToCustomBusinessRole_PersistsBothSides()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var customCode = $"BIZ_{Guid.NewGuid():N}".Substring(0, 12).ToUpperInvariant();
        await SeedCustomRole(customCode, "Promoted Role");

        var phone = "0987" + new Random().Next(100000, 999999).ToString();
        var created = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "Will Be Promoted",
            email = $"promote-{Guid.NewGuid():N}@example.com",
            password = "P@ssword1",
            role = "USER",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var updated = await Client.PutAsJsonAsync($"/api/users/{id}", new
        {
            role = customCode,
        });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(updated);
        body.GetProperty("role").GetString().Should().Be(customCode);
        body.GetProperty("roleName").GetString().Should().Be("Promoted Role");

        (await Client.DeleteAsync($"/api/users/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Create_WithUnknownRoleCode_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var phone = "0987" + new Random().Next(100000, 999999).ToString();
        var resp = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "Bad Role",
            email = $"bad-{Guid.NewGuid():N}@example.com",
            password = "P@ssword1",
            role = "TOTALLY_UNKNOWN_ROLE_CODE",
        });

        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(resp);
        body.GetProperty("detail").GetString()!.ToLowerInvariant().Should().Contain("role");
    }

    private async Task SeedCustomRole(string code, string name)
    {
        await WithDbAsync(async db =>
        {
            if (!await db.Roles.AnyAsync(r => r.Code == code))
            {
                db.Roles.Add(new Role
                {
                    Code = code,
                    Name = name,
                    IsSystem = false,
                    IsActive = true,
                    InitialPermissionsSeeded = true,
                });
                await db.SaveChangesAsync();
            }
        });
    }

    [Fact]
    public async Task List_FiltersByTheDepartmentThatFollowsTheUsersRole()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var (crmId, designId) = WithDb(db => (
            db.RoleGroups.Single(group => group.Code == "CRM").Id,
            db.RoleGroups.Single(group => group.Code == "DESIGN").Id));
        var phone = "0986" + new Random().Next(100000, 999999);
        var created = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "Nhân viên kinh doanh mới",
            email = $"{phone}@nicon.test",
            password = "P@ssword1",
            role = "SALE",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());

        async Task<bool> ListedIn(int departmentId)
        {
            var body = await ReadJsonAsync(await Client.GetAsync($"/api/users?departmentId={departmentId}&search={phone}"));
            return body.GetProperty("items").EnumerateArray().Any();
        }

        (await ListedIn(crmId)).Should().BeTrue();
        (await ListedIn(designId)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateAndRoleChange_ReturnTheDepartmentOfTheNewRole()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var (crmId, designId) = WithDb(db => (
            db.RoleGroups.Single(group => group.Code == "CRM").Id,
            db.RoleGroups.Single(group => group.Code == "DESIGN").Id));
        var phone = "0984" + new Random().Next(100000, 999999);

        var created = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = phone,
            fullName = "Nhân viên mới",
            email = $"{phone}@nicon.test",
            password = "P@ssword1",
            role = "SALE",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdBody = await ReadJsonAsync(created);
        createdBody.GetProperty("departmentId").GetInt32().Should().Be(crmId);
        var id = createdBody.GetProperty("id").GetInt32();

        var moved = await Client.PutAsJsonAsync($"/api/users/{id}", new { role = "ARCHITECT" });
        moved.StatusCode.Should().Be(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
        var movedBody = await ReadJsonAsync(moved);
        movedBody.GetProperty("departmentId").GetInt32().Should().Be(designId);
        movedBody.GetProperty("departmentLabelKey").GetString().Should().Be("rbac.group.design");

        var left = await Client.PutAsJsonAsync($"/api/users/{id}", new { role = "ADMIN" });
        left.StatusCode.Should().Be(HttpStatusCode.OK, await left.Content.ReadAsStringAsync());
        (await ReadJsonAsync(left)).GetProperty("departmentId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task DepartmentHead_NeedsADepartment_AndKeepsTheOneChosen()
    {
        // NICON N-05: DEPT_HEAD is one role; the department decides which set of permissions applies.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var financeId = WithDb(db => db.RoleGroups.Single(group => group.Code == "FINANCE").Id);
        var phone = "0983" + new Random().Next(100000, 999999);
        object Payload(int? departmentId) => new
        {
            phoneNumber = phone,
            fullName = "Kế toán trưởng mới",
            email = $"{phone}@nicon.test",
            password = "P@ssword1",
            role = "DEPT_HEAD",
            departmentId,
        };

        var missing = await Client.PostAsJsonAsync("/api/users", Payload(null));
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(missing)).GetProperty("code").GetString().Should().Be("USER_DEPARTMENT_REQUIRED");

        var created = await Client.PostAsJsonAsync("/api/users", Payload(financeId));
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(created);
        body.GetProperty("departmentId").GetInt32().Should().Be(financeId);

        // Editing the name keeps the department; the role group sync must not clear it.
        var renamed = await Client.PutAsJsonAsync($"/api/users/{body.GetProperty("id").GetInt32()}",
            new { fullName = "Kế toán trưởng" });
        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());
        (await ReadJsonAsync(renamed)).GetProperty("departmentId").GetInt32().Should().Be(financeId);

        // A salesperson promoted without a department picked does not become head of Kinh doanh.
        var salePhone = "0982" + new Random().Next(100000, 999999);
        var sale = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = salePhone,
            fullName = "Nhân viên kinh doanh",
            email = $"{salePhone}@nicon.test",
            password = "P@ssword1",
            role = "SALE",
        });
        sale.StatusCode.Should().Be(HttpStatusCode.Created);
        var promoted = await Client.PutAsJsonAsync($"/api/users/{(await ReadJsonAsync(sale)).GetProperty("id").GetInt32()}",
            new { role = "DEPT_HEAD" });
        promoted.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(promoted)).GetProperty("code").GetString().Should().Be("USER_DEPARTMENT_REQUIRED");
    }

    [Fact]
    public async Task RoleGroupDeletionImpact_IsBlockedWhileSomeoneBelongsToTheDepartment()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var groupId = await WithDbAsync(async db =>
        {
            // A custom department with no role, and a person assigned to it directly.
            var group = new RoleGroup { Code = $"DEPT-{Guid.NewGuid():N}"[..20], LabelKey = "rbac.group.custom.test" };
            db.RoleGroups.Add(group);
            await db.SaveChangesAsync();
            db.Users.Add(new ApplicationUser
            {
                PhoneNumber = "0985" + new Random().Next(100000, 999999),
                Email = $"{Guid.NewGuid():N}@nicon.test",
                FullName = "Người thuộc phòng thử",
                DepartmentRoleGroupId = group.Id,
            });
            await db.SaveChangesAsync();
            return group.Id;
        });

        var response = await Client.GetAsync($"/api/admin/rbac/role-groups/{groupId}/deletion-impact");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var impact = await ReadJsonAsync(response);
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.ToString().Should().Contain("roleGroups.users");
    }

    [Fact]
    public async Task Create_RefusesMoreThanTwoActiveSuperAdmins()
    {
        // NICON N-05: at most two Super Admin accounts. The seeded Super Admin is the first.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var second = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = "0900007001",
            fullName = "Quản trị hệ thống 2",
            email = "quantri2@nicon.vn",
            password = "P@ssword1",
            role = "SUPER_ADMIN",
        });
        second.IsSuccessStatusCode.Should().BeTrue(await second.Content.ReadAsStringAsync());

        var third = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = "0900007002",
            fullName = "Quản trị hệ thống 3",
            email = "quantri3@nicon.vn",
            password = "P@ssword1",
            role = "SUPER_ADMIN",
        });

        third.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = System.Text.Json.JsonDocument.Parse(await third.Content.ReadAsStringAsync()).RootElement;
        problem.GetProperty("code").GetString().Should().Be("USER_TOO_MANY_SUPER_ADMINS");
        problem.GetProperty("params").GetProperty("max").GetInt32().Should().Be(2);
    }
}
