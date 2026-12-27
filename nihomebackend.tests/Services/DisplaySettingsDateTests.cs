using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class DisplaySettingsDateTests
{
    [Fact]
    public void UtcStartOf_UsesTheFirstMidnightWhenItHappensTwice()
    {
        // Havana leaves daylight saving time at 01:00 on 1 November 2026 and repeats 00:00.
        var zone = DisplaySettings.ResolveTimeZone("America/Havana");

        var start = DisplaySettings.UtcStartOf(new DateOnly(2026, 11, 1), zone);

        Assert.Equal(new DateTime(2026, 11, 1, 4, 0, 0, DateTimeKind.Utc), start);
    }
}
