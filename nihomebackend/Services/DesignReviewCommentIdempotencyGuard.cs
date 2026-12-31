using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Infrastructure;

namespace NihomeBackend.Services;

/// <summary>A review recipient outside the design team may comment, so a replay lets them in as well.</summary>
public sealed class DesignReviewCommentIdempotencyGuard(AppDbContext db, IProjectAccessService access)
    : IIdempotencyRequestGuard
{
    public async Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default)
    {
        if (UploadSessionFormFilter.UserId(context.User) is not { } userId) return new UnauthorizedResult();
        if (!int.TryParse(context.Request.RouteValues["projectId"]?.ToString(), out var projectId) ||
            !int.TryParse(context.Request.RouteValues["reviewId"]?.ToString(), out var reviewId))
            return new NotFoundResult();
        var allowed = await access.CanViewDesignProjectAsync(userId, projectId, ct) ||
            await db.DesignReviews.AnyAsync(review => review.Id == reviewId && review.DesignProjectId == projectId &&
                review.Recipients.Any(recipient => recipient.UserId == userId), ct);
        return allowed ? null : new NotFoundResult();
    }
}
