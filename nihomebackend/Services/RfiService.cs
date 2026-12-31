using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Yêu cầu cung cấp thông tin (RFI, NICON PH-08, register TC-M16). BCH raises an RFI and names
/// the project member who answers; the requester closes it or asks again. Each step notifies
/// the other side.
/// </summary>
public interface IRfiService
{
    Task<IReadOnlyList<RfiResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null);
    Task<RfiResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<RfiRespondersResponse> GetRespondersAsync(int projectId, CancellationToken ct);
    /// <summary>The design department head's queue: RFIs sent to Thiết kế without a named person.</summary>
    Task<IReadOnlyList<RfiQueueItem>> ListQueueAsync(int userId, CancellationToken ct, ConstructionProjectPage? page = null);
    /// <summary>Active members of the design department the head can assign.</summary>
    Task<IReadOnlyList<RfiResponderOption>> GetDesignersAsync(CancellationToken ct);
    Task<bool> CanAssignAsync(int id, int userId, CancellationToken ct);
    Task<bool> CanAnswerAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<RfiResponse?> AssignAsync(int id, RfiAssignRequest request, int userId, CancellationToken ct);
    Task<RfiResponse> CreateAsync(int projectId, RfiCreateRequest request, int userId, CancellationToken ct);
    Task<RfiResponse?> AnswerAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct);
    Task<RfiResponse?> FollowUpAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct);
    Task<RfiResponse?> CloseAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct);
}

