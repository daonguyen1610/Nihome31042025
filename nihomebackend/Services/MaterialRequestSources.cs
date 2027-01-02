using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

internal sealed record MaterialRequestSource(int RequestId, int Id, string Code);

internal static class MaterialRequestSources
{
    public const string ViewPermission = "construction.resource-request.view";

    public static async Task<ILookup<int, MaterialRequestSource>> FindAsync(
        AppDbContext db, int[] requestIds, CancellationToken ct)
    {
        var sources = await (from proposal in db.ConstructionResourceRequests.AsNoTracking()
                             join request in db.MaterialRequests.AsNoTracking()
                                on proposal.HandoffEntityId equals (long?)request.Id
                             where proposal.HandoffEntityType == "MaterialRequest" &&
                                proposal.OperationalProjectId == request.OperationalProjectId &&
                                requestIds.Contains(request.Id)
                             orderby proposal.Id
                             select new MaterialRequestSource(request.Id, proposal.Id, proposal.Code))
            .ToListAsync(ct);
        return sources.ToLookup(source => source.RequestId);
    }
}
