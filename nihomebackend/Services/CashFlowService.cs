using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface ICashFlowService
{
    Task<List<CashFlowProject>> ListAsync(int year, int userId, CancellationToken ct);
    Task<CashFlowReport?> GetAsync(int projectId, int year, int userId, CancellationToken ct);
    Task<CashOpeningResponse?> SaveOpeningAsync(int projectId, CashOpeningRequest request, int userId, CancellationToken ct);
    Task<List<AccountingVoucher>> VouchersAsync(DateOnly from, DateOnly to, int userId, CancellationToken ct);
    Task<List<CashFlowReport>> ProjectReportsAsync(int year, int userId, CancellationToken ct);
    /// <summary>The year's money of contracts not linked to a project; no report holds it.</summary>
    Task<List<CashFlowTransaction>> UnassignedLinesAsync(int year, CancellationToken ct);
}

public sealed class CashFlowService(AppDbContext db, IPermissionService permissions) : ICashFlowService
{
    private Task<IQueryable<OperationalProject>> VisibleAsync(int userId, CancellationToken ct) =>
        CashRules.VisibleProjectsAsync(db, permissions, userId, "finance.cashflow.view.all", ct);

    public async Task<CashOpeningResponse?> SaveOpeningAsync(int projectId, CashOpeningRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        if (!await (await VisibleAsync(userId, ct)).AnyAsync(x => x.Id == projectId, ct)) return null;
        if (request.BalanceDate == default || request.BalanceDate.Day != 1 ||
            request.BalanceDate > await DisplaySettings.TodayAsync(db, ct))
            throw new FinanceOperationException("Chọn ngày đầu tháng không sau hôm nay.", "CASH_OPENING_DATE_INVALID");
        if (request.AmountVnd is not decimal amount || !CashRules.ValidAmount(amount))
            throw new FinanceOperationException("Nhập số dư VND tối đa 16 chữ số nguyên và 2 số lẻ.", "CASH_OPENING_AMOUNT_INVALID");
        if (request.Note?.Trim() is not { Length: > 0 and <= 500 } note)
            throw new FinanceOperationException("Nhập giải thích số dư từ 1 đến 500 ký tự.", "CASH_OPENING_NOTE_INVALID");
        await CashRules.EnsureOpenAsync(db, request.BalanceDate, ct);
        var opening = await db.ProjectCashOpenings.SingleOrDefaultAsync(x => x.OperationalProjectId == projectId, ct);
        if (opening == null)
        {
            if (!string.IsNullOrWhiteSpace(request.RowVersion))
                throw new CrmConcurrencyException("Số dư đã thay đổi. Tải lại dự án trước khi ghi.");
            opening = new ProjectCashOpening { OperationalProjectId = projectId };
            db.ProjectCashOpenings.Add(opening);
        }
        else
        {
            if (opening.BalanceDate != request.BalanceDate) await CashRules.EnsureOpenAsync(db, opening.BalanceDate, ct);
            if (string.IsNullOrWhiteSpace(request.RowVersion))
                throw new FinanceOperationException("Đã có số dư đầu kỳ. Tải lại dự án trước khi sửa.", "CASH_OPENING_EXISTS", 409);
            CrmConcurrency.Apply(db, opening, request.RowVersion);
        }
        opening.BalanceDate = request.BalanceDate;
        opening.AmountVnd = amount;
        opening.Note = note;
        opening.RecordedByUserId = userId;
        opening.RecordedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(opening);
    }

    public async Task<List<CashFlowProject>> ListAsync(int year, int userId, CancellationToken ct) =>
        (await ReportsAsync(null, year, userId, ct)).Select(x => x.Project).ToList();

    public async Task<CashFlowReport?> GetAsync(int projectId, int year, int userId, CancellationToken ct) =>
        (await ReportsAsync(projectId, year, userId, ct)).SingleOrDefault();

    public Task<List<CashFlowReport>> ProjectReportsAsync(int year, int userId, CancellationToken ct) =>
        ReportsAsync(null, year, userId, ct);

