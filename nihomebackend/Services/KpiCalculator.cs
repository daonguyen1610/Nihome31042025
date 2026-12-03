using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Calculates one employee's monthly KPI snapshots from the source records <see cref="KpiMetrics"/> reads.
/// </summary>
public sealed class KpiCalculator(AppDbContext db)
{
    /// <summary>Evidence reason codes; the UI translates them as <c>kpi.reason.{code}</c>.</summary>
    public static class Reasons
    {
        public const string NoRecords = "NO_RECORDS";
        public const string TargetRequired = "TARGET_REQUIRED";
        public const string ZeroScoreValueRequired = "ZERO_SCORE_VALUE_REQUIRED";
        public const string SourceNotBuilt = "SOURCE_NOT_BUILT";
        public const string TenderCostZero = "TENDER_COST_ZERO";
        public const string BoqAllowanceMissing = "BOQ_ALLOWANCE_MISSING";
        public const string BoqBudgetZero = "BOQ_BUDGET_ZERO";
        public const string InvalidTimestamps = "INVALID_TIMESTAMPS";
    }

    public static async Task<KpiSettings> SettingsAsync(AppDbContext db, CancellationToken ct) =>
        await db.KpiSettings.AsNoTracking().OrderBy(item => item.Id).FirstOrDefaultAsync(ct)
            ?? throw new KpiOperationException(KpiErrorCodes.SettingsMissing,
                "Chưa có cài đặt KPI. Khởi động lại máy chủ để nạp cấu hình mặc định.");

    /// <summary>Recalculates every active indicator of the employee's position for an open month.</summary>
    public async Task<KpiPeriod> CalculateAsync(int year, int month, int userId, CancellationToken ct)
    {
        var member = await KpiPeriodRules.MemberAsync(db, year, month, userId, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.NoPosition,
                "Người này không có vị trí KPI trong tháng đã chọn.", "userId");
        var settings = await SettingsAsync(db, ct);
        var period = await KpiPeriodRules.GetOrCreatePeriodAsync(db, year, month, member, ct);
        if (period.Status == KpiPeriodStatus.Locked)
            throw new KpiOperationException(KpiErrorCodes.PeriodLocked, "Kỳ KPI đã khóa và không thể tính lại.");
        var definitions = await db.KpiDefinitions
            .Where(item => item.IsActive && item.KpiPositionId == member.Position.Id)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Code)
            .ToListAsync(ct);
        if (definitions.Count == 0)
            throw new KpiOperationException(KpiErrorCodes.NoIndicators,
                "Vị trí KPI chưa có chỉ số đang áp dụng.", "userId");

        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var excluded = (await db.KpiExclusions.AsNoTracking()
                .Where(item => item.KpiPeriodId == period.Id && item.Status == KpiAppealStatus.Approved)
                .Select(item => new { item.KpiDefinitionId, item.RecordType, item.RecordId }).ToListAsync(ct))
            .Select(item => (item.KpiDefinitionId, item.RecordType, item.RecordId)).ToHashSet();
        var snapshots = await db.KpiScoreSnapshots
            .Where(item => item.KpiPeriodId == period.Id && item.UserId == userId)
            .ToListAsync(ct);
        // An indicator turned off, or a position changed while the month runs, must not keep counting.
        var activeIds = definitions.Select(item => item.Id).ToHashSet();
        db.KpiScoreSnapshots.RemoveRange(snapshots.Where(item => !activeIds.Contains(item.KpiDefinitionId)));

