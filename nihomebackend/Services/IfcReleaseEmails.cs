using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of an IFC release (issue #571, phase 4): the holder of the current step gets the request; the
/// sender gets the result (released, returned or withdrawn) with the people who decided in CC, and the holder in CC
/// when the release is withdrawn. The creator is copied when they are not the sender. Rows are added to the context;
/// the caller's save commits them with the step.
/// </summary>
public sealed class IfcReleaseEmails(AppDbContext db, ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<IfcReleaseEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "ifc-release.approval-requested";
    public const string Released = "ifc-release.released";
    public const string Returned = "ifc-release.returned";
    public const string Withdrawn = "ifc-release.withdrawn";
    public const string Overdue = "ifc-release.approval-overdue";
    public const string RefType = "IfcRelease";

    /// <summary>Blocks the step when a holder has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(IEnumerable<int> holderUserIds, CancellationToken ct) =>
        Emails.EnsureReachableAsync(holderUserIds, ct);

    public async Task EnqueueRequestAsync(IfcRelease release, int holderId, int submitterId, string stepName, CancellationToken ct)
    {
        if (await ContextAsync(release, ct) is not { } context) return;
        await Emails.EnqueueRequestAsync(Requested, RefType, release.Id, holderId, submitterId,
            new HashSet<int> { submitterId, release.CreatedByUserId ?? submitterId },
            Values(release.ReleaseNumber, release.Title, context.ProjectCode, stepName,
                await Emails.NameOfAsync(submitterId, ct), null), context.Link, ct,
            CreatorCc(release.CreatedByUserId, submitterId));
    }

    /// <summary>
    /// The reminder for a step past its hours goes to the holder like the request did. The background worker has no
    /// request to take the site address from, so the link reuses the address of the release's last request email; with
    /// none queued (switch off, or sent outside a request) the reminder is skipped.
    /// </summary>
    public async Task EnqueueOverdueAsync(int releaseId, string releaseNumber, string title, string projectCode, int holderId,
        int submitterId, int? creatorId, string stepName, string dueAt, CancellationToken ct)
    {
        if (await OriginOfLastRequestAsync(releaseId, ct) is not { } origin)
        {
            Logger.LogWarning("Approval email skipped: operation=enqueue-overdue outcome=no-request-email refType={RefType} refId={RefId}",
                RefType, releaseId);
            return;
        }
        var values = Values(releaseNumber, title, projectCode, stepName, await Emails.NameOfAsync(submitterId, ct), null);
        values["dueAt"] = dueAt;
        await Emails.EnqueueRequestAsync(Overdue, RefType, releaseId, holderId, submitterId,
            new HashSet<int> { submitterId, creatorId ?? submitterId }, values, origin + PathOf(releaseId), ct,
            CreatorCc(creatorId, submitterId));
    }

    private static string PathOf(int releaseId) => $"/admin/ifc-releases/{releaseId}";

    private async Task<string?> OriginOfLastRequestAsync(int releaseId, CancellationToken ct)
    {
        var body = await db.ApprovalEmails.AsNoTracking()
            .Where(item => item.RefEntityType == RefType && item.RefEntityId == releaseId && item.TemplateCode == Requested)
            .OrderByDescending(item => item.Id).Select(item => item.Body).FirstOrDefaultAsync(ct);
        var match = body is null ? null : Regex.Match(body, $"href=\"(?<origin>https?://[^\"]+?){Regex.Escape(PathOf(releaseId))}\"",
            RegexOptions.IgnoreCase);
        return match is { Success: true } ? match.Groups["origin"].Value : null;
    }

    /// <summary>The result goes to <paramref name="recipientId"/>; <paramref name="deciderId"/>, a delegate and <paramref name="alsoCcUserId"/> are copied.</summary>
    public async Task EnqueueResultAsync(string code, IfcRelease release, int recipientId, int deciderId, int? actedByUserId,
        string? stepName, string? reason, int? alsoCcUserId, CancellationToken ct)
    {
        if (await ContextAsync(release, ct) is not { } context) return;
        await EnqueueResultAsync(code, RefType, release.Id, recipientId, deciderId, actedByUserId,
            Values(release.ReleaseNumber, release.Title, context.ProjectCode, stepName ?? "", "", reason), context.Link, ct,
            CreatorCc(release.CreatedByUserId, recipientId, alsoCcUserId));
    }

    private static IReadOnlyCollection<int>? CreatorCc(int? creatorId, int recipientId, int? alsoCcUserId = null) =>
        new[] { creatorId, alsoCcUserId }.OfType<int>().Where(id => id != recipientId).Distinct().ToList();

    private sealed record Context(string ProjectCode, string Link);

    private async Task<Context?> ContextAsync(IfcRelease release, CancellationToken ct)
    {
        if (LinkOf(PathOf(release.Id), RefType, release.Id) is not { } link) return null;
        var code = await db.DesignProjects.AsNoTracking().Where(p => p.Id == release.DesignProjectId)
            .Select(p => p.ProjectCode).FirstAsync(ct);
        return new Context(code, link);
    }

    private static Dictionary<string, string> Values(string releaseNumber, string title, string projectCode, string stepName,
        string sender, string? reason) => new()
        {
            ["releaseNumber"] = releaseNumber,
            ["releaseTitle"] = title,
            ["projectCode"] = projectCode,
            ["stepName"] = stepName,
            ["senderName"] = sender,
            ["reason"] = reason ?? "",
        };
}
