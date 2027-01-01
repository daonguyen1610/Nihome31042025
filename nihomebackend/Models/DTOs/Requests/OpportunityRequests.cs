using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public class CreateOpportunityRequest
{
    [Range(1, int.MaxValue)]
    public int? SourceContractId { get; set; }
    [RegularExpression("^(Renewal|Expansion)$")]
    public string? ContinuationKind { get; set; }
    [StringLength(2000, MinimumLength = 1)]
    public string? ContinuationReason { get; set; }
    [StringLength(24)]
    public string? SourceContractRowVersion { get; set; }


    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public int CustomerId { get; set; }

    /// <summary>Optional approved project/pre-project context.</summary>
    public int? OperationalProjectId { get; set; }

    /// <summary>Optional explicit owner. If null, service assigns the caller (when the caller is sales).</summary>
    public int? OwnerUserId { get; set; }

    [Range(0, double.MaxValue)]
    public decimal EstimatedValue { get; set; }

    [Range(0, 100)]
    public int WinProbability { get; set; }

    public DateTime? ExpectedCloseDate { get; set; }

    /// <summary>Initial stage. New opportunities must start at Prospecting (Approach).</summary>
    public OpportunityStage Stage { get; set; } = OpportunityStage.Prospecting;

    [StringLength(4000)]
    public string? Note { get; set; }
}

public class UpdateOpportunityRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public int CustomerId { get; set; }

    public int? OperationalProjectId { get; set; }

    public int? OwnerUserId { get; set; }

    [Range(0, double.MaxValue)]
    public decimal EstimatedValue { get; set; }

    [Range(0, 100)]
    public int WinProbability { get; set; }

    public DateTime? ExpectedCloseDate { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }
}

/// <summary>
/// Dedicated payload for stage transitions — captured via
/// <c>PATCH /api/opportunities/{id}/stage</c>. Won (Contract signed) requires
/// a linked signed Contract; Lost requires LostReasonCode + LostNote.
/// </summary>
public class ChangeOpportunityStageRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [Required]
    public OpportunityStage TargetStage { get; set; }

    public int? WonQuoteId { get; set; }
    public int? WonTenderId { get; set; }

    [StringLength(60)]
    public string? LostReasonCode { get; set; }

    [StringLength(2000)]
    public string? LostNote { get; set; }
}

public class AddOpportunityActivityRequest
{
    [Required]
    public OpportunityActivityType Type { get; set; }

    [Required]
    [StringLength(4000, MinimumLength = 1)]
    public string Content { get; set; } = string.Empty;

    public DateTime? OccurredAt { get; set; }
}

public class StartOpportunityDesignRequest
{
    public string? Name { get; set; }
    public int? OperationalProjectId { get; set; }
    public int? ContractId { get; set; }
    public int? DesignManagerUserId { get; set; }
    public int? DesignLeadUserId { get; set; }
    public List<DesignDirectMemberRequest> DirectMembers { get; set; } = [];
    public DateTime? StartDate { get; set; }
    public DateTime? Deadline { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }
}
