using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record BaselineVariationOrderOption(int Id, string Code, string Title, string ContractNumber,
    decimal Value, DateTime? ApprovedAt, bool ClientConfirmationMissing, DateOnly? ClientConfirmedOn,
    IEnumerable<int> ScheduleVersions, IEnumerable<int> PreparationVersions);

/// <summary>An approved VO is what lets a baseline change budget or scope during construction (FR-004c).</summary>
public static class BaselineVariationOrder
{
    public static async Task<bool> InConstructionAsync(AppDbContext db, int projectId, CancellationToken ct) =>
        await db.ConstructionPreparations.Where(x => x.OperationalProjectId == projectId)
            .OrderByDescending(x => x.Version).Select(x => (ConstructionPreparationStatus?)x.Status)
            .FirstOrDefaultAsync(ct) == ConstructionPreparationStatus.InConstruction;

    public static Task<bool> IsUsableAsync(AppDbContext db, int projectId, int id, CancellationToken ct) =>
        db.VariationOrders.AnyAsync(x => x.Id == id && x.OperationalProjectId == projectId &&
            x.Status == VariationOrderStatus.Approved, ct);

    public static async Task<List<BaselineVariationOrderOption>> OptionsAsync(AppDbContext db, int projectId,
        CancellationToken ct)
    {
        var orders = await db.VariationOrders.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == VariationOrderStatus.Approved)
            .OrderByDescending(x => x.ApprovedAt).ThenByDescending(x => x.Number)
            .Select(x => new
            {
                x.Id,
                x.Number,
                x.Title,
                x.Contract.ContractNumber,
                x.TotalAmount,
                x.ApprovedAt,
                x.ClientConfirmedOn,
                Missing = x.ChangesContractPrice && x.ClientConfirmedOn == null
            }).ToListAsync(ct);
        if (orders.Count == 0) return [];
        var schedules = (await db.CmScheduleBaselines.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.VariationOrderId != null && x.Status == "Published")
            .OrderBy(x => x.Version).Select(x => new { x.VariationOrderId, x.Version }).ToListAsync(ct))
            .ToLookup(x => x.VariationOrderId, x => x.Version);
        var preparations = (await db.ConstructionPreparationChanges.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.VariationOrderId != null &&
                x.Status == ConstructionPreparationChange.Approved)
            .OrderBy(x => x.BasePreparation.Version)
            .Select(x => new { x.VariationOrderId, x.BasePreparation.Version }).ToListAsync(ct))
            .ToLookup(x => x.VariationOrderId, x => x.Version + 1);
        return orders.Select(x => new BaselineVariationOrderOption(x.Id, VariationOrderService.Code(x.Number), x.Title,
            x.ContractNumber, x.TotalAmount, x.ApprovedAt, x.Missing, x.ClientConfirmedOn,
            schedules[x.Id], preparations[x.Id])).ToList();
    }
}
