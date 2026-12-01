using System.Net;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Proves each seeded business-role test user reaches the API with the
/// permission set its JSON pattern (rbac-defaults.json) prescribes. Exercises
/// the full pipeline introduced in NIH-367: TestDataSeeder → RbacSeeder →
/// AuthTestHelper.LoginAsRoleAsync → JWT → PermissionService.
/// </summary>
public class BusinessRolePermissionsTests : IntegrationTestBase
{
    public BusinessRolePermissionsTests(NihomeWebApplicationFactory factory) : base(factory) { }

    public static readonly TheoryData<string, string[], string[]> RoleExpectations = new()
    {
        // role, mustInclude, mustExclude
        { "SUPER_ADMIN", new[] { "dashboard.view" }, Array.Empty<string>() },
        { "SALE",       new[] { "dashboard.view", "contacts.view", "contacts.manage", "recruitment.applications.view", "profile.me.view", "crm.leads.view", "crm.leads.manage", "crm.customers.view", "crm.customers.manage", "crm.opportunities.view", "crm.opportunities.manage" },
                        new[] { "users.view", "users.manage", "content.news.manage", "processes.manage", "crm.leads.view.all", "crm.customers.view.all", "crm.opportunities.view.all" } },
        { "DEPT_HEAD:CRM", new[] { "dashboard.view", "contacts.view", "crm.leads.view", "crm.leads.manage", "crm.leads.view.all", "crm.customers.view", "crm.customers.manage", "crm.customers.view.all", "crm.opportunities.view", "crm.opportunities.manage", "crm.opportunities.view.all", "profile.me.view" },
                        new[] { "users.view", "users.manage", "content.news.manage", "processes.manage", "operations.projects.rename" } },
        // NICON N-05: one DEPT_HEAD role; each person gets only their own department's set.
        { "DEPT_HEAD:DESIGN", new[] { "dashboard.view", "design.projects.close", "operations.projects.view.all", "work.daily-reports.review" },
                        new[] { "crm.quotes.approve", "crm.leads.manage", "design.records.hard-delete", "users.manage" } },
        { "ARCHITECT",  new[] { "dashboard.view", "design.basic.manage", "design.shop.manage", "design.revisions.manage", "profile.me.view" },
                        new[] { "users.view", "users.manage", "processes.manage", "contacts.manage", "design.ifc.release", "design.basic.approve" } },
        { "PM",         new[] { "dashboard.view", "content.projects.view", "content.projects.manage", "processes.view", "processes.manage", "recruitment.applications.view", "profile.me.view" },
                        new[] { "users.view", "users.manage", "content.news.manage" } },
        { "SITE_QS",    new[] { "dashboard.view", "processes.view", "profile.me.view", "proc.boq.view", "construction.qs.create", "construction.variation-orders.create" },
                        new[] { "proc.boq.manage", "proc.boq.approve", "users.view", "construction.variation-orders.approve" } },
        { "TENDER_QS",  new[] { "dashboard.view", "content.projects.view", "processes.view", "profile.me.view", "proc.boq.view", "proc.boq.manage", "crm.tenders.view" },
                        new[] { "proc.boq.approve", "construction.qs.create", "users.view" } },
        { "ACCOUNTANT", new[] { "dashboard.view", "contacts.view", "system.audit.view", "profile.me.view", "crm.customers.view", "crm.customers.view.all", "crm.contracts.view.upstream.all", "crm.contracts.view.downstream.all" },
                        new[] { "contacts.manage", "system.audit.manage", "users.view", "crm.customers.manage", "crm.contracts.manage", "crm.contracts.view.all" } },
        { "HR",         new[] { "dashboard.view", "contacts.view", "master-data.view", "recruitment.applications.view", "recruitment.applications.manage", "recruitment.positions.view", "recruitment.positions.manage", "recruitment.options.view", "recruitment.options.manage", "profile.me.view" },
                        new[] { "finance.payments.view", "finance.payments.manage", "finance.payments.approve", "finance.payments.pay", "finance.periods.close", "crm.contracts.manage", "operations.projects.rename" } },
        { "WAREHOUSE",  new[] { "dashboard.view", "processes.view", "profile.me.view" },
                        new[] { "processes.manage", "users.view", "contacts.view" } },
        { "BGD",        new[] { "dashboard.view", "users.view", "content.projects.view", "processes.view", "system.audit.view", "profile.me.view" },
                        new[] { "users.manage", "content.projects.manage", "processes.manage", "system.audit.manage", "operations.projects.rename" } },
    };

    [Theory]
    [MemberData(nameof(RoleExpectations))]
    public async Task BusinessRole_PermissionsMatchSeededPatterns(
        string roleCode, string[] mustInclude, string[] mustExclude)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, roleCode));

        var res = await Client.GetAsync("/api/users/me/permissions");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(res);
        var perms = body.GetProperty("permissions").EnumerateArray()
            .Select(e => e.GetString()!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        perms.Should().Contain(mustInclude, $"{roleCode} pattern expansion must include these codes");
        foreach (var denied in mustExclude)
        {
            perms.Should().NotContain(denied, $"{roleCode} must not grant {denied}");
        }
    }

    [Theory]
    [InlineData("SALE")]
    [InlineData("DEPT_HEAD:CRM")]
    [InlineData("ARCHITECT")]
    [InlineData("PM")]
    [InlineData("SITE_QS")]
    [InlineData("TENDER_QS")]
    [InlineData("ACCOUNTANT")]
    [InlineData("HR")]
    [InlineData("WAREHOUSE")]
    [InlineData("BGD")]
    public async Task BusinessRole_CanReadDashboard_CannotMutateUsers(string roleCode)
    {
        // Smoke check that the new test users are real, active, and that the
        // permission filter is wired the same way for them as for system roles.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, roleCode));

        (await Client.GetAsync("/api/users/me/permissions")).StatusCode.Should().Be(HttpStatusCode.OK);

        var createUser = await Client.PostAsJsonAsync("/api/users", new
        {
            phoneNumber = "0900099999",
            fullName = "Blocked",
            password = "P@ssword1",
            role = "ADMIN",
        });
        createUser.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
