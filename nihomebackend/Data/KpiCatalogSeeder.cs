using System.Reflection;
using System.Text.Json;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

/// <summary>
/// Seeds the KPI catalogue of <c>Data/Seeds/kpi/defaults.json</c> in every environment: settings,
/// the 11 positions with their roles, their indicators and the manager criteria. Only rows missing
/// by code are added; whatever the administrator changed stays. Indicators an older Development
/// seed created without a position are attached to one once.
/// </summary>
public static class KpiCatalogSeeder
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    internal sealed record Catalog(
        SettingsSeed Settings,
        List<PositionSeed> Positions,
        List<CriterionSeed> ManagerCriteria,
        Dictionary<string, string> LegacyIndicators);

    internal sealed record SettingsSeed(
        int QuantitativeSharePercent, decimal ScoreFloor, decimal ScoreCap, int LockDayOfMonth, bool AutoCalculationEnabled,
        List<string> InternalRevisionReasonCodes, int PaymentRunCutoffDay, int PaymentRunPayDay,
        int PaymentRunCutoffHour);

    internal sealed record PositionSeed(
        string Code, int SortOrder, List<string> Roles, List<IndicatorSeed> Indicators);

    internal sealed record IndicatorSeed(
        string Code, string Metric, string SourceModule, decimal Weight, KpiTargetDirection Direction,
        decimal? Target = null);

    internal sealed record CriterionSeed(string Code, decimal Weight, int SortOrder);

    internal static Catalog Load()
    {
        var assembly = typeof(KpiCatalogSeeder).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".kpi.defaults.json", StringComparison.OrdinalIgnoreCase));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        var options = new JsonSerializerOptions(JsonOptions);
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        var catalog = JsonSerializer.Deserialize<Catalog>(stream, options)
            ?? throw new InvalidOperationException("KPI defaults are empty.");
        catalog.LegacyIndicators.Remove("_comment");
        return catalog;
    }

    public static void Seed(AppDbContext db) => Seed(db, Load());

    internal static void Seed(AppDbContext db, Catalog catalog)
    {
        var now = DateTime.UtcNow;
        if (!db.KpiSettings.Any())
        {
            db.KpiSettings.Add(new KpiSettings
            {
                QuantitativeSharePercent = catalog.Settings.QuantitativeSharePercent,
                ScoreFloor = catalog.Settings.ScoreFloor,
                ScoreCap = catalog.Settings.ScoreCap,
                LockDayOfMonth = catalog.Settings.LockDayOfMonth,
                AutoCalculationEnabled = catalog.Settings.AutoCalculationEnabled,
                InternalRevisionReasonCodes = string.Join(',', catalog.Settings.InternalRevisionReasonCodes),
                PaymentRunCutoffDay = catalog.Settings.PaymentRunCutoffDay,
                PaymentRunCutoffHour = catalog.Settings.PaymentRunCutoffHour,
                PaymentRunPayDay = catalog.Settings.PaymentRunPayDay,
                UpdatedAt = now,
            });
        }

        var positions = db.KpiPositions.ToDictionary(item => item.Code, StringComparer.OrdinalIgnoreCase);
        var mappedRoles = db.KpiPositionRoles.Select(item => item.RoleCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var seed in catalog.Positions.Where(seed => !positions.ContainsKey(seed.Code)))
        {
            var position = new KpiPosition
            {
                Code = seed.Code,
                NameKey = $"kpi.position.{seed.Code}",
                SortOrder = seed.SortOrder,
                IsActive = true,
                UpdatedAt = now,
            };
            // A role belongs to one position; a mapping the administrator made elsewhere wins.
            foreach (var role in seed.Roles.Where(mappedRoles.Add))
                position.Roles.Add(new KpiPositionRole { RoleCode = role });
            db.KpiPositions.Add(position);
            positions[seed.Code] = position;
        }

        var userId = db.Users.OrderBy(user => user.Id).Select(user => user.Id).FirstOrDefault();
        var definitions = db.KpiDefinitions.ToDictionary(item => item.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var positionSeed in catalog.Positions)
        {
            var position = positions[positionSeed.Code];
            var sortOrder = 0;
            foreach (var seed in positionSeed.Indicators)
            {
                sortOrder += 10;
                if (definitions.TryGetValue(seed.Code, out var existing))
                {
                    if (existing.KpiPositionId is not null || existing.KpiPosition is not null) continue;
                    // A row of the older Development seed: attach it, and take the new default
                    // weight and direction only if nobody has edited it (version 1).
                    existing.KpiPosition = position;
                    existing.SortOrder = sortOrder;
                    if (existing.Version == 1)
                    {
                        existing.Weight = seed.Weight;
                        existing.TargetDirection = seed.Direction;
                    }
                    continue;
                }
                var definition = new KpiDefinition
                {
                    Code = seed.Code,
                    KpiPosition = position,
                    SortOrder = sortOrder,
                    NameKey = $"kpi.definition.{seed.Code}",
                    SourceModule = seed.SourceModule,
                    TargetValue = seed.Target,
                    MetricCode = seed.Metric,
                    Weight = seed.Weight,
                    TargetDirection = seed.Direction,
                    IsActive = true,
                    EffectiveFrom = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    CreatedByUserId = userId,
                    UpdatedByUserId = userId,
                };
                db.KpiDefinitions.Add(definition);
                definitions[seed.Code] = definition;
            }
        }

        foreach (var (code, positionCode) in catalog.LegacyIndicators)
        {
            if (!definitions.TryGetValue(code, out var legacy) || legacy.KpiPositionId is not null || legacy.KpiPosition is not null ||
                !positions.TryGetValue(positionCode, out var position)) continue;
            legacy.KpiPosition = position;
            legacy.SortOrder = 1000;
            // Replaced by the PRD v2 indicators, unless the administrator has edited it (version above 1).
            if (legacy.Version == 1) legacy.IsActive = false;
        }

        var criteria = db.KpiManagerCriteria.Select(item => item.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var seed in catalog.ManagerCriteria.Where(seed => !criteria.Contains(seed.Code)))
        {
            db.KpiManagerCriteria.Add(new KpiManagerCriterion
            {
                Code = seed.Code,
                NameKey = $"kpi.criterion.{seed.Code}",
                Weight = seed.Weight,
                SortOrder = seed.SortOrder,
                IsActive = true,
                UpdatedAt = now,
            });
        }

        db.SaveChanges();

        // Periods scored before positions were stored keep the position of their own scores.
        var periods = db.KpiPeriods.Where(item => item.KpiPositionId == null && item.ScoreSnapshots.Any()).ToList();
        foreach (var period in periods)
            period.KpiPositionId = db.KpiScoreSnapshots.Where(item => item.KpiPeriodId == period.Id)
                .OrderBy(item => item.Id).Select(item => item.KpiDefinition.KpiPositionId).FirstOrDefault();
        if (periods.Count > 0) db.SaveChanges();
    }
}
