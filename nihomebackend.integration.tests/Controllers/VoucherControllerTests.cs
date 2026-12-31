using System.Net;
using FluentAssertions;
using NihomeBackend.IntegrationTests.Infrastructure;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>The voucher list and its entry points with the default role grants (007 FR-070 to FR-072).</summary>
public sealed class VoucherControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Url = "/api/finance/cash-flow";

    [Fact]
    public async Task Accountant_ListsVouchers_AndChoosesAContract()
    {
        await LoginAsync("ACCOUNTANT");
        var year = DateTime.UtcNow.Year;

        var list = await Client.GetAsync($"{Url}/vouchers?from={year}-01-01&to={year}-12-31");
        list.StatusCode.Should().Be(HttpStatusCode.OK, await list.Content.ReadAsStringAsync());

        var options = await Client.GetAsync($"{Url}/entry-contracts?direction=Downstream");
        options.StatusCode.Should().Be(HttpStatusCode.OK, await options.Content.ReadAsStringAsync());

        var crossYear = await Client.GetAsync($"{Url}/vouchers?from=2025-12-01&to=2026-01-31");
        crossYear.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(crossYear)).GetProperty("code").GetString().Should().Be("ACCOUNTING_RANGE_INVALID");

        (await Client.GetAsync("/api/finance/contracts/999999/budget-position")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/vouchers?from=2026-01-01&to=2026-01-31")]
    [InlineData("/entry-contracts?direction=Upstream")]
    public async Task ARoleWithoutTheRights_IsRefused(string path)
    {
        await LoginAsync("WAREHOUSE");

        (await Client.GetAsync(Url + path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        return AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
}
