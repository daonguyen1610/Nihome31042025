using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class DeletionImpactResolutionsTests
{
    [Theory]
    [InlineData("operations.procurementPostedIssues", 7, "/admin/procurement-control?projectId=7")]
    [InlineData("operations.procurementPostedReceipts", 7, "/admin/procurement-control?projectId=7")]
    [InlineData("operations.pendingDocuments", 7, "/admin/operational-projects/7")]
    [InlineData("operations.driveFolders", 7, "/admin/operational-projects/7")]
    [InlineData("operations.approvalEmailsPending", 7, "/admin/email-queue")]
    [InlineData("operations.scheduleEmailsInFlight", 7, "/admin/email-queue")]
    [InlineData("operations.financeCommittedPayments", 7, "/admin/finance-control")]
    [InlineData("design.otherTeamReferences", 4, "/admin/design-projects/4")]
    [InlineData("construction.punchPinsKept", 4, "/admin/design-projects/4")]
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
            new("operations.procurementPostedReceipts", DeletionImpactActions.Block, ["1"], ["PN-1"]),
            new("operations.driveFolders", DeletionImpactActions.Unlink, ["2"], []),
        };

        var impact = DeletionImpactPlanner.Build("OperationalProject", 5, "PJ-1", "PJ-1", items);

        Assert.Equal("/admin/procurement-control?projectId=5",
            impact.Items.Single(item => item.Key == "operations.procurementPostedReceipts").ResolutionUrl);
        Assert.Null(impact.Items.Single(item => item.Key == "operations.driveFolders").ResolutionUrl);
    }

    [Fact]
    public void Build_BlockerWithADetailPageLinksToEachRecord()
    {
        var items = new List<DeletionImpactPlanner.PlanItem>
        {
            new("operations.procurementPostedReceipts", DeletionImpactActions.Block, ["11", "12"], ["PN-1", "PN-2"])
            {
                Records = [("11", "PN-1"), ("12", "PN-2")],
            },
        };

        var impact = DeletionImpactPlanner.Build("OperationalProject", 5, "PJ-1", "PJ-1", items);

        var links = impact.Items.Single().ResolutionLinks;
        Assert.Equal(["/admin/procurement-control/projects/5/warehouse/receipt/11", "/admin/procurement-control/projects/5/warehouse/receipt/12"],
            links.Select(link => link.Url));
        Assert.Equal(["PN-1", "PN-2"], links.Select(link => link.Label));
    }
}
