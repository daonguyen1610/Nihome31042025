namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>
/// List/filter parameters for
/// <c>GET /api/construction-tasks</c> — matches the M4 Gantt list DoD
/// (search + project/status/owner filters + overdue-only flag + pagination).
/// </summary>
public class ConstructionTaskListParams
{
    public bool Archived { get; set; }
    public int? OperationalProjectId { get; set; }
    public int? DesignProjectId { get; set; }
    public int? OwnerUserId { get; set; }
    public Guid? ProjectScheduleNodeId { get; set; }
    /// <summary>Comma-separated status names, e.g. <c>Planned,InProgress</c>.</summary>
    public string? Status { get; set; }
    /// <summary>Match against task code / name / WBS.</summary>
    public string? Search { get; set; }
    /// <summary>Restrict to tasks that have blown past <see cref="PlannedEnd"/>.</summary>
    public bool? OverdueOnly { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
    /// <summary>Comma-separated priority names, e.g. <c>High,Urgent</c>.</summary>
    public string? Priority { get; set; }
}

public class CreateConstructionTaskRequest
{
    /// <summary>The Project the record belongs to; taken from the source dossier when left out.</summary>
    public int? OperationalProjectId { get; set; }
    /// <summary>Optional source design dossier; it must belong to the same Project.</summary>
    public int? DesignProjectId { get; set; }
    public string? TaskCode { get; set; }
    public string? Wbs { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateOnly PlannedStart { get; set; }
    public DateOnly PlannedEnd { get; set; }
    public int? OwnerUserId { get; set; }
    public Guid? ProjectScheduleNodeId { get; set; }
    /// <summary>Optional predecessors (existing task ids in the same project).</summary>
    public List<int>? PredecessorTaskIds { get; set; }
    /// <summary>Low, Medium, High or Urgent. Blank means Medium on create and unchanged on update.</summary>
    public string? Priority { get; set; }
}

public class UpdateConstructionTaskRequest
{
    public string? Wbs { get; set; }
    public Guid? ProjectScheduleNodeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateOnly PlannedStart { get; set; }
    public DateOnly PlannedEnd { get; set; }
    public DateOnly? ActualStart { get; set; }
    public DateOnly? ActualEnd { get; set; }
    public int ProgressPercent { get; set; }
    public int? OwnerUserId { get; set; }
    public string Status { get; set; } = "Planned";
    /// <summary>Low, Medium, High or Urgent. Blank means Medium on create and unchanged on update.</summary>
    public string? Priority { get; set; }
    /// <summary>Required when the edit changes the priority.</summary>
    public string? PriorityReason { get; set; }
    /// <summary>The updatedAt the form was opened with; a newer task refuses the save.</summary>
    public DateTime? ExpectedUpdatedAt { get; set; }
    /// <summary>Replaces the predecessors in the same transaction; omitted keeps them.</summary>
    public List<int>? PredecessorTaskIds { get; set; }
}

public class UpdateConstructionTaskProgressRequest
{
    public int ProgressPercent { get; set; }
    public DateOnly? ActualStart { get; set; }
    public DateOnly? ActualEnd { get; set; }
    public string? Status { get; set; }
}

public class SetConstructionTaskPredecessorsRequest
{
    public List<int> PredecessorTaskIds { get; set; } = new();
}
