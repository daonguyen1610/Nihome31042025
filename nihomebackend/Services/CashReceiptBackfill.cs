using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Money recorded before receipts existed (#753). An instalment marked paid gets one unverified receipt, and a
/// paid request gets the current exchange rate so a later rate change cannot rewrite past months.
/// </summary>
public static class CashReceiptBackfill
{
    public const string Reference = "Chuyển từ dữ liệu cũ";

    /// <summary>Runs once per database: later "paid without receipt" rows come from a settlement and are not money.</summary>
    public static void RunOnce(AppDbContext db)
    {
        var settings = db.SiteSettings.OrderBy(item => item.Id).FirstOrDefault();
        if (settings is null || settings.CashReceiptsBackfilledAt is not null) return;
        var usdRate = settings.UsdVndRate > 0 ? settings.UsdVndRate : SiteSettings.DefaultUsdVndRate;
        AddMissing(db, db.ContractPaymentMilestones.Include(item => item.Contract).Include(item => item.Receipts)
            .Where(item => item.Status == PaymentMilestoneStatus.Paid).ToList(), usdRate);
        foreach (var request in db.PaymentRequests
                     .Where(item => item.Status == PaymentRequestStatus.Paid && item.ExchangeRateToVnd == null).ToList())
            request.ExchangeRateToVnd = CashRules.Rate(request.Currency, usdRate);
        CloseSettled(db);
        settings.CashReceiptsBackfilledAt = DateTime.UtcNow;
        db.SaveChanges();
    }

    /// <summary>A contract settled below its value and fully collected leaves no instalment waiting.</summary>
    private static void CloseSettled(AppDbContext db)
    {
        foreach (var contract in db.Contracts
                     .Where(item => item.Direction == ContractDirection.Upstream && item.SettlementValue > 0).ToList())
        {
            var schedule = db.ContractPaymentMilestones.Include(item => item.Receipts)
                .Where(item => item.ContractId == contract.Id).ToList();
            var active = schedule.SelectMany(item => item.Receipts).Where(item => item.ReversedOn == null).ToList();
            if (active.Count == 0 || active.Sum(item => item.Amount) < contract.SettlementValue) continue;
            var last = active.Max(item => item.ReceivedOn).ToDateTime(TimeOnly.MinValue);
            foreach (var item in schedule.Where(item => item.Status != PaymentMilestoneStatus.Paid))
            {
                item.Status = PaymentMilestoneStatus.Paid;
                item.ActualPaymentDate = last;
            }
        }
    }

    /// <summary>Each instalment needs its contract loaded. Callers save.</summary>
    public static void AddMissing(AppDbContext db, IEnumerable<ContractPaymentMilestone> paid, decimal usdRate)
    {
        foreach (var milestone in paid)
        {
            var contract = milestone.Contract;
            if (contract.Direction != ContractDirection.Upstream || milestone.Receipts.Count > 0) continue;
            var amount = CashRules.Share(contract.Value, milestone.PercentValue, contract.Currency);
            if (amount <= 0) continue;
            db.ContractReceipts.Add(new ContractReceipt
            {
                Milestone = milestone,
                Amount = amount,
                Currency = contract.Currency,
                ExchangeRateToVnd = CashRules.Rate(contract.Currency, usdRate),
                ReceivedOn = DateOnly.FromDateTime(milestone.ActualPaymentDate ?? milestone.UpdatedAt),
                Reference = Reference,
                IsUnverified = true,
                RecordedAt = DateTime.UtcNow,
            });
        }
    }
}
