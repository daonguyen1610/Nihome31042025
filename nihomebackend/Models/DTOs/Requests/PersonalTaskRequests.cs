using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>A task a person adds for themselves (009-reports-kpi FR-032). The assignee is always the caller.</summary>
public class PersonalTaskRequest
{
    [Required(ErrorMessage = "Hãy nhập tên việc.")]
    [StringLength(300, MinimumLength = 2, ErrorMessage = "Tên việc từ 2 đến 300 ký tự.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Hãy chọn ngày bắt đầu.")]
    public DateOnly? PlannedStart { get; set; }

    [Required(ErrorMessage = "Hãy chọn hạn hoàn thành.")]
    public DateOnly? PlannedEnd { get; set; }

    public string? Priority { get; set; }

    [StringLength(4000, ErrorMessage = "Ghi chú tối đa 4,000 ký tự.")]
    public string? Note { get; set; }
}

public sealed class UpdatePersonalTaskRequest : PersonalTaskRequest
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}
