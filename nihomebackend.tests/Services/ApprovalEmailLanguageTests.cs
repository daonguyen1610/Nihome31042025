using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Infrastructure;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>An approval email is written in the language its recipient reads the app in; a language ADMIN has not translated sends Vietnamese (issue #680).</summary>
public sealed class ApprovalEmailLanguageTests : IDisposable
{
    private const string Code = "contract.review-requested";
    private const string Link = "https://nihome.test/admin/contracts/1";
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly ApprovalEmailService _sut;
    private readonly int _approver, _submitter;

    public ApprovalEmailLanguageTests()
    {
        _sut = new ApprovalEmailService(_db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
            NullLogger<ApprovalEmailService>.Instance);
        _db.ApprovalEmailTemplates.Add(new ApprovalEmailTemplate
        {
            Code = Code,
            SubjectVi = "VI {{contractNumber}}",
            BodyVi = "<p>VI {{recipientName}} <a href=\"{{link}}\">Mở</a></p>",
        });
        _db.ApprovalEmailTemplateTranslations.Add(new ApprovalEmailTemplateTranslation
        {
            TemplateCode = Code,
            LanguageCode = "en",
            Subject = "EN {{contractNumber}}",
            Body = "<p>EN {{recipientName}} <a href=\"{{link}}\">Open</a></p>",
        });
        var approver = User("An", "an@nicon.vn", "en");
        var submitter = User("Bình", "binh@nicon.vn", "ja");
        _db.AddRange(approver, submitter);
        _db.SaveChanges();
        (_approver, _submitter) = (approver.Id, submitter.Id);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_translated_language_sends_its_own_text_and_an_untranslated_one_sends_Vietnamese()
    {
        await EnqueueAsync(_approver, _submitter);
        await EnqueueAsync(_submitter, _approver);

        var rows = _db.ApprovalEmails.ToList().ToDictionary(x => x.ToUserId);
        Assert.Equal("EN HD-01", rows[_approver].Subject);
        Assert.Contains("EN An", WebUtility.HtmlDecode(rows[_approver].Body));
        Assert.Equal("VI HD-01", rows[_submitter].Subject);
        Assert.Contains("VI Bình", WebUtility.HtmlDecode(rows[_submitter].Body));
    }

    [Fact]
    public async Task The_result_goes_to_the_submitter_in_the_submitters_language()
    {
        _db.ApprovalEmailTemplates.Add(new ApprovalEmailTemplate
        {
            Code = "contract.review-approved",
            SubjectVi = "VI duyệt {{contractNumber}}",
            BodyVi = "<p><a href=\"{{link}}\">Mở</a></p>",
        });
        _db.ApprovalEmailTemplateTranslations.Add(new ApprovalEmailTemplateTranslation
        {
            TemplateCode = "contract.review-approved",
            LanguageCode = "ja",
            Subject = "JA 承認 {{contractNumber}}",
            Body = "<p><a href=\"{{link}}\">開く</a></p>",
        });
        await _db.SaveChangesAsync();

        await _sut.EnqueueResultAsync("contract.review-approved", "Contract", 1, _submitter, [_approver],
            new Dictionary<string, string> { ["contractNumber"] = "HD-01" }, Link, default);
        await _db.SaveChangesAsync();

        Assert.Equal("JA 承認 HD-01", Assert.Single(_db.ApprovalEmails).Subject);
    }

    [Fact]
    public async Task A_person_who_never_chose_a_language_reads_Vietnamese()
    {
        var stranger = User("Chi", "chi@nicon.vn", "");
        _db.Users.Add(stranger);
        await _db.SaveChangesAsync();

        await EnqueueAsync(stranger.Id, _submitter);

        Assert.Equal("VI HD-01", Assert.Single(_db.ApprovalEmails).Subject);
    }

    [Theory]
    [InlineData("zh", "zh")]
    [InlineData("ja", "ja")]
    [InlineData("fr", "en")]
    [InlineData("", "en")]
    public async Task The_language_the_client_sends_is_saved_for_the_signed_in_person_only_when_supported(string sent, string saved)
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var context = Request(_approver, sent);

        await new UserLanguageMiddleware(_ => Task.CompletedTask, cache).InvokeAsync(context, _db);

        Assert.Equal(saved, _db.Users.Single(x => x.Id == _approver).EmailLanguage);
    }

    [Fact]
    public async Task A_new_language_replaces_the_saved_one_even_after_the_same_person_was_seen()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var middleware = new UserLanguageMiddleware(_ => Task.CompletedTask, cache);

        await middleware.InvokeAsync(Request(_submitter, "zh"), _db);
        await middleware.InvokeAsync(Request(_submitter, "zh"), _db);
        await middleware.InvokeAsync(Request(_submitter, "vi"), _db);

        Assert.Equal("vi", _db.Users.Single(x => x.Id == _submitter).EmailLanguage);
    }

    [Fact]
    public async Task A_request_without_a_signed_in_person_changes_nothing()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[RequestLanguage.Header] = "zh";

        await new UserLanguageMiddleware(_ => Task.CompletedTask, new MemoryCache(new MemoryCacheOptions())).InvokeAsync(context, _db);

        Assert.DoesNotContain(_db.Users, x => x.EmailLanguage == "zh");
    }

    private static DefaultHttpContext Request(int userId, string language)
    {
        var context = new DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString())], "test")),
        };
        context.Request.Headers[RequestLanguage.Header] = language;
        return context;
    }

    private Task EnqueueAsync(int approver, int submitter) => _sut.EnqueueRequestAsync(Code, "Contract", 1, approver, submitter,
        new HashSet<int>(), new Dictionary<string, string> { ["senderName"] = "X", ["contractNumber"] = "HD-01" }, Link, default)
        .ContinueWith(_ => _db.SaveChangesAsync()).Unwrap();

    private static int _phones;

    private static ApplicationUser User(string name, string email, string language) => new()
    {
        FullName = name,
        Email = email,
        PhoneNumber = $"09000{Interlocked.Increment(ref _phones):D5}",
        PasswordHash = "x",
        EmailLanguage = language,
    };
}
