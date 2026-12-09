using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Infrastructure;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a contract appendix (VO). Everyone whose role holds the view-all contract right decides, except
/// the person who sent it (<see cref="ApprovalDecisionRules.ContractAppendixMayBeDecidedBy"/>), so each of them gets the request.
/// Rows are added to the context; the caller's save commits them with the status change.
/// </summary>
public sealed class ContractAppendixEmails(AppDbContext db, ApprovalEmailService emails, IPermissionService permissions,
    IHttpContextAccessor httpContext, ILogger<ContractAppendixEmails> logger)
{
    private const string ApproverPermission = "crm.contracts.view.all";
    public const string Requested = "appendix.review-requested";
    public const string Approved = "appendix.review-approved";
    public const string Rejected = "appendix.review-rejected";

    /// <summary>Blocks sending when one approver has no valid email (FR-042); the error names who.</summary>
    public async Task EnsureReachableAsync(int submitterId, CancellationToken ct) =>
        await emails.EnsureReachableAsync(await ApproverIdsAsync(submitterId, ct), ct);

    public async Task EnqueueRequestsAsync(ContractAppendix appendix, int submitterId, CancellationToken ct)
    {
        if (await ContextAsync(appendix, ct) is not { } context) return;
        var authors = new HashSet<int> { submitterId };
        if (context.OwnerUserId is int owner) authors.Add(owner);
        var values = Values(context, await emails.NameOfAsync(submitterId, ct), null);
        foreach (var approverId in await ApproverIdsAsync(submitterId, ct))
            await emails.EnqueueRequestAsync(Requested, "ContractAppendix", appendix.Id, approverId, submitterId, authors,
                values, context.Link, ct);
    }

    public async Task EnqueueResultAsync(string code, ContractAppendix appendix, int deciderId, int? actedByUserId,
        string? reason, CancellationToken ct)
    {
        if (appendix.SubmittedByUserId is not int submitter || await ContextAsync(appendix, ct) is not { } context) return;
        var deciders = new[] { deciderId, actedByUserId ?? deciderId }.Distinct().ToList();
        await emails.EnqueueResultAsync(code, "ContractAppendix", appendix.Id, submitter, deciders,
            Values(context, await emails.NameOfAsync(actedByUserId ?? deciderId, ct), reason), context.Link, ct);
    }

    private async Task<List<int>> ApproverIdsAsync(int submitterId, CancellationToken ct)
    {
        var active = await db.Users.AsNoTracking().Where(u => u.IsActive).Select(u => u.Id).ToListAsync(ct);
        var holders = await permissions.FilterByRolePermissionAsync(active, ApproverPermission, ct);
        return holders.Where(id => ApprovalDecisionRules.ContractAppendixMayBeDecidedBy(submitterId, id)).ToList();
    }

    private sealed record Context(string ContractNumber, int? OwnerUserId, string AppendixTitle, string Link);

    /// <summary>Without a request (no known address) no email is queued and the decision still saves.</summary>
    private async Task<Context?> ContextAsync(ContractAppendix appendix, CancellationToken ct)
    {
        var origin = PublicOrigin.FromRequest(httpContext.HttpContext?.Request);
        if (origin is null)
        {
            logger.LogWarning("Approval email skipped: operation=enqueue outcome=no-origin appendixId={AppendixId}", appendix.Id);
            return null;
        }
        var contract = await db.Contracts.AsNoTracking().Where(c => c.Id == appendix.ContractId)
            .Select(c => new { c.ContractNumber, c.OwnerUserId }).FirstOrDefaultAsync(ct);
        return contract is null ? null : new Context(contract.ContractNumber, contract.OwnerUserId,
            $"VO{appendix.VoNumber} – {appendix.Title}", $"{origin}/admin/contracts/{appendix.ContractId}");
    }

    private static Dictionary<string, string> Values(Context context, string sender, string? reason) => new()
    {
        ["contractNumber"] = context.ContractNumber,
        ["appendixTitle"] = context.AppendixTitle,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
