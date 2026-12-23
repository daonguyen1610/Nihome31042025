using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>#643 phase B: the 18-column BMA template, uploaded by the QS, and the lines no one can buy.</summary>
public class BoqBmaTemplateTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string TemplateCode = "BMA-18-COT";

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private static string Base(int projectId) => $"/api/operational-projects/{projectId}/procurement";

    private async Task<(int ProjectId, int CustomerId, int ProcurementUserId)> CreateProjectAsync() => await WithDbAsync(async db =>
    {
        var manager = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]).Select(user => user.Id).SingleAsync();
        var qs = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["TENDER_QS"]).Select(user => user.Id).SingleAsync();
        var procurement = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PROCUREMENT"]).Select(user => user.Id).SingleAsync();
        var customer = new Customer { Type = CustomerType.Company, Name = "Nhà máy BMA", SourceCode = "referral" };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var project = new OperationalProject
        {
            Code = $"PJ-BMA-{Guid.NewGuid():N}"[..28],
            Name = "Nhà máy BMA giai đoạn 1",
            CustomerId = customer.Id,
            ProjectManagerUserId = manager,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.AddRange(
            new OperationalProjectMember { OperationalProjectId = project.Id, UserId = qs, Position = "QS", StartedAt = DateTime.UtcNow, CreatedByUserId = qs, UpdatedByUserId = qs },
            new OperationalProjectMember { OperationalProjectId = project.Id, UserId = procurement, Position = "Cung ứng", StartedAt = DateTime.UtcNow, CreatedByUserId = qs, UpdatedByUserId = qs });
        await db.SaveChangesAsync();
        return (project.Id, customer.Id, procurement);
    });

    // Two sheets with the same titles: a priced item, an item without a price, a negative discount line, a zero line.
    // The approval path in most tests uses a priced copy; FR-045 has its own test for the unpriced one.
    private static byte[] Workbook(bool priced = false)
    {
        var template = ProjectBoqTemplateCatalog.Find(TemplateCode)!;
        using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(template)));
        var first = book.Worksheet(1);
        first.Name = "Cọc D300";
        void Row(IXLWorksheet sheet, int row, string stt, string name, string unit, double quantity, double? price, double? amount)
        {
            sheet.Cell(row, 1).Value = stt;
            sheet.Cell(row, 3).Value = name;
            sheet.Cell(row, 4).Value = unit;
            sheet.Cell(row, 6).Value = quantity;
            if (price != null) sheet.Cell(row, 7).Value = price.Value;
            if (amount != null) sheet.Cell(row, 10).Value = amount.Value;
        }
        first.Cell(2, 3).Value = "PHẦN CỌC";
        Row(first, 3, "1", "Cọc bê tông D300", "m", 100, 1000, 100000);
        first.Cell(3, 5).Value = "Phú Mỹ";
        first.Cell(3, 18).Value = "x";
        Row(first, 4, "2", "Ép cọc", "m", 50, priced ? 500 : null, priced ? 25000 : null);
        var second = book.AddWorksheet("GIẢM GIÁ");
        for (var column = 1; column <= 18; column++) second.Cell(1, column).Value = first.Cell(1, column).Value;
        Row(second, 2, "1", "Giảm giá theo hợp đồng", "gói", -1, 5000, -5000);
        Row(second, 3, "2", "Dự phòng", "gói", 0, 1000, 0);
        using var output = new MemoryStream();
        book.SaveAs(output);
        return output.ToArray();
    }

    private static MultipartFormDataContent Form(byte[] bytes, string? hash = null, int? contractId = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", "BOQ-BMA.xlsx" }, { new StringContent(TemplateCode), "templateCode" } };
        if (hash != null) form.Add(new StringContent(hash), "sourceHash");
        if (contractId != null) form.Add(new StringContent(contractId.Value.ToString()), "upstreamContractId");
        form.Add(new StringContent("true"), "acceptWarnings");
        return form;
    }

    private async Task<HttpResponseMessage> SendJsonAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task<JsonElement> UploadAndApproveAsync(int projectId, int contractId)
    {
        var bytes = Workbook(priced: true);
        using var preview = Form(bytes);
        var previewed = await Client.PostAsync($"{Base(projectId)}/boq-workbooks/preview", preview);
        previewed.StatusCode.Should().Be(HttpStatusCode.OK, await previewed.Content.ReadAsStringAsync());
        var hash = (await previewed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sourceHash").GetString()!;
        using var form = Form(bytes, hash, contractId);
        var created = await Client.PostAsync($"{Base(projectId)}/boq-workbooks", form);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var revision = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = revision.GetProperty("id").GetInt32();
        var submitted = await SendJsonAsync($"{Base(projectId)}/boq-revisions/{id}/submit", new { rowVersion = revision.GetProperty("rowVersion").GetString() });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        await LoginAsync("BGD");
        var approved = await SendJsonAsync($"{Base(projectId)}/boq-revisions/{id}/decision",
            new { approved = true, rowVersion = (await submitted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rowVersion").GetString() });
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        return await approved.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Template_IsListedWithItsDescription_AndTheBlankFileHasAll18Titles()
    {
        await LoginAsync("TENDER_QS");
        var (projectId, _, _) = await CreateProjectAsync();

        var list = await Client.GetFromJsonAsync<JsonElement>($"{Base(projectId)}/boq-templates");
        var bma = list.EnumerateArray().Single(item => item.GetProperty("code").GetString() == TemplateCode);
        bma.GetProperty("nameKey").GetString().Should().Be("boqWorkbook.template.bma18");
        bma.GetProperty("descriptionKey").GetString().Should().Be("boqWorkbook.template.bma18Description");

        var file = await Client.GetAsync($"{Base(projectId)}/boq-templates/{TemplateCode}/file");
        file.StatusCode.Should().Be(HttpStatusCode.OK);
        using var book = new XLWorkbook(await file.Content.ReadAsStreamAsync());
        Enumerable.Range(1, 18).Select(column => book.Worksheet(1).Cell(1, column).GetString()).Should().Equal(ProjectBoqTemplateCatalog.Find(TemplateCode)!.HeaderColumns);
    }

    [Fact]
    public async Task QsOnTheTeam_PreviewsCountsAndSavesEverySheet_WithTheExtraColumnsOnTheLines()
    {
        await LoginAsync("TENDER_QS");
        var (projectId, _, _) = await CreateProjectAsync();
        var bytes = Workbook();
        using var form = Form(bytes);

        var preview = await Client.PostAsync($"{Base(projectId)}/boq-workbooks/preview", form);

        preview.StatusCode.Should().Be(HttpStatusCode.OK, await preview.Content.ReadAsStringAsync());
        var summary = await preview.Content.ReadFromJsonAsync<JsonElement>();
        summary.GetProperty("sheets").GetArrayLength().Should().Be(2);
        summary.GetProperty("itemCount").GetInt32().Should().Be(4);
        summary.GetProperty("missingPriceCount").GetInt32().Should().Be(1);
        summary.GetProperty("negativeQuantityCount").GetInt32().Should().Be(1);
        summary.GetProperty("allowsUnpricedSubmit").GetBoolean().Should().BeTrue();

        var hash = summary.GetProperty("sourceHash").GetString()!;
        using var importForm = Form(bytes, hash);
        var created = await Client.PostAsync($"{Base(projectId)}/boq-workbooks", importForm);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var revision = await created.Content.ReadFromJsonAsync<JsonElement>();
        revision.GetProperty("costTotal").GetDecimal().Should().Be(95_000m);
        var lines = revision.GetProperty("lines").EnumerateArray().ToList();
        lines.Select(line => line.GetProperty("itemCode").GetString()).Should().Equal("Cọc D300-1", "Cọc D300-2", "GIẢM GIÁ-1", "GIẢM GIÁ-2");
        lines[0].GetProperty("groupName").GetString().Should().Be("PHẦN CỌC");
        var detail = lines[0].GetProperty("detail");
        detail.GetProperty("brand").GetString().Should().Be("Phú Mỹ");
        detail.GetProperty("isMaterial").GetBoolean().Should().BeTrue();
        lines[1].GetProperty("priceMissing").GetBoolean().Should().BeTrue();
        lines[2].GetProperty("approvedQuantity").GetDecimal().Should().Be(-1m);
    }

    [Fact]
    public async Task UnpricedLines_AreSentOnlyWithTheConfirmation_AndTheConfirmationIsAudited()
    {
        await LoginAsync("TENDER_QS");
        var (projectId, _, _) = await CreateProjectAsync();
        var bytes = Workbook();
        using var preview = Form(bytes);
        var previewed = await Client.PostAsync($"{Base(projectId)}/boq-workbooks/preview", preview);
        var hash = (await previewed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sourceHash").GetString()!;
        using var form = Form(bytes, hash);
        var created = await Client.PostAsync($"{Base(projectId)}/boq-workbooks", form);
        var revision = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = revision.GetProperty("id").GetInt32();
        var rowVersion = revision.GetProperty("rowVersion").GetString();
        revision.GetProperty("allowsUnpricedSubmit").GetBoolean().Should().BeTrue();

        var refused = await SendJsonAsync($"{Base(projectId)}/boq-revisions/{id}/submit", new { rowVersion });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await refused.Content.ReadFromJsonAsync<JsonElement>();
        error.GetProperty("messageKey").GetString().Should().Be("boqWorkbook.error.unpricedNotAcknowledged");
        error.GetProperty("limit").GetString().Should().Be("1");
        (await WithDbAsync(db => db.ProjectBoqRevisions.AsNoTracking().SingleAsync(item => item.Id == id))).Status.Should().Be(ProjectBoqRevisionStatus.Draft);

        var sent = await SendJsonAsync($"{Base(projectId)}/boq-revisions/{id}/submit", new { rowVersion, acknowledgeUnpricedLines = true });
        sent.StatusCode.Should().Be(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        (await sent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Submitted");
        // The audit log is written in the background.
        var deadline = DateTime.UtcNow.AddSeconds(6);
        var logged = 0;
        while (logged == 0 && DateTime.UtcNow < deadline)
        {
            logged = await WithDbAsync(db => db.AuditLogs.CountAsync(item => item.Action == "proc.boq.unpriced-lines-acknowledged"
                && item.ResourceId == id.ToString()));
            if (logged == 0) await Task.Delay(100);
        }
        logged.Should().Be(1);
    }

    [Fact]
    public async Task LinesWithNoQuantity_AreOfferedNowhere_AndAContractLineOnThemIsRefusedWithTheCode()
    {
        await LoginAsync("SUPER_ADMIN");
        var (projectId, customerId, procurementUserId) = await CreateProjectAsync();
        var upstreamContractId = await CreateSignedUpstreamContractAsync(projectId);
        await LoginAsync("TENDER_QS");
        var approved = await UploadAndApproveAsync(projectId, upstreamContractId);
        var lines = approved.GetProperty("lines").EnumerateArray().ToDictionary(line => line.GetProperty("itemCode").GetString()!, line => line.GetProperty("id").GetInt32());
        var vendorId = await WithDbAsync(async db =>
        {
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"BMA-{Guid.NewGuid():N}"[..18], CompanyName = "Nhà cung cấp cọc", VendorType = VendorType.Supplier, IsActive = true, CreatedByUserId = procurementUserId };
            db.Vendors.Add(vendor);
            await db.SaveChangesAsync();
            return vendor.Id;
        });
        await LoginAsync("SUPER_ADMIN");
        var contract = await SendJsonAsync("/api/contracts", new
        {
            customerId,
            vendorId,
            operationalProjectId = projectId,
            ownerUserId = procurementUserId,
            direction = "Downstream",
            type = "Supply",
            status = "Draft",
            value = 100_000m,
            scopeOfWork = "Cung cấp cọc",
        });
        contract.StatusCode.Should().Be(HttpStatusCode.Created, await contract.Content.ReadAsStringAsync());
        var contractId = (await contract.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        await LoginAsync("PROCUREMENT");
        async Task<HttpResponseMessage> Select(int boqLineId) => await SendJsonAsync($"{Base(projectId)}/contract-lines",
            new { contractId, projectBoqLineId = boqLineId, procurementOwnerUserId = procurementUserId, quantity = 1m, negotiatedUnitPrice = 10m });

        foreach (var itemCode in new[] { "GIẢM GIÁ-1", "GIẢM GIÁ-2" })
        {
            var refused = await Select(lines[itemCode]);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var error = await refused.Content.ReadFromJsonAsync<JsonElement>();
            error.GetProperty("code").GetString().Should().Be("BOQ_LINE_NOT_SELECTABLE");
            error.GetProperty("params").GetProperty("itemCode").GetString().Should().Be(itemCode);
        }
        (await WithDbAsync(db => db.ContractLines.CountAsync(item => item.ContractId == contractId))).Should().Be(0);

        (await Select(lines["Cọc D300-1"])).StatusCode.Should().Be(HttpStatusCode.Created);

        var references = await Client.GetFromJsonAsync<JsonElement>($"{Base(projectId)}/rfqs/references");
        references.GetProperty("revisions").EnumerateArray().SelectMany(item => item.GetProperty("lines").EnumerateArray())
            .Select(line => line.GetProperty("itemCode").GetString()).Should().BeEquivalentTo("Cọc D300-1", "Cọc D300-2");

        var requests = await Client.GetFromJsonAsync<JsonElement>($"{Base(projectId)}/material-requests?page=1&pageSize=5");
        requests.GetProperty("currentApprovedBoq").GetProperty("lines").EnumerateArray()
            .Select(line => line.GetProperty("itemCode").GetString()).Should().BeEquivalentTo("Cọc D300-1", "Cọc D300-2");
    }
}
