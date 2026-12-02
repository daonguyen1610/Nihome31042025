namespace NihomeBackend.Services;

public sealed class WorkTaskOverdueReminderWorker(IServiceScopeFactory scopes,
    ILogger<WorkTaskOverdueReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<Data.AppDbContext>();
                await scope.ServiceProvider.GetRequiredService<WorkTaskOverdueReminderService>()
                    .SendDueAsync(await DisplaySettings.TodayAsync(db, stoppingToken), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(error, "Work task overdue reminders failed; retrying on the next interval."); }
        }
    }
}
