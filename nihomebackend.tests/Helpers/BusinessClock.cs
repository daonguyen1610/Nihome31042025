using NihomeBackend.Services;

namespace nihomebackend.tests.Helpers;

/// <summary>"Today" as services see it with no saved display time zone (Vietnam), not the UTC date.</summary>
public static class BusinessClock
{
    public static DateTime Today => DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone(null));

    public static DateOnly TodayDate => DateOnly.FromDateTime(Today);
}
