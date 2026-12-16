using Microsoft.Extensions.Logging;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>The site emails follow the language of the person they go to; a language ADMIN has not written sends Vietnamese (issue #680, phase 2).</summary>
public sealed class SiteEmailLanguageTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IEmailService> _mail = new();

    public SiteEmailLanguageTests()
    {
        _db.ApprovalEmailTemplateTranslations.Add(new ApprovalEmailTemplateTranslation
        {
            TemplateCode = SiteEmailTemplateCodes.Otp,
            LanguageCode = "en",
            Subject = "{{siteName}} code {{otpCode}}",
            Body = "<p>Your code is {{otpCode}}, valid for {{otpExpireMinutes}} minutes.</p>",
        });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("en", "Nihome code")]
    [InlineData("zh", "[Nihome]")]
    [InlineData("vi", "[Nihome]")]
    public async Task Otp_UsesTheLanguageAdminPicked_AndFallsBackToVietnamese(string language, string subjectStart)
    {
        _db.SiteSettings.Add(new SiteSettings { DefaultEmailLanguage = language });
        await _db.SaveChangesAsync();
        var sut = new OtpService(_db, Mock.Of<ILogger<OtpService>>(), _mail.Object);

        var otp = await sut.GenerateOtp("0123456789", "User", "user@test.com");

        _mail.Verify(mail => mail.SendEmailAsync("user@test.com",
            It.Is<string>(subject => subject.StartsWith(subjectStart) && (language == "en") == subject.Contains($"code {otp}")),
            It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task PickAsync_GivesTheWrittenLanguage_AndVietnameseForEveryOtherCase()
    {
        Assert.Equal(("{{siteName}} code {{otpCode}}", "<p>Your code is {{otpCode}}, valid for {{otpExpireMinutes}} minutes.</p>"),
            await EmailTemplateTranslations.PickAsync(_db, SiteEmailTemplateCodes.Otp, "en", "V", "V"));
        Assert.Equal(("V", "V"), await EmailTemplateTranslations.PickAsync(_db, SiteEmailTemplateCodes.Otp, "ja", "V", "V"));
        Assert.Equal(("V", "V"), await EmailTemplateTranslations.PickAsync(_db, SiteEmailTemplateCodes.Otp, "vi", "V", "V"));
        Assert.Equal(("V", "V"), await EmailTemplateTranslations.PickAsync(_db, SiteEmailTemplateCodes.Quote, "en", "V", "V"));
        Assert.Equal(("V", "V"), await EmailTemplateTranslations.PickAsync(_db, SiteEmailTemplateCodes.Otp, "fr", "V", "V"));
    }

    [Theory]
    [InlineData("site.otp", "Code {{unknown}}", false)]
    [InlineData("site.otp", "Line one\nline two", false)]
    [InlineData("site.otp", "<p>No code here</p>", true)]
    [InlineData("site.quote", "<p>No lines or total</p>", true)]
    [InlineData("site.contract-renewal", "<p>No contract number</p>", true)]
    [InlineData("site.contract-end", "<p>{{contractNumber}} {{endDate}} {{secret}}</p>", true)]
    public void EachSiteTemplateKeepsTheRulesOfItsVietnameseText(string code, string text, bool body) =>
        Assert.Throws<ArgumentException>(() => SiteEmailTemplateRules.Validate(code, text, body));

    [Fact]
    public void AValidTranslationPassesItsOwnRules()
    {
        Assert.Equal("Code {{otpCode}}", SiteEmailTemplateRules.Validate(SiteEmailTemplateCodes.Otp, " Code {{otpCode}} ", body: false));
        Assert.Equal("<p>{{contractNumber}} ends {{endDate}}</p>",
            SiteEmailTemplateRules.Validate(SiteEmailTemplateCodes.ContractEnd, "<p>{{contractNumber}} ends {{endDate}}</p>", body: true));
    }
}
