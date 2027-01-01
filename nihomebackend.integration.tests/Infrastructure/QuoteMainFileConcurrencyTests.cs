using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NihomeBackend.Data;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>Needs a real transaction: the InMemory provider keeps the rows of a refused write.</summary>
public sealed class QuoteMainFileConcurrencyTests
{
    [SqlEvidenceFact]
    public async Task ReplaceMain_ConcurrentRequestsWithSameVersionKeepExactlyOneNewMain()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconQuoteMain_{Guid.NewGuid():N}",
            Pooling = false,
        }.ConnectionString;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
        try
        {
            await db.Database.EnsureCreatedAsync();
            TestDataSeeder.Seed(db);
            await using var factory = new NihomeWebApplicationFactory();
            await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connection));
            }));
            using var sales = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(sales, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var salesId = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            using var customer = await sales.PostAsJsonAsync("/api/customers", new
            {
                ownerUserId = salesId,
                type = "Individual",
                name = "Concurrent file quote customer",
                sourceCode = "marketing",
                primaryContact = new { fullName = "Contact", phone = "0922000955", isPrimary = true },
            });
            customer.EnsureSuccessStatusCode();
            var customerId = await IdOfAsync(customer);

            using var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
            {
                Content = new MultipartFormDataContent
                {
                    { new StringContent(customerId.ToString(System.Globalization.CultureInfo.InvariantCulture)), "customerId" },
                    { new ByteArrayContent("proposal"u8.ToArray()), "file", "proposal.pdf" },
                },
            };
            createRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var created = await sales.SendAsync(createRequest);
            created.EnsureSuccessStatusCode();
            using var quote = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            var id = quote.RootElement.GetProperty("id").GetInt32();
            var version = quote.RootElement.GetProperty("rowVersion").GetString();

            async Task<HttpStatusCode> ReplaceAsync(string name)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/quotes/{id}/documents")
                {
                    Content = new MultipartFormDataContent
                    {
                        { new StringContent("true"), "isMain" },
                        { new ByteArrayContent("replacement"u8.ToArray()), "file", name },
                    },
                };
                request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
                using var result = await sales.SendAsync(request);
                return result.StatusCode;
            }

            var results = await Task.WhenAll(ReplaceAsync("first.pdf"), ReplaceAsync("second.pdf"));

            results.Should().BeEquivalentTo(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict });
            var documents = await db.QuoteDocuments.AsNoTracking().Where(item => item.QuoteId == id).ToListAsync();
            documents.Should().HaveCount(2);
            documents.Should().ContainSingle(item => item.IsMain);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<int> IdOfAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("id").GetInt32();
    }
}
