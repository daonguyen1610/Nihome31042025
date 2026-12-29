using System.Text.Json.Serialization;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>One thing that still blocks a gate. The client turns <see cref="Code"/> into a plain sentence.</summary>
public sealed record ClosureMissingItem(
    string Code, string? Reference = null, string? LinkUrl = null,
    // The handover or complaint behind the item, to check who may read it.
    [property: JsonIgnore] int? RecordId = null);

public sealed record ClosureHandoverFact(int Id, string Code, HandoverStatus Status);

public sealed record ClosureContractFact(
    int Id, string Number, ContractType Type, ContractDirection Direction, ContractStatus Status, int? WarrantyMonths,
    decimal? SettlementValue = null);

/// <summary>One payment instalment: money to collect on a sale contract, money to pay on a purchase contract.</summary>
public sealed record ClosureInstalmentFact(
    int ContractId, string ContractNumber, string Name, PaymentMilestoneStatus Status, ContractDirection Direction);

/// <summary>The as-built groups and punch items as they stand today, not as they stood at handover.</summary>
public sealed record ClosureReadinessFact(int ApprovedAsBuiltGroups, int RequiredAsBuiltGroups, int UnverifiedPunchItems);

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
    public const string HandoverReturned = "handoverReturned";
    public const string AsBuiltIncomplete = "asBuiltIncomplete";
    public const string AsBuiltNotConfigured = "asBuiltNotConfigured";
    public const string PunchOpen = "punchOpen";
    public const string GateSixNotApplicable = "gateSixNotApplicable";
    public const string PayableOpen = "payableOpen";
    public const string ContractNotLiquidated = "contractNotLiquidated";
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
        PurchaseContractNotSettled, HandoverReturned, AsBuiltNotConfigured, AsBuiltIncomplete, PunchOpen,
    ];

    private static readonly string[] CloseChecks =
    [
        ProjectNotActive, GateSixNotApproved, WarrantyNotOver, ReceivableOpen, PaymentRequestOpen, ComplaintOpen,
        PayableOpen, ContractNotLiquidated, ProjectCompletion,
    ];

    /// <summary>Gate 7 of a project without gate 6 asks for neither that gate nor its warranty.</summary>
    private static readonly string[] CloseChecksWithoutGateSix =
    [
        .. CloseChecks.Where(check => check != WarrantyNotOver)
            .Select(check => check == GateSixNotApproved ? GateSixNotApplicable : check),
    ];

    /// <summary>What a gate checks, kept with the evidence when it is approved.</summary>
    public static IReadOnlyList<string> ChecksFor(ProjectClosureGateKind gate, bool skipsGateSix = false)
    {
        if (gate != ProjectClosureGateKind.ProjectClose) return HandoverChecks;
        return skipsGateSix ? CloseChecksWithoutGateSix : CloseChecks;
    }

    /// <summary>A payment request that no longer waits for money: paid, or stopped for good.</summary>
    private static readonly PaymentRequestStatus[] SettledPaymentStatuses =
        [PaymentRequestStatus.Paid, PaymentRequestStatus.Reversed, PaymentRequestStatus.Rejected, PaymentRequestStatus.Cancelled];

    private static readonly HandoverStatus[] OpenHandoverStatuses =
        [HandoverStatus.Draft, HandoverStatus.ReadyForHandover, HandoverStatus.Reopened];

    /// <summary>The upstream contracts that carry construction and still count (a cancelled one does not).</summary>
    public static IEnumerable<ClosureContractFact> ConstructionContracts(IEnumerable<ClosureContractFact> contracts) =>
        contracts.Where(contract => contract.Direction == ContractDirection.Upstream &&
            ContractTypes.WithConstructionScope.Contains(contract.Type) && contract.Status != ContractStatus.Cancelled);

    /// <summary>
    /// The project sells only work without construction scope and nothing was built, so there is no gate 6 (#742).
    /// Site records keep the gate, so a cancelled or moved construction contract cannot skip it.
    /// </summary>
    public static bool IsGateSixNotApplicable(IEnumerable<ClosureContractFact> contracts, bool siteWorkRecorded)
    {
        if (siteWorkRecorded) return false;
        var sales = contracts.Where(contract => contract.Direction == ContractDirection.Upstream &&
            contract.Status != ContractStatus.Cancelled).ToList();
        return sales.Count > 0 && sales.All(contract => ContractTypes.WithoutConstructionScope.Contains(contract.Type));
    }

    public static List<ClosureMissingItem> HandoverSettlement(
        OperationalProjectStatus projectStatus,
        IReadOnlyCollection<ClosureHandoverFact> handovers,
        IReadOnlyCollection<ClosureContractFact> contracts,
        ClosureReadinessFact readiness,
        bool siteWorkRecorded)
    {
        if (IsGateSixNotApplicable(contracts, siteWorkRecorded))
            return [new ClosureMissingItem(GateSixNotApplicable)];

        var missing = new List<ClosureMissingItem>();
        if (projectStatus != OperationalProjectStatus.Active)
            missing.Add(new ClosureMissingItem(ProjectNotActive));

        var handoverLink = "/admin/construction/handover";
        if (!handovers.Any(item => item.Status == HandoverStatus.HandedOver))
            missing.Add(new ClosureMissingItem(HandoverMissing, null, handoverLink));
        foreach (var open in handovers.Where(item => OpenHandoverStatuses.Contains(item.Status)))
            missing.Add(new ClosureMissingItem(HandoverOpen, open.Code, handoverLink, open.Id));
        foreach (var returned in handovers.Where(item => item.Status == HandoverStatus.ReturnedByClient))
            missing.Add(new ClosureMissingItem(HandoverReturned, returned.Code, handoverLink, returned.Id));
        // No required group means nothing was checked; the handover record refuses that setup too.
        if (readiness.RequiredAsBuiltGroups == 0)
            missing.Add(new ClosureMissingItem(AsBuiltNotConfigured, null, "/admin/construction/asbuilt-categories"));
        else if (readiness.ApprovedAsBuiltGroups < readiness.RequiredAsBuiltGroups)
            missing.Add(new ClosureMissingItem(AsBuiltIncomplete,
                $"{readiness.ApprovedAsBuiltGroups}/{readiness.RequiredAsBuiltGroups}", "/admin/construction/asbuilt"));
        if (readiness.UnverifiedPunchItems > 0)
            missing.Add(new ClosureMissingItem(PunchOpen,
                readiness.UnverifiedPunchItems.ToString(), "/admin/construction/punchlist"));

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

    /// <summary>
    /// Gate 7: the warranty is over, all money is in and out, every contract is liquidated, no complaint is open.
    /// A project without gate 6 has no warranty to wait for.
    /// </summary>
    public static List<ClosureMissingItem> ProjectClose(
        DateOnly today,
        DateOnly? warrantyEndsOn,
        IReadOnlyCollection<ClosureContractFact> contracts,
        IReadOnlyCollection<ClosureInstalmentFact> instalments,
        IReadOnlyCollection<ClosurePaymentFact> payments,
        IReadOnlyCollection<ClosureComplaintFact> complaints,
        bool siteWorkRecorded)
    {
        var missing = new List<ClosureMissingItem>();
        if (warrantyEndsOn is { } endsOn)
        {
            if (today <= endsOn)
                missing.Add(new ClosureMissingItem(WarrantyNotOver, endsOn.ToString("yyyy-MM-dd")));
        }
        else if (!IsGateSixNotApplicable(contracts, siteWorkRecorded))
        {
            missing.Add(new ClosureMissingItem(GateSixNotApproved));
        }

        missing.AddRange(instalments.Where(item => item.Status != PaymentMilestoneStatus.Paid).Select(item =>
            new ClosureMissingItem(item.Direction == ContractDirection.Upstream ? ReceivableOpen : PayableOpen,
                $"{item.ContractNumber} · {item.Name}", $"/admin/contracts/{item.ContractId}")));
        missing.AddRange(payments.Where(item => !SettledPaymentStatuses.Contains(item.Status)).Select(item =>
            new ClosureMissingItem(PaymentRequestOpen, item.Code, $"/admin/finance/input-contracts/{item.ContractId}")));
        missing.AddRange(complaints.Where(item => item.Status != ComplaintStatus.Closed).Select(item =>
            new ClosureMissingItem(ComplaintOpen, item.Code, "/admin/complaints", item.Id)));
        // Liquidation needs the HD-05 file and every instalment paid, so it is also the proof that retention is released.
        missing.AddRange(contracts
            .Where(item => item.Status is not (ContractStatus.Cancelled or ContractStatus.Liquidated))
            .Select(item => new ClosureMissingItem(ContractNotLiquidated, item.Number, $"/admin/contracts/{item.Id}")));
        return missing;
    }

    /// <summary>The latest end of warranty among the contracts, counted in calendar months from the approval day.</summary>
    public static DateOnly WarrantyEndsOn(DateOnly approvedOn, IEnumerable<ClosureContractFact> contracts) =>
        approvedOn.AddMonths(ConstructionContracts(contracts).Max(contract => contract.WarrantyMonths ?? 0));
}
