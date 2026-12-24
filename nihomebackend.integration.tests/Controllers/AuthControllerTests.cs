using System.Net;
using System.Text.Json;

namespace NihomeBackend.IntegrationTests.Controllers;

public class AuthControllerTests : IntegrationTestBase
{
    public AuthControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Login_WithValidSuperAdminCredentials_ReturnsAccessToken()
    {
        var response = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            phoneNumber = TestDataSeeder.SuperAdminPhone,
            password = TestDataSeeder.DefaultPassword,
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        doc.RootElement.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        doc.RootElement.GetProperty("role").GetString().Should().Be("SUPER_ADMIN");
    }

    [Fact]
    public async Task Refresh_ReturnsStoredExpiryAndRefusesTheUsedToken()
    {
        using var login = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            phoneNumber = TestDataSeeder.SuperAdminPhone,
            password = TestDataSeeder.DefaultPassword,
        });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var original = await ReadJsonAsync(login);
        var request = new { refreshToken = original.GetProperty("refreshToken").GetString() };

        using var refresh = await Client.PostAsJsonAsync("/api/auth/refresh", request);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var renewed = await ReadJsonAsync(refresh);
        renewed.GetProperty("refreshToken").GetString().Should().NotBe(request.refreshToken);
        foreach (var auth in new[] { original, renewed })
        {
            var token = auth.GetProperty("refreshToken").GetString();
            var expiry = WithDb(db => db.RefreshTokens.Single(t => t.Token == token).ExpiresAt);
            auth.GetProperty("refreshTokenExpiresAt").GetDateTime().Should().Be(expiry);
        }

        using var replay = await Client.PostAsJsonAsync("/api/auth/refresh", request);
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var response = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            phoneNumber = TestDataSeeder.SuperAdminPhone,
            password = "wrong-password",
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithValidSuperAdminEmail_ReturnsAccessToken()
    {
        var response = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            phoneNumber = TestDataSeeder.SuperAdminEmail,
            password = TestDataSeeder.DefaultPassword,
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        doc.RootElement.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        doc.RootElement.GetProperty("role").GetString().Should().Be("SUPER_ADMIN");
        doc.RootElement.GetProperty("phoneNumber").GetString().Should().Be(TestDataSeeder.SuperAdminPhone);
    }

    [Fact]
    public async Task Login_WithMixedCaseEmail_ReturnsAccessToken()
    {
        var response = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            phoneNumber = "SuperAdmin@Nihome.test",
            password = TestDataSeeder.DefaultPassword,
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Login_WithMalformedIdentifier_ReturnsBadRequest()
    {
        var response = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            phoneNumber = "not-a-phone-or-email",
            password = TestDataSeeder.DefaultPassword,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ForgotStart_WithSuperAdminEmail_ReturnsAccountPhone()
    {
        var response = await Client.PostAsJsonAsync("/api/auth/forgot/start", new
        {
            phoneNumber = TestDataSeeder.SuperAdminEmail,
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        doc.RootElement.GetProperty("phone").GetString().Should().Be(TestDataSeeder.SuperAdminPhone);
    }

    [Fact]
    public async Task Login_WithUnknownPhone_ReturnsUnauthorized()
    {
        var response = await Client.PostAsJsonAsync("/api/auth/login", new
        {
            phoneNumber = "0000000000",
            password = TestDataSeeder.DefaultPassword,
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_ReturnsUnauthorized()
    {
        var response = await Client.GetAsync("/api/job-applications");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithAdminToken_ReturnsSuccess()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var response = await Client.GetAsync("/api/job-applications");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ProtectedAdminEndpoint_WithCustomerToken_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);

        var response = await Client.GetAsync("/api/job-applications");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/api/auth/register/start")]
    [InlineData("/api/auth/register/verify-otp")]
    [InlineData("/api/auth/register/complete")]
    [InlineData("/api/auth/register/resend-otp")]
    public async Task Register_Endpoints_AreGone_AndCreateNoUser(string path)
    {
        const string phone = "0900123456";

        var response = await Client.PostAsJsonAsync(path, new
        {
            phoneNumber = phone,
            fullName = "Nguyen Van Tu Dang Ky",
            email = "tu.dang.ky@nicon.vn",
            password = "MatKhau#2026",
            otpCode = "123456",
        });

        // No route is left for these paths. A POST gets 405 because only the SPA
        // fallback (GET/HEAD) still matches; 404 is what a router without it returns.
        response.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        WithDb(db => db.Users.Any(u => u.PhoneNumber == phone)).Should().BeFalse();
    }

    [Fact]
    public async Task Browser_RenewsAndSignsOutWithTheServerCookieAlone()
    {
        using var client = Factory.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login",
            new { phoneNumber = TestDataSeeder.BusinessRolePhonesByCode["SALE"], password = TestDataSeeder.DefaultPassword });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("nicon_refresh="));
        cookie.ToLowerInvariant().Should().Contain("httponly").And.Contain("samesite=strict")
            .And.Contain("path=/api/auth").And.Contain("expires=");

        var marker = login.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("nicon_session="));
        marker.ToLowerInvariant().Should().Contain("samesite=strict").And.Contain("path=/").And.NotContain("httponly");

        (await client.PostAsJsonAsync("/api/auth/refresh", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsJsonAsync("/api/auth/logout", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsJsonAsync("/api/auth/refresh", new { })).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }
}
