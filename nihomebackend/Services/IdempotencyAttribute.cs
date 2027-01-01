using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>
/// Resource filter that short-circuits the MVC pipeline (including model
/// validation) when a request carries an Idempotency-Key whose response is
/// already cached for the given scope. The original wire response is replayed
/// verbatim — same status code, same JSON body — so retries are safe even
/// when the second payload would otherwise fail validation.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class IdempotencyAttribute(
    string scope,
    Type? requestGuardType = null,
    bool requireKey = false,
    bool atomic = false,
    IsolationLevel isolationLevel = IsolationLevel.Serializable)
    : Attribute, IAsyncResourceFilter, IAsyncActionFilter
{
    public string Scope { get; } = scope;
    public Type? RequestGuardType { get; } = requestGuardType;
    public bool RequireKey { get; } = requireKey;

    public async Task OnResourceExecutionAsync(
        ResourceExecutingContext context,
        ResourceExecutionDelegate next)
    {
        var key = context.HttpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (RequireKey && !IdempotencyService.IsValidKey(key))
        {
            if (RequestGuardType == typeof(DesignWriteIdempotencyGuard))
            {
                context.Result = DesignWriteIdempotencyGuard.Error(
                    400, "IDEMPOTENCY_KEY_INVALID", "Khóa gửi yêu cầu không hợp lệ.", "Idempotency-Key");
                return;
            }
            context.Result = new BadRequestObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid Idempotency-Key.",
                Detail = $"Idempotency-Key is required and must contain between 1 and {IdempotencyService.MaxKeyLength} characters.",
            });
            return;
        }
        if (IdempotencyService.IsValidKey(key))
        {
            if (RequestGuardType is not null)
            {
                var rejection = await ReplayScope.GuardAsync(
                    RequestGuardType, context.HttpContext, context.HttpContext.RequestAborted);
                if (rejection is not null)
                {
                    context.Result = rejection;
                    return;
                }
            }

            var service = context.HttpContext.RequestServices.GetRequiredService<IdempotencyService>();
            var fingerprintService = context.HttpContext.RequestServices.GetRequiredService<FingerprintService>();
            var fingerprint = await fingerprintService.ComputeAsync(
                context.HttpContext.Request, context.HttpContext.RequestAborted);
            var userId = ResolveUserId(context.HttpContext.User);
            IdempotencyService.BeginResult begin;
            try
            {
                begin = await service.TryBeginAsync(
                    Scope, key, fingerprint, userId, context.HttpContext.RequestAborted);
            }
            catch (IdempotencyConflictException) when (RequestGuardType == typeof(DesignWriteIdempotencyGuard))
            {
                context.Result = DesignWriteIdempotencyGuard.Error(
                    409, "IDEMPOTENCY_PAYLOAD_MISMATCH", "Yêu cầu khác đã dùng khóa này.");
                return;
            }

            if (begin == IdempotencyService.BeginResult.Replay)
            {
                var hit = await service.TryGetCachedAsync(
                    Scope, key, fingerprint, userId, context.HttpContext.RequestAborted);
                if (RequestGuardType is not null)
                {
                    var guard = (IIdempotencyRequestGuard)context.HttpContext.RequestServices.GetRequiredService(RequestGuardType);
                    var rejection = await guard.ValidateReplayAsync(
                        context.HttpContext, hit?.ResponseJson, context.HttpContext.RequestAborted);
                    if (rejection is not null)
                    {
                        context.Result = rejection;
                        return;
                    }
                }
                if (RequestGuardType is null && await ReplayScope.ProjectAsync(
                        context, context.HttpContext.RequestAborted) is { } outOfScope)
                {
                    context.Result = outOfScope;
                    return;
                }
                context.HttpContext.Response.Headers["Idempotency-Replayed"] = "true";
                foreach (var header in hit!.Value.Headers)
                {
                    context.HttpContext.Response.Headers[header.Key] = header.Value;
                }
                if (hit.Value.StatusCode == StatusCodes.Status204NoContent && hit.Value.ResponseJson is null)
                {
                    context.Result = new StatusCodeResult(StatusCodes.Status204NoContent);
                    return;
                }
                context.Result = new ContentResult
                {
                    StatusCode = hit.Value.StatusCode,
                    ContentType = "application/json",
                    Content = hit.Value.ResponseJson ?? "null",
                };
                return;
            }

            if (begin == IdempotencyService.BeginResult.InProgress)
            {
                if (RequestGuardType == typeof(DesignWriteIdempotencyGuard))
                {
                    context.Result = DesignWriteIdempotencyGuard.Error(
                        409, "IDEMPOTENCY_IN_PROGRESS", "Yêu cầu đang được xử lý. Hãy thử lại.");
                    return;
                }
                context.Result = new ConflictObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Request already in progress.",
                    Detail = "Một yêu cầu có cùng Idempotency-Key đang được xử lý.",
                });
                return;
            }

            // From here the request is complete and may be saved: a client that hangs up must not
            // cancel the action's read-back, or the key is dropped and a retry writes a second copy.
            context.HttpContext.RequestAborted = CancellationToken.None;
            if (atomic) context.HttpContext.Items[typeof(AtomicReservation)] = new AtomicReservation(key!, fingerprint, userId);
            try
            {
                var executed = await next();
                if (!atomic && (executed.Exception is null || executed.ExceptionHandled) &&
                    TryGetCacheableResult(executed.Result, out var statusCode, out var value))
                {
                    await service.SaveAsync(
                        Scope, key, fingerprint, userId, statusCode, value,
                        CaptureReplayHeaders(context.HttpContext.Response),
                        CancellationToken.None);
                }
                else if (!atomic || context.HttpContext.Items.ContainsKey(typeof(AtomicReservation)))
                {
                    await service.AbandonAsync(
                        Scope, key, fingerprint, userId, CancellationToken.None);
                }
            }
            catch
            {
                await service.AbandonAsync(
                    Scope, key, fingerprint, userId, CancellationToken.None);
                throw;
            }
            return;
        }

        await next();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!atomic || !context.HttpContext.Items.TryGetValue(typeof(AtomicReservation), out var pending) ||
            pending is not AtomicReservation reservation)
        {
            await next();
            return;
        }

        // MVC writes the response after action filters finish.
        var services = context.HttpContext.RequestServices;
        var ct = context.HttpContext.RequestAborted;
        var db = services.GetRequiredService<AppDbContext>();
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(isolationLevel, ct) : null;
        var executed = await next();
        if ((executed.Exception is null || executed.ExceptionHandled) &&
            TryGetCacheableResult(executed.Result, out var statusCode, out var value))
        {
            await services.GetRequiredService<IdempotencyService>().SaveAsync(Scope, reservation.Key,
                reservation.Fingerprint, reservation.UserId, statusCode, value,
                CaptureReplayHeaders(context.HttpContext.Response), ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            context.HttpContext.Items.Remove(typeof(AtomicReservation));
            foreach (var afterCommit in reservation.AfterCommit)
                await afterCommit();
        }
    }

    /// <summary>Runs now, or after the atomic transaction commits, so a rolled-back write leaves no trace.</summary>
    public static void AfterCommit(HttpContext? http, Action action)
    {
        if (http?.Items[typeof(AtomicReservation)] is AtomicReservation reservation)
            reservation.AfterCommit.Add(() =>
            {
                action();
                return Task.CompletedTask;
            });
        else action();
    }

    public static Task AfterCommitAsync(HttpContext? http, Func<Task> action)
    {
        if (http?.Items[typeof(AtomicReservation)] is not AtomicReservation reservation) return action();
        reservation.AfterCommit.Add(action);
        return Task.CompletedTask;
    }

    private sealed record AtomicReservation(string Key, string Fingerprint, int? UserId)
    {
        public List<Func<Task>> AfterCommit { get; } = [];
    }

    private static bool TryGetCacheableResult(
        IActionResult? result,
        out int statusCode,
        out object? value)
    {
        switch (result)
        {
            case ObjectResult objectResult when
                (objectResult.StatusCode ?? StatusCodes.Status200OK) is >= 200 and < 300:
                statusCode = objectResult.StatusCode ?? StatusCodes.Status200OK;
                value = objectResult.Value;
                return true;
            case StatusCodeResult statusCodeResult when statusCodeResult.StatusCode is >= 200 and < 300:
                statusCode = statusCodeResult.StatusCode;
                value = null;
                return true;
            case EmptyResult:
                statusCode = StatusCodes.Status200OK;
                value = null;
                return true;
            default:
                statusCode = default;
                value = null;
                return false;
        }
    }

    private static IReadOnlyDictionary<string, string> CaptureReplayHeaders(HttpResponse response)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "ETag", "Location" })
        {
            if (response.Headers.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                headers[name] = value.ToString();
            }
        }
        return headers;
    }

    private static int? ResolveUserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return int.TryParse(raw, out var userId) ? userId : null;
    }
}
