using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NihomeBackend.Data;
using NihomeBackend.Services;

namespace NihomeBackend.Infrastructure;

/// <summary>
/// Saves the language a signed-in person reads the app in, so an email to them is written in it (issue #680). The client sends the
/// language on every request; the database is touched only when it differs from the last one seen for that person.
/// </summary>
public sealed class UserLanguageMiddleware(RequestDelegate next, IMemoryCache lastSeen)
{
    private static readonly TimeSpan Remember = TimeSpan.FromHours(12);

    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        if (RequestLanguage.ReadOrNull(context.Request) is { } language &&
            int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("sub"), out var userId))
        {
            var key = $"user-language:{userId}";
            if (!lastSeen.TryGetValue(key, out string? seen) || seen != language)
            {
                var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, context.RequestAborted);
                if (user is not null && user.EmailLanguage != language)
                {
                    user.EmailLanguage = language;
                    await db.SaveChangesAsync(context.RequestAborted);
                }
                lastSeen.Set(key, language, Remember);
            }
        }
        await next(context);
    }
}
