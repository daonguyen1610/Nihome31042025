using Moq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Services.HardDelete;

namespace nihomebackend.tests.Services;

public sealed class ProjectDriveDeletionPlannerTests
{
    private readonly GoogleDriveOptions options = new()
    {
        Enabled = true,
        InstanceId = "nicon-test",
        RootFolderId = "root",
        DeleteDriveFilesOnWebDelete = true,
    };

    [Fact]
    public async Task Plan_DeduplicatesBindingsAndDeletesChildrenBeforeRoot()
    {
        var drive = new Mock<IGoogleDriveAdapter>();
        drive.Setup(item => item.ListDeletionChildrenAsync("root", default)).ReturnsAsync([]);
        var root = Folder("project", "root", ProjectDriveFolderService.CreateProjectIdentity(options.InstanceId, 7));
        var child = Folder("design", "project", ProjectDriveFolderService.CreatePathIdentity(options.InstanceId, 7, "Design"));
        drive.Setup(item => item.GetMetadataAsync("design", default)).ReturnsAsync(child);
        drive.Setup(item => item.GetMetadataAsync("project", default)).ReturnsAsync(root);
        drive.Setup(item => item.ListDeletionChildrenAsync("project", default)).ReturnsAsync([child]);
        drive.Setup(item => item.ListDeletionChildrenAsync("design", default)).ReturnsAsync([]);
        var plan = await ProjectDriveDeletionPlanner.BuildAsync(7, ["design", "design"], drive.Object, options, default);
        Assert.Equal(new[] { "design", "project" }, plan.Select(item => item.ActionIdentifier));
        Assert.Equal(new[] { "project", "root" }, plan.Select(item => item.ExpectedParentId));
        Assert.Equal(new[] { 0, 1 }, plan.Select(item => item.Sequence));
    }

