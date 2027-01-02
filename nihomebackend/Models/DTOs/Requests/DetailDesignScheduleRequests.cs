using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class InitializeDesignScheduleRequest
{
    public int? DesignProjectId { get; set; }
    [Required, MinLength(3), MaxLength(3)]
    public List<InitializeDesignSchedulePhaseRequest> Phases { get; set; } = new();
}

public sealed class InitializeDesignSchedulePhaseRequest
{
    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;

    [Range(1, 100)]
    public int Weight { get; set; }
}

public sealed class UpsertDesignSchedulePhaseRequest
{
    [Required]
    public DateOnly? PlannedStart { get; set; }

    [Required]
    public DateOnly? PlannedEnd { get; set; }
    public DateOnly? ActualStart { get; set; }
    public DateOnly? ActualEnd { get; set; }

    [Required, MaxLength(40)]
    public string Status { get; set; } = string.Empty;

    [Range(0, 100)]
    public int ProgressPercent { get; set; }

    [Range(1, 100)]
    public int Weight { get; set; }

    public string? RowVersion { get; set; }
}

public sealed class UpsertDesignScheduleTaskRequest
{
    /// <summary>Why the task may end after its master-schedule item (FR-073).</summary>
    [MaxLength(NihomeBackend.Models.ProjectScheduleOverrun.MaxReasonLength, ErrorMessage = "Lý do vượt tiến độ tối đa 500 ký tự.")]
    public string? ScheduleOverrunReason { get; set; }

    /// <summary>Optional: left empty, a new task is numbered in its phase and an edit keeps its code.</summary>
    [MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(300)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(4000)]
    public string? Description { get; set; }

    [Required, MaxLength(60)]
    public string DepartmentCode { get; set; } = string.Empty;

    [MaxLength(50)]
    public string? DisciplineCode { get; set; }

    [Range(1, int.MaxValue)]
    public int AssigneeMemberId { get; set; }

    [Range(1, int.MaxValue)]
    public int ApproverMemberId { get; set; }

    [Range(1, int.MaxValue)]
    public int? ParentTaskId { get; set; }

    public Guid? ProjectScheduleNodeId { get; set; }

    [MaxLength(2000)]
    public string? ResourceSummary { get; set; }

    [Range(1, int.MaxValue)]
    public int? VendorId { get; set; }

    [Range(1, int.MaxValue)]
    public int? DownstreamContractId { get; set; }

    public bool IsCritical { get; set; }

    public bool IsMilestone { get; set; }

    [Required]
    public DateOnly? PlannedStart { get; set; }

    [Required]
    public DateOnly? PlannedEnd { get; set; }
    public DateOnly? ActualStart { get; set; }
    public DateOnly? ActualEnd { get; set; }

    [Required, MaxLength(40)]
    public string Status { get; set; } = string.Empty;

    [Range(0, 100)]
    public int ProgressPercent { get; set; }

    [Range(1, 100)]
    public int Weight { get; set; }

    [Required, MaxLength(100)]
    public List<int>? PredecessorTaskIds { get; set; } = new();

    [Required, MaxLength(100)]
    public List<int>? CcMemberIds { get; set; } = new();
    public string? RowVersion { get; set; }
    /// <summary>Low, Medium, High or Urgent. Blank means Medium on create and unchanged on update.</summary>
    public string? Priority { get; set; }
    /// <summary>Required when the edit changes the priority.</summary>
    public string? PriorityReason { get; set; }
}

public sealed class ReviewDesignScheduleTaskRequest
{
    [Required, MaxLength(20)]
    public string Decision { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string? Comment { get; set; }

    [Required]
    public string? RowVersion { get; set; }
}

public sealed class CompleteDesignScheduleTaskRequest
{
    [Required]
    public string? RowVersion { get; set; }
}

/// <summary>
/// Lets the assignee start their own task and report progress. Reaching 100%
/// still goes through the complete action so the approver is notified.
/// </summary>
public sealed class UpdateDesignScheduleTaskProgressRequest
{
    [Range(0, 99)]
    public int ProgressPercent { get; set; }

    [Required]
    public string? RowVersion { get; set; }
}

public sealed class DesignScheduleQuery
{
    public bool AssignedToMe { get; set; }
    public int? DesignProjectId { get; set; }
    [Range(1, int.MaxValue)]
    public int? TaskId { get; set; }
    public string? Phase { get; set; }
    public int? AssigneeMemberId { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DisciplineCode { get; set; }
    public string? Status { get; set; }
    public string? Priority { get; set; }
    public DateOnly? PlannedFrom { get; set; }
    public DateOnly? PlannedTo { get; set; }
    public bool OverdueOnly { get; set; }
    /// <summary>Only tasks submitted for approval and not yet approved or returned.</summary>
    public bool PendingApprovalOnly { get; set; }

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 25;
}
