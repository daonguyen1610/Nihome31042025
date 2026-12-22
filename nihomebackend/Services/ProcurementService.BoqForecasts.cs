using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

// #740 (FR-019): the QS forecast of what a BOQ item still needs. A reminder: it blocks nothing.
public sealed partial class ProcurementService
{
    public const string ForecastPermission = "proc.boq.forecast";
    private const decimal MaxForecastQuantity = 999_999_999_999.999999m;
    private const int ForecastDecimals = 6;

    // shortcut: JavaScript numbers lose the 6th decimal above about 10^9, so figures this close count as
    // unchanged; send them as text if a BOQ ever needs more.
    private const decimal SeenTolerance = 0.001m;

    public async Task<IReadOnlyList<BoqForecastEntryResponse>> ListBoqForecastsAsync(
        int projectId, string itemCode, CancellationToken ct = default)
    {
        var rows = await ForecastQuery(projectId).Where(item => item.ItemCode == itemCode)
            .OrderByDescending(item => item.Id).ToListAsync(ct);
        // The database compares without case; an item is its exact code, as in BoqLineage.
        return rows.Where(item => item.ItemCode == itemCode).Select(MapForecast).ToList();
    }

    public async Task<BoqLineForecastResponse> RecordBoqForecastAsync(
        int projectId, BoqForecastRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        await LockBoqReservationsAsync(db, projectId, ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var quantity = ValidForecastQuantity(request.Quantity);
        var line = await CurrentBoqLineAsync(projectId, request.ItemCode, ct)
            ?? throw new ProcurementOperationException(
                "Hạng mục không còn trong BOQ hiện hành.", "BOQ_FORECAST_LINE_NOT_CURRENT");
        var used = (await ResourceBoqCommitments.ReadAsync(db, [line.Id], ct)).GetValueOrDefault(line.Id);
        EnsureSeenFigures(request, line, used);
        if (!BoqLimitRules.ForecastApplies(line.ApprovedQuantity, used))
            throw new ProcurementOperationException(
                "Hạng mục chưa dùng tới 95% nên chưa cần dự báo.", "BOQ_FORECAST_NOT_APPLICABLE");

        var forecast = new ProjectBoqForecast
        {
            OperationalProjectId = projectId,
            ItemCode = line.ItemCode,
            Unit = line.Unit,
            Quantity = quantity,
            UsedQuantity = used,
            ApprovedQuantity = line.ApprovedQuantity,
            RecordedByUserId = userId,
        };
        db.ProjectBoqForecasts.Add(forecast);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        var saved = await ForecastQuery(projectId).SingleAsync(item => item.Id == forecast.Id, ct);
        return LineForecast(saved, line.Unit, line.ApprovedQuantity, used, projectOpen: true)!;
    }

    private async Task AddForecastsAsync(int projectId, IEnumerable<ProjectBoqLineResponse> lines,
        IReadOnlyDictionary<int, decimal> usage, CancellationToken ct)
    {
        var latest = (await ForecastQuery(projectId).ToListAsync(ct))
            .GroupBy(item => item.ItemCode, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.MaxBy(item => item.Id), StringComparer.Ordinal);
        var projectOpen = !await db.OperationalProjects.AsNoTracking().AnyAsync(item => item.Id == projectId &&
            (item.Status == OperationalProjectStatus.Completed || item.Status == OperationalProjectStatus.Cancelled), ct);
        foreach (var line in lines)
            line.Forecast = LineForecast(latest.GetValueOrDefault(line.ItemCode), line.Unit, line.ApprovedQuantity,
                usage.GetValueOrDefault(line.Id), projectOpen);
    }

    private static BoqLineForecastResponse? LineForecast(
        ProjectBoqForecast? latest, string unit, decimal approved, decimal used, bool projectOpen)
    {
        var applies = projectOpen && BoqLimitRules.ForecastApplies(approved, used);
        if (latest is null)
            return applies ? new BoqLineForecastResponse(true, true, used, null, null) : null;
        var stands = BoqLimitRules.ForecastStands(latest, unit, approved, used);
        var over = applies && stands ? BoqLimitRules.ForecastOver(latest, approved) : null;
        return new BoqLineForecastResponse(applies, applies && !stands, used, over, MapForecast(latest));
    }

    private static decimal ValidForecastQuantity(decimal? quantity) =>
        quantity is { } value && value >= 0m && value <= MaxForecastQuantity &&
        decimal.Round(value, ForecastDecimals) == value
            ? value
            : throw new ProcurementOperationException(
                "Nhập số từ 0 đến 999.999.999.999,999999, tối đa 6 số lẻ.", "BOQ_FORECAST_QUANTITY_INVALID");

    private static void EnsureSeenFigures(BoqForecastRequest request, ProjectBoqLine line, decimal used)
    {
        if (BoqLimitRules.SameUnit(request.SeenUnit, line.Unit) &&
            Math.Abs(request.SeenUsed!.Value - used) < SeenTolerance &&
            Math.Abs(request.SeenApproved!.Value - line.ApprovedQuantity) < SeenTolerance) return;
        throw new ProcurementOperationException(
            "Số liệu vừa thay đổi. Kiểm tra số mới rồi ghi lại.", "BOQ_FORECAST_STALE",
            new { used, approved = line.ApprovedQuantity, unit = line.Unit, revisionId = line.ProjectBoqRevisionId });
    }

    private async Task<ProjectBoqLine?> CurrentBoqLineAsync(int projectId, string itemCode, CancellationToken ct)
    {
        var revisionId = await CurrentApprovedRevisionIdAsync(projectId, ct);
        if (revisionId is null) return null;
        var lines = await db.ProjectBoqLines.AsNoTracking()
            .Where(item => item.ProjectBoqRevisionId == revisionId && item.ItemCode == itemCode).ToListAsync(ct);
        return lines.SingleOrDefault(item => item.ItemCode == itemCode);
    }

    private IQueryable<ProjectBoqForecast> ForecastQuery(int projectId) => db.ProjectBoqForecasts.AsNoTracking()
        .Include(item => item.RecordedBy).Where(item => item.OperationalProjectId == projectId);

    private static BoqForecastEntryResponse MapForecast(ProjectBoqForecast item) => new(
        item.Id, item.Quantity, item.UsedQuantity, item.ApprovedQuantity, item.Unit,
        item.RecordedBy.FullName ?? item.RecordedBy.Email ?? string.Empty, item.CreatedAt);
}
