using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NihomeBackend.Infrastructure;

namespace NihomeBackend.Services;

/// <summary>
/// A stored reply carries record content and no action runs to check the caller again, so a replay
/// is sent only after the endpoint's request guard or the project named by its route still lets them in.
/// </summary>
public static class ReplayScope
{
    internal static bool IsDecision(HttpContext http) =>
        http.GetEndpoint()?.Metadata.GetMetadata<DelegableDecisionAttribute>() is not null;

    public static async Task<IActionResult?> ValidateAsync(
        ResourceExecutingContext context, Type? requestGuardType, CancellationToken ct,
        bool requestGuardAlreadyChecked = false)
    {
        var http = context.HttpContext;
        var decision = IsDecision(http);
        if (decision && UploadSessionFormFilter.UserId(http.User) is null) return new UnauthorizedResult();

        // A pending assignment can be the caller's only project access. The saved decision
        // is already bound to that caller, and MVC has run the authorization filters.
        var ownDecision = decision && (requestGuardType is null || requestGuardType == typeof(RfqIdempotencyGuard));
        if (!requestGuardAlreadyChecked && !ownDecision && requestGuardType is not null &&
            await GuardAsync(requestGuardType, http, ct) is { } refused)
            return refused;

        if (http.GetEndpoint()?.Metadata.GetMetadata<ReplayGuardAttribute>() is { } replayGuard)
            return await GuardAsync(replayGuard.GuardType, http, ct);
        return requestGuardType is null && !ownDecision ? await ProjectAsync(context, ct) : null;
    }

    public static Task<IActionResult?> GuardAsync(Type guardType, HttpContext http, CancellationToken ct)
    {
        var guard = http.RequestServices.GetRequiredService(guardType) as IIdempotencyRequestGuard
            ?? throw new InvalidOperationException(
                $"{guardType.Name} must implement {nameof(IIdempotencyRequestGuard)}.");
        return guard.ValidateAsync(http, ct);
    }

    /// <summary>Null when the caller still reaches the project, or the route names none.</summary>
    public static async Task<IActionResult?> ProjectAsync(ResourceExecutingContext context, CancellationToken ct)
    {
        var template = context.ActionDescriptor.AttributeRouteInfo?.Template ?? string.Empty;
        var design = Names("design-projects/{projectId");
        // Reopening is granted by permission alone, to people who may not be on the project.
        if ((!design && !Names("operational-projects/{")) ||
            template.EndsWith("operational-projects/{id:int}/reopen", StringComparison.OrdinalIgnoreCase)) return null;
        var routeKey = Names("operational-projects/{id") ? "id" : "projectId";
        if (!int.TryParse(context.RouteData.Values[routeKey]?.ToString(), out var projectId)) return null;
        if (UploadSessionFormFilter.UserId(context.HttpContext.User) is not { } userId) return new UnauthorizedResult();

        var access = context.HttpContext.RequestServices.GetRequiredService<IProjectAccessService>();
        var allowed = design
            ? await access.CanViewDesignProjectAsync(userId, projectId, ct)
            : await access.CanViewOperationalProjectAsync(userId, projectId, ct) ||
              // A design manager outside the project team writes its design schedule.
              Names("/design-schedule") && await access.CanManageDesignScheduleAsync(userId, projectId, ct);
        return allowed ? null : new NotFoundResult();

        bool Names(string part) => template.Contains(part, StringComparison.OrdinalIgnoreCase);
    }
}

// Also tags upload actions that don't take an Idempotency-Key.
[AttributeUsage(AttributeTargets.Method)]
public sealed class ReplayGuardAttribute(Type guardType) : Attribute
{
    public Type GuardType { get; } = guardType;
    public string? Operation { get; set; }
}
