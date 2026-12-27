using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Machines, transfers and repair requests (#524) through the API, with the default role grants.</summary>
public sealed class EquipmentControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task OnlyTheRolesWithTheRightsSeeAndRegisterEquipment()
    {
        await LoginAsync("SALE");
        using (var denied = await Client.GetAsync("/api/equipment")) denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // A project manager sees the register but does not register machines.
        await LoginAsync("PM");
        using (var seen = await Client.GetAsync("/api/equipment")) seen.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var refused = await PostAsync("/api/equipment", NewMachine(UniqueSlug("TB"), await UserIdAsync("PM"))))
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TheStorekeeperRegistersAMachine_ADuplicateCodeIsRefusedWithItsCode()
    {
        var code = UniqueSlug("TB").ToUpperInvariant();
        await LoginAsync("WAREHOUSE");
        var holder = await UserIdAsync("WAREHOUSE");

        using var created = await PostAsync("/api/equipment", NewMachine(code, holder));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var item = (await ReadJsonAsync(created)).GetProperty("item");
        item.GetProperty("place").GetProperty("projectId").ValueKind.Should().Be(JsonValueKind.Null);
        item.GetProperty("holderUserId").GetInt32().Should().Be(holder);

        using var duplicate = await PostAsync("/api/equipment", NewMachine(code.ToLowerInvariant(), holder));
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await duplicate.Content.ReadAsStringAsync()).Should().Contain("EQUIPMENT_CODE_DUPLICATE");

        var found = await ReadJsonAsync(await Client.GetAsync($"/api/equipment?search={code}"));
        found.GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ATransferMovesTheMachineOnlyWhenTheChosenReceiverConfirms()
    {
        var projectId = await SeedProjectAsync();
        var siteCommander = await UserIdAsync("SITE_COMMANDER");
        await LoginAsync("WAREHOUSE");
        var code = UniqueSlug("TB").ToUpperInvariant();
        var machine = await RegisterAsync(code);

        // The picker lists people with the confirm right and never the sender.
        var confirmers = (await ReadJsonAsync(await Client.GetAsync("/api/equipment/confirmers"))).EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).ToList();
        confirmers.Should().Contain(siteCommander).And.NotContain(await UserIdAsync("WAREHOUSE"));

        var raised = await ReadJsonAsync(await PostAsync($"/api/equipment/{machine}/transfers", new { toProjectId = projectId, confirmerUserId = siteCommander }));
        raised.GetProperty("item").GetProperty("place").GetProperty("projectId").ValueKind.Should().Be(JsonValueKind.Null);
        var transfer = raised.GetProperty("transfers")[0];

        // The sender cannot confirm his own move.
        using (var self = await PostAsync($"/api/equipment/transfers/{transfer.GetProperty("id").GetInt32()}/confirm", new { conditionOnReceipt = "Tốt", rowVersion = Version(transfer) }))
            self.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("SITE_COMMANDER");
        var confirmed = await ReadJsonAsync(await PostAsync($"/api/equipment/transfers/{transfer.GetProperty("id").GetInt32()}/confirm", new { conditionOnReceipt = "Chạy tốt", rowVersion = Version(transfer) }));
        var item = confirmed.GetProperty("item");
        item.GetProperty("place").GetProperty("projectId").GetInt32().Should().Be(projectId);
        item.GetProperty("holderUserId").GetInt32().Should().Be(siteCommander);
        confirmed.GetProperty("condition").GetString().Should().Be("Chạy tốt");
        // FR-023: the machine left the company warehouse, so only the receiving project files a copy.
        (await WithDbAsync(db => db.ProjectDocuments.AsNoTracking().CountAsync(x =>
            x.OperationalProjectId == projectId && x.SourceSlot == LockedRecordPdfs.Slot &&
            x.SourceEntityType == nameof(EquipmentTransfer)))).Should().Be(1);

        // The move is listed in the delete preview, and is named by the machine code, never a database id.
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        impact.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("key").GetString() == "operations.equipmentTransfers")
            .GetProperty("examples")[0].GetString().Should().Be(code);
    }

    [Fact]
    public async Task ChangingAHistoryCardNeedsTheManageRight_AndASaveOnAnOldVersionIsRefused()
    {
        await LoginAsync("WAREHOUSE");
        var holder = await UserIdAsync("WAREHOUSE");
        var code = UniqueSlug("TB").ToUpperInvariant();
        var machine = await RegisterAsync(code);
        var opened = Version((await ReadJsonAsync(await Client.GetAsync($"/api/equipment/{machine}"))).GetProperty("item"));
        object Card(string rowVersion) => new { code, name = "Máy phát điện 30kVA", kind = "Machinery", holderUserId = holder, rowVersion };
        var doneOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1).ToString("yyyy-MM-dd");

        await LoginAsync("SITE_COMMANDER");
        foreach (var (method, url, body) in new (HttpMethod, string, object)[]
        {
            (HttpMethod.Put, $"/api/equipment/{machine}", Card(opened)),
            (HttpMethod.Post, $"/api/equipment/{machine}/retire", new { rowVersion = opened }),
            (HttpMethod.Post, $"/api/equipment/{machine}/reactivate", new { rowVersion = opened }),
            (HttpMethod.Post, $"/api/equipment/{machine}/service-logs", new { doneOn, rowVersion = opened }),
        })
        {
            using var denied = await SendAsync(method, url, body);
            denied.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
        }

        await LoginAsync("WAREHOUSE");
        var saved = (await ReadJsonAsync(await SendAsync(HttpMethod.Put, $"/api/equipment/{machine}", Card(opened)))).GetProperty("item");
        using (var stale = await SendAsync(HttpMethod.Put, $"/api/equipment/{machine}", Card(opened)))
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var logged = (await ReadJsonAsync(await PostAsync($"/api/equipment/{machine}/service-logs", new { doneOn, rowVersion = Version(saved) }))).GetProperty("item");
        var retired = (await ReadJsonAsync(await PostAsync($"/api/equipment/{machine}/retire", new { rowVersion = Version(logged) }))).GetProperty("item");
        retired.GetProperty("status").GetString().Should().Be("Retired");
        var back = (await ReadJsonAsync(await PostAsync($"/api/equipment/{machine}/reactivate", new { rowVersion = Version(retired) }))).GetProperty("item");
        back.GetProperty("status").GetString().Should().Be("Active");
    }

    [Fact]
    public async Task AReceiverWithNoOtherApprovalRightCanBeStoodInFor_AndStaysTheHolder()
    {
        var projectId = await SeedProjectAsync();
        await LoginAsync("WAREHOUSE");
        var machine = await RegisterAsync(UniqueSlug("TB").ToUpperInvariant());
        var receiver = await UserIdAsync("SITE_COMMANDER");
        using var raised = await PostAsync($"/api/equipment/{machine}/transfers", new { toProjectId = projectId, confirmerUserId = receiver });
        var transfer = (await ReadJsonAsync(raised)).GetProperty("transfers")[0];
        var admin = await WithDbAsync(db => db.Users.Where(x => x.PhoneNumber == TestDataSeeder.AdminPhone).Select(x => x.Id).SingleAsync());

        // The receiver cannot open the delegation page, so ADMIN records the absence for them.
        await LoginAsync("ADMIN");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).ToString("yyyy-MM-dd");
        using (var delegated = await PostAsync("/api/approval-delegations", new
        {
            delegatorUserId = receiver,
            delegateUserId = admin,
            startDate = today,
            endDate = today,
            reason = "Nghỉ phép",
            sources = new[] { "EquipmentTransfer" },
        }))
            delegated.IsSuccessStatusCode.Should().BeTrue(await delegated.Content.ReadAsStringAsync());

        using var confirmed = await PostAsync($"/api/equipment/transfers/{transfer.GetProperty("id").GetInt32()}/confirm",
            new { conditionOnReceipt = "Chạy tốt", rowVersion = Version(transfer) });

        var item = (await ReadJsonAsync(confirmed)).GetProperty("item");
        item.GetProperty("holderUserId").GetInt32().Should().Be(receiver);
    }

    [Fact]
    public async Task ARoleWithoutTheTransferRightCannotRaiseATransfer()
    {
        var projectId = await SeedProjectAsync();
        await LoginAsync("WAREHOUSE");
        var machine = await RegisterAsync(UniqueSlug("TB").ToUpperInvariant());

        await LoginAsync("SITE_COMMANDER");
        using var denied = await PostAsync($"/api/equipment/{machine}/transfers", new { toProjectId = projectId, confirmerUserId = await UserIdAsync("WAREHOUSE") });

        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ARepairRunsFromTheSiteToProcurementAndBack_AndAMachineBeingRepairedCannotMove()
    {
        var projectId = await SeedProjectAsync();
        await LoginAsync("WAREHOUSE");
        var machine = await RegisterAsync(UniqueSlug("TB").ToUpperInvariant());

        await LoginAsync("SITE_COMMANDER");
        var raised = await ReadJsonAsync(await PostAsync($"/api/equipment/{machine}/requests", new { kind = "Repair", description = "Máy không khởi động" }));
        var request = raised.GetProperty("requests")[0];
        var requestId = request.GetProperty("id").GetInt32();

        // The site cannot handle its own request.
        using (var self = await PostAsync($"/api/equipment/requests/{requestId}/accept", new { rowVersion = Version(request) }))
            self.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("PROCUREMENT");
        var accepted = await ReadJsonAsync(await PostAsync($"/api/equipment/requests/{requestId}/accept", new { rowVersion = Version(request) }));
        accepted.GetProperty("item").GetProperty("status").GetString().Should().Be("InService");

        await LoginAsync("WAREHOUSE");
        using (var moving = await PostAsync($"/api/equipment/{machine}/transfers", new { toProjectId = projectId, confirmerUserId = await UserIdAsync("SITE_COMMANDER") }))
        {
            moving.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await moving.Content.ReadAsStringAsync()).Should().Contain("EQUIPMENT_IN_SERVICE");
        }

        await LoginAsync("SITE_COMMANDER");
        var acceptedRequest = accepted.GetProperty("requests")[0];
        var done = await ReadJsonAsync(await PostAsync($"/api/equipment/requests/{requestId}/complete", new { conditionAfter = "Đã sửa", rowVersion = Version(acceptedRequest) }));
        done.GetProperty("item").GetProperty("status").GetString().Should().Be("Active");
    }

    [Fact]
    public async Task EquipmentReminderDays_AreSavedByAdmin_RangeIsEnforced_AndOthersCannotChangeThem()
    {
        await LoginAsync("ADMIN");
        (await ReadJsonAsync(await Client.GetAsync("/api/site-settings/equipment-reminder"))).GetProperty("days").GetInt32().Should().Be(7);
        (await ReadJsonAsync(await Client.PutAsJsonAsync("/api/site-settings/equipment-reminder", new { days = 14 })))
            .GetProperty("days").GetInt32().Should().Be(14);
        foreach (var days in new[] { 0, 366 })
        {
            using var refused = await Client.PutAsJsonAsync("/api/site-settings/equipment-reminder", new { days });
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("EQUIPMENT_REMINDER_DAYS_INVALID");
        }
        (await ReadJsonAsync(await Client.GetAsync("/api/site-settings/equipment-reminder"))).GetProperty("days").GetInt32().Should().Be(14);
        await Client.PutAsJsonAsync("/api/site-settings/equipment-reminder", new { days = 7 });

        await LoginAsync("WAREHOUSE");
        using var forbidden = await Client.PutAsJsonAsync("/api/site-settings/equipment-reminder", new { days = 10 });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AKindOutsideTheList_IsRefusedByTheServer()
    {
        await LoginAsync("WAREHOUSE");
        var holder = await UserIdAsync("WAREHOUSE");

        using var refused = await PostAsync("/api/equipment", new { code = UniqueSlug("TB").ToUpperInvariant(), name = "Máy lạ", kind = 9, holderUserId = holder });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PapersOnTheCard_AreAddedByTheManager_ReadByViewers_AndStayWhenTheMachineStopsService()
    {
        await LoginAsync("WAREHOUSE");
        var machine = await RegisterAsync(UniqueSlug("TB").ToUpperInvariant());

        using var uploaded = await UploadPaperAsync(machine, "giay-kiem-dinh.pdf", "NICON inspection paper");
        uploaded.StatusCode.Should().Be(HttpStatusCode.Created, await uploaded.Content.ReadAsStringAsync());
        var card = await ReadJsonAsync(uploaded);
        var paper = card.GetProperty("documents").EnumerateArray().Single();
        paper.GetProperty("fileName").GetString().Should().Be("giay-kiem-dinh.pdf");
        var paperUrl = $"/api/equipment/{machine}/documents/{paper.GetProperty("id").GetInt64()}";
        var contentUrl = paperUrl + "/content";

        // A site commander may read the paper, not add or remove one.
        await LoginAsync("SITE_COMMANDER");
        using (var download = await Client.GetAsync(contentUrl))
        {
            download.StatusCode.Should().Be(HttpStatusCode.OK);
            (await download.Content.ReadAsStringAsync()).Should().Be("NICON inspection paper");
        }
        using (var refusedUpload = await UploadPaperAsync(machine, "khac.pdf", "x")) refusedUpload.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using (var refusedDelete = await Client.DeleteAsync(paperUrl)) refusedDelete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("SALE");
        using (var noRight = await Client.GetAsync(contentUrl)) noRight.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // A machine out of service keeps its papers readable and takes no change.
        await LoginAsync("WAREHOUSE");
        var item = (await ReadJsonAsync(await Client.GetAsync($"/api/equipment/{machine}"))).GetProperty("item");
        using (var retired = await PostAsync($"/api/equipment/{machine}/retire", new { rowVersion = Version(item) }))
            retired.StatusCode.Should().Be(HttpStatusCode.OK, await retired.Content.ReadAsStringAsync());
        using (var late = await UploadPaperAsync(machine, "muon.pdf", "x"))
        {
            late.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await ReadJsonAsync(late)).GetProperty("code").GetString().Should().Be("EQUIPMENT_RETIRED");
        }
        using (var keptPaper = await Client.DeleteAsync(paperUrl)) keptPaper.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using (var stillReadable = await Client.GetAsync(contentUrl)) stillReadable.StatusCode.Should().Be(HttpStatusCode.OK);

        // Back in service, the paper goes: the card forgets it and the file is gone.
        item = (await ReadJsonAsync(await Client.GetAsync($"/api/equipment/{machine}"))).GetProperty("item");
        using (var reactivated = await PostAsync($"/api/equipment/{machine}/reactivate", new { rowVersion = Version(item) }))
            reactivated.StatusCode.Should().Be(HttpStatusCode.OK, await reactivated.Content.ReadAsStringAsync());
        using var removed = await Client.DeleteAsync(paperUrl);
        removed.StatusCode.Should().Be(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());
        (await ReadJsonAsync(removed)).GetProperty("documents").GetArrayLength().Should().Be(0);
        using (var gone = await Client.GetAsync(contentUrl)) gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task APaperWithAnUnknownType_IsRefusedWithAReadableMessage()
    {
        await LoginAsync("WAREHOUSE");
        var machine = await RegisterAsync(UniqueSlug("TB").ToUpperInvariant());

        using var refused = await UploadPaperAsync(machine, "chay.exe", "MZ");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("EQUIPMENT_ATTACHMENT_INVALID");
    }

    private async Task<HttpResponseMessage> UploadPaperAsync(int machine, string fileName, string text)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(text)), "file", fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/equipment/{machine}/documents") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task<int> RegisterAsync(string code)
    {
        using var created = await PostAsync("/api/equipment", NewMachine(code, await UserIdAsync("WAREHOUSE")));
        created.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(created)).GetProperty("item").GetProperty("id").GetInt32();
    }

    private static object NewMachine(string code, int holderUserId) => new
    {
        code,
        name = "Máy phát điện 20kVA",
        kind = "Machinery",
        holderUserId,
        serviceCycleMonths = 6,
        nextServiceDueOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(90).ToString("yyyy-MM-dd"),
    };

    private Task<int> UserIdAsync(string role) => WithDbAsync(async db =>
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[role];
        return (await db.Users.SingleAsync(x => x.PhoneNumber == phone)).Id;
    });

    private Task<int> SeedProjectAsync() => WithDbAsync(async db =>
    {
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-TB").ToUpperInvariant(),
            Name = "Công trường thiết bị",
            Customer = new Customer { Name = "Equipment customer", Type = CustomerType.Company, SourceCode = "referral" },
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        return project.Id;
    });

    private Task<HttpResponseMessage> PostAsync(string url, object body) => SendAsync(HttpMethod.Post, url, body);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object body)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;
}
