namespace NihomeBackend.Models.Rbac;

/// <summary>
/// The permissions that open the record an approval step is about. A step names roles or role
/// groups to say who may be picked; whoever is picked must also hold these, so nobody is offered a
/// record they cannot open. Every other approval right (<c>approval.*</c>) is a plain permission.
/// </summary>
public static class ApprovalRecordPermissions
{
    public const string CodePrefix = "approval.";

    private static readonly string[] Quotes = ["crm.quotes.view", "crm.quotes.approve"];
    private static readonly string[] Contracts = ["crm.contracts.view"];
    private static readonly string[] Opportunities = ["crm.opportunities.view"];
    private static readonly string[] Tenders = ["crm.tenders.view"];
    private static readonly string[] Ifc = ["design.ifc.release"];
    private static readonly string[] Concepts = ["design.concepts.view"];
    private static readonly string[] HrRequests = ["hr.requests.view"];

    private static readonly IReadOnlyDictionary<string, string[]> ByWorkflow =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Key("quotes", "approve")] = Quotes,
            [Key("contracts", "sign")] = Contracts,
            [Key("contracts", "purchase-within-limit")] = Contracts,
            [Key("contracts", "purchase-over-limit")] = Contracts,
            [Key("proc.rfqs", "approve-within-limit")] = ["proc.rfqs.view"],
            [Key("proc.rfqs", "approve-over-limit")] = ["proc.rfqs.view"],
            [Key("opportunities", "gate1")] = Opportunities,
            [Key("tenders", "submit")] = Tenders,
            [Key("tenders", "advance-stage")] = Tenders,
            [Key("design.shop", "issue-for-construction")] = Ifc,
            [Key("design.concepts", "approve")] = Concepts,
            [Key("construction.qs", "approve")] = ["construction.qs.view"],
            [Key("construction.hse", "fine.approve")] = ["construction.hse.view", "construction.hse.fine.approve"],
            [Key("hr.recruitment", "approve")] = HrRequests,
            [Key("hr.leave", "approve")] = HrRequests,
            [Key("hr.resignation", "approve")] = HrRequests,
        };

    /// <summary>The permissions that open the record of a workflow; none for a workflow the code does not know.</summary>
    public static IReadOnlyList<string> For(string module, string action) =>
        ByWorkflow.GetValueOrDefault(Key(module, action)) ?? [];

    private static string Key(string module, string action) => $"{module.Trim()}|{action.Trim()}";
}
