namespace NihomeBackend.Models.Rbac;

/// <summary>
/// The permissions an approval step may name. Whoever holds the step's permission, plus the
/// permissions that open the record, is offered to the submitter. They have their own module so a
/// wildcard such as <c>crm.**</c> never grants one by accident.
/// </summary>
public static class ApprovalPermissions
{
    public const string Module = "approval";
    public const string CodePrefix = Module + ".";

    public const string QuoteSalesCheck = "approval.quotes.sales-check";
    public const string QuoteBoard = "approval.quotes.board";
    public const string ContractLegal = "approval.contracts.legal";
    public const string ContractFinance = "approval.contracts.finance";
    public const string ContractSales = "approval.contracts.sales";
    public const string ContractBoard = "approval.contracts.board";
    public const string PurchaseProcurement = "approval.purchase-contracts.procurement";
    public const string PurchaseBoard = "approval.purchase-contracts.board";
    public const string PurchaseProject = "approval.purchase-contracts.project";
    public const string OpportunitySalesCheck = "approval.opportunities.sales-check";
    public const string OpportunityBoard = "approval.opportunities.board";
    public const string TenderSalesCheck = "approval.tenders.sales-check";
    public const string TenderBoard = "approval.tenders.board";
    public const string TenderQs = "approval.tenders.qs";
    public const string IfcDesignCheck = "approval.ifc.design-check";
    public const string IfcProjectApprove = "approval.ifc.project-approve";

    /// <summary>The concept step reuses the existing permission to finalise a concept.</summary>
    public const string ConceptFinalize = "design.concepts.finalize";

    private static readonly string[] Quotes = ["crm.quotes.view", "crm.quotes.approve"];
    private static readonly string[] Contracts = ["crm.contracts.view"];
    private static readonly string[] Opportunities = ["crm.opportunities.view"];
    private static readonly string[] Tenders = ["crm.tenders.view"];
    private static readonly string[] Ifc = ["design.ifc.release"];

    /// <summary>Each step permission with the permissions its approver also needs to open the record.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Required =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [QuoteSalesCheck] = Quotes,
            [QuoteBoard] = Quotes,
            [ContractLegal] = Contracts,
            [ContractFinance] = Contracts,
            [ContractSales] = Contracts,
            [ContractBoard] = Contracts,
            [PurchaseProcurement] = Contracts,
            [PurchaseBoard] = Contracts,
            [PurchaseProject] = Contracts,
            [OpportunitySalesCheck] = Opportunities,
            [OpportunityBoard] = Opportunities,
            [TenderSalesCheck] = Tenders,
            [TenderBoard] = Tenders,
            [TenderQs] = Tenders,
            [IfcDesignCheck] = Ifc,
            [IfcProjectApprove] = Ifc,
            [ConceptFinalize] = ["design.concepts.view"],
        };

    public static bool IsStepPermission(string? code) => code is not null && Required.ContainsKey(code.Trim());

    /// <summary>The translation key of the permission's plain name, as the role matrix shows it.</summary>
    public static string LabelKey(string code) => "rbac.perm." + code + ".label";

    /// <summary>
    /// Approval chains sent before steps named a permission stored a role reference (no dot). Those
    /// records keep their named approver and need only the permissions that open the record.
    /// </summary>
    public static bool IsLegacyRoleReference(string stored) => !stored.Contains('.');
}
