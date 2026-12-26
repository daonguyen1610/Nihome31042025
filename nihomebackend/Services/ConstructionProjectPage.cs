using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class ConstructionProjectPage
{
    public bool Archived { get; init; }
    public int Number { get; init; }
    public int? Id { get; init; }
    public int? ContractId { get; init; }
    public ConstructionQsDirection? PredecessorDirection { get; init; }
    public string? Search { get; init; }
    public ConstructionReviewStatus? ResourceStatus { get; init; }
    public ConstructionResourceType? ResourceType { get; init; }
    public int Total { get; private set; }
    public int Page => Math.Clamp(Number, 1, Total == 0 ? 1 : (Total - 1) / Size + 1);
    public const int Size = 20;

    public async Task<List<T>> ReadAsync<T>(IQueryable<T> query, CancellationToken ct, int? total = null) where T : class
    {
        Total = total ?? await query.CountAsync(ct);
        return await query.Skip((Page - 1) * Size).Take(Size).ToListAsync(ct);
    }
}
