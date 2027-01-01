using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public class CrmMultiUserConcurrencyTests : IntegrationTestBase
{
    public CrmMultiUserConcurrencyTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Lead_TwoActorsUpdatingSameVersion_OneWinsWithoutLostUpdate()
    {
        var (manager, admin) = await CreateActorClientsAsync();
        using var created = await manager.PostAsJsonAsync("/api/leads", new
        {
            ownerUserId = UserIdOf(manager),
            name = "Concurrent lead",
            phone = "0901" + Random.Shared.Next(100000, 999999),
            sourceCode = "marketing",
        });
        created.EnsureSuccessStatusCode();
        var original = await ReadJsonAsync(created);
        var id = original.GetProperty("id").GetInt32();
        var rowVersion = GetRequiredString(original, "rowVersion");
        var ownerUserId = original.GetProperty("ownerUserId").GetInt32();

        var results = await SendCompetingPutsAsync(
            manager,
            admin,
            $"/api/leads/{id}",
            new
            {
                rowVersion,
                name = "Lead manager winner",
                phone = "0901000001",
                sourceCode = "marketing",
                status = "Contacted",
                ownerUserId,
            },
            new
            {
                name = "Lead admin winner",
                phone = "0901000002",
                sourceCode = "marketing",
                status = "Interested",
                ownerUserId,
            },
            rowVersion);

        await AssertSingleWinnerAsync(results, "name", manager, $"/api/leads/{id}", rowVersion);
    }

    [Fact]
    public async Task Customer_TwoActorsUpdatingSameVersion_OneWinsWithoutLostUpdate()
    {
        var (manager, admin) = await CreateActorClientsAsync();
        var original = await CreateCustomerAsync(manager);
        var id = original.GetProperty("id").GetInt32();
        var rowVersion = GetRequiredString(original, "rowVersion");

        var results = await SendCompetingPutsAsync(
            manager,
            admin,
            $"/api/customers/{id}",
            new
            {
                rowVersion,
                type = "Individual",
                name = "Customer manager winner",
                sourceCode = "marketing",
                relationshipStatus = "InProgress",
            },
            new
            {
                type = "Individual",
                name = "Customer admin winner",
                sourceCode = "marketing",
                relationshipStatus = "Signed",
            },
            rowVersion);

        await AssertSingleWinnerAsync(results, "name", manager, $"/api/customers/{id}", rowVersion);
    }

    [Fact]
    public async Task Customer_TwoActorsAssigningLegalRepresentative_PreservesSingleRepresentative()
    {
        var (manager, admin) = await CreateActorClientsAsync();
        using var created = await manager.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(manager),
            type = "Company",
            name = "Concurrent company " + Guid.NewGuid().ToString("N")[..6],
            taxId = "TAX-" + Guid.NewGuid().ToString("N")[..8],
            address = "1 Nguyen Trai",
            representativeName = "Original Representative",
            sourceCode = "marketing",
            primaryContact = new { fullName = "Original Representative", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var customerId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var responses = await Task.WhenAll(
            manager.PostAsJsonAsync($"/api/customers/{customerId}/contacts", new
            {
                fullName = "Manager Representative",
                phone = "0901000001",
                isLegalRepresentative = true,
            }),
            admin.PostAsJsonAsync($"/api/customers/{customerId}/contacts", new
            {
                fullName = "Admin Representative",
                phone = "0901000002",
                isLegalRepresentative = true,
            }));

        responses.Should().OnlyContain(response =>
            response.StatusCode == HttpStatusCode.OK ||
            response.StatusCode == HttpStatusCode.Conflict);
        responses.Should().Contain(response => response.StatusCode == HttpStatusCode.OK);
        using var currentResponse = await manager.GetAsync($"/api/customers/{customerId}");
        currentResponse.EnsureSuccessStatusCode();
        var current = await ReadJsonAsync(currentResponse);
        var representative = current.GetProperty("contacts").EnumerateArray()
            .Single(item => item.GetProperty("isLegalRepresentative").GetBoolean());
        representative.GetProperty("fullName").GetString().Should().BeOneOf(
            "Manager Representative", "Admin Representative");
        current.GetProperty("representativeName").GetString().Should().Be(
            representative.GetProperty("fullName").GetString());
        foreach (var response in responses) response.Dispose();
    }

    [Fact]
    public async Task Opportunity_TwoActorsUpdatingSameVersion_OneWinsWithoutLostUpdate()
    {
        var (manager, admin) = await CreateActorClientsAsync();
        var customer = await CreateCustomerAsync(manager);
        var customerId = customer.GetProperty("id").GetInt32();
        using var created = await manager.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(manager),
            name = "Concurrent opportunity",
            customerId,
            estimatedValue = 100_000_000m,
            winProbability = 20,
        });
        created.EnsureSuccessStatusCode();
        var original = await ReadJsonAsync(created);
        var id = original.GetProperty("id").GetInt32();
        var rowVersion = GetRequiredString(original, "rowVersion");

        var results = await SendCompetingPutsAsync(
            manager,
            admin,
            $"/api/opportunities/{id}",
            new
            {
                rowVersion,
                name = "Opportunity manager winner",
                customerId,
                estimatedValue = 200_000_000m,
                winProbability = 40,
            },
            new
            {
                name = "Opportunity admin winner",
                customerId,
                estimatedValue = 300_000_000m,
                winProbability = 60,
            },
            rowVersion);

        await AssertSingleWinnerAsync(results, "name", manager, $"/api/opportunities/{id}", rowVersion);
    }

    [Fact]
    public async Task Quote_TwoActorsUpdatingSameVersion_OneWinsWithoutLostUpdate()
    {
        var (manager, admin) = await CreateActorClientsAsync();
        var customer = await CreateCustomerAsync(manager);
        var customerId = customer.GetProperty("id").GetInt32();
        using var opportunityResponse = await manager.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(manager),
            name = "Quote concurrency opportunity",
            customerId,
            estimatedValue = 500_000_000m,
            winProbability = 40,
        });
        opportunityResponse.EnsureSuccessStatusCode();
        var opportunityId = (await ReadJsonAsync(opportunityResponse)).GetProperty("id").GetInt32();
        await PassGate1Async(opportunityId);
        var boqId = await SeedApprovedProjectBoqAsync(opportunityId, ("LOT", "Concurrency item", "lot", 1m, 500_000_000m));
        using var created = await manager.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "Boq",
            projectBoqRevisionId = boqId,
            discountPercent = 0m,
            vatPercent = 8m,
        });
        created.EnsureSuccessStatusCode();
        var original = await ReadJsonAsync(created);
        var id = original.GetProperty("id").GetInt32();
        var rowVersion = GetRequiredString(original, "rowVersion");

        var results = await SendCompetingPutsAsync(
            manager,
            admin,
            $"/api/quotes/{id}",
            new
            {
                rowVersion,
                projectBoqRevisionId = boqId,
                discountPercent = 0m,
                vatPercent = 8m,
                note = "Quote manager winner",
            },
            new
            {
                projectBoqRevisionId = boqId,
                discountPercent = 0m,
                vatPercent = 8m,
                note = "Quote admin winner",
            },
            rowVersion);

        await AssertSingleWinnerAsync(results, "note", manager, $"/api/quotes/{id}", rowVersion);
    }

    [Fact]
    public async Task Contract_TwoActorsUpdatingSameVersion_OneWinsWithoutLostUpdate()
    {
        var (manager, admin) = await CreateActorClientsAsync();
        var customer = await CreateCustomerAsync(manager);
        var customerId = customer.GetProperty("id").GetInt32();
        using var projectResponse = await manager.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(manager),
            name = $"Concurrent contract project {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var operationalProjectId = (await ReadJsonAsync(projectResponse)).GetProperty("id").GetInt32();
        var quoteId = await WithDbAsync(async db =>
        {
            var opportunity = new Opportunity
            {
                Name = $"Concurrent contract opportunity {Guid.NewGuid():N}",
                CustomerId = customerId,
                OperationalProjectId = operationalProjectId,
                Stage = OpportunityStage.Proposal,
            };
            var quote = new Quote
            {
                Code = $"QT-CONCURRENT-{Guid.NewGuid():N}",
                Opportunity = opportunity,
                Customer = opportunity.Customer,
                CustomerId = opportunity.CustomerId,
                OperationalProjectId = operationalProjectId,
                Status = QuoteStatus.Approved,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return quote.Id;
        });
        using var created = await manager.PostAsJsonAsync("/api/contracts", new
        {
            customerId,
            operationalProjectId,
            quoteId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000m,
        });
        created.EnsureSuccessStatusCode();
        var original = await ReadJsonAsync(created);
        var id = original.GetProperty("id").GetInt32();
        var contractNumber = GetRequiredString(original, "contractNumber");
        var rowVersion = GetRequiredString(original, "rowVersion");

        var results = await SendCompetingPutsAsync(
            manager,
            admin,
            $"/api/contracts/{id}",
            new
            {
                rowVersion,
                contractNumber,
                customerId,
                operationalProjectId,
                quoteId,
                direction = "Upstream",
                type = "DesignAndBuild",
                status = "Draft",
                value = 200_000_000m,
                scopeOfWork = "Contract manager winner",
            },
            new
            {
                contractNumber,
                customerId,
                operationalProjectId,
                quoteId,
                direction = "Upstream",
                type = "DesignAndBuild",
                status = "Draft",
                value = 300_000_000m,
                scopeOfWork = "Contract admin winner",
            },
            rowVersion);

        await AssertSingleWinnerAsync(results, "scopeOfWork", manager, $"/api/contracts/{id}", rowVersion);
    }

    private async Task<(HttpClient Manager, HttpClient Admin)> CreateActorClientsAsync()
    {
        var manager = Factory.CreateClient();
        var admin = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(manager, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        await AuthTestHelper.AuthenticateAsync(admin, AuthTestHelper.LoginAsAdminAsync);
        return (manager, admin);
    }

    private static async Task<JsonElement> CreateCustomerAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(client),
            type = "Individual",
            name = "Concurrent customer " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Contact",
                phone = "0911" + Random.Shared.Next(100000, 999999),
                isPrimary = true,
            },
        });
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }

    private static async Task<CompetingResults> SendCompetingPutsAsync(
        HttpClient manager,
        HttpClient admin,
        string url,
        object managerPayload,
        object adminPayload,
        string rowVersion)
    {
        using var managerRequest = new HttpRequestMessage(HttpMethod.Put, url)
        {
            Content = JsonContent.Create(managerPayload),
        };
        using var adminRequest = new HttpRequestMessage(HttpMethod.Put, url)
        {
            Content = JsonContent.Create(adminPayload),
        };
        adminRequest.Headers.TryAddWithoutValidation("If-Match", $"\"{rowVersion}\"");

        var responses = await Task.WhenAll(
            manager.SendAsync(managerRequest),
            admin.SendAsync(adminRequest));
        var bodies = await Task.WhenAll(responses.Select(ReadJsonAsync));
        return new CompetingResults(responses, bodies);
    }

    private static async Task AssertSingleWinnerAsync(
        CompetingResults results,
        string valueProperty,
        HttpClient reader,
        string detailUrl,
        string staleRowVersion)
    {
        results.Responses.Count(response => response.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Responses.Count(response => response.StatusCode == HttpStatusCode.Conflict).Should().Be(1);

        var winnerIndex = Array.FindIndex(results.Responses, response => response.StatusCode == HttpStatusCode.OK);
        var conflictIndex = Array.FindIndex(results.Responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var winnerValue = GetRequiredString(results.Bodies[winnerIndex], valueProperty);
        var winnerRowVersion = GetRequiredString(results.Bodies[winnerIndex], "rowVersion");
        winnerRowVersion.Should().NotBe(staleRowVersion);
        results.Responses[winnerIndex].Headers.ETag?.Tag.Should().Be($"\"{winnerRowVersion}\"");
        results.Bodies[conflictIndex].GetProperty("code").GetString().Should().Be("crm_concurrency_conflict");

        using var currentResponse = await reader.GetAsync(detailUrl);
        currentResponse.EnsureSuccessStatusCode();
        var current = await ReadJsonAsync(currentResponse);
        GetRequiredString(current, valueProperty).Should().Be(winnerValue);
        var currentRowVersion = GetRequiredString(current, "rowVersion");
        currentRowVersion.Should().Be(winnerRowVersion);
        currentResponse.Headers.ETag?.Tag.Should().Be($"\"{currentRowVersion}\"");

        foreach (var response in results.Responses)
        {
            response.Dispose();
        }
    }

    private static string GetRequiredString(JsonElement element, string propertyName) =>
        element.GetProperty(propertyName).GetString().Should().NotBeNullOrWhiteSpace().And.Subject!;

    private sealed record CompetingResults(HttpResponseMessage[] Responses, JsonElement[] Bodies);
}
