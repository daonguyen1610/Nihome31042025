using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class BoqComparisonMathTests
{
    private static readonly DateTime August = new(2026, 8, 1);

    private static BoqComparisonBoqLine Line(string code, decimal quantity, decimal? price = null, string unit = "m3",
        int order = 0) => new(code, code, unit, quantity, price, order);

    private static BoqComparisonChange Change(string code, decimal delta, bool counted, decimal price = 0m) =>
        new(code, code, "m3", delta, price, counted);

    private static BoqComparisonWork Work(string code, decimal quantity, decimal waiting = 0m, string unit = "m3",
        int batch = 1, int month = 8, int day = 31) =>
        new(batch, $"QS-{batch}", new DateTime(2026, month, day), code, code, unit, quantity, waiting, 0m);

    private static IReadOnlyList<BoqComparisonRow> Rows(IReadOnlyList<BoqComparisonBoqLine> boq,
        IReadOnlyList<BoqComparisonWork> work, params BoqComparisonChange[] changes) =>
        BoqComparisonMath.Rows(boq, changes, work, August, August.AddMonths(1));

    [Fact]
    public void PlanIsCumulativeAndTheVarianceUsesOnlyPlannedRows()
    {
        var rows = BoqComparisonMath.Rows([Line("A", 1000m, 1), Line("B", 1000m, 1)], [],
            [Work("A", 500), Work("B", 1000)], August, August.AddMonths(1),
            [new(" a ", "M3", August.AddMonths(-1), 200), new("A", "m3", August, 400),
                new("A", "m3", August.AddMonths(1), 300), new("GONE", "m3", August, 500)]);
        Assert.Equal(["A", "B"], rows.Select(x => x.ItemCode));
        Assert.Equal(400m, rows[0].PlanInMonth);
        Assert.Equal(600m, rows[0].PlanToDate);
        Assert.Equal(900m, rows[0].PlanTotal);
        Assert.Equal(60m, BoqComparisonMath.PlanPercent(rows));
        Assert.Equal(50m, BoqComparisonMath.PlannedDonePercent(rows));
        Assert.Equal(-10m, rows[0].Percent - rows[0].PlanPercent);
        Assert.Equal(75m, BoqComparisonMath.Percent(rows));
    }

    [Fact]
    public void PlannedTotalsCapOverrunsAndExcludeAnUnpricedLineWhenOnlyAnUnplannedLineHasAPrice()
    {
        var rows = BoqComparisonMath.Rows([Line("A", 10)], [], [Work("A", 11)], August, null,
            [new("A", "m3", August, 12)]);
        Assert.Equal(120m, rows[0].PlanPercent);
        Assert.Equal(100m, BoqComparisonMath.PlanPercent(rows));
        Assert.Equal(100m, BoqComparisonMath.PlannedDonePercent(rows));

        var mixed = BoqComparisonMath.Rows([Line("A", 10), Line("B", 20, 1)], [], [Work("A", 11)], August, null,
            [new("A", "m3", August, 12)]);
        Assert.Null(BoqComparisonMath.PlanPercent(mixed));
        Assert.Null(BoqComparisonMath.PlannedDonePercent(mixed));
    }

    [Fact]
    public void NoPlanHasNoPercentageAndAnUnknownCellCannotPlanAWorkOnlyRow()
    {
        var rows = Rows([Line("A", 10)], []);
        Assert.Null(rows[0].PlanPercent);
        Assert.Null(BoqComparisonMath.PlanPercent(rows));
        Assert.Null(BoqComparisonMath.PlannedDonePercent(rows));
        var unknown = BoqComparisonMath.Rows([], [], [Work("A", 2)], August, null, [new("A", "m3", August, 4)]);
        Assert.Null(Assert.Single(unknown).PlanTotal);
    }

    [Fact]
    public void CurrentQuantityAddsCountedChangesAndShowsTheOtherIncreaseApart()
    {
        var row = Assert.Single(Rows([Line("A", 100m)], [Work("A", 45m)],
            Change("A", -10m, counted: true), Change("A", 20m, counted: true), Change("A", 5m, counted: false)));

        Assert.Equal(100m, row.Original);
        Assert.Equal(110m, row.Current);
        Assert.Equal(5m, row.UncountedVo);
        Assert.Equal(45m / 110m * 100, row.Percent);
        Assert.Equal(45m, row.PercentOfOriginal);
    }

    [Fact]
    public void DoneInMonthAndToDateStopAtTheEndOfTheChosenMonth()
    {
        var row = Assert.Single(Rows([Line("A", 100m)],
            [Work("A", 10m, batch: 1, month: 7), Work("A", 20m, batch: 2), Work("A", 40m, batch: 3, month: 9, day: 1)]));

        Assert.Equal(20m, row.DoneInMonth);
        Assert.Equal(30m, row.DoneToDate);
        Assert.Equal([2, 1], row.Sources.Select(x => x.BatchId));
    }

    [Fact]
    public void WithoutAMonthEveryBatchCounts()
    {
        var rows = BoqComparisonMath.Rows([Line("A", 100m)], [],
            [Work("A", 10m, month: 7), Work("A", 40m, batch: 2, month: 9, day: 30)], null, null);

        Assert.Equal(50m, Assert.Single(rows).DoneToDate);
    }

    [Fact]
    public void LinesAreWeightedByCurrentQuantityTimesPrice()
    {
        var rows = Rows([Line("A", 1000m, 2m), Line("B", 100m, 10m)], [Work("A", 500m), Work("B", 100m)]);

        Assert.Equal(66.7m, Math.Round(BoqComparisonMath.Percent(rows)!.Value, 1));
    }

    [Fact]
    public void WorkAboveTheContractShowsOnTheLineButIsCappedInTheTotal()
    {
        var rows = Rows([Line("A", 100m, 1m), Line("B", 100m, 1m)], [Work("A", 250m)]);

        Assert.Equal(250m, rows[0].Percent);
        Assert.True(rows[0].OverBoq);
        Assert.Equal(50m, BoqComparisonMath.Percent(rows));
    }

    [Fact]
    public void WaitingVoQuantityIsNeverAddedAndMarksAFullLine()
    {
        var rows = Rows([Line("A", 10m, 1m), Line("B", 10m, 1m)], [Work("A", 10m, waiting: 3m), Work("B", 5m, waiting: 3m)]);

        Assert.Equal(10m, rows[0].DoneToDate);
        Assert.Equal(3m, rows[0].WaitingVo);
        Assert.True(rows[0].OverBoq);
        Assert.False(rows[1].OverBoq);
    }

    [Fact]
    public void CodeAndUnitMustBothAgreeIgnoringCaseAndEdgeSpaces()
    {
        var rows = Rows([Line("BT-01", 1000m, 2m)],
            [Work("bt-01", 500m, unit: " M3 "), Work("BT-01", 500m, unit: "kg")]);

        Assert.Equal(2, rows.Count);
        Assert.Equal(500m, rows[0].DoneToDate);
        Assert.Equal(BoqComparisonIssue.NotInBoq, rows[1].Issue);
        Assert.False(rows[1].OverBoq);
        Assert.Equal(50m, BoqComparisonMath.Percent(rows));
    }

    [Fact]
    public void ALineWithoutAPositiveCurrentQuantityIsLeftOutOfTheTotal()
    {
        var rows = Rows([Line("A", 0m, 1m), Line("B", 10m, 1m)], [Work("B", 10m)]);

        Assert.Equal(BoqComparisonIssue.NoQuantity, rows[0].Issue);
        Assert.Null(rows[0].Percent);
        Assert.Equal(100m, BoqComparisonMath.Percent(rows));
        Assert.Null(BoqComparisonMath.Percent(Rows([Line("A", 0m, 1m)], [])));
        Assert.Null(BoqComparisonMath.Percent([]));
    }

    [Fact]
    public void ALineFromAnUncountedVoOnlyHasNoQuantity()
    {
        var row = Assert.Single(Rows([], [], Change("VO-NEW", 8m, counted: false, price: 5m)));

        Assert.Equal(0m, row.Current);
        Assert.Equal(8m, row.UncountedVo);
        Assert.Equal(BoqComparisonIssue.NoQuantity, row.Issue);
    }

    [Fact]
    public void AnUnpricedLineDropsOutOnlyWhileAnotherLineHasAPrice()
    {
        var mixed = Rows([Line("A", 100m, 5m), Line("B", 100m)], [Work("A", 100m)]);
        var unpriced = Rows([Line("A", 100m), Line("B", 100m)], [Work("A", 100m)]);

        Assert.Equal(BoqComparisonIssue.NoPrice, BoqComparisonMath.WithPriceIssues(mixed)[1].Issue);
        Assert.Equal(100m, BoqComparisonMath.Percent(mixed));
        Assert.All(BoqComparisonMath.WithPriceIssues(unpriced), x => Assert.Null(x.Issue));
        Assert.Equal(50m, BoqComparisonMath.Percent(unpriced));
    }

    [Fact]
    public void PriceIssuesAreWorkedOutAgainOverAMergedSet()
    {
        var priced = BoqComparisonMath.WithPriceIssues(Rows([Line("A", 100m, 5m)], [Work("A", 100m)]));
        var unpriced = BoqComparisonMath.WithPriceIssues(Rows([Line("B", 100m)], []));

        Assert.Equal(100m, BoqComparisonMath.Percent([.. priced, .. unpriced]));
    }

    [Fact]
    public void ReversedWorkDoesNotPushTheTotalBelowZero()
    {
        Assert.Equal(0m, BoqComparisonMath.Percent(Rows([Line("A", 100m, 1m)], [Work("A", -20m)])));
    }

    [Fact]
    public void RowsFollowTheBoqOrderThenVoOnlyThenWorkOnly()
    {
        var rows = Rows([Line("Z", 1m, order: 1), Line("A", 1m, order: 2)], [Work("Q", 1m)],
            Change("M", 1m, counted: true));

        Assert.Equal(["Z", "A", "M", "Q"], rows.Select(x => x.ItemCode));
    }
}
