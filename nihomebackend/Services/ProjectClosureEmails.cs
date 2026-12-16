using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of gates 6 and 7 (issue #529, #571): the chosen approver gets the request, the submitter gets the result
/// with the approver (and a delegate who pressed the button) in CC. Rows are added to the context; the caller's save commits them
/// with the step.
/// </summary>
public sealed class ProjectClosureEmails(ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<ProjectClosureEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "project-closure.approval-requested";
    public const string Approved = "project-closure.approved";
    public const string Returned = "project-closure.returned";
    public const string RefType = nameof(ProjectClosureGate);

    /// <summary>Blocks the request when the approver has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(int approverId, CancellationToken ct) => Emails.EnsureReachableAsync(Requested, [approverId], ct);

    public async Task EnqueueRequestAsync(ProjectClosureGate row, OperationalProject project, CancellationToken ct)
    {
        if (LinkOf(project) is not { } link) return;
        var detail = row.LessonsLearned is { Length: > 0 } lessons ? $"Bài học kinh nghiệm: {lessons}" : row.SubmitNote ?? "";
        await Emails.EnqueueRequestAsync(Requested, RefType, row.Id, row.ApproverUserId, row.SubmittedByUserId,
            new HashSet<int> { row.SubmittedByUserId }, await ValuesAsync(row, project, row.SubmittedByUserId, detail, null, ct), link, ct);
    }

    public async Task EnqueueResultAsync(ProjectClosureGate row, OperationalProject project, int deciderId, int? actedByUserId,
        bool approved, CancellationToken ct)
    {
        if (LinkOf(project) is not { } link) return;
        var detail = approved ? ApprovedDetail(row) : "";
        var values = await ValuesAsync(row, project, actedByUserId ?? deciderId, detail, approved ? null : row.DecisionNote, ct);
        await EnqueueResultAsync(approved ? Approved : Returned, RefType, row.Id, row.SubmittedByUserId, deciderId, actedByUserId,
            values, link, ct);
    }

    /// <summary>What the approval changed: the warranty deadline for gate 6, the closed project for gate 7.</summary>
    private static string ApprovedDetail(ProjectClosureGate row) => row.Gate == ProjectClosureGateKind.ProjectClose
        ? "Dự án đã chuyển sang Hoàn thành."
        : row.WarrantyEndsOn is { } endsOn ? $"Hạn bảo hành đến {endsOn:dd/MM/yyyy}." : "";

    private string? LinkOf(OperationalProject project) =>
        LinkOf($"/admin/operational-projects/{project.Id}?tab=closure", nameof(OperationalProject), project.Id);

    private async Task<Dictionary<string, string>> ValuesAsync(ProjectClosureGate row, OperationalProject project, int senderId,
        string detail, string? reason, CancellationToken ct) => new()
        {
            ["gateName"] = row.Gate == ProjectClosureGateKind.ProjectClose ? "Cổng 7: đóng dự án" : "Cổng 6: bàn giao, quyết toán và bảo hành",
            ["projectCode"] = project.Code,
            ["projectName"] = project.Name,
            ["detail"] = detail,
            ["senderName"] = await Emails.NameOfAsync(senderId, ct),
            ["reason"] = reason ?? "",
        };
}
