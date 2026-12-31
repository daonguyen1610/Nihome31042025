using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// 007-finance FR-035, FR-036 and FR-039 (#743): payment requests of a purchase contract never pass the contract
/// ceiling, nor the certified amount of the downstream QS they are linked to. A downstream QS over that ceiling is
/// still recorded and approved (it is the measured truth); it carries a warning and only its payment is blocked.
/// </summary>
public static class PaymentCeilings
{
    /// <summary>Statuses that already use up the ceiling, per gate.</summary>
    public static readonly PaymentRequestStatus[] CountedAtValidation =
        [PaymentRequestStatus.ReadyForApproval, PaymentRequestStatus.Approved, PaymentRequestStatus.Paid];
    public static readonly PaymentRequestStatus[] CountedAtApproval = [PaymentRequestStatus.Approved, PaymentRequestStatus.Paid];
    public static readonly PaymentRequestStatus[] CountedAtPayment = [PaymentRequestStatus.Paid];

    private sealed record Amount(decimal Value, string Currency, int? QsBatchId);

    private sealed record Batch(int Id, string Code, int? SupersedesBatchId, decimal CertifiedAmount, bool Valid);

    public static async Task EnsureAsync(AppDbContext db, PaymentRequest request, PaymentRequestStatus[] counted,
        CancellationToken ct)
    {
        var contract = await db.Contracts.AsNoTracking().Where(x => x.Id == request.ContractId)
            .Select(x => new { x.ContractNumber, x.Currency, x.Value, x.SettlementValue }).SingleAsync(ct);
        var others = await db.PaymentRequests.AsNoTracking()
            .Where(x => x.ContractId == request.ContractId && x.Id != request.Id && counted.Contains(x.Status))
            .Select(x => new Amount(x.InvoiceAmount, x.Currency, x.ConstructionQsBatchId)).ToListAsync(ct);
        var current = new Amount(request.InvoiceAmount, request.Currency, request.ConstructionQsBatchId);
        var rate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;

        (string Target, decimal Used, decimal Limit, decimal Excess) Measure(IReadOnlyCollection<Amount> used,
            decimal ceiling)
        {
            // Amounts that all share the contract currency are compared as typed; otherwise everything goes to VND,
            // one conversion per currency subtotal.
            var target = used.Append(current).All(x => x.Currency == contract.Currency) ? contract.Currency : "VND";
            decimal Sum(IEnumerable<Amount> amounts) => amounts.GroupBy(x => x.Currency)
                .Sum(group => MoneyDisplay.Convert(group.Sum(x => x.Value), group.Key, target, rate));
            var limit = MoneyDisplay.Convert(ceiling, contract.Currency, target, rate);
            return (target, Sum(used), limit, Sum(used.Append(current)) - limit);
        }

        void EnsureWithin(IReadOnlyCollection<Amount> used, decimal ceiling, string code, string? batch,
            Func<IReadOnlyDictionary<string, object>, string> message, string? lines = null)
        {
            var (target, taken, limit, excess) = Measure(used, ceiling);
            if (excess <= 0) return;
            var values = new Dictionary<string, object>
            {
                ["request"] = request.Code,
                ["contract"] = contract.ContractNumber,
                ["excess"] = Shown(excess),
                ["ceiling"] = Shown(limit),
                ["counted"] = Shown(taken),
                ["currency"] = target,
            };
            if (batch is not null) values["batch"] = batch;
            if (lines is not null) values["lines"] = lines;
            throw new FinanceOperationException(message(values), code, values: values);
        }

        var planned = await PlannedAsync(db, request.ContractId, contract.Value, ct);
        if (contract.SettlementValue is decimal settlement && settlement < planned)
            EnsureWithin(others, settlement, "PAYMENT_OVER_SETTLEMENT", null, v =>
                $"Đề nghị {v["request"]} làm tổng thanh toán của hợp đồng {v["contract"]} vượt giá trị quyết toán {v["excess"]} {v["currency"]} " +
                $"(trần {v["ceiling"]}, đã tính {v["counted"]}). Hợp đồng đã quyết toán nên thêm phụ lục không mở được. Hãy từ chối hoặc hủy đề nghị.");
        // Name what the linked QS measured beyond the contract, so the reader knows which appendix is missing.
        else if (Measure(others, planned).Excess > 0 && await LinkedQsExcessAsync(db, request, ct) is var (batch, over))
            EnsureWithin(others, planned, "PAYMENT_OVER_CONTRACT_QS", batch.Code, v =>
                $"{OverContract(v)} Đợt QS liên kết {v["batch"]}; phần QS vượt hợp đồng: {v["lines"]}. " +
                "Cần phụ lục hợp đồng được duyệt cho phần vượt, hoặc từ chối, hủy đề nghị.",
                Describe(over));
        else
            EnsureWithin(others, planned, "PAYMENT_OVER_CONTRACT", null, v =>
                $"{OverContract(v)} Cần phụ lục hợp đồng được duyệt cho phần vượt, hoặc từ chối, hủy đề nghị.");

        if (request.ConstructionQsBatchId is not int linkedId) return;
        var batches = await db.ConstructionQsBatches.AsNoTracking()
            .Where(x => x.ArchivedAt == null && x.ContractId == request.ContractId && x.Direction == ConstructionQsDirection.Downstream)
            .Select(x => new Batch(x.Id, x.Code, x.SupersedesBatchId, x.CertifiedAmount,
                x.Status == ConstructionReviewStatus.CmApproved && x.RecordState == ConstructionQsRecordState.Active &&
                x.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal))
            .ToDictionaryAsync(x => x.Id, ct);
        var linked = batches[linkedId];
        // The linked batch and every batch it replaces share one certified amount.
        var chain = new HashSet<int>();
        for (int? id = linkedId; id is int value && chain.Add(value);)
            id = batches.GetValueOrDefault(value)?.SupersedesBatchId;

        EnsureWithin(others.Where(x => x.QsBatchId is int id && chain.Contains(id)).ToList(), linked.CertifiedAmount,
            "PAYMENT_OVER_QS", linked.Code, v =>
                $"Đề nghị {v["request"]} làm tổng thanh toán cho đợt QS {v["batch"]} và các đợt nó thay thế vượt giá trị xác nhận {v["excess"]} {v["currency"]} " +
                $"(trần {v["ceiling"]}, đã tính {v["counted"]}). Cần đợt QS đầu vào thay thế được duyệt rồi tạo revision, hoặc từ chối, hủy đề nghị.");
        EnsureWithin(others.Where(x => x.QsBatchId is not null).ToList(), batches.Values.Where(x => x.Valid).Sum(x => x.CertifiedAmount),
            "PAYMENT_OVER_QS_CONTRACT", null, v =>
                $"Đề nghị {v["request"]} làm tổng thanh toán theo QS của hợp đồng {v["contract"]} vượt tổng giá trị QS đầu vào được duyệt {v["excess"]} {v["currency"]} " +
                $"(trần {v["ceiling"]}, đã tính {v["counted"]}, gồm cả tiền đã chi trên đợt QS bị đảo). Cần thêm đợt QS đầu vào được duyệt, hoặc từ chối, hủy đề nghị.");
    }

