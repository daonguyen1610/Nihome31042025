using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Quyết toán → Thanh lý (NICON PRD v2, QT-06): the closing steps record the date, the value
/// and the HD-04/HD-05 minutes, keep those minutes, and lock the contract once liquidated.
/// </summary>
public sealed class ContractClosingTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private async Task<Contract> InProgressContractAsync()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        return await WithDbAsync(async db =>
        {
            var owner = await db.Users.FirstAsync(x => x.PhoneNumber == "0911000003");
            var customer = new Customer { Name = "Công ty Gia dụng Tân Phúc " + Guid.NewGuid().ToString("N"), OwnerUserId = owner.Id };
            var contract = new Contract
            {
                ContractNumber = "HD-QT-" + Guid.NewGuid().ToString("N")[..12],
                Customer = customer,
                OwnerUserId = owner.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.InProgress,
                SignedDate = DateTime.UtcNow.AddMonths(-8),
                StartDate = DateTime.UtcNow.AddMonths(-7),
                EndDate = DateTime.UtcNow.AddMonths(-1),
                Value = 980_000_000m,
            };
            db.Add(contract);
            await db.SaveChangesAsync();
            db.ContractPaymentMilestones.AddRange(
                new ContractPaymentMilestone { ContractId = contract.Id, Order = 1, Name = "Đợt 1 - Tạm ứng", PercentValue = 90m, Status = PaymentMilestoneStatus.Paid },
                new ContractPaymentMilestone { ContractId = contract.Id, Order = 2, Name = "Đợt 2 - Quyết toán", PercentValue = 10m, Status = PaymentMilestoneStatus.Pending });
            await db.SaveChangesAsync();
            return contract;
        });
    }

    private static ContractReceipt Collected(int milestoneId, decimal amount) => new()
    {
        ContractPaymentMilestoneId = milestoneId,
        Amount = amount,
        Currency = "VND",
        ExchangeRateToVnd = 1m,
        ReceivedOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)),
        Reference = "PT-QT",
    };

    private async Task<HttpResponseMessage> PostAsync(string route, JsonObject body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task<int> UploadMinutesAsync(int contractId, string? kind)
    {
        using var form = new MultipartFormDataContent();
        using var file = new ByteArrayContent("%PDF-1.4 bien ban"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", $"{kind ?? "Meeting notes"}.pdf");
        if (kind is not null) form.Add(new StringContent(kind), "kind");
        var response = await Client.PostAsync($"/api/contracts/{contractId}/attachments", form);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var attachment = await ReadJsonAsync(response);
        attachment.GetProperty("kind").GetString().Should().Be(kind ?? "Supporting");
        return attachment.GetProperty("id").GetInt32();
    }

    private async Task<string> RowVersionAsync(int contractId) =>
        (await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}"))).GetProperty("rowVersion").GetString()!;

    private static string Day(int offset) => DateTime.UtcNow.Date.AddDays(offset).ToString("yyyy-MM-dd");

    [Fact]
    public async Task SettleThenLiquidate_RecordsTheClosingAndKeepsItsMinutes()
    {
        var contract = await InProgressContractAsync();
        var route = $"/api/contracts/{contract.Id}";
        await UploadMinutesAsync(contract.Id, kind: null);

        var noMinutes = await PostAsync($"{route}/settlement", new JsonObject
        {
            ["settledDate"] = Day(-10),
            ["settlementValue"] = 998_000_000m,
            ["rowVersion"] = await RowVersionAsync(contract.Id),
        });
        noMinutes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(noMinutes)).GetProperty("code").GetString().Should().Be("CONTRACT_CLOSING_MINUTES_REQUIRED");

        var settlementMinutesId = await UploadMinutesAsync(contract.Id, "SettlementMinutes");
        var settled = await PostAsync($"{route}/settlement", new JsonObject
        {
            ["settledDate"] = Day(-10),
            ["settlementValue"] = 998_000_000m,
            ["rowVersion"] = await RowVersionAsync(contract.Id),
        });
        settled.StatusCode.Should().Be(HttpStatusCode.OK, await settled.Content.ReadAsStringAsync());
        var settledBody = await ReadJsonAsync(settled);
        settledBody.GetProperty("status").GetString().Should().Be("Settled");
        settledBody.GetProperty("settlementValue").GetDecimal().Should().Be(998_000_000m);
        settledBody.GetProperty("settledDate").GetDateTime().Date.Should().Be(DateTime.UtcNow.Date.AddDays(-10));

        // The only HD-04 of a settled contract stays.
        var deleteMinutes = await Client.DeleteAsync($"{route}/attachments/{settlementMinutesId}");
        deleteMinutes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(deleteMinutes)).GetProperty("code").GetString().Should().Be("CONTRACT_CLOSING_MINUTES_REQUIRED");

        await UploadMinutesAsync(contract.Id, kind: null);
        var wrongEvidence = await PostAsync($"{route}/liquidation", new JsonObject
        {
            ["liquidatedDate"] = Day(-1),
            ["rowVersion"] = await RowVersionAsync(contract.Id),
        });
        wrongEvidence.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(wrongEvidence)).GetProperty("code").GetString().Should().Be("CONTRACT_CLOSING_MINUTES_REQUIRED");

        var liquidationMinutesId = await UploadMinutesAsync(contract.Id, "LiquidationMinutes");
        var unpaid = await PostAsync($"{route}/liquidation", new JsonObject
        {
            ["liquidatedDate"] = Day(-1),
            ["rowVersion"] = await RowVersionAsync(contract.Id),
        });
        unpaid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(unpaid)).GetProperty("code").GetString().Should().Be("CONTRACT_UNPAID_MILESTONES");

        // Both instalments are collected at the signed value; the settlement is higher.
        await WithDbAsync(async db =>
        {
            foreach (var m in await db.ContractPaymentMilestones.Where(m => m.ContractId == contract.Id).ToListAsync())
            {
                m.Status = PaymentMilestoneStatus.Paid;
                db.ContractReceipts.Add(Collected(m.Id, contract.Value * m.PercentValue / 100m));
            }
            await db.SaveChangesAsync();
        });
        var shortfall = await PostAsync($"{route}/liquidation", new JsonObject
        {
            ["liquidatedDate"] = Day(-1),
            ["rowVersion"] = await RowVersionAsync(contract.Id),
        });
        (await ReadJsonAsync(shortfall)).GetProperty("code").GetString().Should().Be("CONTRACT_SETTLEMENT_BALANCE_DUE");

        await WithDbAsync(async db =>
        {
            var last = await db.ContractPaymentMilestones.Where(m => m.ContractId == contract.Id)
                .OrderByDescending(m => m.Order).FirstAsync();
            db.ContractReceipts.Add(Collected(last.Id, 18_000_000m));
            await db.SaveChangesAsync();
        });
        var liquidated = await PostAsync($"{route}/liquidation", new JsonObject
        {
            ["liquidatedDate"] = Day(-1),
            ["rowVersion"] = await RowVersionAsync(contract.Id),
        });
        liquidated.StatusCode.Should().Be(HttpStatusCode.OK, await liquidated.Content.ReadAsStringAsync());
        (await ReadJsonAsync(liquidated)).GetProperty("status").GetString().Should().Be("Liquidated");

        var stored = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(x => x.Id == contract.Id));
        stored.Status.Should().Be(ContractStatus.Liquidated);
        stored.SettlementValue.Should().Be(998_000_000m);
        stored.LiquidatedDate.Should().Be(DateTime.UtcNow.Date.AddDays(-1));
        var deleteLiquidationMinutes = await Client.DeleteAsync($"{route}/attachments/{liquidationMinutesId}");
        deleteLiquidationMinutes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(deleteLiquidationMinutes)).GetProperty("code").GetString()
            .Should().Be("CONTRACT_CLOSING_MINUTES_REQUIRED");
        var cancel = await Client.PostAsJsonAsync($"{route}/transition", new { newStatus = "Cancelled", rowVersion = await RowVersionAsync(contract.Id) });
        cancel.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Settle_RejectsAStaleVersionAndUsersWithoutContractManagement()
    {
        var contract = await InProgressContractAsync();
        await UploadMinutesAsync(contract.Id, "SettlementMinutes");
        var staleVersion = Convert.ToBase64String(contract.RowVersion);
        await WithDbAsync(async db =>
        {
            var row = await db.Contracts.SingleAsync(x => x.Id == contract.Id);
            row.Note = "Đã đối chiếu khối lượng với CĐT";
            await db.SaveChangesAsync();
        });

        var stale = await PostAsync($"/api/contracts/{contract.Id}/settlement", new JsonObject
        {
            ["settledDate"] = Day(-3),
            ["settlementValue"] = 998_000_000m,
            ["rowVersion"] = staleVersion,
        });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        var forbidden = await PostAsync($"/api/contracts/{contract.Id}/settlement", new JsonObject
        {
            ["settledDate"] = Day(-3),
            ["settlementValue"] = 998_000_000m,
        });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var stored = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(x => x.Id == contract.Id));
        stored.Status.Should().Be(ContractStatus.InProgress);
        stored.SettledDate.Should().BeNull();
    }
}
