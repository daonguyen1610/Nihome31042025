using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>What the tax form asks for; the work-task fields it leaves out are filled by the service.</summary>
public sealed class UpsertTaxTaskRequest
{
    [Required, StringLength(300, MinimumLength = 2, ErrorMessage = "Tên việc thuế từ 2 đến 300 ký tự.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(4000, ErrorMessage = "Mô tả tối đa 4,000 ký tự.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Hãy chọn người làm.")]
    public int AssigneeUserId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Hãy chọn người duyệt.")]
    public int ApproverUserId { get; set; }

    /// <summary>Entered by the user; the system never works out a tax deadline (007-finance FR-074).</summary>
    [Required(ErrorMessage = "Hãy nhập hạn.")]
    public DateOnly? DueDate { get; set; }

    /// <summary>Low, Medium, High or Urgent. Blank means Medium on create and unchanged on update.</summary>
    public string? Priority { get; set; }

    /// <summary>Needed only when an update changes the priority.</summary>
    public string? PriorityReason { get; set; }

    public List<int> CcUserIds { get; set; } = new();

    public string? RowVersion { get; set; }
}
