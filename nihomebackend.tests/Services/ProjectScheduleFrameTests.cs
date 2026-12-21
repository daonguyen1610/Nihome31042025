using NihomeBackend.Services;
using Xunit;

namespace NihomeBackend.Tests.Services;

public class ProjectScheduleFrameTests
{
    private static readonly Guid Node = Guid.NewGuid();
    private static DateOnly Day(int day) => new(2027, 3, day);
    private static readonly FrameWindow Window = new(Node, 1, "1.1", Day(5), Day(20), null);

    private static FrameDecision Decide(FrameInput input, params FrameExplanation[] explanations) =>
        ProjectScheduleFrame.Decide(new FrameCheck(Window, input, explanations));

    private static FrameInput New(DateOnly start, DateOnly end, string? reason = null, bool allow = true) =>
        new(Node, start, end, AllowOverrun: allow, Reason: reason);

    private static FrameInput Edit(DateOnly start, DateOnly end, DateOnly oldStart, DateOnly oldEnd,
        string? reason = null, bool allow = true) =>
        new(Node, start, end, Node, oldStart, oldEnd, allow, reason);

    [Fact]
    public void Inside_the_item_saves_without_a_history_row_even_with_a_reason()
    {
        var decision = Decide(New(Day(5), Day(20), "không cần"));
        Assert.Equal((FrameRefusal.None, false), (decision.Refusal, decision.RecordReason));
    }

    [Fact]
    public void A_new_late_task_needs_a_reason_and_records_it()
    {
        var refused = Decide(New(Day(6), Day(23), "   "));
        Assert.Equal((FrameRefusal.ReasonRequired, 3), (refused.Refusal, refused.DaysOver));
        var saved = Decide(New(Day(6), Day(23), "Chờ vật tư"));
        Assert.Equal((FrameRefusal.None, true), (saved.Refusal, saved.RecordReason));
    }

    [Fact]
    public void Extending_needs_a_reason_but_keeping_or_shortening_does_not()
    {
        Assert.Equal(FrameRefusal.ReasonRequired, Decide(Edit(Day(6), Day(24), Day(6), Day(22))).Refusal);
        Assert.Equal(FrameRefusal.None, Decide(Edit(Day(6), Day(22), Day(6), Day(22))).Refusal);
        Assert.Equal(FrameRefusal.None, Decide(Edit(Day(6), Day(21), Day(6), Day(22))).Refusal);
    }

    [Fact]
    public void An_earlier_explanation_covers_dates_up_to_the_one_it_explained()
    {
        var explained = new FrameExplanation(Node, Day(20), Day(25));
        var again = Decide(Edit(Day(6), Day(25), Day(6), Day(21)), explained);
        Assert.Equal((FrameRefusal.None, false), (again.Refusal, again.RecordReason));
        Assert.Equal(FrameRefusal.ReasonRequired, Decide(Edit(Day(6), Day(26), Day(6), Day(25)), explained).Refusal);
    }

    [Fact]
    public void An_explanation_from_before_the_item_was_shortened_does_not_cover()
    {
        var explained = new FrameExplanation(Node, Day(24), Day(25));
        Assert.Equal(FrameRefusal.ReasonRequired, Decide(Edit(Day(6), Day(25), Day(6), Day(21)), explained).Refusal);
    }

    [Fact]
    public void Moving_to_an_item_the_task_overruns_needs_a_reason()
    {
        var input = new FrameInput(Node, Day(6), Day(22), Guid.NewGuid(), Day(6), Day(22));
        Assert.Equal(FrameRefusal.ReasonRequired, Decide(input).Refusal);
    }

    [Fact]
    public void An_early_start_is_refused_only_when_the_save_moves_it_or_the_item()
    {
        Assert.Equal(FrameRefusal.StartsBeforeItem, Decide(New(Day(4), Day(10))).Refusal);
        Assert.Equal(FrameRefusal.StartsBeforeItem, Decide(Edit(Day(3), Day(10), Day(4), Day(10))).Refusal);
        Assert.Equal(FrameRefusal.None, Decide(Edit(Day(3), Day(12), Day(3), Day(10))).Refusal);
    }

    [Fact]
    public void A_task_pushed_out_by_a_new_version_can_be_explained_without_moving_it()
    {
        var decision = Decide(Edit(Day(6), Day(23), Day(6), Day(23), "Bản tiến độ mới rút ngắn mục"));
        Assert.Equal((FrameRefusal.None, true), (decision.Refusal, decision.RecordReason));
    }

    [Fact]
    public void Construction_work_may_not_be_moved_past_the_item()
    {
        Assert.Equal(FrameRefusal.EndsAfterItem, Decide(New(Day(6), Day(21), "lý do", allow: false)).Refusal);
        Assert.Equal(FrameRefusal.None, Decide(Edit(Day(6), Day(22), Day(6), Day(22), allow: false)).Refusal);
        Assert.Equal(FrameRefusal.EndsAfterItem, Decide(Edit(Day(6), Day(21), Day(6), Day(22), allow: false)).Refusal);
        Assert.Equal(FrameRefusal.EndsAfterItem, Decide(Edit(Day(7), Day(22), Day(6), Day(22), allow: false)).Refusal);
        Assert.Equal(FrameRefusal.StartsBeforeItem, Decide(Edit(Day(4), Day(10), Day(3), Day(10), allow: false)).Refusal);
    }

    [Fact]
    public void Days_past_the_contract_end_are_reported()
    {
        var withContract = Window with { ContractEnd = Day(21) };
        var decision = ProjectScheduleFrame.Decide(new FrameCheck(withContract, New(Day(6), Day(23)), []));
        Assert.Equal(2, decision.ContractDaysOver);
        Assert.Equal(0, Decide(New(Day(6), Day(23))).ContractDaysOver);
    }
}
