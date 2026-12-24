using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class PermitExemptionEmails(AppDbContext db, ApprovalEmailService emails, IPermissionService permissions,
    IProjectAccessService access, IHttpContextAccessor httpContext, ILogger<PermitExemptionEmails> logger)
    : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string RefType = nameof(PermitExemption);
    public const string Requested = "permit-exemption.approval-requested";
    public const string Approved = "permit-exemption.approved";
    public const string Rejected = "permit-exemption.rejected";
    public const string Closed = "permit-exemption.closed";

    public async Task<List<int>> EnsureDecidersAsync(int projectId, int requesterId, int? ownerId, CancellationToken ct)
    {
        var active = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Id != requesterId && u.Id != ownerId)
            .Select(u => u.Id).ToListAsync(ct);
        var holders = await permissions.FilterByRolePermissionAsync(active, PermitExemptionService.ApprovePermission, ct);
        var deciders = new List<int>();
        foreach (var id in holders)
            if (await permissions.HasAsync(id, PermitExemptionService.ViewPermission, ct) &&
                await access.CanOpenProjectPageAsync(id, projectId, ct)) deciders.Add(id);
        await Emails.EnsureDecidersAsync(Requested, deciders, "approvalEmail.noDecider.permitExemption",
            "người có quyền duyệt miễn giấy phép trong dự án, khác người gửi và người phụ trách giấy phép", ct);
        return deciders;
    }

    public async Task EnqueueRequestsAsync(PermitExemption row, IReadOnlyCollection<int> deciders, CancellationToken ct)
    {
        if (LinkOf(LinkPath(row.PermitChecklistItemId), RefType, row.Id) is not { } link) return;
        var values = await ValuesAsync(row.PermitChecklistItemId, ct);
        values["senderName"] = await Emails.NameOfAsync(row.RequestedByUserId, ct);
        values["reason"] = Shorten(row.Reason);
        await Emails.EnqueueGroupRequestAsync(Requested, RefType, row.Id, deciders, row.RequestedByUserId,
            new HashSet<int> { row.RequestedByUserId }, values, link, ct, copySubmitter: false);
    }

    public async Task EnqueueResultAsync(PermitExemption row, int userId, CancellationToken ct)
    {
        var code = row.Status switch
        {
            PermitExemptionStatus.Approved => Approved,
            PermitExemptionStatus.Rejected => Rejected,
            PermitExemptionStatus.Revoked => Closed,
            _ => null,
        };
        if (code is null || LinkOf(LinkPath(row.PermitChecklistItemId), RefType, row.Id) is not { } link) return;
        var values = await ValuesAsync(row.PermitChecklistItemId, ct);
        values["reason"] = Shorten((code == Closed ? row.RevokeNote : row.DecisionNote) ?? "");
        if (code == Closed) values["action"] = row.DecidedAt is null ? "rút yêu cầu miễn" : "thu hồi miễn";
        await EnqueueResultAsync(code, RefType, row.Id, row.RequestedByUserId, userId, null, values, link, ct);
    }

    // Emails cut long values silently; mark the cut so the reader opens the permit for the rest.
    private static string Shorten(string text) => text.Length > ApprovalEmailTemplates.MaxValueLength
        ? text[..(ApprovalEmailTemplates.MaxValueLength - 1)] + "…" : text;

    public static string LinkPath(int permitId) => $"/admin/permits?permitId={permitId}";

    private async Task<Dictionary<string, string>> ValuesAsync(int permitId, CancellationToken ct)
    {
        var permit = await db.PermitChecklistItems.AsNoTracking().Where(x => x.Id == permitId)
            .Select(x => new
            {
                Project = x.OperationalProject.Code + " · " + x.OperationalProject.Name,
                Type = db.MasterDataOptions.Where(m => m.Category == PermitChecklistService.PermitTypeCategory && m.Code == x.PermitTypeCode)
                    .Select(m => m.Name).FirstOrDefault() ?? x.PermitTypeCode,
            }).SingleAsync(ct);
        return new() { ["projectName"] = permit.Project, ["permitType"] = permit.Type };
    }
}
