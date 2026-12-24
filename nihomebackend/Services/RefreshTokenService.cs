using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public class RefreshTokenService
{
    private readonly AppDbContext _db;
    private readonly JwtOptions _jwt;

    public RefreshTokenService(AppDbContext db, IOptions<JwtOptions> jwt)
    {
        _db = db;
        _jwt = jwt.Value;
    }

    public async Task<RefreshToken> IssueAsync(ApplicationUser user, bool secondFactorPassed = false)
    {
        var refreshToken = new RefreshToken
        {
            Token = Convert.ToBase64String(Guid.NewGuid().ToByteArray()),
            UserId = user.Id,
            SecurityStamp = user.SecurityStamp,
            SecondFactorPassed = secondFactorPassed,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwt.RefreshTokenDays)
        };

        _db.RefreshTokens.Add(refreshToken);
        await _db.SaveChangesAsync();
        return refreshToken;
    }

    public async Task<RefreshToken?> ValidateAsync(string token)
    {
        var refreshToken = await _db.RefreshTokens
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Token == token);
        if (refreshToken == null || refreshToken.IsRevoked || refreshToken.ExpiresAt <= DateTime.UtcNow)
        {
            return null;
        }

        return refreshToken;
    }

    public async Task RevokeAsync(RefreshToken refreshToken)
    {
        refreshToken.IsRevoked = true;
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Revokes all active refresh tokens for a user.
    /// Call this when user's role or active status changes to force re-login.
    /// </summary>
    public async Task RevokeAllForUserAsync(int userId)
    {
        var tokens = await _db.RefreshTokens
            .Where(r => r.UserId == userId && !r.IsRevoked && r.ExpiresAt > DateTime.UtcNow)
            .ToListAsync();

        foreach (var token in tokens)
        {
            token.IsRevoked = true;
        }

        if (tokens.Count > 0)
        {
            await _db.SaveChangesAsync();
        }
    }
}
