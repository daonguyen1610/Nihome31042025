using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Controllers;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class AuditPolicyTests
{
    [Theory]
    [InlineData(43200, false)]
    [InlineData(0, true)]
    public async Task Sweep_RespectsSavedRetention(int minutes, bool keepOld)
    {
        await using var db = DbContextFactory.CreateRelational();
        db.SiteSettings.Add(new SiteSettings { AuditLogRetentionMinutes = minutes });
        db.AuditLogs.AddRange(
            new AuditLog { AuditId = "old", CreatedAt = DateTime.UtcNow.AddDays(-31) },
            new AuditLog { AuditId = "new", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await using var services = new ServiceCollection().AddSingleton(db).BuildServiceProvider();
        using var sweep = new AuditLogRetentionService(services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AuditLogRetentionService>.Instance);

        await sweep.SweepAsync(CancellationToken.None);

        Assert.Equal(keepOld, db.AuditLogs.Any(x => x.AuditId == "old"));
        Assert.True(db.AuditLogs.Any(x => x.AuditId == "new"));
    }

    private static DefaultHttpContext Employee() => new()
    {
        User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("uid", "42"), new Claim("phone", "123"), new Claim(ClaimTypes.Role, "staff")
        }, "test")),
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Invitation_DoesNotIdentifyEmployee(bool signedIn)
    {
        var queue = new AuditLogQueue();
        var accessor = new HttpContextAccessor { HttpContext = signedIn ? Employee() : new DefaultHttpContext() };
        var logger = new AuditLogger(queue, accessor, NullLogger<AuditLogger>.Instance);
        logger.Log(new AuditEvent { SuppressUserIdentity = true, Metadata = new { InvitationId = 18 } });
        Assert.True(queue.Channel.Reader.TryRead(out var entry));
        Assert.Equal(AuditActorType.Anonymous, entry.ActorType);
        Assert.Null(entry.ActorUserId);
        Assert.Null(entry.ActorPhone);
        Assert.Null(entry.ActorRole);
        Assert.Contains("18", entry.MetadataJson);
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(206, true)]
    [InlineData(304, false)]
    [InlineData(403, false)]
    [InlineData(416, false)]
    [InlineData(200, false, true)]
    [InlineData(200, false, false, true)]
    public async Task Download_OnlyRecordsCompletedFiles(int status, bool success, bool cancel = false, bool fail = false)
    {
        var http = Employee();
        http.Request.Method = "GET";
        http.Request.QueryString = new QueryString("?token=secret");
        http.Response.StatusCode = status;
        http.RequestAborted = new CancellationToken(cancel);
        var queue = new AuditLogQueue();
        var logger = new AuditLogger(queue, new HttpContextAccessor { HttpContext = http }, NullLogger<AuditLogger>.Instance);
        var filter = new FileDownloadAuditFilter(logger);
        var action = new ActionContext(http, new RouteData(), new ControllerActionDescriptor
        {
            ControllerName = "Permits",
            ActionName = "Download",
        });
        action.RouteData.Values["projectId"] = "123";
        var filters = new List<IFilterMetadata>();
        var controller = new object();
        var ids = new HashSet<string>();
        foreach (var name in new[] { "secret-a", "secret-b" })
        {
            var file = new PhysicalFileResult("/private/" + name, "application/pdf");
            var context = new ResultExecutingContext(action, filters, file, controller);
            var result = new ResultExecutedContext(action, filters, file, controller);
            if (fail) result.Exception = new IOException();
            await filter.OnResultExecutionAsync(context, () => Task.FromResult(result));
            if (!success) continue;
            Assert.True(queue.Channel.Reader.TryRead(out var entry));
            Assert.Equal(42, entry.ActorUserId);
            Assert.Contains("123", entry.MetadataJson);
            Assert.Contains(status.ToString(), entry.MetadataJson);
            Assert.DoesNotContain("secret", entry.MetadataJson + entry.Message + entry.ResourceId);
            Assert.True(ids.Add(entry.ResourceId!));
        }
        Assert.False(queue.Channel.Reader.TryRead(out _));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Rfq_RecordsOnceOnlyAfterWrite(bool fail, bool cancel)
    {
        await using var db = DbContextFactory.Create();
        db.RfqDocuments.Add(new RfqDocument
        {
            Rfq = new Rfq { Id = 4, OperationalProjectId = 5 },
            ProjectDocumentId = 6,
        });
        await db.SaveChangesAsync();
        using var source = new CancellationTokenSource();
        var access = new Mock<IProjectAccessService>();
        access.Setup(x => x.CanViewOperationalProjectAsync(42, 5, source.Token)).ReturnsAsync(true);
        var docs = new Mock<IProjectDocumentService>();
        var queue = new AuditLogQueue();
        var http = Employee();
        http.User.AddIdentity(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "42") }));
        var logger = new AuditLogger(queue, new HttpContextAccessor { HttpContext = http }, NullLogger<AuditLogger>.Instance);
        docs.Setup(x => x.DownloadAsync(5, 6, 42, true, source.Token))
            .ReturnsAsync(new ProjectDocumentDownload("secret.pdf", "application/pdf", (_, _) =>
            {
                Assert.False(queue.Channel.Reader.TryRead(out _));
                if (fail) throw new IOException();
                if (cancel) source.Cancel();
                return Task.CompletedTask;
            }));
        var api = new RfqsController(new RfqService(db, null!, null!, null!, null!, null!, null!, null!, null!),
            access.Object, docs.Object, db, logger, null!, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
        Task<IActionResult> Download() => api.Download(5, 4, 6, source.Token);
        if (fail) await Assert.ThrowsAsync<IOException>(Download);
        else if (cancel) await Assert.ThrowsAsync<OperationCanceledException>(Download);
        else
        {
            Assert.IsType<EmptyResult>(await Download());
            Assert.True(queue.Channel.Reader.TryRead(out var entry));
            Assert.Equal("proc.rfqs.download", entry.Action);
            Assert.Contains("documentId", entry.MetadataJson);
        }
        Assert.False(queue.Channel.Reader.TryRead(out _));
    }
}
