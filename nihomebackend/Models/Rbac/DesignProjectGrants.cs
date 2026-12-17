namespace NihomeBackend.Models.Rbac;

public static class DesignProjectGrants
{
    /// <summary>Acts on every design project as its lead would, so a lead can be covered or corrected.</summary>
    public const string ManageAll = "operations.all-design-records.manage";

    /// <summary>Is told when Sales start a new design dossier, so the lead can be named and design work can start.</summary>
    public const string ReceiveNew = "design.projects.receive-new";
}
