using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>
/// Recalculates the current month every night at 01:00 display time for every employee whose
/// role is mapped to an active KPI position, while the administrator keeps automatic calculation on.
/// </summary>
public sealed class KpiCalculationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IWebHostEnvironment environment,
    ILogger<KpiCalculationBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("IntegrationTests")) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            var timeZone = await CalculateCurrentPeriodAsync(stoppingToken);
            var delay = DelayUntilNextRun(DateTimeOffset.UtcNow, timeZone);
            logger.LogInformation("Next KPI calculation check scheduled in {Delay}", delay);
            await Task.Delay(delay, stoppingToken);
        }
    }

    private async Task<TimeZoneInfo> CalculateCurrentPeriodAsync(CancellationToken ct)
    {
        var timeZone = DisplaySettings.VietnamTimeZone;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            timeZone = await DisplaySettings.ZoneAsync(db, ct);
            var settings = await db.KpiSettings.AsNoTracking().OrderBy(item => item.Id).FirstOrDefaultAsync(ct);
            if (settings is not { AutoCalculationEnabled: true })
            {
                logger.LogInformation("Automatic KPI calculation is off in KPI settings; skipped");
                return timeZone;
            }
            var service = scope.ServiceProvider.GetRequiredService<IKpiService>();
            var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone);
            var userIds = await (from user in db.Users.AsNoTracking()
                                 where user.IsActive && user.RoleEntity != null
                                 join mapping in db.KpiPositionRoles.AsNoTracking() on user.RoleEntity!.Code equals mapping.RoleCode
                                 where mapping.KpiPosition.IsActive
                                 select user.Id).ToListAsync(ct);
            foreach (var userId in userIds)
            {
                try
                {
                    await service.CalculateAsync(now.Year, now.Month, userId, userId, ct);
                }
                catch (KpiOperationException exception)
                {
                    logger.LogDebug(exception, "KPI calculation skipped for user {UserId}: {Code}", userId, exception.Code);
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "KPI calculation failed for user {UserId}", userId);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Daily KPI calculation failed");
        }
        return timeZone;
    }

    internal static TimeSpan DelayUntilNextRun(DateTimeOffset utcNow, TimeZoneInfo timeZone)
    {
        var localNow = TimeZoneInfo.ConvertTime(utcNow, timeZone);
        var todayRun = localNow.Date.AddHours(1);
        var nextLocal = localNow.DateTime < todayRun ? todayRun : todayRun.AddDays(1);
        var nextUtc = TimeZoneInfo.ConvertTimeToUtc(nextLocal, timeZone);
        return nextUtc - utcNow.UtcDateTime;
    }
}
