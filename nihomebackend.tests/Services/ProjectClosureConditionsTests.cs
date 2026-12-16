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
    public void Cancelled_design_only_and_downstream_contracts_do_not_count()
    {
        var handovers = new[] { Handover(HandoverStatus.HandedOver) };
        Assert.Empty(Codes(handovers, [
            Contract(),
            Contract(ContractStatus.Cancelled, null),
            Contract(ContractStatus.InProgress, null, ContractType.Design),
            Contract(ContractStatus.InProgress, null, ContractType.Supply, ContractDirection.Downstream)]));
    }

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
}
