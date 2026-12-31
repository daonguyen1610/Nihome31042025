using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>A design task the Thiết kế department head has to hand to a designer.</summary>
public sealed record PermitDesignQueueItem(int TaskId, int WorkPackageId, int OperationalProjectId, string ProjectCode,
    string ProjectName, string Title, string? Request, DateTime DueDate, string RowVersion);

public interface IPermitDesignTaskService
{
    /// <summary>
    /// Adds the design task for an authority request to the context. The caller saves it with the
    /// permit status change, so a failure leaves the status unchanged.
    /// </summary>
    Task<DepartmentWorkTask> AddAsync(
        PermitChecklistItem permit, string agencyRequest, DateTime deadline, int? designerUserId, int callerUserId, CancellationToken ct);

    /// <summary>Tells the person who now holds the task, once it is saved.</summary>
    Task NotifyAsync(DepartmentWorkTask task, CancellationToken ct);

    Task<IReadOnlyList<RfiResponderOption>> DesignTeamAsync(int permitId, CancellationToken ct);
    Task<IReadOnlyList<PermitDesignQueueItem>> ListQueueAsync(int userId, CancellationToken ct, ConstructionProjectPage? page = null);
    Task<bool> CanAssignAsync(int id, int userId, CancellationToken ct);
    Task AssignAsync(int taskId, int designerUserId, string? rowVersion, int userId, CancellationToken ct);
}

