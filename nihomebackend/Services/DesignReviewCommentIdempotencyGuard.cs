using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Infrastructure;

namespace NihomeBackend.Services;

/// <summary>A review recipient outside the design team may comment, so a replay lets them in as well.</summary>
public sealed class DesignReviewCommentIdempotencyGuard(IDesignReviewService reviews)
    : IIdempotencyRequestGuard
{
    public async Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default)
    {
        if (UploadSessionFormFilter.UserId(context.User) is not { } userId) return new UnauthorizedResult();
        if (!int.TryParse(context.Request.RouteValues["projectId"]?.ToString(), out var projectId) ||
            !int.TryParse(context.Request.RouteValues["reviewId"]?.ToString(), out var reviewId))
            return new NotFoundResult();
        return await reviews.CanCommentAsync(projectId, reviewId, userId, ct) ? null : new NotFoundResult();
    }
}
