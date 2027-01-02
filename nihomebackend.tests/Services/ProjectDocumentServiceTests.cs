using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;

namespace nihomebackend.tests.Services;

public sealed class ProjectDocumentServiceTests : IDisposable
{
    private readonly FailingAppDbContext db;
    private readonly Mock<IProjectDocumentStorageService> storage = new();
    private readonly Mock<IGoogleDriveAdapter> drive = new();
    private readonly Mock<IProjectDriveFolderService> folders = new();
    private readonly ProjectDocumentService service;
    private readonly OperationalProject project;

    public ProjectDocumentServiceTests()
    {
        db = new FailingAppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        project = new OperationalProject { Code = "OP-001", Name = "Nhà mẫu", CustomerId = 10, ProjectManagerUserId = 7 };
        db.Customers.Add(new Customer { Id = 10, Name = "Chủ đầu tư" });
        db.OperationalProjects.Add(project);
        db.SaveChanges();
        folders.Setup(item => item.EnsureAsync(project, It.IsAny<ProjectDocumentCategory>(), It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((OperationalProject _, ProjectDocumentCategory category, int? _, CancellationToken _) =>
                new ProjectDriveFolder
                {
                    OperationalProjectId = project.Id,
                    Category = category,
                    DriveFolderId = $"folder-{category}",
                });
        service = new ProjectDocumentService(db, storage.Object, drive.Object, folders.Object,
            new TestGoogleDriveSettingsStore(new GoogleDriveOptions { Enabled = true, InstanceId = "test" }));
    }

    [Theory]
    [InlineData(nameof(BasicDesignDoc), DesignReviewStage.BasicDesign)]
    [InlineData(nameof(ShopDrawing), DesignReviewStage.ShopDrawing)]
    public async Task StageManagedFileDeletion_ProtectsSubmittedDesignEvidenceUntilClientDecision(
        string sourceType, DesignReviewStage stage)
    {
        var document = AddDocument(ProjectDocumentCategory.DesignBasic);
        document.SourceModule = ProjectDocumentSourceModule.Design;
        document.SourceEntityType = sourceType;
        document.SourceSlot = "file";
        document.SourceRecordId = 41;
        var review = new DesignReview
        {
            Stage = stage,
            Status = DesignReviewStatus.SubmittedToClient,
            Documents = [new DesignReviewDocument { ProjectDocumentId = document.Id }],
        };
        db.DesignReviews.Add(review);
        await db.SaveChangesAsync();

        Task<bool> StageDeletion() => service.StageExistingManagedFileDeleteAsync(
            project.Id, document.SourceModule, sourceType, "file", 41, document.LocalPath, 7);
        var blocked = await Assert.ThrowsAsync<ProjectDocumentValidationException>(StageDeletion);
        Assert.Equal("DESIGN_REVIEW_DOCUMENT_SUBMITTED", blocked.Code);
        Assert.Null(document.DeletedAt);

        review.Status = DesignReviewStatus.ClientChangesRequested;
        await db.SaveChangesAsync();
        Assert.True(await StageDeletion());
        Assert.NotNull(document.DeletedAt);
    }

    [Theory]
    [InlineData(7, null, null)]
    [InlineData(50, "construction.qs.view", nameof(ConstructionQsBatch))]
    [InlineData(50, "construction.hse.view", nameof(HseViolation))]
    public async Task ListAsync_LockedCopiesRequireTheirOwnPermissionEvenForTheProjectManager(
        int userId, string? permission, string? expectedType)
    {
        var qs = AddDocument(ProjectDocumentCategory.QuantitySurvey);
        qs.SourceEntityType = nameof(ConstructionQsBatch);
        var hse = AddDocument(ProjectDocumentCategory.Hse);
        hse.SourceEntityType = nameof(HseViolation);
        foreach (var copy in new[] { qs, hse })
        {
            copy.SourceModule = ProjectDocumentSourceModule.Construction;
            copy.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
            copy.SourceRecordId = 1;
            copy.SourceSlot = "locked-pdf";
        }
        await db.SaveChangesAsync();
        var scoped = permission is null ? service : await MemberServiceAsync(permission);
        var ordinary = permission is null ? AddDocument(ProjectDocumentCategory.Finance) : null;

        var listed = await scoped.ListAsync(project.Id, userId, false);

        Assert.NotNull(listed);
        var visible = Assert.Single(listed);
        if (ordinary is not null) Assert.Equal(ordinary.Id, visible.Id);
        else Assert.Equal(expectedType, visible.SourceEntityType);
    }

    [Fact]
    public async Task FinanceFolders_NeedThePaymentPermissionOrBeingThePm()
    {
        var contract = AddDocument(ProjectDocumentCategory.FinanceContracts);
        var money = AddDocument(ProjectDocumentCategory.Finance);
        var drawing = AddDocument(ProjectDocumentCategory.DesignBasic);
        project.CreatedByUserId = 50;
        await db.SaveChangesAsync();
        var creator = await MemberServiceAsync("operations.projects.view");

        // Neither creating the Project nor seeing every Project opens the two folders.
        Assert.Equal(new[] { drawing.Id }, (await creator.ListAsync(project.Id, 50, false))!.Select(item => item.Id));
        Assert.Equal(new[] { drawing.Id }, (await creator.ListAsync(project.Id, 50, true))!.Select(item => item.Id));
        Assert.Null(await creator.DownloadAsync(project.Id, money.Id, 50, canSeeAll: true));
        Assert.False(await creator.DeleteAsync(project.Id, contract.Id, 50, false));
        var scope = await creator.ReadScopeAsync(project.Id, 50);
        Assert.DoesNotContain(ProjectDocumentCategory.Finance, scope.Categories);
        Assert.DoesNotContain(contract.Id, scope.DocumentIds);

        Assert.Equal(3, (await service.ListAsync(project.Id, 7, false))!.Count);
    }

    [Fact]
    public async Task FinanceFolders_RefuseClassifyAndConflictAnswers_ButAttachedFilesStayDownloadable()
    {
        var unsorted = AddDocument(ProjectDocumentCategory.Unclassified);
        var money = AddDocument(ProjectDocumentCategory.Finance);
        money.ConflictState = ProjectDocumentConflictState.PendingConfirmation;
        project.CreatedByUserId = 50;
        await db.SaveChangesAsync();
        var creator = await MemberServiceAsync("operations.projects.view");

        var refused = await Assert.ThrowsAsync<ProjectDocumentValidationException>(() => creator.ClassifyAsync(
            project.Id, unsorted.Id, new ClassifyProjectDocumentRequest { Category = ProjectDocumentCategory.Finance },
            50, canSeeAll: true, (_, _, _) => Task.FromResult(true)));
        Assert.Equal("PROJECT_DOCUMENT_FINANCE_FOLDER", refused.Code);
        Assert.Null(await creator.ResolveConflictAsync(project.Id, money.Id,
            new ResolveProjectDocumentConflictRequest { ConfirmKeepBoth = true }, 50, canSeeAll: true));

        // The caller of DownloadLinkedAsync has already opened the record the file is attached to (FR-010).
        Assert.NotNull(await creator.DownloadLinkedAsync(project.Id, money.Id, 50));
    }

    [Fact]
    public async Task ListAsync_UserOutsideProjectScope_ReturnsNull()
    {
        Assert.Null(await service.ListAsync(project.Id, 99, false));
    }

    [Fact]
    public async Task UploadAsync_UnclassifiedCategory_RejectsBeforeWritingFile()
    {
        var request = new ProjectDocumentUploadRequest
        {
            File = FormFile("drawing", "drawing.pdf"),
            Category = ProjectDocumentCategory.Unclassified,
        };

        await Assert.ThrowsAsync<ProjectDocumentValidationException>(() =>
            service.UploadAsync(project.Id, request, 7, false));
        storage.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UploadAsync_MetadataSaveFails_RemovesStagedHostFile()
    {
        var stored = new StoredProjectDocument(
            "/files/project-documents/1/drawing.pdf", "drawing.pdf", "application/pdf", 7, new string('a', 64));
        storage.Setup(item => item.StoreAsync(project.Id, It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        drive.Setup(item => item.UploadAsync("folder-DesignBasic", It.IsAny<string>(), 1, "drawing.pdf",
                "application/pdf", It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DriveUpload("drive-file"));
        db.FailNextSave = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UploadAsync(project.Id,
            new ProjectDocumentUploadRequest { File = FormFile("drawing", "drawing.pdf"), Category = ProjectDocumentCategory.DesignBasic },
            7, false));

        storage.Verify(item => item.DeleteOwned(project.Id, stored.LocalPath), Times.Once);
    }

    [Fact]
    public async Task UploadAndDownloadAsync_StagesHostFileWithoutCallingDrive()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("drawing");
        storage.Setup(item => item.StoreAsync(project.Id, It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredProjectDocument("/files/project-documents/1/drawing.pdf", "drawing.pdf", "application/pdf", bytes.Length, new string('a', 64)));
        drive.Setup(item => item.UploadAsync("folder-DesignBasic", It.IsAny<string>(), 1, "drawing.pdf",
                "application/pdf", It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DriveUpload("drive-file", "1", DateTime.UtcNow, "https://drive.test/drive-file"));
        drive.Setup(item => item.DownloadAsync("drive-file", It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns<string, Stream, CancellationToken>(async (_, destination, cancellationToken) =>
                await destination.WriteAsync(bytes, cancellationToken));

        var uploaded = await service.UploadAsync(project.Id,
            new ProjectDocumentUploadRequest { File = FormFile("drawing", "drawing.pdf"), Category = ProjectDocumentCategory.DesignBasic },
            7, false);
        Assert.NotNull(uploaded);
        Assert.Equal("Nicon", uploaded.Origin);
        Assert.Equal("Pending", uploaded.SyncStatus);
        Assert.Equal("Upsert", uploaded.DesiredOperation);
        Assert.NotEmpty((await db.ProjectDocuments.SingleAsync()).LocalPath);
        drive.Verify(item => item.UploadAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UploadAsync_MultipleConceptFiles_UseDistinctSourceSlots()
    {
        var design = new DesignProject { OperationalProjectId = project.Id, CustomerId = 10, Name = "Nhà phố sân trong", ProjectCode = "DP-CONCEPT-UPLOAD" };
        db.DesignProjects.Add(design);
        await db.SaveChangesAsync();
        var option = new ConceptOption { DesignProjectId = design.Id, Name = "Phương án lấy sáng sân trong" };
        db.ConceptOptions.Add(option);
        await db.SaveChangesAsync();
        storage.Setup(item => item.StoreAsync(project.Id, It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredProjectDocument("/files/project-documents/1/ho-so.pdf", "ho-so.pdf", "application/pdf", 7, new string('a', 64)));
        drive.Setup(item => item.UploadAsync("folder-DesignConcept", It.IsAny<string>(), 1, "ho-so.pdf",
                "application/pdf", It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new DriveUpload(Guid.NewGuid().ToString()));
        for (var index = 0; index < 3; index++)
            await service.UploadAsync(project.Id, new ProjectDocumentUploadRequest
            {
                File = FormFile("drawing", "ho-so.pdf"),
                Category = ProjectDocumentCategory.DesignConcept,
                SourceModule = ProjectDocumentSourceModule.Design,
                SourceEntityType = nameof(ConceptOption),
                SourceRecordId = option.Id,
            }, 7, false);
        var documents = await db.ProjectDocuments.ToListAsync();
        Assert.Equal(3, documents.Count);
        Assert.Equal(3, documents.Select(item => item.SourceSlot).Distinct().Count());
        Assert.All(documents, item =>
        {
            Assert.NotEmpty(item.LocalPath);
            Assert.Equal(option.Id, item.SourceRecordId);
            Assert.Equal(ProjectDocumentSyncStatus.Pending, item.SyncStatus);
        });
    }

    private ProjectDocument AddLockedHsePdf(ProjectDocumentSyncStatus status)
    {
        var copy = AddDocument(ProjectDocumentCategory.Hse);
        copy.SourceModule = ProjectDocumentSourceModule.Construction;
        copy.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
        copy.SourceEntityType = nameof(HseViolation);
        copy.SourceRecordId = 1;
        copy.SourceSlot = "locked-pdf";
        copy.SyncStatus = status;
        db.SaveChanges();
        return copy;
    }

    [Fact]
    public async Task DownloadAsync_SyncedLockedPdf_ServesTheServerOriginal()
    {
        var scoped = await MemberServiceAsync("construction.hse.view");
        var copy = AddLockedHsePdf(ProjectDocumentSyncStatus.Synced);
        copy.DriveFileId = "drive-copy";
        copy.DesiredOperation = ProjectDocumentDesiredOperation.None;
        await db.SaveChangesAsync();
        storage.Setup(item => item.OpenRead(project.Id, copy.LocalPath))
            .Returns(() => new MemoryStream("original"u8.ToArray()));

        var download = await scoped.DownloadAsync(project.Id, copy.Id, 50, true);
        using var received = new MemoryStream();
        await download!.WriteToAsync(received, default);

        Assert.Equal("original"u8.ToArray(), received.ToArray());
        drive.Verify(item => item.DownloadAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("construction.qs.view", false)]
    [InlineData("construction.hse.view", true)]
    public async Task RetryAsync_LockedPdf_RequiresRecordPermissionEvenWithCanSeeAll(string permission, bool allowed)
    {
        var scoped = await MemberServiceAsync(permission);
        var copy = AddLockedHsePdf(ProjectDocumentSyncStatus.Failed);

        var result = await scoped.RetryAsync(project.Id, copy.Id, 50, canSeeAll: true);

        Assert.Equal(allowed, result is not null);
        Assert.Equal(allowed ? ProjectDocumentSyncStatus.Pending : ProjectDocumentSyncStatus.Failed, copy.SyncStatus);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetryAsync_FineDocumentRequiresFineAccessEvenWithCanSeeAll(bool canConfirm)
    {
        var scoped = canConfirm
            ? await MemberServiceAsync("construction.hse.view", "construction.hse.confirm")
            : await MemberServiceAsync("construction.hse.view");
        var document = AddDocument(ProjectDocumentCategory.Hse);
        document.SyncStatus = ProjectDocumentSyncStatus.Failed;
        db.HseViolationEvidences.Add(new HseViolationEvidence
        {
            HseViolationId = 1,
            ProjectDocumentId = document.Id,
            Kind = HseEvidenceKind.FineDocument,
        });
        await db.SaveChangesAsync();

        var result = await scoped.RetryAsync(project.Id, document.Id, 50, canSeeAll: true);

        Assert.Equal(canConfirm, result is not null);
        Assert.Equal(canConfirm ? ProjectDocumentSyncStatus.Pending : ProjectDocumentSyncStatus.Failed, document.SyncStatus);
    }

    [Fact]
    public async Task RetryAsync_FailedBeforeMaximum_QueuesSameGeneration()
    {
        var document = AddDocument(ProjectDocumentCategory.DesignBasic);
        document.SyncStatus = ProjectDocumentSyncStatus.Failed;
        document.SyncAttemptCount = 2;
        await db.SaveChangesAsync();

        var result = await service.RetryAsync(project.Id, document.Id, 7, false);

        Assert.NotNull(result);
        Assert.Equal("Pending", result.SyncStatus);
        Assert.Equal(1, result.Generation);
        Assert.Null(document.SyncError);
    }

    [Fact]
    public async Task RetryAsync_PendingBackoffBeforeMaximum_QueuesImmediately()
    {
        var document = AddDocument(ProjectDocumentCategory.DesignBasic);
        document.SyncAttemptCount = 2;
        document.NextSyncAttemptAt = DateTime.UtcNow.AddHours(1);
        await db.SaveChangesAsync();

        var result = await service.RetryAsync(project.Id, document.Id, 7, false);

        Assert.NotNull(result);
        Assert.Equal("Pending", result.SyncStatus);
        Assert.True(document.NextSyncAttemptAt <= DateTime.UtcNow);
    }

    [Fact]
    public async Task RetryAsync_TerminalFailure_ResetsBudgetForManualRetry()
    {
        var document = AddDocument(ProjectDocumentCategory.DesignBasic);
        document.SyncStatus = ProjectDocumentSyncStatus.Failed;
        document.SyncAttemptCount = ProjectDocumentService.MaxSyncAttempts;
        await db.SaveChangesAsync();

        var result = await service.RetryAsync(project.Id, document.Id, 7, false);
        Assert.Equal("Pending", result!.SyncStatus);
        Assert.Equal(0, document.SyncAttemptCount);
    }

    [Fact]
    public async Task RetryAsync_ExhaustedDeleteFailure_ResetsAndQueuesManualRetry()
    {
        var document = AddDocument(ProjectDocumentCategory.DesignBasic);
        document.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
        document.DesiredOperation = ProjectDocumentDesiredOperation.Delete;
        document.SyncStatus = ProjectDocumentSyncStatus.Failed;
        document.SyncAttemptCount = ProjectDocumentService.MaxSyncAttempts;
        await db.SaveChangesAsync();

        var result = await service.RetryAsync(project.Id, document.Id, 7, false);

        Assert.NotNull(result);
        Assert.Equal("Pending", result.SyncStatus);
        Assert.Equal(0, document.SyncAttemptCount);
    }

    [Fact]
    public async Task ClassifyAsync_DriveImport_QueuesNewGenerationInSelectedCategory()
    {
        var document = AddDocument(ProjectDocumentCategory.Unclassified);
        document.Origin = ProjectDocumentOrigin.GoogleDrive;
        document.SourceType = ProjectDocumentSourceType.GoogleDriveImport;
        document.SyncStatus = ProjectDocumentSyncStatus.Synced;
        document.LocalPath = string.Empty;
        document.DriveFileId = "drive-import";
        await db.SaveChangesAsync();

        var result = await service.ClassifyAsync(project.Id, document.Id,
            new ClassifyProjectDocumentRequest { Category = ProjectDocumentCategory.ConstructionAcceptance }, 7, false, (_, _, _) => Task.FromResult(true));

        Assert.NotNull(result);
        Assert.Equal("ConstructionAcceptance", result.Category);
        Assert.Equal("Synced", result.SyncStatus);
        Assert.Equal(1, result.Generation);
        drive.Verify(item => item.MoveAsync("drive-import", "folder-ConstructionAcceptance",
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClassifyAsync_AccessNotYetTakenBack_LeavesTheFileWhereItIs()
    {
        var document = AddDocument(ProjectDocumentCategory.Unclassified);
        document.Origin = ProjectDocumentOrigin.GoogleDrive;
        document.SourceType = ProjectDocumentSourceType.GoogleDriveImport;
        document.LocalPath = string.Empty;
        document.DriveFileId = "drive-import";
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ProjectDocumentValidationException>(() => service.ClassifyAsync(
            project.Id, document.Id,
            new ClassifyProjectDocumentRequest { Category = ProjectDocumentCategory.ConstructionAcceptance },
            7, false, (_, _, _) => Task.FromResult(false)));

        Assert.Equal(ProjectDocumentCategory.Unclassified, document.Category);
        drive.Verify(item => item.MoveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ClassifyAsync_MetadataSaveFails_MovesDriveFileBackToPreviousFolder()
    {
        var document = AddDocument(ProjectDocumentCategory.Unclassified);
        document.Origin = ProjectDocumentOrigin.GoogleDrive;
        document.SourceType = ProjectDocumentSourceType.GoogleDriveImport;
        document.SyncStatus = ProjectDocumentSyncStatus.Synced;
        document.LocalPath = string.Empty;
        document.DriveFileId = "drive-import";
        document.DriveFolderId = "folder-unclassified";
        await db.SaveChangesAsync();
        db.FailNextSave = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ClassifyAsync(
            project.Id, document.Id,
            new ClassifyProjectDocumentRequest { Category = ProjectDocumentCategory.ConstructionAcceptance },
            7, false, (_, _, _) => Task.FromResult(true)));

        drive.Verify(item => item.MoveAsync("drive-import", "folder-ConstructionAcceptance",
            It.IsAny<CancellationToken>()), Times.Once);
        drive.Verify(item => item.MoveAsync("drive-import", "folder-unclassified",
            CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ResolveConflictAsync_LeavesAuthoritativeUpsertPendingAndReturnsPairToNone()
    {
        var authoritative = AddDocument(ProjectDocumentCategory.DesignBasic);
        authoritative.ConflictState = ProjectDocumentConflictState.PendingConfirmation;
        authoritative.DesiredOperation = ProjectDocumentDesiredOperation.Upsert;
        authoritative.SyncStatus = ProjectDocumentSyncStatus.Pending;
        var remoteCopy = AddDocument(ProjectDocumentCategory.DesignBasic);
        remoteCopy.Origin = ProjectDocumentOrigin.GoogleDrive;
        remoteCopy.ConflictWithDocumentId = authoritative.Id;
        remoteCopy.ConflictState = ProjectDocumentConflictState.PendingConfirmation;
        remoteCopy.SyncStatus = ProjectDocumentSyncStatus.Conflict;
        await db.SaveChangesAsync();

        await service.ResolveConflictAsync(project.Id, remoteCopy.Id,
            new ResolveProjectDocumentConflictRequest { ConfirmKeepBoth = true }, 7, false);

        Assert.Equal(ProjectDocumentConflictState.None, authoritative.ConflictState);
        Assert.Equal(ProjectDocumentSyncStatus.Pending, authoritative.SyncStatus);
        Assert.Equal(ProjectDocumentDesiredOperation.Upsert, authoritative.DesiredOperation);
        Assert.Equal(ProjectDocumentConflictState.None, remoteCopy.ConflictState);
        Assert.Equal(ProjectDocumentSyncStatus.Synced, remoteCopy.SyncStatus);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteAsync_ConceptSubmissionOrAcceptance_PreservesEvidence(bool acceptance)
    {
        var document = AddDocument(ProjectDocumentCategory.DesignConcept);
        var review = new DesignReview
        {
            DesignProjectId = 42,
            Stage = DesignReviewStage.Concept,
            Title = "Hồ sơ Concept đã trình",
            ClientSubmittedAt = DateTime.UtcNow,
            ClientAcceptanceDocumentId = acceptance ? document.Id : null,
        };
        if (!acceptance)
            review.Documents.Add(new DesignReviewDocument { ProjectDocumentId = document.Id });
        db.DesignReviews.Add(review);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ProjectDocumentValidationException>(() =>
            service.DeleteAsync(project.Id, document.Id, 7, false));
        Assert.Null(document.DeletedAt);
        Assert.NotEqual(ProjectDocumentDesiredOperation.Delete, document.DesiredOperation);
        storage.Verify(item => item.DeleteOwned(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_ExistingManagedFile_RejectsWithoutChangingSidecar()
    {
        var document = AddDocument(ProjectDocumentCategory.DesignBasic);
        document.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
        document.SourceModule = ProjectDocumentSourceModule.Design;
        document.SourceEntityType = "BasicDesignDoc";
        document.SourceSlot = "file";
        document.SourceRecordId = 42;
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ProjectDocumentValidationException>(() =>
            service.DeleteAsync(project.Id, document.Id, 7, false));

        Assert.Equal(ProjectDocumentDesiredOperation.Upsert, document.DesiredOperation);
        Assert.Equal(ProjectDocumentSyncStatus.Pending, document.SyncStatus);
        Assert.Null(document.DeletedAt);
    }

    [Fact]
    public async Task StageExistingManagedFileAsync_IsIdempotentWithoutSavingAndRevivesDeletedRow()
    {
        var path = "/files/design/drawing.pdf";
        storage.Setup(item => item.InspectExistingAsync(ProjectDocumentSourceModule.Design, path, "drawing.pdf",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredProjectDocument(path, "drawing.pdf", "application/pdf", 7, new string('b', 64)));

        var first = await service.StageExistingManagedFileAsync(project.Id, ProjectDocumentCategory.DesignBasic,
            ProjectDocumentSourceModule.Design, "DesignDocument", "drawing", 42, path, "drawing.pdf", null, null, 7);
        var second = await service.StageExistingManagedFileAsync(project.Id, ProjectDocumentCategory.DesignBasic,
            ProjectDocumentSourceModule.Design, "DesignDocument", "drawing", 42, path, "drawing.pdf", null, null, 7);

        Assert.Same(first, second);
        Assert.Equal(EntityState.Added, db.Entry(first).State);
        Assert.True(await service.StageExistingManagedFileDeleteAsync(project.Id, ProjectDocumentSourceModule.Design,
            "DesignDocument", "drawing", 42, path, 7));
        Assert.Equal(ProjectDocumentDesiredOperation.Delete, first.DesiredOperation);
        first.DesiredOperation = ProjectDocumentDesiredOperation.Upsert;
        first.SyncStatus = ProjectDocumentSyncStatus.Pending;
        first.DeletedAt = null;
        await db.SaveChangesAsync();
        first.SyncStatus = ProjectDocumentSyncStatus.Deleted;
        first.DesiredOperation = ProjectDocumentDesiredOperation.None;
        await db.SaveChangesAsync();

        var revived = await service.StageExistingManagedFileAsync(project.Id, ProjectDocumentCategory.DesignBasic,
            ProjectDocumentSourceModule.Design, "DesignDocument", "drawing", 42, path, "drawing.pdf", null, null, 7);

        Assert.Same(first, revived);
        Assert.Equal(ProjectDocumentSyncStatus.Pending, revived.SyncStatus);
        Assert.Equal(ProjectDocumentDesiredOperation.Upsert, revived.DesiredOperation);
        Assert.Equal(2, revived.Generation);
    }

    [Fact]
    public async Task StageExistingManagedFilesMoveAsync_CreatesDestinationAndDeletesOldSidecarOnly()
    {
        var destination = new OperationalProject
        {
            Code = "OP-002",
            Name = "Nhà mẫu mới",
            CustomerId = project.CustomerId,
        };
        db.OperationalProjects.Add(destination);
        var path = "/files/design/drawing.pdf";
        var oldSidecar = AddDocument(ProjectDocumentCategory.DesignBasic);
        oldSidecar.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
        oldSidecar.SourceModule = ProjectDocumentSourceModule.Design;
        oldSidecar.SourceEntityType = "BasicDesignDoc";
        oldSidecar.SourceSlot = "file";
        oldSidecar.SourceRecordId = 42;
        oldSidecar.LocalPath = path;
        oldSidecar.SyncStatus = ProjectDocumentSyncStatus.Synced;
        oldSidecar.DesiredOperation = ProjectDocumentDesiredOperation.None;
        await db.SaveChangesAsync();
        storage.Setup(item => item.InspectExistingAsync(
                ProjectDocumentSourceModule.Design, path, "drawing.pdf", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredProjectDocument(path, "drawing.pdf", "application/pdf", 7, new string('b', 64)));

        await service.StageExistingManagedFilesMoveAsync(project.Id, destination.Id,
        [
            new(ProjectDocumentCategory.DesignBasic, ProjectDocumentSourceModule.Design,
                "BasicDesignDoc", "file", 42, path, "drawing.pdf", project.CustomerId, null),
        ], 7);
        await db.SaveChangesAsync();

        var sidecars = await db.ProjectDocuments.OrderBy(item => item.OperationalProjectId).ToListAsync();
        Assert.Equal(2, sidecars.Count);
        Assert.Equal(ProjectDocumentDesiredOperation.Delete, sidecars.Single(item =>
            item.OperationalProjectId == project.Id).DesiredOperation);
        Assert.Equal(ProjectDocumentDesiredOperation.Upsert, sidecars.Single(item =>
            item.OperationalProjectId == destination.Id).DesiredOperation);
        Assert.All(sidecars, item => Assert.Equal(path, item.LocalPath));
        storage.Verify(item => item.DeleteOwned(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(false, ScheduleExtensionStatus.Draft)]
    [InlineData(false, ScheduleExtensionStatus.Approved)]
    [InlineData(true, ScheduleExtensionStatus.Submitted)]
    public async Task ScheduleExtensionEvidence_CannotBeDeleted(bool sourceManaged, ScheduleExtensionStatus status)
    {
        var document = AddDocument(ProjectDocumentCategory.ConstructionAcceptance);
        document.SourceType = ProjectDocumentSourceType.ManualUpload;
        document.SourceModule = ProjectDocumentSourceModule.General;
        if (sourceManaged)
        {
            document.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
            document.SourceModule = ProjectDocumentSourceModule.Construction;
            document.SourceEntityType = "ConstructionAcceptance";
            document.SourceSlot = "signed-record";
            document.SourceRecordId = 42;
        }
        await db.SaveChangesAsync();
        db.ScheduleExtensionRequests.Add(new ScheduleExtensionRequest
        {
            OperationalProjectId = project.Id,
            Number = 1,
            ConstructionTaskId = 1,
            ExtraDays = 3,
            Status = status,
            EvidenceDocumentIdsJson = $"[{document.Id}]",
            RequestedByUserId = 8,
        });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ProjectDocumentValidationException>(() => sourceManaged
            ? service.StageExistingManagedFileDeleteAsync(project.Id, document.SourceModule,
                document.SourceEntityType!, document.SourceSlot!, document.SourceRecordId!.Value, document.LocalPath, 7)
            : service.DeleteAsync(project.Id, document.Id, 7, false));

        Assert.Null(document.DeletedAt);
        storage.Verify(item => item.DeleteOwned(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public async Task ApprovedConstructionEvidence_CannotBeDeleted(
        bool quantitySurvey, bool synchronizedToDrive, bool sourceManaged)
    {
        var document = AddDocument(ProjectDocumentCategory.ConstructionAcceptance);
        document.SourceType = ProjectDocumentSourceType.ManualUpload;
        document.SourceModule = ProjectDocumentSourceModule.General;
        if (sourceManaged)
        {
            document.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
            document.SourceModule = ProjectDocumentSourceModule.Construction;
            document.SourceEntityType = "ConstructionAcceptance";
            document.SourceSlot = "signed-record";
            document.SourceRecordId = 42;
        }
        if (synchronizedToDrive)
        {
            document.DriveFileId = "nicon-approved-evidence-drive-file";
            document.SyncStatus = ProjectDocumentSyncStatus.Synced;
            document.DesiredOperation = ProjectDocumentDesiredOperation.None;
        }
        var originalPath = document.LocalPath;
        var originalSyncStatus = document.SyncStatus;
        var originalOperation = document.DesiredOperation;

        if (quantitySurvey)
        {
            var batch = new ConstructionQsBatch
            {
                OperationalProjectId = project.Id,
                Code = "QS-NICON-ACCEPTED-CONCRETE-001",
                ContractId = 42,
                Direction = ConstructionQsDirection.Downstream,
                Status = ConstructionReviewStatus.CmApproved,
                RecordState = ConstructionQsRecordState.Active,
                IsActiveLineage = true,
                WbsCode = "TC.02.01",
                PeriodFrom = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                PeriodTo = new DateTime(2026, 10, 15, 0, 0, 0, DateTimeKind.Utc),
                CertifiedAmount = 120000000m,
                Description = "NICON approved subcontractor concrete quantity certificate",
                CreatedByUserId = 8,
                CmReviewedByUserId = 7,
                CmDecisionReason = "Quantity and acceptance evidence independently checked",
                Lines = [new ConstructionQsBatchLine
                {
                    ItemCode = "BT-MONG-M300",
                    Description = "Foundation concrete grade M300",
                    Unit = "m3",
                    Quantity = 100m,
                    UnitPrice = 1200000m,
                    Amount = 120000000m,
                }],
                Evidence = [new ConstructionQsBatchEvidence
                {
                    ProjectDocumentId = document.Id,
                    ProjectDocument = document,
                }],
            };
            db.ConstructionQsBatches.Add(batch);
        }
        else
        {
            var template = new QaQcTemplate
            {
                Code = "NICON-CONCRETE-QUALITY",
                NameVi = "Ho so chat luong be tong mong",
                Name = "Foundation concrete quality dossier",
                NameZh = "Foundation concrete quality dossier zh",
                NameJa = "Foundation concrete quality dossier ja",
                IsPublished = true,
                CreatedByUserId = 7,
            };
            db.QaQcTemplates.Add(template);
            db.QaQcDossiers.Add(new QaQcDossier
            {
                OperationalProjectId = project.Id,
                Code = "QA-NICON-CONCRETE-001",
                QaQcTemplate = template,
                TemplateVersion = 1,
                TemplateSnapshotJson = "{}",
                ChecklistResultsJson = "[]",
                WbsCode = "TC.02.01",
                Title = "NICON approved foundation concrete laboratory results",
                Status = QaQcDossierStatus.InternallyAccepted,
                CreatedByUserId = 8,
                CmReviewedByUserId = 7,
                CmDecisionReason = "Laboratory and material evidence independently checked",
                Evidence = [new QaQcDossierEvidence
                {
                    ProjectDocumentId = document.Id,
                    ProjectDocument = document,
                    EvidenceType = QaQcEvidenceType.LaboratoryResult,
                }],
            });
        }
        await db.SaveChangesAsync();

        bool? deleted = null;
        var failure = await Record.ExceptionAsync(async () =>
        {
            deleted = sourceManaged
                ? await service.StageExistingManagedFileDeleteAsync(project.Id, document.SourceModule,
                    document.SourceEntityType!, document.SourceSlot!, document.SourceRecordId!.Value, document.LocalPath, 7)
                : await service.DeleteAsync(project.Id, document.Id, 7, false);
        });

        Assert.True(failure is ProjectDocumentValidationException,
            $"Approved {(quantitySurvey ? "QS" : "QA/QC")} evidence must reject deletion. " +
            $"Actual: returned={deleted}, exception={failure?.GetType().Name ?? "none"}, " +
            $"DeletedAt={document.DeletedAt:O}, SyncStatus={document.SyncStatus}, " +
            $"DesiredOperation={document.DesiredOperation}, LocalPath='{document.LocalPath}', " +
            $"DriveFileId='{document.DriveFileId}'.");
        Assert.Null(document.DeletedAt);
        Assert.Equal(originalPath, document.LocalPath);
        Assert.Equal(originalSyncStatus, document.SyncStatus);
        Assert.Equal(originalOperation, document.DesiredOperation);
        storage.Verify(item => item.DeleteOwned(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("design.ifc.view", ProjectDocumentCategory.DesignIfc)]
    [InlineData("construction.cm-preparation.view", ProjectDocumentCategory.ConstructionPreparation)]
    [InlineData("construction.diary.view", ProjectDocumentCategory.ConstructionDiary)]
    [InlineData("construction.hse.view", ProjectDocumentCategory.Hse)]
    [InlineData("construction.qs.view", ProjectDocumentCategory.QuantitySurvey)]
    [InlineData("construction.handover.view", ProjectDocumentCategory.Handover)]
    [InlineData("finance.payments.view", ProjectDocumentCategory.Finance)]
    public async Task ListAsync_ProjectMember_SeesATreeFolderOnlyWithItsModulePermission(
        string permission, ProjectDocumentCategory category)
    {
        var scoped = await MemberServiceAsync(permission);
        foreach (var each in Enum.GetValues<ProjectDocumentCategory>().Skip(1)) AddDocument(each);

        var seen = (await scoped.ListAsync(project.Id, 50, false))!.Select(item => item.Category).ToList();

        Assert.Contains(category.ToString(), seen);
        Assert.Equal(category == ProjectDocumentCategory.Finance, seen.Contains(nameof(ProjectDocumentCategory.Finance)));
    }

    private async Task<ProjectDocumentService> MemberServiceAsync(params string[] codes)
    {
        db.Users.Add(new ApplicationUser { Id = 50, FullName = "Thành viên", PhoneNumber = "0900000050", PasswordHash = "x" });
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = 50,
            StartedAt = DateTime.UtcNow.AddDays(-1),
        });
        await db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.GetForUserAsync(50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(codes.ToHashSet());
        var access = new Mock<IProjectAccessService>();
        access.Setup(item => item.GetAccessibleDesignProjectIdsAsync(50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        return new ProjectDocumentService(db, storage.Object, drive.Object, folders.Object,
            new TestGoogleDriveSettingsStore(new GoogleDriveOptions()), permissions.Object, access.Object);
    }

    private ProjectDocument AddLostDocument(ProjectDocumentSyncStatus status, string localPath)
    {
        var document = AddDocument(ProjectDocumentCategory.Finance);
        document.SyncStatus = status;
        document.DesiredOperation = ProjectDocumentDesiredOperation.None;
        document.SyncError = "operationalProjects.documents.driveProblem.trashed";
        document.LocalPath = localPath;
        document.DriveFileId = "lost-file";
        document.DriveFolderId = "lost-folder";
        document.DriveCheckedAt = DateTime.UtcNow;
        db.SaveChanges();
        return document;
    }

    [Fact]
    public async Task RetryAsync_MissingFileWithServerCopy_UploadsItAgainAsANewGeneration()
    {
        var document = AddLostDocument(ProjectDocumentSyncStatus.Missing, "/files/contracts/signed.pdf");

        var result = await service.RetryAsync(project.Id, document.Id, 7, true);

        Assert.True(result!.HasServerCopy);
        Assert.Equal(ProjectDocumentSyncStatus.Pending, document.SyncStatus);
        Assert.Equal(ProjectDocumentDesiredOperation.Upsert, document.DesiredOperation);
        Assert.Equal(2, document.Generation);
        Assert.Null(document.DriveFileId);
        Assert.Null(document.DriveFolderId);
        Assert.Null(document.SyncError);
    }

    [Theory]
    [InlineData(ProjectDocumentSyncStatus.Missing, "", typeof(ProjectDocumentFileMissingException))]
    [InlineData(ProjectDocumentSyncStatus.Damaged, "/files/contracts/signed.pdf", typeof(ProjectDocumentValidationException))]
    public async Task RetryAsync_NothingSafeToUpload_IsRejected(
        ProjectDocumentSyncStatus status, string localPath, Type expected)
    {
        var document = AddLostDocument(status, localPath);

        await Assert.ThrowsAsync(expected, () => service.RetryAsync(project.Id, document.Id, 7, true));

        Assert.Equal(status, document.SyncStatus);
        Assert.Equal("lost-file", document.DriveFileId);
    }

    [Theory]
    [InlineData(ProjectDocumentSyncStatus.Missing)]
    [InlineData(ProjectDocumentSyncStatus.Damaged)]
    public async Task DownloadAsync_LostFileWithServerCopy_ServesTheServerOriginal(ProjectDocumentSyncStatus status)
    {
        var document = AddLostDocument(status, "/files/contracts/signed.pdf");
        storage.Setup(item => item.OpenRead(project.Id, document.LocalPath))
            .Returns(() => new MemoryStream("original"u8.ToArray()));

        var download = await service.DownloadAsync(project.Id, document.Id, 7, true);
        using var received = new MemoryStream();
        await download!.WriteToAsync(received, default);

        Assert.Equal("original"u8.ToArray(), received.ToArray());
        drive.Verify(item => item.DownloadAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DownloadAsync_MissingFileWithoutServerCopy_SaysTheFileIsGone()
    {
        var document = AddLostDocument(ProjectDocumentSyncStatus.Missing, "");

        var error = await Assert.ThrowsAsync<ProjectDocumentFileMissingException>(() =>
            service.DownloadAsync(project.Id, document.Id, 7, true));

        Assert.Contains("Google Drive", error.Message);
    }

    [Fact]
    public async Task DeleteAsync_MissingFile_LetsTheOperatorRemoveTheRecord()
    {
        var document = AddLostDocument(ProjectDocumentSyncStatus.Missing, "");

        Assert.True(await service.DeleteAsync(project.Id, document.Id, 7, true));

        Assert.Equal(ProjectDocumentDesiredOperation.Delete, document.DesiredOperation);
    }

    // The survey screen shows a lost photo as failed with its Retry button, which comes through here.
    [Fact]
    public async Task RetryExistingManagedFileAsync_MissingFile_QueuesANewCopy()
    {
        var document = AddLostDocument(ProjectDocumentSyncStatus.Missing, "/uploads/surveys/photo.jpg");
        document.SourceModule = ProjectDocumentSourceModule.Survey;
        document.SourceType = ProjectDocumentSourceType.ExistingManagedFile;
        document.SourceEntityType = "SurveyMedia";
        document.SourceSlot = "file";
        document.SourceRecordId = 5;
        db.SaveChanges();
        storage.Setup(item => item.OpenRead(project.Id, document.LocalPath)).Returns(() => new MemoryStream([1]));

        Assert.True(await service.RetryExistingManagedFileAsync(project.Id, ProjectDocumentSourceModule.Survey,
            "SurveyMedia", "file", 5, "/uploads/surveys/photo.jpg", 7));

        Assert.Equal(ProjectDocumentSyncStatus.Pending, document.SyncStatus);
        Assert.Equal(ProjectDocumentDesiredOperation.Upsert, document.DesiredOperation);
        Assert.Equal(2, document.Generation);
        Assert.Null(document.DriveFileId);
    }

    // A stored path is not a stored file: offering Download or Send again for it would only fail.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ListAsync_LostDocument_ReportsAServerCopyOnlyWhenTheFileIsReallyThere(bool onDisk)
    {
        var document = AddLostDocument(ProjectDocumentSyncStatus.Missing, "/files/project-documents/1/concept.jpg");
        var open = storage.Setup(item => item.OpenRead(project.Id, document.LocalPath));
        if (onDisk) open.Returns(() => new MemoryStream([1]));
        else open.Throws(new FileNotFoundException());

        var listed = Assert.Single((await service.ListAsync(project.Id, 7, true))!);

        Assert.Equal(onDisk, listed.HasServerCopy);
    }

    // The owner's screen finds its file's Drive state by this path; an uploaded file has no owner.
    [Theory]
    [InlineData(ProjectDocumentSourceType.ExistingManagedFile, "/files/acceptance/a.pdf")]
    [InlineData(ProjectDocumentSourceType.ManualUpload, null)]
    public async Task ListAsync_ReportsTheManagedPathOnlyForFilesAnotherRecordOwns(
        ProjectDocumentSourceType sourceType, string? expectedPath)
    {
        var document = AddDocument(ProjectDocumentCategory.ConstructionAcceptance);
        document.SourceType = sourceType;
        document.LocalPath = "/files/acceptance/a.pdf";
        await db.SaveChangesAsync();

        var listed = Assert.Single((await service.ListAsync(project.Id, 7, true))!);

        Assert.Equal(expectedPath, listed.ManagedPath);
    }

    private ProjectDocument AddDocument(ProjectDocumentCategory category)
    {
        var document = new ProjectDocument
        {
            OperationalProjectId = project.Id,
            Category = category,
            LocalPath = $"/files/project-documents/{project.Id}/{Guid.NewGuid():N}.pdf",
            OriginalFileName = "drawing.pdf",
            ContentType = "application/pdf",
            Size = 7,
            Sha256 = new string('a', 64),
            Generation = 1,
            SyncStatus = ProjectDocumentSyncStatus.Pending,
        };
        db.ProjectDocuments.Add(document);
        db.SaveChanges();
        return document;
    }

    private static FormFile FormFile(string content, string fileName)
    {
        var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        return new FormFile(stream, 0, stream.Length, "file", fileName) { Headers = new HeaderDictionary(), ContentType = "application/pdf" };
    }

    public void Dispose() => db.Dispose();

    private sealed class FailingAppDbContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public bool FailNextSave { get; set; }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (FailNextSave)
            {
                FailNextSave = false;
                throw new InvalidOperationException("Forced metadata persistence failure.");
            }
            return base.SaveChangesAsync(cancellationToken);
        }
    }
}
