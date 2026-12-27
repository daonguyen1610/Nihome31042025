using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Services.HardDelete;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ProjectHardDeleteSiteFilesTests : IDisposable
{
    private const string SubmittalFile = "/files/business-documents/site-submittals/a.pdf";
    private const string SampleFile = "/files/business-documents/material-samples/b.pdf";

    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly ProjectHardDeletePlanService service;
    private readonly GoogleDriveOptions drive = new();

    public ProjectHardDeleteSiteFilesTests()
    {
        var files = new Mock<IHardDeleteFileService>();
        files.Setup(item => item.ValidateManagedPath(It.IsAny<string>())).Returns((string path) => path);
        var settings = new Mock<IGoogleDriveSettingsStore>();
        settings.Setup(item => item.GetRuntimeAsync(It.IsAny<CancellationToken>())).ReturnsAsync(drive);
        service = new ProjectHardDeletePlanService(db, new Mock<IGoogleDriveAdapter>().Object, settings.Object, files.Object);
    }

    [Fact]
    public async Task ForOperationalProjectAsync_PlansTheLocalFilesOfSubmittalsAndSamples()
    {
        var project = await SeedProjectAsync("OP-FILES");
        AddRecords(project.Id, SubmittalFile, SampleFile);
        await db.SaveChangesAsync();

        var plan = await service.ForOperationalProjectAsync(project.Id);

        Assert.True(plan!.Impact.CanDelete);
        Assert.Contains(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile && item.ActionIdentifier == SubmittalFile);
        Assert.Contains(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile && item.ActionIdentifier == SampleFile);
        Assert.Contains(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile && item.ActionIdentifier == SampleFile + ".evidence.pdf");
    }

    [Fact]
    public async Task ForOperationalProjectAsync_BlocksAFileThatAnotherProjectAlsoUses()
    {
        var project = await SeedProjectAsync("OP-FILES");
        var other = await SeedProjectAsync("OP-OTHER");
        AddRecords(project.Id, SubmittalFile, SampleFile);
        AddRecords(other.Id, SubmittalFile, "/files/business-documents/material-samples/other.pdf");
        await db.SaveChangesAsync();

        var plan = await service.ForOperationalProjectAsync(project.Id);

        Assert.False(plan!.Impact.CanDelete);
        Assert.DoesNotContain(plan.Items, item => item.ActionIdentifier == SubmittalFile);
        Assert.Contains(plan.Items, item => item.ActionIdentifier == SampleFile);
    }

    [Fact]
    public async Task ForOperationalProjectAsync_BlocksAFileOutsideItsFolder()
    {
        var project = await SeedProjectAsync("OP-FILES");
        AddRecords(project.Id, "/files/business-documents/complaints/x.pdf", SampleFile);
        await db.SaveChangesAsync();

        var plan = await service.ForOperationalProjectAsync(project.Id);

        Assert.False(plan!.Impact.CanDelete);
    }

    // FR-021: a locked record cannot be removed at its source, so its synced PDF must not block the Project.
    [Theory]
    [InlineData("locked-pdf", ProjectDocumentSyncStatus.Synced, true)]
    [InlineData("locked-pdf", ProjectDocumentSyncStatus.Processing, false)]
    [InlineData("attachment", ProjectDocumentSyncStatus.Synced, false)]
    public async Task ForOperationalProjectAsync_BlocksASyncedDriveFileUnlessItIsALockedPdf(
        string slot, ProjectDocumentSyncStatus status, bool canDelete)
    {
        drive.DeleteDriveFilesOnWebDelete = true;
        var project = await SeedProjectAsync("OP-LOCKED");
        db.ProjectDocuments.Add(new ProjectDocument
        {
            OperationalProjectId = project.Id,
            SourceSlot = slot,
            SourceEntityType = nameof(HseViolation),
            SourceRecordId = 1,
            LocalPath = SampleFile,
            DriveFileId = "drive-1",
            SyncStatus = status,
        });
        await db.SaveChangesAsync();

        var plan = await service.ForOperationalProjectAsync(project.Id);

        Assert.Equal(canDelete, plan!.Impact.CanDelete);
    }

    private async Task<OperationalProject> SeedProjectAsync(string code)
    {
        var project = new OperationalProject { Code = code, Name = code, CustomerId = 1 };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    private void AddRecords(int projectId, string submittalPath, string samplePath)
    {
        db.SiteSubmittals.Add(new SiteSubmittal
        {
            OperationalProjectId = projectId,
            WorkItem = "Shop drawing",
            Submissions = [new SiteSubmittalSubmission { FilePath = submittalPath }],
        });
        db.MaterialSamples.Add(new MaterialSample
        {
            OperationalProjectId = projectId,
            Number = 1,
            Lines = [new MaterialSampleLine { LineNumber = 1, Name = "Thep D16" }],
            Rounds = [new MaterialSampleRound
            {
                Round = 1,
                Lines = [new MaterialSampleRoundLine { LineNumber = 1, Name = "Thep D16" }],
                ConfirmationFilePath = samplePath,
                Files = [new MaterialSampleFile { FilePath = samplePath + ".evidence.pdf" }],
            }],
        });
    }

    public void Dispose() => db.Dispose();
}
