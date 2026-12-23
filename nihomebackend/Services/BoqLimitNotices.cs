using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// NICON answer 9: the people who can act hear that a BOQ line is running out. A line tells them once per level;
/// an approved variation creates new lines, so the notices start again. What goes over 100% waits (see BoqExcess).
/// </summary>
public static class BoqLimitNotices
{
    public const string YellowTemplate = "procurement.boq-limit.yellow";
    public const string OrangeTemplate = "procurement.boq-limit.orange";
    public const string RedTemplate = "procurement.boq-limit.red";
    public const string ReleasedTemplate = "procurement.boq-limit.released";
    public const string CmReviewPermission = "construction.variation-orders.cm-review";
    public const string SiteTeamPermission = "construction.variation-orders.create";
    public const string VariationViewPermission = "construction.variation-orders.view";
    public const string MaterialViewPermission = "proc.material-requests.view";
    public const string ResourceViewPermission = "construction.resource-request.view";
    public const string BoqViewPermission = "proc.boq.view";

    private sealed record Audience(
        string ProjectCode, HashSet<int> SiteTeam, HashSet<int> Escalation, HashSet<int> Forecasters);

    /// <summary>Call after the request is committed. A failed notice is logged and never fails the submit.</summary>
    public static async Task SendAsync(AppDbContext db, IPermissionService permissions, INotificationService notifications,
        ILogger? logger, int projectId, IEnumerable<int> boqLineIds, IReadOnlySet<int>? toldRed = null)
    {
        // The request is already committed: a client that disconnects must not cancel the notice.
        var ct = CancellationToken.None;
        try
        {
            var lineIds = boqLineIds.Distinct().ToList();
            var committed = await ResourceBoqCommitments.ReadAsync(db, lineIds, ct);
            var due = (await db.ProjectBoqLines.AsNoTracking().Where(line => lineIds.Contains(line.Id)).ToListAsync(ct))
                .Select(line => (Line: line, Used: committed.GetValueOrDefault(line.Id)))
                .Select(x => (x.Line, x.Used, Template: TemplateFor(x.Line.ApprovedQuantity, x.Used)))
                .Where(x => x.Template is not null)
                .ToList();
            if (due.Count == 0) return;

            var audience = await ReadAudienceAsync(db, permissions, projectId, ct);
            var dueIds = due.Select(x => (int?)x.Line.Id).ToList();
            // shortcut: check then insert without a lock; two submits crossing a level together may both send.
            var sent = await db.Notifications.AsNoTracking()
                .Where(x => x.RefEntityType == EntityTypes.ProjectBoqLine && dueIds.Contains(x.RefEntityId))
                .Select(x => new { x.RefEntityId, x.UserId, x.TemplateCode })
                .ToListAsync(ct);
            foreach (var (line, used, template) in due)
            {
                // #740: from Orange the people who record the forecast hear it too.
                var forecasters = template == OrangeTemplate ? audience.Forecasters : [];
                var recipients = template == OrangeTemplate
                    ? audience.SiteTeam.Union(audience.Escalation).Union(forecasters).ToHashSet()
                    : audience.SiteTeam.ToHashSet();
                // A higher level already covers a lower one.
                recipients.ExceptWith(sent
                    .Where(x => x.RefEntityId == line.Id && (x.TemplateCode == template || x.TemplateCode == OrangeTemplate))
                    .Select(x => x.UserId));
                // Someone just told that a request waits for a VO does not also need "almost used up".
                if (template == OrangeTemplate && toldRed is not null) recipients.ExceptWith(toldRed);
                if (recipients.Count == 0) continue;
                await NotifyAsync(permissions, notifications, projectId, audience.ProjectCode, line, used, template!,
                    recipients, forecasters, ct);
            }
        }
        catch (Exception exception)
        {
            logger?.LogWarning(exception, "BOQ limit notice failed for project {ProjectId}.", projectId);
        }
    }

