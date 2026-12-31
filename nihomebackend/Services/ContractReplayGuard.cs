using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed class ContractReplayGuard(AppDbContext db, IContractService contracts,
    IPermissionService permissions, IProjectAccessService access) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        var operation = Operation(context);
        var contractId = Id(context);
        var canSeeAll = false;
        if (operation != "Create")
        {
            if (contractId is not int id) return new NotFoundResult();
            if (operation == "Receipts")
            {
                if (!await permissions.HasAsync(userId, "crm.contracts.view", ct)) return new ForbidResult();
                return Visible(await ContractAccess.CanChangeReceiptsAsync(db, access, id, userId, ct));
            }
            if (operation == "Milestones")
            {
                var scope = await ContractAccess.MilestoneScopeAsync(permissions, access, id, userId, ct);
                if (scope.Denial is not null) return scope.Denial;
                canSeeAll = scope.CanSeeAll;
            }
            else
            {
                canSeeAll = operation == "ActivateLegal"
                    ? await access.CanReadContractAcrossOwnersAsync(userId, id, ct)
                    : await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
            }
            if (!await ContractAccess.ExistsAsync(db, id, userId, canSeeAll, ct)) return new NotFoundResult();
            if (operation == "ActivateLegal" &&
                !await permissions.HasAsync(userId, LegalActivationService.ManageLegalPermission, ct))
                return new ForbidResult();
        }
        else
        {
            canSeeAll = await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
        }

        if (operation == "LinkQuote")
        {
            var link = await BodyAsync<LinkContractQuoteRequest>(context, ct);
            return Visible(link is not null && await contracts.CanUseLinkedQuoteAsync(link.QuoteId, userId, ct));
        }
        if (operation is not ("Create" or "Update")) return null;
        var request = await BodyAsync<UpsertContractRequest>(context, ct);
        try
        {
            return Visible(request is not null && await contracts.CanUseReferencesAsync(request, contractId, userId, canSeeAll, ct));
        }
        catch (ContractValidationException)
        {
            return new NotFoundResult();
        }
    }
}
