using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>Gate 6 (#529): handover and settlement conditions, and the warranty deadline.</summary>
public sealed class ProjectClosureConditionsTests
{
    private static readonly ClosureReadinessFact Ready = new(6, 6, 0);

    private static ClosureHandoverFact Handover(HandoverStatus status, string code = "BG-01") => new(1, code, status);

    private static ClosureContractFact Contract(
        ContractStatus status = ContractStatus.Settled, int? months = 12, ContractType type = ContractType.Construction,
        ContractDirection direction = ContractDirection.Upstream, string number = "HD-01") =>
        new(1, number, type, direction, status, months);

    private static List<string> Codes(
        IReadOnlyCollection<ClosureHandoverFact> handovers, IReadOnlyCollection<ClosureContractFact> contracts,
        OperationalProjectStatus status = OperationalProjectStatus.Active) =>
        ProjectClosureConditions.HandoverSettlement(status, handovers, contracts, Ready, siteWorkRecorded: false).Select(x => x.Code).ToList();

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
            [Handover(HandoverStatus.HandedOver), Handover(open, "BG-02")], [Contract()], Ready, siteWorkRecorded: false);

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
            [Contract(), Contract(status, null, ContractType.Supply, ContractDirection.Downstream, "HDM-01")], Ready, siteWorkRecorded: false);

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
        IReadOnlyCollection<ClosureInstalmentFact>? instalments = null,
        IReadOnlyCollection<ClosurePaymentFact>? payments = null,
        IReadOnlyCollection<ClosureComplaintFact>? complaints = null,
        IReadOnlyCollection<ClosureContractFact>? contracts = null) =>
        ProjectClosureConditions.ProjectClose(
            Today, warrantyEndsOn ?? WarrantyEnd, contracts ?? [], instalments ?? [], payments ?? [], complaints ?? [], siteWorkRecorded: false);

    [Fact]
    public void Close_has_nothing_missing_when_warranty_is_over_and_all_is_settled() => Assert.Empty(Close());

    [Fact]
    public void Close_needs_gate_6_approved() =>
        Assert.Equal([ProjectClosureConditions.GateSixNotApproved],
            ProjectClosureConditions.ProjectClose(Today, null, [], [], [], [], siteWorkRecorded: false).Select(x => x.Code));

    [Fact]
    public void Close_is_blocked_until_the_day_after_the_warranty_ends()
    {
        var onTheLastDay = ProjectClosureConditions.ProjectClose(WarrantyEnd, WarrantyEnd, [], [], [], [], siteWorkRecorded: false);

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
        var item = Assert.Single(Close(instalments:
            [Instalment(status, name: "Đợt 2"), Instalment(PaymentMilestoneStatus.Paid)]));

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
    private static ClosureInstalmentFact Instalment(
        PaymentMilestoneStatus status, ContractDirection direction = ContractDirection.Upstream, string name = "Đợt 1") =>
        new(7, "HD-01", name, status, direction);

    [Fact]
    public void A_dossier_the_client_returned_blocks_and_names_the_record()
    {
        var missing = ProjectClosureConditions.HandoverSettlement(OperationalProjectStatus.Active,
            [Handover(HandoverStatus.ReturnedByClient, "BG-03")], [Contract()], Ready, siteWorkRecorded: false);

        Assert.Equal(
            [ProjectClosureConditions.HandoverMissing, ProjectClosureConditions.HandoverReturned], missing.Select(x => x.Code));
        Assert.Equal("BG-03", missing[1].Reference);
        Assert.Equal("/admin/construction/handover", missing[1].LinkUrl);
    }

    [Fact]
    public void Missing_as_built_groups_and_unverified_punch_items_block_with_their_counts()
    {
        var missing = ProjectClosureConditions.HandoverSettlement(OperationalProjectStatus.Active,
            [Handover(HandoverStatus.HandedOver)], [Contract()], new(4, 6, 2), siteWorkRecorded: false);

        Assert.Equal(
            [new ClosureMissingItem(ProjectClosureConditions.AsBuiltIncomplete, "4/6", "/admin/construction/asbuilt"),
                new ClosureMissingItem(ProjectClosureConditions.PunchOpen, "2", "/admin/construction/punchlist")],
            missing);
    }

    [Fact]
    public void Gate_6_is_blocked_when_no_as_built_group_is_required()
    {
        var missing = ProjectClosureConditions.HandoverSettlement(OperationalProjectStatus.Active,
            [new ClosureHandoverFact(1, "HO-0001", HandoverStatus.HandedOver)],
            [new ClosureContractFact(1, "HD-01", ContractType.Construction, ContractDirection.Upstream, ContractStatus.Settled, 12)],
            new ClosureReadinessFact(0, 0, 0), siteWorkRecorded: false);

        Assert.Equal(ProjectClosureConditions.AsBuiltNotConfigured, Assert.Single(missing).Code);
    }

    [Theory]
    [InlineData(ContractType.Design, true)]
    [InlineData(ContractType.Permit, true)]
    [InlineData(ContractType.DesignAndPermit, true)]
    [InlineData(ContractType.Consulting, true)]
    [InlineData(ContractType.Supply, true)]
    [InlineData(ContractType.Subcontract, false)]
    [InlineData(ContractType.Unclassified, false)]
    public void Gate_6_does_not_apply_when_no_sale_contract_has_construction(ContractType type, bool notApplicable)
    {
        var codes = Codes([], [Contract(ContractStatus.InProgress, null, type)]);

        Assert.Equal(notApplicable, codes.SequenceEqual([ProjectClosureConditions.GateSixNotApplicable]));
    }

    [Fact]
    public void Gate_6_still_applies_without_a_sale_contract_or_with_one_construction_contract()
    {
        Assert.Contains(ProjectClosureConditions.ContractMissing,
            Codes([], [Contract(type: ContractType.Supply, direction: ContractDirection.Downstream)]));
        Assert.False(ProjectClosureConditions.IsGateSixNotApplicable(
            [Contract(type: ContractType.Design), Contract(number: "HD-02")], siteWorkRecorded: false));
    }

    [Fact]
    public void Close_skips_gate_6_for_a_design_only_project() =>
        Assert.Empty(ProjectClosureConditions.ProjectClose(
            Today, null, [Contract(ContractStatus.Liquidated, null, ContractType.Design)], [], [], [], siteWorkRecorded: false));

    [Theory]
    [InlineData(ContractDirection.Upstream, ProjectClosureConditions.ReceivableOpen)]
    [InlineData(ContractDirection.Downstream, ProjectClosureConditions.PayableOpen)]
    public void Close_names_the_side_that_still_owes(ContractDirection direction, string code)
    {
        // An instalment put back to unpaid after liquidation is still a debt.
        var missing = Close(
            contracts: [Contract(ContractStatus.Liquidated, direction: direction)],
            instalments: [Instalment(PaymentMilestoneStatus.Pending, direction)]);

        Assert.Equal(code, Assert.Single(missing).Code);
    }

    [Fact]
    public void Close_passes_when_both_sides_are_paid_and_liquidated() =>
        Assert.Empty(Close(
            contracts: [Contract(ContractStatus.Liquidated),
                Contract(ContractStatus.Liquidated, direction: ContractDirection.Downstream, number: "HDM-01"),
                Contract(ContractStatus.Cancelled, number: "HDM-02")],
            instalments: [Instalment(PaymentMilestoneStatus.Paid),
                Instalment(PaymentMilestoneStatus.Paid, ContractDirection.Downstream)]));

    [Theory]
    [InlineData(ContractStatus.Settled)]
    [InlineData(ContractStatus.InProgress)]
    public void Close_needs_every_contract_liquidated(ContractStatus status)
    {
        var item = Assert.Single(Close(contracts: [Contract(status, number: "HD-09")]));

        Assert.Equal(ProjectClosureConditions.ContractNotLiquidated, item.Code);
        Assert.Equal("HD-09", item.Reference);
    }
}
