using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// 007-finance FR-035, FR-036 and FR-039 (#743): payment requests of a purchase contract never pass the contract
/// ceiling, nor the certified amount of the downstream QS they are linked to.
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

        void EnsureWithin(IReadOnlyCollection<Amount> used, decimal ceiling, string code, string? batch,
            Func<IReadOnlyDictionary<string, object>, string> message)
        {
            // Amounts that all share the contract currency are compared as typed; otherwise everything goes to VND,
            // one conversion per currency subtotal.
            var target = used.Append(current).All(x => x.Currency == contract.Currency) ? contract.Currency : "VND";
            decimal Sum(IEnumerable<Amount> amounts) => amounts.GroupBy(x => x.Currency)
                .Sum(group => MoneyDisplay.Convert(group.Sum(x => x.Value), group.Key, target, rate));
            var limit = MoneyDisplay.Convert(ceiling, contract.Currency, target, rate);
            var excess = Sum(used.Append(current)) - limit;
            if (excess <= 0) return;
            var values = new Dictionary<string, object>
            {
                ["request"] = request.Code,
                ["contract"] = contract.ContractNumber,
                ["excess"] = Shown(excess),
                ["ceiling"] = Shown(limit),
                ["counted"] = Shown(Sum(used)),
                ["currency"] = target,
            };
            if (batch is not null) values["batch"] = batch;
            throw new FinanceOperationException(message(values), code, values: values);
        }

        var appendices = await db.ContractAppendices.AsNoTracking()
            .Where(x => x.ContractId == request.ContractId && x.Status == ContractAppendixStatus.Approved)
            .Select(x => x.ValueDelta).ToListAsync(ct);
        var planned = contract.Value + appendices.Sum();
        if (contract.SettlementValue is decimal settlement && settlement < planned)
            EnsureWithin(others, settlement, "PAYMENT_OVER_SETTLEMENT", null, v =>
                $"Đề nghị {v["request"]} làm tổng thanh toán của hợp đồng {v["contract"]} vượt giá trị quyết toán {v["excess"]} {v["currency"]} " +
                $"(trần {v["ceiling"]}, đã tính {v["counted"]}). Hợp đồng đã quyết toán nên thêm phụ lục không mở được. Hãy từ chối hoặc hủy đề nghị.");
        else
            EnsureWithin(others, planned, "PAYMENT_OVER_CONTRACT", null, v =>
                $"Đề nghị {v["request"]} làm tổng thanh toán của hợp đồng {v["contract"]} vượt giá trị hợp đồng và phụ lục đã duyệt {v["excess"]} {v["currency"]} " +
                $"(trần {v["ceiling"]}, đã tính {v["counted"]}). Cần phụ lục hợp đồng được duyệt cho phần vượt, hoặc từ chối, hủy đề nghị.");

        if (request.ConstructionQsBatchId is not int linkedId) return;
        var batches = await db.ConstructionQsBatches.AsNoTracking()
            .Where(x => x.ContractId == request.ContractId && x.Direction == ConstructionQsDirection.Downstream)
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

    private static string Shown(decimal value) => value.ToString("#,##0.##", CultureInfo.InvariantCulture);
}
