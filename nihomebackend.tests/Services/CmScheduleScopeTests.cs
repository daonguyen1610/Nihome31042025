using NihomeBackend.Services;

namespace NihomeBackend.Tests.Services;

public class CmScheduleScopeTests
{
    private static readonly DateOnly Day = new(2026, 10, 1);

    private static CmScheduleLine Line(int id, string wbs, decimal weight, bool leaf = true, bool milestone = false) =>
        new(id, null, Guid.Empty, wbs, $"Task {id}", Day, Day, Day, Day, weight, leaf, [], milestone);

    private static readonly CmScheduleLine[] Published = [Line(1, "1", 40), Line(2, "2", 60), Line(3, "3", 0, milestone: true)];

    [Fact]
    public void Diff_AddedOrDroppedTask_RequiresVariationOrder()
    {
        var added = CmScheduleScope.Diff(Published, [Line(1, "1", 30), Line(2, "2", 60), Line(4, "4", 10), Published[2]]);
        var dropped = CmScheduleScope.Diff(Published, [Line(1, "1", 100), Published[2]]);

        Assert.True(added.RequiresVariationOrder);
        Assert.Equal(4, Assert.Single(added.AddedTasks).TaskId);
        Assert.Equal(1, Assert.Single(added.WeightChanges).TaskId);
        Assert.True(dropped.RequiresVariationOrder);
        Assert.Equal(2, Assert.Single(dropped.RemovedTasks).TaskId);
    }

    [Theory]
    [InlineData(30, false)]
    [InlineData(30.0001, false)]
    [InlineData(31, true)]
    public void Diff_SplitTask_NeedsVariationOrderOnlyWhenTheBranchWeightMoves(double second, bool required)
    {
        var change = CmScheduleScope.Diff(Published,
        [
            Line(1, "1", 40), Line(2, "2", 0, leaf: false), Line(4, "2.1", 30), Line(5, "2.2", (decimal)second), Published[2]
        ]);

        Assert.Equal(required, change.RequiresVariationOrder);
        Assert.Equal(2, change.AddedTasks.Count);
        Assert.Single(change.RemovedTasks);
    }

    [Fact]
    public void Diff_OldTaskMovedUnderAnother_IsAMergeAndRequiresVariationOrder()
    {
        var change = CmScheduleScope.Diff([Line(1, "1", 40), Line(2, "2", 40), Line(3, "3", 20)],
            [Line(1, "1", 0, leaf: false), Line(2, "1.1", 40), Line(3, "3", 60)]);

        Assert.True(change.RequiresVariationOrder);
        Assert.Equal(1, Assert.Single(change.RemovedTasks).TaskId);
    }

    [Fact]
    public void Diff_NestedMergeSharingOneNewTask_RequiresVariationOrder()
    {
        var change = CmScheduleScope.Diff([Line(1, "1", 20), Line(2, "2", 20), Line(3, "3", 60)],
            [Line(1, "1", 0, leaf: false), Line(2, "1.1", 0, leaf: false), Line(4, "1.1.1", 20), Line(3, "3", 80)]);

        Assert.True(change.RequiresVariationOrder);
    }

    [Fact]
    public void Diff_OldMilestoneMadeATaskUnderASplit_RequiresVariationOrder()
    {
        var change = CmScheduleScope.Diff([Line(1, "1", 100), Line(2, "2", 0, milestone: true)],
            [Line(1, "1", 0, leaf: false), Line(2, "1.1", 100)]);

        Assert.True(change.RequiresVariationOrder);
    }

    [Fact]
    public void Diff_MergeAndMilestoneSwitch_RequireVariationOrder()
    {
        Assert.True(CmScheduleScope.Diff(Published, [Line(9, "1", 100), Published[2]]).RequiresVariationOrder);
        Assert.True(CmScheduleScope.Diff(Published, [Line(1, "1", 100), Line(2, "2", 0, milestone: true), Published[2]])
            .RequiresVariationOrder);
    }

    [Fact]
    public void Diff_RenumberReweightOrMilestoneEdit_KeepsTheScope()
    {
        var change = CmScheduleScope.Diff(Published, [Line(1, "7", 50), Line(2, "8", 50), Line(6, "9", 0, milestone: true)]);

        Assert.False(change.RequiresVariationOrder);
        Assert.Empty(change.AddedTasks);
        Assert.Empty(change.RemovedTasks);
        Assert.Equal(2, change.WeightChanges.Count);
    }
}
