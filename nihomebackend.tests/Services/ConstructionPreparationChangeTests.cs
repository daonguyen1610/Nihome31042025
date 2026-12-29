using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using static NihomeBackend.Services.ConstructionPreparationChangeService;

namespace NihomeBackend.Tests.Services;

public class ConstructionPreparationChangeTests
{
    private readonly UpsertConstructionPreparationRequest proposal = new()
    {
        WbsBaselineReference = "W1",
        BudgetBaselineReference = "B1",
        ScheduleBaselineReference = "S1",
        ResourcePlanReference = "R1",
        BchOrganizationReference = "BCH1",
        SCurveBaselineReference = "C1",
        SiteHandoverRequired = true,
        SiteHandoverDocumentId = 1,
        QualityPlanDocumentId = 2
    };

    private readonly ConstructionPreparation original = new();

    public ConstructionPreparationChangeTests() => ConstructionOperationsService.Apply(original, proposal, 1);

    [Fact]
    public void OnlyWbsAndBudgetReferencesOrFilesRequireAVo()
    {
        proposal.WbsBaselineReference = " W1 ";
        proposal.BudgetBaselineReference = " B1 ";
        proposal.BudgetBaselineLocked = true;
        Assert.Empty(Diff(original, proposal));
        Assert.Equal("CM_PREPARATION_CHANGE_NO_CHANGE",
            Assert.Throws<ConstructionOperationException>(() => ValidateChange(original, proposal)).Code);
        proposal.BchOrganizationDocumentId = 3;
        proposal.ScheduleBaselineReference = "S2";
        Assert.Empty(ValidateChange(original, proposal));
        proposal.WbsBaselineReference = " W2 ";
        proposal.BudgetBaselineReference = "B2";
        proposal.WbsBaselineDocumentId = 4;
        proposal.BudgetBaselineDocumentId = 5;
        Assert.Equal(new[] { "wbsBaselineReference", "budgetBaselineReference", "wbsBaselineDocumentId",
            "budgetBaselineDocumentId" }, ValidateChange(original, proposal));
    }

    [Fact]
    public void CannotDropEvidenceOrRequirementsAndNewRequirementsNeedEvidence()
    {
        void Blocked(string suffix) => Assert.Equal("CM_PREPARATION_CHANGE_" + suffix,
            Assert.Throws<ConstructionOperationException>(() => ValidateChange(original, proposal)).Code);
        proposal.SiteHandoverDocumentId = null;
        Blocked("DOCUMENT_EMPTIED");
        proposal.SiteHandoverDocumentId = 3;
        proposal.SiteHandoverRequired = false;
        Blocked("REQUIREMENT_REMOVED");
        proposal.SiteHandoverRequired = true;
        original.HsePlanRequired = true;
        Blocked("REQUIREMENT_REMOVED");
        proposal.HsePlanRequired = true;
        proposal.HsePlanDocumentId = 4;
        proposal.MethodStatementRequired = true;
        Blocked("DOCUMENT_EMPTIED");
        proposal.MethodStatementDocumentId = 5;
        Assert.Empty(ValidateChange(original, proposal));
    }
}
