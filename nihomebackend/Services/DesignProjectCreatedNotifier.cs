using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public interface IDesignProjectCreatedNotifier
{
    Task NotifyAsync(DesignProjectResponse dossier, int createdByUserId, string opportunityName, CancellationToken ct = default);
}

/// <summary>
/// Tells the people named on a new design dossier, and everyone who holds the receive-new permission,
/// that design work can start. Sales leave the lead empty, so the permission holders name it.
/// </summary>
public sealed class DesignProjectCreatedNotifier(
    AppDbContext db,
    INotificationService notifications,
    IPermissionService permissions,
    ILogger<DesignProjectCreatedNotifier> logger) : IDesignProjectCreatedNotifier
{
    public const string Template = "design-project.created";

    public async Task NotifyAsync(
        DesignProjectResponse dossier, int createdByUserId, string opportunityName, CancellationToken ct = default)
    {
        try
        {
            var named = new[] { dossier.DesignManagerUserId, dossier.DesignLeadUserId, dossier.ProjectManagerUserId }
                .Where(userId => userId.HasValue).Select(userId => userId!.Value);
            var members = await db.OperationalProjectMembers.AsNoTracking()
                .Where(member => member.DesignProjectId == dossier.Id && member.EndedAt == null && member.User.IsActive)
                .Select(member => member.UserId).ToListAsync(ct);
            var holders = await permissions.ActiveHoldersAsync(db, DesignProjectGrants.ReceiveNew, ct);
            var recipients = named.Concat(members).Concat(holders).Where(userId => userId != createdByUserId).Distinct().ToList();
            if (recipients.Count == 0) return;
            await notifications.NotifyManyFromTemplateAsync(recipients, Template,
                new Dictionary<string, string>
                {
                    ["projectCode"] = dossier.ProjectCode,
                    ["projectName"] = dossier.Name,
                    ["opportunityName"] = opportunityName,
                },
                "DesignProject", dossier.Id, $"/admin/design-projects/{dossier.Id}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Design dossier {DesignProjectId} was created but its team was not notified.", dossier.Id);
        }
    }
}
