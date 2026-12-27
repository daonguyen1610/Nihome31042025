using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Unit coverage for the NIH-143 partial acceptance service — state
/// machine, code allocation, filter roll-ups, update lock on
/// Approved/Cancelled and hard-delete rules.
/// </summary>
public class AcceptanceRecordServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<IBusinessDocumentStorageService> _documentStorage = new();
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly AcceptanceRecordService _sut;
    private readonly int _userId;
    // The reviewer (head of Thi công) is never the person who drafted the record.
    private readonly int _reviewerId;
    private readonly int _projectId;
    private readonly int _taskId;

    public AcceptanceRecordServiceTests()
    {
        _db = DbContextFactory.Create();
        _sut = new AcceptanceRecordService(
            _db,
            NullLogger<AcceptanceRecordService>.Instance,
            _documentStorage.Object,
            _projectDocuments.Object);

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000143",
            FullName = "Acceptance Tester",
            Email = "acc.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);
        var reviewer = new ApplicationUser
        {
            PhoneNumber = "0900000144",
            FullName = "Acceptance Reviewer",
            Email = "acc.reviewer@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(reviewer);
        var customer = new Customer { Name = "AccCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();

        var project = new DesignProject
        {
            ProjectCode = "DP-2026-ACC-A",
            Name = "Acceptance fixture",
            CustomerId = customer.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        var operationalProject = new OperationalProject
        {
            Code = "OP-ACC-001",
            Name = "Acceptance operational project",
            CustomerId = customer.Id,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();
        project.OperationalProjectId = operationalProject.Id;
        _db.DesignProjects.Add(project);
        _db.SaveChanges();

        var task = new ConstructionTask
        {
            DesignProjectId = project.Id,
            TaskCode = "T-001",
            Name = "Foundation",
            PlannedStart = new DateOnly(2026, 6, 1),
            PlannedEnd = new DateOnly(2026, 6, 20),
            Status = ConstructionTaskStatus.InProgress,
        };
        _db.ConstructionTasks.Add(task);
        _db.SaveChanges();

        _userId = user.Id;
        _reviewerId = reviewer.Id;
        _projectId = project.Id;
        _taskId = task.Id;
    }

    private CreateAcceptanceRecordRequest Req(string? title = null, DateOnly? date = null, int? taskId = null)
        => new()
        {
            DesignProjectId = _projectId,
            Title = title ?? "Nghiệm thu",
            AcceptanceDate = date ?? new DateOnly(2026, 6, 15),
            ConstructionTaskId = taskId,
        };

    [Fact]
    public async Task UpdateAsync_keeps_a_link_to_a_task_archived_since_but_refuses_a_new_one()
    {
        var task = _db.ConstructionTasks.Single(x => x.Id == _taskId);
        task.OperationalProjectId = _db.DesignProjects.Single(x => x.Id == _projectId).OperationalProjectId!.Value;
        _db.SaveChanges();
        var record = await _sut.CreateAsync(Req("Linked", taskId: _taskId), _userId);
        task.ArchivedAt = DateTime.UtcNow;
        _db.SaveChanges();
        var edit = new UpdateAcceptanceRecordRequest
        {
            Title = "Linked",
            AcceptanceDate = new DateOnly(2026, 6, 15),
            ConstructionTaskId = _taskId,
        };

        Assert.Equal(_taskId, (await _sut.UpdateAsync(record.Id, edit, _userId))!.ConstructionTaskId);
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.CreateAsync(Req("New link", taskId: _taskId), _userId));
    }

    [Fact]
    public async Task CreateAsync_allocates_sequential_code()
    {
        var a = await _sut.CreateAsync(Req("A1"), _userId);
        var b = await _sut.CreateAsync(Req("A2"), _userId);
        var c = await _sut.CreateAsync(Req("A3"), _userId);
        Assert.Equal("A-001", a.AcceptanceCode);
        Assert.Equal("A-002", b.AcceptanceCode);
        Assert.Equal("A-003", c.AcceptanceCode);
        Assert.Equal("Draft", a.Status);
    }

    [Fact]
    public async Task CreateAsync_stages_each_managed_document_with_record_identity()
    {
        var request = Req("Staged acceptance");
        request.Documents = JsonSerializer.Serialize(new[]
        {
            "/files/business-documents/acceptance/minutes.pdf",
            "/files/business-documents/acceptance/photos.zip",
        });

        var created = await _sut.CreateAsync(request, _userId);

        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            It.IsAny<int>(), ProjectDocumentCategory.ConstructionAcceptance,
            ProjectDocumentSourceModule.Acceptance, nameof(AcceptanceRecord), "documents",
            created.Id, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<int?>(),
            _userId, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task CreateAsync_staging_failure_rolls_back_generated_record()
    {
        _projectDocuments.Setup(staging => staging.StageExistingManagedFileAsync(
                It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(), It.IsAny<ProjectDocumentSourceModule>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("staging failed"));
        var request = Req("Rollback acceptance");
        request.Documents = "[\"/files/business-documents/acceptance/rollback.pdf\"]";

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.CreateAsync(request, _userId));

        Assert.Empty(await _db.AcceptanceRecords.ToListAsync());
    }

    [Fact]
    public async Task UpdateAsync_stages_only_removed_and_added_paths_and_is_idempotent()
    {
        var request = Req("Acceptance diff");
        request.Documents = "[\"/files/business-documents/acceptance/old.pdf\"]";
        var created = await _sut.CreateAsync(request, _userId);
        var update = new UpdateAcceptanceRecordRequest
        {
            Title = created.Title,
            AcceptanceDate = created.AcceptanceDate,
            Documents = "[\"/files/business-documents/acceptance/new.pdf\"]",
        };

        await _sut.UpdateAsync(created.Id, update, _userId);
        await _sut.UpdateAsync(created.Id, update, _userId);

        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            It.IsAny<int>(), ProjectDocumentSourceModule.Acceptance, nameof(AcceptanceRecord),
            "documents", created.Id, "/files/business-documents/acceptance/old.pdf", _userId,
            It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            It.IsAny<int>(), ProjectDocumentCategory.ConstructionAcceptance,
            ProjectDocumentSourceModule.Acceptance, nameof(AcceptanceRecord), "documents",
            created.Id, "/files/business-documents/acceptance/new.pdf", "new.pdf",
            It.IsAny<int?>(), It.IsAny<int?>(), _userId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_rejects_blank_title()
    {
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.CreateAsync(Req(title: "   "), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_project()
    {
        var req = Req("A");
        req.DesignProjectId = 9999;
        var missing = await Assert.ThrowsAsync<ConstructionProjectKeyException>(
            () => _sut.CreateAsync(req, _userId));
        Assert.Equal(ConstructionProjectKey.DossierNotFoundCode, missing.Code);
    }

    [Fact]
    public async Task CreateAsync_rejects_task_from_other_project()
    {
        var other = new DesignProject
        {
            ProjectCode = "DP-2026-ACC-B",
            Name = "Other",
            CustomerId = _db.Customers.First().Id,
        };
        _db.DesignProjects.Add(other);
        _db.SaveChanges();
        var otherTask = new ConstructionTask
        {
            DesignProjectId = other.Id,
            TaskCode = "T-X",
            Name = "X",
            PlannedStart = new DateOnly(2026, 1, 1),
            PlannedEnd = new DateOnly(2026, 1, 2),
        };
        _db.ConstructionTasks.Add(otherTask);
        _db.SaveChanges();

        var ex = await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.CreateAsync(Req(taskId: otherTask.Id), _userId));
        Assert.Contains("không thuộc", ex.Message);

        var record = await _sut.CreateAsync(Req("Own task only"), _userId);
        var onEdit = await Assert.ThrowsAsync<AcceptanceRecordOperationException>(() => _sut.UpdateAsync(record.Id,
            new UpdateAcceptanceRecordRequest { Title = "Own task only", AcceptanceDate = new DateOnly(2026, 6, 15), ConstructionTaskId = otherTask.Id },
            _userId));
        Assert.Contains("không thuộc", onEdit.Message);
        Assert.Null((await _sut.GetAsync(record.Id, _userId, true))!.ConstructionTaskId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not JSON")]
    public async Task Approval_files_a_copy_when_the_document_list_is_missing_or_invalid(string? documents)
    {
        var pdfs = new LockedPdfFixture(_db);
        var service = new AcceptanceRecordService(_db, NullLogger<AcceptanceRecordService>.Instance,
            _documentStorage.Object, _projectDocuments.Object, lockedPdfs: pdfs.Service);
        var record = await service.CreateAsync(Req("Foundation"), _userId);
        await service.TransitionAsync(record.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        _db.AcceptanceRecords.Single(x => x.Id == record.Id).Documents = documents;
        await _db.SaveChangesAsync();

        var approved = await service.ApproveAsync(record.Id, new TransitionAcceptanceStatusRequest { Status = "Approved" }, _reviewerId);

        Assert.Equal("Approved", approved!.Status);
        pdfs.AssertCopy<AcceptanceRecord>(record.Id, $"OP-ACC-001_BB-07_{record.AcceptanceCode}_v1.pdf",
            ProjectDocumentCategory.ConstructionAcceptance);
    }

    [Fact]
    public async Task Approval_files_one_acceptance_copy_until_purge()
    {
        var pdfs = new LockedPdfFixture(_db);
        var service = new AcceptanceRecordService(_db, NullLogger<AcceptanceRecordService>.Instance,
            _documentStorage.Object, _projectDocuments.Object, lockedPdfs: pdfs.Service);
        var record = await service.CreateAsync(Req("Foundation"), _userId);
        await service.TransitionAsync(record.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        Assert.Empty(pdfs.Files);

        await service.ApproveAsync(record.Id, new TransitionAcceptanceStatusRequest { Status = "Approved" }, _reviewerId);
        var copy = pdfs.AssertCopy<AcceptanceRecord>(record.Id, $"OP-ACC-001_BB-07_{record.AcceptanceCode}_v1.pdf",
            ProjectDocumentCategory.ConstructionAcceptance);

        await Archive(record.Id);
        var impact = (await service.GetDeletionImpactAsync(record.Id, _userId, true))!;
        LockedPdfFixture.AssertPreview(impact, copy);
        await service.PurgeAsync(record.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, _userId, true);
        pdfs.AssertPurged(copy);
    }

    [Fact]
    public async Task Transition_walks_draft_submitted_approved()
    {
        var a = await _sut.CreateAsync(Req("Full flow"), _userId);
        var submitted = await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        Assert.Equal("Submitted", submitted!.Status);
        Assert.NotNull(submitted.SubmittedAt);

        var approved = await _sut.ApproveAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Approved", ResolutionNote = "OK" }, _reviewerId);
        Assert.Equal("Approved", approved!.Status);
        Assert.Equal("OK", approved.ResolutionNote);
    }

    [Fact]
    public async Task Transition_status_endpoint_refuses_Approved()
    {
        var a = await _sut.CreateAsync(Req("X"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        var ex = await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Approved" }, _userId));
        Assert.Contains("/approve", ex.Message);
    }

    [Fact]
    public async Task Reject_then_revise_increments_revision_counter()
    {
        var a = await _sut.CreateAsync(Req("Rev"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        var rejected = await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Rejected", ResolutionNote = "Fix rỗ" }, _reviewerId);
        Assert.Equal("Rejected", rejected!.Status);
        Assert.NotNull(rejected.RejectedAt);
        Assert.Equal(0, rejected.RevisionCount);

        var revised = await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Draft" }, _userId);
        Assert.Equal("Draft", revised!.Status);
        Assert.Equal(1, revised.RevisionCount);
    }

    [Fact]
    public async Task The_author_cannot_approve_or_reject_their_own_record()
    {
        var a = await _sut.CreateAsync(Req("Own"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);

        var own = await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.ApproveAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Approved" }, _userId));
        Assert.Equal("ACCEPTANCE_SELF_REVIEW", own.Code);
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Rejected" }, _userId));
        Assert.Equal("Submitted", (await _sut.GetAsync(a.Id, _userId, true))!.Status);
    }

    [Fact]
    public async Task Transition_rejects_invalid_move()
    {
        var a = await _sut.CreateAsync(Req("Bad"), _userId);
        // Draft -> Rejected is not allowed.
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Rejected" }, _userId));
    }

    [Fact]
    public async Task Cancelled_is_terminal()
    {
        var a = await _sut.CreateAsync(Req("Term"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Cancelled" }, _userId);
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Draft" }, _userId));
    }

    [Fact]
    public async Task UpdateAsync_locked_after_approved()
    {
        var a = await _sut.CreateAsync(Req("Lock"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(a.Id, new TransitionAcceptanceStatusRequest { Status = "Approved" }, _reviewerId);

        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.UpdateAsync(a.Id, new UpdateAcceptanceRecordRequest
            {
                Title = "New",
                AcceptanceDate = new DateOnly(2026, 6, 15),
            }, _userId));
    }

    private int OperationalProjectId => _db.DesignProjects.Single(x => x.Id == _projectId).OperationalProjectId!.Value;

    private async Task<AcceptanceRecordResponse> ApprovedAsync(string title)
    {
        var record = await _sut.CreateAsync(Req(title), _userId);
        await _sut.TransitionAsync(record.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        return (await _sut.ApproveAsync(record.Id, new TransitionAcceptanceStatusRequest { Status = "Approved" }, _reviewerId))!;
    }

    private Task<bool> Archive(int id, bool canApprove = true, string reason = "Lập nhầm") =>
        _sut.ArchiveAsync(id, reason, _userId, canSeeAll: true, canApprove);

    private static async Task<string> CodeOf(Func<Task> action) =>
        (await Assert.ThrowsAsync<RecordArchiveException>(action)).Code;

    [Fact]
    public async Task Archiving_evidence_needs_approve_and_restore_returns_the_same_status()
    {
        var approved = await ApprovedAsync("Evidence");

        Assert.Equal(RecordArchiving.LockedCode, await CodeOf(() => Archive(approved.Id, canApprove: false)));
        Assert.True(await Archive(approved.Id));

        Assert.Empty((await _sut.ListAsync(new AcceptanceRecordListParams(), _userId, true)).Items);
        var archived = Assert.Single((await _sut.ListAsync(
            new AcceptanceRecordListParams { Archived = true }, _userId, true)).Items);
        Assert.Equal("Lập nhầm", archived.ArchiveReason);
        Assert.NotNull(archived.RestoreUntil);

        // Read only while archived.
        Assert.Equal(RecordArchiving.ArchivedCode, await CodeOf(() => _sut.TransitionAsync(
            approved.Id, new TransitionAcceptanceStatusRequest { Status = "Cancelled" }, _userId)));
        Assert.Equal(RecordArchiving.AlreadyArchivedCode, await CodeOf(() => Archive(approved.Id)));
        Assert.Equal(RecordArchiving.LockedCode, await CodeOf(() =>
            _sut.RestoreAsync(approved.Id, _userId, true, canApprove: false)));

        var restored = await _sut.RestoreAsync(approved.Id, _userId, true, canApprove: true);
        Assert.Equal("Approved", restored!.Status);
        Assert.Null(restored.ArchivedAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Approved_record_stays_while_it_is_handover_or_gate_evidence(bool handedOver)
    {
        var approved = await ApprovedAsync("Gate evidence");
        if (handedOver)
            _db.HandoverRecords.Add(new HandoverRecord
            {
                OperationalProjectId = OperationalProjectId,
                HandoverCode = "H-001",
                Title = "Handover",
                Status = HandoverStatus.HandedOver,
            });
        else
            _db.ProjectClosureGates.Add(new ProjectClosureGate { OperationalProjectId = OperationalProjectId });
        await _db.SaveChangesAsync();

        Assert.Equal(RecordArchiving.GateEvidenceCode, await CodeOf(() => Archive(approved.Id)));
    }

    [Fact]
    public async Task Cancelling_an_approved_record_needs_approve_and_no_gate()
    {
        var first = await ApprovedAsync("Cancel me");
        var second = await ApprovedAsync("Gate evidence");
        var cancel = new TransitionAcceptanceStatusRequest { Status = "Cancelled" };

        Assert.Equal(RecordArchiving.LockedCode, await CodeOf(() => _sut.TransitionAsync(first.Id, cancel, _userId)));
        Assert.Equal("Cancelled",
            (await _sut.TransitionAsync(first.Id, cancel, _userId, canApprove: true))!.Status);

        _db.ProjectClosureGates.Add(new ProjectClosureGate { OperationalProjectId = OperationalProjectId });
        await _db.SaveChangesAsync();
        Assert.Equal(RecordArchiving.GateEvidenceCode,
            await CodeOf(() => _sut.TransitionAsync(second.Id, cancel, _userId, canApprove: true)));
    }

    [Theory]
    [InlineData(true, DeletionImpactActions.Delete)]
    [InlineData(false, DeletionImpactActions.Unlink)]
    public async Task Purge_preview_follows_the_drive_setting_and_blocks_a_syncing_file(bool deleteDrive, string action)
    {
        const string path = "/files/business-documents/acceptance/drive.pdf";
        var drive = new Mock<IGoogleDriveSettingsStore>();
        drive.Setup(x => x.GetRuntimeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleDriveOptions { DeleteDriveFilesOnWebDelete = deleteDrive });
        var sut = new AcceptanceRecordService(_db, NullLogger<AcceptanceRecordService>.Instance,
            _documentStorage.Object, _projectDocuments.Object, drive.Object);
        var request = Req("Drive");
        request.Documents = $"[\"{path}\",\"https://example.com/link\"]";
        var record = await sut.CreateAsync(request, _userId);
        await Archive(record.Id);
        var document = new ProjectDocument
        {
            OperationalProjectId = OperationalProjectId,
            SourceEntityType = nameof(AcceptanceRecord),
            SourceRecordId = record.Id,
            LocalPath = path,
            OriginalFileName = "drive.pdf",
            DriveFileId = "drive-1",
            SyncStatus = ProjectDocumentSyncStatus.Synced,
        };
        _db.ProjectDocuments.Add(document);
        await _db.SaveChangesAsync();

        var impact = (await sut.GetDeletionImpactAsync(record.Id, _userId, true))!;
        Assert.Equal(1, Assert.Single(impact.Items, x => x.Key == "construction.record.files").Count);
        Assert.Equal(action, Assert.Single(impact.Items, x => x.Key == "construction.record.driveCopies").Action);

        document.SyncStatus = ProjectDocumentSyncStatus.Processing;
        await _db.SaveChangesAsync();
        var blocked = (await sut.GetDeletionImpactAsync(record.Id, _userId, true))!;
        Assert.False(blocked.CanDelete);
        Assert.Equal(RecordArchiving.PurgeBlockedCode, await CodeOf(() => sut.PurgeAsync(record.Id,
            new ConfirmDeletionRequest { PlanToken = blocked.PlanToken, Confirmation = blocked.RequiredConfirmation },
            _userId, true)));
        Assert.True(await _db.AcceptanceRecords.AnyAsync(x => x.Id == record.Id));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(500)]
    public async Task Archive_accepts_a_reason_at_either_limit(int length)
    {
        var draft = await _sut.CreateAsync(Req("Limit"), _userId);

        Assert.True(await Archive(draft.Id, reason: new string('a', length)));
    }

    [Fact]
    public async Task Archive_and_restore_refuse_a_bad_reason_an_active_record_and_an_expired_window()
    {
        var draft = await _sut.CreateAsync(Req("Draft"), _userId);

        Assert.Equal(RecordArchiving.ReasonCode, await CodeOf(() => Archive(draft.Id, reason: " a ")));
        Assert.Equal(RecordArchiving.ReasonCode, await CodeOf(() => Archive(draft.Id, reason: new string('a', 501))));
        Assert.Equal(RecordArchiving.NotArchivedCode, await CodeOf(() => _sut.RestoreAsync(draft.Id, _userId, true, true)));
        Assert.False(await Archive(999));

        await Archive(draft.Id, canApprove: false);
        (await _db.AcceptanceRecords.SingleAsync(x => x.Id == draft.Id)).RestoreUntil = DateTime.UtcNow.AddMinutes(-1);
        await _db.SaveChangesAsync();
        Assert.Equal(RecordArchiving.RestoreExpiredCode,
            await CodeOf(() => _sut.RestoreAsync(draft.Id, _userId, true, true)));
    }

    [Fact]
    public async Task BulkArchive_reports_each_failure_and_archives_the_rest()
    {
        var draft = await _sut.CreateAsync(Req("Draft"), _userId);
        var approved = await ApprovedAsync("Approved");

        var result = await _sut.BulkArchiveAsync(
            [draft.Id, approved.Id, 999, draft.Id], "Lập trùng", _userId, canSeeAll: true, canApprove: false);

        Assert.Equal(3, result.Requested);
        Assert.Equal([draft.Id], result.ArchivedIds);
        Assert.Equal([approved.Id, 999], result.Failures.Select(x => x.Id));
        Assert.Equal(RecordArchiving.LockedCode, result.Failures[0].Code);
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(() =>
            _sut.BulkArchiveAsync([], "Lập trùng", _userId, true, true));
    }

    [Fact]
    public async Task BulkArchive_fails_only_the_row_that_loses_a_race()
    {
        var clash = await _sut.CreateAsync(Req("Clash"), _userId);
        var other = await _sut.CreateAsync(Req("Other"), _userId);
        _db.SavingChanges += (_, _) =>
        {
            if (_db.ChangeTracker.Entries<AcceptanceRecord>()
                .Any(x => x.Entity.Id == clash.Id && x.State == EntityState.Modified))
                throw new DbUpdateException("deadlock victim");
        };

        var result = await _sut.BulkArchiveAsync([clash.Id, other.Id], "Lập trùng", _userId, true, true);

        Assert.Equal([other.Id], result.ArchivedIds);
        Assert.Equal(RecordArchiving.BulkConflictCode, Assert.Single(result.Failures).Code);
        Assert.Null((await _db.AcceptanceRecords.AsNoTracking().SingleAsync(x => x.Id == clash.Id)).ArchivedAt);
    }

    [Fact]
    public async Task Purge_needs_an_archived_record_and_the_current_plan_and_removes_the_files()
    {
        var request = Req("Purge");
        request.Documents = "[\"/files/business-documents/acceptance/one.pdf\"]";
        var record = await _sut.CreateAsync(request, _userId);
        Assert.Equal(RecordArchiving.NotArchivedCode,
            await CodeOf(() => _sut.GetDeletionImpactAsync(record.Id, _userId, true)));

        await Archive(record.Id);
        var impact = (await _sut.GetDeletionImpactAsync(record.Id, _userId, true))!;
        Assert.Equal(RecordArchiving.PlanChangedCode, await CodeOf(() => _sut.PurgeAsync(record.Id,
            new ConfirmDeletionRequest { PlanToken = "stale", Confirmation = impact.RequiredConfirmation }, _userId, true)));
        Assert.Equal("RECORD_CONFIRMATION_MISMATCH", await CodeOf(() => _sut.PurgeAsync(record.Id,
            new ConfirmDeletionRequest { PlanToken = impact.PlanToken, Confirmation = "A-999" }, _userId, true)));
        _documentStorage.Verify(storage => storage.Delete(It.IsAny<string>(), It.IsAny<BusinessDocumentArea>()), Times.Never);

        Assert.True(await _sut.PurgeAsync(record.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, _userId, true));

        Assert.False(await _db.AcceptanceRecords.AnyAsync(x => x.Id == record.Id));
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            It.IsAny<int>(), ProjectDocumentSourceModule.Acceptance, nameof(AcceptanceRecord),
            "documents", record.Id, "/files/business-documents/acceptance/one.pdf", _userId,
            It.IsAny<CancellationToken>()), Times.Once);
        _documentStorage.Verify(storage => storage.Delete(
            "/files/business-documents/acceptance/one.pdf", BusinessDocumentArea.Acceptance), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_rejects_a_dossier_without_a_project()
    {
        var project = await _db.DesignProjects.FindAsync(_projectId);
        project!.OperationalProjectId = null;
        await _db.SaveChangesAsync();
        var request = Req("Unlinked dossier");
        request.Documents = "[\"/files/business-documents/acceptance/legacy.pdf\"]";

        await Assert.ThrowsAsync<DesignProjectWithoutProjectException>(() => _sut.CreateAsync(request, _userId));

        Assert.Empty(_db.AcceptanceRecords);
        _projectDocuments.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ListAsync_flags_overdue_and_returns_status_counts()
    {
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);

        await _sut.CreateAsync(Req("Overdue", yesterday), _userId);
        var open = await _sut.CreateAsync(Req("Open", tomorrow), _userId);
        await _sut.TransitionAsync(open.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);

        var list = await _sut.ListAsync(
            new AcceptanceRecordListParams { DesignProjectId = _projectId }, _userId, true);
        Assert.Equal(2, list.Total);
        Assert.Equal(1, list.OverdueCount);
        Assert.Equal(1, list.StatusCounts["Draft"]);
        Assert.Equal(1, list.StatusCounts["Submitted"]);
        Assert.Contains(list.Items, i => i.Title == "Overdue" && i.IsOverdue);
    }

    [Fact]
    public async Task ListAsync_counts_every_view_under_the_active_filters()
    {
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        await _sut.CreateAsync(Req("Slab draft", yesterday), _userId);
        var sent = await _sut.CreateAsync(Req("Slab sent", tomorrow), _userId);
        await _sut.TransitionAsync(sent.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        await _sut.CreateAsync(Req("Column draft", yesterday), _userId);

        var list = await _sut.ListAsync(
            new AcceptanceRecordListParams { DesignProjectId = _projectId, Search = "Slab", Status = "Submitted" },
            _userId, true);

        Assert.Equal("Slab sent", Assert.Single(list.Items).Title);
        Assert.Equal(1, list.StatusCounts["Draft"]);
        Assert.Equal(1, list.StatusCounts["Submitted"]);
        Assert.Equal(1, list.OverdueCount);
    }

    [Fact]
    public async Task ListAsync_openOnly_filters_out_approved_and_cancelled()
    {
        var a1 = await _sut.CreateAsync(Req("Draft"), _userId);
        var a2 = await _sut.CreateAsync(Req("Done"), _userId);
        await _sut.TransitionAsync(a2.Id, new TransitionAcceptanceStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(a2.Id, new TransitionAcceptanceStatusRequest { Status = "Approved" }, _reviewerId);

        var list = await _sut.ListAsync(
            new AcceptanceRecordListParams { DesignProjectId = _projectId, OpenOnly = true }, _userId, true);
        Assert.Single(list.Items);
        Assert.Equal(a1.Id, list.Items[0].Id);
    }

    [Fact]
    public async Task ListAsync_search_matches_title_code_location()
    {
        await _sut.CreateAsync(new CreateAcceptanceRecordRequest
        {
            DesignProjectId = _projectId,
            Title = "Cột trục A",
            Location = "Tầng hầm",
            AcceptanceDate = new DateOnly(2026, 6, 15),
        }, _userId);
        await _sut.CreateAsync(Req("Different"), _userId);

        var byLoc = await _sut.ListAsync(
            new AcceptanceRecordListParams { DesignProjectId = _projectId, Search = "hầm" }, _userId, true);
        Assert.Single(byLoc.Items);

        var byCode = await _sut.ListAsync(
            new AcceptanceRecordListParams { DesignProjectId = _projectId, Search = "A-002" }, _userId, true);
        Assert.Single(byCode.Items);
    }

    [Fact]
    public async Task Scoped_reads_only_return_records_in_callers_project_scope()
    {
        var otherUser = new ApplicationUser
        {
            PhoneNumber = "0900000144",
            FullName = "Other Acceptance User",
            Email = "other.acc@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(otherUser);
        _db.SaveChanges();

        // Q-16: the Project team sees every record of its Project, and nothing of other Projects.
        var ownProject = _db.DesignProjects.Include(project => project.OperationalProject).Single(project => project.Id == _projectId);
        ownProject.OperationalProject!.ProjectManagerUserId = _userId;
        var otherOperational = new OperationalProject
        {
            Code = "OP-ACC-002",
            Name = "Other Project",
            CustomerId = ownProject.CustomerId,
            ProjectManagerUserId = otherUser.Id,
        };
        _db.OperationalProjects.Add(otherOperational);
        _db.SaveChanges();

        var own = await _sut.CreateAsync(Req("Own"), _userId);
        var teammate = await _sut.CreateAsync(Req("Teammate"), otherUser.Id);
        var otherRequest = Req("Other");
        otherRequest.DesignProjectId = null;
        otherRequest.OperationalProjectId = otherOperational.Id;
        var other = await _sut.CreateAsync(otherRequest, otherUser.Id);

        var scoped = await _sut.ListAsync(new AcceptanceRecordListParams(), _userId, false);

        Assert.Equal(new[] { own.Id, teammate.Id }, scoped.Items.Select(item => item.Id).Order());
        Assert.Equal("A-001", other.AcceptanceCode);
        Assert.Null(other.DesignProjectId);
        Assert.Null(await _sut.GetAsync(other.Id, _userId, false));
        Assert.NotNull(await _sut.GetAsync(other.Id, _userId, true));
    }

    [Fact]
    public async Task ListAsync_responsible_filter_matches_the_Project_PM_and_nobody_else()
    {
        // Owner decision 2026-12-08: the filter matches the creator, submitter, linked task owner and the Project PM.
        var dossier = _db.DesignProjects.Include(project => project.OperationalProject).Single(project => project.Id == _projectId);
        dossier.OperationalProject!.ProjectManagerUserId = _reviewerId;
        _db.SaveChanges();
        var record = await _sut.CreateAsync(Req("Managed by the PM"), _userId);

        var byPm = await _sut.ListAsync(new AcceptanceRecordListParams { ResponsibleUserId = _reviewerId }, _userId, true);
        var byStranger = await _sut.ListAsync(new AcceptanceRecordListParams { ResponsibleUserId = 9999 }, _userId, true);

        Assert.Equal(new[] { record.Id }, byPm.Items.Select(item => item.Id));
        Assert.Empty(byStranger.Items);
    }

    [Fact]
    public async Task ListAsync_filters_date_range_and_sorts_title()
    {
        await _sut.CreateAsync(Req("Zulu", new DateOnly(2026, 6, 10)), _userId);
        await _sut.CreateAsync(Req("Alpha", new DateOnly(2026, 6, 20)), _userId);
        await _sut.CreateAsync(Req("Outside", new DateOnly(2026, 7, 1)), _userId);

        var list = await _sut.ListAsync(new AcceptanceRecordListParams
        {
            DesignProjectId = _projectId,
            AcceptanceFrom = new DateOnly(2026, 6, 1),
            AcceptanceTo = new DateOnly(2026, 6, 30),
            SortBy = "title",
            SortDirection = "asc",
        }, _userId, true);

        Assert.Equal(new[] { "Alpha", "Zulu" }, list.Items.Select(item => item.Title));
    }

    [Fact]
    public async Task CreateAsync_rejects_missing_date_and_invalid_documents()
    {
        var missingDate = Req("Missing date");
        missingDate.AcceptanceDate = default;
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.CreateAsync(missingDate, _userId));

        var invalidDocuments = Req("Invalid documents");
        invalidDocuments.Documents = "not-json";
        await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.CreateAsync(invalidDocuments, _userId));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("ftp://example.com/document.pdf")]
    [InlineData("//example.com/document.pdf")]
    [InlineData("document.pdf")]
    public async Task CreateAsync_rejects_unsafe_document_urls(string documentUrl)
    {
        var request = Req("Unsafe document URL");
        request.Documents = JsonSerializer.Serialize(new[] { documentUrl });

        var exception = await Assert.ThrowsAsync<AcceptanceRecordOperationException>(
            () => _sut.CreateAsync(request, _userId));

        Assert.Contains("HTTP(S)", exception.Message);
    }

    [Theory]
    [InlineData("/files/acceptance/minutes.pdf")]
    [InlineData("http://example.com/minutes.pdf")]
    [InlineData("https://example.com/minutes.pdf")]
    public async Task CreateAsync_accepts_safe_document_urls(string documentUrl)
    {
        var request = Req("Safe document URL");
        request.Documents = JsonSerializer.Serialize(new[] { documentUrl });

        var created = await _sut.CreateAsync(request, _userId);

        Assert.Equal(request.Documents, created.Documents);
    }

    [Fact]
    public async Task UpdateAsync_preserves_documents_when_field_is_omitted()
    {
        var request = Req("With documents");
        request.Documents = "[\"/files/acceptance/minutes.pdf\"]";
        var created = await _sut.CreateAsync(request, _userId);

        var updated = await _sut.UpdateAsync(created.Id, new UpdateAcceptanceRecordRequest
        {
            Title = "Updated",
            AcceptanceDate = created.AcceptanceDate,
        }, _userId);

        Assert.Equal(request.Documents, updated!.Documents);
    }

    [Fact]
    public async Task UpdateAsync_clears_documents_when_empty_array_is_supplied()
    {
        var request = Req("With documents");
        request.Documents = "[\"/files/business-documents/acceptance/minutes.pdf\"]";
        var created = await _sut.CreateAsync(request, _userId);

        var updated = await _sut.UpdateAsync(created.Id, new UpdateAcceptanceRecordRequest
        {
            Title = "Documents cleared",
            AcceptanceDate = created.AcceptanceDate,
            Documents = "[]",
        }, _userId);

        Assert.Equal("[]", updated!.Documents);
        _documentStorage.Verify(storage => storage.Delete(
            "/files/business-documents/acceptance/minutes.pdf",
            BusinessDocumentArea.Acceptance), Times.Once);
    }

    public void Dispose() => _db.Dispose();
}
