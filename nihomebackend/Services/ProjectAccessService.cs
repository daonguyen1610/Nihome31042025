using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <param name="pending">With <paramref name="http"/>, lets a delegate reach the records and projects of the person they
/// decide for (see <see cref="ReachesDelegatedRecordAsync"/>). Without them the service knows only direct access.</param>
public sealed class ProjectAccessService(AppDbContext db, IPermissionService permissions,
    PendingApprovalService? pending = null, IHttpContextAccessor? http = null) : IProjectAccessService
{
    public async Task<bool> CanOpenProjectPageAsync(int userId, int projectId, CancellationToken ct = default)
    {
        if (!await permissions.HasAsync(userId, "operations.projects.view", ct)) return false;
        if (await permissions.HasAsync(userId, "operations.projects.view.all", ct)) return true;
        // The project page's own rule, on the project with only its active members loaded.
        var project = await db.OperationalProjects.AsNoTracking()
            .Include(item => item.TeamMembers.Where(member => member.EndedAt == null && member.UserId == userId))
            .SingleOrDefaultAsync(item => item.Id == projectId, ct);
        return project is not null && OperationalProjectService.CanView(project, userId, canSeeAll: false);
    }

    public async Task<IReadOnlySet<int>> OpenableProjectIdsAsync(
        int userId, IReadOnlyCollection<int> projectIds, CancellationToken ct = default)
    {
        if (projectIds.Count == 0 || !await permissions.HasAsync(userId, "operations.projects.view", ct))
            return new HashSet<int>();
        var canSeeAll = await permissions.HasAsync(userId, "operations.projects.view.all", ct);
        // Same rule as CanOpenProjectPageAsync / OperationalProjectService.CanView.
        var ids = await db.OperationalProjects.AsNoTracking()
            .Where(project => projectIds.Contains(project.Id) && (canSeeAll ||
                project.ProjectManagerUserId == userId ||
                project.CreatedByUserId == userId ||
                project.TeamMembers.Any(member => member.UserId == userId && member.EndedAt == null)))
            .Select(project => project.Id)
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    public async Task<bool> CanViewOperationalProjectAsync(
        int userId,
        int projectId,
        CancellationToken ct = default)
    {
        if (await CanViewOperationalProjectDirectlyAsync(userId, projectId, ct)) return true;
        return await ReachesDelegatedRecordAsync(userId, entry => entry.ProjectId == projectId &&
            entry.Item.Source != PendingApprovalSources.QsBatch, ct);
    }

    public async Task<bool> CanReadContractAsync(int userId, int contractId, CancellationToken ct = default)
    {
        if (!await permissions.HasAsync(userId, "crm.contracts.view", ct)) return false;
        return await db.Contracts.AsNoTracking().AnyAsync(contract => contract.Id == contractId &&
            contract.OwnerUserId == userId, ct) ||
            await CanReadContractAcrossOwnersAsync(userId, contractId, ct, includeReviewers: false);
    }

    public async Task<bool> CanReadContractAcrossOwnersAsync(
        int userId,
        int contractId,
        CancellationToken ct = default,
        bool includeReviewers = true)
    {
        if (await permissions.HasAsync(userId, "crm.contracts.view.all", ct)) return true;

        var scope = await db.Contracts.AsNoTracking()
            .Where(contract => contract.Id == contractId)
            .Select(contract => new { contract.Direction, contract.OperationalProjectId, contract.ReviewStepsJson })
            .SingleOrDefaultAsync(ct);
        if (scope is null) return false;
        // Reviewers read the contract they are asked to review, before and after their turn.
        if (includeReviewers)
        {
            if (ContractReviewService.InChain(scope.ReviewStepsJson, userId)) return true;
            // A delegate reads the contract a reviewer they decide for is asked to review, while it waits.
            if (await ReachesDelegatedRecordAsync(userId, entry =>
                    entry.Item.Source == PendingApprovalSources.ContractReview && entry.Key == contractId, ct)) return true;
        }

        // Project members read the contracts of their own project (see
        // WidenToRequestedProjectAsync); portfolio roles need the permission
        // that matches the contract direction.
        if (scope.OperationalProjectId is int projectId &&
            await CanViewOperationalProjectAsync(userId, projectId, ct))
        {
            return true;
        }

        if (!await permissions.HasAsync(userId, "operations.projects.view.all", ct)) return false;
        var scopedPermission = DirectionPortfolioPermission(scope.Direction);
        return scopedPermission is not null &&
            await permissions.HasAsync(userId, scopedPermission, ct);
    }

    public static string? DirectionPortfolioPermission(ContractDirection? direction) => direction switch
    {
        ContractDirection.Upstream => "crm.contracts.view.upstream.all",
        ContractDirection.Downstream => "crm.contracts.view.downstream.all",
        _ => null,
    };

    public async Task<IReadOnlySet<int>> ReceiptContractIdsAsync(int userId, IReadOnlyCollection<Contract> contracts,
        CancellationToken ct)
    {
        if (contracts.Count == 0 || await permissions.HasAsync(userId, "crm.contracts.view.all", ct))
            return contracts.Select(contract => contract.Id).ToHashSet();

        var canManage = await permissions.HasAsync(userId, "crm.contracts.manage", ct);
        var allProjects = await HasAdministrativeBypassAsync(userId, ct);
        var portfolios = new HashSet<ContractDirection>();
        if (allProjects)
        {
            foreach (var direction in contracts.Select(contract => contract.Direction).Distinct())
            {
                if (DirectionPortfolioPermission(direction) is { } code && await permissions.HasAsync(userId, code, ct))
                    portfolios.Add(direction);
            }
        }

        var projectIds = contracts.Where(contract => contract.OperationalProjectId.HasValue)
            .Select(contract => contract.OperationalProjectId!.Value).Distinct().ToArray();
        var projects = projectIds.Length == 0 ? new HashSet<int>() :
            (await DirectlyVisibleProjects(userId, allProjects)
                .Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(ct)).ToHashSet();

        // Approval delegation can open records for reading and deciding, but cannot change receipts.
        return contracts.Where(contract =>
                (canManage && contract.OwnerUserId == userId) ||
                portfolios.Contains(contract.Direction) ||
                (contract.OperationalProjectId is int projectId && projects.Contains(projectId)) ||
                ContractReviewService.InChain(contract.ReviewStepsJson, userId))
            .Select(contract => contract.Id).ToHashSet();
    }

    public async Task<bool> CanViewQsBatchAsync(int userId, int projectId, int? batchId, CancellationToken ct = default) =>
        await CanViewOperationalProjectDirectlyAsync(userId, projectId, ct) ||
        (batchId is int id && await ReachesDelegatedRecordAsync(userId, entry =>
            entry.Item.Source == PendingApprovalSources.QsBatch && entry.ProjectId == projectId && entry.Key == id, ct));

    /// <summary>
    /// A delegate reaches a record of the person they decide for only while it waits for that person,
    /// inside the delegation's scope; the grant ends when it is decided, like the master-schedule
    /// approver's below. It covers reading (GET, HEAD) and the decide endpoint of that record's source
    /// (<see cref="DelegableDecisionAttribute"/>), never other writes. QS delegation covers the batch only.
    /// </summary>
    public async Task<bool> ReachesDelegatedRecordAsync(int userId, Func<PendingApprovalService.Entry, bool> record,
        CancellationToken ct = default) =>
        (await GetDelegatedRecordsAsync(userId, ct)).Any(record);

    public async Task<IReadOnlyList<PendingApprovalService.Entry>> GetDelegatedRecordsAsync(int userId,
        CancellationToken ct = default)
    {
        if (pending is null || http?.HttpContext is not { } context) return [];
        IReadOnlyCollection<string>? sources;
        if (context.GetEndpoint()?.Metadata.GetMetadata<DelegableDecisionAttribute>() is { } decision)
            sources = [decision.Source];
        else if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            sources = null;
        else
            return [];
        var key = (userId, sources is null ? null : string.Join(',', sources));
        if (!delegatedRecords.TryGetValue(key, out var records))
            delegatedRecords[key] = records = (await pending.OnBehalfAsync(userId, sources, new HashSet<(string, int)>(), ct))
                .Select(item => item.Entry).ToList();
        return records;
    }

    public async Task<IReadOnlySet<int>> GetViewableOperationalProjectIdsAsync(int userId, CancellationToken ct = default)
    {
        var delegated = (await GetDelegatedRecordsAsync(userId, ct))
            .Where(entry => entry.Item.Source != PendingApprovalSources.QsBatch)
            .Select(entry => entry.ProjectId).OfType<int>().ToArray();
        return (await DirectlyVisibleProjects(userId, await HasAdministrativeBypassAsync(userId, ct))
            .Select(project => project.Id).ToListAsync(ct)).Concat(delegated).ToHashSet();
    }

    // One request asks for access several times; the delegated records are read once per request.
    private readonly Dictionary<(int UserId, string? Sources), List<PendingApprovalService.Entry>> delegatedRecords = new();

    public async Task<bool> CanViewOperationalProjectDirectlyAsync(int userId, int projectId, CancellationToken ct = default)
        => await DirectlyVisibleProjects(userId, await HasAdministrativeBypassAsync(userId, ct))
            .AnyAsync(project => project.Id == projectId, ct);

    private IQueryable<OperationalProject> DirectlyVisibleProjects(int userId, bool allProjects) =>
        db.OperationalProjects.AsNoTracking().Where(project =>
            allProjects || project.ProjectManagerUserId == userId ||
            project.CreatedByUserId == userId ||
            project.TeamMembers.Any(member => member.UserId == userId && member.EndedAt == null) ||
            // The assigned approver needs to open the project to review the
            // master schedule; this grant ends when the revision is decided.
            project.ScheduleRevisions.Any(revision =>
                revision.Status == ProjectScheduleRevisionStatus.PendingApproval &&
                revision.ApproverUserId == userId));

    public async Task<bool> CanManageTeamAsync(
        int userId,
        int projectId,
        CancellationToken ct = default)
    {
        if (await HasAdministrativeBypassAsync(userId, ct)) return true;
        if (!await permissions.HasAsync(userId, "operations.projects.manage", ct)) return false;

        return await db.OperationalProjects.AsNoTracking().AnyAsync(project =>
            project.Id == projectId &&
            (project.ProjectManagerUserId == userId ||
             project.TeamMembers.Any(member =>
                 member.UserId == userId &&
                 member.DesignProjectId == null &&
                 member.EndedAt == null &&
                 member.Roles.Any(role => role.EndedAt == null &&
                     (role.RoleCode == ProjectTeamRoleCode.ProjectManager ||
                      role.RoleCode == ProjectTeamRoleCode.DesignLead) &&
                     (role.Scope == ProjectRoleScope.Project ||
                      role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design")))), ct);
    }

    public async Task<bool> CanManageDesignScheduleAsync(
        int userId,
        int projectId,
        CancellationToken ct = default)
    {
        if (!await permissions.HasAsync(userId, "design.schedule.manage", ct)) return false;
        if (await HasAdministrativeBypassAsync(userId, ct) &&
            await IsScheduleAdministratorAsync(userId, ct))
        {
            return await db.OperationalProjects.AsNoTracking()
                .AnyAsync(project => project.Id == projectId, ct);
        }

        return await db.OperationalProjects.AsNoTracking().AnyAsync(project =>
            project.Id == projectId &&
            (project.DesignProjects.Any(design =>
                 design.ProjectManagerUserId == userId || design.DesignLeadUserId == userId) ||
             project.TeamMembers.Any(member =>
                 member.UserId == userId &&
                 member.EndedAt == null &&
                 member.Roles.Any(role => role.EndedAt == null &&
                    role.RoleCode == ProjectTeamRoleCode.DesignLead &&
                     (role.Scope == ProjectRoleScope.Project ||
                      role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design")))), ct);
    }

    public async Task<bool> CanManageDesignDocumentsAsync(
        int userId, int operationalProjectId, CancellationToken ct = default)
    {
        if (await HasAdministrativeBypassAsync(userId, ct))
            return await db.OperationalProjects.AsNoTracking()
                .AnyAsync(project => project.Id == operationalProjectId, ct);
        var designProjectIds = await db.DesignProjects.AsNoTracking()
            .Where(project => project.OperationalProjectId == operationalProjectId)
            .Select(project => project.Id)
            .ToListAsync(ct);
        foreach (var designProjectId in designProjectIds)
        {
            if (await HasDesignProjectPermissionAsync(
                userId, designProjectId, DesignProjectAction.Update, ct)) return true;
        }
        return false;
    }

    public async Task<bool> CanManageDesignDocumentAsync(int userId, int operationalProjectId,
        long documentId, CancellationToken ct = default)
    {
        var document = await db.ProjectDocuments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == documentId && item.OperationalProjectId == operationalProjectId &&
            item.SourceModule == ProjectDocumentSourceModule.Design, ct);
        return document is not null && await CanManageDesignDocumentSourceAsync(userId,
            operationalProjectId, document.SourceEntityType, document.SourceRecordId, ct);
    }

    public async Task<bool> IsClosedDesignSourceAsync(
        string? sourceType, long? sourceId, CancellationToken ct = default)
    {
        if (DesignSourceType(sourceType) is not { } resourceType || sourceId is null or <= 0 or > int.MaxValue)
            return false;
        var designId = await ResolveDesignProjectIdAsync(resourceType, (int)sourceId.Value, ct);
        return designId.HasValue && await IsDesignDossierClosedAsync(designId.Value, ct);
    }

    public async Task<bool> IsClosedDesignDocumentAsync(long documentId, CancellationToken ct = default)
    {
        var source = await db.ProjectDocuments.AsNoTracking().Where(item => item.Id == documentId)
            .Select(item => new { item.SourceEntityType, item.SourceRecordId }).SingleOrDefaultAsync(ct);
        return source is not null &&
            await IsClosedDesignSourceAsync(source.SourceEntityType, source.SourceRecordId, ct);
    }

    private static DesignProjectResourceType? DesignSourceType(string? sourceType) => sourceType switch
    {
        nameof(ConceptOption) => DesignProjectResourceType.ConceptOption,
        nameof(BasicDesignDoc) => DesignProjectResourceType.BasicDesignDoc,
        nameof(ShopDrawing) => DesignProjectResourceType.ShopDrawing,
        _ => null,
    };

    public async Task<bool> CanManageDesignDocumentSourceAsync(int userId, int operationalProjectId,
        string? sourceType, long? sourceId, CancellationToken ct = default)
    {
        if (sourceId is null or <= 0 or > int.MaxValue) return false;
        var resourceType = DesignSourceType(sourceType);
        if (!resourceType.HasValue) return false;
        var designId = await ResolveDesignProjectIdAsync(resourceType.Value, (int)sourceId.Value, ct);
        return designId.HasValue && await db.DesignProjects.AnyAsync(design => design.Id == designId &&
            design.OperationalProjectId == operationalProjectId, ct) &&
            await CanManageDesignProjectAsync(userId, designId.Value, ct);
    }

    private async Task<bool> IsScheduleAdministratorAsync(int userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking()
            .Where(item => item.Id == userId && item.IsActive)
            .Select(item => new
            {
                item.Role,
                item.RoleEntityId,
                RoleCode = item.RoleEntity == null ? null : item.RoleEntity.Code,
                RoleIsSystem = item.RoleEntity != null && item.RoleEntity.IsSystem,
                RoleIsActive = item.RoleEntity != null && item.RoleEntity.IsActive,
            })
            .SingleOrDefaultAsync(ct);
        if (user is null) return false;

        if (user.RoleEntityId.HasValue)
        {
            return user.RoleIsSystem && user.RoleIsActive &&
                (string.Equals(user.RoleCode, SystemRoleCodes.Admin, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(user.RoleCode, SystemRoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase));
        }

        return user.Role is UserRole.ADMIN or UserRole.SUPER_ADMIN;
    }

    public async Task<bool> CanViewDesignProjectAsync(
        int userId,
        int designProjectId,
        CancellationToken ct = default)
    {
        if (await HasAdministrativeBypassAsync(userId, ct))
            return await db.DesignProjects.AsNoTracking().AnyAsync(project => project.Id == designProjectId, ct);
        return await AccessibleDesignProjects(userId).AnyAsync(project => project.Id == designProjectId, ct) ||
            await ReachesDelegatedRecordAsync(userId, entry => entry.DesignProjectId == designProjectId, ct);
    }

    public async Task<bool> CanOpenDesignDossierAsync(int userId, int designProjectId, CancellationToken ct = default) =>
        await permissions.HasAsync(userId, "design.projects.view", ct) &&
        await CanViewDesignProjectAsync(userId, designProjectId, ct);

    public Task<DesignProjectPermissions> GetDesignProjectPermissionsAsync(
        int userId,
        int designProjectId,
        CancellationToken ct = default) =>
        GetDesignProjectPermissionsAsync(userId, designProjectId, true, ct);

    private async Task<DesignProjectPermissions> GetDesignProjectPermissionsAsync(
        int userId,
        int designProjectId,
        bool viewAllBypass,
        CancellationToken ct)
    {
        var granted = await GetGrantedDesignProjectPermissionsAsync(userId, designProjectId, ct, viewAllBypass);
        if (!granted.CanView || !await IsDesignDossierClosedAsync(designProjectId, ct)) return granted;
        return DesignProjectPermissions.ViewOnly;
    }

    public Task<bool> IsDesignDossierClosedAsync(int designProjectId, CancellationToken ct = default) =>
        db.DesignProjects.AsNoTracking().AnyAsync(project =>
            project.Id == designProjectId && project.Status == DesignProjectStatus.Cancelled, ct);

    private async Task<DesignProjectPermissions> GetGrantedDesignProjectPermissionsAsync(
        int userId,
        int designProjectId,
        CancellationToken ct,
        bool viewAllBypass = true)
    {
        var project = await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == designProjectId)
            .Select(item => new
            {
                item.OperationalProjectId,
                item.ProjectManagerUserId,
                item.DesignLeadUserId,
                RootManagerUserId = item.OperationalProject != null
                    ? item.OperationalProject.ProjectManagerUserId
                    : null,
                RootCreatedByUserId = item.OperationalProject != null
                    ? item.OperationalProject.CreatedByUserId
                    : null,
            })
            .SingleOrDefaultAsync(ct);
        if (project is null) return DesignProjectPermissions.None;
        if (viewAllBypass && await HasAdministrativeBypassAsync(userId, ct)) return DesignProjectPermissions.Full;
        if (project.DesignLeadUserId == userId || project.ProjectManagerUserId == userId)
            return DesignProjectPermissions.Full;
        if (!project.OperationalProjectId.HasValue) return DesignProjectPermissions.None;

        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Include(member => member.Roles)
            .Include(member => member.DesignPermission)
            .Where(member => member.OperationalProjectId == project.OperationalProjectId.Value &&
                member.UserId == userId && member.EndedAt == null &&
                (member.DesignProjectId == designProjectId ||
                 member.DesignProjectId == null &&
                 member.Roles.Any(role => role.EndedAt == null && role.Scope == ProjectRoleScope.Project)))
            .ToListAsync(ct);
        if (members.Count == 0)
        {
            // The root project manager/creator may read the dossier but does
            // not automatically write in it.
            return project.RootManagerUserId == userId || project.RootCreatedByUserId == userId
                ? DesignProjectPermissions.ViewOnly
                : DesignProjectPermissions.None;
        }

        // A member scoped to this design project wins over a root-scope member.
        var member = members.FirstOrDefault(item => item.DesignProjectId == designProjectId) ?? members[0];
        return member.DesignPermission is { } permission
            ? new DesignProjectPermissions(
                permission.CanView, permission.CanCreate, permission.CanUpdate, permission.CanDelete)
            : DesignProjectPermissions.FromRoles(member.Roles, member.DesignProjectId == designProjectId);
    }

    public Task<bool> HasDesignProjectPermissionAsync(
        int userId,
        int designProjectId,
        DesignProjectAction action,
        CancellationToken ct = default,
        string? disciplineCode = null) =>
        HasDesignPermissionAsync(userId, designProjectId, action, true, ct, disciplineCode);

    public Task<bool> HasDesignTeamPermissionAsync(
        int userId,
        int designProjectId,
        DesignProjectAction action,
        CancellationToken ct = default) =>
        HasDesignPermissionAsync(userId, designProjectId, action, false, ct, null);

    private async Task<bool> HasDesignPermissionAsync(
        int userId,
        int designProjectId,
        DesignProjectAction action,
        bool viewAllBypass,
        CancellationToken ct,
        string? disciplineCode)
    {
        var permissions = await GetDesignProjectPermissionsAsync(userId, designProjectId, viewAllBypass, ct);
        var allowed = action switch
        {
            DesignProjectAction.View => permissions.CanView,
            DesignProjectAction.Create => permissions.CanCreate,
            DesignProjectAction.Update => permissions.CanUpdate,
            DesignProjectAction.Delete => permissions.CanDelete,
            _ => false,
        };
        if (!allowed) return false;
        if (action == DesignProjectAction.View) return true;

        var disciplines = await GetAccessibleDesignDisciplinesAsync(userId, designProjectId, ct);
        return disciplines is null ||
            disciplineCode is not null && disciplines.Contains(disciplineCode);
    }

    public async Task<bool> CanManageDesignProjectTeamAsync(
        int userId,
        int designProjectId,
        CancellationToken ct = default)
    {
        var project = await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == designProjectId)
            .Select(item => new
            {
                item.OperationalProjectId,
                item.ProjectManagerUserId,
                item.DesignLeadUserId,
            })
            .SingleOrDefaultAsync(ct);
        if (project is null || await IsDesignDossierClosedAsync(designProjectId, ct)) return false;
        if (await HasAdministrativeBypassAsync(userId, ct)) return true;
        if (project.DesignLeadUserId == userId || project.ProjectManagerUserId == userId) return true;
        if (!project.OperationalProjectId.HasValue) return false;

        return await db.OperationalProjectMembers.AsNoTracking().AnyAsync(member =>
            member.OperationalProjectId == project.OperationalProjectId.Value &&
            (member.DesignProjectId == designProjectId ||
             member.DesignProjectId == null &&
             member.Roles.Any(role => role.EndedAt == null && role.Scope == ProjectRoleScope.Project)) &&
            member.UserId == userId && member.EndedAt == null &&
            member.Roles.Any(role => role.EndedAt == null &&
                (role.RoleCode == ProjectTeamRoleCode.DesignLead ||
                 role.RoleCode == ProjectTeamRoleCode.ProjectManager) &&
                (role.Scope == ProjectRoleScope.Project ||
                 role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design")), ct);
    }

    public Task<bool> CanManageDesignProjectAsync(
        int userId,
        int designProjectId,
        CancellationToken ct = default,
        string? disciplineCode = null) =>
        HasDesignProjectPermissionAsync(userId, designProjectId, DesignProjectAction.Update, ct, disciplineCode);

    public async Task<bool> CanHardDeleteDesignProjectAsync(
        int userId,
        int designProjectId,
        CancellationToken ct = default) =>
        (await GetGrantedDesignProjectPermissionsAsync(userId, designProjectId, ct)).CanUpdate &&
        await GetAccessibleDesignDisciplinesAsync(userId, designProjectId, ct) is null;

    public async Task<bool> CanApproveDesignProjectAsync(
        int userId,
        int designProjectId,
        CancellationToken ct = default,
        string? disciplineCode = null) =>
        !await IsDesignDossierClosedAsync(designProjectId, ct) &&
        (await permissions.HasAsync(userId, DesignProjectGrants.ManageAll, ct) ||
         await HasDesignPermissionAsync(userId, designProjectId, DesignProjectAction.Update, false, ct, disciplineCode) &&
         await IsDesignLeadAsync(userId, designProjectId, disciplineCode, ct));

    public async Task<bool> CanViewDesignResourceAsync(
        int userId,
        DesignProjectResourceType resourceType,
        int resourceId,
        CancellationToken ct = default)
    {
        var projectId = await ResolveDesignProjectIdAsync(resourceType, resourceId, ct);
        if (!projectId.HasValue || !await CanViewDesignProjectAsync(userId, projectId.Value, ct)) return false;
        var disciplineCode = await ResolveDesignDisciplineAsync(resourceType, resourceId, ct);
        var disciplines = await GetAccessibleDesignDisciplinesAsync(userId, projectId.Value, ct);
        return disciplines is null || disciplineCode is not null && disciplines.Contains(disciplineCode);
    }

    public async Task<bool> CanViewIfcReleaseAsync(int userId, int releaseId, CancellationToken ct = default)
    {
        if (await CanViewDesignResourceAsync(userId, DesignProjectResourceType.IfcRelease, releaseId, ct)) return true;
        bool Matches(PendingApprovalService.Entry entry) =>
            entry.Item.Source == PendingApprovalSources.IfcRelease && entry.Key == releaseId;
        // The person a packet waits for, and their delegate, may read it until it stops waiting for them.
        if (pending is not null &&
            (await pending.WaitingForAsync(userId, [PendingApprovalSources.IfcRelease], ct)).Any(Matches)) return true;
        return await ReachesDelegatedRecordAsync(userId, Matches, ct);
    }

    public async Task<bool> CanManageDesignResourceAsync(
        int userId,
        DesignProjectResourceType resourceType,
        int resourceId,
        CancellationToken ct = default)
    {
        var projectId = await ResolveDesignProjectIdAsync(resourceType, resourceId, ct);
        if (!projectId.HasValue) return false;
        var disciplineCode = await ResolveDesignDisciplineAsync(resourceType, resourceId, ct);
        return await HasDesignProjectPermissionAsync(
            userId, projectId.Value, DesignProjectAction.Update, ct, disciplineCode);
    }

    public async Task<bool> CanWriteDesignResourceAsync(
        int userId,
        DesignProjectResourceType resourceType,
        int resourceId,
        DesignProjectAction action,
        CancellationToken ct = default)
    {
        var projectId = await ResolveDesignProjectIdAsync(resourceType, resourceId, ct);
        if (!projectId.HasValue) return false;
        var disciplineCode = await ResolveDesignDisciplineAsync(resourceType, resourceId, ct);
        return await HasDesignProjectPermissionAsync(userId, projectId.Value, action, ct, disciplineCode);
    }

    public async Task<bool> CanApproveDesignResourceAsync(
        int userId,
        DesignProjectResourceType resourceType,
        int resourceId,
        CancellationToken ct = default)
    {
        var projectId = await ResolveDesignProjectIdAsync(resourceType, resourceId, ct);
        if (!projectId.HasValue) return false;
        var disciplineCode = await ResolveDesignDisciplineAsync(resourceType, resourceId, ct);
        return await CanApproveDesignProjectAsync(userId, projectId.Value, ct, disciplineCode);
    }

    public Task<bool> HasAdministrativeBypassAsync(int userId, CancellationToken ct = default) =>
        permissions.HasAsync(userId, "operations.projects.view.all", ct);

    public async Task<IReadOnlySet<int>> GetAccessibleOperationalProjectIdsAsync(
        int userId,
        CancellationToken ct = default)
    {
        if (await HasAdministrativeBypassAsync(userId, ct))
        {
            return (await db.OperationalProjects.AsNoTracking()
                .Select(project => project.Id)
                .ToListAsync(ct))
                .ToHashSet();
        }

        return (await TeamProjects(userId).Select(project => project.Id).ToListAsync(ct)).ToHashSet();
    }

    private IQueryable<OperationalProject> TeamProjects(int userId) => TeamProjects(db, userId);

    /// <summary>Projects whose team the user is on: PM, creator or active member (Q-16 construction access).</summary>
    // No AsNoTracking here: inside a write query's filter it would stop EF tracking the records being changed.
    public static IQueryable<OperationalProject> TeamProjects(AppDbContext db, int userId) =>
        db.OperationalProjects.Where(project => project.ProjectManagerUserId == userId ||
            project.CreatedByUserId == userId ||
            project.TeamMembers.Any(member => member.UserId == userId && member.EndedAt == null));

    public async Task<bool> CanAccessConstructionProjectsAsync(int userId, IEnumerable<int> operationalProjectIds,
        CancellationToken ct = default, string? viewAllPermission = null)
    {
        var wanted = operationalProjectIds.Distinct().ToList();
        if (wanted.Count == 0 ||
            await permissions.HasAsync(userId, viewAllPermission ?? ConstructionProjectKey.ProjectsViewAll, ct)) return true;
        return await TeamProjects(userId).CountAsync(project => wanted.Contains(project.Id), ct) == wanted.Count;
    }

    public async Task<IReadOnlySet<int>> GetConstructionTaskAssigneeIdsAsync(int operationalProjectId,
        CancellationToken ct = default)
    {
        var candidates = await GetConstructionAssigneeIdsAsync(operationalProjectId, ct);
        var viewers = await permissions.FilterByRolePermissionAsync(candidates.ToList(), ConstructionProjectKey.TasksView, ct);
        return viewers.ToHashSet();
    }

    public async Task<IReadOnlySet<int>> GetConstructionAssigneeIdsAsync(int operationalProjectId,
        CancellationToken ct = default, string? viewAllPermission = null)
    {
        var people = await db.Users.AsNoTracking().Where(user => user.IsActive).Select(user => user.Id).ToListAsync(ct);
        var viewAll = await permissions.FilterByRolePermissionAsync(people,
            viewAllPermission ?? ConstructionProjectKey.ProjectsViewAll, ct);
        // Same people as TeamProjects.
        var team = await db.Users.AsNoTracking().Where(user => user.IsActive && db.OperationalProjects.Any(project =>
                project.Id == operationalProjectId && (project.ProjectManagerUserId == user.Id ||
                    project.CreatedByUserId == user.Id ||
                    project.TeamMembers.Any(member => member.UserId == user.Id && member.EndedAt == null))))
            .Select(user => user.Id).ToListAsync(ct);
        return viewAll.Concat(team).ToHashSet();
    }

    public async Task<bool> CanAccessConstructionRecordsAsync(int userId, ConstructionRecordType recordType,
        IEnumerable<int> recordIds, CancellationToken ct = default)
    {
        var ids = recordIds.Distinct().ToList();
        if (ids.Count == 0) return true;
        var projectIds = recordType switch
        {
            ConstructionRecordType.ConstructionTask => await db.ConstructionTasks.AsNoTracking()
                .Where(item => ids.Contains(item.Id)).Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct),
            ConstructionRecordType.SiteDiary => await db.SiteDiaries.AsNoTracking()
                .Where(item => ids.Contains(item.Id)).Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct),
            ConstructionRecordType.PunchItem => await db.PunchItems.AsNoTracking()
                .Where(item => ids.Contains(item.Id)).Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct),
            ConstructionRecordType.AcceptanceRecord => await db.AcceptanceRecords.AsNoTracking()
                .Where(item => ids.Contains(item.Id)).Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct),
            ConstructionRecordType.AsBuiltDocument => await db.AsBuiltDocuments.AsNoTracking()
                .Where(item => ids.Contains(item.Id)).Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct),
            ConstructionRecordType.HandoverRecord => await db.HandoverRecords.AsNoTracking()
                .Where(item => ids.Contains(item.Id)).Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct),
            _ => throw new ArgumentOutOfRangeException(nameof(recordType), recordType, null),
        };
        return await CanAccessConstructionProjectsAsync(userId, projectIds, ct, ConstructionProjectKey.ViewAllPermission(recordType));
    }

    public async Task<int?> ResolveConstructionCreateProjectIdAsync(int? operationalProjectId, int? designProjectId,
        CancellationToken ct = default) =>
        operationalProjectId ?? (designProjectId is { } dossierId
            ? await db.DesignProjects.AsNoTracking().Where(project => project.Id == dossierId)
                .Select(project => project.OperationalProjectId).SingleOrDefaultAsync(ct)
            : null);

    public async Task<IReadOnlySet<int>> GetAccessibleDesignProjectIdsAsync(
        int userId,
        CancellationToken ct = default)
    {
        if (await HasAdministrativeBypassAsync(userId, ct))
        {
            return (await db.DesignProjects.AsNoTracking()
                .Select(project => project.Id)
                .ToListAsync(ct))
                .ToHashSet();
        }

        return (await AccessibleDesignProjects(userId).Select(project => project.Id).ToListAsync(ct))
            .ToHashSet();
    }

    private IQueryable<DesignProject> AccessibleDesignProjects(int userId) =>
        db.DesignProjects.AsNoTracking().Where(project =>
            project.ProjectManagerUserId == userId || project.DesignLeadUserId == userId ||
            project.OperationalProject != null &&
            // A dossier-specific revocation takes precedence over root access.
            !project.OperationalProject.TeamMembers.Any(member =>
                member.UserId == userId && member.EndedAt == null &&
                member.DesignProjectId == project.Id && member.DesignPermission != null &&
                !member.DesignPermission.CanView) &&
            (project.OperationalProject.ProjectManagerUserId == userId ||
             project.OperationalProject.CreatedByUserId == userId ||
             project.OperationalProject.TeamMembers.Any(member =>
                 member.UserId == userId && member.EndedAt == null &&
                 (member.DesignProjectId == project.Id || member.DesignProjectId == null &&
                     member.Roles.Any(role => role.EndedAt == null && role.Scope == ProjectRoleScope.Project)) &&
                 (member.DesignPermission == null || member.DesignPermission.CanView))));

    public async Task<int?> ResolveDesignCreateOperationalProjectIdAsync(
        int? operationalProjectId,
        int? contractId,
        CancellationToken ct = default)
    {
        if (operationalProjectId.HasValue || !contractId.HasValue)
        {
            return operationalProjectId;
        }

        return await db.Contracts.AsNoTracking()
            .Where(contract => contract.Id == contractId.Value)
            .Select(contract => contract.OperationalProjectId)
            .SingleOrDefaultAsync(ct);
    }

    public async Task<int?> ResolveDesignProjectIdAsync(
        DesignProjectResourceType resourceType,
        int resourceId,
        CancellationToken ct = default)
    {
        var resolved = await ResolveDesignProjectIdsAsync(resourceType, [resourceId], ct);
        return resolved.GetValueOrDefault(resourceId);
    }

    public async Task<IReadOnlyDictionary<int, int>> ResolveDesignProjectIdsAsync(
        DesignProjectResourceType resourceType,
        IEnumerable<int> resourceIds,
        CancellationToken ct = default)
    {
        var ids = resourceIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, int>();

        return resourceType switch
        {
            DesignProjectResourceType.ConceptOption => await db.ConceptOptions.AsNoTracking()
                .Where(item => ids.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct),
            DesignProjectResourceType.BasicDesignDoc => await db.BasicDesignDocs.AsNoTracking()
                .Where(item => ids.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct),
            DesignProjectResourceType.ShopDrawing => await db.ShopDrawings.AsNoTracking()
                .Where(item => ids.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct),
            DesignProjectResourceType.DrawingRevision => await ResolveRevisionProjectIdsAsync(ids, ct),
            DesignProjectResourceType.IfcRelease => await db.IfcReleases.AsNoTracking()
                .Where(item => ids.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct),
            DesignProjectResourceType.IfcReleaseItem => await (
                    from item in db.IfcReleaseItems.AsNoTracking()
                    join release in db.IfcReleases.AsNoTracking()
                        on item.IfcReleaseId equals release.Id
                    where ids.Contains(item.Id)
                    select new { item.Id, release.DesignProjectId })
                .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct),
            DesignProjectResourceType.IfcReleaseRecipient => await (
                    from recipient in db.IfcReleaseRecipients.AsNoTracking()
                    join release in db.IfcReleases.AsNoTracking()
                        on recipient.IfcReleaseId equals release.Id
                    where ids.Contains(recipient.Id)
                    select new { recipient.Id, release.DesignProjectId })
                .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct),
            DesignProjectResourceType.PermitChecklistItem => await db.PermitChecklistItems.AsNoTracking()
                .Where(item => ids.Contains(item.Id) && item.DesignProjectId.HasValue)
                .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId!.Value, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(resourceType), resourceType, null),
        };
    }

    public async Task<string?> ResolveDesignDisciplineAsync(
        DesignProjectResourceType resourceType,
        int resourceId,
        CancellationToken ct = default) => resourceType switch
        {
            DesignProjectResourceType.BasicDesignDoc => await db.BasicDesignDocs.AsNoTracking()
                .Where(item => item.Id == resourceId)
                .Select(item => item.DisciplineCode)
                .SingleOrDefaultAsync(ct),
            DesignProjectResourceType.ShopDrawing => await db.ShopDrawings.AsNoTracking()
                .Where(item => item.Id == resourceId)
                .Select(item => item.DisciplineCode)
                .SingleOrDefaultAsync(ct),
            DesignProjectResourceType.DrawingRevision => await ResolveRevisionDisciplineAsync(resourceId, ct),
            _ => null,
        };

    public async Task<IReadOnlySet<string>?> GetAccessibleDesignDisciplinesAsync(
        int userId,
        int designProjectId,
        CancellationToken ct = default)
    {
        if (await HasAdministrativeBypassAsync(userId, ct)) return null;
        var project = await db.DesignProjects.AsNoTracking()
            .Where(project => project.Id == designProjectId)
            .Select(project => new
            {
                project.OperationalProjectId,
                project.ProjectManagerUserId,
                project.DesignLeadUserId,
                OperationalProjectManagerUserId = project.OperationalProject != null
                    ? project.OperationalProject.ProjectManagerUserId
                    : null,
                OperationalProjectCreatedByUserId = project.OperationalProject != null
                    ? project.OperationalProject.CreatedByUserId
                    : null,
            })
            .SingleOrDefaultAsync(ct);
        if (project is null || !project.OperationalProjectId.HasValue) return null;
        if (project.ProjectManagerUserId == userId || project.DesignLeadUserId == userId ||
            project.OperationalProjectManagerUserId == userId ||
            project.OperationalProjectCreatedByUserId == userId) return null;

        var roles = await db.OperationalProjectMemberRoles.AsNoTracking()
            .Where(role => role.Member.OperationalProjectId == project.OperationalProjectId.Value &&
                (role.Member.DesignProjectId == designProjectId || role.Member.DesignProjectId == null &&
                    role.Scope == ProjectRoleScope.Project) &&
                role.Member.UserId == userId && role.Member.EndedAt == null && role.EndedAt == null)
            .Select(role => new { role.Scope, role.ScopeValue })
            .ToListAsync(ct);
        if (roles.Any(role => role.Scope == ProjectRoleScope.Project ||
            role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design")) return null;

        var disciplines = roles
            .Where(role => role.Scope == ProjectRoleScope.Discipline && role.ScopeValue != null)
            .Select(role => role.ScopeValue!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A delegate on none of the dossier's disciplines reads it whole while a task waits.
        if (disciplines.Count == 0 &&
            await ReachesDelegatedRecordAsync(userId, entry => entry.DesignProjectId == designProjectId, ct))
            return null;
        return disciplines;
    }

    private async Task<string?> ResolveRevisionDisciplineAsync(int revisionId, CancellationToken ct)
    {
        var revision = await db.DrawingRevisions.AsNoTracking()
            .Where(item => item.Id == revisionId)
            .Select(item => new { item.TargetType, item.TargetId })
            .SingleOrDefaultAsync(ct);
        if (revision is null) return null;
        return revision.TargetType == DrawingRevisionTargetType.BasicDesignDoc
            ? await ResolveDesignDisciplineAsync(DesignProjectResourceType.BasicDesignDoc, revision.TargetId, ct)
            : await ResolveDesignDisciplineAsync(DesignProjectResourceType.ShopDrawing, revision.TargetId, ct);
    }

    private async Task<IReadOnlyDictionary<int, int>> ResolveRevisionProjectIdsAsync(
        IReadOnlyCollection<int> revisionIds,
        CancellationToken ct)
    {
        var revisions = await db.DrawingRevisions.AsNoTracking()
            .Where(revision => revisionIds.Contains(revision.Id))
            .Select(revision => new { revision.Id, revision.TargetType, revision.TargetId })
            .ToListAsync(ct);
        var basicTargetIds = revisions
            .Where(revision => revision.TargetType == DrawingRevisionTargetType.BasicDesignDoc)
            .Select(revision => revision.TargetId)
            .Distinct()
            .ToList();
        var shopTargetIds = revisions
            .Where(revision => revision.TargetType == DrawingRevisionTargetType.ShopDrawing)
            .Select(revision => revision.TargetId)
            .Distinct()
            .ToList();
        var basicProjects = await db.BasicDesignDocs.AsNoTracking()
            .Where(item => basicTargetIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct);
        var shopProjects = await db.ShopDrawings.AsNoTracking()
            .Where(item => shopTargetIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.DesignProjectId, ct);

        return revisions
            .Select(revision => new
            {
                revision.Id,
                DesignProjectId = revision.TargetType == DrawingRevisionTargetType.BasicDesignDoc
                    ? basicProjects.GetValueOrDefault(revision.TargetId)
                    : shopProjects.GetValueOrDefault(revision.TargetId),
            })
            .Where(item => item.DesignProjectId != 0)
            .ToDictionary(item => item.Id, item => item.DesignProjectId);
    }

    private async Task<bool> IsDesignLeadAsync(
        int userId,
        int designProjectId,
        string? disciplineCode,
        CancellationToken ct)
    {
        var project = await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == designProjectId)
            .Select(item => new
            {
                item.OperationalProjectId,
                item.ProjectManagerUserId,
                item.DesignLeadUserId,
            })
            .SingleOrDefaultAsync(ct);
        if (project is null) return false;
        if (project.DesignLeadUserId == userId) return true;
        if (!project.OperationalProjectId.HasValue) return false;

        return await db.OperationalProjectMembers.AsNoTracking().AnyAsync(member =>
            member.OperationalProjectId == project.OperationalProjectId.Value &&
            (member.DesignProjectId == designProjectId || member.DesignProjectId == null &&
                member.Roles.Any(role => role.EndedAt == null && role.Scope == ProjectRoleScope.Project)) &&
            member.UserId == userId && member.EndedAt == null &&
            member.Roles.Any(role => role.EndedAt == null &&
                role.RoleCode == ProjectTeamRoleCode.DesignLead &&
                (role.Scope == ProjectRoleScope.Project ||
                 role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design" ||
                 role.Scope == ProjectRoleScope.Discipline && disciplineCode != null &&
                 role.ScopeValue == disciplineCode)), ct);
    }
}
