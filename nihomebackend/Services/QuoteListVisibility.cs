namespace NihomeBackend.Services;

internal static class QuoteListVisibility
{
    /// <summary>
    /// Project pages and reports list every quote of a project. A finance reviewer who neither manages quotes
    /// nor sees them all reads only the quote under review (FR-070), so gets no such list.
    /// </summary>
    public static async Task<bool> CanListProjectQuotesAsync(
        IPermissionService permissions, int userId, CancellationToken ct) =>
        await permissions.HasAsync(userId, "crm.quotes.view", ct) &&
        (!await permissions.HasAsync(userId, WorkPackageApprovalEmailService.FinanceReviewPermission, ct) ||
         await permissions.HasAsync(userId, "crm.quotes.view.all", ct) ||
         await permissions.HasAsync(userId, "crm.quotes.manage", ct));
}
