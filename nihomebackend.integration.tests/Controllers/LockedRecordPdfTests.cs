using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class LockedRecordPdfTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task ConfirmDiary_FilesOnePdfAndKeepsTheOriginalAfterReconfirmation()
    {
        var (projectId, diaryId, first) = await ConfirmDiaryAsync();
        // Drive is not connected here: the record locks all the same and the copy waits in the queue.
        first.SyncStatus.Should().Be(nameof(ProjectDocumentSyncStatus.Pending));
        var original = await DownloadAsync(projectId, first.Id);

        (await Client.PostAsync($"/api/site-diaries/{diaryId}/reopen", null)).EnsureSuccessStatusCode();
        await LoginAsync("SITE_COMMANDER");
        await SubmitAndConfirmAsync(projectId, diaryId, expectedCopies: 1);

        var copies = (await DocumentsAsync(projectId)).Where(row => row.SourceSlot == "locked-pdf").ToList();
        copies.Should().HaveCount(2);
        copies.Should().ContainSingle(row => row.Id == first.Id && row.OriginalFileName == first.OriginalFileName);
        var second = copies.Single(row => row.Id != first.Id);
        second.SourceRecordId.Should().Be(diaryId);
        second.OriginalFileName.Should().Be(first.OriginalFileName.Replace("_v1.pdf", "_v2.pdf"));
        (await DownloadAsync(projectId, first.Id)).Should().Equal(original);
        await DownloadAsync(projectId, second.Id);
    }

    [Fact]
    public async Task DiaryPdf_RefusesDocumentMutationsAndRequiresDiaryViewEvenWithProjectWideAccess()
    {
        var (projectId, diaryId, pdf) = await ConfirmDiaryAsync();
        var url = $"/api/operational-projects/{projectId}/documents/{pdf.Id}";
        var original = await DownloadAsync(projectId, pdf.Id);
        (await Client.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var replacement = new MultipartFormDataContent
        {
            { new ByteArrayContent("%PDF-1.4\nreplacement\n%%EOF"u8.ToArray()), "file", pdf.OriginalFileName },
        };
        (await Client.PutAsync(url, replacement)).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        (await DownloadAsync(projectId, pdf.Id)).Should().Equal(original);

        await LoginAsync("DEPT_HEAD:CRM");
        (await Client.GetAsync($"/api/site-diaries/{diaryId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var visible = await DocumentsAsync(projectId);
        visible.Should().Contain(row => row.OriginalFileName == "bb04.pdf");
        visible.Should().NotContain(row => row.Id == pdf.Id);
        (await Client.GetAsync($"{url}/content")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PurgeArchivedDiary_ListsItsPdfInTheImpactAndRemovesTheDocument()
    {
        var (projectId, diaryId, pdf) = await ConfirmDiaryAsync();
        var url = $"/api/site-diaries/{diaryId}";
        (await Client.PostAsJsonAsync($"{url}/archive", new { reason = "Duplicate site report" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // No business role has purge by default. Delegate only this permission to the project manager.
        var grant = await WithDbAsync(async db =>
        {
            var permission = new RolePermission
            {
                RoleId = await db.Roles.Where(role => role.Code == "PM").Select(role => role.Id).SingleAsync(),
                PermissionId = await db.Permissions.Where(p => p.Module == "construction.diary" && p.Action == "purge")
                    .Select(p => p.Id).SingleAsync(),
            };
            db.RolePermissions.Add(permission);
            await db.SaveChangesAsync();
            return permission;
        });
        try
        {
            await LoginAsync("PM");
            var impact = (await Client.GetFromJsonAsync<DeletionImpactResponse>($"{url}/deletion-impact"))!;
            impact.CanDelete.Should().BeTrue();
            var files = impact.Items.Single(item => item.Key == "construction.record.files");
            files.Action.Should().Be("Delete");
            files.Examples.Should().ContainSingle().Which.Should().Be(pdf.OriginalFileName);
            using var purge = new HttpRequestMessage(HttpMethod.Delete, url)
            {
                Content = JsonContent.Create(new { impact.PlanToken, confirmation = impact.RequiredConfirmation }),
            };
            (await Client.SendAsync(purge)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await DocumentsAsync(projectId)).Should().NotContain(row => row.Id == pdf.Id);
            (await WithDbAsync(db => db.ProjectDocuments.Where(row => row.Id == pdf.Id).Select(row => row.SyncStatus)
                .SingleAsync())).Should().Be(ProjectDocumentSyncStatus.Deleted);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                db.RolePermissions.Remove(grant);
                await db.SaveChangesAsync();
            });
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PurgeArchivedDiary_IsBlockedWhileItsPdfSyncsOrServesAsEvidence(bool syncing)
    {
        var (_, diaryId, pdf) = await ConfirmDiaryAsync();
        var url = $"/api/site-diaries/{diaryId}";
        (await Client.PostAsJsonAsync($"{url}/archive", new { reason = "Duplicate site report" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbAsync(async db =>
        {
            if (syncing)
                (await db.ProjectDocuments.SingleAsync(row => row.Id == pdf.Id)).SyncStatus =
                    ProjectDocumentSyncStatus.Processing;
            else
                db.ConstructionQsBatchEvidence.Add(new ConstructionQsBatchEvidence
                {
                    ConstructionQsBatchId = int.MaxValue,
                    ProjectDocumentId = pdf.Id,
                });
            await db.SaveChangesAsync();
        });

        await LoginAsync("SUPER_ADMIN");
        var impact = (await Client.GetFromJsonAsync<DeletionImpactResponse>($"{url}/deletion-impact"))!;

        impact.CanDelete.Should().BeFalse();
        impact.Items.Should().ContainSingle(item => item.Key == "construction.record.fileBlockers");
        using var purge = new HttpRequestMessage(HttpMethod.Delete, url)
        {
            Content = JsonContent.Create(new { impact.PlanToken, confirmation = impact.RequiredConfirmation }),
        };
        (await Client.SendAsync(purge)).StatusCode.Should()
            .Be(syncing ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ProjectDocuments.AnyAsync(row => row.Id == pdf.Id &&
            row.SyncStatus != ProjectDocumentSyncStatus.Deleted))).Should().BeTrue();
        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ConfirmDiary_WhenThePdfCannotBeStored_AnswersLockedPdfFailedAndStaysSubmitted()
    {
        var projectId = await CreateProjectAsync();
        await LoginAsync("SITE_COMMANDER");
        using var created = await Client.PostAsJsonAsync("/api/site-diaries", new
        {
            operationalProjectId = projectId,
            diaryDate = "2026-12-11",
            weatherCode = "sunny",
            workPerformed = "Poured the slab",
            headcountLabor = 10,
            headcountEngineers = 1,
            headcountSupervisors = 1,
        });
        var id = (await ReadJsonAsync(created.EnsureSuccessStatusCode())).GetProperty("id").GetInt32();
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).EnsureSuccessStatusCode();
        using var broken = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => DispatchProxy.Create<IBusinessDocumentStorageService,
                ApprovalDelegationConcurrencyTests.UnusedProxy>())));
        using var client = broken.CreateClient();
        await AuthTestHelper.AuthenticateAsync(client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));

        using var response = await client.PostAsync($"/api/site-diaries/{id}/confirm", null);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("LOCKED_PDF_FAILED");
        (await WithDbAsync(db => db.SiteDiaries.Where(row => row.Id == id).Select(row => row.Status).SingleAsync()))
            .Should().Be(SiteDiaryStatus.Submitted);
        (await WithDbAsync(db => db.ProjectDocuments.AnyAsync(row =>
            row.OperationalProjectId == projectId && row.SourceSlot == "locked-pdf"))).Should().BeFalse();
    }

    [Fact]
    public async Task ApproveAcceptance_FilesBB07InConstructionAcceptance()
    {
        var projectId = await CreateProjectAsync();
        await LoginAsync("PM");
        using var created = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            operationalProjectId = projectId,
            title = "Second floor slab reinforcement",
            acceptanceDate = "2026-12-10",
        });
        var id = (await ReadJsonAsync(created.EnsureSuccessStatusCode())).GetProperty("id").GetInt32();
        var url = $"/api/acceptance-records/{id}";
        (await Client.PostAsJsonAsync($"{url}/status", new { status = "Submitted" })).EnsureSuccessStatusCode();
        (await DocumentsAsync(projectId)).Should().NotContain(row => row.SourceSlot == "locked-pdf");

        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        (await Client.PostAsJsonAsync($"{url}/approve", new { status = "Approved" })).EnsureSuccessStatusCode();
        var pdf = (await DocumentsAsync(projectId)).Single(row => row.SourceSlot == "locked-pdf");
        pdf.SourceEntityType.Should().Be(nameof(AcceptanceRecord));
        pdf.SourceRecordId.Should().Be(id);
        pdf.Category.Should().Be("ConstructionAcceptance");
        pdf.OriginalFileName.Should().Match("*_BB-07_*_v1.pdf");
        await DownloadAsync(projectId, pdf.Id);
    }

    private async Task<(int ProjectId, int DiaryId, ProjectDocumentResponse Pdf)> ConfirmDiaryAsync()
    {
        var projectId = await CreateProjectAsync();
        await LoginAsync("SITE_COMMANDER");
        using var created = await Client.PostAsJsonAsync("/api/site-diaries", new
        {
            operationalProjectId = projectId,
            diaryDate = "2026-12-10",
            weatherCode = "sunny",
            workPerformed = "Installed second floor slab reinforcement",
            headcountLabor = 10,
            headcountEngineers = 1,
            headcountSupervisors = 1,
        });
        var id = (await ReadJsonAsync(created.EnsureSuccessStatusCode())).GetProperty("id").GetInt32();
        await SubmitAndConfirmAsync(projectId, id, expectedCopies: 0);
        var pdf = (await DocumentsAsync(projectId)).Single(row => row.SourceSlot == "locked-pdf");
        pdf.SourceEntityType.Should().Be(nameof(SiteDiary));
        pdf.SourceRecordId.Should().Be(id);
        pdf.Category.Should().Be("ConstructionDiary");
        pdf.OriginalFileName.Should().EndWith($"_BB-05_NK-20261210-{id}_v1.pdf");
        return (projectId, id, pdf);
    }

    private async Task SubmitAndConfirmAsync(int projectId, int id, int expectedCopies)
    {
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).EnsureSuccessStatusCode();
        await LoginAsync("PM");
        (await DocumentsAsync(projectId)).Where(row => row.SourceSlot == "locked-pdf").Should().HaveCount(expectedCopies);
        (await Client.PostAsync($"/api/site-diaries/{id}/confirm", null)).EnsureSuccessStatusCode();
    }

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task<ProjectDocumentResponse[]> DocumentsAsync(int projectId) =>
        (await Client.GetFromJsonAsync<ProjectDocumentResponse[]>($"/api/operational-projects/{projectId}/documents"))!;

    private async Task<byte[]> DownloadAsync(int projectId, long id)
    {
        using var response = await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{id}/content");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/pdf");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes.Take(4).Should().Equal("%PDF"u8.ToArray());
        return bytes;
    }

    private Task<int> CreateProjectAsync() => WithDbAsync(async db =>
    {
        int UserId(string role) => db.Users.Single(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role]).Id;
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-PDF"),
            Name = "Slab construction",
            ProjectManagerUserId = UserId("PM"),
            Customer = new Customer
            {
                Name = UniqueSlug("Customer"),
                SourceCode = "referral",
                RelationshipStatus = CustomerRelationshipStatus.InProgress,
                Type = CustomerType.Company,
            },
        };
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProject = project,
            UserId = UserId("SITE_COMMANDER"),
            Position = "Site commander",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            Roles = { new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.SiteEngineer, StartedAt = DateTime.UtcNow.AddDays(-1) } },
        });
        var handover = new ProjectDocument
        {
            OperationalProject = project,
            Category = ProjectDocumentCategory.Handover,
            LocalPath = $"/files/project-documents/bb04-{Guid.NewGuid():N}.pdf",
            OriginalFileName = "bb04.pdf",
            Sha256 = new string('c', 64),
        };
        db.ProjectDocuments.Add(handover);
        await db.SaveChangesAsync();
        db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            OperationalProjectId = project.Id,
            Version = 1,
            SiteHandoverDocumentId = handover.Id,
        });
        await db.SaveChangesAsync();
        return project.Id;
    });
}