    /// <summary>
    /// #740: part of a request has to wait for a variation order. Each person hears it once per waiting request.
    /// Call after the request is committed. Returns everyone who has been told.
    /// </summary>
    public static async Task<HashSet<int>> SendRedAsync(AppDbContext db, IPermissionService permissions,
        INotificationService notifications, ILogger? logger, int projectId, string refEntityType, int refEntityId,
        string requestCode, IReadOnlyCollection<int> boqLineIds, string url, string viewPermission)
    {
        var ct = CancellationToken.None;
        try
        {
            var audience = await ReadAudienceAsync(db, permissions, projectId, ct);
            // CM reviewers hold the permission company-wide, and a membership may be ending:
            // only those who may open this project hear about it.
            var access = new ProjectAccessService(db, permissions);
            var recipients = new HashSet<int>();
            foreach (var userId in audience.SiteTeam.Union(audience.Escalation).Union(audience.Forecasters)
                         .Union(await permissions.ActiveHoldersAsync(db, CmReviewPermission, ct)))
                if (await access.CanViewOperationalProjectAsync(userId, projectId, ct)) recipients.Add(userId);
            // shortcut: check then insert, as for the levels above; two sends for one request in the same instant may both go.
            var sent = await db.Notifications.AsNoTracking()
                .Where(x => x.TemplateCode == RedTemplate && x.RefEntityType == refEntityType && x.RefEntityId == refEntityId)
                .Select(x => x.UserId)
                .ToListAsync(ct);
            var due = recipients.Except(sent).ToList();
            if (due.Count == 0) return recipients;
            // A switched-off template sends nothing: nobody new counts as told, so Orange still goes.
            if (!await db.NotificationTemplates.AsNoTracking().AnyAsync(x => x.Code == RedTemplate && x.IsActive, ct))
                return recipients.Intersect(sent).ToHashSet();
            var lines = await db.ProjectBoqLines.AsNoTracking().Where(x => boqLineIds.Contains(x.Id))
                .OrderBy(x => x.ItemCode).Select(x => new { x.ItemCode, x.ProjectBoqRevisionId }).ToListAsync(ct);
            var data = new Dictionary<string, string>
            {
                ["projectCode"] = audience.ProjectCode,
                ["requestCode"] = requestCode,
                ["itemCodes"] = string.Join(", ", lines.Select(x => x.ItemCode)),
            };
            // Each person gets a page they can open: the request, else the variation orders, else the BOQ.
            var viewers = await permissions.FilterByRolePermissionAsync(due, viewPermission, ct);
            var others = due.Except(viewers).ToList();
            var variationViewers = await permissions.FilterByRolePermissionAsync(others, VariationViewPermission, ct);
            var rest = others.Except(variationViewers).ToList();
            var boqViewers = await permissions.FilterByRolePermissionAsync(rest, BoqViewPermission, ct);
            var links = new (IEnumerable<int> Users, string? Url)[]
            {
                (viewers, url),
                (variationViewers, $"/admin/construction/variation-orders?projectId={projectId}"),
                (boqViewers,
                    $"/admin/procurement-control/projects/{projectId}/boq/{lines.FirstOrDefault()?.ProjectBoqRevisionId}"),
                // Nothing they may open: the notice still tells them, without a link.
                (rest.Except(boqViewers), null),
            };
            // Only those actually told skip the Orange notice; a failed group does not stop the next one.
            var told = recipients.Intersect(sent).ToHashSet();
            foreach (var (users, link) in links)
            {
                var group = users.ToList();
                try
                {
                    await notifications.NotifyManyFromTemplateAsync(group, RedTemplate, data,
                        refEntityType, refEntityId, link);
                    told.UnionWith(group);
                }
                catch (Exception exception)
                {
                    logger?.LogWarning(exception, "BOQ excess notice failed for request {RequestCode}.", requestCode);
                }
            }
            return told;
        }
        catch (Exception exception)
        {
            logger?.LogWarning(exception, "BOQ excess notice failed for request {RequestCode}.", requestCode);
            return [];
        }
    }

