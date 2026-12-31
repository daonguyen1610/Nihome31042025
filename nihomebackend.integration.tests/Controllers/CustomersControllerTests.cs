using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>CustomersController</c> (NIH-78): RBAC scoping,
/// duplicate detection with override, contact primary-flag invariant,
/// activity timeline, and delete guard.
/// </summary>
public class CustomersControllerTests : IntegrationTestBase
{
    public CustomersControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task DirectQuoteGroupsCustomerAndBlocksArchiveUntilExpired()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var name = UniqueSlug("Direct quote customer");
        var (customerId, quoteId) = await WithDbAsync(async db =>
        {
            var owner = UserIdOf(Client);
            var customer = new Customer { Name = name, Type = CustomerType.Company, OwnerUserId = owner };
            var quote = new Quote
            {
                Code = UniqueSlug("QT-DIRECT"),
                Customer = customer,
                OwnerUserId = owner,
                Method = QuoteMethod.File,
                Status = QuoteStatus.Approved,
                ValidUntil = DateTime.UtcNow.AddDays(2),
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return (customer.Id, quote.Id);
        });
        var list = await ReadJsonAsync(await Client.GetAsync($"/api/customers?search={Uri.EscapeDataString(name)}&group=Quoted"));
        list.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetInt32() == customerId);
        Task<HttpResponseMessage> ArchiveAsync() => Client.PostAsJsonAsync($"/api/customers/{customerId}/archive",
            new { reason = "Customer no longer active" });
        (await ArchiveAsync()).StatusCode.Should().Be(HttpStatusCode.Conflict);

        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(item => item.Id == quoteId);
            quote.ValidUntil = DateTime.UtcNow.AddDays(-2);
            await db.SaveChangesAsync();
        });
        (await ArchiveAsync()).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(item => item.Id == quoteId);
            quote.ArchivedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{customerId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "customer.quotes" &&
            item.GetProperty("action").GetString() == "Block");
    }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/customers")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsRoleWithoutPerm_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync("/api/customers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_Individual_AsSale_PersistsWithPrimaryContact()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var payload = new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Ms. Nga " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Ms. Nga",
                phone = "0911" + Random.Shared.Next(100000, 999999),
                isPrimary = true,
            },
        };

        var res = await Client.PostAsJsonAsync("/api/customers", payload);
        res.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await ReadJsonAsync(res);
        body.GetProperty("type").GetString().Should().Be("Individual");
        body.GetProperty("relationshipStatus").GetString().Should().Be("Prospect");
        body.GetProperty("contacts").GetArrayLength().Should().Be(1);
        body.GetProperty("contacts")[0].GetProperty("isPrimary").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Create_SameIdempotencyKeyAndPayload_ReplaysOriginalResponse()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var key = $"customer-{Guid.NewGuid():N}";
        var payload = new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Idempotent " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Contact", phone = "0911" + Random.Shared.Next(100000, 999999) },
        };

        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = JsonContent.Create(payload),
        };
        firstRequest.Headers.Add("Idempotency-Key", key);
        using var first = await Client.SendAsync(firstRequest);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        first.Headers.ETag.Should().NotBeNull();
        var firstId = (await ReadJsonAsync(first)).GetProperty("id").GetInt32();

        using var replayRequest = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = JsonContent.Create(payload),
        };
        replayRequest.Headers.Add("Idempotency-Key", key);
        using var replay = await Client.SendAsync(replayRequest);

        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle("true");
        replay.Headers.ETag.Should().Be(first.Headers.ETag);
        (await ReadJsonAsync(replay)).GetProperty("id").GetInt32().Should().Be(firstId);
    }

    [Fact]
    public async Task Create_SameIdempotencyKeyWithDifferentPayload_ReturnsConflict()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var key = $"customer-{Guid.NewGuid():N}";

        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = JsonContent.Create(new
            {
                ownerUserId = UserIdOf(Client),
                type = "Individual",
                name = "First payload",
                sourceCode = "marketing",
                primaryContact = new { fullName = "Contact", phone = "0911" + Random.Shared.Next(100000, 999999) },
            }),
        };
        firstRequest.Headers.Add("Idempotency-Key", key);
        (await Client.SendAsync(firstRequest)).EnsureSuccessStatusCode();

        using var secondRequest = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = JsonContent.Create(new
            {
                ownerUserId = UserIdOf(Client),
                type = "Individual",
                name = "Different payload",
                sourceCode = "marketing",
                primaryContact = new { fullName = "Contact", phone = "0900" + Random.Shared.Next(100000, 999999) },
            }),
        };
        secondRequest.Headers.Add("Idempotency-Key", key);
        using var second = await Client.SendAsync(secondRequest);

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_SameIdempotencyKeyAndPayloadFromDifferentActor_ReturnsConflict()
    {
        var key = $"customer-{Guid.NewGuid():N}";
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var payload = new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Actor bound " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Contact", phone = "0911" + Random.Shared.Next(100000, 999999) },
        };

        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = JsonContent.Create(payload),
        };
        firstRequest.Headers.Add("Idempotency-Key", key);
        (await Client.SendAsync(firstRequest)).EnsureSuccessStatusCode();

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        using var secondRequest = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = JsonContent.Create(payload),
        };
        secondRequest.Headers.Add("Idempotency-Key", key);
        using var second = await Client.SendAsync(secondRequest);

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_CompanyWithoutTaxId_IsSavedForCompletionLater()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var res = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Company",
            name = "ACME " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "CEO", phone = "0900" + Random.Shared.Next(100000, 999999) },
        });

        // NC-01: tax id, address and representative can be added later; signing a contract still needs them.
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(res)).GetProperty("taxId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    // NICON feedback row 23: optional company details and a care date that is never in the future.
    [Fact]
    public async Task CompanyDetailsAndCareDate_AreValidatedOverHttp()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        object Company(int birthYear) => new
        {
            ownerUserId = UserIdOf(Client),
            type = "Company",
            name = "Thực phẩm Thái Bình " + Guid.NewGuid().ToString("N")[..6],
            englishName = "Thai Binh Foods",
            representativeBirthYear = birthYear,
            sourceCode = "marketing",
            primaryContact = new { fullName = "Chị Lan", phone = "0900" + Random.Shared.Next(100000, 999999) },
        };

        var badYear = await Client.PostAsJsonAsync("/api/customers", Company(1850));
        badYear.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await badYear.Content.ReadAsStringAsync()).Should().Contain("Năm sinh người đại diện");

        var created = await Client.PostAsJsonAsync("/api/customers", Company(1975));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var customer = await ReadJsonAsync(created);
        customer.GetProperty("representativeBirthYear").GetInt32().Should().Be(1975);
        var id = customer.GetProperty("id").GetInt32();

        var past = DateTime.UtcNow.AddDays(-5).ToString("yyyy-MM-dd");
        var backdated = await Client.PostAsJsonAsync($"/api/customers/{id}/activities",
            new { type = "Call", content = "Gọi chị Lan", occurredOn = past });
        backdated.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(backdated)).GetProperty("occurredOn").GetString().Should().Be(past);

        var future = await Client.PostAsJsonAsync($"/api/customers/{id}/activities",
            new { type = "Call", content = "Sẽ gọi", occurredOn = DateTime.UtcNow.AddDays(5).ToString("yyyy-MM-dd") });
        future.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await future.Content.ReadAsStringAsync()).Should().Contain("Ngày chăm sóc");
    }

    [Fact]
    public async Task Create_DuplicateTaxId_Returns409WithoutReason()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        var taxId = "TAX-" + Guid.NewGuid().ToString("N")[..6];
        var basePayload = new
        {
            ownerUserId = UserIdOf(Client),
            type = "Company",
            name = "ACME",
            taxId,
            address = "1 Nguyễn Trãi",
            representativeName = "CEO",
            sourceCode = "marketing",
            primaryContact = new { fullName = "CEO", phone = "0911" + Random.Shared.Next(100000, 999999) },
        };

        var first = await Client.PostAsJsonAsync("/api/customers", basePayload);
        first.EnsureSuccessStatusCode();

        var second = await Client.PostAsJsonAsync("/api/customers", basePayload with { name = "ACME clone" });
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var body = await ReadJsonAsync(second);
        body.GetProperty("field").GetString().Should().Be("TaxId");
        body.GetProperty("value").GetString().Should().Be(taxId);
    }

    [Fact]
    public async Task Create_DuplicateTaxId_AllowedWithOverrideReason()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        var taxId = "TAX-" + Guid.NewGuid().ToString("N")[..6];
        var basePayload = new
        {
            ownerUserId = UserIdOf(Client),
            type = "Company",
            name = "ACME",
            taxId,
            address = "1 Nguyễn Trãi",
            representativeName = "CEO",
            sourceCode = "marketing",
            primaryContact = new { fullName = "CEO", phone = "0911" + Random.Shared.Next(100000, 999999) },
        };

        (await Client.PostAsJsonAsync("/api/customers", basePayload)).EnsureSuccessStatusCode();

        var second = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Company",
            name = "ACME sister",
            taxId,
            address = "1 Nguyễn Trãi",
            representativeName = "CEO",
            sourceCode = "marketing",
            primaryContact = new { fullName = "CEO 2", phone = "0911" + Random.Shared.Next(100000, 999999) },
            duplicateOverrideReason = "Cùng tập đoàn, khác pháp nhân",
        });

        second.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task List_AsSale_HidesOtherOwnersCustomer()
    {
        // Sales Manager creates a customer, Sale role should not see it.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Manager owned " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "N", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var list = await Client.GetAsync("/api/customers?pageSize=100");
        list.EnsureSuccessStatusCode();
        var ids = (await ReadJsonAsync(list)).GetProperty("items").EnumerateArray()
            .Select(e => e.GetProperty("id").GetInt32()).ToList();
        ids.Should().NotContain(id);

        (await Client.GetAsync($"/api/customers/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_ClassifiesCustomersBeforePagingAndKeepsLegacyFilters()
    {
        using var admin = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(admin, AuthTestHelper.LoginAsAdminAsync);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var sellerId = UserIdOf(Client);
        var adminId = UserIdOf(admin);
        var prefix = UniqueSlug("customer-group");
        var now = DateTime.UtcNow;

        var signedContractId = await WithDbAsync(async db =>
        {
            Customer AddCustomer(string suffix, int ownerId, bool archived = false)
            {
                var customer = new Customer
                {
                    Name = $"{prefix}-{suffix}",
                    Type = CustomerType.Individual,
                    OwnerUserId = ownerId,
                    ArchivedAt = archived ? now : null,
                };
                db.Customers.Add(customer);
                return customer;
            }

            Contract AddContract(Customer customer, ContractStatus status, ContractDirection direction = ContractDirection.Upstream)
            {
                var contract = new Contract
                {
                    ContractNumber = UniqueSlug("group-contract"),
                    Customer = customer,
                    OwnerUserId = adminId,
                    Status = status,
                    Direction = direction,
                };
                db.Contracts.Add(contract);
                return contract;
            }

            void AddCompletedProject(Customer customer) => db.OperationalProjects.Add(new OperationalProject
            {
                Code = UniqueSlug("group-project"),
                Name = "Completed project",
                Customer = customer,
                Status = OperationalProjectStatus.Completed,
            });

            Opportunity AddOpportunity(Customer customer, bool archived = false)
            {
                var opportunity = new Opportunity
                {
                    Customer = customer,
                    Name = "Lost opportunity",
                    OwnerUserId = adminId,
                    Stage = OpportunityStage.Lost,
                    ArchivedAt = archived ? now : null,
                };
                db.Opportunities.Add(opportunity);
                return opportunity;
            }

            void AddQuote(Opportunity opportunity, QuoteStatus status, bool archived = false) =>
                db.Quotes.Add(new Quote
                {
                    Code = UniqueSlug("group-quote"),
                    Opportunity = opportunity,
                    Customer = opportunity.Customer,
                    CustomerId = opportunity.CustomerId,
                    Status = status,
                    ArchivedAt = archived ? now : null,
                });

            var running = AddCustomer("running", sellerId);
            running.CreatedAt = now.AddDays(-1);
            running.RelationshipStatus = CustomerRelationshipStatus.Suspended;
            AddCompletedProject(running);
            var runningContract = AddContract(running, ContractStatus.OnHold);

            var completed = AddCustomer("completed", sellerId);
            AddCompletedProject(completed);
            AddContract(completed, ContractStatus.Settled);

            var closed = AddCustomer("closed", sellerId);
            AddContract(closed, ContractStatus.Liquidated);
            AddQuote(AddOpportunity(closed), QuoteStatus.Approved);

            foreach (var status in new[]
            {
                QuoteStatus.Approved, QuoteStatus.SentToCustomer, QuoteStatus.CustomerApproved,
                QuoteStatus.Rejected, QuoteStatus.Expired,
            })
            {
                AddQuote(AddOpportunity(AddCustomer(status.ToString(), sellerId)), status);
            }

            var lost = AddOpportunity(AddCustomer("lost", sellerId));
            AddQuote(lost, QuoteStatus.Draft);
            AddQuote(lost, QuoteStatus.PendingApproval);
            AddQuote(lost, QuoteStatus.Cancelled);
            AddQuote(lost, QuoteStatus.Approved, archived: true);

            var none = AddCustomer("none", sellerId);
            AddOpportunity(none, archived: true);
            AddContract(none, ContractStatus.Approved);
            AddContract(none, ContractStatus.Cancelled);
            AddContract(none, ContractStatus.InProgress, ContractDirection.Downstream);
            AddCustomer("other-owner", adminId);
            AddCustomer("archived", sellerId, archived: true);

            await db.SaveChangesAsync();
            return runningContract.Id;
        });

        var url = $"/api/customers?search={prefix}";
        var list = await ReadJsonAsync(await Client.GetAsync(url));
        list.GetProperty("total").GetInt32().Should().Be(10);
        var groups = list.GetProperty("items").EnumerateArray().ToDictionary(
            row => row.GetProperty("name").GetString()![(prefix.Length + 1)..],
            row => row.GetProperty("group").GetString());
        groups.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["running"] = "Signed",
            ["completed"] = "ProjectCompleted",
            ["closed"] = "Signed",
            ["Approved"] = "Quoted",
            ["SentToCustomer"] = "Quoted",
            ["CustomerApproved"] = "Quoted",
            ["Rejected"] = "Quoted",
            ["Expired"] = "Quoted",
            ["lost"] = "Opportunity",
            ["none"] = "NoOpportunity",
        });

        var signed = await ReadJsonAsync(await Client.GetAsync($"{url}&group=Signed&pageSize=1&page=2"));
        signed.GetProperty("total").GetInt32().Should().Be(2);
        var signedItems = signed.GetProperty("items").EnumerateArray().ToArray();
        signedItems.Should().ContainSingle();
        var row = signedItems[0];
        row.GetProperty("name").GetString().Should().Be($"{prefix}-running");
        row.GetProperty("relationshipStatus").GetString().Should().Be("Suspended");
        var counts = signed.GetProperty("groupCounts").EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetInt32());
        counts.Should().BeEquivalentTo(new Dictionary<string, int>
        {
            ["Signed"] = 2,
            ["ProjectCompleted"] = 1,
            ["Quoted"] = 5,
            ["Opportunity"] = 1,
            ["NoOpportunity"] = 1,
        });

        var suspended = await ReadJsonAsync(await Client.GetAsync($"{url}&status=Suspended"));
        suspended.GetProperty("total").GetInt32().Should().Be(1);
        suspended.GetProperty("groupCounts").GetProperty("Signed").GetInt32().Should().Be(1);
        suspended.GetProperty("groupCounts").EnumerateObject().Sum(property => property.Value.GetInt32())
            .Should().Be(1);
        suspended.GetProperty("statusCounts").GetProperty("Prospect").GetInt32().Should().Be(9);
        var archivedList = await ReadJsonAsync(await Client.GetAsync($"{url}&archived=true"));
        archivedList.GetProperty("total").GetInt32().Should().Be(1);
        archivedList.GetProperty("groupCounts").GetProperty("NoOpportunity").GetInt32().Should().Be(1);

        (await admin.GetAsync($"/api/contracts/{signedContractId}")).EnsureSuccessStatusCode();
        (await Client.GetAsync($"/api/contracts/{signedContractId}")).IsSuccessStatusCode.Should().BeFalse();
        var adminList = await ReadJsonAsync(await admin.GetAsync($"{url}-running"));
        var adminRow = adminList.GetProperty("items")[0];
        adminRow.GetProperty("group").GetString().Should().Be(row.GetProperty("group").GetString());
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{row.GetProperty("id").GetInt32()}"));
        row.EnumerateObject().Select(property => property.Name)
            .Except(detail.EnumerateObject().Select(property => property.Name))
            .Should().Equal("group");

        await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(contract => contract.Id == signedContractId);
            contract.Status = ContractStatus.Settled;
            await db.SaveChangesAsync();
        });
        foreach (var client in new[] { Client, admin })
        {
            var afterClosing = await ReadJsonAsync(await client.GetAsync($"{url}-running"));
            afterClosing.GetProperty("items")[0].GetProperty("group").GetString().Should().Be("ProjectCompleted");
        }
    }

    [Fact]
    public async Task Update_AsSale_CannotSuspend()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Suspend me " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "N", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        var ownerId = body.GetProperty("ownerUserId").GetInt32();

        var res = await Client.PutAsJsonAsync($"/api/customers/{id}", new
        {
            type = "Individual",
            name = "Try suspend",
            sourceCode = "marketing",
            relationshipStatus = "Suspended",
            ownerUserId = ownerId,
        });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_AsManager_CanSuspend()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Suspend me " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "N", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var res = await Client.PutAsJsonAsync($"/api/customers/{id}", new
        {
            type = "Individual",
            name = "Suspended!",
            sourceCode = "marketing",
            relationshipStatus = "Suspended",
        });

        res.EnsureSuccessStatusCode();
        (await ReadJsonAsync(res)).GetProperty("relationshipStatus").GetString().Should().Be("Suspended");
    }

    [Fact]
    public async Task Update_WithStaleRowVersion_ReturnsConflictWithoutOverwritingLatestData()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Concurrency " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Contact", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var original = await ReadJsonAsync(created);
        var id = original.GetProperty("id").GetInt32();
        var staleRowVersion = original.GetProperty("rowVersion").GetString();
        staleRowVersion.Should().NotBeNullOrWhiteSpace();
        created.Headers.ETag?.Tag.Should().Be($"\"{staleRowVersion}\"");

        var latest = await Client.PutAsJsonAsync($"/api/customers/{id}", new
        {
            rowVersion = staleRowVersion,
            type = "Individual",
            name = "Latest value",
            sourceCode = "marketing",
            relationshipStatus = "InProgress",
        });
        latest.EnsureSuccessStatusCode();

        var stale = await Client.PutAsJsonAsync($"/api/customers/{id}", new
        {
            rowVersion = staleRowVersion,
            type = "Individual",
            name = "Stale overwrite",
            sourceCode = "marketing",
            relationshipStatus = "InProgress",
        });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(stale)).GetProperty("code").GetString()
            .Should().Be("crm_concurrency_conflict");

        var current = await Client.GetAsync($"/api/customers/{id}");
        current.EnsureSuccessStatusCode();
        (await ReadJsonAsync(current)).GetProperty("name").GetString().Should().Be("Latest value");
    }

    [Fact]
    public async Task Update_WithMalformedOrConflictingToken_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Token validation " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Contact", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        var rowVersion = body.GetProperty("rowVersion").GetString();

        var malformed = await Client.PutAsJsonAsync($"/api/customers/{id}", new
        {
            rowVersion = "not-base64",
            type = "Individual",
            name = "Malformed",
            sourceCode = "marketing",
            relationshipStatus = "Prospect",
        });
        malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(malformed)).GetProperty("code").GetString()
            .Should().Be("crm_concurrency_token_invalid");

        using var conflictingRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/customers/{id}")
        {
            Content = JsonContent.Create(new
            {
                rowVersion,
                type = "Individual",
                name = "Conflicting",
                sourceCode = "marketing",
                relationshipStatus = "Prospect",
            }),
        };
        conflictingRequest.Headers.TryAddWithoutValidation("If-Match", "\"AAAAAAAAAAA=\"");
        using var conflicting = await Client.SendAsync(conflictingRequest);
        conflicting.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Contact_DuplicatePhone_ReturnsConflictAndAcceptsDeleteRetryWithReason()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var otherId = await CreateIndividualCustomerAsync("Shared phone");
        var other = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{otherId}"));
        var phone = other.GetProperty("contacts")[0].GetProperty("phone").GetString();
        var id = await CreateIndividualCustomerAsync("Contact change");
        var customer = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{id}"));
        var primaryId = customer.GetProperty("contacts")[0].GetProperty("id").GetInt32();
        var url = $"/api/customers/{id}/contacts";

        var primary = await Client.PostAsJsonAsync(url, new { fullName = "Backup", phone, isPrimary = true });
        primary.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(primary)).GetProperty("field").GetString().Should().Be("Phone");

        var backup = await Client.PostAsJsonAsync(url, new { fullName = "Backup", phone });
        backup.EnsureSuccessStatusCode();
        var delete = await Client.DeleteAsync($"{url}/{primaryId}");
        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(delete)).GetProperty("existingCustomerId").GetInt32().Should().Be(otherId);

        using var retry = new HttpRequestMessage(HttpMethod.Delete, $"{url}/{primaryId}")
        {
            Content = JsonContent.Create(new { duplicateOverrideReason = "Dùng chung số gia đình" }),
        };
        (await Client.SendAsync(retry)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Contact_UpsertAndPrimaryPromotion()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Multi contact " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Original", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var newContact = await Client.PostAsJsonAsync($"/api/customers/{id}/contacts", new
        {
            fullName = "Anh Backup",
            phone = "0900" + Random.Shared.Next(100000, 999999),
            isPrimary = true,
        });
        newContact.EnsureSuccessStatusCode();
        (await ReadJsonAsync(newContact)).GetProperty("isPrimary").GetBoolean().Should().BeTrue();

        var detail = await Client.GetAsync($"/api/customers/{id}");
        detail.EnsureSuccessStatusCode();
        var contacts = (await ReadJsonAsync(detail)).GetProperty("contacts").EnumerateArray().ToList();
        contacts.Count.Should().Be(2);
        contacts.Count(c => c.GetProperty("isPrimary").GetBoolean()).Should().Be(1);
        contacts.First(c => c.GetProperty("isPrimary").GetBoolean())
            .GetProperty("fullName").GetString().Should().Be("Anh Backup");
    }

    [Fact]
    public async Task Company_LegalRepresentative_IsUniqueAuditedAndCannotBeDeleted()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Company",
            name = "Structured company " + Guid.NewGuid().ToString("N")[..6],
            taxId = "TAX-" + Guid.NewGuid().ToString("N")[..8],
            address = "1 Nguyen Trai",
            representativeName = "Original Representative",
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Original Representative",
                phone = "0911" + Random.Shared.Next(100000, 999999),
            },
        });
        created.EnsureSuccessStatusCode();
        var customer = await ReadJsonAsync(created);
        var customerId = customer.GetProperty("id").GetInt32();
        customer.GetProperty("contacts").EnumerateArray()
            .Single().GetProperty("isLegalRepresentative").GetBoolean().Should().BeTrue();

        var replacement = await Client.PostAsJsonAsync($"/api/customers/{customerId}/contacts", new
        {
            fullName = "Replacement Representative",
            phone = "0900" + Random.Shared.Next(100000, 999999),
            isLegalRepresentative = true,
        });
        replacement.EnsureSuccessStatusCode();
        var replacementId = (await ReadJsonAsync(replacement)).GetProperty("id").GetInt32();

        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{customerId}"));
        var contacts = detail.GetProperty("contacts").EnumerateArray().ToList();
        contacts.Count(item => item.GetProperty("isLegalRepresentative").GetBoolean())
            .Should().Be(1);
        detail.GetProperty("legalRepresentativeContactId").GetInt32().Should().Be(replacementId);
        detail.GetProperty("representativeName").GetString()
            .Should().Be("Replacement Representative");
        detail.GetProperty("activities").EnumerateArray()
            .Count(item => item.GetProperty("type").GetString() is
                "LegalRepresentativeAssigned" or "LegalRepresentativeCleared")
            .Should().BeGreaterThanOrEqualTo(2);

        var delete = await Client.DeleteAsync(
            $"/api/customers/{customerId}/contacts/{replacementId}");
        delete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.CustomerContacts.AnyAsync(item => item.Id == replacementId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task CustomerTypeChange_ClearsAndRestoresLegalRepresentative()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Company",
            name = "Type switch company " + Guid.NewGuid().ToString("N")[..6],
            taxId = "TAX-" + Guid.NewGuid().ToString("N")[..8],
            address = "1 Nguyen Trai",
            representativeName = "Switch Representative",
            sourceCode = "marketing",
            primaryContact = new { fullName = "Switch Representative", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var company = await ReadJsonAsync(created);
        var customerId = company.GetProperty("id").GetInt32();

        var individual = await Client.PutAsJsonAsync($"/api/customers/{customerId}", new
        {
            rowVersion = company.GetProperty("rowVersion").GetString(),
            type = "Individual",
            name = "Type switch individual",
            sourceCode = "marketing",
            relationshipStatus = "Prospect",
        });
        individual.EnsureSuccessStatusCode();
        var individualBody = await ReadJsonAsync(individual);
        individualBody.GetProperty("legalRepresentativeContactId").ValueKind.Should().Be(JsonValueKind.Null);
        individualBody.GetProperty("contacts").EnumerateArray()
            .Should().OnlyContain(item => !item.GetProperty("isLegalRepresentative").GetBoolean());

        var restored = await Client.PutAsJsonAsync($"/api/customers/{customerId}", new
        {
            rowVersion = individualBody.GetProperty("rowVersion").GetString(),
            type = "Company",
            name = "Type switch company restored",
            taxId = "TAX-RESTORED",
            address = "2 Nguyen Trai",
            representativeName = "Switch Representative",
            sourceCode = "marketing",
            relationshipStatus = "Prospect",
        });
        restored.EnsureSuccessStatusCode();
        var restoredBody = await ReadJsonAsync(restored);
        restoredBody.GetProperty("legalRepresentativeContactId").GetInt32().Should().BeGreaterThan(0);
        restoredBody.GetProperty("contacts").EnumerateArray()
            .Count(item => item.GetProperty("isLegalRepresentative").GetBoolean()).Should().Be(1);
    }

    [Fact]
    public async Task Contact_DeletingLastOne_IsRejected()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Delete-last " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Only", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        var contactId = body.GetProperty("contacts")[0].GetProperty("id").GetInt32();

        var res = await Client.DeleteAsync($"/api/customers/{id}/contacts/{contactId}");
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ArchiveMovesOwnedCustomerBetweenViewsAndRestoreHasNoDeadline()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var id = await CreateIndividualCustomerAsync("Archive views");
        (await Client.PostAsJsonAsync($"/api/customers/{id}/archive", new { reason = "Ngừng giao dịch" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var active = await ReadJsonAsync(await Client.GetAsync("/api/customers?pageSize=100"));
        active.GetProperty("items").EnumerateArray().Should().NotContain(item => item.GetProperty("id").GetInt32() == id);
        var archived = await ReadJsonAsync(await Client.GetAsync("/api/customers?archived=true&pageSize=100"));
        archived.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("id").GetInt32() == id);
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{id}"));
        detail.GetProperty("restoreUntil").ValueKind.Should().Be(JsonValueKind.Null);

        (await Client.PostAsJsonAsync($"/api/customers/{id}/restore", new { }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_SalesUserWithoutPurgePermission_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Manager-owned " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "N", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        (await Client.GetAsync($"/api/customers/{id}/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var delete = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{id}")
        {
            Content = JsonContent.Create(new
            {
                planToken = new string('a', 64),
                confirmation = $"CUSTOMER-{id}",
                rowVersion = Convert.ToBase64String(BitConverter.GetBytes(1L)),
            }),
        });
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.Customers.AnyAsync(item => item.Id == id))).Should().BeTrue();
        (await WithDbAsync(db => db.HardDeleteOperations.AnyAsync(item =>
            item.ResourceType == "Customer" && item.ResourceId == id.ToString()))).Should().BeFalse();

        // Manager can still see it.
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync($"/api/customers/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_WithoutAuthOrPurgePermission_IsRejected()
    {
        var unauthenticated = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Delete, "/api/customers/1")
            {
                Content = JsonContent.Create(new { }),
            });
        unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var forbidden = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Delete, "/api/customers/1")
            {
                Content = JsonContent.Create(new { }),
            });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_WithoutDownstreamRoots_RemovesCustomerAggregate()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Durable delete " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Owner", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var customer = await ReadJsonAsync(created);
        var customerId = customer.GetProperty("id").GetInt32();
        using var documentForm = new MultipartFormDataContent();
        var documentContent = new ByteArrayContent(Encoding.UTF8.GetBytes("owned customer document"));
        documentContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        documentForm.Add(documentContent, "file", "owned.pdf");
        var upload = await Client.PostAsync($"/api/customers/{customerId}/documents", documentForm);
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var uploadedDocument = await ReadJsonAsync(upload);
        var documentId = uploadedDocument.GetProperty("id").GetInt32();
        var documentPath = uploadedDocument.GetProperty("filePath").GetString()!;
        var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
        var documentFullPath = Path.Combine(
            environment.ContentRootPath,
            "wwwroot",
            documentPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        File.Exists(documentFullPath).Should().BeTrue();
        var linked = await WithDbAsync(async db =>
        {
            var actorUserId = await db.Users.Select(item => item.Id).FirstAsync();
            var otherCustomer = new Customer
            {
                Type = CustomerType.Company,
                Name = "Project owner " + Guid.NewGuid().ToString("N")[..6],
                SourceCode = "marketing",
                RelationshipStatus = CustomerRelationshipStatus.Prospect,
            };
            db.Customers.Add(otherCustomer);
            await db.SaveChangesAsync();
            var operationalProject = new OperationalProject
            {
                Code = UniqueSlug("OP-CUSTOMER-METADATA"),
                Name = "Metadata host project",
                CustomerId = otherCustomer.Id,
            };
            var lead = new Lead
            {
                Name = "Converted lead",
                Phone = "0911222333",
                SourceCode = "marketing",
                Status = LeadStatus.Converted,
                ConvertedAt = DateTime.UtcNow,
                ConvertedCustomerId = customerId,
            };
            db.AddRange(operationalProject, lead);
            await db.SaveChangesAsync();
            var projectDocument = new ProjectDocument
            {
                OperationalProjectId = operationalProject.Id,
                CustomerId = customerId,
                LocalPath = $"/files/projects/{Guid.NewGuid():N}.pdf",
                OriginalFileName = "metadata.pdf",
                ContentType = "application/pdf",
                Sha256 = new string('a', 64),
            };
            var activity = new CustomerActivity
            {
                CustomerId = customerId,
                Type = CustomerActivityType.Note,
                Content = "Owned activity",
                CreatedByUserId = actorUserId,
            };
            var translation = new EntityTranslation
            {
                EntityType = "Customer",
                EntityId = customerId,
                FieldName = "Name",
                LanguageCode = "en",
                Value = "Translated customer",
            };
            db.AddRange(projectDocument, activity, translation);
            await db.SaveChangesAsync();
            return (LeadId: lead.Id, ProjectDocumentId: projectDocument.Id,
                ActivityId: activity.Id, TranslationId: translation.Id);
        });
        (await Client.PostAsJsonAsync($"/api/customers/{customerId}/archive", new { reason = "Ngừng dùng" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/customers/{customerId}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        var delete = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{customerId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                rowVersion = impact.GetProperty("rowVersion").GetString(),
            }),
        });

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbAsync(async db =>
        {
            (await db.Customers.AnyAsync(item => item.Id == customerId)).Should().BeFalse();
            (await db.CustomerContacts.AnyAsync(item => item.CustomerId == customerId)).Should().BeFalse();
            (await db.CustomerDocuments.AnyAsync(item => item.Id == documentId)).Should().BeFalse();
            (await db.CustomerActivities.AnyAsync(item => item.Id == linked.ActivityId)).Should().BeFalse();
            (await db.EntityTranslations.AnyAsync(item => item.Id == linked.TranslationId)).Should().BeFalse();
            (await db.Leads.SingleAsync(item => item.Id == linked.LeadId))
                .ConvertedCustomerId.Should().BeNull();
            (await db.ProjectDocuments.SingleAsync(item => item.Id == linked.ProjectDocumentId))
                .CustomerId.Should().BeNull();
            (await db.AuditLogs.AnyAsync(item => item.Action == "customer.delete" &&
                item.ResourceId == customerId.ToString() && item.Status == "success")).Should().BeTrue();
        });
        File.Exists(documentFullPath).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_MissingOrStaleRowVersion_IsRejectedWithoutCreatingOperation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var customerId = await CreateIndividualCustomerAsync("Concurrency delete");
        (await Client.PostAsJsonAsync($"/api/customers/{customerId}/archive", new { reason = "Ngừng dùng" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/customers/{customerId}/deletion-impact"));
        var requiredConfirmation = impact.GetProperty("requiredConfirmation").GetString();
        var planToken = impact.GetProperty("planToken").GetString();
        var currentCustomer = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{customerId}"));
        var currentRowVersion = currentCustomer.GetProperty("rowVersion").GetString();

        var missing = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{customerId}")
        {
            Content = JsonContent.Create(new { planToken, confirmation = requiredConfirmation }),
        });
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var wrongConfirmation = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{customerId}")
            {
                Content = JsonContent.Create(new
                {
                    planToken,
                    confirmation = $"{requiredConfirmation} ",
                    rowVersion = currentRowVersion,
                }),
            });
        wrongConfirmation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var stale = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{customerId}")
        {
            Content = JsonContent.Create(new
            {
                planToken,
                confirmation = requiredConfirmation,
                rowVersion = Convert.ToBase64String(BitConverter.GetBytes(long.MaxValue)),
            }),
        });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Client.PostAsJsonAsync($"/api/customers/{customerId}/restore", new { }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.PostAsJsonAsync($"/api/customers/{customerId}/archive", new { reason = "Lưu lại" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stalePlan = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{customerId}")
        {
            Content = JsonContent.Create(new
            {
                planToken,
                confirmation = requiredConfirmation,
                rowVersion = currentRowVersion,
            }),
        });
        stalePlan.StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await WithDbAsync(db => db.Customers.AnyAsync(item => item.Id == customerId))).Should().BeTrue();
        (await WithDbAsync(db => db.HardDeleteOperations.AnyAsync(item =>
            item.ResourceType == "Customer" && item.ResourceId == customerId.ToString()))).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_WhenProjectDocumentSharesManagedFile_IsBlockedAndPreservesFile()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var customerId = await CreateIndividualCustomerAsync("Shared file delete");
        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes("shared customer file"));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "shared.pdf");
        var upload = await Client.PostAsync($"/api/customers/{customerId}/documents", form);
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var document = await ReadJsonAsync(upload);
        var documentPath = document.GetProperty("filePath").GetString()!;
        var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
        var fullPath = Path.Combine(
            environment.ContentRootPath,
            "wwwroot",
            documentPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        var projectDocumentId = await WithDbAsync(async db =>
        {
            var otherCustomer = new Customer
            {
                Type = CustomerType.Company,
                Name = "Shared file project owner " + Guid.NewGuid().ToString("N")[..6],
                SourceCode = "marketing",
            };
            db.Customers.Add(otherCustomer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = UniqueSlug("OP-SHARED-CUSTOMER-FILE"),
                Name = "Shared file host",
                CustomerId = otherCustomer.Id,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var projectDocument = new ProjectDocument
            {
                OperationalProjectId = project.Id,
                CustomerId = customerId,
                LocalPath = $"/{documentPath}",
                OriginalFileName = "shared.pdf",
                ContentType = "application/pdf",
                Sha256 = new string('b', 64),
            };
            db.ProjectDocuments.Add(projectDocument);
            await db.SaveChangesAsync();
            return projectDocument.Id;
        });

        try
        {
            (await Client.PostAsJsonAsync($"/api/customers/{customerId}/archive", new { reason = "Ngừng dùng" }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
            var impact = await ReadJsonAsync(
                await Client.GetAsync($"/api/customers/{customerId}/deletion-impact"));
            impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == "customer.fileBlockers" &&
                item.GetProperty("count").GetInt32() == 1);
            var delete = await Client.SendAsync(
                new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{customerId}")
                {
                    Content = JsonContent.Create(new
                    {
                        planToken = impact.GetProperty("planToken").GetString(),
                        confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                        rowVersion = impact.GetProperty("rowVersion").GetString(),
                    }),
                });
            delete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            File.Exists(fullPath).Should().BeTrue();
            (await WithDbAsync(db => db.Customers.AnyAsync(item => item.Id == customerId))).Should().BeTrue();
            (await WithDbAsync(db => db.ProjectDocuments.AnyAsync(item => item.Id == projectDocumentId)))
                .Should().BeTrue();
        }
        finally
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
    }

    [Fact]
    public async Task Delete_WithDownstreamAggregates_IsBlockedAndPreservesCompleteCustomerGraph()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Aggregate delete " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Owner", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var customerId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        var ids = await WithDbAsync(async db =>
        {
            var actorId = await db.Users.Where(item => item.IsActive).Select(item => item.Id).FirstAsync();
            var opportunity = new Opportunity { Name = "Owned opportunity", CustomerId = customerId };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            var quote = new Quote
            {
                Code = UniqueSlug("QT-CUSTOMER-DELETE"),
                OpportunityId = opportunity.Id,
                CustomerId = opportunity.CustomerId,
                AreaSqm = 1,
                UnitPricePerSqm = 1,
                Subtotal = 1,
                GrandTotal = 1,
            };
            var contract = new Contract
            {
                ContractNumber = UniqueSlug("HD-CUSTOMER-DELETE"),
                CustomerId = customerId,
                OpportunityId = opportunity.Id,
            };
            var tender = new Tender
            {
                Code = UniqueSlug("TD-CUSTOMER-DELETE"),
                Name = "Owned tender",
                CustomerId = customerId,
                SubmissionDeadline = DateTime.UtcNow.AddDays(1),
                InvitationReceivedAt = DateTime.UtcNow.AddDays(-1),
                InvitationSource = "Email khách hàng",
                InvitationReceivedByUserId = actorId,
            };
            var project = new DesignProject
            {
                ProjectCode = UniqueSlug("DP-CUSTOMER-DELETE"),
                Name = "Owned project",
                CustomerId = customerId,
                Contract = contract,
            };
            var operationalProject = new OperationalProject
            {
                Code = UniqueSlug("OP-CUSTOMER-DELETE"),
                Name = "Owned operational project",
                CustomerId = customerId,
            };
            db.AddRange(quote, tender, project, operationalProject);
            await db.SaveChangesAsync();
            var customer = await db.Customers.SingleAsync(item => item.Id == customerId);
            customer.ArchivedAt = DateTime.UtcNow;
            customer.ArchiveReason = "Ngừng dùng";
            await db.SaveChangesAsync();
            return (
                OpportunityId: opportunity.Id,
                QuoteId: quote.Id,
                ContractId: contract.Id,
                TenderId: tender.Id,
                ProjectId: project.Id,
                OperationalProjectId: operationalProject.Id);
        });

        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/customers/{customerId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "customer.opportunities" &&
            item.GetProperty("action").GetString() == "Block");
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "customer.contracts" &&
            item.GetProperty("action").GetString() == "Block");
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "customer.tenders" &&
            item.GetProperty("action").GetString() == "Block");
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "customer.designProjects" &&
            item.GetProperty("action").GetString() == "Block");
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "customer.operationalProjects" &&
            item.GetProperty("action").GetString() == "Block");
        var resolutionUrls = impact.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("action").GetString() == "Block")
            .ToDictionary(
                item => item.GetProperty("key").GetString()!,
                item => item.GetProperty("resolutionUrl").GetString());
        resolutionUrls.Should().Contain(new Dictionary<string, string?>
        {
            ["customer.opportunities"] = $"/admin/opportunities?customerId={customerId}",
            ["customer.tenders"] = $"/admin/tenders?customerId={customerId}",
            ["customer.contracts"] = $"/admin/contracts?customerId={customerId}",
            ["customer.designProjects"] = $"/admin/design-projects?customerId={customerId}",
            ["customer.operationalProjects"] = $"/admin/operational-projects?customerId={customerId}",
        });
        var detailUrls = impact.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("action").GetString() == "Block")
            .ToDictionary(
                item => item.GetProperty("key").GetString()!,
                item => item.GetProperty("resolutionLinks")[0].GetProperty("url").GetString());
        detailUrls.Should().Contain(new Dictionary<string, string?>
        {
            ["customer.opportunities"] = $"/admin/opportunities/{ids.OpportunityId}",
            ["customer.tenders"] = $"/admin/tenders/{ids.TenderId}",
            ["customer.contracts"] = $"/admin/contracts/{ids.ContractId}",
            ["customer.designProjects"] = $"/admin/design-projects/{ids.ProjectId}",
            ["customer.operationalProjects"] = $"/admin/operational-projects/{ids.OperationalProjectId}",
        });
        var delete = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/customers/{customerId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                rowVersion = (await ReadJsonAsync(await Client.GetAsync($"/api/customers/{customerId}")))
                    .GetProperty("rowVersion").GetString(),
            }),
        });
        delete.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await WithDbAsync(async db =>
        {
            (await db.Customers.AnyAsync(row => row.Id == customerId)).Should().BeTrue();
            (await db.Opportunities.AnyAsync(row => row.Id == ids.OpportunityId)).Should().BeTrue();
            (await db.Quotes.AnyAsync(row => row.Id == ids.QuoteId)).Should().BeTrue();
            (await db.Contracts.AnyAsync(row => row.Id == ids.ContractId)).Should().BeTrue();
            (await db.Tenders.AnyAsync(row => row.Id == ids.TenderId)).Should().BeTrue();
            (await db.DesignProjects.AnyAsync(row => row.Id == ids.ProjectId)).Should().BeTrue();
            (await db.OperationalProjects.AnyAsync(row => row.Id == ids.OperationalProjectId)).Should().BeTrue();
        });
    }

    [Fact]
    public async Task Activity_AsOwner_PersistsEntry()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var created = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Activity-owner " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "X", phone = "0911" + Random.Shared.Next(100000, 999999) },
        });
        created.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var res = await Client.PostAsJsonAsync($"/api/customers/{id}/activities", new
        {
            type = "Meeting",
            content = "Onsite Q1 review",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);

        var detail = await Client.GetAsync($"/api/customers/{id}");
        (await ReadJsonAsync(detail)).GetProperty("activities").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Activity_FollowUpDate_RejectsPastDateAndShowsOnDetail()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var id = await CreateIndividualCustomerAsync("Chị Hạnh - nhà phố Gò Vấp");
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

        var past = await Client.PostAsJsonAsync($"/api/customers/{id}/activities", new
        {
            type = "Call",
            content = "Gọi lại báo giá cải tạo",
            followUpDate = today.AddDays(-1),
        });
        past.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await past.Content.ReadAsStringAsync()).Should().Contain("Ngày nhắc");

        var next = today.AddDays(3);
        var saved = await Client.PostAsJsonAsync($"/api/customers/{id}/activities", new
        {
            type = "Call",
            content = "Gọi lại báo giá cải tạo",
            followUpDate = next,
        });
        saved.StatusCode.Should().Be(HttpStatusCode.Created);
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/customers/{id}"));
        var activities = detail.GetProperty("activities");
        activities.GetArrayLength().Should().Be(1);
        activities[0].GetProperty("followUpDate").GetString().Should().Be(next.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public async Task Documents_FollowTheCustomerFileLimitSetInSettings()
    {
        const string settingsPath = "/api/site-settings/upload-limits/customers";
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var original = (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
            .GetProperty("maxFileSizeMb").GetInt32();
        async Task<HttpResponseMessage> Upload(int customerId, int megabytes)
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(new byte[megabytes * 1024 * 1024]);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "giay-phep-kinh-doanh.pdf");
            return await Client.PostAsync($"/api/customers/{customerId}/documents", form);
        }
        try
        {
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 1 })).EnsureSuccessStatusCode();

            // Sales uploads customer files without settings permission but must know the limit.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var read = await Client.GetAsync(settingsPath);
            read.StatusCode.Should().Be(HttpStatusCode.OK);
            (await ReadJsonAsync(read)).GetProperty("maxFileSizeMb").GetInt32().Should().Be(1);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 50 }))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var customerId = await CreateIndividualCustomerAsync("Customer file limit");

            var refused = await Upload(customerId, 2);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should()
                .Contain("giay-phep-kinh-doanh.pdf").And.Contain("vượt giới hạn 1 MB");

            // Raised in Settings, a file above the old fixed 20 MB is accepted.
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 30 })).EnsureSuccessStatusCode();
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var accepted = await Upload(customerId, 21);
            accepted.StatusCode.Should().Be(HttpStatusCode.Created, await accepted.Content.ReadAsStringAsync());
        }
        finally
        {
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = original })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Documents_SentInChunks_ArriveAsAnOrdinaryUpload()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateIndividualCustomerAsync("Chunked customer document");
        var target = $"/api/customers/{customerId}/documents";
        var content = new byte[UploadSessionService.ChunkSize + 2 * 1024 * 1024];
        Random.Shared.NextBytes(content);

        async Task<string> Stage(string name)
        {
            var started = await Client.PostAsJsonAsync("/api/upload-sessions",
                new { targetPath = target, fileName = name, fileSize = content.Length });
            started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
            var id = (await ReadJsonAsync(started)).GetProperty("id").GetString()!;
            for (var offset = 0; offset < content.Length; offset += UploadSessionService.ChunkSize)
            {
                using var chunk = new ByteArrayContent(content, offset,
                    Math.Min(UploadSessionService.ChunkSize, content.Length - offset));
                chunk.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                (await Client.PutAsync($"/api/upload-sessions/{id}/chunks?offset={offset}", chunk))
                    .EnsureSuccessStatusCode();
            }
            return id;
        }
        async Task<HttpResponseMessage> Send(string path, string sessionId)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            request.Headers.Add("X-Upload-Sessions", $"file={sessionId}");
            request.Content = new MultipartFormDataContent { { new StringContent("Giấy phép"), "label" } };
            return await Client.SendAsync(request);
        }

        // Nothing is staged that no upload limit in Settings allows, nor for a non-API target.
        (await Client.PostAsJsonAsync("/api/upload-sessions",
                new { targetPath = target, fileName = "a.pdf", fileSize = 6L * 1024 * 1024 * 1024 }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync("/api/upload-sessions",
                new { targetPath = "/files/customers/x", fileName = "a.pdf", fileSize = 10 }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // The module still applies its own rules: an executable is refused for good, so
        // its staged copy is dropped instead of holding disk space for a day.
        var refusedId = await Stage("ghi-chu.exe");
        (await Send(target, refusedId)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.GetAsync($"/api/upload-sessions/{refusedId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var sessionId = await Stage("giay-phep-kinh-doanh.pdf");
        // Bound to the request it was opened for.
        var otherCustomer = await CreateIndividualCustomerAsync("Other customer");
        (await Send($"/api/customers/{otherCustomer}/documents", sessionId))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var upload = await Send(target, sessionId);
        upload.StatusCode.Should().Be(HttpStatusCode.Created, await upload.Content.ReadAsStringAsync());
        var document = await ReadJsonAsync(upload);
        document.GetProperty("originalFileName").GetString().Should().Be("giay-phep-kinh-doanh.pdf");
        var stored = await Client.GetAsync(
            $"/api/customers/{customerId}/documents/{document.GetProperty("id").GetInt32()}/content");
        (await stored.Content.ReadAsByteArrayAsync()).Should().Equal(content);
        // The reply got lost and the same request is sent again: it gets the same document
        // back instead of a second copy, and no byte is uploaded again.
        var resent = await Send(target, sessionId);
        resent.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(resent)).GetProperty("id").GetInt32().Should().Be(document.GetProperty("id").GetInt32());
        (await ReadJsonAsync(await Client.GetAsync(target))).EnumerateArray()
            .Count(item => item.GetProperty("originalFileName").GetString() == "giay-phep-kinh-doanh.pdf")
            .Should().Be(1);
    }

    [Fact]
    public async Task Documents_AsOwner_CanUploadListAndDelete()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateIndividualCustomerAsync("Document owner");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("customer document"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "brief.pdf");
        form.Add(new StringContent("Contract brief"), "label");

        var upload = await Client.PostAsync($"/api/customers/{customerId}/documents", form);
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var uploaded = await ReadJsonAsync(upload);
        var documentId = uploaded.GetProperty("id").GetInt32();
        var filePath = uploaded.GetProperty("filePath").GetString();
        filePath.Should().StartWith($"/files/customers/{customerId}/");
        (await Client.GetAsync(filePath)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var list = await Client.GetAsync($"/api/customers/{customerId}/documents");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(list)).EnumerateArray()
            .Should().ContainSingle(document => document.GetProperty("id").GetInt32() == documentId);

        var content = await Client.GetAsync($"/api/customers/{customerId}/documents/{documentId}/content");
        content.StatusCode.Should().Be(HttpStatusCode.OK);
        (await content.Content.ReadAsStringAsync()).Should().Be("customer document");

        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync($"/api/customers/{customerId}/documents/{documentId}/content"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        (await Client.DeleteAsync($"/api/customers/{customerId}/documents/{documentId}"))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReadJsonAsync(await Client.GetAsync($"/api/customers/{customerId}/documents")))
            .GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Documents_AsSale_CannotAccessAnotherOwnersCustomer()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateIndividualCustomerAsync("Manager document owner");
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        (await Client.GetAsync($"/api/customers/{customerId}/documents"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Documents_ResentWithTheSameKey_AreSavedOnce()
    {
        // The reply got lost, so the screen sends the same file again with the same key.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateIndividualCustomerAsync("Resent document");
        var target = $"/api/customers/{customerId}/documents";

        async Task<int> Send()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, target);
            request.Headers.Add("Idempotency-Key", "resent-document");
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes("customer document"));
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            request.Content = new MultipartFormDataContent { { file, "file", "brief.pdf" } };
            var response = await Client.SendAsync(request);
            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            return (await ReadJsonAsync(response)).GetProperty("id").GetInt32();
        }

        var first = await Send();
        (await Send()).Should().Be(first);
        (await ReadJsonAsync(await Client.GetAsync(target))).GetArrayLength().Should().Be(1);
    }

    private async Task<int> CreateIndividualCustomerAsync(string name)
    {
        var response = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = name + " " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Owner",
                phone = "0911" + Random.Shared.Next(100000, 999999),
            },
        });
        response.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(response)).GetProperty("id").GetInt32();
    }
}
