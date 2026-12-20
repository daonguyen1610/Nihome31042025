using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using nihomebackend.tests.Helpers;
using Xunit;

namespace nihomebackend.tests.Data;

/// <summary>
/// An approver and their delegate can decide the same record at the same moment. The status is
/// the concurrency token, so the second save fails instead of overwriting the first decision.
/// </summary>
public class StatusConcurrencyTokenTests
{
    [Theory]
    [InlineData(typeof(AcceptanceRecord))]
    [InlineData(typeof(ContractAppendix))]
    [InlineData(typeof(AsBuiltDocument))]
    [InlineData(typeof(SiteDiary))]
    public void ApprovalRecords_GuardTheirStatusWithAConcurrencyToken(Type entity)
    {
        using var db = DbContextFactory.Create();

        var status = db.Model.FindEntityType(entity)!.FindProperty("Status")!;

        Assert.True(status.IsConcurrencyToken);
    }

    [Fact]
    public void TwoDecisionsOnTheSameSubmittedRecord_SecondOneIsRefused()
    {
        var store = Guid.NewGuid().ToString();
        using var approver = DbContextFactory.Create(store);
        using var delegateOfApprover = DbContextFactory.Create(store);
        approver.AcceptanceRecords.Add(new AcceptanceRecord
        {
            OperationalProjectId = 1,
            AcceptanceCode = "AC-001",
            Title = "Concrete slab level 2",
            Status = AcceptanceStatus.Submitted,
        });
        approver.SaveChanges();
        var firstCopy = approver.AcceptanceRecords.Single();
        var secondCopy = delegateOfApprover.AcceptanceRecords.Single();

        firstCopy.Status = AcceptanceStatus.Approved;
        approver.SaveChanges();
        secondCopy.Status = AcceptanceStatus.Rejected;

        Assert.Throws<DbUpdateConcurrencyException>(() => delegateOfApprover.SaveChanges());
        Assert.Equal(AcceptanceStatus.Approved, DbContextFactory.Create(store).AcceptanceRecords.Single().Status);
    }
}
