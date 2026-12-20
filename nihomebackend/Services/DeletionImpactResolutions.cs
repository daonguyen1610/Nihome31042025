namespace NihomeBackend.Services;

/// <summary>
/// Where a person goes to clear what blocks a delete. One table, so a new blocker adds one line
/// and the dialog never leaves a blocker without a next step.
/// </summary>
internal static class DeletionImpactResolutions
{
    private static readonly Dictionary<string, Func<int, string>> ByKey = new(StringComparer.Ordinal)
    {
        ["operations.rfqs"] = id => $"/admin/procurement-control/rfqs?projectId={id}",
        ["operations.procurementApprovedBoqs"] = ProcurementControl,
        ["operations.procurementContractLines"] = ProcurementControl,
        ["operations.procurementCommittedRequests"] = ProcurementControl,
        ["operations.procurementPostedReceipts"] = ProcurementControl,
        ["operations.procurementPostedIssues"] = ProcurementControl,
        ["operations.procurementApprovedRatings"] = ProcurementControl,
        ["operations.financeCommittedPayments"] = _ => "/admin/finance-control",
        ["operations.financePostedCorrections"] = _ => "/admin/finance-control",
        ["operations.projectComplaints"] = _ => "/admin/complaints",
        ["operations.projectClosureGates"] = ProjectDetail,
        ["operations.pendingDocuments"] = ProjectDetail,
        ["operations.equipment"] = _ => "/admin/equipment",
        ["operations.equipmentTransfers"] = _ => "/admin/equipment",
        ["operations.constructionResources"] = id => $"/admin/construction/bch/resource-requests?projectId={id}",
        ["operations.siteSubmittals"] = id => $"/admin/construction/site-submittals?projectId={id}",
        ["operations.materialSamples"] = id => $"/admin/construction/material-samples?projectId={id}",
        ["design.otherTeamReferences"] = id => $"/admin/design-projects/{id}",
        ["design.otherReportingLines"] = id => $"/admin/design-projects/{id}",
        ["design.filesPendingCleanup"] = id => $"/admin/design-projects/{id}",
        ["design.approvalEmailsPending"] = _ => "/admin/email-queue",
        ["workPackages.files"] = WorkPackageDetail,
        ["workPackages.legalActivations"] = _ => "/admin/contracts",
        ["workPackages.quoteOffers"] = _ => "/admin/quotes",
        ["workPackages.quoteSnapshots"] = _ => "/admin/quotes",
        ["workPackages.sentQuotes"] = _ => "/admin/quotes",
        ["workPackages.submissions"] = _ => "/admin/tenders",
        ["workPackages.submittedPlanning"] = _ => "/admin/tenders",
        ["roleGroups.roles"] = _ => "/admin/roles",
        ["roleGroups.users"] = _ => "/admin/users",
        ["roleGroups.packages"] = _ => "/admin/work-packages",
        ["roleGroups.tasks"] = _ => "/admin/work-packages",
        ["roleGroups.participants"] = _ => "/admin/work-packages",
    };

    /// <summary>The page that clears the blocker, or null when no page can (a seeded group, say).</summary>
    public static string? For(string key, int resourceId) =>
        ByKey.TryGetValue(key, out var url) ? url(resourceId) : null;

    private static string ProcurementControl(int projectId) => $"/admin/procurement-control?projectId={projectId}";

    private static string ProjectDetail(int projectId) => $"/admin/operational-projects/{projectId}";

    private static string WorkPackageDetail(int packageId) => $"/admin/work-packages/{packageId}";
}
