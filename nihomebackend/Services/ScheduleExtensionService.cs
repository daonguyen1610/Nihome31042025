using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Phiếu gia hạn tiến độ (NICON PH-09 / M-08, QT-05 bước 4). The site requester asks for extra days on one
/// task; the PM of the project approves or returns it. The requester never decides. Approval leaves the
/// baseline untouched: Phòng CM picks the approved request as the reason of a new schedule version.
/// </summary>
public interface IScheduleExtensionService
{
    Task<IReadOnlyList<ScheduleExtensionResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null);
    Task<ScheduleExtensionResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<ScheduleExtensionReferencesResponse> GetReferencesAsync(int projectId, CancellationToken ct);
    Task<ScheduleExtensionResponse> CreateAsync(int projectId, ScheduleExtensionUpsertRequest request, int userId, CancellationToken ct);
    Task<ScheduleExtensionResponse?> UpdateAsync(int projectId, int id, ScheduleExtensionUpsertRequest request, int userId, CancellationToken ct);
    Task<ScheduleExtensionResponse?> SubmitAsync(int projectId, int id, string? rowVersion, int userId, CancellationToken ct);
    Task<ScheduleExtensionResponse?> DecideAsync(int projectId, int id, ScheduleExtensionDecisionRequest request, int userId, CancellationToken ct);
}

