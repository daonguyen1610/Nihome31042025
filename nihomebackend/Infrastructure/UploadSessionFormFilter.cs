using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using NihomeBackend.Authorization;
using NihomeBackend.Services;

namespace NihomeBackend.Infrastructure;

/// <summary>
/// Lets any multipart upload endpoint receive files that were sent beforehand in resumable
/// chunks. The client sends the ordinary upload request with
/// <c>X-Upload-Sessions: field=sessionId,…</c> instead of those files' bytes; this filter
/// adds each finished file to the form under its field before model binding, so the
/// module validates and stores it exactly like a direct upload. A failure worth retrying
/// (see <see cref="KeepsSessions"/>) keeps the sessions, so it can be sent again without
/// re-uploading; a final refusal drops them; a success drops the bytes but keeps the
/// response for <see cref="UploadSessionService.ReplayWindow"/>, so a resend after a lost
/// reply gets it again instead of a second copy.
/// </summary>
public sealed class UploadSessionFormFilter(UploadSessionService sessions) : IAsyncResourceFilter
{
    public const string HeaderName = "X-Upload-Sessions";

    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public static int? UserId(ClaimsPrincipal user) =>
        PermissionAuthorizationFilter.ResolveUserId(user) is > 0 and var id ? id : null;

    /// <summary>
    /// Failures after which the same request may succeed when sent again (sign-in expired,
    /// timeout, edit conflict, throttling, server error); the staged files stay for it.
    /// Kept in step with <c>RETRYABLE_UPLOAD_STATUSES</c> in nihomeweb/src/lib/chunkedUpload.ts.
    /// </summary>
    public static bool KeepsSessions(int status) => status is 401 or 408 or 409 or 429 or >= 500;

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        var header = http.Request.Headers[HeaderName];
        if (StringValues.IsNullOrEmpty(header))
        {
            await next();
            return;
        }

        if (UserId(http.User) is not { } userId)
        {
            context.Result = new UnauthorizedResult();
            return;
        }
        var fields = Parse(header.ToString());
        if (fields is null || fields.Count == 0 || !http.Request.HasFormContentType ||
            !context.ActionDescriptor.Parameters.Any(parameter =>
                IsFile(parameter.ParameterType) ||
                (parameter.BindingInfo?.BindingSource == BindingSource.Form &&
                    parameter.ParameterType.GetProperties().Any(property => IsFile(property.PropertyType)))))
        {
            context.Result = NotReady();
            return;
        }

        var ct = http.RequestAborted;
        var target = $"{http.Request.PathBase}{http.Request.Path}";
        await using var held = await sessions.HoldCompletedAsync(fields.Select(item => item.Id).ToList(), userId, target, ct);
        if (held is null)
        {
            context.Result = NotReady();
            return;
        }
        // Bind the saved reply to the form that the action authorized, including file field names.
        var fingerprint = await http.RequestServices.GetRequiredService<FingerprintService>()
            .ComputeAsync(http.Request, ct, preserveFormValueOrder: true);
        var requestFingerprint = $"{fingerprint}:{Uri.EscapeDataString(http.Request.Headers.IfMatch.ToString())}:{string.Join(",", fields
            .Select(item => $"{Uri.EscapeDataString(item.Field)}={item.Id:D}"))}";
        if (held.Replay is { } replay)
        {
            if (replay.Fingerprint != requestFingerprint)
            {
                context.Result = NotReady();
                return;
            }
            // Already stored by this same request; its reply was lost on the way back.
            var guardType = context.Filters.OfType<IdempotencyAttribute>().FirstOrDefault()?.RequestGuardType;
            var outOfScope = await ReplayScope.ValidateAsync(context, guardType, ct);
            if (outOfScope is not null)
            {
                context.Result = outOfScope;
                return;
            }
            context.Result = new ContentResult
            {
                StatusCode = replay.Status,
                ContentType = replay.ContentType,
                Content = replay.Body,
            };
            return;
        }

        var form = await http.Request.ReadFormAsync(ct);
        // Every byte is here: finish the write even if the client hangs up, so the session is
        // marked used and a resend cannot store the file twice.
        http.RequestAborted = CancellationToken.None;
        var files = new FormFileCollection();
        files.AddRange(form.Files);
        var streams = new List<FileStream>();
        try
        {
            foreach (var (field, id) in fields)
            {
                var staged = held.Files.First(file => file.Id == id);
                var stream = new FileStream(staged.StagingPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                streams.Add(stream);
                files.Add(new FormFile(stream, 0, staged.FileSize, field, staged.FileName)
                {
                    Headers = new HeaderDictionary
                    {
                        [HeaderNames.ContentDisposition] = new ContentDispositionHeaderValue("form-data")
                        {
                            Name = field,
                            FileName = staged.FileName,
                            FileNameStar = staged.FileName,
                        }.ToString(),
                        [HeaderNames.ContentType] = ContentTypes.TryGetContentType(staged.FileName, out var type)
                            ? type
                            : "application/octet-stream",
                    },
                });
            }
            var values = form.ToDictionary(item => item.Key, item => item.Value);
            // Tied to the request (not just the collection), as model binding expects.
            http.Features.Set<IFormFeature>(new FormFeature(http.Request) { Form = new FormCollection(values, files) });

            // Keep the response so a resend after a lost reply can be answered with it.
            var responseBody = http.Response.Body;
            using var captured = new MemoryStream();
            http.Response.Body = captured;
            try
            {
                ResourceExecutedContext executed;
                try
                {
                    executed = await next();
                }
                finally
                {
                    http.Response.Body = responseBody;
                }
                var status = http.Response.StatusCode;
                var completed = executed.Exception is null || executed.ExceptionHandled;
                foreach (var stream in streams) await stream.DisposeAsync();
                streams.Clear();
                if (!completed || KeepsSessions(status)) return;
                if (status is >= 200 and < 300)
                    await held.SucceededAsync(new UploadReplay(status, http.Response.ContentType,
                        System.Text.Encoding.UTF8.GetString(captured.ToArray()), requestFingerprint));
                else
                    // Refused for good (wrong type, over the module's limit): the staged copy is
                    // of no further use and should not hold disk space for a day.
                    await held.RefusedAsync();
            }
            finally
            {
                // Sent only after the session is marked: a failed write cannot undo the save.
                captured.Position = 0;
                await captured.CopyToAsync(responseBody, CancellationToken.None);
            }
        }
        finally
        {
            foreach (var stream in streams) await stream.DisposeAsync();
        }
    }

    private static bool IsFile(Type type) =>
        typeof(IFormFile).IsAssignableFrom(type) || typeof(IEnumerable<IFormFile>).IsAssignableFrom(type);

    /// <summary>"field=id,field=id"; field names are URL-encoded. Null when malformed.</summary>
    private static List<(string Field, Guid Id)>? Parse(string header)
    {
        var fields = new List<(string, Guid)>();
        foreach (var pair in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length != 2 || !Guid.TryParse(parts[1], out var id)) return null;
            var field = Uri.UnescapeDataString(parts[0]);
            if (string.IsNullOrWhiteSpace(field)) return null;
            fields.Add((field, id));
        }
        return fields.Select(item => item.Item2).Distinct().Count() == fields.Count ? fields : null;
    }

    private static ObjectResult NotReady() => new BadRequestObjectResult(new
    {
        code = "UPLOAD_NOT_READY",
        message = "Tệp chưa tải lên xong hoặc phiên tải lên không thuộc thao tác này. Hãy tải tiếp hoặc chọn lại tệp.",
    });
}
