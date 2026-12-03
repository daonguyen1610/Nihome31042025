using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static NihomeBackend.IntegrationTests.Infrastructure.KpiTestRequests;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>The administrator shapes the KPI catalogue: positions, indicators and manager criteria of NICON's own.</summary>
public class KpiCatalogueTests : IntegrationTestBase
{
    public KpiCatalogueTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task NewPosition_WithAnIndicatorFromTheCatalogue_ScoresItsPeople()
    {
        await LoginAsync("SUPER_ADMIN");
        var position = Named(await SaveAsync(new
        {
            kind = "Position",
            sortOrder = 5,
            names = new { vi = "Thủ kho", en = "Storekeeper", zh = "仓库管理员", ja = "倉庫担当" },
        }), "positions", "Thủ kho");
        position.GetProperty("isActive").GetBoolean().Should().BeFalse();
        var positionId = position.GetProperty("id").GetInt32();

        await ExpectCodeAsync(new { kind = "Indicator", positionId, metricCode = "NotACalculation", sortOrder = 10, names = new { vi = "Hao hụt" } }, "KPI_METRIC_UNKNOWN");
        await ExpectCodeAsync(new { kind = "Indicator", positionId, metricCode = "MaterialWasteRate", sortOrder = 10, names = new { vi = " " } }, "KPI_NAME_INVALID");
        position = Named(await SaveAsync(new
        {
            kind = "Indicator",
            positionId,
            metricCode = "MaterialWasteRate",
            sortOrder = 10,
            names = new { vi = "Hao hụt tại kho" },
        }), "positions", "Thủ kho");
        var indicator = position.GetProperty("indicators").EnumerateArray().Single();
        indicator.GetProperty("isActive").GetBoolean().Should().BeFalse();

        var code = indicator.GetProperty("code").GetString()!;
        var activated = await Client.PutAsJsonAsync($"/api/kpi/positions/{positionId}", PositionBody(position,
            new Dictionary<string, IndicatorChange> { [code] = new(Weight: 1m, Target: 5m, IsActive: true) },
            roleCodes: ["WAREHOUSE"], isActive: true));
        activated.IsSuccessStatusCode.Should().BeTrue(await activated.Content.ReadAsStringAsync());

        var warehouseId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["WAREHOUSE"]).Select(user => user.Id).SingleAsync());
        var dashboard = await ReadJsonAsync(await CalculateAsync(Client, 2026, 4, warehouseId));
        dashboard.GetProperty("positionNameKey").GetString().Should().Be(position.GetProperty("nameKey").GetString());
        dashboard.GetProperty("scores").EnumerateArray().Single().GetProperty("code").GetString().Should().Be(code);

        var japanese = (await ReadJsonAsync(await Client.GetAsync("/api/translations/ja"))).GetProperty("translations");
        japanese.GetProperty(position.GetProperty("nameKey").GetString()!).GetString().Should().Be("倉庫担当");
        // Other languages stay untranslated, so Content translations lists them as missing.
        japanese.TryGetProperty(indicator.GetProperty("nameKey").GetString()!, out _).Should().BeFalse();
    }

    [Fact]
    public async Task RenameAndReorder_KeepTheIndicatorAndAnotherLanguageLeftEmpty()
    {
        await LoginAsync("SUPER_ADMIN");
        var revenue = Indicator(Position(await ReadJsonAsync(await Client.GetAsync("/api/kpi/configuration")), "SALES"), "SALES_REVENUE");

        var edit = new
        {
            kind = "Indicator",
            id = revenue.GetProperty("id").GetInt32(),
            sortOrder = 1,
            names = new Dictionary<string, string> { ["vi"] = "Giá trị hợp đồng ký mới" },
            rowVersion = revenue.GetProperty("rowVersion").GetString(),
        };
        await ExpectCodeAsync(edit with { names = new Dictionary<string, string> { ["vi"] = "Doanh số", ["fr"] = "Ventes" } }, "KPI_NAME_INVALID");
        await ExpectCodeAsync(edit with { rowVersion = (string?)null }, "KPI_ROW_VERSION_REQUIRED");
        var sales = Position(await SaveAsync(edit), "SALES");
        // Someone else saved the item after this form was opened.
        (await Client.PutAsJsonAsync("/api/kpi/catalogue", edit with { names = new Dictionary<string, string> { ["vi"] = "Doanh số ký" } }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        var renamed = sales.GetProperty("indicators").EnumerateArray().First();
        renamed.GetProperty("code").GetString().Should().Be("SALES_REVENUE");
        renamed.GetProperty("names").GetProperty("vi").GetString().Should().Be("Giá trị hợp đồng ký mới");
        // Renaming in Vietnamese leaves the other languages as they were.
        (renamed.GetProperty("names").TryGetProperty("en", out var english) ? english.GetString() : null)
            .Should().NotBe("Giá trị hợp đồng ký mới");
        renamed.GetProperty("version").GetInt32().Should().Be(revenue.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task NewManagerCriterion_CountsOnceTheWeightsAgainReach100Percent()
    {
        await LoginAsync("SUPER_ADMIN");
        var configuration = await SaveAsync(new { kind = "Criterion", sortOrder = 60, names = new { vi = "An toàn lao động", en = "Work safety" } });
        var added = Named(configuration, "criteria", "An toàn lao động");
        added.GetProperty("isActive").GetBoolean().Should().BeFalse();

        var saved = await Client.PutAsJsonAsync("/api/kpi/manager-criteria", new
        {
            criteria = configuration.GetProperty("criteria").EnumerateArray().Select(item => new
            {
                id = item.GetProperty("id").GetInt32(),
                weight = item.GetProperty("code").GetString() switch
                {
                    "ATTITUDE" => 0.1m,
                    var code when code == added.GetProperty("code").GetString() => 0.1m,
                    _ => 0.2m,
                },
                isActive = true,
                rowVersion = item.GetProperty("rowVersion").GetString(),
            }),
        });

        saved.IsSuccessStatusCode.Should().BeTrue(await saved.Content.ReadAsStringAsync());
        (await ReadJsonAsync(saved)).EnumerateArray().Count(item => item.GetProperty("isActive").GetBoolean()).Should().Be(6);
    }

    [Fact]
    public async Task Evaluator_MustBeARoleThatMayScore()
    {
        await LoginAsync("SUPER_ADMIN");
        var sales = Position(await ReadJsonAsync(await Client.GetAsync("/api/kpi/configuration")), "SALES");

        var response = await Client.PutAsJsonAsync($"/api/kpi/positions/{sales.GetProperty("id").GetInt32()}",
            PositionBody(sales, evaluatorRoleCode: "ACCOUNTANT"));

        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("KPI_EVALUATOR_ROLE_INVALID");
    }

    [Fact]
    public async Task Catalogue_IsForKpiAdministratorsOnly()
    {
        await LoginAsync("HR");
        (await Client.PutAsJsonAsync("/api/kpi/catalogue", new { kind = "Position", sortOrder = 1, names = new { vi = "Thủ kho" } }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<JsonElement> SaveAsync(object body)
    {
        var response = await Client.PutAsJsonAsync("/api/kpi/catalogue", body);
        response.IsSuccessStatusCode.Should().BeTrue($"{response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await ReadJsonAsync(response);
    }

    private async Task ExpectCodeAsync(object body, string code)
    {
        var response = await Client.PutAsJsonAsync("/api/kpi/catalogue", body);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }

    private static JsonElement Named(JsonElement configuration, string list, string name) =>
        configuration.GetProperty(list).EnumerateArray()
            .Single(item => item.GetProperty("names").TryGetProperty("vi", out var vi) && vi.GetString() == name);

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
}
