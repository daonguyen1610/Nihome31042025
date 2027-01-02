using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Reminds the creator of a material sample slip once the owner or consultant is late with an answer (PH-06).
/// Each sent reminder is recorded in <see cref="CrmDueReminder"/> against the submission round, so every
/// submission reminds once, on the first day it is late.
/// </summary>
public sealed class MaterialSampleReminderService(
    AppDbContext db,
    INotificationService notifications,
    IPermissionService permissions,
    IProjectAccessService access,
    ILogger<MaterialSampleReminderService> logger)
{
    public const string TemplateCode = "construction.materialSample.overdue";
    public const string PreparationAssignedTemplate = "construction.materialSample.preparationAssigned";
    public const string PreparationOverdueTemplate = "construction.materialSample.preparationOverdue";
    public const string ViewPermission = "construction.material-samples.view";

    public async Task SendOverdueAsync(CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var today = DisplaySettings.TodayIn(zone);
        var late = await db.MaterialSampleRounds.AsNoTracking()
            .Where(round => round.MaterialSample.Status == MaterialSampleStatus.Submitted && round.Result == null &&
                round.NeedByDate < today &&
                round.MaterialSample.OperationalProject.Status != OperationalProjectStatus.Completed &&
                round.MaterialSample.OperationalProject.Status != OperationalProjectStatus.Cancelled)
            .Select(round => new
            {
                RoundId = round.Id,
                round.NeedByDate,
                SampleId = round.MaterialSampleId,
                round.MaterialSample.Number,
                FirstName = round.MaterialSample.Lines.OrderBy(x => x.LineNumber).Select(x => x.Name).First(),
                LineCount = round.MaterialSample.Lines.Count,
                ProjectId = round.MaterialSample.OperationalProjectId,
                ProjectCode = round.MaterialSample.OperationalProject.Code,
                CreatorId = round.MaterialSample.CreatedByUserId,
            }).ToListAsync(ct);

        foreach (var item in late)
        {
            // Only someone who can still open the slip is reminded, so the link never ends in a 404.
            if (!await db.Users.AnyAsync(user => user.Id == item.CreatorId && user.IsActive, ct) ||
                !await permissions.HasAsync(item.CreatorId, ViewPermission, ct) ||
                !await access.CanViewOperationalProjectAsync(item.CreatorId, item.ProjectId, ct))
            {
                // Nothing is recorded, so the reminder is sent once the creator regains access.
                logger.LogWarning("Material sample {Id} is overdue but its creator cannot open it. Ask a project manager to follow it up.", item.SampleId);
                continue;
            }
            var record = new CrmDueReminder
            {
                Kind = CrmDueReminderKinds.MaterialSampleOverdue,
                EntityId = item.RoundId,
                DueDate = DateOnly.FromDateTime(item.NeedByDate),
            };
            if (await db.CrmDueReminders.AnyAsync(sent => sent.Kind == record.Kind &&
                    sent.EntityId == record.EntityId && sent.DueDate == record.DueDate, ct)) continue;
            db.CrmDueReminders.Add(record);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Another run claimed this reminder first (unique key).
                db.Entry(record).State = EntityState.Detached;
                continue;
            }
            try
            {
                await notifications.NotifyFromTemplateAsync(item.CreatorId, TemplateCode, new Dictionary<string, string>
                {
                    ["code"] = MaterialSampleService.Code(item.Number),
                    ["name"] = MaterialSampleService.Summary(item.FirstName, item.LineCount),
                    ["projectCode"] = item.ProjectCode,
                    ["needByDate"] = item.NeedByDate.ToString("dd/MM/yyyy"),
                }, refEntityType: nameof(MaterialSample), refEntityId: item.SampleId,
                    linkUrl: $"/admin/construction/material-samples?projectId={item.ProjectId}&id={item.SampleId}");
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception,
                    "Material sample {Id} overdue reminder was recorded but the notification failed. Remind the creator.", item.SampleId);
            }
        }
        await SendPreparationOverdueAsync(today, ct);
    }

    private async Task SendPreparationOverdueAsync(DateTime today, CancellationToken ct)
    {
        var late = await db.MaterialSamples.AsNoTracking()
            .Where(sample => sample.Status == MaterialSampleStatus.Draft && sample.SampleNeededOn < today &&
                sample.SampleBuyer != null && sample.SampleBuyer.IsActive &&
                sample.OperationalProject.Status != OperationalProjectStatus.Completed &&
                sample.OperationalProject.Status != OperationalProjectStatus.Cancelled)
            .Select(sample => new
            {
                sample.Id, sample.Number, sample.OperationalProjectId,
                BuyerId = sample.SampleBuyerUserId!.Value, NeededOn = sample.SampleNeededOn!.Value,
            }).ToListAsync(ct);
        if (late.Count == 0) return;
        var buyers = await permissions.FilterByRolePermissionsAsync(
            late.Select(item => item.BuyerId).Distinct().ToArray(), MaterialSampleService.BuyerPermissions, ct);
        foreach (var item in late.Where(item => buyers.Contains(item.BuyerId)))
        {
            if (!await access.CanViewOperationalProjectAsync(item.BuyerId, item.OperationalProjectId, ct))
                continue;
            var record = new CrmDueReminder
            {
                Kind = CrmDueReminderKinds.MaterialSampleNeededOverdue,
                EntityId = item.Id,
                DueDate = DateOnly.FromDateTime(item.NeededOn),
            };
            if (await db.CrmDueReminders.AnyAsync(sent => sent.Kind == record.Kind &&
                    sent.EntityId == record.EntityId && sent.DueDate == record.DueDate, ct)) continue;
            db.CrmDueReminders.Add(record);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // The same reminder can be claimed by several workers.
                db.Entry(record).State = EntityState.Detached;
                continue;
            }
            try
            {
                await notifications.TryNotifyFromTemplateAsync(item.BuyerId, PreparationOverdueTemplate, new Dictionary<string, string>
                {
                    ["code"] = MaterialSampleService.Code(item.Number),
                    ["sampleNeededOn"] = item.NeededOn.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture),
                }, refEntityType: nameof(MaterialSample), refEntityId: item.Id,
                    linkUrl: $"/admin/construction/material-samples?projectId={item.OperationalProjectId}&id={item.Id}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Material sample {SampleId} preparation reminder was recorded but the notification failed.", item.Id);
            }
        }
    }
}

/// <summary>Runs the material sample overdue reminders at startup and then every 15 minutes.</summary>
public sealed class MaterialSampleReminderWorker(IServiceScopeFactory scopes,
    ILogger<MaterialSampleReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<MaterialSampleReminderService>().SendOverdueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(error, "Material sample reminders failed; retrying on the next interval."); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
