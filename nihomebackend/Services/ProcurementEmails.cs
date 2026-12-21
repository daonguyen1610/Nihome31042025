using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a project BOQ revision and a material request (issue #571, phase 3). Both are decided by the
/// project's PM or a BGĐ member holding the flow's approve right, never by the person who made or sent the record; a
/// material request above limit A by BGĐ only. Each of them gets the request, the same people who see it in Chờ tôi
/// duyệt. Rows are added to the context; the caller's save commits them with the step.
/// </summary>
public sealed class ProcurementEmails(AppDbContext db, ApprovalEmailService emails, IPermissionService permissions,
    IHttpContextAccessor httpContext, ILogger<ProcurementEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string BoqRefType = EntityTypes.ProjectBoqRevision;
    public const string BoqRequested = "boq-revision.requested";
    public const string BoqApproved = "boq-revision.approved";
    public const string BoqRejected = "boq-revision.rejected";
    public const string RequestRefType = EntityTypes.MaterialRequest;
    public const string RequestRequested = "material-request.requested";
    public const string SiteCheckRequested = "material-request.site-check-requested";
    public const string RequestApproved = "material-request.approved";
    public const string RequestRejected = "material-request.rejected";
    public const string RequestCancelled = "material-request.cancelled";
    private const string BoqApprovePermission = "proc.boq.approve";
    private const string RequestApprovePermission = "proc.material-requests.approve";

    /// <summary>Blocks the submit when nobody may decide the BOQ or one decider has no valid email (FR-042).</summary>
    public async Task EnsureBoqDecidersAsync(ProjectBoqRevision revision, int submitterId, CancellationToken ct) =>
        await Emails.EnsureDecidersAsync(BoqRequested, await BoqDeciderIdsAsync(revision, submitterId, ct),
            "approvalEmail.noDecider.boqRevision", "PM dự án hoặc thành viên Ban Giám đốc có quyền duyệt BOQ", ct);

    public async Task EnqueueBoqRequestsAsync(ProjectBoqRevision revision, int submitterId, CancellationToken ct)
    {
        if (await BoqContextAsync(revision, ct) is not { } context) return;
        var values = BoqValues(revision, context, await Emails.NameOfAsync(submitterId, ct), null);
        var authors = new HashSet<int> { submitterId, revision.PreparedByUserId };
        await Emails.EnqueueGroupRequestAsync(BoqRequested, BoqRefType, revision.Id, await BoqDeciderIdsAsync(revision, submitterId, ct),
            submitterId, authors, values, context.Link, ct);
    }

    /// <summary>The result goes to the person who sent the BOQ; the preparer is copied when someone else.</summary>
    public async Task EnqueueBoqResultAsync(string code, ProjectBoqRevision revision, int deciderId, int? actedByUserId,
        CancellationToken ct)
    {
        if (revision.SubmittedByUserId is not int submitter || await BoqContextAsync(revision, ct) is not { } context) return;
        await EnqueueResultAsync(code, BoqRefType, revision.Id, submitter, deciderId, actedByUserId,
            BoqValues(revision, context, "", revision.DecisionReason), context.Link, ct, [revision.PreparedByUserId]);
    }

    /// <summary>Blocks the submit when nobody may decide the request or one decider has no valid email (FR-042).</summary>
    public async Task EnsureRequestDecidersAsync(MaterialRequest request, CancellationToken ct) =>
        await Emails.EnsureDecidersAsync(RequestRequested, await RequestDeciderIdsAsync(request, ct),
            request.RequiresBoardApproval ? "approvalEmail.noDecider.materialRequestBoard" : "approvalEmail.noDecider.materialRequest",
            request.RequiresBoardApproval
                ? "thành viên Ban Giám đốc có quyền duyệt yêu cầu vật tư (vượt hạn mức A)"
                : "PM dự án hoặc thành viên Ban Giám đốc có quyền duyệt yêu cầu vật tư", ct);

    public async Task EnqueueSiteCheckAsync(MaterialRequest request, int checker, CancellationToken ct)
    {
        await Emails.EnsureReachableAsync(SiteCheckRequested, [checker], ct);
        if (await RequestContextAsync(request, ct) is not { } context) return;
        var sender = request.SiteRequesterUserId;
        var values = RequestValues(request, context, await Emails.NameOfAsync(sender, ct), null);
        await Emails.EnqueueRequestAsync(SiteCheckRequested, RequestRefType, request.Id, checker, sender,
            new HashSet<int> { sender }, values, context.Link, ct);
    }

    public async Task EnqueueRequestRequestsAsync(MaterialRequest request, CancellationToken ct)
    {
        if (await RequestContextAsync(request, ct) is not { } context) return;
        var requester = request.SiteRequesterUserId;
        var values = RequestValues(request, context, await Emails.NameOfAsync(requester, ct), null);
        await Emails.EnqueueGroupRequestAsync(RequestRequested, RequestRefType, request.Id, await RequestDeciderIdsAsync(request, ct),
            requester, new HashSet<int> { requester }, values, context.Link, ct);
    }

    public async Task EnqueueRequestResultAsync(string code, MaterialRequest request, int deciderId, int? actedByUserId,
        CancellationToken ct)
    {
        if (await RequestContextAsync(request, ct) is not { } context) return;
        await EnqueueResultAsync(code, RequestRefType, request.Id, request.SiteRequesterUserId, deciderId, actedByUserId,
            RequestValues(request, context, "", request.DecisionReason), context.Link, ct);
    }

    /// <summary>
    /// The cancel email (decision 10/12/2026): one email to the requester with the canceller in CC; when the requester
    /// cancels a request still waiting, the deciders are copied too, since it no longer needs them. A requester's own draft sends nothing.
    /// </summary>
    public async Task EnqueueCancelledAsync(MaterialRequest request, MaterialRequestStatus previousStatus, int cancellerId, CancellationToken ct)
    {
        var requester = request.SiteRequesterUserId;
        if (previousStatus == MaterialRequestStatus.Draft && cancellerId == requester) return;
        if (await RequestContextAsync(request, ct) is not { } context) return;
        var tellsDeciders = previousStatus == MaterialRequestStatus.Submitted && cancellerId == requester;
        await EnqueueResultAsync(RequestCancelled, RequestRefType, request.Id, requester, cancellerId, null,
            RequestValues(request, context, "", request.DecisionReason), context.Link, ct,
            tellsDeciders ? await RequestDeciderIdsAsync(request, ct) : null);
    }

    private async Task<List<int>> BoqDeciderIdsAsync(ProjectBoqRevision revision, int submitterId, CancellationToken ct) =>
        await DeciderIdsAsync(revision.OperationalProjectId, BoqApprovePermission, revision.PreparedByUserId, submitterId,
            false, ct);

    private async Task<List<int>> RequestDeciderIdsAsync(MaterialRequest request, CancellationToken ct)
    {
        var steps = QuoteApprovalChain.Read(request.ApprovalStepsJson);
        if (steps.Count == 2) return [steps[1].ApproverUserId];
        return await DeciderIdsAsync(request.OperationalProjectId, RequestApprovePermission, request.SiteRequesterUserId, null,
            request.RequiresBoardApproval, ct);
    }

    /// <summary>Active holders of the right who pass <see cref="ApprovalDecisionRules.ProjectRecordDecisionBlockOf"/>.</summary>
    private async Task<List<int>> DeciderIdsAsync(int projectId, string permission, int authorId, int? submitterId,
        bool boardOnly, CancellationToken ct)
    {
        var projectManager = await db.OperationalProjects.AsNoTracking().Where(p => p.Id == projectId)
            .Select(p => p.ProjectManagerUserId).FirstOrDefaultAsync(ct);
        var active = await db.Users.AsNoTracking().Where(u => u.IsActive).Select(u => u.Id).ToListAsync(ct);
        var board = await permissions.FilterByRolePermissionAsync(active, ApprovalDecisionRules.OverLimitPermission, ct);
        return (await permissions.FilterByRolePermissionAsync(active, permission, ct))
            .Where(id => ApprovalDecisionRules.ProjectRecordDecisionBlockOf(projectManager, board.Contains(id), authorId,
                submitterId, boardOnly, id) == ProjectRecordDecisionBlock.None)
            .ToList();
    }

    private sealed record Context(string ProjectName, string Link);

    private Task<Context?> BoqContextAsync(ProjectBoqRevision revision, CancellationToken ct) =>
        ContextAsync(revision.OperationalProjectId,
            $"/admin/procurement-control/projects/{revision.OperationalProjectId}/boq/{revision.Id}", BoqRefType, revision.Id, ct);

    private Task<Context?> RequestContextAsync(MaterialRequest request, CancellationToken ct) =>
        ContextAsync(request.OperationalProjectId,
            $"/admin/procurement-control/projects/{request.OperationalProjectId}/material-requests/{request.Id}", RequestRefType,
            request.Id, ct);

    private async Task<Context?> ContextAsync(int projectId, string path, string refType, int refId, CancellationToken ct)
    {
        if (LinkOf(path, refType, refId) is not { } link) return null;
        var project = await db.OperationalProjects.AsNoTracking().Where(p => p.Id == projectId)
            .Select(p => p.Code + " · " + p.Name).FirstAsync(ct);
        return new Context(project, link);
    }

    private static Dictionary<string, string> BoqValues(ProjectBoqRevision revision, Context context, string sender, string? reason) => new()
    {
        ["revisionNumber"] = revision.RevisionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["projectName"] = context.ProjectName,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };

    private static Dictionary<string, string> RequestValues(MaterialRequest request, Context context, string sender, string? reason) => new()
    {
        ["requestCode"] = request.Code,
        ["projectName"] = context.ProjectName,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
