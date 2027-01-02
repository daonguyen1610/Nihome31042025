using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

internal sealed record MaterialRequestSource(int RequestId, int Id, string Code);

internal static class MaterialRequestSources
{
    public const string ViewPermission = "construction.resource-request.view";

    private sealed record SplitRequest(int Id, int ProjectId, string Code, string? History);

    public static async Task<ILookup<int, MaterialRequestSource>> FindAsync(
        AppDbContext db, int[] requestIds, CancellationToken ct)
    {
        var requests = db.MaterialRequests.AsNoTracking();
        var originalIds = requestIds.ToDictionary(id => id);
        var splits = await requests.Where(request => requestIds.Contains(request.Id) &&
                request.ApprovalHistoryJson != null && request.ApprovalHistoryJson.Contains(BoqExcess.WaitingState))
            .Select(request => new SplitRequest(request.Id, request.OperationalProjectId, request.Code, request.ApprovalHistoryJson))
            .ToDictionaryAsync(request => request.Id, ct);
        while (splits.Count > 0)
        {
            // A split draft starts with the parent code, even after it leaves the waiting state.
            var parents = splits.Select(pair => (RequestId: pair.Key, Child: pair.Value,
                    First: ResourceApprovalChain.History(pair.Value.History).FirstOrDefault()))
                .Where(item => item.First?.State == BoqExcess.WaitingState && !string.IsNullOrEmpty(item.First.Reason))
                .ToList();
            if (parents.Count == 0) break;
            var projectIds = parents.Select(item => item.Child.ProjectId).Distinct().ToArray();
            var codes = parents.Select(item => item.First!.Reason!).Distinct().ToArray();
            var candidates = await requests.Where(request => projectIds.Contains(request.OperationalProjectId) && codes.Contains(request.Code))
                .Select(request => new SplitRequest(request.Id, request.OperationalProjectId, request.Code, request.ApprovalHistoryJson))
                .ToListAsync(ct);
            var byCode = candidates.ToDictionary(request => (request.ProjectId, request.Code));
            splits.Clear();
            foreach (var (requestId, child, first) in parents)
            {
                if (!byCode.TryGetValue((child.ProjectId, first!.Reason!), out var parent) || parent.Id >= child.Id)
                    continue;
                originalIds[requestId] = parent.Id;
                splits.Add(requestId, parent);
            }
        }

        var sourceRequestIds = originalIds.Values.Distinct().ToArray();
        var sources = await (from proposal in db.ConstructionResourceRequests.AsNoTracking()
                             join request in requests
                                on proposal.HandoffEntityId equals (long?)request.Id
                             where proposal.HandoffEntityType == "MaterialRequest" &&
                                proposal.OperationalProjectId == request.OperationalProjectId &&
                                sourceRequestIds.Contains(request.Id)
                             orderby proposal.Id
                             select new MaterialRequestSource(request.Id, proposal.Id, proposal.Code))
            .ToListAsync(ct);
        var byRequest = sources.ToLookup(source => source.RequestId);
        return requestIds.SelectMany(id => byRequest[originalIds[id]].Select(source => source with { RequestId = id }))
            .ToLookup(source => source.RequestId);
    }
}
