using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.GoogleDrive;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class LockedPdfDriveSyncTests
{
    [Theory]
    [InlineData(false, ProjectDocumentSyncStatus.Missing)]
    [InlineData(true, ProjectDocumentSyncStatus.Damaged)]
    public async Task Reconciliation_preserves_the_only_server_copy_when_Drive_changes(
        bool edited, ProjectDocumentSyncStatus expected)
    {
        using var db = DbContextFactory.Create();
        var project = new OperationalProject { Code = "PJ", Name = "Tower" };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var pdfs = new LockedPdfFixture(db);
        var diary = new SiteDiary { Id = 5, OperationalProjectId = project.Id, DiaryDate = new(2026, 7, 1) };
        using var file = await pdfs.Service.StageAsync(diary, 7, default);
        var copy = db.ProjectDocuments.Local.Single();
        var path = copy.LocalPath;
        copy.DriveFolderId = "folder";
        copy.DriveFileId = "remote";
        copy.DriveVersion = "1";
        copy.DriveModifiedAt = DateTime.UtcNow.AddMinutes(-5);
        copy.SyncStatus = ProjectDocumentSyncStatus.Synced;
        copy.DesiredOperation = ProjectDocumentDesiredOperation.None;
        db.ProjectDriveFolders.Add(new ProjectDriveFolder
        {
            OperationalProjectId = project.Id,
            Category = copy.Category,
            DriveFolderId = "folder",
        });
        await db.SaveChangesAsync();
        file.Keep();

        var drive = new Mock<IGoogleDriveAdapter>();
        var remote = new DriveItem("remote", copy.OriginalFileName, "application/pdf", 3, "2", DateTime.UtcNow,
            "https://drive.test/remote", new Dictionary<string, string>(), false);
        IReadOnlyList<DriveItem> children = edited ? [remote] : [];
        drive.Setup(d => d.ListChildrenAsync("folder", default)).ReturnsAsync(children);
        var settings = new TestGoogleDriveSettingsStore(new GoogleDriveOptions
        {
            Enabled = true,
            InstanceId = "test",
            DeleteWebRecordsOnDriveDelete = true,
        });
        var processor = new ProjectDriveSyncProcessor(db, Mock.Of<IProjectDocumentStorageService>(), drive.Object,
            Mock.Of<IProjectDriveFolderService>(), settings, Mock.Of<IProjectDriveClaimLease>(),
            Mock.Of<IAuditLogger>(), Mock.Of<INotificationService>(), NullLogger<ProjectDriveSyncProcessor>.Instance);

        await processor.ReconcileProjectAsync(project.Id);

        var saved = Assert.Single(db.ProjectDocuments.AsNoTracking());
        Assert.Equal(copy.Id, saved.Id);
        Assert.Equal(path, saved.LocalPath);
        Assert.Null(saved.DeletedAt);
        Assert.Equal(expected, saved.SyncStatus);
        Assert.Equal(ProjectDocumentConflictState.None, saved.ConflictState);
    }
}
