using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>PunchItemsController</c> (NIH-146):
/// RBAC gates (view / manage / verify), CRUD lifecycle, status-machine
/// enforcement and bulk delete.
/// </summary>
public class PunchItemsControllerTests : IntegrationTestBase
{
    public PunchItemsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/punch-items")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsSale_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync("/api/punch-items")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_AsDesign_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DESIGN_MANAGER"));
        (await Client.GetAsync("/api/punch-items")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Create_AsViewOnlyRole_IsForbidden()
    {
        // BGĐ only views site records. (The design roles can now write them: N-05 merged DESIGN into ARCHITECT.)
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "BGD"));
        var res = await Client.PostAsJsonAsync("/api/punch-items", new
        {
            designProjectId = 1,
            title = "x",
            severity = "Low",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_HappyPath_ReturnsOpenRow()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();

        var res = await Client.PostAsJsonAsync("/api/punch-items", new
        {
            designProjectId = projectId,
            title = "Broken tile",
            severity = "High",
            location = "Floor 3",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Open");
        body.GetProperty("severity").GetString().Should().Be("High");
        body.GetProperty("punchCode").GetString().Should().StartWith("P-");
    }

    [Fact]
    public async Task StatusEndpoint_RejectsVerified_MustGoThroughDedicatedEndpoint()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();

        var wrong = await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Verified" });
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(wrong);
        body.GetProperty("message").GetString().Should().Contain("/verify");
    }

    [Fact]
    public async Task VerifyEndpoint_AsSale_IsForbidden()
    {
        // First set the item to Fixed as super admin.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var res = await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new { });
        // SALE has neither view nor verify — 403 either way.
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task VerifyEndpoint_AsPm_FlipsToVerified()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();

        // PM has construction.punch.** from wildcards.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var res = await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new { resolutionNote = "checked on site", rootCause = "Construction" });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Verified");
    }

    [Fact]
    public async Task Reopen_FromVerified_IncrementsCounter()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new { rootCause = "Construction" })).EnsureSuccessStatusCode();

        var reopen = await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Open" });
        reopen.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(reopen);
        body.GetProperty("status").GetString().Should().Be("Open");
        body.GetProperty("reopenCount").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Update_LockedAfterVerified()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new { rootCause = "Construction" })).EnsureSuccessStatusCode();

        var res = await Client.PutAsJsonAsync($"/api/punch-items/{id}", new
        {
            title = "renamed",
            severity = "Low",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Verify_DesignRootCause_RequiresResponsibleDesignMember()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();

        var missing = await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new { rootCause = "Design" });
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var designUserId = await WithDbAsync(db => db.DesignProjects
            .Where(project => project.Id == projectId)
            .Select(project => project.DesignLeadUserId!.Value)
            .SingleAsync());
        var verified = await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new
        {
            rootCause = "Design",
            responsibleDesignUserId = designUserId,
        });
        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(verified);
        body.GetProperty("rootCause").GetString().Should().Be("Design");
        body.GetProperty("responsibleDesignUserId").GetInt32().Should().Be(designUserId);
        body.GetProperty("rootCauseConfirmedAt").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task Verify_AsCmHead_AttachesTheSourceDossierOnceForADesignFault()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var projectId = await CreateProjectAsync();
        var (operationalProjectId, designerId) = await WithDbAsync(db => db.DesignProjects
            .Where(project => project.Id == projectId)
            .Select(project => new ValueTuple<int, int>(project.OperationalProjectId!.Value, project.DesignLeadUserId!.Value))
            .SingleAsync());
        var created = await Client.PostAsJsonAsync("/api/punch-items", new
        {
            operationalProjectId,
            title = "Dầm tầng 2 lệch tim so với bản vẽ",
            severity = "High",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(
            c, TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:CONSTRUCTION"], TestDataSeeder.DefaultPassword));
        var verified = await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new
        {
            rootCause = "Design",
            responsibleDesignUserId = designerId,
            designProjectId = projectId,
        });

        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(verified);
        body.GetProperty("designProjectId").GetInt32().Should().Be(projectId);
        body.GetProperty("rootCause").GetString().Should().Be("Design");
    }

    [Theory]
    [InlineData("same-flow", HttpStatusCode.OK)]
    [InlineData("sibling-flow", HttpStatusCode.BadRequest)]
    [InlineData("root-project", HttpStatusCode.OK)]
    [InlineData("root-design-module", HttpStatusCode.BadRequest)]
    [InlineData("ended-same-flow", HttpStatusCode.BadRequest)]
    public async Task Verify_DesignResponsibility_UsesTheActualFlowOrRootProjectRole(string membership, HttpStatusCode expected)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var projectId = await CreateProjectAsync();
        var architectId = await WithDbAsync(async db =>
        {
            var project = await db.DesignProjects.FindAsync(projectId);
            var architect = await db.Users.SingleAsync(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ARCHITECT"]);
            var sibling = new DesignProject
            {
                OperationalProjectId = project!.OperationalProjectId,
                CustomerId = project.CustomerId,
                ProjectCode = UniqueSlug("DP-PUNCH-SIBLING"),
                Name = "NICON – Thiết kế văn phòng độc lập",
            };
            db.DesignProjects.Add(sibling);
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.OperationalProjectId!.Value,
                DesignProjectId = membership.EndsWith("same-flow", StringComparison.Ordinal) ? projectId : null,
                DesignProject = membership == "sibling-flow" ? sibling : null,
                UserId = architect.Id,
                Position = "NICON – Kiến trúc sư",
                StartedAt = DateTime.UtcNow.AddDays(-2),
                EndedAt = membership == "ended-same-flow" ? DateTime.UtcNow.AddDays(-1) : null,
                Roles = [new OperationalProjectMemberRole
                {
                    RoleCode = ProjectTeamRoleCode.Architect,
                    Scope = membership == "root-project" ? ProjectRoleScope.Project : ProjectRoleScope.Module,
                    ScopeValue = membership == "root-project" ? null : "Design",
                    StartedAt = DateTime.UtcNow.AddDays(-2),
                }],
            });
            await db.SaveChangesAsync();
            return architect.Id;
        });
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();
        var response = await Client.PostAsJsonAsync($"/api/punch-items/{id}/verify", new { rootCause = "Design", responsibleDesignUserId = architectId });
        response.StatusCode.Should().Be(expected);
        if (expected == HttpStatusCode.OK)
        {
            (await ReadJsonAsync(response)).GetProperty("responsibleDesignUserId").GetInt32().Should().Be(architectId);
            return;
        }
        var error = await ReadJsonAsync(response);
        error.GetProperty("code").GetString().Should().Be("PUNCH_DESIGN_MEMBER_INVALID");
        error.GetProperty("field").GetString().Should().Be("responsibleDesignUserId");
        await WithDbAsync(async db =>
        {
            var punch = await db.PunchItems.FindAsync(id);
            punch!.Status.Should().Be(PunchStatus.Fixed);
            punch.RootCause.Should().Be(PunchRootCause.Unclassified);
            punch.ResponsibleDesignUserId.Should().BeNull();
            punch.RootCauseConfirmedAt.Should().BeNull();
        });
    }

    [Fact]
    public async Task Delete_NonOpen_HardDeletes()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var id = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();

        (await Client.DeleteAsync($"/api/punch-items/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"/api/punch-items/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/design-projects/{projectId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task BulkDelete_AllStatuses_ReportOnlyMissing()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var a = await CreatePunchAsync(projectId);
        var b = await CreatePunchAsync(projectId);
        var c = await CreatePunchAsync(projectId);
        (await Client.PostAsJsonAsync($"/api/punch-items/{b}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();

        var res = await Client.PostAsJsonAsync("/api/punch-items/bulk-delete", new { ids = new[] { a, b, c, 999_999 } });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("requested").GetInt32().Should().Be(4);
        body.GetProperty("deleted").GetInt32().Should().Be(3);
        var failures = body.GetProperty("failures");
        failures.GetArrayLength().Should().Be(1);
        failures[0].GetProperty("id").GetInt32().Should().Be(999_999);
    }

    [Fact]
    public async Task Get_UnknownId_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        (await Client.GetAsync("/api/punch-items/999999")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // -------- helpers --------

    private async Task<int> CreateProjectAsync()
    {
        var customerId = await FirstCustomerIdAsync();
        var operationalProjectId = await CreateOperationalProjectAsync(customerId);
        var projectManagerUserId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(user => user.Id)
            .SingleAsync());
        var designLeadUserId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DESIGN_MANAGER"])
            .Select(user => user.Id)
            .SingleAsync());
        var res = await Client.PostAsJsonAsync("/api/design-projects", new
        {
            name = $"Punch fixture {Guid.NewGuid():N}",
            customerId,
            operationalProjectId,
            projectManagerUserId,
            designLeadUserId,
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private async Task<int> CreateOperationalProjectAsync(int customerId)
    {
        return await WithDbAsync<int>(async db =>
        {
            var project = new OperationalProject
            {
                Code = $"PJ-PUNCH-{Guid.NewGuid():N}"[..40],
                Name = "Punch integration fixture",
                CustomerId = customerId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });
    }

    private async Task<int> CreatePunchAsync(int projectId)
    {
        var res = await Client.PostAsJsonAsync("/api/punch-items", new
        {
            designProjectId = projectId,
            title = $"Punch {Guid.NewGuid():N}"[..8],
            severity = "Medium",
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private async Task<int> FirstCustomerIdAsync()
    {
        return await WithDbAsync<int>(async db =>
        {
            var existing = await db.Customers.OrderBy(c => c.Id).FirstOrDefaultAsync();
            if (existing != null) return existing.Id;
            var customer = new Customer
            {
                Name = "Punch Test Customer " + Guid.NewGuid().ToString("N")[..6],
                SourceCode = "referral",
                RelationshipStatus = CustomerRelationshipStatus.InProgress,
                Type = CustomerType.Company,
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            return customer.Id;
        });
    }
}
