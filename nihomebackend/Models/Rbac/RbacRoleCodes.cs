namespace NihomeBackend.Models.Rbac;

/// <summary>
/// Canonical codes for built-in roles seeded by the application. Role.Code
/// remains a string because administrators may add custom roles at runtime.
/// </summary>
public static class RbacRoleCodes
{
    public const string SuperAdmin = "SUPER_ADMIN";
    public const string Admin = "ADMIN";
    public const string User = "USER";
    public const string Sale = "SALE";
    public const string DesignManager = "DESIGN_MANAGER";
    public const string Architect = "ARCHITECT";
    public const string MepEngineer = "MEP_ENGINEER";
    public const string StructuralEngineer = "STRUCT_ENGINEER";
    public const string ProjectManager = "PM";
    public const string SiteCommander = "SITE_COMMANDER";
    public const string SiteQaQc = "SITE_QAQC";
    public const string LegalOfficer = "LEGAL_OFFICER";
    /// <summary>QS công trường (BCH): site quantities, VO, RFI, resource requests.</summary>
    public const string SiteQs = "SITE_QS";
    /// <summary>Kỹ sư đấu thầu / QS văn phòng (QLDA): tender BOQ, estimates, quotations.</summary>
    public const string TenderQs = "TENDER_QS";
    public const string Procurement = "PROCUREMENT";
    public const string Accountant = "ACCOUNTANT";
    public const string HumanResources = "HR";
    public const string Warehouse = "WAREHOUSE";
    public const string BoardOfDirectors = "BGD";
    /// <summary>
    /// Trưởng bộ phận (PRD v2 section 4): one role tied to a department; its grants are kept per
    /// department (<see cref="Role.GrantsByDepartment"/>).
    /// </summary>
    public const string DepartmentHead = "DEPT_HEAD";
}

/// <summary>
/// Roles retired by NICON N-05 (16 roles). Only the one-time conversion in
/// <c>RbacRoleConsolidation</c> reads them; new code must not.
/// </summary>
public static class LegacyRbacRoleCodes
{
    public const string SalesManager = "SALES_MANAGER";
    public const string Design = "DESIGN";
    public const string DesignLead = "DESIGN_LEAD";
    public const string QuantitySurveyor = "QS";
    public const string ProcurementManager = "PROCUREMENT_MANAGER";
    // Roles NICON reported on niconvn.com (Góp ý v2, N-05) that the seed never shipped.
    public const string CmManager = "CM_MANAGER";
    public const string CivilEngineer = "CIVIL_ENGINEER";
    public const string ViceDesignManager = "V_DESIGN_MANAGER";
}

public static class RoleGroupCodes
{
    public const string Construction = "CONSTRUCTION";
    public const string Crm = "CRM";
    public const string Design = "DESIGN";
    public const string Finance = "FINANCE";
    public const string HumanResources = RbacRoleCodes.HumanResources;
    public const string Procurement = RbacRoleCodes.Procurement;
}
