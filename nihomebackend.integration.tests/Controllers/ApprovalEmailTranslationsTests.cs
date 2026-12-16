using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>ADMIN writes the English, Chinese and Japanese text of an approval email, and the app saves each person's language (issue #680).</summary>
public sealed class ApprovalEmailTranslationsTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Code = "contract.review-requested";
    private const string Path = "/api/approval-emails/templates/" + Code;
    private const string ValidBody = "<p>Dear {{recipientName}}, <a href=\"{{link}}\">open {{contractNumber}}</a></p>";

    [Fact]
    public async Task AdminSavesAndRemovesTranslations_EachIsValidatedLikeTheVietnameseText()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var template = await TemplateAsync();

        var saved = await PutAsync(template, new
        {
            en = new { subject = "Contract {{contractNumber}} needs review", body = ValidBody },
            zh = new { subject = "", body = "" },
        });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var translations = (await ReadJsonAsync(saved)).GetProperty("translations");
        translations.GetProperty("en").GetProperty("subject").GetString().Should().Be("Contract {{contractNumber}} needs review");
        translations.TryGetProperty("zh", out _).Should().BeFalse();
        (await TemplateAsync()).GetProperty("translations").TryGetProperty("en", out _).Should().BeTrue();

        var removed = await PutAsync(await TemplateAsync(), new { en = new { subject = "", body = "" } });
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(removed)).GetProperty("translations").TryGetProperty("en", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("ja", "Review {{unknown}}", ValidBody, "translations.ja.subject")]
    [InlineData("ja", "Review", "<p>No link {{recipientName}}</p>", "translations.ja.body")]
    [InlineData("zh", "Review", "", "translations.zh.body")]
    [InlineData("fr", "Review", ValidBody, "translations.fr")]
    public async Task ABadTranslation_IsRefusedNamingItsFieldAndStoresNothing(string language, string subject, string body, string field)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var template = await TemplateAsync();

        var response = await PutAsync(template, new Dictionary<string, object> { [language] = new { subject, body } });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await ReadJsonAsync(response);
        error.GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_TEMPLATE_INVALID");
        error.GetProperty("field").GetString().Should().Be(field);
        (await TemplateAsync()).GetProperty("translations").EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public async Task OnlyAHolderOfTheManagePermissionSavesTranslations()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var template = await TemplateAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));

        var response = await PutAsync(template, new { en = new { subject = "Review", body = ValidBody } });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("en", "en")]
    [InlineData("zh", "zh")]
    [InlineData("fr", "vi")]
    public async Task TheLanguageTheClientSendsIsSavedForTheSignedInPerson(string sent, string saved)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var pmPhone = TestDataSeeder.BusinessRolePhonesByCode["PM"];
        await WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(x => x.PhoneNumber == pmPhone)).EmailLanguage = "vi";
            await db.SaveChangesAsync();
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/approval-emails/enabled");
        request.Headers.Add(RequestLanguage.Header, sent);

        (await Client.SendAsync(request)).EnsureSuccessStatusCode();

        (await WithDbAsync(db => db.Users.Where(x => x.PhoneNumber == pmPhone).Select(x => x.EmailLanguage).SingleAsync())).Should().Be(saved);
    }

    private async Task<JsonElement> TemplateAsync() =>
        (await ReadJsonAsync(await Client.GetAsync("/api/approval-emails/templates"))).EnumerateArray()
        .Single(x => x.GetProperty("code").GetString() == Code);

    private Task<HttpResponseMessage> PutAsync(JsonElement template, object translations) => Client.PutAsJsonAsync(Path, new
    {
        enabled = template.GetProperty("enabled").GetBoolean(),
        subject = template.GetProperty("subject").GetString(),
        body = template.GetProperty("body").GetString(),
        rowVersion = template.GetProperty("rowVersion").GetString(),
        translations,
    });
}
