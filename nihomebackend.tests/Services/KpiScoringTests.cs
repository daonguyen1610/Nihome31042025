using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class KpiScoringTests
{
    [Fact]
    public void LockedPeriod_KeepsFrozenShareAndCountsOnlyAvailableScoresIncludingZero()
    {
        var period = new KpiPeriod
        {
            Status = KpiPeriodStatus.Locked,
            QuantitativeSharePercent = 100,
            ScoreSnapshots =
            [
                new() { Status = KpiScoreStatus.Available, DefinitionWeight = 1m, Score = 0m },
                new() { Status = KpiScoreStatus.Available, DefinitionWeight = 1m, Score = 80m },
                new() { Status = KpiScoreStatus.SourceUnavailable, DefinitionWeight = 2m },
                new() { Status = KpiScoreStatus.MissingData, DefinitionWeight = 2m },
            ],
        };

        var result = KpiPeriodRules.Evaluate(period, null, new KpiSettings { QuantitativeSharePercent = 60 });

        Assert.Equal(100, result.Share);
        Assert.Equal(40m, result.Quantitative);
        Assert.Equal(40m, result.Total);
    }

    [Theory]
    [InlineData("PmActualCostToBudgetRate")]
    [InlineData("VariationApprovedValueRate")]
    [InlineData("RecruitmentOnTimeRate")]
    [InlineData("AdminRequestHandlingDays")]
    public void PendingSources_DoNotContributeAnArtificialZero(string code)
    {
        var metric = KpiMetrics.All[code];
        Assert.Null(metric.Load);

        var result = KpiCalculator.Measure(metric.Aggregation, null);

        Assert.Equal(KpiScoreStatus.SourceUnavailable, result.Status);
        Assert.Equal(KpiCalculator.Reasons.SourceNotBuilt, result.ReasonCode);
        Assert.Null(result.RawValue);
    }

    [Theory]
    [InlineData(KpiAggregation.Rate)]
    [InlineData(KpiAggregation.Average)]
    public void EmptyPeriodAndMeasuredZero_HaveDifferentResults(KpiAggregation aggregation)
    {
        var empty = KpiCalculator.Measure(aggregation, new KpiSource([]));
        var zero = KpiCalculator.Measure(aggregation, new KpiSource([new KpiRecord("Request", 1, "R1", "Request", 0m)]));

        Assert.Equal(KpiScoreStatus.MissingData, empty.Status);
        Assert.Equal(KpiCalculator.Reasons.NoRecords, empty.ReasonCode);
        Assert.Null(empty.RawValue);
        Assert.Equal(KpiScoreStatus.Available, zero.Status);
        Assert.Null(zero.ReasonCode);
        Assert.Equal(0m, zero.RawValue);
    }

    [Theory]
    [InlineData(30, 30, 100)]
    [InlineData(15, 30, 50)]
    [InlineData(60, 30, 120)]
    [InlineData(0, 30, 0)]
    public void HigherIsBetter_ScoresRawAgainstTargetWithinFloorAndCap(decimal raw, decimal target, decimal expected)
    {
        var score = KpiScoring.Score(KpiTargetDirection.HigherIsBetter, raw, target, null, 0, 120);

        Assert.Equal(expected, score);
    }

    [Fact]
    public void HigherIsBetter_WithoutPositiveTarget_HasNoScore()
    {
        Assert.Null(KpiScoring.Score(KpiTargetDirection.HigherIsBetter, 5, 0, null, 0, 120));
    }

    [Theory]
    [InlineData(72, 100)]
    [InlineData(108, 50)]
    [InlineData(144, 0)]
    [InlineData(200, 0)]
    [InlineData(36, 120)]
    public void LowerIsBetter_DefaultZeroPointIsTwiceTheTarget(decimal raw, decimal expected)
    {
        var zero = KpiScoring.ZeroScoreValue(72, null);

        var score = KpiScoring.Score(KpiTargetDirection.LowerIsBetter, raw, 72, zero, 0, 120);

        Assert.Equal(144, zero);
        Assert.Equal(expected, score);
    }

    [Fact]
    public void LowerIsBetter_ZeroTargetNeedsAConfiguredZeroPoint()
    {
        Assert.Null(KpiScoring.ZeroScoreValue(0, null));
        Assert.Null(KpiScoring.Score(KpiTargetDirection.LowerIsBetter, 1, 0, null, 0, 120));

        var score = KpiScoring.Score(KpiTargetDirection.LowerIsBetter, 1, 0, 4, 0, 120);

        Assert.Equal(75, score);
    }

    [Fact]
    public void Score_UsesTheConfiguredFloor()
    {
        var score = KpiScoring.Score(KpiTargetDirection.HigherIsBetter, 1, 100, null, 20, 120);

        Assert.Equal(20, score);
    }

    [Fact]
    public void WeightedMean_RedistributesTheWeightOfMissingIndicators()
    {
        // 40% scored 100 and 30% scored 50; the 30% without data is left out.
        var mean = KpiScoring.WeightedMean([(0.4m, 100m), (0.3m, 50m)]);

        Assert.Equal(78.57m, mean);
        Assert.Null(KpiScoring.WeightedMean([]));
    }

    [Theory]
    [InlineData(70, 80d, 90d, 83d)]
    [InlineData(100, 80d, null, 80d)]
    [InlineData(0, null, 90d, 90d)]
    public void Total_CombinesQuantitativeAndManagerParts(int share, double? quantitative, double? manager, double expected)
    {
        var total = KpiScoring.Total(share, (decimal?)quantitative, (decimal?)manager);

        Assert.Equal((decimal)expected, total);
    }

    [Fact]
    public void Total_IsMissingWhileANeededPartIsMissing()
    {
        Assert.Null(KpiScoring.Total(70, 80, null));
        Assert.Null(KpiScoring.Total(70, null, 90));
    }
}
