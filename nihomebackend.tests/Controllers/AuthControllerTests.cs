using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using NihomeBackend.Controllers;
using NihomeBackend.Data;
using NihomeBackend.Mappings;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests.Auth;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using nihomebackend.tests.Helpers;
using Xunit;

namespace nihomebackend.tests.Controllers;

public class AuthControllerTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly PasswordService _passwordService;
    private readonly JwtService _jwtService;
    private readonly TwoFactorService _twoFactor;
    private readonly RefreshTokenService _refreshTokenService;
    private readonly OtpService _otpService;
    private readonly IMapper _mapper;
    private readonly JwtOptions _jwtOptions;
    private readonly AuthController _sut;
    private readonly LoginThrottle _throttle = new();

    private readonly Mock<IHostEnvironment> _env = new();

    public AuthControllerTests()
    {
        _env.SetupGet(e => e.EnvironmentName).Returns("Development");
        _db = DbContextFactory.Create();
        _passwordService = new PasswordService();

        _jwtOptions = new JwtOptions
        {
            Issuer = "test",
            Audience = "test",
            AccessTokenMinutes = 30,
            RefreshTokenDays = 7,
            ActiveKeyId = "key1",
            Keys = new Dictionary<string, string>
            {
                { "key1", "this-is-a-test-secret-key-that-must-be-at-least-32-chars!" }
            }
        };

        _jwtService = new JwtService(
            Options.Create(_jwtOptions),
            Mock.Of<ILogger<JwtService>>());

        _refreshTokenService = new RefreshTokenService(
            _db, Options.Create(_jwtOptions));

        var emailServiceMock = new Mock<IEmailService>();
        _otpService = new OtpService(
            _db, Mock.Of<ILogger<OtpService>>(), emailServiceMock.Object);

        var mapperConfig = new MapperConfiguration(
            cfg => cfg.AddProfile<AutoMapperProfile>(),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        _mapper = mapperConfig.CreateMapper();

        var audit = new NoOpAuditLogger();
        var permissions = new PermissionService(_db);
        var companyEmail = new CompanyEmailRule(_db, permissions, audit);
        _twoFactor = new TwoFactorService(_db, _passwordService, permissions, companyEmail,
            _refreshTokenService, _throttle, new EphemeralDataProtectionProvider(), audit, Mock.Of<ILogger<TwoFactorService>>());
        _sut = new AuthController(
            _db,
            _passwordService,
            _jwtService,
            _refreshTokenService,
            _otpService,
            _mapper,
            Options.Create(_jwtOptions),
            audit,
            Mock.Of<ILogger<AuthController>>(),
            _env.Object,
            _throttle,
            _twoFactor,
            companyEmail);

        _sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext(),
        };
    }

    public void Dispose()
    {
        _throttle.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task ValidateSession_AuditRecordsFullCustomRoleAssignedAfterTokenIssued()
    {
        var user = await SeedUser();
        var token = new JwtSecurityTokenHandler().ReadJwtToken(_jwtService.GenerateAccessToken(user));
        var code = new string('R', 50);
        user.RoleEntity = new Role { Code = code, Name = "Custom reviewer" };
        await _db.SaveChangesAsync();

        using var services = new ServiceCollection().AddSingleton(_db).AddSingleton(_twoFactor).BuildServiceProvider();
        var http = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(token.Claims, "Bearer")),
        };
        var scheme = new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler));
        var context = new TokenValidatedContext(http, scheme, new JwtBearerOptions()) { Principal = http.User };
        await TwoFactorService.ValidateSessionAsync(context);
        Assert.Null(context.Result?.Failure);

        var queue = new AuditLogQueue();
        var audit = new AuditLogger(queue, new HttpContextAccessor { HttpContext = http }, Mock.Of<ILogger<AuditLogger>>());
        audit.Log("test.action", "Resource", "42", "ok");

        Assert.True(queue.Channel.Reader.TryRead(out var entry));
        Assert.Equal(code, entry.ActorRole);
    }

    // --- Login ---

    [Fact]
    public async Task Login_ValidCredentials_ReturnsAuthResponse()
    {
        await SeedUser("0123456789", password: "SecurePass1!");

        var result = await _sut.Login(new LoginRequest
        {
            Identifier = "0123456789",
            Password = "SecurePass1!"
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<AuthResponse>(ok.Value);
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
    }

    [Fact]
    public async Task Login_WrongPassword_ReturnsUnauthorized()
    {
        await SeedUser("0123456789", password: "SecurePass1!");

        var result = await _sut.Login(new LoginRequest
        {
            Identifier = "0123456789",
            Password = "WrongPass!"
        });

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_NonExistentUser_ReturnsUnauthorized()
    {
        var result = await _sut.Login(new LoginRequest
        {
            Identifier = "0987654999",
            Password = "Pass1!"
        });

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_InactiveUser_ReturnsUnauthorized()
    {
        await SeedUser("0123456789", password: "SecurePass1!", isActive: false);

        var result = await _sut.Login(new LoginRequest
        {
            Identifier = "0123456789",
            Password = "SecurePass1!"
        });

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_ValidEmail_ReturnsAuthResponse()
    {
        await SeedUser("0123456789", password: "SecurePass1!", email: "user@test.com");

        var result = await _sut.Login(new LoginRequest
        {
            Identifier = "USER@test.com",
            Password = "SecurePass1!"
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<AuthResponse>(ok.Value);
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.Equal("0123456789", response.PhoneNumber);
    }

    [Fact]
    public async Task Login_MalformedIdentifier_ReturnsBadRequest()
    {
        var result = await _sut.Login(new LoginRequest
        {
            Identifier = "not-a-phone-or-email",
            Password = "SecurePass1!"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    // --- Refresh ---

    [Fact]
    public async Task Refresh_ValidToken_ReturnsNewAuthResponse()
    {
        var user = await SeedUser("0123456789");
        var token = await _refreshTokenService.IssueAsync(user);

        var result = await _sut.Refresh(new RefreshRequest { RefreshToken = token.Token });

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<AuthResponse>(ok.Value);
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.NotEqual(token.Token, response.RefreshToken);
    }

    [Fact]
    public async Task Refresh_InvalidToken_ReturnsUnauthorized()
    {
        var result = await _sut.Refresh(new RefreshRequest { RefreshToken = "invalid" });

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Refresh_RevokesOldToken()
    {
        var user = await SeedUser("0123456789");
        var token = await _refreshTokenService.IssueAsync(user);

        await _sut.Refresh(new RefreshRequest { RefreshToken = token.Token });

        var old = await _db.RefreshTokens.FindAsync(token.Id);
        Assert.True(old!.IsRevoked);
    }

    // --- Logout ---

    [Fact]
    public async Task Logout_ValidToken_RevokesAndReturnsOk()
    {
        var user = await SeedUser("0123456789");
        var token = await _refreshTokenService.IssueAsync(user);

        var result = await _sut.Logout(new RefreshRequest { RefreshToken = token.Token });

        Assert.IsType<OkObjectResult>(result);
        var fromDb = await _db.RefreshTokens.FindAsync(token.Id);
        Assert.True(fromDb!.IsRevoked);
    }

    [Fact]
    public async Task Logout_InvalidToken_StillReturnsOk()
    {
        var result = await _sut.Logout(new RefreshRequest { RefreshToken = "invalid" });

        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task Login_AfterTenFailures_IsBlockedForThatAddressOnly()
    {
        await SeedUser("0123456789", password: "SecurePass1!");
        var connection = _sut.HttpContext.Connection;
        connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.1");
        for (var i = 0; i < LoginThrottle.MaxFailures; i++)
            Assert.IsType<UnauthorizedObjectResult>(await _sut.Login(new LoginRequest { Identifier = "0123456789", Password = "wrong-pass" }));

        var right = new LoginRequest { Identifier = "0123456789", Password = "SecurePass1!" };
        Assert.Equal(429, Assert.IsType<ObjectResult>(await _sut.Login(right)).StatusCode);

        connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.2");
        Assert.IsType<OkObjectResult>(await _sut.Login(right));
    }

    [Fact]
    public async Task LoginThrottle_ChecksOnePasswordAtATimePerAccountAndAddress()
    {
        using var throttle = new LoginThrottle();
        var first = await throttle.WaitForTurnAsync(1, null, CancellationToken.None);
        var second = throttle.WaitForTurnAsync(1, null, CancellationToken.None).AsTask();
        Assert.False(second.IsCompleted);

        first.Dispose();
        using var lease = await second.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(lease.IsAcquired);
    }

    // --- Forgot Password ---

    [Fact]
    public async Task ForgotPasswordStart_UserNotFound_ReturnsBadRequest()
    {
        var result = await _sut.ForgotPasswordStart(new ForgotPasswordStartRequest
        {
            Identifier = "0987654999"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task ForgotPasswordStart_OtpDisabled_ReturnsDirectResetOption()
    {
        await SeedUser("0123456789");
        await SeedSettings(enableOtpForForgotPassword: false);

        var result = await _sut.ForgotPasswordStart(new ForgotPasswordStartRequest
        {
            Identifier = "0123456789"
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var json = ok.Value;
        var otpRequired = json?.GetType().GetProperty("otpRequired")?.GetValue(json);
        Assert.Equal(false, otpRequired);
    }

    [Fact]
    public async Task ForgotPasswordStart_ByEmail_ReturnsDirectResetOption()
    {
        await SeedUser("0123456789", email: "reset@test.com");
        await SeedSettings(enableOtpForForgotPassword: false);

        var result = await _sut.ForgotPasswordStart(new ForgotPasswordStartRequest
        {
            Identifier = "RESET@test.com"
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var json = ok.Value;
        var otpRequired = json?.GetType().GetProperty("otpRequired")?.GetValue(json);
        var phone = json?.GetType().GetProperty("phone")?.GetValue(json);
        Assert.Equal(false, otpRequired);
        Assert.Equal("0123456789", phone);
    }

    [Fact]
    public async Task ForgotPasswordStart_OtpEnabled_ReturnsOtpRequired()
    {
        await SeedUser("0123456789");
        await SeedSettings(enableOtpForForgotPassword: true);

        var result = await _sut.ForgotPasswordStart(new ForgotPasswordStartRequest
        {
            Identifier = "0123456789"
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var json = ok.Value;
        var otpRequired = json?.GetType().GetProperty("otpRequired")?.GetValue(json);
        Assert.Equal(true, otpRequired);
    }

    [Fact]
    public async Task ForgotPasswordResetDirect_OtpEnabled_ReturnsBadRequest()
    {
        await SeedSettings(enableOtpForForgotPassword: true);

        var result = await _sut.ForgotPasswordResetDirect(new ForgotPasswordCompleteRequest
        {
            Identifier = "0123456789",
            NewPassword = "NewPass1!"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task ForgotPasswordResetDirect_OtpDisabled_ResetsPassword()
    {
        var user = await SeedUser("0123456789", password: "OldPass1!");
        await SeedSettings(enableOtpForForgotPassword: false);

        var result = await _sut.ForgotPasswordResetDirect(new ForgotPasswordCompleteRequest
        {
            Identifier = "0123456789",
            NewPassword = "NewPass1!"
        });

        Assert.IsType<OkObjectResult>(result);
        await _db.Entry(user).ReloadAsync();
        Assert.True(_passwordService.Verify(user, "NewPass1!"));
    }

    [Fact]
    public async Task ForgotPasswordResetDirect_ByEmail_ResetsPassword()
    {
        var user = await SeedUser("0123456789", password: "OldPass1!", email: "reset@test.com");
        await SeedSettings(enableOtpForForgotPassword: false);

        var result = await _sut.ForgotPasswordResetDirect(new ForgotPasswordCompleteRequest
        {
            Identifier = "reset@test.com",
            NewPassword = "NewPass1!"
        });

        Assert.IsType<OkObjectResult>(result);
        await _db.Entry(user).ReloadAsync();
        Assert.True(_passwordService.Verify(user, "NewPass1!"));
    }

    [Fact]
    public async Task ForgotPasswordComplete_UserNotFound_ReturnsBadRequest()
    {
        var result = await _sut.ForgotPasswordComplete(new ForgotPasswordCompleteRequest
        {
            Identifier = "0987654999",
            NewPassword = "NewPass1!"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("000000")]
    public async Task ForgotPasswordComplete_WithoutTheEmailedCode_KeepsPassword(string? otpCode)
    {
        var user = await SeedUser("0123456789", password: "OldPass1!");
        await SeedSettings(enableOtpForForgotPassword: true);
        await _otpService.GenerateOtp("0123456789", "User", null);

        var result = await _sut.ForgotPasswordComplete(new ForgotPasswordCompleteRequest
        {
            Identifier = "0123456789",
            NewPassword = "NewPass1!",
            OtpCode = otpCode,
        });

        Assert.IsType<BadRequestObjectResult>(result);
        await _db.Entry(user).ReloadAsync();
        Assert.True(_passwordService.Verify(user, "OldPass1!"));
    }

    [Fact]
    public async Task ForgotPasswordComplete_WithTheCode_ResetsPasswordAndEndsSessions()
    {
        var user = await SeedUser("0123456789", password: "OldPass1!");
        await SeedSettings(enableOtpForForgotPassword: true);
        var session = await _refreshTokenService.IssueAsync(user);
        var otp = await _otpService.GenerateOtp("0123456789", "User", null);

        var result = await _sut.ForgotPasswordComplete(new ForgotPasswordCompleteRequest
        {
            Identifier = "0123456789",
            NewPassword = "NewPass1!",
            OtpCode = otp,
        });

        Assert.IsType<OkObjectResult>(result);
        await _db.Entry(user).ReloadAsync();
        Assert.True(_passwordService.Verify(user, "NewPass1!"));
        Assert.Null(await _refreshTokenService.ValidateAsync(session.Token));
    }

    [Fact]
    public async Task ForgotPasswordResetDirect_OutsideDevelopment_IsRefusedEvenWhenOtpIsOff()
    {
        _env.SetupGet(e => e.EnvironmentName).Returns("Production");
        await SeedUser("0123456789");
        await SeedSettings(enableOtpForForgotPassword: false);

        var result = await _sut.ForgotPasswordResetDirect(new ForgotPasswordCompleteRequest
        {
            Identifier = "0123456789",
            NewPassword = "NewPass1!",
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    // --- Resend OTP ---

    [Fact]
    public async Task ResendForgotOtp_OtpDisabled_ReturnsBadRequest()
    {
        await SeedSettings(enableOtpForForgotPassword: false);

        var result = await _sut.ResendForgotOtp(new ResendOtpRequest
        {
            PhoneNumber = "0123456789"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task ResendForgotOtp_UserNotFound_ReturnsBadRequest()
    {
        await SeedSettings(enableOtpForForgotPassword: true);

        var result = await _sut.ResendForgotOtp(new ResendOtpRequest
        {
            PhoneNumber = "0987654999"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    // --- Helpers ---

    private async Task<ApplicationUser> SeedUser(
        string phone = "0123456789",
        string password = "SecurePass1!",
        bool isActive = true,
        string? email = null)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = "Test User",
            Email = email ?? $"seed-{phone}@test.com",
            Role = UserRole.USER,
            IsActive = isActive
        };
        user.PasswordHash = _passwordService.Hash(user, password);
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    private async Task SeedSettings(bool enableOtpForForgotPassword = false)
    {
        _db.SiteSettings.Add(new SiteSettings
        {
            EnableOtpForForgotPassword = enableOtpForForgotPassword
        });
        await _db.SaveChangesAsync();
    }
}
