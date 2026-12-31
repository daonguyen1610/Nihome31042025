using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class HseViolationsControllerTests : IntegrationTestBase
{
    private const string SiteCommander = "SITE_COMMANDER";
    private const string CmHead = "DEPT_HEAD:CONSTRUCTION";

    public HseViolationsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuthentication_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/operational-projects/1/hse-violations"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_AsSaleWithoutPermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        using var response = await SendAsync(HttpMethod.Post, "/api/operational-projects/1/hse-violations", ValidCreate(1));
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Purge_OfAViolationThatIsNotArchived_IsRefused()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var fixture = await CreateProjectAsync();
        using var createdResponse = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations", ValidCreate(fixture.PmUserId));
        var created = await ReadJsonAsync(createdResponse);
        var violationId = created.GetProperty("id").GetInt32();
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        using var deleteResponse = await SendAsync(
            HttpMethod.Delete,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{violationId}",
            new { });

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.HseViolations.AnyAsync(x => x.Id == violationId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Purge_OfAnArchivedDraft_UnlinksItsEvidenceAndRemovesTheViolation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var fixture = await CreateProjectAsync();
        using var createdResponse = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations", ValidCreate(fixture.PmUserId));
        var created = await ReadJsonAsync(createdResponse);
        var violationId = created.GetProperty("id").GetInt32();
        var url = $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{violationId}";
        (await ArchiveAsync(Client, url)).StatusCode.Should().Be(HttpStatusCode.OK);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var impact = await ReadJsonAsync(await Client.GetAsync($"{url}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "construction.hseEvidenceLinks" &&
            item.GetProperty("action").GetString() == "Unlink");
        using var deleteResponse = await PurgeAsync(Client, url);

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.HseViolations.AnyAsync(x => x.Id == violationId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Purge_OfAViolationWithPhotos_IsBlocked()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        using var createdResponse = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations", ValidCreate(fixture.PmUserId));
        var id = (await ReadJsonAsync(createdResponse)).GetProperty("id").GetInt32();
        var url = $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{id}";
        (await UploadAsync(url, [0xFF, 0xD8, 0xFF, 0xE0, 9], "kept.jpg", round: 0)).EnsureSuccessStatusCode();
        (await ArchiveAsync(Client, url)).StatusCode.Should().Be(HttpStatusCode.OK);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var impact = await ReadJsonAsync(await Client.GetAsync($"{url}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "construction.hseEvidence" &&
            item.GetProperty("action").GetString() == "Block");
    }

    [Theory]
    [InlineData("confirm", true)]
    [InlineData("confirm", false)]
    [InlineData("reject", true)]
    [InlineData("reject", false)]
    public async Task IndependentReview_WhenReviewerCreatedOrReportedViolation_RejectsWithoutChangingRecord(
        string action, bool reviewerCreates)
    {
        await LoginAsync(reviewerCreates ? CmHead : SiteCommander);
        var fixture = await CreateProjectAsync();
        using var createdResponse = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations", ValidCreate(fixture.PmUserId));
        createdResponse.EnsureSuccessStatusCode();
        var created = await ReadJsonAsync(createdResponse);
        await LoginAsync(CmHead);
        var reported = await TransitionAsync(fixture.ProjectId, created, "report");

        using var response = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{reported.GetProperty("id").GetInt32()}/{action}",
            new { rowVersion = reported.GetProperty("rowVersion").GetString(), reason = "Review field evidence" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await ReadJsonAsync(response);
        error.GetProperty("code").GetString().Should().Be("HSE_INDEPENDENT_REVIEW_REQUIRED");
        error.GetProperty("operation").GetString().Should().Be($"hse-violation.{action}");
        error.GetProperty("violationId").GetInt32().Should().Be(reported.GetProperty("id").GetInt32());
        error.GetProperty("message").GetString().Should().Contain("người khác");
        var unchanged = await GetAsync(fixture.ProjectId, reported.GetProperty("id").GetInt32());
        unchanged.GetProperty("status").GetString().Should().Be("Reported");
        unchanged.GetProperty("confirmedAt").ValueKind.Should().Be(JsonValueKind.Null);
        unchanged.GetProperty("rowVersion").GetString().Should().Be(reported.GetProperty("rowVersion").GetString());
        unchanged.GetProperty("events").GetArrayLength().Should().Be(reported.GetProperty("events").GetArrayLength());
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("reject")]
    [InlineData("cancel")]
    [InlineData("close")]
    [InlineData("reopen")]
    public async Task Review_AsProjectManager_IsForbidden(string action)
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        var reported = await CreateAndReportAsync(fixture);

        await LoginAsync("PM");
        using var response = await PostAsync(fixture.ProjectId, reported, action, "Review field evidence");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Close_AfterTheOwnerIsCorrected_StillRefusesWhoFixedAndRecordedTheFix()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        var violation = await CreateAndReportAsync(fixture);
        await LoginAsync(CmHead);
        violation = await TransitionAsync(fixture.ProjectId, violation, "confirm");
        violation = await TransitionAsync(fixture.ProjectId, violation, "remediate", new
        {
            remediationOwnerUserId = fixture.PmUserId,
            remediationNote = "Guard rail installed",
            rowVersion = violation.GetProperty("rowVersion").GetString(),
        });
        using var correctedResponse = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{violation.GetProperty("id").GetInt32()}/corrections",
            ValidCorrection(fixture.PmUserId, violation.GetProperty("offlineClientId").GetString()!,
                violation.GetProperty("rowVersion").GetString()!));
        correctedResponse.EnsureSuccessStatusCode();
        violation = await ReadJsonAsync(correctedResponse);

        using var refused = await PostAsync(fixture.ProjectId, violation, "close", null, "Checked on site");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("HSE_INDEPENDENT_REVIEW_REQUIRED");
    }

    [Fact]
    public async Task RejectedFix_NeedsNewProofOrAReasonBeforeClose()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        using var createdResponse = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations", ValidCreate(fixture.PmUserId));
        var violation = await ReadJsonAsync(createdResponse);
        var id = violation.GetProperty("id").GetInt32();
        var url = $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{id}";
        using var photo = await UploadAsync(url, [0xFF, 0xD8, 0xFF, 0xE0, 1], "violation.jpg", round: 0);
        photo.EnsureSuccessStatusCode();
        violation = await TransitionAsync(fixture.ProjectId, await ReadJsonAsync(photo), "report");

        using var whileReported = await UploadAsync(url, [0xFF, 0xD8, 0xFF, 0xE0, 2], "late.jpg", round: 0);
        (await ReadJsonAsync(whileReported)).GetProperty("code").GetString().Should().Be("HSE_EVIDENCE_STATUS");

        await LoginAsync(CmHead);
        violation = await TransitionAsync(fixture.ProjectId, violation, "confirm");
        var confirmedBy = violation.GetProperty("confirmedByUserId").GetInt32();

        await LoginAsync(SiteCommander);
        using var proof = await UploadAsync(url, [0xFF, 0xD8, 0xFF, 0xE0, 3], "fixed.jpg", round: 0);
        proof.EnsureSuccessStatusCode();
        violation = await RemediateAsync(fixture, await ReadJsonAsync(proof));

        await LoginAsync(CmHead);
        using var noReason = await PostAsync(fixture.ProjectId, violation, "reopen", null);
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        violation = await TransitionAsync(fixture.ProjectId, violation, "reopen", new
        {
            reason = "Rail is still loose",
            rowVersion = violation.GetProperty("rowVersion").GetString(),
        });
        violation.GetProperty("status").GetString().Should().Be("Confirmed");
        violation.GetProperty("confirmedByUserId").GetInt32().Should().Be(confirmedBy);
        violation.GetProperty("remediationRound").GetInt32().Should().Be(1);
        violation.GetProperty("remediationNote").ValueKind.Should().Be(JsonValueKind.Null);
        // The notice must open a screen that exists.
        var notice = await WithDbAsync(db => db.Notifications.AsNoTracking().SingleAsync(x =>
            x.RefEntityId == id && x.TemplateCode == "construction.hse.remediation-rejected"));
        notice.LinkUrl.Should().Be($"/admin/construction/hse?projectId={fixture.ProjectId}&violationId={id}");

        await LoginAsync(SiteCommander);
        using var stale = await UploadAsync(url, [0xFF, 0xD8, 0xFF, 0xE0, 4], "stale.jpg", round: 0);
        (await ReadJsonAsync(stale)).GetProperty("code").GetString().Should().Be("HSE_EVIDENCE_ROUND_CHANGED");
        violation = await RemediateAsync(fixture, violation);

        await LoginAsync(CmHead);
        using var oldProofOnly = await PostAsync(fixture.ProjectId, violation, "close", null);
        (await ReadJsonAsync(oldProofOnly)).GetProperty("code").GetString().Should().Be("HSE_CLOSE_EVIDENCE_REQUIRED");
        violation = await TransitionAsync(fixture.ProjectId, violation, "close", new
        {
            noEvidenceReason = "Checked on site in person",
            rowVersion = violation.GetProperty("rowVersion").GetString(),
        });

        violation.GetProperty("status").GetString().Should().Be("Closed");
        violation.GetProperty("events").EnumerateArray().Should()
            .Contain(entry => entry.GetProperty("reason").GetString() == "Checked on site in person");
        var documentId = violation.GetProperty("evidence").EnumerateArray()
            .Single(file => file.GetProperty("fileName").GetString() == "fixed.jpg")
            .GetProperty("documentId").GetInt64();
        (await Client.GetAsync($"{url}/evidence/{documentId}/content")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Archive_OfAReportedViolation_IsAllowedForTheConstructionHead()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        var reported = await CreateAndReportAsync(fixture);

        await LoginAsync(CmHead);
        var archived = await ArchiveAsync(Client,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{reported.GetProperty("id").GetInt32()}");

        archived.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lifecycle_InvalidTransitionPreservesState_AndConfirmedRowsAreImmutable()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();

        using var createdResponse = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations",
            ValidCreate(fixture.PmUserId));
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(createdResponse);
        created.GetProperty("status").GetString().Should().Be("Draft");
        created.GetProperty("severity").GetString().Should().Be("Low");

        await LoginAsync(CmHead);
        using var invalid = await PostAsync(fixture.ProjectId, created, "confirm", null);
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unchanged = await GetAsync(fixture.ProjectId, created.GetProperty("id").GetInt32());
        unchanged.GetProperty("status").GetString().Should().Be("Draft");
        unchanged.GetProperty("events").GetArrayLength().Should().Be(1);

        await LoginAsync(SiteCommander);
        var reported = await TransitionAsync(fixture.ProjectId, created, "report");
        await LoginAsync(CmHead);
        var confirmed = await TransitionAsync(fixture.ProjectId, reported, "confirm");
        confirmed.GetProperty("status").GetString().Should().Be("Confirmed");
        confirmed.GetProperty("confirmedAt").ValueKind.Should().Be(JsonValueKind.String);

        using var directEdit = await SendAsync(
            HttpMethod.Put,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{created.GetProperty("id").GetInt32()}",
            ValidUpdate(fixture.PmUserId, confirmed.GetProperty("rowVersion").GetString()!, "Changed directly"));
        directEdit.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetAsync(fixture.ProjectId, created.GetProperty("id").GetInt32()))
            .GetProperty("description").GetString().Should().Be("Missing edge protection");

        using var correctedResponse = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{created.GetProperty("id").GetInt32()}/corrections",
            ValidCorrection(
                fixture.PmUserId,
                confirmed.GetProperty("offlineClientId").GetString()!,
                confirmed.GetProperty("rowVersion").GetString()!));
        correctedResponse.EnsureSuccessStatusCode();
        var corrected = await ReadJsonAsync(correctedResponse);
        corrected.GetProperty("description").GetString().Should().Be("Corrected HSE description");
        corrected.GetProperty("events").EnumerateArray()
            .Should().Contain(entry => entry.GetProperty("type").GetString() == "Correction");

        await LoginAsync(SiteCommander);
        var remediated = await RemediateAsync(fixture, corrected);
        await LoginAsync(CmHead);
        var closed = await TransitionAsync(fixture.ProjectId, remediated, "close", new
        {
            noEvidenceReason = "Checked on site",
            rowVersion = remediated.GetProperty("rowVersion").GetString(),
        });
        closed.GetProperty("status").GetString().Should().Be("Closed");
        closed.GetProperty("closedAt").ValueKind.Should().Be(JsonValueKind.String);
        closed.GetProperty("events").GetArrayLength().Should().Be(6);
    }

    [Fact]
    public async Task RejectAndCancel_RequireReason_AndDoNotQualifyForKpi()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        var rejected = await CreateAndReportAsync(fixture);

        await LoginAsync(CmHead);
        using var missingReason = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{rejected.GetProperty("id").GetInt32()}/reject",
            new { rowVersion = rejected.GetProperty("rowVersion").GetString() });
        missingReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetAsync(fixture.ProjectId, rejected.GetProperty("id").GetInt32()))
            .GetProperty("status").GetString().Should().Be("Reported");

        await LoginAsync(CmHead);
        rejected = await TransitionAsync(fixture.ProjectId, rejected, "reject", new
        {
            reason = "Report was not an HSE violation",
            rowVersion = rejected.GetProperty("rowVersion").GetString(),
        });
        rejected.GetProperty("status").GetString().Should().Be("Rejected");

        await LoginAsync(SiteCommander);
        var cancelled = await CreateAndReportAsync(fixture);
        await LoginAsync(CmHead);
        cancelled = await TransitionAsync(fixture.ProjectId, cancelled, "confirm");
        cancelled = await TransitionAsync(fixture.ProjectId, cancelled, "cancel", new
        {
            reason = "Duplicate regulatory record",
            rowVersion = cancelled.GetProperty("rowVersion").GetString(),
        });
        cancelled.GetProperty("status").GetString().Should().Be("Cancelled");
    }

    [Fact]
    public async Task Create_ReplaysSameIdempotencyKey_WithoutDuplicate()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var fixture = await CreateProjectAsync();
        var key = Guid.NewGuid().ToString();
        var payload = ValidCreate(fixture.PmUserId);
        using var first = await SendAsync(HttpMethod.Post, $"/api/operational-projects/{fixture.ProjectId}/hse-violations", payload, key);
        using var replay = await SendAsync(HttpMethod.Post, $"/api/operational-projects/{fixture.ProjectId}/hse-violations", payload, key);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        var firstBody = await ReadJsonAsync(first);
        var replayBody = await ReadJsonAsync(replay);
        replayBody.GetProperty("id").GetInt32().Should().Be(firstBody.GetProperty("id").GetInt32());
        (await WithDbAsync(db => db.HseViolations.CountAsync(item => item.OperationalProjectId == fixture.ProjectId)))
            .Should().Be(1);
    }

    [Fact]
    public async Task Get_AsViewOnlyProjectMember_RedactsPenaltyData()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var fixture = await CreateProjectAsync();
        using var createdResponse = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations",
            new
            {
                offlineClientId = Guid.NewGuid().ToString(),
                occurredAt = new DateTime(2026, 8, 15, 3, 0, 0, DateTimeKind.Utc),
                location = "Tower A",
                category = "WorkingAtHeight",
                severity = "High",
                description = "Unsafe access",
                evidenceDocuments = Array.Empty<string>(),
                responsibleSiteUserId = fixture.PmUserId,
                penaltyReference = "PEN-001",
                penaltyAmount = 5_000_000m,
            });
        createdResponse.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(createdResponse)).GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DESIGN_MANAGER"));
        var visible = await GetAsync(fixture.ProjectId, id);
        visible.GetProperty("code").GetString().Should().StartWith("HSE-");
        visible.GetProperty("penaltyReference").ValueKind.Should().Be(JsonValueKind.Null);
        visible.GetProperty("penaltyAmount").ValueKind.Should().Be(JsonValueKind.Null);

        using var listResponse = await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/hse-violations");
        listResponse.EnsureSuccessStatusCode();
        var listed = (await ReadJsonAsync(listResponse)).GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == id);
        listed.GetProperty("penaltyReference").ValueKind.Should().Be(JsonValueKind.Null);
        listed.GetProperty("penaltyAmount").ValueKind.Should().Be(JsonValueKind.Null);
        listed.GetProperty("events").EnumerateArray()
            .Single(entry => entry.GetProperty("type").GetString() == "Created")
            .GetProperty("createdByUserId").GetInt32().Should().Be(fixture.PmUserId);
    }

    [Fact]
    public async Task SeriousIncident_IsReportedAtOnce_AndAlertsThoseInCharge_WithoutTheDescription()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();

        using var unassigned = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations", Incident("Incident", "Fatality", 0));
        unassigned.StatusCode.Should().Be(HttpStatusCode.BadRequest, "nobody is assigned for the reporter");

        var created = await CreateIncidentAsync(fixture.ProjectId, "Fatality");

        created.GetProperty("status").GetString().Should().Be("Reported");
        created.GetProperty("severity").GetString().Should().Be("Critical");
        created.GetProperty("responsibleSiteUserId").GetInt32().Should().Be(await UserIdAsync(SiteCommander));
        created.GetProperty("alertSentAt").ValueKind.Should().Be(JsonValueKind.String);
        created.GetProperty("alertFailedCount").GetInt32().Should().Be(0);
        created.GetProperty("pendingDuties").EnumerateArray().Select(item => item.GetString())
            .Should().BeEquivalentTo("LabourDeclaration", "InvestigationMinutes");
        var id = created.GetProperty("id").GetInt32();
        var notices = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(item => item.TemplateCode == "construction.hse.serious-incident" && item.RefEntityId == id)
            .ToListAsync());
        notices.Select(item => item.UserId).Should()
            .Contain([fixture.PmUserId, await UserIdAsync("BGD"), await UserIdAsync(CmHead)]);
        // Translations are not seeded here, so the body may be empty; neither column may carry the description.
        notices.Should().OnlyContain(item => !$"{item.Title} {item.Body}".Contains("Worker fell"));
    }

    [Fact]
    public async Task SeriousIncident_ClosesOnlyWithCauseDeclarationsAndInvestigationMinutes()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        var current = await CreateIncidentAsync(fixture.ProjectId, "Fatality");
        var url = $"/api/operational-projects/{fixture.ProjectId}/hse-violations/{current.GetProperty("id").GetInt32()}";
        await LoginAsync(CmHead);
        current = await TransitionAsync(fixture.ProjectId, current, "confirm");
        await LoginAsync(SiteCommander);
        using var proof = await UploadAsync(url, [0xFF, 0xD8, 0xFF, 0xE0, 2], "fixed.jpg", round: 0);
        proof.EnsureSuccessStatusCode();
        using var scene = await Client.PostAsync($"{url}/evidence", new MultipartFormDataContent
        {
            { new ByteArrayContent([0, 0, 0, 12, 102, 116, 121, 112, 105, 115, 111, 109]), "file", "scene.mp4" },
            { new StringContent("Violation"), "kind" },
            { new StringContent("0"), "round" },
        });
        scene.EnsureSuccessStatusCode();
        current = await RemediateAsync(fixture, await ReadJsonAsync(scene));

        await LoginAsync(CmHead);
        await CloseShouldFailAsync(fixture.ProjectId, current, cause: null, "HSE_INCIDENT_CAUSE_REQUIRED");
        await CloseShouldFailAsync(fixture.ProjectId, current, "No guard rail", "HSE_DECLARATIONS_PENDING");

        await LoginAsync(SiteCommander);
        using (var exemption = await SendAsync(HttpMethod.Post, $"{url}/declarations",
            new { duty = "LabourDeclaration", exemptionReason = "Not one of our workers" }))
            (await ReadJsonAsync(exemption)).GetProperty("code").GetString().Should().Be("HSE_EXEMPTION_PM_ONLY");
        using (var declared = await SendAsync(HttpMethod.Post, $"{url}/declarations", new
        {
            duty = "LabourDeclaration",
            declaredBy = "Employer",
            receivingAgency = "Provincial safety authority",
            declaredAt = new DateTime(2026, 8, 15, 4, 0, 0, DateTimeKind.Utc),
        }))
            declared.StatusCode.Should().Be(HttpStatusCode.OK);
        async Task<HttpResponseMessage> UploadMinutes(byte[] bytes)
        {
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            return await Client.PostAsync($"{url}/evidence", new MultipartFormDataContent
                { { file, "file", "minutes.pdf" }, { new StringContent("0"), "round" },
                  { new StringContent("InvestigationMinutes"), "kind" } });
        }

        using (var broken = await UploadMinutes("not a pdf"u8.ToArray()))
            (await ReadJsonAsync(broken)).GetProperty("code").GetString().Should().Be("HSE_DUTY_FILE_INVALID");
        using (var upload = await UploadMinutes("%PDF-1.4 minutes"u8.ToArray()))
            upload.StatusCode.Should().Be(HttpStatusCode.OK);

        await LoginAsync(CmHead);
        current = await GetAsync(fixture.ProjectId, current.GetProperty("id").GetInt32());
        current.GetProperty("pendingDuties").GetArrayLength().Should().Be(0);
        using var withoutPhoto = await SendAsync(HttpMethod.Post, $"{url}/close", new
        {
            incidentCause = "No guard rail",
            rowVersion = current.GetProperty("rowVersion").GetString(),
        });
        (await ReadJsonAsync(withoutPhoto)).GetProperty("code").GetString().Should().Be("HSE_CLOSE_EVIDENCE_REQUIRED");
        current = await TransitionAsync(fixture.ProjectId, current, "close", new
        {
            incidentCause = "No guard rail",
            noEvidenceReason = "Scene was cleared by the police",
            rowVersion = current.GetProperty("rowVersion").GetString(),
        });
        current.GetProperty("status").GetString().Should().Be("Closed");

        async Task<HttpResponseMessage> Correct(string? cause, params string[] kinds) =>
            await SendAsync(HttpMethod.Post, $"{url}/corrections", new
            {
                offlineClientId = current.GetProperty("offlineClientId").GetString(),
                rowVersion = current.GetProperty("rowVersion").GetString(),
                occurredAt = current.GetProperty("occurredAt").GetDateTime(),
                recordType = "Incident",
                incidentKinds = kinds,
                incidentCause = cause,
                responsibleSiteUserId = fixture.PmUserId,
                location = "Level 4",
                description = "Fall from height",
                remediationOwnerUserId = fixture.PmUserId,
                remediationNote = "Installed guard rail",
                reason = "Correct location",
            });

        using var removed = await Correct(null, "Fatality");
        (await ReadJsonAsync(removed)).GetProperty("code").GetString().Should().Be("HSE_INCIDENT_CAUSE_REQUIRED");
        using var added = await Correct("No guard rail", "Fatality", "StructureIncident");
        (await ReadJsonAsync(added)).GetProperty("code").GetString().Should().Be("HSE_DECLARATIONS_PENDING");
        using var valid = await Correct("No guard rail", "Fatality");
        valid.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Create_RejectsUndefinedSeverity()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();
        using var response = await SendAsync(HttpMethod.Post, $"/api/operational-projects/{fixture.ProjectId}/hse-violations",
            Incident("Incident", "Fatality", await UserIdAsync(SiteCommander), "99"));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithIncidentKindsOnAViolation_IsRefused()
    {
        await LoginAsync(SiteCommander);
        var fixture = await CreateProjectAsync();

        using var response = await SendAsync(HttpMethod.Post, $"/api/operational-projects/{fixture.ProjectId}/hse-violations",
            Incident("Violation", "Fatality", await UserIdAsync(SiteCommander)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("HSE_INCIDENT_KIND");
    }

    private static object Incident(string recordType, string kind, int responsibleSiteUserId, string? severity = null) => new
    {
        severity,
        responsibleSiteUserId,
        offlineClientId = Guid.NewGuid().ToString(),
        recordType,
        incidentKinds = new[] { kind },
        occurredAt = new DateTime(2026, 8, 15, 3, 0, 0, DateTimeKind.Utc),
        location = "Tower A, level 4",
        description = "Worker fell from height",
    };

    private async Task<JsonElement> CreateIncidentAsync(int projectId, string kind)
    {
        using var response = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/hse-violations",
            Incident("Incident", kind, await UserIdAsync(SiteCommander)));
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }

    private async Task CloseShouldFailAsync(int projectId, JsonElement current, string? cause, string code)
    {
        using var response = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/hse-violations/{current.GetProperty("id").GetInt32()}/close",
            new
            {
                incidentCause = cause,
                noEvidenceReason = "Scene was cleared by the police",
                rowVersion = current.GetProperty("rowVersion").GetString(),
            });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }

    private Task<int> UserIdAsync(string roleCode) => WithDbAsync(db => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode])
        .Select(user => user.Id).SingleAsync());

    private async Task<(int ProjectId, int PmUserId, int DesignUserId)> CreateProjectAsync()
    {
        return await WithDbAsync(async db =>
        {
            var pmUserId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
                .Select(user => user.Id)
                .SingleAsync();
            var designUserId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DESIGN_MANAGER"])
                .Select(user => user.Id)
                .SingleAsync();
            var customer = new Customer
            {
                Name = "HSE test customer " + Guid.NewGuid().ToString("N")[..8],
                SourceCode = "referral",
                RelationshipStatus = CustomerRelationshipStatus.InProgress,
                Type = CustomerType.Company,
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-HSE-{Guid.NewGuid():N}"[..30],
                Name = "HSE integration project",
                CustomerId = customer.Id,
                ProjectManagerUserId = pmUserId,
                CreatedByUserId = pmUserId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = designUserId,
                Position = "Designer",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pmUserId,
                UpdatedByUserId = pmUserId,
            });
            var reviewerId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.AdminPhone)
                .Select(user => user.Id).SingleAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = reviewerId,
                Position = "CM Reviewer",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pmUserId,
                UpdatedByUserId = pmUserId,
            });
            var siteCommanderId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[SiteCommander])
                .Select(user => user.Id).SingleAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = siteCommanderId,
                Position = "Site Commander",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pmUserId,
                UpdatedByUserId = pmUserId,
            });
            await db.SaveChangesAsync();
            return (project.Id, pmUserId, designUserId);
        });
    }

    private static object ValidCreate(int responsibleUserId) => new
    {
        offlineClientId = Guid.NewGuid().ToString(),
        occurredAt = new DateTime(2026, 8, 15, 3, 0, 0, DateTimeKind.Utc),
        location = "Tower A, level 4",
        category = "WorkingAtHeight",
        severity = "Low",
        description = "Missing edge protection",
        regulatoryReference = "HSE-WAH-01",
        evidenceDocuments = new[] { "/files/project-documents/hse-photo.jpg" },
        responsibleSiteUserId = responsibleUserId,
    };

    private static object ValidUpdate(int responsibleUserId, string rowVersion, string description) => new
    {
        offlineClientId = "unused-on-direct-edit",
        occurredAt = new DateTime(2026, 8, 15, 3, 0, 0, DateTimeKind.Utc),
        location = "Tower A, level 4",
        category = "WorkingAtHeight",
        severity = "Low",
        description,
        evidenceDocuments = Array.Empty<string>(),
        responsibleSiteUserId = responsibleUserId,
        rowVersion,
    };

    private static object ValidCorrection(int responsibleUserId, string offlineClientId, string rowVersion) => new
    {
        offlineClientId,
        occurredAt = new DateTime(2026, 8, 15, 3, 0, 0, DateTimeKind.Utc),
        location = "Tower A, level 4",
        category = "WorkingAtHeight",
        severity = "Critical",
        description = "Corrected HSE description",
        evidenceDocuments = Array.Empty<string>(),
        responsibleSiteUserId = responsibleUserId,
        reason = "Correct severity after supervisor review",
        rowVersion,
    };

    private async Task<JsonElement> CreateAndReportAsync((int ProjectId, int PmUserId, int DesignUserId) fixture)
    {
        using var response = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/hse-violations", ValidCreate(fixture.PmUserId));
        response.EnsureSuccessStatusCode();
        return await TransitionAsync(fixture.ProjectId, await ReadJsonAsync(response), "report");
    }

    private async Task<JsonElement> TransitionAsync(int projectId, JsonElement current, string action, object? payload = null)
    {
        payload ??= new { rowVersion = current.GetProperty("rowVersion").GetString() };
        using var response = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/hse-violations/{current.GetProperty("id").GetInt32()}/{action}", payload);
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }

    private Task LoginAsync(string roleCode) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, roleCode));

    private Task<HttpResponseMessage> PostAsync(
        int projectId, JsonElement current, string action, string? reason, string? noEvidenceReason = null) =>
        SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/hse-violations/{current.GetProperty("id").GetInt32()}/{action}",
            new { rowVersion = current.GetProperty("rowVersion").GetString(), reason, noEvidenceReason });

    private Task<JsonElement> RemediateAsync((int ProjectId, int PmUserId, int DesignUserId) fixture, JsonElement current) =>
        TransitionAsync(fixture.ProjectId, current, "remediate", new
        {
            remediationOwnerUserId = fixture.PmUserId,
            remediationNote = "Guard rail installed and inspected",
            rowVersion = current.GetProperty("rowVersion").GetString(),
        });

    private Task<HttpResponseMessage> UploadAsync(string url, byte[] bytes, string name, int round)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return Client.PostAsync($"{url}/evidence", new MultipartFormDataContent
            { { file, "file", name }, { new StringContent(round.ToString()), "round" } });
    }

    private async Task<JsonElement> GetAsync(int projectId, int id)
    {
        using var response = await Client.GetAsync($"/api/operational-projects/{projectId}/hse-violations/{id}");
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object payload, string? key = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(payload) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }
}
