namespace NihomeBackend.Models;

public class OperationalProjectMember : IConcurrencyTracked
{
    public int? DesignProjectId { get; set; }
    public DesignProject? DesignProject { get; set; }
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public string Position { get; set; } = string.Empty;
    public int? ReportsToMemberId { get; set; }
    public OperationalProjectMember? ReportsToMember { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string Source { get; set; } = "Manual";
    public string? SourceReference { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<OperationalProjectMemberRole> Roles { get; set; } = new();
    public List<OperationalProjectAssignment> Assignments { get; set; } = new();
    public DesignProjectMemberPermission? DesignPermission { get; set; }
}

/// <summary>
/// Per-member View/Create/Update/Delete rights for a design dossier. The design
/// lead/manager edits these from the Members tab so dossier rights no longer
/// depend on an administrator granting global permission codes. Approvals and
/// IFC release stay role-based.
/// </summary>
public class DesignProjectMemberPermission
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public OperationalProjectMember Member { get; set; } = null!;
    public bool CanView { get; set; }
    public bool CanCreate { get; set; }
    public bool CanUpdate { get; set; }
    public bool CanDelete { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
}

public class OperationalProjectMemberRole
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public OperationalProjectMember Member { get; set; } = null!;
    public ProjectTeamRoleCode RoleCode { get; set; }
    public ProjectRoleScope Scope { get; set; } = ProjectRoleScope.Project;
    public string? ScopeValue { get; set; }
    public string Source { get; set; } = "Manual";
    public string? SourceReference { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
}

public class OperationalProjectAssignment : IConcurrencyTracked
{
    public int Id { get; set; }
    public int? PreviousAssignmentId { get; set; }
    public int? ParentAssignmentId { get; set; }
    public OperationalProjectAssignment? ParentAssignment { get; set; }
    public List<OperationalProjectAssignment> Children { get; set; } = new();
    public List<OperationalProjectAssignmentAttachment> Attachments { get; set; } = new();
    public List<OperationalProjectAssignmentComment> Comments { get; set; } = new();
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public string WorkKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string? Discipline { get; set; }
    public string? ParallelGroup { get; set; }
    public int AssigneeMemberId { get; set; }
    public OperationalProjectMember AssigneeMember { get; set; } = null!;
    public int? ManagerMemberId { get; set; }
    public OperationalProjectMember? ManagerMember { get; set; }
    public ProjectAssignmentStatus Status { get; set; } = ProjectAssignmentStatus.Planned;
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public class OperationalProjectTeamHistory
{
    public long Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public string EntityType { get; set; } = string.Empty;
    public int EntityId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string SnapshotJson { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    public int ChangedByUserId { get; set; }
    public ApplicationUser ChangedByUser { get; set; } = null!;
}

/// <summary>The kinds of row in a project's change history. The history screen translates each one, so a new kind needs its texts.</summary>
// translation-keys: designProjects.team.history.entity.
public static class ProjectHistoryEntity
{
    public const string Project = "Project";
    public const string ProjectCode = "ProjectCode";
    public const string Member = "Member";
    public const string MemberPermissions = "MemberPermissions";
    public const string Assignment = "Assignment";
    public const string LegacyTeamSync = "LegacyTeamSync";
}

/// <summary>What happened to a history row's record; see <see cref="ProjectHistoryEntity"/>.</summary>
// translation-keys: designProjects.team.history.action.
public static class ProjectHistoryAction
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Reassigned = "Reassigned";
    public const string Ended = "Ended";
    public const string Synchronized = "Synchronized";
    public const string Renamed = "Renamed";
    public const string Reopened = "Reopened";
    public const string Cancelled = "Cancelled";
}

public enum ProjectTeamRoleCode
{
    ProjectManager = 0,
    DesignLead = 1,
    Architect = 2,
    StructuralEngineer = 3,
    MepEngineer = 4,
    InteriorDesigner = 5,
    LegalOfficer = 6,
    SiteEngineer = 7,
    QuantitySurveyor = 8,
    Observer = 9,
}

public enum ProjectRoleScope
{
    Project = 0,
    Module = 1,
    Discipline = 2,
}

public enum ProjectAssignmentStatus
{
    Planned = 0,
    InProgress = 1,
    Completed = 2,
    Cancelled = 3,
    Reassigned = 4,
}
