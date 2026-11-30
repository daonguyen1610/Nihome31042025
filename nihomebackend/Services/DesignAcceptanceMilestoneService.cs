using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// M-05 (NICON Góp ý lập trình v2): a signed BB-02 design acceptance opens the customer
/// collection milestone tied to that design stage, so Accounting sees it and bills it.
/// </summary>
public interface IDesignAcceptanceMilestoneService
{
    /// <summary>
    /// Marks the not-yet-opened milestones of the project's live customer contracts that
    /// are tied to <paramref name="review"/>'s stage as opened (due on the signing date when
    /// no due date was planned). Saves with the caller's transaction; returns what to notify.
    /// </summary>
    Task<IReadOnlyList<OpenedDesignMilestone>> OpenAsync(DesignReview review, int operationalProjectId, CancellationToken ct);

    /// <summary>Tells the contract owner and the responsible accountant; never throws.</summary>
    Task NotifyAsync(IReadOnlyList<OpenedDesignMilestone> opened, CancellationToken ct);
}

public sealed record OpenedDesignMilestone(
    int MilestoneId, int ContractId, string ContractNumber, string MilestoneName, DateTime DueDate,
    DesignReviewStage Stage, IReadOnlyList<int> RecipientUserIds);

public sealed class DesignAcceptanceMilestoneService(
    AppDbContext db,
    INotificationService notifications,
    ILogger<DesignAcceptanceMilestoneService> logger) : IDesignAcceptanceMilestoneService
{
    public const string TemplateCode = "crm.contract.milestone-opened-by-design";

    public async Task<IReadOnlyList<OpenedDesignMilestone>> OpenAsync(
        DesignReview review, int operationalProjectId, CancellationToken ct)
    {
        if (review.ClientAcceptanceSignedAt is not { } signedAt) return [];
        var milestones = await db.ContractPaymentMilestones
            .Include(item => item.Contract)
            .Where(item => item.OpensOnDesignStage == review.Stage && item.OpenedAt == null &&
                item.Status != PaymentMilestoneStatus.Paid &&
                item.Contract.OperationalProjectId == operationalProjectId &&
                item.Contract.Direction == ContractDirection.Upstream &&
                item.Contract.Status != ContractStatus.Draft && item.Contract.Status != ContractStatus.Cancelled &&
                item.Contract.Status != ContractStatus.Liquidated)
            .ToListAsync(ct);
        if (milestones.Count == 0) return [];

        var now = DateTime.UtcNow;
        // The signing instant is UTC; the due date is the calendar day users see (ADMIN time zone).
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var signedDay = DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(signedAt, DateTimeKind.Utc), zone).Date, DateTimeKind.Utc);
        var today = DisplaySettings.TodayIn(zone);
        var opened = new List<OpenedDesignMilestone>();
        foreach (var milestone in milestones)
        {
            milestone.OpenedAt = now;
            milestone.OpenedByDesignReviewId = review.Id;
            milestone.DueDate ??= signedDay;
            // The opening notice already tells the same people; skip the later due reminder.
            if (milestone.DueDate.Value.Date <= today) milestone.DueNotificationSentAt = now;
            milestone.UpdatedAt = now;
            var recipients = new[] { milestone.Contract.OwnerUserId, milestone.ResponsibleAccountantUserId }
                .Where(item => item.HasValue).Select(item => item!.Value).Distinct().ToList();
            opened.Add(new OpenedDesignMilestone(milestone.Id, milestone.ContractId, milestone.Contract.ContractNumber,
                milestone.Name, milestone.DueDate.Value, review.Stage, recipients));
        }
        logger.LogInformation("Design review {ReviewId} BB-02 opened {Count} collection milestones for project {ProjectId}.",
            review.Id, opened.Count, operationalProjectId);
        return opened;
    }

    public async Task NotifyAsync(IReadOnlyList<OpenedDesignMilestone> opened, CancellationToken ct)
    {
        foreach (var item in opened)
        {
            try
            {
                var recipients = await db.Users.AsNoTracking()
                    .Where(user => item.RecipientUserIds.Contains(user.Id) && user.IsActive)
                    .Select(user => user.Id).ToListAsync(ct);
                if (recipients.Count == 0)
                {
                    logger.LogWarning("Opened milestone {MilestoneId} has no active owner or accountant to notify.", item.MilestoneId);
                    continue;
                }
                await notifications.NotifyManyFromTemplateAsync(recipients, TemplateCode,
                    new Dictionary<string, string>
                    {
                        ["contractNumber"] = item.ContractNumber,
                        ["milestoneName"] = item.MilestoneName,
                        ["stage"] = NotificationService.Label($"designProjects.stage.{item.Stage}"),
                        ["dueDate"] = item.DueDate.ToString("dd/MM/yyyy"),
                    },
                    nameof(ContractPaymentMilestone), item.MilestoneId,
                    $"/admin/finance/contracts/{item.ContractId}?tab=schedule");
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Failed to notify opened milestone {MilestoneId}; the milestone stays open.",
                    item.MilestoneId);
            }
        }
    }
}
