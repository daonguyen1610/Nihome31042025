using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a project master schedule (issue #571, phase 5): the request to the chosen approver copying the
/// author, the notice to the old approver when the author sends a waiting schedule to someone else, the rejection to the
/// author copying the approver, and one publication email per follower. The request and the publication are previewed
/// before the step; the queued rows are the ones shown. Rows are added to the context; the caller's save commits them.
/// </summary>
public sealed class ProjectScheduleNotifier(AppDbContext db, ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<ProjectScheduleNotifier> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string RefType = "ProjectScheduleRevision";
    public const string Requested = "project-schedule.approval-requested";
    public const string Rejected = "project-schedule.rejected";
    public const string Reassigned = "project-schedule.reassigned";
    public const string Published = "project-schedule.published";
    /// <summary>A change summary longer than this ends with "…", so a large revision never outgrows the email body.</summary>
    public const int MaxSummaryLength = ApprovalEmailTemplates.MaxSummaryLength;
    private const string RequestEvent = "Yêu cầu duyệt tiến độ tổng thể";
    private const string PublishedEvent = "Tiến độ tổng thể đã cập nhật";

    /// <summary>The schedule tab of the project; Chờ tôi duyệt links the same way.</summary>
    public static string LinkPath(int projectId) => $"/admin/operational-projects/{projectId}?tab=schedule";

    /// <summary>The approver's request exactly as it will be queued; null when the email is switched off.</summary>
    public async Task<ApprovalEmail?> PreviewRequestAsync(ProjectScheduleRevision revision, int approverId, int authorId,
        string changeSummary, CancellationToken ct)
    {
        await Emails.EnsureReachableAsync(Requested, [approverId], ct);
        if (Link(revision) is not { } link) return null;
        var values = await ValuesAsync(revision, RequestEvent, changeSummary, authorId, ct);
        return await Emails.PreviewRequestAsync(Requested, RefType, revision.Id, approverId, authorId,
            new HashSet<int> { authorId }, values, link, ct);
    }

    /// <summary>Queues the request, unless one to the same approver is still waiting to go out.</summary>
    public async Task QueueRequestAsync(ProjectScheduleRevision revision, int approverId, int authorId, string changeSummary,
        CancellationToken ct)
    {
        if (Link(revision) is not { } link || await db.ApprovalEmails.AnyAsync(e => e.RefEntityType == RefType && e.RefEntityId == revision.Id
                && e.TemplateCode == Requested && e.ToUserId == approverId
                && (e.Status == ApprovalEmail.Pending || e.Status == ApprovalEmail.Sending), ct))
            return;
        var values = await ValuesAsync(revision, RequestEvent, changeSummary, authorId, ct);
        await Emails.EnqueueRequestAsync(Requested, RefType, revision.Id, approverId, authorId,
            new HashSet<int> { authorId }, values, link, ct);
    }

    /// <summary>The old approver and the delegates who got their request no longer need to decide; the author who moved the schedule is copied.</summary>
    public async Task QueueReassignedAsync(ProjectScheduleRevision revision, int oldApproverId, int authorId, CancellationToken ct)
    {
        if (Link(revision) is not { } link) return;
        var values = await ValuesAsync(revision, "Tiến độ tổng thể đã chuyển người duyệt khác", "", authorId, ct);
        var delegates = await Emails.RequestDelegatesAsync(Requested, RefType, revision.Id, oldApproverId, ct);
        await Emails.EnqueueResultAsync(Reassigned, RefType, revision.Id, oldApproverId, [authorId], values, link, ct, delegates);
    }

    /// <summary>The rejection goes to the author, copying the approver and a delegate who pressed the button.</summary>
    public async Task QueueRejectedAsync(ProjectScheduleRevision revision, int approverId, int? actedByUserId, string reason,
        CancellationToken ct)
    {
        if (Link(revision) is not { } link) return;
        var values = await ValuesAsync(revision, "Tiến độ tổng thể bị trả lại", "", null, ct);
        values["reason"] = reason;
        await EnqueueResultAsync(Rejected, RefType, revision.Id, AuthorOf(revision), approverId, actedByUserId, values, link, ct);
    }

    /// <summary>
    /// The publication email as it will be queued: one for the event, to the first follower with a valid email and
    /// copying the others. Empty when nobody can receive it or the email is switched off.
    /// </summary>
    public async Task<List<ApprovalEmail>> PreviewPublishedAsync(ProjectScheduleRevision revision, IEnumerable<int> followers,
        string changes, int publisherId, CancellationToken ct)
    {
        if (await PublishedMessageAsync(revision, followers, changes, publisherId, ct) is not var (to, cc, values, link)) return [];
        return await Emails.PreviewResultAsync(Published, RefType, revision.Id, to, cc, values, link, ct) is { } row ? [row] : [];
    }

    public async Task QueuePublishedAsync(ProjectScheduleRevision revision, IEnumerable<int> followers, string changes,
        int publisherId, CancellationToken ct)
    {
        if (await PublishedMessageAsync(revision, followers, changes, publisherId, ct) is not var (to, cc, values, link)) return;
        await Emails.EnqueueResultAsync(Published, RefType, revision.Id, to, cc, values, link, ct);
    }

    private async Task<(int To, List<int> Cc, Dictionary<string, string> Values, string Link)?> PublishedMessageAsync(
        ProjectScheduleRevision revision, IEnumerable<int> followers, string changes, int publisherId, CancellationToken ct)
    {
        if (Link(revision) is not { } link || await ReachableAsync(followers, ct) is not [var to, .. var cc]) return null;
        var values = await ValuesAsync(revision, PublishedEvent, changes, publisherId, ct);
        var names = new List<string>();
        foreach (var id in cc.Prepend(to)) names.Add(await Emails.NameOfAsync(id, ct));
        values["recipientName"] = string.Join(", ", names);
        return (to, cc, values, link);
    }

    /// <summary>Who sent the schedule; one sent before the sender was stored goes to its creator.</summary>
    public static int AuthorOf(ProjectScheduleRevision revision) => revision.SubmittedByUserId ?? revision.CreatedByUserId;

    public static string CapSummary(string summary) =>
        summary.Length <= MaxSummaryLength ? summary : string.Concat(summary.AsSpan(0, MaxSummaryLength - 1), "…");

    private string? Link(ProjectScheduleRevision revision) => LinkOf(LinkPath(revision.OperationalProjectId), RefType, revision.Id);

    private async Task<List<int>> ReachableAsync(IEnumerable<int> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        var missing = (await Emails.WithoutEmailAsync(ids, ct)).Select(p => p.UserId).ToHashSet();
        return ids.Where(id => !missing.Contains(id)).ToList();
    }

    private async Task<Dictionary<string, string>> ValuesAsync(ProjectScheduleRevision revision, string eventName,
        string changeSummary, int? senderId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(p => p.Id == revision.OperationalProjectId)
            .Select(p => new { p.Code, p.Name }).SingleAsync(ct);
        var values = new Dictionary<string, string>
        {
            ["eventName"] = eventName,
            ["projectCode"] = project.Code,
            ["projectName"] = project.Name,
            ["version"] = revision.Version.ToString(CultureInfo.InvariantCulture),
            ["changeReason"] = revision.ChangeReason ?? "—",
            ["changeSummary"] = CapSummary(changeSummary),
        };
        if (senderId is int sender) values["senderName"] = await Emails.NameOfAsync(sender, ct);
        return values;
    }
}
