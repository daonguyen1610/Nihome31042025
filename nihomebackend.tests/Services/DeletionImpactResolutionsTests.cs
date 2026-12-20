using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class DeletionImpactResolutionsTests
{
    [Theory]
    [InlineData("operations.rfqs", 7, "/admin/procurement-control/rfqs?projectId=7")]
    [InlineData("operations.procurementPostedReceipts", 7, "/admin/procurement-control?projectId=7")]
    [InlineData("operations.projectClosureGates", 7, "/admin/operational-projects/7")]
    [InlineData("operations.equipment", 7, "/admin/equipment")]
    [InlineData("design.otherTeamReferences", 4, "/admin/design-projects/4")]
    [InlineData("workPackages.files", 9, "/admin/work-packages/9")]
    [InlineData("workPackages.sentQuotes", 9, "/admin/quotes")]
    [InlineData("roleGroups.users", 3, "/admin/users")]
    public void For_BlockerWithAPage_ReturnsThatPage(string key, int resourceId, string expected) =>
        Assert.Equal(expected, DeletionImpactResolutions.For(key, resourceId));

    [Theory]
    [InlineData("roleGroups.seeded")]
    [InlineData("construction.recordState")]
    public void For_BlockerThatOnlyTheRecordItselfClears_ReturnsNull(string key) =>
        Assert.Null(DeletionImpactResolutions.For(key, 1));

    [Fact]
    public void Build_OnlyBlockingItemsGetAResolutionPage()
    {
        var items = new List<DeletionImpactPlanner.PlanItem>
        {
            new("operations.rfqs", DeletionImpactActions.Block, ["1"], ["RFQ-1"]),
            new("operations.equipment", DeletionImpactActions.Delete, ["2"], []),
        };

        var impact = DeletionImpactPlanner.Build("OperationalProject", 5, "PJ-1", "PJ-1", items);

        Assert.Equal("/admin/procurement-control/rfqs?projectId=5",
            impact.Items.Single(item => item.Key == "operations.rfqs").ResolutionUrl);
        Assert.Null(impact.Items.Single(item => item.Key == "operations.equipment").ResolutionUrl);
    }

    [Fact]
    public void Build_BlockerWithADetailPageLinksToEachRecord()
    {
        var items = new List<DeletionImpactPlanner.PlanItem>
        {
            new("operations.procurementApprovedBoqs", DeletionImpactActions.Block, ["11", "12"], ["BOQ-1", "BOQ-2"])
            {
                Records = [("11", "BOQ-1"), ("12", "BOQ-2")],
            },
        };

        var impact = DeletionImpactPlanner.Build("OperationalProject", 5, "PJ-1", "PJ-1", items);

        var links = impact.Items.Single().ResolutionLinks;
        Assert.Equal(["/admin/procurement-control/projects/5/boq/11", "/admin/procurement-control/projects/5/boq/12"],
            links.Select(link => link.Url));
        Assert.Equal(["BOQ-1", "BOQ-2"], links.Select(link => link.Label));
    }
}
