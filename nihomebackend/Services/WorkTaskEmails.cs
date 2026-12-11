using NihomeBackend.Constants;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a work task that needs confirmation (issue #571, phase 3): its approver, or the package lead
/// when none is named, gets the request when the task is reported done; the assignee gets the result; the approver
/// learns when a task waiting for them is reopened, cancelled or disabled (decision 10/12/2026). Tasks are loaded with
/// their work package. Rows are added to the context; the caller's save commits them with the step.
/// </summary>
public sealed class WorkTaskEmails(ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<WorkTaskEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string RefType = EntityTypes.DepartmentWorkTask;
    public const string Requested = "work-task.confirm-requested";
    public const string Confirmed = "work-task.confirmed";
    public const string Returned = "work-task.confirm-returned";
    public const string Withdrawn = "work-task.confirm-withdrawn";

    public static int ApproverOf(DepartmentWorkTask task) => task.ApproverUserId ?? task.WorkPackage.LeadUserId;

    /// <summary>Blocks the completion when an approver other than the actor has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(IEnumerable<DepartmentWorkTask> tasks, int actorId, CancellationToken ct) =>
        Emails.EnsureReachableAsync(Requested, tasks.Select(ApproverOf).Where(id => id != actorId), ct);

    /// <summary>The request copies the person who reported the task done and its assignee.</summary>
    public async Task EnqueueRequestAsync(DepartmentWorkTask task, int actorId, CancellationToken ct)
    {
        var approver = ApproverOf(task);
        if (approver == actorId || LinkFor(task) is not { } link) return;
        await Emails.EnqueueRequestAsync(Requested, RefType, task.Id, approver, actorId,
            new HashSet<int> { task.AssigneeUserId, actorId }, Values(task, await Emails.NameOfAsync(actorId, ct), null),
            link, ct, [task.AssigneeUserId]);
    }

    public async Task EnqueueResultAsync(string code, DepartmentWorkTask task, int deciderId, int? actedByUserId,
        string? reason, CancellationToken ct)
    {
        if (LinkFor(task) is not { } link) return;
        await EnqueueResultAsync(code, RefType, task.Id, task.AssigneeUserId, deciderId, actedByUserId,
            Values(task, "", reason), link, ct);
    }

    /// <summary>The approver no longer needs to confirm; the person who acted is copied.</summary>
    public async Task EnqueueWithdrawnAsync(DepartmentWorkTask task, int actorId, CancellationToken ct)
    {
        var approver = ApproverOf(task);
        if (approver == actorId || LinkFor(task) is not { } link) return;
        await EnqueueResultAsync(Withdrawn, RefType, task.Id, approver, actorId, null, Values(task, "", null), link, ct);
    }

    private string? LinkFor(DepartmentWorkTask task) =>
        LinkOf($"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}", RefType, task.Id);

    private static Dictionary<string, string> Values(DepartmentWorkTask task, string sender, string? reason) => new()
    {
        ["taskTitle"] = task.Title,
        ["packageName"] = $"{task.WorkPackage.Code} · {task.WorkPackage.Name}",
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
