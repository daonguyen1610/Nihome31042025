using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public class TwoFactorControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Setup_IssuesTokensAndTenRecoveryCodesOnlyAfterTheFirstValidCode()
    {
        var user = CreateUser();
        var setup = await LoginAsync(user);
        setup.GetProperty("twoFactor").GetString().Should().Be("setup");
        setup.GetProperty("qrCode").GetString().Should().StartWith("data:image/png;base64,iVBOR");
        setup.TryGetProperty("accessToken", out _).Should().BeFalse();
        setup.TryGetProperty("refreshToken", out _).Should().BeFalse();
        WithDb(db => db.RefreshTokens.Any(t => t.UserId == user.Id)).Should().BeFalse();

        await ExpectErrorAsync(setup, "bad-code", HttpStatusCode.BadRequest, "TWO_FACTOR_CODE_INVALID");
        var key = ReadKey(setup);
        var code = Totp.Code(key, Totp.StepAt(DateTimeOffset.UtcNow));
        var auth = await CompleteAsync(setup, code);
        auth.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        auth.GetProperty("refreshToken").GetString().Should().NotBeNullOrEmpty();
        var codes = auth.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToArray();
        codes.Should().HaveCount(10).And.OnlyHaveUniqueItems();
        foreach (var recovery in codes)
            recovery.Should().MatchRegex("^[A-Z2-7]{5}-[A-Z2-7]{5}$");

        var stored = WithDb(db => db.Users.Single(u => u.Id == user.Id));
        stored.TotpFailedCount.Should().Be(0);
        stored.TotpSecret.Should().NotBeNullOrEmpty().And.NotBe(Convert.ToBase64String(key));
        stored.RecoveryCodeHashes.Should().NotBeNullOrEmpty().And.NotContain(codes[0].Replace("-", ""));
        await ExpectErrorAsync(setup, code, HttpStatusCode.BadRequest, "TWO_FACTOR_EXPIRED");

        var verify = await LoginAsync(user);
        verify.GetProperty("twoFactor").GetString().Should().Be("verify");
        verify.TryGetProperty("accessToken", out _).Should().BeFalse();
        await ExpectErrorAsync(verify, code, HttpStatusCode.BadRequest, "TWO_FACTOR_CODE_INVALID");
        var next = Totp.Code(key, stored.TotpLastStep!.Value + 1);
        var signedIn = await CompleteAsync(verify, next);
        signedIn.GetProperty("recoveryCodes").ValueKind.Should().Be(JsonValueKind.Null);
        await ExpectErrorAsync(verify, next, HttpStatusCode.BadRequest, "TWO_FACTOR_CODE_INVALID");
        await ExpectSessionAsync(signedIn, HttpStatusCode.OK);
    }

    [Fact]
    public async Task RecoveryCodeWorksOnce()
    {
        var user = CreateUser();
        var auth = await EnrolAsync(user);
        var recovery = auth.GetProperty("recoveryCodes")[0].GetString()!;
        var signedIn = await CompleteAsync(await LoginAsync(user), recovery.ToLowerInvariant().Replace("-", " "));
        signedIn.GetProperty("recoveryCodesLeft").GetInt32().Should().Be(9);
        await ExpectErrorAsync(await LoginAsync(user), recovery, HttpStatusCode.BadRequest, "TWO_FACTOR_CODE_INVALID");
        await ExpectSessionAsync(signedIn, HttpStatusCode.OK);
    }

    [Fact]
    public async Task RemovedGrant_IsNoLongerAskedAndARegrantRefusesThePasswordOnlySession()
    {
        var user = CreateUser();
        await EnrolAsync(user);
        RemoveGrant(user);
        var passwordOnly = await LoginAsync(user);
        await ExpectAccessAsync(passwordOnly, HttpStatusCode.OK);

        Grant(user);

        await ExpectSessionAsync(passwordOnly, HttpStatusCode.Unauthorized);
        (await LoginAsync(user)).GetProperty("twoFactor").GetString().Should().Be("verify");
    }

    [Fact]
    public async Task AccountSwitch_ForcesSetupAndOffDeletesTheEnrolment()
    {
        var user = CreateUser(required: false);
        var passwordOnly = await LoginAsync(user);
        using var manager = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(manager, AuthTestHelper.LoginAsSuperAdminAsync);
        var path = $"/api/users/{user.Id}/two-factor";

        (await manager.PutAsJsonAsync(path, new { required = true })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ExpectSessionAsync(passwordOnly, HttpStatusCode.Unauthorized);
        var enrolled = await EnrolAsync(user);
        await ExpectAccessAsync(enrolled, HttpStatusCode.OK);

        (await manager.PutAsJsonAsync(path, new { required = false })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        WithDb(db => db.Users.Single(u => u.Id == user.Id).TotpSecret).Should().BeNull();
        (await LoginAsync(user)).GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task AccountSwitch_NeedsManageAndOverridesTheRoleRequirement()
    {
        var privileged = CreateUser();
        using var manager = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(manager, AuthTestHelper.LoginAsSuperAdminAsync);
        using var admin = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(admin, AuthTestHelper.LoginAsAdminAsync);
        var path = $"/api/users/{privileged.Id}/two-factor";

        (await admin.PutAsJsonAsync(path, new { required = false })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(await manager.GetAsync($"/api/users/{privileged.Id}")))
            .GetProperty("twoFactorRequired").GetBoolean().Should().BeTrue();

        (await manager.PutAsJsonAsync(path, new { required = false })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReadJsonAsync(await manager.GetAsync($"/api/users/{privileged.Id}")))
            .GetProperty("twoFactorRequired").GetBoolean().Should().BeFalse();
        (await LoginAsync(privileged)).GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task AccountSwitch_AUserManagerChangesTheirOwn()
    {
        var self = CreateUser();
        WithDb(db =>
        {
            var roleId = db.Users.Single(u => u.Id == self.Id).RoleEntityId!.Value;
            var manage = db.Permissions.Single(p => p.Module == "users" && p.Action == "manage");
            db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionId = manage.Id });
            return db.SaveChanges();
        });
        var session = await EnrolAsync(self);
        using var own = Factory.CreateClient();
        own.DefaultRequestHeaders.Authorization = new("Bearer", session.GetProperty("accessToken").GetString());

        (await own.PutAsJsonAsync($"/api/users/{self.Id}/two-factor", new { required = false }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        WithDb(db => db.Users.Single(u => u.Id == self.Id).TotpSecret).Should().BeNull();
        await ExpectSessionAsync(session, HttpStatusCode.OK);
        (await LoginAsync(self)).GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CompanyDomain_BlocksOtherAccountsAndCannotLockOutTheManagers()
    {
        var outsider = CreateUser(required: false);
        WithDb(db =>
        {
            db.Users.Single(u => u.Id == outsider.Id).Email = $"{outsider.PhoneNumber}@other.test";
            return db.SaveChanges();
        });
        var session = await LoginAsync(outsider);
        using var manager = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(manager, AuthTestHelper.LoginAsSuperAdminAsync);
        const string path = "/api/site-settings/company-email-domain";

        var lockOut = await manager.PutAsJsonAsync(path, new { domain = "nicon.vn", restrict = true });
        lockOut.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(lockOut)).GetProperty("code").GetString().Should().Be("EMAIL_DOMAIN_WOULD_LOCK_OUT");
        var blocked = await ReadJsonAsync(await manager.GetAsync($"{path}/blocked-accounts?domain=nihome.test"));
        blocked.EnumerateArray().Select(a => a.GetProperty("id").GetInt32()).Should().Contain(outsider.Id);

        try
        {
            (await manager.PutAsJsonAsync(path, new { domain = "nihome.test", restrict = true }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            await ExpectSessionAsync(session, HttpStatusCode.Unauthorized);
            using var wrong = await Client.PostAsJsonAsync("/api/auth/login",
                new { outsider.PhoneNumber, password = "Wrong@123" });
            wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await ReadJsonAsync(wrong)).TryGetProperty("code", out _).Should().BeFalse();
            using var right = await Client.PostAsJsonAsync("/api/auth/login",
                new { outsider.PhoneNumber, password = TestDataSeeder.DefaultPassword });
            right.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ReadJsonAsync(right)).GetProperty("code").GetString().Should().Be("EMAIL_DOMAIN_NOT_ALLOWED");
            var create = await manager.PostAsJsonAsync("/api/users", new
            {
                phoneNumber = "0970000001",
                fullName = "Trần Hà",
                email = "tran.ha@other.test",
                password = "Admin@123",
                role = "USER",
            });
            create.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(create)).GetProperty("code").GetString().Should().Be("EMAIL_DOMAIN_NOT_ALLOWED");
        }
        finally
        {
            WithDb(db =>
            {
                foreach (var settings in db.SiteSettings) settings.RestrictToCompanyEmailDomain = false;
                return db.SaveChanges();
            });
        }
    }

    [Fact]
    public async Task LostProtectionKey_LeavesRecoveryCodesUsable()
    {
        var user = CreateUser();
        var auth = await EnrolAsync(user);
        WithDb(db =>
        {
            var otherKeyRing = new EphemeralDataProtectionProvider().CreateProtector("TwoFactor.Secret.v1");
            db.Users.Single(u => u.Id == user.Id).TotpSecret = otherKeyRing.Protect(Convert.ToBase64String(new byte[20]));
            return db.SaveChanges();
        });

        var verify = await LoginAsync(user);
        await ExpectErrorAsync(verify, "123456", HttpStatusCode.BadRequest, "TWO_FACTOR_CODE_INVALID");
        var signedIn = await CompleteAsync(verify, auth.GetProperty("recoveryCodes")[0].GetString()!);
        signedIn.GetProperty("recoveryCodesLeft").GetInt32().Should().Be(9);
        await ExpectSessionAsync(signedIn, HttpStatusCode.OK);
    }

    [Fact]
    public async Task NewGrant_RejectsBothTokensBeforeSetupAndOldStampAfterSetup()
    {
        var user = CreateUser(required: false);
        var auth = await LoginAsync(user);
        await ExpectAccessAsync(auth, HttpStatusCode.OK);
        Grant(user);
        await ExpectSessionAsync(auth, HttpStatusCode.Unauthorized);

        var enrolled = await EnrolAsync(user);
        // Simulate a refresh that saved its old stamp after enrolment revoked earlier sessions.
        WithDb(db =>
        {
            var original = auth.GetProperty("refreshToken").GetString();
            var token = db.RefreshTokens.Single(t => t.Token == original);
            token.IsRevoked.Should().BeTrue();
            token.IsRevoked = false;
            return db.SaveChanges();
        });
        await ExpectSessionAsync(auth, HttpStatusCode.Unauthorized);
        await ExpectSessionAsync(enrolled, HttpStatusCode.OK);
    }

    [Fact]
    public async Task ManagerReset_EndsSessionsExpiresChallengesAndRequiresSetupAgain()
    {
        var user = CreateUser();
        var auth = await EnrolAsync(user);
        var verify = await LoginAsync(user);
        await ExpectAccessAsync(auth, HttpStatusCode.OK);
        using var manager = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(manager, AuthTestHelper.LoginAsSuperAdminAsync);
        var list = await ReadJsonAsync(await manager.GetAsync($"/api/users?search={user.PhoneNumber}"));
        list.GetProperty("items")[0].GetProperty("twoFactorEnabled").GetBoolean().Should().BeTrue();

        var reset = await manager.PostAsync($"/api/users/{user.Id}/two-factor/reset", null);
        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var detail = await ReadJsonAsync(await manager.GetAsync($"/api/users/{user.Id}"));
        detail.GetProperty("twoFactorEnabled").GetBoolean().Should().BeFalse();
        await ExpectSessionAsync(auth, HttpStatusCode.Unauthorized);
        await ExpectErrorAsync(verify, auth.GetProperty("recoveryCodes")[0].GetString()!,
            HttpStatusCode.BadRequest, "TWO_FACTOR_EXPIRED");
        (await LoginAsync(user)).GetProperty("twoFactor").GetString().Should().Be("setup");
    }

    [Fact]
    public async Task Reset_RequiresManageAndForbidsSelfReset()
    {
        var user = CreateUser();
        var auth = await EnrolAsync(user);
        Client.DefaultRequestHeaders.Authorization = new("Bearer", auth.GetProperty("accessToken").GetString());
        using var manager = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(manager, AuthTestHelper.LoginAsSuperAdminAsync);
        var path = $"/api/users/{UserIdOf(manager)}/two-factor/reset";
        (await Client.PostAsync(path, null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.PostAsync(path, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await manager.PostAsync("/api/users/2147483647/two-factor/reset", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TenFailures_BlockEvenTheRightCode()
    {
        var user = CreateUser();
        var setup = await LoginAsync(user);
        for (var i = 0; i < 10; i++)
            await ExpectErrorAsync(setup, "invalid", HttpStatusCode.BadRequest, "TWO_FACTOR_CODE_INVALID");

        var throttle = Factory.Services.GetRequiredService<LoginThrottle>();
        throttle.IsBlocked(user.Id, LoginThrottle.WholeAccount).Should().BeTrue();
        var code = Totp.Code(ReadKey(setup), Totp.StepAt(DateTimeOffset.UtcNow));
        await ExpectErrorAsync(setup, code, HttpStatusCode.TooManyRequests, "TWO_FACTOR_THROTTLED");
    }

    [Fact]
    public async Task HundredthFailure_DisablesAuthenticatorEvenAfterRecoveryLogin()
    {
        var user = CreateUser();
        var setup = await LoginAsync(user);
        var key = ReadKey(setup);
        var step = Totp.StepAt(DateTimeOffset.UtcNow);
        var code = Totp.Code(key, step);
        var auth = await CompleteAsync(setup, code);
        WithDb(db =>
        {
            db.Users.Single(u => u.Id == user.Id).TotpFailedCount = 99;
            return db.SaveChanges();
        });

        var verify = await LoginAsync(user);
        await ExpectErrorAsync(verify, code, HttpStatusCode.Forbidden, "TWO_FACTOR_LOCKED");
        var next = Totp.Code(key, step + 1);
        await ExpectErrorAsync(verify, next, HttpStatusCode.Forbidden, "TWO_FACTOR_LOCKED");
        var signedIn = await CompleteAsync(verify, auth.GetProperty("recoveryCodes")[0].GetString()!);
        signedIn.GetProperty("recoveryCodesLeft").GetInt32().Should().Be(9);
        await ExpectErrorAsync(await LoginAsync(user), next, HttpStatusCode.Forbidden, "TWO_FACTOR_LOCKED");
        WithDb(db => db.Users.Single(u => u.Id == user.Id).TotpFailedCount).Should().Be(100);
    }

    [Fact]
    public async Task SetupChallenge_ExpiresWhenPasswordChangesOrRequirementIsRemoved()
    {
        var user = CreateUser();
        var setup = await LoginAsync(user);
        WithDb(db =>
        {
            var account = db.Users.Single(u => u.Id == user.Id);
            account.PasswordHash = new PasswordService().Hash(account, TestDataSeeder.DefaultPassword);
            return db.SaveChanges();
        });
        await ExpectErrorAsync(setup, "123456", HttpStatusCode.BadRequest, "TWO_FACTOR_EXPIRED");
        var fresh = await LoginAsync(user);
        RemoveGrant(user);
        await ExpectErrorAsync(fresh, "123456", HttpStatusCode.BadRequest, "TWO_FACTOR_EXPIRED");
    }

    private ApplicationUser CreateUser(bool required = true) => WithDb(db =>
    {
        var phone = $"098{db.Users.Count():D7}";
        var role = new Role { Code = $"STAFF_{phone}", Name = "Office staff" };
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            Email = $"staff-{phone}@nihome.test",
            FullName = "Nguyễn Minh",
            RoleEntity = role,
        };
        user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
        db.Users.Add(user);
        var grants = db.Permissions.Where(p => (p.Module == "users" && p.Action == "view") ||
            (required && p.Module == TwoFactorPermissions.Module)).ToList();
        foreach (var permission in grants)
            db.RolePermissions.Add(new RolePermission { Role = role, Permission = permission });
        db.SaveChanges();
        return user;
    });

    private void Grant(ApplicationUser user) => WithDb(db =>
    {
        db.RolePermissions.Add(new RolePermission
        {
            RoleId = user.RoleEntityId!.Value,
            PermissionId = db.Permissions.Single(p => p.Module == TwoFactorPermissions.Module).Id,
        });
        return db.SaveChanges();
    });

    private void RemoveGrant(ApplicationUser user) => WithDb(db =>
    {
        db.RolePermissions.Remove(db.RolePermissions.Single(rp =>
            rp.RoleId == user.RoleEntityId && rp.Permission.Module == TwoFactorPermissions.Module));
        return db.SaveChanges();
    });

    private async Task<JsonElement> LoginAsync(ApplicationUser user)
    {
        using var response = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            user.PhoneNumber,
            password = TestDataSeeder.DefaultPassword,
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadJsonAsync(response);
    }

    private async Task<JsonElement> EnrolAsync(ApplicationUser user)
    {
        var setup = await LoginAsync(user);
        return await CompleteAsync(setup, Totp.Code(ReadKey(setup), Totp.StepAt(DateTimeOffset.UtcNow)));
    }

    private async Task<JsonElement> CompleteAsync(JsonElement ticket, string code, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await Client.PostAsJsonAsync("/api/auth/two-factor", new
        {
            challenge = ticket.GetProperty("challenge").GetString(),
            code,
        });
        response.StatusCode.Should().Be(expected);
        return await ReadJsonAsync(response);
    }

    private async Task ExpectErrorAsync(JsonElement ticket, string code, HttpStatusCode status, string error)
    {
        var body = await CompleteAsync(ticket, code, status);
        body.GetProperty("code").GetString().Should().Be(error);
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    private async Task ExpectAccessAsync(JsonElement auth, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        request.Headers.Authorization = new("Bearer", auth.GetProperty("accessToken").GetString());
        using var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(status);
    }

    private async Task ExpectSessionAsync(JsonElement auth, HttpStatusCode status)
    {
        await ExpectAccessAsync(auth, status);
        using var response = await Client.PostAsJsonAsync("/api/auth/refresh",
            new { refreshToken = auth.GetProperty("refreshToken").GetString() });
        response.StatusCode.Should().Be(status);
    }

    private static byte[] ReadKey(JsonElement setup)
    {
        var secret = setup.GetProperty("secret").GetString()!;
        secret.Should().HaveLength(32);
        var key = new byte[20];
        var bit = 0;
        foreach (var character in secret)
        {
            var value = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(character);
            value.Should().BeGreaterThanOrEqualTo(0);
            for (var shift = 4; shift >= 0; shift--, bit++)
                key[bit / 8] |= (byte)(((value >> shift) & 1) << (7 - bit % 8));
        }
        return key;
    }
}
