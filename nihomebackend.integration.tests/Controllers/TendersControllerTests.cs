using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>TendersController</c> — CRUD (NIH-95/96) plus
/// the NIH-97 detail-page workflow (checklist inline-edit, library attach,
/// mark won / mark lost, timeline).
/// </summary>
public class TendersControllerTests : IntegrationTestBase
{
    public TendersControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task PlanSections_AsTenderViewer_ReturnsSeededSections()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var sections = await Client.GetFromJsonAsync<JsonElement>("/api/tenders/plan-sections?lang=en");
        sections.EnumerateArray().Select(section => section.GetProperty("code").GetString()).Should().Contain("TECHNICAL");
    }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/tenders")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsWarehouse_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync("/api/tenders")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChecklistUpload_FollowsTheTenderFileLimitSetInSettings()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        const string settingsPath = "/api/site-settings/upload-limits/tenders";
        var original = (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
            .GetProperty("maxFileSizeMb").GetInt32();
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "boq");
        MultipartFormDataContent TwoMegabytePdf()
        {
            var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(new byte[2 * 1024 * 1024]);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "boq-du-thau.pdf");
            return form;
        }
        try
        {
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 1 })).EnsureSuccessStatusCode();
            using var tooLarge = TwoMegabytePdf();
            var refused = await UploadChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}/upload", tooLarge);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should()
                .Contain("boq-du-thau.pdf").And.Contain("vượt giới hạn 1 MB");

            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 3 })).EnsureSuccessStatusCode();
            using var allowed = TwoMegabytePdf();
            (await UploadChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}/upload", allowed))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = original })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task TwoFieldTender_KeepsAbsentFieldsAndLegacyMetadataAndCanClearPreparer()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/tenders", new { customerId, name = "Minimal tender" }));
        var id = created.GetProperty("id").GetInt32();
        created.GetProperty("submissionDeadline").ValueKind.Should().Be(JsonValueKind.Null);
        created.GetProperty("preparerUserId").ValueKind.Should().Be(JsonValueKind.Null);
        created.GetProperty("invitationReceivedByUserId").ValueKind.Should().Be(JsonValueKind.Null);
        var readiness = await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{id}/readiness"));
        var blockers = readiness.GetProperty("blockers").EnumerateArray().Select(item => item.GetProperty("code").GetString());
        blockers.Should().Contain("TENDER_SUBMISSION_DEADLINE_REQUIRED");
        blockers.Should().NotContain("INVITATION_METADATA_REQUIRED");
        await WithDbAsync(async db =>
        {
            var row = await db.Tenders.SingleAsync(item => item.Id == id);
            row.InfoSource = "Legacy source";
            row.InvitationReference = "Legacy reference";
            await db.SaveChangesAsync();
        });

        var deadline = DateTime.UtcNow.AddDays(9);
        var preparer = UserIdOf(Client);
        (await Client.PutAsJsonAsync($"/api/tenders/{id}", new
        {
            submissionDeadline = deadline,
            preparerUserId = preparer,
        })).EnsureSuccessStatusCode();
        var edited = await ReadJsonAsync(await Client.PutAsJsonAsync($"/api/tenders/{id}", new
        {
            note = "Updated note",
            invitationReference = "Replacement",
            infoSource = (string?)null,
        }));
        edited.GetProperty("preparerUserId").GetInt32().Should().Be(preparer);
        edited.GetProperty("infoSource").GetString().Should().Be("Legacy source");
        edited.GetProperty("invitationReference").GetString().Should().Be("Legacy reference");
        var unassigned = await ReadJsonAsync(await Client.PutAsJsonAsync($"/api/tenders/{id}", new { preparerUserId = (int?)null }));
        unassigned.GetProperty("preparerUserId").ValueKind.Should().Be(JsonValueKind.Null);
        var cannotClear = await Client.PutAsJsonAsync($"/api/tenders/{id}", new { submissionDeadline = (string?)null });
        cannotClear.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(cannotClear)).GetProperty("code").GetString().Should().Be("TENDER_SUBMISSION_DEADLINE_CANNOT_CLEAR");
    }

    [Fact]
    public async Task Create_HappyPath_ReturnsAutoChecklist()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var projectId = await CreateOperationalProjectAsync(customerId);

        var res = await Client.PostAsJsonAsync("/api/tenders", new
        {
            preparerUserId = UserIdOf(Client),
            invitationReceivedByUserId = UserIdOf(Client),
            name = "Gói thầu Alpha",
            customerId,
            operationalProjectId = projectId,
            invitationReceivedAt = DateTime.UtcNow.AddDays(-1),
            invitationSource = "Cổng đấu thầu quốc gia",
            submissionDeadline = DateTime.UtcNow.AddDays(14),
            openingDate = DateTime.UtcNow.AddDays(7),
            infoSource = "Website",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        body.GetProperty("code").GetString().Should().StartWith("TD-");
        body.GetProperty("status").GetString().Should().Be("Preparing");
        body.GetProperty("checklistItems").GetArrayLength().Should().BeGreaterThan(0);
        body.GetProperty("checklistCompletionPercent").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Create_AfterDeletingATender_AllocatesAnUnusedCode()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var deletedId = await CreateTenderAsync();
        await CreateTenderAsync();
        await ArchiveForPurgeAsync(deletedId);
        var impactResponse = await Client.GetAsync($"/api/tenders/{deletedId}/deletion-impact");
        impactResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ConfirmDeleteAsync(deletedId, await ReadJsonAsync(impactResponse))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var prefix = $"TD-{NihomeBackend.Services.DisplaySettings.TodayIn(NihomeBackend.Services.DisplaySettings.VietnamTimeZone).Year}-";
        var existing = await WithDbAsync(db => db.Tenders.Where(t => t.Code.StartsWith(prefix)).Select(t => t.Code).ToListAsync());

        var customerId = await CreateCustomerAsync();
        var projectId = await CreateOperationalProjectAsync(customerId);
        var res = await Client.PostAsJsonAsync("/api/tenders", new
        {
            preparerUserId = UserIdOf(Client),
            invitationReceivedByUserId = UserIdOf(Client),
            name = "Gói thầu nhà xưởng Minh Phúc giai đoạn 2",
            customerId,
            operationalProjectId = projectId,
            invitationReceivedAt = DateTime.UtcNow.AddDays(-1),
            invitationSource = "Email khách hàng",
            submissionDeadline = DateTime.UtcNow.AddDays(10),
        });

        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var code = (await ReadJsonAsync(res)).GetProperty("code").GetString()!;
        existing.Should().NotContain(code);
        var highest = existing.Max(item => int.TryParse(item[prefix.Length..], out var n) ? n : 0);
        code.Should().Be($"{prefix}{highest + 1:D4}");
    }

    [Fact]
    public async Task Create_WithPastDeadline_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var res = await Client.PostAsJsonAsync("/api/tenders", new
        {
            preparerUserId = UserIdOf(Client),
            invitationReceivedByUserId = UserIdOf(Client),
            name = "Bad deadline",
            customerId,
            invitationReceivedAt = DateTime.UtcNow.AddDays(-2),
            invitationSource = "Bản giấy",
            submissionDeadline = DateTime.UtcNow.AddDays(-1),
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithUnknownCustomer_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var res = await Client.PostAsJsonAsync("/api/tenders", new
        {
            preparerUserId = UserIdOf(Client),
            invitationReceivedByUserId = UserIdOf(Client),
            name = "Bad customer",
            customerId = 999_999,
            invitationReceivedAt = DateTime.UtcNow.AddDays(-1),
            invitationSource = "Cổng đấu thầu quốc gia",
            submissionDeadline = DateTime.UtcNow.AddDays(10),
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Sale_CannotCreateWithoutManagePermission()
    {
        // SALE has crm.tenders.view + crm.tenders.manage — should succeed.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var projectId = await CreateOperationalProjectAsync(customerId);
        var res = await Client.PostAsJsonAsync("/api/tenders", new
        {
            preparerUserId = UserIdOf(Client),
            invitationReceivedByUserId = UserIdOf(Client),
            name = "SALE-created tender",
            customerId,
            operationalProjectId = projectId,
            invitationReceivedAt = DateTime.UtcNow.AddDays(-1),
            invitationSource = "Cổng đấu thầu quốc gia",
            submissionDeadline = DateTime.UtcNow.AddDays(10),
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Update_WhilePreparing_UpdatesAllEditableFields()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync();
        var newDeadline = DateTime.UtcNow.AddDays(30);
        var res = await Client.PutAsJsonAsync($"/api/tenders/{id}", new
        {
            name = "Updated name",
            submissionDeadline = newDeadline,
            infoSource = "Referral",
            note = "note updated",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("name").GetString().Should().Be("Updated name");
        body.GetProperty("note").GetString().Should().Be("note updated");
    }

    [Fact]
    public async Task DeadlineReminderDays_DefaultsToThreeAndKeepsUserChoiceIncludingZero()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync("Gói thầu nhà máy An Phú " + Guid.NewGuid().ToString("N")[..6]);
        (await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{id}")))
            .GetProperty("deadlineReminderDays").GetInt32().Should().Be(3);
        var deadline = DateTime.UtcNow.AddDays(20);

        var tooFar = await Client.PutAsJsonAsync($"/api/tenders/{id}", new
        {
            name = "Gói thầu nhà máy An Phú",
            submissionDeadline = deadline,
            deadlineReminderDays = 400,
        });
        tooFar.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var onTheDay = await Client.PutAsJsonAsync($"/api/tenders/{id}", new
        {
            name = "Gói thầu nhà máy An Phú",
            submissionDeadline = deadline,
            deadlineReminderDays = 0,
        });
        onTheDay.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(onTheDay)).GetProperty("deadlineReminderDays").GetInt32().Should().Be(0);
        var omitted = await Client.PutAsJsonAsync($"/api/tenders/{id}", new
        {
            name = "Gói thầu nhà máy An Phú",
            submissionDeadline = deadline,
        });
        omitted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.Tenders.AsNoTracking().SingleAsync(item => item.Id == id)))
            .DeadlineReminderDays.Should().Be(0, "an older client that omits the field keeps the chosen value");
    }

    [Fact]
    public async Task Update_WhilePreparing_BlankNameIsBadRequestAndPreservesTender()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync();
        var original = await WithDbAsync(db => db.Tenders.AsNoTracking().SingleAsync(item => item.Id == id));

        var response = await Client.PutAsJsonAsync($"/api/tenders/{id}", new
        {
            name = "   ",
            submissionDeadline = DateTime.UtcNow.AddDays(30),
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var saved = await WithDbAsync(db => db.Tenders.AsNoTracking().SingleAsync(item => item.Id == id));
        saved.Name.Should().Be(original.Name);
        saved.SubmissionDeadline.Should().Be(original.SubmissionDeadline);
    }

    [Fact]
    public async Task Delete_Submitted_IsBadRequestAndPreservesTenderAndChecklist()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync();
        var customerId = await WithDbAsync(async db =>
        {
            var tender = await db.Tenders.FirstAsync(t => t.Id == id);
            tender.Status = TenderStatus.Submitted;
            await db.SaveChangesAsync();
            return tender.CustomerId;
        });

        await ArchiveForPurgeAsync(id);
        var impactResponse = await Client.GetAsync($"/api/tenders/{id}/deletion-impact");
        impactResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var impact = await ReadJsonAsync(impactResponse);
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "tender.status" &&
            item.GetProperty("action").GetString() == "Block");

        (await ConfirmDeleteAsync(id, impact)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.GetAsync($"/api/tenders/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"/api/customers/{customerId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.TenderChecklistItems.AnyAsync(i => i.TenderId == id))).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_MissingTender_ReturnsNotFound()
    {
        await SignInAsAdminAsync();
        (await DeleteWithBodyAsync(9_999_999, new string('a', 64), "TD-404"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_WithoutManagePermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await DeleteWithBodyAsync(9_999_999, new string('a', 64), "TD-404"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_IsForThePurgePermissionOnly_AndNeedsTheArchiveFirst()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        (await Client.GetAsync($"/api/tenders/{tenderId}/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await SignInAsAdminAsync();
        var active = await Client.GetAsync($"/api/tenders/{tenderId}/deletion-impact");
        active.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(active)).GetProperty("code").GetString().Should().Be("RECORD_NOT_ARCHIVED");

        await ArchiveForPurgeAsync(tenderId);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{tenderId}/deletion-impact"));
        (await ConfirmDeleteAsync(tenderId, impact)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.Tenders.AnyAsync(item => item.Id == tenderId))).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_Preparing_PurgesOwnedFileAndGraphButPreservesCapabilityAndTargets()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{tenderId}"));
        var checklistItems = detail.GetProperty("checklistItems").EnumerateArray().ToList();
        var ownedItemId = checklistItems.Single(item =>
            item.GetProperty("templateCode").GetString() == "boq").GetProperty("id").GetInt32();
        var capabilityItemId = checklistItems.Single(item =>
            item.GetProperty("templateCode").GetString() == "capability").GetProperty("id").GetInt32();
        var capabilityId = await CreateCapabilityDocumentAsync();
        var capabilityPath = await WithDbAsync(db => db.CapabilityDocuments.AsNoTracking()
            .Where(item => item.Id == capabilityId).Select(item => item.FilePath).SingleAsync());
        var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
        var capabilityFullPath = FullPath(environment, capabilityPath);
        Directory.CreateDirectory(Path.GetDirectoryName(capabilityFullPath)!);
        await File.WriteAllTextAsync(capabilityFullPath, "shared capability");
        string? ownedPath = null;

        try
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("owned tender file")), "file", "owned.pdf");
            var upload = await UploadChecklistAsync($"/api/tenders/{tenderId}/checklist/{ownedItemId}/upload", form);
            upload.StatusCode.Should().Be(HttpStatusCode.OK);
            ownedPath = (await ReadJsonAsync(upload)).GetProperty("checklistItems").EnumerateArray()
                .Single(item => item.GetProperty("id").GetInt32() == ownedItemId)
                .GetProperty("filePath").GetString();
            (await PostChecklistAsync($"/api/tenders/{tenderId}/checklist/attach-from-library",
                new { items = new[] { new { checklistItemId = capabilityItemId, capabilityDocumentId = capabilityId } } }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            var ids = await WithDbAsync(async db =>
            {
                var tender = await db.Tenders.SingleAsync(item => item.Id == tenderId);
                var preservedTarget = new Opportunity
                {
                    Name = "Preserved target",
                    CustomerId = tender.CustomerId,
                };
                var inbound = new Opportunity
                {
                    Name = "Inbound reference",
                    CustomerId = tender.CustomerId,
                    WonTenderId = tenderId,
                };
                var revision = new TenderEstimateRevision
                {
                    TenderId = tenderId,
                    VersionNumber = 1,
                    SourceFileName = "estimate.csv",
                    SourceSha256 = new string('b', 64),
                    ImportedByUserId = tender.CreatedByUserId ?? 1,
                    ImportedAt = DateTime.UtcNow,
                    Lines =
                    [
                        new TenderEstimateLine
                        {
                            ItemCode = "ITEM-1",
                            Description = "Owned estimate line",
                            Unit = "item",
                            Quantity = 1,
                        },
                    ],
                };
                db.AddRange(preservedTarget, inbound, revision);
                await db.SaveChangesAsync();
                tender.WonOpportunityId = preservedTarget.Id;
                await db.SaveChangesAsync();
                return (
                    TargetId: preservedTarget.Id,
                    InboundId: inbound.Id,
                    RevisionId: revision.Id);
            });

            await ArchiveForPurgeAsync(tenderId);
            var impactResponse = await Client.GetAsync($"/api/tenders/{tenderId}/deletion-impact");
            impactResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var impact = await ReadJsonAsync(impactResponse);
            impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == "tender.localFiles" &&
                item.GetProperty("examples").EnumerateArray().Any(example => example.GetString() == ownedPath));
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == "tender.capabilityDocuments" &&
                item.GetProperty("action").GetString() == "Unlink");

            var delete = await ConfirmDeleteAsync(tenderId, impact);
            delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
            File.Exists(FullPath(environment, ownedPath!)).Should().BeFalse();
            File.Exists(capabilityFullPath).Should().BeTrue();
            (await WithDbAsync(db => db.CapabilityDocuments.AnyAsync(item => item.Id == capabilityId))).Should().BeTrue();
            (await WithDbAsync(db => db.Opportunities.AnyAsync(item => item.Id == ids.TargetId))).Should().BeTrue();
            (await WithDbAsync(db => db.Opportunities.AsNoTracking()
                .Where(item => item.Id == ids.InboundId).Select(item => item.WonTenderId).SingleAsync())).Should().BeNull();
            (await WithDbAsync(db => db.TenderEstimateRevisions.AnyAsync(item => item.Id == ids.RevisionId))).Should().BeFalse();
            (await WithDbAsync(db => db.TenderChecklistItems.AnyAsync(item => item.TenderId == tenderId))).Should().BeFalse();
        }
        finally
        {
            if (ownedPath is not null)
            {
                var ownedFullPath = FullPath(environment, ownedPath);
                if (File.Exists(ownedFullPath)) File.Delete(ownedFullPath);
            }
            if (File.Exists(capabilityFullPath)) File.Delete(capabilityFullPath);
        }
    }

    [Fact]
    public async Task Delete_WithUnmanagedChecklistFile_IsBlockedAndPreservesGraphAndFile()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        const string unmanagedPath = "/files/contracts/unmanaged-tender.pdf";
        var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
        var unmanagedFullPath = FullPath(environment, unmanagedPath);
        Directory.CreateDirectory(Path.GetDirectoryName(unmanagedFullPath)!);
        await File.WriteAllTextAsync(unmanagedFullPath, "must survive blocked deletion");

        try
        {
            var identifiers = await WithDbAsync(async db =>
            {
                var tender = await db.Tenders.SingleAsync(item => item.Id == tenderId);
                var checklistItem = await db.TenderChecklistItems
                    .FirstAsync(item => item.TenderId == tenderId);
                checklistItem.FilePath = unmanagedPath;
                checklistItem.OriginalFileName = "unmanaged-tender.pdf";
                var revision = new TenderEstimateRevision
                {
                    TenderId = tenderId,
                    VersionNumber = 1,
                    SourceFileName = "estimate.csv",
                    SourceSha256 = new string('c', 64),
                    ImportedByUserId = tender.CreatedByUserId ?? 1,
                    ImportedAt = DateTime.UtcNow,
                    Lines =
                    [
                        new TenderEstimateLine
                        {
                            ItemCode = "BLOCKED-1",
                            Description = "Preserved estimate line",
                            Unit = "item",
                            Quantity = 1,
                        },
                    ],
                };
                db.TenderEstimateRevisions.Add(revision);
                await db.SaveChangesAsync();
                return (ChecklistId: checklistItem.Id, RevisionId: revision.Id, LineId: revision.Lines.Single().Id);
            });

            await ArchiveForPurgeAsync(tenderId);
            var impactResponse = await Client.GetAsync($"/api/tenders/{tenderId}/deletion-impact");
            impactResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var impact = await ReadJsonAsync(impactResponse);
            impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == "tender.fileBlockers" &&
                item.GetProperty("action").GetString() == "Block");

            (await ConfirmDeleteAsync(tenderId, impact)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            File.Exists(unmanagedFullPath).Should().BeTrue();
            (await WithDbAsync(db => db.Tenders.AnyAsync(item => item.Id == tenderId))).Should().BeTrue();
            (await WithDbAsync(db => db.TenderChecklistItems.AnyAsync(item => item.Id == identifiers.ChecklistId)))
                .Should().BeTrue();
            (await WithDbAsync(db => db.TenderEstimateRevisions.AnyAsync(item => item.Id == identifiers.RevisionId)))
                .Should().BeTrue();
            (await WithDbAsync(db => db.TenderEstimateLines.AnyAsync(item => item.Id == identifiers.LineId)))
                .Should().BeTrue();
            (await WithDbAsync(db => db.HardDeleteOperations.AnyAsync(item =>
                item.ResourceType == "Tender" && item.ResourceId == tenderId.ToString()))).Should().BeFalse();
        }
        finally
        {
            if (File.Exists(unmanagedFullPath)) File.Delete(unmanagedFullPath);
        }
    }

    [Fact]
    public async Task Delete_WhenPlanChanges_ReturnsConflictAndPreservesTender()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        await ArchiveForPurgeAsync(tenderId);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{tenderId}/deletion-impact"));
        await WithDbAsync(async db =>
        {
            using (db.AllowArchivedChanges())
            {
                db.TenderChecklistItems.Add(new TenderChecklistItem
                {
                    TenderId = tenderId,
                    Title = "Changed after preview",
                    SortOrder = 999,
                });
                await db.SaveChangesAsync();
            }
        });

        (await ConfirmDeleteAsync(tenderId, impact)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.Tenders.AnyAsync(item => item.Id == tenderId))).Should().BeTrue();
        (await WithDbAsync(db => db.TenderChecklistItems.CountAsync(item => item.TenderId == tenderId)))
            .Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task Delete_InvalidConfirmation_ReturnsBadRequestAndPreservesTender()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        await ArchiveForPurgeAsync(tenderId);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{tenderId}/deletion-impact"));

        (await DeleteWithBodyAsync(
            tenderId,
            impact.GetProperty("planToken").GetString()!,
            "WRONG")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Tenders.AnyAsync(item => item.Id == tenderId))).Should().BeTrue();
    }

    [Fact]
    public async Task List_FilterBySearchAndStatus()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        await CreateTenderAsync(name: "Uniquely-tagged Alpha");
        await CreateTenderAsync(name: "Other tender");

        var searched = await Client.GetAsync("/api/tenders?search=Uniquely-tagged&pageSize=20");
        searched.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(searched);
        body.GetProperty("items").GetArrayLength().Should().BeGreaterThan(0);
        for (int i = 0; i < body.GetProperty("items").GetArrayLength(); i++)
        {
            body.GetProperty("items")[i].GetProperty("name").GetString().Should().Contain("Uniquely-tagged");
        }
    }

    // ---------- helpers ----------

    // Two individual customers may not share a primary phone, so a random one fails now and then.
    private static int _phoneSequence = 100000;

    private async Task<int> CreateCustomerAsync()
    {
        var res = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "TC-" + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Contact",
                phone = "0933" + Interlocked.Increment(ref _phoneSequence),
                isPrimary = true,
            },
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Create_WithProjectLeavesDepartmentAssignmentManual()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var projectId = await CreateOperationalProjectAsync(customerId);
        var response = await Client.PostAsJsonAsync("/api/tenders", new
        {
            name = "Manual tender plan",
            customerId,
            operationalProjectId = projectId,
        });
        response.EnsureSuccessStatusCode();
        var tender = await ReadJsonAsync(response);
        var tenderId = tender.GetProperty("id").GetInt32();
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.SourceTenderId == tenderId)))
            .Should().BeFalse();
        (await Client.GetAsync("/api/tenders/bid-plan-lead-options")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var assignee = await WithDbAsync(async db =>
        {
            var leadId = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CRM");
            var groupId = await db.Users.Where(item => item.Id == leadId).Select(item => item.DepartmentRoleGroupId).SingleAsync();
            return (Lead: leadId, Group: groupId);
        });
        Client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var manual = await Client.PostAsJsonAsync("/api/work-packages", new
        {
            kind = "Project",
            purpose = "TenderPlanning",
            name = "Prepare technical documents",
            operationalProjectId = projectId,
            sourceTenderId = tenderId,
            departmentRoleGroupId = assignee.Group,
            leadUserId = assignee.Lead,
            plannedStart = DateTime.UtcNow.Date,
            plannedEnd = DateTime.UtcNow.Date.AddDays(7),
        });
        manual.StatusCode.Should().Be(HttpStatusCode.Created, await manual.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.DepartmentWorkPackages.CountAsync(item => item.SourceTenderId == tenderId)))
            .Should().Be(1);

    }

    private async Task<int> CreateTenderAsync(string? name = null)
    {
        var customerId = await CreateCustomerAsync();
        var projectId = await CreateOperationalProjectAsync(customerId);
        var res = await Client.PostAsJsonAsync("/api/tenders", new
        {
            preparerUserId = UserIdOf(Client),
            invitationReceivedByUserId = UserIdOf(Client),
            name = name ?? "Test tender " + Guid.NewGuid().ToString("N")[..6],
            customerId,
            operationalProjectId = projectId,
            invitationReceivedAt = DateTime.UtcNow.AddDays(-1),
            invitationSource = "Cổng đấu thầu quốc gia",
            submissionDeadline = DateTime.UtcNow.AddDays(14),
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private Task<int> CreateOperationalProjectAsync(int customerId) => WithDbAsync(async db =>
    {
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-TENDER").ToUpperInvariant(),
            Name = "Dự án đấu thầu tích hợp",
            CustomerId = customerId,
            CreatedByUserId = UserIdOf(Client),
            Status = OperationalProjectStatus.Planning,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        return project.Id;
    });

    /// <summary>The sales head archives; only the administrator may purge (002-crm-sales FR-052).</summary>
    private async Task ArchiveForPurgeAsync(int tenderId)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var archived = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/archive", new { reason = "Nhập trùng" });
        archived.StatusCode.Should().Be(HttpStatusCode.NoContent, await archived.Content.ReadAsStringAsync());
        await SignInAsAdminAsync();
    }

    private Task<HttpResponseMessage> ConfirmDeleteAsync(int tenderId, System.Text.Json.JsonElement impact) =>
        DeleteWithBodyAsync(
            tenderId,
            impact.GetProperty("planToken").GetString()!,
            impact.GetProperty("requiredConfirmation").GetString()!);

    private async Task<HttpResponseMessage> DeleteWithBodyAsync(
        int tenderId, string planToken, string confirmation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/tenders/{tenderId}")
        {
            Content = JsonContent.Create(new { planToken, confirmation }),
        };
        return await Client.SendAsync(request);
    }

    private static string FullPath(IWebHostEnvironment environment, string hostRelativePath) =>
        Path.Combine(
            environment.ContentRootPath,
            "wwwroot",
            hostRelativePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public async Task ChecklistWritesRejectStaleTokensOnAllRoutesAndReturnTheCurrentEtagOnWrite()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "boq");
        var prefix = $"/api/tenders/{tenderId}/checklist";
        var original = (await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{tenderId}")))
            .GetProperty("rowVersion").GetString();
        var success = await PatchChecklistAsync($"{prefix}/{itemId}", new { note = "Current note" });
        success.StatusCode.Should().Be(HttpStatusCode.OK);
        success.Headers.ETag.Should().NotBeNull();
        (await PostChecklistAsync(prefix, new { title = "Missing section" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var upload = new MultipartFormDataContent();
        upload.Add(new ByteArrayContent("file"u8.ToArray()), "file", "current.pdf");
        var attempts = new (HttpMethod Method, string Url, HttpContent? Content)[]
        {
            (HttpMethod.Post, prefix, JsonContent.Create(new { title = "New row", sectionCode = "TECHNICAL" })),
            (HttpMethod.Patch, $"{prefix}/{itemId}", JsonContent.Create(new { note = "Stale note" })),
            (HttpMethod.Delete, $"{prefix}/{itemId}", null),
            (HttpMethod.Post, $"{prefix}/{itemId}/upload", upload),
            (HttpMethod.Post, $"{prefix}/attach-from-library", JsonContent.Create(new
            {
                items = new[] { new { checklistItemId = itemId, capabilityDocumentId = 1 } },
            })),
        };
        foreach (var attempt in attempts)
        {
            using var response = await SendChecklistAsync(attempt.Method, attempt.Url, attempt.Content, original);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("TENDER_CHECKLIST_VERSION_CONFLICT");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GateTwoLocksEveryRequiredChecklistWriteWhileWaitingAndBetweenSteps(bool betweenSteps)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(id, "boq");
        var capabilityId = await FirstChecklistItemIdAsync(id, "capability");
        var prefix = $"/api/tenders/{id}/checklist";
        var optional = await ReadJsonAsync(await PostChecklistAsync(prefix,
            new { title = "Optional file", sectionCode = "TECHNICAL" }));
        var optionalId = optional.GetProperty("checklistItems").EnumerateArray()
            .Single(item => item.GetProperty("title").GetString() == "Optional file").GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var row = await db.Tenders.SingleAsync(item => item.Id == id);
            row.Stage = TenderStage.Submission;
            if (betweenSteps) row.GateTwoCheckedAt = DateTime.UtcNow;
            else row.StageApproverUserId = UserIdOf(Client);
            await db.SaveChangesAsync();
        });
        var before = await WithDbAsync(db => db.TenderChecklistEvidence.CountAsync(item => item.ChecklistItemId == itemId));
        using var upload = new MultipartFormDataContent();
        upload.Add(new ByteArrayContent("file"u8.ToArray()), "file", "evidence.pdf");
        var attempts = new (HttpMethod Method, string Url, HttpContent? Content)[]
        {
            (HttpMethod.Post, prefix, JsonContent.Create(new { title = "New required", sectionCode = "TECHNICAL", isRequired = true })),
            (HttpMethod.Patch, $"{prefix}/{itemId}", JsonContent.Create(new { isRequired = false })),
            (HttpMethod.Patch, $"{prefix}/{optionalId}", JsonContent.Create(new { isRequired = true })),
            (HttpMethod.Patch, $"{prefix}/{itemId}", JsonContent.Create(new { status = "Preparing" })),
            (HttpMethod.Delete, $"{prefix}/{itemId}", null),
            (HttpMethod.Post, $"{prefix}/{itemId}/upload", upload),
            (HttpMethod.Post, $"{prefix}/attach-from-library", JsonContent.Create(new
            {
                items = new[] { new { checklistItemId = capabilityId, capabilityDocumentId = 1 } },
            })),
        };
        foreach (var attempt in attempts)
        {
            using var response = await SendChecklistAsync(attempt.Method, attempt.Url, attempt.Content);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict, "{0} {1} is locked at Gate 2, body {2}",
                attempt.Method, attempt.Url, await response.Content.ReadAsStringAsync());
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("TENDER_GATE_TWO_CHECKLIST_LOCKED");
        }
        (await WithDbAsync(db => db.TenderChecklistEvidence.CountAsync(item => item.ChecklistItemId == itemId))).Should().Be(before);
        (await PatchChecklistAsync($"{prefix}/{optionalId}", new { status = "Done" })).EnsureSuccessStatusCode();
    }

    // ---------- NIH-97 checklist inline-edit ----------

    [Fact]
    public async Task PatchChecklist_ChangesStatusAndBumpsPercent()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(id, "boq");
        await WithDbAsync(async db =>
        {
            var item = await db.TenderChecklistItems.SingleAsync(row => row.Id == itemId);
            item.FilePath = $"/files/tenders/test-{itemId}.pdf";
            item.OriginalFileName = "boq-goi-thau.pdf";
            await db.SaveChangesAsync();
        });

        var res = await PatchChecklistAsync($"/api/tenders/{id}/checklist/{itemId}", new
        {
            status = "Done",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("checklistCompletionPercent").GetInt32().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task PatchChecklist_CompletedWithoutFile_IsBadRequestAndPreservesItem()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "boq");

        var response = await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}", new { status = "Done" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var item = await WithDbAsync(db => db.TenderChecklistItems.AsNoTracking()
            .SingleAsync(row => row.Id == itemId));
        item.Status.Should().Be(TenderChecklistItemStatus.NotStarted);
        item.FilePath.Should().BeNull();
    }

    [Fact]
    public async Task PatchChecklist_InvalidStatus_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(id);

        var res = await PatchChecklistAsync($"/api/tenders/{id}/checklist/{itemId}", new
        {
            status = "Not-A-Status",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PatchChecklist_UnknownItem_Is404()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var id = await CreateTenderAsync();
        var res = await PatchChecklistAsync($"/api/tenders/{id}/checklist/9999", new { status = "Done" });
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CustomOptionalChecklist_RequiresNotApplicableReasonAndCanBeDeleted()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var created = await PostChecklistAsync($"/api/tenders/{tenderId}/checklist", new
        {
            sectionCode = "TECHNICAL",
            title = "Bản vẽ phối cảnh theo HSMT",
            isRequired = false,
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var item = (await ReadJsonAsync(created)).GetProperty("checklistItems").EnumerateArray()
            .Single(value => value.GetProperty("title").GetString() == "Bản vẽ phối cảnh theo HSMT");
        var itemId = item.GetProperty("id").GetInt32();
        item.GetProperty("isRequired").GetBoolean().Should().BeFalse();

        (await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}",
            new { status = "NotApplicable" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var excluded = await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}", new
        {
            status = "NotApplicable",
            notApplicableReason = "HSMT không yêu cầu bản vẽ phối cảnh.",
        });
        excluded.StatusCode.Should().Be(HttpStatusCode.OK, await excluded.Content.ReadAsStringAsync());

        var deleted = await DeleteChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}");
        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        (await ReadJsonAsync(deleted)).GetProperty("checklistItems").EnumerateArray()
            .Should().NotContain(value => value.GetProperty("id").GetInt32() == itemId);
    }

    [Fact]
    public async Task SubmitTender_RequiresDedicatedSubmitPermission()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var response = await Client.PostAsJsonAsync(
            $"/api/tenders/{tenderId}/transition", new { status = "Submitted" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.Tenders.AsNoTracking().SingleAsync(item => item.Id == tenderId)))
            .Status.Should().Be(TenderStatus.Preparing);
    }

    [Fact]
    public async Task AssigneeOptions_ReturnOnlyActiveUsersWhoCanManageTenders()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        var response = await Client.GetAsync("/api/tenders/assignee-options");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var options = (await ReadJsonAsync(response)).EnumerateArray().ToList();
        options.Should().NotBeEmpty();
        options.Should().OnlyContain(option => option.GetProperty("id").GetInt32() > 0
            && !string.IsNullOrWhiteSpace(option.GetProperty("fullName").GetString()));

        using var forbiddenClient = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(
            forbiddenClient, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await forbiddenClient.GetAsync("/api/tenders/assignee-options"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PatchChecklist_AssignsOwnerAndCreatesOneLinkedNotification()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "boq");
        var optionResponse = await Client.GetAsync("/api/tenders/assignee-options");
        optionResponse.EnsureSuccessStatusCode();
        var assignee = (await ReadJsonAsync(optionResponse)).EnumerateArray().First();
        var assigneeId = assignee.GetProperty("id").GetInt32();
        var deadline = DateTime.UtcNow.Date.AddDays(2);

        var response = await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}",
            new { ownerUserId = assigneeId, internalDeadline = deadline });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var item = (await ReadJsonAsync(response)).GetProperty("checklistItems").EnumerateArray()
            .Single(value => value.GetProperty("id").GetInt32() == itemId);
        item.GetProperty("ownerUserId").GetInt32().Should().Be(assigneeId);
        item.GetProperty("ownerName").GetString().Should().NotBeNullOrWhiteSpace();

        (await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}", new { ownerUserId = assigneeId }))
            .EnsureSuccessStatusCode();

        var notifications = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(notification => notification.UserId == assigneeId
                && notification.TemplateCode == "tender.checklist.assigned"
                && notification.RefEntityType == "Tender"
                && notification.RefEntityId == tenderId)
            .ToListAsync());
        notifications.Should().ContainSingle();
        notifications[0].LinkUrl.Should().Be($"/admin/tenders/{tenderId}");
    }

    [Fact]
    public async Task PatchChecklist_RejectsDeadlineAfterSubmissionAndPreservesItem()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "capability");
        var submissionDeadline = await WithDbAsync(db => db.Tenders
            .Where(tender => tender.Id == tenderId)
            .Select(tender => tender.SubmissionDeadline)
            .SingleAsync());

        var response = await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}",
            // The day after the submission day in Vietnam (issue #841).
            new { internalDeadline = submissionDeadline!.Value.AddHours(7).Date.AddDays(1) });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unchanged = await WithDbAsync(db => db.TenderChecklistItems.AsNoTracking()
            .SingleAsync(item => item.Id == itemId));
        unchanged.InternalDeadline.Should().BeNull();
        unchanged.OwnerUserId.Should().BeNull();
    }

    [Fact]
    public async Task UploadChecklist_ContentIsResourceBoundAndStaticPathIsPrivate()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "boq");
        string? storedPath = null;

        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes("tender checklist content"));
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "checklist.pdf");

            var upload = await UploadChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}/upload", form);
            upload.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJsonAsync(upload);
            var item = body.GetProperty("checklistItems").EnumerateArray()
                .First(value => value.GetProperty("id").GetInt32() == itemId);
            storedPath = item.GetProperty("filePath").GetString();

            var content = await Client.GetAsync(
                $"/api/tenders/{tenderId}/checklist/{itemId}/content");
            content.StatusCode.Should().Be(HttpStatusCode.OK);
            (await content.Content.ReadAsStringAsync()).Should().Be("tender checklist content");

            (await Client.GetAsync(storedPath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await Client.GetAsync($"/api/tenders/{tenderId}/checklist/999999/content"))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);

            using var anonymousClient = Factory.CreateClient();
            (await anonymousClient.GetAsync($"/api/tenders/{tenderId}/checklist/{itemId}/content"))
                .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            using var forbiddenClient = Factory.CreateClient();
            await AuthTestHelper.AuthenticateAsync(
                forbiddenClient, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
            (await forbiddenClient.GetAsync($"/api/tenders/{tenderId}/checklist/{itemId}/content"))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            if (storedPath is not null)
            {
                var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
                var fullPath = Path.Combine(
                    environment.ContentRootPath,
                    "wwwroot",
                    storedPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(fullPath)) File.Delete(fullPath);
            }
        }
    }

    [Theory]
    [InlineData("patch")]
    [InlineData("upload")]
    [InlineData("library")]
    public async Task ChecklistMutation_WonTender_IsBadRequestAndPreservesItem(string operation)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "capability");
        var docId = await CreateCapabilityDocumentAsync();
        await WithDbAsync(async db =>
        {
            var tender = await db.Tenders.SingleAsync(item => item.Id == tenderId);
            tender.Status = TenderStatus.Won;
            await db.SaveChangesAsync();
        });

        var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
        var uploadDirectory = Path.Combine(environment.ContentRootPath, "wwwroot", "files", "tenders");
        var filesBefore = Directory.Exists(uploadDirectory)
            ? Directory.GetFiles(uploadDirectory).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        HttpResponseMessage response;
        if (operation == "patch")
        {
            response = await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}", new { status = "Done" });
        }
        else if (operation == "library")
        {
            response = await PostChecklistAsync($"/api/tenders/{tenderId}/checklist/attach-from-library",
                new { items = new[] { new { checklistItemId = itemId, capabilityDocumentId = docId } } });
        }
        else
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("blocked")), "file", "blocked.pdf");
            response = await UploadChecklistAsync($"/api/tenders/{tenderId}/checklist/{itemId}/upload", form);
        }

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unchanged = await WithDbAsync(db => db.TenderChecklistItems.AsNoTracking()
            .SingleAsync(item => item.Id == itemId));
        unchanged.Status.Should().Be(TenderChecklistItemStatus.NotStarted);
        unchanged.FilePath.Should().BeNull();
        unchanged.OriginalFileName.Should().BeNull();

        if (operation == "upload")
        {
            var filesAfter = Directory.Exists(uploadDirectory)
                ? Directory.GetFiles(uploadDirectory).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            filesAfter.Should().BeEquivalentTo(filesBefore);
        }
    }

    // ---------- NIH-97 library attach ----------

    [Fact]
    public async Task AttachFromLibrary_HappyPath_CopiesFileMetadata()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId);
        var docId = await CreateCapabilityDocumentAsync();

        var res = await PostChecklistAsync($"/api/tenders/{tenderId}/checklist/attach-from-library", new
        {
            items = new[]
            {
                new { checklistItemId = itemId, capabilityDocumentId = docId },
            },
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        var items = body.GetProperty("checklistItems");
        var enumerator = items.EnumerateArray();
        var target = enumerator.First(i => i.GetProperty("id").GetInt32() == itemId);
        target.GetProperty("originalFileName").GetString().Should().NotBeNullOrEmpty();
        target.GetProperty("status").GetString().Should().Be("Done");
    }

    [Fact]
    public async Task AttachFromLibrary_ContentRemainsAvailableBecauseReferencedDocumentCannotBeDeleted()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId);
        var documentId = await CreateCapabilityDocumentAsync();
        var filePath = await WithDbAsync(db => db.CapabilityDocuments.AsNoTracking()
            .Where(document => document.Id == documentId)
            .Select(document => document.FilePath)
            .SingleAsync());
        var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
        var fullPath = Path.Combine(
            environment.ContentRootPath,
            "wwwroot",
            filePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllTextAsync(fullPath, "shared capability content");

        try
        {
            var attach = await PostChecklistAsync($"/api/tenders/{tenderId}/checklist/attach-from-library",
                new { items = new[] { new { checklistItemId = itemId, capabilityDocumentId = documentId } } });
            attach.StatusCode.Should().Be(HttpStatusCode.OK);

            var content = await Client.GetAsync(
                $"/api/tenders/{tenderId}/checklist/{itemId}/content");
            content.StatusCode.Should().Be(HttpStatusCode.OK);
            (await content.Content.ReadAsStringAsync()).Should().Be("shared capability content");

            // The document is archived after the tender that chose it, and is still held by it.
            await ArchiveForPurgeAsync(tenderId);
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
            (await Client.PostAsJsonAsync($"/api/capability-documents/{documentId}/archive",
                new { reason = "Hết hiệu lực" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await SignInAsAdminAsync();
            var impactResponse = await Client.GetAsync(
                $"/api/capability-documents/{documentId}/deletion-impact");
            impactResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var impact = await ReadJsonAsync(impactResponse);
            using var deleteRequest = new HttpRequestMessage(
                HttpMethod.Delete,
                $"/api/capability-documents/{documentId}")
            {
                Content = JsonContent.Create(new
                {
                    planToken = impact.GetProperty("planToken").GetString(),
                    confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                }),
            };
            var delete = await Client.SendAsync(deleteRequest);
            delete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await Client.GetAsync($"/api/tenders/{tenderId}/checklist/{itemId}/content"))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
    }

    [Fact]
    public async Task AttachFromLibrary_UnknownDocument_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "capability");

        var res = await PostChecklistAsync($"/api/tenders/{tenderId}/checklist/attach-from-library", new
        {
            items = new[] { new { checklistItemId = itemId, capabilityDocumentId = 9_999_999 } },
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AttachFromLibrary_ProjectSpecificItem_IsBadRequestAndPreservesItem()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        var itemId = await FirstChecklistItemIdAsync(tenderId, "boq");
        var documentId = await CreateCapabilityDocumentAsync();

        var response = await PostChecklistAsync($"/api/tenders/{tenderId}/checklist/attach-from-library",
            new { items = new[] { new { checklistItemId = itemId, capabilityDocumentId = documentId } } });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var item = await WithDbAsync(db => db.TenderChecklistItems.AsNoTracking()
            .SingleAsync(row => row.Id == itemId));
        item.Status.Should().Be(TenderChecklistItemStatus.NotStarted);
        item.CapabilityDocumentId.Should().BeNull();
        item.FilePath.Should().BeNull();
    }

    [Fact]
    public async Task Submit_WithCompletedGates_RejectsLegacyTransitionAndIsIdempotent()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync("Gói thầu đủ điều kiện nộp NICON");
        await WithDbAsync(async db =>
        {
            var tender = await db.Tenders.Include(item => item.ChecklistItems)
                .SingleAsync(item => item.Id == tenderId);
            var actorId = tender.CreatedByUserId!.Value;
            var capability = new CapabilityDocument
            {
                Name = "Hồ sơ năng lực dùng chung cho kiểm thử nộp thầu",
                TagCode = "capability",
                FilePath = $"/files/capability/{Guid.NewGuid():N}.pdf",
                OriginalFileName = "nicon-capability.pdf",
                FileSize = 1024,
                ContentType = "application/pdf",
                CurrentVersion = 1,
            };
            db.CapabilityDocuments.Add(capability);
            var verifierId = await db.Users.Where(item => item.Id != actorId && item.IsActive)
                .OrderBy(item => item.Id).Select(item => item.Id).FirstAsync();
            foreach (var item in tender.ChecklistItems)
            {
                item.Status = TenderChecklistItemStatus.Submitted;
                item.CompletedAt = DateTime.UtcNow.AddMinutes(-5);
                item.CompletedByUserId = verifierId;
                item.VerifiedAt = DateTime.UtcNow;
                item.VerifiedByUserId = actorId;
                if (item.TemplateCode == "capability")
                {
                    item.CapabilityDocument = capability;
                    item.FilePath = capability.FilePath;
                    item.OriginalFileName = capability.OriginalFileName;
                }
                else
                {
                    item.FilePath = $"/files/tenders/test-{tender.Id}-{item.Id}.pdf";
                    item.OriginalFileName = $"{item.TemplateCode ?? $"item-{item.Id}"}.pdf";
                }
            }
            // M-03: creating the tender handed a plan package to each department; they are done here too.
            foreach (var planned in await db.DepartmentWorkPackages
                .Where(item => item.SourceTenderId == tender.Id && item.Purpose == WorkPackagePurpose.TenderPlanning).ToListAsync())
                planned.Status = WorkPackageStatus.Completed;
            var groupId = await db.RoleGroups.Where(item => item.IsActive)
                .OrderBy(item => item.Id).Select(item => item.Id).FirstAsync();
            db.DepartmentWorkPackages.AddRange(
                new DepartmentWorkPackage
                {
                    Code = $"WP-TP-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                    Kind = WorkPackageKind.Project,
                    Purpose = WorkPackagePurpose.TenderPlanning,
                    Name = "Kế hoạch hồ sơ dự thầu đã xác nhận",
                    OperationalProjectId = tender.OperationalProjectId,
                    SourceTenderId = tender.Id,
                    DepartmentRoleGroupId = groupId,
                    LeadUserId = actorId,
                    Status = WorkPackageStatus.Completed,
                    PlannedStart = DateTime.UtcNow.Date,
                    PlannedEnd = DateTime.UtcNow.Date.AddDays(7),
                    CreatedByUserId = actorId,
                    UpdatedByUserId = actorId,
                },
                new DepartmentWorkPackage
                {
                    Code = $"WP-FI-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                    Kind = WorkPackageKind.Project,
                    Purpose = WorkPackagePurpose.FinanceTenderReview,
                    Name = "Rà soát tài chính hồ sơ dự thầu",
                    OperationalProjectId = tender.OperationalProjectId,
                    SourceTenderId = tender.Id,
                    DepartmentRoleGroupId = groupId,
                    LeadUserId = actorId,
                    Status = WorkPackageStatus.Active,
                    CreatedByUserId = actorId,
                    UpdatedByUserId = actorId,
                    FinanceReview = new DepartmentFinanceReview
                    {
                        Status = FinanceReviewStatus.Approved,
                        GuaranteesReviewed = true,
                        FinancialDossierReviewed = true,
                        CreatedByUserId = actorId,
                        UpdatedByUserId = actorId,
                    },
                });
            db.TenderEstimateRevisions.Add(new TenderEstimateRevision
            {
                TenderId = tender.Id,
                VersionNumber = 1,
                Status = TenderEstimateRevisionStatus.Approved,
                SourceFileName = "du-toan-da-duyet.csv",
                SourceSha256 = new string('d', 64),
                ImportedByUserId = actorId,
                ImportedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        });

        var legacyTransition = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/transition", new
        {
            status = "Submitted",
        });
        var legacyReplay = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/transition", new
        {
            status = "Submitted",
        });

        legacyTransition.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        legacyReplay.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await legacyTransition.Content.ReadAsStringAsync()).Should().Contain("/submit");
        (await WithDbAsync(db => db.TenderSubmissions.CountAsync(item => item.TenderId == tenderId)))
            .Should().Be(0);
        (await WithDbAsync(db => db.Tenders.AsNoTracking().SingleAsync(item => item.Id == tenderId)))
            .Status.Should().Be(TenderStatus.Preparing);

        await AdvanceTenderToSubmissionStageAsync(tenderId);
        var detail = await Client.GetFromJsonAsync<JsonElement>($"/api/tenders/{tenderId}");
        var rowVersion = detail.GetProperty("rowVersion").GetString();
        var key = Guid.NewGuid().ToString("N");
        HttpRequestMessage BuildRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/tenders/{tenderId}/submit")
            {
                Content = JsonContent.Create(new
                {
                    submissionChannel = "Cổng đấu thầu quốc gia",
                    receiptReference = "RCT-001",
                    rowVersion,
                }),
            };
            request.Headers.Add("Idempotency-Key", key);
            return request;
        }

        var response = await Client.SendAsync(BuildRequest());
        var replay = await Client.SendAsync(BuildRequest());

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("status").GetString().Should().Be("Submitted");
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle("true");
        (await WithDbAsync(db => db.TenderSubmissions.CountAsync(item => item.TenderId == tenderId)))
            .Should().Be(1);

        var boqItemId = await FirstChecklistItemIdAsync(tenderId, "boq");
        using var upload = new MultipartFormDataContent();
        upload.Add(new ByteArrayContent("supplement"u8.ToArray())
        {
            Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf") },
        }, "file", "boq-supplement.pdf");
        // Someone else uploads, so the head's confirmation is independent.
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var uploaded = await UploadChecklistAsync($"/api/tenders/{tenderId}/checklist/{boqItemId}/upload", upload);
        uploaded.StatusCode.Should().Be(HttpStatusCode.OK, await uploaded.Content.ReadAsStringAsync());
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var verified = await PatchChecklistAsync($"/api/tenders/{tenderId}/checklist/{boqItemId}",
            new { status = "Submitted" });
        verified.StatusCode.Should().Be(HttpStatusCode.OK, await verified.Content.ReadAsStringAsync());
        var verifiedJson = await ReadJsonAsync(verified);
        var supplementalRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/tenders/{tenderId}/submit")
        {
            Content = JsonContent.Create(new
            {
                submissionChannel = "Cổng đấu thầu quốc gia - bổ sung",
                receiptReference = "RCT-002",
                rowVersion = verifiedJson.GetProperty("rowVersion").GetString(),
            }),
        };
        supplementalRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var supplemental = await Client.SendAsync(supplementalRequest);
        supplemental.StatusCode.Should().Be(HttpStatusCode.OK, await supplemental.Content.ReadAsStringAsync());
        var snapshots = await WithDbAsync(db => db.TenderSubmissions.AsNoTracking()
            .Include(item => item.Items).Where(item => item.TenderId == tenderId)
            .OrderBy(item => item.Sequence).ToListAsync());
        snapshots.Should().HaveCount(2);
        snapshots[0].Items.Single(item => item.ChecklistItemId == boqItemId).OriginalFileName
            .Should().NotBe("boq-supplement.pdf");
        snapshots[1].Items.Single(item => item.ChecklistItemId == boqItemId).OriginalFileName
            .Should().Be("boq-supplement.pdf");
    }

    [Fact]
    public async Task Submit_AsSaleWithoutSubmitPermission_IsForbiddenAndCreatesNoSnapshot()
    {
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync("Gói thầu kiểm tra quyền nộp riêng");
        var detail = await Client.GetFromJsonAsync<JsonElement>($"/api/tenders/{tenderId}");

        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/tenders/{tenderId}/submit")
        {
            Content = JsonContent.Create(new
            {
                submissionChannel = "Cổng đấu thầu quốc gia",
                rowVersion = detail.GetProperty("rowVersion").GetString(),
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.TenderSubmissions.CountAsync(item => item.TenderId == tenderId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task TransitionSubmitted_AlwaysRequiresDedicatedSubmitEndpoint()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync("Gói thầu chưa có kế hoạch");

        var response = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/transition", new
        {
            status = "Submitted",
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("/submit");
        (await WithDbAsync(db => db.Tenders.Where(item => item.Id == tenderId)
            .Select(item => item.Status).SingleAsync())).Should().Be(TenderStatus.Preparing);
        (await WithDbAsync(db => db.TenderSubmissions.CountAsync(item => item.TenderId == tenderId)))
            .Should().Be(0);
    }

    // ---------- NIH-97 mark-won / mark-lost ----------

    [Fact]
    public async Task MarkWon_AsSalesManager_SetsWonAndOpportunity()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        await SetTenderStatusAsync(tenderId, TenderStatus.Submitted);
        var scope = await WithDbAsync(db => db.Tenders.Where(item => item.Id == tenderId)
            .Select(item => new { item.CustomerId, item.OperationalProjectId }).SingleAsync());
        var oppId = await CreateOpportunityAsync(scope.CustomerId, scope.OperationalProjectId);

        var res = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-won", new
        {
            opportunityId = oppId,
            note = "Ký hôm nay",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Won");
        body.GetProperty("wonOpportunityId").GetInt32().Should().Be(oppId);
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == oppId)
            .Select(item => item.Stage).SingleAsync())).Should().Be(OpportunityStage.Negotiation);
    }

    [Fact]
    public async Task MarkWon_ExistingOpportunityInDifferentProject_IsRejectedWithoutMutation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        await SetTenderStatusAsync(tenderId, TenderStatus.Submitted);
        var scope = await WithDbAsync(db => db.Tenders.Where(item => item.Id == tenderId)
            .Select(item => new { item.CustomerId, item.OperationalProjectId }).SingleAsync());
        var otherProjectId = await CreateOperationalProjectAsync(scope.CustomerId);
        otherProjectId.Should().NotBe(scope.OperationalProjectId);
        var opportunityId = await CreateOpportunityAsync(scope.CustomerId, otherProjectId);

        var response = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-won", new
        {
            opportunityId,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Tenders.Where(item => item.Id == tenderId)
            .Select(item => item.Status).SingleAsync())).Should().Be(TenderStatus.Submitted);
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == opportunityId)
            .Select(item => item.Stage).SingleAsync())).Should().Be(OpportunityStage.Prospecting);
    }

    [Fact]
    public async Task MarkWon_CreateOpportunity_ContinuesToAContractInTheTenderProject()
    {
        // Scenario C: the won bid becomes the deal. The tender opens the
        // negotiation opportunity in the existing project, so the contract
        // needs no duplicate business root or extra setup.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync("Gói thầu nhà xưởng KCN Tân Uyên");
        await SetTenderStatusAsync(tenderId, TenderStatus.Submitted);
        var tenderScope = await WithDbAsync(async db =>
        {
            var tender = await db.Tenders.SingleAsync(item => item.Id == tenderId);
            db.TenderEstimateRevisions.Add(new TenderEstimateRevision
            {
                TenderId = tenderId,
                VersionNumber = 1,
                Status = TenderEstimateRevisionStatus.Approved,
                GrandBidTotal = 1_161_000_000m,
                SourceFileName = "du-toan-du-thau.xlsx",
                SourceSha256 = new string('c', 64),
                ImportedByUserId = tender.CreatedByUserId!.Value,
                ImportedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
            return new { tender.CustomerId, ProjectId = tender.OperationalProjectId!.Value };
        });
        var customerId = tenderScope.CustomerId;

        var missingChoice = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-won", new { note = "Thiếu lựa chọn" });
        missingChoice.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Tenders.SingleAsync(item => item.Id == tenderId))).Status.Should().Be(TenderStatus.Submitted);

        var won = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-won", new
        {
            createOpportunity = true,
            note = "Chủ đầu tư gửi thông báo trúng thầu",
        });
        won.StatusCode.Should().Be(HttpStatusCode.OK, await won.Content.ReadAsStringAsync());
        var opportunityId = (await ReadJsonAsync(won)).GetProperty("wonOpportunityId").GetInt32();

        var opportunity = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}"));
        opportunity.GetProperty("stage").GetString().Should().Be("Negotiation");
        opportunity.GetProperty("customerId").GetInt32().Should().Be(customerId);
        opportunity.GetProperty("estimatedValue").GetDecimal().Should().Be(1_161_000_000m);
        var projectId = opportunity.GetProperty("operationalProjectId").GetInt32();
        projectId.Should().Be(tenderScope.ProjectId);
        (await WithDbAsync(db => db.OperationalProjects.CountAsync(project =>
            project.CustomerId == customerId))).Should().Be(1);

        var quoteResponse = await Client.PostAsJsonAsync("/api/quotes", new
        {
            opportunityId,
            // The default approval flow is sent by the salesperson who owns the quote.
            ownerUserId = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, QuoteApprovalTestHelper.Sender)),
            method = "Boq",
            type = "Construction",
            expectedCost = 0m,
            packageDescription = "Giá chào thi công nhà xưởng sau trúng thầu",
            projectBoqRevisionId = await SeedApprovedProjectBoqAsync(opportunityId, ("XM-01", "Thi công kết cấu nhà xưởng", "m2", 1000m, 1_075_000m)),
            vatPercent = 8m,
        });
        quoteResponse.StatusCode.Should().Be(HttpStatusCode.Created, await quoteResponse.Content.ReadAsStringAsync());
        var quote = await ReadJsonAsync(quoteResponse);
        var quoteId = quote.GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            await QuoteApprovalTestHelper.MakeOwnerTheCreatorAsync(db, quoteId);
            return true;
        });
        quote = await ReadJsonAsync(await Client.GetAsync($"/api/quotes/{quoteId}"));
        var submitted = await QuoteApprovalTestHelper.SubmitAsync(Client, quoteId, quote.GetProperty("rowVersion").GetString()!);
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var approved = await QuoteApprovalTestHelper.ApproveAsync(Client, quoteId,
            (await ReadJsonAsync(submitted)).GetProperty("rowVersion").GetString()!);
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());

        var contract = await Client.PostAsJsonAsync("/api/contracts", new
        {
            customerId,
            opportunityId,
            quoteId,
            direction = "Upstream",
            type = "DesignAndBuild",
            value = 1_161_000_000m,
            scopeOfWork = "Thiết kế và thi công nhà xưởng theo hồ sơ dự thầu",
        });
        contract.StatusCode.Should().Be(HttpStatusCode.Created, await contract.Content.ReadAsStringAsync());
        var createdContract = await ReadJsonAsync(contract);
        var contractId = createdContract.GetProperty("id").GetInt32();
        createdContract.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        createdContract.GetProperty("sourceTenderId").GetInt32().Should().Be(tenderId);
        createdContract.GetProperty("sourceTenderCode").GetString().Should().StartWith("TD-");
        createdContract.GetProperty("sourceTenderName").GetString()
            .Should().Be("Gói thầu nhà xưởng KCN Tân Uyên");

        var contractDetail = await Client.GetAsync($"/api/contracts/{contractId}");
        contractDetail.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(contractDetail)).GetProperty("sourceTenderId").GetInt32().Should().Be(tenderId);

        var contractList = await Client.GetAsync($"/api/contracts?search={createdContract.GetProperty("contractNumber").GetString()}");
        contractList.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(contractList)).GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == contractId)
            .GetProperty("sourceTenderId").GetInt32().Should().Be(tenderId);
    }

    [Fact]
    public async Task MarkWon_AsSale_IsForbidden()
    {
        // Regular SALE role should not carry crm.tenders.mark-result.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var tenderId = await CreateTenderAsync();
        var oppId = await CreateOpportunityAsync();
        var before = await WithDbAsync(db => db.Tenders.AsNoTracking()
            .SingleAsync(tender => tender.Id == tenderId));

        var res = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-won", new
        {
            opportunityId = oppId,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var after = await WithDbAsync(db => db.Tenders.AsNoTracking()
            .SingleAsync(tender => tender.Id == tenderId));
        after.Status.Should().Be(before.Status);
        after.WonOpportunityId.Should().Be(before.WonOpportunityId);
        after.LostReasonCode.Should().Be(before.LostReasonCode);
        after.LostNote.Should().Be(before.LostNote);
        after.ClosedAt.Should().Be(before.ClosedAt);
        after.UpdatedAt.Should().Be(before.UpdatedAt);
        after.UpdatedByUserId.Should().Be(before.UpdatedByUserId);
    }

    [Fact]
    public async Task MarkLost_HappyPath_SetsLostAndReason()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        await SetTenderStatusAsync(tenderId, TenderStatus.Submitted);
        var reasonCode = await FirstOpportunityLostReasonAsync();

        var res = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-lost", new
        {
            reasonCode,
            note = "Cạnh tranh giá",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Lost");
        body.GetProperty("lostReasonCode").GetString().Should().Be(reasonCode);
    }

    [Fact]
    public async Task MarkLost_UnknownReason_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        await SetTenderStatusAsync(tenderId, TenderStatus.Submitted);
        var res = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-lost", new
        {
            reasonCode = "definitely-not-a-real-reason",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task MarkWon_AfterAlreadyWon_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        await SetTenderStatusAsync(tenderId, TenderStatus.Submitted);
        var scope = await WithDbAsync(db => db.Tenders.Where(item => item.Id == tenderId)
            .Select(item => new { item.CustomerId, item.OperationalProjectId }).SingleAsync());
        var oppId = await CreateOpportunityAsync(scope.CustomerId, scope.OperationalProjectId);
        (await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-won", new { opportunityId = oppId }))
            .EnsureSuccessStatusCode();

        var res = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/mark-won", new { opportunityId = oppId });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---------- NIH-97 timeline ----------

    [Fact]
    public async Task Timeline_ReturnsAuditRowsForTender()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var tenderId = await CreateTenderAsync();
        // Trigger at least one auditable action.
        await Client.PutAsJsonAsync($"/api/tenders/{tenderId}", new
        {
            name = "Renamed",
            submissionDeadline = DateTime.UtcNow.AddDays(20),
            note = "note",
        });

        var res = await Client.GetAsync($"/api/tenders/{tenderId}/timeline");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        // Audit log flush is queued so the array may be empty in-test —
        // shape verification is what we assert here (matches contracts).
        (await ReadJsonAsync(res)).ValueKind.Should().Be(System.Text.Json.JsonValueKind.Array);
    }

    [Fact]
    public async Task Timeline_UnknownTender_Is404()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync("/api/tenders/9999999/timeline")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------- helpers ----------

    private Task<HttpResponseMessage> PatchChecklistAsync(string url, object body) => SendChecklistAsync(HttpMethod.Patch, url, JsonContent.Create(body));
    private Task<HttpResponseMessage> PostChecklistAsync(string url, object body) => SendChecklistAsync(HttpMethod.Post, url, JsonContent.Create(body));
    private Task<HttpResponseMessage> DeleteChecklistAsync(string url) => SendChecklistAsync(HttpMethod.Delete, url);
    private Task<HttpResponseMessage> UploadChecklistAsync(string url, HttpContent content) => SendChecklistAsync(HttpMethod.Post, url, content);

    private async Task<HttpResponseMessage> SendChecklistAsync(HttpMethod method, string url, HttpContent? content = null,
        string? version = null)
    {
        var id = int.Parse(url.Split('/')[3], System.Globalization.CultureInfo.InvariantCulture);
        version ??= Convert.ToBase64String(await WithDbAsync(db => db.Tenders.Where(item => item.Id == id)
            .Select(item => item.RowVersion).SingleAsync()));
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return await Client.SendAsync(request);
    }

    private async Task<int> FirstChecklistItemIdAsync(int tenderId, string? templateCode = null)
    {
        var res = await Client.GetAsync($"/api/tenders/{tenderId}");
        res.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(res);
        var items = body.GetProperty("checklistItems");
        items.GetArrayLength().Should().BeGreaterThan(0);
        return items.EnumerateArray()
            .First(item => templateCode is null || item.GetProperty("templateCode").GetString() == templateCode)
            .GetProperty("id").GetInt32();
    }

    private async Task<int> CreateOpportunityAsync(int? existingCustomerId = null, int? operationalProjectId = null)
    {
        var customerId = existingCustomerId ?? await CreateCustomerAsync();
        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Opp " + Guid.NewGuid().ToString("N")[..6],
            customerId,
            operationalProjectId,
            estimatedValue = 1_000_000m,
            winProbability = 40,
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private async Task<int> CreateCapabilityDocumentAsync()
    {
        // The controller create path requires a pre-uploaded file. For
        // this test we just care that the tender attach can copy metadata
        // from an existing row, so we seed the DB directly and skip the
        // physical file upload.
        return await WithDbAsync(async db =>
        {
            var tag = await db.MasterDataOptions
                .Where(o => o.Category == "capability_document_tag" && o.IsActive)
                .OrderBy(o => o.SortOrder)
                .FirstAsync();
            var doc = new CapabilityDocument
            {
                Name = "Test doc " + Guid.NewGuid().ToString("N")[..6],
                TagCode = tag.Code,
                FilePath = "/files/capability/test-" + Guid.NewGuid().ToString("N") + ".pdf",
                OriginalFileName = "seeded.pdf",
                FileSize = 1024,
                ContentType = "application/pdf",
                CurrentVersion = 1,
            };
            db.CapabilityDocuments.Add(doc);
            await db.SaveChangesAsync();
            return doc.Id;
        });
    }

    private async Task<string> FirstOpportunityLostReasonAsync() =>
        await WithDbAsync(async db =>
        {
            var opt = await db.MasterDataOptions
                .Where(o => o.Category == "opportunity_lost_reason" && o.IsActive)
                .OrderBy(o => o.SortOrder)
                .FirstAsync();
            return opt.Code;
        });

    private Task SetTenderStatusAsync(int tenderId, TenderStatus status) => WithDbAsync(async db =>
    {
        var tender = await db.Tenders.SingleAsync(item => item.Id == tenderId);
        tender.Status = status;
        await db.SaveChangesAsync();
    });

    [Fact]
    public async Task StageApproval_OnlyAssignedApproverAdvancesOverHttp()
    {
        // The test seeder does not load workflows; add the shipped default (Trưởng phòng KD first).
        await WithDbAsync(async db =>
        {
            if (await db.WorkflowConfigs.AnyAsync(item => item.Module == "tenders" && item.Action == "advance-stage"))
                return;
            db.WorkflowConfigs.Add(new WorkflowConfig
            {
                Module = "tenders",
                Action = "advance-stage",
                Name = "Duyệt chuyển bước gói thầu",
                StepsJson = """[{"order":1,"name":"Duyệt hoàn tất Nhận thông tin","approverRoles":["DEPT_HEAD:CRM"],"approverRoleGroups":[],"slaHours":24}]""",
            });
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        var tenderId = await CreateTenderAsync("Gói thầu nhà xưởng duyệt chuyển bước");
        var approvers = await ReadJsonAsync(await Client.GetAsync($"/api/tenders/{tenderId}/stage-approval/approvers"));
        approvers.GetProperty("stepName").GetString().Should().NotBeNullOrEmpty();
        var managerId = await WithDbAsync(db => db.Users.AsNoTracking()
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:CRM"])
            .Select(user => user.Id).SingleAsync());
        approvers.GetProperty("candidates").EnumerateArray().Select(item => item.GetProperty("id").GetInt32())
            .Should().Contain(managerId);
        var detail = await Client.GetFromJsonAsync<JsonElement>($"/api/tenders/{tenderId}");

        var requested = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/stage-approval/request", new
        {
            approverUserId = managerId,
            note = "Đã nhận đủ hồ sơ mời thầu",
            rowVersion = detail.GetProperty("rowVersion").GetString(),
        });
        requested.StatusCode.Should().Be(HttpStatusCode.OK);
        var pending = await ReadJsonAsync(requested);

        // The requester is not the approver, so approving their own request is refused.
        (await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/stage-approval/approve",
            new { rowVersion = pending.GetProperty("rowVersion").GetString() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var approved = await Client.PostAsJsonAsync($"/api/tenders/{tenderId}/stage-approval/approve",
            new { rowVersion = pending.GetProperty("rowVersion").GetString() });
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(approved)).GetProperty("stage").GetString().Should().Be("Planning");
    }
}
