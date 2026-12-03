using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using static NihomeBackend.IntegrationTests.Infrastructure.KpiTestRequests;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>What makes a KPI month correct before it is locked for good: real data, a finished month, the right position.</summary>
public class KpiPeriodRulesTests : IntegrationTestBase
{
    public KpiPeriodRulesTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Theory]
    [InlineData("ARCHITECT", "DESIGN_SITE_ERRORS")]
    [InlineData("ACCOUNTANT", "ACCOUNTING_ACCURACY")]
    public async Task ErrorCount_WithoutWorkInTheMonth_HasNoDataInsteadOfAPerfectScore(string role, string indicator)
    {
        var userId = await WithDbAsync(async db =>
        {
            var definition = await db.KpiDefinitions.SingleAsync(item => item.Code == indicator);
            definition.TargetValue = 1m;
            await db.SaveChangesAsync();
            return await UserIdAsync(db, role);
        });
        await LoginAsync("SUPER_ADMIN");

        var dashboard = await ReadJsonAsync(await CalculateAsync(Client, 2025, 3, userId));

        Score(dashboard, indicator).GetProperty("status").GetString().Should().Be("MissingData");
        dashboard.GetProperty("quantitativeScore").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Lock_RefusesAMonthStillRunningAndScoresOlderThanTheMonthEndOrTheConfiguration()
    {
        var saleId = await WithDbAsync(db => UserIdAsync(db, "SALE"));
        await LoginAsync("SUPER_ADMIN");
        var configuration = await ConfigurationAsync();
        var running = DateTime.UtcNow.AddDays(40);
        await CalculateAsync(Client, running.Year, running.Month, saleId);
        await ExpectLockRefusedAsync(running.Year, running.Month, saleId, "KPI_LOCK_MONTH_NOT_ENDED");
        var lockAll = await ReadJsonAsync(await Client.PostAsJsonAsync(
            $"/api/kpi/periods/{running.Year}/{running.Month}/lock-all", new { note = "Chốt sớm" }));
        lockAll.GetProperty("lockedCount").GetInt32().Should().Be(0);

        await ScoredMonthAsync(configuration, 2025, 4, saleId);
        await WithDbAsync(async db =>
        {
            var snapshots = await db.KpiScoreSnapshots.Where(item => item.KpiPeriod.Year == 2025 && item.KpiPeriod.Month == 4).ToListAsync();
            foreach (var item in snapshots) item.CalculatedAt = new DateTime(2025, 4, 10, 0, 0, 0, DateTimeKind.Utc);
            await db.SaveChangesAsync();
            return true;
        });
        await ExpectLockRefusedAsync(2025, 4, saleId, "KPI_LOCK_RECALCULATE");

        (await CalculateAsync(Client, 2025, 4, saleId)).EnsureSuccessStatusCode();
        var sales = Position(await ConfigurationAsync(), "SALES");
        (await Client.PutAsJsonAsync($"/api/kpi/positions/{sales.GetProperty("id").GetInt32()}",
            PositionBody(sales, new Dictionary<string, IndicatorChange> { ["SALES_REVENUE"] = new(Target: 900_000_000m) })))
            .EnsureSuccessStatusCode();
        await ExpectLockRefusedAsync(2025, 4, saleId, "KPI_LOCK_RECALCULATE");

        await RenameRevenueAsync("Doanh thu hợp đồng ký mới");
        (await CalculateAsync(Client, 2025, 4, saleId)).EnsureSuccessStatusCode();
        (await LockAsync(2025, 4, saleId)).EnsureSuccessStatusCode();

        // A rename later does not change the name the locked month was scored under.
        await RenameRevenueAsync("Giá trị hợp đồng ký mới");
        var locked = await ReadJsonAsync(await Client.GetAsync($"/api/kpi/dashboard?year=2025&month=4&userId={saleId}"));
        Score(locked, "SALES_REVENUE").GetProperty("names").GetProperty("vi").GetString().Should().Be("Doanh thu hợp đồng ký mới");
    }

    private async Task RenameRevenueAsync(string name)
    {
        var revenue = Indicator(Position(await ConfigurationAsync(), "SALES"), "SALES_REVENUE");
        (await Client.PutAsJsonAsync("/api/kpi/catalogue", new
        {
            kind = "Indicator",
            id = revenue.GetProperty("id").GetInt32(),
            sortOrder = revenue.GetProperty("sortOrder").GetInt32(),
            names = new { vi = name },
            rowVersion = revenue.GetProperty("rowVersion").GetString(),
        })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task FirstReview_DoesNotOverwriteTheReviewSomeoneElseJustSaved()
    {
        var saleId = await WithDbAsync(db => UserIdAsync(db, "SALE"));
        await LoginAsync("SUPER_ADMIN");
        var configuration = await ConfigurationAsync();
        await LoginAsync("DEPT_HEAD:CRM");
        (await Client.PutAsJsonAsync("/api/kpi/periods/2025/5/review", ReviewBody(configuration, saleId, 90m))).EnsureSuccessStatusCode();
        // SQL Server versions the row on save; the in-memory database does not.
        await WithDbAsync(async db =>
        {
            (await db.KpiManagerReviews.SingleAsync(item => item.KpiPeriod.Year == 2025 && item.KpiPeriod.Month == 5))
                .RowVersion = [0, 0, 0, 0, 0, 0, 0, 1];
            await db.SaveChangesAsync();
            return true;
        });

        await LoginAsync("BGD");
        var second = await Client.PutAsJsonAsync("/api/kpi/periods/2025/5/review", ReviewBody(configuration, saleId, 40m));

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.KpiManagerReviews.Where(item => item.KpiPeriod.Year == 2025 && item.KpiPeriod.Month == 5)
            .Select(item => item.Score).SingleAsync())).Should().Be(90m);
    }

    [Fact]
    public async Task RoleChangeOrLeaving_KeepsTheMonthsPositionAndItStaysUsable()
    {
        var engineerId = await WithDbAsync(db => UserIdAsync(db, "MEP_ENGINEER"));
        await LoginAsync("SUPER_ADMIN");
        var configuration = await ConfigurationAsync();
        (await CalculateAsync(Client, 2025, 6, engineerId)).EnsureSuccessStatusCode();
        await WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == engineerId);
            user.RoleEntityId = await db.Roles.Where(item => item.Code == "PROCUREMENT").Select(item => item.Id).SingleAsync();
            await db.SaveChangesAsync();
            return true;
        });

        var recalculated = await ReadJsonAsync(await CalculateAsync(Client, 2025, 6, engineerId));
        recalculated.GetProperty("positionCode").GetString().Should().Be("DESIGN");
        recalculated.GetProperty("scores").EnumerateArray().Select(item => item.GetProperty("code").GetString())
            .Should().Contain("DESIGN_ON_TIME").And.NotContain("PROCUREMENT_COST");

        await WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(item => item.Id == engineerId)).IsActive = false;
            await db.SaveChangesAsync();
            return true;
        });
        await ExpectSavedAsync(await CalculateAsync(Client, 2025, 6, engineerId));
        var settings = (await ConfigurationAsync()).GetProperty("settings");
        (await Client.PutAsJsonAsync("/api/kpi/settings", SettingsBody(settings, requireData: false))).EnsureSuccessStatusCode();
        await ExpectSavedAsync(await CalculateAsync(Client, 2025, 6, engineerId));
        await LoginAsync("BGD");
        await ExpectSavedAsync(await Client.PutAsJsonAsync("/api/kpi/periods/2025/6/review", ReviewBody(configuration, engineerId, 75m)));
        await LoginAsync("SUPER_ADMIN");
        var users = await ReadJsonAsync(await Client.GetAsync("/api/kpi/eligible-users?year=2025&month=6"));
        users.EnumerateArray().Should().Contain(item => item.GetProperty("userId").GetInt32() == engineerId);
        var locked = await LockAsync(2025, 6, engineerId);
        await ExpectSavedAsync(locked);
        // Allowed by the administrator's setting: a month without data locks without a total.
        (await ReadJsonAsync(locked)).GetProperty("totalScore").ValueKind.Should().Be(JsonValueKind.Null);
        (await Client.PutAsJsonAsync("/api/kpi/settings",
            SettingsBody((await ConfigurationAsync()).GetProperty("settings"), requireData: true))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task CalculateAll_ScoresEveryoneAndTheDailyJobRecordsThisMonthsPositions()
    {
        var running = DateTime.UtcNow.AddDays(40);
        await LoginAsync("SALE");
        (await Client.PostAsync($"/api/kpi/periods/{running.Year}/{running.Month}/calculate-all", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("HR");
        var result = await ReadJsonAsync(await Client.PostAsync($"/api/kpi/periods/{running.Year}/{running.Month}/calculate-all", null));
        result.GetProperty("failed").GetArrayLength().Should().Be(0);
        var scored = await WithDbAsync(db => db.KpiPeriods.CountAsync(item =>
            item.Year == running.Year && item.Month == running.Month && item.ScoreSnapshots.Any()));
        scored.Should().Be(result.GetProperty("calculatedCount").GetInt32()).And.BeGreaterThan(5);

        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IKpiService>().RunDailyAsync();
        var today = DateTime.UtcNow.AddHours(7);
        var stored = await WithDbAsync(db => db.KpiPeriods.Where(item => item.Year == today.Year && item.Month == today.Month)
            .Select(item => item.KpiPositionId).ToListAsync());
        stored.Should().NotBeEmpty().And.NotContainNulls();
    }

    [Fact]
    public async Task EndedMonth_CalculatesAndListsOnlyPeopleWhoWorkedThatMonth()
    {
        var saleId = await WithDbAsync(db => UserIdAsync(db, "SALE"));
        await LoginAsync("SALE");
        (await CalculateAsync(Client, 2024, 2, saleId)).EnsureSuccessStatusCode();
        await LoginAsync("HR");

        // Only the salesperson has a period in February 2024: the daily job gives one to everyone at work.
        var result = await ReadJsonAsync(await Client.PostAsync("/api/kpi/periods/2024/2/calculate-all", null));
        result.GetProperty("calculatedCount").GetInt32().Should().Be(1);
        var readiness = await ReadJsonAsync(await Client.GetAsync("/api/kpi/periods/2024/2/lock-readiness"));
        readiness.GetProperty("rows").EnumerateArray().Select(item => item.GetProperty("userId").GetInt32())
            .Should().Equal(saleId);
    }

    /// <summary>A month of the salesperson with data, targets and a manager review.</summary>
    private async Task ScoredMonthAsync(JsonElement configuration, int year, int month, int saleId)
    {
        await WithDbAsync(async db =>
        {
            foreach (var definition in await db.KpiDefinitions.Where(item => item.KpiPosition!.Code == "SALES").ToListAsync())
                definition.TargetValue = 24m;
            var lead = new Lead
            {
                Name = "Công ty TNHH Cơ khí Tân Phát",
                SourceCode = "referral",
                OwnerUserId = saleId,
                Status = LeadStatus.Contacted,
                CreatedAt = new DateTime(year, month, 5, 2, 0, 0, DateTimeKind.Utc),
            };
            lead.Activities.Add(new LeadActivity
            {
                Type = LeadActivityType.Call,
                Content = "Hẹn khảo sát nhà xưởng",
                CreatedByUserId = saleId,
                CreatedAt = new DateTime(year, month, 5, 8, 0, 0, DateTimeKind.Utc),
            });
            db.Leads.Add(lead);
            await db.SaveChangesAsync();
            return true;
        });
        await ExpectSavedAsync(await CalculateAsync(Client, year, month, saleId));
        await LoginAsync("BGD");
        await ExpectSavedAsync(await Client.PutAsJsonAsync($"/api/kpi/periods/{year}/{month}/review", ReviewBody(configuration, saleId, 80m)));
        await LoginAsync("SUPER_ADMIN");
    }

    private Task<HttpResponseMessage> LockAsync(int year, int month, int userId) =>
        Client.PostAsJsonAsync($"/api/kpi/periods/{year}/{month}/lock", new { userId, note = "Chốt KPI tháng" });

    private async Task ExpectLockRefusedAsync(int year, int month, int userId, string code)
    {
        var response = await LockAsync(year, month, userId);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }

    private static async Task ExpectSavedAsync(HttpResponseMessage response) =>
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task<JsonElement> ConfigurationAsync() =>
        await ReadJsonAsync(await Client.GetAsync("/api/kpi/configuration"));

    private static Task<int> UserIdAsync(AppDbContext db, string role) => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role])
        .Select(user => user.Id)
        .SingleAsync();
}
