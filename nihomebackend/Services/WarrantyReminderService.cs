using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Tells a project's manager and the owners of its construction sale contracts that the warranty ends soon (#529).
/// The number of days is the ADMIN setting. Each approved gate 6 sends it once.
/// </summary>
public sealed class WarrantyReminderService(AppDbContext db)
{
    public const string NoticeTitleKey = "projectClosure.notice.warrantyEnding";

    public async Task<int> NotifyDueAsync(CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var lastDay = today.AddDays(await SiteSettingsService.GetWarrantyReminderDaysAsync(db, ct));
        var due = await db.ProjectClosureGates.Include(x => x.OperationalProject)
            .Where(x => x.Gate == ProjectClosureGateKind.HandoverSettlement && x.Status == ProjectClosureGateStatus.Approved
                && x.WarrantyReminderSentAt == null && x.WarrantyEndsOn >= today && x.WarrantyEndsOn <= lastDay
                && x.OperationalProject.Status != OperationalProjectStatus.Completed
                && x.OperationalProject.Status != OperationalProjectStatus.Cancelled)
            .ToListAsync(ct);

        foreach (var gate in due)
        {
            var project = gate.OperationalProject;
            var owners = (await db.Contracts.AsNoTracking()
                    .Where(x => x.OperationalProjectId == project.Id && x.Direction == ContractDirection.Upstream
                        && x.Status != ContractStatus.Cancelled && x.OwnerUserId != null)
                    .Select(x => new { x.Type, OwnerUserId = x.OwnerUserId!.Value }).ToListAsync(ct))
                .Where(x => ContractTypes.WithConstructionScope.Contains(x.Type)).Select(x => x.OwnerUserId);
            foreach (var recipient in owners.Select(id => (int?)id).Append(project.ProjectManagerUserId).OfType<int>().Distinct())
                db.Notifications.Add(new Notification
                {
                    UserId = recipient,
                    Module = ProjectClosureService.Module,
                    Title = NoticeTitleKey,
                    Body = $"{project.Code} · {gate.WarrantyEndsOn:yyyy-MM-dd}",
                    LinkUrl = $"/admin/operational-projects/{project.Id}?tab=closure",
                    RefEntityType = nameof(ProjectClosureGate),
                    RefEntityId = gate.Id,
                });
            gate.WarrantyReminderSentAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return due.Count;
    }
}