    /// <summary>
    /// #740: tells the creators of waiting requests that a variation order was approved. Call after commit.
    /// A creator who may no longer open the project hears nothing; one failure does not stop the others.
    /// </summary>
    public static async Task SendReleasedAsync(AppDbContext db, IPermissionService permissions,
        INotificationService notifications, ILogger? logger, int projectId,
        IReadOnlyCollection<BoqExcess.Released> released)
    {
        var ct = CancellationToken.None;
        var access = new ProjectAccessService(db, permissions);
        foreach (var request in released)
        {
            try
            {
                if (!await access.CanViewOperationalProjectAsync(request.CreatorUserId, projectId, ct)) continue;
                var projectCode = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
                    .Select(x => x.Code).SingleAsync(ct);
                var viewers = await permissions.FilterByRolePermissionAsync(
                    [request.CreatorUserId], request.ViewPermission, ct);
                await notifications.NotifyFromTemplateAsync(request.CreatorUserId, ReleasedTemplate,
                    new Dictionary<string, string> { ["projectCode"] = projectCode, ["requestCode"] = request.Code },
                    refEntityType: request.EntityType, refEntityId: request.EntityId,
                    linkUrl: viewers.Contains(request.CreatorUserId) ? request.Url : null);
            }
            catch (Exception exception)
            {
                logger?.LogWarning(exception, "BOQ released notice failed for request {RequestCode}.", request.Code);
            }
        }
    }

    private static string? TemplateFor(decimal approved, decimal used) => BoqLimitRules.Classify(approved, used) switch
    {
        BoqUsageLevel.Yellow => YellowTemplate,
        BoqUsageLevel.Orange => OrangeTemplate,
        _ => null,
    };

    private static async Task<Audience> ReadAudienceAsync(AppDbContext db, IPermissionService permissions,
        int projectId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.ProjectManagerUserId }).SingleAsync(ct);
        var now = DateTime.UtcNow;
        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.StartedAt <= now && (x.EndedAt == null || x.EndedAt > now))
            .Select(x => x.UserId).Distinct().ToListAsync(ct);
        var siteTeam = (await permissions.FilterByRolePermissionAsync(members, SiteTeamPermission, ct)).ToHashSet();
        var escalation = (await permissions.FilterByRolePermissionAsync(members, ProcurementService.BuyerPermission, ct))
            .ToHashSet();
        if (project.ProjectManagerUserId is { } manager) escalation.Add(manager);
        var access = new ProjectAccessService(db, permissions);
        var forecasters = new HashSet<int>();
        // Recording takes the BOQ view permission too; without it the notice link would be refused.
        var holders = await permissions.FilterByRolePermissionAsync(members, ProcurementService.ForecastPermission, ct);
        foreach (var userId in await permissions.FilterByRolePermissionAsync(holders.ToList(), BoqViewPermission, ct))
            if (await access.CanViewOperationalProjectAsync(userId, projectId, ct)) forecasters.Add(userId);
        return new Audience(project.Code, siteTeam, escalation, forecasters);
    }

    private static async Task NotifyAsync(IPermissionService permissions, INotificationService notifications, int projectId,
        string projectCode, ProjectBoqLine line, decimal used, string template, HashSet<int> recipients,
        HashSet<int> forecasters, CancellationToken ct)
    {
        var data = new Dictionary<string, string>
        {
            ["itemCode"] = line.ItemCode,
            ["projectCode"] = projectCode,
            ["used"] = Shown(used),
            ["approved"] = Shown(line.ApprovedQuantity),
            ["unit"] = line.Unit,
        };
        // Whoever records the forecast goes to the BOQ page, where it is recorded.
        var variationViewers = await permissions.FilterByRolePermissionAsync(
            recipients.Except(forecasters).ToList(), VariationViewPermission, ct);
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