/// <summary>
/// QT-04 bước 4: when the authority asks for drawing changes, Pháp lý hands Thiết kế a task. The
/// permit owner verifies it is done; with no designer in the project team it waits in the Thiết kế
/// department head's queue, as an RFI does.
/// </summary>
public sealed class PermitDesignTaskService(
    AppDbContext db,
    INotificationService notifications,
    IProjectAccessService access,
    IProjectTeamService team,
    IPermissionService permissions,
    ILogger<PermitDesignTaskService> logger) : IPermitDesignTaskService
{
    public const string PackageName = "Sửa hồ sơ theo yêu cầu cơ quan nhà nước";

    public async Task<DepartmentWorkTask> AddAsync(
        PermitChecklistItem permit, string agencyRequest, DateTime deadline, int? designerUserId, int callerUserId, CancellationToken ct)
    {
        var today = DateTime.SpecifyKind(DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct)), DateTimeKind.Utc);
        var due = DateTime.SpecifyKind(deadline.Date, DateTimeKind.Utc);
        if (due < today) throw Error("Hạn sửa bản vẽ không được trước hôm nay.");
        var ownerId = (permit.WorkTaskId is int workTaskId
            ? await db.DepartmentWorkTasks.AsNoTracking().Where(x => x.Id == workTaskId).Select(x => (int?)x.AssigneeUserId).FirstOrDefaultAsync(ct)
            : null) ?? permit.OwnerUserId
            ?? throw Error("Chọn người phụ trách giấy phép trước. Người này xác nhận việc sửa bản vẽ đã xong.");
        var head = await RfiService.DesignHeadAsync(db, permissions, ct)
            ?? throw Error("Chưa xác định được người phân việc sửa bản vẽ duy nhất. Nhờ quản trị viên kiểm tra lại người được cấp quyền phân RFI.");
        var groupId = await db.RoleGroups.AsNoTracking().Where(x => x.Code == RoleGroupCodes.Design).Select(x => x.Id).SingleAsync(ct);
        var assigneeId = head.UserId;
        if (designerUserId is int designerId)
        {
            if (!(await AnswerersOfProjectAsync(permit.OperationalProjectId, ct)).Any(x => x.UserId == designerId))
                throw Error("Chọn người thiết kế đang có trong đội dự án, hoặc để trống để Trưởng bộ phận Thiết kế phân người.");
            assigneeId = designerId;
        }
        if (assigneeId == ownerId)
            throw Error(designerUserId is null
                ? "Người phụ trách giấy phép cũng là Trưởng bộ phận Thiết kế, nên không thể tự phân việc sửa bản vẽ cho mình. Chọn một người thiết kế trong đội dự án, hoặc đổi người phụ trách giấy phép."
                : "Người phụ trách giấy phép xác nhận việc sửa bản vẽ nên không thể là người thiết kế. Chọn người thiết kế khác.");

        var now = DateTime.UtcNow;
        var package = await db.DepartmentWorkPackages.FirstOrDefaultAsync(x =>
            x.OperationalProjectId == permit.OperationalProjectId && x.Kind == WorkPackageKind.Project &&
            x.Purpose == WorkPackagePurpose.General && x.DepartmentRoleGroupId == groupId && x.Name == PackageName &&
            x.Status == WorkPackageStatus.Active, ct);
        if (package is null)
        {
            package = new DepartmentWorkPackage
            {
                Code = await WorkPackageCode.NewAsync(db, ct),
                Kind = WorkPackageKind.Project,
                Purpose = WorkPackagePurpose.General,
                Name = PackageName,
                OperationalProjectId = permit.OperationalProjectId,
                DepartmentRoleGroupId = groupId,
                LeadUserId = head.UserId,
                // Progress and verification only work in an Active package.
                Status = WorkPackageStatus.Active,
                CreatedAt = now,
                CreatedByUserId = callerUserId,
                UpdatedAt = now,
                UpdatedByUserId = callerUserId,
            };
            db.DepartmentWorkPackages.Add(package);
        }
        var typeName = await db.MasterDataOptions.AsNoTracking()
            .Where(x => x.Category == "permit_type" && x.Code == permit.PermitTypeCode).Select(x => x.Name).FirstOrDefaultAsync(ct)
            ?? permit.PermitTypeCode;
        var order = package.Id == 0 ? 0 : await db.DepartmentWorkTasks.CountAsync(x => x.WorkPackageId == package.Id, ct);
        var task = new DepartmentWorkTask
        {
            WorkPackage = package,
            WbsCode = $"P-{order + 1:00}",
            Title = $"Sửa bản vẽ theo yêu cầu của cơ quan: {typeName}",
            Description = $"Cơ quan nhà nước yêu cầu: {agencyRequest}\nKhi lập Rev mới, chọn lý do \"cơ quan nhà nước yêu cầu\".",
            DepartmentRoleGroupId = groupId,
            AssigneeUserId = assigneeId,
            ApproverUserId = ownerId,
            SourcePermit = permit,
            AwaitingAssignment = designerUserId is null,
            PlannedStart = today,
            PlannedEnd = due,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        db.DepartmentWorkTasks.Add(task);
        return task;
    }

    public async Task NotifyAsync(DepartmentWorkTask task, CancellationToken ct)
    {
        try
        {
            await notifications.NotifyFromTemplateAsync(task.AssigneeUserId, "work-task.assigned",
                new Dictionary<string, string> { ["taskTitle"] = task.Title, ["packageName"] = PackageName },
                nameof(DepartmentWorkTask), task.Id, $"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Design task notification failed for user {UserId}", task.AssigneeUserId);
        }
    }

    public async Task<IReadOnlyList<RfiResponderOption>> DesignTeamAsync(int permitId, CancellationToken ct) =>
        await AnswerersOfProjectAsync(await db.PermitChecklistItems.AsNoTracking().Where(x => x.Id == permitId)
            .Select(x => x.OperationalProjectId).SingleOrDefaultAsync(ct), ct);

    public async Task<IReadOnlyList<PermitDesignQueueItem>> ListQueueAsync(int userId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        var query = db.DepartmentWorkTasks.AsNoTracking()
            .Where(x => x.AssigneeUserId == userId && x.AwaitingAssignment && x.SourcePermitId != null &&
                x.Status != WorkTaskStatus.Completed && x.Status != WorkTaskStatus.Verified && x.Status != WorkTaskStatus.Cancelled)
            .OrderBy(x => x.PlannedEnd).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.WorkPackageId,
                ProjectId = x.WorkPackage.OperationalProjectId!.Value,
                x.WorkPackage.OperationalProject!.Code,
                x.WorkPackage.OperationalProject.Name,
                x.Title,
                x.Description,
                x.PlannedEnd,
                x.RowVersion,
            });
        var items = page is null ? await query.ToListAsync(ct) : await page.ReadAsync(query, ct);
        return items.Select(x => new PermitDesignQueueItem(x.Id, x.WorkPackageId, x.ProjectId, x.Code, x.Name, x.Title, x.Description,
            DateTime.SpecifyKind(x.PlannedEnd, DateTimeKind.Utc), CrmConcurrency.Encode(x.RowVersion))).ToList();
    }

    public async Task<bool> CanAssignAsync(int id, int userId, CancellationToken ct) =>
        await db.DepartmentWorkTasks.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } task &&
        CanAssign(task, userId);

    private static bool CanAssign(DepartmentWorkTask task, int userId) =>
        task.AssigneeUserId == userId && task.AwaitingAssignment && task.SourcePermitId is not null;

    public async Task AssignAsync(int taskId, int designerUserId, string? rowVersion, int userId, CancellationToken ct)
    {
        var task = await db.DepartmentWorkTasks.Include(x => x.WorkPackage).SingleOrDefaultAsync(x => x.Id == taskId, ct)
            ?? throw Error("Không tìm thấy việc cần phân người.");
        if (!CanAssign(task, userId))
            throw Error("Việc này không nằm trong hàng chờ phân người của bạn.");
        CrmConcurrency.Apply(db, task, rowVersion);
        var projectId = task.WorkPackage.OperationalProjectId!.Value;
        var designer = await db.Users.AsNoTracking()
            .Where(x => x.Id == designerUserId && x.IsActive)
            .Select(x => new { x.Id, RoleCode = x.RoleEntity != null ? x.RoleEntity.Code : null })
            .SingleOrDefaultAsync(ct);
        if (designer is null || !await permissions.HasAsync(designer.Id, RfiService.AnswerPermission, ct))
            throw Error("Chọn một người được cấp quyền trả lời RFI.");
        if (designer.Id == task.ApproverUserId)
            throw Error("Người phụ trách giấy phép xác nhận việc này nên không thể là người thiết kế.");
        if (!await access.CanViewOperationalProjectAsync(designer.Id, projectId, ct))
            await team.AddMemberAsync(projectId, new UpsertOperationalProjectMemberRequest
            {
                UserId = designer.Id,
                Position = "Thiết kế (sửa theo yêu cầu cơ quan)",
                StartedAt = DateTime.UtcNow,
                Roles = [new ProjectMemberRoleRequest { RoleCode = RfiService.TeamRole(designer.RoleCode), Scope = nameof(ProjectRoleScope.Project) }],
            }, userId, ct, callerAuthorized: true);
        task.AssigneeUserId = designer.Id;
        task.AwaitingAssignment = false;
        task.UpdatedAt = DateTime.UtcNow;
        task.UpdatedByUserId = userId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyAsync(task, ct);
    }

    /// <summary>Active project members who may answer RFIs and drawing fixes, one entry per person.</summary>
    private async Task<IReadOnlyList<RfiResponderOption>> AnswerersOfProjectAsync(int projectId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.DesignProjectId == null && x.StartedAt <= now &&
                (x.EndedAt == null || x.EndedAt > now) && x.User.IsActive)
            .Select(x => new RfiResponderOption(x.UserId, x.User.FullName ?? x.User.PhoneNumber ?? "", x.Position))
            .ToListAsync(ct);
        var answerers = await permissions.FilterByRolePermissionAsync(
            members.Select(x => x.UserId).Distinct().ToList(), RfiService.AnswerPermission, ct);
        return members.Where(x => answerers.Contains(x.UserId))
            .GroupBy(x => x.UserId).Select(group => group.First()).OrderBy(x => x.Name).ToList();
    }

    private static PermitChecklistOperationException Error(string message) => new(message);
}
