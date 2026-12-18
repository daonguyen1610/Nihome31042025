namespace NihomeBackend.Models.DTOs.Responses;

public class WorkflowStepResponse
{
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<string> ApproverRoles { get; set; } = new();
    public List<string> ApproverRoleGroups { get; set; } = new();
    public int SlaHours { get; set; }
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

/// <param name="Issue">RoleMissing (a role or role group of the step is gone or inactive) or NoHolder (nobody qualifies).</param>
public sealed record WorkflowStepIssueResponse(int Order, string Issue);

/// <summary>The roles and role groups an approval step of one workflow may name, each with the people it offers.</summary>
public sealed record ApproverOptionsResponse(List<ApproverRoleOption> Roles, List<ApproverRoleGroupOption> RoleGroups);

/// <param name="Value">What a step stores: <c>ROLE_CODE</c> or <c>ROLE_CODE:GROUP_CODE</c>.</param>
public sealed record ApproverRoleOption(string Value, string Name, string? LabelKey, string? DepartmentLabelKey,
    List<ApproverPersonResponse> People);

public sealed record ApproverRoleGroupOption(string Value, string LabelKey, List<ApproverPersonResponse> People);

public sealed record ApproverPersonResponse(int Id, string Name);
