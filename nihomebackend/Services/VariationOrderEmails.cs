using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a variation order (issue #571, phase 3). Its two steps are "everyone with a right" flows:
/// every holder of the CM review right except the preparer checks it, then the PM within limit B or a holder of the
/// over-limit right decides it, never the preparer or the checker. Each of them gets the request, the same people who
/// see the VO in Chờ tôi duyệt. Rows are added to the context; the caller's save commits them with the step.
/// </summary>
public sealed class VariationOrderEmails(AppDbContext db, ApprovalEmailService emails, IPermissionService permissions,
    IHttpContextAccessor httpContext, ILogger<VariationOrderEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string RefType = "VariationOrder";
    public const string CheckRequested = "variation-order.check-requested";
    public const string Checked = "variation-order.checked";
    public const string CheckReturned = "variation-order.check-returned";
    public const string DecisionRequested = "variation-order.decision-requested";
    public const string Approved = "variation-order.approved";
    public const string Returned = "variation-order.returned";
    private const string CheckPermission = "construction.variation-orders.cm-review";
    private const string ApprovePermission = "construction.variation-orders.approve";
    private const string CheckerRoleKey = "approvalEmail.noDecider.variationOrderCheck";
    private const string DeciderRoleKey = "approvalEmail.noDecider.variationOrder";

    /// <summary>Blocks the submit when nobody may check the VO or one checker has no valid email (FR-042).</summary>
    public async Task EnsureCheckersAsync(VariationOrder order, CancellationToken ct) =>
        await Emails.EnsureDecidersAsync(CheckRequested, await CheckerIdsAsync(order, ct), CheckerRoleKey, "người có quyền Phòng CM kiểm tra phát sinh", ct);

    /// <summary>Blocks the check pass when nobody may decide the VO or one decider has no valid email (FR-042).</summary>
    public async Task EnsureDecidersAsync(VariationOrder order, CancellationToken ct) =>
        await Emails.EnsureDecidersAsync(DecisionRequested, await DeciderIdsAsync(order, ct), DeciderRoleKey, "PM dự án hoặc người có quyền duyệt phát sinh vượt hạn mức B", ct);

    public async Task EnqueueCheckRequestsAsync(VariationOrder order, CancellationToken ct)
    {
        if (await ContextAsync(order, ct) is not { } context) return;
        var values = Values(order, context, await Emails.NameOfAsync(order.PreparedByUserId, ct), null);
        await Emails.EnqueueGroupRequestAsync(CheckRequested, RefType, order.Id, await CheckerIdsAsync(order, ct),
            order.PreparedByUserId, new HashSet<int> { order.PreparedByUserId }, values, context.Link, ct);
    }

    /// <summary>
    /// The check pass: the preparer learns it passed, and the deciders get the request from the checker. The request does
    /// not copy the preparer, who already has the first email.
    /// </summary>
    public async Task EnqueueCheckedAsync(VariationOrder order, int checkerId, int? actedByUserId, CancellationToken ct)
    {
        if (await ContextAsync(order, ct) is not { } context) return;
        await EnqueueResultAsync(Checked, RefType, order.Id, order.PreparedByUserId, checkerId, actedByUserId,
            Values(order, context, "", null), context.Link, ct);
        var values = Values(order, context, await Emails.NameOfAsync(actedByUserId ?? checkerId, ct), null);
        var authors = new HashSet<int> { order.PreparedByUserId, checkerId };
        await Emails.EnqueueGroupRequestAsync(DecisionRequested, RefType, order.Id, await DeciderIdsAsync(order, ct),
            order.PreparedByUserId, authors, values, context.Link, ct, copySubmitter: false);
    }

    /// <summary>The result of either step goes to the preparer; a decision also copies the checker.</summary>
    public async Task EnqueueResultAsync(string code, VariationOrder order, int deciderId, int? actedByUserId,
        string? reason, CancellationToken ct)
    {
        if (await ContextAsync(order, ct) is not { } context) return;
        var flowCc = code == CheckReturned || order.CheckedByUserId is not int checker ? null : new[] { checker };
        await EnqueueResultAsync(code, RefType, order.Id, order.PreparedByUserId, deciderId, actedByUserId,
            Values(order, context, "", reason), context.Link, ct, flowCc);
    }

    private async Task<List<int>> CheckerIdsAsync(VariationOrder order, CancellationToken ct) =>
        (await HoldersAsync(CheckPermission, ct))
        .Where(id => ApprovalDecisionRules.VariationOrderMayBeChecked(order.PreparedByUserId, id)).ToList();

    private async Task<List<int>> DeciderIdsAsync(VariationOrder order, CancellationToken ct)
    {
        var projectManager = await db.OperationalProjects.AsNoTracking().Where(p => p.Id == order.OperationalProjectId)
            .Select(p => p.ProjectManagerUserId).FirstOrDefaultAsync(ct);
        var overLimit = (await HoldersAsync(VariationOrderService.OverLimitPermission, ct)).ToHashSet();
        return (await HoldersAsync(ApprovePermission, ct))
            .Where(id => ApprovalDecisionRules.VariationOrderDecisionBlockOf(order.PreparedByUserId, order.CheckedByUserId,
                order.RequiresBoardApproval, overLimit.Contains(id), projectManager, id) == VariationOrderDecisionBlock.None)
            .ToList();
    }

    private async Task<IReadOnlyCollection<int>> HoldersAsync(string permission, CancellationToken ct)
    {
        var active = await db.Users.AsNoTracking().Where(u => u.IsActive).Select(u => u.Id).ToListAsync(ct);
        return await permissions.FilterByRolePermissionAsync(active, permission, ct);
    }

    private sealed record Context(string ProjectName, string Link);

    private async Task<Context?> ContextAsync(VariationOrder order, CancellationToken ct)
    {
        if (LinkOf(LinkPath(order.OperationalProjectId, order.Id), RefType, order.Id) is not { } link) return null;
        var project = await db.OperationalProjects.AsNoTracking().Where(p => p.Id == order.OperationalProjectId)
            .Select(p => p.Code + " · " + p.Name).FirstAsync(ct);
        return new Context(project, link);
    }

    /// <summary>The VO page with this VO open; Chờ tôi duyệt links the same way.</summary>
    public static string LinkPath(int projectId, int orderId) =>
        $"/admin/construction/variation-orders?projectId={projectId}&voId={orderId}";

    private static Dictionary<string, string> Values(VariationOrder order, Context context, string sender, string? reason) => new()
    {
        ["voTitle"] = $"{VariationOrderService.Code(order.Number)} – {order.Title}",
        ["projectName"] = context.ProjectName,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
