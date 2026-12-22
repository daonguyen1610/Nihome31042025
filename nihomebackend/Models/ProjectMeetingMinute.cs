namespace NihomeBackend.Models;

/// <summary>Biên bản họp BB-13 of one Project (QT-08 step 5). Its conclusions become work tasks (CV-01).</summary>
public class ProjectMeetingMinute : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public DateOnly MeetingDate { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Attendees { get; set; }
    public string? Content { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedByUser { get; set; } = null!;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<ProjectMeetingConclusion> Conclusions { get; set; } = new();
    public List<ProjectMeetingMinuteHistory> History { get; set; } = new();
}

public class ProjectMeetingConclusion
{
    public int Id { get; set; }
    public int MinuteId { get; set; }
    public ProjectMeetingMinute Minute { get; set; } = null!;
    public int SortOrder { get; set; }
    public string Text { get; set; } = string.Empty;
}

/// <summary>The minutes as they were before one edit: who changed them, when, and the old text.</summary>
public class ProjectMeetingMinuteHistory
{
    public int Id { get; set; }
    public int MinuteId { get; set; }
    public ProjectMeetingMinute Minute { get; set; } = null!;
    public string SnapshotJson { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    public int ChangedByUserId { get; set; }
    public ApplicationUser ChangedByUser { get; set; } = null!;
}

/// <summary>One row per person, Project and week, so the Monday summary of that week is sent at most once.</summary>
public class ProjectWeeklySummarySend
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public int UserId { get; set; }
    /// <summary>The Monday of the week the notice belongs to.</summary>
    public DateOnly WeekStart { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
