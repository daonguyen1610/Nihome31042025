using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>Check source and contract scope for idempotent create requests.</summary>
public sealed class ContinuationCreateIdempotencyGuard(
    AppDbContext db, IPermissionService permissions, IProjectAccessService projectAccess) : IIdempotencyRequestGuard
{
    public async Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default)
    {
        if (!int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return new UnauthorizedResult();
        context.Request.EnableBuffering();
        var isContract = IsContractCreate(context);
        var downstream = false;
        int? sourceId = null;
        int? opportunityId = null;
        int? quoteId = null;
        try
        {
            using var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: ct);
            if (body.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var property in body.RootElement.EnumerateObject())
            {
                if (property.Name.Equals("direction", StringComparison.OrdinalIgnoreCase))
                    downstream = property.Value.ValueKind == JsonValueKind.String
                        ? Enum.TryParse<ContractDirection>(property.Value.GetString(), true, out var direction) && direction == ContractDirection.Downstream
                        : property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out var raw) && raw == (int)ContractDirection.Downstream;
                if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out var id)) continue;
                if (property.Name.Equals("sourceContractId", StringComparison.OrdinalIgnoreCase)) sourceId = id;
                if (property.Name.Equals("opportunityId", StringComparison.OrdinalIgnoreCase)) opportunityId = id;
                if (property.Name.Equals("quoteId", StringComparison.OrdinalIgnoreCase)) quoteId = id;
            }
        }
        catch (JsonException) { return null; }
        finally { context.Request.Body.Position = 0; }
        if (isContract && !downstream && !await permissions.HasAsync(userId, ContractDraftAccess.ManagePermission, ct))
            return new ForbidResult();
        if (!opportunityId.HasValue && quoteId.HasValue && isContract)
            opportunityId = await db.Quotes.AsNoTracking().Where(x => x.Id == quoteId).Select(x => (int?)x.OpportunityId).SingleOrDefaultAsync(ct);
        if (opportunityId.HasValue && isContract)
        {
            var opportunity = await db.Opportunities.AsNoTracking().SingleOrDefaultAsync(x => x.Id == opportunityId, ct);
            if (opportunity?.SourceContractId is not null)
            {
                if (!await permissions.HasAsync(userId, "crm.opportunities.view", ct) ||
                    opportunity.OwnerUserId != userId && !await permissions.HasAsync(userId, "crm.opportunities.view.all", ct))
                    return new NotFoundResult();
                sourceId = opportunity.SourceContractId;
            }
        }
        if (!sourceId.HasValue) return null;
        if (!await permissions.HasAsync(userId, "crm.contracts.view", ct)) return new ForbidResult();
        var all = await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
        return await db.Contracts.AsNoTracking().AnyAsync(x => x.Id == sourceId && (all || x.OwnerUserId == userId), ct)
            ? null : new NotFoundResult();
    }

    public async Task<IActionResult?> ValidateReplayAsync(
        HttpContext context, string? responseJson, CancellationToken ct = default)
    {
        if (!IsContractCreate(context)) return null;
        if (!int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return new UnauthorizedResult();
        if (responseJson is null) return new NotFoundResult();
        using var body = JsonDocument.Parse(responseJson);
        if (body.RootElement.ValueKind != JsonValueKind.Object ||
            !body.RootElement.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var contractId))
            return new NotFoundResult();

        // The cached response records the owner at creation. The creator may replay while that owner is unchanged.
        int? originalOwner = body.RootElement.TryGetProperty("ownerUserId", out var owner) &&
            owner.ValueKind == JsonValueKind.Number && owner.TryGetInt32(out var ownerId) ? ownerId : null;
        var canManageAllDirections = await permissions.HasAsync(userId, ContractDraftAccess.ManagePermission, ct);
        var canSeeAll = await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
        if (!await db.Contracts.AsNoTracking()
            .AnyAsync(contract => contract.Id == contractId &&
                (canManageAllDirections || contract.Direction == ContractDirection.Downstream) &&
                (canSeeAll || contract.OwnerUserId == userId ||
                 originalOwner.HasValue && contract.OwnerUserId == originalOwner && contract.CreatedByUserId == userId), ct))
            return new NotFoundResult();

        // Site details in the cached response still require access to the project that supplied them.
        if (body.RootElement.TryGetProperty("projectSite", out var site) && site.ValueKind == JsonValueKind.Object &&
            (!body.RootElement.TryGetProperty("operationalProjectId", out var project) ||
             project.ValueKind != JsonValueKind.Number || !project.TryGetInt32(out var projectId) ||
             !await projectAccess.CanOpenProjectPageAsync(userId, projectId, ct)))
            return new NotFoundResult();

        return null;
    }

    private static bool IsContractCreate(HttpContext context) =>
        context.Request.Path.Value?.Contains("/contracts", StringComparison.OrdinalIgnoreCase) == true;
}
