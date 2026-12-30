using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using Change = NihomeBackend.Models.ConstructionPreparationChange;

namespace NihomeBackend.Services;

public sealed class ConstructionPreparationChangeNotifier(AppDbContext db, IDataProtectionProvider protection,
    ApprovalEmailService emails, IHttpContextAccessor context, ILogger<ConstructionPreparationChangeNotifier> logger)
    : ApprovalEmailNotifier(emails, context, logger)
{
    public const string RefType = nameof(ConstructionPreparationChange);
    public const string Requested = "cm-preparation.approval-requested";
    public const string Approved = "cm-preparation.approved";
    public const string Rejected = "cm-preparation.rejected";
    public const string Withdrawn = "cm-preparation.withdrawn";
    private readonly ApprovalRequestPreview preview = new(protection.CreateProtector("CmPreparation.EmailPreview"));

    public static string LinkPath(int projectId) =>
        $"/admin/construction/cm/schedule?projectId={projectId}&tab=plan#preparation";

    // Bind even a disabled email or a template that omits the reason to the exact proposal.
    private static byte[] Version(Change row) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
    {
        row.BasePreparation.RowVersion,
        row.RequestJson,
        row.Reason,
        row.VariationOrderId,
        row.ApproverUserId
    }));

    public ProjectScheduleEmailPreviewResponse Preview(Change row, ApprovalEmail? email) =>
        preview.Create(row.BasePreparationId, row.SubmittedByUserId, Version(row), email);

    public void CheckPreview(Change row, ApprovalEmail? email, string? token)
    {
        if (!preview.Matches(token, row.BasePreparationId, row.SubmittedByUserId, Version(row), email))
            throw ConstructionPreparationChangeService.Error("PREVIEW_REQUIRED");
    }

    private async Task<Dictionary<string, string>> ValuesAsync(Change row, CancellationToken ct)
    {
        var project = await db.OperationalProjects.Where(x => x.Id == row.OperationalProjectId)
            .Select(x => new { x.Code, x.Name }).SingleAsync(ct);
        return new()
        {
            ["projectCode"] = project.Code,
            ["projectName"] = project.Name,
            ["version"] = (row.BasePreparation.Version + 1).ToString(CultureInfo.InvariantCulture),
            ["changeReason"] = row.Reason
        };
    }

    public async Task<ApprovalEmail?> RenderAsync(Change row, CancellationToken ct)
    {
        await Emails.EnsureReachableAsync(Requested, [row.ApproverUserId], ct);
        var link = LinkOf(LinkPath(row.OperationalProjectId), RefType, row.Id)
            ?? throw ConstructionPreparationChangeService.Error("PREVIEW_REQUIRED");
        var values = await ValuesAsync(row, ct);
        values["senderName"] = await Emails.NameOfAsync(row.SubmittedByUserId, ct);
        return await Emails.PreviewRequestAsync(Requested, RefType, row.Id, row.ApproverUserId,
            row.SubmittedByUserId, new HashSet<int> { row.SubmittedByUserId }, values, link, ct);
    }

    public async Task QueueRequestAsync(Change row, ApprovalEmail? email, CancellationToken ct)
    {
        if (email != null)
        {
            email.RefEntityId = row.Id;
            db.ApprovalEmails.Add(email);
        }
        Notify(row, row.ApproverUserId, await ValuesAsync(row, ct));
    }

    private void Notify(Change row, int recipient, Dictionary<string, string> values) =>
        db.Notifications.Add(new Notification
        {
            UserId = recipient,
            Module = "construction.cm-preparation",
            Title = "cmChange.notice." + row.Status,
            Body = values["projectCode"] + " · v" + values["version"],
            LinkUrl = LinkPath(row.OperationalProjectId),
            RefEntityType = nameof(OperationalProject),
            RefEntityId = row.OperationalProjectId
        });

    public async Task QueueResultAsync(Change row, int caller, CancellationToken ct)
    {
        var values = await ValuesAsync(row, ct);
        var withdrawn = row.Status == Change.Withdrawn;
        Notify(row, withdrawn ? row.ApproverUserId : row.SubmittedByUserId, values);
        if (LinkOf(LinkPath(row.OperationalProjectId), RefType, row.Id) is not { } link) return;
        if (withdrawn)
        {
            var delegates = await Emails.RequestDelegatesAsync(Requested, RefType, row.Id, row.ApproverUserId, ct);
            await EnqueueResultAsync(Withdrawn, RefType, row.Id, row.ApproverUserId, caller, null,
                values, link, ct, [.. delegates, row.SubmittedByUserId]);
            return;
        }
        values["reason"] = row.DecisionNote ?? "";
        await EnqueueResultAsync(row.Status == Change.Approved ? Approved : Rejected, RefType, row.Id,
            row.SubmittedByUserId, row.ApproverUserId, caller, values, link, ct);
    }
}
