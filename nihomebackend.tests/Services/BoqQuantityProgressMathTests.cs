using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class BoqQuantityProgressMathTests
{
    private static List<BoqQuantityDone> Done(params (string Code, decimal Quantity)[] rows) =>
        rows.Select(row => new BoqQuantityDone(row.Code, row.Quantity)).ToList();

    [Fact]
    public void HalfOfTheConcrete_IsFiftyPercent()
    {
        var result = BoqQuantityProgressMath.Calculate([new("BT-01", 1000m, 2m)], Done(("BT-01", 500m)));

        Assert.Equal(50m, result.Percent);
    }

    [Fact]
    public void LinesAreWeightedByQuantityTimesPrice()
    {
        var result = BoqQuantityProgressMath.Calculate(
            [new("A", 1000m, 2m), new("B", 100m, 10m)], Done(("A", 500m), ("B", 100m)));

        Assert.Equal(66.7m, Math.Round(result.Percent!.Value, 1));
    }

    [Fact]
    public void CodesThatDifferOnlyInCase_AreTheSameItem()
    {
        var result = BoqQuantityProgressMath.Calculate([new("BT-01", 1000m, 2m)], Done(("bt-01", 500m)));

        Assert.Equal(50m, result.Percent);
        Assert.Empty(result.UnmatchedCodes);
    }

    [Fact]
    public void RightUnit_CountsAndOtherUnit_IsReportedNotAdded()
    {
        var lines = new[] { new BoqQuantityLine("BT-01", 1000m, 2m, "m3") };

        var sameUnit = BoqQuantityProgressMath.Calculate(lines, [new("bt-01", 500m, " M3 ")]);
        var otherUnit = BoqQuantityProgressMath.Calculate(lines, [new("BT-01", 500m, "m3"), new("BT-01", 500m, "kg")]);

        Assert.Equal(50m, sameUnit.Percent);
        Assert.Equal(50m, otherUnit.Percent);
        Assert.Equal(["BT-01"], otherUnit.UnmatchedCodes);
    }

    [Fact]
    public void DoneAboveApproved_IsCappedAtOneHundredPercent()
    {
        var result = BoqQuantityProgressMath.Calculate([new("A", 100m, 1m)], Done(("A", 250m)));

        Assert.Equal(100m, result.Percent);
    }

    [Fact]
    public void NoLineHasAPrice_EveryLineWeighsTheSame()
    {
        var result = BoqQuantityProgressMath.Calculate(
            [new("A", 100m, 0m), new("B", 100m, 0m)], Done(("A", 100m)));

        Assert.Equal(50m, result.Percent);
    }

    [Fact]
    public void UnpricedLineIsLeftOutOfTheWeightWhenOthersHavePrices()
    {
        var result = BoqQuantityProgressMath.Calculate(
            [new("A", 100m, 5m), new("B", 100m, 0m)], Done(("A", 100m)));

        Assert.Equal(100m, result.Percent);
    }

    [Fact]
    public void CodeMissingFromBoq_IsReportedAndNotCounted()
    {
        var result = BoqQuantityProgressMath.Calculate([new("A", 100m, 1m)], Done(("A", 50m), ("Z-9", 30m)));

        Assert.Equal(50m, result.Percent);
        Assert.Equal(["Z-9"], result.UnmatchedCodes);
    }

    [Fact]
    public void LineWithoutPositiveApprovedQuantity_IsSkipped_AndNoUsableLineGivesNull()
    {
        Assert.Equal(100m, BoqQuantityProgressMath.Calculate(
            [new("A", 0m, 1m), new("B", 10m, 1m)], Done(("B", 10m))).Percent);
        Assert.Null(BoqQuantityProgressMath.Calculate([new("A", 0m, 1m)], Done()).Percent);
        Assert.Null(BoqQuantityProgressMath.Calculate([], Done()).Percent);
    }

    [Fact]
    public void NegativeNetQuantity_DoesNotGoBelowZero()
    {
        var result = BoqQuantityProgressMath.Calculate([new("A", 100m, 1m)], Done(("A", -20m)));

        Assert.Equal(0m, result.Percent);
    }
}
