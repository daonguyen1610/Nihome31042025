using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using NihomeBackend.Models;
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
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/quotes")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsWarehouse_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync("/api/quotes")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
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
    public async Task BasicDraft_CannotPriceOrSubmitBeforeApprovedInputOffer()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityId = await CreateOpportunityAsync();
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            var project = new OperationalProject
            {
                Code = $"DB-Q-{Guid.NewGuid():N}"[..18],
                Name = "Dự án báo giá NICON",
                CustomerId = opportunity.CustomerId,
                ProjectManagerUserId = opportunity.OwnerUserId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            opportunity.OperationalProjectId = project.Id;
            await db.SaveChangesAsync();
        });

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
        var submitted = await ReadJsonAsync(submit);
        var approve = await ApproveAsSuperAdminAsync(quoteId, new
        {
            rowVersion = submitted.GetProperty("rowVersion").GetString(),
        });
        approve.EnsureSuccessStatusCode();
        (await ReadJsonAsync(approve)).GetProperty("status").GetString().Should().Be("Approved");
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

        var opportunity = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{oppId}"));
        opportunity.GetProperty("wonQuoteId").GetInt32().Should().Be(quoteId);

        (await Client.PostAsJsonAsync("/api/quotes", payload))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // NC-03: the winning quote still goes through internal approval so a contract can use it.
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var approverId = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-candidates")))
            .EnumerateArray().First().GetProperty("id").GetInt32();
        var rowVersion = quote.GetProperty("rowVersion").GetString();
        var preview = await ReadJsonAsync(await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserId = approverId, rowVersion }));
        var submitted = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserId = approverId,
            previewToken = preview.GetProperty("previewToken").GetString(),
            rowVersion,
        });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        (await ReadJsonAsync(submitted)).GetProperty("status").GetString().Should().Be("PendingApproval");
    }

    [Fact]
    public async Task Submit_RequiresApprovalEmailPreviewAndSelectedApprover()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        var response = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new { });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
            .GetProperty("status").GetString().Should().Be("Draft");
    }

    [Fact]
    public async Task Submit_QueuesRenderedEmailAndRestrictsDecisionToSelectedApprover()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var candidates = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-candidates"));
        candidates.EnumerateArray().Should().OnlyContain(candidate =>
            candidate.GetProperty("roleCode").GetString() == "DEPT_HEAD:PROCUREMENT");
        var approver = candidates.EnumerateArray().First(c => c.GetProperty("roleCode").GetString() == "DEPT_HEAD:PROCUREMENT");
        var approverId = approver.GetProperty("id").GetInt32();
        var rowVersion = quote.GetProperty("rowVersion").GetString();

        var previewResponse = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserId = approverId, rowVersion });
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var preview = await ReadJsonAsync(previewResponse);
        preview.GetProperty("subject").GetString().Should().Contain(quote.GetProperty("code").GetString());
        preview.GetProperty("body").GetString().Should().Contain($"/admin/quotes/{quoteId}");

        var submitted = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserId = approverId,
            previewToken = preview.GetProperty("previewToken").GetString(),
            rowVersion,
        });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(submitted)).GetProperty("approvalApproverUserId").GetInt32().Should().Be(approverId);
        (await WithDbAsync(db => db.QuoteApprovalEmails.CountAsync(e => e.QuoteId == quoteId))).Should().Be(1);

        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", new { }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:PROCUREMENT"));
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", new { }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- The quote approval chain follows Cấu hình → Luồng duyệt (quotes / approve) ----

    [Fact]
    public async Task QuoteApproval_FollowsTheConfiguredChain_StepByStep() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false), ("ADMIN", false))).EnsureSuccessStatusCode();
        var procurement = await UserIdAsync("DEPT_HEAD:PROCUREMENT");
        var admin = await UserIdAsync("ADMIN");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        // The sender sees each step with the people who may approve it.
        var chain = (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-chain")))
            .EnumerateArray().ToList();
        chain.Select(step => step.GetProperty("roleCode").GetString())
            .Should().Equal("DEPT_HEAD:PROCUREMENT", "ADMIN");
        // A department head step names its department, so two heads never read the same.
        chain[0].GetProperty("departmentLabelKey").GetString().Should().Be("rbac.group.procurement");
        chain[1].GetProperty("departmentLabelKey").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        chain[1].GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("id").GetInt32())
            .Should().Contain(admin);

        // Negative: people in the wrong order, or a step left without anyone.
        (await SubmitWithChainAsync(quoteId, admin, procurement)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SubmitWithChainAsync(quoteId, procurement)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SubmitWithChainAsync(quoteId, procurement, admin)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Negative: the second step's approver cannot decide before the first, and is told whose turn it is.
        var early = await DecideAsAsync("ADMIN", quoteId, "approve");
        early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var earlyBody = await ReadJsonAsync(early);
        earlyBody.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_NOT_YOUR_TURN");
        earlyBody.GetProperty("params").GetProperty("current").GetInt32().Should().Be(1);
        earlyBody.GetProperty("params").GetProperty("total").GetInt32().Should().Be(2);
        (await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        var waiting = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
        waiting.Status.Should().Be(QuoteStatus.PendingApproval);
        waiting.ApprovalApproverUserId.Should().Be(admin);
        waiting.ApprovalStepIndex.Should().Be(1);
        (await WithDbAsync(db => db.QuoteApprovalEmails.CountAsync(e => e.QuoteId == quoteId &&
            e.ApproverUserId == admin && e.Kind != "Decision"))).Should().Be(1, "the next approver is asked by email");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var shown = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        shown.GetProperty("approvalSteps").EnumerateArray().Select(step => step.GetProperty("state").GetString())
            .Should().Equal("Approved", "Current");

        // The administrator applies another chain while the quote waits: the quote keeps
        // the chain it was sent with.
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false))).EnsureSuccessStatusCode();
        (await DecideAsAsync("ADMIN", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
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
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false), ("ADMIN", false))).EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:PROCUREMENT"), await UserIdAsync("ADMIN")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await DecideAsAsync("ADMIN", quoteId, "reject-internal", "Thiếu chi phí vận chuyển thép"))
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
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false), ("DEPT_HEAD:PROCUREMENT", false)))
            .EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        var procurement = await UserIdAsync("DEPT_HEAD:PROCUREMENT");

        var response = await SubmitWithChainAsync(quoteId, procurement, procurement);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Mỗi người chỉ duyệt một bước");
    });

    [Fact]
    public async Task QuoteApproval_EveryoneInARoleApprovesInTurn_WithoutBeingChosen() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(("ADMIN", false), ("DEPT_HEAD:PROCUREMENT", true))).EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        (await SubmitWithChainAsync(quoteId, await UserIdAsync("ADMIN"))).StatusCode.Should().Be(HttpStatusCode.OK);
        var steps = QuoteApprovalChain.Read((await WithDbAsync(db =>
            db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).ApprovalStepsJson);
        steps.Should().HaveCountGreaterThan(1);
        steps.Skip(1).Should().OnlyContain(step => step.RoleCode == "DEPT_HEAD:PROCUREMENT");
    });

    [Fact]
    public async Task QuoteWorkflow_CannotUseARoleThatCannotApproveQuotes() => await WithQuoteWorkflowAsync(async () =>
    {
        // The Board has no quote approval permission, so nobody could decide that step.
        var response = await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false), ("BGD", false));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("code").GetString().Should().Be("QUOTE_WORKFLOW_STEPS_BLOCKED");
        var item = body.GetProperty("params").GetProperty("items").EnumerateArray().Single();
        item.GetProperty("step").GetInt32().Should().Be(2);
        item.GetProperty("issue").GetString().Should().Be("RoleCannotApprove");
        item.GetProperty("roleLabelKey").GetString().Should().Be("rbac.role.BGD.label");
    });

    [Fact]
    public async Task QuoteApproval_SentBeforeChains_IsDecidedByItsOneProcurementManager()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);
        // As a quote waiting when this release is deployed: one approver and no chain.
        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(q => q.Id == quoteId);
            quote.ApprovalStepsJson = null;
            quote.ApprovalStepIndex = null;
            return await db.SaveChangesAsync();
        });

        (await DecideAsAsync("DEPT_HEAD:CRM", quoteId, "approve")).StatusCode
            .Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
        (await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).Status
            .Should().Be(QuoteStatus.Approved);
    }

    [Fact]
    public async Task QuoteApproval_NextApproverNoLongerEligible_StopsTheHandOverAndSaysWhatToDo() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false), ("ADMIN", false))).EnsureSuccessStatusCode();
        var admin = await UserIdAsync("ADMIN");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:PROCUREMENT"), admin))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await WithUserInactiveAsync(admin, async () =>
        {
            // The quote says so before anyone decides.
            var shown = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
            var steps = shown.GetProperty("approvalSteps").EnumerateArray().ToList();
            steps[0].GetProperty("available").GetBoolean().Should().BeTrue();
            steps[1].GetProperty("available").GetBoolean().Should().BeFalse();

            // Negative: step 1 cannot hand the quote to someone who cannot decide it.
            var approve = await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "approve");
            approve.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(approve);
            body.GetProperty("code").GetString().Should().Be("QUOTE_NEXT_APPROVER_UNAVAILABLE");
            body.GetProperty("params").GetProperty("step").GetInt32().Should().Be(2);
            var waiting = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
            waiting.ApprovalStepIndex.Should().Be(0, "the quote stays with step 1");
            (await WithDbAsync(db => db.QuoteApprovalEmails.CountAsync(e => e.QuoteId == quoteId && e.ApproverUserId == admin)))
                .Should().Be(0, "no request goes to someone who cannot decide");

            // The way out: step 1 rejects, and Sales can send it again with someone else.
            (await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "reject-internal", "Người duyệt bước 2 đã nghỉ việc"))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId))).Status
                .Should().Be(QuoteStatus.Draft);
        });
    });

    [Fact]
    public async Task QuoteApproval_WithdrawnBySales_OnlyWhenTheApproverCanNoLongerDecide()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        var draftVersion = await QuoteRowVersionAsync(quoteId);
        (await SubmitWithApprovalAsync(quoteId)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Negative: a page out of date is told to reload, not judged on the quote as it is now.
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval", new { rowVersion = draftVersion }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        // Negative: without the version the user saw, nothing is withdrawn.
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval", new { }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // Negative: while the Procurement Manager can still decide, Sales cannot take it back,
        // even when their email no longer works (it only affects the request email).
        var procurementId = await UserIdAsync("DEPT_HEAD:PROCUREMENT");
        var email = await WithDbAsync(db => db.Users.Where(user => user.Id == procurementId)
            .Select(user => user.Email).SingleAsync());
        await SetUserEmailAsync(procurementId, "khong-con-email");
        try
        {
            var early = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval",
                new { rowVersion = await QuoteRowVersionAsync(quoteId) });
            early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(early)).GetProperty("code").GetString().Should().Be("QUOTE_WITHDRAW_APPROVER_AVAILABLE");
            (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
                .GetProperty("approvalApproverAvailable").GetBoolean().Should().BeTrue();
        }
        finally { await SetUserEmailAsync(procurementId, email); }

        var procurement = await UserIdAsync("DEPT_HEAD:PROCUREMENT");
        await WithUserInactiveAsync(procurement, async () =>
        {
            var shown = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
            shown.GetProperty("approvalApproverAvailable").GetBoolean().Should().BeFalse();

            var withdrawn = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval",
                new { note = "Trưởng phòng Cung ứng nghỉ phép dài ngày", rowVersion = await QuoteRowVersionAsync(quoteId) });
            withdrawn.StatusCode.Should().Be(HttpStatusCode.OK, await withdrawn.Content.ReadAsStringAsync());
            var quote = await WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(q => q.Id == quoteId));
            quote.Status.Should().Be(QuoteStatus.Draft);
            quote.ApprovalApproverUserId.Should().BeNull();
            quote.ApprovalStepsJson.Should().BeNull();
            (await WithDbAsync(db => db.QuoteApprovalLogs.AnyAsync(log => log.QuoteId == quoteId &&
                log.Action == QuoteWorkflowAction.WithdrawApproval &&
                log.Note == "Trưởng phòng Cung ứng nghỉ phép dài ngày"))).Should().BeTrue();
        });

        // Back at work with the old page open: they are told the quote is no longer waiting,
        // not that they lost their role.
        var late = await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "approve");
        late.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(late)).GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_NOT_PENDING");
    }

    [Fact]
    public async Task QuoteApproval_EveryoneInTheChain_SeesTheQuote_WithoutSeeingAllQuotes() => await WithQuoteWorkflowAsync(async () =>
    {
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false), ("ADMIN", false))).EnsureSuccessStatusCode();
        await WithoutViewAllAsync("DEPT_HEAD:PROCUREMENT", async () =>
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
            var quoteId = await CreateQuoteAsync();
            (await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:PROCUREMENT"), await UserIdAsync("ADMIN")))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await DecideAsAsync("DEPT_HEAD:PROCUREMENT", quoteId, "approve")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await WithDbAsync(db => db.QuoteChainApprovers.Where(item => item.QuoteId == quoteId)
                    .Select(item => item.UserId).OrderBy(id => id).ToListAsync()))
                .Should().BeEquivalentTo(new[] { await UserIdAsync("DEPT_HEAD:PROCUREMENT"), await UserIdAsync("ADMIN") });

            // Step 1 already approved and the quote moved on: it still opens and lists for them.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:PROCUREMENT"));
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
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:PROCUREMENT", false), ("DEPT_HEAD:PROCUREMENT", false)))
            .EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        var procurement = await UserIdAsync("DEPT_HEAD:PROCUREMENT");

        var body = await ReadJsonAsync(await SubmitWithChainAsync(quoteId, procurement, procurement));

        body.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_PERSON_TWICE");
        body.GetProperty("params").GetProperty("name").GetString().Should().NotBeNullOrWhiteSpace();
    });

    [Fact]
    public async Task QuoteWorkflow_SavedBeforeTheChecks_ShowsTheStepNobodyCanApprove() => await WithQuoteWorkflowAsync(async () =>
    {
        // As a database where an administrator edited the old chain before this release, so the
        // migration left "Sales Manager, then Board" in place: the Board cannot approve quotes.
        (await SaveQuoteWorkflowAsync(("DEPT_HEAD:CRM", false))).EnsureSuccessStatusCode();
        await WithDbAsync(async db =>
        {
            var row = await db.WorkflowConfigs.SingleAsync(item => item.Module == "quotes" && item.Action == "approve");
            row.StepsJson = """[{"order":1,"name":"Trưởng phòng Kinh doanh duyệt","approverRoleCode":"DEPT_HEAD:CRM","slaHours":24,"requireAllApprovers":false},{"order":2,"name":"Ban Giám đốc phê duyệt","approverRoleCode":"BGD","slaHours":48,"requireAllApprovers":true}]""";
            return await db.SaveChangesAsync();
        });

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var quoteWorkflow = (await ReadJsonAsync(await Client.GetAsync("/api/workflows?includeInactive=true")))
            .EnumerateArray().Single(item => item.GetProperty("module").GetString() == "quotes" &&
                item.GetProperty("action").GetString() == "approve");
        var issue = quoteWorkflow.GetProperty("stepIssues").EnumerateArray().Single();
        issue.GetProperty("order").GetInt32().Should().Be(2);
        issue.GetProperty("issue").GetString().Should().Be("RoleCannotApprove");

        // Sales hears the same at submission, with the step and its role.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var quoteId = await CreateQuoteAsync();
        var body = await ReadJsonAsync(await SubmitWithChainAsync(quoteId, await UserIdAsync("DEPT_HEAD:CRM")));
        body.GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_STEP_NO_APPROVER");
        body.GetProperty("params").GetProperty("step").GetInt32().Should().Be(2);
        body.GetProperty("params").GetProperty("roleLabelKey").GetString().Should().Be("rbac.role.BGD.label");
    });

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

    /// <summary>Runs a test while the role cannot see every quote, then gives the grant back.</summary>
    private async Task WithoutViewAllAsync(string roleCode, Func<Task> test)
    {
        var grant = await WithDbAsync(db => db.RolePermissions.AsNoTracking()
            .Where(item => item.Role.Code == roleCode && item.Permission.Module == "crm.quotes" &&
                item.Permission.Action == "view.all")
            .Select(item => new { item.RoleId, item.PermissionId }).SingleOrDefaultAsync());
        if (grant is not null)
            await WithDbAsync(async db =>
            {
                db.RolePermissions.Remove(await db.RolePermissions.SingleAsync(item =>
                    item.RoleId == grant.RoleId && item.PermissionId == grant.PermissionId));
                return await db.SaveChangesAsync();
            });
        try { await test(); }
        finally
        {
            if (grant is not null)
                await WithDbAsync(async db =>
                {
                    db.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission
                    {
                        RoleId = grant.RoleId,
                        PermissionId = grant.PermissionId,
                    });
                    return await db.SaveChangesAsync();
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

    private async Task<HttpResponseMessage> SaveQuoteWorkflowAsync(params (string Role, bool Everyone)[] steps)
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
                steps = steps.Select((step, index) => new
                {
                    order = index + 1,
                    name = $"Bước {index + 1}",
                    approverRoleCode = step.Role,
                    slaHours = 24,
                    requireAllApprovers = step.Everyone,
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
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        var projectId = await AttachSharedProjectAsync(quoteId);
        var managerEmail = await WithDbAsync(async db =>
        {
            var manager = await db.Users.Include(user => user.RoleEntity).SingleAsync(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:CRM"]);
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
        var approverId = await WithDbAsync(db => db.Users.Where(user =>
            user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:PROCUREMENT"])
            .Select(user => user.Id).SingleAsync());
        var rowVersion = quote.GetProperty("rowVersion").GetString();
        var preview = await ReadJsonAsync(await Client.PostAsJsonAsync(
            $"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserId = approverId, rowVersion }));
        preview.GetProperty("ccEmails").EnumerateArray().Select(item => item.GetString())
            .Should().Equal(managerEmail);
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserId = approverId,
            previewToken = preview.GetProperty("previewToken").GetString(),
            rowVersion,
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var queued = await WithDbAsync(db => db.QuoteApprovalEmails
            .SingleAsync(email => email.QuoteId == quoteId));
        queued.CcEmailsJson.Should().Contain(managerEmail);
        queued.CcEmailsJson.Should().NotContain("warehouse");
    }

    [Fact]
    public async Task Submit_RejectsSelfApprovalAndMismatchedPreviewWithoutChangingQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var rowVersion = quote.GetProperty("rowVersion").GetString();
        var senderId = quote.GetProperty("ownerUserId").GetInt32();
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserId = senderId, rowVersion }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var candidates = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/approval-candidates"));
        var approverId = candidates.EnumerateArray()
            .First(candidate => candidate.GetProperty("roleCode").GetString() == "DEPT_HEAD:PROCUREMENT")
            .GetProperty("id").GetInt32();
        var preview = await ReadJsonAsync(await Client.PostAsJsonAsync(
            $"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserId = approverId, rowVersion }));
        (await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserId = approverId,
            previewToken = preview.GetProperty("previewToken").GetString() + "tampered",
            rowVersion,
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}")))
            .GetProperty("status").GetString().Should().Be("Draft");
        (await WithDbAsync(db => db.QuoteApprovalEmails.CountAsync(email => email.QuoteId == quoteId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task ApprovalTemplate_RequiresSettingsPermissionAndSafeEditableContent()
    {
        const string path = "/api/site-settings/quote-approval-template";
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PutAsJsonAsync(path, new { subject = "Changed", body = "<p>Changed</p>" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var original = await ReadJsonAsync(await Client.GetAsync(path));
        var unsafeBody = "<script>alert(1)</script><a href=\"{{quoteUrl}}\">{{quoteCode}}</a>";
        (await Client.PutAsJsonAsync(path, new { subject = "Quote {{quoteCode}}", body = unsafeBody }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unchanged = await ReadJsonAsync(await Client.GetAsync(path));
        unchanged.GetProperty("body").GetString().Should().Be(original.GetProperty("body").GetString());

        var body = "<p>Quote {{quoteCode}}</p><a href=\"{{quoteUrl}}\">Open</a>";
        var saved = await Client.PutAsJsonAsync(path,
            new { subject = "Quote {{quoteCode}}", body });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        var persisted = await ReadJsonAsync(await Client.GetAsync(path));
        persisted.GetProperty("body").GetString().Should().Contain(body)
            .And.Contain("max-width:600px");
    }

    [Fact]
    public async Task DecisionTemplate_RoundTripsWithoutTouchingTheRequestTemplate()
    {
        const string path = "/api/site-settings/quote-approval-template";
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var original = await ReadJsonAsync(await Client.GetAsync(path));
        original.GetProperty("decisionSubject").GetString().Should().Contain("{{quoteCode}}");
        var originalRequestSubject = original.GetProperty("subject").GetString();

        var decisionBody = "<p>Kết quả {{quoteCode}}: {{decisionLabel}}</p>"
            + "<a href=\"{{quoteUrl}}\">Mở báo giá</a> {{decisionNote}}";
        var saved = await Client.PutAsJsonAsync(path,
            new { decisionSubject = "Kết quả {{quoteCode}}", decisionBody });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);

        var persisted = await ReadJsonAsync(await Client.GetAsync(path));
        persisted.GetProperty("decisionBody").GetString().Should().Contain(decisionBody)
            .And.Contain("max-width:600px");
        persisted.GetProperty("subject").GetString().Should().Be(originalRequestSubject);

        (await Client.PutAsJsonAsync(path, new { decisionSubject = "Thiếu nội dung" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PutAsJsonAsync(path,
                new { decisionBody = "<p>{{quoteCode}}</p><a href=\"https://evil.example\">x</a>" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Submit_Approve_Send_HappyPath()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        (await SubmitWithApprovalAsync(quoteId))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var approved = await ApproveAsSuperAdminAsync(quoteId, new { note = "Đồng ý" });
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        var decision = await WithDbAsync(db => db.QuoteApprovalEmails
            .SingleAsync(email => email.QuoteId == quoteId && email.Kind == "Decision"));
        decision.Decision.Should().Be("Approved");
        var authorEmail = await WithDbAsync(db => db.Quotes
            .Where(q => q.Id == quoteId).Select(q => q.Owner!.Email).SingleAsync());
        decision.ToEmail.Should().Be(authorEmail);
        var approvedQuote = await ReadJsonAsync(approved);
        await CreateApprovedFinanceReviewAsync(
            await AttachSharedProjectAsync(quoteId), "FinanceCommercialReview", quoteId: quoteId);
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
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApproveAsSuperAdminAsync(quoteId, new { }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var approvedQuote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        await CreateApprovedFinanceReviewAsync(
            await AttachSharedProjectAsync(quoteId), "FinanceCommercialReview", quoteId: quoteId);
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
        var quoteId = await CreateQuoteAsync();
        (await SubmitWithApprovalAsync(quoteId))
            .EnsureSuccessStatusCode();
        (await ApproveAsSuperAdminAsync(quoteId, new { }))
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
        var quoteId = await CreateQuoteAsync();
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var opportunityId = quote.GetProperty("opportunityId").GetInt32();
        (await SubmitWithApprovalAsync(quoteId)).EnsureSuccessStatusCode();
        (await ApproveAsSuperAdminAsync(quoteId, new { })).EnsureSuccessStatusCode();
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
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await DeleteQuoteAsync(9999999, new string('a', 64), "QT-MISSING", "AAAAAAAAAAA="))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_WithoutManagePermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.DeleteAsync("/api/quotes/9999999")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_OtherOwnersQuote_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        (await DeleteQuoteAsync(quoteId, new string('a', 64), "QT-HIDDEN", "AAAAAAAAAAA="))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_RejectsWhitespaceConfirmationMissingAndStaleRowVersionWithoutCreatingOperation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var quoteId = await CreateQuoteAsync();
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
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}/deletion-impact"));
        await WithDbAsync(async db =>
        {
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

    private async Task<int> CreateCustomerAsync()
    {
        var res = await Client.PostAsJsonAsync("/api/customers", new
        {
            type = "Individual",
            name = "Q-Customer " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Contact",
                phone = "0922" + Random.Shared.Next(100000, 999999),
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
            name = "Q-Deal " + Guid.NewGuid().ToString("N")[..6],
            customerId,
            estimatedValue = 500_000_000m,
            winProbability = 40,
        });
        res.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
        // These tests quote the opportunity; Cổng 1 is covered in OpportunityAssessmentTests.
        await PassGate1Async(id);
        return id;
    }

    private async Task<HttpResponseMessage> SubmitWithApprovalAsync(int quoteId)
    {
        var quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var approverId = await WithDbAsync(db => db.Users.AsNoTracking()
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:PROCUREMENT"])
            .Select(user => user.Id).SingleAsync());
        var rowVersion = quote.GetProperty("rowVersion").GetString();
        var previewResponse = await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserId = approverId, rowVersion });
        previewResponse.EnsureSuccessStatusCode();
        var preview = await ReadJsonAsync(previewResponse);
        return await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserId = approverId,
            rowVersion,
            previewToken = preview.GetProperty("previewToken").GetString(),
        });
    }

    private async Task<HttpResponseMessage> ApproveAsSuperAdminAsync(int quoteId, object body)
    {
        var prior = Client.DefaultRequestHeaders.Authorization;
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:PROCUREMENT"));
            return await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", body);
        }
        finally { Client.DefaultRequestHeaders.Authorization = prior; }
    }

    private async Task<int> CreateQuoteAsync()
    {
        var oppId = await CreateOpportunityAsync();
        var rateCatalogId = await CreateRateCatalogAsync(5_000_000m);
        var res = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId = oppId,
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
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    /// <summary>
    /// The quoted deal must share an <c>OperationalProject</c> with Finance so
    /// the pre-contract commercial review can be recorded (§5). Opportunities
    /// created straight through the API start without a project, so the test
    /// opens one and links both the opportunity and the quote.
    /// </summary>
    private Task<int> AttachSharedProjectAsync(int quoteId) => WithDbAsync(async db =>
    {
        var quote = await db.Quotes.Include(item => item.Opportunity)
            .SingleAsync(item => item.Id == quoteId);
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-QUOTE").ToUpperInvariant(),
            Name = "Quote shared project",
            CustomerId = quote.Opportunity.CustomerId,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        quote.OperationalProjectId = project.Id;
        quote.Opportunity.OperationalProjectId = project.Id;
        await db.SaveChangesAsync();
        return project.Id;
    });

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
