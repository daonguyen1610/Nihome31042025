using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>The inputs of the assessment (PH-01) the sales owner types. Customer, site and survey are read, not typed.</summary>
public class SaveOpportunityAssessmentRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }
    public OpportunityExpectedContract? ExpectedContract { get; set; }

    [StringLength(4000)]
    public string? CustomerRequirements { get; set; }

    public AssessmentRisk? LegalRisk { get; set; }
    [StringLength(1000)]
    public string? LegalRiskNote { get; set; }
    public AssessmentRisk? CustomerFinanceRisk { get; set; }
    [StringLength(1000)]
    public string? CustomerFinanceRiskNote { get; set; }
    public AssessmentRisk? TechnicalRisk { get; set; }
    [StringLength(1000)]
    public string? TechnicalRiskNote { get; set; }
    public AssessmentRisk? CompanyCapacityRisk { get; set; }
    [StringLength(1000)]
    public string? CompanyCapacityRiskNote { get; set; }
}

/// <summary>Send the assessment for approval; <see cref="ApproverUserIds"/> holds one person per step that not everyone in its role approves.</summary>
public class SubmitOpportunityAssessmentRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }
    public List<int> ApproverUserIds { get; set; } = [];
}

/// <summary>
/// A reviewer's decision. Returning needs a reason in <see cref="Note"/>; stopping needs a lost-reason
/// code (master data <c>opportunity_lost_reason</c>) and a note.
/// </summary>
public class OpportunityAssessmentDecisionRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    [StringLength(60)]
    public string? LostReasonCode { get; set; }
}
