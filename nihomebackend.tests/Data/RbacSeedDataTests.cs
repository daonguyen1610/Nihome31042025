using NihomeBackend.Data;
using NihomeBackend.Models.Rbac;

namespace nihomebackend.tests.Data;

/// <summary>
/// Sanity tests for the JSON-backed RBAC seed bundle so a malformed defaults
/// file (typo, missing role, broken pattern) is caught at unit-test time
/// rather than at production startup.
/// </summary>
public class RbacSeedDataTests
{
    [Fact]
    public void Default_ExposesBaseCatalogWithRequiredCrossCuttingCodes()
    {
        var bundle = RbacSeedData.Default;

        Assert.Contains(bundle.BaseCatalog, e => e.Code == "dashboard.view");
        Assert.Contains(bundle.BaseCatalog, e => e.Code == "rbac.roles.view");
        Assert.Contains(bundle.BaseCatalog, e => e.Code == "rbac.roles.manage");
        Assert.Contains(bundle.BaseCatalog, e => e.Code == "profile.me.view");
        Assert.Contains(bundle.BaseCatalog, e => e.Code == "profile.me.update");
    }

    [Fact]
    public void Default_DoesNotExposeRemovedOpportunityReconciliationPermission()
    {
        var bundle = RbacSeedData.Default;

        Assert.DoesNotContain(bundle.BaseCatalog, entry => entry.Code == "crm.opportunities.reconcile");
    }

    [Fact]
    public void Default_DerivesPermissionDescriptionKeysByConvention()
    {
        var bundle = RbacSeedData.Default;
        var dash = bundle.BaseCatalog.Single(e => e.Code == "dashboard.view");
        Assert.Equal("rbac.perm.dashboard.view", dash.DescriptionKey);
    }

    [Fact]
    public void Default_LabelKeysFollowRoleConvention()
    {
        var bundle = RbacSeedData.Default;
        var sale = bundle.BusinessRoles.Single(r => r.Code == "SALE");
        Assert.Equal("rbac.role.SALE.label", sale.LabelKey);
        Assert.Equal("rbac.role.SALE.description", sale.DescriptionKey);
        Assert.Equal("CRM", sale.GroupCode);
    }

    [Fact]
    public void Default_AssignsDepartmentGroupToAllDepartmentRoles()
    {
        var roles = RbacSeedData.Default.BusinessRoles.ToDictionary(role => role.Code);

        // DEPT_HEAD (Trưởng bộ phận) belongs to no group: its sets are kept per department.
        Assert.Null(roles["DEPT_HEAD"].GroupCode);
        Assert.True(roles["DEPT_HEAD"].GrantsByDepartment);
        Assert.Equal("CONSTRUCTION", roles["SITE_QS"].GroupCode);
        Assert.Equal("CONSTRUCTION", roles["TENDER_QS"].GroupCode);
        Assert.Equal("CONSTRUCTION", roles["LEGAL_OFFICER"].GroupCode);
        Assert.Equal("DESIGN", roles["ARCHITECT"].GroupCode);
        Assert.Equal("CONSTRUCTION", roles["PM"].GroupCode);
        Assert.Equal("PROCUREMENT", roles["PROCUREMENT"].GroupCode);
        Assert.Equal("FINANCE", roles["ACCOUNTANT"].GroupCode);
        Assert.Equal("HR", roles["HR"].GroupCode);
        Assert.Null(roles["BGD"].GroupCode);
    }

    [Fact]
    public void Default_DefinesPatternsForEverySystemRole()
    {
        var bundle = RbacSeedData.Default;
        foreach (var code in SystemRoleCodes.All)
        {
            Assert.True(bundle.RolePermissions.ContainsKey(code), $"missing role permissions for {code}");
        }
    }

    [Fact]
    public void Default_AdminHasDenyForUsersManage()
    {
        var admin = RbacSeedData.Default.RolePermissions[SystemRoleCodes.Admin];
        Assert.Contains("users.manage", admin.Deny);
    }

    // --- NIH-380: Nicon business roles + M1/M2/M3 permission catalog ---

    public static readonly TheoryData<string> NiconBusinessRoles = new()
    {
        // NICON N-05 (PRD v2 section 4): the 16 roles. ARCHITECT, STRUCT_ENGINEER and MEP_ENGINEER
        // are one role with three codes; ADMIN is a system role.
        "SALE", "DEPT_HEAD",
        "DESIGN_MANAGER",
        "ARCHITECT", "MEP_ENGINEER", "STRUCT_ENGINEER",
        "PM", "SITE_COMMANDER", "SITE_QAQC", "LEGAL_OFFICER",
        "SITE_QS", "TENDER_QS", "PROCUREMENT", "ACCOUNTANT", "HR", "WAREHOUSE", "BGD",
    };

