namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>
/// The assessment (PH-01) of one opportunity with what is read from the customer, the project and the
/// surveys, and what is still missing before it can be sent. A row not saved yet reads as an empty Draft.
/// </summary>
public sealed class OpportunityAssessmentResponse
{
    public int OpportunityId { get; set; }
    public OpportunityStage OpportunityStage { get; set; }
    public int? OwnerUserId { get; set; }

    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public string? ContactEmail { get; set; }

    public int? OperationalProjectId { get; set; }
    public string? ProjectCode { get; set; }
    public string? SiteAddress { get; set; }
    public decimal? SiteAreaM2 { get; set; }

    public List<OpportunityAssessmentSurveyResponse> Surveys { get; set; } = [];

    public OpportunityExpectedContract? ExpectedContract { get; set; }
    public string? CustomerRequirements { get; set; }
    public AssessmentRisk? LegalRisk { get; set; }
    public string? LegalRiskNote { get; set; }
    public AssessmentRisk? CustomerFinanceRisk { get; set; }
    public string? CustomerFinanceRiskNote { get; set; }
    public AssessmentRisk? TechnicalRisk { get; set; }
    public string? TechnicalRiskNote { get; set; }
    public AssessmentRisk? CompanyCapacityRisk { get; set; }
    public string? CompanyCapacityRiskNote { get; set; }

    public OpportunityAssessmentStatus Status { get; set; }
    public List<QuoteApprovalStepResponse> Steps { get; set; } = [];
    /// <summary>Index of the step deciding now, while <see cref="Status"/> is PendingApproval.</summary>
    public int? StepIndex { get; set; }
    public int? SubmittedByUserId { get; set; }
    public string? ReturnReason { get; set; }

    /// <summary>What blocks sending it, each with the page where it is fixed; empty when it can be sent.</summary>
    public List<OpportunityAssessmentMissingResponse> Missing { get; set; } = [];

    /// <summary>Empty until the owner saves the assessment the first time.</summary>
    public string RowVersion { get; set; } = string.Empty;
}

public sealed record OpportunityAssessmentSurveyResponse(
    int Id, string Code, SurveyStatus Status, DateTime SurveyDate, bool Archived);

/// <summary>One missing item: a stable <see cref="Code"/> the client translates, and where to add it (null when typed in the form itself).</summary>
public sealed record OpportunityAssessmentMissingResponse(string Code, string? LinkUrl);

/// <summary>Who can be chosen for each step of the next submission (workflow <c>opportunities / gate1</c>).</summary>
public sealed record OpportunityAssessmentChainResponse(IReadOnlyList<QuoteApprovalChainStepResponse> Steps);
