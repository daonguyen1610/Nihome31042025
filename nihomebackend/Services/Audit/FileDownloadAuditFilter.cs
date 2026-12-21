using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace NihomeBackend.Services.Audit;

public sealed class FileDownloadAuditFilter(IAuditLogger audit) : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        var result = await next();
        var http = context.HttpContext;
        if (result.Result is not (PhysicalFileResult or FileStreamResult) ||
            result.Canceled || result.Exception != null || http.RequestAborted.IsCancellationRequested ||
            http.Response.StatusCode is not (200 or 206) || !HttpMethods.IsGet(http.Request.Method) ||
            http.User.Identity?.IsAuthenticated != true || context.ActionDescriptor is not ControllerActionDescriptor action)
            return;

        var ids = context.RouteData.Values
            .Where(pair => pair.Key.EndsWith("Id", StringComparison.OrdinalIgnoreCase)
                && long.TryParse(pair.Value?.ToString(), out _))
            .ToDictionary(pair => pair.Key, pair => pair.Value!.ToString(), StringComparer.OrdinalIgnoreCase);
        var fileId = result.Result is PhysicalFileResult physical
            ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFileName(physical.FileName))))
            : ids.GetValueOrDefault("itemId") ?? ids.GetValueOrDefault("id");
        audit.Log(new AuditEvent
        {
            Action = "file.download",
            ResourceType = action.ControllerName,
            ResourceId = fileId,
            Message = $"Downloaded file via {action.ActionName}.",
            Metadata = new { ids, statusCode = http.Response.StatusCode },
        });
    }
}
