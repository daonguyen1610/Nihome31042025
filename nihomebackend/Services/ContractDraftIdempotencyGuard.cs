using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class ContractDraftIdempotencyGuard(AppDbContext db, IPermissionService permissions) : IIdempotencyRequestGuard
{
    public async Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default)
    {
        if (!int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return new UnauthorizedResult();
        if (await permissions.HasAsync(userId, ContractDraftAccess.ManagePermission, ct)) return null;
        if (!int.TryParse(context.Request.RouteValues["id"]?.ToString(), out var contractId))
            return new NotFoundResult();
        return await db.Contracts.AsNoTracking().AnyAsync(contract => contract.Id == contractId &&
            contract.OwnerUserId == userId && contract.Direction == ContractDirection.Downstream, ct)
            ? null : new NotFoundResult();
    }
}
