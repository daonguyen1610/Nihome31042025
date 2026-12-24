using System.Text.Json.Serialization;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>A new or resubmitted HR request. Creating one sends it for approval.</summary>
public sealed class HrRequestUpsertRequest
{
    public HrRequestType Type { get; set; }
    public string? Reason { get; set; }

    /// <summary>One person per workflow step, in step order.</summary>
    public List<int> ApproverUserIds { get; set; } = [];

    public DateOnly? LeaveFrom { get; set; }
    public DateOnly? LeaveTo { get; set; }
    public DateOnly? LastWorkingDate { get; set; }
    public int? HandoverUserId { get; set; }

    public string? Position { get; set; }
    public int? Quantity { get; set; }
    public HrRecruitReason? RecruitReason { get; set; }
    public HrWorkingTime? WorkingTime { get; set; }
    public DateOnly? NeededBy { get; set; }
    public string? Requirements { get; set; }

    /// <summary>Required when resubmitting.</summary>
    public string? RowVersion { get; set; }
}

public enum HrDecisionAction
{
    Approve,
    Return,
    Reject,
}

public sealed class HrDecisionRequest
{
    [JsonRequired]
    public HrDecisionAction Action { get; set; }
    public string? Note { get; set; }

    /// <summary>The receiver of a resignation, chosen at its first approval.</summary>
    public int? HandoverUserId { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class HrRequestNoteRequest
{
    public string? Note { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class HrReceiverRequest
{
    public int HandoverUserId { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class HrResignationDecisionRequest
{
    public string? DecisionNumber { get; set; }
    public DateOnly? DecisionDate { get; set; }
    public string? RowVersion { get; set; }
}
