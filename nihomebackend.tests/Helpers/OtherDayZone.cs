using NihomeBackend.Services;

namespace nihomebackend.tests.Helpers;

/// <summary>A display time zone whose calendar date differs from Vietnam's right now (issue #841).</summary>
public static class OtherDayZone
{
    public static (string Id, DateTime Today, DateTime VietnamToday) Pick()
    {
        var vietnamToday = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone);
        // UTC-12 is a day behind Vietnam until 19:00 there; UTC+14 is a day ahead from 17:00.
        var id = DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone("Etc/GMT+12")) != vietnamToday
            ? "Etc/GMT+12"
            : "Etc/GMT-14";
        return (id, DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone(id)), vietnamToday);
    }
}
