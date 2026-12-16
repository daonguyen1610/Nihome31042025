using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Tells the holder of a machine and the people who handle service requests that a maintenance or calibration is coming
/// up and, later, that it is overdue (#524). The number of days is the ADMIN setting. Each due day is reminded once per kind.
/// </summary>
public sealed class EquipmentReminderService(AppDbContext db, IPermissionService permissions)
{
    public const string DueSoonTitleKey = "equipment.notice.dueSoon";
    public const string OverdueTitleKey = "equipment.notice.overdue";

    public async Task<int> NotifyDueAsync(CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var lastDay = today.AddDays(await SiteSettingsService.GetEquipmentReminderDaysAsync(db, ct));
        var candidates = await db.Equipment.AsNoTracking()
            .Where(x => x.Status != EquipmentStatus.Retired && x.NextServiceDueOn != null && x.NextServiceDueOn <= lastDay)
            .ToListAsync(ct);
        if (candidates.Count == 0) return 0;

        var ids = candidates.Select(x => x.Id).ToList();
        var sent = (await db.EquipmentReminders.AsNoTracking().Where(x => ids.Contains(x.EquipmentId))
                .Select(x => new { x.EquipmentId, x.DueOn, x.Kind }).ToListAsync(ct))
            .Select(x => (x.EquipmentId, x.DueOn, x.Kind)).ToHashSet();
        var due = candidates
            .Select(x => (Item: x, Kind: x.NextServiceDueOn < today ? EquipmentReminderKind.Overdue : EquipmentReminderKind.DueSoon))
            .Where(x => !sent.Contains((x.Item.Id, x.Item.NextServiceDueOn!.Value, x.Kind)))
            .ToList();
        if (due.Count == 0) return 0;

        var handlers = await permissions.ActiveHoldersAsync(db, EquipmentRules.HandlePermission, ct);
        var holderIds = due.Select(x => x.Item.HolderUserId).Distinct().ToList();
        var activeHolders = (await db.Users.AsNoTracking().Where(x => x.IsActive && holderIds.Contains(x.Id))
            .Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var reminded = 0;
        foreach (var (item, kind) in due)
        {
            var dueOn = item.NextServiceDueOn!.Value;
            var titleKey = kind == EquipmentReminderKind.Overdue ? OverdueTitleKey : DueSoonTitleKey;
            var recipients = handlers.ToHashSet();
            if (activeHolders.Contains(item.HolderUserId)) recipients.Add(item.HolderUserId);
            // Nobody to tell yet: leave it unrecorded, so it goes out once someone holds the right.
            if (recipients.Count == 0) continue;
            reminded++;
            foreach (var recipient in recipients)
                EquipmentRules.AddNotice(db, recipient, titleKey, item, nameof(Equipment), item.Id, $" · {dueOn:yyyy-MM-dd}");
            db.EquipmentReminders.Add(new EquipmentReminder { EquipmentId = item.Id, DueOn = dueOn, Kind = kind });
        }
        await db.SaveChangesAsync(ct);
        return reminded;
    }
}
