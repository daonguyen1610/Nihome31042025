using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

internal static class CashRules
{
    public static decimal Share(decimal value, decimal percent, string currency) =>
        Math.Round(value * percent / 100m, currency == "VND" ? 0 : 2, MidpointRounding.AwayFromZero);

    public static decimal Received(ContractPaymentMilestone milestone) =>
        milestone.Receipts.Where(x => x.ReversedOn == null).Sum(x => x.Amount);

    public static decimal Remaining(Contract contract, ContractPaymentMilestone milestone) =>
        milestone.Status == PaymentMilestoneStatus.Paid ? 0 :
        Math.Max(0, Share(contract.Value, milestone.PercentValue, contract.Currency) - Received(milestone));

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
            throw new FinanceOperationException($"Kỳ {date:MM/yyyy} đã đóng. Hãy ghi nhận trong kỳ chưa đóng.", "CASH_PERIOD_CLOSED");
    }

    public static async Task<string> ReversalReasonAsync(AppDbContext db, CashReversalRequest request,
        DateOnly original, CancellationToken ct)
    {
        var reason = request.Reason?.Trim();
        if (reason is not { Length: >= 3 and <= 500 })
            throw new FinanceOperationException("Nhập lý do đảo từ 3 đến 500 ký tự.", "CASH_REVERSAL_REASON_INVALID");
        if (request.ReversedOn < original || request.ReversedOn > await DisplaySettings.TodayAsync(db, ct))
            throw new FinanceOperationException($"Chọn ngày đảo từ {original:dd/MM/yyyy} đến hôm nay.", "CASH_REVERSAL_DATE_INVALID");
        await EnsureOpenAsync(db, request.ReversedOn, ct);
        return reason;
    }
}
