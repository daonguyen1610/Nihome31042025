using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class ConstructionOperationsControllerTests : IntegrationTestBase
{
    public ConstructionOperationsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Theory]
    [InlineData("site-organization", "organization.pdf")]
    [InlineData("safety-plan", "safety.pdf")]
    public async Task SitePreparationDocument_OpensLatestPublishedFileAndRejectsOutsiders(string endpoint, string fileName)
    {
        var fixture = await CreateProjectAsync();
        using var scope = Factory.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IProjectDocumentStorageService>();
        var bytes = "%PDF-1.4\nPublished preparation\n%%EOF"u8.ToArray();
        var stored = await storage.StoreDriveImportAsync(fixture.ProjectId, fileName, "application/pdf",
            bytes.Length, (stream, ct) => stream.WriteAsync(bytes.AsMemory(), ct).AsTask());
        try
        {
            await WithDbAsync(async db =>
            {
                var document = new ProjectDocument
                {
                    OperationalProjectId = fixture.ProjectId,
                    Category = ProjectDocumentCategory.ConstructionPreparation,
                    OriginalFileName = stored.OriginalFileName,
                    LocalPath = stored.LocalPath,
                    ContentType = stored.ContentType,
                    Size = stored.Size,
                    Sha256 = stored.Sha256,
                };
                db.ProjectDocuments.Add(document);
                await db.SaveChangesAsync();
                db.ConstructionPreparations.AddRange(
                    new ConstructionPreparation
                    {
                        OperationalProjectId = fixture.ProjectId,
                        Version = 1,
                        Status = ConstructionPreparationStatus.Superseded,
                        PublishedAt = DateTime.UtcNow.AddDays(-1),
                        BchOrganizationDocumentId = endpoint == "site-organization" ? document.Id : null,
                        HsePlanDocumentId = endpoint == "safety-plan" ? document.Id : null,
                        HsePlanApproved = true,
                        CreatedByUserId = fixture.PmUserId,
                        UpdatedByUserId = fixture.PmUserId,
                    },
                    new ConstructionPreparation
                    {
                        OperationalProjectId = fixture.ProjectId,
                        Version = 2,
                        CreatedByUserId = fixture.PmUserId,
                        UpdatedByUserId = fixture.PmUserId,
                    });
                await db.SaveChangesAsync();
            });
            var url = $"/api/operational-projects/{fixture.ProjectId}/construction/{endpoint}";
            await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
            using var metadata = await Client.GetAsync(url);
            metadata.StatusCode.Should().Be(HttpStatusCode.OK);
            var payload = await ReadJsonAsync(metadata);
            payload.GetProperty("fileName").GetString().Should().Be(fileName);
            payload.GetProperty("canOpen").GetBoolean().Should().BeTrue();
            if (endpoint == "safety-plan") payload.GetProperty("approved").GetBoolean().Should().BeTrue();
            using var content = await Client.GetAsync(url + "/content");
            content.StatusCode.Should().Be(HttpStatusCode.OK);
            (await content.Content.ReadAsByteArrayAsync()).Should().Equal(bytes);

            await WithDbAsync(async db =>
            {
                var published = await db.ConstructionPreparations.SingleAsync(x =>
                    x.OperationalProjectId == fixture.ProjectId && x.Version == 1);
                published.PublishedAt = null;
                published.Status = ConstructionPreparationStatus.Draft;
                await db.SaveChangesAsync();
            });
            using var draftOnly = await Client.GetAsync(url);
            draftOnly.StatusCode.Should().Be(HttpStatusCode.OK);
            (await ReadJsonAsync(draftOnly)).GetProperty("canOpen").GetBoolean().Should().BeFalse();
            using var draftContent = await Client.GetAsync(url + "/content");
            draftContent.StatusCode.Should().Be(HttpStatusCode.NotFound);

            var outside = await CreateProjectAsync();
            await WithDbAsync(async db =>
            {
                var row = await db.OperationalProjects.SingleAsync(x => x.Id == outside.ProjectId);
                row.CreatedByUserId = null;
                row.ProjectManagerUserId = null;
                await db.SaveChangesAsync();
            });
            using var outsider = await Client.GetAsync($"/api/operational-projects/{outside.ProjectId}/construction/{endpoint}");
            outsider.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        finally
        {
            storage.DeleteOwned(fixture.ProjectId, stored.LocalPath);
        }
    }

    [Fact]
    public async Task ListResources_WithoutAuthentication_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/operational-projects/1/construction/resource-requests"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task MaterialResourceSlip_ExportsGroupedRowsAndRejectsOtherResourceTypes()
    {
        var project = await CreateProjectAsync();
        var id = await WithDbAsync(async db =>
        {
            var row = new ConstructionResourceRequest
            {
                OperationalProjectId = project.ProjectId, Code = "RR-SLIP", Type = ConstructionResourceType.Material,
                CreatedByUserId = project.PmUserId, LastEditedByUserId = project.PmUserId,
                NeedByDate = new DateTime(2027, 1, 5),
                Lines = [new() { SortOrder = 1, Quantity = 1.5m, Unit = "kg" }, new() { SortOrder = 2, Quantity = 3, Unit = "m" }],
            };
            db.ConstructionResourceRequests.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var path = $"/api/operational-projects/{project.ProjectId}/construction/resource-requests/{id}/slip";
        using var response = await Client.GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var stream = new MemoryStream(await response.Content.ReadAsByteArrayAsync());
        using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
        var sheet = workbook.Worksheet("MH-M01");
        sheet.Cell("B3").GetString().Should().Be("RR-SLIP");
        sheet.Cell("B4").GetString().Should().Be("Nháp");
        sheet.Cell("F9").GetDouble().Should().Be(1.5);
        sheet.Cell("G10").GetDateTime().Should().Be(new DateTime(2027, 1, 5));
        await WithDbAsync(async db =>
        {
            (await db.ConstructionResourceRequests.SingleAsync(x => x.Id == id)).Type = ConstructionResourceType.Equipment;
            await db.SaveChangesAsync();
            return true;
        });
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ResourceRegister_PaginatesMatchingRowsAcrossAccessibleProjects()
    {
        var first = await CreateProjectAsync();
        var second = await CreateProjectAsync();
        var hidden = await CreateProjectAsync();
        var marker = $"register-{Guid.NewGuid():N}";
        await WithDbAsync(async db =>
        {
            var outsideTeam = await db.OperationalProjectMembers
                .SingleAsync(member => member.OperationalProjectId == hidden.ProjectId);
            db.OperationalProjectMembers.Remove(outsideTeam);
            foreach (var (projectId, index) in new[] { (first.ProjectId, 1), (second.ProjectId, 2), (hidden.ProjectId, 3) })
            {
                db.ConstructionResourceRequests.Add(new ConstructionResourceRequest
                {
                    Lines = [new ConstructionResourceRequestLine { Quantity = 1m, Unit = "set" }],
                    OperationalProjectId = projectId,
                    Code = $"RR-REGISTER-{index}",
                    Type = index == 2 ? ConstructionResourceType.Labour : ConstructionResourceType.Equipment,
                    Status = index == 2 ? ConstructionReviewStatus.ResourceApproved : ConstructionReviewStatus.Draft,
                    Reason = marker,
                    CreatedByUserId = first.PmUserId,
                    LastEditedByUserId = first.PmUserId,
                    NeedByDate = DateTime.UtcNow.Date.AddDays(index == 2 ? -2 : 14),
                    UpdatedAt = DateTime.UtcNow.AddMinutes(-index),
                });
            }
            await db.SaveChangesAsync();
            return true;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var url = $"/api/construction/registers/resources?search={marker}&pageSize=1";
        using var firstPage = await Client.GetAsync($"{url}&page=1");
        firstPage.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await ReadJsonAsync(firstPage);
        page.GetProperty("total").GetInt32().Should().Be(2);
        page.GetProperty("items").GetArrayLength().Should().Be(1);
        page.GetProperty("items")[0].GetProperty("projectId").GetInt32().Should().Be(second.ProjectId);
        page.GetProperty("items")[0].GetProperty("resource").GetProperty("overdue").GetBoolean().Should().BeTrue();
        page.GetProperty("statusCounts").GetProperty("Draft").GetInt32().Should().Be(1);
        page.GetProperty("statusCounts").GetProperty("ResourceApproved").GetInt32().Should().Be(1);

        using var secondPage = await Client.GetAsync($"{url}&page=2");
        secondPage.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(secondPage)).GetProperty("items")[0].GetProperty("projectId").GetInt32()
            .Should().Be(first.ProjectId);

        using var filteredPage = await Client.GetAsync($"{url}&status=Draft&resourceType=Equipment");
        filteredPage.StatusCode.Should().Be(HttpStatusCode.OK);
        var filtered = await ReadJsonAsync(filteredPage);
        filtered.GetProperty("total").GetInt32().Should().Be(1);
        filtered.GetProperty("statusCounts").TryGetProperty("ResourceApproved", out _).Should().BeFalse();
        filtered.GetProperty("items")[0].GetProperty("resource").GetProperty("lineCount").GetInt32().Should().Be(1);
        var recordId = filtered.GetProperty("items")[0].GetProperty("id").GetInt32();
        filtered.GetProperty("items")[0].GetProperty("projectId").GetInt32().Should().Be(first.ProjectId);

        var projectEndpoint = $"/api/operational-projects/{first.ProjectId}/construction/resource-requests";
        using var excluded = await Client.GetAsync($"{projectEndpoint}?page=1&status=ResourceApproved&resourceType=Labour");
        excluded.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(excluded)).GetArrayLength().Should().Be(0);
        using var direct = await Client.GetAsync($"{projectEndpoint}?recordId={recordId}&status=ResourceApproved&resourceType=Labour");
        direct.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(direct))[0].GetProperty("id").GetInt32().Should().Be(recordId);

        using var hiddenPage = await Client.GetAsync($"{url}&projectId={hidden.ProjectId}");
        hiddenPage.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(hiddenPage)).GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task ResourceReferences_ProjectQsCanReadWithoutProcurementPermission()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));

        using var response = await Client.GetAsync(
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-references");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await ReadJsonAsync(response);
        payload.TryGetProperty("boqLines", out _).Should().BeTrue();
        payload.TryGetProperty("siteUsers", out _).Should().BeTrue();
        payload.TryGetProperty("procurementUsers", out _).Should().BeTrue();
    }

    [Fact]
    public async Task GetPreparation_WhenNotCreated_ReturnsNoContent()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));

        using var response = await Client.GetAsync(
            $"/api/operational-projects/{fixture.ProjectId}/construction/preparation");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>Puts the need date on the previous company day, whatever hour the test runs at.</summary>
    private Task<int> AgeNeedDateAsync(System.Text.Json.JsonElement row) => WithDbAsync(async db =>
    {
        var id = row.GetProperty("id").GetInt32();
        var request = await db.ConstructionResourceRequests.SingleAsync(x => x.Id == id);
        request.NeedByDate = DateTime.UtcNow.AddHours(7).Date.AddDays(-1);
        return await db.SaveChangesAsync();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task MaterialNeedDate_IsAcceptedAtSubmit_OnlyWhenTheSiteCheckCanUseIt(int days)
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var (commander, buyer, lineId) = await SeedResourceApprovalAsync(fixture.ProjectId, fixture.PmUserId);
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests";
        object Body(int dayOffset, string? rowVersion = null) => new
        {
            type = "Material",
            projectScheduleNodeId = fixture.WbsNodeId,
            wbsCode = "WBS-STR-01",
            needByDate = DateTime.UtcNow.AddHours(7).Date.AddDays(dayOffset),
            lines = new[] { new { quantity = 2m, unit = "set", projectBoqLineId = lineId } },
            reason = "Need date boundary",
            responsibleSiteUserId = commander,
            assignedProcurementUserId = buyer,
            rowVersion,
        };
        using var created = await SendAsync(HttpMethod.Post, path, Body(days));
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var row = await ReadJsonAsync(created);
        var item = $"{path}/{row.GetProperty("id").GetInt32()}";
        var approvers = new[] { commander, fixture.PmUserId };
        if (days == 0)
        {
            // Dated today, the request can still be sent whatever the hour.
            using (var preview = await Client.GetAsync($"{item}/boq-excess"))
                preview.StatusCode.Should().Be(HttpStatusCode.OK, await preview.Content.ReadAsStringAsync());
            // A need date counts until the company day ends: age the draft past it.
            await AgeNeedDateAsync(row);
            // Every step of sending says so, and the draft stays as it was.
            foreach (var step in new[] { "boq-excess", "approval-candidates" })
            {
                using var refused = await Client.GetAsync($"{item}/{step}");
                refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, step);
                (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("MATERIAL_REQUEST_NEED_DATE_PAST");
            }
            using var sent = await SendAsync(HttpMethod.Post, $"{item}/submit",
                new { rowVersion = row.GetProperty("rowVersion").GetString(), approverUserIds = approvers });
            sent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(sent)).GetProperty("code").GetString().Should().Be("MATERIAL_REQUEST_NEED_DATE_PAST");
            (await WithDbAsync(db => db.ConstructionResourceRequests.AsNoTracking()
                    .Where(x => x.OperationalProjectId == fixture.ProjectId)
                    .Select(x => new { x.Status, Quantity = x.Lines.Sum(line => line.Quantity) }).ToListAsync()))
                .Should().ContainSingle().Which.Should().BeEquivalentTo(new { Status = ConstructionReviewStatus.Draft, Quantity = 2m });

            // A returned request whose date has passed can still be edited.
            var returnedVersion = await WithDbAsync(async db =>
            {
                var returned = await db.ConstructionResourceRequests
                    .SingleAsync(x => x.OperationalProjectId == fixture.ProjectId);
                returned.Status = ConstructionReviewStatus.ResourceReturned;
                returned.NeedByDate = DateTime.UtcNow.Date.AddDays(-1);
                await db.SaveChangesAsync();
                return Convert.ToBase64String(returned.RowVersion);
            });

            // Moving the date forward is all it takes to send it.
            using var moved = await SendAsync(HttpMethod.Put, item, Body(1, returnedVersion));
            moved.StatusCode.Should().Be(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
            row = await ReadJsonAsync(moved);
        }
        using var submission = await SendAsync(HttpMethod.Post, $"{item}/submit",
            new { rowVersion = row.GetProperty("rowVersion").GetString(), approverUserIds = approvers, reason = "Urgent pour" });
        submission.StatusCode.Should().Be(HttpStatusCode.OK, await submission.Content.ReadAsStringAsync());
        var submitted = await ReadJsonAsync(submission);
        // The check can come a day later: the date passing by then does not refuse the approval.
        var checkVersion = await WithDbAsync(async db =>
        {
            var held = await db.ConstructionResourceRequests.SingleAsync(x => x.OperationalProjectId == fixture.ProjectId);
            held.NeedByDate = DateTime.UtcNow.AddHours(7).Date.AddDays(-1);
            await db.SaveChangesAsync();
            return Convert.ToBase64String(held.RowVersion);
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_COMMANDER"));
        using var checkedRequest = await SendAsync(HttpMethod.Post, $"{item}/site-check",
            new { approved = true, rowVersion = checkVersion });
        checkedRequest.StatusCode.Should().Be(HttpStatusCode.OK, $"days={days}: {await checkedRequest.Content.ReadAsStringAsync()}");
        (await WithDbAsync(db => db.MaterialRequests.CountAsync(x => x.OperationalProjectId == fixture.ProjectId)))
            .Should().Be(1);
    }

    [Theory]
    [InlineData("Material")]
    [InlineData("Equipment")]
    [InlineData("Labour")]
    public async Task ResourceRequest_OnShortNotice_NeedsAReason_ThatStaysInTheHistory(string type)
    {
        var (fixture, commander, item, version) = await ShortNoticeDraftAsync(type, DateTime.UtcNow.Date.AddDays(3));
        var approvers = new[] { commander, fixture.PmUserId };

        using (var refused = await SendAsync(HttpMethod.Post, $"{item}/submit", new { rowVersion = version, approverUserIds = approvers }))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("RESOURCE_REQUEST_LATE_REASON_REQUIRED");
        }
        (await WithDbAsync(db => db.ConstructionResourceRequests.AsNoTracking()
                .SingleAsync(x => x.OperationalProjectId == fixture.ProjectId)))
            .Status.Should().Be(ConstructionReviewStatus.Draft);

        using var sent = await SendAsync(HttpMethod.Post, $"{item}/submit",
            new { rowVersion = version, approverUserIds = approvers, reason = "Pour moved forward" });

        sent.StatusCode.Should().Be(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        var result = await ReadJsonAsync(sent);
        var note = result.GetProperty("approvalHistory").EnumerateArray()
            .Single(x => x.GetProperty("state").GetString() == "LateNotice");
        note.GetProperty("reason").GetString().Should().Be("Pour moved forward");
        note.GetProperty("requiredDays").GetInt32().Should().Be(7);
        if (type != "Material") return;

        // The material request made from it after the site check keeps the note.
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_COMMANDER"));
        using var checkedAtSite = await SendAsync(HttpMethod.Post, $"{item}/site-check",
            new { approved = true, rowVersion = result.GetProperty("rowVersion").GetString() });
        checkedAtSite.StatusCode.Should().Be(HttpStatusCode.OK, await checkedAtSite.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.MaterialRequests.AsNoTracking()
                .SingleAsync(x => x.OperationalProjectId == fixture.ProjectId)))
            .ApprovalHistoryJson.Should().Contain("Pour moved forward");
    }

    [Theory]
    [InlineData("Equipment")]
    [InlineData("Labour")]
    public async Task ResourceRequest_NeededToday_IsLate_AndOnceTheDatePassesItIsRefused(string type)
    {
        var today = DateTime.UtcNow.AddHours(7).Date;
        var (fixture, commander, item, version) = await ShortNoticeDraftAsync(type, today);
        var submit = new { rowVersion = version, approverUserIds = new[] { commander, fixture.PmUserId }, reason = "Crane broke down" };
        await WithDbAsync(async db =>
        {
            (await db.ConstructionResourceRequests.SingleAsync(x => x.OperationalProjectId == fixture.ProjectId))
                .NeedByDate = today.AddDays(-1);
            await db.SaveChangesAsync();
        });

        using (var past = await SendAsync(HttpMethod.Post, $"{item}/submit", submit))
        {
            past.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(past)).GetProperty("code").GetString().Should().Be("MATERIAL_REQUEST_NEED_DATE_PAST");
        }

        await WithDbAsync(async db =>
        {
            (await db.ConstructionResourceRequests.SingleAsync(x => x.OperationalProjectId == fixture.ProjectId))
                .NeedByDate = today;
            await db.SaveChangesAsync();
        });
        // Each direct update moves the row version on.
        var current = await WithDbAsync(db => db.ConstructionResourceRequests.AsNoTracking()
            .Where(x => x.OperationalProjectId == fixture.ProjectId).Select(x => x.RowVersion).SingleAsync());
        using var sent = await SendAsync(HttpMethod.Post, $"{item}/submit",
            new { rowVersion = CrmConcurrency.Encode(current), submit.approverUserIds, submit.reason });
        sent.StatusCode.Should().Be(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        (await ReadJsonAsync(sent)).GetProperty("approvalHistory").EnumerateArray()
            .Single(x => x.GetProperty("state").GetString() == "LateNotice")
            .GetProperty("daysLeft").GetInt32().Should().Be(0);
    }

    private async Task<((int ProjectId, int PmUserId, Guid WbsNodeId) Fixture, int Commander, string Item, string? Version)> ShortNoticeDraftAsync(
        string type, DateTime needByDate)
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var (commander, buyer, lineId) = await SeedResourceApprovalAsync(fixture.ProjectId, fixture.PmUserId);
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests";
        using var created = await SendAsync(HttpMethod.Post, path, new
        {
            type,
            projectScheduleNodeId = fixture.WbsNodeId,
            wbsCode = "WBS-STR-01",
            needByDate,
            lines = new[] { new { quantity = 2m, unit = "set", projectBoqLineId = lineId } },
            reason = "Structural works",
            responsibleSiteUserId = commander,
            assignedProcurementUserId = buyer,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var row = await ReadJsonAsync(created);
        var item = $"{path}/{row.GetProperty("id").GetInt32()}";
        var version = row.GetProperty("rowVersion").GetString();
        return (fixture, commander, item, version);
    }

    [Fact]
    public async Task ResourceRequestLeadDays_AreChangedOnlyWithinRange_ByThoseWhoManageSettings()
    {
        const string url = "/api/site-settings/resource-request-lead";
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        using (var denied = await Client.PutAsJsonAsync(url, new { days = 7 }))
            denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ADMIN"));
        foreach (var days in new[] { 0, 6, 91 })
        {
            using var refused = await Client.PutAsJsonAsync(url, new { days });
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var error = await ReadJsonAsync(refused);
            error.GetProperty("code").GetString().Should().Be("RESOURCE_REQUEST_LEAD_DAYS_INVALID");
            error.GetProperty("params").GetProperty("min").GetInt32().Should().Be(7);
            error.GetProperty("params").GetProperty("max").GetInt32().Should().Be(90);
        }
        using var saved = await Client.PutAsJsonAsync(url, new { days = 7 });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        using var loaded = await Client.GetAsync(url);
        loaded.StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var response in new[] { saved, loaded })
        {
            var read = await ReadJsonAsync(response);
            read.GetProperty("days").GetInt32().Should().Be(7);
            read.GetProperty("min").GetInt32().Should().Be(7);
            read.GetProperty("max").GetInt32().Should().Be(90);
        }
    }

    [Theory]
    [InlineData("Equipment")]
    [InlineData("Labour")]
    [InlineData("Material")]
    public async Task ResourceRequest_SiteCheckThenFinalApproval_CreatesOneHandoff(string type)
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var (commander, buyer, lineId) = await SeedResourceApprovalAsync(fixture.ProjectId, fixture.PmUserId);
        var key = Guid.NewGuid().ToString("N");
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests";
        var payload = new
        {
            type,
            projectScheduleNodeId = fixture.WbsNodeId,
            wbsCode = "user-entered-value",
            needByDate = DateTime.UtcNow.AddDays(14),
            lines = new[] { new { quantity = 2m, unit = "set", projectBoqLineId = lineId } },
            reason = "Approved structural resource plan",
            responsibleSiteUserId = commander,
            assignedProcurementUserId = buyer,
        };
        using var first = await SendAsync(HttpMethod.Post, path, payload, key);
        using var replay = await SendAsync(HttpMethod.Post, path, payload, key);
        first.StatusCode.Should().Be(HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(first);
        var createdId = created.GetProperty("id").GetInt32();
        (await ReadJsonAsync(replay)).GetProperty("id").GetInt32().Should().Be(createdId);
        created.GetProperty("projectScheduleNodeId").GetGuid().Should().Be(fixture.WbsNodeId);
        created.GetProperty("wbsCode").GetString().Should().Be("WBS-STR-01");

        var requestPath = $"{path}/{createdId}";
        using var submission = await SendAsync(HttpMethod.Post, $"{requestPath}/submit",
            new { rowVersion = created.GetProperty("rowVersion").GetString(), approverUserIds = new[] { commander, fixture.PmUserId } });
        submission.StatusCode.Should().Be(HttpStatusCode.OK, await submission.Content.ReadAsStringAsync());
        var submitted = await ReadJsonAsync(submission);
        submitted.GetProperty("status").GetString().Should().Be("PendingResourceSiteCheck");
        submitted.GetProperty("submittedAmount").GetDecimal().Should().Be(2_000_000m);
        // Sent before the unit rule: the request and its BOQ line have no unit, and approval still goes on (FR-054b).
        var sent = await WithDbAsync(async db =>
        {
            (await db.ProjectBoqLines.SingleAsync(x => x.Id == lineId)).Unit = "";
            var request = await db.ConstructionResourceRequests.Include(x => x.Lines).SingleAsync(x => x.Id == createdId);
            request.Lines.Single().Unit = "";
            await db.SaveChangesAsync();
            return request;
        });
        var siteDecision = new { approved = true, rowVersion = CrmConcurrency.Encode(sent.RowVersion) };
        using (var denied = await SendAsync(HttpMethod.Post, $"{requestPath}/site-check", siteDecision))
            denied.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_COMMANDER"));
        if (type == "Material")
        {
            Task SetProjectStatusAsync(OperationalProjectStatus status) => WithDbAsync(async db =>
            {
                var project = await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId);
                project.Status = status;
                await db.SaveChangesAsync();
            });
            await SetProjectStatusAsync(OperationalProjectStatus.Cancelled);
            using var blocked = await SendAsync(HttpMethod.Post, $"{requestPath}/site-check", siteDecision);
            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(blocked)).GetProperty("code").GetString().Should().Be("PROJECT_CANCELLED_RECORD_ACTION");
            (await WithDbAsync(db => db.MaterialRequests.AnyAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().BeFalse();
            (await WithDbAsync(db => db.ConstructionResourceRequests.Where(x => x.Id == createdId)
                .Select(x => x.Status).SingleAsync())).Should().Be(ConstructionReviewStatus.PendingResourceSiteCheck);
            await SetProjectStatusAsync(OperationalProjectStatus.Active);
        }
        var siteKey = Guid.NewGuid().ToString("N");
        using var siteResult = await SendAsync(HttpMethod.Post, $"{requestPath}/site-check", siteDecision, siteKey);
        siteResult.StatusCode.Should().Be(HttpStatusCode.OK, await siteResult.Content.ReadAsStringAsync());
        using var siteReplay = await SendAsync(HttpMethod.Post, $"{requestPath}/site-check", siteDecision, siteKey);
        siteReplay.StatusCode.Should().Be(HttpStatusCode.OK);
        var reviewed = await ReadJsonAsync(siteResult);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        if (type == "Material")
        {
            reviewed.GetProperty("status").GetString().Should().Be("MaterialRequestSubmitted");
            var requestId = reviewed.GetProperty("handoffEntityId").GetInt32();
            var mr = await WithDbAsync(db => db.MaterialRequests.SingleAsync(x => x.OperationalProjectId == fixture.ProjectId));
            mr.Id.Should().Be(requestId);
            mr.Status.Should().Be(MaterialRequestStatus.Submitted);
            mr.SubmittedAmount.Should().Be(2_000_000m);
            var procurementPath = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{requestId}/decision";
            using var final = await SendAsync(HttpMethod.Post, procurementPath, new
            {
                approved = true,
                rowVersion = CrmConcurrency.Encode(mr.RowVersion),
            });
            final.StatusCode.Should().Be(HttpStatusCode.OK, await final.Content.ReadAsStringAsync());
        }
        else
        {
            reviewed.GetProperty("status").GetString().Should().Be("PendingResourceApproval");
            reviewed.GetProperty("handoffStatus").GetString().Should().Be("NotReady");
            using var final = await SendAsync(HttpMethod.Post, $"{requestPath}/decision",
                new { approved = true, rowVersion = reviewed.GetProperty("rowVersion").GetString() });
            final.StatusCode.Should().Be(HttpStatusCode.OK, await final.Content.ReadAsStringAsync());
            var approved = await ReadJsonAsync(final);
            approved.GetProperty("status").GetString().Should().Be("ResourceApproved");
            approved.GetProperty("handoffStatus").GetString().Should().Be("ReadyForProcurementAndFinance");
        }
        (await WithDbAsync(db => db.ConstructionResourceRequests.CountAsync(x => x.OperationalProjectId == fixture.ProjectId)))
            .Should().Be(1);

        // The record page names people and the BOQ line; it cannot read the pickers' user lists.
        using var recordPage = await Client.GetAsync($"{path}?recordId={createdId}");
        var shown = (await ReadJsonAsync(recordPage))[0];
        var record = shown.GetProperty("record");
        foreach (var name in new[] { "createdByName", "submittedByName", "responsibleSiteUserName", "assignedProcurementUserName", "boqLine" })
            record.GetProperty(name).GetString().Should().NotBeNullOrWhiteSpace(name);
        record.GetProperty("submittedAt").GetDateTime().Should().BeAfter(record.GetProperty("createdAt").GetDateTime().AddSeconds(-1));
        shown.GetProperty("approvalHistory").EnumerateArray()
            .Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.GetProperty("userName").GetString()));
    }

    [Fact]
    public async Task ResourceRequest_AuthorCanWithdrawAfterSiteCheck_WhenFinalApproverCannotAct()
    {
        var fixture = await CreateProjectAsync();
        var (commander, _, lineId) = await SeedResourceApprovalAsync(fixture.ProjectId, fixture.PmUserId);
        var requestInfo = await WithDbAsync(async db =>
        {
            var requester = await PendingApprovalFixture.UserIdAsync(db, "SITE_QS");
            var row = new ConstructionResourceRequest
            {
                Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = lineId, Quantity = 2m, Unit = "set" }],
                OperationalProjectId = fixture.ProjectId,
                Code = "RR-WITHDRAW",
                Type = ConstructionResourceType.Equipment,
                Status = ConstructionReviewStatus.PendingResourceApproval,
                CreatedByUserId = requester,
                LastEditedByUserId = requester,
                ApprovalStepsJson = QuoteApprovalChain.Write([
                    new(1, "Check", "", 24, commander, "Site", DateTime.UtcNow, DateTime.UtcNow),
                    new(2, "Approve", "", 48, fixture.PmUserId, "PM", DateTime.UtcNow, null),
                ]),
            };
            db.ConstructionResourceRequests.Add(row);
            var pm = await db.Users.SingleAsync(x => x.Id == fixture.PmUserId);
            pm.IsActive = false;
            await db.SaveChangesAsync();
            return (row.Id, RowVersion: CrmConcurrency.Encode(row.RowVersion));
        });
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
            using var response = await SendAsync(HttpMethod.Post,
                $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests/{requestInfo.Id}/site-check",
                new { approved = false, reason = "Select an active approver", rowVersion = requestInfo.RowVersion });
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var row = await ReadJsonAsync(response);
            row.GetProperty("status").GetString().Should().Be("ResourceReturned");
            row.GetProperty("approvalHistory")[0].GetProperty("reason").GetString().Should().Be("Select an active approver");
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                var pm = await db.Users.SingleAsync(x => x.Id == fixture.PmUserId);
                pm.IsActive = true;
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task ResourceRequest_CreateWithoutPublishedWbsNode_IsRejectedWithoutSaving()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var payload = new
        {
            type = "Equipment",
            wbsCode = "WBS-STR-01",
            needByDate = DateTime.UtcNow.AddDays(14),
            lines = new[] { new { quantity = 2m, unit = "set" } },
            reason = "Resource needed for the approved structural work sequence",
        };

        using var response = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests",
            payload);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ConstructionResourceRequests.CountAsync(x =>
            x.OperationalProjectId == fixture.ProjectId))).Should().Be(0);
    }

    [Fact]
    public async Task CmDecision_WhenReviewerIsAuthor_ReturnsBadRequestAndPreservesPendingState()
    {
        var fixture = await CreateProjectAsync();
        var requestId = await WithDbAsync(async db =>
        {
            var row = new ConstructionResourceRequest
            {
                Lines = [new ConstructionResourceRequestLine { Quantity = 1, Unit = "set" }],
                OperationalProjectId = fixture.ProjectId,
                Code = "RR-SOD-001",
                Type = ConstructionResourceType.Equipment,
                WbsCode = "WBS-01",
                NeedByDate = DateTime.UtcNow.AddDays(10),
                Reason = "Tower crane for structural works",
                Status = ConstructionReviewStatus.PendingCmReview,
                CreatedByUserId = fixture.PmUserId,
            };
            db.ConstructionResourceRequests.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var rowVersion = await WithDbAsync(db => db.ConstructionResourceRequests
            .Where(x => x.Id == requestId)
            .Select(x => Convert.ToBase64String(x.RowVersion))
            .SingleAsync());

        using var response = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests/{requestId}/cm-decision",
            new { approved = true, reason = "Self approval is forbidden", rowVersion });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ConstructionResourceRequests
            .Where(x => x.Id == requestId)
            .Select(x => x.Status)
            .SingleAsync())).Should().Be(ConstructionReviewStatus.PendingCmReview);
    }

    [Fact]
    public async Task CmDecision_WhenReviewerEditedAndSubmittedDraft_ReturnsBadRequest()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        using var createdResponse = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests",
            ValidEquipmentRequest(fixture.WbsNodeId));
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(createdResponse);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        using var updateResponse = await SendAsync(
            HttpMethod.Put,
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests/{created.GetProperty("id").GetInt32()}",
            new
            {
                type = "Equipment",
                projectScheduleNodeId = fixture.WbsNodeId,
                wbsCode = "WBS-STR-01",
                needByDate = DateTime.UtcNow.AddDays(21),
                lines = new[] { new { quantity = 3m, unit = "set" } },
                reason = "CM corrected the resource quantity before submission",
                rowVersion = created.GetProperty("rowVersion").GetString(),
            });
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var legacyVersion = await WithDbAsync(async db =>
        {
            var row = await db.ConstructionResourceRequests.SingleAsync(x => x.Id == created.GetProperty("id").GetInt32());
            row.Status = ConstructionReviewStatus.PendingCmReview;
            row.SubmittedAt = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
            return CrmConcurrency.Encode(row.RowVersion);
        });

        using var decisionResponse = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests/{created.GetProperty("id").GetInt32()}/cm-decision",
            new
            {
                approved = true,
                reason = "The same CM reviewer must not approve their own correction",
                rowVersion = legacyVersion,
            });

        decisionResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ConstructionResourceRequests
            .Where(x => x.Id == created.GetProperty("id").GetInt32())
            .Select(x => x.Status)
            .SingleAsync())).Should().Be(ConstructionReviewStatus.PendingCmReview);
    }

    [Fact]
    public async Task ArchivedResourceRequest_IsPurgedOnlyByAdmin()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        using var createdResponse = await SendAsync(
            HttpMethod.Post,
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests",
            ValidEquipmentRequest(fixture.WbsNodeId));
        var created = await ReadJsonAsync(createdResponse);
        var requestId = created.GetProperty("id").GetInt32();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests/{requestId}";

        (await ArchiveAsync(Client, path)).StatusCode.Should().Be(HttpStatusCode.OK);
        using var sitePurge = await SendAsync(HttpMethod.Delete, path, new { });
        sitePurge.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        using var purged = await PurgeAsync(Client, path);
        purged.StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.ConstructionResourceRequests.AnyAsync(x => x.Id == requestId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task UpdateQs_WithoutConcurrencyToken_ReturnsBadRequest()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));

        using var response = await SendAsync(
            HttpMethod.Put,
            $"/api/operational-projects/{fixture.ProjectId}/construction/qs-batches/999",
            new
            {
                direction = "Downstream",
                contractId = 1,
                projectScheduleNodeId = fixture.WbsNodeId,
                wbsCode = "WBS-01",
                periodFrom = DateTime.UtcNow.Date,
                periodTo = DateTime.UtcNow.Date,
                certifiedAmount = 1m,
                description = "Progress certification",
                lines = new[] { new { itemCode = "QS-01", description = "Concrete", unit = "m3", quantity = 1m, unitPrice = 1m } },
                evidenceDocumentIds = Array.Empty<long>(),
            });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task QaQcDossier_TypedEvidenceRoundTripsAndMixedPayloadIsRejected()
    {
        var fixture = await CreateProjectAsync();
        var references = await WithDbAsync(async db =>
        {
            var template = new QaQcTemplate
            {
                Code = "ISO-QA-" + Guid.NewGuid().ToString("N")[..8],
                Version = 1,
                NameVi = "Hồ sơ chất lượng vật liệu",
                Name = "Material quality dossier",
                NameZh = "材料质量档案",
                NameJa = "材料品質記録",
                SchemaJson = """{"schemaVersion":1,"items":[{"code":"C1","title":"Chất lượng vật liệu","acceptanceCriteria":"Đúng hồ sơ được duyệt"}]}""",
                IsPublished = true,
                CreatedByUserId = fixture.PmUserId,
            };
            var design = new DesignProject
            {
                OperationalProjectId = fixture.ProjectId,
                ProjectCode = "DP-QA-" + Guid.NewGuid().ToString("N")[..8],
                Name = "NICON QA/QC integration project",
            };
            db.QaQcTemplates.Add(template);
            db.DesignProjects.Add(design);
            await db.SaveChangesAsync();
            var release = new IfcRelease
            {
                DesignProjectId = design.Id,
                ReleaseNumber = "IFC-QA-01",
                Title = "Foundation inspection drawings",
                Status = IfcReleaseStatus.Released,
            };
            var document = new ProjectDocument
            {
                OperationalProjectId = fixture.ProjectId,
                Category = ProjectDocumentCategory.ConstructionAcceptance,
                LocalPath = "/files/project-documents/qa-lab-result.pdf",
                OriginalFileName = "qa-lab-result.pdf",
                Sha256 = new string('b', 64),
            };
            db.IfcReleases.Add(release);
            db.ProjectDocuments.Add(document);
            await db.SaveChangesAsync();
            return (TemplateId: template.Id, ReleaseId: release.Id, DocumentId: document.Id);
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/qa-qc/dossiers";
        using var createdResponse = await SendAsync(HttpMethod.Post, path, new
        {
            templateId = references.TemplateId,
            projectScheduleNodeId = fixture.WbsNodeId,
            wbsCode = "1.2.1",
            title = "Foundation concrete laboratory test",
            ifcReleaseId = references.ReleaseId,
            checklistResultsJson = """[{"code":"C1","result":"Pending","note":""}]""",
            evidence = new[] { new { projectDocumentId = references.DocumentId, evidenceType = "LaboratoryResult" } },
        });
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(createdResponse);
        created.GetProperty("evidence")[0].GetProperty("evidenceType").GetString()
            .Should().Be("LaboratoryResult");
        created.GetProperty("evidenceDocumentIds")[0].GetInt64().Should().Be(references.DocumentId);

        using var readResponse = await Client.GetAsync($"{path}/{created.GetProperty("id").GetInt32()}");
        readResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(readResponse)).GetProperty("evidence")[0]
            .GetProperty("evidenceType").GetString().Should().Be("LaboratoryResult");

        using var invalidResponse = await SendAsync(HttpMethod.Post, path, new
        {
            templateId = references.TemplateId,
            projectScheduleNodeId = fixture.WbsNodeId,
            wbsCode = "1.2.2",
            title = "Invalid mixed evidence",
            ifcReleaseId = references.ReleaseId,
            checklistResultsJson = """[{"code":"C1","result":"Pending","note":""}]""",
            evidenceDocumentIds = new[] { references.DocumentId },
            evidence = new[] { new { projectDocumentId = references.DocumentId, evidenceType = "Sample" } },
        });
        invalidResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.QaQcDossiers.CountAsync(x => x.OperationalProjectId == fixture.ProjectId)))
            .Should().Be(1);
    }

    [Fact]
    public async Task Start_ByDirectApi_IsRefusedWhileARequiredPermitHasExpired()
    {
        var fixture = await CreateProjectAsync();
        var rowVersion = await WithDbAsync(async db =>
        {
            var preparation = new ConstructionPreparation
            {
                OperationalProjectId = fixture.ProjectId,
                Version = 1,
                Status = ConstructionPreparationStatus.ReadyToStart,
                CreatedByUserId = fixture.PmUserId,
                UpdatedByUserId = fixture.PmUserId,
            };
            db.ConstructionPreparations.Add(preparation);
            db.PermitChecklistItems.Add(new PermitChecklistItem
            {
                OperationalProjectId = fixture.ProjectId,
                PermitTypeCode = "construction",
                IsRequired = true,
                Status = PermitStatus.Issued,
                ExpiresAt = DateTime.UtcNow.Date.AddDays(-2),
            });
            await db.SaveChangesAsync();
            return CrmConcurrency.Encode(preparation.RowVersion);
        });
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction";

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        using var denied = await SendAsync(HttpMethod.Post, $"{path}/readiness/start", new { rowVersion });
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        using var blocked = await SendAsync(HttpMethod.Post, $"{path}/readiness/start", new { rowVersion });
        blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(blocked)).GetProperty("code").GetString().Should().Be("CONSTRUCTION_START_BLOCKED");

        using var read = await Client.GetAsync($"{path}/preparation");
        var preparationJson = await ReadJsonAsync(read);
        preparationJson.GetProperty("status").GetString().Should().Be("ReadyToStart");
        var permit = preparationJson.GetProperty("blockingPermits")[0];
        permit.GetProperty("permitTypeCode").GetString().Should().Be("construction");
        permit.GetProperty("reason").GetString().Should().Be("Expired");
    }

    private async Task<(int ProjectId, int PmUserId, Guid WbsNodeId)> CreateProjectAsync() =>
        await WithDbAsync(async db =>
        {
            var pm = await db.Users.SingleAsync(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]);
            var qs = await db.Users.SingleAsync(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SITE_QS"]);
            var customer = new Customer
            {
                Name = "Module 4 test customer " + Guid.NewGuid().ToString("N")[..8],
                SourceCode = "referral",
                RelationshipStatus = CustomerRelationshipStatus.InProgress,
                Type = CustomerType.Company,
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-M4-{Guid.NewGuid():N}"[..30],
                Name = "NICON construction operations test",
                CustomerId = customer.Id,
                ProjectManagerUserId = pm.Id,
                CreatedByUserId = pm.Id,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var wbsNodeId = Guid.NewGuid();
            db.ProjectScheduleNodes.Add(new ProjectScheduleNode
            {
                Id = wbsNodeId,
                OperationalProjectId = project.Id,
            });
            db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = ProjectScheduleRevisionStatus.Published,
                CreatedByUserId = pm.Id,
                Items =
                [
                    new ProjectScheduleItem
                    {
                        NodeId = wbsNodeId,
                        WbsCode = "WBS-STR-01",
                        Title = "Kết cấu bê tông cốt thép",
                        PlannedStart = new DateOnly(2026, 1, 1),
                        PlannedEnd = new DateOnly(2027, 1, 1),
                    },
                ],
            });
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = qs.Id,
                Position = "Site QS",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pm.Id,
                UpdatedByUserId = pm.Id,
            });
            await db.SaveChangesAsync();
            return (project.Id, pm.Id, wbsNodeId);
        });

    private static object ValidEquipmentRequest(Guid wbsNodeId) => new
    {
        type = "Equipment",
        projectScheduleNodeId = wbsNodeId,
        wbsCode = "user-entered-value",
        needByDate = DateTime.UtcNow.AddDays(14),
        lines = new[] { new { quantity = 2m, unit = "set" } },
        reason = "Tower cranes required by the approved structural resource plan",
    };

    [Fact]
    public async Task SubmittedProposal_AtTheYellowLevel_TellsTheSiteTeam()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var (commander, buyer, lineId) = await SeedResourceApprovalAsync(fixture.ProjectId, fixture.PmUserId);
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests";
        using var created = await SendAsync(HttpMethod.Post, path, new
        {
            type = "Material",
            projectScheduleNodeId = fixture.WbsNodeId,
            wbsCode = "WBS-STR-01",
            needByDate = DateTime.UtcNow.AddDays(14),
            lines = new[] { new { quantity = 9m, unit = "set", projectBoqLineId = lineId } },
            reason = "Ninety percent of the line",
            responsibleSiteUserId = commander,
            assignedProcurementUserId = buyer,
        });
        var draft = await ReadJsonAsync(created);

        using var submission = await SendAsync(HttpMethod.Post, $"{path}/{draft.GetProperty("id").GetInt32()}/submit",
            new { rowVersion = draft.GetProperty("rowVersion").GetString(), approverUserIds = new[] { commander, fixture.PmUserId } });

        submission.StatusCode.Should().Be(HttpStatusCode.OK, await submission.Content.ReadAsStringAsync());
        var notices = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(x => x.RefEntityType == "ProjectBoqLine" && x.RefEntityId == lineId).ToListAsync());
        var qs = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "SITE_QS"));
        notices.Select(x => x.UserId).Should().BeEquivalentTo([commander, qs]);
        notices.Where(x => x.TemplateCode != "procurement.boq-limit.yellow").Should().BeEmpty();
    }

    [Fact]
    public async Task MaterialProposalOverTheBoq_IsSplit_AndEquipmentStaysBlocked()
    {
        var fixture = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        var (commander, buyer, lineId) = await SeedResourceApprovalAsync(fixture.ProjectId, fixture.PmUserId);
        var secondLineId = await WithDbAsync(async db =>
        {
            var firstLine = await db.ProjectBoqLines.SingleAsync(x => x.Id == lineId);
            var secondLine = new ProjectBoqLine
            {
                ProjectBoqRevisionId = firstLine.ProjectBoqRevisionId,
                ItemCode = "RR-SECOND", Description = "Additional material", Unit = "set",
                ApprovedQuantity = 5m, BudgetUnitPrice = 100_000m,
            };
            db.ProjectBoqLines.Add(secondLine);
            await db.SaveChangesAsync();
            return secondLine.Id;
        });
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests";
        var approvers = new[] { commander, fixture.PmUserId };
        async Task<System.Text.Json.JsonElement> CreateAsync(string type, DateTime? needByDate = null, bool multiLine = false)
        {
            using var created = await SendAsync(HttpMethod.Post, path, new
            {
                type,
                projectScheduleNodeId = fixture.WbsNodeId,
                wbsCode = "WBS-STR-01",
                needByDate = needByDate ?? DateTime.UtcNow.AddDays(14),
                lines = new[]
                {
                    new { quantity = 12m, unit = "set", projectBoqLineId = lineId, location = "First floor" },
                    new { quantity = 7m, unit = "set", projectBoqLineId = secondLineId, location = "Second floor" },
                }.Take(multiLine ? 2 : 1).ToArray(),
                reason = "Two more than the BOQ",
                responsibleSiteUserId = commander,
                assignedProcurementUserId = buyer,
            });
            created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
            return await ReadJsonAsync(created);
        }

        var equipment = await CreateAsync("Equipment");
        using (var refused = await SendAsync(HttpMethod.Post, $"{path}/{equipment.GetProperty("id").GetInt32()}/submit",
            new { rowVersion = equipment.GetProperty("rowVersion").GetString(), approverUserIds = approvers }))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_BOQ_EXCEEDED");
        }

        // Its day has passed: the site check could not create the MR, so nothing is split or reserved.
        var today = await CreateAsync("Material", DateTime.UtcNow.AddHours(7).Date);
        await AgeNeedDateAsync(today);
        using (var sameDay = await SendAsync(HttpMethod.Post, $"{path}/{today.GetProperty("id").GetInt32()}/submit",
            new
            {
                rowVersion = today.GetProperty("rowVersion").GetString(),
                approverUserIds = approvers,
                confirmedBoqSplit = new[] { new { boqLineId = lineId, sent = 10m } },
            }))
        {
            // A confirmed split would go through if the date were not checked first.
            sameDay.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(sameDay)).GetProperty("code").GetString().Should().Be("MATERIAL_REQUEST_NEED_DATE_PAST");
        }
        // Refused before anything was split or reserved.
        (await WithDbAsync(db => db.ConstructionResourceRequests.AsNoTracking()
                .Where(x => x.OperationalProjectId == fixture.ProjectId && x.Type == ConstructionResourceType.Material)
                .Select(x => new { x.Status, Quantity = x.Lines.Sum(line => line.Quantity) }).ToListAsync()))
            .Should().ContainSingle().Which.Should().BeEquivalentTo(new { Status = ConstructionReviewStatus.Draft, Quantity = 12m });

        var draft = await CreateAsync("Material", multiLine: true);
        var item = $"{path}/{draft.GetProperty("id").GetInt32()}";
        var rows = await ReadJsonAsync(await Client.GetAsync($"{item}/boq-excess"));
        rows.EnumerateArray().Select(x => x.GetProperty("sent").GetDecimal()).Should().BeEquivalentTo([10m, 5m]);
        // Only the person who may submit the request sees its split.
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_COMMANDER"));
        using (var preview = await Client.GetAsync($"{item}/boq-excess"))
            preview.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QS"));
        using (var unconfirmed = await SendAsync(HttpMethod.Post, $"{item}/submit",
            new { rowVersion = draft.GetProperty("rowVersion").GetString(), approverUserIds = approvers }))
        {
            unconfirmed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await unconfirmed.Content.ReadAsStringAsync()).Should().Contain("BOQ_EXCESS_CONFIRM_REQUIRED");
        }

        using var submission = await SendAsync(HttpMethod.Post, $"{item}/submit", new
        {
            rowVersion = draft.GetProperty("rowVersion").GetString(),
            approverUserIds = approvers,
            confirmedBoqSplit = new[] { new { boqLineId = lineId, sent = 10m }, new { boqLineId = secondLineId, sent = 5m } },
        });
        submission.StatusCode.Should().Be(HttpStatusCode.OK, await submission.Content.ReadAsStringAsync());
        var sent = await ReadJsonAsync(submission);
        sent.GetProperty("status").GetString().Should().Be("PendingResourceSiteCheck");
        sent.GetProperty("lines")[0].GetProperty("quantity").GetDecimal().Should().Be(10m);
        sent.GetProperty("submittedAmount").GetDecimal().Should().Be(10_500_000m);
        var waiting = await WithDbAsync(db => db.ConstructionResourceRequests.AsNoTracking().Include(x => x.Lines)
            .SingleAsync(x => x.OperationalProjectId == fixture.ProjectId && x.Type == ConstructionResourceType.Material &&
                x.Id != draft.GetProperty("id").GetInt32() && x.Id != today.GetProperty("id").GetInt32()));
        waiting.Lines.Select(x => (x.Quantity, x.Location)).Should().BeEquivalentTo(
            [(2m, "First floor"), (2m, "Second floor")]);
        waiting.Status.Should().Be(ConstructionReviewStatus.Draft);
        var red = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(x => x.TemplateCode == "procurement.boq-limit.red" && x.RefEntityId == waiting.Id)
            .Select(x => x.UserId).ToListAsync());
        red.Should().Contain([commander, buyer, fixture.PmUserId]).And.OnlyHaveUniqueItems();

        // The need date passed while it waited: it has to be entered again.
        var lateVersion = await WithDbAsync(async db =>
        {
            var held = await db.ConstructionResourceRequests.SingleAsync(x => x.Id == waiting.Id);
            held.NeedByDate = DateTime.UtcNow.AddHours(7).Date.AddDays(-1);
            await db.SaveChangesAsync();
            return Convert.ToBase64String(held.RowVersion);
        });
        using var late = await SendAsync(HttpMethod.Post, $"{path}/{waiting.Id}/submit",
            new { rowVersion = lateVersion, approverUserIds = approvers });
        late.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(late)).GetProperty("message").GetString().Should().Contain("Ngày cần");
    }

    [Theory]
    [InlineData("Material", null, "BGD")]
    [InlineData("Equipment", null, "BGD")]
    [InlineData("Labour", null, "BGD")]
    [InlineData("Material", 2_000_000, "PM")]
    [InlineData("Equipment", 1_999_999, "BGD")]
    [InlineData("Labour", 2_000_000, "PM")]
    public async Task ResourceSpend_GoesToBgdWhileLimitAIsBlankOrBelowTheValue(string type, int? limit, string approver)
    {
        var proposal = await ProposalAsync(type);
        await SetLimitAsync(limit);
        var other = approver == "PM" ? "BGD" : "PM";
        var (approverId, otherId) = await WithDbAsync(async db =>
            (await PendingApprovalFixture.UserIdAsync(db, approver), await PendingApprovalFixture.UserIdAsync(db, other)));
        using (var refused = await SubmitProposalAsync(proposal.Item, proposal.RowVersion, proposal.Commander, otherId))
            (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_CANDIDATE_REQUIRED");
        using var submission = await SubmitProposalAsync(proposal.Item, proposal.RowVersion, proposal.Commander, approverId);
        submission.StatusCode.Should().Be(HttpStatusCode.OK, await submission.Content.ReadAsStringAsync());
        (await StoredAsync(proposal.Id)).RequiresBoardApproval.Should().Be(approver == "BGD");

        using var checkedAtSite = await SiteCheckAsync(proposal.Item, await ReadJsonAsync(submission));
        checkedAtSite.StatusCode.Should().Be(HttpStatusCode.OK, await checkedAtSite.Content.ReadAsStringAsync());
        var reviewed = await ReadJsonAsync(checkedAtSite);

        var material = type == "Material";
        var recordId = material ? reviewed.GetProperty("handoffEntityId").GetInt32() : proposal.Id;
        var decision = material
            ? $"/api/operational-projects/{proposal.ProjectId}/procurement/material-requests/{recordId}/decision"
            : $"{proposal.Item}/decision";
        var version = material
            ? CrmConcurrency.Encode(await WithDbAsync(db => db.MaterialRequests.AsNoTracking()
                .Where(x => x.Id == recordId).Select(x => x.RowVersion).SingleAsync()))
            : reviewed.GetProperty("rowVersion").GetString();
        await LoginAsRoleAsync(other);
        using (var refused = await SendAsync(HttpMethod.Post, decision, new { approved = true, rowVersion = version }))
            (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_WRONG_DECIDER");
        await LoginAsRoleAsync(approver);
        (await WaitingForMeAsync(material ? PendingApprovalSources.MaterialRequest : PendingApprovalSources.ResourceRequestApproval))
            .Should().Contain(recordId);
        using var decided = await SendAsync(HttpMethod.Post, decision, new { approved = true, rowVersion = version });
        decided.StatusCode.Should().Be(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AProposalSentBeforeTheRule_KeepsItsPmAtTheHandoff()
    {
        var proposal = await ProposalAsync("Material");
        using var submission = await SubmitProposalAsync(
            proposal.Item, proposal.RowVersion, proposal.Commander, proposal.PmUserId);
        submission.StatusCode.Should().Be(HttpStatusCode.OK, await submission.Content.ReadAsStringAsync());
        // What a submission stored while A was blank, before the rule: no amount limit and no Board flag.
        var version = await WithDbAsync(async db =>
        {
            var row = await db.ConstructionResourceRequests.SingleAsync(x => x.Id == proposal.Id);
            row.ApprovalLimit = null;
            await db.SaveChangesAsync();
            return CrmConcurrency.Encode(row.RowVersion);
        });
        await SetLimitAsync(null);

        await LoginAsRoleAsync("SITE_COMMANDER");
        using var checkedAtSite = await SendAsync(HttpMethod.Post, $"{proposal.Item}/site-check",
            new { approved = true, rowVersion = version });

        checkedAtSite.StatusCode.Should().Be(HttpStatusCode.OK, await checkedAtSite.Content.ReadAsStringAsync());
        var recordId = (await ReadJsonAsync(checkedAtSite)).GetProperty("handoffEntityId").GetInt32();
        var request = await WithDbAsync(db => db.MaterialRequests.AsNoTracking().SingleAsync(x => x.Id == recordId));
        request.RequiresBoardApproval.Should().BeFalse();
        await LoginAsRoleAsync("PM");
        using var decided = await SendAsync(HttpMethod.Post,
            $"/api/operational-projects/{proposal.ProjectId}/procurement/material-requests/{recordId}/decision",
            new { approved = true, rowVersion = CrmConcurrency.Encode(request.RowVersion) });
        decided.StatusCode.Should().Be(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AProposalFromTheOldCmFlow_CreatesOneMr_WithLimitAReadAtThatSend()
    {
        var proposal = await ProposalAsync("Material");
        var version = await WithDbAsync(async db =>
        {
            var row = await db.ConstructionResourceRequests.SingleAsync(x => x.Id == proposal.Id);
            row.Status = ConstructionReviewStatus.PendingCmReview;
            row.SubmittedAt = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
            return CrmConcurrency.Encode(row.RowVersion);
        });
        await SetLimitAsync(1_000_000m);

        await LoginAsRoleAsync("PM");
        using var decision = await SendAsync(HttpMethod.Post, $"{proposal.Item}/cm-decision",
            new { approved = true, reason = "Đúng kế hoạch nguồn lực", rowVersion = version });

        decision.StatusCode.Should().Be(HttpStatusCode.OK, await decision.Content.ReadAsStringAsync());
        (await StoredAsync(proposal.Id)).Status.Should().Be(ConstructionReviewStatus.CmApproved);
        var request = await WithDbAsync(db => db.MaterialRequests.AsNoTracking()
            .SingleAsync(x => x.OperationalProjectId == proposal.ProjectId));
        request.SubmittedAmount.Should().Be(2_000_000m);
        request.ApprovalLimit.Should().Be(1_000_000m);
        request.RequiresBoardApproval.Should().BeTrue();
    }

    [Fact]
    public async Task AReplacedPm_CannotReceiveOrDecideTheSpend_AndAResubmitReadsLimitAAgain()
    {
        var proposal = await ProposalAsync("Equipment");
        var other = await WithDbAsync(async db =>
        {
            // A team membership keeps the project open to the PM after someone else takes it over.
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = proposal.ProjectId,
                UserId = proposal.PmUserId,
                Position = "Former PM",
                StartedAt = DateTime.UtcNow.AddMinutes(-1),
                CreatedByUserId = proposal.PmUserId,
                UpdatedByUserId = proposal.PmUserId,
            });
            await db.SaveChangesAsync();
            return await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
        });
        using var submission = await SubmitProposalAsync(
            proposal.Item, proposal.RowVersion, proposal.Commander, proposal.PmUserId);
        submission.StatusCode.Should().Be(HttpStatusCode.OK, await submission.Content.ReadAsStringAsync());
        var submitted = await ReadJsonAsync(submission);

        await SetProjectManagerAsync(proposal.ProjectId, other);
        using (var refused = await SiteCheckAsync(proposal.Item, submitted))
            (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_DECIDER_INVALID");
        await SetProjectManagerAsync(proposal.ProjectId, proposal.PmUserId);
        using var checkedAtSite = await SiteCheckAsync(proposal.Item, submitted);
        checkedAtSite.StatusCode.Should().Be(HttpStatusCode.OK, await checkedAtSite.Content.ReadAsStringAsync());
        var version = (await ReadJsonAsync(checkedAtSite)).GetProperty("rowVersion").GetString();

        await SetProjectManagerAsync(proposal.ProjectId, other);
        await LoginAsRoleAsync("PM");
        (await WaitingForMeAsync(PendingApprovalSources.ResourceRequestApproval)).Should().NotContain(proposal.Id);
        using (var denied = await SendAsync(HttpMethod.Post, $"{proposal.Item}/decision", new { approved = true, rowVersion = version }))
            (await denied.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_WRONG_DECIDER");
        await SetProjectManagerAsync(proposal.ProjectId, proposal.PmUserId);

        // The requester withdraws it; A is blank by the time it is sent again.
        await LoginAsRoleAsync("SITE_QS");
        using var withdrawn = await SendAsync(HttpMethod.Post, $"{proposal.Item}/site-check",
            new { approved = false, reason = "Sửa lại đề xuất", rowVersion = version });
        withdrawn.StatusCode.Should().Be(HttpStatusCode.OK, await withdrawn.Content.ReadAsStringAsync());
        var returnedVersion = (await ReadJsonAsync(withdrawn)).GetProperty("rowVersion").GetString()!;
        await SetLimitAsync(null);
        using (var refused = await SubmitProposalAsync(proposal.Item, returnedVersion, proposal.Commander, proposal.PmUserId))
            (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_CANDIDATE_REQUIRED");
        var board = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "BGD"));
        using var resent = await SubmitProposalAsync(proposal.Item, returnedVersion, proposal.Commander, board);
        resent.StatusCode.Should().Be(HttpStatusCode.OK, await resent.Content.ReadAsStringAsync());
        (await StoredAsync(proposal.Id)).RequiresBoardApproval.Should().BeTrue();
    }

    /// <summary>A draft worth 2,000,000 VND that the Site QS wrote; limit A starts above it.</summary>
    private async Task<(int ProjectId, int PmUserId, int Commander, int Id, string Item, string RowVersion)> ProposalAsync(string type)
    {
        var fixture = await CreateProjectAsync();
        await LoginAsRoleAsync("SITE_QS");
        var (commander, buyer, lineId) = await SeedResourceApprovalAsync(fixture.ProjectId, fixture.PmUserId);
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests";
        using var created = await SendAsync(HttpMethod.Post, path, new
        {
            type,
            projectScheduleNodeId = fixture.WbsNodeId,
            wbsCode = "WBS-STR-01",
            needByDate = DateTime.UtcNow.AddDays(14),
            lines = new[] { new { quantity = 2m, unit = "set", projectBoqLineId = lineId } },
            reason = "Approved structural resource plan",
            responsibleSiteUserId = commander,
            assignedProcurementUserId = buyer,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var row = await ReadJsonAsync(created);
        var id = row.GetProperty("id").GetInt32();
        return (fixture.ProjectId, fixture.PmUserId, commander, id, $"{path}/{id}", row.GetProperty("rowVersion").GetString()!);
    }

    private Task<HttpResponseMessage> SubmitProposalAsync(string item, string rowVersion, int commander, int approver) =>
        SendAsync(HttpMethod.Post, $"{item}/submit", new { rowVersion, approverUserIds = new[] { commander, approver } });

    private async Task<HttpResponseMessage> SiteCheckAsync(string item, System.Text.Json.JsonElement submitted)
    {
        await LoginAsRoleAsync("SITE_COMMANDER");
        return await SendAsync(HttpMethod.Post, $"{item}/site-check",
            new { approved = true, rowVersion = submitted.GetProperty("rowVersion").GetString() });
    }

    private Task LoginAsRoleAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task<List<int>> WaitingForMeAsync(string source) =>
        (await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"))).GetProperty("items").EnumerateArray()
            .Where(x => x.GetProperty("source").GetString() == source)
            .Select(x => x.GetProperty("id").GetInt32()).ToList();

    private Task<ConstructionResourceRequest> StoredAsync(int id) => WithDbAsync(db =>
        db.ConstructionResourceRequests.AsNoTracking().SingleAsync(x => x.Id == id));

    private Task SetLimitAsync(decimal? limit) => WithDbAsync(async db =>
    {
        (await db.SiteSettings.SingleAsync()).ProcurementApprovalLimit = limit;
        await db.SaveChangesAsync();
    });

    private Task SetProjectManagerAsync(int projectId, int userId) => WithDbAsync(async db =>
    {
        (await db.OperationalProjects.SingleAsync(x => x.Id == projectId)).ProjectManagerUserId = userId;
        await db.SaveChangesAsync();
    });

    private Task<(int Commander, int Buyer, int LineId)> SeedResourceApprovalAsync(int projectId, int pm) => WithDbAsync(async db =>
    {
        var commander = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
        var buyer = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
        db.OperationalProjectMembers.AddRange(new[] { commander, buyer }.Select(id => new OperationalProjectMember
        {
            OperationalProjectId = projectId,
            UserId = id,
            Position = "Project team",
            StartedAt = DateTime.UtcNow.AddMinutes(-1),
            CreatedByUserId = pm,
            UpdatedByUserId = pm,
        }));
        db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = projectId,
            SiteManagerUserId = commander,
            Status = "Published",
            Version = 1,
        });
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = projectId,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = pm,
            Lines = [new ProjectBoqLine { ItemCode = "RESOURCE", Description = "Site resource", Unit = "set",
                ApprovedQuantity = 10m, BudgetUnitPrice = 1_000_000m }],
        };
        db.ProjectBoqRevisions.Add(revision);
        WorkflowConfigSeeder.Seed(db);
        // Limit A above every proposal here, so the PM decides; a blank A sends them to BGĐ.
        (await db.SiteSettings.SingleAsync()).ProcurementApprovalLimit = 1_000_000_000m;
        await db.SaveChangesAsync();
        return (commander, buyer, revision.Lines[0].Id);
    });


    [Theory]
    [InlineData("qa-qc/dossiers", "SITE_QAQC")]
    [InlineData("qs-batches", "SITE_QS")]
    public async Task ReviewedRecord_IsArchivedAndRestored_StaysReadOnlyMeanwhile_AndOnlyAdminPurgesIt(
        string route, string outsider)
    {
        var fixture = await CreateProjectAsync();
        var contractId = route == "qs-batches" ? await CreateSignedUpstreamContractAsync(fixture.ProjectId) : 0;
        var id = await WithDbAsync(async db =>
        {
            if (route == "qs-batches")
            {
                var batch = new ConstructionQsBatch
                {
                    OperationalProjectId = fixture.ProjectId,
                    Code = $"QS-{Guid.NewGuid():N}"[..20],
                    Direction = ConstructionQsDirection.Downstream,
                    Status = ConstructionReviewStatus.PendingCmReview,
                    ContractId = contractId,
                    CreatedByUserId = fixture.PmUserId,
                    LastEditedByUserId = fixture.PmUserId,
                };
                db.ConstructionQsBatches.Add(batch);
                await db.SaveChangesAsync();
                return batch.Id;
            }
            var dossier = new QaQcDossier
            {
                OperationalProjectId = fixture.ProjectId,
                Code = $"QA-{Guid.NewGuid():N}"[..20],
                Title = "Hồ sơ nghiệm thu móng",
                Status = QaQcDossierStatus.InternallyAccepted,
                SubmittedAt = DateTime.UtcNow,
                QaQcTemplate = new QaQcTemplate { Code = $"T-{Guid.NewGuid():N}"[..20], NameVi = "Móng", Name = "Footing", NameZh = "基础", NameJa = "基礎" },
                CreatedByUserId = fixture.PmUserId,
                LastEditedByUserId = fixture.PmUserId,
            };
            db.QaQcDossiers.Add(dossier);
            await db.SaveChangesAsync();
            return dossier.Id;
        });
        var list = $"/api/operational-projects/{fixture.ProjectId}/construction/{route}";
        var url = $"{list}/{id}";
        async Task<List<int>> IdsAsync(string query) =>
            (await ReadJsonAsync(await Client.GetAsync(list + query))).EnumerateArray()
                .Select(x => x.GetProperty("id").GetInt32()).ToList();
        // Holding the archive permission is not enough: the record of a project outside the caller's scope is not found.
        await WithDbAsync(async db =>
        {
            var phone = TestDataSeeder.BusinessRolePhonesByCode[outsider];
            db.OperationalProjectMembers.RemoveRange(await db.OperationalProjectMembers
                .Where(x => x.OperationalProjectId == fixture.ProjectId && x.User.PhoneNumber == phone).ToListAsync());
            await db.SaveChangesAsync();
            return true;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, outsider));
        (await ArchiveAsync(Client, url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        async Task<int> RegisteredAsync() => (await ReadJsonAsync(await Client.GetAsync(
            $"/api/construction/registers/qs?projectId={fixture.ProjectId}"))).GetProperty("total").GetInt32();

        (await ArchiveAsync(Client, url)).StatusCode.Should().Be(HttpStatusCode.OK);
        if (route == "qs-batches") (await RegisteredAsync()).Should().Be(0);
        (await IdsAsync(string.Empty)).Should().NotContain(id);
        (await IdsAsync("?archived=true")).Should().Contain(id);
        var rowVersion = (await ReadJsonAsync(await Client.GetAsync(url))).GetProperty("rowVersion").GetString();
        using var write = route == "qs-batches"
            ? await SendAsync(HttpMethod.Post, $"{url}/pm-decision", new { rowVersion, approved = true, reason = "Approve batch" })
            : await SendAsync(HttpMethod.Post, $"{url}/submit", new { rowVersion });
        write.StatusCode.Should().Be(HttpStatusCode.Conflict, await write.Content.ReadAsStringAsync());
        (await ReadJsonAsync(write)).GetProperty("code").GetString().Should().Be("RECORD_ARCHIVED");
        using var forbidden = await Client.DeleteAsync(url);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PostAsync($"{url}/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await IdsAsync(string.Empty)).Should().Contain(id);
        if (route == "qs-batches") (await RegisteredAsync()).Should().Be(1);

        (await ArchiveAsync(Client, url)).StatusCode.Should().Be(HttpStatusCode.OK);
        // The PDF copy filed when the record was locked goes with the permanent deletion.
        var pdfId = await WithDbAsync(async db =>
        {
            var pdf = new ProjectDocument
            {
                OperationalProjectId = fixture.ProjectId,
                SourceModule = ProjectDocumentSourceModule.Construction,
                SourceEntityType = route == "qs-batches" ? nameof(ConstructionQsBatch) : nameof(QaQcDossier),
                SourceSlot = LockedRecordPdfs.Slot,
                SourceRecordId = id,
                LocalPath = $"/files/construction/{Guid.NewGuid():N}.pdf",
                OriginalFileName = "locked.pdf",
                ContentType = "application/pdf",
            };
            db.ProjectDocuments.Add(pdf);
            await db.SaveChangesAsync();
            return pdf.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await PurgeAsync(Client, url)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await IdsAsync("?archived=true")).Should().NotContain(id);
        (await WithDbAsync(db => db.ProjectDocuments.Where(x => x.Id == pdfId).Select(x => x.SyncStatus).SingleAsync()))
            .Should().Be(ProjectDocumentSyncStatus.Deleted);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object payload, string? key = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(payload) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }
}
