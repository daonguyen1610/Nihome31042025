using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>Required acceptance templates of a Project (005 FR-024).</summary>
public sealed partial class ConstructionOperationsService
{
    private const int MinNotApplicableReason = 3;
    private const int MaxNotApplicableReason = 2000;

    public async Task<List<RequiredQaQcTemplateResponse>> ListRequiredTemplatesAsync(int projectId, CancellationToken ct)
    {
        var rows = await db.ProjectRequiredQaQcTemplates.AsNoTracking().Include(x => x.QaQcTemplate)
            .Where(x => x.OperationalProjectId == projectId).OrderBy(x => x.TemplateCode).ToListAsync(ct);
        var covered = await RequiredQaQcTemplates.CoveredAsync(db, [projectId], ct);
        var userIds = rows.SelectMany(x => new int?[]
            { x.SelectedByUserId, x.ApprovedByUserId, x.NotApplicableRequestedByUserId, x.NotApplicableApprovedByUserId })
            .OfType<int>().Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName, ct);
        string? Name(int? id) => id is { } value ? names.GetValueOrDefault(value) : null;
        return rows.Select(x => new RequiredQaQcTemplateResponse(
            x.Id, x.QaQcTemplateId, x.TemplateCode, x.QaQcTemplate.Version, x.QaQcTemplate.NameVi, x.QaQcTemplate.Name,
            x.QaQcTemplate.NameZh, x.QaQcTemplate.NameJa, Name(x.SelectedByUserId), x.SelectedAt,
            Name(x.ApprovedByUserId), x.ApprovedAt, x.NotApplicableReason, Name(x.NotApplicableRequestedByUserId),
            x.NotApplicableRequestedAt, Name(x.NotApplicableApprovedByUserId), x.NotApplicableApprovedAt,
            covered.Contains((projectId, x.TemplateCode)), CrmConcurrency.Encode(x.RowVersion))).ToList();
    }

    public async Task<List<RequiredQaQcTemplateResponse>> AddRequiredTemplatesAsync(
        int projectId, AddRequiredQaQcTemplatesRequest request, int userId, CancellationToken ct)
    {
        var ids = request.TemplateIds.Distinct().ToList();
        var templates = await db.QaQcTemplates.Where(x => ids.Contains(x.Id) && x.IsPublished).ToListAsync(ct);
        if (ids.Count == 0 || templates.Count != ids.Count)
            throw new ConstructionOperationException("Chọn mẫu nghiệm thu đã phát hành.", "REQUIRED_TEMPLATE_NOT_PUBLISHED");
        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        await EnsureRequiredListOpenAsync(projectId, ct);
        var listed = await db.ProjectRequiredQaQcTemplates.Where(x => x.OperationalProjectId == projectId)
            .Select(x => x.TemplateCode).ToListAsync(ct);
        foreach (var template in templates)
        {
            await EnsureLatestVersionAsync(template, ct);
            if (listed.Contains(template.Code))
                throw new ConstructionOperationException(
                    $"Mẫu {template.Code} đã có trong danh sách bắt buộc.", "REQUIRED_TEMPLATE_LISTED",
                    new Dictionary<string, object> { ["code"] = template.Code });
            listed.Add(template.Code);
            db.ProjectRequiredQaQcTemplates.Add(new ProjectRequiredQaQcTemplate
            {
                OperationalProjectId = projectId,
                QaQcTemplateId = template.Id,
                TemplateCode = template.Code,
                SelectedByUserId = userId,
            });
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return await ListRequiredTemplatesAsync(projectId, ct);
    }

    /// <summary>Only a choice nobody approved yet can be removed; later it takes a not-applicable reason.</summary>
    public async Task<string?> RemoveRequiredTemplateAsync(int projectId, int id, string rowVersion, CancellationToken ct)
    {
        var item = await FindRequiredTemplateAsync(projectId, id, ct);
        if (item is null) return null;
        if (item.ApprovedAt is not null)
            throw new ConstructionOperationException(
                "Mẫu đã duyệt không xóa được. Ghi lý do không áp dụng.", "REQUIRED_TEMPLATE_APPROVED");
        CrmConcurrency.Apply(db, item, rowVersion);
        db.ProjectRequiredQaQcTemplates.Remove(item);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return item.TemplateCode;
    }

    public Task<string?> RequestTemplateNotApplicableAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct) =>
        ChangeRequiredTemplateAsync(projectId, id, request.RowVersion!, item =>
        {
            var reason = request.Reason?.Trim() ?? string.Empty;
            if (reason.Length is < MinNotApplicableReason or > MaxNotApplicableReason)
                throw new ConstructionOperationException(
                    "Nhập lý do không áp dụng từ 3 đến 2,000 ký tự.", "REQUIRED_TEMPLATE_REASON");
            if (item.ApprovedAt is null || item.NotApplicableRequestedAt is not null) throw RequiredTemplateStateError();
            item.NotApplicableReason = reason;
            item.NotApplicableRequestedByUserId = userId;
            item.NotApplicableRequestedAt = DateTime.UtcNow;
        }, ct);

    /// <summary>Approves whichever step waits: the choice itself, or its not-applicable reason.</summary>
    public Task<string?> ApproveRequiredTemplateAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct) =>
        ChangeRequiredTemplateAsync(projectId, id, rowVersion, item =>
        {
            if (item.ApprovedAt is null)
            {
                item.ApprovedByUserId = userId;
                item.ApprovedAt = DateTime.UtcNow;
                return;
            }
            if (item.NotApplicableRequestedAt is null || item.NotApplicableApprovedAt is not null)
                throw RequiredTemplateStateError();
            item.NotApplicableApprovedByUserId = userId;
            item.NotApplicableApprovedAt = DateTime.UtcNow;
        }, ct);

    /// <summary>Turns down or revokes a not-applicable reason, so the template is required again.</summary>
    public Task<string?> RequireTemplateAgainAsync(int projectId, int id, string rowVersion, CancellationToken ct) =>
        ChangeRequiredTemplateAsync(projectId, id, rowVersion, item =>
        {
            if (item.NotApplicableRequestedAt is null) throw RequiredTemplateStateError();
            item.NotApplicableReason = null;
            item.NotApplicableRequestedByUserId = null;
            item.NotApplicableRequestedAt = null;
            item.NotApplicableApprovedByUserId = null;
            item.NotApplicableApprovedAt = null;
        }, ct);

    private static ConstructionOperationException RequiredTemplateStateError() =>
        new("Mẫu không còn ở trạng thái cho thao tác này. Tải lại trang.", "REQUIRED_TEMPLATE_STATE");

    private Task<ProjectRequiredQaQcTemplate?> FindRequiredTemplateAsync(int projectId, int id, CancellationToken ct) =>
        db.ProjectRequiredQaQcTemplates.SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);

    /// <summary>Returns the template code for the audit log, or null when the Project has no such row.</summary>
    private async Task<string?> ChangeRequiredTemplateAsync(
        int projectId, int id, string rowVersion, Action<ProjectRequiredQaQcTemplate> change, CancellationToken ct)
    {
        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        await EnsureRequiredListOpenAsync(projectId, ct);
        var item = await FindRequiredTemplateAsync(projectId, id, ct);
        if (item is null) return null;
        CrmConcurrency.Apply(db, item, rowVersion);
        change(item);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return item.TemplateCode;
    }

    /// <summary>The list is handover evidence, so it closes with the other evidence (FR-078).</summary>
    private async Task EnsureRequiredListOpenAsync(int projectId, CancellationToken ct)
    {
        if (await RecordArchiving.HoldsGateEvidenceAsync(db, projectId, ct))
            throw new ConstructionOperationException(
                "Dự án đã bàn giao hoặc đã trình cổng 6, 7 nên danh sách mẫu bắt buộc không đổi được.",
                "REQUIRED_TEMPLATE_LOCKED");
    }

    /// <summary>The list is approved together with the preparation, when construction starts.</summary>
    private async Task ApproveRequiredTemplatesAtStartAsync(int projectId, int userId, CancellationToken ct)
    {
        var rows = await db.ProjectRequiredQaQcTemplates
            .Where(x => x.OperationalProjectId == projectId && x.ApprovedAt == null).ToListAsync(ct);
        foreach (var row in rows)
        {
            row.ApprovedByUserId = userId;
            row.ApprovedAt = DateTime.UtcNow;
        }
    }
}