public sealed class RfiService(
    AppDbContext db,
    INotificationService notifications,
    IProjectAccessService access,
    IProjectTeamService team,
    IPermissionService permissions,
    ILogger<RfiService> logger) : IRfiService
{
    /// <summary>Receives the RFI queue and hands each RFI to a designer. Exactly one active holder is the queue owner.</summary>
    public const string AssignPermission = "construction.rfis.assign";
    /// <summary>Can be handed an RFI, or a drawing fix asked by an authority, to answer.</summary>
    public const string AnswerPermission = "construction.rfis.answer";

    public const string AssignedTemplate = "construction.rfi.assigned";
    public const string AnsweredTemplate = "construction.rfi.answered";
    public const string QueuedTemplate = "construction.rfi.queued";

    public async Task<IReadOnlyList<RfiResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        var query = Query().AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            ;
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        var ordered = query.OrderByDescending(x => x.Number);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        return items.Select(x => Map(x, today)).ToList();
    }

    public async Task<RfiResponse?> GetAsync(int projectId, int id, CancellationToken ct)
    {
        var entity = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        return Map(entity, DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct)));
    }

    /// <summary>
    /// Who may answer: the active members of the project and its PM (Góp ý v2 §7 câu 3: "đã có
    /// trong đội dự án thì giao thẳng"), plus the design department head for the queue.
    /// </summary>
    public async Task<RfiRespondersResponse> GetRespondersAsync(int projectId, CancellationToken ct) =>
        new(await MembersAsync(projectId, ct), await DesignHeadAsync(db, permissions, ct));

    private async Task<List<RfiResponderOption>> MembersAsync(int projectId, CancellationToken ct)
    {
        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.EndedAt == null && x.User.IsActive)
            .Select(x => new RfiResponderOption(x.UserId, x.User.FullName ?? x.User.PhoneNumber ?? "", x.Position))
            .ToListAsync(ct);
        var pm = await db.OperationalProjects.AsNoTracking()
            .Where(x => x.Id == projectId && x.ProjectManager != null && x.ProjectManager.IsActive)
            .Select(x => new RfiResponderOption(x.ProjectManager!.Id, x.ProjectManager.FullName ?? x.ProjectManager.PhoneNumber ?? "", "PM"))
            .FirstOrDefaultAsync(ct);
        if (pm is not null) members.Add(pm);
        return members.GroupBy(x => x.UserId).Select(group => group.First()).OrderBy(x => x.Name).ToList();
    }

    public async Task<RfiResponse> CreateAsync(int projectId, RfiCreateRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        if (string.IsNullOrWhiteSpace(request.IssuingUnit) || string.IsNullOrWhiteSpace(request.WorkItem) ||
            string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.Question))
            throw Error("Nhập đơn vị phát hành, hạng mục, tiêu đề và nội dung cần làm rõ.");
        var assignee = request.AssignedToUserId;
        if (request.RouteToDesignHead)
        {
            assignee = (await DesignHeadAsync(db, permissions, ct))?.UserId
                ?? throw Error("Chưa có đúng một người được cấp quyền Phân người trả lời RFI. Chọn người thực hiện trong đội dự án.");
        }
        else
        {
            if (assignee == userId) throw Error("Chọn người khác để trả lời RFI.");
            if (!(await MembersAsync(projectId, ct)).Any(x => x.UserId == assignee))
                throw Error("Người thực hiện phải là thành viên đang tham gia dự án.");
        }
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        var requiredBy = DateTime.SpecifyKind(request.RequiredBy.Date, DateTimeKind.Utc);
        if (requiredBy < today) throw Error("Ngày cần thông tin không được trước hôm nay.");
        var number = (await db.Rfis.Where(x => x.OperationalProjectId == projectId).MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
        var entity = new Rfi
        {
            OperationalProjectId = projectId,
            Number = number,
            IssuingUnit = request.IssuingUnit.Trim(),
            IssuerReference = string.IsNullOrWhiteSpace(request.IssuerReference) ? null : request.IssuerReference.Trim(),
            WorkItem = request.WorkItem.Trim(),
            Subject = request.Subject.Trim(),
            RequiredBy = requiredBy,
            RequestedByUserId = userId,
            AssignedToUserId = assignee,
            AwaitingAssignment = request.RouteToDesignHead,
            Entries = [new() { Kind = RfiEntryKind.Question, Text = request.Question.Trim(), UserId = userId }],
        };
        db.Rfis.Add(entity);
        await db.SaveChangesAsync(ct);
        if (entity.AwaitingAssignment)
            await NotifyAsync(entity, QueuedTemplate, entity.AssignedToUserId, ct, "/admin/construction/rfis/queue");
        else
            await NotifyAsync(entity, AssignedTemplate, entity.AssignedToUserId, ct);
        return (await GetAsync(projectId, entity.Id, ct))!;
    }

    public async Task<RfiResponse?> AnswerAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (!await CanAnswerAsync(entity, userId, ct))
            throw Error("Chỉ người thực hiện hoặc người phân RFI được trả lời RFI này.");
        if (entity.AwaitingAssignment) throw Error("RFI đang chờ người có quyền Phân người trả lời RFI chọn người thực hiện.");
        if (entity.Status != RfiStatus.Open) throw Error("RFI không ở trạng thái chờ trả lời.");
        var now = DateTime.UtcNow;
        entity.Entries.Add(new() { Kind = RfiEntryKind.Answer, Text = RequireText(request.Text), UserId = userId, CreatedAt = now });
        entity.Status = RfiStatus.Answered;
        entity.AnsweredAt = now;
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyAsync(entity, AnsweredTemplate, entity.RequestedByUserId, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<RfiResponse?> FollowUpAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status != RfiStatus.Answered) throw Error("Chỉ hỏi lại được RFI đã có trả lời.");
        var now = DateTime.UtcNow;
        entity.Entries.Add(new() { Kind = RfiEntryKind.FollowUp, Text = RequireText(request.Text), UserId = userId, CreatedAt = now });
        entity.Status = RfiStatus.Open;
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyAsync(entity, AssignedTemplate, entity.AssignedToUserId, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<RfiResponse?> CloseAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status == RfiStatus.Closed) return await GetAsync(projectId, id, ct);
        if (entity.Status != RfiStatus.Answered) throw Error("Chỉ đóng được RFI đã có trả lời.");
        entity.Status = RfiStatus.Closed;
        entity.ClosedAt = DateTime.UtcNow;
        entity.UpdatedAt = entity.ClosedAt.Value;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<IReadOnlyList<RfiQueueItem>> ListQueueAsync(int userId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        var query = db.Rfis.AsNoTracking()
            .Where(x => x.AssignedToUserId == userId && x.AwaitingAssignment && x.Status == RfiStatus.Open)
            .OrderBy(x => x.RequiredBy).ThenBy(x => x.Id)
            .Select(x => new RfiQueueItem(x.Id, x.OperationalProjectId, x.OperationalProject.Code, x.OperationalProject.Name,
                "RFI-" + (x.Number < 10 ? "0" : "") + x.Number, x.WorkItem, x.Subject,
                DateTime.SpecifyKind(x.RequiredBy, DateTimeKind.Utc), x.RequestedBy.FullName ?? x.RequestedBy.PhoneNumber ?? "",
                DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc), Convert.ToBase64String(x.RowVersion)));
        return page is null ? await query.ToListAsync(ct) : await page.ReadAsync(query, ct);
    }

    public async Task<IReadOnlyList<RfiResponderOption>> GetDesignersAsync(CancellationToken ct)
    {
        var answererIds = await permissions.ActiveHoldersAsync(db, AnswerPermission, ct);
        return await db.Users.AsNoTracking()
            .Where(x => answererIds.Contains(x.Id))
            .OrderBy(x => x.FullName)
            .Select(x => new RfiResponderOption(x.Id, x.FullName ?? x.PhoneNumber ?? "", x.RoleEntity != null ? x.RoleEntity.Name : null))
            .ToListAsync(ct);
    }

    public async Task<bool> CanAnswerAsync(int projectId, int id, int userId, CancellationToken ct) =>
        await access.CanViewOperationalProjectAsync(userId, projectId, ct) &&
        await db.Rfis.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct) is { } entity &&
        await CanAnswerAsync(entity, userId, ct);

    private async Task<bool> CanAnswerAsync(Rfi entity, int userId, CancellationToken ct) =>
        entity.AssignedToUserId == userId || await permissions.HasAsync(userId, AssignPermission, ct);

    public async Task<bool> CanAssignAsync(int id, int userId, CancellationToken ct) =>
        await db.Rfis.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } entity && CanAssign(entity, userId);

    private static bool CanAssign(Rfi entity, int userId) =>
        entity.AssignedToUserId == userId && entity.AwaitingAssignment && entity.Status == RfiStatus.Open;

    /// <summary>
    /// The queue owner assigns a queued RFI to someone who may answer it. A person outside the project
    /// team is added to it first, so they can open and answer the RFI.
    /// </summary>
    public async Task<RfiResponse?> AssignAsync(int id, RfiAssignRequest request, int userId, CancellationToken ct)
    {
        var entity = await db.Rfis.Include(x => x.Entries).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;
        await EnsureOpenProjectAsync(entity.OperationalProjectId, ct);
        if (!CanAssign(entity, userId))
            throw Error("RFI không nằm trong hàng chờ phân người của bạn.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var designer = await db.Users.AsNoTracking()
            .Where(x => x.Id == request.UserId && x.IsActive)
            .Select(x => new { x.Id, RoleCode = x.RoleEntity != null ? x.RoleEntity.Code : null })
            .SingleOrDefaultAsync(ct);
        if (designer is null || !await permissions.HasAsync(designer.Id, AnswerPermission, ct))
            throw Error("Chọn một người được cấp quyền trả lời RFI.");
        if (!await access.CanViewOperationalProjectAsync(designer.Id, entity.OperationalProjectId, ct))
        {
            await team.AddMemberAsync(entity.OperationalProjectId, new UpsertOperationalProjectMemberRequest
            {
                UserId = designer.Id,
                Position = $"Thiết kế ({Code(entity.Number)})",
                StartedAt = DateTime.UtcNow,
                Roles = [new ProjectMemberRoleRequest { RoleCode = TeamRole(designer.RoleCode), Scope = nameof(ProjectRoleScope.Project) }],
            }, userId, ct, callerAuthorized: true);
        }
        entity.AssignedToUserId = designer.Id;
        entity.AwaitingAssignment = false;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyAsync(entity, AssignedTemplate, entity.AssignedToUserId, ct);
        return await GetAsync(entity.OperationalProjectId, id, ct);
    }

    /// <summary>
    /// The queue owner: the only active holder of <see cref="AssignPermission"/> (RFI queue, NICON N-05).
    /// System roles hold every permission, so they are left out; otherwise there would never be one owner.
    /// </summary>
    internal static async Task<RfiResponderOption?> DesignHeadAsync(AppDbContext db, IPermissionService permissions,
        CancellationToken ct)
    {
        var headIds = await permissions.ActiveHoldersAsync(db, AssignPermission, ct);
        var heads = await db.Users.AsNoTracking()
            .Where(x => headIds.Contains(x.Id) && (x.RoleEntity == null || !x.RoleEntity.IsSystem))
            .Select(x => new RfiResponderOption(x.Id, x.FullName ?? x.PhoneNumber ?? "", x.RoleEntity!.Name))
            .Take(2).ToListAsync(ct);
        return heads.Count == 1 ? heads[0] : null;
    }

    internal static string TeamRole(string? roleCode) => roleCode switch
    {
        "ARCHITECT" => nameof(ProjectTeamRoleCode.Architect),
        "STRUCT_ENGINEER" => nameof(ProjectTeamRoleCode.StructuralEngineer),
        "MEP_ENGINEER" => nameof(ProjectTeamRoleCode.MepEngineer),
        _ => nameof(ProjectTeamRoleCode.Observer),
    };

    private async Task<Rfi?> LoadAsync(int projectId, int id, string? rowVersion, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = await db.Rfis.Include(x => x.Entries).Include(x => x.OperationalProject)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is not null) CrmConcurrency.Apply(db, entity, rowVersion);
        return entity;
    }

    private async Task NotifyAsync(Rfi entity, string template, int recipientId, CancellationToken ct, string? link = null)
    {
        try
        {
            var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == entity.OperationalProjectId)
                .Select(x => x.Code).SingleAsync(ct);
            await notifications.NotifyFromTemplateAsync(recipientId, template, new Dictionary<string, string>
            {
                ["rfiCode"] = Code(entity.Number),
                ["subject"] = entity.Subject,
                ["projectCode"] = project,
                ["requiredBy"] = entity.RequiredBy.ToString("dd/MM/yyyy"),
            }, nameof(Rfi), entity.Id, link ?? $"/admin/construction/rfis?projectId={entity.OperationalProjectId}&rfiId={entity.Id}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The RFI is saved; a failed notification must not undo it.
            logger.LogWarning(exception, "RFI {RfiId} notification {Template} failed.", entity.Id, template);
        }
    }

    private async Task EnsureOpenProjectAsync(int projectId, CancellationToken ct)
    {
        var status = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => (OperationalProjectStatus?)x.Status).SingleOrDefaultAsync(ct);
        if (status is null or OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw Error("Dự án đã đóng, không lập hay trả lời RFI được.");
    }

    private IQueryable<Rfi> Query() => db.Rfis
        .Include(x => x.RequestedBy).Include(x => x.AssignedTo)
        .Include(x => x.Entries).ThenInclude(x => x.User);

    private static RfiResponse Map(Rfi x, DateTime today) => new(x.Id, x.OperationalProjectId, Code(x.Number),
        x.IssuingUnit, x.IssuerReference, x.WorkItem, x.Subject, DateTime.SpecifyKind(x.RequiredBy, DateTimeKind.Utc),
        x.Status.ToString(), x.Status == RfiStatus.Open && x.RequiredBy < today, x.RequestedByUserId,
        Name(x.RequestedBy), x.AssignedToUserId, Name(x.AssignedTo), Utc(x.CreatedAt), UtcOrNull(x.AnsweredAt),
        UtcOrNull(x.ClosedAt), CrmConcurrency.Encode(x.RowVersion),
        x.Entries.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .Select(e => new RfiEntryResponse(e.Id, e.Kind.ToString(), e.Text, e.UserId, Name(e.User), Utc(e.CreatedAt))).ToList(),
        x.AwaitingAssignment);

    private static string RequireText(string? text) =>
        string.IsNullOrWhiteSpace(text) ? throw Error("Nhập nội dung.") : text.Trim();

    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";
    private static string Code(int number) => $"RFI-{number:00}";
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static DateTime? UtcOrNull(DateTime? value) => value.HasValue ? Utc(value.Value) : null;
    private static ConstructionOperationException Error(string message) => new(message);
}
