using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Services.Audit;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class AuditLogWriterServiceTests
{
    [Fact]
    public async Task Entry_SurvivesAFailedWrite()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection()
            .AddScoped<AppDbContext>(_ => DbContextFactory.Create(dbName))
            .BuildServiceProvider();
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.SetupSequence(factory => factory.CreateScope())
            .Throws(new InvalidOperationException("Database unreachable"))
            .Returns(services.CreateScope());
        var queue = new AuditLogQueue();
        var writer = new AuditLogWriterService(queue, scopes.Object, NullLogger<AuditLogWriterService>.Instance);
        queue.Channel.Writer.TryWrite(new AuditLogEntry { Action = "auth.login", ResourceType = "User", Message = "x" });

        await writer.StartAsync(CancellationToken.None);
        await using var db = DbContextFactory.Create(dbName);
        for (var i = 0; i < 150 && !db.AuditLogs.Any(); i++) await Task.Delay(100);
        await writer.StopAsync(CancellationToken.None);

        Assert.Single(db.AuditLogs);
    }

    [Fact]
    public async Task Entry_IsSavedWhenTheAppStopsDuringTheRetryWait()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection()
            .AddScoped<AppDbContext>(_ => DbContextFactory.Create(dbName))
            .BuildServiceProvider();
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.SetupSequence(factory => factory.CreateScope())
            .Throws(new InvalidOperationException("Database unreachable"))
            .Returns(services.CreateScope());
        var queue = new AuditLogQueue();
        var writer = new AuditLogWriterService(queue, scopes.Object, NullLogger<AuditLogWriterService>.Instance);
        queue.Channel.Writer.TryWrite(new AuditLogEntry { Action = "auth.login", ResourceType = "User", Message = "x" });
        // With the queue closed the first write happens at once, so StartAsync returns during the retry wait.
        queue.Channel.Writer.Complete();

        await writer.StartAsync(CancellationToken.None);
        await writer.StopAsync(CancellationToken.None);

        await using var db = DbContextFactory.Create(dbName);
        Assert.Single(db.AuditLogs);
    }
}
