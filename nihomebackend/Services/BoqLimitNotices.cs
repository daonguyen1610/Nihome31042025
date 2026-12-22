using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// NICON answer 9: the people who can act hear that a BOQ line is running out. A line tells them once per level;
/// an approved variation creates new lines, so the notices start again. Over 100% is refused before it is saved.
/// </summary>
public static class BoqLimitNotices
{
    public const string YellowTemplate = "procurement.boq-limit.yellow";
    public const string OrangeTemplate = "procurement.boq-limit.orange";
    public const string SiteTeamPermission = "construction.variation-orders.create";
    public const string BuyerPermission = "proc.purchasing.be-buyer";
    public const string VariationViewPermission = "construction.variation-orders.view";

    /// <summary>Call after the request is committed. A failed notice is logged and never fails the submit.</summary>
    public static async Task SendAsync(AppDbContext db, IPermissionService permissions, INotificationService notifications,
        ILogger? logger, int projectId, IEnumerable<int> boqLineIds, CancellationToken ct)
    {
        try
        {
            var lineIds = boqLineIds.Distinct().ToList();
            var committed = await ResourceBoqCommitments.ReadAsync(db, lineIds, ct);
            var lines = await db.ProjectBoqLines.AsNoTracking().Where(line => lineIds.Contains(line.Id)).ToListAsync(ct);
            foreach (var line in lines)
                await SendForLineAsync(db, permissions, notifications, projectId, line, committed.GetValueOrDefault(line.Id), ct);
        }
        catch (Exception exception)
        {
            logger?.LogWarning(exception, "BOQ limit notice failed for project {ProjectId}.", projectId);
        }
    }

    private static async Task SendForLineAsync(AppDbContext db, IPermissionService permissions,
        INotificationService notifications, int projectId, ProjectBoqLine line, decimal used, CancellationToken ct)
    {
        var template = BoqLimitRules.Classify(line.ApprovedQuantity, used) switch
        {
            BoqUsageLevel.Yellow => YellowTemplate,
            BoqUsageLevel.Orange => OrangeTemplate,
            _ => null,
        };
        if (template is null) return;
        // A higher level already covers a lower one.
        if (await db.Notifications.AnyAsync(x => x.RefEntityType == EntityTypes.ProjectBoqLine && x.RefEntityId == line.Id &&
                (x.TemplateCode == template || x.TemplateCode == OrangeTemplate), ct))
            return;

        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.ProjectManagerUserId }).SingleAsync(ct);
        var now = DateTime.UtcNow;
        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.StartedAt <= now && (x.EndedAt == null || x.EndedAt > now))
            .Select(x => x.UserId).Distinct().ToListAsync(ct);
        var recipients = new HashSet<int>(await permissions.FilterByRolePermissionAsync(members, SiteTeamPermission, ct));
        if (template == OrangeTemplate)
        {
            recipients.UnionWith(await permissions.FilterByRolePermissionAsync(members, BuyerPermission, ct));
            if (project.ProjectManagerUserId is { } manager) recipients.Add(manager);
        }

        var data = new Dictionary<string, string>
        {
            ["itemCode"] = line.ItemCode,
            ["projectCode"] = project.Code,
            ["used"] = Shown(used),
            ["approved"] = Shown(line.ApprovedQuantity),
            ["unit"] = line.Unit,
        };
        var variationViewers = await permissions.FilterByRolePermissionAsync(recipients, VariationViewPermission, ct);
        var links = new (IEnumerable<int> Users, string Url)[]
        {
            (variationViewers, $"/admin/construction/variation-orders?projectId={projectId}"),
            (recipients.Except(variationViewers), $"/admin/procurement-control/projects/{projectId}/boq/{line.ProjectBoqRevisionId}"),
        };
        foreach (var (users, url) in links)
            await notifications.NotifyManyFromTemplateAsync(users.ToList(), template, data,
                EntityTypes.ProjectBoqLine, line.Id, url);
    }

    private static string Shown(decimal quantity) => quantity.ToString("#,##0.######", CultureInfo.InvariantCulture);
}