    public async Task<List<CashFlowTransaction>> UnassignedLinesAsync(int year, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        CashRules.EnsureYear(year, DisplaySettings.TodayIn(zone).Year);
        var sources = await SourcesAsync([], unassigned: true, year, zone, ct);
        return sources.SelectMany(x => Movements(x, zone, null)).Where(x => x.Date.Year == year)
            .OrderBy(x => x.Date).ThenBy(x => x.SourceId).ToList();
    }

    public async Task<List<AccountingVoucher>> VouchersAsync(DateOnly from, DateOnly to, int userId, CancellationToken ct)
    {
        if (to < from || from.Year != to.Year)
            throw new FinanceOperationException("Chọn khoảng ngày trong cùng một năm, ngày đầu không sau ngày cuối.",
                "ACCOUNTING_RANGE_INVALID");
        // A backfilled receipt is an estimate until someone verifies it, so the books never get it.
        var lines = (await ReportsAsync(null, from.Year, userId, ct))
            .SelectMany(report => report.Transactions.Select(line => (report.Project, Line: line)))
            .Where(x => x.Line.Date >= from && x.Line.Date <= to && !x.Line.Unverified)
            .ToList();
        var fineContractIds = lines.Where(x => IsFine(x.Line)).Select(x => x.Line.ContractId).Distinct().ToArray();
        var fineVendorTaxes = await db.Contracts.AsNoTracking().Where(x => fineContractIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Vendor!.TaxCode }).ToDictionaryAsync(x => x.Id, x => x.TaxCode, ct);
        var contractIds = lines.Where(x => IsReceipt(x.Line) && !IsFine(x.Line)).Select(x => x.Line.ContractId).Distinct().ToArray();
        var customerTaxes = await db.Contracts.AsNoTracking().Where(x => contractIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Customer.TaxId }).ToDictionaryAsync(x => x.Id, x => x.TaxId, ct);
        var requestIds = lines.Where(x => !IsReceipt(x.Line)).Select(x => x.Line.SourceId).Distinct().ToArray();
        var requests = await db.PaymentRequests.AsNoTracking().Where(x => requestIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Vendor.TaxCode, x.SupplierInvoiceNumber }).ToDictionaryAsync(x => x.Id, ct);

        return lines.OrderBy(x => x.Line.Date).ThenBy(x => x.Line.SourceCode).Select(x =>
        {
            var line = x.Line;
            var receipt = IsReceipt(line);
            var request = receipt ? null : requests[line.SourceId];
            var kind = line.Kind switch
            {
                "Receipt" => "Thu",
                "ReceiptReversal" => "Đảo khoản thu",
                "ReceiptFine" => "Thu tiền phạt thầu phụ",
                "ReceiptFineReversal" => "Đảo thu tiền phạt thầu phụ",
                "Payment" => "Chi",
                _ => "Đảo khoản chi",
            };
            // Accounting software refuses a voucher number it already holds.
            var reversal = line.Kind.EndsWith("Reversal", StringComparison.Ordinal);
            var number = reversal ? line.SourceCode + ReversalSuffix : line.SourceCode;
            var subject = reversal ? $"{kind} số {line.SourceCode}" : kind;
            return new AccountingVoucher(receipt, line.Date, number, kind, line.Counterparty,
                IsFine(line) ? fineVendorTaxes[line.ContractId]
                    : receipt ? customerTaxes[line.ContractId] : request!.TaxCode, line.ContractNumber,
                request?.SupplierInvoiceNumber, x.Project.ProjectCode, x.Project.ProjectName,
                $"{subject} theo hợp đồng {line.ContractNumber}", line.Amount, line.Currency,
                line.ExchangeRateToVnd, line.AmountVnd);
        }).ToList();
    }

    private const string ReversalSuffix = "-DAO";

    private sealed record Source(int ProjectId, int ContractId, string ContractNumber, string Counterparty,
        int Id, string Code, decimal Amount, string Currency, decimal Rate, DateOnly? BookedOn,
        DateTime? PaidAt, DateOnly? ReversedOn, bool Unverified, bool Incoming)
    {
        public bool Fine { get; init; }
    }

    // A separate fine collection is money received (007 FR-050a). A withheld fine already lowers the payment.
    private async Task<List<Source>> FineSourcesAsync(int[] projectIds, bool unassigned, TimeZoneInfo zone,
        CancellationToken ct)
    {
        var events = await db.HseFineEvents.AsNoTracking()
            .Where(x => (x.Action == HseFineAction.Collect || x.Action == HseFineAction.Reverse) &&
                (x.HseFine.Contract.OperationalProjectId.HasValue
                    ? projectIds.Contains(x.HseFine.Contract.OperationalProjectId.Value)
                    : unassigned))
            .Select(x => new
            {
                x.Id,
                x.HseFineId,
                x.Action,
                x.DocumentId,
                x.Amount,
                x.BookedOn,
                x.CreatedAt,
                x.Reference,
                x.ExchangeRateToVnd,
                ProjectId = x.HseFine.Contract.OperationalProjectId ?? 0,
                x.HseFine.ContractId,
                x.HseFine.Contract.ContractNumber,
                VendorName = x.HseFine.Contract.Vendor!.CompanyName,
                x.HseFine.Currency,
                x.HseFine.HseViolationId,
                ViolationCode = x.HseFine.HseViolation.Code
            }).ToListAsync(ct);
        var reversals = events.Where(x => x.Action == HseFineAction.Reverse).ToLookup(x => (x.HseFineId, x.DocumentId));
        return events.Where(x => x.Action == HseFineAction.Collect).Select(x =>
        {
            // The same pairing as HseFineLedger.Reversed: the first later reversal of the same receipt file.
            var reversal = reversals[(x.HseFineId, x.DocumentId)].Where(r => r.Id > x.Id).MinBy(r => r.Id);
            // An entry from before FR-050a has only its entry time, so it stays unverified and out of the export.
            return new Source(x.ProjectId, x.ContractId, x.ContractNumber, x.VendorName, x.HseViolationId,
                x.Reference ?? x.ViolationCode, x.Amount ?? 0m, x.Currency, x.ExchangeRateToVnd ?? 0m, x.BookedOn,
                x.CreatedAt, reversal == null ? null : reversal.BookedOn ?? CashRules.LocalDate(reversal.CreatedAt, zone),
                x.BookedOn == null, true)
            { Fine = true };
        }).ToList();
    }

    private async Task<List<CashFlowReport>> ReportsAsync(int? projectId, int year, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var today = DisplaySettings.TodayIn(zone);
        CashRules.EnsureYear(year, today.Year);
        var visible = await VisibleAsync(userId, ct);
        if (projectId.HasValue) visible = visible.Where(x => x.Id == projectId);
        var projects = await visible.OrderBy(x => x.Code).Select(x => new { x.Id, x.Code, x.Name }).ToListAsync(ct);
        if (projects.Count == 0) return [];
        var ids = projects.Select(x => x.Id).ToArray();
        var openings = await db.ProjectCashOpenings.AsNoTracking().Where(x => ids.Contains(x.OperationalProjectId))
            .ToDictionaryAsync(x => x.OperationalProjectId, ct);
        var sources = await SourcesAsync(ids, unassigned: false, year, zone, ct);
        var byProject = sources.ToLookup(x => x.ProjectId);
        var result = new List<CashFlowReport>();
        foreach (var project in projects)
        {
            var opening = openings.GetValueOrDefault(project.Id);
            var lines = byProject[project.Id]
                .SelectMany(x => Movements(x, zone, opening?.BalanceDate))
                .Where(x => x.Date.Year <= year).OrderBy(x => x.Date).ThenBy(x => x.SourceId).ToList();
            var balance = (opening?.AmountVnd ?? 0m) + lines.Where(x => x.CountedInBalance && x.Date.Year < year)
                .Sum(x => IsReceipt(x) ? x.AmountVnd : -x.AmountVnd);
            var transactions = lines.Where(x => x.Date.Year == year).ToList();
            var months = new List<CashFlowMonth>();
            var lastMonth = year == today.Year ? today.Month : 12;
            for (var month = 1; month <= lastMonth; month++)
            {
                var monthLines = transactions.Where(x => x.Date.Month == month).ToList();
                var before = new DateOnly(year, month, 1) < opening?.BalanceDate;
                var totals = Totals(before ? null : balance, monthLines);
                months.Add(new CashFlowMonth(month, totals));
                balance = totals.Closing ?? balance;
            }
            var annual = Totals(months.FirstOrDefault(x => x.Totals.Opening.HasValue)?.Totals.Opening, transactions);
            var summary = new CashFlowProject(project.Id, project.Code, project.Name, opening?.BalanceDate, annual);
            result.Add(new CashFlowReport(summary, year, opening == null ? null : Map(opening), months, transactions));
        }
        return result;
    }

    private async Task<List<Source>> SourcesAsync(int[] ids, bool unassigned, int year, TimeZoneInfo zone,
        CancellationToken ct)
    {
        var sources = await db.ContractReceipts.AsNoTracking()
            .Where(x => (x.Milestone.Contract.OperationalProjectId.HasValue
                    ? ids.Contains(x.Milestone.Contract.OperationalProjectId.Value)
                    : unassigned) && x.ReceivedOn.Year <= year)
            .Select(x => new Source(x.Milestone.Contract.OperationalProjectId ?? 0, x.Milestone.ContractId,
                x.Milestone.Contract.ContractNumber, x.Milestone.Contract.Customer.Name, x.Id, x.Reference,
                x.Amount, x.Currency, x.ExchangeRateToVnd, x.ReceivedOn, null, x.ReversedOn, x.IsUnverified, true))
            .ToListAsync(ct);
        sources.AddRange(await db.PaymentRequests.AsNoTracking()
            .Where(x => (x.Contract.OperationalProjectId.HasValue
                    ? ids.Contains(x.Contract.OperationalProjectId.Value)
                    : unassigned) &&
                (x.Status == PaymentRequestStatus.Paid || x.Status == PaymentRequestStatus.Reversed) && x.PaidAt.HasValue)
            .Select(x => new Source(x.Contract.OperationalProjectId ?? 0, x.ContractId, x.Contract.ContractNumber,
                x.Vendor.CompanyName, x.Id, x.Code, x.InvoiceAmount - x.FineDeduction, x.Currency,
                x.ExchangeRateToVnd ?? 0m, x.PaidOn, x.PaidAt, x.ReversedOn, false, false)).ToListAsync(ct));
        sources.AddRange(await FineSourcesAsync(ids, unassigned, zone, ct));
        var usdRate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;
        // A paid request seeded without a rate is converted at today's rate.
        return sources.Select(x => x.Rate > 0 ? x : x with { Rate = CashRules.Rate(x.Currency, usdRate) }).ToList();
    }

    private static IEnumerable<CashFlowTransaction> Movements(Source source, TimeZoneInfo zone, DateOnly? balanceDate)
    {
        var date = source.BookedOn ?? CashRules.LocalDate(source.PaidAt!.Value, zone);
        var kind = source.Fine ? "ReceiptFine" : source.Incoming ? "Receipt" : "Payment";
        CashFlowTransaction Line(DateOnly on, string type, decimal amount) =>
            new(on, type, amount, source.Currency, source.Rate,
                Math.Round(amount * source.Rate, 0, MidpointRounding.AwayFromZero), source.Counterparty,
                source.ContractId, source.ContractNumber, source.Id, source.Code, source.Unverified,
                !balanceDate.HasValue || on >= balanceDate);
        yield return Line(date, kind, source.Amount);
        if (source.ReversedOn is DateOnly reversed) yield return Line(reversed, kind + "Reversal", -source.Amount);
    }

    internal static bool IsReceipt(CashFlowTransaction line) => line.Kind.StartsWith("Receipt", StringComparison.Ordinal);

    private static bool IsFine(CashFlowTransaction line) => line.Kind.StartsWith("ReceiptFine", StringComparison.Ordinal);

    private static CashFlowTotals Totals(decimal? opening, List<CashFlowTransaction> lines)
    {
        var counted = lines.Where(x => x.CountedInBalance).ToList();
        var income = counted.Where(IsReceipt).Sum(x => x.AmountVnd);
        var unverified = counted.Where(x => x.Unverified).Sum(x => x.AmountVnd);
        var expense = counted.Where(x => !IsReceipt(x)).Sum(x => x.AmountVnd);
        return new CashFlowTotals(opening, income, unverified, expense, opening + income - expense, lines.Count > 0);
    }

    private static CashOpeningResponse Map(ProjectCashOpening x) => new(x.BalanceDate, x.AmountVnd, x.Note,
        x.RecordedByUserId, x.RecordedAt, CrmConcurrency.Encode(x.RowVersion));
}
