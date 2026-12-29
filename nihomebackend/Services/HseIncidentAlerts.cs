using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public interface IHseIncidentAlerts
{
    /// <summary>Tells the people who must act on a serious incident, and records how it went on the record.</summary>
    Task SendAsync(HseViolation incident);
}

public sealed class HseIncidentAlerts(
    AppDbContext db,
    IPermissionService permissions,
    IProjectAccessService access,
    INotificationService notifications,
    ILogger<HseIncidentAlerts> logger) : IHseIncidentAlerts
{
    public const string Template = "construction.hse.serious-incident";
    public const string ReceivePermission = "construction.hse.receive-serious-alert";

    // No cancellation token: the incident is already saved, so a closed browser must not stop the alert.
    public async Task SendAsync(HseViolation incident)
    {
        try
        {
            // The record shows the latest attempt, so a failed one must not keep the last success.
            incident.AlertSentAt = null;
            incident.AlertRecipientCount = 0;
            incident.AlertFailedCount = 0;
            await db.SaveChangesAsync();
            var recipients = await RecipientsAsync(incident.OperationalProjectId);
            var data = await DataAsync(incident);
            var failed = 0;
            foreach (var userId in recipients)
                if (!await TrySendAsync(userId, incident, data))
                    failed++;
            incident.AlertSentAt = DateTime.UtcNow;
            incident.AlertRecipientCount = recipients.Count;
            incident.AlertFailedCount = failed;
            await db.SaveChangesAsync();
        }
        catch (Exception exception)
        {
            // AlertSentAt stays empty, which the screen shows as an alert that still has to be sent.
            logger.LogError(exception, "HSE incident {ViolationId} alert could not be sent. Send it again from the record.", incident.Id);
        }
    }

    /// <summary>The project manager, the site manager, and permission holders who can open the project.</summary>
    private async Task<IReadOnlyList<int>> RecipientsAsync(int projectId)
    {
        var recipients = new HashSet<int>();
        var manager = await db.OperationalProjects.AsNoTracking().Where(project => project.Id == projectId)
            .Select(project => project.ProjectManagerUserId).SingleAsync();
        if (manager.HasValue) recipients.Add(manager.Value);
        if (await QaQcAcceptanceService.SiteManagerOfAsync(db, projectId, CancellationToken.None) is int siteManager)
            recipients.Add(siteManager);
        foreach (var holder in await permissions.ActiveHoldersAsync(db, ReceivePermission))
            if (await access.CanViewOperationalProjectAsync(holder, projectId))
                recipients.Add(holder);
        return recipients.ToList();
    }

    /// <summary>Never the description: it may name a victim or give medical details.</summary>
    private async Task<Dictionary<string, string>> DataAsync(HseViolation incident)
    {
        var zone = await DisplaySettings.ZoneAsync(db, CancellationToken.None);
        var occurred = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(incident.OccurredAt, DateTimeKind.Utc), zone);
        return new Dictionary<string, string>
        {
            ["hseCode"] = incident.Code,
            ["projectName"] = await db.OperationalProjects.AsNoTracking()
                .Where(project => project.Id == incident.OperationalProjectId).Select(project => project.Name).SingleAsync(),
            ["occurredAt"] = occurred.ToString("dd/MM/yyyy HH:mm"),
            ["location"] = incident.Location,
        };
    }

    private async Task<bool> TrySendAsync(int userId, HseViolation incident, Dictionary<string, string> data)
    {
        try
        {
            return await notifications.TryNotifyFromTemplateAsync(userId, Template, data, nameof(HseViolation), incident.Id,
                $"/admin/construction/hse?projectId={incident.OperationalProjectId}&violationId={incident.Id}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "HSE incident {ViolationId} alert to user {UserId} failed.", incident.Id, userId);
            return false;
        }
    }
}
