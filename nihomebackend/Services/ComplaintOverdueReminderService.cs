using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Reminds once per open round that a PH-12 ticket is past its handling deadline (#748): the handler and their
/// delegates, or the people who assign tickets when nobody can handle it. A closed ticket is not reminded.
/// </summary>
public sealed class ComplaintOverdueReminderService(
    AppDbContext db, IPermissionService permissions, ILogger<ComplaintOverdueReminderService> logger)
{
    public const string NoticeTitleKey = "complaint.notice.overdue";

    public async Task<int> NotifyDueAsync(CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var due = await db.ProjectComplaints.Include(x => x.OperationalProject)
            .Where(x => x.Status != ComplaintStatus.Closed && x.DueOn < today && x.OverdueReminderSentAt == null
                && x.OperationalProject.Status != OperationalProjectStatus.Cancelled)
            .ToListAsync(ct);
        if (due.Count == 0) return 0;

        var assigners = await permissions.ActiveHoldersAsync(db, ProjectComplaintService.AssignPermission, ct);
        var handlers = await permissions.ActiveHoldersAsync(db, ProjectComplaintService.HandlePermission, ct);
        var reminded = 0;
        foreach (var ticket in due)
        {
            var recipients = ticket.Status != ComplaintStatus.New && ticket.AssigneeUserId is { } handlerId
                    && handlers.Contains(handlerId)
                ? await HandlerAndDelegatesAsync(ticket, handlerId, handlers, today, ct)
                : assigners.ToList();
            if (recipients.Count == 0)
            {
                logger.LogWarning("Complaint {ComplaintId} is overdue but nobody can be reminded; grant the complaint permissions.",
                    ticket.Id);
                continue;
            }
            foreach (var recipient in recipients)
                db.Notifications.Add(new Notification
                {
                    UserId = recipient,
                    Module = ProjectComplaintService.Module,
                    Title = NoticeTitleKey,
                    Body = $"{ticket.OperationalProject.Code}/{ProjectComplaintService.Code(ticket.Number)}",
                    LinkUrl = ProjectComplaintService.LinkPath(ticket.Id),
                    RefEntityType = nameof(ProjectComplaint),
                    RefEntityId = ticket.Id,
                });
            ticket.OverdueReminderSentAt = DateTime.UtcNow;
            reminded++;
        }
        // One save: the notices and the mark go together, and the row version stops a second worker sending again.
        await db.SaveChangesAsync(ct);
        return reminded;
    }

    private async Task<List<int>> HandlerAndDelegatesAsync(
        ProjectComplaint ticket, int handlerId, IReadOnlySet<int> handlers, DateOnly today, CancellationToken ct)
    {
        var delegates = (await ApprovalDelegationRules.ActiveForDelegatorAsync(db, handlerId, today, ct))
            .Where(x => ApprovalDelegationRules.Covers(x.Sources, PendingApprovalSources.Complaint)
                && handlers.Contains(x.DelegateUserId) && x.DelegateUserId != ticket.CreatedByUserId)
            .Select(x => x.DelegateUserId);
        return delegates.Prepend(handlerId).Distinct().ToList();
    }
}
