using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Where a person goes to clear what blocks a delete. One table, so a new blocker adds one line
/// and the dialog never leaves a blocker without a next step. A blocker with a detail page links
/// to each blocking record (up to three); the list page is the fallback for the rest.
/// </summary>
internal static class DeletionImpactResolutions
{
    private const int MaxRecordLinks = 3;

    private sealed record Target(Func<int, string> List, Func<int, string, string>? Detail = null);

    private static readonly Target ProcurementControl =
        new(project => $"/admin/procurement-control?projectId={project}");

    private static readonly Target FinanceControl = new(_ => "/admin/finance-control");

    private static readonly Target ProjectDetail = new(project => $"/admin/operational-projects/{project}");

    private static readonly Target WorkPackageDetail = new(package => $"/admin/work-packages/{package}");

    private static readonly Target Quotes = new(_ => "/admin/quotes", (_, id) => $"/admin/quotes/{id}");

    private static readonly Target Tenders = new(_ => "/admin/tenders");

    private static readonly Target Equipment = new(_ => "/admin/equipment", (_, id) => $"/admin/equipment?id={id}");

    private static readonly Target WarehouseReceipts = new(
        project => $"/admin/procurement-control?projectId={project}",
        (project, id) => $"/admin/procurement-control/projects/{project}/warehouse/receipt/{id}");

    private static readonly Target WarehouseIssues = new(
        project => $"/admin/procurement-control?projectId={project}",
        (project, id) => $"/admin/procurement-control/projects/{project}/warehouse/issue/{id}");

    private static readonly Dictionary<string, Target> ByKey = new(StringComparer.Ordinal)
    {
        ["operations.rfqs"] = new(project => $"/admin/procurement-control/rfqs?projectId={project}"),
        ["operations.variationOrders"] = new(project => $"/admin/construction/variation-orders?projectId={project}"),
        ["operations.procurementApprovedBoqs"] = new(
            project => $"/admin/procurement-control?projectId={project}",
            (project, id) => $"/admin/procurement-control/projects/{project}/boq/{id}"),
        ["operations.procurementContractLines"] = ProcurementControl,
        ["operations.procurementCommittedRequests"] = new(
            project => $"/admin/procurement-control?projectId={project}",
            (project, id) => $"/admin/procurement-control/projects/{project}/material-requests/{id}"),
        ["operations.procurementPostedReceipts"] = WarehouseReceipts,
        ["operations.procurementPostedIssues"] = WarehouseIssues,
        ["operations.procurementApprovedRatings"] = ProcurementControl,
        ["operations.financeCommittedPayments"] = FinanceControl,
        ["operations.financePostedCorrections"] = FinanceControl,
        ["operations.projectComplaints"] = new(_ => "/admin/complaints", (_, id) => $"/admin/complaints?complaintId={id}"),
        ["operations.projectClosureGates"] = ProjectDetail,
        ["operations.pendingDocuments"] = ProjectDetail,
        ["operations.equipment"] = Equipment,
        ["operations.equipmentTransfers"] = new(_ => "/admin/equipment"),
        ["operations.constructionResources"] = new(project => $"/admin/construction/bch/resource-requests?projectId={project}"),
        ["operations.siteSubmittals"] = new(project => $"/admin/construction/site-submittals?projectId={project}"),
        ["operations.materialSamples"] = new(project => $"/admin/construction/material-samples?projectId={project}"),
        ["design.filesPendingCleanup"] = new(design => $"/admin/design-projects/{design}"),
        ["design.otherTeamReferences"] = new(design => $"/admin/design-projects/{design}"),
        ["design.otherReportingLines"] = new(design => $"/admin/design-projects/{design}"),
        ["design.approvalEmailsPending"] = new(_ => "/admin/email-queue"),
        ["workPackages.files"] = WorkPackageDetail,
        ["workPackages.legalActivations"] = new(_ => "/admin/contracts"),
        ["workPackages.quoteOffers"] = Quotes,
        ["workPackages.quoteSnapshots"] = new(_ => "/admin/quotes"),
        ["workPackages.sentQuotes"] = Quotes,
        ["workPackages.submissions"] = Tenders,
        ["workPackages.submittedPlanning"] = Tenders,
        ["roleGroups.roles"] = new(_ => "/admin/roles", (_, id) => $"/admin/roles/{id}"),
        ["roleGroups.users"] = new(_ => "/admin/users"),
        ["roleGroups.packages"] = new(_ => "/admin/work-packages", (_, id) => $"/admin/work-packages/{id}"),
        ["roleGroups.tasks"] = new(_ => "/admin/work-packages"),
        ["roleGroups.participants"] = new(_ => "/admin/work-packages"),
    };

    /// <summary>The page that lists what blocks, or null when no page can clear it (a seeded group, say).</summary>
    public static string? For(string key, int resourceId) =>
        ByKey.TryGetValue(key, out var target) ? target.List(resourceId) : null;

    /// <summary>One link per blocking record (first three) when the blocker has a detail page.</summary>
    public static List<DeletionImpactLinkResponse> LinksFor(
        string key, int resourceId, IEnumerable<(string Id, string Label)> records) =>
        ByKey.TryGetValue(key, out var target) && target.Detail is { } detail
            ? records.Take(MaxRecordLinks).Select(record => new DeletionImpactLinkResponse
            {
                Label = string.IsNullOrWhiteSpace(record.Label) ? $"#{record.Id}" : record.Label,
                Url = detail(resourceId, record.Id),
            }).ToList()
            : [];
}
