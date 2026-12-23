using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class ProjectMeetingException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Every method answers null when the Project (or the record) is not visible to the caller.</summary>
public interface IProjectMeetingService
{
    Task<ProjectMeetingListResponse?> ListAsync(int projectId, int callerUserId, CancellationToken ct = default);
    Task<ProjectMeetingResponse?> CreateAsync(int projectId, ProjectMeetingRequest request, int callerUserId, CancellationToken ct = default);
    Task<ProjectMeetingResponse?> UpdateAsync(int projectId, int minuteId, ProjectMeetingRequest request, int callerUserId, CancellationToken ct = default);
    /// <summary>Creates the task of a conclusion. A second call answers the task that already exists.</summary>
    Task<ProjectMeetingResponse?> CreateTaskAsync(int projectId, int minuteId, int conclusionId, ProjectMeetingTaskRequest request,
        int callerUserId, CancellationToken ct = default);
}

/// <summary>
/// Biên bản họp BB-13 and the work tasks (CV-01) made from its conclusions. The tasks of a Project sit in one
/// work package per department group, so the usual task rules (assignee in the package's group) still hold.
/// </summary>
public sealed class ProjectMeetingService(
    AppDbContext db,
    IPermissionService permissions,
    IProjectAccessService projectAccess,
    INotificationService notifications,
    IDepartmentWorkPackageService packages,
    ILogger<ProjectMeetingService> logger) : IProjectMeetingService
{
    public const string Module = "operations.meetings";
    public const string ManagePermission = Module + ".manage";
    public const string PackageName = "Công việc từ biên bản họp";
    private const string ProgressPermission = "work.packages.progress";
    private const string VerifyPermission = "work.packages.verify";
    private const int MaxTitle = 200;
    private const int MaxAttendees = 1000;
    private const int MaxContent = 4000;
    private const int MaxConclusion = 300;
    private const int MaxConclusions = 50;

    public async Task<ProjectMeetingListResponse?> ListAsync(int projectId, int callerUserId, CancellationToken ct = default)
    {
        var project = await FindVisibleAsync(projectId, callerUserId, ct);
        if (project is null) return null;
        var team = await TeamIdsAsync(db, project.Id, project.ProjectManagerUserId, ct);
        var canManage = !IsClosed(project.Status) && team.Contains(callerUserId) &&
            await permissions.HasAsync(callerUserId, ManagePermission, ct);
        // shortcut: every meeting of the Project is loaded; page the list once a Project holds years of minutes.
        var minutes = await LoadAsync(db.ProjectMeetingMinutes.Where(item => item.OperationalProjectId == projectId), ct);
        var (assignees, confirmers) = canManage
            ? await CandidatesAsync(team, ct)
            : (new List<MeetingPersonOption>(), new List<MeetingPersonOption>());
        return new ProjectMeetingListResponse(canManage, assignees, confirmers, minutes);
    }

    public async Task<ProjectMeetingResponse?> CreateAsync(
        int projectId, ProjectMeetingRequest request, int callerUserId, CancellationToken ct = default)
    {
        if (await FindWritableAsync(projectId, callerUserId, ct) is null) return null;
        var values = await ValidateAsync(request, ct);
        var now = DateTime.UtcNow;
        var minute = new ProjectMeetingMinute
        {
            OperationalProjectId = projectId,
            MeetingDate = values.MeetingDate,
            Title = values.Title,
            Attendees = values.Attendees,
            Content = values.Content,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
            Conclusions = values.Conclusions
                .Select((text, index) => new ProjectMeetingConclusion { SortOrder = index, Text = text }).ToList(),
        };
        db.ProjectMeetingMinutes.Add(minute);
        await db.SaveChangesAsync(ct);
        return await ResponseAsync(minute.Id, ct);
    }

    public async Task<ProjectMeetingResponse?> UpdateAsync(
        int projectId, int minuteId, ProjectMeetingRequest request, int callerUserId, CancellationToken ct = default)
    {
        if (await FindWritableAsync(projectId, callerUserId, ct) is null) return null;
        var minute = await db.ProjectMeetingMinutes.Include(item => item.Conclusions)
            .SingleOrDefaultAsync(item => item.Id == minuteId && item.OperationalProjectId == projectId, ct);
        if (minute is null) return null;
        var values = await ValidateAsync(request, ct);
        var before = Snapshot(minute);
        CrmConcurrency.Apply(db, minute, request.RowVersion);
        await ApplyConclusionsAsync(minute, request.Conclusions, values.Conclusions, ct);

        var now = DateTime.UtcNow;
        minute.MeetingDate = values.MeetingDate;
        minute.Title = values.Title;
        minute.Attendees = values.Attendees;
        minute.Content = values.Content;
        // Always touched, so a stale edit of the conclusions alone still conflicts on the row version.
        minute.UpdatedAt = now;
        minute.UpdatedByUserId = callerUserId;
        db.ProjectMeetingMinuteHistory.Add(new ProjectMeetingMinuteHistory
        {
            MinuteId = minute.Id,
            SnapshotJson = JsonSerializer.Serialize(before),
            ChangedAt = now,
            ChangedByUserId = callerUserId,
        });
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await ResponseAsync(minute.Id, ct);
    }

    public async Task<ProjectMeetingResponse?> CreateTaskAsync(
        int projectId, int minuteId, int conclusionId, ProjectMeetingTaskRequest request, int callerUserId,
        CancellationToken ct = default)
    {
        var project = await FindWritableAsync(projectId, callerUserId, ct);
        if (project is null) return null;
        var minute = await db.ProjectMeetingMinutes.Include(item => item.Conclusions)
            .SingleOrDefaultAsync(item => item.Id == minuteId && item.OperationalProjectId == projectId, ct);
        var conclusion = minute?.Conclusions.SingleOrDefault(item => item.Id == conclusionId);
        if (minute is null || conclusion is null) return null;
        if (await HasTaskAsync(conclusionId, ct)) return await ResponseAsync(minuteId, ct);

        var today = await DisplaySettings.TodayAsync(db, ct);
        if (request.DueOn is not { } dueOn || dueOn < today)
            throw Invalid("MEETING_DUE_INVALID", "Hạn hoàn thành là bắt buộc và không được trước hôm nay.");
        if (request.AssigneeUserId == request.ConfirmerUserId)
            throw Invalid("MEETING_SAME_PERSON", "Người xác nhận phải khác người nhận việc.");
        var team = await TeamIdsAsync(db, project.Id, project.ProjectManagerUserId, ct);
        var (assignees, confirmers) = await CandidatesAsync(team, ct);
        if (assignees.All(person => person.Id != request.AssigneeUserId))
            throw Invalid("MEETING_ASSIGNEE_INVALID",
                "Người nhận việc phải thuộc đội ngũ Dự án, có nhóm phòng ban và có quyền cập nhật công việc.");
        if (confirmers.All(person => person.Id != request.ConfirmerUserId))
            throw Invalid("MEETING_CONFIRMER_INVALID",
                "Người xác nhận phải thuộc đội ngũ Dự án và có quyền xác nhận công việc.");

        var groupId = await db.Users.AsNoTracking().Where(user => user.Id == request.AssigneeUserId)
            .Select(user => user.DepartmentRoleGroupId!.Value).SingleAsync(ct);
        var now = DateTime.UtcNow;
        // The Project PM assigns in the package, so later tasks stay editable by one known person.
        var package = await FindOrAddPackageAsync(
            projectId, groupId, project.ProjectManagerUserId ?? callerUserId, callerUserId, now, ct);
        var newPackage = db.Entry(package).State == EntityState.Added;
        var order = newPackage ? 1 : await NextOrderAsync(package.Id, ct);
        var task = new DepartmentWorkTask
        {
            WorkPackage = package,
            WbsCode = $"BB-{order:00}",
            Title = conclusion.Text,
            DepartmentRoleGroupId = groupId,
            ProjectScheduleNodeId = request.ProjectScheduleNodeId,
            AssigneeUserId = request.AssigneeUserId,
            ApproverUserId = request.ConfirmerUserId,
            SourceMeetingConclusionId = conclusion.Id,
            PlannedStart = AsUtcDate(today),
            PlannedEnd = AsUtcDate(dueOn),
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        package.UpdatedAt = now;
        package.UpdatedByUserId = callerUserId;
        // A stale edit of the minutes must not change the conclusion this task was just made from.
        minute.UpdatedAt = now;
        minute.UpdatedByUserId = callerUserId;
        ProjectScheduleOverrun? overrun;
        try
        {
            await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
            // Same frame rule as the task forms; its schedule lock needs the transaction.
            var frame = await ProjectScheduleFrame.EvaluateAsync(db, projectId, TaskPrioritySources.WorkTask, null,
                new FrameInput(request.ProjectScheduleNodeId, today, dueOn, Reason: request.ScheduleOverrunReason),
                FrameRefused, ct);
            db.DepartmentWorkTasks.Add(task);
            await db.SaveChangesAsync(ct);
            overrun = await ProjectScheduleFrame.RecordAsync(
                db, frame, projectId, TaskPrioritySources.WorkTask, task.Id, callerUserId, ct);
            if (overrun is not null) await db.SaveChangesAsync(ct);
            // The history rows need the new ids, so they follow the first save in the same transaction.
            await packages.RecordCreationAsync(package.Id, newPackage, task.Id, callerUserId, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException || SequentialCodes.IsUniqueViolation(error))
        {
            logger.LogWarning(error, "Task of conclusion {ConclusionId} of minutes {MinuteId} hit a concurrent change.",
                conclusionId, minuteId);
            db.ChangeTracker.Clear();
            // A resend that ran at the same time created it first.
            if (await HasTaskAsync(conclusionId, ct)) return await ResponseAsync(minuteId, ct);
            throw Invalid("MEETING_CHANGED", "Biên bản vừa được người khác cập nhật. Tải lại rồi thử lại.");
        }
        await NotifyAssigneeAsync(task, package.Name);
        await ProjectScheduleFrame.NotifyAsync(
            db, notifications, logger, overrun, task.Title, package.LeadUserId, callerUserId, ct);
        return await ResponseAsync(minuteId, ct);
    }

    private static ProjectMeetingException FrameRefused(FrameRefusal refusal, FrameWindow? frame) => Invalid(
        "MEETING_SCHEDULE_ITEM_INVALID", refusal switch
        {
            FrameRefusal.NodeRequired => "Cần chọn mốc WBS trong tiến độ tổng thể đã phát hành.",
            FrameRefusal.NoPublishedSchedule => "Dự án chưa có tiến độ tổng thể đã phát hành.",
            FrameRefusal.NodeNotPublished => "Mốc WBS không còn trong tiến độ tổng thể hiện hành. Chọn lại mốc.",
            _ => $"Mốc WBS {frame!.WbsCode} bắt đầu ngày {frame.ItemStart:dd/MM/yyyy}; chưa giao việc trước ngày này được.",
        });

    /// <summary>The people who may be picked to confirm a task made from the minutes of the Project.</summary>
    internal static async Task<List<MeetingPersonOption>> ConfirmersAsync(
        AppDbContext db, IPermissionService permissions, int projectId, CancellationToken ct)
    {
        var manager = await db.OperationalProjects.AsNoTracking().Where(project => project.Id == projectId)
            .Select(project => project.ProjectManagerUserId).SingleOrDefaultAsync(ct);
        var people = await PeopleAsync(db, await TeamIdsAsync(db, projectId, manager, ct), ct);
        var verifiers = await permissions.FilterByRolePermissionAsync(
            people.Select(person => person.Id).ToList(), VerifyPermission, ct);
        return people.Where(person => verifiers.Contains(person.Id)).ToList();
    }

    /// <summary>Active team members of the Project and its PM.</summary>
    internal static async Task<HashSet<int>> TeamIdsAsync(AppDbContext db, int projectId, int? managerUserId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var ids = (await db.OperationalProjectMembers.AsNoTracking()
            .Where(member => member.OperationalProjectId == projectId && member.DesignProjectId == null &&
                member.StartedAt <= now && (member.EndedAt == null || member.EndedAt > now))
            .Select(member => member.UserId).ToListAsync(ct)).ToHashSet();
        if (managerUserId is { } manager) ids.Add(manager);
        return ids;
    }

    private sealed record ProjectHead(int Id, int? ProjectManagerUserId, OperationalProjectStatus Status);

    private async Task<ProjectHead?> FindVisibleAsync(int projectId, int callerUserId, CancellationToken ct) =>
        await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct)
            ? await db.OperationalProjects.AsNoTracking().Where(project => project.Id == projectId)
                .Select(project => new ProjectHead(project.Id, project.ProjectManagerUserId, project.Status))
                .SingleOrDefaultAsync(ct)
            : null;

    /// <summary>Writing needs the permission (checked by the route) and a place on the Project team.</summary>
    private async Task<ProjectHead?> FindWritableAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        var project = await FindVisibleAsync(projectId, callerUserId, ct);
        if (project is null) return null;
        var team = await TeamIdsAsync(db, project.Id, project.ProjectManagerUserId, ct);
        if (!team.Contains(callerUserId))
            throw Invalid("MEETING_NOT_ON_TEAM",
                "Chỉ PM và thành viên đội ngũ Dự án được ghi biên bản và giao việc. Nhờ PM thêm bạn vào đội ngũ.");
        if (IsClosed(project.Status))
            throw Invalid("MEETING_PROJECT_CLOSED", "Dự án đã hoàn thành hoặc đã hủy nên biên bản chỉ còn để xem.");
        return project;
    }

    private static bool IsClosed(OperationalProjectStatus status) =>
        status is OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled;

    private async Task<(List<MeetingPersonOption> Assignees, List<MeetingPersonOption> Confirmers)> CandidatesAsync(
        IReadOnlyCollection<int> team, CancellationToken ct)
    {
        var people = await PeopleAsync(db, team, ct);
        var ids = people.Select(person => person.Id).ToList();
        var workers = await permissions.FilterByRolePermissionAsync(ids, ProgressPermission, ct);
        var verifiers = await permissions.FilterByRolePermissionAsync(ids, VerifyPermission, ct);
        return (
            people.Where(person => person.DepartmentId != null && workers.Contains(person.Id)).ToList(),
            people.Where(person => verifiers.Contains(person.Id)).ToList());
    }

    private static Task<List<MeetingPersonOption>> PeopleAsync(AppDbContext db, IReadOnlyCollection<int> ids, CancellationToken ct) =>
        db.Users.AsNoTracking().Where(user => ids.Contains(user.Id) && user.IsActive)
            .OrderBy(user => user.FullName ?? user.PhoneNumber)
            .Select(user => new MeetingPersonOption(
                user.Id, user.FullName ?? user.PhoneNumber,
                user.RoleEntity == null ? null : user.RoleEntity.LabelKey,
                user.RoleEntity == null ? null : user.RoleEntity.Name,
                user.DepartmentRoleGroupId,
                user.Department == null ? null : user.Department.LabelKey,
                user.Email))
            .ToListAsync(ct);

    private sealed record MinuteValues(DateOnly MeetingDate, string Title, string? Attendees, string? Content, List<string> Conclusions);

    private async Task<MinuteValues> ValidateAsync(ProjectMeetingRequest request, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        if (request.MeetingDate is not { } date || date > today)
            throw Invalid("MEETING_DATE_INVALID", "Ngày họp là bắt buộc và không được sau hôm nay.");
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length is 0 or > MaxTitle)
            throw Invalid("MEETING_TITLE_INVALID", $"Tiêu đề biên bản là bắt buộc, tối đa {MaxTitle} ký tự.");
        var attendees = Optional(request.Attendees, MaxAttendees, "MEETING_ATTENDEES_TOO_LONG", "Người tham dự");
        var content = Optional(request.Content, MaxContent, "MEETING_CONTENT_TOO_LONG", "Nội dung họp");
        if (request.Conclusions.Count > MaxConclusions)
            throw Invalid("MEETING_TOO_MANY_CONCLUSIONS", $"Một biên bản có tối đa {MaxConclusions} kết luận.");
        var conclusions = request.Conclusions.Select(item => item.Text?.Trim() ?? string.Empty).ToList();
        if (conclusions.Any(text => text.Length is 0 or > MaxConclusion))
            throw Invalid("MEETING_CONCLUSION_INVALID", $"Mỗi kết luận phải có nội dung, tối đa {MaxConclusion} ký tự.");
        return new MinuteValues(date, title, attendees, content, conclusions);
    }

    private static string? Optional(string? value, int max, string code, string field)
    {
        var text = value?.Trim();
        if (text?.Length > max) throw Invalid(code, $"{field} tối đa {max:#,##0} ký tự.");
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>A conclusion that already has a task stays as it is, so the record of why the task exists stays true.</summary>
    private async Task ApplyConclusionsAsync(ProjectMeetingMinute minute,
        IReadOnlyList<ProjectMeetingConclusionRequest> requested, IReadOnlyList<string> texts, CancellationToken ct)
    {
        var existing = minute.Conclusions.ToDictionary(item => item.Id);
        var keptIds = requested.Where(item => item.Id.HasValue).Select(item => item.Id!.Value).ToList();
        if (keptIds.Count != keptIds.Distinct().Count() || keptIds.Any(id => !existing.ContainsKey(id)))
            throw Invalid("MEETING_CHANGED", "Biên bản vừa được người khác cập nhật. Tải lại rồi thử lại.");
        var ids = existing.Keys.ToList();
        var locked = (await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.SourceMeetingConclusionId != null && ids.Contains(task.SourceMeetingConclusionId.Value))
            .Select(task => task.SourceMeetingConclusionId!.Value).ToListAsync(ct)).ToHashSet();
        var removed = existing.Values.Where(item => !keptIds.Contains(item.Id)).ToList();
        var rewritten = requested.Select((item, index) => (item.Id, Text: texts[index]))
            .Any(item => item.Id is { } id && locked.Contains(id) && existing[id].Text != item.Text);
        if (rewritten || removed.Any(item => locked.Contains(item.Id)))
            throw Invalid("MEETING_CONCLUSION_LOCKED",
                "Kết luận đã giao việc nên không sửa hoặc xóa được. Ghi thay đổi thành một kết luận mới.");

        db.ProjectMeetingConclusions.RemoveRange(removed);
        for (var index = 0; index < requested.Count; index++)
        {
            if (requested[index].Id is { } id)
            {
                existing[id].Text = texts[index];
                existing[id].SortOrder = index;
            }
            else
            {
                minute.Conclusions.Add(new ProjectMeetingConclusion { SortOrder = index, Text = texts[index] });
            }
        }
    }

    private static ProjectMeetingSnapshot Snapshot(ProjectMeetingMinute minute) => new(
        minute.MeetingDate, minute.Title, minute.Attendees, minute.Content,
        minute.Conclusions.OrderBy(item => item.SortOrder).Select(item => item.Text).ToList());

    private Task<bool> HasTaskAsync(int conclusionId, CancellationToken ct) =>
        db.DepartmentWorkTasks.AsNoTracking().AnyAsync(task => task.SourceMeetingConclusionId == conclusionId, ct);

    private async Task<DepartmentWorkPackage> FindOrAddPackageAsync(
        int projectId, int groupId, int leadUserId, int callerUserId, DateTime now, CancellationToken ct)
    {
        var package = await db.DepartmentWorkPackages.FirstOrDefaultAsync(item =>
            item.OperationalProjectId == projectId && item.Kind == WorkPackageKind.Project &&
            item.Purpose == WorkPackagePurpose.General && item.Name == PackageName &&
            item.DepartmentRoleGroupId == groupId && item.Status == WorkPackageStatus.Active, ct);
        if (package is not null) return package;
        package = new DepartmentWorkPackage
        {
            Code = $"WP-{now:yyyy}-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.General,
            Name = PackageName,
            OperationalProjectId = projectId,
            DepartmentRoleGroupId = groupId,
            ParticipantGroups = [new DepartmentWorkPackageParticipantGroup { RoleGroupId = groupId }],
            LeadUserId = leadUserId,
            // Progress and verification only work in an Active package.
            Status = WorkPackageStatus.Active,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        db.DepartmentWorkPackages.Add(package);
        return package;
    }

    /// <summary>One above the highest number in the package, so a purged task never frees a code to reuse.</summary>
    private async Task<int> NextOrderAsync(int packageId, CancellationToken ct)
    {
        var codes = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.WorkPackageId == packageId && task.WbsCode.StartsWith("BB-"))
            .Select(task => task.WbsCode).ToListAsync(ct);
        return codes.Select(code => int.TryParse(code.AsSpan(3), out var number) ? number : 0).DefaultIfEmpty().Max() + 1;
    }

    private async Task NotifyAssigneeAsync(DepartmentWorkTask task, string packageName)
    {
        try
        {
            await notifications.NotifyFromTemplateAsync(task.AssigneeUserId, "work-task.assigned",
                new Dictionary<string, string> { ["taskTitle"] = task.Title, ["packageName"] = packageName },
                "DepartmentWorkTask", task.Id, $"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}");
        }
        catch (Exception error)
        {
            logger.LogError(error, "Task {TaskId} from a meeting was saved but the assignee was not notified.", task.Id);
        }
    }

    private async Task<ProjectMeetingResponse> ResponseAsync(int minuteId, CancellationToken ct) =>
        (await LoadAsync(db.ProjectMeetingMinutes.Where(item => item.Id == minuteId), ct)).Single();

    private async Task<List<ProjectMeetingResponse>> LoadAsync(IQueryable<ProjectMeetingMinute> query, CancellationToken ct)
    {
        var minutes = await query.AsNoTracking().AsSplitQuery()
            .Include(item => item.CreatedByUser)
            .Include(item => item.Conclusions)
            .Include(item => item.History).ThenInclude(entry => entry.ChangedByUser)
            .OrderByDescending(item => item.MeetingDate).ThenByDescending(item => item.Id)
            .ToListAsync(ct);
        var conclusionIds = minutes.SelectMany(item => item.Conclusions).Select(item => item.Id).ToList();
        var tasks = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.SourceMeetingConclusionId != null && conclusionIds.Contains(task.SourceMeetingConclusionId.Value))
            .Select(task => new
            {
                ConclusionId = task.SourceMeetingConclusionId!.Value,
                task.Id,
                task.WorkPackageId,
                Assignee = task.AssigneeUser.FullName ?? task.AssigneeUser.PhoneNumber,
                Confirmer = task.ApproverUser != null ? task.ApproverUser.FullName ?? task.ApproverUser.PhoneNumber : null,
                task.PlannedEnd,
                task.Status,
                task.ProgressPercent,
            }).ToDictionaryAsync(task => task.ConclusionId, ct);

        return minutes.Select(minute => new ProjectMeetingResponse(
            minute.Id, minute.MeetingDate, minute.Title, minute.Attendees, minute.Content,
            CrmConcurrency.Encode(minute.RowVersion),
            minute.CreatedByUser.FullName ?? minute.CreatedByUser.PhoneNumber, minute.CreatedAt, minute.UpdatedAt,
            minute.Conclusions.OrderBy(item => item.SortOrder).Select(item => new ProjectMeetingConclusionResponse(
                item.Id, item.Text,
                tasks.TryGetValue(item.Id, out var task)
                    ? new ProjectMeetingTaskResponse(task.Id, task.WorkPackageId, task.Assignee, task.Confirmer,
                        DateOnly.FromDateTime(task.PlannedEnd), task.Status.ToString(), task.ProgressPercent)
                    : null)).ToList(),
            minute.History.OrderByDescending(entry => entry.Id).Select(entry => new ProjectMeetingHistoryResponse(
                entry.ChangedByUser.FullName ?? entry.ChangedByUser.PhoneNumber, entry.ChangedAt,
                JsonSerializer.Deserialize<ProjectMeetingSnapshot>(entry.SnapshotJson)!)).ToList())).ToList();
    }

    private static DateTime AsUtcDate(DateOnly date) => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private static ProjectMeetingException Invalid(string code, string message) => new(code, message);
}