    [Fact]
    public void Default_FinanceGroupBaselineContainsOnlySharedPermissions()
    {
        var group = RbacSeedData.Default.RoleGroups.Single(item => item.Code == "FINANCE");

        Assert.Contains("dashboard.view", group.Patterns);
        Assert.Contains("contacts.view", group.Patterns);
        Assert.DoesNotContain(group.Patterns,
            pattern => pattern.StartsWith("finance.", StringComparison.Ordinal));
        Assert.DoesNotContain(group.Patterns,
            pattern => pattern.StartsWith("recruitment.", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(NiconBusinessRoles))]
    public void Default_DefinesAllNiconBusinessRolesWithPatterns(string code)
    {
        var bundle = RbacSeedData.Default;
        Assert.Contains(bundle.BusinessRoles, r => r.Code == code);
        Assert.True(
            bundle.RolePermissions.ContainsKey(code),
            $"missing rolePermissions entry for {code}");
        var defaults = bundle.RolePermissions[code];
        // A department role (DEPT_HEAD) declares one set per department instead of patterns.
        if (bundle.BusinessRoles.Single(r => r.Code == code).GrantsByDepartment)
            Assert.All(defaults.Departments!.Values, set => Assert.NotEmpty(set.Patterns));
        else
            Assert.NotEmpty(defaults.Patterns);
    }

    public static readonly TheoryData<string> Gd2CatalogModules = new()
    {
        // M0 Core
        "master-data.view", "master-data.manage",
        // M1 CRM
        "crm.leads.view", "crm.leads.manage", "crm.leads.convert",
        "crm.customers.view", "crm.customers.manage", "crm.customers.export",
        "crm.customers.archive", "crm.customers.restore", "crm.customers.purge",
        "crm.opportunities.view", "crm.opportunities.manage",
        "crm.quotes.view", "crm.quotes.manage", "crm.quotes.approve", "crm.quotes.send",
        "crm.tenders.view", "crm.tenders.manage", "crm.tenders.mark-result",
        "crm.capability-docs.view", "crm.capability-docs.manage",
        "crm.surveys.view", "crm.surveys.view.all", "crm.surveys.manage", "crm.surveys.manage.all",
        "crm.contracts.view", "crm.contracts.manage", "crm.contracts.activate", "crm.contracts.appendix-manage",
        // M2 Design
        "design.projects.view", "design.projects.manage", "design.schedule.manage",
        "design.concepts.view", "design.concepts.manage", "design.concepts.finalize",
        "design.basic.view", "design.basic.manage", "design.basic.approve",
        "design.shop.view", "design.shop.manage", "design.shop.approve",
        "design.revisions.view", "design.revisions.manage",
        "design.ifc.view", "design.ifc.manage", "design.ifc.release",
        // M3 Permitting
        "permit.checklists.view", "permit.checklists.manage", "permit.checklists.mark-issued",
    };

    [Theory]
    [MemberData(nameof(Gd2CatalogModules))]
    public void Default_BaseCatalogContainsGd2Modules(string code)
    {
        Assert.Contains(RbacSeedData.Default.BaseCatalog, e => e.Code == code);
    }

    // NICON (Góp ý lập trình v2, answer 2): only system administrators change a project code.
    [Fact]
    public void ProjectCodeRename_IsGrantedOnlyToSystemAdministrators()
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var granted = bundle.RolePermissions
            .Where(role => PermissionCatalog.ExpandPatterns(role.Value.Patterns, allCodes, role.Value.Deny)
                .Contains("operations.projects.rename"))
            .Select(role => role.Key)
            .OrderBy(code => code, StringComparer.Ordinal);

        Assert.Equal(new[] { SystemRoleCodes.Admin, SystemRoleCodes.SuperAdmin }.Order(StringComparer.Ordinal), granted);
    }

