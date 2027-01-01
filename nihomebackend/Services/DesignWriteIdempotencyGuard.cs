using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed class DesignWriteIdempotencyGuard(
    AppDbContext db, IPermissionService permissions, IProjectAccessService access) : IIdempotencyRequestGuard
{
    public async Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default)
    {
        if (!TryUserId(context, out var userId)) return Error(401, "UNAUTHENTICATED", "Vui lòng đăng nhập.");
        var path = context.Request.Path.Value ?? "";
        if (path.Contains("/concept-options/", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(context.Request.RouteValues["id"]?.ToString(), out var optionId))
        {
            var dossierId = await access.ResolveDesignProjectIdAsync(DesignProjectResourceType.ConceptOption, optionId, ct);
            if (dossierId is null || !await access.CanViewDesignProjectAsync(userId, dossierId.Value, ct))
                return NotFound();
            return await CanEditDossierAsync(userId, dossierId.Value, ct)
                ? null : Error(403, ConceptDossierEditForbiddenException.Code, "Bạn cần quyền Sửa hồ sơ thiết kế.");
        }
        if (int.TryParse(context.Request.RouteValues["projectId"]?.ToString(), out var designId) &&
            path.Contains("/design-projects/", StringComparison.OrdinalIgnoreCase))
            return await ValidateReviewAsync(context, userId, designId, ct);
        var fromOpportunity = context.Request.RouteValues.TryGetValue("id", out var routeId) &&
            int.TryParse(routeId?.ToString(), out _);
        var createPermission = fromOpportunity ? "operations.projects.manage" : "design.projects.manage";
        if (!await permissions.HasAsync(userId, createPermission, ct) ||
            !await permissions.HasAsync(userId, "crm.opportunities.manage", ct))
            return Error(403, "FORBIDDEN", "Bạn không có quyền tạo hồ sơ thiết kế.");

        context.Request.EnableBuffering();
        var position = context.Request.Body.Position;
        int? projectId;
        var requiresTeam = !fromOpportunity;
        try
        {
            using var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: ct);
            if (body.RootElement.ValueKind != JsonValueKind.Object) return null;
            var project = ReadId(body.RootElement, "operationalProjectId");
            var contract = ReadId(body.RootElement, "contractId");
            if (fromOpportunity)
            {
                var opportunityId = int.Parse(routeId!.ToString()!);
                var canViewAll = await permissions.HasAsync(userId, "crm.opportunities.view.all", ct);
                var opportunity = await db.Opportunities.AsNoTracking()
                    .Where(item => item.Id == opportunityId && (canViewAll || item.OwnerUserId == userId))
                    .Select(item => new { item.OperationalProjectId })
                    .SingleOrDefaultAsync(ct);
                if (opportunity is null) return NotFound();
                projectId = opportunity.OperationalProjectId ?? project;
                requiresTeam = ReadId(body.RootElement, "designManagerUserId").HasValue ||
                    ReadId(body.RootElement, "designLeadUserId").HasValue ||
                    body.RootElement.TryGetProperty("directMembers", out var members) &&
                    members.ValueKind == JsonValueKind.Array && members.GetArrayLength() > 0;
            }
            else
            {
                projectId = await access.ResolveDesignCreateOperationalProjectIdAsync(project, contract, ct);
            }
        }
        catch (JsonException)
        {
            return null;
        }
        finally
        {
            context.Request.Body.Position = position;
        }
        if (projectId is not { } id) return null;
        if (!await access.CanViewOperationalProjectAsync(userId, id, ct)) return NotFound();
        return !requiresTeam || await access.CanManageTeamAsync(userId, id, ct)
            ? null : Error(403, "FORBIDDEN", "Bạn cần quyền quản lý đội Dự án.");
    }

    public async Task<IActionResult?> ValidateReplayAsync(HttpContext context, string? responseJson, CancellationToken ct)
    {
        if (!TryUserId(context, out var userId)) return Error(401, "UNAUTHENTICATED", "Vui lòng đăng nhập.");
        if (context.Request.RouteValues.ContainsKey("projectId") ||
            (context.Request.Path.Value?.Contains("/concept-options/", StringComparison.OrdinalIgnoreCase) ?? false))
            return null;
        if (responseJson is null) return NotFound();
        using var body = JsonDocument.Parse(responseJson);
        var result = body.RootElement.TryGetProperty("designProject", out var dossier) ? dossier : body.RootElement;
        var id = ReadId(result, "id");
        var contract = ReadId(result, "contractId");
        return id.HasValue && await access.CanOpenDesignDossierAsync(userId, id.Value, ct)
            && (!contract.HasValue || await access.CanReadContractAsync(userId, contract.Value, ct))
            ? null
            : NotFound();
    }

    private static bool TryUserId(HttpContext context, out int id) => int.TryParse(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("sub"), out id);

    internal static ObjectResult Error(int status, string code, string message, string? field = null) =>
        new(new { code, message, field, details = (object?)null }) { StatusCode = status };

    private static ObjectResult NotFound() => Error(404, "NOT_FOUND", "Không tìm thấy hồ sơ trong phạm vi của bạn.");

    private async Task<bool> CanEditDossierAsync(int userId, int designId, CancellationToken ct) =>
        await permissions.HasAsync(userId, DesignProjectGrants.ManageAll, ct) ||
        await access.HasDesignTeamPermissionAsync(userId, designId, DesignProjectAction.Update, ct);

    private async Task<IActionResult?> ValidateReviewAsync(HttpContext context, int userId, int designId, CancellationToken ct)
    {
        if (!await access.CanViewDesignProjectAsync(userId, designId, ct)) return NotFound();
        if (!await CanEditDossierAsync(userId, designId, ct))
            return Error(403, "DESIGN_STAGE_FORBIDDEN", "Bạn cần quyền Sửa hồ sơ thiết kế.");
        if (int.TryParse(context.Request.RouteValues["reviewId"]?.ToString(), out var reviewId))
        {
            return await db.DesignReviews.AnyAsync(item => item.Id == reviewId && item.DesignProjectId == designId, ct)
                ? null : NotFound();
        }

        context.Request.EnableBuffering();
        var position = context.Request.Body.Position;
        try
        {
            using var request = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: ct);
            if (request.RootElement.ValueKind != JsonValueKind.Object) return null;
            var decision = ReadString(request.RootElement, "decision");
            if (decision != "AdvanceOnly" &&
                (!Enum.TryParse<DesignReviewStatus>(decision, true, out var parsed) || parsed != DesignReviewStatus.ClientApproved))
                return null;
            var stage = ReadString(request.RootElement, "stage");
            if (!Enum.TryParse<DesignReviewStage>(stage, true, out var parsedStage)) return null;
            var code = parsedStage switch
            {
                DesignReviewStage.Concept => "design.concepts.finalize",
                DesignReviewStage.BasicDesign => "design.basic.approve",
                DesignReviewStage.ShopDrawing => "design.shop.approve",
                _ => null,
            };
            return code is null || await permissions.HasAsync(userId, code, ct) &&
                await access.CanApproveDesignProjectAsync(userId, designId, ct)
                ? null : Error(403, "DESIGN_STAGE_FORBIDDEN", "Bạn chưa có quyền chốt giai đoạn.");
        }
        catch (JsonException) { return null; }
        finally { context.Request.Body.Position = position; }
    }

    private static string? ReadString(JsonElement body, string name) =>
        body.EnumerateObject().LastOrDefault(field =>
            string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: JsonValueKind.String } value
            ? value.GetString()
            : null;

    private static int? ReadId(JsonElement body, string name)
    {
        if (body.ValueKind != JsonValueKind.Object) return null;
        foreach (var field in body.EnumerateObject())
        {
            if (field.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                field.Value.ValueKind == JsonValueKind.Number && field.Value.TryGetInt32(out var id))
                return id;
        }
        return null;
    }
}
