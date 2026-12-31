using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>QuotesController</c> (NIH-84): RBAC scoping,
/// state-machine transitions, versioning, and totals arithmetic on the
/// wire. Sales/Sales Manager identity comes from the seeded test users.
/// </summary>
public class QuotesControllerTests : IntegrationTestBase
{
    public QuotesControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task FileCreationOptions_WarnsOnlyAboutVisibleOpenOpportunities()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var sales = UserIdOf(Client);
        var hiddenId = await WithDbAsync(async db =>
        {
            var opportunity = new Opportunity
            {
                Name = "Hidden opportunity",
                CustomerId = customerId,
                Stage = OpportunityStage.Proposal,
                OwnerUserId = await PendingApprovalFixture.UserIdAsync(db, "SUPER_ADMIN"),
            };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            return opportunity.Id;
        });
        var url = $"/api/quotes/creation-options?method=File&customerId={customerId}";
        var hidden = await ReadJsonAsync(await Client.GetAsync(url));
        hidden.GetProperty("opportunities").GetArrayLength().Should().Be(0);
        hidden.GetProperty("warnings").GetArrayLength().Should().Be(0);

        await WithDbAsync(async db =>
        {
            var row = await db.Opportunities.SingleAsync(opportunity => opportunity.Id == hiddenId);
            row.OwnerUserId = sales;
            await db.SaveChangesAsync();
        });
        var visible = await ReadJsonAsync(await Client.GetAsync(url));
        visible.GetProperty("opportunities")[0].GetProperty("id").GetInt32().Should().Be(hiddenId);
        visible.GetProperty("warnings")[0].GetProperty("code").GetString()
            .Should().Be("QUOTE_OPEN_OPPORTUNITY_NOT_SELECTED");
    }

    [Fact]
    public async Task FileQuoteUpdate_SavesCosmeticFieldsAndHonorsArchiveGuard()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var created = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N")));
        var id = created.GetProperty("id").GetInt32();
        var sales = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "SALE"));
        var saved = await ReadJsonAsync(await Client.PutAsJsonAsync($"/api/quotes/{id}", new
        {
            note = "  New note  ",
            ownerUserId = sales,
            expiryReminderDays = 0,
            rowVersion = created.GetProperty("rowVersion").GetString(),
        }));
        saved.GetProperty("note").GetString().Should().Be("New note");
        saved.GetProperty("ownerUserId").GetInt32().Should().Be(sales);
        saved.GetProperty("expiryReminderDays").GetInt32().Should().Be(0);
        saved.GetProperty("version").GetInt32().Should().Be(created.GetProperty("version").GetInt32());

        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(item => item.Id == id);
            quote.ArchivedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        using var refused = await Client.PutAsJsonAsync($"/api/quotes/{id}", new { note = "Blocked" });
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be(RecordArchiving.ArchivedCode);
    }

    [Theory]
    [InlineData(OperationalProjectStatus.Completed)]
    [InlineData(OperationalProjectStatus.Cancelled)]
    public async Task CreateFile_RefusesClosedProject(OperationalProjectStatus status)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(async db =>
        {
            var project = new OperationalProject
            {
                Code = "PJ-" + Guid.NewGuid().ToString("N")[..8],
                Name = "Closed project",
                CustomerId = customerId,
                Status = status
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });
        using var refused = await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N"), projectId: projectId);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public void Create_OpenApiListsJsonAndMultipartOnBothRoutes()
    {
        using var scope = Factory.Services.CreateScope();
        var provider = scope.ServiceProvider.GetRequiredService<Swashbuckle.AspNetCore.Swagger.ISwaggerProvider>();
        var swagger = provider.GetSwagger("v1");

        foreach (var route in new[] { "/api/quotes", "/api/v1/quotes" })
        {
            var operation = swagger.Paths[route].Operations[Microsoft.OpenApi.Models.OperationType.Post];
            operation.RequestBody.Content.Keys.Should().BeEquivalentTo(new[] { "application/json", "multipart/form-data" });
        }
    }

    [Fact]
    public async Task CreateFile_RequiresKeyAndReplaysWithTheSameQuoteAndMainDocument()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        (await CreateFileQuoteAsync(customerId, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var key = Guid.NewGuid().ToString("N");
        var first = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, key));
        var replay = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, key));
        var id = first.GetProperty("id").GetInt32();

        replay.GetProperty("id").GetInt32().Should().Be(id);
        first.GetProperty("opportunityId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        first.GetProperty("validUntil").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        first.GetProperty("vatPercent").GetDecimal().Should().Be(0m);
        var docs = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{id}/documents"));
        docs.GetArrayLength().Should().Be(1);
        docs[0].GetProperty("isMain").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task StandaloneFileQuoteCanSubmitAndReversionAfterInternalApproval()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var quote = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N")));
        var id = quote.GetProperty("id").GetInt32();
        (await Client.PutAsJsonAsync($"/api/quotes/{id}", new
        {
            rowVersion = quote.GetProperty("rowVersion").GetString(),
            type = "Construction",
            subtotalBeforeTax = 100m,
            expectedCost = 0m,
            validUntil = DateTime.UtcNow.AddDays(10),
        })).EnsureSuccessStatusCode();

        (await SubmitWithApprovalAsync(id)).EnsureSuccessStatusCode();
        await WithDbAsync(async db =>
        {
            var row = await db.Quotes.SingleAsync(item => item.Id == id);
            row.Status = QuoteStatus.Approved;
            await db.SaveChangesAsync();
        });

        var updated = await ReadJsonAsync(await Client.PutAsJsonAsync($"/api/quotes/{id}", new
        {
            rowVersion = await QuoteRowVersionAsync(id),
            subtotalBeforeTax = 150m,
        }));
        updated.GetProperty("status").GetString().Should().Be("Draft");
        updated.GetProperty("version").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task CreateFile_RefusesOpportunityForAnotherCustomer()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        var customerId = await CreateCustomerAsync();

        var response = await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N"), opportunityId);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Quotes.AnyAsync(quote => quote.CustomerId == customerId))).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MarkUnsuccessful_FromExpiredQuoteChecksActiveContracts(bool hasActiveContract)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var draft = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N")));
        var id = draft.GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(item => item.Id == id);
            quote.Status = QuoteStatus.Expired;
            quote.ValidUntil = DateTime.UtcNow.AddDays(-2);
            if (hasActiveContract)
                db.Contracts.Add(new Contract
                {
                    ContractNumber = "CT-" + Guid.NewGuid().ToString("N")[..8],
                    CustomerId = customerId,
                    QuoteId = id,
                    Status = ContractStatus.Draft,
                });
            await db.SaveChangesAsync();
        });
        var response = await Client.PostAsJsonAsync($"/api/quotes/{id}/customer-reject", new
        {
            rowVersion = await QuoteRowVersionAsync(id),
            note = "  Customer chose another supplier.  ",
        });

        response.StatusCode.Should().Be(hasActiveContract ? HttpStatusCode.Conflict : HttpStatusCode.OK);
        var body = await ReadJsonAsync(response);
        if (hasActiveContract)
            body.GetProperty("code").GetString().Should().Be("QUOTE_ACTIVE_CONTRACT_EXISTS");
        else
            body.GetProperty("status").GetString().Should().Be("Rejected");
    }

    [Fact]
    public async Task FileQuote_BlocksDirectSendAndCrossQuoteDocumentAccess()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var first = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N")));
        var second = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N")));
        var id = first.GetProperty("id").GetInt32();
        var otherId = second.GetProperty("id").GetInt32();
        var docs = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{id}/documents"));
        var documentId = docs[0].GetProperty("id").GetInt32();

        (await Client.GetAsync($"/api/quotes/{otherId}/documents/{documentId}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        var preview = await Client.GetAsync($"/api/quotes/{id}/email-preview");
        preview.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(preview)).GetProperty("code").GetString().Should().Be("QUOTE_FILE_CUSTOMER_EMAIL_DISABLED");
        var send = await Client.PostAsJsonAsync($"/api/quotes/{id}/send", new
        {
            toEmail = "customer@example.com",
            subject = "Quote",
            body = "<p>Quote</p>",
        });
        send.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(send)).GetProperty("code").GetString().Should().Be("QUOTE_FILE_CUSTOMER_EMAIL_DISABLED");
    }

    [Fact]
    public async Task ReplaceMain_ConcurrentRequestsWithSameVersionKeepExactlyOneNewMain()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var quote = await ReadJsonAsync(await CreateFileQuoteAsync(customerId, Guid.NewGuid().ToString("N")));
        var id = quote.GetProperty("id").GetInt32();
        var version = quote.GetProperty("rowVersion").GetString()!;
        async Task<HttpStatusCode> ReplaceAsync(string name)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/quotes/{id}/documents");
            var form = new MultipartFormDataContent();
            form.Add(new StringContent("true"), "isMain");
            form.Add(new ByteArrayContent("replacement"u8.ToArray()), "file", name);
            request.Content = form;
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            using var result = await Client.SendAsync(request);
            return result.StatusCode;
        }

        var results = await Task.WhenAll(ReplaceAsync("first.pdf"), ReplaceAsync("second.pdf"));
        results.Should().BeEquivalentTo(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict });
        var docs = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{id}/documents"));
        docs.GetArrayLength().Should().Be(2);
        docs.EnumerateArray().Count(document => document.GetProperty("isMain").GetBoolean()).Should().Be(1);
    }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/quotes")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsWarehouse_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync("/api/quotes")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync("/api/quotes/creation-options")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_UnitCost_ComputesTotalsAndReturns201()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var oppId = await CreateOpportunityAsync();
        var rateCatalogId = await CreateRateCatalogAsync(8_000_000m);

        var res = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = oppId,
            method = "UnitCost",
            areaSqm = 50m,
            unitPricePerSqm = 8_000_000m,
            materialRateCatalogId = rateCatalogId,
            pricingEffectiveDate = "2026-09-01",
            discountPercent = 5m,
            vatPercent = 10m,
        });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        body.GetProperty("subtotal").GetDecimal().Should().Be(400_000_000m);
        // afterDiscount 380M ; vat 10% = 38M → grand 418M
        body.GetProperty("grandTotal").GetDecimal().Should().Be(418_000_000m);
        body.GetProperty("status").GetString().Should().Be("Draft");
        body.GetProperty("version").GetInt32().Should().Be(1);
        body.GetProperty("code").GetString().Should().StartWith("QT-");
        body.GetProperty("grandTotalInWords").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task BasicDraft_RequiresPricingMethodAndRejectsUnapprovedBoq()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();

        var prematureOutputMethod = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "UnitCost",
            draftOnly = true,
            note = "Chờ Cung ứng chào giá đầu vào",
        });
        prematureOutputMethod.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var create = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            draftOnly = true,
            note = "Chờ Cung ứng chào giá đầu vào",
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var draft = await ReadJsonAsync(create);
        draft.GetProperty("grandTotal").GetDecimal().Should().Be(0);
        draft.GetProperty("status").GetString().Should().Be("Draft");
        var quoteId = draft.GetProperty("id").GetInt32();
        var rowVersion = draft.GetProperty("rowVersion").GetString();

        var prematurePrice = await Client.PutAsJsonAsync($"/api/quotes/{quoteId}", new
        {
            rowVersion,
            areaSqm = 100,
            unitPricePerSqm = 10_000_000,
            discountPercent = 0,
            vatPercent = 8,
        });
        prematurePrice.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prematureMethod = await Client.PutAsJsonAsync($"/api/quotes/{quoteId}", new
        {
            rowVersion,
            method = "Boq",
        });
        prematureMethod.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prematureSubmit = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new { rowVersion });
        prematureSubmit.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
            .GetProperty("status").GetString().Should().Be("Draft");
    }

    [Fact]
    public async Task ExpiryReminderDays_ChangeOnSentQuoteKeepsTheSameVersion()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        var created = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        created.GetProperty("expiryReminderDays").GetInt32().Should().Be(3);
        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(item => item.Id == quoteId);
            quote.Status = QuoteStatus.SentToCustomer;
            await db.SaveChangesAsync();
        });
        var sent = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var version = sent.GetProperty("version").GetInt32();

        var res = await Client.PutAsJsonAsync($"/api/quotes/{quoteId}", new
        {
            rowVersion = sent.GetProperty("rowVersion").GetString(),
            method = sent.GetProperty("method").GetString(),
            areaSqm = sent.GetProperty("areaSqm").GetDecimal(),
            unitPricePerSqm = sent.GetProperty("unitPricePerSqm").GetDecimal(),
            materialRateCatalogId = sent.GetProperty("materialRateCatalogId").GetInt32(),
            pricingEffectiveDate = sent.GetProperty("pricingEffectiveDate").GetString(),
            discountPercent = sent.GetProperty("discountPercent").GetDecimal(),
            vatPercent = sent.GetProperty("vatPercent").GetDecimal(),
            expiryReminderDays = 7,
        });

        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(res);
        body.GetProperty("expiryReminderDays").GetInt32().Should().Be(7);
        body.GetProperty("version").GetInt32().Should().Be(version, "a reminder setting does not change the price");
        body.GetProperty("status").GetString().Should().Be("SentToCustomer");
    }

    [Fact]
    public async Task Create_Concurrently_AssignsDistinctCodes()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var firstOpportunityId = await CreateOpportunityAsync();
        var secondOpportunityId = await CreateOpportunityAsync();

        var firstBoqId = await SeedApprovedProjectBoqAsync(firstOpportunityId, ("ITEM", "Concurrent item", "item", 1m, 100m));
        var secondBoqId = await SeedApprovedProjectBoqAsync(secondOpportunityId, ("ITEM", "Concurrent item", "item", 1m, 100m));
        Task<HttpResponseMessage> CreateQuote(int opportunityId, int boqId) => Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "Boq",
            projectBoqRevisionId = boqId,
            discountPercent = 0m,
            vatPercent = 10m,
        });

        var responses = await Task.WhenAll(CreateQuote(firstOpportunityId, firstBoqId), CreateQuote(secondOpportunityId, secondBoqId));

        responses.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.Created);
        var codes = await Task.WhenAll(responses.Select(async response =>
            (await ReadJsonAsync(response)).GetProperty("code").GetString()));
        codes.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Create_AsSale_CannotAssignAnotherOwner()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        var foreignOwnerId = await WithDbAsync(db => db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.PhoneNumber != TestDataSeeder.BusinessRolePhonesByCode["SALE"])
            .Select(user => user.Id)
            .FirstAsync());

        var response = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            ownerUserId = foreignOwnerId,
            method = "Boq",
            items = new[] { new { name = "Concrete", unit = "m3", quantity = 1m, unitPrice = 100m } },
            discountPercent = 0m,
            vatPercent = 10m,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Quotes.AnyAsync(item => item.OpportunityId == opportunityId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Boq_CreateReopenApplyNewerBoqAndApprove_PreservesTotalsAndItems()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var oppId = await CreateOpportunityAsync();
        var firstBoqId = await SeedApprovedProjectBoqAsync(oppId,
            ("BOQ-01", "Concrete", "m3", 2.5m, 100m), ("BOQ-02", "Steel", "kg", 3m, 50m));
        var create = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = oppId,
            ownerUserId = await UserIdAsync("SALE"),
            method = "Boq",
            type = "Construction",
            expectedCost = 0m,
            projectBoqRevisionId = firstBoqId,
            discountPercent = 10m,
            vatPercent = 8m,
        });

        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var created = await ReadJsonAsync(create);
        created.GetProperty("subtotal").GetDecimal().Should().Be(400m);
        created.GetProperty("grandTotal").GetDecimal().Should().Be(388.8m);
        created.GetProperty("items").GetArrayLength().Should().Be(2);
        created.GetProperty("projectBoqRevisionNumber").GetInt32().Should().Be(1);

        var quoteId = created.GetProperty("id").GetInt32();
        await WithDbAsync(db => QuoteApprovalTestHelper.MakeOwnerTheCreatorAsync(db, quoteId));
        var reopenedBody = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        reopenedBody.GetProperty("items")[0].GetProperty("itemCode").GetString().Should().Be("BOQ-01");

        // QS revised the BOQ: Sales sees the newer approved revision and applies it.
        var newerBoqId = await SeedApprovedProjectBoqAsync(oppId, ("BOQ-01", "Concrete", "m3", 4m, 100m));
        var lookup = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/project-boq"));
        lookup.GetProperty("latest").GetProperty("revisionId").GetInt32().Should().Be(newerBoqId);
        lookup.GetProperty("latest").GetProperty("total").GetDecimal().Should().Be(400m);
        lookup.GetProperty("latest").GetProperty("status").GetString().Should().Be("TenderApproved");
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var update = await Client.PutAsJsonAsync($"/api/quotes/{quoteId}", new
        {
            rowVersion = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"))).GetProperty("rowVersion").GetString(),
            projectBoqRevisionId = newerBoqId,
            discountPercent = 0m,
            vatPercent = 10m,
        });
        update.EnsureSuccessStatusCode();
        var updated = await ReadJsonAsync(update);
        updated.GetProperty("subtotal").GetDecimal().Should().Be(400m);
        updated.GetProperty("grandTotal").GetDecimal().Should().Be(440m);
        updated.GetProperty("items").GetArrayLength().Should().Be(1);
        updated.GetProperty("projectBoqRevisionNumber").GetInt32().Should().Be(2);

        var submit = await SubmitWithApprovalAsync(quoteId);
        submit.EnsureSuccessStatusCode();
        var approve = await ApproveInTwoStepsAsync(quoteId);
        approve.EnsureSuccessStatusCode();
        (await ReadJsonAsync(approve)).GetProperty("status").GetString().Should().Be("Approved");
    }

    [Fact]
    public async Task Boq_Lines_KeepTheSheetNameAndTheMissingPriceFlag()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var oppId = await CreateOpportunityAsync();
        var boqId = await SeedApprovedProjectBoqAsync(oppId,
            ("BOQ-01", "Bê tông móng", "m3", 2m, 100m), ("BOQ-02", "Ống thoát nước", "m", 3m, 0m));
        await WithDbAsync(async db =>
        {
            var lines = await db.ProjectBoqLines.Where(line => line.ProjectBoqRevisionId == boqId)
                .OrderBy(line => line.SortOrder).ToListAsync();
            lines[0].SheetName = "KẾT CẤU";
            lines[1].SheetName = "CẤP THOÁT NƯỚC";
            lines[1].PriceMissing = true;
            return await db.SaveChangesAsync();
        });

        var create = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = oppId,
            ownerUserId = await UserIdAsync("SALE"),
            method = "Boq",
            type = "Construction",
            expectedCost = 0m,
            projectBoqRevisionId = boqId,
            discountPercent = 0m,
            vatPercent = 8m,
        });

        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var items = (await ReadJsonAsync(create)).GetProperty("items");
        items[0].GetProperty("sheetName").GetString().Should().Be("KẾT CẤU");
        items[0].GetProperty("priceMissing").GetBoolean().Should().BeFalse();
        items[1].GetProperty("sheetName").GetString().Should().Be("CẤP THOÁT NƯỚC");
        items[1].GetProperty("priceMissing").GetBoolean().Should().BeTrue();

        // The customer's Excel names the missing price instead of printing 0.
        var quoteId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();
        var export = await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx?lang=vi");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        using var workbook = new XLWorkbook(new MemoryStream(await export.Content.ReadAsByteArrayAsync()));
        var sheet = workbook.Worksheet(1);
        sheet.Cell("E17").GetValue<decimal>().Should().Be(100m);
        sheet.Cell("E18").GetString().Should().Be("Chưa có đơn giá");
        sheet.Cell("F18").IsEmpty().Should().BeTrue();

        // The project page reads the same two fields.
        var projectId = await WithDbAsync(db => db.Opportunities.Where(item => item.Id == oppId)
            .Select(item => item.OperationalProjectId!.Value).SingleAsync());
        var project = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}"));
        var projectItems = project.GetProperty("quotes")[0].GetProperty("items");
        projectItems[1].GetProperty("sheetName").GetString().Should().Be("CẤP THOÁT NƯỚC");
        projectItems[1].GetProperty("priceMissing").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Boq_WithoutApprovedProjectBoqOrWithCatalogOrManualLines_IsRejected()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var oppId = await CreateOpportunityAsync();
        var catalog = await CreateBoqRateCatalogAsync();

        (await Client.PostAsJsonAsync("/api/quotes", new { opportunityId = oppId, method = "Boq" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var boqId = await SeedApprovedProjectBoqAsync(oppId, ("BOQ-01", "Concrete", "m3", 1m, 100m));
        foreach (var payload in new object[]
        {
            new { opportunityId = oppId, method = "Boq", projectBoqRevisionId = boqId, materialRateCatalogId = catalog.CatalogId, pricingEffectiveDate = "2026-09-01" },
            new { opportunityId = oppId, method = "Boq", projectBoqRevisionId = boqId, items = new[] { new { name = "Wall", unit = "m2", quantity = 10m, unitPrice = 20m } } },
        })
        {
            var response = await Client.PostAsJsonAsync("/api/quotes", payload);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        foreach (var payload in new[]
        {
            new { areaSqm = 100.001m, unitPricePerSqm = 1_000_000m },
            new { areaSqm = 100m, unitPricePerSqm = 1_000_000.001m },
        })
        {
            (await Client.PostAsJsonAsync("/api/quotes", new
            {
                opportunityId = oppId,
                method = "UnitCost",
                payload.areaSqm,
                payload.unitPricePerSqm,
            })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        (await WithDbAsync(db => db.Quotes.CountAsync(quote => quote.OpportunityId == oppId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task ProjectBoqLookup_FollowsQuoteVisibility()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var oppId = await CreateOpportunityAsync();
        var boqId = await SeedApprovedProjectBoqAsync(oppId, ("BOQ-01", "Concrete", "m3", 1m, 100m));
        var quote = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = oppId,
            method = "Boq",
            projectBoqRevisionId = boqId,
        }));
        var quoteId = quote.GetProperty("id").GetInt32();

        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync($"/api/quotes/{quoteId}/project-boq")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/quotes/{quoteId}/project-boq")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        (await Client.GetAsync($"/api/quotes/{quoteId}/project-boq")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Boq_CreateRetryWithSameKey_DoesNotDuplicateQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var oppId = await CreateOpportunityAsync();
        var payload = new
        {
            opportunityId = oppId,
            method = "Boq",
            projectBoqRevisionId = await SeedApprovedProjectBoqAsync(oppId, ("WALL", "Wall", "m2", 10m, 20m)),
            discountPercent = 0m,
            vatPercent = 8m,
        };
        var key = $"nih-450-{Guid.NewGuid():N}";
        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
        {
            Content = JsonContent.Create(payload),
        };
        firstRequest.Headers.Add("Idempotency-Key", key);
        using var replayRequest = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
        {
            Content = JsonContent.Create(payload),
        };
        replayRequest.Headers.Add("Idempotency-Key", key);

        var first = await Client.SendAsync(firstRequest);
        var replay = await Client.SendAsync(replayRequest);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        var firstId = (await ReadJsonAsync(first)).GetProperty("id").GetInt32();
        var replayId = (await ReadJsonAsync(replay)).GetProperty("id").GetInt32();
        replayId.Should().Be(firstId);
        (await WithDbAsync(db => db.Quotes.CountAsync(quote => quote.OpportunityId == oppId)))
            .Should().Be(1);
    }

    [Fact]
    public async Task Sale_CannotCreateBoqForAnotherOwnersOpportunity()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var oppId = await CreateOpportunityAsync();
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var options = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/creation-options?opportunityId={oppId}"));
        options.GetProperty("opportunities").GetArrayLength().Should().Be(0);
        options.GetProperty("emptyReason").GetString().Should().Be("scope");

        var response = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = oppId,
            method = "Boq",
            items = new[] { new { name = "Wall", unit = "m2", quantity = 10m, unitPrice = 20m } },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_UnknownOpportunity_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var res = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = 999_999,
            method = "UnitCost",
            areaSqm = 10m,
            unitPricePerSqm = 1_000_000m,
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_RechecksCustomerProjectGateAndArchiveAfterLookup()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        var unrelatedOpportunityId = await CreateOpportunityAsync();
        var records = await WithDbAsync(db => db.Opportunities
            .Where(item => item.Id == opportunityId || item.Id == unrelatedOpportunityId)
            .ToDictionaryAsync(item => item.Id));
        var opportunity = records[opportunityId];
        var unrelated = records[unrelatedOpportunityId];
        var customerId = opportunity.CustomerId;
        var projectId = opportunity.OperationalProjectId;

        var options = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/creation-options?customerId={customerId}"));
        options.GetProperty("opportunities").EnumerateArray().Select(item => item.GetProperty("id").GetInt32())
            .Should().Equal(opportunityId);

        async Task CheckRejection(int? customer, int? project, HttpStatusCode status, string code)
        {
            using var response = await Client.PostAsJsonAsync("/api/quotes", new
            {
                opportunityId,
                customerId = customer,
                operationalProjectId = project,
                draftOnly = true,
            });
            response.StatusCode.Should().Be(status);
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
        }

        await CheckRejection(unrelated.CustomerId, projectId, HttpStatusCode.BadRequest, "QUOTE_OPPORTUNITY_SELECTION_MISMATCH");
        await CheckRejection(customerId, unrelated.OperationalProjectId, HttpStatusCode.BadRequest, "QUOTE_OPPORTUNITY_SELECTION_MISMATCH");
        await WithDbAsync(async db =>
        {
            var gate = await db.OpportunityAssessments.SingleAsync(row => row.OpportunityId == opportunityId);
            gate.Status = OpportunityAssessmentStatus.Draft;
            await db.SaveChangesAsync();
        });
        await CheckRejection(customerId, projectId, HttpStatusCode.BadRequest, OpportunityAssessmentService.GateRequiredCode);
        await PassGate1Async(opportunityId);
        await WithDbAsync(async db =>
        {
            var row = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            row.Stage = OpportunityStage.Lost;
            await db.SaveChangesAsync();
        });
        using var closed = await Client.PostAsJsonAsync("/api/quotes", new { opportunityId, customerId, draftOnly = true });
        closed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(closed)).GetProperty("message").GetString().Should().Contain("đã Thua");
        await WithDbAsync(async db =>
        {
            var row = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            row.Stage = OpportunityStage.Prospecting;
            row.OperationalProjectId = null;
            await db.SaveChangesAsync();
        });
        await CheckRejection(customerId, null, HttpStatusCode.BadRequest, "QUOTE_OPPORTUNITY_PROJECT_REQUIRED");
        await WithDbAsync(async db =>
        {
            var customer = await db.Customers.SingleAsync(item => item.Id == customerId);
            customer.ArchivedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        await CheckRejection(customerId, null, HttpStatusCode.Conflict, "CUSTOMER_ARCHIVE_PARENT");
        (await WithDbAsync(db => db.Quotes.AnyAsync(item => item.OpportunityId == opportunityId))).Should().BeFalse();
    }

    [Fact]
    public async Task CreationOptions_AndCreate_RejectAnOpportunityArchivedAfterLookup()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        var customerId = await WithDbAsync(db => db.Opportunities.Where(item => item.Id == opportunityId)
            .Select(item => item.CustomerId).SingleAsync());
        var url = $"/api/quotes/creation-options?customerId={customerId}";
        var before = await ReadJsonAsync(await Client.GetAsync(url));
        before.GetProperty("opportunities").GetArrayLength().Should().Be(1);

        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            opportunity.ArchivedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });

        var after = await ReadJsonAsync(await Client.GetAsync(url));
        after.GetProperty("opportunities").GetArrayLength().Should().Be(0);
        after.GetProperty("emptyReason").GetString().Should().Be("scope");
        using var rejected = await Client.PostAsJsonAsync("/api/quotes", new { opportunityId, customerId, draftOnly = true });
        rejected.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(rejected)).GetProperty("code").GetString().Should().Be(RecordArchiving.ArchivedCode);
    }

    [Fact]
    public async Task Create_ConcurrentRequestsWithDifferentKeys_OnlyCreateOneWinningQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            opportunity.Stage = OpportunityStage.Won;
            await db.SaveChangesAsync();
        });

        async Task<HttpStatusCode> SendAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
            {
                Content = JsonContent.Create(new { opportunityId, draftOnly = true }),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var response = await Client.SendAsync(request);
            return response.StatusCode;
        }

        var results = await Task.WhenAll(SendAsync(), SendAsync());
        results.Should().BeEquivalentTo(new[] { HttpStatusCode.Created, HttpStatusCode.BadRequest });
        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(item => item.OpportunityId == opportunityId);
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            opportunity.WonQuoteId.Should().Be(quote.Id);
        });
    }

    [Fact]
    public async Task Create_ForWonOpportunity_LinksWinningQuoteAndRejectsSecondQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var oppId = await CreateOpportunityAsync();
        var rateCatalogId = await CreateRateCatalogAsync(8_000_000m);
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == oppId);
            opportunity.Stage = OpportunityStage.Won;
            opportunity.ClosedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });

        var payload = new
        {
            opportunityId = oppId,
            ownerUserId = await UserIdAsync("SALE"),
            method = "UnitCost",
            type = "Construction",
            expectedCost = 0m,
            areaSqm = 50m,
            unitPricePerSqm = 8_000_000m,
            materialRateCatalogId = rateCatalogId,
            pricingEffectiveDate = "2026-09-01",
            discountPercent = 0m,
            vatPercent = 8m,
        };
        var created = await Client.PostAsJsonAsync("/api/quotes", payload);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var quoteId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        await WithDbAsync(db => QuoteApprovalTestHelper.MakeOwnerTheCreatorAsync(db, quoteId));

        var opportunity = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{oppId}"));
        opportunity.GetProperty("wonQuoteId").GetInt32().Should().Be(quoteId);

        (await Client.PostAsJsonAsync("/api/quotes", payload))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // NC-03: the winning quote still goes through internal approval so a contract can use it.
        var submitted = await SubmitWithApprovalAsync(quoteId);
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        (await ReadJsonAsync(submitted)).GetProperty("status").GetString().Should().Be("PendingApproval");
    }

    [Fact]
    public async Task Submit_RequiresApprovalEmailPreviewAndSelectedApprover()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();

        var response = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new { });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
            .GetProperty("status").GetString().Should().Be("Draft");
    }

    [Fact]
    public async Task Submit_QueuesRenderedEmailAndRestrictsDecisionToSelectedApprover()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var approvers = await QuoteApprovalTestHelper.ApproverIdsAsync(Client, quoteId, QuoteApprovalTestHelper.DefaultApprovers);
        var rowVersion = quote.GetProperty("rowVersion").GetString();

        var previewResponse = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserIds = approvers, rowVersion });
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var preview = await ReadJsonAsync(previewResponse);
        preview.GetProperty("subject").GetString().Should().Contain(quote.GetProperty("code").GetString());
        preview.GetProperty("body").GetString().Should().Contain($"/admin/quotes/{quoteId}");

        var submitted = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserIds = approvers,
            previewToken = preview.GetProperty("previewToken").GetString(),
            rowVersion,
        });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(submitted)).GetProperty("approvalApproverUserId").GetInt32().Should().Be(approvers[0]);
        (await WithDbAsync(db => db.ApprovalEmails.CountAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId))).Should().Be(1);

        // The sender holds no approval permission, so they cannot decide their own quote.
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", new { }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId)))
            .ApprovalApproverUserId.Should().Be(approvers[1]);
    }

    [Fact]
    public async Task QuoteApproval_DefaultFlow_ListsPeopleForBothStepsAndRunsKinhDoanhThenTheBoard()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var sale = await UserIdAsync("SALE");
        var crmHead = await UserIdAsync("DEPT_HEAD:CRM");
        var board = await UserIdAsync("BGD");
        var procurementHead = await UserIdAsync("DEPT_HEAD:PROCUREMENT");

        // Step 1 asks for the head of the CRM department; step 2 for the Board.
        var chain = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-chain")))
            .EnumerateArray().ToList();
        chain.Select(step => step.GetProperty("name").GetString()).Should().Equal("Phòng Kinh doanh kiểm tra", "Ban Giám đốc phê duyệt");
        IEnumerable<int> Candidates(int step) =>
            chain[step].GetProperty("candidates").EnumerateArray().Select(item => item.GetProperty("id").GetInt32());
        Candidates(0).Should().Contain(crmHead);
        Candidates(0).Should().NotContain([sale, procurementHead, board], "the sender, another department and the Board are not step 1");
        Candidates(1).Should().Contain(board);
        Candidates(1).Should().NotContain([sale, crmHead, procurementHead]);
        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-candidates")))
            .EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).Should().Equal(Candidates(0));

        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        var waiting = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        waiting.Status.Should().Be(QuoteStatus.PendingApproval);
        waiting.ApprovalApproverUserId.Should().Be(crmHead);
        (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        var atBoard = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        atBoard.Status.Should().Be(QuoteStatus.PendingApproval);
        atBoard.ApprovalApproverUserId.Should().Be(board);
        atBoard.ApprovalStepIndex.Should().Be(1);
        (await DecideAsAsync("BGD", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);

        var approved = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        approved.Status.Should().Be(QuoteStatus.Approved);
        approved.ApprovedByUserId.Should().Be(board);
        (await WithDbAsync(db => db.QuoteApprovalLogs.AsNoTracking().Where(log => log.QuoteId == quoteId &&
                (log.Action == QuoteWorkflowAction.ApproveStep || log.Action == QuoteWorkflowAction.Approve))
            .OrderBy(log => log.Id).Select(log => new { log.Action, log.ByUserId }).ToListAsync()))
            .Should().Equal(
                new { Action = QuoteWorkflowAction.ApproveStep, ByUserId = (int?)crmHead },
                new { Action = QuoteWorkflowAction.Approve, ByUserId = (int?)board });
    }

    [Fact]
    public async Task QuoteApproval_ApproverWithoutEmail_IsNamedInTheChain_ButCannotBeSentTo()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var crmHead = await UserIdAsync("DEPT_HEAD:CRM");
        var board = await UserIdAsync("BGD");
        var email = await WithDbAsync(db => db.Users.Where(u => u.Id == crmHead).Select(u => u.Email).SingleAsync());
        async Task SetEmailAsync(string? value) => await WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(u => u.Id == crmHead)).Email = value!;
            await db.SaveChangesAsync();
        });
        try
        {
            await SetEmailAsync("");

            // Listed with no address so the screen can name them (FR-042); the single-step list stays sendable only.
            var chain = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-chain")))
                .EnumerateArray().ToList();
            var listed = chain[0].GetProperty("candidates").EnumerateArray()
                .Single(item => item.GetProperty("id").GetInt32() == crmHead);
            listed.GetProperty("email").GetString().Should().BeNullOrEmpty();
            (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-candidates")))
                .EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).Should().NotContain(crmHead);

            var preview = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
                new { approverUserIds = new[] { crmHead, board }, rowVersion = await QuoteRowVersionAsync(quoteId) });

            preview.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(preview);
            body.GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_MISSING");
            body.GetProperty("people").EnumerateArray().Select(person => person.GetProperty("userId").GetInt32())
                .Should().Equal(crmHead);
            (await WithDbAsync(db => db.Quotes.AsNoTracking().Where(q => q.Id == quoteId).Select(q => q.Status).SingleAsync()))
                .Should().Be(QuoteStatus.Draft);
        }
        finally
        {
            await SetEmailAsync(email);
        }
    }

    [Fact]
    public async Task QuoteApproval_OutOfTurnAndOutsiders_AreRefusedWithTheirCodes_AndTheQuoteDoesNotChange()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        var before = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        var logsBefore = await WithDbAsync(db => db.QuoteApprovalLogs.CountAsync(log => log.QuoteId == quoteId));

        // The Board is chosen for step 2, so it is told to wait; it does not decide step 1.
        foreach (var action in new[] { "approve", "reject-internal" })
        {
            var early = await DecideAsAsync("BGD", quoteId, action, "Chờ bước 1");
            early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var earlyBody = await ReadJsonAsync(early);
            earlyBody.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_NOT_YOUR_TURN");
            earlyBody.GetProperty("params").GetProperty("current").GetInt32().Should().Be(1);
            earlyBody.GetProperty("params").GetProperty("total").GetInt32().Should().Be(2);

            // The Procurement head holds the permission but is not in this flow.
            var outsider = await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, action, "Không thuộc luồng");
            outsider.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(outsider)).GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_NOT_CHOSEN");
        }

        var after = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        (after.Status, after.ApprovalApproverUserId, after.ApprovalStepIndex, after.ApprovalStepsJson)
            .Should().Be((QuoteStatus.PendingApproval, before.ApprovalApproverUserId, before.ApprovalStepIndex, before.ApprovalStepsJson));
        (await WithDbAsync(db => db.QuoteApprovalLogs.CountAsync(log => log.QuoteId == quoteId))).Should().Be(logsBefore);
    }

    [Fact]
    public async Task Submit_RejectsAnApproverWhoIsNotEligibleForTheStep_AndKeepsTheQuoteADraft()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var approvers = await QuoteApprovalTestHelper.ApproverIdsAsync(Client, quoteId, QuoteApprovalTestHelper.DefaultApprovers);
        var rowVersion = (await QuoteRowVersionAsync(quoteId))!;
        var sale = await UserIdAsync("SALE");

        // Step 1: the sender, the Procurement head (another department) and the Board are refused.
        // Step 2: the Kinh doanh head is refused, and so is a step left unchosen.
        foreach (var (people, code, step) in new (int[] People, string Code, int Step)[]
        {
            ([sale, approvers[1]], "QUOTE_APPROVAL_STEP_INVALID_APPROVER", 1),
            ([await UserIdAsync("DEPT_HEAD:PROCUREMENT"), approvers[1]], "QUOTE_APPROVAL_STEP_INVALID_APPROVER", 1),
            ([approvers[1], approvers[1]], "QUOTE_APPROVAL_STEP_INVALID_APPROVER", 1),
            ([approvers[0], approvers[0]], "QUOTE_APPROVAL_STEP_INVALID_APPROVER", 2),
            ([approvers[0]], "QUOTE_APPROVAL_STEP_UNCHOSEN", 2),
        })
        {
            using var response = await QuoteApprovalTestHelper.SubmitToAsync(Client, quoteId, rowVersion, people);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(response);
            body.GetProperty("code").GetString().Should().Be(code);
            body.GetProperty("params").GetProperty("step").GetInt32().Should().Be(step);
        }

        var quote = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        quote.Status.Should().Be(QuoteStatus.Draft);
        quote.ApprovalStepsJson.Should().BeNull();
        (await WithDbAsync(db => db.ApprovalEmails.CountAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId))).Should().Be(0);
    }

    [Fact]
    public async Task QuoteApproval_StaffGrantedApproval_JoinStepOne_ButTheSenderIsNeverInTheChain()
    {
        await WithDbAsync(db => QuoteApprovalTestHelper.SetSaleMayApproveAsync(db, true));
        var secondSale = await WithDbAsync(db => PendingApprovalFixture.StandInAsync(db, "SALE"));
        try
        {
            var sale = await UserIdAsync("SALE");
            var crmHead = await UserIdAsync("DEPT_HEAD:CRM");
            var board = await UserIdAsync("BGD");
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, secondSale.Phone, TestDataSeeder.DefaultPassword));
            var quoteId = await CreateQuoteAsync();

            // A salesperson whose role may approve is offered at step 1; the sender (who owns the quote) is not.
            var chain = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-chain")))
                .EnumerateArray().ToList();
            var stepOne = chain[0].GetProperty("candidates").EnumerateArray()
                .Select(item => item.GetProperty("id").GetInt32()).ToList();
            stepOne.Should().Contain([sale, crmHead]);
            stepOne.Should().NotContain(secondSale.Id);
            (await QuoteApprovalTestHelper.SubmitToAsync(Client, quoteId, (await QuoteRowVersionAsync(quoteId))!, sale, board))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            // As if the sender were named for the step: they still cannot decide their own quote.
            await WithDbAsync(async db =>
            {
                (await db.Quotes.SingleAsync(q => q.Id == quoteId)).ApprovalApproverUserId = secondSale.Id;
                return await db.SaveChangesAsync();
            });
            var own = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", new { note = "Duyệt báo giá của mình" });
            own.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(own)).GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_AUTHOR");
            (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).Status
                .Should().Be(QuoteStatus.PendingApproval);

            // The colleague chosen at step 1 decides it like the head would.
            await WithDbAsync(async db =>
            {
                (await db.Quotes.SingleAsync(q => q.Id == quoteId)).ApprovalApproverUserId = sale;
                return await db.SaveChangesAsync();
            });
            (await DecideAsAsync("SALE", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await DecideAsAsync("BGD", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).Status
                .Should().Be(QuoteStatus.Approved);
        }
        finally
        {
            await WithDbAsync(db => QuoteApprovalTestHelper.SetSaleMayApproveAsync(db, false));
            await SetUserActiveAsync(secondSale.Id, false);
        }
    }

    [Fact]
    public async Task QuoteApproval_SomeoneWhoMayApproveButNotSeeTheQuote_LearnsNothingFromARefusal()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        await WithDbAsync(db => QuoteApprovalTestHelper.SetSaleMayApproveAsync(db, true));
        var stranger = await WithDbAsync(db => PendingApprovalFixture.StandInAsync(db, "SALE"));
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, stranger.Phone, TestDataSeeder.DefaultPassword));
            foreach (var action in new[] { "approve", "reject-internal" })
            {
                var refused = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/{action}", new { note = "Không thuộc luồng" });
                // The same answer as opening the quote: no approver name, no step.
                refused.StatusCode.Should().Be(HttpStatusCode.NotFound);
            }
            (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).Status
                .Should().Be(QuoteStatus.PendingApproval);
        }
        finally
        {
            await WithDbAsync(db => QuoteApprovalTestHelper.SetSaleMayApproveAsync(db, false));
            await SetUserActiveAsync(stranger.Id, false);
        }
    }

    [Fact]
    public async Task QuoteApproval_OwnerWhoBecomesTheStepApproverWhileWaiting_CannotDecideTheirOwnQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        var crmHead = await UserIdAsync("DEPT_HEAD:CRM");
        // The quote is handed to the chosen Kinh doanh head while it waits (the owner changes).
        await WithDbAsync(async db =>
        {
            (await db.Quotes.SingleAsync(q => q.Id == quoteId)).OwnerUserId = crmHead;
            return await db.SaveChangesAsync();
        });
        var before = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));

        foreach (var action in new[] { "approve", "reject-internal" })
        {
            var response = await DecideAsAsync("DEPT_HEAD:CRM", quoteId, action, "Báo giá của chính tôi");
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(response);
            body.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_AUTHOR");
            body.GetProperty("params").EnumerateObject().Should().BeEmpty();
        }

        var after = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        (after.Status, after.ApprovalApproverUserId, after.ApprovalStepIndex).Should()
            .Be((QuoteStatus.PendingApproval, before.ApprovalApproverUserId, before.ApprovalStepIndex));
        (await WithDbAsync(db => db.QuoteApprovalLogs.AnyAsync(log => log.QuoteId == quoteId &&
            (log.Action == QuoteWorkflowAction.ApproveStep || log.Action == QuoteWorkflowAction.RejectInternal))))
            .Should().BeFalse();

        // The quote is not stuck: it says its approver cannot decide, and can be taken back.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
            .GetProperty("approvalApproverAvailable").GetBoolean().Should().BeFalse();
        var withdrawn = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval",
            new { rowVersion = await QuoteRowVersionAsync(quoteId) });
        withdrawn.StatusCode.Should().Be(HttpStatusCode.OK, await withdrawn.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task QuoteApproval_NextApproverWhoBecomesTheOwner_IsNotHandedTheQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        var board = await UserIdAsync("BGD");
        await WithDbAsync(async db =>
        {
            (await db.Quotes.SingleAsync(q => q.Id == quoteId)).OwnerUserId = board;
            return await db.SaveChangesAsync();
        });

        var response = await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("QUOTE_NEXT_APPROVER_UNAVAILABLE");
        (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId)))
            .ApprovalStepIndex.Should().Be(0);
    }

    // ---- The quote approval chain follows Cấu hình → Luồng duyệt (quotes / approve) ----

    [Fact]
    public async Task QuoteApproval_FollowsTheConfiguredChain_StepByStep() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(CrmHeadRole, BoardRole)).EnsureSuccessStatusCode();
        var procurement = await UserIdAsync("DEPT_HEAD:CRM");
        var admin = await UserIdAsync("BGD");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();

        // The sender sees each step with the people who may approve it.
        var chain = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-chain")))
            .EnumerateArray().ToList();
        chain.Select(step => step.GetProperty("name").GetString()).Should().Equal("Bước 1", "Bước 2");
        chain[1].GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("id").GetInt32())
            .Should().Contain(admin);

        // Negative: people in the wrong order, or a step left without anyone.
        (await SubmitWithChainAsync(quoteId, admin, procurement)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SubmitWithChainAsync(quoteId, procurement)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SubmitWithChainAsync(quoteId, procurement, admin)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Negative: the second step's approver cannot decide before the first, and is told whose turn it is.
        var early = await DecideAsAsync("BGD", quoteId, "approve");
        early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var earlyBody = await ReadJsonAsync(early);
        earlyBody.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_NOT_YOUR_TURN");
        earlyBody.GetProperty("params").GetProperty("current").GetInt32().Should().Be(1);
        earlyBody.GetProperty("params").GetProperty("total").GetInt32().Should().Be(2);
        (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        var waiting = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        waiting.Status.Should().Be(QuoteStatus.PendingApproval);
        waiting.ApprovalApproverUserId.Should().Be(admin);
        waiting.ApprovalStepIndex.Should().Be(1);
        (await WithDbAsync(db => db.ApprovalEmails.CountAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId &&
            e.ToUserId == admin && e.Kind == ApprovalEmail.KindRequest))).Should().Be(1, "the next approver is asked by email");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var shown = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        shown.GetProperty("approvalSteps").EnumerateArray().Select(step => step.GetProperty("state").GetString())
            .Should().Equal("Approved", "Current");

        // The administrator applies another chain while the quote waits: the quote keeps
        // the chain it was sent with.
        (await SaveQuoteWorkflowAsync(CrmHeadRole)).EnsureSuccessStatusCode();
        (await DecideAsAsync("BGD", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        var approved = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        approved.Status.Should().Be(QuoteStatus.Approved);
        approved.ApprovedByUserId.Should().Be(admin);
        // History records the first step apart from the approval of the quote.
        (await WithDbAsync(db => db.QuoteApprovalLogs.AsNoTracking().Where(log => log.QuoteId == quoteId &&
                (log.Action == QuoteWorkflowAction.ApproveStep || log.Action == QuoteWorkflowAction.Approve))
            .OrderBy(log => log.Id).Select(log => log.Action).ToListAsync()))
            .Should().Equal(QuoteWorkflowAction.ApproveStep, QuoteWorkflowAction.Approve);
    });

    [Fact]
    public async Task QuoteApproval_RejectedAtALaterStep_GoesBackToSalesWithoutTheChain() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(CrmHeadRole, BoardRole)).EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:CRM"), await UserIdAsync("BGD")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await DecideAsAsync("BGD", quoteId, "reject-internal", "Thiếu chi phí vận chuyển thép"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var rejected = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        rejected.Status.Should().Be(QuoteStatus.Draft);
        rejected.ApprovalApproverUserId.Should().BeNull();
        rejected.ApprovalStepsJson.Should().BeNull();
        rejected.ApprovalStepIndex.Should().BeNull();
        // The chain ended, so its members no longer have a reason to see the quote.
        (await WithDbAsync(db => db.QuoteChainApprovers.CountAsync(item => item.QuoteId == quoteId)))
            .Should().Be(0);
    });

    [Fact]
    public async Task QuoteApproval_OnePersonApprovesOneStep() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(CrmHeadRole, CrmHeadRole))
            .EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var procurement = await UserIdAsync("DEPT_HEAD:CRM");

        var response = await SubmitWithChainAsync(quoteId, procurement, procurement);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Mỗi người chỉ duyệt một bước");
    });

    [Fact]
    public async Task QuoteWorkflow_CannotUseARoleThatDoesNotExist() => await WithQuoteWorkflowAsync(async () =>
    {
        var response = await SaveQuoteWorkflowAsync(CrmHeadRole, "NO_SUCH_ROLE");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("WORKFLOW_STEP_ROLE_INVALID");
    });

    [Fact]
    public async Task Return_WithoutAReason_IsRefusedAtBothSteps_AndNothingChanges()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);

        async Task<(QuoteStatus, int?, int?, string?, int, int, int, int)> Snapshot()
        {
            var quote = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
            return (quote.Status, quote.ApprovalApproverUserId, quote.ApprovalStepIndex, quote.ApprovalStepsJson,
                await WithDbAsync(db => db.QuoteApprovalLogs.CountAsync(log => log.QuoteId == quoteId)),
                await WithDbAsync(db => db.QuoteChainApprovers.CountAsync(item => item.QuoteId == quoteId)),
                await WithDbAsync(db => db.ApprovalEmails.CountAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId && e.Kind == ApprovalEmail.KindResult)),
                await WithDbAsync(db => db.Notifications.CountAsync(n => n.TemplateCode == "quote.returned" && n.RefEntityId == quoteId)));
        }

        foreach (var role in QuoteApprovalTestHelper.DefaultApprovers)
        {
            var before = await Snapshot();
            foreach (var note in new string?[] { null, "", "   " })
            {
                var response = await DecideAsAsync(role, quoteId, "reject-internal", note);
                response.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"{role} returned without a reason");
                var body = await ReadJsonAsync(response);
                body.GetProperty("code").GetString().Should().Be("QUOTE_RETURN_REASON_REQUIRED");
                body.GetProperty("message").GetString().Should().Contain("lý do");
                body.GetProperty("params").EnumerateObject().Should().BeEmpty();
            }
            (await Snapshot()).Should().Be(before, $"{role} gave no reason, so the quote stays as it was");
            // Step 1 passes it on, so the same refusal is proven for the Board at step 2.
            if (role == "DEPT_HEAD:CRM")
                (await DecideAsAsync(role, quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Theory]
    [InlineData("DEPT_HEAD:CRM")]
    [InlineData("BGD")]
    public async Task Return_WithAReason_GoesBackToDraft_KeepsTheReason_AndTellsOnlyTheSender(string returnedBy)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        if (returnedBy == "BGD")
            (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        var sale = await UserIdAsync("SALE");
        var returner = await UserIdAsync(returnedBy);
        const string reason = "Thiếu điều khoản thanh toán.";

        var response = await DecideAsAsync(returnedBy, quoteId, "reject-internal", reason);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("status").GetString().Should().Be("Draft");
        var quote = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        quote.Status.Should().Be(QuoteStatus.Draft);
        quote.ApprovalApproverUserId.Should().BeNull();
        quote.ApprovalStepsJson.Should().BeNull();
        quote.SubmittedByUserId.Should().BeNull();
        var log = await WithDbAsync(db => db.QuoteApprovalLogs.AsNoTracking()
            .SingleAsync(item => item.QuoteId == quoteId && item.Action == QuoteWorkflowAction.RejectInternal));
        log.Note.Should().Be(reason);
        log.ByUserId.Should().Be(returner);

        // The person who sent it is told in the app, once, with a link to the quote. This test database
        // seeds no translations, so the rendered reason is proven in QuoteServiceTests.
        var notices = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(n => n.TemplateCode == "quote.returned" && n.RefEntityId == quoteId).ToListAsync());
        var notice = notices.Should().ContainSingle().Subject;
        notice.UserId.Should().Be(sale);
        notice.RefEntityType.Should().Be("Quote");
        notice.LinkUrl.Should().Be($"/admin/quotes/{quoteId}");
        (await WithDbAsync(db => db.ApprovalEmails.AnyAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId && e.Kind == ApprovalEmail.KindResult)))
            .Should().BeTrue("the decision email still goes out");
    }

    /// <summary>
    /// A quote waiting when this release is deployed: sent to the Procurement head alone, either with the
    /// old one-step list or, older still, with no list at all.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QuoteApproval_SentBeforeTheTwoStepFlow_IsStillDecidedByItsProcurementManager(bool withOneStepList)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var sale = await UserIdAsync("SALE");
        var procurement = await UserIdAsync("DEPT_HEAD:PROCUREMENT");
        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(q => q.Id == quoteId);
            quote.Status = QuoteStatus.PendingApproval;
            quote.SubmittedAt = DateTime.UtcNow;
            quote.SubmittedByUserId = sale;
            quote.ApprovalApproverUserId = procurement;
            quote.ApprovalStepsJson = withOneStepList
                ? QuoteApprovalChain.Write([new QuoteApprovalStep(1, "Trưởng phòng Cung ứng được chọn duyệt",
                    NihomeBackend.Models.Rbac.DefaultApproverRules.ProcurementHead.Key, 24, procurement, "Trưởng phòng Cung ứng", DateTime.UtcNow, null)])
                : null;
            quote.ApprovalStepIndex = withOneStepList ? 0 : null;
            return await db.SaveChangesAsync();
        });

        // The people of the new flow were not chosen for this quote, so they are refused.
        foreach (var role in new[] { "DEPT_HEAD:CRM", "BGD" })
        {
            var refused = await DecideAsAsync(role, quoteId, "approve");
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().BeOneOf(
                "QUOTE_APPROVAL_NOT_CHOSEN", "QUOTE_APPROVAL_NOT_YOUR_TURN");
        }
        (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).Status
            .Should().Be(QuoteStatus.PendingApproval);

        (await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        var approved = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        approved.Status.Should().Be(QuoteStatus.Approved);
        approved.ApprovedByUserId.Should().Be(procurement);
    }

    [Fact]
    public async Task QuoteApproval_WhenTheWorkflowIsTurnedOff_SendsThroughTheTwoStepFallback() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(BoardRole)).EnsureSuccessStatusCode();
        await WithDbAsync(async db =>
        {
            (await db.WorkflowConfigs.SingleAsync(item => item.Module == "quotes" && item.Action == "approve")).IsActive = false;
            return await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();

        var chain = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-chain")))
            .EnumerateArray().ToList();
        chain.Select(step => step.GetProperty("name").GetString()).Should().Equal("Phòng Kinh doanh kiểm tra", "Ban Giám đốc phê duyệt");
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);

        var steps = QuoteApprovalChain.Read((await WithDbAsync(db =>
            db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).ApprovalStepsJson);
        steps.Select(step => (step.RuleKey, step.SlaHours)).Should().Equal((DefaultApproverRules.CrmHead.Key, 24), (DefaultApproverRules.Board.Key, 48));
        steps.Select(step => step.ApproverUserId).Should()
            .Equal(await UserIdAsync("DEPT_HEAD:CRM"), await UserIdAsync("BGD"));
    });

    [Fact]
    public async Task QuoteApproval_NextApproverNoLongerEligible_StopsTheHandOverAndSaysWhatToDo() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(CrmHeadRole, BoardRole)).EnsureSuccessStatusCode();
        var admin = await UserIdAsync("BGD");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:CRM"), admin))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await WithUserInactiveAsync(admin, async () =>
        {
            // The quote says so before anyone decides.
            var shown = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
            var steps = shown.GetProperty("approvalSteps").EnumerateArray().ToList();
            steps[0].GetProperty("available").GetBoolean().Should().BeTrue();
            steps[1].GetProperty("available").GetBoolean().Should().BeFalse();

            // Negative: step 1 cannot hand the quote to someone who cannot decide it.
            var approve = await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve");
            approve.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(approve);
            body.GetProperty("code").GetString().Should().Be("QUOTE_NEXT_APPROVER_UNAVAILABLE");
            body.GetProperty("params").GetProperty("step").GetInt32().Should().Be(2);
            var waiting = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
            waiting.ApprovalStepIndex.Should().Be(0, "the quote stays with step 1");
            (await WithDbAsync(db => db.ApprovalEmails.CountAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId && e.ToUserId == admin)))
                .Should().Be(0, "no request goes to someone who cannot decide");

            // The way out: step 1 rejects, and Sales can send it again with someone else.
            (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "reject-internal", "Người duyệt bước 2 đã nghỉ việc"))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).Status
                .Should().Be(QuoteStatus.Draft);
        });
    });

    [Fact]
    public async Task QuoteApproval_WaitingQuote_IsLockedAndSalesWithdrawsItAtAnyTime()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var draftVersion = await QuoteRowVersionAsync(quoteId);
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Negative: a page out of date is told to reload, not judged on the quote as it is now.
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval", new { rowVersion = draftVersion }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        // Negative: without the version the user saw, nothing is withdrawn.
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval", new { }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // Negative: what the approvers decide cannot change under them.
        var edit = new
        {
            areaSqm = 200m,
            unitPricePerSqm = 5_000_000m,
            discountPercent = 0m,
            vatPercent = 8m,
        };
        var locked = await Client.PutAsJsonAsync($"/api/quotes/{quoteId}", edit);
        locked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(locked)).GetProperty("code").GetString().Should().Be("QUOTE_PENDING_LOCKED");

        // Sales takes it back while the chosen approver can still decide.
        var withdrawn = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval",
            new { note = "Khách đổi phạm vi công việc", rowVersion = await QuoteRowVersionAsync(quoteId) });
        withdrawn.StatusCode.Should().Be(HttpStatusCode.OK, await withdrawn.Content.ReadAsStringAsync());
        var quote = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        quote.Status.Should().Be(QuoteStatus.Draft);
        quote.ApprovalApproverUserId.Should().BeNull();
        quote.ApprovalStepsJson.Should().BeNull();
        (await WithDbAsync(db => db.QuoteApprovalLogs.AnyAsync(log => log.QuoteId == quoteId &&
            log.Action == QuoteWorkflowAction.WithdrawApproval &&
            log.Note == "Khách đổi phạm vi công việc"))).Should().BeTrue();
        // Taking a quote back is not a return: no "returned" notice for anyone.
        (await WithDbAsync(db => db.Notifications.CountAsync(n =>
            n.TemplateCode == "quote.returned" && n.RefEntityId == quoteId))).Should().Be(0);

        // Back at work with the old page open: they are told the quote is no longer waiting,
        // not that they lost their role.
        var late = await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve");
        late.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(late)).GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_NOT_PENDING");
        // The quote is a draft again, so the same edit now goes through for its owner.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.PutAsJsonAsync($"/api/quotes/{quoteId}", new
        {
            edit.areaSqm,
            edit.unitPricePerSqm,
            edit.discountPercent,
            edit.vatPercent,
            rowVersion = await QuoteRowVersionAsync(quoteId),
        })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task QuoteApproval_EveryoneInTheChain_SeesTheQuote_WithoutSeeingAllQuotes() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(CrmHeadRole, BoardRole)).EnsureSuccessStatusCode();
        await WithoutViewAllAsync(async () =>
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var quoteId = await CreateQuoteAsync();
            (await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:CRM"), await UserIdAsync("BGD")))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await WithDbAsync(db => db.QuoteChainApprovers.Where(item => item.QuoteId == quoteId)
                    .Select(item => item.UserId).OrderBy(id => id).ToListAsync()))
                .Should().BeEquivalentTo(new[] { await UserIdAsync("DEPT_HEAD:CRM"), await UserIdAsync("BGD") });

            // Step 1 already approved and the quote moved on: it still opens and lists for them.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
            (await Client.GetAsync($"/api/quotes/{quoteId}")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await Client.GetAsync($"/api/quotes/{quoteId}/project-boq")).StatusCode.Should().Be(HttpStatusCode.OK);
            // What they need to decide: earlier versions and the quote's documents.
            (await Client.GetAsync($"/api/quotes/{quoteId}/versions")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await Client.GetAsync($"/api/quotes/{quoteId}/documents")).StatusCode.Should().Be(HttpStatusCode.OK);
            var listed = await ReadJsonAsync(await Client.GetAsync("/api/quotes?pageSize=200"));
            listed.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt32())
                .Should().Contain(quoteId);
        });
    });

    [Fact]
    public async Task QuoteApproval_PersonInTwoSteps_IsNamed() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(CrmHeadRole, CrmHeadRole))
            .EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var procurement = await UserIdAsync("DEPT_HEAD:CRM");

        var body = await ReadJsonAsync(await SubmitWithChainAsync(quoteId, procurement, procurement));

        body.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_PERSON_TWICE");
        body.GetProperty("params").GetProperty("name").GetString().Should().NotBeNullOrWhiteSpace();
    });

    [Fact]
    public async Task QuoteWorkflow_WithAStepNobodyHolds_ShowsItAndBlocksTheSend() => await WithQuoteWorkflowAsync(async () =>
    {
        // A role nobody has been given: step 2 has no one to pick.
        await WithDbAsync(async db =>
        {
            db.Roles.Add(new Role { Code = EmptyRoleCode, Name = "Vai trò chưa có ai" });
            return await db.SaveChangesAsync();
        });
        try
        {
            (await SaveQuoteWorkflowAsync(CrmHeadRole, EmptyRoleCode)).EnsureSuccessStatusCode();
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            var quoteWorkflow = (await ReadJsonAsync(await Client.GetAsync("/api/workflows?includeInactive=true")))
                .EnumerateArray().Single(item => item.GetProperty("module").GetString() == "quotes" &&
                    item.GetProperty("action").GetString() == "approve");
            var issue = quoteWorkflow.GetProperty("stepIssues").EnumerateArray().Single();
            issue.GetProperty("order").GetInt32().Should().Be(2);
            issue.GetProperty("issue").GetString().Should().Be("NoHolder");

            // Sales hears the same at submission, with the step and its name.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var quoteId = await CreateQuoteAsync();
            var body = await ReadJsonAsync(await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:CRM")));
            body.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_STEP_NO_APPROVER");
            body.GetProperty("params").GetProperty("step").GetInt32().Should().Be(2);
            body.GetProperty("params").GetProperty("stepName").GetString().Should().Be("Bước 2");
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                db.Roles.RemoveRange(db.Roles.Where(role => role.Code == EmptyRoleCode));
                return await db.SaveChangesAsync();
            });
        }
    });

    private const string EmptyRoleCode = "TEST_EMPTY_ROLE";

    private async Task<string?> QuoteRowVersionAsync(int quoteId) =>
        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"))).GetProperty("rowVersion").GetString();

    private Task<int> SetUserEmailAsync(int userId, string email) => WithDbAsync(async db =>
    {
        (await db.Users.SingleAsync(user => user.Id == userId)).Email = email;
        return await db.SaveChangesAsync();
    });

    /// <summary>Runs a test while the user is deactivated, then turns them back on.</summary>
    private async Task WithUserInactiveAsync(int userId, Func<Task> test)
    {
        await SetUserActiveAsync(userId, false);
        try { await test(); }
        finally { await SetUserActiveAsync(userId, true); }
    }

    private Task<int> SetUserActiveAsync(int userId, bool active) => WithDbAsync(async db =>
    {
        (await db.Users.SingleAsync(user => user.Id == userId)).IsActive = active;
        return await db.SaveChangesAsync();
    });

    /// <summary>Runs a test while no role can see every quote, then gives the grants back.</summary>
    private async Task WithoutViewAllAsync(Func<Task> test)
    {
        var revoked = await WithDbAsync(db => PermissionGrantTestHelper.RevokeAsync(db, "crm.quotes", "view.all"));
        try { await test(); }
        finally
        {
            await WithDbAsync(async db =>
            {
                await PermissionGrantTestHelper.RestoreAsync(db, revoked);
                return 0;
            });
        }
    }

    /// <summary>Runs a test that changes the shared quote workflow, then puts it back.</summary>
    private async Task WithQuoteWorkflowAsync(Func<Task> test)
    {
        var original = await WithDbAsync(db => db.WorkflowConfigs.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Module == "quotes" && item.Action == "approve"));
        try
        {
            await test();
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                var current = await db.WorkflowConfigs
                    .SingleOrDefaultAsync(item => item.Module == "quotes" && item.Action == "approve");
                if (current is not null && original is null)
                    db.WorkflowConfigs.Remove(current);
                else if (current is not null && original is not null)
                    db.Entry(current).CurrentValues.SetValues(original);
                return await db.SaveChangesAsync();
            });
        }
    }

    private const string CrmHeadRole = "DEPT_HEAD:CRM";
    private const string BoardRole = "BGD";

    private async Task<HttpResponseMessage> SaveQuoteWorkflowAsync(params string[] roles)
    {
        var prior = Client.DefaultRequestHeaders.Authorization;
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            var body = new
            {
                module = "quotes",
                action = "approve",
                name = "Duyệt báo giá",
                description = "Chuỗi duyệt báo giá kiểm thử",
                isActive = true,
                sortOrder = 10,
                steps = roles.Select((role, index) => new
                {
                    order = index + 1,
                    name = $"Bước {index + 1}",
                    approverRoles = new[] { role },
                    slaHours = 24,
                }).ToArray(),
            };
            var existing = await WithDbAsync(db => db.WorkflowConfigs.AsNoTracking()
                .Where(item => item.Module == "quotes" && item.Action == "approve")
                .Select(item => (int?)item.Id).SingleOrDefaultAsync());
            return existing is int id
                ? await Client.PutAsJsonAsync($"/api/workflows/{id}", body)
                : await Client.PostAsJsonAsync("/api/workflows", body);
        }
        finally { Client.DefaultRequestHeaders.Authorization = prior; }
    }

    private Task<int> UserIdAsync(string roleCode)
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode.GetValueOrDefault(roleCode);
        return WithDbAsync(db => db.Users.AsNoTracking()
            .Where(user => phone != null
                ? user.PhoneNumber == phone
                : user.RoleEntity != null && user.RoleEntity.Code == roleCode)
            .Select(user => user.Id).FirstAsync());
    }

    /// <summary>Previews and sends the quote for approval with one chosen person per step.</summary>
    private async Task<HttpResponseMessage> SubmitWithChainAsync(int quoteId, params int[] approverUserIds)
    {
        var rowVersion = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
            .GetProperty("rowVersion").GetString();
        var preview = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserIds, rowVersion });
        if (!preview.IsSuccessStatusCode) return preview;
        return await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserIds,
            rowVersion,
            previewToken = (await ReadJsonAsync(preview)).GetProperty("previewToken").GetString(),
        });
    }

    private async Task<HttpResponseMessage> DecideAsAsync(string roleCode, int quoteId, string action, string? note = null)
    {
        var prior = Client.DefaultRequestHeaders.Authorization;
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, roleCode));
            return await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/{action}", new { note });
        }
        finally { Client.DefaultRequestHeaders.Authorization = prior; }
    }

    [Fact]
    public async Task ApprovalPreview_CopiesOnlyActiveTeamMembersWithQuoteAccess()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var projectId = await QuoteProjectIdAsync(quoteId);
        // The sender is always copied; the Procurement head is on the project team but not in the approval chain, so they are copied too.
        var managerEmail = await WithDbAsync(async db =>
        {
            var manager = await db.Users.Include(user => user.RoleEntity).SingleAsync(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:PROCUREMENT"]);
            var warehouse = await db.Users.Include(user => user.RoleEntity).SingleAsync(user => user.RoleEntity != null &&
                user.RoleEntity.Code == "WAREHOUSE");
            foreach (var user in new[] { manager, warehouse })
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = projectId,
                    UserId = user.Id,
                    Position = user.RoleEntity!.Code,
                    StartedAt = DateTime.UtcNow,
                    CreatedByUserId = manager.Id,
                    UpdatedByUserId = manager.Id,
                });
            await db.SaveChangesAsync();
            return manager.Email;
        });
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var approvers = await QuoteApprovalTestHelper.ApproverIdsAsync(Client, quoteId, QuoteApprovalTestHelper.DefaultApprovers);
        var rowVersion = quote.GetProperty("rowVersion").GetString();
        var preview = await ReadJsonAsync(await Client.PostAsJsonAsync(
            $"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserIds = approvers, rowVersion }));
        preview.GetProperty("ccEmails").EnumerateArray().Select(item => item.GetString())
            .Should().BeEquivalentTo([TestDataSeeder.BusinessRoleEmail("SALE"), managerEmail]);
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserIds = approvers,
            previewToken = preview.GetProperty("previewToken").GetString(),
            rowVersion,
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var queued = await WithDbAsync(db => db.ApprovalEmails
            .SingleAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId));
        queued.CcEmailsJson.Should().Contain(managerEmail);
        queued.CcEmailsJson.Should().NotContain("warehouse");
    }

    [Fact]
    public async Task Submit_RejectsSelfApprovalAndMismatchedPreviewWithoutChangingQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var rowVersion = quote.GetProperty("rowVersion").GetString();
        var senderId = quote.GetProperty("ownerUserId").GetInt32();
        var approvers = await QuoteApprovalTestHelper.ApproverIdsAsync(Client, quoteId, QuoteApprovalTestHelper.DefaultApprovers);
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserIds = new[] { senderId, approvers[1] }, rowVersion }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var preview = await ReadJsonAsync(await Client.PostAsJsonAsync(
            $"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserIds = approvers, rowVersion }));
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserIds = approvers,
            previewToken = preview.GetProperty("previewToken").GetString() + "tampered",
            rowVersion,
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
            .GetProperty("status").GetString().Should().Be("Draft");
        (await WithDbAsync(db => db.ApprovalEmails.CountAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task EnabledApprovalEmails_AreReadableBySenders_AndLeaveOutSwitchedOffOnes()
    {
        // Pickers read this list to decide whether to hide people without an email (decision 11/12/2026).
        const string path = "/api/approval-emails/enabled";
        var code = QuoteApprovalEmailService.Requested;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        async Task<List<string?>> EnabledAsync() =>
            (await ReadJsonAsync(await Client.GetAsync(path))).EnumerateArray().Select(item => item.GetString()).ToList();

        (await EnabledAsync()).Should().Contain(code);
        await WithDbAsync(async db =>
        {
            (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == code)).Enabled = false;
            await db.SaveChangesAsync();
        });
        try
        {
            (await EnabledAsync()).Should().NotContain(code);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == code)).Enabled = true;
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task ApprovalTemplates_LiveOnTheSharedPage_AndRejectUnsafeContent()
    {
        const string path = "/api/approval-emails/templates";
        var code = QuoteApprovalEmailService.Requested;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var codes = (await ReadJsonAsync(await Client.GetAsync(path))).EnumerateArray()
            .Select(t => t.GetProperty("code").GetString()).ToList();
        codes.Should().Contain([QuoteApprovalEmailService.Requested, QuoteApprovalEmailService.Approved,
            QuoteApprovalEmailService.Rejected]);
        var original = await WithDbAsync(db => db.ApprovalEmailTemplates.AsNoTracking().SingleAsync(t => t.Code == code));
        try
        {
            (await Client.PutAsJsonAsync($"{path}/{code}", new
            {
                enabled = true,
                subject = "Báo giá {{quoteCode}}",
                body = "<script>alert(1)</script><a href=\"{{link}}\">{{quoteCode}}</a>",
                rowVersion = Convert.ToBase64String(original.RowVersion),
            })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await WithDbAsync(db => db.ApprovalEmailTemplates.AsNoTracking().SingleAsync(t => t.Code == code)))
                .BodyVi.Should().Be(original.BodyVi);

            var saved = await Client.PutAsJsonAsync($"{path}/{code}", new
            {
                enabled = true,
                subject = "Báo giá {{quoteCode}}",
                body = "<p>Báo giá {{quoteCode}}</p><a href=\"{{link}}\">Mở báo giá</a>",
                rowVersion = Convert.ToBase64String(original.RowVersion),
            });
            saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                var template = await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == code);
                template.SubjectVi = original.SubjectVi;
                template.BodyVi = original.BodyVi;
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task SubmitterWithoutEmail_DoesNotBlockTheDecision_AndTheResultWaitsInNeedsAction()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync("SALE");
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        var submitterId = await WithDbAsync(db => db.Quotes.Where(q => q.Id == quoteId)
            .Select(q => q.SubmittedByUserId!.Value).SingleAsync());
        var email = await WithDbAsync(db => db.Users.Where(u => u.Id == submitterId).Select(u => u.Email).SingleAsync());
        try
        {
            await WithDbAsync(async db =>
            {
                (await db.Users.SingleAsync(u => u.Id == submitterId)).Email = "";
                await db.SaveChangesAsync();
            });

            (await ApproveInTwoStepsAsync(quoteId, "Đồng ý")).StatusCode.Should().Be(HttpStatusCode.OK);

            var result = await WithDbAsync(db => db.ApprovalEmails.AsNoTracking().SingleAsync(e =>
                e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId &&
                e.Kind == ApprovalEmail.KindResult));
            result.ToUserId.Should().Be(submitterId);
            result.Status.Should().Be(ApprovalEmail.NeedsAction);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.Users.SingleAsync(u => u.Id == submitterId)).Email = email;
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task Submit_Approve_Send_HappyPath()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync("SALE");

        (await SubmitWithApprovalAsync(quoteId))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var approved = await ApproveInTwoStepsAsync(quoteId, "Đồng ý");
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        var decision = await WithDbAsync(db => db.ApprovalEmails
            .SingleAsync(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == quoteId && e.Kind == ApprovalEmail.KindResult));
        decision.TemplateCode.Should().Be(QuoteApprovalEmailService.Approved);
        var authorEmail = await WithDbAsync(db => db.Quotes
            .Where(q => q.Id == quoteId).Select(q => q.Owner!.Email).SingleAsync());
        decision.ToEmail.Should().Be(authorEmail);
        var approvedQuote = await ReadJsonAsync(approved);
        await CreateApprovedFinanceReviewAsync(
            await QuoteProjectIdAsync(quoteId), "FinanceCommercialReview", quoteId: quoteId);
        approvedQuote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var previewResponse = await Client.GetAsync($"/api/quotes/{quoteId}/email-preview");
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var preview = await ReadJsonAsync(previewResponse);
        preview.GetProperty("attachmentFileName").GetString().Should().EndWith(".xlsx");
        preview.GetProperty("attachmentContentType").GetString()
            .Should().Be(QuoteSpreadsheetService.ContentType);
        var sendRes = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/send", new
        {
            rowVersion = approvedQuote.GetProperty("rowVersion").GetString(),
            toEmail = "khachhang@example.com",
            subject = preview.GetProperty("subject").GetString(),
            body = preview.GetProperty("body").GetString(),
            languageCode = "vi",
        });
        sendRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(sendRes);
        body.GetProperty("status").GetString().Should().Be("SentToCustomer");
    }

    [Fact]
    public async Task Send_WithoutRecipient_ReturnsBadRequestAndKeepsApprovedStatus()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync("SALE");
        (await SubmitWithApprovalAsync(quoteId))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApproveInTwoStepsAsync(quoteId))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var approvedQuote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        await CreateApprovedFinanceReviewAsync(
            await QuoteProjectIdAsync(quoteId), "FinanceCommercialReview", quoteId: quoteId);
        var response = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/send", new
        {
            toEmail = "bad@domain",
            subject = "Quote",
            body = "Hello",
        });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        quote.GetProperty("status").GetString().Should().Be("Approved");
    }

    [Fact]
    public async Task Approve_WithoutApprovePermission_IsForbidden()
    {
        // SALE has manage but not approve — SALES_MANAGER approves.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var res = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", new { });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Update_AfterApproval_SpawnsVersionTwo()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync("SALE");
        (await SubmitWithApprovalAsync(quoteId))
            .EnsureSuccessStatusCode();
        (await ApproveInTwoStepsAsync(quoteId))
            .EnsureSuccessStatusCode();

        var updateRes = await Client.PutAsJsonAsync($"/api/quotes/{quoteId}", new
        {
            areaSqm = 200m,
            unitPricePerSqm = 10_000_000m,
            rateOverrideReason = "Điều chỉnh đơn giá cho phiên bản báo giá mới.",
            discountPercent = 0m,
            vatPercent = 8m,
        });
        updateRes.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(updateRes);
        body.GetProperty("version").GetInt32().Should().Be(2);
        body.GetProperty("status").GetString().Should().Be("Draft");
        body.GetProperty("approvalApproverUserId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);

        var versionsRes = await Client.GetAsync($"/api/quotes/{quoteId}/versions");
        versionsRes.EnsureSuccessStatusCode();
        var versionsBody = await ReadJsonAsync(versionsRes);
        versionsBody.GetProperty("versions").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Versions_EnforcesAuthenticationPermissionAndOwnerScope()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        (await Client.GetAsync($"/api/quotes/{quoteId}/versions"))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync($"/api/quotes/{quoteId}/versions"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync($"/api/quotes/{quoteId}/versions"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync($"/api/quotes/{quoteId}/versions"))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var managerQuoteId = await CreateQuoteAsync();
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/quotes/{managerQuoteId}/versions"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sale_CannotSeeAnotherSalesQuote()
    {
        // SALES_MANAGER creates the quote → owned by that user.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/quotes/{quoteId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_QuoteReferencedByContract_BlocksAndPreservesBothRecords()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync("SALE");
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var opportunityId = quote.GetProperty("opportunityId").GetInt32();
        (await SubmitWithApprovalAsync(quoteId)).EnsureSuccessStatusCode();
        (await ApproveInTwoStepsAsync(quoteId)).EnsureSuccessStatusCode();
        quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var customerId = quote.GetProperty("customerId").GetInt32();
        var contractId = await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            opportunity.WonQuoteId = quoteId;
            var contract = new Contract
            {
                ContractNumber = $"HD-Q-{Guid.NewGuid():N}"[..30],
                CustomerId = customerId,
                OpportunityId = opportunityId,
                QuoteId = quoteId,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                OperationalProjectId = opportunity.OperationalProjectId,
                Value = 1,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return contract.Id;
        });
        await PreparePurgeAsync<Quote>(quoteId);
        quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray()
            .Should().Contain(item => item.GetProperty("key").GetString() == "quote.contracts" &&
                item.GetProperty("action").GetString() == "Block");

        var response = await DeleteQuoteAsync(quoteId, impact.GetProperty("planToken").GetString()!,
            quote.GetProperty("code").GetString()!, quote.GetProperty("rowVersion").GetString());

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.GetAsync($"/api/quotes/{quoteId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"/api/opportunities/{opportunityId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(async db =>
            (await db.Opportunities.FindAsync(opportunityId))!.WonQuoteId)).Should().Be(quoteId);
        (await WithDbAsync(async db =>
            (await db.Contracts.FindAsync(contractId))!.QuoteId)).Should().Be(quoteId);
        (await WithDbAsync(db => db.Customers.AnyAsync(item => item.Id == customerId))).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_MissingQuote_ReturnsNotFound()
    {
        await SignInAsAdminAsync();
        (await DeleteQuoteAsync(9999999, new string('a', 64), "QT-MISSING", "AAAAAAAAAAA="))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_WithoutPurgePermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.DeleteAsync("/api/quotes/9999999")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_AsSalesRole_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        foreach (var role in new[] { "DEPT_HEAD:CRM", "SALE" })
        {
            Client.DefaultRequestHeaders.Authorization = null;
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
            (await DeleteQuoteAsync(quoteId, new string('a', 64), "QT-HIDDEN", "AAAAAAAAAAA="))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden, role);
        }

        (await WithDbAsync(db => db.Quotes.AnyAsync(item => item.Id == quoteId))).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_RejectsWhitespaceConfirmationMissingAndStaleRowVersionWithoutCreatingOperation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        await PreparePurgeAsync<Quote>(quoteId);
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/deletion-impact"));
        var token = impact.GetProperty("planToken").GetString()!;
        var code = quote.GetProperty("code").GetString()!;
        var rowVersion = quote.GetProperty("rowVersion").GetString()!;

        (await DeleteQuoteAsync(quoteId, token, $" {code} ", rowVersion))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DeleteQuoteAsync(quoteId, token, code, null))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using (var headerOnly = new HttpRequestMessage(HttpMethod.Delete, $"/api/quotes/{quoteId}")
        {
            Content = JsonContent.Create(new { planToken = token, confirmation = code }),
        })
        {
            headerOnly.Headers.TryAddWithoutValidation("If-Match", $"\"{rowVersion}\"");
            (await Client.SendAsync(headerOnly)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        (await DeleteQuoteAsync(quoteId, token, code, Convert.ToBase64String(BitConverter.GetBytes(long.MaxValue))))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await WithDbAsync(db => db.Quotes.AnyAsync(item => item.Id == quoteId))).Should().BeTrue();
        (await WithDbAsync(db => db.HardDeleteOperations.AnyAsync(item =>
            item.ResourceType == "Quote" && item.ResourceId == quoteId.ToString()))).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_StalePlanReturnsConflictWithoutCreatingOperation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        await PreparePurgeAsync<Quote>(quoteId);
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/deletion-impact"));
        await WithDbAsync(async db =>
        {
            using var archived = db.AllowArchivedChanges();
            db.QuoteItems.Add(new QuoteItem
            {
                QuoteId = quoteId,
                Name = "Plan changed",
                Unit = "item",
                Quantity = 1,
                UnitPrice = 1,
                Amount = 1,
            });
            await db.SaveChangesAsync();
        });

        var response = await DeleteQuoteAsync(quoteId, impact.GetProperty("planToken").GetString()!,
            quote.GetProperty("code").GetString()!, quote.GetProperty("rowVersion").GetString());

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.Quotes.AnyAsync(item => item.Id == quoteId))).Should().BeTrue();
        (await WithDbAsync(db => db.HardDeleteOperations.AnyAsync(item =>
            item.ResourceType == "Quote" && item.ResourceId == quoteId.ToString()))).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_UploadedDocumentPurgesManagedLocalFile()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        // A quote with a project also copies its file there, and that copy blocks the purge until
        // Drive has handled it. This case is the older quote whose only file is the local one.
        await WithDbAsync(async db =>
        {
            (await db.Quotes.SingleAsync(item => item.Id == quoteId)).OperationalProjectId = null;
            await db.SaveChangesAsync();
        });
        var upload = await UploadDocumentAsync(quoteId, "purge.pdf", "Purge test");
        upload.EnsureSuccessStatusCode();
        var filePath = (await ReadJsonAsync(upload)).GetProperty("filePath").GetString()!;
        string fullPath;
        using (var scope = Factory.Services.CreateScope())
        {
            var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
            fullPath = Path.Combine(environment.ContentRootPath, "wwwroot",
                filePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        }
        File.Exists(fullPath).Should().BeTrue();
        await PreparePurgeAsync<Quote>(quoteId);
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/deletion-impact"));

        var response = await DeleteQuoteAsync(quoteId, impact.GetProperty("planToken").GetString()!,
            quote.GetProperty("code").GetString()!, quote.GetProperty("rowVersion").GetString());

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        File.Exists(fullPath).Should().BeFalse();
        (await WithDbAsync(db => db.QuoteDocuments.AnyAsync(item => item.QuoteId == quoteId))).Should().BeFalse();
    }

    [Fact]
    public async Task Documents_FollowTheQuoteFileLimitSetInSettings()
    {
        const string settingsPath = "/api/site-settings/upload-limits/quotes";
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var original = (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
            .GetProperty("maxFileSizeMb").GetInt32();
        async Task<HttpResponseMessage> Upload(int quoteId, int megabytes)
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(new byte[megabytes * 1024 * 1024]);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "bao-gia-ky-thuat.pdf");
            return await Client.PostAsync($"/api/quotes/{quoteId}/documents", form);
        }
        try
        {
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 1 })).EnsureSuccessStatusCode();

            // Sales uploads quote files without settings permission but must know the limit.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var read = await Client.GetAsync(settingsPath);
            read.StatusCode.Should().Be(HttpStatusCode.OK);
            (await ReadJsonAsync(read)).GetProperty("maxFileSizeMb").GetInt32().Should().Be(1);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 50 }))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var quoteId = await CreateQuoteAsync();

            var refused = await Upload(quoteId, 2);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should()
                .Contain("bao-gia-ky-thuat.pdf").And.Contain("vượt giới hạn 1 MB");

            // Raised in Settings, a file above the old fixed 20 MB is accepted.
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 30 })).EnsureSuccessStatusCode();
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var accepted = await Upload(quoteId, 21);
            accepted.StatusCode.Should().Be(HttpStatusCode.Created, await accepted.Content.ReadAsStringAsync());
        }
        finally
        {
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = original })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Documents_UploadListDelete_RoundTrips()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();

        var upload = await UploadDocumentAsync(quoteId, "proposal.pdf", "Customer proposal");

        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var uploaded = await ReadJsonAsync(upload);
        uploaded.GetProperty("originalFileName").GetString().Should().Be("proposal.pdf");
        uploaded.GetProperty("label").GetString().Should().Be("Customer proposal");
        var filePath = uploaded.GetProperty("filePath").GetString();
        filePath.Should().StartWith($"/files/quotes/{quoteId}/");
        (await Client.GetAsync(filePath)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var list = await Client.GetAsync($"/api/quotes/{quoteId}/documents");
        list.EnsureSuccessStatusCode();
        var listed = await ReadJsonAsync(list);
        listed.GetArrayLength().Should().Be(1);

        var documentId = uploaded.GetProperty("id").GetInt32();
        var content = await Client.GetAsync($"/api/quotes/{quoteId}/documents/{documentId}/content");
        content.StatusCode.Should().Be(HttpStatusCode.OK);
        (await content.Content.ReadAsStringAsync()).Should().Be("document");

        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync($"/api/quotes/{quoteId}/documents/{documentId}/content"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        (await Client.DeleteAsync($"/api/quotes/{quoteId}/documents/{documentId}"))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/documents")))
            .GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Documents_UnsupportedExtension_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();

        (await UploadDocumentAsync(quoteId, "proposal.exe", null))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Documents_OtherOwnersQuote_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        (await Client.GetAsync($"/api/quotes/{quoteId}/documents"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await UploadDocumentAsync(quoteId, "proposal.pdf", null))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Documents_WithoutManagePermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));

        (await UploadDocumentAsync(9999999, "proposal.pdf", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UnitCost_ExposesProvenanceAndRejectsUnauthorizedOverride()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        var catalogId = await CreateRateCatalogAsync(7_500_000m);
        var denied = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "UnitCost",
            areaSqm = 20m,
            unitPricePerSqm = 7_000_000m,
            materialRateCatalogId = catalogId,
            pricingEffectiveDate = "2026-09-01",
            rateOverrideReason = "Điều chỉnh theo phạm vi thi công thực tế.",
        });
        denied.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var created = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "UnitCost",
            areaSqm = 20m,
            materialRateCatalogId = catalogId,
            pricingEffectiveDate = "2026-09-01",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(created);
        body.GetProperty("rateSource").GetString().Should().Be("Catalog");
        body.GetProperty("catalogUnitPricePerSqm").GetDecimal().Should().Be(7_500_000m);
        body.GetProperty("materialRateRevisionId").GetInt32().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task UnitCost_RejectsDateWithoutApprovedEffectiveRevision()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        var catalogId = await CreateRateCatalogAsync(7_500_000m);

        var response = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "UnitCost",
            areaSqm = 20m,
            materialRateCatalogId = catalogId,
            pricingEffectiveDate = "2025-12-31",
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("message").GetString()
            .Should().Contain("đã duyệt có hiệu lực");
    }

    [Fact]
    public async Task UnitCost_SalesManagerCanOverrideWithVietnameseReason()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opportunityId = await CreateOpportunityAsync();
        var catalogId = await CreateRateCatalogAsync(7_500_000m);

        var response = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "UnitCost",
            areaSqm = 20m,
            unitPricePerSqm = 7_000_000m,
            materialRateCatalogId = catalogId,
            pricingEffectiveDate = "2026-09-01",
            rateOverrideReason = "Điều chỉnh theo phạm vi thi công thực tế.",
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(response);
        body.GetProperty("rateSource").GetString().Should().Be("Override");
        body.GetProperty("unitPricePerSqm").GetDecimal().Should().Be(7_000_000m);
        body.GetProperty("catalogUnitPricePerSqm").GetDecimal().Should().Be(7_500_000m);
        body.GetProperty("rateOverrideByUserId").GetInt32().Should().BeGreaterThan(0);
        body.GetProperty("rateOverrideAt").GetDateTime().Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task ExportSpreadsheet_ReturnsStructuredWorkbookAndRequiresAuthentication()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            var translations = scope.ServiceProvider.GetRequiredService<TranslationService>();
            await UpsertEnglishExcelTranslationAsync(translations, "quotes.excel.title", "QUOTATION");
            await UpsertEnglishExcelTranslationAsync(translations, "quotes.excel.preliminaryWatermark", "PRELIMINARY");
            await UpsertEnglishExcelTranslationAsync(translations, "quotes.excel.pricing", "PRICING BASIS");
            await UpsertEnglishExcelTranslationAsync(translations, "quotes.excel.discount", "Discount");
            await UpsertEnglishExcelTranslationAsync(translations, "quotes.excel.grandTotal", "GRAND TOTAL");
        }
        var response = await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx?lang=en");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be(QuoteSpreadsheetService.ContentType);
        response.Content.Headers.ContentDisposition!.FileNameStar.Should().Be($"quote-{quoteId}.xlsx");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes[..2].Should().Equal("PK"u8.ToArray());
        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet(1);
        sheet.Cell("A1").GetString().Should().Be("QUOTATION");
        sheet.Cell("A2").GetString().Should().Be("PRELIMINARY");
        sheet.Cell("B3").GetString().Should().StartWith("QT-");
        sheet.Cell("A9").GetString().Should().Be("PRICING BASIS");
        sheet.Cell("B10").DataType.Should().Be(XLDataType.Number);
        sheet.Cell("E12").DataType.Should().Be(XLDataType.Number);
        sheet.Cell("D17").DataType.Should().Be(XLDataType.Number);
        sheet.Cell("E17").DataType.Should().Be(XLDataType.Number);
        sheet.Cell("F17").DataType.Should().Be(XLDataType.Number);
        // The quote is priced from a VND catalog, so its total is stated in VND.
        sheet.CellsUsed().Select(cell => cell.GetFormattedString()).Should().Contain("GRAND TOTAL (VND)");

        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ExportSpreadsheet_BoqQuote_PreservesPricedLinesAndTotals()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opportunityId = await CreateOpportunityAsync();
        var created = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            method = "Boq",
            projectBoqRevisionId = await SeedApprovedProjectBoqAsync(opportunityId,
                ("BOQ-01", "Bê tông móng M300", "m3", 25.5m, 1_450_000.25m),
                ("BOQ-02", "Sơn nội thất", "m2", 1234.56m, 85_000.5m)),
            discountPercent = 5m,
            vatPercent = 10m,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var quote = await ReadJsonAsync(created);
        var quoteId = quote.GetProperty("id").GetInt32();

        var response = await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx?lang=vi");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        var sheet = workbook.Worksheet(1);
        sheet.Cell("A17").GetString().Should().Be("BOQ-01");
        sheet.Cell("B17").GetString().Should().Be("Bê tông móng M300");
        sheet.Cell("C17").GetString().Should().Be("m3");
        sheet.Cell("D17").GetValue<decimal>().Should().Be(25.5m);
        sheet.Cell("E17").GetValue<decimal>().Should().Be(1_450_000.25m);
        sheet.Cell("F17").GetValue<decimal>().Should().Be(36_975_006.38m);
        sheet.Cell("A18").GetString().Should().Be("BOQ-02");
        sheet.CellsUsed().Select(cell => cell.GetFormattedString())
            .Should().Contain($"TỔNG CỘNG ({quote.GetProperty("currency").GetString()})");
        sheet.CellsUsed().Where(cell => cell.DataType == XLDataType.Number)
            .Select(cell => cell.GetValue<decimal>()).Should().Contain(quote.GetProperty("grandTotal").GetDecimal());
    }

    [Theory]
    [InlineData("vi", "BÁO GIÁ", "SƠ BỘ")]
    [InlineData("en", "QUOTATION", "PRELIMINARY")]
    [InlineData("zh", "报价单", "初步")]
    [InlineData("ja", "見積書", "概算")]
    public async Task ExportSpreadsheet_SupportsLocalizedUnicodeText(string language, string title, string watermark)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            var translations = scope.ServiceProvider.GetRequiredService<TranslationService>();
            await translations.UpsertPairAsync(
                "quotes.excel.title",
                language == "vi" ? title : "BÁO GIÁ",
                language == "vi"
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string> { [language] = title },
                "quotes");
            await translations.UpsertPairAsync(
                "quotes.excel.preliminaryWatermark",
                language == "vi" ? watermark : "SƠ BỘ",
                language == "vi"
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string> { [language] = watermark },
                "quotes");
        }

        var response = await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx?lang={language}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        var sheet = workbook.Worksheet(1);
        sheet.Cell("A1").GetString().Should().Be(title);
        sheet.Cell("A2").GetString().Should().Be(watermark);
    }

    [Fact]
    public async Task ExportSpreadsheet_RejectsUnsupportedLanguage()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        var response = await Client.GetAsync($"/api/quotes/{quoteId}/export.xlsx?lang=fr");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("message").GetString()
            .Should().Contain("vi, en, zh hoặc ja");
    }

    private static Task UpsertEnglishExcelTranslationAsync(
        TranslationService translations,
        string key,
        string value) => translations.UpsertPairAsync(
            key,
            value,
            new Dictionary<string, string> { ["en"] = value },
            "quotes");

    // ---------- helpers ----------

    private async Task<HttpResponseMessage> CreateFileQuoteAsync(int customerId, string? key, int? opportunityId = null,
        int? projectId = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/quotes");
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(customerId.ToString(System.Globalization.CultureInfo.InvariantCulture)), "customerId");
        if (opportunityId.HasValue)
            form.Add(new StringContent(opportunityId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), "opportunityId");
        if (projectId.HasValue)
            form.Add(new StringContent(projectId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), "operationalProjectId");
        form.Add(new ByteArrayContent("proposal"u8.ToArray()), "file", "proposal.pdf");
        request.Content = form;
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> UploadDocumentAsync(int quoteId, string fileName, string? label)
    {
        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent("document"u8.ToArray());
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(fileContent, "file", fileName);
        if (label is not null) content.Add(new StringContent(label), "label");
        return await Client.PostAsync($"/api/quotes/{quoteId}/documents", content);
    }

    private async Task<HttpResponseMessage> DeleteQuoteAsync(
        int quoteId, string planToken, string confirmation, string? rowVersion)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/quotes/{quoteId}")
        {
            Content = JsonContent.Create(new { planToken, confirmation, rowVersion }),
        };
        return await Client.SendAsync(request);
    }

    // The class shares one database, and a repeated phone is refused as a duplicate customer.
    private static int _lastCustomerPhone = 100000;

    private async Task<int> CreateCustomerAsync()
    {
        var res = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Q-Customer " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Contact",
                phone = "0922" + Interlocked.Increment(ref _lastCustomerPhone),
                isPrimary = true,
            },
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private async Task<int> CreateOpportunityAsync()
    {
        var customerId = await CreateCustomerAsync();
        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Q-Deal " + Guid.NewGuid().ToString("N")[..6],
            customerId,
            estimatedValue = 500_000_000m,
            winProbability = 40,
        });
        res.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == id);
            opportunity.OperationalProject = new OperationalProject
            {
                Code = UniqueSlug("PJ-QUOTE").ToUpperInvariant(),
                Name = "Quote project",
                CustomerId = customerId,
                ProjectManagerUserId = opportunity.OwnerUserId,
            };
            await db.SaveChangesAsync();
        });
        // These tests quote the opportunity; Cổng 1 is covered in OpportunityAssessmentTests.
        await PassGate1Async(id);
        return id;
    }

    /// <summary>Sends the quote through the default flow as SALE; the quote must belong to SALE.</summary>
    private async Task<HttpResponseMessage> SubmitWithApprovalAsync(int quoteId) =>
        await QuoteApprovalTestHelper.SubmitAsync(Client, quoteId, (await QuoteRowVersionAsync(quoteId))!);

    /// <summary>Both default steps in turn: the Kinh doanh head checks, then the Board approves.</summary>
    private async Task<HttpResponseMessage> ApproveInTwoStepsAsync(int quoteId, string? note = null) =>
        await QuoteApprovalTestHelper.ApproveAsync(Client, quoteId, (await QuoteRowVersionAsync(quoteId))!, note);

    /// <summary>
    /// A quote on a new opportunity of the signed-in user. <paramref name="ownerRole"/> hands the quote to that
    /// role's seeded user, as a manager does for a salesperson: the default approval flow is sent by SALE.
    /// </summary>
    private async Task<int> CreateQuoteAsync(string? ownerRole = null)
    {
        var oppId = await CreateOpportunityAsync();
        var rateCatalogId = await CreateRateCatalogAsync(5_000_000m);
        var res = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = oppId,
            ownerUserId = ownerRole is null ? (int?)null : await UserIdAsync(ownerRole),
            method = "UnitCost",
            type = "Construction",
            expectedCost = 0m,
            areaSqm = 100m,
            unitPricePerSqm = 5_000_000m,
            materialRateCatalogId = rateCatalogId,
            pricingEffectiveDate = "2026-09-01",
            discountPercent = 0m,
            vatPercent = 8m,
        });
        res.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
        if (ownerRole is not null)
            await WithDbAsync(async db =>
            {
                await QuoteApprovalTestHelper.MakeOwnerTheCreatorAsync(db, id);
                return id;
            });
        return id;
    }

    private Task<int> QuoteProjectIdAsync(int quoteId) => WithDbAsync(db =>
        db.Quotes.Where(item => item.Id == quoteId).Select(item => item.OperationalProjectId!.Value).SingleAsync());

    private Task<int> CreateRateCatalogAsync(decimal amountPerSqm) => WithDbAsync(async db =>
    {
        var catalog = new MaterialRateCatalog
        {
            Code = "RATE-" + Guid.NewGuid().ToString("N")[..10],
            Name = "Integration rate",
            CreatedByUserId = 1,
            UpdatedByUserId = 1,
        };
        catalog.Revisions.Add(new MaterialRateRevision
        {
            Version = 1,
            Status = MaterialRateRevisionStatus.Approved,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            CreatedByUserId = 1,
            UpdatedByUserId = 1,
            Lines =
            [
                new MaterialRateLine
                {
                    MaterialCode = "PACKAGE",
                    MaterialName = "Standard package",
                    Unit = "m2",
                    AmountPerSqm = amountPerSqm,
                },
            ],
        });
        db.MaterialRateCatalogs.Add(catalog);
        await db.SaveChangesAsync();
        return catalog.Id;
    });

    private Task<(int CatalogId, int RevisionId, string Code, string Name)> CreateBoqRateCatalogAsync() =>
        WithDbAsync(async db =>
        {
            var catalog = new MaterialRateCatalog
            {
                CatalogType = MaterialRateCatalogType.Boq,
                Code = "BOQ-RATE-" + Guid.NewGuid().ToString("N")[..8],
                Name = "Integration BOQ rate",
                CreatedByUserId = 1,
                UpdatedByUserId = 1,
                Revisions =
                [
                    new MaterialRateRevision
                    {
                        Version = 1,
                        Status = MaterialRateRevisionStatus.Approved,
                        EffectiveFrom = new DateOnly(2026, 1, 1),
                        CreatedByUserId = 1,
                        UpdatedByUserId = 1,
                    },
                ],
            };
            db.MaterialRateCatalogs.Add(catalog);
            await db.SaveChangesAsync();
            return (catalog.Id, catalog.Revisions[0].Id, catalog.Code, catalog.Name);
        });
}
