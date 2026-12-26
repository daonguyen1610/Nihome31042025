namespace NihomeBackend.Services;

/// <summary>Moves a leaver's open work on the last working day and locks the account after it. Technical polling interval.</summary>
public sealed class HrResignationWorker(IServiceScopeFactory scopes, ILogger<HrResignationWorker> logger, IHostEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("IntegrationTests")) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IHrRequestService>().ProcessDueResignationsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                logger.LogError(error, "Resignation processing failed. Automatic retry on next poll");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
