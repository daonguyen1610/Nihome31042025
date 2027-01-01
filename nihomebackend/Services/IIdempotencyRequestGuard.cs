using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

public interface IIdempotencyRequestGuard
{
    Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default);

    Task<IActionResult?> ValidateReplayAsync(
        HttpContext context, string? responseJson, CancellationToken ct = default) =>
        Task.FromResult<IActionResult?>(null);
}
