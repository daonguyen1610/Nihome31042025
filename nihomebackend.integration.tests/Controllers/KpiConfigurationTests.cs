using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using static NihomeBackend.IntegrationTests.Infrastructure.KpiTestRequests;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// KPI configuration edited by the administrator, manager review by the right person, and the
/// month-end lock of HCNS, each with the seeded role actors.
/// </summary>
public class KpiConfigurationTests : IntegrationTestBase
{
    public KpiConfigurationTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Configuration_RejectsInvalidValuesWithCodesAndSavesNothing()
    {
        await LoginAsync("SUPER_ADMIN");
        var configuration = await ConfigurationAsync();
        var settings = configuration.GetProperty("settings");

        await ExpectCodeAsync(await Client.PutAsJsonAsync("/api/kpi/settings", SettingsBody(settings, share: 101)), "KPI_SHARE_INVALID");
        // A blank box is refused on its own field, not saved as 0.
        await ExpectCodeAsync(await Client.PutAsJsonAsync("/api/kpi/settings", SettingsBody(settings, clearShare: true)),
            "KPI_SHARE_INVALID", "quantitativeSharePercent");
        await ExpectCodeAsync(await Client.PutAsJsonAsync("/api/kpi/settings", new
        {
            quantitativeSharePercent = 70,
            scoreFloor = 0m,
            scoreCap = 90m,
            lockDayOfMonth = 5,
            autoCalculationEnabled = false,
            rowVersion = settings.GetProperty("rowVersion").GetString(),
        }), "KPI_CAP_INVALID");
        await ExpectCodeAsync(await Client.PutAsJsonAsync("/api/kpi/settings", new
        {
            quantitativeSharePercent = 70,
            scoreFloor = 0m,
            scoreCap = 120m,
            lockDayOfMonth = 31,
            autoCalculationEnabled = false,
            rowVersion = settings.GetProperty("rowVersion").GetString(),
        }), "KPI_LOCK_DAY_INVALID");

        var design = Position(configuration, "DESIGN");
        var designUrl = $"/api/kpi/positions/{design.GetProperty("id").GetInt32()}";
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            new Dictionary<string, IndicatorChange> { ["DESIGN_SITE_ERRORS"] = new(Target: 0m) })), "KPI_ZERO_SCORE_VALUE_REQUIRED",
            "indicators[DESIGN_SITE_ERRORS].zeroScoreValue");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            new Dictionary<string, IndicatorChange> { ["DESIGN_SITE_ERRORS"] = new(Target: 2m, ZeroScoreValue: 1m) })), "KPI_ZERO_SCORE_VALUE_INVALID");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            new Dictionary<string, IndicatorChange> { ["DESIGN_ON_TIME"] = new(Target: 0m) })), "KPI_TARGET_INVALID",
            "indicators[DESIGN_ON_TIME].targetValue");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            new Dictionary<string, IndicatorChange> { ["DESIGN_ON_TIME"] = new(ClearWeight: true) })), "KPI_WEIGHT_INVALID",
            "indicators[DESIGN_ON_TIME].weight");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            new Dictionary<string, IndicatorChange> { ["DESIGN_ON_TIME"] = new(Threshold: 120m) })), "KPI_THRESHOLD_INVALID",
            "indicators[DESIGN_ON_TIME].minimumAcceptableScore");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            new Dictionary<string, IndicatorChange> { ["DESIGN_ON_TIME"] = new(IsActive: false) })), "KPI_WEIGHT_TOTAL_INVALID");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design, share: 150)), "KPI_SHARE_INVALID");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            roleCodes: ["ARCHITECT", "SALE"])), "KPI_ROLE_MAPPED_ELSEWHERE");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            roleCodes: ["ARCHITECT", "NOT_A_ROLE"])), "KPI_ROLE_UNKNOWN");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, PositionBody(design,
            evaluatorRoleCode: "NOT_A_ROLE")), "KPI_EVALUATOR_ROLE_INVALID");
        var otherIndicator = Indicator(Position(configuration, "SALES"), "SALES_REVENUE");
        await ExpectCodeAsync(await Client.PutAsJsonAsync(designUrl, new
        {
            isActive = true,
            evaluatorRoleCode = "DEPT_HEAD",
            roleCodes = new[] { "ARCHITECT" },
            indicators = new[]
            {
                new { id = otherIndicator.GetProperty("id").GetInt32(), weight = 0.4m, targetValue = (decimal?)null, targetDirection = "HigherIsBetter", isActive = true },
            },
            rowVersion = design.GetProperty("rowVersion").GetString(),
        }), "KPI_INDICATOR_UNKNOWN");

        var criteria = configuration.GetProperty("criteria").EnumerateArray().ToList();
        await ExpectCodeAsync(await Client.PutAsJsonAsync("/api/kpi/manager-criteria", new
        {
            criteria = criteria.Select((item, index) => new
            {
                id = item.GetProperty("id").GetInt32(),
                weight = index == 0 ? 0.1m : item.GetProperty("weight").GetDecimal(),
                isActive = true,
                rowVersion = item.GetProperty("rowVersion").GetString(),
            }),
        }), "KPI_CRITERIA_WEIGHT_TOTAL_INVALID");

        var unchanged = await ConfigurationAsync();
        unchanged.GetProperty("settings").GetProperty("quantitativeSharePercent").GetInt32().Should().Be(70);
        Indicator(Position(unchanged, "DESIGN"), "DESIGN_SITE_ERRORS").GetProperty("targetValue").ValueKind
            .Should().Be(JsonValueKind.Null);
        Position(unchanged, "DESIGN").GetProperty("roleCodes").GetArrayLength().Should().Be(3);
        unchanged.GetProperty("criteria").EnumerateArray().Sum(item => item.GetProperty("weight").GetDecimal()).Should().Be(1m);

        // A valid change saves, and the lower-is-better zero point stays as entered.
        var saved = await Client.PutAsJsonAsync(designUrl, PositionBody(design, new Dictionary<string, IndicatorChange>
        {
            ["DESIGN_SITE_ERRORS"] = new(Target: 0m, ZeroScoreValue: 3m),
        }));
        saved.EnsureSuccessStatusCode();
        var savedErrors = Indicator(await ReadJsonAsync(saved), "DESIGN_SITE_ERRORS");
        savedErrors.GetProperty("targetValue").GetDecimal().Should().Be(0m);
        savedErrors.GetProperty("zeroScoreValue").GetDecimal().Should().Be(3m);
        savedErrors.GetProperty("version").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Permissions_LimitConfigurationReviewAndLockToTheirRoles()
    {
        var (saleUserId, architectUserId, crmHeadUserId) = await WithDbAsync(async db => (
            await UserIdAsync(db, "SALE"), await UserIdAsync(db, "ARCHITECT"), await UserIdAsync(db, "DEPT_HEAD:CRM")));
        await LoginAsync("SUPER_ADMIN");
        var configuration = await ConfigurationAsync();

        await LoginAsync("SALE");
        (await Client.GetAsync("/api/kpi/configuration")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PutAsJsonAsync("/api/kpi/settings", SettingsBody(configuration.GetProperty("settings"))))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PutAsJsonAsync("/api/kpi/periods/2026/3/review", ReviewBody(configuration, architectUserId, 80m)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync("/api/kpi/periods/2026/3/lock-readiness")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"/api/kpi/dashboard?year=2026&month=3&userId={architectUserId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var ownOnly = await ReadJsonAsync(await Client.GetAsync("/api/kpi/eligible-users"));
        ownOnly.EnumerateArray().Select(item => item.GetProperty("userId").GetInt32()).Should().Equal(saleUserId);

        await LoginAsync("DEPT_HEAD:CRM");
        (await Client.GetAsync("/api/kpi/configuration")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PostAsJsonAsync("/api/kpi/periods/2026/3/lock-all", new { note = "Chốt KPI tháng 3" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        // Another department's employee, and oneself, are out of reach.
        var otherDepartment = await Client.PutAsJsonAsync("/api/kpi/periods/2026/3/review",
            ReviewBody(configuration, architectUserId, 80m));
        otherDepartment.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(otherDepartment)).GetProperty("code").GetString().Should().Be("KPI_REVIEW_NOT_ALLOWED");
        var self = await Client.PutAsJsonAsync("/api/kpi/periods/2026/3/review",
            ReviewBody(configuration, crmHeadUserId, 80m));
        self.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(self)).GetProperty("code").GetString().Should().Be("KPI_REVIEW_SELF");
        var partial = await Client.PutAsJsonAsync("/api/kpi/periods/2026/3/review", new
        {
            userId = saleUserId,
            scores = new[] { new { code = "COMPLETION", score = 80m } },
        });
        (await ReadJsonAsync(partial)).GetProperty("code").GetString().Should().Be("KPI_REVIEW_CRITERIA_MISMATCH");
        var outOfRange = await Client.PutAsJsonAsync("/api/kpi/periods/2026/3/review", ReviewBody(configuration, saleUserId, 120m));
        (await ReadJsonAsync(outOfRange)).GetProperty("code").GetString().Should().Be("KPI_REVIEW_SCORE_INVALID");
        var ownDepartment = await Client.PutAsJsonAsync("/api/kpi/periods/2026/3/review", ReviewBody(configuration, saleUserId, 85m));
        ownDepartment.EnsureSuccessStatusCode();
        (await ReadJsonAsync(ownDepartment)).GetProperty("managerScore").GetDecimal().Should().Be(85m);

        // A head without "view all" lists only the people they may review, plus themselves.
        await LoginAsync("DEPT_HEAD:DESIGN");
        var reviewable = await ReadJsonAsync(await Client.GetAsync("/api/kpi/eligible-users"));
        reviewable.EnumerateArray().Select(item => item.GetProperty("userId").GetInt32())
            .Should().Contain(architectUserId).And.NotContain(saleUserId);

        // The board reviews anyone.
        await LoginAsync("BGD");
        var board = await Client.PutAsJsonAsync("/api/kpi/periods/2026/3/review", ReviewBody(configuration, architectUserId, 90m));
        board.EnsureSuccessStatusCode();
        var boardBody = await ReadJsonAsync(board);
        boardBody.GetProperty("managerReview").GetProperty("reviewerUserId").GetInt32().Should().NotBe(crmHeadUserId);
        boardBody.GetProperty("managerScore").GetDecimal().Should().Be(90m);
    }

    [Fact]
    public async Task RoleMappingAndShareOverride_TakeEffectWithoutDeploy()
    {
        var warehouseUserId = await WithDbAsync(db => UserIdAsync(db, "WAREHOUSE"));
        await LoginAsync("SUPER_ADMIN");
        using var unmapped = await CalculateAsync(Client, 2026, 5, warehouseUserId);
        await ExpectCodeAsync(unmapped, "KPI_NO_POSITION");

        var procurement = Position(await ConfigurationAsync(), "PROCUREMENT");
        var mapped = await Client.PutAsJsonAsync($"/api/kpi/positions/{procurement.GetProperty("id").GetInt32()}",
            PositionBody(procurement, roleCodes: ["PROCUREMENT", "WAREHOUSE"], share: 100));
        mapped.EnsureSuccessStatusCode();

        using var calculated = await CalculateAsync(Client, 2026, 5, warehouseUserId);
        calculated.EnsureSuccessStatusCode();
        var dashboard = await ReadJsonAsync(calculated);
        dashboard.GetProperty("positionCode").GetString().Should().Be("PROCUREMENT");
        dashboard.GetProperty("quantitativeSharePercent").GetInt32().Should().Be(100);
        dashboard.GetProperty("scores").EnumerateArray().Select(item => item.GetProperty("code").GetString())
            .Should().BeEquivalentTo("PROCUREMENT_COST", "PROCUREMENT_ON_TIME", "PROCUREMENT_VENDOR_RATING");
        // With the whole score quantitative, no manager review is needed.
        dashboard.GetProperty("lockBlockers").EnumerateArray().Select(item => item.GetString())
            .Should().NotContain("KPI_LOCK_REVIEW_MISSING");

        var restored = await Client.PutAsJsonAsync($"/api/kpi/positions/{procurement.GetProperty("id").GetInt32()}",
            PositionBody(await ReadJsonAsync(mapped), roleCodes: ["PROCUREMENT"], clearShare: true));
        restored.EnsureSuccessStatusCode();
        using var unmappedAgain = await CalculateAsync(Client, 2026, 6, warehouseUserId);
        await ExpectCodeAsync(unmappedAgain, "KPI_NO_POSITION");
    }

    [Fact]
    public async Task LockAll_LocksReadyMonthsFreezesTheShareAndListsBlockers()
    {
        var (saleUserId, architectUserId) = await WithDbAsync(async db =>
        {
            var sale = await UserIdAsync(db, "SALE");
            var architect = await UserIdAsync(db, "ARCHITECT");
            var targets = new Dictionary<string, decimal>
            {
                ["SALES_CONVERSION"] = 50m,
                ["SALES_REVENUE"] = 1_000_000_000m,
                ["SALES_FIRST_RESPONSE"] = 24m,
            };
            foreach (var definition in await db.KpiDefinitions.Where(item => targets.Keys.Contains(item.Code)).ToListAsync())
                definition.TargetValue = targets[definition.Code];
            var converted = new Lead
            {
                Name = "Công ty TNHH Bao bì Minh Phát",
                SourceCode = "referral",
                OwnerUserId = sale,
                Status = LeadStatus.Converted,
                CreatedAt = new DateTime(2026, 4, 2, 2, 0, 0, DateTimeKind.Utc),
                ConvertedAt = new DateTime(2026, 4, 10, 2, 0, 0, DateTimeKind.Utc),
            };
            var open = new Lead
            {
                Name = "Công ty CP Thực phẩm Sao Việt",
                SourceCode = "referral",
                OwnerUserId = sale,
                Status = LeadStatus.Contacted,
                CreatedAt = new DateTime(2026, 4, 3, 2, 0, 0, DateTimeKind.Utc),
            };
            db.Leads.AddRange(converted, open);
            await db.SaveChangesAsync();
            db.LeadActivities.AddRange(
                new LeadActivity { LeadId = converted.Id, Type = LeadActivityType.Call, Content = "Hẹn khảo sát nhà xưởng", CreatedByUserId = sale, CreatedAt = converted.CreatedAt.AddHours(4) },
                new LeadActivity { LeadId = open.Id, Type = LeadActivityType.Email, Content = "Gửi hồ sơ năng lực", CreatedByUserId = sale, CreatedAt = open.CreatedAt.AddHours(8) });
            await db.SaveChangesAsync();
            return (sale, architect);
        });
        await LoginAsync("SUPER_ADMIN");
        var configuration = await ConfigurationAsync();
        (await CalculateAsync(Client, 2026, 4, saleUserId)).EnsureSuccessStatusCode();
        (await CalculateAsync(Client, 2026, 4, architectUserId)).EnsureSuccessStatusCode();
        await LoginAsync("DEPT_HEAD:CRM");
        (await Client.PutAsJsonAsync("/api/kpi/periods/2026/4/review", ReviewBody(configuration, saleUserId, 80m)))
            .EnsureSuccessStatusCode();

        await LoginAsync("HR");
        var readiness = await ReadJsonAsync(await Client.GetAsync("/api/kpi/periods/2026/4/lock-readiness"));
        readiness.GetProperty("lockDeadline").GetString().Should().Be("2026-05-05");
        var rows = readiness.GetProperty("rows").EnumerateArray().ToList();
        rows.Single(item => item.GetProperty("userId").GetInt32() == saleUserId)
            .GetProperty("status").GetString().Should().Be("Ready");
        var architectRow = rows.Single(item => item.GetProperty("userId").GetInt32() == architectUserId);
        architectRow.GetProperty("status").GetString().Should().Be("Blocked");
        architectRow.GetProperty("blockers").EnumerateArray().Select(item => item.GetString())
            .Should().Contain("KPI_LOCK_REVIEW_MISSING");
        // People without a period that month were not at work then and are not listed.
        rows.Should().NotContain(item => item.GetProperty("blockers").EnumerateArray()
            .Any(code => code.GetString() == "KPI_NOT_CALCULATED"));

        var lockAll = await Client.PostAsJsonAsync("/api/kpi/periods/2026/4/lock-all", new { note = "Chốt KPI tháng 4/2026" });
        lockAll.EnsureSuccessStatusCode();
        var result = await ReadJsonAsync(lockAll);
        result.GetProperty("lockedCount").GetInt32().Should().Be(1);
        result.GetProperty("blocked").EnumerateArray().Should().Contain(item =>
            item.GetProperty("userId").GetInt32() == architectUserId);
        var period = await WithDbAsync(db => db.KpiPeriods.AsNoTracking()
            .SingleAsync(item => item.Year == 2026 && item.Month == 4 && item.UserId == saleUserId));
        period.Status.Should().Be(KpiPeriodStatus.Locked);
        period.QuantitativeSharePercent.Should().Be(70);
        period.LockNote.Should().Be("Chốt KPI tháng 4/2026");

        var again = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/kpi/periods/2026/4/lock-all",
            new { note = "Chốt lại KPI tháng 4/2026" }));
        again.GetProperty("lockedCount").GetInt32().Should().Be(0);
        again.GetProperty("alreadyLockedCount").GetInt32().Should().Be(1);

        // A locked month refuses a later review.
        await LoginAsync("DEPT_HEAD:CRM");
        await ExpectCodeAsync(await Client.PutAsJsonAsync("/api/kpi/periods/2026/4/review",
            ReviewBody(configuration, saleUserId, 60m)), "KPI_PERIOD_LOCKED");
    }

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task<JsonElement> ConfigurationAsync()
    {
        var response = await Client.GetAsync("/api/kpi/configuration");
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }

    private static async Task ExpectCodeAsync(HttpResponseMessage response, string code, string? field = null)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(response);
        body.TryGetProperty("code", out var actual).Should().BeTrue(body.ToString());
        actual.GetString().Should().Be(code);
        if (field is not null) body.GetProperty("field").GetString().Should().Be(field);
    }

    private static Task<int> UserIdAsync(NihomeBackend.Data.AppDbContext db, string role) => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role])
        .Select(user => user.Id)
        .SingleAsync();
}