        foreach (var definition in definitions)
        {
            var metric = KpiMetrics.All.GetValueOrDefault(definition.MetricCode);
            var source = metric?.Load is null
                ? null
                : await metric.Load(new KpiMetricContext(db, userId, definition.Id, period, settings, zone, ct));
            // Records an approved exclusion takes out of this indicator do not count.
            List<KpiRecord> left = [];
            if (source is not null)
                (source, left) = Exclude(source, excluded.Where(item => item.KpiDefinitionId == definition.Id)
                    .Select(item => (item.RecordType, item.RecordId)).ToHashSet());
            var measured = Measure(metric?.Aggregation ?? KpiAggregation.Sum, source);
            var (status, score, reason) = ScoreResult(definition, measured, settings);
            var snapshot = snapshots.SingleOrDefault(item => item.KpiDefinitionId == definition.Id);
            if (snapshot is null)
            {
                snapshot = new KpiScoreSnapshot { KpiPeriodId = period.Id, KpiDefinitionId = definition.Id, UserId = userId };
                db.KpiScoreSnapshots.Add(snapshot);
            }
            snapshot.DefinitionVersion = definition.Version;
            snapshot.DefinitionCode = definition.Code;
            snapshot.DefinitionNameKey = definition.NameKey;
            snapshot.SourceModule = definition.SourceModule;
            snapshot.MetricCode = definition.MetricCode;
            snapshot.DefinitionWeight = definition.Weight;
            snapshot.TargetValue = definition.TargetValue;
            snapshot.ZeroScoreValue = definition.ZeroScoreValue;
            snapshot.MinimumAcceptableScore = definition.MinimumAcceptableScore;
            snapshot.TargetDirection = definition.TargetDirection;
            snapshot.RawValue = measured.RawValue;
            snapshot.Numerator = measured.Numerator;
            snapshot.Denominator = measured.Denominator;
            snapshot.Score = score;
            snapshot.WeightedScore = score.HasValue ? Math.Round(score.Value * definition.Weight, 4) : null;
            snapshot.Status = status;
            snapshot.EvidenceJson = JsonSerializer.Serialize(new { ReasonCode = reason, Records = source?.Records ?? [], Excluded = left });
            snapshot.CalculatedAt = DateTime.UtcNow;
        }
        period.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return period;
    }

    internal sealed record Measurement(
        KpiScoreStatus Status, string? ReasonCode, decimal? RawValue = null, decimal? Numerator = null, decimal? Denominator = null);

    /// <summary>The source without the excluded records, and the records taken out.</summary>
    internal static (KpiSource Remaining, List<KpiRecord> Excluded) Exclude(KpiSource source, IReadOnlySet<(string Type, int Id)> keys)
    {
        var excluded = source.Records.Where(item => keys.Contains((item.Type, item.Id))).ToList();
        return excluded.Count == 0
            ? (source, excluded)
            : (source with { Records = source.Records.Except(excluded).ToList(), HadWork = true }, excluded);
    }

    internal static Measurement Measure(KpiAggregation aggregation, KpiSource? source)
    {
        if (source is null) return new(KpiScoreStatus.SourceUnavailable, Reasons.SourceNotBuilt);
        if ((source.ErrorCode ?? source.Records.FirstOrDefault(item => item.ErrorCode is not null)?.ErrorCode) is { } error)
            return new(KpiScoreStatus.DataError, error);
        if (source.Records.Count == 0 && (!source.HadWork || aggregation != KpiAggregation.Sum)) return new(KpiScoreStatus.MissingData, Reasons.NoRecords);
        var value = source.Records.Sum(item => item.Value);
        var basis = source.Records.Sum(item => item.Basis);
        return aggregation == KpiAggregation.Sum
            ? new(KpiScoreStatus.Available, null, value)
            : new(KpiScoreStatus.Available, null,
                Math.Round(value / basis * (aggregation == KpiAggregation.Rate ? 100m : 1m), 4), value, basis);
    }

    private static (KpiScoreStatus Status, decimal? Score, string? ReasonCode) ScoreResult(
        KpiDefinition definition, Measurement measured, KpiSettings settings)
    {
        if (measured.RawValue is not { } raw) return (measured.Status, null, measured.ReasonCode);
        if (definition.TargetValue is not { } target) return (KpiScoreStatus.MissingConfiguration, null, Reasons.TargetRequired);
        var score = KpiScoring.Score(definition.TargetDirection, raw, target, definition.ZeroScoreValue, settings.ScoreFloor, settings.ScoreCap);
        return score is null
            ? (KpiScoreStatus.MissingConfiguration, null, Reasons.ZeroScoreValueRequired)
            : (KpiScoreStatus.Available, score, null);
    }
}
