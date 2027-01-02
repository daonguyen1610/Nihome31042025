using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Tests.Services;

public sealed class ContractDraftAccessTests
{
    [Theory]
    [InlineData(ContractDirection.Downstream, 11, true)]
    [InlineData(ContractDirection.Downstream, 22, false)]
    [InlineData(ContractDirection.Upstream, 11, false)]
    public void LimitedDraftAccessRequiresBothTheStoredDirectionAndOwner(
        ContractDirection direction, int ownerId, bool allowed)
    {
        var contract = new Contract { Direction = direction, OwnerUserId = ownerId };

        Assert.Equal(allowed, ContractDraftAccess.CanManage(contract, 11));
    }

    [Theory]
    [InlineData(ContractStatus.Draft, true)]
    [InlineData(ContractStatus.Signed, true)]
    [InlineData(ContractStatus.InProgress, false)]
    [InlineData(ContractStatus.Settled, false)]
    [InlineData(ContractStatus.Liquidated, false)]
    public void LimitedTransitionStopsAtSigning(ContractStatus status, bool allowed)
    {
        Assert.Equal(allowed, ContractDraftAccess.CanTransitionTo(status));
    }
}
