using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>ADMIN writes the foreign texts of the site emails, and Sales picks the language of a customer contact (issue #680, phase 2).</summary>
public sealed class SiteEmailLanguageTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Path = "/api/email-template-translations";

    [Fact]
    public async Task AdminSavesAndRemovesTheTextOfEachSiteEmail()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var saved = await Client.PutAsJsonAsync($"{Path}/{SiteEmailTemplateCodes.ContractEnd}", new
        {
            translations = new Dictionary<string, object>
            {
                ["en"] = new { subject = "Contract {{contractNumber}} ends", body = "<p>{{customerName}}: {{contractNumber}} ends on {{endDate}}</p>" },
                ["zh"] = new { subject = "", body = "" },
            },
        });

        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var end = (await ReadJsonAsync(saved)).GetProperty(SiteEmailTemplateCodes.ContractEnd);
        end.GetProperty("en").GetProperty("subject").GetString().Should().Be("Contract {{contractNumber}} ends");
        end.TryGetProperty("zh", out _).Should().BeFalse();

        var removed = await Client.PutAsJsonAsync($"{Path}/{SiteEmailTemplateCodes.ContractEnd}", new
        {
            translations = new Dictionary<string, object> { ["en"] = new { subject = "", body = "" } },
        });
        (await ReadJsonAsync(removed)).GetProperty(SiteEmailTemplateCodes.ContractEnd).EnumerateObject().Should().BeEmpty();
    }

    [Theory]
    [InlineData("site.otp", "ja", "Code {{unknown}}", "<p>{{otpCode}}</p>", "translations.ja.subject")]
    [InlineData("site.otp", "ja", "Code", "<p>no code</p>", "translations.ja.body")]
    [InlineData("site.quote", "en", "Quote {{quoteCode}}", "<p>no lines</p>", "translations.en.body")]
    [InlineData("site.contract-renewal", "zh", "续约", "<p>{{contractNumber}}</p>", "translations.zh.body")]
    [InlineData("site.otp", "fr", "Code", "<p>{{otpCode}}</p>", "translations.fr")]
    public async Task ABadTranslationIsRefusedNamingItsFieldAndStoresNothing(string code, string language, string subject, string body, string field)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var response = await Client.PutAsJsonAsync($"{Path}/{code}", new
        {
            translations = new Dictionary<string, object> { [language] = new { subject, body } },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("field").GetString().Should().Be(field);
        (await WithDbAsync(db => db.ApprovalEmailTemplateTranslations.CountAsync(t => t.TemplateCode == code))).Should().Be(0);
    }

    [Fact]
    public async Task UnknownCodeAndMissingPermissionAreRefused()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        (await Client.PutAsJsonAsync($"{Path}/site.nothing", new { translations = new Dictionary<string, object>() }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        (await Client.PutAsJsonAsync($"{Path}/{SiteEmailTemplateCodes.Otp}", new { translations = new Dictionary<string, object>() }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync(Path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ACustomerContactKeepsItsEmailLanguage_DefaultsToVietnamese_AndRefusesAnUnknownOne()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Ms. Language " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Ms. Language", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var customer = await ReadJsonAsync(created);
        var id = customer.GetProperty("id").GetInt32();
        customer.GetProperty("contacts")[0].GetProperty("emailLanguage").GetString().Should().Be("vi");
        var contactId = customer.GetProperty("contacts")[0].GetProperty("id").GetInt32();

        var english = await Client.PostAsJsonAsync($"/api/customers/{id}/contacts", new
        {
            id = contactId,
            fullName = "Ms. Language",
            phone = "0911" + Random.Shared.Next(100000, 999999),
            emailLanguage = "en",
        });
        english.IsSuccessStatusCode.Should().BeTrue(await english.Content.ReadAsStringAsync());
        (await ReadJsonAsync(english)).GetProperty("emailLanguage").GetString().Should().Be("en");

        var kept = await Client.PostAsJsonAsync($"/api/customers/{id}/contacts", new
        {
            id = contactId,
            fullName = "Ms. Language Renamed",
            phone = "0911" + Random.Shared.Next(100000, 999999),
        });
        (await ReadJsonAsync(kept)).GetProperty("emailLanguage").GetString().Should().Be("en");

        var unknown = await Client.PostAsJsonAsync($"/api/customers/{id}/contacts", new
        {
            id = contactId,
            fullName = "Ms. Language",
            phone = "0911" + Random.Shared.Next(100000, 999999),
            emailLanguage = "fr",
        });
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.CustomerContacts.Where(c => c.Id == contactId).Select(c => c.EmailLanguage).SingleAsync()))
            .Should().Be("en");
    }

    [Fact]
    public async Task AContactFormKeepsThePageLanguage()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/contacts")
        {
            Content = JsonContent.Create(new { name = "Mary Tran", email = "mary@example.test", subject = "Factory design", message = "Please call me" }),
        };
        request.Headers.Add(RequestLanguage.Header, "ja");

        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.ContactMessages.Where(m => m.Email == "mary@example.test").OrderByDescending(m => m.Id)
            .Select(m => m.Language).FirstAsync())).Should().Be("ja");
    }
}
