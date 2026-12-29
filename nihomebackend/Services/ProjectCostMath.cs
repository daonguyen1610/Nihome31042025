using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// A posted receipt or issue. <see cref="PriceVnd"/> is the purchase price of a receipt, and the BOQ price an
/// issue falls back to when nothing is in stock.
/// </summary>
public sealed record StockMove(bool IsReceipt, DateTime PostedAt, string ItemCode, string Description, string Unit,
    decimal Quantity, decimal PriceVnd, CostBasis Basis, int? ContractId, int SourceId, string SourceCode);

public static class ProjectCostMath
{
    /// <summary>
    /// Prices the issues of one project at the moving average of its stock, recomputed after each receipt
    /// (007-finance FR-056). Stock is kept per item code, as in the warehouse.
    /// </summary>
    public static List<(StockMove Issue, decimal Cost, CostBasis Basis)> CostIssues(IEnumerable<StockMove> moves)
    {
        var result = new List<(StockMove, decimal, CostBasis)>();
        foreach (var item in moves.GroupBy(x => QsBoqAllowance.Key(x.ItemCode)))
        {
            decimal quantity = 0, value = 0;
            var basis = CostBasis.Contract;
            foreach (var move in item.OrderBy(x => x.PostedAt).ThenByDescending(x => x.IsReceipt))
            {
                if (move.IsReceipt)
                {
                    quantity += move.Quantity;
                    value += move.Quantity * move.PriceVnd;
                    // One weakly priced receipt makes the average weak until the store is empty again.
                    if (move.Basis > basis) basis = move.Basis;
                    continue;
                }
                var inStock = quantity > 0 && value >= 0;
                var cost = move.Quantity * (inStock ? value / quantity : move.PriceVnd);
                result.Add((move, cost, inStock ? basis : move.Basis));
                quantity -= move.Quantity;
                // An empty store holds no value, so no division remainder reaches the next receipt.
                value = quantity == 0 ? 0 : value - cost;
                if (quantity == 0) basis = CostBasis.Contract;
            }
        }
        return result;
    }

    public static ProfitTotals Totals(IReadOnlyCollection<ProfitDocument> documents)
    {
        decimal Sum(Func<ProfitDocument, bool> match) => documents.Where(match).Sum(x => x.AmountVnd);
        return new ProfitTotals(
            Sum(x => x.Kind == ProfitDocumentKind.Revenue),
            Sum(x => x.Kind == ProfitDocumentKind.SubcontractCost),
            Sum(x => x.Kind == ProfitDocumentKind.MaterialCost),
            Sum(x => x.Basis == CostBasis.VatInclusive),
            Sum(x => x.Basis == CostBasis.BoqEstimate),
            documents.Count(x => x.Basis == CostBasis.Unpriced),
            documents.Count > 0);
    }
}
