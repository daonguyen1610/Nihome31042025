namespace NihomeBackend.Models.Rbac;

/// <summary>The roles the shipped workflows start with, shared by the seed and the code fallbacks.</summary>
public static class DefaultApproverRules
{
    public static readonly ApproverRule CrmHead =
        new([ApproverRule.RoleEntry(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Crm)], []);
    public static readonly ApproverRule ProcurementHead =
        new([ApproverRule.RoleEntry(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Procurement)], []);
    public static readonly ApproverRule Board = new([RbacRoleCodes.BoardOfDirectors], []);
    public static readonly ApproverRule ProjectManager = new([RbacRoleCodes.ProjectManager], []);
    public static readonly ApproverRule DesignManager = new([RbacRoleCodes.DesignManager], []);
    public static readonly ApproverRule TenderQs = new([RbacRoleCodes.TenderQs], []);
}
