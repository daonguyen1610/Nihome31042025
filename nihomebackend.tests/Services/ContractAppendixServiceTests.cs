using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Services.HardDelete;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class ContractAppendixServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ContractAppendixService _sut;
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly Contract _contract;
    private readonly int _projectId;
    private readonly string _contentRoot;
    private readonly HardDeleteFileService _deletionFiles;
    private readonly string _databaseName = Guid.NewGuid().ToString();

    public ContractAppendixServiceTests()
    {
        _db = DbContextFactory.Create(_databaseName);
        _db.Customers.Add(new Customer { Name = "C", Type = CustomerType.Company });
        _db.SaveChanges();
        var customerId = _db.Customers.Single().Id;
        var operationalProject = new OperationalProject
        {
            Code = "OP-CONTRACT-VO",
            Name = "Contract appendix project",
            CustomerId = customerId,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();

        _contract = new Contract
        {
            ContractNumber = "HD-TEST-0001",
            CustomerId = customerId,
            OwnerUserId = 100,
            Value = 1_000_000m,
            OperationalProjectId = operationalProject.Id,
        };
        _db.Contracts.Add(_contract);
        _db.SaveChanges();
        _projectId = operationalProject.Id;

        _contentRoot = Path.Combine(Path.GetTempPath(), $"nihome-contract-appendix-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_contentRoot, "wwwroot", "files", "contracts"));
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(item => item.ContentRootPath).Returns(_contentRoot);
        _deletionFiles = new HardDeleteFileService(environment.Object, new HardDeleteFileOptions());
        _sut = new ContractAppendixService(
            _db,
            NullLogger<ContractAppendixService>.Instance,
            _projectDocuments.Object,
            NoApprovers(_db),
            environment.Object, deletionFiles: _deletionFiles);
    }

    /// <summary>Emails with nobody holding the approver right and no request address, so these tests stay about the VO.</summary>
    private static ContractAppendixEmails NoApprovers(AppDbContext db)
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(p => p.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        return new ContractAppendixEmails(db,
            new ApprovalEmailService(db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
                NullLogger<ApprovalEmailService>.Instance),
            permissions.Object, Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>(),
            NullLogger<ContractAppendixEmails>.Instance);
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_contentRoot)) Directory.Delete(_contentRoot, recursive: true);
    }

    private UpsertContractAppendixRequest Req(decimal delta = 50_000m, string title = "T", string reason = "R") =>
        new() { Title = title, Reason = reason, ValueDelta = delta };

    [Fact]
    public async Task ApproveAsync_NegativeVo_ClosesInstalmentsAlreadyCollected_AndDropsUnsentDemands()
    {
        _contract.Direction = ContractDirection.Upstream;
        var milestone = new ContractPaymentMilestone
        {
            ContractId = _contract.Id,
            Order = 1,
            Name = "All",
            PercentValue = 100m,
            Status = PaymentMilestoneStatus.Requested,
        };
        _db.ContractPaymentMilestones.Add(milestone);
        _db.ContractReceipts.Add(new ContractReceipt
        {
            Milestone = milestone,
            Amount = 800_000m,
            Currency = "VND",
            ExchangeRateToVnd = 1m,
            ReceivedOn = new DateOnly(2026, 4, 1),
            Reference = "PT-1",
        });
        _db.PaymentDemandDocuments.Add(new PaymentDemandDocument { Milestone = milestone });
        await _db.SaveChangesAsync();
        var vo = await _sut.CreateAsync(_contract.Id, Req(delta: -200_000m), 100, true);
        await _sut.SubmitAsync(_contract.Id, vo!.Id, 100, true);

        await _sut.ApproveAsync(_contract.Id, vo.Id, "ok", callerUserId: 200, canSeeAll: true);

        Assert.Equal(PaymentMilestoneStatus.Paid, (await _db.ContractPaymentMilestones.SingleAsync()).Status);
        Assert.Empty(await _db.PaymentDemandDocuments.ToListAsync());
    }

    [Fact]
    public async Task Create_AllocatesVoNumberStartingAtOne()
    {
        var vo = await _sut.CreateAsync(_contract.Id, Req(), callerUserId: 100, canSeeAll: true);
        Assert.NotNull(vo);
        Assert.Equal(1, vo!.VoNumber);
        Assert.Equal(ContractAppendixStatus.Draft, vo.Status);
    }

    [Fact]
    public async Task Create_AllocatesSequenceWithinOwningContract()
    {
        var first = await _sut.CreateAsync(_contract.Id, Req(), callerUserId: 100, canSeeAll: true);
        var second = await _sut.CreateAsync(_contract.Id, Req(title: "T2"), callerUserId: 100, canSeeAll: true);

        Assert.Equal(1, first!.VoNumber);
        Assert.Equal(2, second!.VoNumber);
        Assert.All(_db.ContractAppendices, appendix => Assert.Equal(_contract.Id, appendix.ContractId));
    }

    [Fact]
    public async Task Create_ThrowsOnZeroDelta()
    {
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(_contract.Id, Req(delta: 0m), 100, true));
    }

    [Fact]
    public async Task SubmitApprove_Workflow_Advances()
    {
        var vo = await _sut.CreateAsync(_contract.Id, Req(delta: 25_000m), 100, true);
        var submitted = await _sut.SubmitAsync(_contract.Id, vo!.Id, 100, true);
        Assert.Equal(ContractAppendixStatus.Submitted, submitted!.Status);
        Assert.NotNull(submitted.SubmittedAt);

        var approved = await _sut.ApproveAsync(_contract.Id, vo.Id, "ok", callerUserId: 200, canSeeAll: true);
        Assert.Equal(ContractAppendixStatus.Approved, approved!.Status);
        Assert.NotNull(approved.DecidedAt);
        Assert.Equal("ok", approved.DecisionNote);
    }

    [Fact]
    public async Task Reject_RequiresNote()
    {
        var vo = await _sut.CreateAsync(_contract.Id, Req(), 100, true);
        await _sut.SubmitAsync(_contract.Id, vo!.Id, 100, true);
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.RejectAsync(_contract.Id, vo.Id, note: null, 200, true));
        var rejected = await _sut.RejectAsync(_contract.Id, vo.Id, note: "bad", 200, true);
        Assert.Equal(ContractAppendixStatus.Rejected, rejected!.Status);
    }

    [Fact]
    public async Task Update_LockedOnceSubmitted()
    {
        var vo = await _sut.CreateAsync(_contract.Id, Req(), 100, true);
        await _sut.SubmitAsync(_contract.Id, vo!.Id, 100, true);
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.UpdateAsync(_contract.Id, vo.Id, Req(delta: 99_000m), 100, true));
    }

    [Fact]
    public async Task Update_RejectedRow_ResetsToDraft()
    {
        var vo = await _sut.CreateAsync(_contract.Id, Req(), 100, true);
        await _sut.SubmitAsync(_contract.Id, vo!.Id, 100, true);
        await _sut.RejectAsync(_contract.Id, vo.Id, "no", 200, true);
        var edited = await _sut.UpdateAsync(_contract.Id, vo.Id, Req(delta: 88_000m, title: "T2"), 100, true);
        Assert.NotNull(edited);
        Assert.Equal(ContractAppendixStatus.Draft, edited!.Status);
        Assert.Null(edited.SubmittedAt);
        Assert.Null(edited.DecidedAt);
    }

    [Fact]
    public async Task CreateAndUpdate_KeepMultipleFiles()
    {
        var first = CreateManagedFile("first.pdf");
        var second = CreateManagedFile("second.pdf");
        var request = Req();
        request.Files =
        [
            new() { FilePath = first, OriginalFileName = "first.pdf", FileSize = 10, ContentType = "application/pdf" },
            new() { FilePath = second, OriginalFileName = "second.pdf", FileSize = 20, ContentType = "application/pdf" },
        ];

        var created = await _sut.CreateAsync(_contract.Id, request, 100, true);

        Assert.Equal(2, created!.Files.Count);
        Assert.Equal(first, created.FilePath);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            _projectId, ProjectDocumentCategory.FinanceContracts, ProjectDocumentSourceModule.Crm,
            nameof(ContractAppendix), "file", created.Id, It.IsAny<string>(), It.IsAny<string>(),
            _contract.CustomerId, _contract.Id, 100, It.IsAny<CancellationToken>()), Times.Exactly(2));

        var update = Req(title: "Updated");
        update.Files = [request.Files[1]];
        var updated = await _sut.UpdateAsync(_contract.Id, created.Id, update, 100, true);

        Assert.Single(updated!.Files);
        Assert.Equal(second, updated.Files[0].FilePath);
        Assert.False(File.Exists(FullPath(first)));
        Assert.True(File.Exists(FullPath(second)));
    }

    [Fact]
    public async Task Update_ReplacingManagedFile_DeletesPreviousFile()
    {
        var previousPath = CreateManagedFile("previous.pdf");
        var request = Req();
        request.FilePath = previousPath;
        var vo = await _sut.CreateAsync(_contract.Id, request, 100, true);

        var replacement = Req(title: "Updated");
        replacement.FilePath = CreateManagedFile("replacement.pdf");
        await _sut.UpdateAsync(_contract.Id, vo!.Id, replacement, 100, true);

        Assert.False(File.Exists(FullPath(previousPath)));
        Assert.True(File.Exists(FullPath(replacement.FilePath)));
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _projectId, ProjectDocumentSourceModule.Crm, nameof(ContractAppendix), "file",
            vo.Id, previousPath, 100, It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            _projectId, ProjectDocumentCategory.FinanceContracts, ProjectDocumentSourceModule.Crm,
            nameof(ContractAppendix), "file", vo.Id, replacement.FilePath!,
            Path.GetFileName(replacement.FilePath), _contract.CustomerId, _contract.Id, 100,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_RemovingSharedFile_PreservesArchivedAppendixAttachment()
    {
        var request = Req();
        request.FilePath = CreateManagedFile("shared.pdf");
        var archived = (await _sut.CreateAsync(_contract.Id, request, 100, true))!;
        var draft = (await _sut.CreateAsync(_contract.Id, request, 100, true))!;
        await _sut.ArchiveAsync(_contract.Id, archived.Id, "Keep the file", 100, true);

        await _sut.UpdateAsync(_contract.Id, draft.Id, Req(), 100, true);
        var restored = (await _sut.RestoreAsync(_contract.Id, archived.Id, 100, true))!;

        Assert.Equal(request.FilePath, Assert.Single(restored.Files).FilePath);
        Assert.True(File.Exists(FullPath(request.FilePath)));
    }

    [Theory]
    [InlineData(ContractAppendixStatus.Draft)]
    [InlineData(ContractAppendixStatus.Submitted)]
    [InlineData(ContractAppendixStatus.Approved)]
    [InlineData(ContractAppendixStatus.Rejected)]
    public async Task ArchiveAndRestore_PreserveWorkflowAndFiles(ContractAppendixStatus status)
    {
        var request = Req();
        request.FilePath = CreateManagedFile($"restore-{status}.pdf");
        var vo = (await _sut.CreateAsync(_contract.Id, request, 100, false))!;
        if (status != ContractAppendixStatus.Draft)
            vo = (await _sut.SubmitAsync(_contract.Id, vo.Id, 100, false))!;
        if (status == ContractAppendixStatus.Approved)
            vo = (await _sut.ApproveAsync(_contract.Id, vo.Id, "Approved", 200, true))!;
        if (status == ContractAppendixStatus.Rejected)
            vo = (await _sut.RejectAsync(_contract.Id, vo.Id, "Rejected", 200, true))!;
        var needsApprover = status is ContractAppendixStatus.Approved or ContractAppendixStatus.Submitted;
        var actor = needsApprover ? 200 : 100;

        Assert.True(await _sut.ArchiveAsync(_contract.Id, vo.Id, "  Test archive  ", actor, needsApprover));
        var archived = (await _sut.GetAsync(_contract.Id, vo.Id, 100, false))!;
        Assert.Equal(ContractAppendixStatus.Archived, archived.Status);
        Assert.Equal(status, archived.ArchivedFromStatus);
        Assert.Equal("Test archive", archived.ArchiveReason);
        Assert.Equal("CONTRACT_APPENDIX_ALREADY_ARCHIVED", (await Assert.ThrowsAsync<ContractAppendixOperationException>(
            () => _sut.ArchiveAsync(_contract.Id, vo.Id, "Again", actor, needsApprover))).Code);

        var restored = (await _sut.RestoreAsync(_contract.Id, vo.Id, actor, needsApprover))!;
        Assert.Equal(status, restored.Status);
        Assert.Equal(vo.SubmittedByUserId, restored.SubmittedByUserId);
        Assert.Equal(vo.SubmittedAt, restored.SubmittedAt);
        Assert.Equal(vo.DecidedByUserId, restored.DecidedByUserId);
        Assert.Equal(vo.DecidedAt, restored.DecidedAt);
        Assert.Equal(vo.DecisionNote, restored.DecisionNote);
        Assert.Equal(request.FilePath, Assert.Single(restored.Files).FilePath);
        Assert.True(File.Exists(FullPath(request.FilePath)));
        Assert.Null(restored.RestoreUntil);
        Assert.Equal("CONTRACT_APPENDIX_NOT_ARCHIVED", (await Assert.ThrowsAsync<ContractAppendixOperationException>(
            () => _sut.RestoreAsync(_contract.Id, vo.Id, actor, needsApprover))).Code);
    }

    [Fact]
    public async Task Purge_RecordsDurableFileCleanupAndPreservesContract()
    {
        var request = Req();
        request.FilePath = CreateManagedFile("purge.pdf");
        var vo = (await _sut.CreateAsync(_contract.Id, request, 100, false))!;
        await _sut.ArchiveAsync(_contract.Id, vo.Id, "Archive before deleting", 100, false);
        var impact = (await _sut.GetDeletionImpactAsync(_contract.Id, vo.Id, 200, true))!;

        Assert.True(await _sut.PurgeAsync(_contract.Id, vo.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, 200, true));
        Assert.Empty(_db.ContractAppendices);
        Assert.Single(_db.Contracts);
        Assert.Single(_db.Customers);
        var operation = await _db.HardDeleteOperations.Include(item => item.Items).SingleAsync();
        Assert.Equal(HardDeleteOperationStatus.Ready, operation.Status);
        var storage = new Mock<IHardDeleteFileService>();
        storage.Setup(item => item.QuarantineAsync(operation.Id, request.FilePath!, It.IsAny<CancellationToken>()))
            .Returns((Guid id, string path, CancellationToken ct) => _deletionFiles.QuarantineAsync(id, path, ct));
        storage.Setup(item => item.PurgeAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("File is busy"));
        var cleanup = new HardDeleteOperationService(_db, storage.Object, Mock.Of<IGoogleDriveAdapter>(),
            new HardDeleteResourceHandlerRegistry([]), NullLogger<HardDeleteOperationService>.Instance);
        Assert.Equal(HardDeleteOperationStatus.Failed, (await cleanup.ProcessAsync(operation.Id)).Status);
        var file = Assert.Single(operation.Items, item => item.Kind == HardDeleteItemKind.LocalFile);
        Assert.Equal(HardDeleteItemStatus.Quarantined, file.Status);
        Assert.NotNull(file.QuarantinePath);
        Assert.True(File.Exists(FullPath(file.QuarantinePath)));
        Assert.False(File.Exists(FullPath(request.FilePath)));
        storage.Setup(item => item.PurgeAsync(file.QuarantinePath, It.IsAny<CancellationToken>()))
            .Returns((string? path, CancellationToken ct) => _deletionFiles.PurgeAsync(path, ct));
        Assert.True((await cleanup.ProcessAsync(operation.Id)).IsComplete);
        Assert.False(File.Exists(FullPath(file.QuarantinePath)));
        Assert.False(File.Exists(FullPath(request.FilePath)));
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _projectId, ProjectDocumentSourceModule.Crm, nameof(ContractAppendix), "file",
            vo.Id, request.FilePath!, 200, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Purge_KeepsAFileAnotherRecordStillUses()
    {
        var request = Req();
        request.FilePath = CreateManagedFile("shared.pdf");
        var vo = (await _sut.CreateAsync(_contract.Id, request, 100, false))!;
        await _sut.ArchiveAsync(_contract.Id, vo.Id, "Archive before deleting", 100, false);
        _db.ContractAttachments.Add(new ContractAttachment { ContractId = _contract.Id, FilePath = request.FilePath });
        _db.ProjectDocuments.Add(new ProjectDocument
        {
            OperationalProjectId = _projectId,
            SourceModule = ProjectDocumentSourceModule.Crm,
            SourceEntityType = nameof(ContractAttachment),
            SourceSlot = "file",
            SourceRecordId = 1,
            LocalPath = request.FilePath,
        });
        await _db.SaveChangesAsync();
        var impact = (await _sut.GetDeletionImpactAsync(_contract.Id, vo.Id, 200, true))!;

        Assert.True(impact.CanDelete);
        Assert.Equal(DeletionImpactActions.Unlink,
            Assert.Single(impact.Items, item => item.Key == "contractAppendix.sharedFiles").Action);
        Assert.True(await _sut.PurgeAsync(_contract.Id, vo.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, 200, true));
        Assert.Empty(_db.ContractAppendices);
        Assert.Empty(_db.HardDeleteOperations);
        Assert.True(File.Exists(FullPath(request.FilePath)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Purge_FollowsTheDriveDeleteSwitch(bool deleteOnDrive)
    {
        var drive = new Mock<IGoogleDriveSettingsStore>();
        drive.Setup(item => item.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleDriveOptions { DeleteDriveFilesOnWebDelete = deleteOnDrive });
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(item => item.ContentRootPath).Returns(_contentRoot);
        var sut = new ContractAppendixService(_db, NullLogger<ContractAppendixService>.Instance, _projectDocuments.Object,
            NoApprovers(_db), environment.Object, deletionFiles: _deletionFiles, driveSettings: drive.Object);
        var request = Req();
        request.FilePath = CreateManagedFile("synced.pdf");
        var vo = (await sut.CreateAsync(_contract.Id, request, 100, false))!;
        await sut.ArchiveAsync(_contract.Id, vo.Id, "Archive before deleting", 100, false);
        var document = new ProjectDocument
        {
            OperationalProjectId = _projectId,
            SourceModule = ProjectDocumentSourceModule.Crm,
            SourceEntityType = nameof(ContractAppendix),
            SourceSlot = "file",
            SourceRecordId = vo.Id,
            LocalPath = request.FilePath,
            DriveFileId = "drive-1",
            SyncStatus = ProjectDocumentSyncStatus.Synced,
        };
        _db.ProjectDocuments.Add(document);
        await _db.SaveChangesAsync();
        var impact = (await sut.GetDeletionImpactAsync(_contract.Id, vo.Id, 200, true))!;

        Assert.Equal(deleteOnDrive ? DeletionImpactActions.Delete : DeletionImpactActions.Unlink,
            Assert.Single(impact.Items, item => item.Key == "contractAppendix.driveCopies").Action);
        Assert.True(await sut.PurgeAsync(_contract.Id, vo.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, 200, true));
        // Keeping the copy means the sync worker must lose its handle on it.
        Assert.Equal(deleteOnDrive ? "drive-1" : null, document.DriveFileId);
    }

    [Fact]
    public async Task Archive_StoresEffectiveRetentionAndExpiredAppendixCannotBeRestored()
    {
        var first = (await _sut.CreateAsync(_contract.Id, Req(), 100, false))!;
        await _sut.ArchiveAsync(_contract.Id, first.Id, "Original retention", 100, false);
        _db.SiteSettings.Add(new SiteSettings { ArchiveRetentionDays = 10 });
        await _db.SaveChangesAsync();
        var second = (await _sut.CreateAsync(_contract.Id, Req(), 100, false))!;
        await _sut.ArchiveAsync(_contract.Id, second.Id, "New retention", 100, false);

        var rows = (await _sut.ListAsync(_contract.Id, 100, false))!;
        Assert.Equal(TimeSpan.FromDays(30), rows[0].RestoreUntil - rows[0].ArchivedAt);
        Assert.Equal(TimeSpan.FromDays(10), rows[1].RestoreUntil - rows[1].ArchivedAt);
        var expired = _db.ContractAppendices.Single(item => item.Id == first.Id);
        expired.RestoreUntil = DateTime.UtcNow.AddSeconds(-1);
        await _db.SaveChangesAsync();
        Assert.Equal("CONTRACT_APPENDIX_RESTORE_EXPIRED", (await Assert.ThrowsAsync<ContractAppendixOperationException>(
            () => _sut.RestoreAsync(_contract.Id, first.Id, 100, false))).Code);
        Assert.Equal(ContractAppendixStatus.Archived, expired.Status);
    }

    [Fact]
    public async Task Archive_RejectsInvalidReasonAndBlocksWorkflowWhileArchived()
    {
        var vo = (await _sut.CreateAsync(_contract.Id, Req(), 100, false))!;
        foreach (var invalid in new[] { " a ", new string('a', 501) })
            Assert.Equal("CONTRACT_APPENDIX_ARCHIVE_REASON_INVALID", (await Assert.ThrowsAsync<ContractAppendixOperationException>(
                () => _sut.ArchiveAsync(_contract.Id, vo.Id, invalid, 100, false))).Code);
        Assert.True(await _sut.ArchiveAsync(_contract.Id, vo.Id, "Valid reason", 100, false));

        await Assert.ThrowsAsync<ContractAppendixOperationException>(() => _sut.UpdateAsync(_contract.Id, vo.Id, Req(), 100, false));
        await Assert.ThrowsAsync<ContractAppendixOperationException>(() => _sut.SubmitAsync(_contract.Id, vo.Id, 100, false));
        await Assert.ThrowsAsync<ContractAppendixOperationException>(() => _sut.ApproveAsync(_contract.Id, vo.Id, null, 200, true));
        await Assert.ThrowsAsync<ContractAppendixOperationException>(() => _sut.RejectAsync(_contract.Id, vo.Id, "Rejected", 200, true));
    }

    [Fact]
    public async Task ApprovalLoadedBeforeArchive_CannotOverwriteArchive()
    {
        var vo = (await _sut.CreateAsync(_contract.Id, Req(), 100, false))!;
        await _sut.SubmitAsync(_contract.Id, vo.Id, 100, false);
        await using var approverDb = DbContextFactory.Create(_databaseName);
        _ = await approverDb.ContractAppendices.SingleAsync(item => item.Id == vo.Id);
        var approver = new ContractAppendixService(approverDb, NullLogger<ContractAppendixService>.Instance,
            _projectDocuments.Object, NoApprovers(approverDb));
        await _sut.ArchiveAsync(_contract.Id, vo.Id, "Prior archive", 200, true);

        await Assert.ThrowsAsync<CrmConcurrencyException>(() => approver.ApproveAsync(_contract.Id, vo.Id, null, 201, true));
        Assert.Equal(ContractAppendixStatus.Archived, (await _sut.GetAsync(_contract.Id, vo.Id, 100, false))!.Status);
    }

    [Fact]
    public async Task ArchivedSecondaryAttachment_RemainsReferencedForFileCleanup()
    {
        var request = Req();
        request.Files = [new() { FilePath = "/files/contracts/primary.pdf" }, new() { FilePath = "/files/contracts/secondary.pdf" }];
        var vo = (await _sut.CreateAsync(_contract.Id, request, 100, false))!;
        await _sut.ArchiveAsync(_contract.Id, vo.Id, "Keep both files", 100, false);

        var referenced = await ReferencedManagedFiles.GetAsync(_db);
        Assert.Contains("/files/contracts/primary.pdf", referenced);
        Assert.Contains("/files/contracts/secondary.pdf", referenced);
    }

    [Theory]
    [InlineData("VO", "VO-1")]
    [InlineData("QS", "QS-01")]
    [InlineData("BOQ", "BOQ #1")]
    public async Task Archive_RejectsReferencesAndNamesTheRecord(string referenceType, string label)
    {
        var vo = (await _sut.CreateAsync(_contract.Id, Req(), 100, false))!;
        switch (referenceType)
        {
            case "VO":
                _db.VariationOrders.Add(new VariationOrder { ContractAppendixId = vo.Id, Number = 1, Title = "Extra work" });
                break;
            case "QS":
                _db.ConstructionQsBatches.Add(new ConstructionQsBatch { ContractAppendixId = vo.Id, Code = label });
                break;
            case "BOQ":
                _db.ProjectBoqRevisions.Add(new ProjectBoqRevision { SourceContractAppendixId = vo.Id, RevisionNumber = 1 });
                break;
        }
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ContractAppendixOperationException>(
            () => _sut.ArchiveAsync(_contract.Id, vo.Id, "Archive adjustment", 100, false));
        Assert.Equal("CONTRACT_APPENDIX_IN_USE", error.Code);
        Assert.Contains(label, error.Message);
        Assert.Equal(ContractAppendixStatus.Draft, _db.ContractAppendices.Single().Status);
    }

    [Fact]
    public async Task List_ReturnsNullWhenSalesDoesNotOwn()
    {
        var rows = await _sut.ListAsync(_contract.Id, callerUserId: 999, canSeeAll: false);
        Assert.Null(rows);
    }

    [Fact]
    public async Task Update_CannotAddressAppendixThroughAnotherContract()
    {
        var vo = await _sut.CreateAsync(_contract.Id, Req(), 100, true);
        var otherContract = new Contract
        {
            ContractNumber = "HD-TEST-0002",
            CustomerId = _contract.CustomerId,
            OwnerUserId = 100,
            Value = 2_000_000m,
        };
        _db.Contracts.Add(otherContract);
        await _db.SaveChangesAsync();

        var updated = await _sut.UpdateAsync(otherContract.Id, vo!.Id, Req(title: "Cross contract"), 100, true);

        Assert.Null(updated);
        Assert.Equal("T", _db.ContractAppendices.Single().Title);
    }

    private string CreateManagedFile(string fileName)
    {
        var relativePath = $"/files/contracts/{fileName}";
        File.WriteAllText(FullPath(relativePath), "contract appendix");
        return relativePath;
    }

    private string FullPath(string? relativePath) =>
        Path.Combine(_contentRoot, "wwwroot", relativePath!.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
}
