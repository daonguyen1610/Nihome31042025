namespace NihomeBackend.Models;

/// <summary>Priority of a department, design or construction task.</summary>
public enum TaskPriority
{
    Low = 1,
    Medium = 2,
    High = 3,
    Urgent = 4,
}

public static class TaskPriorityRules
{
    public const int MaxReasonLength = 500;

    public const string InvalidMessage = "Mức ưu tiên phải là Thấp, Trung bình, Cao hoặc Khẩn cấp.";

    /// <summary>A blank value keeps <paramref name="current"/>; an unknown one is refused.</summary>
    public static bool TryRead(string? value, TaskPriority current, out TaskPriority priority)
    {
        priority = current;
        return string.IsNullOrWhiteSpace(value) ||
            (Enum.TryParse(value, true, out priority) && Enum.IsDefined(priority));
    }

    /// <summary>High and Urgent tasks form the priority section of My work.</summary>
    public static bool IsRaised(this TaskPriority priority) => priority >= TaskPriority.High;
}
