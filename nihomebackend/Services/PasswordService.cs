using Microsoft.AspNetCore.Identity;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public class PasswordService
{
    private readonly PasswordHasher<ApplicationUser> _hasher = new();

    public string Hash(ApplicationUser user, string password) =>
        _hasher.HashPassword(user, password);

    public bool Verify(ApplicationUser user, string password) =>
        VerifyHash(user, user.PasswordHash, password);

    public bool VerifyHash(ApplicationUser user, string hash, string value) =>
        _hasher.VerifyHashedPassword(user, hash, value) == PasswordVerificationResult.Success;
}
