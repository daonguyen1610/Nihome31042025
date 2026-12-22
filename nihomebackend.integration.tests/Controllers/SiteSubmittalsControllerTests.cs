using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>NICON PH-07 / TC-M04 through the API, with the default role grants.</summary>
public sealed class SiteSubmittalsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private static readonly string Today = Day(0);

    [Fact]
    public async Task SiteCommander_PlansSubmitsGetsApproval_DistributesAndRecalls()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);

        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostJsonAsync(path, new
        {
            workItem = "Shop drawing lan can kính",
            source = "Nicon",
            plannedSubmitDate = Day(-3),
            responsibleUserId = fixture.SiteId,
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        created.GetProperty("number").GetInt32().Should().Be(1);
        created.GetProperty("lateDays").GetInt32().Should().BeGreaterThanOrEqualTo(3);

        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(created), Pdf("lan-can.pdf"),
            [("submittedDate", Today), ("recipient", "Tư vấn giám sát"), ("approvalRequiredDate", Day(7))]));
        submitted.GetProperty("status").GetString().Should().Be("Submitted");

        var changes = await ReadJsonAsync(await PostJsonAsync($"{path}/{id}/request-changes",
            new { reviewComment = "Thêm chi tiết neo kính", reviewedAt = Today, rowVersion = Version(submitted) }));
        changes.GetProperty("status").GetString().Should().Be("ChangesRequested");

        var again = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(changes), Pdf("lan-can-r2.pdf"),
            [("submittedDate", Today), ("recipient", "Tư vấn giám sát"), ("approvalRequiredDate", Day(7))]));
        var approved = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/approve", Version(again), Pdf("lan-can-da-ky.pdf"),
            [("reviewedAt", Today)], fileField: "approvedFile"));
        approved.GetProperty("status").GetString().Should().Be("Approved");
        approved.GetProperty("submissions").GetArrayLength().Should().Be(2);

        var distributed = await ReadJsonAsync(await PostJsonAsync($"{path}/{id}/distribute",
            new { recipientUserIds = new[] { fixture.QaId, fixture.QsId }, rowVersion = Version(approved) }));
        distributed.GetProperty("status").GetString().Should().Be("Distributed");
        Notified(id).Should().Be(2, "each recipient hears once");

        // A recipient with the register permission opens the confirmed copy through the project check.
        var round = distributed.GetProperty("submissions")[1].GetProperty("id").GetInt32();
        await LoginAsync("SITE_QAQC");
        using var download = await Client.GetAsync($"{path}/{id}/submissions/{round}/approved-content");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync()).Should().NotBeEmpty();
        (await Client.GetAsync($"{path}/{id}/submissions/{round}/content")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"{path}/{id}/submissions/{round + 999}/content")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("SITE_COMMANDER");
        var recalled = await ReadJsonAsync(await PostJsonAsync($"{path}/{id}/recall",
            new { reason = "CĐT phát hành bản mới", rowVersion = Version(distributed) }));
        recalled.GetProperty("status").GetString().Should().Be("Recalled");
        recalled.GetProperty("lateDays").GetInt32().Should().Be(0);
        recalled.GetProperty("submissions")[1].GetProperty("recallReason").GetString().Should().Be("CĐT phát hành bản mới");
        Notified(id).Should().Be(4, "the same two people hear about the recall");

        // PH-07: the register goes out as form TC-M04 and is filed with the project documents.
        using var export = await Client.PostAsync($"{path}/export", null);
        export.StatusCode.Should().Be(HttpStatusCode.OK, await export.Content.ReadAsStringAsync());
        using var workbook = new XLWorkbook(await export.Content.ReadAsStreamAsync());
        var sheet = workbook.Worksheet(1);
        sheet.Cell(1, 1).GetString().Should().Be("DANH MỤC TIẾN ĐỘ TRÌNH DUYỆT SHOP DRAWINGS");
        sheet.Cell(2, 1).GetString().Should().Be("Biểu mẫu: TC-M04");
        sheet.Cell(6, 3).GetString().Should().Be("Ngày khởi công theo tiến độ hợp đồng");
        sheet.Cell(6, 7).GetString().Should().Be("Ngày xét duyệt thực tế");
        sheet.Cell(7, 2).GetString().Should().Be("Shop drawing lan can kính");
        sheet.Cell(7, 11).GetString().Should().Be("Đã thu hồi");
        (await WithDbAsync(db => db.ProjectDocuments.CountAsync(x => x.OperationalProjectId == fixture.ProjectId &&
            x.Category == ProjectDocumentCategory.ConstructionPreparation && x.OriginalFileName.StartsWith("TC-M04_ShopDrawings_"))))
            .Should().Be(1);
    }

    [Fact]
    public async Task Access_FollowsThePermissionAndTheProject()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Plan(fixture.SiteId), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();
        var other = await SeedProjectAsync("SITE_COMMANDER");

        // No view permission: the register is closed. Not a member: the project looks missing.
        await LoginAsync("ACCOUNTANT");
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("ARCHITECT");
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A head of department reads the register but does not write to it.
        await LoginAsync("DEPT_HEAD:DESIGN");
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostJsonAsync(path, Plan(fixture.SiteId), HttpStatusCode.Forbidden)).Dispose();
        (await Client.PostAsync($"{path}/export", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // A member of another project cannot reach this row through their own project's URL.
        await LoginAsync("SITE_COMMANDER");
        (await Client.GetAsync($"{Path(other)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var delete = await Client.DeleteAsync($"{path}/{id}");
        delete.StatusCode.Should().BeOneOf(HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound);
        (await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"))).GetProperty("id").GetInt32().Should().Be(id);
    }

    [Fact]
    public async Task RuleErrors_ReturnACodeAFieldAndAMessage()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Plan(fixture.SiteId), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();
        (string, string)[] form = [("submittedDate", Today), ("recipient", "Tư vấn giám sát"), ("approvalRequiredDate", Today)];

        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), null, form, HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_FILE_REQUIRED", "file");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), ("virus.exe", "MZ"u8.ToArray()), form, HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_FILE_INVALID", "file");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/approve", Version(row), Pdf("x.pdf"), [("reviewedAt", Today)], HttpStatusCode.BadRequest, "approvedFile"),
            "SITE_SUBMITTAL_STATUS_INVALID", null);
        await ExpectErrorAsync(await PostJsonAsync($"{path}/{id}/distribute", new { recipientUserIds = new[] { fixture.QaId }, rowVersion = Version(row) }, HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_STATUS_INVALID", null);
        await ExpectErrorAsync(await PostJsonAsync(path, new { workItem = " ", source = "Nicon", plannedSubmitDate = Today, responsibleUserId = fixture.SiteId }, HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_FIELD_REQUIRED", "workItem");
        await ExpectErrorAsync(await PostJsonAsync(path, new { workItem = "x", source = "Owner", plannedSubmitDate = Today, responsibleUserId = fixture.SiteId }, HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_SOURCE_INVALID", "source");
        await ExpectErrorAsync(await PostJsonAsync(path, new { workItem = "x", source = "Nicon", plannedSubmitDate = Today, responsibleUserId = fixture.OutsiderId }, HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_MEMBER_INVALID", "responsibleUserId");

        var future = Day(3);
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), Pdf("x.pdf"),
            [("submittedDate", future), ("recipient", "Tư vấn giám sát"), ("approvalRequiredDate", future)], HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_DATE_INVALID", "submittedDate");

        // A recipient whose role cannot open the register is refused, so nobody gets a file they cannot read.
        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), Pdf("x.pdf"), form));
        var approved = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/approve", Version(submitted), Pdf("y.pdf"), [("reviewedAt", Today)], fileField: "approvedFile"));
        await ExpectErrorAsync(await PostJsonAsync($"{path}/{id}/distribute", new { recipientUserIds = new[] { fixture.AccountantId }, rowVersion = Version(approved) }, HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_RECIPIENT_NO_ACCESS", "recipientUserIds");

        // The project closing makes the register read-only.
        await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId)).Status = OperationalProjectStatus.Completed;
            await db.SaveChangesAsync();
        });
        await ExpectErrorAsync(await PostJsonAsync(path, Plan(fixture.SiteId), HttpStatusCode.BadRequest), "SITE_SUBMITTAL_PROJECT_CLOSED", null);
        (await Client.GetAsync($"{path}/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        await ExpectErrorAsync(await Client.PostAsync($"{path}/export", null), "SITE_SUBMITTAL_PROJECT_CLOSED", null);
    }

    [Fact]
    public async Task EditingWithAStaleVersion_IsAConflict()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Plan(fixture.SiteId), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();
        object Edit(string note) => new
        {
            workItem = "Shop drawing hệ giàn thép mái",
            source = "Nicon",
            plannedSubmitDate = Day(5),
            responsibleUserId = fixture.SiteId,
            note,
            rowVersion = Version(row),
        };

        (await PatchJsonAsync($"{path}/{id}", Edit("Ghi chú đầu"), HttpStatusCode.OK)).Dispose();
        (await PatchJsonAsync($"{path}/{id}", Edit("Ghi chú của người khác"), HttpStatusCode.Conflict)).Dispose();
        (await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"))).GetProperty("note").GetString().Should().Be("Ghi chú đầu");
    }

    [Fact]
    public async Task IssuedAndCancelledRows_WorkThroughTheApi()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");

        // A drawing the owner issued goes straight to Approved and is never submitted again.
        var issued = await ReadJsonAsync(await PostFormAsync($"{path}/issued", "", Pdf("ket-cau-cdt.pdf"),
            [("workItem", "Bản vẽ kết cấu do CĐT phát hành"), ("source", "Owner"), ("receivedDate", Today),
             ("issuer", "Chủ đầu tư"), ("responsibleUserId", fixture.SiteId.ToString())], HttpStatusCode.Created));
        var issuedId = issued.GetProperty("id").GetInt32();
        issued.GetProperty("status").GetString().Should().Be("Approved");
        issued.GetProperty("plannedSubmitDate").ValueKind.Should().Be(JsonValueKind.Null);
        var distributed = await ReadJsonAsync(await PostJsonAsync($"{path}/{issuedId}/distribute",
            new { recipientUserIds = new[] { fixture.QaId }, rowVersion = Version(issued) }));
        var recalled = await ReadJsonAsync(await PostJsonAsync($"{path}/{issuedId}/recall",
            new { reason = "CĐT phát hành bản mới", rowVersion = Version(distributed) }));
        await ExpectErrorAsync(await PostFormAsync($"{path}/{issuedId}/submit", Version(recalled), Pdf("x.pdf"),
            [("submittedDate", Today), ("recipient", "Tư vấn giám sát"), ("approvalRequiredDate", Day(7))], HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_ISSUED_NOT_RESUBMITTABLE", null);

        // A planned row made by mistake is cancelled with a reason, and stays in the register.
        var planned = await ReadJsonAsync(await PostJsonAsync(path, Plan(fixture.SiteId), HttpStatusCode.Created));
        var plannedId = planned.GetProperty("id").GetInt32();
        await ExpectErrorAsync(await PostJsonAsync($"{path}/{plannedId}/cancel", new { reason = " ", rowVersion = Version(planned) },
            HttpStatusCode.BadRequest), "SITE_SUBMITTAL_FIELD_REQUIRED", "reason");
        var cancelled = await ReadJsonAsync(await PostJsonAsync($"{path}/{plannedId}/cancel",
            new { reason = "Lập nhầm", rowVersion = Version(planned) }));
        cancelled.GetProperty("status").GetString().Should().Be("Cancelled");
        cancelled.GetProperty("lateDays").GetInt32().Should().Be(0);

        // After the drawing is submitted only the note and the person in charge change.
        var second = await ReadJsonAsync(await PostJsonAsync(path, Plan(fixture.SiteId), HttpStatusCode.Created));
        var secondId = second.GetProperty("id").GetInt32();
        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{secondId}/submit", Version(second), Pdf("a.pdf"),
            [("submittedDate", Today), ("recipient", "Tư vấn giám sát"), ("approvalRequiredDate", Day(7))]));
        object Edit(string workItem, string note) => new
        {
            workItem,
            source = "Nicon",
            plannedSubmitDate = Day(5),
            responsibleUserId = fixture.SiteId,
            note,
            rowVersion = Version(submitted),
        };
        await ExpectErrorAsync(await PatchJsonAsync($"{path}/{secondId}", Edit("Đổi tên sau khi trình", "x"), HttpStatusCode.BadRequest),
            "SITE_SUBMITTAL_STATUS_INVALID", null);
        var noted = await ReadJsonAsync(await PatchJsonAsync($"{path}/{secondId}", Edit("Shop drawing hệ giàn thép mái", "Đã gửi bản giấy"), HttpStatusCode.OK));
        noted.GetProperty("note").GetString().Should().Be("Đã gửi bản giấy");

        // The export keeps every row, in the order of TC-M04, with a blank for a date that does not apply.
        using var export = await Client.PostAsync($"{path}/export", null);
        using var workbook = new XLWorkbook(await export.Content.ReadAsStreamAsync());
        var sheet = workbook.Worksheet(1);
        sheet.Range(6, 1, 6, 8).Cells().Select(x => x.GetString()).Should().Equal(
            "Số", "Công tác", "Ngày khởi công theo tiến độ hợp đồng", "Ngày trình nộp theo kế hoạch",
            "Ngày trình nộp thực tế", "Ngày yêu cầu xét duyệt", "Ngày xét duyệt thực tế", "Ghi chú");
        sheet.Range(7, 11, 9, 11).Cells().Select(x => x.GetString()).Should().Equal("Đã thu hồi", "Đã hủy", "Đã trình");
        sheet.Cell(7, 4).IsEmpty().Should().BeTrue("an issued drawing has no planned date");
        sheet.Cell(7, 7).GetDateTime().Date.Should().Be(DateTime.UtcNow.Date);
    }

    [Fact]
    public async Task ProjectWithRegisterRows_ListsThemAsDeleted()
    {
        var fixture = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        (await PostJsonAsync(Path(fixture.ProjectId), Plan(fixture.SiteId), HttpStatusCode.Created)).Dispose();

        // Deleting a project is an admin task, so the impact is read as ADMIN.
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().ContainSingle(x =>
            x.GetProperty("key").GetString() == "operations.siteSubmittals" &&
            x.GetProperty("action").GetString() == "Delete" && x.GetProperty("count").GetInt32() == 1);
    }

    // The API takes plain dates, as the browser sends them.
    private static string Day(int fromToday) => DateTime.UtcNow.Date.AddDays(fromToday).ToString("yyyy-MM-dd");

    private static string Path(int projectId) => $"/api/operational-projects/{projectId}/construction/site-submittals";

    private static object Plan(int responsible) => new
    {
        workItem = "Shop drawing hệ giàn thép mái",
        source = "Nicon",
        plannedSubmitDate = Day(5),
        responsibleUserId = responsible,
    };

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private static async Task ExpectErrorAsync(HttpResponseMessage response, string code, string? field)
    {
        var json = await ReadJsonAsync(response);
        json.GetProperty("code").GetString().Should().Be(code);
        json.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        if (field is not null) json.GetProperty("field").GetString().Should().Be(field);
    }

    private int Notified(int id) => WithDb(db => db.Notifications
        .Count(x => x.RefEntityType == nameof(SiteSubmittal) && x.RefEntityId == id));

    private static (string Name, byte[] Bytes) Pdf(string name) => (name, "%PDF-1.4\nNICON shop drawing\n%%EOF"u8.ToArray());

    private async Task<HttpResponseMessage> PostJsonAsync(string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string url, object body, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }

    private async Task<HttpResponseMessage> PostFormAsync(string url, string rowVersion, (string Name, byte[] Bytes)? file,
        (string Key, string Value)[] fields, HttpStatusCode expected = HttpStatusCode.OK, string fileField = "file")
    {
        using var form = new MultipartFormDataContent { { new StringContent(rowVersion), "rowVersion" } };
        foreach (var (key, value) in fields) form.Add(new StringContent(value), key);
        if (file is { } upload)
        {
            var content = new ByteArrayContent(upload.Bytes);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(content, fileField, upload.Name);
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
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

    private sealed record Fixture(int ProjectId, int SiteId, int QaId, int QsId, int AccountantId, int OutsiderId);

    private async Task<int> SeedProjectAsync(params string[] memberRoles)
    {
        var fixture = await SeedAsync(memberRoles);
        return fixture.ProjectId;
    }

    private Task<Fixture> SeedAsync(params string[] memberRoles) => WithDbAsync(async db =>
    {
        var roles = memberRoles.Length > 0 ? memberRoles : ["SITE_COMMANDER", "SITE_QAQC", "SITE_QS", "ACCOUNTANT"];
        var all = new[] { "PM", "SITE_COMMANDER", "SITE_QAQC", "SITE_QS", "ACCOUNTANT", "ARCHITECT" };
        var phones = all.Select(code => TestDataSeeder.BusinessRolePhonesByCode[code]).ToList();
        var users = await db.Users.Where(x => phones.Contains(x.PhoneNumber!)).ToListAsync();
        int Id(string code) => users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[code]).Id;
        var customer = new Customer
        {
            Name = "Site register customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "Site register contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-SD").ToUpperInvariant(),
            Name = "Nhà xưởng shop drawing",
            Customer = customer,
            ProjectManagerUserId = Id("PM"),
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        foreach (var role in roles)
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = Id(role),
                Position = role,
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = Id("PM"),
                UpdatedByUserId = Id("PM"),
            });
        await db.SaveChangesAsync();
        return new Fixture(project.Id, Id("SITE_COMMANDER"), Id("SITE_QAQC"), Id("SITE_QS"), Id("ACCOUNTANT"), Id("ARCHITECT"));
    });
}
