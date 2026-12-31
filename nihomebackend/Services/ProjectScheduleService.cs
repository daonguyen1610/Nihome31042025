using System.Data;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed class ProjectScheduleOperationException(string message, int statusCode = 400) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public interface IProjectScheduleService
{
    /// <summary>The caller can read something of the project: a member, a task person or a schedule approver.</summary>
    Task<bool> CanReadAsync(int projectId, int callerUserId, CancellationToken ct);
    Task<ProjectScheduleResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct);
    Task<bool> CanReplayReviewAsync(int projectId, int revisionId, CancellationToken ct);
    Task<bool> CanAuthorScheduleAsync(int userId, CancellationToken ct);
    Task<ProjectScheduleResponse> CreateRevisionAsync(int projectId, SaveProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct);
    Task<ProjectScheduleResponse?> UpdateRevisionAsync(int projectId, int revisionId, SaveProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct);
    Task<ProjectScheduleResponse?> SubmitAsync(int projectId, int revisionId, SubmitProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct);
    Task<ProjectScheduleResponse?> ReviewAsync(int projectId, int revisionId, ReviewProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct,
        int? actedByUserId = null);
    Task<ProjectScheduleEmailPreviewResponse> PreviewEmailAsync(int projectId, int revisionId, string action, int? recipientUserId, int callerUserId, CancellationToken ct);
    Task<ProjectScheduleImportResponse> PreviewImportAsync(int projectId, Stream file, string fileName,
        IReadOnlyDictionary<string, string> text, int callerUserId, CancellationToken ct);
    Task<byte[]> CreateImportTemplateAsync(int projectId, IReadOnlyDictionary<string, string> text, int callerUserId, CancellationToken ct);
}

public sealed record ProjectScheduleEmailPreview(int RecipientUserId, string ToEmail, string Subject, string Body,
    IReadOnlyList<string>? CcEmails = null);
public sealed record ProjectScheduleEmailPreviewResponse(string PreviewToken, List<ProjectScheduleEmailPreview> Emails,
    bool EmailEnabled = true, List<ScheduleFrameWarning>? LinkedTaskWarnings = null);

