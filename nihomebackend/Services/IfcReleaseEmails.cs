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
    public const string RefType = "IfcRelease";

    /// <summary>Blocks the step when a holder has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(IEnumerable<int> holderUserIds, CancellationToken ct) =>
        Emails.EnsureReachableAsync(holderUserIds, ct);

    public async Task EnqueueRequestAsync(IfcRelease release, int holderId, int submitterId, string stepName, CancellationToken ct)
    {
        if (await ContextAsync(release, ct) is not { } context) return;
        await Emails.EnqueueRequestAsync(Requested, RefType, release.Id, holderId, submitterId,
            new HashSet<int> { submitterId, release.CreatedByUserId ?? submitterId },
            Values(release, context, stepName, await Emails.NameOfAsync(submitterId, ct), null), context.Link, ct,
            CreatorCc(release, submitterId));
    }

    /// <summary>The result goes to <paramref name="recipientId"/>; <paramref name="deciderId"/>, a delegate and <paramref name="alsoCcUserId"/> are copied.</summary>
    public async Task EnqueueResultAsync(string code, IfcRelease release, int recipientId, int deciderId, int? actedByUserId,
        string? stepName, string? reason, int? alsoCcUserId, CancellationToken ct)
    {
        if (await ContextAsync(release, ct) is not { } context) return;
        await EnqueueResultAsync(code, RefType, release.Id, recipientId, deciderId, actedByUserId,
            Values(release, context, stepName ?? "", "", reason), context.Link, ct, CreatorCc(release, recipientId, alsoCcUserId));
    }

    private static IReadOnlyCollection<int>? CreatorCc(IfcRelease release, int recipientId, int? alsoCcUserId = null) =>
        new[] { release.CreatedByUserId, alsoCcUserId }.OfType<int>().Where(id => id != recipientId).Distinct().ToList();

    private sealed record Context(string ProjectCode, string Link);

    private async Task<Context?> ContextAsync(IfcRelease release, CancellationToken ct)
    {
        if (LinkOf($"/admin/ifc-releases/{release.Id}", RefType, release.Id) is not { } link) return null;
        var code = await db.DesignProjects.AsNoTracking().Where(p => p.Id == release.DesignProjectId)
            .Select(p => p.ProjectCode).FirstAsync(ct);
        return new Context(code, link);
    }

    private static Dictionary<string, string> Values(IfcRelease release, Context context, string stepName, string sender,
        string? reason) => new()
        {
            ["releaseNumber"] = release.ReleaseNumber,
            ["releaseTitle"] = release.Title,
            ["projectCode"] = context.ProjectCode,
            ["stepName"] = stepName,
            ["senderName"] = sender,
            ["reason"] = reason ?? "",
        };
}
