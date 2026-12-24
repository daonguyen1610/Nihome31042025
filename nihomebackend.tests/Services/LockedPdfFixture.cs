using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;

namespace nihomebackend.tests.Services;

internal sealed class LockedPdfFixture
{
    private readonly AppDbContext db;
    public Mock<IBusinessDocumentStorageService> Storage { get; } = new();
    public LockedRecordPdfService Service { get; }
    public List<byte[]> Files { get; } = [];

    public LockedPdfFixture(AppDbContext db)
    {
        this.db = db;
        Storage.Setup(s => s.StoreAsync(It.IsAny<IFormFile>(), It.IsAny<BusinessDocumentArea>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IFormFile file, BusinessDocumentArea area, CancellationToken _) =>
            {
                using var stream = new MemoryStream();
                file.CopyTo(stream);
                Files.Add(stream.ToArray());
                return new BusinessDocumentUploadResponse { Path = $"/files/{area}/{file.FileName}" };
            });
        var storage = new Mock<IProjectDocumentStorageService>();
        storage.Setup(s => s.InspectExistingAsync(It.IsAny<ProjectDocumentSourceModule>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProjectDocumentSourceModule _, string path, string name, CancellationToken _) =>
                new StoredProjectDocument(path, name, "application/octet-stream", Files.Last().Length, new string('a', 64)));
        var documents = new ProjectDocumentService(db, storage.Object, Mock.Of<IGoogleDriveAdapter>(),
            Mock.Of<IProjectDriveFolderService>(), new TestGoogleDriveSettingsStore(new GoogleDriveOptions()));
        Service = new LockedRecordPdfService(db, Storage.Object, documents, NullLogger<LockedRecordPdfService>.Instance);
    }

    public ProjectDocument AssertCopy<T>(int id, string name, ProjectDocumentCategory category)
    {
        Assert.Single(Files);
        var copy = Assert.Single(db.ProjectDocuments.AsNoTracking(), d => d.SourceSlot == "locked-pdf");
        Assert.Equal(typeof(T).Name, copy.SourceEntityType);
        Assert.Equal((long)id, copy.SourceRecordId);
        Assert.Equal(name, copy.OriginalFileName);
        Assert.Equal(name, Path.GetFileName(copy.LocalPath));
        Assert.Equal(category, copy.Category);
        Assert.Equal(ProjectDocumentSourceModule.Construction, copy.SourceModule);
        Assert.Equal("application/pdf", copy.ContentType);
        Storage.Verify(s => s.Delete(It.IsAny<string>(), It.IsAny<BusinessDocumentArea>()), Times.Never);
        return copy;
    }

    public static void AssertPreview(DeletionImpactResponse impact, ProjectDocument copy) =>
        Assert.Contains(impact.Items, item => item.Key == "construction.record.files" &&
            item.Action == DeletionImpactActions.Delete && item.Examples.Contains(Path.GetFileName(copy.LocalPath)));

    public void AssertPurged(ProjectDocument copy)
    {
        // Never sent to Drive, so the row is finished at once instead of waiting for the sync worker.
        var row = db.ProjectDocuments.AsNoTracking().Single(d => d.Id == copy.Id);
        Assert.Equal(ProjectDocumentSyncStatus.Deleted, row.SyncStatus);
        Assert.Equal(ProjectDocumentDesiredOperation.None, row.DesiredOperation);
        Assert.NotNull(row.DeletedAt);
        Storage.Verify(s => s.Delete(copy.LocalPath, BusinessDocumentArea.Construction), Times.Once);
    }
}