public sealed class ProjectScheduleService(
    AppDbContext db,
    IProjectAccessService access,
    IPermissionService permissions,
    INotificationService notifications,
    IDataProtectionProvider protection,
    ILogger<ProjectScheduleService> logger,
    ProjectScheduleNotifier mail) : IProjectScheduleService
{
    private static readonly Expression<Func<ApplicationUser, ProjectScheduleApproverResponse>> ApproverOf = user => new()
    {
        UserId = user.Id,
        Name = user.FullName ?? user.PhoneNumber,
        Email = user.Email,
        RoleLabelKey = user.RoleEntity == null ? null : user.RoleEntity.LabelKey,
        RoleName = user.RoleEntity == null ? null : user.RoleEntity.Name,
        DepartmentId = user.DepartmentRoleGroupId,
        DepartmentLabelKey = user.Department == null ? null : user.Department.LabelKey,
    };

    /// <summary>Approves a master schedule revision before the project has a signed contract.</summary>
    public const string ApproverPermission = "approval.schedule.approve";
    private const int NotificationChangeSummaryMaxLength = 900;
    private const string ConcurrentEditMessage =
        "Bản tiến độ vừa được người khác cập nhật. Hãy tải lại để xem thay đổi mới nhất trước khi lưu.";
    private readonly IDataProtector previewProtector = protection.CreateProtector("ProjectSchedule.EmailPreview.v1");
    private sealed record EmailPreviewClaim(int ProjectId, int RevisionId, int UserId, string Action,
        int? RecipientUserId, string RowVersion, string ContentHash, DateTime ExpiresAt);

    public async Task<ProjectScheduleResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await CanReadAsync(projectId, callerUserId, ct)) return null;
        var canManage = await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct) &&
            await CanAuthorScheduleAsync(callerUserId, ct);
        // A delegate reads the pending revision they decide.
        var standsIn = await access.ReachesDelegatedRecordAsync(callerUserId, entry =>
            entry.Item.Source == PendingApprovalSources.ProjectSchedule && entry.ProjectId == projectId, ct);
        return await BuildResponseAsync(projectId, ct, callerUserId, canManage, standsIn);
    }

    /// <summary>The Excel template for importing the master schedule, for the same people who may import.</summary>
    public async Task<byte[]> CreateImportTemplateAsync(
        int projectId, IReadOnlyDictionary<string, string> text, int callerUserId, CancellationToken ct)
    {
        await EnsureCanImportAsync(projectId, callerUserId, ct);
        return MasterScheduleExcelImporter.CreateTemplate(text);
    }

    private async Task EnsureCanImportAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await db.OperationalProjects.AnyAsync(item => item.Id == projectId, ct) ||
            !await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct))
            throw new ProjectScheduleOperationException("Không tìm thấy dự án.", 404);
        if (!await CanAuthorScheduleAsync(callerUserId, ct))
            throw new ProjectScheduleOperationException("Chỉ phòng CRM được lập và gửi duyệt tiến độ tổng thể.", 403);
    }

    // The master frame belongs to CRM: sales staff author it, other departments
    // only detail inside it (MoM 2026-10-31).
    public async Task<bool> CanAuthorScheduleAsync(int userId, CancellationToken ct) =>
        await permissions.HasAsync(userId, "operations.projects.manage", ct) &&
        await permissions.HasAsync(userId, "crm.opportunities.manage", ct);

    public async Task<ProjectScheduleResponse> CreateRevisionAsync(
        int projectId, SaveProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.SingleOrDefaultAsync(item => item.Id == projectId, ct)
            ?? throw new ProjectScheduleOperationException("Dự án không tồn tại.", 404);
        if (!await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct))
            throw new ProjectScheduleOperationException("Không tìm thấy dự án.", 404);
        if (!await CanAuthorScheduleAsync(callerUserId, ct))
            throw new ProjectScheduleOperationException("Chỉ phòng CRM được lập và gửi duyệt tiến độ tổng thể.", 403);
        if (await db.ProjectScheduleRevisions.AnyAsync(item => item.OperationalProjectId == projectId &&
                (item.Status == ProjectScheduleRevisionStatus.Draft ||
                 item.Status == ProjectScheduleRevisionStatus.PendingApproval), ct))
            throw new ProjectScheduleOperationException("Dự án đã có một phiên bản tiến độ đang soạn hoặc chờ duyệt.", 409);

        var latestVersion = await db.ProjectScheduleRevisions.AsNoTracking().Where(item => item.OperationalProjectId == projectId)
            .Select(item => (int?)item.Version).MaxAsync(ct) ?? 0;
        await using var transaction = await BeginTransactionAsync(null, ct);
        var revision = new ProjectScheduleRevision
        {
            OperationalProjectId = projectId,
            Version = latestVersion + 1,
            Status = ProjectScheduleRevisionStatus.Draft,
            ChangeReason = request.ChangeReason?.Trim(),
            CreatedByUserId = callerUserId,
        };
        db.ProjectScheduleRevisions.Add(revision);
        await db.SaveChangesAsync(ct);
        await ApplyItemsAsync(projectId, revision, request.Items, ct);
        await db.SaveChangesAsync(ct);
        await CommitAsync(transaction, ct);
        logger.LogInformation("Project schedule revision {RevisionId} created for project {ProjectId} by {UserId}.", revision.Id, projectId, callerUserId);
        return await BuildResponseAsync(projectId, ct);
    }

    /// <summary>
    /// Reads an MS Project XML file, or the system's Excel template (.xlsx), into draft rows for
    /// the editor. Only people who may draw up the master schedule can import; nothing is saved
    /// until they save the draft.
    /// </summary>
    public async Task<ProjectScheduleImportResponse> PreviewImportAsync(
        int projectId, Stream file, string fileName, IReadOnlyDictionary<string, string> text, int callerUserId,
        CancellationToken ct)
    {
        await EnsureCanImportAsync(projectId, callerUserId, ct);
        MsProjectImport import;
        try
        {
            import = string.Equals(Path.GetExtension(fileName), ".xlsx", StringComparison.OrdinalIgnoreCase)
                ? MasterScheduleExcelImporter.Parse(file, text)
                : MsProjectXmlImporter.Parse(file);
        }
        catch (MsProjectImportException exception) { throw new ProjectScheduleOperationException(exception.Message); }

        // An updated plan keeps the nodes it already has: a task whose WBS code matches the latest
        // revision reuses that node, so links from department, design and site work stay valid.
        var latestId = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .OrderByDescending(item => item.Version).Select(item => (int?)item.Id).FirstOrDefaultAsync(ct);
        var existing = latestId is null
            ? new Dictionary<string, Guid>()
            : (await db.ProjectScheduleItems.AsNoTracking().Where(item => item.RevisionId == latestId)
                .Select(item => new { item.WbsCode, item.NodeId }).ToListAsync(ct))
                .ToDictionary(item => item.WbsCode, item => item.NodeId, StringComparer.OrdinalIgnoreCase);
        var remap = import.Items.ToDictionary(item => item.NodeId!.Value,
            item => existing.TryGetValue(item.WbsCode, out var nodeId) ? nodeId : item.NodeId!.Value);
        Guid Map(Guid id) => remap.GetValueOrDefault(id, id);

        return new ProjectScheduleImportResponse
        {
            SourceName = Path.GetFileName(fileName),
            Warnings = import.Warnings,
            Items = import.Items.Select(item => new ProjectScheduleItemResponse
            {
                NodeId = Map(item.NodeId!.Value),
                ParentNodeId = item.ParentNodeId.HasValue ? Map(item.ParentNodeId.Value) : null,
                WbsCode = item.WbsCode,
                Title = item.Title,
                PlannedStart = item.PlannedStart!.Value,
                PlannedEnd = item.PlannedEnd!.Value,
                SortOrder = item.SortOrder,
                IsMilestone = item.IsMilestone,
                BaselineStart = item.BaselineStart,
                BaselineEnd = item.BaselineEnd,
                Predecessors = item.Predecessors
                    .Select(link => new ProjectScheduleLinkResponse(Map(link.PredecessorNodeId), link.Type, link.LagDays))
                    .ToList(),
            }).ToList(),
        };
    }

    public async Task<ProjectScheduleResponse?> UpdateRevisionAsync(
        int projectId, int revisionId, SaveProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct)
    {
        var revision = await db.ProjectScheduleRevisions.Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == revisionId && item.OperationalProjectId == projectId, ct);
        if (revision is null) return null;
        if (!await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct)) return null;
        if (!await CanAuthorScheduleAsync(callerUserId, ct))
            throw new ProjectScheduleOperationException("Chỉ phòng CRM được lập và gửi duyệt tiến độ tổng thể.", 403);
        if (revision.Status is not (ProjectScheduleRevisionStatus.Draft or ProjectScheduleRevisionStatus.Rejected))
            throw new ProjectScheduleOperationException("Chỉ bản tiến độ đang soạn hoặc bị trả lại mới được chỉnh sửa.", 409);
        if (!string.IsNullOrWhiteSpace(request.RowVersion) && !MatchesRowVersion(revision, request.RowVersion))
            throw new ProjectScheduleOperationException(ConcurrentEditMessage, 409);
        if (await db.ProjectScheduleRevisions.AnyAsync(item => item.OperationalProjectId == projectId &&
                item.Id != revisionId && (item.Status == ProjectScheduleRevisionStatus.Draft ||
                    item.Status == ProjectScheduleRevisionStatus.PendingApproval), ct))
            throw new ProjectScheduleOperationException("Dự án đang có bản tiến độ khác đang soạn hoặc chờ duyệt.", 409);

        await using var transaction = await BeginTransactionAsync(null, ct);
        revision.Status = ProjectScheduleRevisionStatus.Draft;
        revision.ChangeReason = request.ChangeReason?.Trim();
        revision.ApproverUserId = null;
        revision.SubmittedAt = null;
        revision.SubmittedByUserId = null;
        revision.ReviewedAt = null;
        revision.ReviewedByUserId = null;
        revision.ReviewComment = null;
        // Always update the revision row so its RowVersion changes, even when only
        // the item rows differ; a concurrent save then fails instead of silently winning.
        db.Entry(revision).Property(item => item.Status).IsModified = true;
        db.ProjectScheduleItems.RemoveRange(revision.Items);
        // Commit the removals before inserting the replacement set so the unique
        // (RevisionId, NodeId) index never sees the old and new rows at once.
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ProjectScheduleOperationException(ConcurrentEditMessage, 409); }
        revision.Items.Clear();
        await ApplyItemsAsync(projectId, revision, request.Items, ct);
        await db.SaveChangesAsync(ct);
        await CommitAsync(transaction, ct);
        return await BuildResponseAsync(projectId, ct, callerUserId);
    }

    public async Task<ProjectScheduleResponse?> SubmitAsync(
        int projectId, int revisionId, SubmitProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct)
    {
        var revision = await db.ProjectScheduleRevisions.Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == revisionId && item.OperationalProjectId == projectId, ct);
        if (revision is null) return null;
        if (!await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct)) return null;
        if (!await CanAuthorScheduleAsync(callerUserId, ct))
            throw new ProjectScheduleOperationException("Chỉ phòng CRM được lập và gửi duyệt tiến độ tổng thể.", 403);
        var reassigning = revision.Status == ProjectScheduleRevisionStatus.PendingApproval;
        if ((!reassigning && revision.Status != ProjectScheduleRevisionStatus.Draft) || revision.Items.Count == 0)
            throw new ProjectScheduleOperationException("Chỉ bản tiến độ đang soạn có ít nhất một hạng mục mới được gửi duyệt.", 409);
        if (revision.Version > 1 && string.IsNullOrWhiteSpace(revision.ChangeReason))
            throw new ProjectScheduleOperationException("Phiên bản tiến độ mới cần ghi rõ yêu cầu khách hàng đã thay đổi.");
        if (await db.ProjectScheduleRevisions.AnyAsync(item => item.OperationalProjectId == projectId &&
                item.Id != revisionId && item.Status == ProjectScheduleRevisionStatus.PendingApproval, ct))
            throw new ProjectScheduleOperationException("Dự án đang có bản tiến độ khác chờ duyệt.", 409);
        if (!await IsEligibleApproverAsync(projectId, request.ApproverUserId, ct))
            throw new ProjectScheduleOperationException("Người duyệt phải là người quản lý dự án sau khi ký hợp đồng với chủ đầu tư, hoặc Trưởng phòng Kinh doanh trước khi ký.");
        if (!MatchesRowVersion(revision, request.RowVersion))
            throw new ProjectScheduleOperationException("Bản tiến độ đã được cập nhật. Hãy tải lại trước khi gửi duyệt.", 409);
        await using var transaction = await BeginTransactionAsync(null, ct);
        var changeSummary = await GetChangeSummaryAsync(projectId, revision, ct);
        var approvalEmail = await mail.PreviewRequestAsync(revision, request.ApproverUserId, callerUserId, changeSummary, ct);
        var approvalEmails = approvalEmail is null ? new List<ProjectScheduleEmailPreview>() : new List<ProjectScheduleEmailPreview> { ToPreview(approvalEmail) };
        RequireEmailPreview(request.PreviewToken, projectId, revision, callerUserId, "Submit", request.ApproverUserId, approvalEmails);
        var previousApprover = reassigning ? revision.ApproverUserId : null;
        revision.ApproverUserId = request.ApproverUserId;
        revision.SubmittedByUserId = callerUserId;
        revision.SubmittedAt = DateTime.UtcNow;
        revision.Status = ProjectScheduleRevisionStatus.PendingApproval;
        await db.SaveChangesAsync(ct);
        try
        {
            await notifications.NotifyFromTemplateAsync(request.ApproverUserId, "project.schedule.submitted",
                new Dictionary<string, string> { ["projectId"] = projectId.ToString(), ["version"] = revision.Version.ToString() },
                "ProjectScheduleRevision", revision.Id, $"/admin/operational-projects/{projectId}?tab=schedule");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception,
                "Failed to create in-app notification for schedule revision {RevisionId} and approver {ApproverId}.",
                revision.Id, request.ApproverUserId);
        }
        if (previousApprover is int oldApprover && oldApprover != request.ApproverUserId)
            await mail.QueueReassignedAsync(revision, oldApprover, callerUserId, ct);
        await mail.QueueRequestAsync(revision, request.ApproverUserId, callerUserId, changeSummary, ct);
        await db.SaveChangesAsync(ct);
        await CommitAsync(transaction, ct);
        logger.LogInformation("Project schedule revision {RevisionId} submitted for project {ProjectId}; approver {ApproverId}.", revision.Id, projectId, request.ApproverUserId);
        return await BuildResponseAsync(projectId, ct);
    }

    public async Task<ProjectScheduleResponse?> ReviewAsync(
        int projectId, int revisionId, ReviewProjectScheduleRevisionRequest request, int callerUserId, CancellationToken ct,
        int? actedByUserId = null)
    {
        var revision = await db.ProjectScheduleRevisions.Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == revisionId && item.OperationalProjectId == projectId, ct);
        if (revision is null) return null;
        if (revision.Status != ProjectScheduleRevisionStatus.PendingApproval || revision.ApproverUserId != callerUserId)
            throw new ProjectScheduleOperationException("Chỉ người duyệt được chỉ định mới có thể quyết định bản tiến độ đang chờ.", 403);
        if (!await IsEligibleApproverAsync(projectId, callerUserId, ct))
            throw new ProjectScheduleOperationException("Người duyệt không còn phù hợp với giai đoạn hợp đồng hiện tại của dự án.", 403);
        if (!MatchesRowVersion(revision, request.RowVersion))
            throw new ProjectScheduleOperationException("Bản tiến độ đã được cập nhật. Hãy tải lại trước khi duyệt.", 409);
        if (request.Decision == "Reject" && string.IsNullOrWhiteSpace(request.Comment))
            throw new ProjectScheduleOperationException("Cần nêu lý do khi trả lại bản tiến độ.");

        await using var transaction = await BeginTransactionAsync(IsolationLevel.Serializable, ct);
        List<int> publicationUsers = [];
        string publicationChanges = string.Empty;
        List<ProjectScheduleEmailPreview> publicationEmails = [];
        if (request.Decision == "Approve")
        {
            await ProjectScheduleFrame.LockAsync(db, projectId, ct);
            if (await db.ProjectScheduleRevisions.AnyAsync(item => item.OperationalProjectId == projectId &&
                    item.Id != revision.Id && item.Status == ProjectScheduleRevisionStatus.Published &&
                    item.Version > revision.Version, ct))
                throw new ProjectScheduleOperationException(
                    "Đã có phiên bản tiến độ mới hơn được phát hành. Hãy trả lại bản này thay vì phát hành.", 409);
            await ValidateLinkedTasksForPublicationAsync(projectId, revision, ct);
            var linkedWarnings = await LinkedTaskFrameWarningsAsync(projectId, revision, ct);
            revision.PublishedFrameWarningsJson = JsonSerializer.Serialize(linkedWarnings);
            (publicationUsers, publicationChanges) = await GetPublicationRecipientsAsync(projectId, revision, ct);
            publicationEmails = (await mail.PreviewPublishedAsync(revision, publicationUsers, publicationChanges, callerUserId, ct))
                .Select(ToPreview).ToList();
            RequireEmailPreview(request.PreviewToken, projectId, revision, callerUserId, "Publish", null, publicationEmails,
                linkedWarnings);
        }

        revision.ReviewedAt = DateTime.UtcNow;
        revision.ReviewedByUserId = callerUserId;
        revision.ReviewComment = request.Comment?.Trim();
        if (request.Decision == "Reject") revision.Status = ProjectScheduleRevisionStatus.Rejected;
        else
        {
            revision.Status = ProjectScheduleRevisionStatus.Published;
            revision.PublishedAt = DateTime.UtcNow;
        }
        if (revision.Status == ProjectScheduleRevisionStatus.Rejected)
            await mail.QueueRejectedAsync(revision, callerUserId, actedByUserId, revision.ReviewComment!, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (revision.Status == ProjectScheduleRevisionStatus.Published)
        {
            await NotifyAffectedDepartmentsAsync(projectId, revision, publicationUsers, publicationChanges, ct);
            await mail.QueuePublishedAsync(revision, publicationUsers, publicationChanges, callerUserId, ct);
            await db.SaveChangesAsync(ct);
        }
        await CommitAsync(transaction, ct);
        logger.LogInformation("Project schedule revision {RevisionId} reviewed as {Decision} by assigned approver {UserId}.", revision.Id, request.Decision, callerUserId);
        var canManage = await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct) &&
            await CanAuthorScheduleAsync(callerUserId, ct);
        return await BuildResponseAsync(projectId, ct, callerUserId, canManage);
    }

    public async Task<bool> CanReplayReviewAsync(int projectId, int revisionId, CancellationToken ct)
    {
        var reviewer = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.Id == revisionId)
            .Select(item => item.ReviewedByUserId).SingleOrDefaultAsync(ct);
        return reviewer is int actor && await IsEligibleApproverAsync(projectId, actor, ct);
    }

    private Task<bool> IsEligibleApproverAsync(int projectId, int userId, CancellationToken ct) =>
        IsEligibleApproverAsync(db, permissions, projectId, userId, ct);

    /// <summary>
    /// Who may approve a master schedule revision of the project: its PM once a contract is signed,
    /// before that anyone holding <see cref="ApproverPermission"/>. The one rule for choosing the approver, deciding and listing.
    /// </summary>
    public static async Task<bool> IsEligibleApproverAsync(AppDbContext db, IPermissionService permissions, int projectId,
        int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => new
            {
                item.ProjectManagerUserId,
                HasSignedContract = item.Contracts.Any(contract => contract.Direction == ContractDirection.Upstream &&
                    contract.Status != ContractStatus.Draft && contract.Status != ContractStatus.Cancelled)
            })
            .SingleAsync(ct);
        if (project.HasSignedContract)
            return project.ProjectManagerUserId == userId && await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive && user.Email != null, ct);
        return await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive && user.Email != null, ct) &&
            await permissions.HasAsync(userId, ApproverPermission, ct);
    }

    private async Task ApplyItemsAsync(int projectId, ProjectScheduleRevision revision,
        IReadOnlyCollection<SaveProjectScheduleItemRequest> requested, CancellationToken ct)
    {
        var ids = requested.Select(item => item.NodeId ?? Guid.NewGuid()).ToArray();
        if (ids.Distinct().Count() != ids.Length) throw new ProjectScheduleOperationException("Mỗi hạng mục tiến độ phải có mã nhận diện riêng.");
        var nodes = await db.ProjectScheduleNodes.Where(item => ids.Contains(item.Id))
            .Select(item => new { item.Id, item.OperationalProjectId }).ToListAsync(ct);
        if (nodes.Any(item => item.OperationalProjectId != projectId))
            throw new ProjectScheduleOperationException("Một hạng mục tiến độ không thuộc dự án này.");
        var existingIds = nodes.Select(item => item.Id).ToHashSet();
        foreach (var nodeId in ids.Except(existingIds))
            db.ProjectScheduleNodes.Add(new ProjectScheduleNode { Id = nodeId, OperationalProjectId = projectId });
        var byId = requested.Select((item, index) => (item, nodeId: ids[index]))
            .ToDictionary(pair => pair.nodeId, pair => pair.item);
        var wbs = requested.Select(item => item.WbsCode.Trim()).ToArray();
        if (wbs.Any(string.IsNullOrWhiteSpace) || wbs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != wbs.Length)
            throw new ProjectScheduleOperationException("Mã WBS bắt buộc và không được trùng nhau trong phiên bản tiến độ.");
        foreach (var (nodeId, item) in byId)
        {
            if (string.IsNullOrWhiteSpace(item.Title))
                throw new ProjectScheduleOperationException("Tên hạng mục tiến độ không được để trống.");
            if (item.Title.Trim().Length > 300 || item.WbsCode.Trim().Length > 80)
                throw new ProjectScheduleOperationException("Tên hạng mục tối đa 300 ký tự và mã WBS tối đa 80 ký tự.");
            var start = item.PlannedStart ?? throw new ProjectScheduleOperationException("Ngày bắt đầu là bắt buộc.");
            var end = item.PlannedEnd ?? throw new ProjectScheduleOperationException("Ngày kết thúc là bắt buộc.");
            if (end < start) throw new ProjectScheduleOperationException("Ngày kết thúc không được trước ngày bắt đầu.");
            if (item.ParentNodeId.HasValue)
            {
                if (!byId.TryGetValue(item.ParentNodeId.Value, out var parent) || item.ParentNodeId == nodeId)
                    throw new ProjectScheduleOperationException("Hạng mục cha phải nằm trong cùng phiên bản tiến độ và không thể là chính nó.");
                if (!parent.PlannedStart.HasValue || !parent.PlannedEnd.HasValue)
                    throw new ProjectScheduleOperationException("Hạng mục cha phải có đủ ngày bắt đầu và kết thúc.");
                if (start < parent.PlannedStart.Value || end > parent.PlannedEnd.Value)
                    throw new ProjectScheduleOperationException($"Thời gian của hạng mục {item.WbsCode} phải nằm trong khung của hạng mục cha.");
            }
            if (item.BaselineStart.HasValue != item.BaselineEnd.HasValue ||
                item.BaselineEnd < item.BaselineStart)
                throw new ProjectScheduleOperationException(
                    $"Baseline của hạng mục {item.WbsCode} cần đủ ngày bắt đầu và kết thúc, kết thúc không trước bắt đầu.");
            if (item.Predecessors.Any(link => link.PredecessorNodeId == nodeId || !byId.ContainsKey(link.PredecessorNodeId)))
                throw new ProjectScheduleOperationException(
                    $"Hạng mục {item.WbsCode} chỉ được phụ thuộc vào hạng mục khác trong cùng phiên bản tiến độ.");
            if (item.Predecessors.GroupBy(link => link.PredecessorNodeId).Any(group => group.Count() > 1))
                throw new ProjectScheduleOperationException(
                    $"Hạng mục {item.WbsCode} có hai liên kết tới cùng một hạng mục; giữ một liên kết.");
            revision.Items.Add(new ProjectScheduleItem
            {
                NodeId = nodeId,
                ParentNodeId = item.ParentNodeId,
                WbsCode = item.WbsCode.Trim(),
                Title = item.Title.Trim(),
                PlannedStart = start,
                PlannedEnd = end,
                SortOrder = item.SortOrder,
                IsMilestone = item.IsMilestone,
                BaselineStart = item.BaselineStart,
                BaselineEnd = item.BaselineEnd,
                PredecessorsJson = item.Predecessors.Count == 0
                    ? null
                    : JsonSerializer.Serialize(item.Predecessors.Select(link =>
                        new ProjectScheduleLinkResponse(link.PredecessorNodeId, link.Type, link.LagDays))),
            });
        }
        if (HasParentCycle(revision.Items)) throw new ProjectScheduleOperationException("Các hạng mục tiến độ không được liên kết cha-con thành vòng lặp.");
        if (HasLinkCycle(byId)) throw new ProjectScheduleOperationException(
            "Liên kết giữa các hạng mục tiến độ tạo thành vòng lặp (A sau B, B lại sau A). Hãy bỏ một liên kết.");
    }

    /// <summary>A depends on B and B (directly or not) on A: MS Project refuses this, so do we.</summary>
    private static bool HasLinkCycle(IReadOnlyDictionary<Guid, SaveProjectScheduleItemRequest> items)
    {
        var state = new Dictionary<Guid, int>(); // 1 visiting, 2 done
        bool Visit(Guid id)
        {
            if (state.TryGetValue(id, out var seen)) return seen == 1;
            state[id] = 1;
            if (items.TryGetValue(id, out var item) &&
                item.Predecessors.Any(link => Visit(link.PredecessorNodeId))) return true;
            state[id] = 2;
            return false;
        }
        return items.Keys.Any(Visit);
    }

    private static bool HasParentCycle(IReadOnlyCollection<ProjectScheduleItem> items)
    {
        // Build defensively: the tracked collection may still hold detached rows
        // from the previous revision while it is being replaced.
        var parents = new Dictionary<Guid, Guid?>();
        foreach (var item in items) parents[item.NodeId] = item.ParentNodeId;
        foreach (var id in parents.Keys)
        {
            var visited = new HashSet<Guid>();
            var current = (Guid?)id;
            while (current.HasValue)
            {
                if (!visited.Add(current.Value)) return true;
                current = parents.GetValueOrDefault(current.Value);
            }
        }
        return false;
    }

    private async Task<IDbContextTransaction?> BeginTransactionAsync(
        IsolationLevel? isolationLevel, CancellationToken ct)
    {
        // InMemory is used by unit tests and does not support transactions.
        if (!db.Database.IsRelational()) return null;
        return isolationLevel.HasValue
            ? await db.Database.BeginTransactionAsync(isolationLevel.Value, ct)
            : await db.Database.BeginTransactionAsync(ct);
    }

    private static Task CommitAsync(IDbContextTransaction? transaction, CancellationToken ct) =>
        transaction?.CommitAsync(ct) ?? Task.CompletedTask;

    private static bool MatchesRowVersion(ProjectScheduleRevision revision, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        try { return revision.RowVersion.SequenceEqual(Convert.FromBase64String(value)); }
        catch (FormatException) { return false; }
    }

    private async Task NotifyAffectedDepartmentsAsync(int projectId, ProjectScheduleRevision revision,
        IReadOnlyCollection<int> users, string changes, CancellationToken ct)
    {
        if (users.Count == 0) return;
        var notificationChanges = Truncate(changes, NotificationChangeSummaryMaxLength);
        foreach (var userId in users)
        {
            try
            {
                await notifications.NotifyFromTemplateAsync(userId, "project.schedule.published",
                    new Dictionary<string, string> { ["projectId"] = projectId.ToString(), ["version"] = revision.Version.ToString(), ["changes"] = notificationChanges },
                    "ProjectScheduleRevision", revision.Id, $"/admin/operational-projects/{projectId}?tab=schedule");
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Failed to notify user {UserId} about schedule revision {RevisionId} for project {ProjectId}.", userId, revision.Id, projectId);
            }
        }
    }

    private async Task<(List<int> Users, string Changes)> GetPublicationRecipientsAsync(int projectId, ProjectScheduleRevision revision, CancellationToken ct)
    {
        var previousId = await db.ProjectScheduleRevisions.AsNoTracking().Where(item => item.OperationalProjectId == projectId &&
                item.Status == ProjectScheduleRevisionStatus.Published && item.Id != revision.Id)
            .OrderByDescending(item => item.Version).Select(item => (int?)item.Id).FirstOrDefaultAsync(ct);
        var oldItems = previousId.HasValue ? await db.ProjectScheduleItems.AsNoTracking().Where(item => item.RevisionId == previousId.Value)
            .ToDictionaryAsync(item => item.NodeId, ct) : new Dictionary<Guid, ProjectScheduleItem>();
        var currentItems = revision.Items.ToDictionary(item => item.NodeId);
        var changed = oldItems.Keys.Union(currentItems.Keys).Where(id =>
            !oldItems.TryGetValue(id, out var oldItem) || !currentItems.TryGetValue(id, out var newItem) ||
            oldItem.WbsCode != newItem.WbsCode || oldItem.Title != newItem.Title ||
            oldItem.PlannedStart != newItem.PlannedStart || oldItem.PlannedEnd != newItem.PlannedEnd ||
            oldItem.ParentNodeId != newItem.ParentNodeId).ToHashSet();
        var relatedDepartmentTasks = db.DepartmentWorkTasks.AsNoTracking().Where(task => task.WorkPackage.OperationalProjectId == projectId &&
                task.ProjectScheduleNodeId.HasValue && changed.Contains(task.ProjectScheduleNodeId.Value) &&
                task.Status != WorkTaskStatus.Cancelled && task.Status != WorkTaskStatus.Disabled)
            .Select(task => new { task.AssigneeUserId, task.ApproverUserId, task.WorkPackage.LeadUserId });
        var departmentAssignees = await relatedDepartmentTasks.Select(task => task.AssigneeUserId).Distinct().ToListAsync(ct);
        var departmentApprovers = await relatedDepartmentTasks.Where(task => task.ApproverUserId.HasValue)
            .Select(task => task.ApproverUserId!.Value).Distinct().ToListAsync(ct);
        // The department lead owns the package and must review how the changed
        // frame moves their detail plan, even when they hold no task row.
        var departmentLeads = await relatedDepartmentTasks.Select(task => task.LeadUserId)
            .Distinct().ToListAsync(ct);
        var designUserIds = await db.DesignScheduleTasks.AsNoTracking()
            .Where(task => task.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue &&
                changed.Contains(task.ProjectScheduleNodeId.Value))
            .Join(db.OperationalProjectMembers.AsNoTracking(), task => task.AssigneeMemberId, member => member.Id,
                (task, member) => member.UserId).Distinct().ToListAsync(ct);
        var designApprovers = await db.DesignScheduleTasks.AsNoTracking()
            .Where(task => task.OperationalProjectId == projectId && task.ProjectScheduleNodeId.HasValue &&
                changed.Contains(task.ProjectScheduleNodeId.Value))
            .Join(db.OperationalProjectMembers.AsNoTracking(), task => task.ApproverMemberId, member => member.Id,
                (task, member) => member.UserId).Distinct().ToListAsync(ct);
        var constructionOwners = await db.ConstructionTasks.AsNoTracking()
            .Where(task => task.ArchivedAt == null && task.OperationalProjectId == projectId && task.OwnerUserId.HasValue &&
                task.ProjectScheduleNodeId.HasValue && changed.Contains(task.ProjectScheduleNodeId.Value) &&
                task.Status != ConstructionTaskStatus.Cancelled)
            .Select(task => task.OwnerUserId!.Value).Distinct().ToListAsync(ct);
        var users = departmentAssignees.Union(departmentApprovers).Union(departmentLeads)
            .Union(designUserIds).Union(designApprovers).Union(constructionOwners)
            .Distinct().OrderBy(userId => userId).ToList();
        var changes = string.Join("; ", changed.OrderBy(id => id).Select(id => FormatChange(id, oldItems, currentItems)));
        return (users, changes);
    }

    private async Task ValidateLinkedTasksForPublicationAsync(
        int projectId, ProjectScheduleRevision revision, CancellationToken ct)
    {
        var tasks = await ScheduledTasksAsync(projectId, ct);

        var resourceRequests = await db.ConstructionResourceRequests.AsNoTracking()
            .Where(item => item.ArchivedAt == null && item.OperationalProjectId == projectId && item.ProjectScheduleNodeId.HasValue)
            .Select(item => new { item.Code, NodeId = item.ProjectScheduleNodeId!.Value })
            .ToListAsync(ct);
        tasks.AddRange(resourceRequests.Select(item => new ProjectScheduleLinkedTask(
            "đề xuất nguồn lực", item.Code, item.NodeId, null, null)));

        var qaQcDossiers = await db.QaQcDossiers.AsNoTracking()
            .Where(item => item.ArchivedAt == null && item.OperationalProjectId == projectId && item.ProjectScheduleNodeId.HasValue)
            .Select(item => new { item.Code, NodeId = item.ProjectScheduleNodeId!.Value })
            .ToListAsync(ct);
        tasks.AddRange(qaQcDossiers.Select(item => new ProjectScheduleLinkedTask(
            "hồ sơ QA/QC", item.Code, item.NodeId, null, null)));

        var qsBatches = await db.ConstructionQsBatches.AsNoTracking()
            .Where(item => item.ArchivedAt == null && item.OperationalProjectId == projectId && item.ProjectScheduleNodeId.HasValue &&
                item.RecordState == ConstructionQsRecordState.Active)
            .Select(item => new { item.Code, NodeId = item.ProjectScheduleNodeId!.Value })
            .ToListAsync(ct);
        tasks.AddRange(qsBatches.Select(item => new ProjectScheduleLinkedTask(
            "hồ sơ khối lượng QS", item.Code, item.NodeId, null, null)));

        ProjectSchedulePublicationValidator.Validate(revision, tasks);
    }

    /// <summary>The open work of the three task kinds that is outside its item in this version (FR-077).</summary>
    private async Task<List<ScheduleFrameWarning>> LinkedTaskFrameWarningsAsync(
        int projectId, ProjectScheduleRevision revision, CancellationToken ct)
    {
        var items = revision.Items.ToDictionary(item => item.NodeId);
        var warnings = new List<ScheduleFrameWarning>();
        foreach (var task in await ScheduledTasksAsync(projectId, ct))
        {
            if (!task.IsOpen || !items.TryGetValue(task.NodeId, out var item)) continue;
            var startsBefore = task.PlannedStart < item.PlannedStart;
            var endsAfter = task.PlannedEnd > item.PlannedEnd;
            if (!startsBefore && !endsAfter) continue;
            warnings.Add(new ScheduleFrameWarning(task.SourceCode!, task.TaskId, task.Reference,
                item.WbsCode, task.PlannedStart!.Value, task.PlannedEnd!.Value, item.PlannedStart, item.PlannedEnd,
                startsBefore, endsAfter));
        }
        return warnings.OrderBy(warning => warning.WbsCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(warning => warning.Reference, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private async Task<List<ProjectScheduleLinkedTask>> ScheduledTasksAsync(int projectId, CancellationToken ct)
    {
        var tasks = new List<ProjectScheduleLinkedTask>();
        var departmentTasks = await ProjectScheduleLinkedWork.DepartmentTasks(db, projectId)
            .Select(task => new
            {
                task.Id,
                task.WbsCode,
                task.Title,
                task.Status,
                PackageStatus = task.WorkPackage.Status,
                NodeId = task.ProjectScheduleNodeId!.Value,
                task.PlannedStart,
                task.PlannedEnd,
            }).ToListAsync(ct);
        tasks.AddRange(departmentTasks.Select(task => new ProjectScheduleLinkedTask(
            "công việc phòng ban", $"{task.WbsCode} · {task.Title}", task.NodeId,
            DateOnly.FromDateTime(task.PlannedStart), DateOnly.FromDateTime(task.PlannedEnd),
            TaskPrioritySources.WorkTask, task.Id,
            ProjectScheduleLinkedWork.IsOpen(task.Status, task.PackageStatus))));

        var designTasks = await ProjectScheduleLinkedWork.DesignTasks(db, projectId)
            .Select(task => new
            {
                task.Id,
                task.Code,
                task.Name,
                task.Status,
                task.ApprovalStatus,
                DossierStatus = task.DesignProject.Status,
                NodeId = task.ProjectScheduleNodeId!.Value,
                task.PlannedStart,
                task.PlannedEnd
            }).ToListAsync(ct);
        tasks.AddRange(designTasks.Select(task => new ProjectScheduleLinkedTask(
            "công việc Thiết kế", $"{task.Code} · {task.Name}", task.NodeId, task.PlannedStart, task.PlannedEnd,
            TaskPrioritySources.DesignTask, task.Id,
            ProjectScheduleLinkedWork.IsOpen(task.Status, task.ApprovalStatus, task.DossierStatus))));

        var constructionTasks = await ProjectScheduleLinkedWork.ConstructionTasks(db, projectId)
            .Select(task => new
            {
                task.Id,
                task.TaskCode,
                task.Name,
                task.Status,
                NodeId = task.ProjectScheduleNodeId!.Value,
                task.PlannedStart,
                task.PlannedEnd
            }).ToListAsync(ct);
        tasks.AddRange(constructionTasks.Select(task => new ProjectScheduleLinkedTask(
            "công việc Thi công", $"{task.TaskCode} · {task.Name}", task.NodeId, task.PlannedStart, task.PlannedEnd,
            TaskPrioritySources.ConstructionTask, task.Id,
            ProjectScheduleLinkedWork.IsOpen(task.Status))));
        return tasks;
    }

    public async Task<bool> CanReadAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct)) return true;
        return await db.DepartmentWorkTasks.AsNoTracking().AnyAsync(task =>
                task.WorkPackage.OperationalProjectId == projectId &&
                (task.AssigneeUserId == callerUserId || task.ApproverUserId == callerUserId ||
                 task.WorkPackage.LeadUserId == callerUserId), ct) ||
            await db.DesignScheduleTasks.AsNoTracking().AnyAsync(task => task.OperationalProjectId == projectId &&
                (task.AssigneeMember != null && task.AssigneeMember.UserId == callerUserId ||
                 task.ApproverMember != null && task.ApproverMember.UserId == callerUserId), ct) ||
            await db.ConstructionTasks.AsNoTracking().AnyAsync(task =>
                task.ArchivedAt == null &&
                task.OperationalProjectId == projectId && task.OwnerUserId == callerUserId, ct) ||
            await db.OperationalProjectMembers.AsNoTracking().AnyAsync(member =>
                member.OperationalProjectId == projectId && member.UserId == callerUserId && member.EndedAt == null, ct) ||
            await db.ProjectScheduleRevisions.AsNoTracking().AnyAsync(revision =>
                revision.OperationalProjectId == projectId && revision.ApproverUserId == callerUserId &&
                revision.Status == ProjectScheduleRevisionStatus.PendingApproval, ct);
    }

    private async Task<ProjectScheduleResponse> BuildResponseAsync(int projectId, CancellationToken ct,
        int? callerUserId = null, bool includeUnpublished = true, bool includePending = false)
    {
        var hasContract = await db.Contracts.AsNoTracking().AnyAsync(item => item.OperationalProjectId == projectId &&
            item.Direction == ContractDirection.Upstream && item.Status != ContractStatus.Draft && item.Status != ContractStatus.Cancelled, ct);
        var revisions = await db.ProjectScheduleRevisions.AsNoTracking().Where(item => item.OperationalProjectId == projectId)
            .Include(item => item.ApproverUser).Include(item => item.Items)
            .OrderByDescending(item => item.Version).ToListAsync(ct);
        if (!includeUnpublished)
            revisions = revisions.Where(item => item.Status == ProjectScheduleRevisionStatus.Published ||
                includePending && item.Status == ProjectScheduleRevisionStatus.PendingApproval ||
                callerUserId.HasValue && item.ApproverUserId == callerUserId).ToList();
        var projectManagerUserId = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => item.ProjectManagerUserId).SingleOrDefaultAsync(ct);
        var (frameStart, frameEnd) = await OperationalProjectService.ContractFrameAsync(db, projectId, ct);
        var contractStart = frameStart.HasValue ? DateOnly.FromDateTime(frameStart.Value) : (DateOnly?)null;
        var contractEnd = frameEnd.HasValue ? DateOnly.FromDateTime(frameEnd.Value) : (DateOnly?)null;
        // People without an email are listed too, so the screen can name them; choosing one is refused (FR-042).
        IReadOnlySet<int> scheduleApproverIds = hasContract ? new HashSet<int>()
            : await permissions.ActiveHoldersAsync(db, ApproverPermission, ct);
        var approverOptions = hasContract
            ? await db.Users.AsNoTracking().Where(user => user.Id == projectManagerUserId && user.IsActive)
                .Select(ApproverOf).ToListAsync(ct)
            : await db.Users.AsNoTracking().Where(user => scheduleApproverIds.Contains(user.Id))
                .OrderBy(user => user.FullName).Select(ApproverOf).ToListAsync(ct);
        // Draft and pending versions show the live list; a published one shows what was true when it was published.
        var linkedTaskWarnings = new Dictionary<int, List<ScheduleFrameWarning>?>();
        foreach (var item in revisions)
        {
            // It names every department's tasks, so only the authors and the deciders receive it (FR-077).
            var seesWarnings = includeUnpublished || item.ApproverUserId == callerUserId ||
                includePending && item.Status == ProjectScheduleRevisionStatus.PendingApproval;
            if (!seesWarnings)
            {
                linkedTaskWarnings[item.Id] = null;
                continue;
            }
            linkedTaskWarnings[item.Id] = item.Status is ProjectScheduleRevisionStatus.Draft
                    or ProjectScheduleRevisionStatus.PendingApproval
                ? await LinkedTaskFrameWarningsAsync(projectId, item, ct)
                : item.PublishedFrameWarningsJson is null
                    ? null
                    : JsonSerializer.Deserialize<List<ScheduleFrameWarning>>(item.PublishedFrameWarningsJson);
        }
        return new ProjectScheduleResponse
        {
            OperationalProjectId = projectId,
            HasSignedUpstreamContract = hasContract,
            ContractStart = contractStart,
            ContractEnd = contractEnd,
            PublishedRevisionId = revisions.FirstOrDefault(item => item.Status == ProjectScheduleRevisionStatus.Published)?.Id,
            ApproverOptions = includeUnpublished ? approverOptions : [],
            Revisions = revisions.Select(item => new ProjectScheduleRevisionResponse
            {
                Id = item.Id,
                Version = item.Version,
                Status = item.Status.ToString(),
                ChangeReason = item.ChangeReason,
                ApproverUserId = item.ApproverUserId,
                ApproverName = item.ApproverUser?.FullName,
                SubmittedAt = item.SubmittedAt,
                ReviewedAt = item.ReviewedAt,
                ReviewedByUserId = item.ReviewedByUserId,
                ReviewComment = item.ReviewComment,
                PublishedAt = item.PublishedAt,
                RowVersion = Convert.ToBase64String(item.RowVersion),
                LinkedTaskWarnings = linkedTaskWarnings[item.Id],
                Items = item.Items.OrderBy(value => value.SortOrder).ThenBy(value => value.WbsCode).Select(value => new ProjectScheduleItemResponse
                {
                    NodeId = value.NodeId,
                    ParentNodeId = value.ParentNodeId,
                    WbsCode = value.WbsCode,
                    Title = value.Title,
                    PlannedStart = value.PlannedStart,
                    PlannedEnd = value.PlannedEnd,
                    SortOrder = value.SortOrder,
                    IsMilestone = value.IsMilestone,
                    BaselineStart = value.BaselineStart,
                    BaselineEnd = value.BaselineEnd,
                    Predecessors = value.PredecessorsJson == null
                        ? new List<ProjectScheduleLinkResponse>()
                        : JsonSerializer.Deserialize<List<ProjectScheduleLinkResponse>>(value.PredecessorsJson) ?? [],
                }).ToList(),
                // M-04: outside the contract frame is a warning only; submit and approval stay open.
                FrameWarnings = item.Items.OrderBy(value => value.SortOrder).ThenBy(value => value.WbsCode)
                    .Select(value => new ProjectScheduleFrameWarningResponse(
                        value.WbsCode,
                        value.Title,
                        contractStart.HasValue ? Math.Max(0, contractStart.Value.DayNumber - value.PlannedStart.DayNumber) : 0,
                        contractEnd.HasValue ? Math.Max(0, value.PlannedEnd.DayNumber - contractEnd.Value.DayNumber) : 0))
                    .Where(warning => warning.DaysEarly > 0 || warning.DaysLate > 0).ToList(),
            }).ToList(),
        };
    }

    private async Task<string> GetChangeSummaryAsync(int projectId, ProjectScheduleRevision revision, CancellationToken ct)
    {
        var previousId = await db.ProjectScheduleRevisions.AsNoTracking().Where(item => item.OperationalProjectId == projectId &&
                item.Status == ProjectScheduleRevisionStatus.Published && item.Id != revision.Id)
            .OrderByDescending(item => item.Version).Select(item => (int?)item.Id).FirstOrDefaultAsync(ct);
        if (!previousId.HasValue) return "Thiết lập tiến độ tổng thể ban đầu.";
        var before = await db.ProjectScheduleItems.AsNoTracking().Where(item => item.RevisionId == previousId.Value)
            .ToDictionaryAsync(item => item.NodeId, ct);
        var after = revision.Items.ToDictionary(item => item.NodeId);
        var changes = before.Keys.Union(after.Keys).Where(id =>
            !before.TryGetValue(id, out var oldItem) || !after.TryGetValue(id, out var newItem) ||
            oldItem.WbsCode != newItem.WbsCode || oldItem.Title != newItem.Title ||
            oldItem.PlannedStart != newItem.PlannedStart || oldItem.PlannedEnd != newItem.PlannedEnd ||
            oldItem.ParentNodeId != newItem.ParentNodeId || oldItem.IsMilestone != newItem.IsMilestone ||
            oldItem.BaselineStart != newItem.BaselineStart || oldItem.BaselineEnd != newItem.BaselineEnd ||
            (oldItem.PredecessorsJson ?? "") != (newItem.PredecessorsJson ?? "")).OrderBy(id => id).ToList();
        if (changes.Count == 0) return "Không thay đổi nội dung so với bản đã phát hành.";
        return string.Join("; ", changes.Select(id => FormatChange(id, before, after)));
    }

    private static string FormatChange(Guid nodeId,
        IReadOnlyDictionary<Guid, ProjectScheduleItem> before,
        IReadOnlyDictionary<Guid, ProjectScheduleItem> after)
    {
        static string Describe(ProjectScheduleItem item, IReadOnlyDictionary<Guid, ProjectScheduleItem> items)
        {
            var parentCode = item.ParentNodeId.HasValue && items.TryGetValue(item.ParentNodeId.Value, out var parent)
                ? parent.WbsCode
                : "—";
            var links = item.PredecessorsJson is null
                ? ""
                : " sau " + string.Join(", ", (JsonSerializer.Deserialize<List<ProjectScheduleLinkResponse>>(item.PredecessorsJson) ?? [])
                    .Select(link => $"{(items.TryGetValue(link.PredecessorNodeId, out var from) ? from.WbsCode : "?")} {link.Type}{(link.LagDays == 0 ? "" : $"{link.LagDays:+0;-0}d")}"));
            var baseline = item.BaselineStart.HasValue
                ? $" baseline {item.BaselineStart:yyyy-MM-dd}–{item.BaselineEnd:yyyy-MM-dd}"
                : "";
            return $"{item.WbsCode} · {item.Title}{(item.IsMilestone ? " (mốc)" : "")} ({parentCode}) [{item.PlannedStart:yyyy-MM-dd}–{item.PlannedEnd:yyyy-MM-dd}]{links}{baseline}";
        }

        before.TryGetValue(nodeId, out var oldItem);
        after.TryGetValue(nodeId, out var newItem);
        if (oldItem is null) return $"(+) {Describe(newItem!, after)}";
        if (newItem is null) return $"(-) {Describe(oldItem, before)}";
        return $"{Describe(oldItem, before)} → {Describe(newItem, after)}";
    }

    public async Task<ProjectScheduleEmailPreviewResponse> PreviewEmailAsync(int projectId, int revisionId,
        string action, int? recipientUserId, int callerUserId, CancellationToken ct)
    {
        var revision = await db.ProjectScheduleRevisions.AsNoTracking().Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == revisionId && item.OperationalProjectId == projectId, ct)
            ?? throw new ProjectScheduleOperationException("Không tìm thấy bản tiến độ.", 404);
        if (action == "Submit")
        {
            if (!await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct) ||
                !await CanAuthorScheduleAsync(callerUserId, ct))
                throw new ProjectScheduleOperationException("Bạn không có quyền gửi bản tiến độ này.", 403);
            if (revision.Status is not (ProjectScheduleRevisionStatus.Draft or ProjectScheduleRevisionStatus.PendingApproval) ||
                !recipientUserId.HasValue || !await IsEligibleApproverAsync(projectId, recipientUserId.Value, ct))
                throw new ProjectScheduleOperationException("Hãy chọn người duyệt phù hợp và kiểm tra trạng thái bản tiến độ.", 409);
            var preview = await mail.PreviewRequestAsync(revision, recipientUserId.Value, callerUserId,
                await GetChangeSummaryAsync(projectId, revision, ct), ct);
            var emails = preview is null ? new List<ProjectScheduleEmailPreview>() : new List<ProjectScheduleEmailPreview> { ToPreview(preview) };
            return CreateEmailPreview(projectId, revision, callerUserId, action, recipientUserId, emails, preview is not null);
        }
        if (action != "Publish" || revision.Status != ProjectScheduleRevisionStatus.PendingApproval ||
            revision.ApproverUserId != callerUserId || !await IsEligibleApproverAsync(projectId, callerUserId, ct))
            throw new ProjectScheduleOperationException("Bạn không thể xem email phát hành cho bản tiến độ này.", 403);
        var (users, changes) = await GetPublicationRecipientsAsync(projectId, revision, ct);
        var previews = (await mail.PreviewPublishedAsync(revision, users, changes, callerUserId, ct)).Select(ToPreview).ToList();
        return CreateEmailPreview(projectId, revision, callerUserId, action, null, previews,
            await db.ApprovalEmailTemplates.AnyAsync(t => t.Code == ProjectScheduleNotifier.Published && t.Enabled, ct),
            await LinkedTaskFrameWarningsAsync(projectId, revision, ct));
    }

    private static ProjectScheduleEmailPreview ToPreview(ApprovalEmail row) => new(row.ToUserId, row.ToEmail, row.Subject, row.Body,
        JsonSerializer.Deserialize<List<string>>(row.CcEmailsJson));

    private ProjectScheduleEmailPreviewResponse CreateEmailPreview(int projectId, ProjectScheduleRevision revision,
        int callerUserId, string action, int? recipientUserId, List<ProjectScheduleEmailPreview> emails, bool emailEnabled,
        List<ScheduleFrameWarning>? linkedWarnings = null)
    {
        var claim = new EmailPreviewClaim(projectId, revision.Id, callerUserId, action, recipientUserId,
            Convert.ToBase64String(revision.RowVersion), PreviewHash(emails, linkedWarnings), DateTime.UtcNow.AddMinutes(15));
        return new(previewProtector.Protect(JsonSerializer.Serialize(claim)), emails, emailEnabled, linkedWarnings);
    }

    private void RequireEmailPreview(string? token, int projectId, ProjectScheduleRevision revision,
        int callerUserId, string action, int? recipientUserId, IReadOnlyCollection<ProjectScheduleEmailPreview> emails,
        List<ScheduleFrameWarning>? linkedWarnings = null)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new ProjectScheduleOperationException("Hãy xem trước email trước khi tiếp tục.");
        EmailPreviewClaim? claim;
        try { claim = JsonSerializer.Deserialize<EmailPreviewClaim>(previewProtector.Unprotect(token)); }
        catch (Exception error) when (error is CryptographicException or JsonException or ArgumentException)
        { throw new ProjectScheduleOperationException("Bản xem trước không còn hợp lệ. Hãy xem lại email trước khi tiếp tục.", 409); }
        if (claim is null || claim.ProjectId != projectId || claim.RevisionId != revision.Id ||
            claim.UserId != callerUserId || claim.Action != action || claim.RecipientUserId != recipientUserId ||
            claim.RowVersion != Convert.ToBase64String(revision.RowVersion) ||
            claim.ContentHash != PreviewHash(emails, linkedWarnings) || claim.ExpiresAt < DateTime.UtcNow)
            throw new ProjectScheduleOperationException("Email, người nhận hoặc công việc ngoài khung đã thay đổi. Hãy xem lại trước khi tiếp tục.", 409);
    }

    /// <summary>What the user saw: a change to any of it asks them to look again.</summary>
    private static string PreviewHash(IEnumerable<ProjectScheduleEmailPreview> emails,
        List<ScheduleFrameWarning>? linkedWarnings) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
            new { Emails = emails.OrderBy(item => item.RecipientUserId), Warnings = linkedWarnings }))));

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, maxLength - 1), "…");
}
