using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>
/// Startup data for PH-12 (001-projects FR-095, FR-096): the default handling days, set once, and the
/// late-entry days of tickets filed before the column existed.
/// </summary>
public static class ComplaintBackfill
{
    public const int DefaultHandlingDays = 5;

    public static void RunOnce(AppDbContext db)
    {
        using var transaction = db.Database.IsRelational() ? db.Database.BeginTransaction() : null;
        if (db.Database.IsSqlServer())
            db.Database.ExecuteSqlRaw(
                "DECLARE @result int; EXEC @result = sp_getapplock @Resource='ComplaintBackfill', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @result < 0 THROW 51000, 'Unable to acquire complaint backfill lock.', 1;");

        var settings = db.SiteSettings.OrderBy(item => item.Id).FirstOrDefault();
        if (settings is null) return;
        db.Entry(settings).Reload();
        if (settings.ComplaintDaysBackfilledAt is null)
        {
            // A number ADMIN entered for either kind keeps both as they are.
            if (settings.ComplaintHandlingDays == 0 && settings.WarrantyHandlingDays == 0)
                settings.ComplaintHandlingDays = settings.WarrantyHandlingDays = DefaultHandlingDays;
            settings.ComplaintDaysBackfilledAt = DateTime.UtcNow;
        }
        var zone = DisplaySettings.ResolveTimeZone(settings.DisplayTimeZoneId);
        foreach (var ticket in db.ProjectComplaints.Where(item => item.LateEntryDays == null).ToList())
        {
            var filedOn = DateOnly.FromDateTime(DisplaySettings.DateIn(ticket.CreatedAt, zone));
            ticket.LateEntryDays = Math.Max(0, filedOn.DayNumber - ticket.ReceivedOn.DayNumber);
        }
        db.SaveChanges();
        transaction?.Commit();
    }
}
