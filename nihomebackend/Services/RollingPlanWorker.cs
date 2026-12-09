namespace NihomeBackend.Services;

/// <summary>Freezes the look-ahead plans whose week is over. Technical polling interval; the threshold itself comes from SiteSettings.</summary>
public sealed class RollingPlanWorker(IServiceScopeFactory scopes, ILogger<RollingPlanWorker> logger, IHostEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("IntegrationTests")) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IRollingPlanService>().FreezeDueAsync(null, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (CmScheduleException error)
            {
                logger.LogWarning("Look-ahead plan freeze blocked: {Code}. Set the CM delay threshold in the settings; the next poll retries", error.Code);
            }
            catch (Exception error)
            {
                logger.LogError(error, "Look-ahead plan freeze failed. Automatic retry on next poll");
            }
        }
    }
}
