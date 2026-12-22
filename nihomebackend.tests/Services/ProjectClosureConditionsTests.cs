using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>Gate 6 (#529): handover and settlement conditions, and the warranty deadline.</summary>
public sealed class ProjectClosureConditionsTests
{
    private static ClosureHandoverFact Handover(HandoverStatus status, string code = "BG-01") => new(1, code, status);

    private static ClosureContractFact Contract(
        ContractStatus status = ContractStatus.Settled, int? months = 12, ContractType type = ContractType.Construction,
        ContractDirection direction = ContractDirection.Upstream, string number = "HD-01") =>
        new(1, number, type, direction, status, months);

    private static List<string> Codes(
        IReadOnlyCollection<ClosureHandoverFact> handovers, IReadOnlyCollection<ClosureContractFact> contracts,
        OperationalProjectStatus status = OperationalProjectStatus.Active) =>
        ProjectClosureConditions.HandoverSettlement(status, handovers, contracts).Select(x => x.Code).ToList();

    [Fact]
    public void Complete_project_has_nothing_missing() =>
        Assert.Empty(Codes([Handover(HandoverStatus.HandedOver)], [Contract()]));

    [Fact]
    public void Empty_project_lists_handover_and_contract() =>
        Assert.Equal([ProjectClosureConditions.HandoverMissing, ProjectClosureConditions.ContractMissing], Codes([], []));

    [Theory]
    [InlineData(HandoverStatus.Draft)]
    [InlineData(HandoverStatus.ReadyForHandover)]
    [InlineData(HandoverStatus.Reopened)]
    public void Unfinished_handover_blocks_and_names_the_record(HandoverStatus open)
    {
        var missing = ProjectClosureConditions.HandoverSettlement(OperationalProjectStatus.Active,
            [Handover(HandoverStatus.HandedOver), Handover(open, "BG-02")], [Contract()]);

        var item = Assert.Single(missing);
        Assert.Equal(ProjectClosureConditions.HandoverOpen, item.Code);
        Assert.Equal("BG-02", item.Reference);
    }

    [Fact]
    public void Cancelled_handover_is_ignored() =>
        Assert.Empty(Codes([Handover(HandoverStatus.HandedOver), Handover(HandoverStatus.Cancelled)], [Contract()]));

    [Theory]
    [InlineData(ContractStatus.InProgress)]
    [InlineData(ContractStatus.Signed)]
    [InlineData(ContractStatus.Draft)]
    public void Contract_not_settled_blocks(ContractStatus status) =>
        Assert.Equal([ProjectClosureConditions.ContractNotSettled], Codes([Handover(HandoverStatus.HandedOver)], [Contract(status)]));

    [Fact]
    public void Liquidated_contract_counts_as_settled() =>
        Assert.Empty(Codes([Handover(HandoverStatus.HandedOver)], [Contract(ContractStatus.Liquidated)]));

    [Fact]
    public void Missing_warranty_months_blocks_but_zero_does_not()
    {
        var handovers = new[] { Handover(HandoverStatus.HandedOver) };
        Assert.Equal([ProjectClosureConditions.WarrantyMonthsMissing], Codes(handovers, [Contract(months: null)]));
        Assert.Empty(Codes(handovers, [Contract(months: 0)]));
    }

    [Fact]
    public void Cancelled_and_design_only_sale_contracts_do_not_count()
    {
        var handovers = new[] { Handover(HandoverStatus.HandedOver) };
        Assert.Empty(Codes(handovers, [
            Contract(),
            Contract(ContractStatus.Cancelled, null),
            Contract(ContractStatus.InProgress, null, ContractType.Design)]));
    }

    [Theory]
    [InlineData(ContractStatus.Draft)]
    [InlineData(ContractStatus.UnderReview)]
    [InlineData(ContractStatus.Approved)]
    [InlineData(ContractStatus.Signed)]
    [InlineData(ContractStatus.InProgress)]
    [InlineData(ContractStatus.OnHold)]
    public void An_open_purchase_contract_is_listed_with_its_number_and_link(ContractStatus status)
    {
        var missing = ProjectClosureConditions.HandoverSettlement(
            OperationalProjectStatus.Active, [Handover(HandoverStatus.HandedOver)],
            [Contract(), Contract(status, null, ContractType.Supply, ContractDirection.Downstream, "HDM-01")]);

        var item = Assert.Single(missing);
        Assert.Equal(ProjectClosureConditions.PurchaseContractNotSettled, item.Code);
        Assert.Equal("HDM-01", item.Reference);
        Assert.Equal("/admin/contracts/1", item.LinkUrl);
    }

    [Theory]
    [InlineData(ContractStatus.Settled)]
    [InlineData(ContractStatus.Liquidated)]
    [InlineData(ContractStatus.Cancelled)]
    public void A_closed_or_cancelled_purchase_contract_does_not_block(ContractStatus status) =>
        Assert.Empty(Codes([Handover(HandoverStatus.HandedOver)],
            [Contract(), Contract(status, null, ContractType.Subcontract, ContractDirection.Downstream, "HDM-01")]));

    [Theory]
    [InlineData(OperationalProjectStatus.Planning)]
    [InlineData(OperationalProjectStatus.Completed)]
    public void Project_must_be_active(OperationalProjectStatus status) =>
        Assert.Contains(ProjectClosureConditions.ProjectNotActive,
            Codes([Handover(HandoverStatus.HandedOver)], [Contract()], status));

    [Fact]
    public void Warranty_ends_after_the_largest_months_of_the_construction_contracts() =>
        Assert.Equal(new DateOnly(2028, 3, 1), ProjectClosureConditions.WarrantyEndsOn(new DateOnly(2027, 3, 1),
            [Contract(months: 12), Contract(months: 6, number: "HD-02")]));

    [Fact]
    public void Warranty_end_in_a_short_month_takes_the_last_day() =>
        Assert.Equal(new DateOnly(2028, 2, 29), ProjectClosureConditions.WarrantyEndsOn(new DateOnly(2027, 8, 31), [Contract(months: 6)]));

    private static readonly DateOnly Today = new(2027, 6, 1);
    private static readonly DateOnly WarrantyEnd = new(2027, 5, 31);

    private static List<ClosureMissingItem> Close(
        DateOnly? warrantyEndsOn = null,
        IReadOnlyCollection<ClosureReceivableFact>? receivables = null,
        IReadOnlyCollection<ClosurePaymentFact>? payments = null,
        IReadOnlyCollection<ClosureComplaintFact>? complaints = null) =>
        ProjectClosureConditions.ProjectClose(Today, warrantyEndsOn ?? WarrantyEnd, receivables ?? [], payments ?? [], complaints ?? []);

    [Fact]
    public void Close_has_nothing_missing_when_warranty_is_over_and_all_is_settled() => Assert.Empty(Close());

    [Fact]
    public void Close_needs_gate_6_approved() =>
        Assert.Equal([ProjectClosureConditions.GateSixNotApproved],
            ProjectClosureConditions.ProjectClose(Today, null, [], [], []).Select(x => x.Code));

    [Fact]
    public void Close_is_blocked_until_the_day_after_the_warranty_ends()
    {
        var onTheLastDay = ProjectClosureConditions.ProjectClose(WarrantyEnd, WarrantyEnd, [], [], []);

        var item = Assert.Single(onTheLastDay);
        Assert.Equal(ProjectClosureConditions.WarrantyNotOver, item.Code);
        Assert.Equal("2027-05-31", item.Reference);
        Assert.Empty(Close());
    }

    [Theory]
    [InlineData(PaymentMilestoneStatus.Pending)]
    [InlineData(PaymentMilestoneStatus.Requested)]
    public void Close_lists_each_receivable_not_collected(PaymentMilestoneStatus status)
    {
        var item = Assert.Single(Close(receivables: [new(7, "HD-01", "Đợt 2", status), new(7, "HD-01", "Đợt 1", PaymentMilestoneStatus.Paid)]));

        Assert.Equal(ProjectClosureConditions.ReceivableOpen, item.Code);
        Assert.Equal("HD-01 · Đợt 2", item.Reference);
        Assert.Equal("/admin/contracts/7", item.LinkUrl);
    }

    [Theory]
    [InlineData(PaymentRequestStatus.Draft, true)]
    [InlineData(PaymentRequestStatus.UnderValidation, true)]
    [InlineData(PaymentRequestStatus.ReadyForApproval, true)]
    [InlineData(PaymentRequestStatus.Approved, true)]
    [InlineData(PaymentRequestStatus.Paid, false)]
    [InlineData(PaymentRequestStatus.Rejected, false)]
    [InlineData(PaymentRequestStatus.Cancelled, false)]
    public void Close_counts_payment_requests_not_paid_except_rejected_and_cancelled(PaymentRequestStatus status, bool blocks)
    {
        var missing = Close(payments: [new(3, "DNTT-01", 9, status)]);

        Assert.Equal(blocks, missing.Count == 1);
        if (blocks) Assert.Equal(ProjectClosureConditions.PaymentRequestOpen, missing[0].Code);
    }

    [Theory]
    [InlineData(ComplaintStatus.New, true)]
    [InlineData(ComplaintStatus.Assigned, true)]
    [InlineData(ComplaintStatus.InProgress, true)]
    [InlineData(ComplaintStatus.Closed, false)]
    public void Close_counts_open_complaints(ComplaintStatus status, bool blocks)
    {
        var missing = Close(complaints: [new(5, "KN-01", status)]);

        Assert.Equal(blocks, missing.Count == 1);
        if (blocks) Assert.Equal("KN-01", missing[0].Reference);
    }
}
