using System.Net;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>WorkflowsController</c> — CRUD, RBAC
/// (view vs manage), validation, and duplicate handling.
/// NIH-225 config-only scope.
/// </summary>
public class WorkflowsControllerTests : IntegrationTestBase
{
    public WorkflowsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    private static object BuildPayload(
        string module = "quotes",
        string action = "approve",
        string name = "Duyệt báo giá test",
        bool isActive = true,
        object[]? steps = null)
    {
        steps ??= new object[]
        {
            new { order = 1, name = "Trưởng nhóm", approverPermission = "approval.quotes.sales-check", slaHours = 24, requireAllApprovers = false },
            new { order = 2, name = "Giám đốc", approverPermission = "approval.quotes.board", slaHours = 48, requireAllApprovers = true },
        };
        return new
        {
            module,
            action,
            name,
            description = "Integration test workflow",
            isActive,
            sortOrder = 5,
            steps,
        };
    }

    private static string RandomAction() => "act-" + Guid.NewGuid().ToString("N")[..6];

    // ---------------- Auth / RBAC ----------------

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/workflows")).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsAdmin_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await Client.GetAsync("/api/workflows")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task List_AsBusinessRole_IsAllowedByViewPermission()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync("/api/workflows")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Create_WithoutManagePermission_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var res = await Client.PostAsJsonAsync("/api/workflows", BuildPayload(action: RandomAction()));
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---------------- CRUD round trip ----------------

    [Fact]
    public async Task FullRoundTrip_AsAdmin_Create_Update_Delete()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var action = RandomAction();
        var created = await Client.PostAsJsonAsync("/api/workflows", BuildPayload(action: action));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        body.GetProperty("module").GetString().Should().Be("quotes");
        body.GetProperty("action").GetString().Should().Be(action);
        body.GetProperty("steps").GetArrayLength().Should().Be(2);
        body.GetProperty("steps")[0].GetProperty("order").GetInt32().Should().Be(1);

        // Update
        var updatePayload = BuildPayload(
            action: action,
            name: "Renamed via integration test",
            steps: new object[]
            {
                new { order = 1, name = "Solo step", approverPermission = "approval.quotes.board", slaHours = 12, requireAllApprovers = false },
            });
        var updated = await Client.PutAsJsonAsync($"/api/workflows/{id}", updatePayload);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(updated)).GetProperty("name").GetString()
            .Should().Be("Renamed via integration test");

        // Delete
        (await Client.DeleteAsync($"/api/workflows/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await Client.DeleteAsync($"/api/workflows/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_DuplicateModuleActionPair_ReturnsConflict()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var action = RandomAction();
        (await Client.PostAsJsonAsync("/api/workflows", BuildPayload(action: action)))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await Client.PostAsJsonAsync("/api/workflows", BuildPayload(action: action)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    // ---------------- Validation ----------------

    [Fact]
    public async Task Create_WithEmptySteps_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var res = await Client.PostAsJsonAsync("/api/workflows",
            BuildPayload(action: RandomAction(), steps: Array.Empty<object>()));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithUnknownApprovalPermission_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var res = await Client.PostAsJsonAsync("/api/workflows", BuildPayload(
            action: RandomAction(),
            steps: new object[]
            {
                new { order = 1, name = "X", approverPermission = "approval.ghost.not-in-rbac", slaHours = 24, requireAllApprovers = false },
            }));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    // A step names one approval permission from the catalog; any other permission or none is refused.
    [InlineData("crm.quotes.view")]
    [InlineData("approval.quotes.no-such-step")]
    [InlineData("")]
    public async Task Create_WithAPermissionThatIsNotAnApprovalStep_ReturnsBadRequest(string approverPermission)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var res = await Client.PostAsJsonAsync("/api/workflows", BuildPayload(
            action: RandomAction(),
            steps: new object[]
            {
                new { order = 1, name = "X", approverPermission, slaHours = 24, requireAllApprovers = false },
            }));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // An empty permission is refused by request validation before the workflow rules run.
        if (approverPermission.Length > 0)
            (await ReadJsonAsync(res)).GetProperty("code").GetString().Should().Be("WORKFLOW_STEP_PERMISSION_INVALID");
    }

    // ---------------- At most 3 steps (N-06: Lập → Kiểm tra → Phê duyệt) ----------------

    private const string Legal = "approval.contracts.legal", Finance = "approval.contracts.finance",
        Sales = "approval.contracts.sales", Board = "approval.contracts.board",
        TenderSales = "approval.tenders.sales-check", TenderQs = "approval.tenders.qs";

    private static object[] Steps(params string[] approverPermissions) =>
        approverPermissions.Select((code, index) => (object)new
        {
            order = index + 1,
            name = $"Bước {index + 1}",
            approverPermission = code,
            slaHours = 24,
            requireAllApprovers = false,
        }).ToArray();

    /// <summary>Saves the chain of one module and action as Admin, the configuration actor.</summary>
    private async Task<HttpResponseMessage> SaveChainAsync(string module, string action, params string[] permissions)
    {
        var list = await ReadJsonAsync(await Client.GetAsync("/api/workflows?includeInactive=true"));
        var existing = list.EnumerateArray().FirstOrDefault(item =>
            item.GetProperty("module").GetString() == module && item.GetProperty("action").GetString() == action);
        var payload = BuildPayload(module, action, steps: Steps(permissions));
        return existing.ValueKind == System.Text.Json.JsonValueKind.Undefined
            ? await Client.PostAsJsonAsync("/api/workflows", payload)
            : await Client.PutAsJsonAsync($"/api/workflows/{existing.GetProperty("id").GetInt32()}", payload);
    }

    private async Task<int> StepCountAsync(string module, string action)
    {
        var list = await ReadJsonAsync(await Client.GetAsync("/api/workflows?includeInactive=true"));
        return list.EnumerateArray().Single(item =>
                item.GetProperty("module").GetString() == module && item.GetProperty("action").GetString() == action)
            .GetProperty("steps").GetArrayLength();
    }

    [Fact]
    public async Task Save_FourStepsOnContractSign_IsRefusedWithCode_AndKeepsTheChain()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await SaveChainAsync("contracts", "sign", Legal, Sales, Board))
            .IsSuccessStatusCode.Should().BeTrue();

        var res = await SaveChainAsync("contracts", "sign", Legal, Finance, Sales, Board);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(res);
        body.GetProperty("code").GetString().Should().Be("WORKFLOW_TOO_MANY_STEPS");
        body.GetProperty("message").GetString().Should().Contain("tối đa 3 bước");
        (await StepCountAsync("contracts", "sign")).Should().Be(3);
    }

    [Fact]
    public async Task Save_ThreeStepsOnContractSign_IsSaved()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var res = await SaveChainAsync("contracts", "sign", Legal, Sales, Board);

        res.IsSuccessStatusCode.Should().BeTrue(await res.Content.ReadAsStringAsync());
        (await StepCountAsync("contracts", "sign")).Should().Be(3);
    }

    [Fact]
    public async Task Save_FourStepsOnTenderAdvanceStage_IsSaved_BecauseEachStepIsOneTenderStage()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var res = await SaveChainAsync("tenders", "advance-stage",
            TenderSales, TenderSales, TenderQs, TenderSales);

        res.IsSuccessStatusCode.Should().BeTrue(await res.Content.ReadAsStringAsync());
        (await StepCountAsync("tenders", "advance-stage")).Should().Be(4);
    }
}
