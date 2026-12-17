using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
namespace NihomeBackend.Services;

/// <summary>
/// The approval emails of a design review (issue #571, phase 4): one email to the design manager who sends, copying every
/// recipient, asks for comments when the dossier is submitted internally, and another says when it is returned.
/// Recipients only comment, so there is no result email. Rows are added to the context; the caller's save commits them with the step.
/// </summary>
public sealed class DesignReviewEmails(AppDbContext db, ApprovalEmailService emails, IHttpContextAccessor httpContext,
    ILogger<DesignReviewEmails> logger) : ApprovalEmailNotifier(emails, httpContext, logger)
{
    public const string Requested = "design-review.internal-requested";
    public const string Returned = "design-review.internal-returned";
    public const string RefType = "DesignReview";

    /// <summary>Blocks the submit when a recipient has no valid email (FR-042); the error names who.</summary>
    public Task EnsureReachableAsync(IEnumerable<int> recipientUserIds, CancellationToken ct) =>
        Emails.EnsureReachableAsync(Requested, recipientUserIds, ct);

    /// <summary>One email to the design manager who sends, copying every recipient. The review must be loaded with its recipients.</summary>
    public async Task EnqueueRequestAsync(DesignReview review, int managerId, CancellationToken ct)
    {
        if (await ContextAsync(review, ct) is not { } context) return;
        var values = Values(review, context, await Emails.NameOfAsync(managerId, ct), null);
        await Emails.EnqueueGroupRequestAsync(Requested, RefType, review.Id, RecipientIds(review), managerId,
            new HashSet<int> { managerId }, values, context.Link, ct);
    }

    /// <summary>One email to the design manager who returns the dossier, copying every recipient.</summary>
    public async Task EnqueueReturnedAsync(DesignReview review, int managerId, string reason, CancellationToken ct)
    {
        if (await ContextAsync(review, ct) is not { } context) return;
        var recipientIds = RecipientIds(review);
        var values = Values(review, context, "", reason);
        values["recipientName"] = string.Join(", ", await db.Users.AsNoTracking().Where(u => recipientIds.Contains(u.Id))
            .Select(u => u.FullName ?? u.Email).ToListAsync(ct));
        await EnqueueResultAsync(Returned, RefType, review.Id, managerId, managerId, null, values, context.Link, ct, recipientIds);
    }

    private static List<int> RecipientIds(DesignReview review) => review.Recipients.Select(item => item.UserId).Distinct().ToList();

    private sealed record Context(string ProjectName, string Link);

    private async Task<Context?> ContextAsync(DesignReview review, CancellationToken ct)
    {
        if (LinkOf($"/admin/design-reviews/{review.DesignProjectId}?reviewId={review.Id}", RefType, review.Id) is not { } link)
            return null;
        var project = await db.DesignProjects.AsNoTracking().Where(p => p.Id == review.DesignProjectId)
            .Select(p => p.ProjectCode + " · " + p.Name).FirstAsync(ct);
        return new Context(project, link);
    }

    // Approval emails are Vietnamese only (the template has one text); the names match designProjects.stage.* in vi.
    private static string StageLabel(DesignReviewStage stage) => stage switch
    {
        DesignReviewStage.Concept => "Thiết kế ý tưởng",
        DesignReviewStage.BasicDesign => "Thiết kế cơ sở",
        DesignReviewStage.ShopDrawing => "Thiết kế chi tiết",
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Add the stage name for the email."),
    };

    private static Dictionary<string, string> Values(DesignReview review, Context context, string sender, string? reason) => new()
    {
        ["reviewTitle"] = review.Title,
        ["designStage"] = StageLabel(review.Stage),
        ["projectName"] = context.ProjectName,
        ["senderName"] = sender,
        ["reason"] = reason ?? "",
    };
}
