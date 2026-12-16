using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ClosureSubmitRequest
{
    /// <summary>Which gate is sent. Gate 6 when left out.</summary>
    public ProjectClosureGateKind Gate { get; set; } = ProjectClosureGateKind.HandoverSettlement;
    [Range(1, int.MaxValue)] public int ApproverUserId { get; set; }
    [MaxLength(2000)] public string? Note { get; set; }
    /// <summary>Required for gate 7.</summary>
    [MaxLength(4000)] public string? LessonsLearned { get; set; }
}

public sealed class ClosureDecisionRequest : IConcurrencyRequest
{
    public bool Approve { get; set; }
    [MaxLength(2000)] public string? Note { get; set; }
    public string? RowVersion { get; set; }
}
