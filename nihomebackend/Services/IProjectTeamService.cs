using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IProjectAccessService
{
    /// <summary>A closed design dossier is read-only for everyone, whatever rights they hold elsewhere.</summary>
    Task<bool> IsDesignDossierClosedAsync(int designProjectId, CancellationToken ct = default);
    /// <summary>Whether a design record that a project document belongs to sits in a closed dossier.</summary>
    Task<bool> IsClosedDesignSourceAsync(string? sourceType, long? sourceId, CancellationToken ct = default);
    Task<bool> IsClosedDesignDocumentAsync(long documentId, CancellationToken ct = default);
    Task<bool> CanViewOperationalProjectAsync(int userId, int projectId, CancellationToken ct = default);
    Task<bool> CanViewOperationalProjectDirectlyAsync(int userId, int projectId, CancellationToken ct = default);
    Task<bool> CanReadContractAsync(int userId, int contractId, CancellationToken ct = default);
    /// <summary>
    /// Whether the user may read a contract they do not own: all contracts, its project, the matching
    /// direction portfolio, or (with <paramref name="includeReviewers"/>) its review chain and their delegates.
    /// </summary>
    Task<bool> CanReadContractAcrossOwnersAsync(int userId, int contractId, CancellationToken ct = default,
        bool includeReviewers = true);
    Task<IReadOnlySet<int>> ReceiptContractIdsAsync(int userId, IReadOnlyCollection<Contract> contracts,
        CancellationToken ct);
    Task<bool> CanViewQsBatchAsync(int userId, int projectId, int? batchId, CancellationToken ct = default);
    /// <summary>
    /// Whether a running approval delegation lets the user reach a record that waits for the person they
    /// decide for: reading it, and its decide endpoint. See <c>ProjectAccessService</c>.
    /// </summary>
    Task<bool> ReachesDelegatedRecordAsync(int userId, Func<PendingApprovalService.Entry, bool> record,
        CancellationToken ct = default);
    /// <summary>
    /// Whether the user may open the project's own page: project view, and all projects or being
    /// its manager, creator or an active team member (the project page's rule, in one query).
    /// </summary>
    Task<bool> CanOpenProjectPageAsync(int userId, int projectId, CancellationToken ct = default);
    /// <summary>The projects among <paramref name="projectIds"/> whose page the user may open, in one query.</summary>
    Task<IReadOnlySet<int>> OpenableProjectIdsAsync(int userId, IReadOnlyCollection<int> projectIds, CancellationToken ct = default);
    Task<bool> CanManageTeamAsync(int userId, int projectId, CancellationToken ct = default);
    Task<bool> CanManageDesignScheduleAsync(int userId, int projectId, CancellationToken ct = default);
    Task<bool> CanManageDesignDocumentsAsync(int userId, int operationalProjectId, CancellationToken ct = default);
    Task<bool> CanManageDesignDocumentSourceAsync(int userId, int operationalProjectId, string? sourceType, long? sourceId, CancellationToken ct = default);
    Task<bool> CanManageDesignDocumentAsync(int userId, int operationalProjectId, long documentId, CancellationToken ct = default);
    Task<bool> CanViewDesignProjectAsync(int userId, int designProjectId, CancellationToken ct = default);
    Task<bool> CanOpenDesignDossierAsync(int userId, int designProjectId, CancellationToken ct = default);
    Task<DesignProjectPermissions> GetDesignProjectPermissionsAsync(int userId, int designProjectId, CancellationToken ct = default);
    Task<bool> HasDesignProjectPermissionAsync(int userId, int designProjectId, DesignProjectAction action, CancellationToken ct = default, string? disciplineCode = null);
    /// <summary>Like <see cref="HasDesignProjectPermissionAsync"/> but counts only the Chủ nhiệm, the Chủ trì and the dossier team, not holders of the all-projects view permission.</summary>
    Task<bool> HasDesignTeamPermissionAsync(int userId, int designProjectId, DesignProjectAction action, CancellationToken ct = default);
    Task<bool> CanManageDesignProjectTeamAsync(int userId, int designProjectId, CancellationToken ct = default);
    Task<bool> CanManageDesignProjectAsync(int userId, int designProjectId, CancellationToken ct = default, string? disciplineCode = null);
    /// <summary>Whether the user may delete the dossier for good. Unlike <see cref="CanManageDesignProjectAsync"/>, a closed (cancelled) dossier still counts.</summary>
    Task<bool> CanHardDeleteDesignProjectAsync(int userId, int designProjectId, CancellationToken ct = default);
    Task<bool> CanApproveDesignProjectAsync(int userId, int designProjectId, CancellationToken ct = default, string? disciplineCode = null);
    Task<bool> CanViewDesignResourceAsync(int userId, DesignProjectResourceType resourceType, int resourceId, CancellationToken ct = default);
    /// <summary>Whoever may read the dossier's packet, plus the person it waits for now and their delegate.</summary>
    Task<bool> CanViewIfcReleaseAsync(int userId, int releaseId, CancellationToken ct = default);
    Task<bool> CanManageDesignResourceAsync(int userId, DesignProjectResourceType resourceType, int resourceId, CancellationToken ct = default);
    Task<bool> CanWriteDesignResourceAsync(int userId, DesignProjectResourceType resourceType, int resourceId, DesignProjectAction action, CancellationToken ct = default);
    Task<bool> CanApproveDesignResourceAsync(int userId, DesignProjectResourceType resourceType, int resourceId, CancellationToken ct = default);
    Task<bool> HasAdministrativeBypassAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlySet<int>> GetAccessibleOperationalProjectIdsAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlySet<int>> GetViewableOperationalProjectIdsAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlyList<PendingApprovalService.Entry>> GetDelegatedRecordsAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlySet<int>> GetAccessibleDesignProjectIdsAsync(int userId, CancellationToken ct = default);
    /// <summary>
    /// Whether the user may see construction records of these Projects (Q-16): the same rule as
    /// <see cref="GetAccessibleOperationalProjectIdsAsync"/>, without delegate or schedule-approver reach.
    /// </summary>
    /// <remarks><paramref name="viewAllPermission"/> is the permission that sees every Project; null means <c>operations.projects.view.all</c>.</remarks>
    Task<bool> CanAccessConstructionProjectsAsync(int userId, IEnumerable<int> operationalProjectIds, CancellationToken ct = default, string? viewAllPermission = null);
    /// <summary>Whether the user may see every listed record that exists; a missing id is left to the caller's 404.</summary>
    Task<bool> CanAccessConstructionRecordsAsync(int userId, ConstructionRecordType recordType, IEnumerable<int> recordIds, CancellationToken ct = default);
    /// <summary>Active people who can see the Project, so the only ones a construction record can be given to.</summary>
    Task<IReadOnlySet<int>> GetConstructionAssigneeIdsAsync(int operationalProjectId, CancellationToken ct = default, string? viewAllPermission = null);
    /// <summary>The assignees above who can also open a site task.</summary>
    Task<IReadOnlySet<int>> GetConstructionTaskAssigneeIdsAsync(int operationalProjectId, CancellationToken ct = default);
    /// <summary>
    /// The Project a new construction record asks for, used only for the access check before create: the given one,
    /// else its source dossier's. <see cref="ConstructionProjectKey.ResolveAsync"/> decides the Project and refuses a
    /// dossier of another Project, so the two can only differ on a request the service then rejects.
    /// </summary>
    Task<int?> ResolveConstructionCreateProjectIdAsync(int? operationalProjectId, int? designProjectId, CancellationToken ct = default);
    Task<int?> ResolveDesignCreateOperationalProjectIdAsync(int? operationalProjectId, int? contractId, CancellationToken ct = default);
    Task<int?> ResolveDesignProjectIdAsync(DesignProjectResourceType resourceType, int resourceId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<int, int>> ResolveDesignProjectIdsAsync(DesignProjectResourceType resourceType, IEnumerable<int> resourceIds, CancellationToken ct = default);
    Task<string?> ResolveDesignDisciplineAsync(DesignProjectResourceType resourceType, int resourceId, CancellationToken ct = default);
    Task<IReadOnlySet<string>?> GetAccessibleDesignDisciplinesAsync(int userId, int designProjectId, CancellationToken ct = default);
}

public enum DesignProjectResourceType
{
    ConceptOption,
    BasicDesignDoc,
    ShopDrawing,
    DrawingRevision,
    IfcRelease,
    IfcReleaseItem,
    IfcReleaseRecipient,
    PermitChecklistItem,
}

public enum ConstructionRecordType
{
    ConstructionTask,
    SiteDiary,
    PunchItem,
    AcceptanceRecord,
    AsBuiltDocument,
    HandoverRecord,
}

public enum DesignProjectAction
{
    View = 0,
    Create = 1,
    Update = 2,
    Delete = 3,
}

/// <summary>Effective dossier rights of one user on one design project.</summary>
public sealed record DesignProjectPermissions(bool CanView, bool CanCreate, bool CanUpdate, bool CanDelete)
{
    public static readonly DesignProjectPermissions None = new(false, false, false, false);
    public static readonly DesignProjectPermissions ViewOnly = new(true, false, false, false);
    public static readonly DesignProjectPermissions Full = new(true, true, true, true);

    /// <summary>
    /// Defaults used when a member has no explicit matrix row yet: leadership gets
    /// full rights. A member added to the dossier itself may create and update, as
    /// may a design discipline on the Project team; an Observer only views.
    /// </summary>
    public static DesignProjectPermissions FromRoles(
        IEnumerable<OperationalProjectMemberRole> memberRoles, bool dossierMember)
    {
        var roles = memberRoles.Where(role => role.EndedAt == null).ToList();
        static bool InDesignScope(OperationalProjectMemberRole role) =>
            role.Scope == ProjectRoleScope.Project ||
            role.Scope == ProjectRoleScope.Module &&
                string.Equals(role.ScopeValue, "Design", StringComparison.OrdinalIgnoreCase) ||
            role.Scope == ProjectRoleScope.Discipline;

        if (roles.Any(role => InDesignScope(role) &&
            role.RoleCode is ProjectTeamRoleCode.DesignLead or ProjectTeamRoleCode.ProjectManager))
            return Full;

        var worksOnDossier = roles.Any(role => role.RoleCode != ProjectTeamRoleCode.Observer &&
            (dossierMember || InDesignScope(role) &&
                role.RoleCode is ProjectTeamRoleCode.Architect or ProjectTeamRoleCode.StructuralEngineer
                    or ProjectTeamRoleCode.MepEngineer or ProjectTeamRoleCode.InteriorDesigner));
        return worksOnDossier ? new DesignProjectPermissions(true, true, true, false) : ViewOnly;
    }
}

public interface IProjectTeamService
{
    Task<OperationalProjectTeamResponse?> GetAsync(int projectId, int callerUserId, CancellationToken ct = default,
        int? designProjectId = null, bool includePhoneNumbers = false);
    Task<IReadOnlyList<OperationalProjectTeamHistoryResponse>?> GetHistoryAsync(int projectId, int callerUserId, CancellationToken ct = default, int? designProjectId = null);
    Task<IReadOnlyList<ProjectMemberCandidateResponse>?> GetCandidatesAsync(int projectId, int callerUserId, CancellationToken ct = default, int? designProjectId = null);
    /// <param name="callerAuthorized">The calling flow already checked the caller's right to add
    /// this member (for example a department head assigning an RFI); skips the team-manager check only.</param>
    Task<OperationalProjectMemberResponse> AddMemberAsync(int projectId, UpsertOperationalProjectMemberRequest request, int callerUserId, CancellationToken ct = default, bool callerAuthorized = false);
    Task<OperationalProjectMemberResponse?> UpdateMemberAsync(int projectId, int memberId, UpsertOperationalProjectMemberRequest request, int callerUserId, CancellationToken ct = default);
    Task<OperationalProjectMemberResponse?> UpdateMemberPermissionsAsync(int projectId, int memberId, UpdateDesignProjectMemberPermissionsRequest request, int callerUserId, CancellationToken ct = default);
    Task<OperationalProjectAssignmentResponse> AddAssignmentAsync(int projectId, UpsertOperationalProjectAssignmentRequest request, int callerUserId, CancellationToken ct = default);
    Task<OperationalProjectAssignmentResponse?> UpdateAssignmentAsync(int projectId, int assignmentId, UpsertOperationalProjectAssignmentRequest request, int callerUserId, CancellationToken ct = default);
}

public sealed class ProjectTeamOperationException(string message) : Exception(message);
