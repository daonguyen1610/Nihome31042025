using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class WorkOverviewMathTests
{
    private static readonly DateOnly Today = new(2026, 12, 31);

    private static OverviewRow Row(decimal plan, decimal actual, bool delayed) => new(1, "DA", "Dự án")
    {
        Percent = actual,
        PlanPercent = plan,
        DelayPercent = plan - actual,
        IsDelayed = delayed,
    };

    [Fact]
    public void Progress_DoesNotLetAnEarlyProjectOffsetALateOne()
    {
        var figure = WorkOverviewMath.Progress([Row(60, 40, delayed: true), Row(40, 60, delayed: false)]);

        Assert.Equal((50m, 50m, 10m), figure);
        Assert.Equal(new decimal[] { 50, 10, 40 },
            WorkOverviewMath.ProgressSegments(figure.Actual, figure.Delay).Select(item => item.Value));
    }

    [Fact]
    public void Progress_ShortfallWithinTheThreshold_HasNoRedPart() =>
        Assert.Equal(0, WorkOverviewMath.Progress([Row(52, 50, delayed: false)]).Delay);

    [Fact]
    public void CostSegments_OverBudget_KeepsTheExcess()
    {
        var segments = WorkOverviewMath.CostSegments(112);

        Assert.Equal(new[] { WorkOverviewMath.Used, WorkOverviewMath.Over }, segments.Select(item => item.Key));
        Assert.Equal(new decimal[] { 100, 12 }, segments.Select(item => item.Value));
    }

    [Theory]
    [InlineData(WorkTaskStatus.Planned, 1, WorkOverviewMath.NotStarted)]
    [InlineData(WorkTaskStatus.InProgress, 0, WorkOverviewMath.InProgress)]
    [InlineData(WorkTaskStatus.InProgress, -1, WorkOverviewMath.Overdue)]
    [InlineData(WorkTaskStatus.Completed, -1, WorkOverviewMath.Done)]
    [InlineData(WorkTaskStatus.Verified, -1, WorkOverviewMath.Done)]
    public void TaskSegment_PutsAWorkTaskInOnePart(WorkTaskStatus status, int endOffset, string expected) =>
        Assert.Equal(expected, WorkOverviewMath.TaskSegment(status, Today.AddDays(endOffset), Today));

    [Theory]
    [InlineData(DesignScheduleStatus.NotStarted, DesignTaskApprovalStatus.NotSubmitted, 1, WorkOverviewMath.NotStarted)]
    [InlineData(DesignScheduleStatus.OnHold, DesignTaskApprovalStatus.NotSubmitted, 1, WorkOverviewMath.InProgress)]
    [InlineData(DesignScheduleStatus.InProgress, DesignTaskApprovalStatus.Approved, -1, WorkOverviewMath.Done)]
    [InlineData(DesignScheduleStatus.NotStarted, DesignTaskApprovalStatus.Pending, 1, WorkOverviewMath.InProgress)]
    public void TaskSegment_PutsADesignTaskInOnePart(DesignScheduleStatus status, DesignTaskApprovalStatus approval,
        int endOffset, string expected) =>
        Assert.Equal(expected, WorkOverviewMath.TaskSegment(status, approval, Today.AddDays(endOffset), Today));

    [Fact]
    public void StatusSegments_ListsEveryPartEvenWhenEmpty() =>
        Assert.Equal(new decimal[] { 0, 2, 0, 1 }, WorkOverviewMath.StatusSegments(
            [WorkOverviewMath.InProgress, WorkOverviewMath.Done, WorkOverviewMath.InProgress]).Select(item => item.Value));
}
