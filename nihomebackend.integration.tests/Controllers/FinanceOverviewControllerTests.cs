using System.Net;
using FluentAssertions;
using NihomeBackend.IntegrationTests.Infrastructure;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>The company figures of the finance overview with the default role grants (007 FR-065).</summary>
public sealed class FinanceOverviewControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Accountant_SeesBothDirectionsAndTheCashReport()
    {
        await LoginAsync("ACCOUNTANT");

        var contracts = await Client.GetAsync("/api/finance/overview/contracts");
        contracts.StatusCode.Should().Be(HttpStatusCode.OK, await contracts.Content.ReadAsStringAsync());
        (await ReadJsonAsync(contracts)).GetProperty("directions").GetArrayLength().Should().Be(2);

        var cash = await Client.GetAsync($"/api/finance/overview/cash?year={DateTime.UtcNow.Year}");
        cash.StatusCode.Should().Be(HttpStatusCode.OK, await cash.Content.ReadAsStringAsync());

        var future = await Client.GetAsync("/api/finance/overview/cash?year=9999");
        (await ReadJsonAsync(future)).GetProperty("code").GetString().Should().Be("CASH_YEAR_INVALID");
    }

    [Theory]
    [InlineData("/api/finance/overview/contracts")]
    [InlineData("/api/finance/overview/cash?year=2026")]
    public async Task ARoleWithoutTheRights_IsRefused(string url)
    {
        await LoginAsync("WAREHOUSE");

        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        return AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
}
