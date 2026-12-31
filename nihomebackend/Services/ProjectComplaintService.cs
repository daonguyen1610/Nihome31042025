using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>A business-rule refusal with a stable code; the controller returns it as a 400.</summary>
public sealed class ProjectComplaintException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public interface IProjectComplaintService
{
    Task<IReadOnlyList<ComplaintResponse>> ListAsync(int userId, int? projectId, string? status, CancellationToken ct);
    Task<bool> CanChangeAsync(int id, int userId, string operation, string? fileKind, CancellationToken ct);
    Task<bool> CanViewAsync(int userId, int id, CancellationToken ct);
    Task<ComplaintResponse?> GetAsync(int userId, int id, CancellationToken ct);
    Task<ComplaintReferencesResponse> GetReferencesAsync(int userId, CancellationToken ct);
    Task<ComplaintResponse> CreateAsync(ComplaintCreateRequest request, int userId, CancellationToken ct);
    Task<ComplaintResponse?> AddFileAsync(int id, string kind, IFormFile? file, int userId, CancellationToken ct);
    Task<ManagedDocumentContent?> DownloadFileAsync(int id, int fileId, int userId, CancellationToken ct);
    Task<ComplaintResponse?> AssignAsync(int id, ComplaintAssignRequest request, int userId, CancellationToken ct);
    Task<ComplaintResponse?> RecordResolutionAsync(int id, ComplaintResolutionRequest request, int userId, CancellationToken ct);
    Task<ComplaintResponse?> CloseAsync(int id, ComplaintCloseRequest request, int userId, CancellationToken ct);
    Task<ComplaintResponse?> ReopenAsync(int id, ComplaintReopenRequest request, int userId, CancellationToken ct);
    Task<ComplaintResponse?> SaveImprovementAsync(int id, ComplaintImprovementRequest request, int userId, CancellationToken ct);
    Task<IReadOnlyList<ComplaintHandlerOption>?> TaskPeopleAsync(int id, int userId, CancellationToken ct);
}