    /// <summary>
    /// FR-025b (#743): how far the approved downstream QS of a purchase contract, with one more batch, pass its
    /// ceiling. Loads all the contracts at once and returns the check for any of their batches; null means within
    /// the ceiling. Appendices have no lines, so line quantities are compared with the original contract lines.
    /// </summary>
    public static async Task<Func<ConstructionQsBatch, QsContractExcess?>> QsContractExcessAsync(AppDbContext db,
        IReadOnlyCollection<int> contractIds, CancellationToken ct)
    {
        var contracts = await db.Contracts.AsNoTracking().Where(x => contractIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Currency, x.Value, x.SettlementValue }).ToDictionaryAsync(x => x.Id, ct);
        var appendices = (await db.ContractAppendices.AsNoTracking()
                .Where(x => contractIds.Contains(x.ContractId) && x.Status == ContractAppendixStatus.Approved)
                .Select(x => new { x.ContractId, x.ValueDelta }).ToListAsync(ct))
            .ToLookup(x => x.ContractId, x => x.ValueDelta);
        var approved = (await db.ConstructionQsBatches.AsNoTracking().Include(x => x.Lines)
                .Where(x => x.ArchivedAt == null && contractIds.Contains(x.ContractId) && x.Direction == ConstructionQsDirection.Downstream &&
                    x.Status == ConstructionReviewStatus.CmApproved && x.RecordState == ConstructionQsRecordState.Active &&
                    x.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal)
                .OrderBy(x => x.Id).ToListAsync(ct))
            .ToLookup(x => x.ContractId);
        var ordered = (await db.ContractLines.AsNoTracking().Where(x => contractIds.Contains(x.ContractId))
                .Select(x => new { x.ContractId, x.ProjectBoqLine.ItemCode, x.ProjectBoqLine.Unit, x.Quantity })
                .ToListAsync(ct))
            .ToLookup(x => x.ContractId);

