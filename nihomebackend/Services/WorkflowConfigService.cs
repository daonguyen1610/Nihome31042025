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
        var isTenderSubmitFlow = module == TenderStageFlow.Module && action == TenderStageFlow.SubmitAction;
        if ((isTenderStageFlow || isTenderSubmitFlow || isQuoteWorkflow || isIfcFlow) && req.Steps.Any(s => PermissionsOf(s).Count > 1))
        {
            throw new WorkflowConfigValidationException(
                "Luồng này chọn một người duyệt cho mỗi bước nên không thêm quyền cùng duyệt.",
                "WORKFLOW_CO_APPROVER_NOT_ALLOWED");
        }

        if (isIfcFlow && req.Steps.Any(s => s.RequireAllApprovers))
        {
            throw new WorkflowConfigValidationException(
                "Mỗi bước của luồng Phát hành bản vẽ thi công (IFC) do một người duyệt. Tắt \"mọi người đều phải duyệt\".",
                "WORKFLOW_IFC_EVERYONE_NOT_ALLOWED");
        }

        if (req.Steps.Any(s => PermissionsOf(s).GroupBy(code => code, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)))
        {
            throw new WorkflowConfigValidationException(
                "Mỗi quyền chỉ có mặt một lần trong một bước. Bỏ quyền cùng duyệt bị trùng.",
                "WORKFLOW_STEP_PERMISSION_TWICE");
        }

        if (req.Steps.SelectMany(PermissionsOf).Any(code => !ApprovalPermissions.IsStepPermission(code)) ||
            req.Steps.Any(s => PermissionsOf(s).Count == 0))
        {
            throw new WorkflowConfigValidationException(
                "Mỗi bước phải chọn một quyền duyệt có trong danh sách.",
                "WORKFLOW_STEP_PERMISSION_INVALID");
        }

        if (req.IsActive && isQuoteWorkflow)
        {
            var repeated = req.Steps.GroupBy(step => step.ApproverPermission.Trim(), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1 && group.Any(step => step.RequireAllApprovers));
            if (repeated is not null)
            {
                var labelKey = ApprovalPermissions.LabelKey(repeated.Key);
                var name = await SourceLabels.VietnameseAsync(db, labelKey, repeated.Key, ct);
                throw new WorkflowConfigValidationException(
                    $"Quyền \"{name}\" có bước \"mọi người đều phải duyệt\" nên không lặp lại ở bước khác: mỗi người chỉ duyệt một bước.",
                    "QUOTE_WORKFLOW_EVERYONE_ROLE_REPEATED",
                    new Dictionary<string, object> { ["roleLabelKey"] = labelKey, ["roleName"] = name });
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

    private const string PermissionUnknown = "PermissionUnknown";
    private const string NoHolder = "NoHolder";

    public async Task<List<ApprovalPermissionResponse>> ApprovalPermissionsAsync(CancellationToken ct = default)
    {
        var names = (await db.Users.AsNoTracking().Where(user => user.IsActive)
            .Select(user => new { user.Id, user.FullName, user.Email })
            .ToListAsync(ct))
            .ToDictionary(user => user.Id, user => user.FullName ?? user.Email ?? $"#{user.Id}");
        var roles = await RolesByPermissionAsync(ct);
        var responses = new List<ApprovalPermissionResponse>();
        foreach (var code in ApprovalPermissions.Required.Keys)
        {
            var holders = await HoldersAsync(code, ct);
            var people = holders.Where(names.ContainsKey).Select(id => names[id])
                .Order(StringComparer.CurrentCultureIgnoreCase).ToList();
            responses.Add(new ApprovalPermissionResponse(code, ApprovalPermissions.LabelKey(code), people,
                roles.GetValueOrDefault(code) ?? []));
        }

        return responses.OrderBy(item => item.Code, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Per approval permission, the active roles that grant it and the permissions that open the record.
    /// A filter for the editor only: the step still stores the permission, never a role.
    /// </summary>
    private async Task<Dictionary<string, List<ApprovalPermissionRoleResponse>>> RolesByPermissionAsync(
        CancellationToken ct)
    {
        var codes = ApprovalPermissions.Required.SelectMany(pair => pair.Value.Append(pair.Key)).Distinct().ToList();
        var grants = (await db.RolePermissions.AsNoTracking()
            .Where(grant => grant.Role.IsActive && grant.Permission.IsActive && codes.Contains(
                grant.Permission.Module + RbacConventions.CodeSeparator + grant.Permission.Action))
            .Select(grant => new
            {
                Code = grant.Permission.Module + RbacConventions.CodeSeparator + grant.Permission.Action,
                Role = new ApprovalPermissionRoleResponse(grant.RoleId, grant.Role.Name, grant.Role.LabelKey,
                    grant.Role.RoleGroupId, grant.Role.RoleGroup == null ? null : grant.Role.RoleGroup.LabelKey),
            }).ToListAsync(ct)).ToLookup(grant => grant.Role.RoleId);
        return ApprovalPermissions.Required.Keys.ToDictionary(code => code, code => grants
            .Where(role => new[] { code }.Concat(ApprovalPermissions.Required[code])
                .All(needed => role.Any(grant => grant.Code == needed)))
            .Select(role => role.First().Role).OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The active people an approval step naming <paramref name="code"/> could offer.</summary>
    private async Task<IReadOnlySet<int>> HoldersAsync(string code, CancellationToken ct)
    {
        var active = await db.Users.AsNoTracking().Where(user => user.IsActive).Select(user => user.Id).ToListAsync(ct);
        return await permissions.FilterByRolePermissionsAsync(active, [code, .. ApprovalPermissions.Required[code]], ct);
    }

    /// <summary>Why nobody could be picked for a step permission; null when somebody could.</summary>
    private async Task<string?> StepIssueAsync(string code, bool mustBeReachable, CancellationToken ct)
    {
        if (!ApprovalPermissions.IsStepPermission(code)) return PermissionUnknown;
        var holders = await HoldersAsync(code, ct);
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
        foreach (var step in response.Steps)
        {
            var codes = QuoteApprovalChain.StepPermissions(step.ApproverPermission, step.AdditionalApproverPermissions);
            foreach (var code in codes)
            {
                if (await StepIssueAsync(code, mustBeReachable, ct) is { } issue)
                {
                    response.StepIssues.Add(new WorkflowStepIssueResponse(step.Order, code,
                        ApprovalPermissions.IsStepPermission(code) ? ApprovalPermissions.LabelKey(code) : null, issue));
                }
            }
        }

        return response;
    }

    private static string Normalize(string value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant();

    private static List<string> PermissionsOf(WorkflowStepRequest step) =>
        QuoteApprovalChain.StepPermissions(step.ApproverPermission, step.AdditionalApproverPermissions);

    private static string SerializeSteps(List<WorkflowStepRequest> steps)
    {
        var ordered = steps
            .OrderBy(s => s.Order)
            .Select(s => new WorkflowStepResponse
            {
                Order = s.Order,
                Name = s.Name.Trim(),
                ApproverPermission = s.ApproverPermission.Trim(),
                AdditionalApproverPermissions = PermissionsOf(s).Skip(1).ToList() is { Count: > 0 } coApprovers ? coApprovers : null,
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
