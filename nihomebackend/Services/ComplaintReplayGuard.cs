using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

public sealed class ComplaintReplayGuard(IProjectComplaintService complaints) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context) is not int id) return new NotFoundResult();
        var operation = Operation(context);
        if (operation is null) return Visible(await complaints.CanViewAsync(userId, id, ct));
        var kind = operation == "Upload" ? (await context.Request.ReadFormAsync(ct))["kind"].FirstOrDefault() : null;
        try
        {
            return Visible(await complaints.CanChangeAsync(id, userId, operation, kind, ct));
        }
        catch (ProjectComplaintException)
        {
            return new NotFoundResult();
        }
    }
}
