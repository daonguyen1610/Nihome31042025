using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Reminds the person an IFC release waits for once the step has passed its SLA. Sent reminders are recorded in
/// <see cref="CrmDueReminder"/> against the decision row that opened the step, so every opening reminds once.
/// </summary>
public sealed class IfcApprovalReminderService(
    AppDbContext db,
    INotificationService notifications,
    IPermissionService permissions,
    ILogger<IfcApprovalReminderService> logger,
    IfcReleaseEmails approvalEmails)
{
    public const string TemplateCode = "design-ifc.approval-overdue";

    public async Task SendOverdueAsync(DateTime utcNow, CancellationToken ct)
    {
        var waiting = await db.IfcReleases.AsNoTracking()
            .Where(release => (release.Status == IfcReleaseStatus.PendingCheck
                    || release.Status == IfcReleaseStatus.PendingApproval)
                && release.DesignProject.Status != DesignProjectStatus.Cancelled)
            .Select(release => new
            {
                release.Id,
                release.ReleaseNumber,
                release.Title,
                release.DesignProject.ProjectCode,
                DesignManagerUserId = release.DesignProject.ProjectManagerUserId,
                ProjectManagerUserId = release.DesignProject.OperationalProject != null
                    ? release.DesignProject.OperationalProject.ProjectManagerUserId
                    : null,
                release.ApprovalStepsJson,
                release.ApprovalStepIndex,
                release.CreatedByUserId,
                release.SubmittedByUserId,
                release.LinkOrigin,
                Decisions = release.Decisions.ToList(),
            }).ToListAsync(ct);
        if (waiting.Count == 0) return;
        var zone = await DisplaySettings.ZoneAsync(db, ct);

        foreach (var release in waiting)
        {
            var steps = QuoteApprovalChain.Read(release.ApprovalStepsJson);
            if (release.ApprovalStepIndex is not int index || index < 0 || index >= steps.Count) continue;
            var step = steps[index];
            if (step.StartedAt is not DateTime started ||
                !ApprovalDecisionRules.IfcIsOverdue(started, step.SlaHours, utcNow)) continue;
            // Only someone who can still decide is reminded; the author sees why nobody can on the release.
            if (ApprovalDecisionRules.IfcHolderOf(step, release.DesignManagerUserId, release.ProjectManagerUserId)
                    is not int holder ||
                ApprovalDecisionRules.IfcDecisionBlockOf(holder, release.CreatedByUserId, release.SubmittedByUserId,
                    holder) != IfcDecisionBlock.None ||
                ApprovalDecisionRules.IfcPersonAlreadyDecided(release.Decisions, holder) ||
                !await db.Users.AnyAsync(user => user.Id == holder && user.IsActive, ct) ||
                !await permissions.HasAsync(holder, "design.ifc.release", ct)) continue;
            // The send, or the approval of the step before, opened the current step.
            var opening = release.Decisions
                .Where(d => d.Action is IfcReleaseDecisionActions.Submit or IfcReleaseDecisionActions.Approve)
                .MaxBy(d => d.Id);
            if (opening is null) continue;

            var due = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(started.AddHours(step.SlaHours), DateTimeKind.Utc), zone);
            var dueAt = due.ToString("dd/MM/yyyy HH:mm");
            var record = new CrmDueReminder
            {
                Kind = CrmDueReminderKinds.IfcApprovalOverdue,
                EntityId = opening.Id,
                DueDate = DateOnly.FromDateTime(due),
            };
            if (await db.CrmDueReminders.AnyAsync(sent => sent.Kind == record.Kind &&
                    sent.EntityId == record.EntityId && sent.DueDate == record.DueDate, ct)) continue;
            db.CrmDueReminders.Add(record);
            // Queued with the claim, so a run that loses the claim (unique key) leaves no email behind.
            if (release.SubmittedByUserId is int sender)
            {
                try
                {
                    await approvalEmails.EnqueueOverdueAsync(release.Id, release.ReleaseNumber, release.Title,
                        release.ProjectCode, holder, sender, release.CreatedByUserId, step.Name,
                        dueAt, release.LinkOrigin, ct);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // The in-app reminder still goes out; one bad release must not stop the others.
                    logger.LogWarning(exception,
                        "IFC release {Id} overdue email was not queued. Remind the approver.", release.Id);
                }
            }
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException exception)
            {
                db.ChangeTracker.Clear();
                // Another run claimed this reminder first (unique key).
                if (await db.CrmDueReminders.AnyAsync(sent => sent.Kind == record.Kind &&
                        sent.EntityId == record.EntityId && sent.DueDate == record.DueDate, ct)) continue;
                // Otherwise the email row failed: keep the claim so the in-app reminder still goes out once.
                logger.LogWarning(exception,
                    "IFC release {Id} overdue email could not be saved; reminding in the app only.", release.Id);
                db.CrmDueReminders.Add(new CrmDueReminder
                {
                    Kind = record.Kind,
                    EntityId = record.EntityId,
                    DueDate = record.DueDate,
                });
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    db.ChangeTracker.Clear();
                    continue;
                }
            }
            try
            {
                await notifications.NotifyFromTemplateAsync(holder, TemplateCode, new Dictionary<string, string>
                {
                    ["releaseNumber"] = release.ReleaseNumber,
                    ["title"] = release.Title,
                    ["projectCode"] = release.ProjectCode,
                    ["stepName"] = step.Name,
                    ["dueAt"] = dueAt,
                }, refEntityType: "IfcRelease", refEntityId: release.Id,
                    linkUrl: $"/admin/ifc-releases/{release.Id}");
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception,
                    "IFC release {Id} overdue reminder was recorded but the notification failed. Remind the approver.",
                    release.Id);
            }
        }
    }
}

/// <summary>Runs the IFC overdue reminders at startup and then every 15 minutes.</summary>
public sealed class IfcApprovalReminderWorker(IServiceScopeFactory scopes,
    ILogger<IfcApprovalReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IfcApprovalReminderService>()
                    .SendOverdueAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(error, "IFC approval reminders failed; retrying on the next interval."); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
