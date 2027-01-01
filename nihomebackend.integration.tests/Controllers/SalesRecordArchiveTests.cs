using System.Text.Json;
using FluentAssertions;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Archive and restore of the Kinh doanh records, run as the sales actors.</summary>
public class SalesRecordArchiveTests : IntegrationTestBase
{
    private const string Reason = "Khách hoãn kế hoạch sang năm sau";

    public SalesRecordArchiveTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Lead_Archived_LeavesTheList_IsReadOnly_AndComesBack()
    {
        await SignInAsync("SALE");
        var created = await Client.PostAsJsonAsync("/api/leads", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Anh Phúc " + Guid.NewGuid().ToString("N")[..6],
            phone = "0900000000",
            sourceCode = "marketing",
        });
        created.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        (await ArchiveAsync("leads", id, "  ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ArchiveAsync("leads", id)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ListedIdsAsync("/api/leads?pageSize=200")).Should().NotContain(id);
        (await ListedIdsAsync("/api/leads?pageSize=200&archived=true")).Should().Contain(id);
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/leads/{id}"));
        detail.GetProperty("archiveReason").GetString().Should().Be(Reason);

        var write = await Client.PostAsJsonAsync($"/api/leads/{id}/activities",
            new { type = "Call", content = "Gọi lại khách" });
        await ShouldFailAsync(write, HttpStatusCode.Conflict, "RECORD_ARCHIVED");

        (await Client.PostAsync($"/api/leads/{id}/restore", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListedIdsAsync("/api/leads?pageSize=200")).Should().Contain(id);
    }

    [Fact]
    public async Task Opportunity_IsArchivedAfterItsQuote_AndTheQuoteWaitsForIt()
    {
        await SignInAsync("SALE");
        var (opportunityId, quoteId) = await SeedDealAsync(QuoteStatus.Draft);

        await ShouldFailAsync(await ArchiveAsync("opportunities", opportunityId),
            HttpStatusCode.Conflict, "RECORD_ARCHIVE_BLOCKED");

        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ArchiveAsync("opportunities", opportunityId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListedIdsAsync("/api/opportunities?pageSize=200")).Should().NotContain(opportunityId);

        await ShouldFailAsync(await Client.PostAsync($"/api/quotes/{quoteId}/restore", null),
            HttpStatusCode.Conflict, "RECORD_PARENT_ARCHIVED");
        (await Client.PostAsync($"/api/opportunities/{opportunityId}/restore", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.PostAsync($"/api/quotes/{quoteId}/restore", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task StandaloneFileQuoteCanArchiveAndRestoreUnlessItsCustomerIsArchived()
    {
        await SignInAsync("SALE");
        var (customerId, quoteId) = await WithDbAsync(async db =>
        {
            var owner = UserIdOf(Client);
            var customer = new Customer { Name = "Standalone quote customer", OwnerUserId = owner };
            var quote = new Quote
            {
                Code = "QT-FILE-" + Guid.NewGuid().ToString("N")[..8],
                Customer = customer,
                OwnerUserId = owner,
                Method = QuoteMethod.File,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return (customer.Id, quote.Id);
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await SignInAsync("SALE");
        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.PostAsync($"/api/quotes/{quoteId}/restore", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ArchiveAsync("customers", customerId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldFailAsync(await Client.PostAsync($"/api/quotes/{quoteId}/restore", null),
            HttpStatusCode.Conflict, "CUSTOMER_ARCHIVE_PARENT");
    }

    [Fact]
    public async Task ApprovedQuote_NeedsTheApproveRightToArchive()
    {
        await SignInAsync("SALE");
        var (_, quoteId) = await SeedDealAsync(QuoteStatus.Approved);

        await ShouldFailAsync(await ArchiveAsync("quotes", quoteId),
            HttpStatusCode.Forbidden, "RECORD_ARCHIVE_NEEDS_APPROVE");

        await SignInAsync("DEPT_HEAD:CRM");
        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Purge_OfARecordStillInUse_IsRefusedEvenForAdmin()
    {
        await SignInAsync("SALE");
        var (_, quoteId) = await SeedDealAsync(QuoteStatus.Draft);

        await SignInAsAdminAsync();

        await ShouldFailAsync(await Client.GetAsync($"/api/quotes/{quoteId}/deletion-impact"),
            HttpStatusCode.BadRequest, "RECORD_NOT_ARCHIVED");
    }

    [Fact]
    public async Task ArchivedQuote_AnswersApprovalCallsWithArchived()
    {
        await SignInAsync("SALE");
        var (_, quoteId) = await SeedDealAsync(QuoteStatus.Draft);
        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldFailAsync(
            await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview", new { }),
            HttpStatusCode.Conflict, "RECORD_ARCHIVED");
        await ShouldFailAsync(await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new { }),
            HttpStatusCode.Conflict, "RECORD_ARCHIVED");
        // A page opened before the archive holds an old version; "archived" still wins over "reload".
        await ShouldFailAsync(await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/withdraw-approval",
            new { rowVersion = "AAAAAAAAAAE=" }), HttpStatusCode.Conflict, "RECORD_ARCHIVED");
        await SignInAsync("DEPT_HEAD:CRM");
        await ShouldFailAsync(await Client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", new { }),
            HttpStatusCode.Conflict, "RECORD_ARCHIVED");
    }

    [Fact]
    public async Task PurgeImpact_NamesTheLinksThePurgeClears()
    {
        await SignInAsync("SALE");
        var owner = UserIdOf(Client);
        var (_, quoteId) = await SeedDealAsync(QuoteStatus.Draft);
        var (opportunityId, otherQuoteId) = await SeedDealAsync(QuoteStatus.Draft);
        await WithDbAsync(async db =>
        {
            db.OpportunityAssessments.Add(new OpportunityAssessment { OpportunityId = opportunityId });
            return await db.SaveChangesAsync();
        });
        var leadId = await WithDbAsync(async db =>
        {
            var lead = new Lead { Name = "Anh Lâm", Phone = "0900000001", OwnerUserId = owner };
            db.Leads.Add(lead);
            await db.SaveChangesAsync();
            db.ContactMessages.Add(new ContactMessage { Name = "Anh Lâm", LeadId = lead.Id });
            db.DepartmentWorkPackages.Add(new DepartmentWorkPackage
            {
                Code = "WP-IMPACT-" + quoteId,
                SourceQuoteId = quoteId,
                DepartmentRoleGroupId = 1,
                LeadUserId = owner,
                Status = WorkPackageStatus.Completed,
            });
            await db.SaveChangesAsync();
            return lead.Id;
        });
        (await ArchiveAsync("leads", leadId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ArchiveAsync("quotes", otherQuoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ArchiveAsync("opportunities", opportunityId)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await SignInAsAdminAsync();

        (await ImpactKeysAsync($"/api/opportunities/{opportunityId}/deletion-impact", "Delete"))
            .Should().Contain("opportunity.assessment");
        (await UnlinkedAsync($"/api/leads/{leadId}/deletion-impact")).Should().Contain("lead.contactMessages");
        (await UnlinkedAsync($"/api/quotes/{quoteId}/deletion-impact")).Should().Contain("quote.workPackages");

        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/leads/{leadId}/deletion-impact"));
        using var purge = new HttpRequestMessage(HttpMethod.Delete, $"/api/leads/{leadId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                rowVersion = (await ReadJsonAsync(await Client.GetAsync($"/api/leads/{leadId}")))
                    .GetProperty("rowVersion").GetString(),
            }),
        };
        (await Client.SendAsync(purge)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var logged = await WithDbAsync(db => Task.FromResult(db.AuditLogs.Single(entry =>
            entry.Action == "lead.delete" && entry.ResourceId == leadId.ToString()).OldValueJson));
        using var before = JsonDocument.Parse(logged!);
        before.RootElement.GetProperty("ArchiveReason").GetString().Should().Be(Reason);
        before.RootElement.GetProperty("Status").GetString().Should().Be("New");
        before.RootElement.TryGetProperty("RestoreUntil", out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("surveys", "SALE")]
    [InlineData("tenders", "SALE")]
    [InlineData("capability-documents", "DEPT_HEAD:CRM")]
    public async Task PreContractRecord_Archived_LeavesTheList_AndComesBack(string resource, string role)
    {
        await SignInAsync(role);
        var id = await SeedPreContractRecordAsync(resource);

        (await ArchiveAsync(resource, id)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ListedIdsAsync($"/api/{resource}?pageSize=200")).Should().NotContain(id);
        (await ListedIdsAsync($"/api/{resource}?pageSize=200&archived=true")).Should().Contain(id);

        (await Client.PostAsync($"/api/{resource}/{id}/restore", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListedIdsAsync($"/api/{resource}?pageSize=200")).Should().Contain(id);
    }

    [Fact]
    public async Task SurveyParticipant_CanReadButCannotArchiveTheSurvey()
    {
        await SignInAsync("SALE");
        var actor = UserIdOf(Client);
        var id = await SeedPreContractRecordAsync("surveys");
        async Task AssertAvailabilityAsync(bool available)
        {
            var detail = await ReadJsonAsync(await Client.GetAsync($"/api/surveys/{id}"));
            var list = await ReadJsonAsync(await Client.GetAsync($"/api/surveys?search={detail.GetProperty("code").GetString()}"));
            var row = list.GetProperty("items").EnumerateArray().Single();
            foreach (var survey in new[] { detail, row })
                survey.GetProperty("archiveActions").GetProperty("canArchive").GetBoolean().Should().Be(available);
        }

        await AssertAvailabilityAsync(true);
        await WithDbAsync(async db =>
        {
            var survey = (await db.Surveys.FindAsync(id))!;
            survey.SurveyorUserId = null;
            survey.Participants.Add(new SurveyParticipant { UserId = actor });
            await db.SaveChangesAsync();
        });

        await AssertAvailabilityAsync(false);
        (await ArchiveAsync("surveys", id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SurveyEvidenceRejection_IdentifiesTheSurveyForTranslation()
    {
        await SignInAsync("SALE");
        var id = await SeedPreContractRecordAsync("surveys");
        var code = await WithDbAsync(async db =>
        {
            var survey = (await db.Surveys.FindAsync(id))!;
            var project = await db.OperationalProjects.FindAsync(survey.OperationalProjectId);
            var assessment = new OpportunityAssessment
            {
                Opportunity = new Opportunity
                {
                    Name = "Nhà xưởng An Phú",
                    CustomerId = project!.CustomerId,
                    OperationalProjectId = project.Id,
                },
                Status = OpportunityAssessmentStatus.PendingApproval,
            };
            db.OpportunityAssessments.Add(assessment);
            survey.LinkedOpportunity = assessment.Opportunity;
            survey.Status = SurveyStatus.Completed;
            await db.SaveChangesAsync();
            return survey.Code;
        });

        var response = await Client.PostAsync($"/api/surveys/{id}/reopen", null);
        await ShouldFailAsync(response, HttpStatusCode.BadRequest, "SURVEY_GATE1_EVIDENCE");
        (await ReadJsonAsync(response)).GetProperty("params").GetProperty("surveyCode").GetString().Should().Be(code);
    }

    [Fact]
    public async Task Sales_CannotArchiveASubmittedTender_OrACapabilityDocument()
    {
        await SignInAsync("SALE");
        var tenderId = await SeedPreContractRecordAsync("tenders", TenderStatus.Submitted);
        var documentId = await SeedPreContractRecordAsync("capability-documents");

        await ShouldFailAsync(await ArchiveAsync("tenders", tenderId),
            HttpStatusCode.Forbidden, "RECORD_ARCHIVE_NEEDS_APPROVE");
        (await ArchiveAsync("capability-documents", documentId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ArchivedTender_WithAnUnfinishedChecklist_AnswersSubmitWithArchived()
    {
        await SignInAsync("DEPT_HEAD:CRM");
        var id = await SeedPreContractRecordAsync("tenders");
        (await ArchiveAsync("tenders", id)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var rowVersion = (await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{id}")))
            .GetProperty("rowVersion").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/tenders/{id}/submit")
        {
            Content = JsonContent.Create(new { submissionChannel = "Cổng đấu thầu quốc gia", rowVersion }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        await ShouldFailAsync(await Client.SendAsync(request), HttpStatusCode.Conflict, "RECORD_ARCHIVED");
    }

    private async Task<int> SeedPreContractRecordAsync(string resource, TenderStatus status = TenderStatus.Preparing)
    {
        var actor = UserIdOf(Client);
        var code = Guid.NewGuid().ToString("N")[..8];
        return await WithDbAsync(async db =>
        {
            var customer = new Customer { Name = "Công ty An Phú", Type = CustomerType.Company, OwnerUserId = actor };
            object record = resource switch
            {
                "surveys" => new Survey
                {
                    Code = "SV-ARC-" + code,
                    Location = "Lô A5, KCN Quế Võ",
                    SurveyDate = DateTime.UtcNow,
                    SurveyorUserId = actor,
                    OperationalProject = new OperationalProject
                    {
                        Code = "PJ-ARC-" + code,
                        Name = "Nhà xưởng An Phú",
                        Customer = customer,
                    },
                },
                "tenders" => new Tender
                {
                    Code = "TD-ARC-" + code,
                    Name = "Gói thầu nhà xưởng An Phú",
                    Customer = customer,
                    Status = status,
                    InvitationReceivedByUserId = actor,
                    SubmissionDeadline = DateTime.UtcNow.AddDays(14),
                },
                _ => new CapabilityDocument { Name = "ISO 9001 " + code, TagCode = "iso" },
            };
            db.Add(record);
            await db.SaveChangesAsync();
            return (int)db.Entry(record).Property("Id").CurrentValue!;
        });
    }

    private Task<List<string?>> UnlinkedAsync(string url) => ImpactKeysAsync(url, "Unlink");

    private async Task<List<string?>> ImpactKeysAsync(string url, string action)
    {
        var impact = await ReadJsonAsync(await Client.GetAsync(url));
        return impact.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("action").GetString() == action)
            .Select(item => item.GetProperty("key").GetString())
            .ToList();
    }

    [Fact]
    public async Task ArchivedDeal_RefusesANewQuote_ADocument_AndADesignProject()
    {
        await SignInAsync("SALE");
        var (opportunityId, quoteId) = await SeedDealAsync(QuoteStatus.Draft);
        (await ArchiveAsync("quotes", quoteId)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var form = new MultipartFormDataContent { { new ByteArrayContent("%PDF-1.4"u8.ToArray()), "file", "ban-ve.pdf" } };
        await ShouldFailAsync(await Client.PostAsync($"/api/quotes/{quoteId}/documents", form),
            HttpStatusCode.Conflict, "RECORD_ARCHIVED");

        (await ArchiveAsync("opportunities", opportunityId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldFailAsync(await Client.PostAsJsonAsync("/api/quotes", new { opportunityId }),
            HttpStatusCode.Conflict, "RECORD_ARCHIVED");
        await ShouldFailAsync(
            await Client.PostAsJsonAsync($"/api/opportunities/{opportunityId}/design-project", new { name = "Thiết kế" }),
            HttpStatusCode.Conflict, "RECORD_ARCHIVED");
    }

    private async Task SignInAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
    }

    /// <summary>A customer, opportunity and quote owned by the signed-in sales user.</summary>
    private async Task<(int OpportunityId, int QuoteId)> SeedDealAsync(QuoteStatus status)
    {
        var owner = UserIdOf(Client);
        return await WithDbAsync(async db =>
        {
            var customer = new Customer { Name = "Công ty An Phú", Type = CustomerType.Company, OwnerUserId = owner };
            var opportunity = new Opportunity { Name = "Nhà xưởng An Phú", Customer = customer, OwnerUserId = owner };
            var quote = new Quote
            {
                Code = "QT-ARC-" + Guid.NewGuid().ToString("N")[..8],
                Opportunity = opportunity,
                Customer = opportunity.Customer,
                CustomerId = opportunity.CustomerId,
                OwnerUserId = owner,
                Status = status,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return (opportunity.Id, quote.Id);
        });
    }

    private Task<HttpResponseMessage> ArchiveAsync(string resource, int id, string reason = Reason) =>
        Client.PostAsJsonAsync($"/api/{resource}/{id}/archive", new { reason });

    private async Task<List<int>> ListedIdsAsync(string url)
    {
        var body = await ReadJsonAsync(await Client.GetAsync(url));
        var items = body.ValueKind == JsonValueKind.Array ? body : body.GetProperty("items");
        return items.EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).ToList();
    }

    private static async Task ShouldFailAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }
}
