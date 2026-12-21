namespace NihomeBackend.Models;

public enum ProjectScheduleRevisionStatus
{
    Draft = 0,
    PendingApproval = 1,
    Published = 2,
    Rejected = 3,
}

public sealed class ProjectScheduleRevision : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public int Version { get; set; }
    public ProjectScheduleRevisionStatus Status { get; set; } = ProjectScheduleRevisionStatus.Draft;
    public string? ChangeReason { get; set; }
    public int? ApproverUserId { get; set; }
    public ApplicationUser? ApproverUser { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public int? ReviewedByUserId { get; set; }
    public string? ReviewComment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public DateTime? PublishedAt { get; set; }
    /// <summary>JSON list of the open tasks outside their item when this version was published (FR-077).</summary>
    public string? PublishedFrameWarningsJson { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<ProjectScheduleItem> Items { get; set; } = new();
}

public sealed class ProjectScheduleNode
{
    public Guid Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class ProjectScheduleItem
{
    public int Id { get; set; }
    public int RevisionId { get; set; }
    public ProjectScheduleRevision Revision { get; set; } = null!;
    public Guid NodeId { get; set; }
    public ProjectScheduleNode Node { get; set; } = null!;
    public Guid? ParentNodeId { get; set; }
    public ProjectScheduleNode? ParentNode { get; set; }
    public string WbsCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateOnly PlannedStart { get; set; }
    public DateOnly PlannedEnd { get; set; }
    public int SortOrder { get; set; }
    public bool IsMilestone { get; set; }
    public DateOnly? BaselineStart { get; set; }
    public DateOnly? BaselineEnd { get; set; }
    /// <summary>JSON list of <c>{ PredecessorNodeId, Type, LagDays }</c> links within the revision.</summary>
    public string? PredecessorsJson { get; set; }
}

/// <summary>One row per Project per day: how far the published master schedule is behind or ahead (issue #644).</summary>
public sealed class ProjectScheduleProgressSnapshot : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public int RevisionId { get; set; }
    public ProjectScheduleRevision Revision { get; set; } = null!;
    /// <summary>The PM when the row was written; KPI reads this, so a later PM change does not move old months.</summary>
    public int? ProjectManagerUserId { get; set; }
    public DateOnly AsOfDate { get; set; }
    public decimal PlanPercent { get; set; }
    public decimal ActualPercent { get; set; }
    public decimal DelayPercent { get; set; }
    public decimal ThresholdPercent { get; set; }
    public bool IsDelayed { get; set; }
    public int LeafCount { get; set; }
    public int LinkedLeafCount { get; set; }
    public DateTime CapturedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}
