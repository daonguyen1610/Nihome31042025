using NihomeBackend.Data;
using NihomeBackend.Models.Rbac;

namespace nihomebackend.tests.Data;

public class PermissionCatalogExpansionTests
{
    private static IReadOnlyList<string> AllCodes() =>
        PermissionCatalog.Resolve(RbacSeedData.Default.BaseCatalog).Select(e => e.Code).ToList();

    private static IReadOnlyList<string> Expand(string roleCode)
    {
        var defaults = RbacSeedData.Default.RolePermissions[roleCode];
        return PermissionCatalog.ExpandPatterns(defaults.Patterns, AllCodes(), defaults.Deny);
    }

    [Theory]
    [InlineData("SALE")]
    [InlineData("ARCHITECT")]
    [InlineData("PM")]
    [InlineData("SITE_QS")]
    [InlineData("TENDER_QS")]
    [InlineData("PROCUREMENT")]
    [InlineData("ACCOUNTANT")]
    [InlineData("WAREHOUSE")]
    [InlineData("BGD")]
    public void EveryBusinessRoleExpandsToNonEmptyPermissionSet(string roleCode)
    {
        var codes = Expand(roleCode);
        Assert.NotEmpty(codes);
        Assert.Contains("profile.me.view", codes);
        Assert.Contains("dashboard.view", codes);
    }

    [Fact]
    public void SaleCoversContactsAndApplicationsView()
    {
        var codes = Expand("SALE");
        Assert.Contains("contacts.view", codes);
        Assert.Contains("contacts.manage", codes);
        Assert.Contains("recruitment.applications.view", codes);
        Assert.DoesNotContain("recruitment.applications.manage", codes);
        Assert.DoesNotContain("content.projects.view", codes);
    }

    [Fact]
    public void HeadOfThietKeCoversAllContentButNotProcessesManage()
    {
        // N-05: website content stays with the head of Thiết kế (the former DESIGN_LEAD set).
        var set = RbacSeedData.Default.RolePermissions["DEPT_HEAD"].Departments!["DESIGN"];
        var codes = PermissionCatalog.ExpandPatterns(set.Patterns, AllCodes(), set.Deny);
        Assert.Contains("content.about.manage", codes);
        Assert.Contains("content.activities.manage", codes);
        Assert.Contains("content.news.manage", codes);
        Assert.Contains("content.projects.manage", codes);
        Assert.Contains("content.slideshow.manage", codes);
        Assert.Contains("processes.view", codes);
        Assert.DoesNotContain("processes.manage", codes);
        Assert.DoesNotContain("contacts.view", codes);
    }

    [Fact]
    public void PmCoversProjectsAndProcessesFully()
    {
        var codes = Expand("PM");
        Assert.Contains("content.projects.view", codes);
        Assert.Contains("content.projects.manage", codes);
        Assert.Contains("processes.view", codes);
        Assert.Contains("processes.manage", codes);
        Assert.Contains("recruitment.applications.view", codes);
        Assert.DoesNotContain("content.news.manage", codes);
        // processes.* is single-segment by design; uploads sit under processes.uploads.*
        Assert.DoesNotContain("processes.uploads.manage", codes);
    }

    [Fact]
    public void TenderQsIsReadOnlyOnProjectsAndProcesses()
    {
        var codes = Expand("TENDER_QS");
        Assert.Contains("content.projects.view", codes);
        Assert.Contains("processes.view", codes);
        Assert.DoesNotContain("content.projects.manage", codes);
        Assert.DoesNotContain("processes.manage", codes);
        Assert.Contains("analytics.kpi.view", codes);
        Assert.DoesNotContain("analytics.kpi.manage", codes);
    }

    [Fact]
    public void AccountantCanReadContactsAuditAndAllFinanceContracts()
    {
        var codes = Expand("ACCOUNTANT");
        Assert.Contains("contacts.view", codes);
        Assert.Contains("system.audit.view", codes);
        Assert.Contains("crm.contracts.view", codes);
        Assert.Contains("crm.contracts.view.upstream.all", codes);
        Assert.Contains("crm.contracts.view.downstream.all", codes);
        Assert.DoesNotContain("contacts.manage", codes);
        Assert.DoesNotContain("system.audit.manage", codes);
        Assert.DoesNotContain("crm.contracts.manage", codes);
        Assert.DoesNotContain("crm.contracts.view.all", codes);
    }

    [Fact]
    public void WarehouseHasOnlyDashboardProcessesAndProfile()
    {
        var codes = Expand("WAREHOUSE").ToHashSet();
        Assert.Contains("dashboard.view", codes);
        Assert.Contains("processes.view", codes);
        Assert.Contains("profile.me.view", codes);
        Assert.DoesNotContain("processes.manage", codes);
        Assert.DoesNotContain("content.projects.view", codes);
    }

    [Fact]
    public void BgdCanReadEverythingButCannotManageNonAuditAreas()
    {
        var codes = Expand("BGD");
        Assert.Contains("content.projects.view", codes);
        Assert.Contains("content.news.view", codes);
        Assert.Contains("processes.view", codes);
        Assert.Contains("contacts.view", codes);
        Assert.Contains("recruitment.applications.view", codes);
        Assert.Contains("system.audit.view", codes);
        Assert.DoesNotContain("content.projects.manage", codes);
        Assert.DoesNotContain("users.manage", codes);
    }

    [Fact]
    public void KpiReviewBelongsToHeadsAndBoard_AndLockToHumanResources()
    {
        var hr = Expand("HR");
        Assert.Contains("analytics.kpi.lock", hr);
        Assert.Contains("analytics.kpi.view.all", hr);
        Assert.DoesNotContain("analytics.kpi.manage", hr);
        var board = Expand("BGD");
        Assert.Contains("analytics.kpi.review", board);
        Assert.Contains("analytics.kpi.manage", board);
        Assert.DoesNotContain("analytics.kpi.lock", board);
        var accountant = Expand("ACCOUNTANT");
        Assert.DoesNotContain("analytics.kpi.manage", accountant);
        Assert.DoesNotContain("analytics.kpi.lock", accountant);
        Assert.DoesNotContain("analytics.kpi.review", Expand("SALE"));
        // Exclusions are approved by the project manager or the board, not by the employee.
        Assert.Contains("analytics.kpi.exclusions.approve", Expand("PM"));
        Assert.Contains("analytics.kpi.exclusions.approve", board);
        Assert.DoesNotContain("analytics.kpi.exclusions.approve", Expand("SITE_COMMANDER"));
    }

    [Fact]
    public void AdminGetsEverythingExceptDeniedCodes()
    {
        var codes = Expand("ADMIN");
        Assert.Contains("users.view", codes);
        Assert.Contains("content.projects.manage", codes);
        Assert.Contains("processes.manage", codes);
        Assert.DoesNotContain("users.manage", codes);
        Assert.DoesNotContain("system.audit.manage", codes);
    }
}
