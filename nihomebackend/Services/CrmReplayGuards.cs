using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed class LeadReplayGuard(ILeadService leads, IPermissionService permissions) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context) is int id && await leads.GetAsync(id, userId,
            await permissions.HasAsync(userId, "crm.leads.view.all", ct), ct) is not null);
}

public sealed class QuoteReplayGuard(AppDbContext db, IQuoteDocumentService documents, IPermissionService permissions)
    : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        var canSeeAll = await permissions.HasAsync(userId, "crm.quotes.view.all", ct);
        if (Id(context) is int id)
            return Visible(await documents.CanWriteAsync(id, userId, canSeeAll, ct));

        var request = await BodyAsync<CreateQuoteRequest>(context, ct);
        if (request is null) return new NotFoundResult();
        var opportunity = await db.Opportunities.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.OpportunityId, ct);
        return Visible(opportunity is not null && QuoteService.OwnsOpportunity(opportunity, userId, canSeeAll));
    }
}

public sealed class OpportunityReplayGuard(IOpportunityService opportunities, IPermissionService permissions)
    : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context) is int id && await opportunities.GetAsync(id, userId,
                await permissions.HasAsync(userId, "crm.opportunities.view.all", ct), ct: ct) is null)
            return new NotFoundResult();

        var canSeeAllCustomers = await permissions.HasAsync(userId, "crm.customers.view.all", ct);
        if (Operation(context) == "References")
        {
            var request = await BodyAsync<CreateOpportunityRequest>(context, ct);
            return Visible(request is not null && await opportunities.CanUseReferencesAsync(
                request.CustomerId, request.OperationalProjectId, userId, canSeeAllCustomers, ct));
        }
        if (Operation(context) == "Update")
        {
            var request = await BodyAsync<UpdateOpportunityRequest>(context, ct);
            return Visible(request is not null && await opportunities.CanUseReferencesAsync(
                request.CustomerId, request.OperationalProjectId, userId, canSeeAllCustomers, ct));
        }
        return Visible(Id(context).HasValue);
    }
}

public sealed class TenderReplayGuard(ITenderService tenders) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if ((Id(context) ?? Id(context, "tenderId")) is not int id) return new NotFoundResult();
        return Visible(await tenders.IsActiveAsync(id, ct));
    }
}
