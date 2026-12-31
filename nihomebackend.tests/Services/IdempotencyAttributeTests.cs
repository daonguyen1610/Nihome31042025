using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class IdempotencyAttributeTests : IDisposable
{
    private readonly NihomeBackend.Data.AppDbContext _db = DbContextFactory.Create();

    private readonly Mock<IProjectAccessService> _access = new();
    private readonly IdempotencyService _service;

    public IdempotencyAttributeTests() =>
        _service = new IdempotencyService(_db, NullLogger<IdempotencyService>.Instance);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task ASavedAnswerIsKept_WhenTheClientHangsUpAfterTheWrite()
    {
        using var aborted = new CancellationTokenSource();
        var executing = Request(aborted.Token);

        await new IdempotencyAttribute("scope").OnResourceExecutionAsync(executing, () =>
        {
            aborted.Cancel();
            return Task.FromResult(Ran(executing));
        });

        Assert.Contains("7", _db.IdempotencyRecords.Single().ResponseJson);
    }

    [Fact]
    public async Task TheActionStillReadsTheSavedRecordBack_WhenTheClientHangsUp()
    {
        using var aborted = new CancellationTokenSource();
        var executing = Request(aborted.Token);

        await new IdempotencyAttribute("scope").OnResourceExecutionAsync(executing, () =>
        {
            // Model binding gives the action this token; the service reads back with it.
            var ct = executing.HttpContext.RequestAborted;
            aborted.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Ran(executing));
        });

        Assert.Contains("7", _db.IdempotencyRecords.Single().ResponseJson);
    }

    [Theory]
    [InlineData("api/operational-projects/{projectId:int}/construction/material-samples", "projectId")]
    [InlineData("api/v1/operational-projects/{id:int}/code", "id")]
    [InlineData("api/operational-projects/{projectId:int}/hse-violations/{id:int}/reopen", "projectId")]
    [InlineData("api/design-projects/{projectId:int}/reviews", "projectId")]
    public async Task ASavedAnswerIsNotReplayed_ToSomeoneWhoNoLongerSeesTheProject(string template, string routeKey)
    {
        _access.Setup(x => x.CanViewOperationalProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _access.Setup(x => x.CanViewDesignProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        await Send(Request(default, template, routeKey));
        _access.Setup(x => x.CanViewOperationalProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _access.Setup(x => x.CanViewDesignProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var replay = Request(default, template, routeKey);
        await Send(replay);

        Assert.IsType<NotFoundResult>(replay.Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANonMemberApproverCanReplayTheirOwnDecisionAfterTheRecordLeavesTheQueue(bool useGuard)
    {
        var revision = new ProjectScheduleRevision
        {
            Id = 7,
            ApproverUserId = 5,
            Status = ProjectScheduleRevisionStatus.PendingApproval,
        };
        _db.OperationalProjects.Add(new OperationalProject { Id = 3, ScheduleRevisions = [revision] });
        await _db.SaveChangesAsync();
        var access = new ProjectAccessService(_db, Mock.Of<IPermissionService>());
        var decision = new DelegableDecisionAttribute(PendingApprovalSources.ProjectSchedule);
        const string template = "api/operational-projects/{projectId:int}/master-schedule/revisions/{revisionId:int}/review";
        var attribute = new IdempotencyAttribute("schedule-review", useGuard ? typeof(RfqIdempotencyGuard) : null);

        Assert.True(await access.CanViewOperationalProjectAsync(5, 3));
        var first = Request(default, template, "projectId", access, decision);
        await attribute.OnResourceExecutionAsync(first, async () =>
        {
            revision.Status = ProjectScheduleRevisionStatus.Published;
            await _db.SaveChangesAsync();
            return Ran(first);
        });

        Assert.False(await access.CanViewOperationalProjectAsync(5, 3));
        var replay = Request(default, template, "projectId", access, decision);
        await attribute.OnResourceExecutionAsync(replay, () => throw new InvalidOperationException("Decision ran twice."));
        Assert.Contains("7", Assert.IsType<ContentResult>(replay.Result).Content);

        if (useGuard)
        {
            var differentKey = Request(default, template, "projectId", access, decision);
            differentKey.HttpContext.Request.Headers["Idempotency-Key"] = "new-key";
            await attribute.OnResourceExecutionAsync(differentKey, () => throw new InvalidOperationException("Guard was bypassed."));
            Assert.IsType<NotFoundResult>(differentKey.Result);
            Assert.Single(_db.IdempotencyRecords);
        }
    }

    [Fact]
    public async Task ARfqWriteIsNotReplayedAfterMembershipEnds()
    {
        const string template = "api/operational-projects/{projectId:int}/procurement/rfqs";
        var attribute = new IdempotencyAttribute("rfq-write", typeof(RfqIdempotencyGuard));
        var first = Request(default, template, "projectId");
        _access.Setup(x => x.CanViewOperationalProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        await attribute.OnResourceExecutionAsync(first, () => Task.FromResult(Ran(first)));

        _access.Setup(x => x.CanViewOperationalProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var replay = Request(default, template, "projectId");
        await attribute.OnResourceExecutionAsync(replay, () => throw new InvalidOperationException("Write ran twice."));
        Assert.IsType<NotFoundResult>(replay.Result);
    }

    [Fact]
    public async Task ADecisionKeyBelongsToOneCallerEvenWithOnlyTheUidClaim()
    {
        var attribute = new IdempotencyAttribute("decision");
        var decision = new DelegableDecisionAttribute(PendingApprovalSources.ProjectSchedule);
        var first = Request(default, decision: decision);
        first.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("uid", "5")]));
        await attribute.OnResourceExecutionAsync(first, () => Task.FromResult(Ran(first)));

        var other = Request(default, decision: decision);
        other.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("uid", "6")]));
        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            attribute.OnResourceExecutionAsync(other, () => throw new InvalidOperationException("Decision ran twice.")));
        Assert.Null(other.Result);
    }

    [Fact]
    public async Task AReplayGuardRunsOnlyWhenReturningTheStoredReply()
    {
        var checks = new Mock<IKpiService>();
        var first = Request(default);
        var replay = Request(default);
        foreach (var request in new[] { first, replay })
        {
            var http = request.HttpContext;
            http.RequestServices = new ServiceCollection()
                .AddSingleton(_service).AddSingleton(new FingerprintService()).AddSingleton(checks.Object)
                .AddSingleton<KpiReplayGuard>().AddOptions().BuildServiceProvider();
            http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new ReplayGuardAttribute(typeof(KpiReplayGuard))), null));
            http.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""{"Year":2026,"Month":12,"UserId":9}"""));
        }

        await Send(first);
        checks.VerifyNoOtherCalls();
        await Send(replay);
        Assert.IsType<ForbidResult>(replay.Result);
        checks.Verify(service => service.CanViewAsync(2026, 12, 5, 9, default), Times.Once);
    }

    [Fact]
    public async Task ASavedAnswerIsReplayed_ToSomeoneWhoStillSeesTheProject()
    {
        const string template = "api/operational-projects/{projectId:int}/rfis";
        await Send(Request(default, template, "projectId"));
        _access.Setup(x => x.CanViewOperationalProjectAsync(5, 3, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var replay = Request(default, template, "projectId");
        await Send(replay);

        Assert.Contains("7", Assert.IsType<ContentResult>(replay.Result).Content);
    }

    [Fact]
    public async Task AReviewCommentReplay_LetsInARecipientOutsideTheDesignTeam_AndNobodyElse()
    {
        _db.DesignReviews.Add(new DesignReview
        {
            Id = 8,
            DesignProjectId = 3,
            Recipients = [new DesignReviewRecipient { UserId = 5 }],
        });
        _db.SaveChanges();
        var permissions = new Mock<IPermissionService>();
        var reviews = new DesignReviewService(_db, null!, _access.Object, null!,
            NullLogger<DesignReviewService>.Instance, null!, null!, permissions.Object, null!);
        var guard = new DesignReviewCommentIdempotencyGuard(reviews);
        var http = Request(default).HttpContext;
        http.Request.RouteValues["projectId"] = "3";
        http.Request.RouteValues["reviewId"] = "8";

        Assert.Null(await guard.ValidateAsync(http));

        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "6")]));
        Assert.IsType<NotFoundResult>(await guard.ValidateAsync(http));
        permissions.Setup(x => x.HasAsync(6, "operations.all-design-records.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        Assert.Null(await guard.ValidateAsync(http));
    }

    private static Task Send(ResourceExecutingContext executing) =>
        new IdempotencyAttribute("scope").OnResourceExecutionAsync(executing, () => Task.FromResult(Ran(executing)));

    private static ResourceExecutedContext Ran(ResourceExecutingContext executing) =>
        new(executing, []) { Result = new OkObjectResult(new { Id = 7 }) };

    private ResourceExecutingContext Request(
        CancellationToken aborted, string? template = null, string? routeKey = null,
        IProjectAccessService? access = null, DelegableDecisionAttribute? decision = null)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton(_service)
                .AddSingleton(new FingerprintService())
                .AddSingleton(access ?? _access.Object)
                .AddSingleton<RfqIdempotencyGuard>()
                .BuildServiceProvider(),
            RequestAborted = aborted,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "5")])),
        };
        http.Request.Method = "POST";
        http.Request.Headers["Idempotency-Key"] = "key-1";
        var route = new RouteData();
        if (routeKey is not null)
        {
            route.Values[routeKey] = "3";
            http.Request.RouteValues[routeKey] = "3";
        }
        if (decision is not null)
            http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(decision), null));
        var descriptor = new ActionDescriptor
        {
            AttributeRouteInfo = template is null ? null : new AttributeRouteInfo { Template = template },
        };
        return new ResourceExecutingContext(new ActionContext(http, route, descriptor), [], []);
    }
}
