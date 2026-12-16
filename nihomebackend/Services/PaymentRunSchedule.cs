using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The weekly payment run (HD-03): which cut-off takes a checked request and when the run is paid. The batch screen
/// and the KPI read the same ADMIN settings, so both agree. Every DateTime here is company local time.
/// </summary>
public readonly record struct PaymentRunSchedule(DayOfWeek CutoffDay, int CutoffHour, DayOfWeek PayDay)
{
    private const int DaysPerWeek = 7;

    public static PaymentRunSchedule From(KpiSettings? settings) => settings is null
        ? new(DayOfWeek.Friday, KpiSettings.DefaultPaymentRunCutoffHour, DayOfWeek.Tuesday)
        : new((DayOfWeek)settings.PaymentRunCutoffDay, settings.PaymentRunCutoffHour, (DayOfWeek)settings.PaymentRunPayDay);

    public static async Task<PaymentRunSchedule> LoadAsync(AppDbContext db, CancellationToken ct) =>
        From(await db.KpiSettings.AsNoTracking().FirstOrDefaultAsync(ct));

    /// <summary>The first cut-off strictly after the moment the request was checked: checked at the cut-off is too late.</summary>
    public DateTime CutoffFor(DateTime checkedAt)
    {
        var days = ((int)CutoffDay - (int)checkedAt.DayOfWeek + DaysPerWeek) % DaysPerWeek;
        var cutoff = checkedAt.Date.AddDays(days).AddHours(CutoffHour);
        return checkedAt < cutoff ? cutoff : cutoff.AddDays(DaysPerWeek);
    }

    /// <summary>The most recent cut-off that has passed: the run that can be locked at <paramref name="now"/>.</summary>
    public DateTime LastCutoff(DateTime now) => CutoffFor(now).AddDays(-DaysPerWeek);

    /// <summary>The first pay day after the cut-off date.</summary>
    public DateOnly PayDateFor(DateTime cutoff)
    {
        var day = DateOnly.FromDateTime(cutoff).AddDays(1);
        while (day.DayOfWeek != PayDay) day = day.AddDays(1);
        return day;
    }
}
