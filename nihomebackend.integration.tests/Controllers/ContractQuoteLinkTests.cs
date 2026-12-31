using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// A contract drafted before (or apart from) its quotation can later be tied
/// to the approved quote, so the agreed price stays traceable. Covers the
/// link endpoint and the approved-quote rule on contract create.
/// </summary>
public sealed class ContractQuoteLinkTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task ApprovedQuote_LinksToExistingContract_AndBlockedCasesChangeNothing()
    {
        await LoginAsync("DEPT_HEAD:CRM");
        var deal = await ConvertLeadAsync("Kho lạnh Hậu Giang");
        var draftQuote = await CreateQuoteAsync(deal.OpportunityId, 900_000m);
        var approvedQuote = await ApproveAsync(await CreateQuoteAsync(deal.OpportunityId, 1_000_000m));
        var contract = await WriteAsync(HttpMethod.Post, "/api/contracts", ContractBody(deal));
        var contractId = Id(contract);

        using (var draft = await SendAsync(HttpMethod.Post, $"/api/contracts/{contractId}/link-quote",
                   new { quoteId = Id(draftQuote), rowVersion = Version(contract) }))
        {
            draft.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(draft)).GetProperty("message").GetString().Should().Contain("chưa được duyệt");
        }
        var other = await ConvertLeadAsync("Nhà máy Minh Phúc");
        var otherQuote = await ApproveAsync(await CreateQuoteAsync(other.OpportunityId, 500_000m));
        using (var foreign = await SendAsync(HttpMethod.Post, $"/api/contracts/{contractId}/link-quote",
                   new { quoteId = Id(otherQuote), rowVersion = Version(contract) }))
        {
            foreign.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        (await WithDbAsync(db => db.Contracts.SingleAsync(item => item.Id == contractId))).QuoteId.Should().BeNull();

        await LoginAsync("ARCHITECT");
        using (var forbidden = await SendAsync(HttpMethod.Post, $"/api/contracts/{contractId}/link-quote",
                   new { quoteId = Id(approvedQuote), rowVersion = Version(contract) }))
        {
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        await LoginAsync("DEPT_HEAD:CRM");
        var linked = await WriteAsync(HttpMethod.Post, $"/api/contracts/{contractId}/link-quote",
            new { quoteId = Id(approvedQuote), rowVersion = Version(contract) });
        linked.GetProperty("quoteId").GetInt32().Should().Be(Id(approvedQuote));
        linked.GetProperty("opportunityId").GetInt32().Should().Be(deal.OpportunityId);
        linked.GetProperty("operationalProjectId").GetInt32().Should().Be(deal.ProjectId);

        // One source quote per contract, and one live contract per quote.
        var second = await WriteAsync(HttpMethod.Post, "/api/contracts", ContractBody(deal));
        using (var reused = await SendAsync(HttpMethod.Post, $"/api/contracts/{Id(second)}/link-quote",
                   new { quoteId = Id(approvedQuote), rowVersion = Version(second) }))
        {
            reused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(reused)).GetProperty("message").GetString().Should().Contain(linked.GetProperty("contractNumber").GetString());
        }
        var anotherApproved = await ApproveAsync(await CreateQuoteAsync(deal.OpportunityId, 1_100_000m));
        using (var replace = await SendAsync(HttpMethod.Post, $"/api/contracts/{contractId}/link-quote",
                   new { quoteId = Id(anotherApproved), rowVersion = Version(linked) }))
        {
            replace.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        (await WithDbAsync(db => db.Contracts.SingleAsync(item => item.Id == contractId))).QuoteId
            .Should().Be(Id(approvedQuote));
    }

    [Fact]
    public async Task CreateContract_WithUnapprovedQuote_IsRejected()
    {
        await LoginAsync("DEPT_HEAD:CRM");
        var deal = await ConvertLeadAsync("Xưởng cơ khí Bình Dương");
        var draftQuote = await CreateQuoteAsync(deal.OpportunityId, 750_000m);
        var before = await WithDbAsync(db => db.Contracts.CountAsync(item => item.CustomerId == deal.CustomerId));

        using var response = await SendAsync(HttpMethod.Post, "/api/contracts",
            ContractBody(deal, quoteId: Id(draftQuote)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("message").GetString().Should().Contain("chưa được duyệt");
        (await WithDbAsync(db => db.Contracts.CountAsync(item => item.CustomerId == deal.CustomerId))).Should().Be(before);
    }

    [Fact]
    public async Task StandaloneFileQuoteCanLinkOnceAndSourceAContractWithoutOpportunity()
    {
        await LoginAsync("SUPER_ADMIN");
        var deal = await ConvertLeadAsync("Standalone file quote");
        var quote = await SeedFileQuoteAsync(deal.CustomerId);
        var foreign = await ConvertLeadAsync("Unrelated file quote project");
        var link = $"/api/quotes/{quote.Id}/link-project";

        (await SendAsync(HttpMethod.Post, link,
            new { operationalProjectId = foreign.ProjectId, rowVersion = quote.Version })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await LoginAsync("ARCHITECT");
        (await SendAsync(HttpMethod.Post, link,
            new { operationalProjectId = deal.ProjectId, rowVersion = quote.Version })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("SUPER_ADMIN");
        var linked = await WriteAsync(HttpMethod.Post, link,
            new { operationalProjectId = deal.ProjectId, rowVersion = quote.Version });
        linked.GetProperty("version").GetInt32().Should().Be(1);
        linked.GetProperty("status").GetString().Should().Be("Approved");
        linked.GetProperty("projectName").GetString().Should().NotBeNullOrWhiteSpace();

        // Finance reads the quote only once a review package quotes it (FR-070).
        await LoginAsync("ACCOUNTANT");
        (await Client.GetAsync($"/api/quotes/{quote.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await LoginAsync("SUPER_ADMIN");
        var (financeGroupId, accountantId) = await WithDbAsync(async db => (
            await db.RoleGroups.Where(group => group.Code == RoleGroupCodes.Finance).Select(group => group.Id).SingleAsync(),
            await PendingApprovalFixture.UserIdAsync(db, "ACCOUNTANT")));
        await WriteAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            purpose = "FinanceCommercialReview",
            name = "Rà soát thương mại báo giá tệp",
            operationalProjectId = deal.ProjectId,
            sourceQuoteId = quote.Id,
            departmentRoleGroupId = financeGroupId,
            leadUserId = accountantId,
        });
        await LoginAsync("ACCOUNTANT");
        (await Client.GetAsync($"/api/quotes/{quote.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"/api/quotes/{quote.Id}/documents")).StatusCode.Should().Be(HttpStatusCode.OK);
        // The grant opens the quote under review, not every quote of the project.
        var projectPage = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{deal.ProjectId}"));
        projectPage.GetProperty("quotes").GetArrayLength().Should().Be(0);
        await LoginAsync("SUPER_ADMIN");
        (await SendAsync(HttpMethod.Post, link,
            new { operationalProjectId = deal.ProjectId, rowVersion = Version(linked) })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var contract = await WriteAsync(HttpMethod.Post, "/api/contracts", new
        {
            customerId = deal.CustomerId,
            operationalProjectId = deal.ProjectId,
            quoteId = quote.Id,
            direction = "Upstream",
            type = "Construction",
            value = linked.GetProperty("grandTotal").GetDecimal(),
        });
        contract.GetProperty("opportunityId").ValueKind.Should().Be(JsonValueKind.Null);
        contract.GetProperty("quoteId").GetInt32().Should().Be(quote.Id);
        contract.GetProperty("value").GetDecimal().Should().Be(1080m);
    }

    [Theory]
    [InlineData(OperationalProjectStatus.Completed)]
    [InlineData(OperationalProjectStatus.Cancelled)]
    public async Task LinkFileQuoteRejectsClosedProjects(OperationalProjectStatus status)
    {
        await LoginAsync("SUPER_ADMIN");
        var deal = await ConvertLeadAsync("Closed quote project");
        var quote = await SeedFileQuoteAsync(deal.CustomerId);
        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == deal.ProjectId);
            project.Status = status;
            await db.SaveChangesAsync();
        });

        using var response = await SendAsync(HttpMethod.Post, $"/api/quotes/{quote.Id}/link-project",
            new { operationalProjectId = deal.ProjectId, rowVersion = quote.Version });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("QUOTE_LINK_PROJECT_INVALID");
    }

    [Fact]
    public async Task LinkFileQuoteRequiresProjectScopeAndUnexpiredApproval()
    {
        await LoginAsync("SUPER_ADMIN");
        var deal = await ConvertLeadAsync("Restricted quote project");
        var quote = await SeedFileQuoteAsync(deal.CustomerId);
        var sale = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "SALE"));
        await WithDbAsync(async db =>
        {
            var row = await db.Quotes.SingleAsync(item => item.Id == quote.Id);
            row.OwnerUserId = sale;
            await db.SaveChangesAsync();
        });
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quote.Id}"));

        await LoginAsync("SALE");
        (await SendAsync(HttpMethod.Post, $"/api/quotes/{quote.Id}/link-project", new
        {
            operationalProjectId = deal.ProjectId,
            rowVersion = Version(current),
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await LoginAsync("SUPER_ADMIN");
        await WithDbAsync(async db =>
        {
            var row = await db.Quotes.SingleAsync(item => item.Id == quote.Id);
            row.ValidUntil = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        });
        current = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quote.Id}"));
        (await SendAsync(HttpMethod.Post, $"/api/quotes/{quote.Id}/link-project", new
        {
            operationalProjectId = deal.ProjectId,
            rowVersion = Version(current),
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CancellingSignedContractRestoresLegacyCustomerApprovedQuoteToSent()
    {
        await LoginAsync("SUPER_ADMIN");
        var deal = await ConvertLeadAsync("Legacy customer-approved quote");
        var quote = await SeedFileQuoteAsync(deal.CustomerId);
        var contractId = await WithDbAsync(async db =>
        {
            var row = await db.Quotes.SingleAsync(item => item.Id == quote.Id);
            row.Method = QuoteMethod.Boq;
            row.OpportunityId = deal.OpportunityId;
            row.OperationalProjectId = deal.ProjectId;
            row.Status = QuoteStatus.CustomerApproved;
            db.QuoteApprovalLogs.Add(new QuoteApprovalLog
            {
                QuoteId = row.Id,
                Action = QuoteWorkflowAction.CustomerApprove,
                FromStatus = QuoteStatus.CustomerApproved,
                ToStatus = QuoteStatus.CustomerApproved,
            });
            var contract = new Contract
            {
                ContractNumber = "CT-LEGACY-" + Guid.NewGuid().ToString("N")[..8],
                OpportunityId = deal.OpportunityId,
                OperationalProjectId = deal.ProjectId,
                CustomerId = deal.CustomerId,
                QuoteId = row.Id,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow.Date,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return contract.Id;
        });
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}"));
        await WriteAsync(HttpMethod.Post, $"/api/contracts/{contractId}/cancel-signed",
            new { reason = "Replace the legacy signed contract.", rowVersion = Version(current) });
        (await WithDbAsync(db => db.Quotes.Where(item => item.Id == quote.Id)
            .Select(item => item.Status).SingleAsync())).Should().Be(QuoteStatus.SentToCustomer);
    }

    private Task<(int Id, string Version)> SeedFileQuoteAsync(int customerId) => WithDbAsync(async db =>
    {
        var quote = new Quote
        {
            Code = "FILE-" + Guid.NewGuid().ToString("N")[..12],
            CustomerId = customerId,
            OwnerUserId = UserIdOf(Client),
            Method = QuoteMethod.File,
            Status = QuoteStatus.Approved,
            Subtotal = 1000m,
            VatPercent = 8m,
            GrandTotal = 1080m,
            ValidUntil = DateTime.UtcNow.AddDays(7),
        };
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        return (quote.Id, Convert.ToBase64String(quote.RowVersion));
    });

    private sealed record Deal(int CustomerId, int OpportunityId, int ProjectId);

    private static object ContractBody(Deal deal, int? quoteId = null) => new
    {
        customerId = deal.CustomerId,
        opportunityId = deal.OpportunityId,
        quoteId,
        direction = "Upstream",
        type = "DesignAndBuild",
        value = 1_080_000_000m,
        scopeOfWork = "Thiết kế và thi công kho lạnh",
    };

    private async Task<Deal> ConvertLeadAsync(string company)
    {
        var lead = await WriteAsync(HttpMethod.Post, "/api/leads", new
        {
            ownerUserId = UserIdOf(Client),
            name = $"Đại diện {company}",
            phone = "09" + Random.Shared.Next(10_000_000, 99_999_999),
            sourceCode = "marketing",
        });
        var converted = await WriteAsync(HttpMethod.Post, $"/api/leads/{Id(lead)}/convert", new { note = company });
        var opportunityId = converted.GetProperty("convertedOpportunityId").GetInt32();
        await PassGate1Async(opportunityId);
        var projectId = await WithDbAsync(db => db.Opportunities
            .Where(item => item.Id == opportunityId)
            .Select(item => item.OperationalProjectId!.Value)
            .SingleAsync());
        return new Deal(converted.GetProperty("convertedCustomerId").GetInt32(), opportunityId, projectId);
    }

    private async Task<JsonElement> CreateQuoteAsync(int opportunityId, decimal unitPrice)
    {
        var created = await WriteAsync(HttpMethod.Post, "/api/quotes", new
        {
            opportunityId,
            // The default approval flow is sent by the salesperson who owns the quote.
            ownerUserId = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, QuoteApprovalTestHelper.Sender)),
            method = "Boq",
            type = "Construction",
            expectedCost = 0m,
            projectBoqRevisionId = await SeedApprovedProjectBoqAsync(opportunityId, ("KHO", "Kho lạnh panel", "m2", 1000m, unitPrice)),
            vatPercent = 8m,
        });
        await WithDbAsync(async db =>
        {
            await QuoteApprovalTestHelper.MakeOwnerTheCreatorAsync(db, Id(created));
            return true;
        });
        return await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{Id(created)}"));
    }

    private async Task<JsonElement> ApproveAsync(JsonElement quote)
    {
        using var submitted = await QuoteApprovalTestHelper.SubmitAsync(Client, Id(quote), Version(quote));
        submitted.IsSuccessStatusCode.Should().BeTrue(await submitted.Content.ReadAsStringAsync());
        quote = await ReadJsonAsync(submitted);
        using var approved = await QuoteApprovalTestHelper.ApproveAsync(Client, Id(quote), Version(quote));
        approved.IsSuccessStatusCode.Should().BeTrue(await approved.Content.ReadAsStringAsync());
        return await ReadJsonAsync(approved);
    }

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private static int Id(JsonElement value) => value.GetProperty("id").GetInt32();

    private static string Version(JsonElement value) => value.GetProperty("rowVersion").GetString()!;

    private async Task<JsonElement> WriteAsync(HttpMethod method, string path, object body)
    {
        using var response = await SendAsync(method, path, body);
        response.IsSuccessStatusCode.Should().BeTrue($"{path}: {await response.Content.ReadAsStringAsync()}");
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }
}
