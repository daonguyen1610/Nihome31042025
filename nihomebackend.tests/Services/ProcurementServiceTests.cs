using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ProcurementServiceTests
{
    [Fact]
    public async Task ListMaterialRequestsAsync_ReturnedRequestUsesEditedQuantityAndCurrentLimit()
    {
        using var db = DbContextFactory.Create();
        var user = new ApplicationUser { PhoneNumber = "0900000001" };
        var request = new MaterialRequest
        {
            OperationalProject = new OperationalProject { Code = "PJ-1" },
            SiteRequester = user,
            ResponsibleSiteUser = user,
            AssignedProcurementUser = user,
            Status = MaterialRequestStatus.ReturnedForRevision,
            SubmittedAmount = 150m,
            ApprovalLimit = 75m,
            RequiresBoardApproval = true,
            Lines = [new MaterialRequestLine
            {
                RequestedQuantity = 2m,
                ProjectBoqLine = new ProjectBoqLine { ItemCode = "A", BudgetUnitPrice = 50m },
            }],
        };
        db.AddRange(request, new SiteSettings { ProcurementApprovalLimit = 100m });
        await db.SaveChangesAsync();
        var service = new ProcurementService(db, null!, null!, null!, null!);

        var result = await service.ListMaterialRequestsAsync(request.OperationalProjectId, new());

        var returned = Assert.Single(result.Items);
        Assert.Equal(100m, returned.RequestedAmount);
        Assert.Equal(100m, returned.ApprovalLimit);
        Assert.False(returned.RequiresBoardApproval);
    }
}
