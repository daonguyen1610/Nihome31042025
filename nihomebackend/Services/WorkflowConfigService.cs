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
public class WorkflowConfigService(AppDbContext db, IPermissionService permissions, ILogger<WorkflowConfigService> logger)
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
        foreach (var response in responses) await AddStepIssuesAsync(response, ct);
        return responses;
    }

    public async Task<WorkflowConfigResponse?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.WorkflowConfigs.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
        return entity == null ? null : await AddStepIssuesAsync(MapToResponse(entity), ct);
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
        return await AddStepIssuesAsync(MapToResponse(entity), ct);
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
        return await AddStepIssuesAsync(MapToResponse(entity), ct);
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

        if (req.IsActive && module == "construction.hse" && action == "fine.approve" && req.Steps.Count != 1)
            throw new WorkflowConfigValidationException("Luồng duyệt tiền phạt thầu phụ cần một bước.", "HSE_FINE_WORKFLOW");

        if (req.IsActive && module == ConstructionOperationsService.QsModule && action == "approve" && req.Steps.Count != 2)
        {
            throw new WorkflowConfigValidationException("Luồng duyệt đợt QS cần hai bước: Phòng CM kiểm tra, PM duyệt.",
                "WORKFLOW_QS_TWO_STEPS_REQUIRED");
        }

        if (req.Steps.Count == 0)
        {
            throw new WorkflowConfigValidationException("Workflow must have at least one step.");
        }
        if (module == RfqService.SelectionModule &&
            (action is RfqService.SelectionWithinAction or RfqService.SelectionOverAction) &&
            req.Steps.Count != 2)
        {
            throw new WorkflowConfigValidationException("Configure the two supplier selection steps in Approval Workflows.",
                "RFQ_SELECTION_WORKFLOW_REQUIRED");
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

        await ValidateStepsAsync(req.Steps, ct);

        var duplicate = await db.WorkflowConfigs
            .AsNoTracking()
            .AnyAsync(w => w.Module == module && w.Action == action && (excludeId == null || w.Id != excludeId), ct);
        if (duplicate)
        {
            throw new WorkflowConfigDuplicateException(module, action);
        }
    }

    private const string RoleMissing = "RoleMissing";
    private const string NoHolder = "NoHolder";

    /// <summary>
    /// Every step needs a name and at least one role or role group, each active and not a system
    /// account role, and each stored under the code the database holds.
    /// </summary>
    private async Task ValidateStepsAsync(List<WorkflowStepRequest> steps, CancellationToken ct)
    {
        if (steps.Any(step => string.IsNullOrWhiteSpace(step.Name)))
            throw new WorkflowConfigValidationException("Mỗi bước cần có tên.", "WORKFLOW_STEP_NAME_REQUIRED");
        if (steps.Any(step => new ApproverRule(step.ApproverRoles, step.ApproverRoleGroups).IsEmpty))
            throw new WorkflowConfigValidationException("Mỗi bước phải chọn ít nhất một vai trò hoặc nhóm vai trò duyệt.",
                "WORKFLOW_STEP_ROLES_REQUIRED");
        var catalog = await ApproverCatalogAsync(ct);
        foreach (var step in steps)
        {
            var unknown = step.ApproverRoles.Where(entry => !catalog.IsRole(entry))
                .Concat(step.ApproverRoleGroups.Where(code => !catalog.IsGroup(code))).FirstOrDefault();
            if (unknown is not null)
                throw new WorkflowConfigValidationException(
                    $"Vai trò hoặc nhóm vai trò \"{unknown}\" không có trong danh sách hoặc đã ngừng dùng. Chọn lại ở bước {step.Order}.",
                    "WORKFLOW_STEP_ROLE_INVALID", new Dictionary<string, object> { ["role"] = unknown, ["step"] = step.Order });
        }
    }

    /// <summary>The roles and role groups a step may name today; an entry is checked case-insensitively.</summary>
    private sealed record ApproverCatalog(IReadOnlyDictionary<string, bool> Roles, IReadOnlySet<string> Groups)
    {
        public bool IsRole(string entry)
        {
            var (role, group) = ApproverRule.SplitRole(entry);
            return Roles.TryGetValue(role, out var byDepartment) &&
                   (group is null || byDepartment && Groups.Contains(group));
        }

        public bool IsGroup(string code) => Groups.Contains(code.Trim());
    }

    private async Task<ApproverCatalog> ApproverCatalogAsync(CancellationToken ct) => new(
        (await db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsSystem)
            .Select(role => new { role.Code, role.GrantsByDepartment }).ToListAsync(ct))
        .ToDictionary(role => role.Code, role => role.GrantsByDepartment, StringComparer.OrdinalIgnoreCase),
        (await db.RoleGroups.AsNoTracking().Where(group => group.IsActive).Select(group => group.Code)
            .ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase));

    public async Task<ApproverOptionsResponse> ApproverOptionsAsync(string module, string action, CancellationToken ct = default)
    {
        var recordPermissions = ApprovalRecordPermissions.For(module, action);
        var names = (await db.Users.AsNoTracking().Where(user => user.IsActive)
            .Select(user => new { user.Id, user.FullName, user.Email }).ToListAsync(ct))
            .ToDictionary(user => user.Id, user => user.FullName ?? user.Email ?? $"#{user.Id}");
        var activeIds = names.Keys.ToList();
        async Task<List<ApproverPersonResponse>> PeopleAsync(ApproverRule rule) =>
            (await permissions.FilterByApproverRuleAsync(activeIds, rule, recordPermissions, ct))
            .Select(id => new ApproverPersonResponse(id, names[id]))
            .OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        var groups = await db.RoleGroups.AsNoTracking().Where(group => group.IsActive).OrderBy(group => group.Code)
            .Select(group => new { group.Code, group.LabelKey }).ToListAsync(ct);
        var roles = await db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsSystem)
            .OrderBy(role => role.Name).Select(role => new { role.Code, role.Name, role.LabelKey, role.GrantsByDepartment })
            .ToListAsync(ct);
        var roleOptions = new List<ApproverRoleOption>();
        foreach (var role in roles)
        {
            roleOptions.Add(new ApproverRoleOption(role.Code, role.Name, role.LabelKey, null,
                await PeopleAsync(new ApproverRule([role.Code], []))));
            if (!role.GrantsByDepartment) continue;
            foreach (var group in groups)
            {
                var entry = ApproverRule.RoleEntry(role.Code, group.Code);
                roleOptions.Add(new ApproverRoleOption(entry, role.Name, role.LabelKey, group.LabelKey,
                    await PeopleAsync(new ApproverRule([entry], []))));
            }
        }

        var groupOptions = new List<ApproverRoleGroupOption>();
        foreach (var group in groups)
            groupOptions.Add(new ApproverRoleGroupOption(group.Code, group.LabelKey,
                await PeopleAsync(new ApproverRule([], [group.Code]))));
        return new ApproverOptionsResponse(roleOptions, groupOptions);
    }

    /// <summary>Why nobody could be picked for a step; null when somebody could.</summary>
    private async Task<string?> StepIssueAsync(WorkflowStepResponse step, IReadOnlyList<string> recordPermissions,
        ApproverCatalog catalog, bool mustBeReachable, CancellationToken ct)
    {
        if (!step.ApproverRoles.All(catalog.IsRole) || !step.ApproverRoleGroups.All(catalog.IsGroup)) return RoleMissing;
        var active = await db.Users.AsNoTracking().Where(user => user.IsActive).Select(user => user.Id).ToListAsync(ct);
        var holders = await permissions.FilterByApproverRuleAsync(active,
            new ApproverRule(step.ApproverRoles, step.ApproverRoleGroups), recordPermissions, ct);
        if (holders.Count == 0) return NoHolder;
        if (!mustBeReachable) return null;
        var emails = await db.Users.AsNoTracking().Where(user => holders.Contains(user.Id))
            .Select(user => user.Email).ToListAsync(ct);
        return emails.Any(email => ContactValidation.IsValidEmail(email ?? "")) ? null : NoHolder;
    }

    private async Task<WorkflowConfigResponse> AddStepIssuesAsync(WorkflowConfigResponse response, CancellationToken ct)
    {
        if (!response.IsActive) return response;
        var isQuoteWorkflow = response.Module == QuoteApprovalChain.Module && response.Action == QuoteApprovalChain.Action;
        // Sending a quote emails its approver, so a holder without a usable email cannot be picked.
        var mustBeReachable = isQuoteWorkflow && await db.ApprovalEmailTemplates.AsNoTracking()
            .AnyAsync(t => t.Code == QuoteApprovalEmailService.Requested && t.Enabled, ct);
        var catalog = await ApproverCatalogAsync(ct);
        var rfqSelection = response.Module == RfqService.SelectionModule &&
            (response.Action is RfqService.SelectionWithinAction or RfqService.SelectionOverAction);
        var recordPermissions = ApprovalRecordPermissions.For(response.Module, response.Action);
        var index = 0;
        foreach (var step in response.Steps.OrderBy(step => step.Order))
        {
            var required = rfqSelection
                ? RfqService.DecisionPermissions(index > 0, response.Action == RfqService.SelectionOverAction)
                : recordPermissions;
            if (await StepIssueAsync(step, required, catalog, mustBeReachable, ct) is { } issue)
                response.StepIssues.Add(new WorkflowStepIssueResponse(step.Order, issue));
            index++;
        }

        return response;
    }

    private static string Normalize(string value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant();

    private static string SerializeSteps(List<WorkflowStepRequest> steps)
    {
        var ordered = steps
            .OrderBy(s => s.Order)
            .Select(s => new WorkflowStepResponse
            {
                Order = s.Order,
                Name = s.Name.Trim(),
                ApproverRoles = s.ApproverRoles.Select(entry => entry.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                ApproverRoleGroups = s.ApproverRoleGroups.Select(code => code.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                SlaHours = s.SlaHours,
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
