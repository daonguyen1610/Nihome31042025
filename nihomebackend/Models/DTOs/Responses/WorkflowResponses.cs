namespace NihomeBackend.Models.DTOs.Responses;

public class WorkflowStepResponse
{
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ApproverPermission { get; set; } = string.Empty;
    /// <summary>Co-approver permissions of the step; left out when there are none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? AdditionalApproverPermissions { get; set; }
    public int SlaHours { get; set; }
    public bool RequireAllApprovers { get; set; }
    public string? ConditionExpression { get; set; }
}

public class WorkflowConfigResponse
{
    public int Id { get; set; }
    public string Module { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
    public List<WorkflowStepResponse> Steps { get; set; } = new();

    /// <summary>
    /// Steps of an active workflow that nobody can approve today, so the administrator sees it
    /// before a record is blocked.
    /// </summary>
    public List<WorkflowStepIssueResponse> StepIssues { get; set; } = new();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <param name="Issue">PermissionUnknown (pick an approval permission) or NoHolder.</param>
public sealed record WorkflowStepIssueResponse(int Order, string Permission, string? LabelKey, string Issue);

/// <summary>
/// A permission an approval step may name, with the people who can be picked today and the roles
/// that grant it, so ADMIN can narrow the list by role or role group.
/// </summary>
public sealed record ApprovalPermissionResponse(string Code, string LabelKey, List<string> People,
    List<ApprovalPermissionRoleResponse> Roles);

public sealed record ApprovalPermissionRoleResponse(int RoleId, string Name, string? LabelKey, int? GroupId,
    string? GroupLabelKey);
