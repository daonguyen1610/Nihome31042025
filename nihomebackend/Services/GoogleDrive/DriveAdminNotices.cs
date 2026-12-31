using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services.GoogleDrive;

internal static class DriveAdminNotices
{
    private const string Module = "GoogleDrive";

    /// <summary>
    /// At most one alert a day per title, judged from the stored rows so that a restart does not
    /// repeat it. A failed send never breaks the caller's work.
    /// </summary>
    public static async Task SendDailyAsync(AppDbContext db, INotificationService notifications, ILogger logger,
        string title, string body, CancellationToken ct)
    {
        try
        {
            var since = DateTime.UtcNow.AddHours(-24);
            if (await db.Notifications.AnyAsync(item => item.Module == Module &&
                    item.Title == title && item.CreatedAt > since, ct)) return;
            await notifications.CreateForAdminsAsync(Module, title, body, "/admin/settings?tab=drive");
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // Unsaved rows left in the shared context would break the worker's next save.
            foreach (var entry in db.ChangeTracker.Entries<Notification>().ToList())
                entry.State = EntityState.Detached;
            logger.LogWarning(exception, "Could not send the Google Drive notice '{Title}' to administrators", title);
        }
    }
}
