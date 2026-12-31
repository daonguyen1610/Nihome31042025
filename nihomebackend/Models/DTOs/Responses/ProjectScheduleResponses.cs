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
    /// <summary>
    /// Open tasks outside their item (FR-077): read live for a draft or pending version, from the publication
    /// snapshot for a published one. Null when an older version has no snapshot.
    /// </summary>
    public List<NihomeBackend.Services.ScheduleFrameWarning>? LinkedTaskWarnings { get; set; }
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

/// <summary>Plan against actual for the published master schedule (issue #644). Percent values are 0 to 100.</summary>
public sealed class ProjectScheduleProgressResponse
{
    public DateOnly AsOfDate { get; set; }
    public int RevisionVersion { get; set; }
    public decimal ThresholdPercent { get; set; }
    public int LeafCount { get; set; }
    public int LinkedLeafCount { get; set; }
    /// <summary>Linked work that sits on a milestone, a parent item or an item outside the published version.</summary>
    public int UncountedWorkCount { get; set; }
    public decimal? PlanPercent { get; set; }
    public decimal? ActualPercent { get; set; }
    public decimal? DelayPercent { get; set; }
    /// <summary>NotPublished, NoData, Early, OnTrack or Delayed.</summary>
    public string Status { get; set; } = string.Empty;
    public ProjectScheduleQuantityResponse Quantity { get; set; } = new();
    public ProjectScheduleContractComparisonResponse Contract { get; set; } = new();
    public List<ProjectScheduleProgressRowResponse> Rows { get; set; } = new();
    /// <summary>Design, site and department plans under the master schedule (spec 001 FR-104).</summary>
    public List<ProjectScheduleSubPlanResponse> SubPlans { get; set; } = new();
    /// <summary>Open tasks that end after their item.</summary>
    public int OverrunTaskCount { get; set; }
    /// <summary>Open tasks that still need a date change or an explanation.</summary>
    public int NeedsActionCount { get; set; }
}

public sealed class ProjectScheduleQuantityResponse
{
    /// <summary>Hidden (no QS view right), NoApprovedBoq, NoData (no approved batch to count) or Ready.</summary>
    public string State { get; set; } = "Hidden";
    public decimal? Percent { get; set; }
    public int UnmatchedCodeCount { get; set; }
    /// <summary>A QS batch is approved, even when none of its lines can be counted.</summary>
    public bool HasApprovedWork { get; set; }
}

public sealed class ProjectScheduleContractComparisonResponse
{
    public DateOnly? ProjectEndDate { get; set; }
    public DateOnly ScheduleEndDate { get; set; }
    /// <summary>Schedule end minus contract end in days; positive is late. Null without a contract deadline.</summary>
    public int? DaysDifference { get; set; }
}

public sealed class ProjectScheduleSubPlanResponse
{
    /// <summary>"design", "construction" or "department:{id}".</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>Design, Construction or Department.</summary>
    public string Kind { get; set; } = string.Empty;
    public string? DepartmentLabelKey { get; set; }
    /// <summary>Work on a counted item.</summary>
    public int LinkedCount { get; set; }
    /// <summary>Null when the sub-plan has no work on a counted item.</summary>
    public decimal? ActualPercent { get; set; }
    /// <summary>Work on a milestone, a parent item or an item outside the published version.</summary>
    public int UncountedCount { get; set; }
    /// <summary>Open work past its planned end, linked or not.</summary>
    public int OverdueCount { get; set; }
    public int UnlinkedOpenCount { get; set; }
}

public sealed class ProjectScheduleProgressRowResponse
{
    public List<string> SubPlanKeys { get; set; } = new();
    public Guid NodeId { get; set; }
    public string WbsCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateOnly PlannedStart { get; set; }
    public DateOnly PlannedEnd { get; set; }
    public decimal PlanPercent { get; set; }
    public decimal? ActualPercent { get; set; }
    public decimal? DelayPercent { get; set; }
    /// <summary>Unlinked, Early, OnTrack or Delayed.</summary>
    public string Status { get; set; } = string.Empty;
    public int LinkedCount { get; set; }
    public int OverrunCount { get; set; }
}

public sealed record ProjectScheduleLinkedWorkResponse(string Source, int Id, string Title, string? OwnerName,
    int ProgressPercent, string Status, string Href, DateOnly? PlannedStart = null, DateOnly? PlannedEnd = null,
    int? ParentId = null, ScheduleFrameResponse? ScheduleFrame = null);

/// <summary>Where an open task sits against its master-schedule item.</summary>
public sealed class ScheduleFrameResponse
{
    public string WbsCode { get; set; } = string.Empty;
    public DateOnly ItemStart { get; set; }
    public DateOnly ItemEnd { get; set; }
    public bool StartsBeforeItem { get; set; }
    /// <summary>Inside, OverrunExplained, OverrunUnexplained or OutsideFrame.</summary>
    public string OverrunState { get; set; } = string.Empty;
    public int DaysOver { get; set; }
    public string? LastReason { get; set; }
}

public sealed class ScheduleOverrunResponse
{
    public long Id { get; set; }
    public string WbsCode { get; set; } = string.Empty;
    public int RevisionVersion { get; set; }
    public DateOnly ItemEnd { get; set; }
    public DateOnly? PreviousTaskEnd { get; set; }
    public DateOnly TaskEnd { get; set; }
    public int DaysOver { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string RecordedByName { get; set; } = string.Empty;
    public DateTime RecordedAt { get; set; }
}
