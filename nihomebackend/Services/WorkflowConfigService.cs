using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Config-only CRUD for approval workflows. NIH-225 explicitly limits the
/// scope to definition — runtime evaluation (routing real records through
/// the chain) belongs to the follow-up stories.
/// </summary>
public class WorkflowConfigService(AppDbContext db, ILogger<WorkflowConfigService> logger)
    : IWorkflowConfigService
{
    /// <summary>NICON approval matrix (QT section 6): Lập → Kiểm tra → Phê duyệt. The creator is not a step.</summary>
    public const int MaxApprovalSteps = 3;

    private static readonly JsonSerializerOptions StepsJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<List<WorkflowConfigResponse>> ListAsync(
        bool includeInactive = false, CancellationToken ct = default)
    {
        var query = db.WorkflowConfigs.AsNoTracking();
        if (!includeInactive)
        {
            query = query.Where(w => w.IsActive);
        }

        var rows = await query
            .OrderBy(w => w.Module)
            .ThenBy(w => w.SortOrder)
            .ThenBy(w => w.Action)
            .ToListAsync(ct);
        var responses = rows.Select(MapToResponse).ToList();
        foreach (var response in responses) await AddQuoteStepIssuesAsync(response, ct);
        return responses;
    }

    public async Task<WorkflowConfigResponse?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.WorkflowConfigs.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
        return entity == null ? null : await AddQuoteStepIssuesAsync(MapToResponse(entity), ct);
    }

    public async Task<WorkflowConfigResponse> CreateAsync(
        UpsertWorkflowConfigRequest req, CancellationToken ct = default)
    {
        var module = Normalize(req.Module);
        var action = Normalize(req.Action);
        await ValidateAsync(req, module, action, excludeId: null, ct);

        var entity = new WorkflowConfig
        {
            Module = module,
            Action = action,
            Name = req.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim(),
            IsActive = req.IsActive,
            SortOrder = req.SortOrder,
            StepsJson = SerializeSteps(req.Steps),
        };
        db.WorkflowConfigs.Add(entity);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Created workflow config {Id} ({Module}/{Action})", entity.Id, entity.Module, entity.Action);
        return await AddQuoteStepIssuesAsync(MapToResponse(entity), ct);
    }

    public async Task<WorkflowConfigResponse?> UpdateAsync(
        int id, UpsertWorkflowConfigRequest req, CancellationToken ct = default)
    {
        var entity = await db.WorkflowConfigs.FindAsync(new object?[] { id }, ct);
        if (entity == null)
        {
            return null;
        }

        var module = Normalize(req.Module);
        var action = Normalize(req.Action);
        await ValidateAsync(req, module, action, excludeId: id, ct);

        entity.Module = module;
        entity.Action = action;
        entity.Name = req.Name.Trim();
        entity.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        entity.IsActive = req.IsActive;
        entity.SortOrder = req.SortOrder;
        entity.StepsJson = SerializeSteps(req.Steps);
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Updated workflow config {Id} ({Module}/{Action})", entity.Id, entity.Module, entity.Action);
        return await AddQuoteStepIssuesAsync(MapToResponse(entity), ct);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.WorkflowConfigs.FindAsync(new object?[] { id }, ct);
        if (entity == null)
        {
            return false;
        }

        db.WorkflowConfigs.Remove(entity);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Deleted workflow config {Id} ({Module}/{Action})", entity.Id, entity.Module, entity.Action);
        return true;
    }

    private async Task ValidateAsync(
        UpsertWorkflowConfigRequest req, string module, string action, int? excludeId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(module) || string.IsNullOrEmpty(action))
        {
            throw new WorkflowConfigValidationException("Module and action are required.");
        }

        if (req.Steps.Count == 0)
        {
            throw new WorkflowConfigValidationException("Workflow must have at least one step.");
        }

        // The creator (Lập) is not a step. The tender stage flow is the exception: it maps one
        // approver to each tender stage, so its length follows the stages, not this limit.
        var isTenderStageFlow = module == TenderStageFlow.Module && action == TenderStageFlow.Action;
        if (!isTenderStageFlow && req.Steps.Count > MaxApprovalSteps)
        {
            throw new WorkflowConfigValidationException(
                $"Mỗi luồng duyệt có tối đa {MaxApprovalSteps} bước (Lập → Kiểm tra → Phê duyệt), người lập không tính là một bước. Luồng này có {req.Steps.Count} bước: gộp hoặc bỏ bớt bước.",
                "WORKFLOW_TOO_MANY_STEPS",
                new Dictionary<string, object> { ["max"] = MaxApprovalSteps, ["count"] = req.Steps.Count });
        }

        var orderSet = new HashSet<int>();
        foreach (var s in req.Steps)
        {
            if (!orderSet.Add(s.Order))
            {
                throw new WorkflowConfigValidationException($"Duplicate step order '{s.Order}'.");
            }
        }

        // Co-approver roles: one person per role decides the step. Quotes and the tender stage
        // flow pick one approver per step, so they take none.
        var isQuoteWorkflow = module == QuoteApprovalChain.Module && action == QuoteApprovalChain.Action;
        var isIfcFlow = module == ApprovalDecisionRules.IfcModule && action == ApprovalDecisionRules.IfcAction;
        if ((isTenderStageFlow || isQuoteWorkflow || isIfcFlow) && req.Steps.Any(s => RolesOf(s).Count > 1))
        {
            throw new WorkflowConfigValidationException(
                "Luồng này chọn một người duyệt cho mỗi bước nên không thêm vai trò cùng duyệt.",
                "WORKFLOW_CO_APPROVER_NOT_ALLOWED");
        }
        // Checked even while the flow is off: no setting removes the PM's final approval of an IFC release.
        if (isIfcFlow)
        {
            if (ApprovalDecisionRules.IfcStepKindOf((req.Steps.OrderBy(s => s.Order).Last().ApproverRoleCode ?? "").Trim())
                != IfcStepKind.ProjectManager)
                throw new WorkflowConfigValidationException(
                    "Bước cuối của luồng Phát hành bản vẽ thi công (IFC) phải do PM duyệt. Đặt vai trò PM ở bước cuối.",
                    "WORKFLOW_IFC_PM_LAST_STEP_REQUIRED");
            if (req.Steps.Any(s => s.RequireAllApprovers))
                throw new WorkflowConfigValidationException(
                    "Mỗi bước của luồng Phát hành bản vẽ thi công (IFC) do một người duyệt. Tắt \"mọi người đều phải duyệt\".",
                    "WORKFLOW_IFC_EVERYONE_NOT_ALLOWED");
        }
        // A code that names no role (too long included) is refused below as an unknown role.
        if (req.Steps.Any(s => RolesOf(s).GroupBy(code => code, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)))
        {
            throw new WorkflowConfigValidationException(
                "Mỗi vai trò chỉ có mặt một lần trong một bước. Bỏ vai trò cùng duyệt bị trùng.",
                "WORKFLOW_STEP_ROLE_TWICE");
        }

        var approverRoleCodes = req.Steps.SelectMany(RolesOf).Distinct().ToList();
        // A department role (Trưởng bộ phận) is named with its department: DEPT_HEAD:PROCUREMENT.
        var references = approverRoleCodes.Select(RoleReference.Parse).ToList();
        var referencedCodes = references.Select(r => r.RoleCode).Distinct().ToList();
        var knownRoles = await db.Roles
            .AsNoTracking()
            .Where(r => referencedCodes.Contains(r.Code))
            .Select(r => new { r.Code, r.GrantsByDepartment })
            .ToListAsync(ct);
        var knownGroups = await db.RoleGroups.AsNoTracking().Where(g => g.IsActive).Select(g => g.Code).ToListAsync(ct);
        var departmentIssue = references.FirstOrDefault(r =>
            knownRoles.FirstOrDefault(role => string.Equals(role.Code, r.RoleCode, StringComparison.OrdinalIgnoreCase)) is { } role &&
            (role.GrantsByDepartment != (r.DepartmentCode is not null) ||
             r.DepartmentCode is not null && !knownGroups.Contains(r.DepartmentCode, StringComparer.OrdinalIgnoreCase)));
        if (departmentIssue != default)
            throw new WorkflowConfigValidationException(departmentIssue.DepartmentCode is null
                ? $"Bước duyệt của vai trò {departmentIssue.RoleCode} cần chọn phòng ban (ví dụ Trưởng bộ phận phòng Cung ứng)."
                : $"Vai trò {departmentIssue.RoleCode} không gắn phòng ban, hoặc phòng {departmentIssue.DepartmentCode} không còn dùng. Chọn lại người duyệt cho bước này.",
                "WORKFLOW_STEP_DEPARTMENT_INVALID");
        var unknown = references.Where(r => !knownRoles.Any(role =>
                string.Equals(role.Code, r.RoleCode, StringComparison.OrdinalIgnoreCase)))
            .Select(r => r.ToString()).ToList();
        // The active quote workflow names a deleted role as a blocked step, with the others.
        if (unknown.Count > 0 && !(isQuoteWorkflow && req.IsActive))
        {
            throw new WorkflowConfigValidationException(
                $"Vai trò duyệt không còn tồn tại: {string.Join(", ", unknown)}. Chọn vai trò khác cho các bước này.");
        }

        // The quote workflow is applied when a quote is sent for approval, so while it is on every
        // step must be one that someone can decide. Turning it off stays possible as it is.
        if (req.IsActive && isQuoteWorkflow)
        {
            var issues = await QuoteRoleIssuesAsync(approverRoleCodes, ct);
            var blocked = req.Steps.OrderBy(step => step.Order)
                .Select((step, index) => (Number: index + 1,
                    Issue: issues.GetValueOrDefault(step.ApproverRoleCode.Trim())))
                .Where(item => item.Issue is not null && item.Issue.Issue != NoEligibleUser)
                .ToList();
            if (blocked.Count > 0)
            {
                var lines = new List<string>();
                foreach (var (number, issue) in blocked)
                {
                    var name = await SourceLabels.VietnameseAsync(db, issue!.RoleLabelKey, issue.RoleName, ct);
                    lines.Add(issue.Issue switch
                    {
                        RoleMissing => $"Bước {number}: vai trò của bước đã bị xoá.",
                        RoleInactive => $"Bước {number} ({name}): vai trò đã ngừng dùng.",
                        _ => $"Bước {number} ({name}): vai trò chưa có quyền \"Xem báo giá\" và \"Duyệt báo giá\".",
                    });
                }
                throw new WorkflowConfigValidationException(
                    $"Chưa lưu được luồng duyệt báo giá vì không ai duyệt được các bước sau. {string.Join(" ", lines)} Cấp quyền hoặc bật lại vai trò ở Phân quyền, hoặc chọn vai trò khác.",
                    "QUOTE_WORKFLOW_STEPS_BLOCKED",
                    new Dictionary<string, object>
                    {
                        ["items"] = blocked.Select(item => new
                        {
                            step = item.Number,
                            issue = item.Issue!.Issue,
                            roleLabelKey = item.Issue.RoleLabelKey ?? "",
                            roleName = item.Issue.RoleName,
                        }).ToList(),
                    });
            }
            // Everyone in an "everyone approves" step is in the chain once already, so the same
            // role in another step would put each of them in it twice: no quote could be sent.
            var repeated = req.Steps.GroupBy(step => step.ApproverRoleCode.Trim(), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1 && group.Any(step => step.RequireAllApprovers));
            if (repeated is not null)
            {
                var repeatedRole = RoleReference.Parse(repeated.Key).RoleCode;
                var role = await db.Roles.AsNoTracking().Where(item => item.Code == repeatedRole)
                    .Select(item => new { item.Name, item.LabelKey }).FirstAsync(ct);
                var name = await SourceLabels.VietnameseAsync(db, role.LabelKey, role.Name, ct);
                throw new WorkflowConfigValidationException(
                    $"Vai trò {name} có bước \"mọi người đều phải duyệt\" nên không lặp lại ở bước khác: mỗi người chỉ duyệt một bước. Gộp các bước của vai trò này làm một.",
                    "QUOTE_WORKFLOW_EVERYONE_ROLE_REPEATED",
                    new Dictionary<string, object> { ["roleLabelKey"] = role.LabelKey ?? "", ["roleName"] = role.Name });
            }
        }

        var duplicate = await db.WorkflowConfigs
            .AsNoTracking()
            .AnyAsync(w => w.Module == module && w.Action == action && (excludeId == null || w.Id != excludeId), ct);
        if (duplicate)
        {
            throw new WorkflowConfigDuplicateException(module, action);
        }
    }

    private const string RoleInactive = "RoleInactive";
    private const string RoleCannotApprove = "RoleCannotApprove";
    private const string NoEligibleUser = "NoEligibleUser";
    private const string RoleMissing = "RoleMissing";
    private static readonly string[] QuoteApproverActions = ["view", "approve"];

    private sealed record RoleIssue(string RoleCode, string? RoleLabelKey, string RoleName, string Issue);

    /// <summary>
    /// Why nobody can approve a quote step of each role, if so: the role is inactive, lacks
    /// the active quote view/approve grants (the grants the permission check reads), or has
    /// no active member with a usable email.
    /// </summary>
    private async Task<Dictionary<string, RoleIssue>> QuoteRoleIssuesAsync(IReadOnlyCollection<string> roleCodes,
        CancellationToken ct)
    {
        var references = roleCodes.Select(code => (Text: code, Reference: RoleReference.Parse(code))).ToList();
        var codes = references.Select(r => r.Reference.RoleCode).Distinct().ToList();
        var groupCodes = references.Select(r => r.Reference.DepartmentCode).OfType<string>().Distinct().ToList();
        var groups = await db.RoleGroups.AsNoTracking().Where(g => groupCodes.Contains(g.Code))
            .ToDictionaryAsync(g => g.Code, g => g.Id, StringComparer.OrdinalIgnoreCase, ct);
        var roles = await db.Roles.AsNoTracking()
            .Where(role => codes.Contains(role.Code))
            .Select(role => new { role.Id, role.Code, role.Name, role.LabelKey, role.IsActive })
            .ToListAsync(ct);
        var roleIds = roles.Select(role => role.Id).ToList();
        // Quote grants per role and department; a department role holds them per department.
        var grants = await db.RolePermissions.AsNoTracking()
            .Where(grant => roleIds.Contains(grant.RoleId) && grant.Permission.IsActive &&
                grant.Permission.Module == "crm.quotes" && QuoteApproverActions.Contains(grant.Permission.Action))
            .Select(grant => new { grant.RoleId, grant.RoleGroupId, grant.Permission.Action }).ToListAsync(ct);
        var users = await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.RoleEntityId != null && roleIds.Contains(user.RoleEntityId.Value))
            .Select(user => new { RoleId = user.RoleEntityId!.Value, user.DepartmentRoleGroupId, user.Email }).ToListAsync(ct);
        var issues = new Dictionary<string, RoleIssue>(StringComparer.OrdinalIgnoreCase);
        foreach (var (text, reference) in references)
        {
            var role = roles.FirstOrDefault(item => string.Equals(item.Code, reference.RoleCode, StringComparison.OrdinalIgnoreCase));
            int? groupId = reference.DepartmentCode is { } department && groups.TryGetValue(department, out var id) ? id : null;
            if (role is null || reference.DepartmentCode is not null && groupId is null)
            {
                // A role (or department) deleted since the step was saved: nobody can hold it.
                issues[text] = new RoleIssue(text, null, text, RoleMissing);
                continue;
            }
            var held = grants.Where(grant => grant.RoleId == role.Id &&
                    (grant.RoleGroupId == null || grant.RoleGroupId == groupId))
                .Select(grant => grant.Action).Distinct().Count();
            var issue = !role.IsActive ? RoleInactive
                : held < QuoteApproverActions.Length ? RoleCannotApprove
                : !users.Any(user => user.RoleId == role.Id && (groupId == null || user.DepartmentRoleGroupId == groupId) &&
                    ContactValidation.IsValidEmail(user.Email)) ? NoEligibleUser
                : null;
            if (issue is not null) issues[text] = new RoleIssue(text, role.LabelKey, role.Name, issue);
        }
        return issues;
    }

    private async Task<WorkflowConfigResponse> AddQuoteStepIssuesAsync(WorkflowConfigResponse response, CancellationToken ct)
    {
        // Only the quote workflow is applied, and only while it is on.
        if (!response.IsActive || response.Module != QuoteApprovalChain.Module ||
            response.Action != QuoteApprovalChain.Action)
            return response;
        var issues = await QuoteRoleIssuesAsync(
            response.Steps.Select(step => step.ApproverRoleCode).Distinct().ToList(), ct);
        response.StepIssues = response.Steps
            .Where(step => issues.ContainsKey(step.ApproverRoleCode))
            .Select(step =>
            {
                var issue = issues[step.ApproverRoleCode];
                return new WorkflowStepIssueResponse(step.Order, issue.RoleCode, issue.RoleLabelKey, issue.RoleName, issue.Issue);
            }).ToList();
        return response;
    }

    private static string Normalize(string value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant();

    private static List<string> RolesOf(WorkflowStepRequest step) =>
        QuoteApprovalChain.StepRoles(step.ApproverRoleCode, step.AdditionalApproverRoleCodes);

    private static string SerializeSteps(List<WorkflowStepRequest> steps)
    {
        var ordered = steps
            .OrderBy(s => s.Order)
            .Select(s => new WorkflowStepResponse
            {
                Order = s.Order,
                Name = s.Name.Trim(),
                ApproverRoleCode = s.ApproverRoleCode.Trim(),
                AdditionalApproverRoleCodes = RolesOf(s).Skip(1).ToList() is { Count: > 0 } coApprovers ? coApprovers : null,
                SlaHours = s.SlaHours,
                RequireAllApprovers = s.RequireAllApprovers,
                ConditionExpression = string.IsNullOrWhiteSpace(s.ConditionExpression) ? null : s.ConditionExpression.Trim(),
            })
            .ToList();
        return JsonSerializer.Serialize(ordered, StepsJsonOptions);
    }

    private static List<WorkflowStepResponse> DeserializeSteps(string stepsJson)
    {
        if (string.IsNullOrWhiteSpace(stepsJson)) return new List<WorkflowStepResponse>();
        try
        {
            return JsonSerializer.Deserialize<List<WorkflowStepResponse>>(stepsJson, StepsJsonOptions)
                   ?? new List<WorkflowStepResponse>();
        }
        catch (JsonException)
        {
            return new List<WorkflowStepResponse>();
        }
    }

    private static WorkflowConfigResponse MapToResponse(WorkflowConfig entity) => new()
    {
        Id = entity.Id,
        Module = entity.Module,
        Action = entity.Action,
        Name = entity.Name,
        Description = entity.Description,
        IsActive = entity.IsActive,
        SortOrder = entity.SortOrder,
        Steps = DeserializeSteps(entity.StepsJson),
        CreatedAt = entity.CreatedAt,
        UpdatedAt = entity.UpdatedAt,
    };
}
