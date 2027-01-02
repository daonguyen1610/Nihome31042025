using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.GoogleDrive;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class OperationalProjectDocumentsControllerTests(
    OperationalProjectDocumentsWebApplicationFactory factory)
    : IntegrationTestBase(factory), IClassFixture<OperationalProjectDocumentsWebApplicationFactory>, IDisposable
{
    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\n%%EOF");
    private readonly HashSet<int> projectIdsToClean = [];

    [Theory]
    [InlineData("SITE_QAQC", ProjectDocumentCategory.ConstructionAcceptance)]
    [InlineData("SITE_QS", ProjectDocumentCategory.ConstructionAcceptance)]
    [InlineData("LEGAL_OFFICER", ProjectDocumentCategory.LegalPermits)]
    public async Task ActiveMember_ReadsPermittedEvidenceWithoutFinanceAccessOrMutationRights(
        string role, ProjectDocumentCategory category)
    {
        var projectId = await CreateProjectAsync();
        var allowed = await AddDocumentAsync(projectId, category);
        var financial = await AddDocumentAsync(projectId, ProjectDocumentCategory.FinanceContracts);
        var outsideProjectId = await CreateProjectAsync();
        var outside = await AddDocumentAsync(outsideProjectId, category);
        var (memberId, actorId) = await WithDbAsync(async db =>
        {
            var userId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role])
                .Select(user => user.Id).SingleAsync();
            var member = new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = userId,
                Position = "NICON evidence reviewer",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            db.Add(member);
            await db.SaveChangesAsync();
            return (member.Id, member.UserId);
        });
        await AuthenticateAsAsync(role);
        (await Client.GetAsync($"/api/operational-projects/{projectId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        using var list = await Client.GetAsync($"/api/operational-projects/{projectId}/documents");
        list.StatusCode.Should().Be(HttpStatusCode.OK, await list.Content.ReadAsStringAsync());
        (await ReadJsonAsync(list)).EnumerateArray().Select(item => item.GetProperty("id").GetInt64())
            .Should().Equal(allowed.Id);
        factory.ReadDownloads();
        using var download = await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{allowed.Id}/content");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync()).Should().Equal(PdfBytes);
        (await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{financial.Id}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/operational-projects/{outsideProjectId}/documents/{outside.Id}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var deletion = await Client.DeleteAsync($"/api/operational-projects/{projectId}/documents/{allowed.Id}");
        deletion.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await WithDbAsync(async db =>
        {
            (await db.OperationalProjectMembers.SingleAsync(item => item.Id == memberId)).EndedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        (await Client.GetAsync($"/api/operational-projects/{projectId}/documents"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{allowed.Id}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        var entry = factory.ReadDownloads().Should().ContainSingle().Subject;
        entry.ActorUserId.Should().Be(actorId);
        entry.ResourceType.Should().Be(EntityTypes.ProjectDocument);
        entry.ResourceId.Should().Be(allowed.Id.ToString());
        entry.Status.Should().Be(AuditStatus.Success);
        entry.Message.Should().Contain($"project #{projectId} ");
        (await LoadDocumentAsync(allowed.Id)).DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task DocumentCategories_RequiresAuthentication_AndReturnsOrderedSupportedCatalog()
    {
        var unauthorized = await Client.GetAsync("/api/operational-projects/document-categories");
        unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthenticateAsAsync("SUPER_ADMIN");
        var response = await Client.GetAsync("/api/operational-projects/document-categories");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var categories = (await ReadJsonAsync(response)).EnumerateArray().ToArray();
        categories.Select(category => category.GetProperty("value").GetString()).Should().Equal(
            "CrmPreDesign", "Survey", "FinanceContracts", "DesignConcept", "DesignBasic", "DesignIfc",
            "DesignShopDrawing", "LegalPermits", "ConstructionPreparation", "ConstructionDiary",
            "ConstructionAcceptance", "Hse", "QuantitySurvey", "Procurement", "Finance", "Handover");
        categories.Should().OnlyContain(category =>
            !string.IsNullOrWhiteSpace(category.GetProperty("folderPath").GetString()) &&
            category.GetProperty("translationKey").GetString() ==
            $"operationalProjects.documents.category.{category.GetProperty("value").GetString()}");
        categories.Single(category => category.GetProperty("value").GetString() == "Survey")
            .GetProperty("folderPath").GetString().Should().Be("01_CoHoi_BaoGia/01_KhaoSat");
    }

    [Fact]
    public async Task Documents_WithoutAuthentication_RejectsListAndUpload()
    {
        var projectId = await CreateProjectAsync();

        // Bytes only this test sends: test classes run in parallel on separate databases
        // but share wwwroot, so another class may store its own file under the same id.
        var bytes = Encoding.ASCII.GetBytes($"%PDF-1.4\n% unauthenticated {Guid.NewGuid():N}\n%%EOF");

        var list = await Client.GetAsync($"/api/operational-projects/{projectId}/documents");
        using var uploadContent = CreateUploadContent("DesignBasic", "document.pdf", bytes);
        var upload = await Client.PostAsync($"/api/operational-projects/{projectId}/documents", uploadContent);

        list.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        upload.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await CountDocumentsAsync(projectId)).Should().Be(0);
        ProjectFiles(projectId).Should().NotContain(path => File.ReadAllBytes(path).SequenceEqual(bytes));
    }

    [Fact]
    public async Task SuperAdmin_UploadsListsAndDownloadsPdf_FromHostWhileSyncIsPending()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        using var uploadContent = CreateUploadContent("DesignBasic", "private-plan.pdf", PdfBytes);

        var upload = await SendUploadAsync(projectId, uploadContent);

        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(upload);
        body.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        body.GetProperty("category").GetString().Should().Be("DesignBasic");
        body.GetProperty("sourceType").GetString().Should().Be("ManualUpload");
        body.GetProperty("origin").GetString().Should().Be("Nicon");
        body.GetProperty("desiredOperation").GetString().Should().Be("Upsert");
        body.GetProperty("syncStatus").GetString().Should().Be("Pending");
        body.GetProperty("isDownloadable").GetBoolean().Should().BeTrue();
        body.GetProperty("size").GetInt64().Should().Be(PdfBytes.Length);
        body.GetProperty("sha256").GetString().Should().Be(Convert.ToHexString(SHA256.HashData(PdfBytes)).ToLowerInvariant());
        upload.Headers.Location.Should().NotBeNull();

        var documentId = body.GetProperty("id").GetInt64();
        var persisted = await LoadDocumentAsync(documentId);
        persisted.LocalPath.Should().NotBeEmpty();
        persisted.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
        persisted.DesiredOperation.Should().Be(ProjectDocumentDesiredOperation.Upsert);
        persisted.DriveFileId.Should().BeNull();
        // Test factories share wwwroot while their databases reuse project ids, so another
        // class running in parallel can add files to this folder: check only our own.
        ProjectFiles(projectId).Should().Contain(path => path.Replace('\\', '/').EndsWith(persisted.LocalPath));

        var list = await Client.GetAsync($"/api/operational-projects/{projectId}/documents");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var listed = (await ReadJsonAsync(list)).EnumerateArray().Should().ContainSingle().Subject;
        listed.GetProperty("id").GetInt64().Should().Be(documentId);
        listed.GetProperty("syncStatus").GetString().Should().Be("Pending");

        var download = await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{documentId}/content");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        download.Content.Headers.ContentDisposition!.FileNameStar.Should().Be("private-plan.pdf");
        (await download.Content.ReadAsByteArrayAsync()).Should().Equal(PdfBytes);
    }

    [Fact]
    public async Task DeletionImpact_WithEnumFolderCategory_TranslatesAndUnlinksWhenWebToDriveDeleteIsDisabled()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        await WithDbAsync(async db =>
        {
            db.ProjectDriveFolders.Add(new ProjectDriveFolder
            {
                OperationalProjectId = projectId,
                Category = ProjectDocumentCategory.DesignBasic,
                DriveFolderId = "unverified-folder",
            });
            await db.SaveChangesAsync();
        });
        var response = await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var impact = await ReadJsonAsync(response);
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.driveFolders" &&
            item.GetProperty("action").GetString() == "Unlink");
    }

    [Fact]
    public async Task SourceOwnedSync_PreservesOriginalHostFile()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var source = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic);
        await WithDbAsync(async db =>
        {
            var document = await db.ProjectDocuments.SingleAsync(item => item.Id == source.Id);
            document.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
            foreach (var other in await db.ProjectDocuments.Where(item => item.Id != source.Id).ToListAsync())
                other.NextSyncAttemptAt = DateTime.UtcNow.AddDays(1);
            await db.SaveChangesAsync();
        });
        using var scope = Factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
            .ProcessNextOutboundAsync()).Should().BeTrue();
        var synced = await LoadDocumentAsync(source.Id);
        synced.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Synced);
        synced.LocalPath.Should().Be(source.LocalPath);
        File.Exists(FullPath(source.LocalPath)).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OfflineUpload_ReconnectVerifiesContentBeforeRemovingHostCopy(bool mismatch)
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        factory.DriveOptions.Enabled = false;
        try
        {
            using var content = CreateUploadContent("DesignBasic", "offline-evidence.pdf", PdfBytes);
            var uploaded = await SendUploadAsync(projectId, content);
            uploaded.StatusCode.Should().Be(HttpStatusCode.Created);
            var documentId = (await ReadJsonAsync(uploaded)).GetProperty("id").GetInt64();
            var staged = await LoadDocumentAsync(documentId);
            staged.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
            File.Exists(FullPath(staged.LocalPath)).Should().BeTrue();
            await WithDbAsync(async db =>
            {
                foreach (var other in await db.ProjectDocuments.Where(item => item.Id != documentId).ToListAsync())
                    other.NextSyncAttemptAt = DateTime.UtcNow.AddDays(1);
                await db.SaveChangesAsync();
            });
            using (var scope = Factory.Services.CreateScope())
                (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                    .ProcessNextOutboundAsync()).Should().BeFalse();
            (await LoadDocumentAsync(documentId)).SyncAttemptCount.Should().Be(0);
            factory.DriveOptions.Enabled = true;
            factory.CorruptDownloads = mismatch;
            using (var scope = Factory.Services.CreateScope())
                (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                    .ProcessNextOutboundAsync()).Should().BeTrue();
            var synced = await LoadDocumentAsync(documentId);
            if (mismatch)
            {
                synced.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
                synced.SyncAttemptCount.Should().Be(1);
                synced.SyncError.Should().NotBeNullOrWhiteSpace();
                File.Exists(FullPath(staged.LocalPath)).Should().BeTrue();
                factory.CorruptDownloads = false;
                var retry = await Client.PostAsync($"/api/operational-projects/{projectId}/documents/{documentId}/retry", null);
                retry.StatusCode.Should().Be(HttpStatusCode.OK);
                using var retryScope = Factory.Services.CreateScope();
                (await retryScope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                    .ProcessNextOutboundAsync()).Should().BeTrue();
                synced = await LoadDocumentAsync(documentId);
            }
            synced.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Synced);
            synced.LocalPath.Should().BeEmpty();
            File.Exists(FullPath(staged.LocalPath)).Should().BeFalse();
            var downloaded = await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{documentId}/content");
            (await downloaded.Content.ReadAsByteArrayAsync()).Should().Equal(PdfBytes);
        }
        finally { factory.DriveOptions.Enabled = true; factory.CorruptDownloads = false; }
    }

    [Fact]
    public async Task FileCheck_TrashedFile_ShowsMissingUntilTheOperatorRestoresAndChecksIt()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        using var content = CreateUploadContent("DesignBasic", "NICON-bien-ban-ban-giao.pdf", PdfBytes);
        var documentId = (await ReadJsonAsync(await SendUploadAsync(projectId, content))).GetProperty("id").GetInt64();
        await WithDbAsync(async db =>
        {
            foreach (var other in await db.ProjectDocuments.Where(item => item.Id != documentId).ToListAsync())
            {
                other.NextSyncAttemptAt = DateTime.UtcNow.AddDays(1);
                other.DriveCheckedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync();
        });
        using (var scope = Factory.Services.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                .ProcessNextOutboundAsync()).Should().BeTrue();
        var synced = await LoadDocumentAsync(documentId);
        synced.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Synced);

        factory.SetDriveTrashed(synced.DriveFileId!, true);
        using (var scope = Factory.Services.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                .VerifyDriveFilesAsync()).Should().BeGreaterThan(0);

        var listUrl = $"/api/operational-projects/{projectId}/documents";
        var listed = (await ReadJsonAsync(await Client.GetAsync(listUrl))).EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt64() == documentId);
        listed.GetProperty("syncStatus").GetString().Should().Be("Missing");
        listed.GetProperty("syncError").GetString().Should().Be("operationalProjects.documents.driveProblem.trashed");
        listed.GetProperty("hasServerCopy").GetBoolean().Should().BeFalse();
        var download = await Client.GetAsync($"{listUrl}/{documentId}/content");
        download.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(download)).GetProperty("code").GetString().Should().Be("DRIVE_FILE_MISSING");
        (await Client.PostAsync($"{listUrl}/{documentId}/retry", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        await AuthenticateAsAsync("ACCOUNTANT");
        (await Client.PostAsync($"{listUrl}/{documentId}/verify", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AuthenticateAsAsync("SUPER_ADMIN");

        factory.SetDriveTrashed(synced.DriveFileId!, false);
        var verified = await Client.PostAsync($"{listUrl}/{documentId}/verify", null);
        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(verified)).GetProperty("syncStatus").GetString().Should().Be("Synced");
        (await (await Client.GetAsync($"{listUrl}/{documentId}/content")).Content.ReadAsByteArrayAsync())
            .Should().Equal(PdfBytes);
    }

    [Fact]
    public async Task Upload_FailedReadbackThenDelete_TrashesReplicaAndRemovesStagedFile()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var originalDeleteDriveFilesOnWebDelete = factory.DriveOptions.DeleteDriveFilesOnWebDelete;
        var projectId = await CreateProjectAsync();
        using var content = CreateUploadContent("DesignBasic", "NICON-nghiem-thu.pdf", PdfBytes);
        var uploaded = await SendUploadAsync(projectId, content);
        uploaded.StatusCode.Should().Be(HttpStatusCode.Created);
        var documentId = (await ReadJsonAsync(uploaded)).GetProperty("id").GetInt64();
        await WithDbAsync(async db =>
        {
            foreach (var other in await db.ProjectDocuments.Where(item => item.Id != documentId).ToListAsync())
                other.NextSyncAttemptAt = DateTime.UtcNow.AddDays(1);
            await db.SaveChangesAsync();
        });
        factory.CorruptDownloads = true;
        try
        {
            using (var scope = Factory.Services.CreateScope())
                (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                    .ProcessNextOutboundAsync()).Should().BeTrue();
            var pending = await LoadDocumentAsync(documentId);
            pending.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
            pending.DriveFileId.Should().NotBeNullOrWhiteSpace();
            File.Exists(FullPath(pending.LocalPath)).Should().BeTrue();
            var download = await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{documentId}/content");
            (await download.Content.ReadAsByteArrayAsync()).Should().Equal(PdfBytes);

            factory.DriveOptions.DeleteDriveFilesOnWebDelete = true;
            var deleted = await Client.DeleteAsync($"/api/operational-projects/{projectId}/documents/{documentId}");
            deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await LoadDocumentAsync(documentId)).DesiredOperation.Should().Be(ProjectDocumentDesiredOperation.Delete);
            using var deleteScope = Factory.Services.CreateScope();
            (await deleteScope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                .ProcessNextOutboundAsync()).Should().BeTrue();
            var remote = await deleteScope.ServiceProvider.GetRequiredService<IGoogleDriveAdapter>()
                .GetMetadataAsync(pending.DriveFileId!);
            remote!.IsTrashed.Should().BeTrue();
            var removed = await LoadDocumentAsync(documentId);
            removed.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Deleted);
            removed.LocalPath.Should().BeEmpty();
            File.Exists(FullPath(pending.LocalPath)).Should().BeFalse();
        }
        finally
        {
            factory.CorruptDownloads = false;
            factory.DriveOptions.DeleteDriveFilesOnWebDelete = originalDeleteDriveFilesOnWebDelete;
        }
    }

    [Fact]
    public async Task Upload_SameIdempotencyKeyAndPayload_ReplaysWithoutDuplicate()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var key = $"project-upload-{Guid.NewGuid():N}";
        var driveFilesBefore = factory.DriveFileCount;
        using var firstContent = CreateUploadContent("DesignBasic", "replayed.pdf", PdfBytes);
        using var firstRequest = new HttpRequestMessage(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/documents")
        { Content = firstContent };
        firstRequest.Headers.Add("Idempotency-Key", key);

        var first = await Client.SendAsync(firstRequest);
        var firstBody = await ReadJsonAsync(first);

        using var replayContent = CreateUploadContent("DesignBasic", "replayed.pdf", PdfBytes);
        using var replayRequest = new HttpRequestMessage(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/documents")
        { Content = replayContent };
        replayRequest.Headers.Add("Idempotency-Key", key);
        var replay = await Client.SendAsync(replayRequest);
        var replayBody = await ReadJsonAsync(replay);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle("true");
        replayBody.GetProperty("id").GetInt64().Should().Be(firstBody.GetProperty("id").GetInt64());
        (await CountDocumentsAsync(projectId)).Should().Be(1);
        factory.DriveFileCount.Should().Be(driveFilesBefore);
    }

    [Fact]
    public async Task Upload_PermissionRevokedBeforeReplay_RejectsCachedResponseWhileProjectScopeRemains()
    {
        var originalUser = await WithDbAsync(db => db.Users.AsNoTracking().Where(item =>
            item.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
            .Select(item => new { item.Id, item.RoleEntityId }).SingleAsync());
        var projectId = await CreateProjectAsync(originalUser.Id);
        await AuthenticateAsAsync("SALE");
        var key = $"revoked-upload-{Guid.NewGuid():N}";
        using var firstContent = CreateUploadContent("DesignBasic", "NICON-Basic-R01.pdf", PdfBytes);
        using var firstRequest = CreateUploadRequest(projectId, firstContent, key);
        (await Client.SendAsync(firstRequest)).StatusCode.Should().Be(HttpStatusCode.Created);
        var restrictedRoleId = await WithDbAsync(async db =>
        {
            var role = new NihomeBackend.Models.Rbac.Role
            {
                Code = $"REVOKED-{Guid.NewGuid():N}",
                Name = "NICON upload permission revoked",
                IsActive = true,
                InitialPermissionsSeeded = true,
            };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            (await db.Users.SingleAsync(item => item.Id == originalUser.Id)).RoleEntityId = role.Id;
            await db.SaveChangesAsync();
            return role.Id;
        });
        try
        {
            using var replayContent = CreateUploadContent("DesignBasic", "NICON-Basic-R01.pdf", PdfBytes);
            using var replayRequest = CreateUploadRequest(projectId, replayContent, key);
            var replay = await Client.SendAsync(replayRequest);
            replay.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            replay.Headers.Should().NotContain(header => header.Key == "Idempotency-Replayed");
            (await CountDocumentsAsync(projectId)).Should().Be(1);
            (await WithDbAsync(db => db.OperationalProjects.Where(item => item.Id == projectId)
                .Select(item => item.ProjectManagerUserId).SingleAsync())).Should().Be(originalUser.Id);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.Users.SingleAsync(item => item.Id == originalUser.Id)).RoleEntityId = originalUser.RoleEntityId;
                await db.SaveChangesAsync();
                db.Roles.Remove(await db.Roles.SingleAsync(item => item.Id == restrictedRoleId));
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task Upload_AccessRevokedBeforeReplay_ReturnsNotFoundWithoutDisclosureOrDuplicate()
    {
        var saleUserId = await WithDbAsync(async db =>
            await db.Users
                .Where(user => user.PhoneNumber ==
                    TestDataSeeder.BusinessRolePhonesByCode["SALE"])
                .Select(user => user.Id)
                .SingleAsync());
        var projectId = await CreateProjectAsync(saleUserId);
        await AuthenticateAsAsync("SALE");
        var key = $"project-upload-{Guid.NewGuid():N}";
        var driveFilesBefore = factory.DriveFileCount;
        using var firstContent = CreateUploadContent("DesignBasic", "private.pdf", PdfBytes);
        using var firstRequest = CreateUploadRequest(projectId, firstContent, key);

        var first = await Client.SendAsync(firstRequest);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        await WithDbAsync(async db =>
        {
            var superAdminId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.SuperAdminPhone)
                .Select(user => user.Id)
                .SingleAsync();
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == projectId);
            project.ProjectManagerUserId = superAdminId;
            project.CreatedByUserId = superAdminId;
            await db.SaveChangesAsync();
        });

        using var replayContent = CreateUploadContent("DesignBasic", "private.pdf", PdfBytes);
        using var replayRequest = CreateUploadRequest(projectId, replayContent, key);
        var replay = await Client.SendAsync(replayRequest);
        using var changedContent = CreateUploadContent("Survey", "changed.pdf", PdfBytes);
        using var changedRequest = CreateUploadRequest(projectId, changedContent, key);
        var changed = await Client.SendAsync(changedRequest);

        replay.StatusCode.Should().Be(HttpStatusCode.NotFound);
        changed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        replay.Headers.Should().NotContain(header => header.Key == "Idempotency-Replayed");
        changed.Headers.Should().NotContain(header => header.Key == "Idempotency-Replayed");
        (await CountDocumentsAsync(projectId)).Should().Be(1);
        factory.DriveFileCount.Should().Be(driveFilesBefore);
    }

    [Fact]
    public async Task Upload_WithoutIdempotencyKey_ReturnsBadRequestWithoutSideEffects()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var driveFilesBefore = factory.DriveFileCount;
        using var content = CreateUploadContent("DesignBasic", "missing-key.pdf", PdfBytes);

        var response = await Client.PostAsync(
            $"/api/operational-projects/{projectId}/documents", content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("message").GetString()
            .Should().Contain("Idempotency-Key");
        (await CountDocumentsAsync(projectId)).Should().Be(0);
        factory.DriveFileCount.Should().Be(driveFilesBefore);
    }

    [Fact]
    public async Task Upload_SameIdempotencyKeyWithDifferentPayload_ReturnsConflictWithoutDuplicate()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var key = $"project-upload-{Guid.NewGuid():N}";
        var driveFilesBefore = factory.DriveFileCount;
        using var firstContent = CreateUploadContent("DesignBasic", "first.pdf", PdfBytes);
        using var firstRequest = CreateUploadRequest(projectId, firstContent, key);
        var first = await Client.SendAsync(firstRequest);

        using var changedContent = CreateUploadContent("Survey", "changed.pdf", PdfBytes);
        using var changedRequest = CreateUploadRequest(projectId, changedContent, key);
        var changed = await Client.SendAsync(changedRequest);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        changed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CountDocumentsAsync(projectId)).Should().Be(1);
        factory.DriveFileCount.Should().Be(driveFilesBefore);
    }

    [Fact]
    public async Task Upload_ConcurrentSameKey_CreatesAtMostOneDocumentAndDriveObject()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var key = $"project-upload-{Guid.NewGuid():N}";
        var driveFilesBefore = factory.DriveFileCount;
        using var firstContent = CreateUploadContent("DesignBasic", "concurrent.pdf", PdfBytes);
        using var secondContent = CreateUploadContent("DesignBasic", "concurrent.pdf", PdfBytes);
        using var firstRequest = CreateUploadRequest(projectId, firstContent, key);
        using var secondRequest = CreateUploadRequest(projectId, secondContent, key);

        var responses = await Task.WhenAll(
            Client.SendAsync(firstRequest),
            Client.SendAsync(secondRequest));

        responses.Should().Contain(response => response.StatusCode == HttpStatusCode.Created);
        responses.Should().OnlyContain(response =>
            response.StatusCode == HttpStatusCode.Created || response.StatusCode == HttpStatusCode.Conflict);
        responses.Count(response => response.StatusCode == HttpStatusCode.Created &&
            !response.Headers.Contains("Idempotency-Replayed")).Should().Be(1);
        (await CountDocumentsAsync(projectId)).Should().Be(1);
        factory.DriveFileCount.Should().Be(driveFilesBefore);
        foreach (var response in responses) response.Dispose();
    }

    [Fact]
    public async Task Worker_ProviderFailureAfterClaim_ConsumesAttemptAndSchedulesRetry()
    {
        await WithDbAsync(async db =>
        {
            var dueDocuments = await db.ProjectDocuments
                .Where(item => item.SyncStatus == ProjectDocumentSyncStatus.Pending ||
                    item.SyncStatus == ProjectDocumentSyncStatus.Processing)
                .ToListAsync();
            foreach (var dueDocument in dueDocuments)
            {
                dueDocument.SyncStatus = ProjectDocumentSyncStatus.Synced;
                dueDocument.DesiredOperation = ProjectDocumentDesiredOperation.None;
                dueDocument.ClaimToken = null;
                dueDocument.ClaimExpiresAt = null;
            }
            await db.SaveChangesAsync();
        });
        var projectId = await CreateProjectAsync();
        var document = await AddDocumentAsync(
            projectId,
            ProjectDocumentCategory.DesignBasic,
            syncStatus: ProjectDocumentSyncStatus.Pending);
        var startedAt = DateTime.UtcNow;
        factory.FailDriveUploadFor(document.Id);
        using var scope = Factory.Services.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>();

        (await processor.ProcessNextOutboundAsync()).Should().BeTrue();

        var persisted = await LoadDocumentAsync(document.Id);
        persisted.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
        persisted.SyncAttemptCount.Should().Be(1);
        persisted.LastSyncAttemptAt.Should().NotBeNull();
        persisted.LastSyncAttemptAt.Should().BeOnOrAfter(startedAt);
        persisted.NextSyncAttemptAt.Should().NotBeNull();
        persisted.NextSyncAttemptAt.Should().BeAfter(persisted.LastSyncAttemptAt!.Value);
        persisted.ClaimToken.Should().BeNull();
        persisted.ClaimExpiresAt.Should().BeNull();
    }

    [Theory]
    [InlineData("DesignBasic", "payload.exe")]
    [InlineData("Unclassified", "payload.pdf")]
    [InlineData("999", "payload.pdf")]
    public async Task Upload_InvalidFileOrCategory_ReturnsBadRequestWithoutPersistence(
        string category, string fileName)
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var filesBefore = ProjectFiles(projectId);
        using var uploadContent = CreateUploadContent(category, fileName, PdfBytes);

        var response = await SendUploadAsync(projectId, uploadContent);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        if (category == "999")
        {
            body.GetProperty("status").GetInt32().Should().Be(400);
            body.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
            body.GetProperty("errors").TryGetProperty("Category", out var categoryErrors).Should().BeTrue();
            categoryErrors.EnumerateArray().Should().NotBeEmpty();
        }
        else
        {
            body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        }
        (await CountDocumentsAsync(projectId)).Should().Be(0);
        ProjectFiles(projectId).Except(filesBefore)
            .Should().NotContain(path => File.ReadAllBytes(path).SequenceEqual(PdfBytes));
    }

    [Fact]
    public async Task SaleOutsideProjectScope_AllDocumentEndpointsReturnNotFoundWithoutChanges()
    {
        var projectId = await CreateProjectAsync();
        var document = await AddDocumentAsync(projectId, ProjectDocumentCategory.Unclassified,
            ProjectDocumentOrigin.GoogleDrive, ProjectDocumentSyncStatus.Pending);
        var before = Snapshot(document);
        await AuthenticateAsAsync("SALE");

        var responses = new List<HttpResponseMessage>
        {
            await Client.GetAsync($"/api/operational-projects/{projectId}/documents"),
            await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/content"),
            await Client.DeleteAsync($"/api/operational-projects/{projectId}/documents/{document.Id}"),
            await Client.PostAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/retry", null),
            await Client.PostAsJsonAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/classify",
                new { category = "DesignBasic" }),
            await Client.PostAsJsonAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/resolve-conflict",
                new { confirmKeepBoth = true }),
        };
        using var uploadContent = CreateUploadContent("DesignBasic", "out-of-scope.pdf", PdfBytes);
        responses.Add(await Client.PostAsync($"/api/operational-projects/{projectId}/documents", uploadContent));

        responses.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.NotFound);
        foreach (var response in responses)
        {
            AssertProblemDetails(await ReadJsonAsync(response), HttpStatusCode.NotFound);
            response.Dispose();
        }
        Snapshot(await LoadDocumentAsync(document.Id)).Should().Be(before);
        (await CountDocumentsAsync(projectId)).Should().Be(1);
        ProjectFiles(projectId).Should().Contain(path => path.Replace('\\', '/').EndsWith(document.LocalPath));
    }

    [Fact]
    public async Task AccountantWithViewAll_CanListAndDownloadButAllMutationsAreForbidden()
    {
        var projectId = await CreateProjectAsync();
        var document = await AddDocumentAsync(projectId, ProjectDocumentCategory.Unclassified);
        var before = Snapshot(document);
        await AuthenticateAsAsync("ACCOUNTANT");

        var list = await Client.GetAsync($"/api/operational-projects/{projectId}/documents");
        var download = await Client.GetAsync(
            $"/api/operational-projects/{projectId}/documents/{document.Id}/content");
        var mutations = new List<HttpResponseMessage>
        {
            await Client.DeleteAsync($"/api/operational-projects/{projectId}/documents/{document.Id}"),
            await Client.PostAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/retry", null),
            await Client.PostAsJsonAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/classify",
                new { category = "DesignBasic" }),
            await Client.PostAsJsonAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/resolve-conflict",
                new { confirmKeepBoth = true }),
        };
        using var uploadContent = CreateUploadContent("DesignBasic", "forbidden.pdf", PdfBytes);
        mutations.Add(await Client.PostAsync(
            $"/api/operational-projects/{projectId}/documents", uploadContent));

        list.StatusCode.Should().Be(HttpStatusCode.OK);
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        mutations.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.Forbidden);
        Snapshot(await LoadDocumentAsync(document.Id)).Should().Be(before);
        (await CountDocumentsAsync(projectId)).Should().Be(1);
    }

    [Fact]
    public async Task DepartmentHeadWithViewAll_DoesNotReadTheContractOrFinanceFolders()
    {
        var projectId = await CreateProjectAsync();
        var drawing = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic);
        var financial = await AddDocumentAsync(projectId, ProjectDocumentCategory.FinanceContracts);
        await AuthenticateAsAsync("DEPT_HEAD:DESIGN");

        using var list = await Client.GetAsync($"/api/operational-projects/{projectId}/documents");

        list.StatusCode.Should().Be(HttpStatusCode.OK, await list.Content.ReadAsStringAsync());
        (await ReadJsonAsync(list)).EnumerateArray().Select(item => item.GetProperty("id").GetInt64())
            .Should().Equal(drawing.Id);
        (await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{financial.Id}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("FinanceContracts")]
    [InlineData("Finance")]
    public async Task ProjectCreatorWithoutPaymentView_CannotUploadIntoTheFinanceFolders(string category)
    {
        var saleId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
            .Select(user => user.Id).SingleAsync());
        var projectId = await CreateProjectAsync();
        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == projectId);
            project.CreatedByUserId = saleId;
            await db.SaveChangesAsync();
            return saleId;
        });
        await AuthenticateAsAsync("SALE");

        using var content = CreateUploadContent(category, "money.pdf", PdfBytes);
        var upload = await SendUploadAsync(projectId, content);

        upload.StatusCode.Should().Be(HttpStatusCode.BadRequest, await upload.Content.ReadAsStringAsync());
        (await ReadJsonAsync(upload)).GetProperty("code").GetString().Should().Be("PROJECT_DOCUMENT_FINANCE_FOLDER");
        (await CountDocumentsAsync(projectId)).Should().Be(0);
        using var folders = await Client.GetAsync($"/api/operational-projects/document-categories?projectId={projectId}");
        (await ReadJsonAsync(folders)).EnumerateArray()
            .Where(item => !item.GetProperty("canUpload").GetBoolean())
            .Select(item => item.GetProperty("value").GetString())
            .Should().BeEquivalentTo("FinanceContracts", "Finance");
    }

    [Fact]
    public async Task ProjectManagerWithoutPaymentView_UploadsIntoTheFinanceFolders()
    {
        var pmId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(user => user.Id).SingleAsync());
        var projectId = await CreateProjectAsync(pmId);
        await AuthenticateAsAsync("PM");

        using var content = CreateUploadContent("Finance", "payment.pdf", PdfBytes);
        var upload = await SendUploadAsync(projectId, content);

        upload.StatusCode.Should().Be(HttpStatusCode.Created, await upload.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DocumentFromDifferentProject_ReturnsNotFoundAndLeavesBothRowsUnchanged()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var firstProjectId = await CreateProjectAsync();
        var secondProjectId = await CreateProjectAsync();
        var firstDocument = await AddDocumentAsync(firstProjectId, ProjectDocumentCategory.DesignBasic);
        var secondDocument = await AddDocumentAsync(secondProjectId, ProjectDocumentCategory.DesignBasic);
        var firstBefore = Snapshot(firstDocument);
        var secondBefore = Snapshot(secondDocument);

        var response = await Client.DeleteAsync(
            $"/api/operational-projects/{firstProjectId}/documents/{secondDocument.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        AssertProblemDetails(await ReadJsonAsync(response), HttpStatusCode.NotFound);
        Snapshot(await LoadDocumentAsync(firstDocument.Id)).Should().Be(firstBefore);
        Snapshot(await LoadDocumentAsync(secondDocument.Id)).Should().Be(secondBefore);
        File.Exists(FullPath(firstDocument.LocalPath)).Should().BeTrue();
        File.Exists(FullPath(secondDocument.LocalPath)).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_HostOnlyDocument_RemovesFileWithoutWaitingForDrive()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var document = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic,
            syncStatus: ProjectDocumentSyncStatus.Synced);
        var fullPath = FullPath(document.LocalPath);

        var response = await Client.DeleteAsync($"/api/operational-projects/{projectId}/documents/{document.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var persisted = await LoadDocumentAsync(document.Id);
        persisted.DesiredOperation.Should().Be(ProjectDocumentDesiredOperation.None);
        persisted.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Deleted);
        persisted.DeletedAt.Should().NotBeNull();
        File.Exists(fullPath).Should().BeFalse();
        var list = await Client.GetAsync($"/api/operational-projects/{projectId}/documents");
        (await ReadJsonAsync(list)).EnumerateArray().Should().BeEmpty();
        var content = await Client.GetAsync($"/api/operational-projects/{projectId}/documents/{document.Id}/content");
        content.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_SourceOwnedDocument_ReturnsBadRequestAndKeepsReplicaState()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var document = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic,
            syncStatus: ProjectDocumentSyncStatus.Synced);
        await WithDbAsync(async db =>
        {
            var persisted = await db.ProjectDocuments.SingleAsync(item => item.Id == document.Id);
            persisted.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
            persisted.SourceModule = ProjectDocumentSourceModule.Design;
            persisted.SourceEntityType = nameof(BasicDesignDoc);
            persisted.SourceSlot = "file";
            persisted.SourceRecordId = 42;
            await db.SaveChangesAsync();
        });
        var before = Snapshot(await LoadDocumentAsync(document.Id));

        var response = await Client.DeleteAsync(
            $"/api/operational-projects/{projectId}/documents/{document.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        Snapshot(await LoadDocumentAsync(document.Id)).Should().Be(before);
        File.Exists(FullPath(document.LocalPath)).Should().BeTrue();
    }

    [Theory]
    [InlineData(DesignReviewStage.BasicDesign, ProjectDocumentCategory.DesignBasic)]
    [InlineData(DesignReviewStage.ShopDrawing, ProjectDocumentCategory.DesignShopDrawing)]
    public async Task Delete_DesignAcceptanceDocument_KeepsSignedEvidence(
        DesignReviewStage stage, ProjectDocumentCategory category)
    {
        await AuthenticateAsAsync("PM");
        var owner = UserIdOf(Client);
        var projectId = await CreateProjectAsync(owner);
        var document = await AddDocumentAsync(projectId, category, syncStatus: ProjectDocumentSyncStatus.Synced);
        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == projectId);
            db.DesignReviews.Add(new DesignReview
            {
                DesignProject = new DesignProject
                {
                    OperationalProjectId = projectId,
                    CustomerId = project.CustomerId,
                    ProjectCode = UniqueSlug("TK"),
                    Name = project.Name,
                    ProjectManagerUserId = owner,
                },
                Stage = stage,
                RevisionNumber = 1,
                Status = DesignReviewStatus.ClientApproved,
                ClientAcceptanceDocumentId = document.Id,
                DesignManagerUserId = owner,
            });
            await db.SaveChangesAsync();
        });
        var before = Snapshot(document);

        var response = await Client.DeleteAsync($"/api/operational-projects/{projectId}/documents/{document.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("DESIGN_ACCEPTANCE_DOCUMENT_LINKED");
        Snapshot(await LoadDocumentAsync(document.Id)).Should().Be(before);
        File.Exists(FullPath(document.LocalPath)).Should().BeTrue();
    }

    [Fact]
    public async Task Retry_PendingBackoffAndTerminalFailure_StartNewManualBudget()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var pending = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic,
            syncStatus: ProjectDocumentSyncStatus.Pending, syncAttemptCount: 2,
            nextSyncAttemptAt: DateTime.UtcNow.AddHours(2));
        var failed = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignConcept,
            syncStatus: ProjectDocumentSyncStatus.Failed,
            syncAttemptCount: ProjectDocumentService.MaxSyncAttempts,
            nextSyncAttemptAt: DateTime.UtcNow.AddHours(2));
        var requestStartedAt = DateTime.UtcNow;

        var pendingResponse = await Client.PostAsync(
            $"/api/operational-projects/{projectId}/documents/{pending.Id}/retry", null);
        var failedResponse = await Client.PostAsync(
            $"/api/operational-projects/{projectId}/documents/{failed.Id}/retry", null);

        pendingResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var pendingBody = await ReadJsonAsync(pendingResponse);
        pendingBody.GetProperty("syncStatus").GetString().Should().Be("Pending");
        pendingBody.GetProperty("syncAttemptCount").GetInt32().Should().Be(0);
        pendingBody.GetProperty("nextSyncAttemptAt").GetDateTime().Should().BeOnOrAfter(requestStartedAt);
        pendingBody.GetProperty("nextSyncAttemptAt").GetDateTime().Should().BeOnOrBefore(DateTime.UtcNow);

        failedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var retried = await LoadDocumentAsync(failed.Id);
        retried.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
        retried.SyncAttemptCount.Should().Be(0);
    }

    [Fact]
    public async Task Retry_ExhaustedDelete_AsInScopeProjectManager_QueuesAgain()
    {
        var saleUserId = await WithDbAsync(async db =>
            await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
                .Select(user => user.Id)
                .SingleAsync());
        var projectId = await CreateProjectAsync(saleUserId);
        var document = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic,
            syncStatus: ProjectDocumentSyncStatus.Failed,
            syncAttemptCount: ProjectDocumentService.MaxSyncAttempts);
        await WithDbAsync(async db =>
        {
            var persisted = await db.ProjectDocuments.SingleAsync(item => item.Id == document.Id);
            persisted.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
            persisted.DesiredOperation = ProjectDocumentDesiredOperation.Delete;
            await db.SaveChangesAsync();
        });
        await AuthenticateAsAsync("SALE");

        var response = await Client.PostAsync(
            $"/api/operational-projects/{projectId}/documents/{document.Id}/retry", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(response);
        body.GetProperty("syncStatus").GetString().Should().Be("Pending");
        body.GetProperty("syncAttemptCount").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Classify_ImportedUnclassifiedSucceeds_AndClassifiedDocumentIsUnchanged()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var imported = await AddDocumentAsync(projectId, ProjectDocumentCategory.Unclassified,
            ProjectDocumentOrigin.GoogleDrive, ProjectDocumentSyncStatus.Synced);
        var classified = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic,
            ProjectDocumentOrigin.GoogleDrive, ProjectDocumentSyncStatus.Synced);
        var classifiedBefore = Snapshot(classified);

        var success = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{projectId}/documents/{imported.Id}/classify",
            new { category = "ConstructionAcceptance" });
        var rejected = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{projectId}/documents/{classified.Id}/classify",
            new { category = "ConstructionAcceptance" });

        success.StatusCode.Should().Be(HttpStatusCode.OK);
        var successBody = await ReadJsonAsync(success);
        successBody.GetProperty("category").GetString().Should().Be("ConstructionAcceptance");
        successBody.GetProperty("generation").GetInt64().Should().Be(1);
        successBody.GetProperty("desiredOperation").GetString().Should().Be("None");
        successBody.GetProperty("syncStatus").GetString().Should().Be("Synced");

        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(rejected)).GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        Snapshot(await LoadDocumentAsync(classified.Id)).Should().Be(classifiedBefore);
    }

    [Fact]
    public async Task Classify_ProjectFolderMovedOutsideRoot_ReturnsDriveFolderMisplaced()
    {
        var saleUserId = await WithDbAsync(async db => await db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
            .Select(user => user.Id)
            .SingleAsync());
        var projectId = await CreateProjectAsync(saleUserId);
        var imported = await AddDocumentAsync(projectId, ProjectDocumentCategory.Unclassified,
            ProjectDocumentOrigin.GoogleDrive, ProjectDocumentSyncStatus.Synced);
        var before = Snapshot(imported);
        using (var scope = Factory.Services.CreateScope())
        {
            var project = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
                .OperationalProjects.SingleAsync(item => item.Id == projectId);
            var folder = await scope.ServiceProvider.GetRequiredService<IProjectDriveFolderService>()
                .EnsureAsync(project, ProjectDocumentCategory.ConstructionAcceptance);
            factory.MoveDriveFolderOutsideRoot(folder.DriveFolderId);
        }
        await AuthenticateAsAsync("SALE");

        factory.DriveOptions.SyncFolderAccess = true;
        try
        {
            var response = await Client.PostAsJsonAsync(
                $"/api/operational-projects/{projectId}/documents/{imported.Id}/classify",
                new { category = "ConstructionAcceptance" });

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("DRIVE_FOLDER_MISPLACED");
            Snapshot(await LoadDocumentAsync(imported.Id)).Should().Be(before);
        }
        finally { factory.DriveOptions.SyncFolderAccess = false; }
    }

    [Fact]
    public async Task ResolveConflict_RequiresPendingConflictAndConfirmation_ThenKeepsBoth()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        var noConflict = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignBasic,
            syncStatus: ProjectDocumentSyncStatus.Synced);
        var noConflictBefore = Snapshot(noConflict);
        var authoritative = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignConcept,
            syncStatus: ProjectDocumentSyncStatus.Conflict,
            conflictState: ProjectDocumentConflictState.PendingConfirmation);
        var remote = await AddDocumentAsync(projectId, ProjectDocumentCategory.DesignConcept,
            ProjectDocumentOrigin.GoogleDrive, ProjectDocumentSyncStatus.Conflict,
            conflictState: ProjectDocumentConflictState.PendingConfirmation,
            conflictWithDocumentId: authoritative.Id);
        var authoritativeBeforeNoConfirmation = Snapshot(authoritative);
        var remoteBeforeNoConfirmation = Snapshot(remote);

        var missingConflict = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{projectId}/documents/{noConflict.Id}/resolve-conflict",
            new { confirmKeepBoth = true });
        var missingConfirmation = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{projectId}/documents/{remote.Id}/resolve-conflict",
            new { confirmKeepBoth = false });

        missingConflict.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        missingConfirmation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(missingConflict)).GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        (await ReadJsonAsync(missingConfirmation)).GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        Snapshot(await LoadDocumentAsync(noConflict.Id)).Should().Be(noConflictBefore);
        Snapshot(await LoadDocumentAsync(authoritative.Id)).Should().Be(authoritativeBeforeNoConfirmation);
        Snapshot(await LoadDocumentAsync(remote.Id)).Should().Be(remoteBeforeNoConfirmation);

        var success = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{projectId}/documents/{remote.Id}/resolve-conflict",
            new { confirmKeepBoth = true });

        success.StatusCode.Should().Be(HttpStatusCode.OK);
        var successBody = await ReadJsonAsync(success);
        successBody.GetProperty("conflictState").GetString().Should().Be("None");
        successBody.GetProperty("syncStatus").GetString().Should().Be("Synced");
        successBody.GetProperty("desiredOperation").GetString().Should().Be("None");
        var authoritativeAfter = await LoadDocumentAsync(authoritative.Id);
        var remoteAfter = await LoadDocumentAsync(remote.Id);
        authoritativeAfter.ConflictState.Should().Be(ProjectDocumentConflictState.None);
        authoritativeAfter.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
        authoritativeAfter.DesiredOperation.Should().Be(ProjectDocumentDesiredOperation.Upsert);
        remoteAfter.ConflictState.Should().Be(ProjectDocumentConflictState.None);
        remoteAfter.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Synced);
        remoteAfter.DesiredOperation.Should().Be(ProjectDocumentDesiredOperation.None);
    }

    [Fact]
    public async Task RelationalSchemaAndMigration_DefineRequiredIndexesAndRowVersions()
    {
        var sqliteIndexes = await WithDbAsync(async db =>
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "PRAGMA index_list('project_documents');";
            if (command.Connection!.State != System.Data.ConnectionState.Open)
                await command.Connection.OpenAsync();
            var names = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) names.Add(reader.GetString(1));
            return names;
        });
        sqliteIndexes.Should().Contain("IX_project_documents_OperationalProjectId_Category_UpdatedAt");
        sqliteIndexes.Should().Contain("IX_project_documents_SyncStatus_NextSyncAttemptAt");
        sqliteIndexes.Should().Contain("IX_project_documents_DriveFileId");
        sqliteIndexes.Should().Contain("IX_project_documents_OperationalProjectId_SourceModule_SourceEntityType_SourceSlot_SourceRecordId_LocalPath");
        sqliteIndexes.Should().Contain("IX_project_documents_ConflictWithDocumentId_ConflictObservedDriveFileId_ConflictObservedDriveVersion");

        var modelOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"project-document-model-{Guid.NewGuid():N}").Options;
        await using (var modelContext = new AppDbContext(modelOptions))
        {
            var document = modelContext.Model.FindEntityType(typeof(ProjectDocument))!;
            var folder = modelContext.Model.FindEntityType(typeof(ProjectDriveFolder))!;
            AssertRowVersion(document, nameof(ProjectDocument.RowVersion));
            AssertRowVersion(folder, nameof(ProjectDriveFolder.RowVersion));
        }

        var migration = new AddProjectDocumentDriveSync();
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(AddProjectDocumentDriveSync).GetMethod("Up", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [migrationBuilder]);
        var operations = migrationBuilder.Operations;
        var documentTable = operations.OfType<CreateTableOperation>()
            .Single(operation => operation.Name == "project_documents");
        var folderTable = operations.OfType<CreateTableOperation>()
            .Single(operation => operation.Name == "project_drive_folders");
        AssertSqlServerRowVersion(documentTable, "RowVersion");
        AssertSqlServerRowVersion(folderTable, "RowVersion");
        var migrationIndexes = operations.OfType<CreateIndexOperation>().ToDictionary(index => index.Name);
        sqliteIndexes.Should().OnlyContain(name => migrationIndexes.ContainsKey(name));
        migrationIndexes["IX_project_documents_DriveFileId"].IsUnique.Should().BeTrue();
        migrationIndexes["IX_project_documents_OperationalProjectId_SourceModule_SourceEntityType_SourceSlot_SourceRecordId_LocalPath"].IsUnique.Should().BeTrue();
        migrationIndexes["IX_project_documents_ConflictWithDocumentId_ConflictObservedDriveFileId_ConflictObservedDriveVersion"].IsUnique.Should().BeTrue();
    }

    [Fact]
    public async Task Upload_FollowsTheProjectDocumentLimitSetInSettings()
    {
        const string settingsPath = "/api/site-settings/upload-limits/projectDocuments";
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var original = await ReadJsonAsync(await Client.GetAsync(settingsPath));
        // Default keeps today's 100 MB behaviour; the ceiling is the storage limit.
        SiteSettings.DefaultProjectDocumentMaxFileSizeMb.Should().Be(100);
        original.GetProperty("maxAllowedFileSizeMb").GetInt32().Should().Be(100);
        var originalMb = original.GetProperty("maxFileSizeMb").GetInt32();
        var projectId = await CreateProjectAsync();
        try
        {
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 101 }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 1 })).EnsureSuccessStatusCode();

            // Project staff read the limit without settings permission.
            await AuthenticateAsAsync("PM");
            (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
                .GetProperty("maxFileSizeMb").GetInt32().Should().Be(1);

            await AuthenticateAsAsync("SUPER_ADMIN");
            using var tooLarge = CreateUploadContent("ConstructionAcceptance", "ho-so-nghiem-thu.pdf", new byte[2 * 1024 * 1024]);
            var refused = await SendUploadAsync(projectId, tooLarge);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should()
                .Contain("ho-so-nghiem-thu.pdf").And.Contain("vượt giới hạn 1 MB");
            (await CountDocumentsAsync(projectId)).Should().Be(0);

            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 3 })).EnsureSuccessStatusCode();
            await AuthenticateAsAsync("SUPER_ADMIN");
            using var allowed = CreateUploadContent("ConstructionAcceptance", "ho-so-nghiem-thu.pdf", new byte[2 * 1024 * 1024]);
            (await SendUploadAsync(projectId, allowed)).StatusCode.Should().Be(HttpStatusCode.Created);
        }
        finally
        {
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = originalMb })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task MaterialSampleFile_SurvivesADriveFailureAndAReplayWithoutASecondCopy()
    {
        await AuthenticateAsAsync("SUPER_ADMIN");
        var projectId = await CreateProjectAsync();
        await WithDbAsync(async db =>
        {
            var phone = TestDataSeeder.BusinessRolePhonesByCode["SITE_COMMANDER"];
            var userId = await db.Users.Where(user => user.PhoneNumber == phone).Select(user => user.Id).SingleAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = userId,
                Position = "SITE_COMMANDER",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            });
            await db.SaveChangesAsync();
        });

        await AuthenticateAsAsync("SITE_COMMANDER");
        var samples = $"/api/operational-projects/{projectId}/construction/material-samples";
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        using var create = new HttpRequestMessage(HttpMethod.Post, samples)
        {
            Content = JsonContent.Create(new
            {
                lines = new[]
                {
                    new
                    {
                        name = "Thép cuộn D16",
                        specification = "CB400-V",
                        brand = "Hòa Phát",
                        origin = "Việt Nam",
                        supplier = "Công ty Thép Miền Nam",
                        usageLocation = "Cột tầng 3",
                        plannedSubmitDate = today,
                    },
                },
            }),
        };
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var createdResponse = await Client.SendAsync(create);
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created, await createdResponse.Content.ReadAsStringAsync());
        var created = await ReadJsonAsync(createdResponse);
        var slipUrl = $"{samples}/{created.GetProperty("id").GetInt32()}";

        var key = Guid.NewGuid().ToString();
        async Task<JsonElement> SubmitAsync()
        {
            var file = new ByteArrayContent(PdfBytes);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            using var submit = new HttpRequestMessage(HttpMethod.Post, $"{slipUrl}/submit")
            {
                Content = new MultipartFormDataContent
                {
                    { new StringContent(created.GetProperty("rowVersion").GetString()!), "rowVersion" },
                    { new StringContent(today), "submittedDate" },
                    { new StringContent("Owner"), "recipient" },
                    { new StringContent(today), "needByDate" },
                    { file, "files", "chung-chi.pdf" },
                },
            };
            submit.Headers.Add("Idempotency-Key", key);
            var response = await Client.SendAsync(submit);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return await ReadJsonAsync(response);
        }
        var submitted = await SubmitAsync();
        await SubmitAsync();

        var documentId = await WithDbAsync(async db =>
        {
            var documents = await db.ProjectDocuments.Where(item => item.OperationalProjectId == projectId).ToListAsync();
            var filed = documents.Should().ContainSingle(item => item.SourceEntityType == nameof(MaterialSampleFile)).Subject;
            foreach (var other in await db.ProjectDocuments.Where(item => item.Id != filed.Id).ToListAsync())
                other.NextSyncAttemptAt = DateTime.UtcNow.AddDays(1);
            await db.SaveChangesAsync();
            return filed.Id;
        });
        var driveFiles = factory.DriveFileCount;
        factory.FailDriveUploadFor(documentId);
        using (var scope = Factory.Services.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                .ProcessNextOutboundAsync()).Should().BeTrue();
        var failed = await LoadDocumentAsync(documentId);
        failed.SyncStatus.Should().Be(ProjectDocumentSyncStatus.Pending);
        failed.SyncError.Should().NotBeNullOrWhiteSpace();

        await AuthenticateAsAsync("SUPER_ADMIN");
        (await Client.PostAsync($"/api/operational-projects/{projectId}/documents/{documentId}/retry", null))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        // Drive is back: the fake keeps failing a document until another one is named.
        factory.FailDriveUploadFor(0);
        using (var scope = Factory.Services.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<IProjectDriveSyncProcessor>()
                .ProcessNextOutboundAsync()).Should().BeTrue();
        (await LoadDocumentAsync(documentId)).SyncStatus.Should().Be(ProjectDocumentSyncStatus.Synced);
        factory.DriveFileCount.Should().Be(driveFiles + 1);

        // The slip still owns its file: the sync must not have removed the copy on the server.
        await AuthenticateAsAsync("SITE_COMMANDER");
        var round = submitted.GetProperty("rounds")[0];
        var download = await Client.GetAsync(
            $"{slipUrl}/rounds/{round.GetProperty("id").GetInt32()}/files/{round.GetProperty("files")[0].GetProperty("id").GetInt32()}");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync()).Should().Equal(PdfBytes);
    }

    private async Task AuthenticateAsAsync(string role) =>
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task<int> CreateProjectAsync(int? ownerUserId = null)
    {
        var projectId = await WithDbAsync(async db =>
        {
            var ownerId = ownerUserId ?? await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.SuperAdminPhone)
                .Select(user => user.Id)
                .SingleAsync();
            var customer = new Customer
            {
                Name = $"Document customer {Guid.NewGuid():N}",
                Type = CustomerType.Company,
                SourceCode = "referral",
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-DOC-{Guid.NewGuid():N}"[..30],
                Name = "Project document integration",
                CustomerId = customer.Id,
                ProjectManagerUserId = ownerId,
                CreatedByUserId = ownerId,
                UpdatedByUserId = ownerId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });
        projectIdsToClean.Add(projectId);
        return projectId;
    }

    private async Task<ProjectDocument> AddDocumentAsync(
        int projectId,
        ProjectDocumentCategory category,
        ProjectDocumentOrigin origin = ProjectDocumentOrigin.Nicon,
        ProjectDocumentSyncStatus syncStatus = ProjectDocumentSyncStatus.Pending,
        int syncAttemptCount = 0,
        DateTime? nextSyncAttemptAt = null,
        ProjectDocumentConflictState conflictState = ProjectDocumentConflictState.None,
        long? conflictWithDocumentId = null)
    {
        var fileName = $"{Guid.NewGuid():N}.pdf";
        var localPath = $"/files/project-documents/{projectId}/{fileName}";
        var fullPath = FullPath(localPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, PdfBytes);
        var document = await WithDbAsync(async db =>
        {
            var entity = new ProjectDocument
            {
                OperationalProjectId = projectId,
                Category = category,
                SourceModule = ProjectDocumentSourceModule.General,
                SourceType = origin == ProjectDocumentOrigin.GoogleDrive
                    ? ProjectDocumentSourceType.GoogleDriveImport
                    : ProjectDocumentSourceType.ManualUpload,
                LocalPath = localPath,
                OriginalFileName = "document.pdf",
                ContentType = "application/pdf",
                Size = PdfBytes.Length,
                Sha256 = Convert.ToHexString(SHA256.HashData(PdfBytes)).ToLowerInvariant(),
                Origin = origin,
                Generation = 1,
                DesiredOperation = syncStatus == ProjectDocumentSyncStatus.Synced
                    ? ProjectDocumentDesiredOperation.None
                    : ProjectDocumentDesiredOperation.Upsert,
                SyncStatus = syncStatus,
                SyncAttemptCount = syncAttemptCount,
                NextSyncAttemptAt = nextSyncAttemptAt ?? DateTime.UtcNow,
                ConflictState = conflictState,
                ConflictWithDocumentId = conflictWithDocumentId,
                DriveFileId = origin == ProjectDocumentOrigin.GoogleDrive ? $"drive-{Guid.NewGuid():N}" : null,
                DriveFolderId = origin == ProjectDocumentOrigin.GoogleDrive ? "folder-import" : null,
            };
            db.ProjectDocuments.Add(entity);
            await db.SaveChangesAsync();
            return entity;
        });
        return document;
    }

    private Task<ProjectDocument> LoadDocumentAsync(long id) => WithDbAsync(async db =>
        await db.ProjectDocuments.AsNoTracking().SingleAsync(document => document.Id == id));

    private Task<int> CountDocumentsAsync(int projectId) => WithDbAsync(async db =>
        await db.ProjectDocuments.CountAsync(document => document.OperationalProjectId == projectId));

    private static MultipartFormDataContent CreateUploadContent(
        string category, string fileName, byte[] content)
    {
        var multipart = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        multipart.Add(file, "file", fileName);
        multipart.Add(new StringContent(category), "category");
        multipart.Add(new StringContent("General"), "sourceModule");
        return multipart;
    }

    private async Task<HttpResponseMessage> SendUploadAsync(
        int projectId,
        MultipartFormDataContent content)
    {
        using var request = CreateUploadRequest(
            projectId, content, $"project-upload-{Guid.NewGuid():N}");
        return await Client.SendAsync(request);
    }

    private static HttpRequestMessage CreateUploadRequest(
        int projectId,
        MultipartFormDataContent content,
        string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/documents")
        { Content = content };
        request.Headers.Add("Idempotency-Key", key);
        return request;
    }

    private string FullPath(string localPath)
    {
        var environment = Factory.Services.GetRequiredService<IWebHostEnvironment>();
        return Path.Combine(environment.ContentRootPath, "wwwroot",
            localPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
    }

    private string[] ProjectFiles(int projectId)
    {
        var directory = Path.GetDirectoryName(FullPath($"/files/project-documents/{projectId}/placeholder"))!;
        return Directory.Exists(directory) ? Directory.GetFiles(directory) : [];
    }

    private static DocumentSnapshot Snapshot(ProjectDocument document) => new(
        document.OperationalProjectId,
        document.Category,
        document.Generation,
        document.DesiredOperation,
        document.SyncStatus,
        document.SyncAttemptCount,
        document.SyncError,
        document.NextSyncAttemptAt,
        document.ConflictState,
        document.ConflictWithDocumentId,
        document.DeletedAt,
        document.LocalPath);

    private static void AssertRowVersion(IEntityType entity, string propertyName)
    {
        var property = entity.FindProperty(propertyName)!;
        property.IsConcurrencyToken.Should().BeTrue();
        property.ValueGenerated.Should().Be(ValueGenerated.OnAddOrUpdate);
    }

    private static void AssertSqlServerRowVersion(CreateTableOperation table, string columnName)
    {
        var column = table.Columns.Single(item => item.Name == columnName);
        column.ColumnType.Should().Be("rowversion");
        column.IsRowVersion.Should().BeTrue();
        column.IsNullable.Should().BeFalse();
    }

    private static void AssertProblemDetails(JsonElement body, HttpStatusCode statusCode)
    {
        body.GetProperty("status").GetInt32().Should().Be((int)statusCode);
        body.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
        body.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }

    public void Dispose()
    {
        foreach (var projectId in projectIdsToClean)
        {
            var directory = Path.GetDirectoryName(FullPath($"/files/project-documents/{projectId}/placeholder"))!;
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        Client.Dispose();
    }

    private sealed record DocumentSnapshot(
        int OperationalProjectId,
        ProjectDocumentCategory Category,
        long Generation,
        ProjectDocumentDesiredOperation DesiredOperation,
        ProjectDocumentSyncStatus SyncStatus,
        int SyncAttemptCount,
        string? SyncError,
        DateTime? NextSyncAttemptAt,
        ProjectDocumentConflictState ConflictState,
        long? ConflictWithDocumentId,
        DateTime? DeletedAt,
        string LocalPath);
}

public class OperationalProjectDocumentsWebApplicationFactory : NihomeWebApplicationFactory
{
    private readonly string databasePath = Path.Combine(
        Path.GetTempPath(), $"nihome-project-documents-{Guid.NewGuid():N}.db");
    private readonly InMemoryGoogleDriveAdapter driveAdapter = new();
    private readonly AuditLogQueue testQueue = new();

    public List<AuditLogEntry> ReadDownloads()
    {
        var entries = new List<AuditLogEntry>();
        while (testQueue.Channel.Reader.TryRead(out var entry))
            if (entry.Action == "project-document.download") entries.Add(entry);
        return entries;
    }


    public IReadOnlyList<string> DriveViewers(string folderId) => driveAdapter.Viewers(folderId);

    public GoogleDriveOptions DriveOptions { get; } = new()
    { Enabled = true, InstanceId = "integration-tests", RootFolderId = "root" };
    public bool CorruptDownloads { get => driveAdapter.CorruptDownloads; set => driveAdapter.CorruptDownloads = value; }
    public int DriveFileCount => driveAdapter.ActiveFileCount;

    /// <summary>What a person does in Drive: move a file to the trash, or restore it.</summary>
    public void SetDriveTrashed(string fileId, bool trashed) => driveAdapter.SetTrashed(fileId, trashed);

    public void MoveDriveFolderOutsideRoot(string folderId) => driveAdapter.MoveFolderOutsideRoot(folderId);

    public void FailDriveUploadFor(long documentId) =>
        driveAdapter.FailUploadFor($"project-document:{documentId}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            foreach (var descriptor in services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService) &&
                descriptor.ImplementationType == typeof(ProjectDriveSyncService)).ToList())
                services.Remove(descriptor);
            var driveOptions = DriveOptions;
            // Isolate this fixture from the background audit writer.
            services.RemoveAll<IAuditLogger>();
            services.AddScoped<IAuditLogger>(provider =>
                ActivatorUtilities.CreateInstance<AuditLogger>(provider, testQueue));
            services.RemoveAll<IGoogleDriveSettingsStore>();
            services.AddSingleton<IGoogleDriveSettingsStore>(new ConfiguredSettingsStore(driveOptions));
            services.RemoveAll<IGoogleDriveAdapter>();
            services.AddSingleton<IGoogleDriveAdapter>(driveAdapter);
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            }.ToString();
            services.AddScoped<AppDbContext>(_ => new SqliteAppDbContext(
                new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite(connectionString)
                    .AddInterceptors(new TestRowVersionInterceptor())
                    .Options));

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureCreated();
            TestDataSeeder.Seed(db);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        if (File.Exists(databasePath)) File.Delete(databasePath);
        if (File.Exists(databasePath + "-shm")) File.Delete(databasePath + "-shm");
        if (File.Exists(databasePath + "-wal")) File.Delete(databasePath + "-wal");
    }

    private sealed class SqliteAppDbContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
            {
                property.SetColumnType(null);
                if (property.IsConcurrencyToken && property.ClrType == typeof(byte[]))
                    property.ValueGenerated = ValueGenerated.Never;
            }
        }
    }

    private sealed class ConfiguredSettingsStore(GoogleDriveOptions options) : IGoogleDriveSettingsStore
    {
        public Task<GoogleDriveOptions> GetRuntimeAsync(CancellationToken ct = default) =>
            Task.FromResult(options);

        public Task<GoogleDriveAdminConfigurationResponse> GetAdminAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<GoogleDriveAdminConfigurationResponse> UpdateAsync(
            UpdateGoogleDriveConfigurationRequest request,
            int updatedByUserId,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task SaveRefreshTokenAsync(
            string refreshToken,
            string? accountEmail,
            int connectedByUserId,
            string expectedConfigurationVersion,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task ClearRefreshTokenAsync(
            int updatedByUserId,
            string expectedConfigurationVersion,
            CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class InMemoryGoogleDriveAdapter : IGoogleDriveAdapter
    {
        private readonly ConcurrentDictionary<string, DriveEntry> files = new();
        private readonly ConcurrentDictionary<string, (string Name, string? ParentId)> foldersById = new()
        {
            ["root"] = ("root", null),
        };

        public void SetTrashed(string fileId, bool trashed) => files[fileId] = files[fileId] with { IsTrashed = trashed };
        public void MoveFolderOutsideRoot(string folderId) =>
            foldersById[folderId] = (foldersById[folderId].Name, null);
        private string? failedReplicaKey;

        public bool CorruptDownloads { get; set; }

        public int ActiveFileCount => files.Count(entry => !entry.Value.IsTrashed);

        public void FailUploadFor(string replicaKey) =>
            Interlocked.Exchange(ref failedReplicaKey, replicaKey);

        private readonly ConcurrentDictionary<string, List<DrivePermission>> permissions = new();

        public IReadOnlyList<string> Viewers(string folderId) =>
            Permissions(folderId).Select(permission => permission.Email!).Order().ToList();

        private List<DrivePermission> Permissions(string folderId) => permissions.GetOrAdd(folderId, _ => []);

        public Task<IReadOnlyList<DrivePermission>> ListPermissionsAsync(string folderId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DrivePermission>>(Permissions(folderId).ToList());

        public Task<DrivePermission> GrantReaderAsync(string folderId, string email, CancellationToken ct = default)
        {
            var permission = new DrivePermission(Guid.NewGuid().ToString("N"), "user", email, "reader");
            Permissions(folderId).Add(permission);
            return Task.FromResult(permission);
        }

        public Task RevokePermissionAsync(string folderId, string permissionId, CancellationToken ct = default)
        {
            Permissions(folderId).RemoveAll(permission => permission.Id == permissionId);
            return Task.CompletedTask;
        }

        public Task<DriveConnection> CheckConnectionAsync(CancellationToken ct = default) => Task.FromResult(
            new DriveConnection("integration@nicon.test", "root", "https://drive.test/root", true, false, false, true));

        public Task<DriveFolder> EnsureFolderPathAsync(IReadOnlyList<string> folderNames, CancellationToken ct = default) =>
            Task.FromResult(Folder(folderNames));

        public Task<DriveFolder> EnsureFolderPathAsync(IReadOnlyList<DriveFolderSegment> folders, CancellationToken ct = default) =>
            Task.FromResult(Folder(folders.Select(folder => folder.Name)));

        public async Task<DriveUpload> UploadAsync(string folderId, long surveyMediaId, string fileName,
            string contentType, Stream content, CancellationToken ct = default) =>
            await UploadAsync(folderId, $"survey:{surveyMediaId}", 1, fileName, contentType, content, ct);

        public async Task<DriveUpload> UploadAsync(string folderId, string replicaKey, long generation,
            string fileName, string contentType, Stream content, CancellationToken ct = default)
        {
            if (string.Equals(
                Interlocked.CompareExchange(ref failedReplicaKey, null, replicaKey),
                replicaKey,
                StringComparison.Ordinal))
                throw new InvalidOperationException("Simulated Drive upload failure.");
            await using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, ct);
            var id = $"file-{Guid.NewGuid():N}";
            var modifiedAt = DateTime.UtcNow;
            files[id] = new DriveEntry(folderId, fileName, contentType, buffer.ToArray(), modifiedAt, false);
            return new DriveUpload(id, "1", modifiedAt, $"https://drive.test/{id}");
        }

        public Task<IReadOnlyList<DriveItem>> ListChildrenAsync(string folderId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DriveItem>>(files
                .Where(entry => entry.Value.FolderId == folderId && !entry.Value.IsTrashed)
                .Select(entry => Item(entry.Key, entry.Value)).ToList());

        public async Task DownloadAsync(string fileId, Stream destination, CancellationToken ct = default)
        {
            if (!files.TryGetValue(fileId, out var entry) || entry.IsTrashed) throw new FileNotFoundException();
            var bytes = entry.Content.ToArray();
            if (CorruptDownloads && bytes.Length > 0) bytes[0] ^= 1;
            await destination.WriteAsync(bytes, ct);
        }

        // Like Drive, folders created here have metadata too.
        public Task<DriveItem?> GetMetadataAsync(string fileId, CancellationToken ct = default) =>
            Task.FromResult(files.TryGetValue(fileId, out var entry)
                ? Item(fileId, entry)
                : foldersById.TryGetValue(fileId, out var folder)
                    ? new DriveItem(fileId, folder.Name, "application/vnd.google-apps.folder", null, "1", DateTime.UtcNow,
                        null, new Dictionary<string, string>(), false, folder.ParentId is string parent ? [parent] : [])
                    : null);

        public Task UpdateFileNameAsync(string fileId, string fileName, CancellationToken ct = default)
        {
            files[fileId] = files[fileId] with { Name = fileName, ModifiedAt = DateTime.UtcNow };
            return Task.CompletedTask;
        }

        public Task MoveAsync(string fileId, string destinationFolderId, CancellationToken ct = default)
        {
            if (files.TryGetValue(fileId, out var entry)) files[fileId] = entry with { FolderId = destinationFolderId };
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string fileId, CancellationToken ct = default)
        {
            if (files.TryGetValue(fileId, out var entry)) files[fileId] = entry with { IsTrashed = true };
            return Task.CompletedTask;
        }

        public Task<bool> PermanentDeleteOwnedAsync(
            DrivePermanentDeleteRequest request,
            CancellationToken ct = default) =>
            throw new NotSupportedException("This document-sync fake does not model permanent ownership checks.");

        private DriveFolder Folder(IEnumerable<string> names)
        {
            var path = new List<string>();
            var parent = "root";
            foreach (var name in names)
            {
                path.Add(name);
                var key = string.Join('/', path);
                var id = $"folder-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant()[..16]}";
                foldersById[id] = (key, parent);
                parent = id;
            }
            return new DriveFolder(parent, $"https://drive.test/folders/{parent}");
        }

        private static DriveItem Item(string id, DriveEntry entry) => new(
            id, entry.Name, entry.ContentType, entry.Content.LongLength, "1", entry.ModifiedAt,
            $"https://drive.test/{id}", new Dictionary<string, string>(), entry.IsTrashed);

        private sealed record DriveEntry(
            string FolderId,
            string Name,
            string ContentType,
            byte[] Content,
            DateTime ModifiedAt,
            bool IsTrashed);
    }
}
