using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IFinanceOverviewService
{
    /// <summary>Null when the user may not see either direction company-wide.</summary>
    Task<FinanceContractOverview?> ContractsAsync(int userId, CancellationToken ct);
    Task<FinanceCashOverview> CashAsync(int year, int userId, CancellationToken ct);
}

public sealed class FinanceOverviewService(AppDbContext db, IPermissionService permissions, ICashFlowService cashFlow)
    : IFinanceOverviewService
{
    private const string Vnd = "VND";
    private const int DueSoonDays = 30;

    public async Task<FinanceContractOverview?> ContractsAsync(int userId, CancellationToken ct)
    {
        var directions = new List<ContractDirection>();
        foreach (var direction in new[] { ContractDirection.Upstream, ContractDirection.Downstream })
            if (await ContractAccess.CanListAcrossOwnersAsync(permissions, userId, direction, ct))
                directions.Add(direction);
        if (directions.Count == 0) return null;

        var requestsVisible = await permissions.HasAsync(userId, "finance.payments.view", ct) &&
            await permissions.HasAsync(userId, "operations.projects.view.all", ct);
        var rate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        var contracts = await db.Contracts.AsNoTracking()
            .Include(x => x.Customer).Include(x => x.Vendor).Include(x => x.OperationalProject)
            .Where(x => directions.Contains(x.Direction) && x.Status != ContractStatus.Cancelled)
            .OrderBy(x => x.ContractNumber).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var ids = contracts.Select(x => x.Id).ToList();

        var deltas = (await db.ContractAppendices.AsNoTracking()
            .Where(x => ids.Contains(x.ContractId) && x.Status == ContractAppendixStatus.Approved && x.ArchivedAt == null)
            .Select(x => new { x.ContractId, x.ValueDelta }).ToListAsync(ct))
            .GroupBy(x => x.ContractId).ToDictionary(x => x.Key, x => x.Sum(a => a.ValueDelta));
        var balances = await ContractBalances.LoadAsync(db, contracts, deltas, rate, ct);
        var schedules = (await db.ContractPaymentMilestones.AsNoTracking().Include(x => x.Receipts)
            .Where(x => ids.Contains(x.ContractId)).ToListAsync(ct)).ToLookup(x => x.ContractId);
        var measured = (await db.ConstructionQsBatches.AsNoTracking().Where(ProjectProfitService.ValidBatch)
            .Where(x => ids.Contains(x.ContractId))
            .Select(x => new { x.ContractId, x.CertifiedAmount }).ToListAsync(ct))
            .GroupBy(x => x.ContractId).ToDictionary(x => x.Key, x => x.Sum(b => b.CertifiedAmount));
        var delivered = (await db.WarehouseReceiptLines.AsNoTracking()
            .Where(x => x.ContractLine != null && ids.Contains(x.ContractLine.ContractId) &&
                x.WarehouseReceipt.Status == WarehouseLedgerStatus.Posted &&
                x.WarehouseReceipt.ReversalOfReceiptId == null && x.WarehouseReceipt.PostedAt != null)
            .Select(x => new { x.ContractLine!.ContractId, x.ReceivedQuantity, x.ContractLine.NegotiatedUnitPrice })
            .ToListAsync(ct))
            .GroupBy(x => x.ContractId)
            .ToDictionary(x => x.Key, x => x.Sum(l => l.ReceivedQuantity * l.NegotiatedUnitPrice));
        var requests = (await db.PaymentRequests.AsNoTracking()
            .Where(x => ids.Contains(x.ContractId) && (x.Status == PaymentRequestStatus.Paid ||
                x.Status == PaymentRequestStatus.ReadyForApproval || x.Status == PaymentRequestStatus.Approved))
            .Select(x => new
            {
                x.ContractId,
                x.ContractPaymentMilestoneId,
                x.Status,
                x.Currency,
                Net = x.InvoiceAmount - x.FineDeduction,
            }).ToListAsync(ct)).ToLookup(x => x.ContractId);

        var rows = contracts.ToLookup(x => x.Direction, contract =>
        {
            decimal ToVnd(decimal amount) => MoneyDisplay.Convert(amount, contract.Currency, Vnd, rate);
            var signed = ContractBalances.Signed.Contains(contract.Status);
            var sale = contract.Direction == ContractDirection.Upstream;
            var delta = deltas.GetValueOrDefault(contract.Id);
            var balance = balances[contract.Id];
            var schedule = schedules[contract.Id].OrderBy(x => x.Order).ThenBy(x => x.Id).ToList();

            decimal? overdue = null, dueSoon = null, notScheduled = null;
            if (sale && balance.Remaining is decimal remaining)
            {
                var owed = CashRules.Outstanding(contract, schedule, CashRules.Cap(contract, delta));
                notScheduled = ToVnd(Math.Max(0, remaining - owed.Values.Sum()));
                if (PaymentDemandService.Receivable.Contains(contract.Status))
                {
                    var open = schedule.Where(x => x.Status != PaymentMilestoneStatus.Paid && x.DueDate != null &&
                        (x.OpensOnDesignStage == null || x.OpenedAt != null)).ToList();
                    overdue = ToVnd(open.Where(x => x.DueDate < today).Sum(x => owed[x.Id]));
                    dueSoon = ToVnd(open.Where(x => x.DueDate >= today && x.DueDate < today.AddDays(DueSoonDays + 1))
                        .Sum(x => owed[x.Id]));
                }
            }

            decimal? Pending(PaymentRequestStatus status) => sale || !requestsVisible
                ? null
                : requests[contract.Id].Where(x => x.Status == status).GroupBy(x => x.Currency)
                    .Sum(group => MoneyDisplay.Convert(group.Sum(x => x.Net), group.Key, Vnd, rate));

            bool? paidByHand = sale || !requestsVisible
                ? null
                : balance.Remaining != null && schedule.Any(milestone =>
                    milestone.Status == PaymentMilestoneStatus.Paid && !requests[contract.Id].Any(x =>
                        x.Status == PaymentRequestStatus.Paid && x.ContractPaymentMilestoneId == milestone.Id));

            var hasQs = measured.TryGetValue(contract.Id, out var certified);
            // A purchase contract measured by QS is counted there, so its deliveries are not added again.
            var hasReceipts = delivered.TryGetValue(contract.Id, out var received);
            return new FinanceContractRow(contract.Id, contract.ContractNumber,
                sale ? contract.Customer.Name : contract.Vendor?.CompanyName ?? string.Empty,
                contract.OperationalProject?.Code, contract.OperationalProject?.Name, contract.Status,
                signed ? ToVnd(contract.Value + delta) : null,
                signed && hasQs ? ToVnd(certified) : null,
                signed && !sale && !hasQs && hasReceipts ? ToVnd(received) : null,
                balance.Remaining is decimal left ? ToVnd(left) : null,
                overdue, dueSoon, notScheduled, balance.LiquidatedWithMoney,
                Pending(PaymentRequestStatus.ReadyForApproval), Pending(PaymentRequestStatus.Approved), paidByHand);
        });

        return new FinanceContractOverview(rate,
            directions.Select(x => new FinanceContractDirection(x, rows[x].ToList())).ToList());
    }

    public async Task<FinanceCashOverview> CashAsync(int year, int userId, CancellationToken ct)
    {
        var reports = await cashFlow.ProjectReportsAsync(year, userId, ct);
        var months = reports.SelectMany(x => x.Months).Select(x => x.Month).Distinct().Order().Select(month =>
        {
            var totals = reports.SelectMany(x => x.Months).Where(x => x.Month == month).Select(x => x.Totals).ToList();
            // Lines before a project's opening balance are already inside that balance.
            var excluded = reports
                .SelectMany(report => report.Transactions.Where(x => !x.CountedInBalance && x.Date.Month == month)
                    .Select(line => (report.Project.ProjectId, Line: line)))
                .ToList();
            return new FinanceCashMonth(month, totals.Sum(x => x.In), totals.Sum(x => x.Out), new FinanceExcludedCash(
                excluded.Where(x => CashFlowService.IsReceipt(x.Line)).Sum(x => x.Line.AmountVnd),
                excluded.Where(x => !CashFlowService.IsReceipt(x.Line)).Sum(x => x.Line.AmountVnd),
                excluded.Select(x => x.ProjectId).Distinct().Count()));
        }).ToList();
        var unassigned = (await cashFlow.UnassignedLinesAsync(year, ct))
            .GroupBy(x => (x.ContractId, x.ContractNumber, x.Counterparty))
            .Select(group => new FinanceUnassignedCash(group.Key.ContractId, group.Key.ContractNumber,
                group.Key.Counterparty,
                group.Where(CashFlowService.IsReceipt).Sum(x => x.AmountVnd),
                group.Where(x => !CashFlowService.IsReceipt(x)).Sum(x => x.AmountVnd)))
            .OrderBy(x => x.ContractNumber)
            .ToList();
        return new FinanceCashOverview(months, unassigned);
    }
}
