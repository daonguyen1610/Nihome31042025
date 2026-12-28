using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class SiteSettingsServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly SiteSettingsService _sut;

    public SiteSettingsServiceTests()
    {
        _db = DbContextFactory.Create();
        _sut = new SiteSettingsService(_db);
    }

    public void Dispose() => _db.Dispose();

    private void SeedSettings()
    {
        _db.SiteSettings.Add(new SiteSettings
        {
            SiteName = "Nihome",
            PrimaryEmail = "nihome@nihome.vn",
            NotificationEmail = "hr@nihome.vn",
            EnableOtpForRegistration = true,
            EnableOtpForForgotPassword = true,
            NewApplicationEmailSubjectTemplate = "Old subject",
            NewApplicationEmailBodyTemplate = "<p>Old body</p>",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        _db.SaveChanges();
    }

    [Fact]
    public async Task MinimumQuotes_IsThree_WithoutASettingsRow()
    {
        Assert.Equal(3, await _sut.GetRfqMinimumQuotedVendorsAsync(default));
    }

    [Fact]
    public async Task GetAsync_ReturnsNull_WhenNoSettings()
    {
        var result = await _sut.GetAsync();
        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_ReturnsSettings_WhenExists()
    {
        SeedSettings();
        var result = await _sut.GetAsync();

        Assert.NotNull(result);
        Assert.Equal("Nihome", result!.SiteName);
        Assert.Equal("hr@nihome.vn", result.NotificationEmail);
    }

    [Fact]
    public async Task GetDisplayAsync_ReturnsTheDefaultExchangeRate_WhenUnset()
    {
        SeedSettings();

        var display = await _sut.GetDisplayAsync();

        Assert.Equal(SiteSettings.DefaultUsdVndRate, display.UsdVndRate);
    }

    [Fact]
    public async Task UpdateDisplayAsync_PersistsCurrencyAndExchangeRate()
    {
        SeedSettings();

        var updated = await _sut.UpdateDisplayAsync("Asia/Ho_Chi_Minh", "USD", 26_100m);
        var stored = await _db.SiteSettings.SingleAsync();

        Assert.Equal("USD", stored.CurrencyCode);
        Assert.Equal(26_100m, stored.UsdVndRate);
        Assert.Equal(26_100m, updated.UsdVndRate);
    }

    [Fact]
    public async Task UpdateEmailTemplatesAsync_UpdatesAllFields()
    {
        SeedSettings();

        var result = await _sut.UpdateEmailTemplatesAsync(
            "New subject: {{candidateName}}",
            "<b>{{candidateName}}</b>",
            "new-hr@nihome.vn");

        Assert.Equal("New subject: {{candidateName}}", result.NewApplicationEmailSubjectTemplate);
        Assert.Equal("<b>{{candidateName}}</b>", result.NewApplicationEmailBodyTemplate);
        Assert.Equal("new-hr@nihome.vn", result.NotificationEmail);

        // Verify persisted
        var fromDb = _db.SiteSettings.First();
        Assert.Equal("New subject: {{candidateName}}", fromDb.NewApplicationEmailSubjectTemplate);
    }

    [Fact]
    public async Task UpdateEmailTemplatesAsync_PersistsQuoteTemplateAndPreservesItForOlderRequests()
    {
        SeedSettings();

        await _sut.UpdateEmailTemplatesAsync("Application", "<p>Application</p>", "hr@example.com",
            quoteEmailSubject: "Báo giá {{quoteCode}}",
            quoteEmailBody: "<div>Hạng mục: {{quoteLines}}<strong>Tổng: {{grandTotal}}</strong></div>");
        await _sut.UpdateEmailTemplatesAsync("Updated application", "<p>Updated</p>", "hr@example.com");

        var saved = await _sut.GetAsync();
        Assert.Equal("Báo giá {{quoteCode}}", saved!.QuoteEmailSubjectTemplate);
        Assert.Equal("<div>Hạng mục: {{quoteLines}}<strong>Tổng: {{grandTotal}}</strong></div>", saved.QuoteEmailBodyTemplate);
    }

    [Theory]
    [InlineData("", "{{quoteLines}} {{grandTotal}}")]
    [InlineData("Báo giá", "Thiếu hạng mục {{grandTotal}}")]
    [InlineData("Báo giá", "Thiếu tổng {{quoteLines}}")]
    [InlineData("Báo giá {{unknown}}", "{{quoteLines}} {{grandTotal}}")]
    [InlineData("Báo giá", "{{quoteLines}} {{grandTotal}}")]
    [InlineData("Báo giá", "{{quoteLines}} {{grandTotal}} {{broken-token}}")]
    [InlineData("Báo giá", "<div onclick=\"alert(1)\">{{quoteLines}} {{grandTotal}}</div>")]
    public async Task UpdateEmailTemplatesAsync_RejectsInvalidQuoteTemplateWithoutSaving(string subject, string body)
    {
        SeedSettings();

        await Assert.ThrowsAsync<ArgumentException>(() => _sut.UpdateEmailTemplatesAsync(
            "Changed", "<p>Changed</p>", "hr@example.com",
            quoteEmailSubject: subject, quoteEmailBody: body));

        var saved = await _sut.GetAsync();
        Assert.Equal("Old subject", saved!.NewApplicationEmailSubjectTemplate);
        Assert.Null(saved.QuoteEmailSubjectTemplate);
    }

    [Fact]
    public async Task UpdateEmailTemplatesAsync_TrimsWhitespace()
    {
        SeedSettings();

        var result = await _sut.UpdateEmailTemplatesAsync(
            "  subject  ",
            "  <p>body</p>  ",
            "  email@test.com  ");

        Assert.Equal("subject", result.NewApplicationEmailSubjectTemplate);
        Assert.Equal("<p>body</p>", result.NewApplicationEmailBodyTemplate);
        Assert.Equal("email@test.com", result.NotificationEmail);
    }

    [Fact]
    public async Task UpdateEmailTemplatesAsync_AllowsNullValues()
    {
        SeedSettings();

        var result = await _sut.UpdateEmailTemplatesAsync(null, null, null);

        Assert.Null(result.NewApplicationEmailSubjectTemplate);
        Assert.Null(result.NewApplicationEmailBodyTemplate);
        Assert.Null(result.NotificationEmail);
    }

    [Fact]
    public async Task UpdateEmailTemplatesAsync_ThrowsWhenNoSettings()
    {
        // No settings seeded
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.UpdateEmailTemplatesAsync("s", "b", "e"));

        Assert.Contains("chưa được khởi tạo", ex.Message);
    }

    [Fact]
    public async Task UpdateEmailTemplatesAsync_UpdatesTimestamp()
    {
        SeedSettings();
        var before = DateTime.UtcNow;

        await _sut.UpdateEmailTemplatesAsync("s", "b", "e@e.com");

        var settings = _db.SiteSettings.First();
        Assert.True(settings.UpdatedAt >= before);
    }

    [Fact]
    public async Task UpdateOtpSettingsAsync_UpdatesOtpFlags()
    {
        SeedSettings();

        var result = await _sut.UpdateOtpSettingsAsync(
            enableOtpForRegistration: false,
            enableOtpForForgotPassword: true);

        Assert.False(result.EnableOtpForRegistration);
        Assert.True(result.EnableOtpForForgotPassword);

        var fromDb = _db.SiteSettings.First();
        Assert.False(fromDb.EnableOtpForRegistration);
        Assert.True(fromDb.EnableOtpForForgotPassword);
    }

    [Fact]
    public async Task UpdateOtpSettingsAsync_UpdatesTimestamp()
    {
        SeedSettings();
        var before = DateTime.UtcNow;

        await _sut.UpdateOtpSettingsAsync(
            enableOtpForRegistration: false,
            enableOtpForForgotPassword: false);

        var settings = _db.SiteSettings.First();
        Assert.True(settings.UpdatedAt >= before);
    }

    [Fact]
    public async Task UpdateOtpSettingsAsync_ThrowsWhenNoSettings()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.UpdateOtpSettingsAsync(
                enableOtpForRegistration: true,
                enableOtpForForgotPassword: true));

        Assert.Contains("chưa được khởi tạo", ex.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.1)]
    [InlineData(25.55)]
    public async Task UpdateQuoteMinMarginPercentAsync_RejectsAValueOutside0To100OrWithMoreThanOneDecimal(double percent)
    {
        SeedSettings();

        var ex = await Assert.ThrowsAsync<SiteSettingsValidationException>(
            () => _sut.UpdateQuoteMinMarginPercentAsync((decimal)percent, CancellationToken.None));

        Assert.Contains("Ngưỡng biên lợi nhuận", ex.Message);
    }

    [Fact]
    public async Task UpdateQuoteMinMarginPercentAsync_SavesAValueAndClearsItWithNull()
    {
        SeedSettings();

        await _sut.UpdateQuoteMinMarginPercentAsync(25m, CancellationToken.None);
        Assert.Equal(25m, await _sut.GetQuoteMinMarginPercentAsync(CancellationToken.None));

        await _sut.UpdateQuoteMinMarginPercentAsync(null, CancellationToken.None);
        Assert.Null(await _sut.GetQuoteMinMarginPercentAsync(CancellationToken.None));
    }
}
