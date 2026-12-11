using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a design schedule task (issue #571, phase 4): the task's approver gets the request, with the
/// assignee and the task's CC members in CC; the assignee gets the result with the approver (and a delegate who pressed
/// the button) and the CC members in CC. Rows are added to the context; the caller's save commits them with the step.
/// </summary>
public sealed class DesignTaskEmails(AppDbContext db, ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<DesignTaskEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "design-task.review-requested";
    public const string Approved = "design-task.review-approved";
    public const string Rejected = "design-task.review-rejected";
    public const string RefType = "DesignScheduleTask";

    /// <summary>Blocks the submit when the approver has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(int approverUserId, CancellationToken ct) =>
        Emails.EnsureReachableAsync(Requested, [approverUserId], ct);

    /// <summary>The task must be loaded with its approver, assignee and CC members.</summary>
    public async Task EnqueueRequestAsync(DesignScheduleTask task, int submitterId, CancellationToken ct)
    {
        if (await ContextAsync(task, ct) is not { } context) return;
        await Emails.EnqueueRequestAsync(Requested, RefType, task.Id, task.ApproverMember.UserId, submitterId,
            new HashSet<int> { submitterId }, Values(task, context, await Emails.NameOfAsync(submitterId, ct), null),
            context.Link, ct, CcUserIds(task));
    }

    public async Task EnqueueResultAsync(string code, DesignScheduleTask task, int deciderId, int? actedByUserId,
        string? reason, CancellationToken ct)
    {
        if (await ContextAsync(task, ct) is not { } context) return;
        await EnqueueResultAsync(code, RefType, task.Id, task.AssigneeMember.UserId, deciderId, actedByUserId,
            Values(task, context, "", reason), context.Link, ct, CcUserIds(task));
    }

    private static List<int> CcUserIds(DesignScheduleTask task) => task.CcMembers.Select(item => item.Member.UserId).ToList();

    private sealed record Context(string ProjectName, string Link);

    private async Task<Context?> ContextAsync(DesignScheduleTask task, CancellationToken ct)
    {
        if (LinkOf($"/admin/design-projects/{task.DesignProjectId}?tab=schedule", RefType, task.Id) is not { } link) return null;
        var project = await db.DesignProjects.AsNoTracking().Where(p => p.Id == task.DesignProjectId)
            .Select(p => p.ProjectCode + " · " + p.Name).FirstAsync(ct);
        return new Context(project, link);
    }

    private static Dictionary<string, string> Values(DesignScheduleTask task, Context context, string sender, string? reason) => new()
    {
        ["taskCode"] = task.Code,
        ["taskTitle"] = task.Name,
        ["projectName"] = context.ProjectName,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
