using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Infrastructure;
using Xunit;

namespace nihomebackend.tests.Infrastructure;

public class GlobalExceptionHandlerTests
{
    [Theory]
    [InlineData(400)]
    [InlineData(409)]
    public async Task DocumentDomainErrors_ReturnActionableClientErrors(int status)
    {
        var (handler, context) = Create(aborted: false);
        Exception error = status == 400
            ? new NihomeBackend.Services.ProjectDocumentValidationException("Supply evidence cannot be deleted.")
            : new NihomeBackend.Services.ProjectDocumentConflictException("Document sync is in progress.");
        await handler.TryHandleAsync(context, error, CancellationToken.None);
        Assert.Equal(status, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        Assert.Contains(error.Message, await new StreamReader(context.Response.Body).ReadToEndAsync());
    }

    [Fact]
    public async Task StaleDocumentWrite_ReturnsConflict()
    {
        var (handler, context) = Create(aborted: false);
        await handler.TryHandleAsync(context, new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException(), CancellationToken.None);
        Assert.Equal(409, context.Response.StatusCode);
    }
    private static (GlobalExceptionHandler Handler, DefaultHttpContext Context) Create(bool aborted)
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        if (aborted)
        {
            // Kept alive on purpose: the token must stay cancelled for the
            // handler's RequestAborted check.
            var cts = new CancellationTokenSource();
            cts.Cancel();
            context.RequestAborted = cts.Token;
        }

        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            Mock.Of<IHostEnvironment>());
        return (handler, context);
    }

    [Fact]
    public async Task TryHandleAsync_SwallowsCancellationException_WhenClientAborted()
    {
        var (handler, context) = Create(aborted: true);

        var handled = await handler.TryHandleAsync(
            context, new OperationCanceledException(), CancellationToken.None);

        Assert.True(handled);
        // No response reaches a client that already disconnected.
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task TryHandleAsync_SwallowsTransientFailureFromAbortedBatch_WhenClientAborted()
    {
        var (handler, context) = Create(aborted: true);
        // EF Core reports an aborted SQL batch as an InvalidOperationException
        // wrapping SqlException 3980 rather than as a cancellation exception.
        // SqlException cannot be constructed outside a live connection, so the
        // inner exception reproduces the message the handler matches on.
        var exception = new InvalidOperationException(
            "An exception has been raised that is likely due to a transient failure. Consider enabling transient error resiliency by adding 'EnableRetryOnFailure' to the 'UseSqlServer' call.",
            new InvalidOperationException(
                "The request failed to run because the batch is aborted. Operation cancelled by user. Error Number:3980,State:1"));

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task TryHandleAsync_MapsDeadlockVictimToConflict_WithoutLeakingEfAdvice()
    {
        var (handler, context) = Create(aborted: false);
        // SqlException cannot be built outside a live connection, so the inner exception
        // carries the text SQL Server sends for error 1205.
        var exception = new InvalidOperationException(
            "An exception has been raised that is likely due to a transient failure. Consider enabling transient error resiliency by adding 'EnableRetryOnFailure' to the 'UseSqlServer' call.",
            new Exception("Transaction (Process ID 55) was deadlocked on lock resources with another process and has been chosen as the deadlock victim. Rerun the transaction."));

        await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        var body = await ReadBodyAsync(context);
        Assert.Contains("database_deadlock", body);
        Assert.DoesNotContain("EnableRetryOnFailure", body);
    }

    [Fact]
    public async Task TryHandleAsync_MapsCommandTimeoutToServiceUnavailable_WithoutLeakingEfAdvice()
    {
        var (handler, context) = Create(aborted: false);
        var exception = new InvalidOperationException(
            "An exception has been raised that is likely due to a transient failure. Consider enabling transient error resiliency by adding 'EnableRetryOnFailure' to the 'UseSqlServer' call.",
            new Exception("Execution Timeout Expired.  The timeout period elapsed prior to completion of the operation."));

        await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        var body = await ReadBodyAsync(context);
        Assert.Contains("database_timeout", body);
        Assert.DoesNotContain("EnableRetryOnFailure", body);
    }

    private static async Task<string> ReadBodyAsync(DefaultHttpContext context)
    {
        context.Response.Body.Position = 0;
        return await new StreamReader(context.Response.Body, Encoding.UTF8).ReadToEndAsync();
    }

    [Fact]
    public async Task TryHandleAsync_MapsInvalidOperationToBadRequest_WhenClientStillConnected()
    {
        var (handler, context) = Create(aborted: false);

        var handled = await handler.TryHandleAsync(
            context, new InvalidOperationException("Work package is not open."), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body, Encoding.UTF8).ReadToEndAsync();
        var problem = System.Text.Json.JsonSerializer.Deserialize<ProblemDetails>(body);
        Assert.Equal(StatusCodes.Status400BadRequest, problem!.Status);
        Assert.Equal("Invalid operation.", problem.Title);
    }
}
