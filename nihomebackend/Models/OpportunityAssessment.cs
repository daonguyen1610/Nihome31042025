namespace NihomeBackend.Models;

/// <summary>
/// Cổng 1 (PH-01): the sales owner's assessment of an opportunity, approved by the department
/// head and then by BGĐ before the company quotes. One row per opportunity.
/// </summary>
public class OpportunityAssessment : IConcurrencyTracked
{
    public int Id { get; set; }

    public int OpportunityId { get; set; }
    public Opportunity Opportunity { get; set; } = null!;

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

    public OpportunityAssessmentStatus Status { get; set; } = OpportunityAssessmentStatus.Draft;

    /// <summary>The approval chain (<see cref="NihomeBackend.Services.QuoteApprovalStep"/>), fixed on submit.</summary>
    public string? StepsJson { get; set; }
    public int? StepIndex { get; set; }
    public int? SubmittedByUserId { get; set; }

    /// <summary>The last reason a reviewer sent the assessment back; kept so the owner can read it.</summary>
    public string? ReturnReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }

    public byte[] RowVersion { get; set; } = [];
}

public enum OpportunityExpectedContract
{
    Design = 0,
    DesignAndBuildSeparate = 1,
    DesignBuildQuoted = 2,
    DesignBuildTender = 3,
}

public enum AssessmentRisk
{
    Low = 0,
    Medium = 1,
    High = 2,
}

public enum OpportunityAssessmentStatus
{
    Draft = 0,
    PendingApproval = 1,
    Approved = 2,
    Stopped = 3,
}
