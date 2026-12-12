using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>NICON PH-08 / TC-M16 through the API, with the default role grants.</summary>
public sealed class RfisControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task SiteRaisesRfi_DesignAnswers_SiteCloses()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/rfis";

        await LoginAsync("SITE_COMMANDER");
        var responders = await ReadJsonAsync(await Client.GetAsync($"{path}/responders"));
        responders.GetProperty("members").EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).Should().Contain(fixture.ArchitectId);
        var created = await ReadJsonAsync(await PostAsync(path, new
        {
            issuingUnit = "NICON",
            issuerReference = "BCH-07",
            workItem = "Kết cấu cột tầng 1",
            subject = "Đường kính thép chủ cột C3",
            question = "Bản vẽ ghi D16, bảng thống kê ghi D18. Dùng loại nào?",
            requiredBy = DateTime.UtcNow.Date.AddDays(3),
            assignedToUserId = fixture.ArchitectId,
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        created.GetProperty("code").GetString().Should().Be("RFI-01");

        await LoginAsync("ARCHITECT");
        // Design reads and answers RFIs but does not raise them.
        var designDraft = new
        {
            issuingUnit = "x",
            workItem = "x",
            subject = "x",
            question = "x",
            requiredBy = DateTime.UtcNow.Date,
            assignedToUserId = fixture.ArchitectId,
        };
        (await PostAsync(path, designDraft, HttpStatusCode.Forbidden)).Dispose();
        var answered = await ReadJsonAsync(await PostAsync($"{path}/{id}/answer",
            new { text = "Dùng D16 theo bản vẽ KC-05 Rev 02.", rowVersion = Version(created) }));
        answered.GetProperty("status").GetString().Should().Be("Answered");

        await LoginAsync("SITE_COMMANDER");
        var closed = await ReadJsonAsync(await PostAsync($"{path}/{id}/close", new { rowVersion = Version(answered) }));
        closed.GetProperty("status").GetString().Should().Be("Closed");
        (await WithDbAsync(db => db.Notifications.CountAsync(x => x.RefEntityType == nameof(Rfi) && x.RefEntityId == id)))
            .Should().Be(2, "the responder heard about the RFI and the requester about the answer");

        // PH-08: the register goes out as form TC-CB-M16 and is filed with the project documents.
        using var export = await Client.PostAsync($"{path}/export", null);
        export.StatusCode.Should().Be(HttpStatusCode.OK, await export.Content.ReadAsStringAsync());
        export.Content.Headers.ContentType!.MediaType.Should().Be(RfiRegisterExportService.ContentType);
        using var workbook = new XLWorkbook(await export.Content.ReadAsStreamAsync());
        var sheet = workbook.Worksheet(1);
        sheet.Cell(2, 1).GetString().Should().Be("Biểu mẫu: TC-CB-M16");
        sheet.Cell(6, 8).GetString().Should().Be("Ngày CCTT");
        sheet.Cell(7, 1).GetString().Should().Be("RFI-01");
        sheet.Cell(7, 3).GetString().Should().Be("BCH-07");
        sheet.Cell(7, 8).IsEmpty().Should().BeFalse("the answer date fills Ngày CCTT");
        (await WithDbAsync(db => db.ProjectDocuments.CountAsync(x => x.OperationalProjectId == fixture.ProjectId &&
            x.Category == ProjectDocumentCategory.ConstructionPreparation && x.OriginalFileName.StartsWith("TC-CB-M16_RFI_"))))
            .Should().Be(1);

        await LoginAsync("ARCHITECT");
        (await Client.PostAsync($"{path}/export", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Close_FollowsThePermission_NotTheRequester()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/rfis";
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostAsync(path, new
        {
            issuingUnit = "NICON",
            workItem = "Kết cấu cột tầng 1",
            subject = "Thép chủ cột C3",
            question = "Dùng D16 hay D18?",
            requiredBy = DateTime.UtcNow.Date.AddDays(3),
            assignedToUserId = fixture.ArchitectId,
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        await LoginAsync("ARCHITECT");
        var answered = await ReadJsonAsync(await PostAsync($"{path}/{id}/answer", new { text = "D16.", rowVersion = Version(created) }));

        // The responder holds only construction.rfis.view, so the permission stops them; the PM
        // holds create without being the requester and may close.
        (await PostAsync($"{path}/{id}/close", new { rowVersion = Version(answered) }, HttpStatusCode.Forbidden)).Dispose();
        await LoginAsync("PM");
        var closed = await ReadJsonAsync(await PostAsync($"{path}/{id}/close", new { rowVersion = Version(answered) }));
        closed.GetProperty("status").GetString().Should().Be("Closed");
    }

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private async Task<HttpResponseMessage> PostAsync(string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private sealed record Fixture(int ProjectId, int ArchitectId);

    private Task<Fixture> SeedAsync() => WithDbAsync(async db =>
    {
        var phones = new[] { "SITE_COMMANDER", "ARCHITECT", "PM" }
            .Select(code => TestDataSeeder.BusinessRolePhonesByCode[code]).ToList();
        var users = await db.Users.Where(x => phones.Contains(x.PhoneNumber!)).ToListAsync();
        var pm = users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]);
        var architect = users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ARCHITECT"]);
        var customer = new Customer
        {
            Name = "RFI customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "RFI contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-RFI").ToUpperInvariant(),
            Name = "Nhà xưởng RFI",
            Customer = customer,
            ProjectManagerUserId = pm.Id,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        foreach (var user in users.Where(x => x.Id != pm.Id))
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = user.Id,
                Position = user.Id == architect.Id ? "KTS" : "CHT",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pm.Id,
                UpdatedByUserId = pm.Id,
            });
        await db.SaveChangesAsync();
        return new Fixture(project.Id, architect.Id);
    });
}
