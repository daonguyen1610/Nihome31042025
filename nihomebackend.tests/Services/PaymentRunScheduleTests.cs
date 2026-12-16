using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class PaymentRunScheduleTests
{
    // Friday 17:00 cut-off, Tuesday pay day: the seeded ADMIN settings. 2026-08-07 is a Friday.
    private static readonly PaymentRunSchedule Schedule = PaymentRunSchedule.From(null);

    [Theory]
    [InlineData("2026-08-07T16:00", "2026-08-07T17:00")]
    [InlineData("2026-08-07T17:00", "2026-08-14T17:00")]
    [InlineData("2026-08-07T18:00", "2026-08-14T17:00")]
    [InlineData("2026-08-08T09:00", "2026-08-14T17:00")]
    [InlineData("2026-08-03T09:00", "2026-08-07T17:00")]
    public void CutoffFor_TakesTheFirstCutoffAfterTheCheck(string checkedAt, string cutoff) =>
        Assert.Equal(DateTime.Parse(cutoff), Schedule.CutoffFor(DateTime.Parse(checkedAt)));

    [Fact]
    public void LastCutoff_IsTheMostRecentPassedOne_AndItsPayDayIsTheNextTuesday()
    {
        var last = Schedule.LastCutoff(new DateTime(2026, 8, 10, 8, 0, 0));

        Assert.Equal(new DateTime(2026, 8, 7, 17, 0, 0), last);
        Assert.Equal(new DateOnly(2026, 8, 11), Schedule.PayDateFor(last));
    }
}
