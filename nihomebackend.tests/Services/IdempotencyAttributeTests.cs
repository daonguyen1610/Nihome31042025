using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class IdempotencyAttributeTests : IDisposable
{
    private readonly NihomeBackend.Data.AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task ASavedAnswerIsKept_WhenTheClientHangsUpAfterTheWrite()
    {
        var service = new IdempotencyService(_db, NullLogger<IdempotencyService>.Instance);
        using var aborted = new CancellationTokenSource();
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton(service)
                .AddSingleton(new FingerprintService())
                .BuildServiceProvider(),
            RequestAborted = aborted.Token,
        };
        http.Request.Method = "POST";
        http.Request.Headers["Idempotency-Key"] = "key-1";
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var executing = new ResourceExecutingContext(action, [], []);

        await new IdempotencyAttribute("scope").OnResourceExecutionAsync(executing, () =>
        {
            aborted.Cancel();
            return Task.FromResult(new ResourceExecutedContext(action, []) { Result = new OkObjectResult(new { Id = 7 }) });
        });

        var saved = await service.TryGetCachedAsync("scope", "key-1");
        Assert.Contains("7", saved!.Value.ResponseJson);
    }
}
