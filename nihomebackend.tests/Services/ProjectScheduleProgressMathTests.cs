using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class ProjectScheduleProgressMathTests
{
    private static readonly DateOnly Dec1 = new(2026, 12, 1);
    private static readonly DateOnly Dec10 = new(2026, 12, 10);
    private static readonly DateOnly Dec5 = new(2026, 12, 5);

    private static ProgressItem Item(Guid id, DateOnly start, DateOnly end, Guid? parent = null, bool milestone = false) =>
        new(id, parent, "W-" + id.ToString("N")[..4], "Item", start, end, milestone);

    [Fact]
    public void Leaf_HalfwayWithFortyPercentWork_IsTenPointsLateAndDelayed()
    {
        var node = Guid.NewGuid();
        var result = ProjectScheduleProgressMath.Calculate([Item(node, Dec1, Dec10)], [new(node, 40)], Dec5, 5m);

        Assert.Equal(50m, result.PlanPercent);
        Assert.Equal(40m, result.ActualPercent);
        Assert.Equal(10m, result.DelayPercent);
        Assert.Equal(ProjectProgressStatus.Delayed, result.Status);
        Assert.Equal(ProjectProgressStatus.Delayed, result.Leaves.Single().Status);
    }

    [Theory]
    [InlineData(45, ProjectProgressStatus.OnTrack)]
    [InlineData(44, ProjectProgressStatus.Delayed)]
    [InlineData(60, ProjectProgressStatus.Early)]
    public void Threshold_FiveIsNotOverFive_SixIs(int percent, ProjectProgressStatus expected)
    {
        var node = Guid.NewGuid();
        var result = ProjectScheduleProgressMath.Calculate([Item(node, Dec1, Dec10)], [new(node, percent)], Dec5, 5m);

        Assert.Equal(expected, result.Status);
    }

    [Theory]
    [InlineData("5.04", ProjectProgressStatus.OnTrack)]
    [InlineData("5.05", ProjectProgressStatus.Delayed)]
    [InlineData("-0.04", ProjectProgressStatus.OnTrack)]
    [InlineData("-0.05", ProjectProgressStatus.Early)]
    public void Status_UsesTheDelayAsShownToOneDecimal(string delay, ProjectProgressStatus expected)
    {
        Assert.Equal(expected, ProjectScheduleProgressMath.Classify(decimal.Parse(delay, System.Globalization.CultureInfo.InvariantCulture), 5m));
    }

    [Fact]
    public void AheadOfPlan_DelayIsNegativeAndEarly()
    {
        var node = Guid.NewGuid();
        var result = ProjectScheduleProgressMath.Calculate([Item(node, Dec1, Dec10)], [new(node, 80)], Dec5, 5m);

        Assert.Equal(-30m, result.DelayPercent);
        Assert.Equal(ProjectProgressStatus.Early, result.Status);
    }

    [Fact]
    public void LeafWithoutWork_IsUnlinkedAndLeftOutOfTotals()
    {
        var linked = Guid.NewGuid();
        var bare = Guid.NewGuid();
        var result = ProjectScheduleProgressMath.Calculate(
            [Item(linked, Dec1, Dec10), Item(bare, Dec1, Dec10)], [new(linked, 50)], Dec5, 5m);

        Assert.Equal(2, result.LeafCount);
        Assert.Equal(1, result.LinkedLeafCount);
        Assert.Equal(50m, result.ActualPercent);
        Assert.Equal(ProjectProgressStatus.Unlinked, result.Leaves.Single(row => row.NodeId == bare).Status);
        Assert.Null(result.Leaves.Single(row => row.NodeId == bare).ActualPercent);
    }

    [Fact]
    public void NoLinkedLeaf_HasNoDataAndIsNeverDelayed()
    {
        var result = ProjectScheduleProgressMath.Calculate([Item(Guid.NewGuid(), Dec1, Dec10)], [], Dec5, 5m);

        Assert.Equal(ProjectProgressStatus.NoData, result.Status);
        Assert.Null(result.PlanPercent);
        Assert.Null(result.DelayPercent);
    }

    [Fact]
    public void ParentAndMilestoneAreNotLeaves_AndTheirWorkIsUncounted()
    {
        var parent = Guid.NewGuid();
        var child = Guid.NewGuid();
        var milestone = Guid.NewGuid();
        var result = ProjectScheduleProgressMath.Calculate(
            [Item(parent, Dec1, Dec10), Item(child, Dec1, Dec10, parent), Item(milestone, Dec10, Dec10, null, true)],
            [new(parent, 90), new(milestone, 100), new(child, 40), new(Guid.NewGuid(), 70)], Dec5, 5m);

        Assert.Equal(1, result.LeafCount);
        Assert.Equal(40m, result.ActualPercent);
        Assert.Equal(3, result.UncountedWorkCount);
    }

    [Fact]
    public void Totals_AreWeightedByPlannedDays()
    {
        var shortLeaf = Guid.NewGuid();
        var longLeaf = Guid.NewGuid();
        var result = ProjectScheduleProgressMath.Calculate(
            [Item(shortLeaf, new(2026, 12, 1), new(2026, 12, 2)), Item(longLeaf, new(2026, 12, 1), new(2026, 12, 8))],
            [new(shortLeaf, 100), new(longLeaf, 0)], new(2026, 12, 10), 5m);

        Assert.Equal(100m, result.PlanPercent);
        Assert.Equal(20m, result.ActualPercent);
    }

    [Fact]
    public void LeafWorkIsAveragedAndClamped()
    {
        var node = Guid.NewGuid();
        var result = ProjectScheduleProgressMath.Calculate(
            [Item(node, Dec1, Dec10)], [new(node, 150), new(node, -20), new(node, 50)], Dec5, 5m);

        Assert.Equal(50m, result.ActualPercent);
        Assert.Equal(3, result.Leaves.Single().LinkedCount);
    }

    [Fact]
    public void PlanIsZeroBeforeStartAndFullAfterEnd()
    {
        var node = Guid.NewGuid();
        var item = Item(node, Dec5, Dec10);

        Assert.Equal(0m, ProjectScheduleProgressMath.Calculate([item], [new(node, 0)], Dec1, 5m).PlanPercent);
        Assert.Equal(100m, ProjectScheduleProgressMath.Calculate([item], [new(node, 0)], new(2026, 12, 20), 5m).PlanPercent);
    }
}
