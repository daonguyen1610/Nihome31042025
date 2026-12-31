using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using NihomeBackend.Infrastructure;

namespace NihomeBackend.Services;

public abstract class ReplayRecordGuard : IIdempotencyRequestGuard
{
    public Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default) =>
        UploadSessionFormFilter.UserId(context.User) is { } userId
            ? CheckAsync(context, userId, ct)
            : Task.FromResult<IActionResult?>(new UnauthorizedResult());

    protected abstract Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct);

    protected static int? Id(HttpContext context, string key = "id") =>
        int.TryParse(context.Request.RouteValues[key]?.ToString(), out var id) ? id : null;

    protected static string? Operation(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<ReplayGuardAttribute>()?.Operation;

    protected static IActionResult? Visible(bool allowed) => allowed ? null : new NotFoundResult();

    protected static async Task<T?> BodyAsync<T>(HttpContext context, CancellationToken ct) where T : class
    {
        var request = context.Request;
        request.EnableBuffering();
        try
        {
            var options = context.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
            return await JsonSerializer.DeserializeAsync<T>(request.Body, options, ct);
        }
        catch (JsonException) { return null; }
        finally { request.Body.Position = 0; }
    }
}
