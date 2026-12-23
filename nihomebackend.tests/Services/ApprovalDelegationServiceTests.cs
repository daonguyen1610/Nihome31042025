using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class ApprovalDelegationServiceTests
{
    [Fact]
    public async Task Candidates_AreNobody_WhenTheDelegatorHoldsNoApprovalRight()
    {
        using var db = DbContextFactory.Create();
        var viewer = new Role { Code = "VIEWER", Name = "Chỉ xem" };
        var delegator = new ApplicationUser
        {
            FullName = "Nguoi nghi",
            Email = "nghi@nicon.vn",
            PhoneNumber = "0911111101",
            RoleEntity = viewer,
            IsActive = true,
        };
        var colleague = new ApplicationUser
        {
            FullName = "Dong nghiep",
            Email = "dn@nicon.vn",
            PhoneNumber = "0911111102",
            RoleEntity = viewer,
            IsActive = true,
        };
        db.Users.AddRange(delegator, colleague);
        await db.SaveChangesAsync();
        var service = new ApprovalDelegationService(db, null!, new PermissionService(db), null!, null!,
            NullLogger<ApprovalDelegationService>.Instance, null!);

        var candidates = await service.CandidatesAsync(delegator.Id, null, CancellationToken.None);

        Assert.Empty(candidates);
    }
}
