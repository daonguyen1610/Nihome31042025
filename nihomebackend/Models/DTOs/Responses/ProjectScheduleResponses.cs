namespace NihomeBackend.Models.DTOs.Responses;

public sealed class ProjectScheduleResponse
{
    public int OperationalProjectId { get; set; }
    public bool HasSignedUpstreamContract { get; set; }
    /// <summary>The contract date frame (M-04); null while no signed sale contract carries the date.</summary>
    public DateOnly? ContractStart { get; set; }
    public DateOnly? ContractEnd { get; set; }
    public int? PublishedRevisionId { get; set; }
    public List<ProjectScheduleApproverResponse> ApproverOptions { get; set; } = new();
    public List<ProjectScheduleRevisionResponse> Revisions { get; set; } = new();
}

public sealed class ProjectScheduleApproverResponse
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? RoleLabelKey { get; set; }
    public string? RoleName { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentLabelKey { get; set; }
}

public sealed class ProjectScheduleRevisionResponse
{
    public int Id { get; set; }
    public int Version { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? ChangeReason { get; set; }
    public int? ApproverUserId { get; set; }
    public string? ApproverName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public int? ReviewedByUserId { get; set; }
    public string? ReviewComment { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<ProjectScheduleItemResponse> Items { get; set; } = new();
    /// <summary>Items outside the contract frame. A warning only: it never blocks submit.</summary>
    public List<ProjectScheduleFrameWarningResponse> FrameWarnings { get; set; } = new();
}

public sealed class ProjectScheduleItemResponse
{
    public Guid NodeId { get; set; }
    public Guid? ParentNodeId { get; set; }
    public string WbsCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateOnly PlannedStart { get; set; }
    public DateOnly PlannedEnd { get; set; }
    public int SortOrder { get; set; }
    public bool IsMilestone { get; set; }
    public DateOnly? BaselineStart { get; set; }
    public DateOnly? BaselineEnd { get; set; }
    public List<ProjectScheduleLinkResponse> Predecessors { get; set; } = new();
}

public sealed record ProjectScheduleLinkResponse(Guid PredecessorNodeId, string Type, int LagDays);

public sealed record ProjectScheduleFrameWarningResponse(string WbsCode, string Title, int DaysEarly, int DaysLate);

/// <summary>An MS Project file read into draft rows; nothing is saved until the user saves.</summary>
public sealed class ProjectScheduleImportResponse
{
    public string SourceName { get; set; } = string.Empty;
    public List<ProjectScheduleItemResponse> Items { get; set; } = new();
    public List<MsProjectImportWarning> Warnings { get; set; } = new();
}

/// <summary>
/// Something the import adjusted, said by a stable code the client translates
/// (<c>scheduleUx.import.warning.{Code}</c>) with the WBS code and a value where it needs one.
/// </summary>
public sealed record MsProjectImportWarning(string Code, string Wbs, string? Value = null);
