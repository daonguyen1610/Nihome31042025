using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>One thing that still blocks a gate. The client turns <see cref="Code"/> into a plain sentence.</summary>
public sealed record ClosureMissingItem(string Code, string? Reference = null, string? LinkUrl = null);

public sealed record ClosureHandoverFact(int Id, string Code, HandoverStatus Status);

public sealed record ClosureContractFact(
    int Id, string Number, ContractType Type, ContractDirection Direction, ContractStatus Status, int? WarrantyMonths);

public sealed record ClosureReceivableFact(int ContractId, string ContractNumber, string Name, PaymentMilestoneStatus Status);

public sealed record ClosurePaymentFact(int Id, string Code, int ContractId, PaymentRequestStatus Status);

public sealed record ClosureComplaintFact(int Id, string Code, ComplaintStatus Status);

/// <summary>The rules of gates 6 and 7 (bàn giao và quyết toán; đóng dự án), with no database so each rule is easy to test.</summary>
public static class ProjectClosureConditions
{
    public const string ProjectNotActive = "projectNotActive";
    public const string HandoverMissing = "handoverMissing";
    public const string HandoverOpen = "handoverOpen";
    public const string ContractMissing = "constructionContractMissing";
    public const string ContractNotSettled = "contractNotSettled";
    public const string WarrantyMonthsMissing = "warrantyMonthsMissing";
    public const string PurchaseContractNotSettled = "purchaseContractNotSettled";
    public const string GateSixNotApproved = "gateSixNotApproved";
    public const string WarrantyNotOver = "warrantyNotOver";
    public const string ReceivableOpen = "receivableOpen";
    public const string PaymentRequestOpen = "paymentRequestOpen";
    public const string ComplaintOpen = "complaintOpen";
    /// <summary>The project's own completion rules, one entry for all of them in the list of checked items.</summary>
    public const string ProjectCompletion = "projectCompletion";

    private static readonly string[] HandoverChecks =
    [
        ProjectNotActive, HandoverMissing, HandoverOpen, ContractMissing, ContractNotSettled, WarrantyMonthsMissing,
        PurchaseContractNotSettled,
    ];

    private static readonly string[] CloseChecks =
    [
        ProjectNotActive, GateSixNotApproved, WarrantyNotOver, ReceivableOpen, PaymentRequestOpen, ComplaintOpen,
        ProjectCompletion,
    ];

    /// <summary>What a gate checks, kept with the evidence when it is approved.</summary>
    public static IReadOnlyList<string> ChecksFor(ProjectClosureGateKind gate) =>
        gate == ProjectClosureGateKind.ProjectClose ? CloseChecks : HandoverChecks;

    /// <summary>A payment request that no longer waits for money: paid, or stopped for good.</summary>
    private static readonly PaymentRequestStatus[] SettledPaymentStatuses =
        [PaymentRequestStatus.Paid, PaymentRequestStatus.Rejected, PaymentRequestStatus.Cancelled];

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
        // QT-06 step 5: suppliers, subcontractors and crews are settled before the gate too.
        missing.AddRange(contracts
            .Where(contract => contract.Direction == ContractDirection.Downstream &&
                contract.Status != ContractStatus.Cancelled && !ContractStatuses.Closed.Contains(contract.Status))
            .Select(contract => new ClosureMissingItem(
                PurchaseContractNotSettled, contract.Number, $"/admin/contracts/{contract.Id}")));
        return missing;
    }

    /// <summary>Gate 7: the warranty is over, all money is in and out, no complaint is open.</summary>
    public static List<ClosureMissingItem> ProjectClose(
        DateOnly today,
        DateOnly? warrantyEndsOn,
        IReadOnlyCollection<ClosureReceivableFact> receivables,
        IReadOnlyCollection<ClosurePaymentFact> payments,
        IReadOnlyCollection<ClosureComplaintFact> complaints)
    {
        var missing = new List<ClosureMissingItem>();
        if (warrantyEndsOn is not { } endsOn)
            missing.Add(new ClosureMissingItem(GateSixNotApproved));
        else if (today <= endsOn)
            missing.Add(new ClosureMissingItem(WarrantyNotOver, endsOn.ToString("yyyy-MM-dd")));

        missing.AddRange(receivables.Where(item => item.Status != PaymentMilestoneStatus.Paid).Select(item =>
            new ClosureMissingItem(ReceivableOpen, $"{item.ContractNumber} · {item.Name}", $"/admin/contracts/{item.ContractId}")));
        missing.AddRange(payments.Where(item => !SettledPaymentStatuses.Contains(item.Status)).Select(item =>
            new ClosureMissingItem(PaymentRequestOpen, item.Code, $"/admin/finance/input-contracts/{item.ContractId}")));
        missing.AddRange(complaints.Where(item => item.Status != ComplaintStatus.Closed).Select(item =>
            new ClosureMissingItem(ComplaintOpen, item.Code, "/admin/complaints")));
        return missing;
    }

    /// <summary>The latest end of warranty among the contracts, counted in calendar months from the approval day.</summary>
    public static DateOnly WarrantyEndsOn(DateOnly approvedOn, IEnumerable<ClosureContractFact> contracts) =>
        approvedOn.AddMonths(ConstructionContracts(contracts).Max(contract => contract.WarrantyMonths ?? 0));
}
