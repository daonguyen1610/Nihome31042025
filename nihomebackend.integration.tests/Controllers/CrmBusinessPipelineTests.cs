using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class CrmBusinessPipelineTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task AgreedValue_OpportunityToSignedContractAndWon_NeedsNoQuote()
    {
        await LoginAsync("DEPT_HEAD:CRM");
        var lead = await WriteAsync(HttpMethod.Post, "/api/leads", new
        {
            ownerUserId = UserIdOf(Client),
            name = UniqueSlug("Factory owner agreed value"),
            phone = "09" + Random.Shared.Next(10_000_000, 99_999_999),
            sourceCode = "marketing",
        });
        lead = await WriteAsync(HttpMethod.Post, $"/api/leads/{Id(lead)}/convert",
            new { note = "Khách đã thống nhất giá trị cải tạo nhà xưởng" });
        var customerId = lead.GetProperty("convertedCustomerId").GetInt32();
        var opportunity = await ReadAsync($"/api/opportunities/{lead.GetProperty("convertedOpportunityId").GetInt32()}");
        var opportunityPath = $"/api/opportunities/{Id(opportunity)}";
        await PassGate1Async(Id(opportunity));
        foreach (var stage in new[] { "Qualification", "Proposal", "Negotiation" })
            opportunity = await WriteAsync(HttpMethod.Patch, opportunityPath + "/stage",
                new { targetStage = stage, rowVersion = Version(opportunity) });

        var contract = await WriteAsync(HttpMethod.Post, "/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            opportunityId = Id(opportunity),
            direction = "Upstream",
            type = "DesignAndBuild",
            value = 750_000_000m,
            scopeOfWork = "Cải tạo nhà xưởng theo giá trị đã thống nhất",
        });
        contract.GetProperty("quoteId").ValueKind.Should().Be(JsonValueKind.Null);
        await UploadSignedContractScanAsync(Id(contract));
        contract = await WriteAsync(HttpMethod.Post, $"/api/contracts/{Id(contract)}/transition",
            new { newStatus = "Signed", rowVersion = await ApproveContractReviewAsync(Id(contract)) });
        contract.GetProperty("status").GetString().Should().Be("Signed");
        // Signing the contract already moved the opportunity to Won (M-04).
        opportunity = await ReadAsync(opportunityPath);
        opportunity.GetProperty("wonQuoteId").ValueKind.Should().Be(JsonValueKind.Null);
        opportunity.GetProperty("stage").GetString().Should().Be("Won");
    }

    [Theory]
    [InlineData("Won")]
    [InlineData("RevisedWon")]
    [InlineData("Lost")]
    public async Task LeadConversion_QuoteDecision_ContractAndOpportunityClosure_PreserveCommercialContext(string outcome)
    {
        await LoginAsync("DEPT_HEAD:CRM");
        var phone = "09" + Random.Shared.Next(10_000_000, 99_999_999);
        var lead = await WriteAsync(HttpMethod.Post, "/api/leads", new
        {
            ownerUserId = UserIdOf(Client),
            name = UniqueSlug("Factory investor"),
            phone,
            sourceCode = "marketing",
        });
        var leadPath = $"/api/leads/{Id(lead)}";
        var convertKey = Guid.NewGuid().ToString();
        lead = await WriteAsync(HttpMethod.Post, leadPath + "/convert", new { note = "Investor confirmed design-build requirements" }, convertKey);
        var replay = await WriteAsync(HttpMethod.Post, leadPath + "/convert", new { note = "Investor confirmed design-build requirements" }, convertKey);
        var customerId = lead.GetProperty("convertedCustomerId").GetInt32();
        var opportunityId = lead.GetProperty("convertedOpportunityId").GetInt32();
        replay.GetProperty("convertedCustomerId").GetInt32().Should().Be(customerId);
        replay.GetProperty("convertedOpportunityId").GetInt32().Should().Be(opportunityId);
        (await WithDbAsync(db => db.Customers.CountAsync(x => x.Id == customerId))).Should().Be(1);
        var opportunityPath = $"/api/opportunities/{opportunityId}";
        var opportunity = await ReadAsync(opportunityPath);
        opportunity.GetProperty("stage").GetString().Should().Be("Prospecting");
        // Conversion opens the project together with the opportunity, so the
        // contract later in this flow never stalls on an empty project picker.
        var projectId = opportunity.GetProperty("operationalProjectId").GetInt32();
        (await WithDbAsync(db => db.OperationalProjects.CountAsync(x => x.CustomerId == customerId))).Should().Be(1);
        var project = await ReadAsync($"/api/operational-projects/{projectId}");
        project.GetProperty("customerId").GetInt32().Should().Be(customerId);
        project.GetProperty("status").GetString().Should().Be("Planning");
        project.GetProperty("opportunityCount").GetInt32().Should().Be(1);

        await RejectAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = "Won", rowVersion = Version(opportunity) }, HttpStatusCode.BadRequest);
        (await ReadAsync(opportunityPath)).GetProperty("stage").GetString().Should().Be("Prospecting");
        await PassGate1Async(opportunityId);
        foreach (var stage in new[] { "Qualification", "Proposal" })
            opportunity = await WriteAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = stage, rowVersion = Version(opportunity) });

        var quote = await WriteAsync(HttpMethod.Post, "/api/quotes", new
        {
            opportunityId,
            // The default approval flow is sent by the salesperson who owns the quote.
            ownerUserId = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, QuoteApprovalTestHelper.Sender)),
            method = "Boq",
            type = "DesignAndBuild",
            expectedCost = 80_000_000m,
            packageDescription = "Factory shell design and construction",
            projectBoqRevisionId = await SeedApprovedProjectBoqAsync(opportunityId, ("FACTORY", "Factory shell", "m2", 100m, 1_000_000m)),
            discountPercent = 5m,
            vatPercent = 8m,
        });
        var originalQuoteId = Id(quote);
        await WithDbAsync(async db =>
        {
            await QuoteApprovalTestHelper.MakeOwnerTheCreatorAsync(db, originalQuoteId);
            return true;
        });
        quote = await ReadAsync($"/api/quotes/{originalQuoteId}");
        quote.GetProperty("grandTotal").GetDecimal().Should().Be(102_600_000m);
        quote.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        quote = await MoveQuoteAsync(quote, "submit");
        await LoginAsync("SALE");
        await RejectAsync(HttpMethod.Post, $"/api/quotes/{Id(quote)}/approve", new { rowVersion = Version(quote) }, HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.Quotes.SingleAsync(x => x.Id == Id(quote)))).Status.Should().Be(QuoteStatus.PendingApproval);
        await LoginAsync("DEPT_HEAD:CRM");
        quote = await MoveQuoteAsync(quote, "approve");
        if (outcome == "RevisedWon")
        {
            quote = await WriteAsync(HttpMethod.Put, $"/api/quotes/{Id(quote)}", new
            {
                rowVersion = Version(quote),
                discountPercent = 5m,
                vatPercent = 8m,
                // The revised scope is a newer approved project BOQ applied to the same quote.
                projectBoqRevisionId = await SeedApprovedProjectBoqAsync(opportunityId, ("FACTORY", "Factory shell revised scope", "m2", 100m, 900_000m)),
            });
            Id(quote).Should().Be(originalQuoteId);
            quote.GetProperty("version").GetInt32().Should().Be(2);
            var versions = (await ReadAsync($"/api/quotes/{originalQuoteId}/versions")).GetProperty("versions").EnumerateArray().ToArray();
            versions.Should().HaveCount(2);
            versions.Single(x => x.GetProperty("version").GetInt32() == 1).GetProperty("grandTotal").GetDecimal().Should().Be(102_600_000m);
            quote.GetProperty("grandTotal").GetDecimal().Should().Be(92_340_000m);
            quote = await MoveQuoteAsync(quote, "submit");
            quote = await MoveQuoteAsync(quote, "approve");
        }
        await CreateApprovedFinanceReviewAsync(projectId, "FinanceCommercialReview", quoteId: originalQuoteId);
        quote = await MoveQuoteAsync(quote, "send");
        quote.GetProperty("status").GetString().Should().Be("SentToCustomer");
        opportunity = await ReadAsync(opportunityPath);
        opportunity = await WriteAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = "Negotiation", rowVersion = Version(opportunity) });
        await RejectAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = "Won", wonQuoteId = Id(quote), rowVersion = Version(opportunity) }, HttpStatusCode.BadRequest);
        (await ReadAsync(opportunityPath)).GetProperty("stage").GetString().Should().Be("Negotiation");
        if (outcome == "Lost")
        {
            await RejectAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = "Lost", rowVersion = Version(opportunity) }, HttpStatusCode.BadRequest);
            opportunity = await WriteAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = "Lost", lostReasonCode = "price", lostNote = "Investor selected another proposal", rowVersion = Version(opportunity) });
            (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OpportunityId == opportunityId))).Should().Be(0);
        }
        else
        {
            // No operationalProjectId: the contract inherits the project the
            // quote and opportunity already belong to.
            var contract = await WriteAsync(HttpMethod.Post, "/api/contracts", new
            {
                ownerUserId = UserIdOf(Client),
                customerId,
                opportunityId,
                quoteId = Id(quote),
                direction = "Upstream",
                type = "DesignAndBuild",
                value = quote.GetProperty("grandTotal").GetDecimal(),
                scopeOfWork = "Factory shell design and construction",
            });
            await UploadSignedContractScanAsync(Id(contract));
            contract = await WriteAsync(HttpMethod.Post, $"/api/contracts/{Id(contract)}/transition", new { newStatus = "Signed", rowVersion = await ApproveContractReviewAsync(Id(contract)) });
            contract.GetProperty("status").GetString().Should().Be("Signed");
            contract.GetProperty("customerId").GetInt32().Should().Be(customerId);
            contract.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
            contract.GetProperty("quoteId").GetInt32().Should().Be(Id(quote));
            (await ReadAsync($"/api/quotes/{Id(quote)}")).GetProperty("status").GetString().Should().Be("CustomerApproved");
            contract = await ReadAsync($"/api/contracts/{Id(contract)}");
            var executeKey = Guid.NewGuid().ToString();
            var legalUsers = await ConfigureLegalActivationTeamAsync(projectId);
            var legalTemplate = await SeedPublishedLegalTemplateAsync();
            var execute = new
            {
                templateId = legalTemplate.Id,
                templateRowVersion = legalTemplate.RowVersion,
                legalLeadUserId = legalUsers.LegalLeadUserId,
                plannedStart = DateTime.UtcNow.Date,
                plannedEnd = DateTime.UtcNow.Date.AddMonths(6),
                rowVersion = Version(contract),
                permits = new[]
                {
                    new
                    {
                        permitTypeCode = "gpxd",
                        issuingAgency = "Sá»Ÿ XÃ¢y dá»±ng",
                        assigneeUserId = legalUsers.AssigneeUserId,
                        approverUserId = legalUsers.LegalLeadUserId,
                        plannedStart = DateTime.UtcNow.Date,
                        plannedEnd = DateTime.UtcNow.Date.AddMonths(3),
                        predecessorPermitTypeCodes = Array.Empty<string>(),
                    },
                },
            };
            // Attaching needs permit.checklists.manage and a contract the caller can see; the legal
            // officer on this project's team has both.
            await LoginAsync("LEGAL_OFFICER");
            var activation = await WriteAsync(HttpMethod.Post,
                $"/api/contracts/{Id(contract)}/activate-with-legal", execute, executeKey);
            var activationRetry = await WriteAsync(HttpMethod.Post,
                $"/api/contracts/{Id(contract)}/activate-with-legal", execute, executeKey);
            contract = activation.GetProperty("contract");
            activationRetry.GetProperty("contract").GetProperty("id").GetInt32().Should().Be(Id(contract));
            await LoginAsync("DEPT_HEAD:CRM");
            // The legal dossier is optional and never moves the contract; starting it is its own step.
            contract.GetProperty("status").GetString().Should().Be("Signed");
            contract = await WriteAsync(HttpMethod.Post, $"/api/contracts/{Id(contract)}/transition", new { newStatus = "InProgress", rowVersion = Version(contract) });
            (await WithDbAsync(db => db.DesignProjects.CountAsync(x => x.ContractId == Id(contract))))
                .Should().Be(0);
            opportunity = await ReadAsync(opportunityPath);
            if (opportunity.GetProperty("stage").GetString() != "Won")
                opportunity = await WriteAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = "Won", wonQuoteId = Id(quote), rowVersion = Version(opportunity) });
            (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OpportunityId == opportunityId && x.Status == ContractStatus.InProgress))).Should().Be(1);
        }
        var finalStage = outcome == "Lost" ? "Lost" : "Won";
        opportunity.GetProperty("stage").GetString().Should().Be(finalStage);
        await RejectAsync(HttpMethod.Patch, opportunityPath + "/stage", new { targetStage = "Proposal", rowVersion = Version(opportunity) }, HttpStatusCode.BadRequest);
        var final = await ReadAsync(opportunityPath);
        final.GetProperty("stage").GetString().Should().Be(finalStage);
        final.GetProperty("customerId").GetInt32().Should().Be(customerId);
        final.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        var finalProject = await ReadAsync($"/api/operational-projects/{projectId}");
        finalProject.GetProperty("opportunityCount").GetInt32().Should().Be(1);
        finalProject.GetProperty("quoteCount").GetInt32().Should().Be(1);
        finalProject.GetProperty("contractCount").GetInt32().Should().Be(outcome == "Lost" ? 0 : 1);
        final.GetProperty("closedAt").ValueKind.Should().Be(JsonValueKind.String);
        (await ReadAsync(leadPath)).GetProperty("convertedOpportunityId").GetInt32().Should().Be(opportunityId);
    }

    private Task LoginAsync(string role) => AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task<(int LegalLeadUserId, int AssigneeUserId)> ConfigureLegalActivationTeamAsync(int projectId)
    {
        return await WithDbAsync(async db =>
        {
            var salesManagerId = await db.Users.Where(user => user.PhoneNumber ==
                    TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:CRM"])
                .Select(user => user.Id).SingleAsync();
            var legalLeadUserId = await db.Users.Where(user => user.PhoneNumber ==
                    TestDataSeeder.BusinessRolePhonesByCode["LEGAL_OFFICER"])
                .Select(user => user.Id).SingleAsync();
            var assigneeUserId = await db.Users.Where(user => user.PhoneNumber ==
                    TestDataSeeder.BusinessRolePhonesByCode["ARCHITECT"])
                .Select(user => user.Id).SingleAsync();
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == projectId);
            project.ProjectManagerUserId = salesManagerId;

            foreach (var (userId, role) in new[]
            {
                (legalLeadUserId, ProjectTeamRoleCode.LegalOfficer),
                (assigneeUserId, ProjectTeamRoleCode.Architect),
            })
            {
                if (await db.OperationalProjectMembers.AnyAsync(item =>
                        item.OperationalProjectId == projectId && item.UserId == userId))
                    continue;
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = projectId,
                    UserId = userId,
                    Position = role.ToString(),
                    StartedAt = DateTime.UtcNow.AddDays(-1),
                    CreatedByUserId = salesManagerId,
                    UpdatedByUserId = salesManagerId,
                    Roles = [new OperationalProjectMemberRole
                    {
                        RoleCode = role,
                        StartedAt = DateTime.UtcNow.AddDays(-1),
                    }],
                });
            }
            await db.SaveChangesAsync();
            return (legalLeadUserId, assigneeUserId);
        });
    }

    private static int Id(JsonElement value) => value.GetProperty("id").GetInt32();
    private static string Version(JsonElement value) => value.GetProperty("rowVersion").GetString()!;
    private async Task<JsonElement> MoveQuoteAsync(JsonElement quote, string action)
    {
        if (action is "submit" or "approve")
        {
            using var response = action == "submit"
                ? await QuoteApprovalTestHelper.SubmitAsync(Client, Id(quote), Version(quote))
                : await QuoteApprovalTestHelper.ApproveAsync(Client, Id(quote), Version(quote));
            response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
            return await ReadJsonAsync(response);
        }
        if (action != "send")
            return await WriteAsync(HttpMethod.Post, $"/api/quotes/{Id(quote)}/{action}", new { rowVersion = Version(quote) });
        var preview = await ReadAsync($"/api/quotes/{Id(quote)}/email-preview");
        return await WriteAsync(HttpMethod.Post, $"/api/quotes/{Id(quote)}/send", new
        {
            rowVersion = Version(quote),
            toEmail = "khachhang@example.com",
            subject = preview.GetProperty("subject").GetString(),
            body = preview.GetProperty("body").GetString(),
        });
    }
    private async Task<JsonElement> ReadAsync(string path)
    {
        using var response = await Client.GetAsync(path);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }
    private async Task<JsonElement> WriteAsync(HttpMethod method, string path, object body, string? key = null)
    {
        using var response = await SendAsync(method, path, body, key);
        response.IsSuccessStatusCode.Should().BeTrue($"{path}: {await response.Content.ReadAsStringAsync()}");
        return await ReadJsonAsync(response);
    }
    private async Task RejectAsync(HttpMethod method, string path, object body, HttpStatusCode expected)
    {
        using var response = await SendAsync(method, path, body);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
    }
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body, string? key = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }
}
