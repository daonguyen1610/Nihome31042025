using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public static class CashRules
{
    public static async Task<bool> CanViewReceiptsAsync(IPermissionService? permissions, int userId, CancellationToken ct) =>
        permissions is not null && (await permissions.HasAsync(userId, "finance.payments.view", ct) ||
            await permissions.HasAsync(userId, "finance.cashflow.view", ct));

    /// <summary>The projects a money report shows: those the user manages, or all with <paramref name="viewAllCode"/>.</summary>
    public static async Task<IQueryable<OperationalProject>> VisibleProjectsAsync(AppDbContext db,
        IPermissionService permissions, int userId, string viewAllCode, CancellationToken ct)
    {
        var projects = db.OperationalProjects.AsNoTracking();
        if (await permissions.HasAsync(userId, viewAllCode, ct)) return projects;
        return projects.Where(ManagedBy(userId));
    }

    /// <summary>The projects the user is project manager of (007-finance FR-061).</summary>
    public static Expression<Func<OperationalProject, bool>> ManagedBy(int userId) =>
        project => project.ProjectManagerUserId == userId ||
            project.TeamMembers.Any(member => member.UserId == userId && member.EndedAt == null &&
                member.DesignProjectId == null && member.Roles.Any(role =>
                    role.EndedAt == null && role.RoleCode == ProjectTeamRoleCode.ProjectManager));

    public static void EnsureYear(int year, int currentYear)
    {
        if (year < 1 || year > currentYear)
            throw new FinanceOperationException("Chọn năm báo cáo không sau năm hiện tại.", "CASH_YEAR_INVALID");
    }

    public static void EnsureVoucherRange(DateOnly from, DateOnly to)
    {
        if (to < from || from.Year != to.Year)
            throw new FinanceOperationException("Chọn khoảng ngày trong cùng một năm, ngày đầu không sau ngày cuối.",
                "ACCOUNTING_RANGE_INVALID");
    }

    public static decimal Share(decimal value, decimal percent, string currency) =>
        Math.Round(value * percent / 100m, currency == "VND" ? 0 : 2, MidpointRounding.AwayFromZero);

    public static decimal Received(ContractPaymentMilestone milestone) =>
        milestone.Receipts.Where(x => x.ReversedOn == null).Sum(x => x.Amount);

    /// <summary>The most a sale contract may collect: the settlement value once there is one.</summary>
    public static async Task<decimal> LimitAsync(AppDbContext db, Contract contract, CancellationToken ct) =>
        contract.SettlementValue ?? await PaymentCeilings.PlannedAsync(db, contract.Id, contract.Value, ct);

    /// <summary>Only sale contracts collect through receipts, so only they are capped.</summary>
    public static decimal Cap(Contract contract, decimal approvedDelta) => contract.Direction == ContractDirection.Upstream
        ? contract.SettlementValue ?? contract.Value + approvedDelta
        : decimal.MaxValue;

    /// <summary>Allocates the balance in instalment order, with any settlement remainder on the last instalment.</summary>
    public static List<decimal> Allocate(decimal left, IEnumerable<decimal> rests, bool assignRemainder = false)
    {
        var result = new List<decimal>();
        foreach (var rest in rests)
        {
            var due = Math.Clamp(rest, 0, Math.Max(0, left));
            result.Add(due);
            left -= due;
        }
        if (assignRemainder && result.Count > 0)
            result[^1] += Math.Max(0, left);
        return result;
    }

    /// <summary>Still owed per instalment. <paramref name="schedule"/> is the whole schedule with its receipts.</summary>
    public static Dictionary<int, decimal> Outstanding(Contract contract,
        IEnumerable<ContractPaymentMilestone> schedule, decimal limit)
    {
        var items = schedule.OrderBy(x => x.Order).ThenBy(x => x.Id).ToList();
        var due = OutstandingAmounts(contract, limit, items.Select(x => (x.Status, x.PercentValue, Received(x))).ToList());
        return items.Select((item, index) => (item.Id, Due: due[index])).ToDictionary(x => x.Id, x => x.Due);
    }

    internal static List<decimal> OutstandingAmounts(Contract contract, decimal limit,
        IReadOnlyList<(PaymentMilestoneStatus Status, decimal Percent, decimal Received)> items)
    {
        var saleSettlement = contract.Direction == ContractDirection.Upstream && contract.SettlementValue is not null;
        return Allocate(limit - items.Sum(x => x.Received),
            items.Select(x => !saleSettlement && x.Status == PaymentMilestoneStatus.Paid
                ? 0m : Share(contract.Value, x.Percent, contract.Currency) - x.Received), saleSettlement);
    }

    public static bool ValidAmount(decimal amount) =>
        amount is >= -9999999999999999.99m and <= 9999999999999999.99m && amount == Math.Round(amount, 2);

    public static decimal Rate(string currency, decimal rate) => currency == "VND" ? 1 : rate;

    public static async Task<decimal> RateAsync(AppDbContext db, string currency, decimal? rate, CancellationToken ct)
    {
        var value = Rate(currency, rate ?? (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate);
        if (value is <= 0 or >= 1000000000000m || value != Math.Round(value, 6))
            throw new FinanceOperationException("Nhập tỷ giá dương dưới 1.000 tỷ, tối đa 6 chữ số thập phân.", "CASH_RATE_INVALID");
        return value;
    }

    public static DateOnly LocalDate(DateTime utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone));

    public static async Task EnsureOpenAsync(AppDbContext db, DateOnly date, CancellationToken ct)
    {
        if (await db.AccountingPeriods.AnyAsync(x => x.Year == date.Year && x.Month == date.Month &&
                x.Status == AccountingPeriodStatus.Closed, ct))
            throw new FinanceOperationException($"Kỳ {date:MM/yyyy} đã đóng. Hãy ghi nhận trong kỳ chưa đóng.", "CASH_PERIOD_CLOSED",
                values: new Dictionary<string, object> { ["period"] = date.ToString("MM/yyyy", CultureInfo.InvariantCulture) });
    }

    public static async Task<string> ReversalReasonAsync(AppDbContext db, CashReversalRequest request,
        DateOnly original, CancellationToken ct)
    {
        var reason = request.Reason?.Trim();
        if (reason is not { Length: >= 3 and <= 500 })
            throw new FinanceOperationException("Nhập lý do đảo từ 3 đến 500 ký tự.", "CASH_REVERSAL_REASON_INVALID");
        if (request.ReversedOn < original || request.ReversedOn > await DisplaySettings.TodayAsync(db, ct))
            throw new FinanceOperationException($"Chọn ngày đảo từ {original:dd/MM/yyyy} đến hôm nay.", "CASH_REVERSAL_DATE_INVALID",
                values: new Dictionary<string, object> { ["from"] = original.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) });
        await EnsureOpenAsync(db, request.ReversedOn, ct);
        return reason;
    }
}
