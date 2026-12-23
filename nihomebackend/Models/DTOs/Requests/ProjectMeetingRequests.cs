namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ProjectMeetingRequest
{
    public DateOnly? MeetingDate { get; set; }
    public string? Title { get; set; }
    public string? Attendees { get; set; }
    public string? Content { get; set; }
    public List<ProjectMeetingConclusionRequest> Conclusions { get; set; } = new();
    /// <summary>Required on update.</summary>
    public string? RowVersion { get; set; }
}

public sealed class ProjectMeetingConclusionRequest
{
    /// <summary>Null for a new conclusion.</summary>
    public int? Id { get; set; }
    public string? Text { get; set; }
}

public sealed class ProjectMeetingTaskRequest
{
    public int AssigneeUserId { get; set; }
    public int ConfirmerUserId { get; set; }
    public DateOnly? DueOn { get; set; }

    /// <summary>The item of the released schedule; required once the Project has one (001 FR-019).</summary>
    public Guid? ProjectScheduleNodeId { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(NihomeBackend.Models.ProjectScheduleOverrun.MaxReasonLength,
        ErrorMessage = "Lý do vượt tiến độ tối đa 500 ký tự.")]
    public string? ScheduleOverrunReason { get; set; }
}
