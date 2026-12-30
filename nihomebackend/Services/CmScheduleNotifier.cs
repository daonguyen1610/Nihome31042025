using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a CM plan (issue #571, phase 5): the request to the project PM copying the sender, the result to
/// the sender copying the PM, and the withdrawn notice to the PM copying the author. The sender confirms the request in a
/// preview; the queued row is the one that was shown. Rows are added to the context; the caller's save commits them.
/// </summary>
public sealed class CmScheduleNotifier(AppDbContext db, IDataProtectionProvider protection, ApprovalEmailService emails,
    IHttpContextAccessor httpContext, ILogger<CmScheduleNotifier> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string RefType = "CmScheduleBaseline";
    public const string Requested = "cm-schedule.approval-requested";
    public const string Approved = "cm-schedule.approved";
    public const string Rejected = "cm-schedule.rejected";
    public const string Withdrawn = "cm-schedule.withdrawn";
    private const string PmRoleKey = "approvalEmail.noDecider.cmSchedule";
    private const string PmRoleName = "PM dự án";
    private readonly ApprovalRequestPreview preview = new(protection.CreateProtector("CmSchedule.EmailPreview.v2"));
    private sealed record Rendered(ApprovalEmail? Row, Dictionary<string, string> Values, string Link);

    /// <summary>Stops the send when the project has no PM, then when the PM has no valid email (FR-042).</summary>
    public Task EnsurePmAsync(int? projectManagerId, CancellationToken ct) =>
        Emails.EnsureDecidersAsync(Requested, projectManagerId is int pm ? [pm] : [], PmRoleKey, PmRoleName, ct);

    public async Task<ProjectScheduleEmailPreviewResponse> PreviewAsync(CmScheduleBaseline baseline, int actor, CancellationToken ct)
    {
        var rendered = await RenderAsync(baseline, actor, ct);
        return preview.Create(baseline.Id, actor, baseline.RowVersion, rendered.Row);
    }

    /// <summary>Queues the request exactly as previewed; a changed plan, template or recipient asks for a new preview.</summary>
    public async Task QueueAsync(CmScheduleBaseline baseline, int actor, string previewToken, CancellationToken ct)
    {
        var rendered = await RenderAsync(baseline, actor, ct);
        if (!preview.Matches(previewToken, baseline.Id, actor, baseline.RowVersion, rendered.Row))
            throw new CmScheduleException("emailPreviewRequired");
        await Emails.EnqueueRequestAsync(Requested, RefType, baseline.Id, baseline.ApproverUserId, actor,
            new HashSet<int> { baseline.CreatedByUserId, actor }, rendered.Values, rendered.Link, ct);
    }

    /// <summary>The decision goes to the sender, copying the PM and a delegate who pressed the button.</summary>
    public async Task QueueResultAsync(CmScheduleBaseline baseline, bool approved, string? note, int deciderId, int? actedByUserId,
        CancellationToken ct)
    {
        if (Link(baseline) is not { } link) return;
        var values = await ValuesAsync(baseline, approved ? "Kế hoạch CM đã được duyệt" : "Kế hoạch CM bị trả lại", ct);
        if (!approved) values["reason"] = note ?? "";
        await EnqueueResultAsync(approved ? Approved : Rejected, RefType, baseline.Id,
            baseline.SubmittedByUserId ?? baseline.CreatedByUserId, deciderId, actedByUserId, values, link, ct, [baseline.ApproverUserId]);
    }

    /// <summary>The author withdrew a plan still waiting: the PM and the delegates who got the request no longer need to decide; the author is copied.</summary>
    public async Task QueueWithdrawnAsync(CmScheduleBaseline baseline, CancellationToken ct)
    {
        if (Link(baseline) is not { } link) return;
        var values = await ValuesAsync(baseline, "Kế hoạch CM đã được rút", ct);
        var delegates = await Emails.RequestDelegatesAsync(Requested, RefType, baseline.Id, baseline.ApproverUserId, ct);
        await EnqueueResultAsync(Withdrawn, RefType, baseline.Id, baseline.ApproverUserId, baseline.CreatedByUserId, null,
            values, link, ct, delegates);
    }

    /// <summary>The CM schedule page of the project; Chờ tôi duyệt links the same way.</summary>
    public static string LinkPath(int projectId) => $"/admin/construction/cm/schedule?projectId={projectId}";

    private string? Link(CmScheduleBaseline baseline) => LinkOf(LinkPath(baseline.OperationalProjectId), RefType, baseline.Id);

    private async Task<Rendered> RenderAsync(CmScheduleBaseline baseline, int senderId, CancellationToken ct)
    {
        await EnsurePmAsync(await db.OperationalProjects.AsNoTracking().Where(x => x.Id == baseline.OperationalProjectId)
            .Select(x => x.ProjectManagerUserId).SingleAsync(ct), ct);
        if (!await db.Users.AnyAsync(x => x.Id == baseline.ApproverUserId && x.IsActive, ct)) throw new CmScheduleException("pmRequired");
        await Emails.EnsureReachableAsync(Requested, [baseline.ApproverUserId], ct);
        var link = Link(baseline) ?? throw new CmScheduleException("emailPreviewRequired");
        var values = await ValuesAsync(baseline, "Yêu cầu duyệt kế hoạch CM", ct);
        values["senderName"] = await Emails.NameOfAsync(senderId, ct);
        var row = await Emails.PreviewRequestAsync(Requested, RefType, baseline.Id, baseline.ApproverUserId, senderId,
            new HashSet<int> { baseline.CreatedByUserId, senderId }, values, link, ct);
        return new(row, values, link);
    }

    private async Task<Dictionary<string, string>> ValuesAsync(CmScheduleBaseline baseline, string eventName, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == baseline.OperationalProjectId)
            .Select(x => new { x.Code, x.Name }).SingleAsync(ct);
        var lines = JsonSerializer.Deserialize<List<CmScheduleLine>>(baseline.ItemsJson)!;
        return new()
        {
            ["eventName"] = eventName,
            ["projectCode"] = project.Code,
            ["projectName"] = project.Name,
            ["version"] = baseline.Version.ToString(CultureInfo.InvariantCulture),
            ["changeReason"] = baseline.ChangeReason,
            ["changeSummary"] = ProjectScheduleNotifier.CapSummary(string.Join("\n", lines.Select(x =>
                $"{x.Wbs} · {x.Name}: {Day(x.PlannedStart)} – {Day(x.PlannedEnd)} · tỷ trọng {x.Weight.ToString("0.##", CultureInfo.InvariantCulture)}"))),
        };
    }

    private static string Day(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