        static (string, string) Key(string code, string unit) => (code.Trim().ToUpperInvariant(), unit.Trim().ToUpperInvariant());

        return batch =>
        {
            if (batch.Direction != ConstructionQsDirection.Downstream ||
                batch.AdjustmentKind == ConstructionQsAdjustmentKind.Reversal ||
                batch.Status == ConstructionReviewStatus.CmRejected || batch.RecordState != ConstructionQsRecordState.Active)
                return null;
            if (!contracts.TryGetValue(batch.ContractId, out var contract)) return null;
            var planned = contract.Value + appendices[contract.Id].Sum();
            var settled = contract.SettlementValue < planned;
            var ceiling = Ceiling(planned, contract.SettlementValue);
            var counted = approved[contract.Id].Where(x => x.Id != batch.Id && x.Id != batch.SupersedesBatchId)
                .Append(batch).ToList();
            var excess = counted.Sum(x => x.CertifiedAmount) - ceiling;
            if (excess <= 0) return null;
            // Lines are named as the contract BOQ spells them.
            var contracted = ordered[contract.Id].GroupBy(x => Key(x.ItemCode, x.Unit))
                .ToDictionary(g => g.Key, g => (g.First().ItemCode, g.First().Unit, Quantity: g.Sum(x => x.Quantity)));
            // The excess value uses the QS price (VAT included); the contract line price is before VAT.
            var lines = contracted.Count == 0 ? [] : counted.SelectMany(x => x.Lines)
                .GroupBy(x => Key(x.ItemCode, x.Unit))
                .Select(g =>
                {
                    var (code, unit, quantity) = contracted.TryGetValue(g.Key, out var found)
                        ? found : (g.Last().ItemCode.Trim(), g.Last().Unit.Trim(), 0m);
                    var over = g.Sum(x => x.Quantity) - quantity;
                    return new QsExcessLine(code, unit, over, over * g.Last().UnitPrice);
                })
                .Where(x => x.Quantity > 0)
                .ToList();
            return new QsContractExcess(excess, contract.Currency, lines, settled);
        };
    }

    /// <summary>The request's downstream QS when that QS itself passes the contract; otherwise null.</summary>
    private static async Task<(ConstructionQsBatch Batch, QsContractExcess Excess)?> LinkedQsExcessAsync(AppDbContext db,
        PaymentRequest request, CancellationToken ct)
    {
        if (request.ConstructionQsBatchId is not int id) return null;
        var batch = await db.ConstructionQsBatches.AsNoTracking().Include(x => x.Lines).SingleAsync(x => x.ArchivedAt == null && x.Id == id, ct);
        var excess = (await QsContractExcessAsync(db, [request.ContractId], ct))(batch);
        return excess is null ? null : (batch, excess);
    }

    /// <summary>The most a purchase contract may pay (FR-035): a lower settlement value wins.</summary>
    internal static decimal Ceiling(decimal planned, decimal? settlement) =>
        settlement < planned ? settlement.Value : planned;

    internal static async Task<decimal> PlannedAsync(AppDbContext db, int contractId, decimal value, CancellationToken ct) =>
        value + (await db.ContractAppendices.AsNoTracking()
            .Where(x => x.ContractId == contractId && x.Status == ContractAppendixStatus.Approved && x.ArchivedAt == null)
            .Select(x => x.ValueDelta).ToListAsync(ct)).Sum();

    private static string OverContract(IReadOnlyDictionary<string, object> v) =>
        $"Đề nghị {v["request"]} làm tổng thanh toán của hợp đồng {v["contract"]} vượt giá trị hợp đồng và phụ lục đã duyệt " +
        $"{v["excess"]} {v["currency"]} (trần {v["ceiling"]}, đã tính {v["counted"]}).";

    /// <summary>
    /// The first three lines over the original contract lines (appendices have none, and the text says so); the
    /// excess amount when no line can be named.
    /// </summary>
    private static string Describe(QsContractExcess excess) =>
        excess.Lines.Count > 0
            ? string.Join("; ", excess.Lines.Take(3).Select(x =>
                $"{x.ItemCode} {Shown(x.Quantity)} {x.Unit} = {Shown(x.Amount)} {excess.Currency}"))
            : $"{Shown(excess.Amount)} {excess.Currency}";

    private static string Shown(decimal value) => value.ToString("#,##0.##", CultureInfo.InvariantCulture);
}
