using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class QuantityPlanNotifier(AppDbContext db, IDataProtectionProvider protection, ApprovalEmailService emails,
    IHttpContextAccessor httpContext, ILogger<QuantityPlanNotifier> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "quantity-plan.approval-requested";
    public const string Approved = "quantity-plan.approved";
    public const string Rejected = "quantity-plan.rejected";
    public const string Withdrawn = "quantity-plan.withdrawn";
    private const string RefType = EntityTypes.ConstructionQuantityPlan;
    private readonly ApprovalRequestPreview preview = new(protection.CreateProtector("QuantityPlan.EmailPreview.v1"));

    public async Task<ProjectScheduleEmailPreviewResponse> PreviewAsync(OperationalProject project, ConstructionQuantityPlan plan,
        int pm, int actor, CancellationToken ct) =>
        preview.Create(plan.Id, actor, plan.RowVersion, await RequestAsync(project, plan, pm, actor, ct));

    public async Task QueueAsync(OperationalProject project, ConstructionQuantityPlan plan, int pm, int actor,
        string? previewToken, CancellationToken ct)
    {
        var row = await RequestAsync(project, plan, pm, actor, ct);
        if (!preview.Matches(previewToken, plan.Id, actor, plan.RowVersion, row)) throw PreviewRequired();
        if (row != null) db.ApprovalEmails.Add(row);
    }

    private async Task<ApprovalEmail?> RequestAsync(OperationalProject project, ConstructionQuantityPlan plan,
        int pm, int actor, CancellationToken ct)
    {
        await Emails.EnsureReachableAsync(Requested, [pm], ct);
        var link = Link(plan) ?? throw PreviewRequired();
        var values = Values(project, plan);
        values["senderName"] = await Emails.NameOfAsync(actor, ct);
        var authors = QuantityPlanRules.Editors(plan);
        authors.Add(actor);
        return await Emails.PreviewRequestAsync(Requested, RefType, plan.Id, pm, actor, authors, values, link, ct);
    }

    public async Task QueueResultAsync(OperationalProject project, ConstructionQuantityPlan plan, bool approved,
        int actor, int caller, CancellationToken ct)
    {
        if (plan.SubmittedByUserId is not int sender || Link(plan) is not { } link) return;
        var values = Values(project, plan);
        if (!approved) values["reason"] = plan.DecisionNote ?? "";
        await EnqueueResultAsync(approved ? Approved : Rejected, RefType, plan.Id, sender, actor, caller, values, link, ct);
    }

    public async Task QueueWithdrawnAsync(OperationalProject project, ConstructionQuantityPlan plan, int actor, CancellationToken ct)
    {
        // The person who got the request is told, even when the Project has a new PM since.
        var asked = await db.ApprovalEmails.AsNoTracking()
            .Where(x => x.TemplateCode == Requested && x.RefEntityType == RefType && x.RefEntityId == plan.Id)
            .OrderByDescending(x => x.Id).Select(x => (int?)x.ToUserId).FirstOrDefaultAsync(ct);
        if ((asked ?? project.ProjectManagerUserId) is not int pm || Link(plan) is not { } link) return;
        var delegates = await Emails.RequestDelegatesAsync(Requested, RefType, plan.Id, pm, ct);
        await EnqueueResultAsync(Withdrawn, RefType, plan.Id, pm, actor, null, Values(project, plan), link, ct, delegates);
    }

    private static ConstructionOperationException PreviewRequired() =>
        new("Hãy xem lại email trước khi gửi duyệt.", "QUANTITY_PLAN_EMAIL_PREVIEW_REQUIRED");

    private string? Link(ConstructionQuantityPlan plan) =>
        LinkOf(QuantityPlanService.Link(plan.OperationalProjectId, plan.ContractId), RefType, plan.Id);

    private static Dictionary<string, string> Values(OperationalProject project, ConstructionQuantityPlan plan) => new()
    {
        ["projectCode"] = project.Code,
        ["projectName"] = project.Name,
        ["version"] = plan.Version.ToString(CultureInfo.InvariantCulture),
    };
}
