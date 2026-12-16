using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ClosureSubmitRequest
{
    [Range(1, int.MaxValue)] public int ApproverUserId { get; set; }
    [MaxLength(2000)] public string? Note { get; set; }
}

public sealed class ClosureDecisionRequest : IConcurrencyRequest
{
    public bool Approve { get; set; }
    [MaxLength(2000)] public string? Note { get; set; }
    public string? RowVersion { get; set; }
}