    [Theory]
    [InlineData(false, "nicon-test", "application/vnd.google-apps.folder")]
    [InlineData(true, "foreign-instance", "application/vnd.google-apps.folder")]
    [InlineData(true, "nicon-test", "application/pdf")]
    public async Task Plan_BlocksSharedForeignOrFileContents(bool owned, string instance, string mime)
    {
        var drive = new Mock<IGoogleDriveAdapter>();
        drive.Setup(item => item.ListDeletionChildrenAsync("root", default)).ReturnsAsync([]);
        var root = Folder("project", "root", ProjectDriveFolderService.CreateProjectIdentity(options.InstanceId, 7));
        var child = Folder("foreign", "project", ProjectDriveFolderService.CreatePathIdentity(instance, 7, "Design"))
            with
        { IsOwnedByMe = owned, MimeType = mime };
        drive.Setup(item => item.GetMetadataAsync("project", default)).ReturnsAsync(root);
        drive.Setup(item => item.ListDeletionChildrenAsync("project", default)).ReturnsAsync([child]);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            ProjectDriveDeletionPlanner.BuildAsync(7, ["project"], drive.Object, options, default));
        drive.Verify(item => item.PermanentDeleteOwnedAsync(It.IsAny<DrivePermanentDeleteRequest>(), default), Times.Never);
    }

    [Theory]
    [InlineData(true, true, "nicon-test", "1", true)]
    [InlineData(false, true, "nicon-test", "1", false)]
    [InlineData(false, true, "nicon-test", "1", true, true)]
    [InlineData(true, false, "nicon-test", "1", false)]
    [InlineData(true, true, "foreign", "1", false)]
    [InlineData(true, true, "nicon-test", "2", false)]
    public async Task Plan_OnlyPurgesVerifiedReplicasThatAreTrashedOrLockedPdfs(
        bool trashed, bool known, string instance, string generation, bool allowed, bool lockedPdf = false)
    {
        var drive = new Mock<IGoogleDriveAdapter>();
        var root = Folder("project", "root", ProjectDriveFolderService.CreateProjectIdentity(options.InstanceId, 7));
        var replica = new DriveItem("deleted-file", "NICON nghiệm thu.pdf", "application/pdf", 10, "1",
            null, null, new Dictionary<string, string>
            {
                ["niconInstance"] = instance,
                ["niconReplicaKey"] = "project-document:42",
                ["niconGeneration"] = generation,
            }, trashed, [root.Id], true, true);
        drive.Setup(item => item.GetMetadataAsync(root.Id, default)).ReturnsAsync(root);
        drive.Setup(item => item.ListDeletionChildrenAsync("root", default)).ReturnsAsync([]);
        drive.Setup(item => item.ListDeletionChildrenAsync(root.Id, default)).ReturnsAsync([replica]);
        var deleted = new Dictionary<string, long>();
        if (known) deleted["project-document:42"] = 1;
        var lockedReplicas = new HashSet<string> { lockedPdf ? "project-document:42" : "project-document:43" };
        var build = () => ProjectDriveDeletionPlanner.BuildAsync(
            7, [root.Id], drive.Object, options, default, deleted, lockedReplicas);
        if (!allowed)
        {
            await Assert.ThrowsAnyAsync<Exception>(build);
            return;
        }
        var plan = await build();
        Assert.Equal(new[] { "deleted-file", "project" }, plan.Select(item => item.ActionIdentifier));
        Assert.Equal(HardDeleteItemKind.DriveFile, plan[0].Kind);
        Assert.Equal(root.Id, plan[0].ExpectedParentId);
        Assert.Equal("1", plan[0].ExpectedAppProperties!["niconGeneration"]);
    }

    [Fact]
    public async Task Plan_OfflineWithBindings_RequiresConnection()
    {
        options.Enabled = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProjectDriveDeletionPlanner.BuildAsync(
            7, ["project"], Mock.Of<IGoogleDriveAdapter>(), options, default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Plan_MissingBinding_FindsRemainingRootOrTreatsMissingTreeAsSuccess(bool rootSurvives)
    {
        var drive = new Mock<IGoogleDriveAdapter>();
        var root = Folder("project", "root", ProjectDriveFolderService.CreateProjectIdentity(options.InstanceId, 7));
        drive.Setup(item => item.GetMetadataAsync("missing-category", default)).ReturnsAsync((DriveItem?)null);
        drive.Setup(item => item.ListDeletionChildrenAsync("root", default))
            .ReturnsAsync(rootSurvives ? [root] : []);
        drive.Setup(item => item.ListDeletionChildrenAsync("project", default)).ReturnsAsync([]);
        var plan = await ProjectDriveDeletionPlanner.BuildAsync(7, ["missing-category"], drive.Object, options, default);
        Assert.Equal(rootSurvives ? new[] { "project" } : [], plan.Select(item => item.ActionIdentifier));
    }

    [Fact]
    public async Task ProjectPlan_WebToDriveDeleteDisabled_UnlinksAndPreservesDriveTree()
    {
        using var db = DbContextFactory.Create();
        var project = new OperationalProject
        {
            Code = "PJ-DRIVE-PRESERVE",
            Name = "NICON văn phòng",
            CustomerId = 10,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.ProjectDriveFolders.Add(new ProjectDriveFolder
        {
            OperationalProjectId = project.Id,
            Category = ProjectDocumentCategory.DesignBasic,
            DriveFolderId = "design-folder",
        });
        await db.SaveChangesAsync();
        var preservingOptions = new GoogleDriveOptions
        {
            Enabled = true,
            InstanceId = options.InstanceId,
            RootFolderId = options.RootFolderId,
            DeleteDriveFilesOnWebDelete = false,
        };
        var drive = new Mock<IGoogleDriveAdapter>();
        var plans = new ProjectHardDeletePlanService(
            db, drive.Object, new TestGoogleDriveSettingsStore(preservingOptions), Mock.Of<IHardDeleteFileService>());

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.DoesNotContain(plan.Items, item =>
            item.Kind is HardDeleteItemKind.DriveFile or HardDeleteItemKind.DriveFolder);
        Assert.Equal(DeletionImpactActions.Unlink,
            plan.Impact.Items.Single(item => item.Key == "operations.driveFolders").Action);
        drive.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProjectPlan_DocumentNeverSyncedToDrive_DeletesItsLocalFileWithTheProject()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-LOCAL-DOC");
        await AddDocumentAsync(db, project.Id, "/files/project-documents/local-only.pdf",
            ProjectDocumentSyncStatus.Pending, driveFileId: null);
        var plans = CreatePlans(db);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.True(plan.Impact.CanDelete);
        Assert.Contains(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == "/files/project-documents/local-only.pdf");
        Assert.DoesNotContain(plan.Impact.Items, item => item.Key == "operations.pendingDocuments");
    }

    [Fact]
    public async Task ProjectPlan_DocumentWithDriveReplica_StillBlocksWhenDriveFilesAreDeletedWithTheRecord()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-SYNCED-DOC");
        await AddDocumentAsync(db, project.Id, "/files/project-documents/synced.pdf",
            ProjectDocumentSyncStatus.Synced, driveFileId: "drive-file");
        var plans = CreatePlans(db, deleteDriveFiles: true);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.False(plan.Impact.CanDelete);
        Assert.Equal(DeletionImpactActions.Block,
            plan.Impact.Items.Single(item => item.Key == "operations.pendingDocuments").Action);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile);
    }

    [Fact]
    public async Task ProjectPlan_SyncedDocument_DriveCopyKeptBySetting_DeletesItsLocalFile()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-SYNCED-KEPT");
        await AddDocumentAsync(db, project.Id, "/files/project-documents/synced-kept.pdf",
            ProjectDocumentSyncStatus.Synced, driveFileId: "drive-file");
        var plans = CreatePlans(db, deleteDriveFiles: false);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.True(plan.Impact.CanDelete);
        Assert.Contains(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == "/files/project-documents/synced-kept.pdf");
        Assert.DoesNotContain(plan.Items, item =>
            item.Kind is HardDeleteItemKind.DriveFile or HardDeleteItemKind.DriveFolder);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProjectPlan_MissingDocument_GoesWithTheProjectAndWarnsAboutTheLastCopy(bool deleteDriveFiles)
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-MISSING-DOC");
        await AddDocumentAsync(db, project.Id, "/files/project-documents/missing.pdf",
            ProjectDocumentSyncStatus.Missing, driveFileId: "gone-from-drive");
        var plans = CreatePlans(db, deleteDriveFiles);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.True(plan.Impact.CanDelete);
        Assert.Contains(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == "/files/project-documents/missing.pdf");
        var warning = Assert.Single(plan.Impact.Items, item => item.Key == "operations.missingDriveDocuments");
        Assert.Equal(DeletionImpactActions.Delete, warning.Action);
        Assert.Equal("missing.pdf", Assert.Single(warning.Examples));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ProjectPlan_DamagedDocument_FollowsTheDriveSetting(bool deleteDriveFiles, bool canDelete)
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-DAMAGED-DOC");
        await AddDocumentAsync(db, project.Id, "/files/project-documents/damaged.pdf",
            ProjectDocumentSyncStatus.Damaged, driveFileId: "drive-file");
        var plans = CreatePlans(db, deleteDriveFiles);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.Equal(canDelete, plan.Impact.CanDelete);
    }

    [Fact]
    public async Task ProjectPlan_SyncedDocumentWithoutServerCopy_DoesNotBlockWhenDriveIsKept()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-NO-LOCAL");
        await AddDocumentAsync(db, project.Id, localPath: "", ProjectDocumentSyncStatus.Synced,
            driveFileId: "drive-file", fileName: "uploaded.pdf");
        var plans = CreatePlans(db, deleteDriveFiles: false);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.True(plan.Impact.CanDelete);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile);
    }

    [Fact]
    public async Task ProjectPlan_ProcessingDocument_BlocksEvenWhenDriveIsKept()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-PROCESSING-DOC");
        await AddDocumentAsync(db, project.Id, "/files/project-documents/processing.pdf",
            ProjectDocumentSyncStatus.Processing, driveFileId: null);
        var plans = CreatePlans(db);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.False(plan.Impact.CanDelete);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile);
    }

    [Fact]
    public async Task ProjectPlan_SurveyFiles_DeleteWithTheProject_AndTheDriveFolderIsUnlinkedWhenDriveIsKept()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-SURVEY-FILES");
        var survey = new Survey
        {
            Code = "SV-PJ-FILES",
            Location = "Site",
            SurveyDate = DateTime.UtcNow,
            OperationalProjectId = project.Id,
            DriveFolderId = "survey-folder",
        };
        db.Surveys.Add(survey);
        await db.SaveChangesAsync();
        db.SurveyMedia.Add(new SurveyMedia
        {
            SurveyId = survey.Id,
            OriginalFileName = "site.jpg",
            StoredFileName = "stored.jpg",
            ContentType = "image/jpeg",
            Extension = ".jpg",
            Size = 10,
            RelativePath = $"/files/survey-media/{survey.Id}/stored.jpg",
        });
        await db.SaveChangesAsync();
        // Only an archived survey goes with its project (002-crm-sales FR-052).
        survey.ArchivedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var plans = CreatePlans(db);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.True(plan.Impact.CanDelete);
        Assert.Contains(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == $"/files/survey-media/{survey.Id}/stored.jpg");
        Assert.Equal(DeletionImpactActions.Delete,
            plan.Impact.Items.Single(item => item.Key == "operations.surveyMedia").Action);
        Assert.Equal(DeletionImpactActions.Unlink,
            plan.Impact.Items.Single(item => item.Key == "operations.surveyDriveFolders").Action);

        var withDriveDelete = (await CreatePlans(db, deleteDriveFiles: true).ForOperationalProjectAsync(project.Id))!;
        Assert.False(withDriveDelete.Impact.CanDelete);
        Assert.Equal(DeletionImpactActions.Block,
            withDriveDelete.Impact.Items.Single(item => item.Key == "operations.surveyDriveFolders").Action);
    }

    [Fact]
    public async Task ProjectPlan_SyncingSurveyMedia_BlocksTheDelete()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-SURVEY-SYNCING");
        var survey = new Survey
        {
            Code = "SV-PJ-SYNC",
            Location = "Site",
            SurveyDate = DateTime.UtcNow,
            OperationalProjectId = project.Id,
        };
        db.Surveys.Add(survey);
        await db.SaveChangesAsync();
        db.SurveyMedia.Add(new SurveyMedia
        {
            SurveyId = survey.Id,
            OriginalFileName = "syncing.jpg",
            StoredFileName = "syncing.jpg",
            ContentType = "image/jpeg",
            Extension = ".jpg",
            Size = 10,
            RelativePath = $"/files/survey-media/{survey.Id}/syncing.jpg",
            SyncStatus = SurveyMediaSyncStatus.Processing,
        });
        await db.SaveChangesAsync();
        var plans = CreatePlans(db);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.False(plan.Impact.CanDelete);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile);
    }

    [Fact]
    public async Task ProjectPlan_LocalFileSharedWithAnotherProject_StillBlocksTheDelete()
    {
        using var db = DbContextFactory.Create();
        var project = await SeedProjectAsync(db, "PJ-SHARED-DOC");
        var other = await SeedProjectAsync(db, "PJ-OTHER-DOC");
        const string sharedPath = "/files/project-documents/shared.pdf";
        await AddDocumentAsync(db, project.Id, sharedPath, ProjectDocumentSyncStatus.Pending, driveFileId: null);
        await AddDocumentAsync(db, other.Id, sharedPath, ProjectDocumentSyncStatus.Pending, driveFileId: null);
        var plans = CreatePlans(db);

        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;

        Assert.False(plan.Impact.CanDelete);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile);
    }

    [Fact]
    public async Task DurableProjectDelete_ResumesAfterChildDeletedAndFinalizesRoot()
    {
        using var db = DbContextFactory.Create();
        var project = new OperationalProject { Code = "PJ-DRIVE-DELETE", Name = "NICON nhà mẫu", CustomerId = 10 };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var root = Folder("project", "root", ProjectDriveFolderService.CreateProjectIdentity(options.InstanceId, project.Id));
        var child = Folder("design", "project", ProjectDriveFolderService.CreatePathIdentity(options.InstanceId, project.Id, "Design"));
        db.ProjectDriveFolders.Add(new ProjectDriveFolder
        {
            OperationalProjectId = project.Id,
            Category = ProjectDocumentCategory.DesignBasic,
            DriveFolderId = child.Id
        });
        await db.SaveChangesAsync();
        var drive = new Mock<IGoogleDriveAdapter>();
        drive.Setup(item => item.ListDeletionChildrenAsync("root", default)).ReturnsAsync([]);
        var deletedDocument = new ProjectDocument
        {
            OperationalProjectId = project.Id,
            OriginalFileName = "NICON-nghiem-thu.pdf",
            SyncStatus = ProjectDocumentSyncStatus.Deleted,
            DesiredOperation = ProjectDocumentDesiredOperation.None,
            Generation = 1,
        };
        db.ProjectDocuments.Add(deletedDocument);
        await db.SaveChangesAsync();
        var replica = new DriveItem("deleted-file", deletedDocument.OriginalFileName, "application/pdf", 10,
            "1", null, null, new Dictionary<string, string>
            {
                ["niconInstance"] = options.InstanceId,
                ["niconReplicaKey"] = ProjectDriveSyncProcessor.ReplicaKey(deletedDocument.Id),
                ["niconGeneration"] = "1",
            }, true, [child.Id], true, true);
        var remote = new Dictionary<string, DriveItem>
        {
            [root.Id] = root,
            [child.Id] = child,
            [replica.Id] = replica,
        };
        drive.Setup(item => item.GetMetadataAsync(It.IsAny<string>(), default))
            .ReturnsAsync((string id, CancellationToken _) => remote.GetValueOrDefault(id));
        drive.Setup(item => item.ListDeletionChildrenAsync("project", default)).ReturnsAsync([child]);
        drive.Setup(item => item.ListDeletionChildrenAsync("design", default)).ReturnsAsync([replica]);
        var attempts = 0;
        drive.Setup(item => item.PermanentDeleteOwnedAsync(It.IsAny<DrivePermanentDeleteRequest>(), default))
            .Returns((DrivePermanentDeleteRequest request, CancellationToken _) =>
            {
                if (request.FileId == replica.Id) Assert.True(request.RequireTrashed);
                if (request.FileId == root.Id && ++attempts == 1) throw new IOException("Drive unavailable");
                remote.Remove(request.FileId);
                return Task.FromResult(true);
            });
        var plans = new ProjectHardDeletePlanService(db, drive.Object, new TestGoogleDriveSettingsStore(options), Mock.Of<IHardDeleteFileService>());
        var plan = (await plans.ForOperationalProjectAsync(project.Id))!;
        Assert.True(plan.Impact.CanDelete);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.HasAsync(It.IsAny<int>(), It.IsAny<string>(), default)).ReturnsAsync(true);
        var handler = new OperationalProjectHardDeleteHandler(db, plans,
            Mock.Of<IProjectDocumentStagingService>(), permissions.Object);
        var operations = new HardDeleteOperationService(db, Mock.Of<IHardDeleteFileService>(), drive.Object,
            new HardDeleteResourceHandlerRegistry([handler]), NullLogger<HardDeleteOperationService>.Instance);
        var operation = await operations.CreateAsync(new CreateHardDeleteOperationRequest(
            EntityTypes.OperationalProject, project.Id.ToString(), project.Name,
            plan.Impact.PlanToken, project.Code, "7", plan.Items));
        var interrupted = await operations.ProcessAsync(operation.OperationId);
        Assert.NotEqual(HardDeleteOperationStatus.Completed, interrupted.Status);
        Assert.False(remote.ContainsKey(replica.Id));
        Assert.False(remote.ContainsKey(child.Id));
        Assert.True(await db.OperationalProjects.AnyAsync(item => item.Id == project.Id));
        var completed = await operations.ProcessAsync(operation.OperationId);
        Assert.Equal(HardDeleteOperationStatus.Completed, completed.Status);
        Assert.Empty(remote);
        Assert.False(await db.OperationalProjects.AnyAsync(item => item.Id == project.Id));
    }

    private ProjectHardDeletePlanService CreatePlans(AppDbContext db, bool deleteDriveFiles = false)
    {
        var preservingOptions = new GoogleDriveOptions
        {
            Enabled = true,
            InstanceId = options.InstanceId,
            RootFolderId = options.RootFolderId,
            DeleteDriveFilesOnWebDelete = deleteDriveFiles,
        };
        var files = new Mock<IHardDeleteFileService>();
        files.Setup(item => item.ValidateManagedPath(It.IsAny<string>())).Returns((string path) => path);
        return new ProjectHardDeletePlanService(
            db, Mock.Of<IGoogleDriveAdapter>(), new TestGoogleDriveSettingsStore(preservingOptions), files.Object);
    }

    private static async Task<OperationalProject> SeedProjectAsync(AppDbContext db, string code)
    {
        var project = new OperationalProject { Code = code, Name = "NICON " + code, CustomerId = 10 };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    private static async Task AddDocumentAsync(
        AppDbContext db, int projectId, string localPath, ProjectDocumentSyncStatus status, string? driveFileId,
        string? fileName = null)
    {
        db.ProjectDocuments.Add(new ProjectDocument
        {
            OperationalProjectId = projectId,
            LocalPath = localPath,
            OriginalFileName = fileName ?? Path.GetFileName(localPath),
            ContentType = "application/pdf",
            Sha256 = new string('a', 64),
            SyncStatus = status,
            DriveFileId = driveFileId,
        });
        await db.SaveChangesAsync();
    }

    private static DriveItem Folder(string id, string parent, IReadOnlyDictionary<string, string> properties) =>
        new(id, id, "application/vnd.google-apps.folder", null, "1", null, null, properties,
            false, [parent], true, true);
}
