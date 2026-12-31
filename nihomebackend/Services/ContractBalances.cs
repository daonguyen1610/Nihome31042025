using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>What a contract still has to collect or pay, in the contract currency.</summary>
public sealed record ContractBalance(decimal? Remaining, bool LiquidatedWithMoney);

/// <summary>
/// 007-finance FR-067. One rule for the contract lists and the finance overview, so a figure and its list cannot
/// differ.
/// </summary>
public static class ContractBalances
{
    public static readonly ContractStatus[] Signed =
    [
        ContractStatus.Signed, ContractStatus.InProgress, ContractStatus.OnHold, ContractStatus.Settled,
        ContractStatus.Liquidated,
    ];

    public static async Task<Dictionary<int, ContractBalance>> LoadAsync(AppDbContext db,
        IReadOnlyCollection<Contract> contracts, IReadOnlyDictionary<int, decimal> approvedDeltas, decimal usdVndRate,
        CancellationToken ct)
    {
        var sales = contracts.Where(x => x.Direction == ContractDirection.Upstream).Select(x => x.Id).ToList();
        var purchases = contracts.Where(x => x.Direction == ContractDirection.Downstream).Select(x => x.Id).ToList();
        var receipts = (await db.ContractReceipts.AsNoTracking()
            .Where(x => sales.Contains(x.Milestone.ContractId))
            .Select(x => new { x.Milestone.ContractId, x.Amount, Reversed = x.ReversedOn != null })
            .ToListAsync(ct)).ToLookup(x => x.ContractId);
        var requests = (await db.PaymentRequests.AsNoTracking()
            .Where(x => purchases.Contains(x.ContractId) &&
                (x.Status == PaymentRequestStatus.Paid || x.Status == PaymentRequestStatus.Reversed))
            .Select(x => new { x.ContractId, x.InvoiceAmount, x.Currency, x.Status })
            .ToListAsync(ct)).ToLookup(x => x.ContractId);

        return contracts.ToDictionary(x => x.Id, contract =>
        {
            if (!Signed.Contains(contract.Status)) return new ContractBalance(null, false);
            var sale = contract.Direction == ContractDirection.Upstream;
            var delta = approvedDeltas.GetValueOrDefault(contract.Id);
            var ceiling = sale
                ? CashRules.Cap(contract, delta)
                : PaymentCeilings.Ceiling(contract.Value + delta, contract.SettlementValue);
            // A payment request carries the system currency, not the contract's.
            var moved = sale
                ? receipts[contract.Id].Where(x => !x.Reversed).Sum(x => x.Amount)
                : requests[contract.Id].Where(x => x.Status == PaymentRequestStatus.Paid).GroupBy(x => x.Currency)
                    .Sum(group => MoneyDisplay.Convert(group.Sum(x => x.InvoiceAmount), group.Key,
                        contract.Currency, usdVndRate));
            var remaining = Math.Max(0, ceiling - moved);
            if (contract.Status != ContractStatus.Liquidated) return new ContractBalance(remaining, false);
            // A liquidated contract owes again only when a reversal brought money back.
            var reversed = sale
                ? receipts[contract.Id].Any(x => x.Reversed)
                : requests[contract.Id].Any(x => x.Status == PaymentRequestStatus.Reversed);
            return reversed && remaining > 0
                ? new ContractBalance(remaining, true)
                : new ContractBalance(null, false);
        });
    }
}
