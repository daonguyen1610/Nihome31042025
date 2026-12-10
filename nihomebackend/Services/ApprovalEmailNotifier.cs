using NihomeBackend.Infrastructure;

namespace NihomeBackend.Services;

/// <summary>
/// What every flow's approval emails share: the absolute link of the record and the result email that copies the people
/// who decided. A flow derives from this and names its own codes, values and approvers. Rows are added to the context;
/// the flow's own save commits them with the step.
/// </summary>
public abstract class ApprovalEmailNotifier(ApprovalEmailService emails, IHttpContextAccessor httpContext, ILogger logger)
{
    protected ApprovalEmailService Emails { get; } = emails;
    protected ILogger Logger => logger;

    /// <summary>The site address of the running request; null outside a request.</summary>
    public string? RequestOrigin => PublicOrigin.FromRequest(httpContext.HttpContext?.Request);

    /// <summary>The absolute link; without a request (no known address) it is null, no email is queued and the decision still saves.</summary>
    protected string? LinkOf(string path, string refType, int refId)
    {
        var origin = RequestOrigin;
        if (origin is null)
            logger.LogWarning("Approval email skipped: operation=enqueue outcome=no-origin refType={RefType} refId={RefId}", refType, refId);
        return origin is null ? null : origin + path;
    }

    /// <summary>The result goes to the submitter; the approver and a delegate who pressed the button are copied.</summary>
    protected async Task EnqueueResultAsync(string code, string refType, int refId, int submitterId, int deciderId,
        int? actedByUserId, Dictionary<string, string> values, string link, CancellationToken ct,
        IReadOnlyCollection<int>? flowCcIds = null)
    {
        var deciders = new[] { deciderId, actedByUserId ?? deciderId }.Distinct().ToList();
        values["senderName"] = await Emails.NameOfAsync(actedByUserId ?? deciderId, ct);
        await Emails.EnqueueResultAsync(code, refType, refId, submitterId, deciders, values, link, ct, flowCcIds);
    }
}