    // Deleting a project is its own permission: ADMIN grants it to a role, so no default role holds it except the system ones.
    [Fact]
    public void ProjectDelete_IsGrantedOnlyToSystemAdministratorsByDefault()
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var granted = bundle.RolePermissions
            .Where(role => PermissionCatalog.ExpandPatterns(role.Value.Patterns, allCodes, role.Value.Deny)
                .Contains("operations.projects.delete"))
            .Select(role => role.Key)
            .OrderBy(code => code, StringComparer.Ordinal);
        var grantedByDepartment = bundle.RolePermissions
            .SelectMany(role => (role.Value.Departments ?? new Dictionary<string, RbacSeedData.RolePermissionDefaults>())
                .Where(department => PermissionCatalog.ExpandPatterns(department.Value.Patterns, allCodes, department.Value.Deny)
                    .Contains("operations.projects.delete"))
                .Select(department => $"{role.Key}/{department.Key}"));

        Assert.Equal(new[] { SystemRoleCodes.Admin, SystemRoleCodes.SuperAdmin }.Order(StringComparer.Ordinal), granted);
        Assert.Empty(grantedByDepartment);
    }

    [Fact]
    public void HeadOfKinhDoanh_ExpandsToWriteAccessOnQuotesAndContracts()
    {
        var expanded = Department("CRM");

        Assert.Contains("crm.quotes.approve", expanded);
        Assert.Contains("crm.contracts.activate", expanded);
        Assert.Contains("crm.contracts.appendix-manage", expanded);
        Assert.Contains("crm.tenders.mark-result", expanded);
    }

    [Fact]
    public void EveryDepartmentHead_ViewsAllProjects_AndReviewsDailyReports()
    {
        foreach (var department in new[] { "CRM", "DESIGN", "PROCUREMENT", "CONSTRUCTION", "FINANCE", "HR" })
        {
            var expanded = Department(department);
            Assert.Contains("operations.projects.view.all", expanded);
            Assert.Contains("work.daily-reports.review", expanded);
            Assert.Contains("work.packages.assign", expanded);
        }
    }

    [Fact]
    public void HeadOfPhongCm_ChecksSiteRecords_ButDoesNotApproveVariationOrders()
    {
        var expanded = Department("CONSTRUCTION");

        Assert.Contains("construction.variation-orders.cm-review", expanded);
        Assert.Contains("construction.qa-qc.cm-review", expanded);
        Assert.Contains("construction.qs.cm-review", expanded);
        Assert.Contains("construction.resource-request.cm-review", expanded);
        Assert.DoesNotContain("construction.variation-orders.approve", expanded);
        // One department's set does not leak another's approvals.
        Assert.DoesNotContain("crm.quotes.approve", expanded);
    }

    private static IReadOnlySet<string> Department(string groupCode)
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var set = bundle.RolePermissions["DEPT_HEAD"].Departments![groupCode];
        return PermissionCatalog.ExpandPatterns(set.Patterns, allCodes, set.Deny).ToHashSet();
    }
    [Fact]
    public void Sales_HasWriteOnPipelineButCannotApproveQuotes()
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var sales = bundle.RolePermissions["SALE"];
        var expanded = PermissionCatalog.ExpandPatterns(sales.Patterns, allCodes, sales.Deny);

        Assert.Contains("crm.leads.manage", expanded);
        Assert.Contains("crm.customers.manage", expanded);
        Assert.Contains("crm.opportunities.manage", expanded);
        Assert.Contains("crm.quotes.manage", expanded);
        Assert.Contains("crm.quotes.send", expanded);
        Assert.DoesNotContain("crm.quotes.approve", expanded);
        Assert.DoesNotContain("crm.contracts.activate", expanded);
        Assert.Contains("crm.surveys.view", expanded);
        Assert.Contains("crm.surveys.manage", expanded);
        Assert.DoesNotContain("crm.surveys.view.all", expanded);
        Assert.DoesNotContain("crm.surveys.manage.all", expanded);
    }

    [Fact]
    public void HeadOfThietKe_CanFinalizeConceptAndReleaseIfc()
    {
        var expanded = Department("DESIGN");

        Assert.Contains("design.concepts.finalize", expanded);
        Assert.Contains("design.basic.approve", expanded);
        Assert.Contains("design.shop.approve", expanded);
        Assert.Contains("design.ifc.release", expanded);
        Assert.Contains("design.schedule.manage", expanded);
    }
    [Fact]
    public void DesignManager_StrictlyIncludesTheHeadsDesignPermissionsAndManagesDesignSubcontractors()
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(entry => entry.Code).ToList();
        var managerDefaults = bundle.RolePermissions["DESIGN_MANAGER"];
        var manager = PermissionCatalog.ExpandPatterns(
            managerDefaults.Patterns, allCodes, managerDefaults.Deny).ToHashSet();
        var head = Department("DESIGN").Where(code => code.StartsWith("design.", StringComparison.Ordinal)).ToHashSet();

        // One exception: closing a whole dossier belongs to the head of Design only (NICON feedback v2,
        // section 7). PRD v2 section 4 makes that head DEPT_HEAD of Thiết kế.
        Assert.Contains("design.projects.close", head);
        Assert.DoesNotContain("design.projects.close", manager);
        Assert.True(manager.IsSupersetOf(head.Except(["design.projects.close"])));
        Assert.Contains("proc.vendors.manage", manager);
        Assert.Contains("proc.rfqs.manage", manager);
        Assert.Contains("crm.contracts.view.downstream.all", manager);
        Assert.DoesNotContain("design.records.hard-delete", manager);
        Assert.Contains("design.reviews.receive", manager);
        Assert.Contains("design.reviews.receive", head);
    }
    [Fact]
    public void Architect_DraftsDrawings_ButCannotApproveOrReleaseIfc()
    {
        // N-05 merged DESIGN into ARCHITECT. NICON matrix: KTS drafts, Chủ nhiệm TK checks, PM releases IFC.
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var architect = bundle.RolePermissions["ARCHITECT"];
        var expanded = PermissionCatalog.ExpandPatterns(architect.Patterns, allCodes, architect.Deny);

        Assert.Contains("design.basic.manage", expanded);
        Assert.Contains("design.shop.manage", expanded);
        Assert.DoesNotContain("design.ifc.release", expanded);
        Assert.DoesNotContain("design.basic.approve", expanded);
        Assert.DoesNotContain("design.shop.approve", expanded);
        Assert.DoesNotContain("design.concepts.finalize", expanded);
    }
    [Fact]
    public void LegalOfficer_HasFullPermitAccessButNoDesignWrite()
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var legal = bundle.RolePermissions["LEGAL_OFFICER"];
        var expanded = PermissionCatalog.ExpandPatterns(legal.Patterns, allCodes, legal.Deny);

        Assert.Contains("permit.checklists.view", expanded);
        Assert.Contains("permit.checklists.manage", expanded);
        Assert.Contains("permit.checklists.mark-issued", expanded);
        Assert.Contains("design.basic.view", expanded);
        Assert.DoesNotContain("design.basic.manage", expanded);
        Assert.DoesNotContain("crm.quotes.approve", expanded);
    }

    [Fact]
    public void Pm_HasFullPermitAndIfcAccessButNoDesignAuthoring()
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var pm = bundle.RolePermissions["PM"];
        var expanded = PermissionCatalog.ExpandPatterns(pm.Patterns, allCodes, pm.Deny);

        Assert.Contains("permit.checklists.manage", expanded);
        Assert.Contains("design.ifc.release", expanded);
        Assert.Contains("crm.contracts.view", expanded);
        Assert.Contains("design.schedule.manage", expanded);
        Assert.DoesNotContain("design.basic.manage", expanded);
        Assert.DoesNotContain("design.shop.manage", expanded);
        Assert.DoesNotContain("crm.customers.manage", expanded);
    }

    [Fact]
    public void Bgd_GetsEveryViewPermissionAndApprovesQuotes_ButDoesNotReleaseIfc()
    {
        var bundle = RbacSeedData.Default;
        var allCodes = bundle.BaseCatalog.Select(e => e.Code).ToList();
        var bgd = bundle.RolePermissions["BGD"];
        var expanded = PermissionCatalog.ExpandPatterns(bgd.Patterns, allCodes, bgd.Deny);

        // Every .view code in the catalog should be included via the **.view pattern.
        foreach (var code in allCodes.Where(c => c.EndsWith(".view", StringComparison.Ordinal)))
        {
            Assert.Contains(code, expanded);
        }
        // NICON approval matrix 05/12/2026: BGĐ is the last step of the quote chain.
        Assert.Contains("crm.quotes.approve", expanded);
        Assert.DoesNotContain("design.ifc.release", expanded);
    }

    [Fact]
    public void Default_BusinessRoleCodesAreUniqueAndUppercase()
    {
        var bundle = RbacSeedData.Default;
        var codes = bundle.BusinessRoles.Select(r => r.Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var c in codes)
        {
            Assert.Equal(c.ToUpperInvariant(), c);
        }
    }
}