public sealed class ProjectComplaintService(
    AppDbContext db, IPermissionService permissions, IProjectAccessService access,
    IBusinessDocumentStorageService storage, IProjectDocumentStagingService projectDocuments,
    IComplaintWorkTaskService workTasks) : IProjectComplaintService
{
    public const string Module = "operations.complaints";
    public const string CreatePermission = Module + ".create";
    public const string ViewPermission = Module + ".view";
    public const string ViewAllPermission = Module + ".view.all";
    public const string AssignPermission = Module + ".assign";
    public const string HandlePermission = Module + ".handle";
    private const BusinessDocumentArea Area = BusinessDocumentArea.Complaints;
    private const int MaxNumberAttempts = 3;
    private const int MaxFilesPerComplaint = 20;
    private const int MinNoteLength = 3;
    private const int MinContentLength = 10;
    private const int MaxUseTitleLength = 300;
    public const string DocumentSlot = "files";

    public async Task<IReadOnlyList<ComplaintResponse>> ListAsync(int userId, int? projectId, string? status, CancellationToken ct)
    {
        var query = await VisibleAsync(userId, ct);
        if (projectId is { } pid) query = query.Where(x => x.OperationalProjectId == pid);
        if (Enum.TryParse<ComplaintStatus>(status, out var parsed)) query = query.Where(x => x.Status == parsed);
        var items = await query.AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        var viewer = await ViewerAsync(userId, ct);
        var tasks = await workTasks.ListAsync(items.Select(x => x.Id).ToList(), ct);
        return items.Select(x => Map(x, viewer, tasks.GetValueOrDefault(x.Id) ?? [])).ToList();
    }

    public async Task<ComplaintResponse?> GetAsync(int userId, int id, CancellationToken ct)
    {
        var entity = await (await VisibleAsync(userId, ct)).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;
        var tasks = await workTasks.ListAsync([id], ct);
        return Map(entity, await ViewerAsync(userId, ct), tasks.GetValueOrDefault(id) ?? []);
    }

    public async Task<ComplaintReferencesResponse> GetReferencesAsync(int userId, CancellationToken ct)
    {
        // Projects are only for people who file tickets and handlers only for people who assign them; others get nothing.
        var projects = await permissions.HasAsync(userId, CreatePermission, ct)
            ? await db.OperationalProjects.AsNoTracking()
                .Where(x => x.Status != OperationalProjectStatus.Cancelled)
                .OrderBy(x => x.Code)
                .Select(x => new ComplaintProjectOption(x.Id, x.Code, x.Name, x.Customer.Name, x.Customer.ArchivedAt != null)).ToListAsync(ct)
            : [];
        var handlers = await permissions.HasAsync(userId, AssignPermission, ct) ? await HandlersAsync(ct) : [];
        return new(projects, handlers);
    }

    public async Task<ComplaintResponse> CreateAsync(ComplaintCreateRequest request, int userId, CancellationToken ct)
    {
        if (!Enum.TryParse<ComplaintKind>(request.Kind, out var kind) || !Enum.IsDefined(kind))
            throw Error("COMPLAINT_KIND_INVALID", "Loại phiếu không hợp lệ. Chọn Khiếu nại hoặc Bảo hành.");
        var content = request.Content.Trim();
        if (content.Length < MinContentLength)
            throw Error("COMPLAINT_CONTENT_SHORT", "Nội dung cần ít nhất 10 ký tự, ví dụ: Khách báo thấm tường tầng 2 sau mưa.");
        var today = await DisplaySettings.TodayAsync(db, ct);
        if (request.ReceivedOn == default || request.ReceivedOn > today)
            throw Error("COMPLAINT_RECEIVED_DATE_INVALID", "Ngày nhận phải có và không được ở tương lai.");
        if (!await db.OperationalProjects.AnyAsync(x => x.Id == request.OperationalProjectId
                && x.Status != OperationalProjectStatus.Cancelled, ct))
            throw Error("COMPLAINT_PROJECT_INVALID", "Chọn một dự án chưa bị huỷ trong danh sách.");

        var entity = new ProjectComplaint
        {
            OperationalProjectId = request.OperationalProjectId,
            Number = await NextNumberAsync(request.OperationalProjectId, ct),
            Kind = kind,
            Content = content,
            ReceivedOn = request.ReceivedOn,
            LateEntryDays = today.DayNumber - request.ReceivedOn.DayNumber,
            CreatedByUserId = userId,
            DueOn = await DeadlineAsync(kind, request.ReceivedOn, ct),
        };
        entity.Events.Add(Event(ComplaintStatus.New, ComplaintStatus.New, userId, null, entity.DueOn));
        db.ProjectComplaints.Add(entity);
        await SaveWithFreshNumberAsync(entity, ct);
        foreach (var holder in (await permissions.ActiveHoldersAsync(db, AssignPermission, ct)).Where(id => id != userId))
            Notify(entity, holder, "complaint.notice.created");
        await db.SaveChangesAsync(ct);
        return (await GetAsync(userId, entity.Id, ct))!;
    }

    public async Task<ComplaintResponse?> AddFileAsync(int id, string kind, IFormFile? file, int userId, CancellationToken ct)
    {
        if (!Enum.TryParse<ComplaintFileKind>(kind, out var fileKind) || !Enum.IsDefined(fileKind))
            throw Error("COMPLAINT_FILE_KIND_INVALID", "Loại tệp không hợp lệ. Chọn Ảnh hoặc Xác nhận của khách.");
        var entity = await LoadAsync(userId, id, ct);
        if (entity is null) return null;
        var (canUpload, standIn) = await UploadAccessAsync(entity, fileKind, userId, ct);
        if (!canUpload)
            throw Error("COMPLAINT_FILE_NOT_ALLOWED",
                "Chỉ người lập thêm ảnh khi phiếu còn Mới, hoặc người được giao thêm tệp khi phiếu chưa đóng.");
        if (await db.ProjectComplaintFiles.CountAsync(x => x.ComplaintId == id, ct) >= MaxFilesPerComplaint)
            throw Error("COMPLAINT_FILE_LIMIT", $"Mỗi phiếu tối đa {MaxFilesPerComplaint} tệp.");
        BusinessDocumentUploadResponse stored;
        try { stored = await storage.StoreAsync(file, Area, ct); }
        catch (BusinessDocumentStorageException exception) { throw Error("COMPLAINT_FILE_INVALID", exception.Message); }
        try
        {
            // Photos and confirmations also go to the project folder 08_BanGiao_BaoHanh through the durable document queue.
            var customerId = await db.OperationalProjects.AsNoTracking()
                .Where(x => x.Id == entity.OperationalProjectId).Select(x => x.CustomerId).SingleAsync(ct);
            await projectDocuments.StageExistingManagedFileAsync(entity.OperationalProjectId,
                ProjectDocumentCategory.Handover, ProjectDocumentSourceModule.Complaint, nameof(ProjectComplaint),
                DocumentSlot, entity.Id, stored.Path, stored.OriginalFileName, customerId, null, userId, ct);
            db.ProjectComplaintFiles.Add(new ProjectComplaintFile
            {
                ComplaintId = id,
                Kind = fileKind,
                Path = stored.Path,
                OriginalFileName = stored.OriginalFileName,
                ContentType = string.IsNullOrWhiteSpace(stored.ContentType) ? "application/octet-stream" : stored.ContentType,
                FileSize = stored.FileSize,
                UploadedByUserId = userId,
            });
            RecordOnBehalf(entity, standIn, ApprovalDelegationActions.Upload);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            storage.Delete(stored.Path, Area);
            throw;
        }
        return await GetAsync(userId, id, ct);
    }

    public async Task<ManagedDocumentContent?> DownloadFileAsync(int id, int fileId, int userId, CancellationToken ct)
    {
        if (await GetAsync(userId, id, ct) is null) return null;
        var file = await db.ProjectComplaintFiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == fileId && x.ComplaintId == id, ct);
        var content = file is null ? null : storage.GetContent(Area, Path.GetFileName(file.Path));
        return content is null ? null : content with { OriginalFileName = file!.OriginalFileName };
    }

    public async Task<ComplaintResponse?> AssignAsync(int id, ComplaintAssignRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(userId, id, ct);
        if (entity is null) return null;
        if (entity.Status == ComplaintStatus.Closed)
            throw Error("COMPLAINT_CLOSED", "Phiếu đã đóng. Người được giao mở lại phiếu trước khi giao người khác.");
        // The author can never be picked, so a list holding only the author counts as empty.
        var handlers = (await HandlersAsync(ct)).Where(x => x.UserId != entity.CreatedByUserId).ToList();
        if (handlers.Count == 0)
            throw Error("COMPLAINT_NO_HANDLER",
                "Chưa có ai giữ quyền \"Xử lý phiếu khiếu nại\" ngoài người lập phiếu. Quản trị viên cấp quyền này cho một vai trò rồi giao lại.");
        if (request.AssigneeUserId == entity.CreatedByUserId)
            throw Error("COMPLAINT_ASSIGNEE_IS_AUTHOR", "Người lập phiếu không được chọn làm người xử lý. Chọn người khác.");
        if (handlers.All(x => x.UserId != request.AssigneeUserId))
            throw Error("COMPLAINT_ASSIGNEE_NOT_HANDLER", "Chỉ chọn được người đang giữ quyền xử lý phiếu khiếu nại.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var from = entity.Status;
        entity.AssigneeUserId = request.AssigneeUserId;
        entity.Status = from == ComplaintStatus.New ? ComplaintStatus.Assigned : from;
        Touch(entity, from, userId, null);
        Notify(entity, request.AssigneeUserId, "complaint.notice.assigned");
        await workTasks.ChangeGiverAsync(entity.Id, ComplaintTaskStep.FixPlan, request.AssigneeUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ComplaintResponse?> RecordResolutionAsync(int id, ComplaintResolutionRequest request, int userId, CancellationToken ct)
    {
        var handled = await LoadHandledAsync(id, userId, ct);
        if (handled is null) return null;
        var (entity, standIn) = handled.Value;
        // A delegate acts for the handler, who stays the person behind the ticket and its tasks.
        var handlerId = entity.AssigneeUserId!.Value;
        if (entity.Status is not (ComplaintStatus.Assigned or ComplaintStatus.InProgress))
            throw Error("COMPLAINT_NOT_OPEN", "Chỉ ghi cách xử lý khi phiếu đã giao và chưa đóng.");
        if (!Enum.TryParse<ComplaintResolutionMode>(request.Mode, out var mode) || !Enum.IsDefined(mode))
            throw Error("COMPLAINT_MODE_INVALID", "Chọn Giải đáp bằng văn bản hoặc Lập phương án sửa.");
        if (request.Note.Trim().Length < MinNoteLength)
            throw Error("COMPLAINT_NOTE_SHORT", "Ghi cách xử lý ít nhất 3 ký tự, ví dụ: Đã hẹn khách ngày 20.");
        var fixAssigneeId = mode == ComplaintResolutionMode.FixPlan ? await ValidateFixTaskAsync(entity, request, handlerId, ct) : (int?)null;
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var from = entity.Status;
        entity.ResolutionMode = mode;
        entity.ResolutionNote = request.Note.Trim();
        entity.Status = ComplaintStatus.InProgress;
        // The note also goes into the history, so a later reopening clears the live fields without losing what was answered.
        Touch(entity, from, userId, entity.ResolutionNote);
        if (mode == ComplaintResolutionMode.WrittenReply)
            await workTasks.CancelOpenAsync(entity.Id, ComplaintTaskStep.FixPlan, ct);
        if (fixAssigneeId is { } assigneeId)
        {
            var alreadyHeld = await workTasks.IsOpenWithAsync(entity.Id, ComplaintTaskStep.FixPlan, assigneeId, ct);
            // The handler who hands the work out confirms it; handing it to oneself leaves nobody else to confirm.
            await workTasks.UpsertAsync(new ComplaintTaskPlan(entity, ComplaintTaskStep.FixPlan, assigneeId,
                assigneeId == handlerId ? null : handlerId, request.TaskDueOn!.Value,
                $"Sửa theo phương án của phiếu {Code(entity.Number)}", entity.ResolutionNote), userId, ct);
            if (assigneeId != userId && !alreadyHeld) Notify(entity, assigneeId, "complaint.notice.task");
        }
        RecordOnBehalf(entity, standIn, ApprovalDelegationActions.Resolve);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ComplaintResponse?> CloseAsync(int id, ComplaintCloseRequest request, int userId, CancellationToken ct)
    {
        var handled = await LoadHandledAsync(id, userId, ct);
        if (handled is null) return null;
        var (entity, standIn) = handled.Value;
        if (entity.Status != ComplaintStatus.InProgress)
            throw Error("COMPLAINT_NOT_IN_PROGRESS", "Ghi cách xử lý trước khi đóng phiếu.");
        var note = request.CustomerConfirmationNote?.Trim();
        var hasNote = !string.IsNullOrEmpty(note);
        // A reopened ticket needs a fresh confirmation, so files from before the reopening do not count.
        var reopenedAt = entity.Events.Where(x => x.FromStatus == ComplaintStatus.Closed).Select(x => x.CreatedAt).DefaultIfEmpty().Max();
        var hasFile = entity.Files.Any(x => x.Kind == ComplaintFileKind.CustomerConfirmation && x.CreatedAt > reopenedAt);
        if (!hasNote && !hasFile)
            throw Error("COMPLAINT_CONFIRMATION_MISSING",
                "Chưa có xác nhận của khách. Tải tệp xác nhận lên, hoặc ghi chú kèm ngày khách xác nhận.");
        var today = await DisplaySettings.TodayAsync(db, ct);
        if (hasNote && (request.CustomerConfirmedOn is null || request.CustomerConfirmedOn > today
                || request.CustomerConfirmedOn < entity.ReceivedOn))
            throw Error("COMPLAINT_CONFIRMED_DATE_INVALID", "Ghi ngày khách xác nhận, không ở tương lai và không trước ngày nhận khiếu nại.");
        if (request.IsJustified is null)
            throw Error("COMPLAINT_CONCLUSION_MISSING", "Chọn kết luận: khiếu nại hợp lý hay không hợp lý.");
        var needsImprovement = entity.Kind == ComplaintKind.Complaint && request.IsJustified == true
            && entity.Improvement?.DoneAt is null;
        // A reopened ticket keeps the due date its owner already set, unless a new one is given.
        var improvementDueOn = request.ImprovementDueOn ?? entity.Improvement?.DueOn;
        if (needsImprovement && (improvementDueOn is not { } improvementDue || improvementDue < entity.ReceivedOn))
            throw Error("COMPLAINT_IMPROVEMENT_DUE_INVALID",
                "Chọn hạn hoàn thành việc cải tiến, không trước ngày nhận khiếu nại.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var from = entity.Status;
        entity.CustomerConfirmationNote = hasNote ? note : null;
        entity.CustomerConfirmedOn = hasNote ? request.CustomerConfirmedOn : null;
        entity.IsJustified = request.IsJustified;
        entity.Status = ComplaintStatus.Closed;
        entity.ClosedAt = DateTime.UtcNow;
        Touch(entity, from, userId, entity.CustomerConfirmationNote);
        // After a reopening and a new handler, the improvement follows the handler of this closing, not their delegate.
        if (needsImprovement)
        {
            var improvement = entity.Improvement ??= new ProjectComplaintImprovement();
            improvement.OwnerUserId = entity.AssigneeUserId!.Value;
            improvement.DueOn = improvementDueOn;
            await UpsertImprovementTaskAsync(entity, improvement, userId, ct);
        }
        RecordOnBehalf(entity, standIn, ApprovalDelegationActions.Close);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ComplaintResponse?> ReopenAsync(int id, ComplaintReopenRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(userId, id, ct);
        if (entity is null) return null;
        // The assigned handler (or their delegate) reopens; so does whoever assigns, because a handler who left or lost
        // the right would leave the ticket stuck.
        var (canReopen, standIn) = await ReopenAccessAsync(entity, userId, ct);
        if (!canReopen)
            throw Error("COMPLAINT_NOT_HANDLER", "Chỉ người được giao xử lý hoặc người phân công mới mở lại được phiếu này.");
        if (entity.Status != ComplaintStatus.Closed)
            throw Error("COMPLAINT_NOT_CLOSED", "Chỉ mở lại được phiếu đã đóng.");
        if (request.Reason.Trim().Length < MinNoteLength)
            throw Error("COMPLAINT_REASON_SHORT", "Ghi lý do mở lại ít nhất 3 ký tự, ví dụ: Khách báo lại thấm.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var from = entity.Status;
        entity.Status = ComplaintStatus.Assigned;
        entity.ResolutionMode = null;
        entity.ResolutionNote = null;
        entity.CustomerConfirmationNote = null;
        entity.CustomerConfirmedOn = null;
        entity.IsJustified = null;
        entity.ClosedAt = null;
        // A new round: its own deadline, counted from today, and its own one reminder.
        entity.DueOn = await DeadlineAsync(entity.Kind, await DisplaySettings.TodayAsync(db, ct), ct);
        entity.OverdueReminderSentAt = null;
        // What the closed round recorded stays in the history events (resolution note, confirmation note); the reason joins them.
        Touch(entity, from, userId, request.Reason.Trim());
        RecordOnBehalf(entity, standIn, ApprovalDelegationActions.Reopen);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<ComplaintResponse?> SaveImprovementAsync(int id, ComplaintImprovementRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(userId, id, ct);
        if (entity is null) return null;
        var improvement = entity.Improvement
            ?? throw Error("COMPLAINT_NO_IMPROVEMENT", "Phiếu này chưa có công việc cải tiến. Chỉ khiếu nại hợp lý mới có.");
        if (improvement.OwnerUserId != userId || !await permissions.HasAsync(userId, HandlePermission, ct))
            throw Error("COMPLAINT_NOT_HANDLER", "Chỉ người được giao việc cải tiến mới ghi được nguyên nhân và cách phòng ngừa.");
        var cause = request.Cause?.Trim();
        var prevention = request.Prevention?.Trim();
        var effectiveness = request.EffectivenessNote?.Trim();
        if (request.DueOn is { } dueOn && (dueOn == default || dueOn < entity.ReceivedOn))
            throw Error("COMPLAINT_IMPROVEMENT_DUE_INVALID", "Hạn hoàn thành không được trước ngày nhận khiếu nại.");
        // Marking done is one way: saving a done task again keeps it done, and still needs all three texts.
        var done = request.Done || improvement.DoneAt is not null;
        if (done && (string.IsNullOrEmpty(cause) || string.IsNullOrEmpty(prevention) || string.IsNullOrEmpty(effectiveness)))
            throw Error("COMPLAINT_IMPROVEMENT_INCOMPLETE",
                "Ghi nguyên nhân, cách phòng ngừa và kết quả kiểm tra hiệu quả trước khi đánh dấu xong.");
        improvement.Cause = string.IsNullOrEmpty(cause) ? null : cause;
        improvement.Prevention = string.IsNullOrEmpty(prevention) ? null : prevention;
        improvement.DueOn = request.DueOn;
        improvement.EffectivenessNote = string.IsNullOrEmpty(effectiveness) ? null : effectiveness;
        if (done) improvement.DoneAt ??= DateTime.UtcNow;
        if (done) await workTasks.CompleteAsync(entity.Id, ComplaintTaskStep.Improvement, ct);
        else if (improvement.DueOn is not null) await UpsertImprovementTaskAsync(entity, improvement, userId, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<IReadOnlyList<ComplaintHandlerOption>?> TaskPeopleAsync(int id, int userId, CancellationToken ct)
    {
        var handled = await LoadHandledAsync(id, userId, ct);
        if (handled is null) return null;
        var (entity, _) = handled.Value;
        return await workTasks.PeopleAsync(entity.OperationalProjectId, entity.AssigneeUserId!.Value, ct);
    }
    /// <summary>A fix plan needs a person from the project team and a due date; returns who does the work.</summary>
    private async Task<int> ValidateFixTaskAsync(ProjectComplaint entity, ComplaintResolutionRequest request, int handlerId, CancellationToken ct)
    {
        if (request.TaskAssigneeUserId is not { } assigneeId || request.TaskDueOn is not { } dueOn)
            throw Error("COMPLAINT_FIX_TASK_MISSING", "Chọn người thực hiện phương án sửa và hạn hoàn thành.");
        if (dueOn < entity.ReceivedOn || dueOn < await DisplaySettings.TodayAsync(db, ct))
            throw Error("COMPLAINT_FIX_TASK_DUE_INVALID", "Hạn hoàn thành không được trước ngày nhận khiếu nại và không ở quá khứ.");
        if (!(await workTasks.PeopleAsync(entity.OperationalProjectId, handlerId, ct)).Any(x => x.UserId == assigneeId))
            throw Error("COMPLAINT_FIX_TASK_PERSON_INVALID", "Chọn người thực hiện trong đội dự án, hoặc chính người xử lý phiếu.");
        return assigneeId;
    }
    private Task UpsertImprovementTaskAsync(ProjectComplaint entity, ProjectComplaintImprovement improvement, int userId, CancellationToken ct) =>
        workTasks.UpsertAsync(new ComplaintTaskPlan(entity, ComplaintTaskStep.Improvement, improvement.OwnerUserId, null,
            improvement.DueOn!.Value, $"Cải tiến sau phiếu {Code(entity.Number)}",
            "Ghi nguyên nhân, cách phòng ngừa và kết quả kiểm tra hiệu quả ngay trong phiếu khiếu nại."), userId, ct);
    private IQueryable<ProjectComplaint> Query() => db.ProjectComplaints
        .Include(x => x.OperationalProject).ThenInclude(x => x.Customer)
        .Include(x => x.CreatedBy).Include(x => x.Assignee)
        .Include(x => x.Files).Include(x => x.Events).ThenInclude(x => x.Actor)
        .Include(x => x.Improvement).ThenInclude(x => x!.Owner)
        .AsSplitQuery();

    /// <summary>
    /// Own tickets, tickets given to the user or to a handler they stand in for, tickets of projects the user may
    /// see, or all with the view-all permission.
    /// </summary>
    public async Task<bool> CanViewAsync(int userId, int id, CancellationToken ct) =>
        await (await VisibleAsync(userId, ct)).AnyAsync(x => x.Id == id, ct);

    private async Task<IQueryable<ProjectComplaint>> VisibleAsync(int userId, CancellationToken ct)
    {
        var query = Query();
        if (await permissions.HasAsync(userId, ViewAllPermission, ct)) return query;
        var projectIds = await permissions.HasAsync(userId, ViewPermission, ct)
            ? (await access.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToList()
            : [];
        var handlerIds = (await StandInsAsync(userId, ct)).Select(x => x.DelegatorUserId).ToList();
        return query.Where(x => x.CreatedByUserId == userId || x.AssigneeUserId == userId
            || (x.AssigneeUserId != null && handlerIds.Contains(x.AssigneeUserId.Value))
            || projectIds.Contains(x.OperationalProjectId));
    }

    public async Task<bool> CanChangeAsync(int id, int userId, string operation, string? fileKind, CancellationToken ct)
    {
        var entity = await LoadAsync(userId, id, ct);
        if (entity is null) return false;
        switch (operation)
        {
            case "Handle":
                return (await HandlingAsync(entity, userId, ct)).Handles;
            case "Reopen":
                return (await ReopenAccessAsync(entity, userId, ct)).Allowed;
            case "Upload":
                return Enum.TryParse<ComplaintFileKind>(fileKind, out var kind) &&
                    Enum.IsDefined(kind) && (await UploadAccessAsync(entity, kind, userId, ct)).Allowed;
            default:
                return false;
        }
    }

    private async Task<(bool Allowed, ActiveApprovalDelegation? StandIn)> ReopenAccessAsync(
        ProjectComplaint entity, int userId, CancellationToken ct) =>
        await permissions.HasAsync(userId, AssignPermission, ct) ? (true, null) : await HandlingAsync(entity, userId, ct);

    private async Task<(bool Allowed, ActiveApprovalDelegation? StandIn)> UploadAccessAsync(
        ProjectComplaint entity, ComplaintFileKind kind, int userId, CancellationToken ct)
    {
        if (kind == ComplaintFileKind.Photo && entity.CreatedByUserId == userId && entity.Status == ComplaintStatus.New)
            return (true, null);
        var (handles, standIn) = await HandlingAsync(entity, userId, ct);
        return (handles && entity.Status != ComplaintStatus.Closed, standIn);
    }

    private async Task<ProjectComplaint?> LoadAsync(int userId, int id, CancellationToken ct) =>
        await (await VisibleAsync(userId, ct)).SingleOrDefaultAsync(x => x.Id == id, ct);

    /// <summary>The ticket, only for its handler or the handler's delegate; a stranger gets a refusal.</summary>
    private async Task<(ProjectComplaint Entity, ActiveApprovalDelegation? StandIn)?> LoadHandledAsync(int id, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(userId, id, ct);
        if (entity is null) return null;
        var (handles, standIn) = await HandlingAsync(entity, userId, ct);
        if (!handles)
            throw Error("COMPLAINT_NOT_HANDLER", "Chỉ người được giao xử lý phiếu này mới làm được thao tác này.");
        return (entity, standIn);
    }

    /// <summary>
    /// The delegations in force today through which the user handles other handlers' tickets (#748). Both people
    /// still need the handle permission, so losing it or the end of the dates ends the right at once.
    /// </summary>
    private async Task<List<ActiveApprovalDelegation>> StandInsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, HandlePermission, ct)) return [];
        var delegations = await ApprovalDelegationRules.ActiveForDelegateAsync(db, userId, await DisplaySettings.TodayAsync(db, ct), ct);
        var standIns = new List<ActiveApprovalDelegation>();
        foreach (var delegation in delegations.Where(x => x.Covers(PendingApprovalSources.Complaint)))
            if (await permissions.HasAsync(delegation.DelegatorUserId, HandlePermission, ct)) standIns.Add(delegation);
        return standIns;
    }

    /// <summary>
    /// Whether the user may take the handler's steps on this ticket, and through which delegation when they stand in.
    /// The author never handles their own ticket, not even as a delegate.
    /// </summary>
    private async Task<(bool Handles, ActiveApprovalDelegation? StandIn)> HandlingAsync(
        ProjectComplaint entity, int userId, CancellationToken ct)
    {
        if (entity.AssigneeUserId == userId) return (await permissions.HasAsync(userId, HandlePermission, ct), null);
        var standIn = (await StandInsAsync(userId, ct)).FirstOrDefault(x => x.DelegatorUserId == entity.AssigneeUserId);
        if (standIn is not null && entity.CreatedByUserId == userId)
            throw Error("COMPLAINT_DELEGATE_IS_AUTHOR",
                "Người lập phiếu không được xử lý thay phiếu của chính mình. Người được giao xử lý tiếp phiếu này.");
        return (standIn is not null, standIn);
    }

    /// <summary>Stores both people with the change the delegate made; the same save writes it.</summary>
    private void RecordOnBehalf(ProjectComplaint entity, ActiveApprovalDelegation? standIn, string action)
    {
        if (standIn is null) return;
        db.ApprovalDelegationUses.Add(new ApprovalDelegationUse
        {
            ApprovalDelegationId = standIn.Id,
            Source = PendingApprovalSources.Complaint,
            RecordId = entity.Id,
            Action = action,
            DecidedAt = DateTime.UtcNow,
            RecordCode = $"{entity.OperationalProject.Code}/{Code(entity.Number)}",
            RecordTitle = entity.Content.Length <= MaxUseTitleLength ? entity.Content : entity.Content[..MaxUseTitleLength],
            LinkUrl = LinkPath(entity.Id),
        });
    }

    /// <summary>The deadline of a round that starts on <paramref name="start"/>, or null when ADMIN set no days for the kind.</summary>
    private async Task<DateOnly?> DeadlineAsync(ComplaintKind kind, DateOnly start, CancellationToken ct)
    {
        var days = await SiteSettingsService.GetComplaintHandlingDaysAsync(db, kind, ct);
        return days == 0 ? null : start.AddDays(days);
    }

    private async Task<List<ComplaintHandlerOption>> HandlersAsync(CancellationToken ct)
    {
        var ids = (await permissions.ActiveHoldersAsync(db, HandlePermission, ct)).ToList();
        var people = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id))
            .OrderBy(x => x.FullName).ThenBy(x => x.PhoneNumber)
            .Select(x => new { x.Id, Name = x.FullName ?? x.PhoneNumber, x.PhoneNumber }).ToListAsync(ct);
        // Two people can share a name; the phone number tells them apart in the list.
        return people.Select(x => new ComplaintHandlerOption(
            x.Id, people.Count(other => other.Name == x.Name) > 1 ? $"{x.Name} · {x.PhoneNumber}" : x.Name)).ToList();
    }

    private sealed record Viewer(int UserId, bool CanAssign, bool CanHandle, IReadOnlySet<int> StandsInFor, DateOnly Today);

    private async Task<Viewer> ViewerAsync(int userId, CancellationToken ct) => new(
        userId,
        await permissions.HasAsync(userId, AssignPermission, ct),
        await permissions.HasAsync(userId, HandlePermission, ct),
        (await StandInsAsync(userId, ct)).Select(x => x.DelegatorUserId).ToHashSet(),
        await DisplaySettings.TodayAsync(db, ct));

    private async Task<int> NextNumberAsync(int projectId, CancellationToken ct) =>
        (await db.ProjectComplaints.Where(x => x.OperationalProjectId == projectId).MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;

    /// <summary>Two people filing at once pick the same next number; the unique index refuses one, which takes the next free number.</summary>
    private async Task SaveWithFreshNumberAsync(ProjectComplaint entity, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException) when (attempt < MaxNumberAttempts)
            {
                entity.Number = await NextNumberAsync(entity.OperationalProjectId, ct);
            }
        }
    }

    private void Touch(ProjectComplaint entity, ComplaintStatus from, int actorId, string? note)
    {
        entity.UpdatedAt = DateTime.UtcNow;
        entity.Events.Add(Event(from, entity.Status, actorId, note, entity.DueOn));
    }

    private static ProjectComplaintEvent Event(
        ComplaintStatus from, ComplaintStatus to, int actorId, string? note, DateOnly? dueOn) =>
        new() { FromStatus = from, ToStatus = to, ActorUserId = actorId, Note = note, DueOn = dueOn };

    private void Notify(ProjectComplaint entity, int recipientUserId, string titleKey) =>
        db.Notifications.Add(new Notification
        {
            UserId = recipientUserId,
            Module = Module,
            Title = titleKey,
            Body = Code(entity.Number),
            LinkUrl = LinkPath(entity.Id),
            RefEntityType = nameof(ProjectComplaint),
            RefEntityId = entity.Id,
        });

    private static ComplaintResponse Map(ProjectComplaint x, Viewer viewer, IReadOnlyList<ComplaintTaskResponse> tasks)
    {
        var isAssignee = viewer.CanHandle && x.AssigneeUserId == viewer.UserId;
        var isDelegate = x.AssigneeUserId is { } handlerId && viewer.StandsInFor.Contains(handlerId);
        var standsIn = isDelegate && x.CreatedByUserId != viewer.UserId;
        return new(
        x.Id, x.OperationalProjectId, $"{x.OperationalProject.Code}/{Code(x.Number)}", x.OperationalProject.Code,
        x.OperationalProject.Name, x.OperationalProject.Customer.Name, x.Kind.ToString(), x.Content, x.ReceivedOn, x.LateEntryDays ?? 0,
        x.Status.ToString(), x.CreatedByUserId, Name(x.CreatedBy), x.AssigneeUserId, x.Assignee is null ? null : Name(x.Assignee),
        x.ResolutionMode?.ToString(), x.ResolutionNote, x.CustomerConfirmationNote, x.CustomerConfirmedOn, x.IsJustified,
        Utc(x.ClosedAt), Utc(x.CreatedAt)!.Value, CrmConcurrency.Encode(x.RowVersion),
        viewer.CanAssign && x.Status != ComplaintStatus.Closed,
        isAssignee || standsIn,
        x.Files.OrderBy(f => f.Id).Select(f => new ComplaintFileResponse(f.Id, f.Kind.ToString(), f.OriginalFileName, f.FileSize, Utc(f.CreatedAt)!.Value)).ToList(),
        x.Events.OrderBy(e => e.Id).Select(e => new ComplaintEventResponse(
            e.FromStatus.ToString(), e.ToStatus.ToString(), e.ActorUserId, Name(e.Actor), e.Note, Utc(e.CreatedAt)!.Value, e.DueOn)).ToList(),
        x.Improvement is null ? null : new ComplaintImprovementResponse(
            x.Improvement.OwnerUserId, Name(x.Improvement.Owner), x.Improvement.Cause, x.Improvement.Prevention,
            x.Improvement.DueOn, x.Improvement.EffectivenessNote,
            Utc(x.Improvement.CreatedAt)!.Value, Utc(x.Improvement.DoneAt),
            viewer.CanHandle && x.Improvement.OwnerUserId == viewer.UserId),
        tasks,
        x.DueOn,
        x.Status != ComplaintStatus.Closed && x.DueOn < viewer.Today,
        standsIn && x.Assignee is not null ? Name(x.Assignee) : null,
        isDelegate && !standsIn && x.Assignee is not null ? Name(x.Assignee) : null,
        x.OperationalProject.Customer.ArchivedAt != null);
    }

    public static string Code(int number) => $"KN-{number:00}";
    public static string LinkPath(int id) => $"/admin/complaints?complaintId={id}";
    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber;
    private static DateTime? Utc(DateTime? value) => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null;
    private static ProjectComplaintException Error(string code, string message) => new(code, message);
}
