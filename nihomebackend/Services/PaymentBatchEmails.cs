using System.Globalization;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of the weekly payment run (#526, #571): the chosen approver gets the request, the accountant
/// gets the result once every line is decided. Rows are added to the context; the caller's save commits them.
/// </summary>
public sealed class PaymentBatchEmails(ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<PaymentBatchEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "payment-batch.approval-requested";
    public const string Decided = "payment-batch.decided";
    private const string RefType = nameof(PaymentBatch);

    public Task EnsureReachableAsync(int approverId, CancellationToken ct) => Emails.EnsureReachableAsync(Requested, [approverId], ct);

    public async Task EnqueueRequestAsync(PaymentBatch batch, IReadOnlyCollection<PaymentBatchTotalResponse> totals,
        CancellationToken ct)
    {
        if (LinkOf(PaymentBatchService.LinkOf(batch.Id), RefType, batch.Id) is not { } link) return;
        await Emails.EnqueueRequestAsync(Requested, RefType, batch.Id, batch.ApproverUserId, batch.SubmittedByUserId,
            new HashSet<int> { batch.SubmittedByUserId },
            await ValuesAsync(batch, batch.SubmittedByUserId, $"Tổng: {Money(totals)}.", ct), link, ct);
    }

    public async Task EnqueueResultAsync(PaymentBatch batch, int deciderId, int actedByUserId, CancellationToken ct)
    {
        if (LinkOf(PaymentBatchService.LinkOf(batch.Id), RefType, batch.Id) is not { } link) return;
        var approved = batch.Items.Count(x => x.Decision == PaymentBatchDecision.Approved);
        var returned = batch.Items.Where(x => x.Decision == PaymentBatchDecision.Returned).ToList();
        var detail = $"Đã duyệt {approved} khoản, trả lại {returned.Count} khoản." + string.Concat(returned.Select(x =>
            $" {x.VendorName} ({x.SupplierInvoiceNumber}): {x.DecisionReason}."));
        await EnqueueResultAsync(Decided, RefType, batch.Id, batch.SubmittedByUserId, deciderId, actedByUserId,
            await ValuesAsync(batch, actedByUserId, detail, ct), link, ct);
    }

    private static string Money(IEnumerable<PaymentBatchTotalResponse> totals) => string.Join("; ",
        totals.Select(x => $"{x.Amount.ToString("#,##0.##", CultureInfo.InvariantCulture)} {x.Currency}"));

    private async Task<Dictionary<string, string>> ValuesAsync(PaymentBatch batch, int senderId, string detail,
        CancellationToken ct) => new()
        {
            ["batchCode"] = batch.Code,
            ["payDate"] = batch.PayDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            ["detail"] = detail,
            ["senderName"] = await Emails.NameOfAsync(senderId, ct),
        };
}
