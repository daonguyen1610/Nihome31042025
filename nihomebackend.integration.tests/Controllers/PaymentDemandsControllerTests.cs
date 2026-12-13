using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class PaymentDemandsControllerTests : IntegrationTestBase
{
    public PaymentDemandsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task OverdueMilestone_IsDownloadedBySalesAndRecordedByAccounting()
    {
        var own = await OverdueContractAsync("SALE");
        var other = await OverdueContractAsync(null);
        await GenerateAsync();

        await LoginAsync("SALE");
        var list = await Client.GetFromJsonAsync<JsonElement>($"/api/contracts/{own}/payment-demands");
        var demandId = list.EnumerateArray().Single().GetProperty("id").GetInt32();
        var file = await Client.GetAsync($"/api/contracts/{own}/payment-demands/{demandId}/file");
        file.StatusCode.Should().Be(HttpStatusCode.OK);
        file.Content.Headers.ContentType!.MediaType.Should().Contain("wordprocessingml");
        (await Client.GetAsync($"/api/contracts/{other}/payment-demands")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        var today = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone);
        (await SentAsync(own, demandId, today)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("WAREHOUSE");
        (await Client.GetAsync($"/api/contracts/{own}/payment-demands")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("ACCOUNTANT");
        var early = await SentAsync(own, demandId, today.AddDays(-1));
        early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await early.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()
            .Should().Be("PAYMENT_DEMAND_SENT_DATE_INVALID");
        (await SentAsync(own, demandId, today)).StatusCode.Should().Be(HttpStatusCode.OK);

        // A sent document is a record: the contract holding it cannot be deleted.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var impact = await Client.GetFromJsonAsync<JsonElement>($"/api/contracts/{own}/deletion-impact");
        impact.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("key").GetString() == "contract.sentPaymentDemands")
            .GetProperty("action").GetString().Should().Be("Block");
    }

    [Fact]
    public async Task Settings_RejectBadDaysAndNonWordTemplates()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var days = await Client.PutAsJsonAsync("/api/site-settings/payment-demands",
            new { noticeDays = 20, letterDays = 15 });
        days.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await days.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()
            .Should().Be("PAYMENT_DEMAND_DAYS_INVALID");

        using var form = new MultipartFormDataContent();
        var bytes = new ByteArrayContent([1, 2, 3]);
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(bytes, "file", "broken.docx");
        var upload = await Client.PutAsync("/api/site-settings/payment-demands/templates/Notice", form);
        upload.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var template = await Client.GetAsync("/api/site-settings/payment-demands/templates/Letter");
        template.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private Task<HttpResponseMessage> SentAsync(int contractId, int demandId, DateTime date) =>
        Client.PutAsJsonAsync($"/api/contracts/{contractId}/payment-demands/{demandId}/sent",
            new { sentDate = date.ToString("yyyy-MM-dd") });

    private Task LoginAsync(string role) => AuthTestHelper.AuthenticateAsync(
        Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task GenerateAsync()
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPaymentDemandService>().GenerateDueAsync();
    }

    private Task<int> OverdueContractAsync(string? ownerRole) => WithDbAsync(async db =>
    {
        var ownerId = ownerRole is null
            ? (int?)null
            : await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[ownerRole])
                .Select(user => user.Id).SingleAsync();
        var contract = new Contract
        {
            ContractNumber = $"HD-PD-{Guid.NewGuid():N}"[..30],
            Customer = new Customer { Name = "Demand Customer", Type = CustomerType.Individual },
            OwnerUserId = ownerId,
            Direction = ContractDirection.Upstream,
            Type = ContractType.Design,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow.Date.AddDays(-30),
            Value = 500_000_000m,
        };
        db.Add(new ContractPaymentMilestone
        {
            Contract = contract,
            Order = 1,
            Name = "Collection 1",
            PercentValue = 100m,
            DueDate = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).AddDays(-2),
        });
        await db.SaveChangesAsync();
        return contract.Id;
    });
}
