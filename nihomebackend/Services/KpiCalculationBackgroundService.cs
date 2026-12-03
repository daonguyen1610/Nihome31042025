using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>
/// Runs the daily KPI job at startup and every night at 01:00 display time
/// (<see cref="IKpiService.RunDailyAsync"/>).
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
            var timeZone = await RunAsync(stoppingToken);
            var delay = DelayUntilNextRun(DateTimeOffset.UtcNow, timeZone);
            logger.LogInformation("Next KPI calculation check scheduled in {Delay}", delay);
            await Task.Delay(delay, stoppingToken);
        }
    }

    private async Task<TimeZoneInfo> RunAsync(CancellationToken ct)
    {
        var timeZone = DisplaySettings.VietnamTimeZone;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            timeZone = await DisplaySettings.ZoneAsync(db, ct);
            await scope.ServiceProvider.GetRequiredService<IKpiService>().RunDailyAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Daily KPI job failed");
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
