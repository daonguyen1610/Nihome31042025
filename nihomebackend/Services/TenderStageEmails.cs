using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a tender's stage change (issue #571, phase 2): the chosen approver gets the request; the
/// requester gets the result with the approver (and a delegate who pressed the button) in CC. Rows are added to the
/// context; the caller's save commits them with the step.
/// </summary>
public sealed class TenderStageEmails(ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<TenderStageEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "tender.stage-requested";
    public const string Approved = "tender.stage-approved";
    public const string Returned = "tender.stage-returned";

    /// <summary>Blocks the request when the approver has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(int approverId, CancellationToken ct) => Emails.EnsureReachableAsync(Requested, [approverId], ct);

    public async Task EnqueueRequestAsync(Tender tender, int approverId, int requesterId, string stageLabel, CancellationToken ct)
    {
        if (LinkOf(tender) is not { } link) return;
        await Emails.EnqueueRequestAsync(Requested, "Tender", tender.Id, approverId, requesterId,
            new HashSet<int>([requesterId, .. tender.PreparerUserId.HasValue ? [tender.PreparerUserId.Value] : Array.Empty<int>()]),
            Values(tender, await Emails.NameOfAsync(requesterId, ct), null, stageLabel), link, ct);
    }

    public async Task EnqueueResultAsync(string code, Tender tender, int? requesterId, int deciderId, int? actedByUserId,
        string? reason, string stageLabel, CancellationToken ct)
    {
        if (requesterId is not int requester || LinkOf(tender) is not { } link) return;
        await EnqueueResultAsync(code, "Tender", tender.Id, requester, deciderId, actedByUserId,
            Values(tender, "", reason, stageLabel), link, ct);
    }

    private string? LinkOf(Tender tender) => LinkOf($"/admin/tenders/{tender.Id}", "Tender", tender.Id);

    private Dictionary<string, string> Values(Tender tender, string sender, string? reason, string stageLabel) => new()
    {
        ["tenderName"] = $"{tender.Code} · {tender.Name}",
        ["stage"] = stageLabel,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
