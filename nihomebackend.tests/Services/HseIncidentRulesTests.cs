using NihomeBackend.Models;

namespace NihomeBackend.Tests.Services;

public sealed class HseIncidentRulesTests
{
    [Theory]
    [InlineData(HseIncidentKinds.None, null, "")]
    [InlineData(HseIncidentKinds.FireExplosion, null, "")]
    [InlineData(HseIncidentKinds.Fatality, null, "LabourDeclaration,InvestigationMinutes")]
    [InlineData(HseIncidentKinds.SeriousInjury, 1, "InvestigationMinutes")]
    [InlineData(HseIncidentKinds.SeriousInjury, 2, "LabourDeclaration,InvestigationMinutes")]
    [InlineData(HseIncidentKinds.SeriousInjury, null, "LabourDeclaration,InvestigationMinutes")]
    [InlineData(HseIncidentKinds.MachineryIncident, null, "MachineryDeclaration")]
    [InlineData(HseIncidentKinds.MachineryIncident | HseIncidentKinds.Fatality, null, "LabourDeclaration,InvestigationMinutes")]
    [InlineData(HseIncidentKinds.StructureIncident, null, "StructureDeclaration,StructureWrittenReport")]
    public void RequiredDuties_FollowTheKinds(HseIncidentKinds kinds, int? injured, string expected) =>
        Assert.Equal(expected, string.Join(",", HseIncidentRules.RequiredDuties(kinds, injured)));

    [Fact]
    public void PendingDuties_AreSettledByARecordOrTheMinutesFile()
    {
        var record = new HseViolation { IncidentKinds = HseIncidentKinds.Fatality };
        record.Declarations.Add(new HseIncidentDeclaration { Duty = HseIncidentDuty.LabourDeclaration });
        record.Evidences.Add(new HseViolationEvidence { Kind = HseEvidenceKind.InvestigationMinutes });

        Assert.Empty(HseIncidentRules.PendingDuties(record));
    }
}
