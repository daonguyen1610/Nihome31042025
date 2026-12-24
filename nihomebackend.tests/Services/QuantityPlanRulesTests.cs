using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class QuantityPlanRulesTests
{
    private static readonly DateOnly Current = new(2026, 11, 1);
    private static readonly IReadOnlyList<BoqComparisonRow> Lines =
        BoqComparisonMath.Rows([new("A", "Móng", "m3", 100, null, 1)], [], [], null, null);

    private static ConstructionQuantityPlanLine Cell(int offset, decimal quantity, string code = "A") =>
        new() { ItemCode = code, Unit = "m3", Month = Current.AddMonths(offset), Quantity = quantity };

    [Fact]
    public void LockedCellsIncludeAdditionsRemovalsAndChangesButNotTheCurrentMonth()
    {
        var past = Current.AddMonths(-1);
        Assert.Null(QuantityPlanRules.LockedChanges([], [Cell(-1, 2)], null));
        Assert.Equal(past, QuantityPlanRules.LockedChanges([], [Cell(-1, 2)], Current));
        Assert.Equal(past, QuantityPlanRules.LockedChanges([Cell(-1, 2)], [], Current));
        Assert.Equal(past, QuantityPlanRules.LockedChanges([Cell(-1, 2)], [Cell(-1, 3)], Current));
        Assert.Null(QuantityPlanRules.LockedChanges([Cell(0, 2)], [Cell(0, 3)], Current));
    }

    [Fact]
    public void RolloverRestoresThePublishedPastAndKeepsThisMonth()
    {
        List<ConstructionQuantityPlanLine> draft = [Cell(-3, 2), Cell(-1, 5), Cell(0, 7)];
        QuantityPlanRules.Restore(draft, [Cell(-2, 1), Cell(-1, 2), Cell(0, 4)], Current);
        Assert.True(QuantityPlanRules.Same([Cell(-2, 1), Cell(-1, 2, " a "), Cell(0, 7)], draft));
        Assert.False(QuantityPlanRules.Same([Cell(-2, 1), Cell(-1, 2), Cell(0, 4)], draft));
        Assert.False(QuantityPlanRules.Same([], draft));
    }

    [Fact]
    public void AfterAReductionOnlyLockedExcessMayRemain()
    {
        Assert.NotNull(QuantityPlanRules.OverBoq(Lines, [Cell(-1, 110)], null));
        Assert.Null(QuantityPlanRules.OverBoq(Lines, [Cell(-1, 110), Cell(0, 200, "gone")], Current));
        Assert.Equal(111m, QuantityPlanRules.OverBoq(Lines, [Cell(-1, 110), Cell(0, 1)], Current)?.Total);
        Assert.Null(QuantityPlanRules.OverBoq(Lines, [Cell(-1, 90), Cell(0, 10)], Current));
    }

    [Fact]
    public void EditsCheckMonthRangePrecisionAndDuplicatesAndClearUnmatchedCells()
    {
        List<ConstructionQuantityPlanLine> draft = [Cell(0, 1, "gone")];
        void Apply(params QuantityPlanEntry[] entries) => QuantityPlanRules.ApplyEntries(draft, Lines, entries, Current, null);
        Apply(new("gone", "m3", "2026-11", null), new(" a ", "M3", "2021-11", 0.000001m),
            new("A", "m3", "2031-11", 999999999999m));
        Assert.All(draft, cell => Assert.Equal("A", cell.ItemCode));
        foreach (var month in new[] { "2021-10", "2031-12", "2026-13", "2026-1" })
            Assert.Equal("QUANTITY_PLAN_MONTH_INVALID", Assert.Throws<ConstructionOperationException>(
                () => Apply(new QuantityPlanEntry("A", "m3", month, 1))).Code);
        foreach (var value in new[] { -1m, 1000000000000m, 0.0000001m })
            Assert.Equal("QUANTITY_PLAN_QUANTITY_INVALID", Assert.Throws<ConstructionOperationException>(
                () => Apply(new QuantityPlanEntry("A", "m3", "2026-11", value))).Code);
        Assert.Equal("QUANTITY_PLAN_DUPLICATE_CELL", Assert.Throws<ConstructionOperationException>(
            () => Apply(new("A", "m3", "2026-11", 1), new(" a ", "M3", "2026-11", 2))).Code);
    }

    [Fact]
    public void TheCurrentManagerMustNeverHaveEditedOrSubmittedThePlan()
    {
        Assert.True(ApprovalDecisionRules.QuantityPlanApproverMayDecide(3, [1, 2], 2, 3));
        Assert.False(ApprovalDecisionRules.QuantityPlanApproverMayDecide(4, [1, 2], 2, 3));
        Assert.False(ApprovalDecisionRules.QuantityPlanApproverMayDecide(3, [1, 3, 2], 2, 3));
        Assert.False(ApprovalDecisionRules.QuantityPlanApproverMayDecide(3, [1, 2], 3, 3));
    }
}
