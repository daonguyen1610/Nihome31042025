using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of the Cổng 1 assessment (issue #571, phase 2): the current step's approver gets the request, the
/// sender gets the result with the approver (and a delegate who pressed the button) in CC. Rows are added to the context;
/// the caller's save commits them with the step.
/// </summary>
public sealed class OpportunityAssessmentEmails(AppDbContext db, ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<OpportunityAssessmentEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "opportunity.assessment-requested";
    public const string Approved = "opportunity.assessment-approved";
    public const string Returned = "opportunity.assessment-returned";
    public const string Stopped = "opportunity.assessment-stopped";

    /// <summary>Blocks the step when an approver has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(IEnumerable<int> approverIds, CancellationToken ct) =>
        Emails.EnsureReachableAsync(Requested, approverIds, ct);

    public async Task EnqueueRequestAsync(int opportunityId, int approverId, int submitterId, CancellationToken ct)
    {
        if (await ContextAsync(opportunityId, ct) is not { } context) return;
        var authors = new HashSet<int> { submitterId };
        if (context.OwnerUserId is int owner) authors.Add(owner);
        await Emails.EnqueueRequestAsync(Requested, "Opportunity", opportunityId, approverId, submitterId, authors,
            Values(context, await Emails.NameOfAsync(submitterId, ct), null), context.Link, ct);
    }

    public async Task EnqueueResultAsync(string code, int opportunityId, int? submitterId, int deciderId, int? actedByUserId,
        string? reason, CancellationToken ct)
    {
        if (submitterId is not int submitter || await ContextAsync(opportunityId, ct) is not { } context) return;
        await EnqueueResultAsync(code, "Opportunity", opportunityId, submitter, deciderId, actedByUserId,
            Values(context, "", reason), context.Link, ct);
    }

    private sealed record Context(string Name, string CustomerName, int? OwnerUserId, string Link);

    private async Task<Context?> ContextAsync(int opportunityId, CancellationToken ct)
    {
        if (LinkOf($"/admin/opportunities/{opportunityId}", "Opportunity", opportunityId) is not { } link) return null;
        var row = await db.Opportunities.AsNoTracking().Where(o => o.Id == opportunityId)
            .Select(o => new { o.Name, CustomerName = o.Customer.Name, o.OwnerUserId }).FirstOrDefaultAsync(ct);
        return row is null ? null : new Context(row.Name, row.CustomerName, row.OwnerUserId, link);
    }

    private static Dictionary<string, string> Values(Context context, string sender, string? reason) => new()
    {
        ["opportunityName"] = context.Name,
        ["customerName"] = context.CustomerName,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
