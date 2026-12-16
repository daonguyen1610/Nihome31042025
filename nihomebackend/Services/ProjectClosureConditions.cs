using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>One thing that still blocks a gate. The client turns <see cref="Code"/> into a plain sentence.</summary>
public sealed record ClosureMissingItem(string Code, string? Reference = null, string? LinkUrl = null);

public sealed record ClosureHandoverFact(int Id, string Code, HandoverStatus Status);

public sealed record ClosureContractFact(
    int Id, string Number, ContractType Type, ContractDirection Direction, ContractStatus Status, int? WarrantyMonths);

/// <summary>The rules of gate 6 (bàn giao và quyết toán), with no database so each rule is easy to test.</summary>
public static class ProjectClosureConditions
{
    public const string ProjectNotActive = "projectNotActive";
    public const string HandoverMissing = "handoverMissing";
    public const string HandoverOpen = "handoverOpen";
    public const string ContractMissing = "constructionContractMissing";
    public const string ContractNotSettled = "contractNotSettled";
    public const string WarrantyMonthsMissing = "warrantyMonthsMissing";

    private static readonly HandoverStatus[] OpenHandoverStatuses =
        [HandoverStatus.Draft, HandoverStatus.ReadyForHandover, HandoverStatus.Reopened];

    /// <summary>The upstream contracts that carry construction and still count (a cancelled one does not).</summary>
    public static IEnumerable<ClosureContractFact> ConstructionContracts(IEnumerable<ClosureContractFact> contracts) =>
        contracts.Where(contract => contract.Direction == ContractDirection.Upstream &&
            ContractTypes.WithConstructionScope.Contains(contract.Type) && contract.Status != ContractStatus.Cancelled);

    public static List<ClosureMissingItem> HandoverSettlement(
        OperationalProjectStatus projectStatus,
        IReadOnlyCollection<ClosureHandoverFact> handovers,
        IReadOnlyCollection<ClosureContractFact> contracts)
    {
        var missing = new List<ClosureMissingItem>();
        if (projectStatus != OperationalProjectStatus.Active)
            missing.Add(new ClosureMissingItem(ProjectNotActive));

        var handoverLink = "/admin/construction/handover";
        if (!handovers.Any(item => item.Status == HandoverStatus.HandedOver))
            missing.Add(new ClosureMissingItem(HandoverMissing, null, handoverLink));
        foreach (var open in handovers.Where(item => OpenHandoverStatuses.Contains(item.Status)))
            missing.Add(new ClosureMissingItem(HandoverOpen, open.Code, handoverLink));

        var construction = ConstructionContracts(contracts).ToList();
        if (construction.Count == 0)
            missing.Add(new ClosureMissingItem(ContractMissing, null, "/admin/contracts"));
        foreach (var contract in construction)
        {
            var link = $"/admin/contracts/{contract.Id}";
            if (!ContractStatuses.Closed.Contains(contract.Status))
                missing.Add(new ClosureMissingItem(ContractNotSettled, contract.Number, link));
            if (contract.WarrantyMonths is null)
                missing.Add(new ClosureMissingItem(WarrantyMonthsMissing, contract.Number, link));
        }
        return missing;
    }

    /// <summary>The latest end of warranty among the contracts, counted in calendar months from the approval day.</summary>
    public static DateOnly WarrantyEndsOn(DateOnly approvedOn, IEnumerable<ClosureContractFact> contracts) =>
        approvedOn.AddMonths(ConstructionContracts(contracts).Max(contract => contract.WarrantyMonths ?? 0));
}
