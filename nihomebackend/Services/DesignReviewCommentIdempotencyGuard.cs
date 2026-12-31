using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

/// <summary>A review recipient outside the design team may comment, so a replay lets them in as well.</summary>
public sealed class DesignReviewCommentIdempotencyGuard(IDesignReviewService reviews) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context, "projectId") is not int projectId) return new NotFoundResult();
        var reviewId = Id(context, "reviewId");
        return Operation(context) switch
        {
            "Create" => Visible(await reviews.CanWriteAsync(projectId, null, userId, DesignProjectAction.Create, ct)),
            "Update" => Visible(reviewId is int id &&
                await reviews.CanWriteAsync(projectId, id, userId, DesignProjectAction.Update, ct)),
            _ => Visible(reviewId is int id && await reviews.CanCommentAsync(projectId, id, userId, ct)),
        };
    }
}
