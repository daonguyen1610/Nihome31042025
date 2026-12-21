using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NihomeBackend.Services;

namespace NihomeBackend.Infrastructure;

/// <summary>
/// Refuses a POST that picks a locked account as approver or reviewer, so the dialog can say so and
/// ask for someone else. Each flow's candidate list already leaves locked accounts out, but answers
/// with a message about rights; this runs first and names the real reason.
/// </summary>
public sealed class LockedApproverFilter(ApprovalEmailService emails) : IAsyncActionFilter
{
    private static readonly string[] PickedProperties = ["ApproverUserId", "ApproverUserIds", "ReviewerUserIds"];

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (HttpMethods.IsPost(context.HttpContext.Request.Method))
        {
            var picked = context.ActionArguments.Values.SelectMany(PickedIds).ToList();
            var locked = picked.Count == 0 ? [] : await emails.LockedAsync(picked, context.HttpContext.RequestAborted);
            if (locked.Count > 0)
            {
                context.Result = new BadRequestObjectResult(
                    ApprovalEmailErrors.BodyOf(new ApprovalRecipientLockedException(locked)));
                return;
            }
        }

        await next();
    }

    private static IEnumerable<int> PickedIds(object? argument) =>
        argument is null
            ? []
            : PickedProperties.SelectMany(name => argument.GetType().GetProperty(name)?.GetValue(argument) switch
            {
                int id => [id],
                IEnumerable<int> ids => ids,
                _ => Enumerable.Empty<int>(),
            });
}
