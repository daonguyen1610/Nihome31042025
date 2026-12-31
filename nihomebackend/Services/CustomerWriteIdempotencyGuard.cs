using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

public sealed class CustomerWriteIdempotencyGuard(
    ICustomerService customers, IPermissionService permissions) : IIdempotencyRequestGuard
{
    public async Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default)
    {
        var rawUserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("uid");
        if (!int.TryParse(rawUserId, out var userId)) return new UnauthorizedResult();
        if (!int.TryParse(context.Request.RouteValues["id"]?.ToString(), out var id)) return new NotFoundResult();
        var customer = await customers.GetAsync(id, userId,
            await permissions.HasAsync(userId, "crm.customers.view.all", ct), ct);
        if (customer is null) return new NotFoundResult();
        RecordArchiving.EnsureActive(customer.ArchivedAt);
        return null;
    }
}