public sealed class ScheduleExtensionService(
    AppDbContext db, IPermissionService permissions, IProjectDocumentService documents) : IScheduleExtensionService
{
    public const string Module = "construction.schedule-extensions";
    public const string ApprovePermission = Module + ".approve";
    private const int MinReturnNoteLength = 3;
    private const int MaxNumberAttempts = 3;
    private const int MinExplanationLength = 10;

    public async Task<IReadOnlyList<ScheduleExtensionResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        var query = Query().AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            ;
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        var ordered = query.OrderByDescending(x => x.Number);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        return Map(items, await ContractEndAsync(projectId, ct), await FileNamesAsync(projectId, items, ct));
    }

    public async Task<ScheduleExtensionResponse?> GetAsync(int projectId, int id, CancellationToken ct)
    {
        var entity = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        return entity is null ? null
            : Map([entity], await ContractEndAsync(projectId, ct), await FileNamesAsync(projectId, [entity], ct))[0];
    }

    private async Task<Dictionary<long, string>> FileNamesAsync(
        int projectId, IReadOnlyList<ScheduleExtensionRequest> items, CancellationToken ct)
    {
        var ids = items.SelectMany(EvidenceOf).Distinct().ToList();
        return await db.ProjectDocuments.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, ct);
    }

    public async Task<ScheduleExtensionReferencesResponse> GetReferencesAsync(int projectId, CancellationToken ct)
    {
        var tasks = await db.ConstructionTasks.AsNoTracking()
            .Where(x => x.ArchivedAt == null && x.OperationalProjectId == projectId && x.Status != ConstructionTaskStatus.Cancelled)
            .OrderBy(x => x.TaskCode)
            .Select(x => new ScheduleExtensionTaskOption(x.Id, x.TaskCode, x.Name, x.PlannedEnd)).ToListAsync(ct);
        var pm = await ApproverAsync(projectId, ct);
        return new(tasks, pm?.Id, pm?.FullName ?? pm?.PhoneNumber,
            pm is not null && await permissions.HasAsync(pm.Id, ApprovePermission, ct), await ContractEndAsync(projectId, ct));
    }

    public async Task<ScheduleExtensionResponse> CreateAsync(int projectId, ScheduleExtensionUpsertRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var number = (await db.ScheduleExtensionRequests.Where(x => x.OperationalProjectId == projectId)
            .MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
        var entity = new ScheduleExtensionRequest { OperationalProjectId = projectId, Number = number, RequestedByUserId = userId };
        await ApplyAsync(entity, request, projectId, userId, ct);
        db.ScheduleExtensionRequests.Add(entity);
        await SaveWithFreshNumberAsync(entity, ct);
        return (await GetAsync(projectId, entity.Id, ct))!;
    }

    /// <summary>Two people creating at once pick the same next number; the unique index refuses one, which takes the next free number.</summary>
    private async Task SaveWithFreshNumberAsync(ScheduleExtensionRequest entity, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // Re-read the task under a lock, so it cannot be archived between the check and the insert.
                await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
                if (!await db.ConstructionTasks.AnyAsync(x => x.ArchivedAt == null && x.Id == entity.ConstructionTaskId, ct))
                    throw Error("Công việc bị ảnh hưởng phải thuộc dự án và chưa bị huỷ.");
                await db.SaveChangesAsync(ct);
                if (tx is not null) await tx.CommitAsync(ct);
                return;
            }
            catch (DbUpdateException) when (attempt < MaxNumberAttempts)
            {
                entity.Number = (await db.ScheduleExtensionRequests.Where(x => x.OperationalProjectId == entity.OperationalProjectId)
                    .MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
            }
        }
    }

    public async Task<ScheduleExtensionResponse?> UpdateAsync(int projectId, int id, ScheduleExtensionUpsertRequest request, int userId, CancellationToken ct)
    {
        await using var archiveTransaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = await db.ScheduleExtensionRequests.SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status is not (ScheduleExtensionStatus.Draft or ScheduleExtensionStatus.Returned))
            throw Error("Chỉ sửa được phiếu gia hạn đang nháp hoặc bị trả lại.");
        if (entity.RequestedByUserId != userId) throw Error("Chỉ người lập được sửa phiếu gia hạn này.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        await ApplyAsync(entity, request, projectId, userId, ct);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (archiveTransaction is not null) await archiveTransaction.CommitAsync(ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<ScheduleExtensionResponse?> SubmitAsync(int projectId, int id, string? rowVersion, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = await db.ScheduleExtensionRequests.SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status == ScheduleExtensionStatus.Submitted) return await GetAsync(projectId, id, ct);
        if (entity.Status is not (ScheduleExtensionStatus.Draft or ScheduleExtensionStatus.Returned))
            throw Error("Chỉ gửi được phiếu gia hạn đang nháp hoặc bị trả lại.");
        if (entity.RequestedByUserId != userId) throw Error("Chỉ người lập được gửi phiếu gia hạn này.");
        var pm = await ApproverAsync(projectId, ct)
            ?? throw Error("Dự án chưa có PM đang hoạt động để duyệt phiếu gia hạn. Gán PM cho dự án rồi gửi lại.");
        if (pm.Id == userId) throw Error("Người lập không được tự duyệt phiếu gia hạn. Nhờ người khác lập phiếu.");
        if (!await permissions.HasAsync(pm.Id, ApprovePermission, ct))
            throw Error($"PM của dự án chưa có quyền duyệt phiếu gia hạn. ADMIN cấp quyền {ApprovePermission} cho PM rồi gửi lại.");
        await EnsureTaskAndEvidenceAsync(projectId, entity.ConstructionTaskId, EvidenceOf(entity), ct);
        CrmConcurrency.Apply(db, entity, rowVersion);
        entity.TaskPlannedEndAtSubmit = await db.ConstructionTasks.AsNoTracking()
            .Where(x => x.ArchivedAt == null && x.Id == entity.ConstructionTaskId).Select(x => (DateOnly?)x.PlannedEnd).SingleAsync(ct);
        entity.Status = ScheduleExtensionStatus.Submitted;
        entity.ApproverUserId = pm.Id;
        entity.SubmittedAt = DateTime.UtcNow;
        entity.DecidedAt = null;
        entity.DecisionNote = null;
        entity.UpdatedAt = DateTime.UtcNow;
        Notify(entity, pm.Id, "scheduleExtension.notice.submitted");
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<ScheduleExtensionResponse?> DecideAsync(int projectId, int id, ScheduleExtensionDecisionRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = await db.ScheduleExtensionRequests.SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status != ScheduleExtensionStatus.Submitted) throw Error("Phiếu gia hạn chưa được gửi duyệt.");
        if (entity.RequestedByUserId == userId) throw Error("Người lập không được tự duyệt phiếu gia hạn.");
        if ((await ApproverAsync(projectId, ct))?.Id != userId)
            throw Error("Chỉ PM của dự án này duyệt được phiếu gia hạn.");
        var note = request.Note?.Trim();
        if (!request.Approved && (note?.Length ?? 0) < MinReturnNoteLength)
            throw Error("Nhập lý do khi trả lại phiếu gia hạn.");
        // The task or a file may be gone since it was sent; returning the request stays possible.
        if (request.Approved) await EnsureTaskAndEvidenceAsync(projectId, entity.ConstructionTaskId, EvidenceOf(entity), ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Status = request.Approved ? ScheduleExtensionStatus.Approved : ScheduleExtensionStatus.Returned;
        entity.ApproverUserId = userId;
        entity.DecidedAt = DateTime.UtcNow;
        entity.DecisionNote = string.IsNullOrEmpty(note) ? null : note;
        entity.UpdatedAt = entity.DecidedAt.Value;
        Notify(entity, entity.RequestedByUserId,
            request.Approved ? "scheduleExtension.notice.approved" : "scheduleExtension.notice.returned");
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    private async Task ApplyAsync(
        ScheduleExtensionRequest entity, ScheduleExtensionUpsertRequest request, int projectId, int userId, CancellationToken ct)
    {
        if (!Enum.TryParse<ScheduleExtensionCause>(request.Cause, out var cause) || !Enum.IsDefined(cause))
            throw Error("Nguyên nhân gia hạn không hợp lệ. Chọn một nguyên nhân trong danh sách.");
        var explanation = request.Explanation.Trim();
        if (explanation.Length < MinExplanationLength)
            throw Error($"Giải trình cần ít nhất {MinExplanationLength} ký tự.");
        var evidence = request.EvidenceDocumentIds.Distinct().ToList();
        if (evidence.Count != request.EvidenceDocumentIds.Count)
            throw Error("Mỗi tài liệu chứng minh chỉ chọn một lần.");
        await EnsureTaskAndEvidenceAsync(projectId, request.ConstructionTaskId, evidence, ct);
        // A file already attached stays: its author may no longer see its folder and cannot untick it.
        await EnsureReadableAsync(projectId, userId, evidence.Except(EvidenceOf(entity)).ToList(), ct);
        entity.ConstructionTaskId = request.ConstructionTaskId;
        entity.ExtraDays = request.ExtraDays;
        entity.Cause = cause;
        entity.Explanation = explanation;
        entity.EvidenceDocumentIdsJson = JsonSerializer.Serialize(evidence);
        // The snapshot belongs to the task that was sent; an edit may pick another one.
        entity.TaskPlannedEndAtSubmit = null;
    }

    private async Task EnsureTaskAndEvidenceAsync(int projectId, int taskId, IReadOnlyCollection<long> evidence, CancellationToken ct)
    {
        if (!await db.ConstructionTasks.AnyAsync(x => x.ArchivedAt == null && x.Id == taskId && x.OperationalProjectId == projectId
                && x.Status != ConstructionTaskStatus.Cancelled, ct))
            throw Error("Công việc bị ảnh hưởng phải thuộc dự án và chưa bị huỷ.");
        if (await db.ProjectDocuments.CountAsync(
                x => evidence.Contains(x.Id) && x.OperationalProjectId == projectId && x.DeletedAt == null, ct) != evidence.Count)
            throw Error("Mọi tài liệu chứng minh phải còn hiệu lực và thuộc dự án.");
    }

    // Readers of the request download its evidence, so the requester attaches only what they can read.
    private async Task EnsureReadableAsync(int projectId, int userId, IReadOnlyCollection<long> evidence, CancellationToken ct)
    {
        if (evidence.Count == 0) return;
        var canSeeAll = await permissions.HasAsync(userId, "operations.projects.view.all", ct);
        var readable = await documents.ListAsync(projectId, userId, canSeeAll, ct) ?? [];
        if (!evidence.All(readable.Select(x => x.Id).ToHashSet().Contains))
            throw Error("Chỉ đính kèm được tài liệu dự án mà bạn được quyền xem.");
    }

    private static List<long> EvidenceOf(ScheduleExtensionRequest entity) =>
        JsonSerializer.Deserialize<List<long>>(entity.EvidenceDocumentIdsJson) ?? [];

    private void Notify(ScheduleExtensionRequest entity, int recipientUserId, string titleKey)
    {
        db.Notifications.Add(new Notification
        {
            UserId = recipientUserId,
            Module = Module,
            Title = titleKey,
            Body = Code(entity.Number),
            LinkUrl = LinkPath(entity.OperationalProjectId, entity.Id),
            RefEntityType = nameof(ScheduleExtensionRequest),
            RefEntityId = entity.Id,
        });
    }

    private IQueryable<ScheduleExtensionRequest> Query() => db.ScheduleExtensionRequests
        .Include(x => x.OperationalProject.ProjectManager)
        .Include(x => x.ConstructionTask).Include(x => x.RequestedBy).Include(x => x.Approver);

    /// <summary>The active PM of the project, or null when none is set or the account is off.</summary>
    private Task<ApplicationUser?> ApproverAsync(int projectId, CancellationToken ct) =>
        db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId && x.ProjectManager!.IsActive)
            .Select(x => x.ProjectManager).SingleOrDefaultAsync(ct);

    /// <summary>Latest end date among the signed customer contracts of the project.</summary>
    private async Task<DateOnly?> ContractEndAsync(int projectId, CancellationToken ct)
    {
        var end = await db.Contracts.AsNoTracking().Where(x => x.OperationalProjectId == projectId
                && x.Direction == ContractDirection.Upstream && x.SignedDate != null && x.EndDate != null
                && (x.Status == ContractStatus.Signed || x.Status == ContractStatus.InProgress || x.Status == ContractStatus.OnHold))
            .MaxAsync(x => x.EndDate, ct);
        return end is null ? null : DateOnly.FromDateTime(end.Value);
    }

    private async Task EnsureOpenProjectAsync(int projectId, CancellationToken ct)
    {
        var status = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => (OperationalProjectStatus?)x.Status).SingleOrDefaultAsync(ct);
        if (status is null or OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw Error("Dự án đã đóng, không lập hay duyệt phiếu gia hạn được.");
    }

    private static List<ScheduleExtensionResponse> Map(
        List<ScheduleExtensionRequest> items, DateOnly? contractEnd, IReadOnlyDictionary<long, string> fileNames) =>
        items.Select(x =>
        {
            var taskEnd = x.TaskPlannedEndAtSubmit ?? x.ConstructionTask.PlannedEnd;
            var newEnd = taskEnd.AddDays(x.ExtraDays);
            // While it waits, the current PM of the project decides it, not the PM it was first sent to.
            var waiting = x.Status == ScheduleExtensionStatus.Submitted;
            var approver = waiting ? x.OperationalProject.ProjectManager : x.Approver;
            var approverId = waiting ? x.OperationalProject.ProjectManagerUserId : x.ApproverUserId;
            return new ScheduleExtensionResponse(x.Id, x.OperationalProjectId, Code(x.Number), x.ConstructionTaskId,
                x.ConstructionTask.TaskCode, x.ConstructionTask.Name, taskEnd, x.ExtraDays, newEnd,
                x.Cause.ToString(), x.Explanation, EvidenceOf(x),
                x.Status.ToString(), x.RequestedByUserId, x.RequestedBy.FullName ?? x.RequestedBy.PhoneNumber ?? "",
                approverId, approver?.FullName ?? approver?.PhoneNumber, Utc(x.SubmittedAt), Utc(x.DecidedAt),
                x.DecisionNote, contractEnd, contractEnd is not null && newEnd > contractEnd,
                DateTime.SpecifyKind(x.UpdatedAt, DateTimeKind.Utc), CrmConcurrency.Encode(x.RowVersion),
                EvidenceOf(x).Select(id => new ScheduleExtensionEvidenceFile(id, fileNames.GetValueOrDefault(id, $"#{id}"))).ToList());
        }).ToList();

    public static string Code(int number) => $"GH-{number:00}";
    public static string LinkPath(int projectId, int id) =>
        $"/admin/construction/schedule-extensions?projectId={projectId}&requestId={id}";
    private static DateTime? Utc(DateTime? value) => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null;
    private static ConstructionOperationException Error(string message) => new(message);
}
