using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>Technical polling interval; the delay threshold comes from SiteSettings.</summary>
public sealed class ProjectScheduleProgressWorker(IServiceScopeFactory scopes, ILogger<ProjectScheduleProgressWorker> logger,
    IHostEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("IntegrationTests")) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await CaptureAllAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                logger.LogError(error, "Cross-department progress capture failed. Automatic retry in one hour");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CaptureAllAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = await DisplaySettings.TodayAsync(db, ct);
        var projects = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(item => item.Status == ProjectScheduleRevisionStatus.Published &&
                item.OperationalProject.Status == OperationalProjectStatus.Active)
            .Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct);
        foreach (var projectId in projects)
        {
            try
            {
                using var projectScope = scopes.CreateScope();
                await projectScope.ServiceProvider.GetRequiredService<IProjectScheduleProgressService>()
                    .CaptureAsync(projectId, today, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                logger.LogError(error, "Progress snapshot failed for project {ProjectId}. Automatic retry on the next hourly pass", projectId);
            }
        }
    }
}
