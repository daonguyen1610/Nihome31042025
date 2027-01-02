using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal static class ContractDraftAccess
{
    public const string ManagePermission = "crm.contracts.manage";
    public const string DownstreamPermission = "crm.contracts.manage.downstream";

    public static bool CanUseDirection(ContractDirection direction) => direction == ContractDirection.Downstream;

    public static bool CanManage(Contract contract, int userId) =>
        CanUseDirection(contract.Direction) && contract.OwnerUserId == userId;

    public static bool CanTransitionTo(ContractStatus status) =>
        status is ContractStatus.Draft or ContractStatus.Signed;
}
