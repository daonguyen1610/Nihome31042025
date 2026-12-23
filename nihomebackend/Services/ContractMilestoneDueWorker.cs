namespace NihomeBackend.Services;

public sealed class ContractMilestoneDueWorker(
    IServiceScopeFactory scopes,
    ILogger<ContractMilestoneDueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunAsync(services => services.GetRequiredService<ContractMilestoneNotificationService>()
                .NotifyDueAsync(stoppingToken), stoppingToken);
            await RunAsync(services => services.GetRequiredService<IPaymentDemandService>()
                .GenerateDueAsync(stoppingToken), stoppingToken);
            await RunAsync(services => services.GetRequiredService<WarrantyReminderService>()
                .NotifyDueAsync(stoppingToken), stoppingToken);
            await RunAsync(services => services.GetRequiredService<ComplaintOverdueReminderService>()
                .NotifyDueAsync(stoppingToken), stoppingToken);
            await RunAsync(services => services.GetRequiredService<EquipmentReminderService>()
                .NotifyDueAsync(stoppingToken), stoppingToken);
            await RunAsync(services => services.GetRequiredService<IWeeklySummaryService>()
                .SendDueAsync(DateTime.UtcNow, stoppingToken), stoppingToken);
        }
    }

    /// <summary>Its own scope and error handling, so one failing job does not skip the other.</summary>
    private async Task RunAsync(Func<IServiceProvider, Task> job, CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await job(scope.ServiceProvider);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down; the timer loop ends on its own.
        }
        catch (Exception error)
        {
            logger.LogError(error, "Contract milestone due job failed; retrying on the next interval.");
        }
    }
}
