using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class KpiCalculationBackgroundServiceTests
{
    [Theory]
    [InlineData("2026-08-31T16:59:59Z", 3601)]
    [InlineData("2026-08-31T17:00:00Z", 3600)]
    [InlineData("2028-02-28T18:00:00Z", 86400)]
    public void DelayUntilNextRun_TargetsOneAmDisplayTime(string utcValue, int expectedSeconds)
    {
        var utcNow = DateTimeOffset.Parse(utcValue, System.Globalization.CultureInfo.InvariantCulture);

        var delay = KpiCalculationBackgroundService.DelayUntilNextRun(utcNow, DisplaySettings.VietnamTimeZone);

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), delay);
    }

    [Fact]
    public void DelayUntilNextRun_FollowsTheConfiguredTimeZone()
    {
        var utcNow = DateTimeOffset.Parse("2026-08-31T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);

        var delay = KpiCalculationBackgroundService.DelayUntilNextRun(utcNow, TimeZoneInfo.Utc);

        Assert.Equal(TimeSpan.FromHours(1), delay);
    }
}
