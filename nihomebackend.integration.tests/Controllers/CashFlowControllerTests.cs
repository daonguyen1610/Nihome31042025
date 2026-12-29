using System.Text.Json.Serialization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Money received and the project cash flow, each step as the role that does it (#753).</summary>
public sealed class CashFlowControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private sealed record Fixture(int ProjectId, int ContractId, int MilestoneId);

    [Fact]
    public async Task Accountant_RecordsPartialReceipts_AndTheBoardReversesOne()
    {
        var fixture = await SeedSaleContractAsync();
        await LoginAsync("ACCOUNTANT");

        var first = await ReceiveAsync(fixture, 30_000_000m, "PT-01");
        var second = await ReceiveAsync(fixture, 10_000_000m, "PT-02");
        var tooMuch = await PostAsync($"/api/contracts/{fixture.ContractId}/receipts", Receipt(fixture, 90_000_000m, "PT-03"));

        first.GetProperty("isUnverified").GetBoolean().Should().BeFalse();
        tooMuch.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(tooMuch)).GetProperty("code").GetString().Should().Be("RECEIPT_EXCEEDS_CONTRACT");
        (await MilestoneStatusAsync(fixture)).Should().Be(PaymentMilestoneStatus.Paid);
        var reverseUrl = $"/api/contracts/{fixture.ContractId}/receipts/{second.GetProperty("id").GetInt32()}/reverse";
        var reversal = new { reversedOn = "2026-09-05", reason = "Ngân hàng hoàn lại", rowVersion = second.GetProperty("rowVersion").GetString() };
        (await PostAsync(reverseUrl, reversal)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("BGD");
        (await PostAsync(reverseUrl, reversal)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await MilestoneStatusAsync(fixture)).Should().Be(PaymentMilestoneStatus.Requested);
        var report = await ReadJsonAsync(await Client.GetAsync($"/api/finance/cash-flow/{fixture.ProjectId}?year=2026"));
        report.GetProperty("project").GetProperty("totals").GetProperty("closing").GetDecimal().Should().Be(30_000_000m);
        report.GetProperty("transactions").EnumerateArray().Select(x => x.GetProperty("kind").GetString())
            .Should().Equal("Receipt", "Receipt", "ReceiptReversal");
        var export = await Client.GetAsync($"/api/finance/cash-flow/{fixture.ProjectId}/export?year=2026");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Vouchers_AreExportedInTheColumnsTheAdminChose()
    {
        var fixture = await SeedSaleContractAsync();
        await LoginAsync("ACCOUNTANT");
        var receipt = await ReceiveAsync(fixture, 30_000_000m, "PT-EXPORT");
        await LoginAsync("BGD");
        (await PostAsync($"/api/contracts/{fixture.ContractId}/receipts/{receipt.GetProperty("id").GetInt32()}/reverse",
            new { reversedOn = "2026-09-05", reason = "Ngân hàng hoàn lại", rowVersion = receipt.GetProperty("rowVersion").GetString() }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await LoginAsync("ACCOUNTANT");
        var layout = new
        {
            receipt = new[] { new { name = "Số CT", field = "VoucherNumber" } },
            payment = new[] { new { name = "Số CT", field = "VoucherNumber" } },
        };
        const string url = "/api/finance/cash-flow/vouchers";
        (await Client.PutAsJsonAsync($"{url}/layout", layout)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("ADMIN");
        (await Client.PutAsJsonAsync($"{url}/layout", layout)).StatusCode.Should().Be(HttpStatusCode.OK);

        await LoginAsync("ACCOUNTANT");
        using var export = await Client.GetAsync($"{url}/export?from=2026-01-01&to=2026-12-31");
        export.StatusCode.Should().Be(HttpStatusCode.OK, await export.Content.ReadAsStringAsync());
        using var workbook = new ClosedXML.Excel.XLWorkbook(new MemoryStream(await export.Content.ReadAsByteArrayAsync()));
        var sheet = workbook.Worksheet("Phieu thu");
        sheet.Cell(1, 1).GetString().Should().Be("Số CT");
        sheet.Column(1).CellsUsed().Select(x => x.GetString()).Should().Contain(["PT-EXPORT", "PT-EXPORT-DAO"]);
        (await ReadJsonAsync(await Client.GetAsync($"{url}/export?from=2026-02-01&to=2026-01-01")))
            .GetProperty("code").GetString().Should().Be("ACCOUNTING_RANGE_INVALID");

        await LoginAsync("SALE");
        (await Client.GetAsync($"{url}/export?from=2026-01-01&to=2026-12-31")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReceiptRetry_Replays_AndReceiptDocumentsRequireFinanceRead()
    {
        var fixture = await SeedSaleContractAsync();
        await LoginAsync("ACCOUNTANT");
        var url = $"/api/contracts/{fixture.ContractId}/receipts";
        var receipt = Receipt(fixture, 12_345.67m, "PT-RETRY");
        var key = Guid.NewGuid().ToString();
        using var first = await PostAsync(url, receipt, key);
        using var replay = await PostAsync(url, receipt, key);
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        replay.StatusCode.Should().Be(HttpStatusCode.OK, await replay.Content.ReadAsStringAsync());
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle().Which.Should().Be("true");
        (await WithDbAsync(db => db.ContractReceipts.CountAsync(x => x.ContractPaymentMilestoneId == fixture.MilestoneId)))
            .Should().Be(1);

        var contractUrl = $"/api/contracts/{fixture.ContractId}";
        // The API writes enums as names.
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        var visible = await Client.GetFromJsonAsync<ContractResponse>(contractUrl, json);
        visible!.PaymentMilestones.Should().ContainSingle().Which.ReceivedAmount.Should().Be(12_345.67m);

        // Sales follows the debt of the contract (QT-10 step 2) but not the receipt documents.
        await LoginAsync("SALE");
        var forSales = await Client.GetFromJsonAsync<ContractResponse>(contractUrl, json);
        forSales!.PaymentMilestones.Should().ContainSingle().Which.ReceivedAmount.Should().Be(12_345.67m);
        using var deniedReceipts = await Client.GetAsync(url);
        deniedReceipts.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OpeningBalance_IsEnteredByTheAccountant_OnTheFirstOfAMonth()
    {
        var fixture = await SeedSaleContractAsync();
        var url = $"/api/finance/cash-flow/{fixture.ProjectId}/opening";
        var opening = new { balanceDate = "2026-08-01", amountVnd = -500_000m, note = "Số dư chuyển sang" };

        await LoginAsync("SALE");
        (await Client.PutAsJsonAsync(url, opening)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("ACCOUNTANT");
        var midMonth = await Client.PutAsJsonAsync(url, new { balanceDate = "2026-08-02", amountVnd = 0m, note = "x" });
        (await ReadJsonAsync(midMonth)).GetProperty("code").GetString().Should().Be("CASH_OPENING_DATE_INVALID");
        (await Client.PutAsJsonAsync(url, opening)).StatusCode.Should().Be(HttpStatusCode.OK);

        var report = await ReadJsonAsync(await Client.GetAsync($"/api/finance/cash-flow/{fixture.ProjectId}?year=2026"));
        report.GetProperty("openingBalance").GetProperty("amountVnd").GetDecimal().Should().Be(-500_000m);
    }

    [Fact]
    public async Task ProjectManager_SeesOnlyManagedProjects_AndSalesSeesNone()
    {
        var managed = await SeedSaleContractAsync(managedByPm: true);
        var other = await SeedSaleContractAsync();

        await LoginAsync("PM");
        var list = await ReadJsonAsync(await Client.GetAsync("/api/finance/cash-flow?year=2026"));
        var ids = list.EnumerateArray().Select(x => x.GetProperty("projectId").GetInt32()).ToList();
        ids.Should().Contain(managed.ProjectId).And.NotContain(other.ProjectId);
        (await Client.GetAsync($"/api/finance/cash-flow/{other.ProjectId}?year=2026"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("SALE");
        (await Client.GetAsync("/api/finance/cash-flow?year=2026")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));

    private Task<Fixture> SeedSaleContractAsync(bool managedByPm = false) => WithDbAsync(async db =>
    {
        var userId = await db.Users.Where(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[managedByPm ? "PM" : "SALE"])
            .Select(x => x.Id).SingleAsync();
        var customer = new Customer { Name = "Công ty Tân Phúc " + Guid.NewGuid().ToString("N"), OwnerUserId = userId };
        var project = new OperationalProject
        {
            Code = "PJ-CF-" + Guid.NewGuid().ToString("N")[..8],
            Name = "Nhà xưởng Tân Phúc",
            Customer = customer,
            ProjectManagerUserId = managedByPm ? userId : null,
        };
        var contract = new Contract
        {
            ContractNumber = "HD-CF-" + Guid.NewGuid().ToString("N")[..12],
            Customer = customer,
            OwnerUserId = userId,
            OperationalProject = project,
            Direction = ContractDirection.Upstream,
            Type = ContractType.DesignAndBuild,
            Status = ContractStatus.InProgress,
            SignedDate = new DateTime(2026, 7, 1),
            Value = 100_000_000m,
        };
        db.Contracts.Add(contract);
        await db.SaveChangesAsync();
        var accountantId = await db.Users.Where(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ACCOUNTANT"])
            .Select(x => x.Id).SingleAsync();
        var milestone = new ContractPaymentMilestone
        {
            ContractId = contract.Id,
            Order = 1,
            Name = "Đợt 1 - Tạm ứng",
            PercentValue = 40m,
            ResponsibleAccountantUserId = accountantId,
        };
        db.ContractPaymentMilestones.Add(milestone);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, contract.Id, milestone.Id);
    });

    private static object Receipt(Fixture fixture, decimal amount, string reference) => new
    {
        contractPaymentMilestoneId = fixture.MilestoneId,
        amount,
        receivedOn = "2026-08-10",
        reference,
    };

    private async Task<JsonElement> ReceiveAsync(Fixture fixture, decimal amount, string reference)
    {
        var response = await PostAsync($"/api/contracts/{fixture.ContractId}/receipts", Receipt(fixture, amount, reference));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private Task<PaymentMilestoneStatus> MilestoneStatusAsync(Fixture fixture) => WithDbAsync(db =>
        db.ContractPaymentMilestones.AsNoTracking().Where(x => x.Id == fixture.MilestoneId).Select(x => x.Status).SingleAsync());

    private async Task<HttpResponseMessage> PostAsync(string url, object body, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }
}
