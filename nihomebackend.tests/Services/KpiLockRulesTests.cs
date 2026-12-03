using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>What blocks locking a month that has ended, and how exclusions change a measured value.</summary>
public class KpiLockRulesTests
{
    private static readonly DateTime Calculated = DateTime.UtcNow.AddDays(-1);

    [Fact]
    public void PendingExclusion_BlocksTheLockLikeAnOpenComplaint()
    {
        var period = EndedPeriod();
        period.Exclusions.Add(new KpiExclusion { Status = KpiAppealStatus.Open, RequestedAt = Calculated });

        var result = KpiPeriodRules.Evaluate(period, null, Settings());

        Assert.Contains(KpiErrorCodes.LockExclusionPending, result.Blockers);
    }

    [Fact]
    public void ExclusionDecidedAfterTheLastCalculation_AsksForARecalculation()
    {
        var period = EndedPeriod();
        period.Exclusions.Add(new KpiExclusion { Status = KpiAppealStatus.Approved, DecidedAt = Calculated.AddMinutes(5) });

        var result = KpiPeriodRules.Evaluate(period, null, Settings());

        Assert.Contains(KpiErrorCodes.LockRecalculate, result.Blockers);
    }

    [Fact]
    public void SettingsThatDoNotChangeScores_DoNotAskForARecalculation()
    {
        var settings = Settings();
        // Complaint days or the nightly switch changed after the calculation.
        settings.UpdatedAt = Calculated.AddHours(1);

        var result = KpiPeriodRules.Evaluate(EndedPeriod(), null, settings);

        Assert.DoesNotContain(KpiErrorCodes.LockRecalculate, result.Blockers);
        settings.ScoringUpdatedAt = Calculated.AddHours(1);
        Assert.Contains(KpiErrorCodes.LockRecalculate, KpiPeriodRules.Evaluate(EndedPeriod(), null, settings).Blockers);
    }

    [Fact]
    public void ExcludingTheRecordWithBadTimestamps_ClearsTheDataError()
    {
        var good = new KpiRecord("PaymentRequest", 1, "PR-01", "Thép Hòa Phát", 24);
        var bad = new KpiRecord("PaymentRequest", 2, "PR-02", "Bê tông Lê Phan", -5) { ErrorCode = KpiCalculator.Reasons.InvalidTimestamps };
        var source = new KpiSource([good, bad]);

        Assert.Equal(KpiScoreStatus.DataError, KpiCalculator.Measure(KpiAggregation.Average, source).Status);
        var (remaining, excluded) = KpiCalculator.Exclude(source, new HashSet<(string, int)> { (bad.Type, bad.Id) });

        Assert.Equal(new[] { bad }, excluded);
        var measured = KpiCalculator.Measure(KpiAggregation.Average, remaining);
        Assert.Equal(KpiScoreStatus.Available, measured.Status);
        Assert.Equal(24m, measured.RawValue);
    }

    private static KpiPeriod EndedPeriod() => new()
    {
        Year = 2026,
        Month = 10,
        PeriodEndUtc = DateTime.UtcNow.AddDays(-20),
        ScoreSnapshots =
        [
            new KpiScoreSnapshot { Status = KpiScoreStatus.Available, Score = 90, DefinitionWeight = 1, CalculatedAt = Calculated },
        ],
        ManagerReview = new KpiManagerReview { Score = 80 },
    };

    private static KpiSettings Settings() => new()
    {
        QuantitativeSharePercent = 70,
        ScoreCap = 120,
        UpdatedAt = Calculated.AddDays(-3),
        ScoringUpdatedAt = Calculated.AddDays(-3),
    };
}
