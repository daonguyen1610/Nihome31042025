using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record PaymentDemandResponse(
    int Id, int MilestoneId, PaymentDemandKind Kind, string FileName, DateTime DueDate, DateTime CreatedAt,
    DateTime? SentDate, string? SentByName);

public sealed record PaymentDemandFile(string FileName, byte[] Content);

public interface IPaymentDemandService
{
    Task GenerateDueAsync(CancellationToken ct = default);
    Task<IReadOnlyList<PaymentDemandResponse>> ListAsync(int contractId, CancellationToken ct);
    Task<PaymentDemandFile?> GetFileAsync(int contractId, int id, CancellationToken ct);
    Task<PaymentDemandResponse?> MarkSentAsync(int contractId, int id, DateTime sentDate, int userId, CancellationToken ct);
}

public sealed class PaymentDemandService(
    AppDbContext db,
    IPaymentDemandTemplateService templates,
    INotificationService notifications,
    IPermissionService permissions,
    ILogger<PaymentDemandService> logger) : IPaymentDemandService
{
    /// <summary>A customer is only asked for money under a signed contract that still stands.</summary>
    public static readonly ContractStatus[] Receivable =
        [ContractStatus.Signed, ContractStatus.InProgress, ContractStatus.OnHold, ContractStatus.Settled];

    /// <summary>Left on the document for the accountant to fill in by hand.</summary>
    private const string Blank = "……";


    public async Task GenerateDueAsync(CancellationToken ct = default)
    {
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        var settings = await db.SiteSettings.AsNoTracking()
            .Select(item => new { item.PaymentNoticeOverdueDays, item.PaymentLetterOverdueDays })
            .FirstOrDefaultAsync(ct);
        var noticeDays = settings?.PaymentNoticeOverdueDays ?? SiteSettings.DefaultPaymentNoticeOverdueDays;
        var letterDays = settings?.PaymentLetterOverdueDays ?? SiteSettings.DefaultPaymentLetterOverdueDays;
        var noticeLimit = today.AddDays(1 - noticeDays);
        var letterLimit = today.AddDays(1 - letterDays);

        // Every candidate is visited: a cap would let records that keep failing starve the newer ones.
        var ids = await Overdue(today)
            .Where(item =>
                item.DueDate < noticeLimit && !item.DemandDocuments.Any(doc => doc.Kind == PaymentDemandKind.Notice) ||
                item.DueDate < letterLimit && !item.DemandDocuments.Any(doc => doc.Kind == PaymentDemandKind.Letter))
            .OrderBy(item => item.DueDate)
            .Select(item => item.Id)
            .ToListAsync(ct);

        foreach (var id in ids)
        {
            // A tracked contract from the previous instalment would be quoted with its old figures.
            db.ChangeTracker.Clear();
            try
            {
                await CreateAsync(id, today, noticeDays, letterDays, ct);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // One broken record must not hold back the instalments behind it.
                logger.LogError(error, "Payment demand documents for contract milestone {MilestoneId} failed.", id);
            }
        }
    }

    public async Task<IReadOnlyList<PaymentDemandResponse>> ListAsync(int contractId, CancellationToken ct) =>
        await Project(db.PaymentDemandDocuments.AsNoTracking()
                .Where(item => item.Milestone.ContractId == contractId)
                .OrderBy(item => item.Milestone.Order).ThenBy(item => item.CreatedAt))
            .ToListAsync(ct);

    public Task<PaymentDemandFile?> GetFileAsync(int contractId, int id, CancellationToken ct) =>
        db.PaymentDemandDocuments.AsNoTracking()
            .Where(item => item.Id == id && item.Milestone.ContractId == contractId)
            .Select(item => new PaymentDemandFile(item.FileName, item.Content))
            .SingleOrDefaultAsync(ct);

    public async Task<PaymentDemandResponse?> MarkSentAsync(
        int contractId, int id, DateTime sentDate, int userId, CancellationToken ct)
    {
        var document = await db.PaymentDemandDocuments
            .SingleOrDefaultAsync(item => item.Id == id && item.Milestone.ContractId == contractId, ct);
        if (document is null) return null;

        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var created = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(document.CreatedAt, DateTimeKind.Utc), zone).Date;
        if (sentDate.Date < created || sentDate.Date > DisplaySettings.TodayIn(zone))
            throw new PaymentDemandException("PAYMENT_DEMAND_SENT_DATE_INVALID", "sentDate",
                $"Ngày gửi phải từ {Day(created)} đến hôm nay.");

        document.SentDate = sentDate.Date;
        document.SentByUserId = userId;
        await db.SaveChangesAsync(ct);
        return await Project(db.PaymentDemandDocuments.AsNoTracking().Where(item => item.Id == id)).SingleAsync(ct);
    }

    private IQueryable<PaymentDemandResponse> Project(IQueryable<PaymentDemandDocument> query) =>
        query.Select(item => new PaymentDemandResponse(
            item.Id, item.ContractPaymentMilestoneId, item.Kind, item.FileName, item.DueDate, item.CreatedAt,
            item.SentDate,
            db.Users.Where(user => user.Id == item.SentByUserId).Select(user => user.FullName).FirstOrDefault()));

    private IQueryable<ContractPaymentMilestone> Overdue(DateTime today) =>
        db.ContractPaymentMilestones.Where(item =>
            item.DueDate < today && item.Status != PaymentMilestoneStatus.Paid &&
            (item.OpensOnDesignStage == null || item.OpenedAt != null) &&
            item.Contract.Direction == ContractDirection.Upstream &&
            Receivable.Contains(item.Contract.Status));

    private async Task CreateAsync(int milestoneId, DateTime today, int noticeDays, int letterDays, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var milestone = await Overdue(today)
            .Include(item => item.DemandDocuments)
            .Include(item => item.Contract).ThenInclude(contract => contract.Customer)
            .Include(item => item.Contract).ThenInclude(contract => contract.OperationalProject)
            .SingleOrDefaultAsync(item => item.Id == milestoneId, ct);
        if (milestone?.DueDate is not { } due) return;

        var daysOverdue = (today - due.Date).Days;
        var missing = new[] { (Kind: PaymentDemandKind.Notice, Days: noticeDays), (Kind: PaymentDemandKind.Letter, Days: letterDays) }
            .Where(rule => daysOverdue >= rule.Days && milestone.DemandDocuments.All(doc => doc.Kind != rule.Kind))
            .Select(rule => rule.Kind)
            .ToList();
        if (missing.Count == 0) return;

        // A letter asks for what the whole contract still owes, never for more.
        var schedule = await db.ContractPaymentMilestones.AsNoTracking().Include(x => x.Receipts)
            .Where(item => item.ContractId == milestone.ContractId)
            .ToListAsync(ct);
        var approved = milestone.Contract.SettlementValue is null
            ? await PaymentCeilings.PlannedAsync(db, milestone.ContractId, 0m, ct)
            : 0m;
        var owed = CashRules.Outstanding(milestone.Contract, schedule,
            CashRules.Cap(milestone.Contract, approved));
        if (owed[milestone.Id] <= 0) return;

        var overdue = (await Overdue(today).AsNoTracking()
                .Where(item => item.ContractId == milestone.ContractId)
                .OrderBy(item => item.Order)
                .ToListAsync(ct))
            .Where(item => owed[item.Id] > 0).ToList();
        var values = Values(milestone, overdue, owed, today);
        foreach (var kind in missing)
        {
            var template = await templates.GetAsync(kind, ct);
            milestone.DemandDocuments.Add(new PaymentDemandDocument
            {
                Kind = kind,
                DueDate = due,
                FileName = FileName(kind, milestone),
                Content = PaymentDemandRenderer.Render(template.Content, values),
            });
        }

        await db.SaveChangesAsync(ct);
        await NotifyAsync(milestone, missing, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("Created {Count} payment demand documents for contract milestone {MilestoneId}.",
            missing.Count, milestone.Id);
    }

    private async Task NotifyAsync(
        ContractPaymentMilestone milestone, IReadOnlyList<PaymentDemandKind> kinds, CancellationToken ct)
    {
        var recipients = await RecipientsAsync(milestone, ct);
        if (recipients.Count == 0)
        {
            logger.LogWarning("Payment demand for contract milestone {MilestoneId} has no active recipient.",
                milestone.Id);
            return;
        }

        foreach (var kind in kinds)
        {
            await notifications.NotifyManyFromTemplateAsync(
                recipients,
                kind == PaymentDemandKind.Notice ? "crm.contract.payment-notice" : "crm.contract.payment-letter",
                new Dictionary<string, string>
                {
                    ["contractNumber"] = milestone.Contract.ContractNumber,
                    ["milestoneName"] = milestone.Name,
                    ["dueDate"] = Day(milestone.DueDate!.Value),
                },
                nameof(ContractPaymentMilestone),
                milestone.Id,
                // Not the finance path: it needs view-all rights the contract's sales person lacks.
                $"/admin/contracts/{milestone.ContractId}?tab=schedule");
        }
    }

    /// <summary>The contract's sales person and the milestone's accountant; without one, every payment manager.</summary>
    private async Task<IReadOnlyList<int>> RecipientsAsync(ContractPaymentMilestone milestone, CancellationToken ct)
    {
        var candidates = new[] { milestone.Contract.OwnerUserId, milestone.ResponsibleAccountantUserId };
        var recipients = await db.Users.AsNoTracking()
            .Where(user => candidates.Contains(user.Id) && user.IsActive)
            .Select(user => user.Id)
            .ToListAsync(ct);
        if (milestone.ResponsibleAccountantUserId is int accountant && recipients.Contains(accountant))
            return recipients;

        var everyone = await db.Users.AsNoTracking().Where(user => user.IsActive).Select(user => user.Id).ToListAsync(ct);
        var managers = await permissions.FilterByRolePermissionAsync(everyone, "finance.payments.manage", ct);
        return recipients.Union(managers).ToList();
    }

    private static Dictionary<string, string> Values(
        ContractPaymentMilestone milestone, IReadOnlyList<ContractPaymentMilestone> overdue,
        IReadOnlyDictionary<int, decimal> owed, DateTime today)
    {
        var contract = milestone.Contract;
        string Amount(ContractPaymentMilestone item) =>
            owed[item.Id].ToString("#,##0.##", CultureInfo.InvariantCulture);
        string Lines(string format) => string.Join('\n', overdue.Select(item => string.Format(
            CultureInfo.InvariantCulture, format, item.Order, item.Name, Day(item.DueDate!.Value),
            (today - item.DueDate.Value.Date).Days, Amount(item), contract.Currency)));

        return new Dictionary<string, string>
        {
            ["customerName"] = contract.Customer.Name,
            ["contractNumber"] = contract.ContractNumber,
            ["signedDate"] = contract.SignedDate is { } signed ? Day(signed) : Blank,
            ["contractEndDate"] = contract.EndDate is { } end ? Day(end) : Blank,
            ["contractValue"] = contract.Value.ToString("#,##0.##", CultureInfo.InvariantCulture),
            ["currency"] = contract.Currency,
            ["projectName"] = contract.OperationalProject?.Name ?? Blank,
            ["milestoneOrder"] = milestone.Order.ToString(CultureInfo.InvariantCulture),
            ["milestoneName"] = milestone.Name,
            ["amount"] = Amount(milestone),
            ["dueDate"] = Day(milestone.DueDate!.Value),
            ["daysOverdue"] = (today - milestone.DueDate.Value.Date).Days.ToString("#,##0", CultureInfo.InvariantCulture),
            ["issueDate"] = Day(today),
            ["overdueList"] = Lines("Thanh toán khối lượng đợt {0} ({1}), hạn {2}, quá hạn {3} ngày: {4} {5}"),
            ["overdueListEn"] = Lines("Payment no. {0} ({1}), due {2}, overdue {3} days: {4} {5}"),
        };
    }

    private static string FileName(PaymentDemandKind kind, ContractPaymentMilestone milestone)
    {
        var prefix = kind == PaymentDemandKind.Notice ? "Thong-bao-thanh-toan" : "Cong-van-thanh-toan";
        var number = string.Concat(milestone.Contract.ContractNumber.Select(c => char.IsLetterOrDigit(c) ? c : '-'));
        return $"{prefix}-{number}-dot-{milestone.Order}.docx";
    }

    private static string Day(DateTime date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
