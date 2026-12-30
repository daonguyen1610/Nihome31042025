using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

public class KpiSeederTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void Catalog_HasElevenPositionsWithBalancedWeightsAndNoTargets()
    {
        KpiCatalogSeeder.Seed(_db);

        var positions = _db.KpiPositions.Include(item => item.Roles).Include(item => item.Definitions).ToList();
        Assert.Equal(11, positions.Count);
        Assert.All(positions, position =>
        {
            Assert.Equal(3, position.Definitions.Count);
            Assert.Equal(1m, position.Definitions.Sum(item => item.Weight));
            Assert.Null(position.QuantitativeSharePercent);
        });
        var targets = _db.KpiDefinitions.Where(item => item.TargetValue != null).ToList();
        Assert.Equal(14, targets.Count);
        Assert.All(targets, item => Assert.Equal(item.Code == "SITE_PROGRESS" ? 5m : 100m, item.TargetValue));
        Assert.Equal([0.4m, 0.4m, 0.2m],
            positions.Single(item => item.Code == "SALES").Definitions.OrderBy(item => item.SortOrder).Select(item => item.Weight));
        Assert.Equal(["ARCHITECT", "MEP_ENGINEER", "STRUCT_ENGINEER"],
            positions.Single(item => item.Code == "DESIGN").Roles.Select(item => item.RoleCode).OrderBy(code => code));
        Assert.DoesNotContain(_db.KpiPositionRoles, item => item.RoleCode is "DESIGN_MANAGER" or "WAREHOUSE" or "DEPT_HEAD");
        Assert.Equal(5, _db.KpiManagerCriteria.Count());
        Assert.Equal(1m, _db.KpiManagerCriteria.Sum(item => item.Weight));
        var settings = _db.KpiSettings.Single();
        Assert.Equal(70, settings.QuantitativeSharePercent);
        Assert.Equal(120m, settings.ScoreCap);
        Assert.Equal(5, settings.LockDayOfMonth);
        Assert.False(settings.AutoCalculationEnabled);
    }

    [Fact]
    public void Reseeding_KeepsWhatTheAdministratorChanged()
    {
        KpiCatalogSeeder.Seed(_db);
        var settings = _db.KpiSettings.Single();
        settings.QuantitativeSharePercent = 60;
        var sales = _db.KpiPositions.Include(item => item.Roles).Single(item => item.Code == "SALES");
        sales.QuantitativeSharePercent = 80;
        sales.IsActive = false;
        // The administrator moves SALE to the tendering position.
        _db.KpiPositionRoles.Remove(sales.Roles.Single());
        _db.KpiPositionRoles.Add(new KpiPositionRole
        {
            KpiPositionId = _db.KpiPositions.Single(item => item.Code == "TENDERING").Id,
            RoleCode = "SALE",
        });
        var revenue = _db.KpiDefinitions.Single(item => item.Code == "SALES_REVENUE");
        revenue.TargetValue = 2_500_000_000m;
        revenue.Weight = 0.5m;
        revenue.IsActive = false;
        revenue.Version = 2;
        var criterion = _db.KpiManagerCriteria.Single(item => item.Code == "ATTITUDE");
        criterion.Weight = 0.1m;
        _db.SaveChanges();

        KpiCatalogSeeder.Seed(_db);

        Assert.Equal(60, _db.KpiSettings.Single().QuantitativeSharePercent);
        var reloaded = _db.KpiPositions.Include(item => item.Roles).Single(item => item.Code == "SALES");
        Assert.Equal(80, reloaded.QuantitativeSharePercent);
        Assert.False(reloaded.IsActive);
        Assert.Empty(reloaded.Roles);
        Assert.Equal("TENDERING", _db.KpiPositionRoles.Include(item => item.KpiPosition)
            .Single(item => item.RoleCode == "SALE").KpiPosition.Code);
        var reloadedRevenue = _db.KpiDefinitions.Single(item => item.Code == "SALES_REVENUE");
        Assert.Equal(2_500_000_000m, reloadedRevenue.TargetValue);
        Assert.Equal(0.5m, reloadedRevenue.Weight);
        Assert.False(reloadedRevenue.IsActive);
        Assert.Equal(0.1m, _db.KpiManagerCriteria.Single(item => item.Code == "ATTITUDE").Weight);
        Assert.Equal(33, _db.KpiDefinitions.Count());
        Assert.Single(_db.KpiSettings);
    }

    [Fact]
    public void Seeding_AttachesIndicatorsOfTheOlderDevelopmentSeed()
    {
        _db.KpiDefinitions.AddRange(
            LegacyDefinition("SALES_CONVERSION", "SalesLeadConversionRate", 0.25m, version: 1),
            LegacyDefinition("PROCUREMENT_COST", "ProcurementCostOptimization", 0.35m, version: 3),
            LegacyDefinition("SITE_HSE", "HseViolationCount", 0.2m, version: 1));
        _db.SaveChanges();

        KpiCatalogSeeder.Seed(_db);

        var definitions = _db.KpiDefinitions.Include(item => item.KpiPosition).ToDictionary(item => item.Code);
        Assert.Equal("SALES", definitions["SALES_CONVERSION"].KpiPosition!.Code);
        Assert.Equal(0.4m, definitions["SALES_CONVERSION"].Weight);
        // An edited row keeps its weight; only its position is filled in.
        Assert.Equal("PROCUREMENT", definitions["PROCUREMENT_COST"].KpiPosition!.Code);
        Assert.Equal(0.35m, definitions["PROCUREMENT_COST"].Weight);
        Assert.Equal("SITE_COMMANDER", definitions["SITE_HSE"].KpiPosition!.Code);
        Assert.False(definitions["SITE_HSE"].IsActive);
        Assert.Equal(34, definitions.Count);
    }

    [Fact]
    public void DevelopmentSamples_FillOnlyEmptyTargetsAndRunOnce()
    {
        DbSeeder.Seed(_db);
        var revenue = _db.KpiDefinitions.Single(item => item.Code == "SALES_REVENUE");
        revenue.TargetValue = 2_000_000_000m;
        revenue.Version = 2;
        _db.SaveChanges();

        KpiSampleSeeder.Seed(_db);
        var periods = _db.KpiPeriods.Count();
        var reviews = _db.KpiManagerReviews.Count();
        KpiSampleSeeder.Seed(_db);

        Assert.Equal(2_000_000_000m, _db.KpiDefinitions.Single(item => item.Code == "SALES_REVENUE").TargetValue);
        Assert.Equal(72m, _db.KpiDefinitions.Single(item => item.Code == "PROCUREMENT_ON_TIME").TargetValue);
        Assert.Equal(3m, _db.KpiDefinitions.Single(item => item.Code == "DESIGN_SITE_ERRORS").ZeroScoreValue);
        Assert.True(periods > 0);
        Assert.True(reviews > 0);
        Assert.Equal(periods, _db.KpiPeriods.Count());
        Assert.Equal(reviews, _db.KpiManagerReviews.Count());
        Assert.Equal(6, _db.Leads.Count(item => item.Note != null && item.Note.StartsWith("[KPI_SAMPLE]")));
        var months = _db.KpiPeriods.Select(item => new { item.Year, item.Month }).Distinct().ToList();
        Assert.Equal(2, months.Count);
        // The latest month stays open so HCNS sees what still blocks the lock.
        var latest = months.OrderBy(item => item.Year).ThenBy(item => item.Month).Last();
        Assert.All(_db.KpiPeriods.Where(item => item.Year == latest.Year && item.Month == latest.Month),
            period => Assert.Equal(KpiPeriodStatus.Open, period.Status));
    }

    private static KpiDefinition LegacyDefinition(string code, string metric, decimal weight, int version) => new()
    {
        Code = code,
        NameKey = $"kpi.definition.{code}",
        SourceModule = "M1",
        MetricCode = metric,
        Weight = weight,
        Version = version,
        IsActive = true,
    };
}
