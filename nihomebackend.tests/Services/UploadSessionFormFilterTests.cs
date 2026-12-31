using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NihomeBackend.Infrastructure;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class UploadSessionFormFilterTests : IDisposable
{
    private const string Target = "/api/operational-projects/3/meetings";
    private readonly NihomeBackend.Data.AppDbContext _db = DbContextFactory.Create();
    private readonly string _contentRoot = Directory.CreateTempSubdirectory("upload-filter-").FullName;
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly UploadSessionService _sessions;

    public UploadSessionFormFilterTests() =>
        _sessions = new UploadSessionService(_db, Mock.Of<IWebHostEnvironment>(env => env.ContentRootPath == _contentRoot));

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_contentRoot, recursive: true);
    }

    [Fact]
    public async Task ASavedReplyIsNotReplayed_ToSomeoneWhoNoLongerSeesTheProject()
    {
        _access.Setup(x => x.CanViewOperationalProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var header = await SendOnceAsync();
        var filter = new UploadSessionFormFilter(_sessions);
        var allowed = Request(header);
        await filter.OnResourceExecutionAsync(allowed, () => throw new InvalidOperationException());
        Assert.IsType<ContentResult>(allowed.Result);

        _access.Setup(x => x.CanViewOperationalProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var replay = Request(header);
        await filter.OnResourceExecutionAsync(replay, () => throw new InvalidOperationException());

        Assert.IsType<NotFoundResult>(replay.Result);
    }

    [Fact]
    public async Task TheUploadIsFinished_WhenTheClientHangsUpAfterSendingIt()
    {
        using var aborted = new CancellationTokenSource();
        var session = await StagedAsync();
        var executing = Request($"file={session}", aborted.Token);

        await new UploadSessionFormFilter(_sessions).OnResourceExecutionAsync(executing, () =>
        {
            var ct = executing.HttpContext.RequestAborted;
            aborted.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new ResourceExecutedContext(executing, []));
        });

        Assert.NotNull((await _sessions.FindAsync(session, 5))!.UsedAt);
    }

    [Fact]
    public async Task TheSessionIsMarkedUsed_EvenWhenTheReplyCannotBeSent()
    {
        var session = await StagedAsync();
        var executing = Request($"file={session}");
        // Read-only, so sending the reply throws.
        executing.HttpContext.Response.Body = new MemoryStream([], writable: false);

        await Assert.ThrowsAsync<NotSupportedException>(() => new UploadSessionFormFilter(_sessions)
            .OnResourceExecutionAsync(executing, async () =>
            {
                await executing.HttpContext.Response.Body.WriteAsync(new byte[] { 1 });
                return new ResourceExecutedContext(executing, []);
            }));

        Assert.NotNull((await _sessions.FindAsync(session, 5))!.UsedAt);
    }

    private async Task<Guid> StagedAsync()
    {
        var session = await _sessions.CreateAsync(5, Target, "bien-ban.pdf", 4);
        await _sessions.AppendAsync(session.Id, 5, 0, new MemoryStream([1, 2, 3, 4]), 4);
        return session.Id;
    }

    private async Task<string> SendOnceAsync()
    {
        var header = $"file={await StagedAsync()}";
        var executing = Request(header);
        await new UploadSessionFormFilter(_sessions).OnResourceExecutionAsync(
            executing, () => Task.FromResult(new ResourceExecutedContext(executing, [])));
        return header;
    }

    private ResourceExecutingContext Request(string header, CancellationToken aborted = default)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(_access.Object).BuildServiceProvider(),
            RequestAborted = aborted,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "5")])),
        };
        http.Request.Method = "POST";
        http.Request.Path = Target;
        http.Request.ContentType = "application/x-www-form-urlencoded";
        http.Request.Headers[UploadSessionFormFilter.HeaderName] = header;
        var route = new RouteData();
        route.Values["projectId"] = "3";
        var descriptor = new ActionDescriptor
        {
            AttributeRouteInfo = new AttributeRouteInfo { Template = "api/operational-projects/{projectId:int}/meetings" },
        };
        return new ResourceExecutingContext(new ActionContext(http, route, descriptor), [], []);
    }
}
