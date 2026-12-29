using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace NihomeBackend.Tests.Services;

public sealed class HseIncidentRulesTests
{
    [Fact]
    public async Task Resend_WhenRecipientLookupFails_ClearsPreviousSuccess()
    {
        using var db = DbContextFactory.Create();
        var incident = new HseViolation { OperationalProjectId = 999, AlertSentAt = DateTime.UtcNow, AlertRecipientCount = 2 };
        db.HseViolations.Add(incident);
        await db.SaveChangesAsync();
        var alerts = new HseIncidentAlerts(db, Mock.Of<IPermissionService>(), Mock.Of<IProjectAccessService>(),
            Mock.Of<INotificationService>(), NullLogger<HseIncidentAlerts>.Instance);

        await alerts.SendAsync(incident);

        db.ChangeTracker.Clear();
        var saved = Assert.Single(db.HseViolations);
        Assert.Null(saved.AlertSentAt);
        Assert.Equal(0, saved.AlertRecipientCount);
    }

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
        var declaration = new HseIncidentDeclaration { Duty = HseIncidentDuty.LabourDeclaration, DeclaredAt = DateTime.UtcNow };
        record.OccurredAt = declaration.DeclaredAt.Value;
        record.Declarations.Add(declaration);
        record.Evidences.Add(new HseViolationEvidence { Kind = HseEvidenceKind.InvestigationMinutes });

        Assert.Empty(HseIncidentRules.PendingDuties(record));
        record.OccurredAt = record.OccurredAt.AddMinutes(1);
        Assert.Equal(HseIncidentDuty.LabourDeclaration, Assert.Single(HseIncidentRules.PendingDuties(record)));
        declaration.DeclaredAt = null;
        declaration.ExemptionReason = "Not applicable";
        Assert.Empty(HseIncidentRules.PendingDuties(record));
    }
}
