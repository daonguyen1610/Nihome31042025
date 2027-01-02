using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class ProjectTeamService(
    AppDbContext db,
    IProjectAccessService access) : IProjectTeamService
{
    private static readonly IReadOnlyList<ProjectRoleDefinitionResponse> RoleDefinitions =
    [
        Role(ProjectTeamRoleCode.ProjectManager, "A", true, false),
        Role(ProjectTeamRoleCode.DesignLead, "A/R", true, true),
        Role(ProjectTeamRoleCode.Architect, "R"),
        Role(ProjectTeamRoleCode.StructuralEngineer, "R"),
        Role(ProjectTeamRoleCode.MepEngineer, "R"),
        Role(ProjectTeamRoleCode.InteriorDesigner, "R"),
        Role(ProjectTeamRoleCode.LegalOfficer, "C"),
        Role(ProjectTeamRoleCode.SiteEngineer, "C/I"),
        Role(ProjectTeamRoleCode.QuantitySurveyor, "C"),
        Role(ProjectTeamRoleCode.Observer, "I"),
    ];

    internal static string? DesignExecutorPosition(string roleCode) =>
        RoleDefinitions.Any(role => role.Code == roleCode && role.Raci == "R")
            ? roleCode switch
            {
                nameof(ProjectTeamRoleCode.Architect) => "Kiến trúc sư",
                nameof(ProjectTeamRoleCode.StructuralEngineer) => "Kỹ sư kết cấu",
                nameof(ProjectTeamRoleCode.MepEngineer) => "Kỹ sư MEP",
                nameof(ProjectTeamRoleCode.InteriorDesigner) => "Thiết kế nội thất",
                _ => null,
            }
            : null;

    public async Task<OperationalProjectTeamResponse?> GetAsync(
        int projectId,
        int callerUserId,
        CancellationToken ct = default,
        int? designProjectId = null,
        bool includePhoneNumbers = false)
    {
        if (!await CanViewTeamAsync(projectId, designProjectId, callerUserId, ct)) return null;
        var members = await MemberQuery(projectId).Where(member => member.DesignProjectId == designProjectId).ToListAsync(ct);
        var assignments = await AssignmentQuery(projectId).Where(item => item.AssigneeMember.DesignProjectId == designProjectId).ToListAsync(ct);
        var disciplineOptions = await db.MasterDataOptions.AsNoTracking()
            .Where(option => option.Category == ProjectTeamCatalog.DisciplineCategory && option.IsActive)
            .OrderBy(option => option.SortOrder)
            .ThenBy(option => option.Code)
            .Select(option => option.Code)
            .ToListAsync(ct);
        return new OperationalProjectTeamResponse
        {
            OperationalProjectId = projectId,
            CanManage = await CanManageTeamAsync(projectId, designProjectId, callerUserId, ct),
            RoleDefinitions = RoleDefinitions.Select(CloneRoleDefinition).ToList(),
            ModuleOptions = [.. ProjectTeamCatalog.ModuleCodes],
            DisciplineOptions = disciplineOptions,
            Members = members.Select(member => MapMember(member, includePhoneNumbers)).ToList(),
            Assignments = assignments.Select(MapAssignment).ToList(),
        };
    }

    public async Task<IReadOnlyList<OperationalProjectTeamHistoryResponse>?> GetHistoryAsync(
        int projectId,
        int callerUserId,
        CancellationToken ct = default,
        int? designProjectId = null)
    {
        if (!await CanViewTeamAsync(projectId, designProjectId, callerUserId, ct)) return null;
        var teamHistory = await db.OperationalProjectTeamHistory.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId &&
                (item.EntityType == "Member" && db.OperationalProjectMembers.Any(member =>
                    member.Id == item.EntityId && member.DesignProjectId == designProjectId) ||
                 item.EntityType == ProjectHistoryEntity.MemberPermissions && db.OperationalProjectMembers.Any(member =>
                    member.Id == item.EntityId && member.DesignProjectId == designProjectId) ||
                 item.EntityType == "Assignment" && db.OperationalProjectAssignments.Any(assignment =>
                    assignment.Id == item.EntityId && assignment.AssigneeMember.DesignProjectId == designProjectId) ||
                 !designProjectId.HasValue && item.EntityType != "Member" && item.EntityType != "Assignment"))
            .OrderByDescending(item => item.ChangedAt)
            .ThenByDescending(item => item.Id)
            .Select(item => new OperationalProjectTeamHistoryResponse
            {
                Id = item.Id,
                EntityType = item.EntityType,
                EntityId = item.EntityId,
                Action = item.Action,
                SnapshotJson = item.SnapshotJson,
                ChangedAt = item.ChangedAt,
                ChangedByUserId = item.ChangedByUserId,
                ChangedByName = item.ChangedByUser.FullName ?? item.ChangedByUser.Email,
            })
            .ToListAsync(ct);
        var codeHistory = await (
            from change in db.OperationalProjectCodeChanges.AsNoTracking()
            where change.OperationalProjectId == projectId && designProjectId == null
            join user in db.Users.AsNoTracking() on change.ChangedByUserId equals user.Id into actors
            from actor in actors.DefaultIfEmpty()
            select new OperationalProjectTeamHistoryResponse
            {
                Id = change.Id,
                EntityType = ProjectHistoryEntity.ProjectCode,
                EntityId = projectId,
                Action = ProjectHistoryAction.Renamed,
                ChangedAt = change.ChangedAt,
                ChangedByUserId = change.ChangedByUserId,
                ChangedByName = actor == null ? change.ChangedByUserId.ToString() : actor.FullName ?? actor.Email,
                OldCode = change.OldCode,
                NewCode = change.NewCode,
                Reason = change.Reason,
            }).ToListAsync(ct);
        return teamHistory.Concat(codeHistory)
            .OrderByDescending(item => item.ChangedAt)
            .ThenByDescending(item => item.Id)
            .ThenBy(item => item.EntityType, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<ProjectMemberCandidateResponse>?> GetCandidatesAsync(
        int projectId,
        int callerUserId,
        CancellationToken ct = default,
        int? designProjectId = null)
    {
        if (!await CanManageTeamAsync(projectId, designProjectId, callerUserId, ct)) return null;
        return await db.Users.AsNoTracking()
            .Where(user => user.IsActive)
            .OrderBy(user => user.FullName ?? user.Email)
            .Select(user => new ProjectMemberCandidateResponse
            {
                UserId = user.Id,
                Name = user.FullName ?? user.Email,
                Email = user.Email,
                RoleCode = user.RoleEntity != null ? user.RoleEntity.Code : user.Role.ToString(),
                RoleName = user.RoleEntity != null ? user.RoleEntity.Name : user.Role.ToString(),
                RoleLabelKey = user.RoleEntity != null ? user.RoleEntity.LabelKey : null,
                DepartmentId = user.Department != null && user.Department.IsActive ? user.DepartmentRoleGroupId : null,
                DepartmentLabelKey = user.Department != null && user.Department.IsActive ? user.Department.LabelKey : null,
            })
            .ToListAsync(ct);
    }

    public async Task<OperationalProjectMemberResponse> AddMemberAsync(
        int projectId,
        UpsertOperationalProjectMemberRequest request,
        int callerUserId,
        CancellationToken ct = default,
        bool callerAuthorized = false)
    {
        if (!callerAuthorized) await EnsureCanManageAsync(projectId, callerUserId, ct, request.DesignProjectId);
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(
                request.DesignProjectId.HasValue ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, ct)
            : null;
        await ValidateMemberAsync(projectId, null, request, ct);
        var now = DateTime.UtcNow;
        var member = new OperationalProjectMember
        {
            DesignProjectId = request.DesignProjectId,
            OperationalProjectId = projectId,
            UserId = request.UserId,
            Position = request.Position.Trim(),
            ReportsToMemberId = request.ReportsToMemberId,
            StartedAt = request.StartedAt.ToUniversalTime(),
            EndedAt = request.EndedAt?.ToUniversalTime(),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        member.Roles.AddRange(ParseRoles(request.Roles, member.StartedAt, member.EndedAt));
        if (member.DesignProjectId.HasValue)
        {
            var defaults = DesignProjectPermissions.FromRoles(member.Roles, dossierMember: true);
            member.DesignPermission = new DesignProjectMemberPermission
            {
                CanView = defaults.CanView,
                CanCreate = defaults.CanCreate,
                CanUpdate = defaults.CanUpdate,
                CanDelete = defaults.CanDelete,
                CreatedAt = now,
                CreatedByUserId = callerUserId,
                UpdatedAt = now,
                UpdatedByUserId = callerUserId,
            };
        }
        db.OperationalProjectMembers.Add(member);
        try
        {
            await db.SaveChangesAsync(ct);
            await SyncDesignLeadershipAsync(member, callerUserId, false, ct);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ProjectTeamOperationException(
                "Người dùng đã có phân công đang hiệu lực trong Dự án. Hãy cập nhật phân công hiện có.");
        }
        var response = MapMember(await MemberQuery(projectId).SingleAsync(item => item.Id == member.Id, ct));
        await AddHistoryAsync(projectId, ProjectHistoryEntity.Member, member.Id, ProjectHistoryAction.Created, response, callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return response;
    }

    public async Task<OperationalProjectMemberResponse?> UpdateMemberAsync(
        int projectId,
        int memberId,
        UpsertOperationalProjectMemberRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(
                request.DesignProjectId.HasValue ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, ct)
            : null;
        var member = await db.OperationalProjectMembers
            .Include(item => item.Roles)
            .SingleOrDefaultAsync(item => item.Id == memberId && item.OperationalProjectId == projectId, ct);
        if (member is null) return null;
        if (member.DesignProjectId != request.DesignProjectId)
            throw new ProjectTeamOperationException("Không thể chuyển thành viên sang luồng Thiết kế khác. Hãy tạo phân công riêng tại luồng cần dùng.");
        await EnsureCanManageAsync(projectId, callerUserId, ct, member.DesignProjectId);
        if (request.UserId != member.UserId)
            throw new ProjectTeamOperationException(
                "Không thể thay đổi người dùng của một thành viên Dự án. Hãy kết thúc phân công cũ và tạo thành viên mới.");
        await ValidateMemberAsync(projectId, memberId, request, ct);
        if (request.EndedAt.HasValue && !member.EndedAt.HasValue)
            await EnsureMemberCanEndAsync(projectId, memberId, ct);
        CrmConcurrency.Apply(db, member, request.RowVersion);
        var now = DateTime.UtcNow;
        var wasManager = member.EndedAt == null && member.Roles.Any(role =>
            role.EndedAt == null && IsDesignLeadershipRole(role, ProjectTeamRoleCode.ProjectManager));
        var requestedRoles = ParseRoles(request.Roles, now, request.EndedAt);
        foreach (var role in member.Roles.Where(role => role.EndedAt == null))
        {
            var matchingRole = requestedRoles.FirstOrDefault(candidate =>
                candidate.RoleCode == role.RoleCode && candidate.Scope == role.Scope &&
                string.Equals(candidate.ScopeValue, role.ScopeValue, StringComparison.OrdinalIgnoreCase));
            if (request.EndedAt.HasValue || matchingRole is null) role.EndedAt = now;
            else requestedRoles.Remove(matchingRole);
        }
        member.UserId = request.UserId;
        member.Position = request.Position.Trim();
        member.ReportsToMemberId = request.ReportsToMemberId;
        member.StartedAt = request.StartedAt.ToUniversalTime();
        member.EndedAt = request.EndedAt?.ToUniversalTime();
        member.UpdatedAt = now;
        member.UpdatedByUserId = callerUserId;
        if (!request.EndedAt.HasValue) member.Roles.AddRange(requestedRoles);
        await SyncDesignLeadershipAsync(member, callerUserId, wasManager, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = MapMember(await MemberQuery(projectId).SingleAsync(item => item.Id == member.Id, ct));
        await AddHistoryAsync(projectId, ProjectHistoryEntity.Member, member.Id,
            member.EndedAt.HasValue ? ProjectHistoryAction.Ended : ProjectHistoryAction.Updated, response, callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return response;
    }

    public async Task<OperationalProjectMemberResponse?> UpdateMemberPermissionsAsync(
        int projectId,
        int memberId,
        UpdateDesignProjectMemberPermissionsRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var member = await db.OperationalProjectMembers
            .Include(item => item.Roles)
            .Include(item => item.DesignPermission)
            .SingleOrDefaultAsync(item => item.Id == memberId && item.OperationalProjectId == projectId, ct);
        if (member is null) return null;
        if (!member.DesignProjectId.HasValue)
            throw new ProjectTeamOperationException(
                "Chỉ có thể phân quyền hồ sơ cho thành viên thuộc luồng Thiết kế.");
        if (!await access.CanManageDesignProjectTeamAsync(callerUserId, member.DesignProjectId.Value, ct))
            throw new ProjectTeamOperationException(
                "Bạn không có quyền phân quyền hồ sơ thiết kế của Dự án này.");
        var isDesignOwner = await db.DesignProjects.AsNoTracking().AnyAsync(project =>
            project.Id == member.DesignProjectId &&
            (project.DesignLeadUserId == member.UserId || project.ProjectManagerUserId == member.UserId), ct);
        if (isDesignOwner)
            throw new ProjectTeamOperationException(
                "Chủ nhiệm và chủ trì thiết kế luôn có toàn quyền trong hồ sơ; không thể giới hạn quyền của họ.");
        if (!request.CanView && (request.CanCreate || request.CanUpdate || request.CanDelete))
            throw new ProjectTeamOperationException(
                "Muốn cấp quyền tạo/sửa/xóa thì phải bật quyền xem.");

        var now = DateTime.UtcNow;
        var permission = member.DesignPermission;
        if (permission is null)
        {
            permission = new DesignProjectMemberPermission
            {
                MemberId = member.Id,
                CreatedAt = now,
                CreatedByUserId = callerUserId,
            };
            db.DesignProjectMemberPermissions.Add(permission);
            member.DesignPermission = permission;
        }
        permission.CanView = request.CanView;
        permission.CanCreate = request.CanCreate;
        permission.CanUpdate = request.CanUpdate;
        permission.CanDelete = request.CanDelete;
        permission.UpdatedAt = now;
        permission.UpdatedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);

        var response = MapMember(await MemberQuery(projectId).SingleAsync(item => item.Id == member.Id, ct));
        await AddHistoryAsync(projectId, ProjectHistoryEntity.MemberPermissions, member.Id, ProjectHistoryAction.Updated, response, callerUserId, ct);
        return response;
    }

    public async Task<OperationalProjectAssignmentResponse> AddAssignmentAsync(
        int projectId,
        UpsertOperationalProjectAssignmentRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        if (!await CanManageTeamAsync(projectId, request.DesignProjectId, callerUserId, ct))
            throw new ProjectTeamOperationException("Bạn không có quyền quản lý đội ngũ của luồng này.");
        var status = await ValidateAssignmentAsync(projectId, null, request, ct);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        var now = DateTime.UtcNow;
        var assignment = new OperationalProjectAssignment
        {
            OperationalProjectId = projectId,
            ParentAssignmentId = request.ParentAssignmentId,
            WorkKey = request.WorkKey.Trim(),
            Title = request.Title.Trim(),
            Module = request.Module.Trim(),
            Discipline = TrimOrNull(request.Discipline),
            ParallelGroup = TrimOrNull(request.ParallelGroup),
            AssigneeMemberId = request.AssigneeMemberId,
            ManagerMemberId = request.ManagerMemberId,
            Status = status,
            PlannedStart = request.PlannedStart?.ToUniversalTime(),
            PlannedEnd = request.PlannedEnd?.ToUniversalTime(),
            CompletedAt = status == ProjectAssignmentStatus.Completed ? now : null,
            Note = TrimOrNull(request.Note),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        db.OperationalProjectAssignments.Add(assignment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ProjectTeamOperationException(
                "Người phụ trách đã được gán cho công việc này. Hãy cập nhật phân công hiện có.");
        }
        var response = MapAssignment(await AssignmentQuery(projectId)
            .SingleAsync(item => item.Id == assignment.Id, ct));
        await AddHistoryAsync(projectId, ProjectHistoryEntity.Assignment, assignment.Id, ProjectHistoryAction.Created, response, callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return response;
    }

    public async Task<OperationalProjectAssignmentResponse?> UpdateAssignmentAsync(
        int projectId,
        int assignmentId,
        UpsertOperationalProjectAssignmentRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        if (!await CanManageTeamAsync(projectId, request.DesignProjectId, callerUserId, ct)) return null;
        var assignment = await db.OperationalProjectAssignments.SingleOrDefaultAsync(item =>
            item.Id == assignmentId && item.OperationalProjectId == projectId &&
            item.AssigneeMember.DesignProjectId == request.DesignProjectId, ct);
        if (assignment is null) return null;
        if (assignment.Status is ProjectAssignmentStatus.Completed or ProjectAssignmentStatus.Cancelled or ProjectAssignmentStatus.Reassigned)
        {
            throw new ProjectTeamOperationException(
                "Phân công đã hoàn tất hoặc đã huỷ là dữ liệu lịch sử và không thể chỉnh sửa.");
        }
        if (!string.Equals(assignment.WorkKey, request.WorkKey.Trim(), StringComparison.Ordinal))
        {
            throw new ProjectTeamOperationException(
                "Mã công việc không thể thay đổi. Hãy tạo phân công mới.");
        }
        var status = await ValidateAssignmentAsync(projectId, assignmentId, request, ct);
        if (assignment.AssigneeMemberId != request.AssigneeMemberId)
        {
            CrmConcurrency.EnsureMatches(assignment.RowVersion, request.RowVersion);
            if (status is not (ProjectAssignmentStatus.Planned or ProjectAssignmentStatus.InProgress))
                throw new ProjectTeamOperationException("Hãy chọn trạng thái đang thực hiện hoặc đã lên kế hoạch khi đổi người phụ trách.");
            await using var transferTransaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;
            CrmConcurrency.Apply(db, assignment, request.RowVersion);
            var nowTransfer = DateTime.UtcNow;
            assignment.Status = ProjectAssignmentStatus.Reassigned;
            assignment.UpdatedAt = nowTransfer;
            assignment.UpdatedByUserId = callerUserId;
            await CrmConcurrency.SaveChangesAsync(db, ct);
            var oldResponse = MapAssignment(await AssignmentQuery(projectId).SingleAsync(item => item.Id == assignment.Id, ct));
            await AddHistoryAsync(projectId, ProjectHistoryEntity.Assignment, assignment.Id, ProjectHistoryAction.Reassigned, oldResponse, callerUserId, ct);
            var replacement = new OperationalProjectAssignment
            {
                PreviousAssignmentId = assignment.Id,
                ParentAssignmentId = request.ParentAssignmentId ?? assignment.ParentAssignmentId,
                OperationalProjectId = projectId,
                WorkKey = assignment.WorkKey,
                Title = request.Title.Trim(),
                Module = request.Module.Trim(),
                Discipline = TrimOrNull(request.Discipline),
                ParallelGroup = TrimOrNull(request.ParallelGroup),
                AssigneeMemberId = request.AssigneeMemberId,
                ManagerMemberId = request.ManagerMemberId,
                Status = status,
                PlannedStart = request.PlannedStart?.ToUniversalTime(),
                PlannedEnd = request.PlannedEnd?.ToUniversalTime(),
                Note = TrimOrNull(request.Note),
                CreatedAt = nowTransfer,
                UpdatedAt = nowTransfer,
                CreatedByUserId = callerUserId,
                UpdatedByUserId = callerUserId,
            };
            db.OperationalProjectAssignments.Add(replacement);
            await db.SaveChangesAsync(ct);
            // Subtasks follow the work, not the person: point them at the replacement
            // so they stay editable instead of referencing a reassigned parent.
            var children = await db.OperationalProjectAssignments
                .Where(item => item.ParentAssignmentId == assignment.Id)
                .ToListAsync(ct);
            if (children.Count > 0)
            {
                foreach (var child in children) child.ParentAssignmentId = replacement.Id;
                await db.SaveChangesAsync(ct);
            }
            var replacementResponse = MapAssignment(await AssignmentQuery(projectId).SingleAsync(item => item.Id == replacement.Id, ct));
            await AddHistoryAsync(projectId, ProjectHistoryEntity.Assignment, replacement.Id, ProjectHistoryAction.Created, replacementResponse, callerUserId, ct);
            if (transferTransaction is not null) await transferTransaction.CommitAsync(ct);
            return replacementResponse;
        }
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        CrmConcurrency.Apply(db, assignment, request.RowVersion);
        var now = DateTime.UtcNow;
        assignment.Title = request.Title.Trim();
        assignment.Module = request.Module.Trim();
        assignment.Discipline = TrimOrNull(request.Discipline);
        assignment.ParallelGroup = TrimOrNull(request.ParallelGroup);
        assignment.ParentAssignmentId = request.ParentAssignmentId;
        assignment.ManagerMemberId = request.ManagerMemberId;
        assignment.Status = status;
        assignment.PlannedStart = request.PlannedStart?.ToUniversalTime();
        assignment.PlannedEnd = request.PlannedEnd?.ToUniversalTime();
        assignment.CompletedAt = status == ProjectAssignmentStatus.Completed ? now : null;
        assignment.Note = TrimOrNull(request.Note);
        assignment.UpdatedAt = now;
        assignment.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = MapAssignment(await AssignmentQuery(projectId)
            .SingleAsync(item => item.Id == assignment.Id, ct));
        await AddHistoryAsync(projectId, ProjectHistoryEntity.Assignment, assignment.Id, ProjectHistoryAction.Updated, response, callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return response;
    }

    private async Task ValidateMemberAsync(
        int projectId,
        int? memberId,
        UpsertOperationalProjectMemberRequest request,
        CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == request.UserId && user.IsActive, ct))
            throw new ProjectTeamOperationException("Người dùng không tồn tại hoặc đã ngừng hoạt động.");
        if (request.EndedAt.HasValue && request.EndedAt.Value < request.StartedAt)
            throw new ProjectTeamOperationException("Ngày kết thúc phân công không được trước ngày bắt đầu.");
        await NormalizeRoleScopeValuesAsync(request.Roles, ct);
        var roles = ParseRoles(request.Roles, request.StartedAt, request.EndedAt);
        // Ending an assignment drops the requested roles, so a member without one can still be ended.
        if (roles.Count == 0 && !(memberId.HasValue && request.EndedAt.HasValue))
            throw new ProjectTeamOperationException("Thành viên phải có ít nhất một vai trò Dự án.");
        if (request.DesignProjectId.HasValue && roles.Any(role =>
            role.Scope == ProjectRoleScope.Module && role.ScopeValue != "Design"))
            throw new ProjectTeamOperationException("Vai trò của đội ngũ Thiết kế phải thuộc phân hệ Design hoặc bộ môn của luồng hiện tại.");
        if (request.DesignProjectId.HasValue && !request.EndedAt.HasValue)
        {
            var design = await db.DesignProjects.AsNoTracking()
                .SingleAsync(item => item.Id == request.DesignProjectId.Value && item.OperationalProjectId == projectId, ct);
            if (roles.Any(role => IsDesignLeadershipRole(role, ProjectTeamRoleCode.ProjectManager)))
            {
                if (design.ProjectManagerUserId.HasValue && design.ProjectManagerUserId != request.UserId)
                    throw new ProjectTeamOperationException(
                        "Hợp đồng Thiết kế đã có Chủ nhiệm Thiết kế. Hãy thay đổi phân công hiện có trước.");
                if (await db.OperationalProjectMembers.AsNoTracking().AnyAsync(member =>
                    member.DesignProjectId == request.DesignProjectId && member.EndedAt == null &&
                    member.Id != memberId && member.UserId != request.UserId &&
                    member.Roles.Any(role => role.EndedAt == null && role.RoleCode == ProjectTeamRoleCode.ProjectManager &&
                        role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design"), ct))
                    throw new ProjectTeamOperationException(
                        "Hợp đồng Thiết kế đã có Chủ nhiệm Thiết kế. Hãy thay đổi phân công hiện có trước.");
            }
        }
        if (!request.DesignProjectId.HasValue && roles.Any(role => role.RoleCode == ProjectTeamRoleCode.ProjectManager))
        {
            var primaryManagerUserId = await db.OperationalProjects.AsNoTracking()
                .Where(project => project.Id == projectId)
                .Select(project => project.ProjectManagerUserId)
                .SingleAsync(ct);
            if (primaryManagerUserId != request.UserId)
            {
                throw new ProjectTeamOperationException(
                    "Chỉ PM chính của Dự án được giữ vai trò Accountable Project Manager.");
            }
        }
        if (memberId.HasValue && request.ReportsToMemberId == memberId)
            throw new ProjectTeamOperationException("Thành viên không thể tự quản lý chính mình.");
        if (request.ReportsToMemberId.HasValue)
        {
            var manager = await db.OperationalProjectMembers.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == request.ReportsToMemberId.Value, ct);
            if (manager is null || manager.OperationalProjectId != projectId || manager.EndedAt.HasValue ||
                manager.DesignProjectId != request.DesignProjectId)
                throw new ProjectTeamOperationException("Người quản lý phải là thành viên đang hiệu lực của cùng Dự án.");
            if (memberId.HasValue) await EnsureNoReportingCycleAsync(memberId.Value, manager.Id, ct);
        }
        if (await db.OperationalProjectMembers.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId && item.UserId == request.UserId &&
            item.DesignProjectId == request.DesignProjectId &&
            item.EndedAt == null && item.Id != memberId, ct))
        {
            throw new ProjectTeamOperationException(
                "Người dùng đã có phân công đang hiệu lực trong Dự án. Hãy cập nhật phân công hiện có.");
        }
    }

    private async Task<ProjectAssignmentStatus> ValidateAssignmentAsync(
        int projectId,
        int? assignmentId,
        UpsertOperationalProjectAssignmentRequest request,
        CancellationToken ct)
    {
        request.Module = NormalizeModule(request.Module);
        if (request.DesignProjectId.HasValue && request.Module != "Design")
            throw new ProjectTeamOperationException("Phân công của đội Design phải thuộc phân hệ Design.");
        request.Discipline = await NormalizeDisciplineAsync(request.Discipline, ct);
        if (!Enum.TryParse<ProjectAssignmentStatus>(request.Status, true, out var status) || status == ProjectAssignmentStatus.Reassigned)
            throw new ProjectTeamOperationException($"Trạng thái phân công '{request.Status}' không hợp lệ.");
        if (request.PlannedStart.HasValue && request.PlannedEnd.HasValue &&
            request.PlannedEnd.Value < request.PlannedStart.Value)
            throw new ProjectTeamOperationException("Ngày kết thúc dự kiến không được trước ngày bắt đầu.");
        await ValidateParentAssignmentAsync(projectId, assignmentId, request, ct);
        var memberIds = new[] { request.AssigneeMemberId, request.ManagerMemberId ?? 0 }
            .Where(id => id > 0)
            .Distinct()
            .ToList();
        var activeMemberIds = await db.OperationalProjectMembers.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId &&
                item.DesignProjectId == request.DesignProjectId &&
                item.EndedAt == null && memberIds.Contains(item.Id))
            .Select(item => item.Id)
            .ToListAsync(ct);
        if (!activeMemberIds.Contains(request.AssigneeMemberId))
            throw new ProjectTeamOperationException("Người phụ trách phải là thành viên đang hiệu lực của Dự án.");
        if (request.ManagerMemberId.HasValue && !activeMemberIds.Contains(request.ManagerMemberId.Value))
            throw new ProjectTeamOperationException("Người quản lý công việc phải là thành viên đang hiệu lực của Dự án.");
        if (request.ManagerMemberId == request.AssigneeMemberId)
            throw new ProjectTeamOperationException("Người quản lý công việc phải khác người phụ trách.");
        if (await db.OperationalProjectAssignments.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId &&
            item.WorkKey == request.WorkKey.Trim() &&
            item.AssigneeMemberId == request.AssigneeMemberId &&
            item.Status != ProjectAssignmentStatus.Reassigned &&
            item.Id != assignmentId, ct))
            throw new ProjectTeamOperationException("Người phụ trách đã được gán cho công việc này.");
        return status;
    }

    private async Task ValidateParentAssignmentAsync(
        int projectId,
        int? assignmentId,
        UpsertOperationalProjectAssignmentRequest request,
        CancellationToken ct)
    {
        if (!request.ParentAssignmentId.HasValue) return;
        if (request.ParentAssignmentId == assignmentId)
            throw new ProjectTeamOperationException("Công việc không thể là công việc con của chính nó.");
        var parent = await db.OperationalProjectAssignments.AsNoTracking()
            .Where(item => item.Id == request.ParentAssignmentId.Value &&
                item.OperationalProjectId == projectId &&
                item.AssigneeMember.DesignProjectId == request.DesignProjectId)
            .Select(item => new { item.ParentAssignmentId, item.Status })
            .SingleOrDefaultAsync(ct)
            ?? throw new ProjectTeamOperationException(
                "Công việc cha không tồn tại trong cùng dự án và luồng Thiết kế.");
        if (parent.ParentAssignmentId.HasValue)
            throw new ProjectTeamOperationException("Chỉ hỗ trợ công việc con một cấp.");
        if (parent.Status is ProjectAssignmentStatus.Completed or ProjectAssignmentStatus.Cancelled or ProjectAssignmentStatus.Reassigned)
            throw new ProjectTeamOperationException(
                "Không thể thêm công việc con vào công việc đã hoàn tất, đã huỷ hoặc đã chuyển giao.");
        if (assignmentId.HasValue && await db.OperationalProjectAssignments.AsNoTracking()
                .AnyAsync(item => item.ParentAssignmentId == assignmentId, ct))
            throw new ProjectTeamOperationException(
                "Công việc đang có công việc con nên không thể trở thành công việc con.");
    }

    private async Task NormalizeRoleScopeValuesAsync(
        IEnumerable<ProjectMemberRoleRequest> roles,
        CancellationToken ct)
    {
        var disciplineCodes = await db.MasterDataOptions.AsNoTracking()
            .Where(option => option.Category == ProjectTeamCatalog.DisciplineCategory && option.IsActive)
            .Select(option => option.Code)
            .ToListAsync(ct);
        foreach (var role in roles)
        {
            if (!Enum.TryParse<ProjectRoleScope>(role.Scope, true, out var scope)) continue;
            if (scope == ProjectRoleScope.Module)
            {
                role.ScopeValue = NormalizeModule(role.ScopeValue);
            }
            else if (scope == ProjectRoleScope.Discipline)
            {
                role.ScopeValue = FindCanonical(
                    role.ScopeValue,
                    disciplineCodes,
                    "Bộ môn không hợp lệ. Ví dụ hợp lệ: architecture.");
            }
        }
    }

    private async Task<string?> NormalizeDisciplineAsync(string? value, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var disciplineCodes = await db.MasterDataOptions.AsNoTracking()
            .Where(option => option.Category == ProjectTeamCatalog.DisciplineCategory && option.IsActive)
            .Select(option => option.Code)
            .ToListAsync(ct);
        return FindCanonical(
            value,
            disciplineCodes,
            "Bộ môn của phân công không hợp lệ. Ví dụ hợp lệ: architecture.");
    }

    private static string NormalizeModule(string? value) => FindCanonical(
        value,
        ProjectTeamCatalog.ModuleCodes,
        "Module không hợp lệ. Ví dụ hợp lệ: Design.");

    private static string FindCanonical(
        string? value,
        IEnumerable<string> options,
        string errorMessage)
    {
        var canonical = options.FirstOrDefault(option =>
            string.Equals(option, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return canonical ?? throw new ProjectTeamOperationException(errorMessage);
    }

    private async Task SyncDesignLeadershipAsync(
        OperationalProjectMember member,
        int callerUserId,
        bool wasManager,
        CancellationToken ct)
    {
        if (!member.DesignProjectId.HasValue) return;
        var design = await db.DesignProjects.SingleAsync(item => item.Id == member.DesignProjectId.Value, ct);
        OperationalProjectMemberRole[] activeRoles = member.EndedAt.HasValue
            ? []
            : member.Roles.Where(role => role.EndedAt == null).ToArray();
        var manager = activeRoles.Any(role => IsDesignLeadershipRole(role, ProjectTeamRoleCode.ProjectManager));
        var changed = false;
        if (manager && design.ProjectManagerUserId != member.UserId)
        {
            design.ProjectManagerUserId = member.UserId;
            changed = true;
        }
        else if (wasManager && !manager && design.ProjectManagerUserId == member.UserId)
        {
            design.ProjectManagerUserId = null;
            changed = true;
        }
        // The legacy scalar identifies the primary lead; additional active leads stay in
        // the scoped team without replacing that primary reference. Heal drift: when the
        // scalar no longer points at an active lead, fall back to the longest-standing
        // active lead (lowest member id) or clear it when nobody holds the role.
        var activeLeadUserIds = await ActiveDesignLeadUserIdsAsync(member.DesignProjectId.Value, ct);
        int? primaryLeadUserId = design.DesignLeadUserId.HasValue &&
            activeLeadUserIds.Contains(design.DesignLeadUserId.Value)
            ? design.DesignLeadUserId
            : activeLeadUserIds.Count > 0 ? activeLeadUserIds[0] : null;
        if (design.DesignLeadUserId != primaryLeadUserId)
        {
            design.DesignLeadUserId = primaryLeadUserId;
            changed = true;
        }
        if (changed)
        {
            design.UpdatedAt = DateTime.UtcNow;
            design.UpdatedByUserId = callerUserId;
        }
    }

    private async Task<List<int>> ActiveDesignLeadUserIdsAsync(int designProjectId, CancellationToken ct)
    {
        // Tracked query on purpose: callers mutate roles in memory before saving, and the
        // healed scalar must reflect those pending changes.
        var members = await db.OperationalProjectMembers
            .Include(item => item.Roles)
            .Where(item => item.DesignProjectId == designProjectId)
            .ToListAsync(ct);
        return members
            .Where(item => item.EndedAt == null &&
                item.Roles.Any(role => role.EndedAt == null &&
                    IsDesignLeadershipRole(role, ProjectTeamRoleCode.DesignLead)))
            .OrderBy(item => item.Id)
            .Select(item => item.UserId)
            .ToList();
    }

    private static bool IsDesignLeadershipRole(OperationalProjectMemberRole role, ProjectTeamRoleCode code) =>
        role.RoleCode == code && role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design";

    private async Task EnsureMemberCanEndAsync(int projectId, int memberId, CancellationToken ct)
    {
        var hasActiveAssignments = await db.OperationalProjectAssignments.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId &&
            (item.AssigneeMemberId == memberId || item.ManagerMemberId == memberId) &&
            (item.Status == ProjectAssignmentStatus.Planned || item.Status == ProjectAssignmentStatus.InProgress), ct);
        if (hasActiveAssignments)
            throw new ProjectTeamOperationException(
                "Không thể kết thúc thành viên khi còn công việc đang hoạt động với vai trò phụ trách hoặc quản lý.");

        var hasActiveReports = await db.OperationalProjectMembers.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId && item.ReportsToMemberId == memberId && item.EndedAt == null, ct);
        if (hasActiveReports)
            throw new ProjectTeamOperationException(
                "Không thể kết thúc thành viên khi còn thành viên đang báo cáo trực tiếp.");
    }

    private async Task EnsureNoReportingCycleAsync(int memberId, int managerId, CancellationToken ct)
    {
        var current = managerId;
        var visited = new HashSet<int>();
        while (visited.Add(current))
        {
            if (current == memberId)
                throw new ProjectTeamOperationException("Quan hệ quản lý tạo thành vòng lặp không hợp lệ.");
            var next = await db.OperationalProjectMembers.AsNoTracking()
                .Where(item => item.Id == current)
                .Select(item => item.ReportsToMemberId)
                .SingleOrDefaultAsync(ct);
            if (!next.HasValue) return;
            current = next.Value;
        }
        throw new ProjectTeamOperationException("Quan hệ quản lý tạo thành vòng lặp không hợp lệ.");
    }

    private async Task<bool> CanViewTeamAsync(int projectId, int? designProjectId, int userId, CancellationToken ct)
    {
        if (!designProjectId.HasValue) return await access.CanViewOperationalProjectAsync(userId, projectId, ct);
        return await db.DesignProjects.AnyAsync(design => design.Id == designProjectId &&
            design.OperationalProjectId == projectId, ct) && await access.CanViewDesignProjectAsync(userId, designProjectId.Value, ct);
    }

    private async Task<bool> CanManageTeamAsync(int projectId, int? designProjectId, int userId, CancellationToken ct)
    {
        if (!designProjectId.HasValue) return await access.CanManageTeamAsync(userId, projectId, ct);
        // Project-level managers keep no write path into a closed design dossier.
        if (await access.IsDesignDossierClosedAsync(designProjectId.Value, ct)) return false;
        return await db.DesignProjects.AnyAsync(design => design.Id == designProjectId &&
            design.OperationalProjectId == projectId, ct) &&
            (await access.CanManageTeamAsync(userId, projectId, ct) ||
             await access.CanManageDesignProjectTeamAsync(userId, designProjectId.Value, ct));
    }

    private async Task EnsureCanManageAsync(int projectId, int callerUserId, CancellationToken ct, int? designProjectId = null)
    {
        if (!await CanManageTeamAsync(projectId, designProjectId, callerUserId, ct))
            throw new ProjectTeamOperationException("Không tìm thấy Dự án hoặc bạn không có quyền quản lý đội Dự án.");
    }

    private async Task AddHistoryAsync(
        int projectId,
        string entityType,
        int entityId,
        string action,
        object snapshot,
        int callerUserId,
        CancellationToken ct)
    {
        db.OperationalProjectTeamHistory.Add(new OperationalProjectTeamHistory
        {
            OperationalProjectId = projectId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            SnapshotJson = JsonSerializer.Serialize(snapshot),
            ChangedAt = DateTime.UtcNow,
            ChangedByUserId = callerUserId,
        });
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<OperationalProjectMember> MemberQuery(int projectId) =>
        db.OperationalProjectMembers.AsNoTracking()
            .Include(item => item.User)
                .ThenInclude(user => user.RoleEntity)
            .Include(item => item.User)
                .ThenInclude(user => user.Department)
            .Include(item => item.ReportsToMember)!
                .ThenInclude(item => item!.User)
            .Include(item => item.Roles)
            .Include(item => item.DesignPermission)
            .Where(item => item.OperationalProjectId == projectId)
            .OrderBy(item => item.EndedAt.HasValue)
            .ThenBy(item => item.User.FullName ?? item.User.Email);

    private IQueryable<OperationalProjectAssignment> AssignmentQuery(int projectId) =>
        db.OperationalProjectAssignments.AsNoTracking()
            .Include(item => item.AssigneeMember).ThenInclude(item => item.User)
            .Include(item => item.ManagerMember)!.ThenInclude(item => item!.User)
            .Where(item => item.OperationalProjectId == projectId)
            .OrderBy(item => item.Status)
            .ThenBy(item => item.PlannedStart)
            .ThenBy(item => item.Id);

    private static List<OperationalProjectMemberRole> ParseRoles(
        IEnumerable<ProjectMemberRoleRequest> requests,
        DateTime startedAt,
        DateTime? endedAt)
    {
        var roles = new List<OperationalProjectMemberRole>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var request in requests)
        {
            if (!Enum.TryParse<ProjectTeamRoleCode>(request.RoleCode, true, out var roleCode))
                throw new ProjectTeamOperationException($"Vai trò Dự án '{request.RoleCode}' không hợp lệ.");
            if (!Enum.TryParse<ProjectRoleScope>(request.Scope, true, out var scope))
                throw new ProjectTeamOperationException($"Phạm vi vai trò '{request.Scope}' không hợp lệ.");
            var scopeValue = TrimOrNull(request.ScopeValue);
            if (scope == ProjectRoleScope.Project && scopeValue is not null)
                throw new ProjectTeamOperationException("Vai trò phạm vi toàn Dự án không được có giá trị phạm vi.");
            if (scope != ProjectRoleScope.Project && scopeValue is null)
                throw new ProjectTeamOperationException("Vai trò theo Module hoặc Bộ môn phải chọn giá trị phạm vi.");
            var key = $"{roleCode}|{scope}|{scopeValue}";
            if (!keys.Add(key))
                throw new ProjectTeamOperationException("Danh sách vai trò có mục bị trùng.");
            roles.Add(new OperationalProjectMemberRole
            {
                RoleCode = roleCode,
                Scope = scope,
                ScopeValue = scopeValue,
                Source = LegacyProjectTeamSyncService.ManualSource,
                StartedAt = startedAt.ToUniversalTime(),
                EndedAt = endedAt?.ToUniversalTime(),
            });
        }
        return roles;
    }

    private static OperationalProjectMemberResponse MapMember(OperationalProjectMember member, bool includePhoneNumber = false) => new()
    {
        DesignProjectId = member.DesignProjectId,
        Id = member.Id,
        UserId = member.UserId,
        UserName = member.User.FullName ?? member.User.Email,
        RoleCode = member.User.RoleEntity?.Code ?? member.User.Role.ToString(),
        RoleName = member.User.RoleEntity?.Name ?? member.User.Role.ToString(),
        RoleLabelKey = member.User.RoleEntity?.LabelKey,
        DepartmentId = member.User.Department is { IsActive: true } group ? group.Id : null,
        DepartmentLabelKey = member.User.Department is { IsActive: true } department ? department.LabelKey : null,
        Email = member.User.Email,
        PhoneNumber = includePhoneNumber && member.User.IsActive && member.EndedAt is null &&
            member.StartedAt <= DateTime.UtcNow && !string.IsNullOrWhiteSpace(member.User.PhoneNumber)
            ? member.User.PhoneNumber : null,
        Position = member.Position,
        ReportsToMemberId = member.ReportsToMemberId,
        ReportsToName = member.ReportsToMember?.User.FullName ?? member.ReportsToMember?.User.Email,
        StartedAt = member.StartedAt,
        EndedAt = member.EndedAt,
        IsActive = !member.EndedAt.HasValue,
        IsUserActive = member.User.IsActive,
        Source = member.Source,
        SourceReference = member.SourceReference,
        Roles = member.Roles.Where(role => role.EndedAt == null).Select(role => new ProjectMemberRoleResponse
        {
            RoleCode = role.RoleCode.ToString(),
            Scope = role.Scope.ToString(),
            ScopeValue = role.ScopeValue,
            StartedAt = role.StartedAt,
            EndedAt = role.EndedAt,
        }).ToList(),
        DesignPermissions = member.DesignProjectId.HasValue
            ? member.DesignPermission is { } permission
                ? MapDesignPermissions(permission)
                : MapDesignPermissions(DesignProjectPermissions.FromRoles(member.Roles, dossierMember: true))
            : null,
        RowVersion = Convert.ToBase64String(member.RowVersion),
    };

    private static DesignProjectMemberPermissionsResponse MapDesignPermissions(
        DesignProjectMemberPermission permission) => new()
        {
            CanView = permission.CanView,
            CanCreate = permission.CanCreate,
            CanUpdate = permission.CanUpdate,
            CanDelete = permission.CanDelete,
        };

    private static DesignProjectMemberPermissionsResponse MapDesignPermissions(
        DesignProjectPermissions permissions) => new()
        {
            CanView = permissions.CanView,
            CanCreate = permissions.CanCreate,
            CanUpdate = permissions.CanUpdate,
            CanDelete = permissions.CanDelete,
        };

    private static OperationalProjectAssignmentResponse MapAssignment(OperationalProjectAssignment assignment) => new()
    {
        Id = assignment.Id,
        PreviousAssignmentId = assignment.PreviousAssignmentId,
        ParentAssignmentId = assignment.ParentAssignmentId,
        WorkKey = assignment.WorkKey,
        KpiIdentity = assignment.PreviousAssignmentId.HasValue
            ? $"{assignment.OperationalProjectId}:{assignment.WorkKey}:{assignment.AssigneeMemberId}:{assignment.Id}"
            : $"{assignment.OperationalProjectId}:{assignment.WorkKey}:{assignment.AssigneeMemberId}",
        Title = assignment.Title,
        Module = assignment.Module,
        Discipline = assignment.Discipline,
        ParallelGroup = assignment.ParallelGroup,
        AssigneeMemberId = assignment.AssigneeMemberId,
        AssigneeName = assignment.AssigneeMember.User.FullName ?? assignment.AssigneeMember.User.Email,
        ManagerMemberId = assignment.ManagerMemberId,
        ManagerName = assignment.ManagerMember?.User.FullName ?? assignment.ManagerMember?.User.Email,
        Status = assignment.Status.ToString(),
        PlannedStart = assignment.PlannedStart,
        PlannedEnd = assignment.PlannedEnd,
        CompletedAt = assignment.CompletedAt,
        Note = assignment.Note,
        RowVersion = Convert.ToBase64String(assignment.RowVersion),
    };

    private static ProjectRoleDefinitionResponse Role(
        ProjectTeamRoleCode code,
        string raci,
        bool canManageTeam = false,
        bool canApproveDesign = false) => new()
        {
            Code = code.ToString(),
            Raci = raci,
            CanManageTeam = canManageTeam,
            CanApproveDesign = canApproveDesign,
            AllowedScopes = ["Project", "Module", "Discipline"],
        };

    private static ProjectRoleDefinitionResponse CloneRoleDefinition(ProjectRoleDefinitionResponse value) => new()
    {
        Code = value.Code,
        Raci = value.Raci,
        CanManageTeam = value.CanManageTeam,
        CanApproveDesign = value.CanApproveDesign,
        AllowedScopes = [.. value.AllowedScopes],
    };

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
