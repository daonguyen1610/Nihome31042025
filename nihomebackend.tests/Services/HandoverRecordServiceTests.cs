using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class HandoverRecordServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<IBusinessDocumentStorageService> _documentStorage = new();
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly HandoverRecordService _sut;
    private readonly int _userId;
    private readonly int _projectId;
    private readonly int _operationalProjectId;

    public HandoverRecordServiceTests()
    {
        _db = DbContextFactory.Create();
        SeedCategories();
        var categoryService = new AsBuiltDocumentCategoryService(
            _db,
            NullLogger<AsBuiltDocumentCategoryService>.Instance);
        _sut = new HandoverRecordService(
            _db,
            NullLogger<HandoverRecordService>.Instance,
            categoryService,
            _access.Object,
            _documentStorage.Object,
            _projectDocuments.Object);
        // Every test person can see the Project unless a test says otherwise.
        _access.Setup(access => access.GetConstructionAssigneeIdsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>(),
                ConstructionProjectKey.HandoverViewAll))
            .ReturnsAsync(() => _db.Users.Select(user => user.Id).ToHashSet());
        var user = new ApplicationUser
        {
            PhoneNumber = "0900000144",
            FullName = "Handover Tester",
            Email = "handover.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        var customer = new Customer { Name = "Handover Co", Type = CustomerType.Company };
        _db.AddRange(user, customer);
        _db.SaveChanges();
        var project = new DesignProject
        {
            ProjectCode = "DP-2026-HO-A",
            Name = "Handover fixture",
            CustomerId = customer.Id,
            ProjectManagerUserId = user.Id,
            CurrentStage = DesignProjectStage.Completed,
        };
        // Q-16: the Project's PM leads the handover; the dossier keeps its own PM.
        var operationalProject = new OperationalProject
        {
            Code = "OP-HO-001",
            Name = "Handover operational project",
            CustomerId = customer.Id,
            ProjectManagerUserId = user.Id,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();
        project.OperationalProjectId = operationalProject.Id;
        _db.DesignProjects.Add(project);
        _db.SaveChanges();
        _userId = user.Id;
        _projectId = project.Id;
        _operationalProjectId = operationalProject.Id;
    }

    private CreateHandoverRecordRequest Request(bool complete = false) => new()
    {
        DesignProjectId = _projectId,
        Title = "Bàn giao toàn bộ dự án",
        PlannedHandoverDate = new DateOnly(2026, 8, 20),
        ResponsibleUserId = _userId,
        CommissioningCompleted = complete,
        CommissioningNotes = complete ? "Chạy thử liên động đạt" : null,
        ChecklistItems = [new() { Name = "Kiểm tra vận hành", IsCompleted = complete }],
        Documents = ["/files/handover/minutes.pdf"],
        Signatories = complete ? ["Chủ đầu tư"] : [],
    };

    [Fact]
    public async Task CreateAsync_allocates_code_and_initial_history()
    {
        var created = await _sut.CreateAsync(Request(), _userId, false);

        Assert.Equal("HO-0001", created.HandoverCode);
        Assert.Equal("Draft", created.Status);
        var history = Assert.Single(created.StatusHistory);
        Assert.Null(history.FromStatus);
        Assert.Equal("Draft", history.ToStatus);
        Assert.False(created.Readiness.IsReady);
    }

    [Fact]
    public async Task Create_and_update_stage_document_diff_idempotently()
    {
        var request = Request();
        request.Documents = ["/files/business-documents/handover/old.pdf"];
        var created = await _sut.CreateAsync(request, _userId, false);
        var update = new UpdateHandoverRecordRequest
        {
            Title = created.Title,
            PlannedHandoverDate = created.PlannedHandoverDate,
            ResponsibleUserId = created.ResponsibleUserId,
            Documents = ["/files/business-documents/handover/new.pdf"],
        };

        await _sut.UpdateAsync(created.Id, update, _userId, false);
        await _sut.UpdateAsync(created.Id, update, _userId, false);

        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            It.IsAny<int>(), ProjectDocumentSourceModule.Handover, nameof(HandoverRecord), "documents",
            created.Id, "/files/business-documents/handover/old.pdf", _userId,
            It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            It.IsAny<int>(), ProjectDocumentCategory.Handover,
            ProjectDocumentSourceModule.Handover, nameof(HandoverRecord), "documents", created.Id,
            "/files/business-documents/handover/new.pdf", "new.pdf", It.IsAny<int?>(),
            It.IsAny<int?>(), _userId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_staging_failure_rolls_back_record_and_history()
    {
        _projectDocuments.Setup(staging => staging.StageExistingManagedFileAsync(
                It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(), It.IsAny<ProjectDocumentSourceModule>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("staging failed"));
        var request = Request();
        request.Documents = ["/files/business-documents/handover/rollback.pdf"];

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.CreateAsync(request, _userId, false));

        Assert.Empty(await _db.HandoverRecords.ToListAsync());
        Assert.Empty(await _db.HandoverStatusHistory.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_rejects_a_second_handover_for_the_project_from_another_dossier()
    {
        await _sut.CreateAsync(Request(), _userId, false);
        var first = await _db.DesignProjects.SingleAsync(item => item.Id == _projectId);
        var sibling = new DesignProject
        {
            ProjectCode = "DP-2026-HO-S",
            Name = "Second dossier of the same Project",
            CustomerId = first.CustomerId,
            ProjectManagerUserId = _userId,
            OperationalProjectId = first.OperationalProjectId,
            CurrentStage = DesignProjectStage.Completed,
        };
        _db.DesignProjects.Add(sibling);
        await _db.SaveChangesAsync();
        var request = Request();
        request.DesignProjectId = sibling.Id;

        await Assert.ThrowsAsync<HandoverRecordOperationException>(() => _sut.CreateAsync(request, _userId, false));
    }

    [Fact]
    public async Task CreateAsync_rejects_a_dossier_without_a_project()
    {
        (await _db.DesignProjects.FindAsync(_projectId))!.OperationalProjectId = null;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<DesignProjectWithoutProjectException>(() => _sut.CreateAsync(Request(), _userId, false));
    }

    [Fact]
    public async Task CreateAsync_rejects_duplicate_project_and_unrelated_scope()
    {
        await _sut.CreateAsync(Request(), _userId, false);
        await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.CreateAsync(Request(), _userId, false));

        var outsider = AddUser("0900000145", "outsider@example.com");
        var exception = await Assert.ThrowsAsync<ConstructionProjectKeyException>(
            () => _sut.CreateAsync(Request(), outsider.Id, false));
        Assert.Equal(ConstructionProjectKey.NotOnTeamCode, exception.Code);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,test")]
    [InlineData("ftp://example.com/file.pdf")]
    [InlineData("//example.com/file.pdf")]
    [InlineData("relative.pdf")]
    public async Task CreateAsync_rejects_unsafe_document_urls(string url)
    {
        var request = Request();
        request.Documents = [url];
        await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.CreateAsync(request, _userId, false));
    }

    [Fact]
    public async Task CreateAsync_normalizes_null_collections()
    {
        var request = Request();
        request.ChecklistItems = null!;
        request.Documents = null!;
        request.Signatories = null!;

        var created = await _sut.CreateAsync(request, _userId, false);

        Assert.Empty(created.ChecklistItems);
        Assert.Empty(created.Documents);
        Assert.Empty(created.Signatories);
    }

    [Fact]
    public async Task TransitionAsync_rejects_oversized_note()
    {
        var created = await _sut.CreateAsync(Request(), _userId, false);

        await Assert.ThrowsAsync<HandoverRecordOperationException>(() => _sut.TransitionAsync(
            created.Id,
            new TransitionHandoverStatusRequest { Status = "Cancelled", Note = new string('x', 2001) },
            _userId,
            false));
    }

    [Fact]
    public async Task Team_member_who_is_not_the_project_pm_cannot_change_the_responsible_person()
    {
        var responsible = AddUser("0900000147", "responsible.handover@example.com");
        var replacement = AddUser("0900000148", "replacement.handover@example.com");
        AddTeamMember(responsible.Id);
        AddTeamMember(replacement.Id);
        var request = Request();
        request.ResponsibleUserId = responsible.Id;
        var created = await _sut.CreateAsync(request, _userId, false);

        var update = new UpdateHandoverRecordRequest
        {
            Title = created.Title,
            PlannedHandoverDate = created.PlannedHandoverDate,
            ResponsibleUserId = replacement.Id,
        };
        var exception = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.UpdateAsync(created.Id, update, responsible.Id, false));

        Assert.Equal(HandoverRecordService.ResponsibleChangeForbiddenCode, exception.Code);
        var changed = await _sut.UpdateAsync(created.Id, update, _userId, false);
        Assert.Equal(replacement.Id, changed!.ResponsibleUserId);

        // A view-all holder may change it although they are not the Project PM (owner decision 2026-12-08).
        update.ResponsibleUserId = responsible.Id;
        var reassigned = await _sut.UpdateAsync(created.Id, update, replacement.Id, false, canChangeResponsible: true);
        Assert.Equal(responsible.Id, reassigned!.ResponsibleUserId);
    }

    [Fact]
    public async Task Project_pm_cannot_give_the_handover_to_someone_outside_the_project()
    {
        var created = await _sut.CreateAsync(Request(), _userId, false);
        var outsider = AddUser("0900000151", "outside.handover@example.com");
        _access.Setup(access => access.GetConstructionAssigneeIdsAsync(_operationalProjectId, It.IsAny<CancellationToken>(),
                ConstructionProjectKey.HandoverViewAll))
            .ReturnsAsync(new HashSet<int> { _userId });

        var exception = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.UpdateAsync(created.Id,
            new UpdateHandoverRecordRequest
            {
                Title = created.Title,
                PlannedHandoverDate = created.PlannedHandoverDate,
                ResponsibleUserId = outsider.Id,
            }, _userId, false));

        Assert.Equal(ConstructionProjectKey.AssigneeOutsideProjectCode, exception.Code);
    }

    [Fact]
    public async Task CreateAsync_without_a_dossier_belongs_to_the_project_and_waits_for_every_dossier()
    {
        var sibling = new DesignProject
        {
            ProjectCode = "DP-2026-HO-T",
            Name = "Second dossier",
            CustomerId = _db.OperationalProjects.Single(item => item.Id == _operationalProjectId).CustomerId,
            OperationalProjectId = _operationalProjectId,
            CurrentStage = DesignProjectStage.Completed,
        };
        _db.DesignProjects.Add(sibling);
        _db.SaveChanges();
        var request = Request(complete: true);
        request.DesignProjectId = null;
        request.OperationalProjectId = _operationalProjectId;
        var created = await _sut.CreateAsync(request, _userId, false);
        Assert.Null(created.DesignProjectId);
        Assert.Equal(_operationalProjectId, created.OperationalProjectId);

        // Acceptance from one dossier, as-built from the other and none at all still count for the one handover.
        SeedApprovedAcceptance(sibling.Id);
        SeedAsBuilt(AsBuiltStatus.Approved, designProjectId: null);
        _db.PunchItems.Add(new PunchItem
        {
            DesignProjectId = sibling.Id,
            OperationalProjectId = _operationalProjectId,
            PunchCode = "P-HO-002",
            Title = "Open on the second dossier",
            Status = PunchStatus.Open,
        });
        _db.SaveChanges();

        var blocked = await _sut.GetAsync(created.Id, _userId, false);
        Assert.Equal(1, blocked!.Readiness.ApprovedAcceptanceRecords);
        Assert.Equal(blocked.Readiness.RequiredAsBuiltCategories, blocked.Readiness.ApprovedRequiredAsBuiltCategories);
        Assert.Equal(1, blocked.Readiness.UnresolvedPunchItems);
        Assert.False(blocked.Readiness.IsReady);
    }

    [Fact]
    public async Task Ready_transition_requires_all_upstream_conditions()
    {
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        var transition = new TransitionHandoverStatusRequest { Status = "ReadyForHandover" };

        var missingAcceptance = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.TransitionAsync(created.Id, transition, _userId, false));
        Assert.Contains("nghiệm thu", missingAcceptance.Message);

        SeedApprovedAcceptance();
        var missingAsBuilt = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.TransitionAsync(created.Id, transition, _userId, false));
        Assert.Contains("hoàn công", missingAsBuilt.Message);

        SeedApprovedAsBuilt();
        var punch = new PunchItem
        {
            DesignProjectId = _projectId,
            OperationalProjectId = _db.DesignProjects.Find(_projectId)!.OperationalProjectId!.Value,
            PunchCode = "P-HO-001",
            Title = "Outstanding defect",
            Status = PunchStatus.Open,
        };
        _db.PunchItems.Add(punch);
        _db.SaveChanges();
        var unresolved = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.TransitionAsync(created.Id, transition, _userId, false));
        Assert.Contains("tồn đọng", unresolved.Message);

        punch.Status = PunchStatus.Verified;
        _db.SaveChanges();
        var ready = await _sut.TransitionAsync(created.Id, transition, _userId, false);
        Assert.Equal("ReadyForHandover", ready!.Status);
        Assert.True(ready.Readiness.IsReady);
    }

    [Fact]
    public async Task Only_an_approved_required_template_without_an_accepted_dossier_holds_handover()
    {
        SeedReadyUpstream();
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        var transition = new TransitionHandoverStatusRequest { Status = "ReadyForHandover" };
        var template = new QaQcTemplate
        {
            Code = "BB07-HO",
            NameVi = "Mẫu",
            Name = "Template",
            NameZh = "模板",
            NameJa = "テンプレート",
            IsPublished = true,
        };
        var row = new ProjectRequiredQaQcTemplate
        {
            OperationalProjectId = _operationalProjectId,
            QaQcTemplate = template,
            TemplateCode = template.Code,
        };
        _db.ProjectRequiredQaQcTemplates.Add(row);
        _db.SaveChanges();

        // A choice nobody approved yet, and no list at all, only warn.
        var unapproved = await _sut.GetProjectReadinessAsync(_operationalProjectId);
        Assert.False(unapproved.HasRequiredTemplateList);
        Assert.True(unapproved.IsReady);

        row.ApprovedAt = DateTime.UtcNow;
        _db.SaveChanges();
        var blocked = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.TransitionAsync(created.Id, transition, _userId, false));
        Assert.Equal(HandoverRecordService.RequiredTemplatesMissingCode, blocked.Code);

        // An approved not-applicable reason lifts the block; a dossier accepted internally does too.
        row.NotApplicableApprovedAt = DateTime.UtcNow;
        _db.SaveChanges();
        Assert.True((await _sut.GetProjectReadinessAsync(_operationalProjectId)).IsReady);
        row.NotApplicableApprovedAt = null;
        var dossier = new QaQcDossier
        {
            OperationalProjectId = _operationalProjectId,
            Code = "QA-HO-001",
            QaQcTemplate = template,
            Status = QaQcDossierStatus.PendingCm,
        };
        _db.QaQcDossiers.Add(dossier);
        _db.SaveChanges();
        Assert.False((await _sut.GetProjectReadinessAsync(_operationalProjectId)).IsReady);
        dossier.Status = QaQcDossierStatus.InternallyAccepted;
        _db.SaveChanges();
        var ready = await _sut.TransitionAsync(created.Id, transition, _userId, false);
        Assert.Equal("ReadyForHandover", ready!.Status);
    }

    [Fact]
    public async Task Ready_transition_counts_archived_required_asbuilt_documents()
    {
        SeedApprovedAcceptance();
        SeedAsBuilt(AsBuiltStatus.Archived);
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);

        var ready = await _sut.TransitionAsync(
            created.Id,
            new TransitionHandoverStatusRequest { Status = "ReadyForHandover" },
            _userId,
            false);

        Assert.Equal("ReadyForHandover", ready!.Status);
        Assert.True(ready.Readiness.IsReady);
    }

    [Fact]
    public async Task Ready_transition_ignores_archived_acceptance_and_asbuilt_records()
    {
        SeedReadyUpstream();
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        var ready = new TransitionHandoverStatusRequest { Status = "ReadyForHandover" };
        var acceptance = await _db.AcceptanceRecords.SingleAsync();
        acceptance.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.TransitionAsync(created.Id, ready, _userId, false));
        Assert.Contains("nghiệm thu", error.Message);

        acceptance.ArchivedAt = null;
        foreach (var document in _db.AsBuiltDocuments) document.RemovedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        error = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.TransitionAsync(created.Id, ready, _userId, false));
        Assert.Contains("hoàn công", error.Message);
    }

    [Fact]
    public async Task Restore_returns_an_archived_handover_to_its_status()
    {
        var created = await _sut.CreateAsync(Request(), _userId, false);
        Assert.True(await _sut.ArchiveAsync(created.Id, "Lập nhầm", _userId, false));

        var restored = await _sut.RestoreAsync(created.Id, _userId, false);

        Assert.Equal("Draft", restored!.Status);
        Assert.Null(restored.ArchivedAt);
    }

    [Fact]
    public async Task Ready_transition_rejects_missing_required_category_configuration()
    {
        _db.AsBuiltDocumentCategories.RemoveRange(_db.AsBuiltDocumentCategories);
        await _db.SaveChangesAsync();
        SeedApprovedAcceptance();
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);

        Assert.False(created.Readiness.IsReady);
        var error = await Assert.ThrowsAsync<HandoverRecordOperationException>(() =>
            _sut.TransitionAsync(created.Id,
                new TransitionHandoverStatusRequest { Status = "ReadyForHandover" }, _userId, false));

        Assert.Contains("danh mục", error.Message);
        Assert.Equal(HandoverStatus.Draft, _db.HandoverRecords.Single(item => item.Id == created.Id).Status);
    }

    [Fact]
    public async Task Complete_uses_dedicated_action_and_requires_signatory()
    {
        SeedReadyUpstream();
        var request = Request(complete: true);
        request.Signatories = [];
        var created = await _sut.CreateAsync(request, _userId, false);
        await _sut.TransitionAsync(created.Id,
            new TransitionHandoverStatusRequest { Status = "ReadyForHandover" }, _userId, false);

        var endpointException = await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.TransitionAsync(created.Id,
                new TransitionHandoverStatusRequest { Status = "HandedOver" }, _userId, false));
        Assert.Contains("/complete", endpointException.Message);
        var historyCountBefore = await _db.Set<HandoverStatusHistory>()
            .CountAsync(history => history.HandoverRecordId == created.Id);
        await Assert.ThrowsAsync<HandoverRecordOperationException>(
            () => _sut.CompleteAsync(created.Id, new TransitionHandoverStatusRequest(), _userId, false));

        _db.ChangeTracker.Clear();
        var unchanged = await _db.HandoverRecords.AsNoTracking()
            .SingleAsync(record => record.Id == created.Id);
        Assert.Equal(HandoverStatus.ReadyForHandover, unchanged.Status);
        Assert.Null(unchanged.ActualHandoverDate);
        Assert.Null(unchanged.HandedOverAt);
        Assert.Null(unchanged.HandedOverByUserId);
        Assert.Equal(0, unchanged.ReopenCount);
        Assert.Equal("[]", unchanged.Signatories);
        Assert.Equal(historyCountBefore, await _db.Set<HandoverStatusHistory>()
            .CountAsync(history => history.HandoverRecordId == created.Id));
    }

    [Fact]
    public async Task A_dossier_the_client_returned_needs_a_reason_is_editable_and_is_checked_again()
    {
        SeedReadyUpstream();
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        Task<HandoverRecordResponse?> Move(string status, string? note = null) => _sut.TransitionAsync(
            created.Id, new TransitionHandoverStatusRequest { Status = status, Note = note }, _userId, false);
        await Move("ReadyForHandover");

        var noReason = await Assert.ThrowsAsync<HandoverRecordOperationException>(() => Move("ReturnedByClient", " a "));
        Assert.Equal(HandoverRecordService.ReturnReasonRequiredCode, noReason.Code);
        var returned = await Move("ReturnedByClient", "Thiếu biên bản khu B");
        Assert.Equal("ReturnedByClient", returned!.Status);

        var edit = Request(complete: true);
        var update = new UpdateHandoverRecordRequest
        {
            Title = edit.Title,
            PlannedHandoverDate = edit.PlannedHandoverDate,
            ResponsibleUserId = edit.ResponsibleUserId,
            CommissioningCompleted = true,
            CommissioningNotes = "ok",
            ChecklistItems = edit.ChecklistItems,
            Signatories = edit.Signatories,
        };
        Assert.NotNull(await _sut.UpdateAsync(created.Id, update, _userId, false));
        var noNote = await Assert.ThrowsAsync<HandoverRecordOperationException>(() => Move("ReadyForHandover"));
        Assert.Equal(HandoverRecordService.TrialRunNoteRequiredCode, noNote.Code);

        update.CommissioningNotes = "Không áp dụng";
        await _sut.UpdateAsync(created.Id, update, _userId, false);
        Assert.Equal("ReadyForHandover", (await Move("ReadyForHandover"))!.Status);
    }

    [Theory]
    [InlineData(HandoverStatus.Draft)]
    [InlineData(HandoverStatus.HandedOver)]
    [InlineData(HandoverStatus.Reopened)]
    public async Task Only_a_dossier_waiting_for_the_client_can_be_returned(HandoverStatus from)
    {
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        (await _db.HandoverRecords.SingleAsync(record => record.Id == created.Id)).Status = from;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<HandoverRecordOperationException>(() => _sut.TransitionAsync(created.Id,
            new TransitionHandoverStatusRequest { Status = "ReturnedByClient", Note = "Thiếu biên bản" }, _userId, false));
    }

    [Theory]
    [InlineData(HandoverStatus.Draft, 1, ProjectClosureGateStatus.Pending, false)]
    [InlineData(HandoverStatus.Cancelled, 1, ProjectClosureGateStatus.Approved, false)]
    [InlineData(HandoverStatus.Cancelled, 1, ProjectClosureGateStatus.Rejected, true)]
    [InlineData(HandoverStatus.Cancelled, 0, ProjectClosureGateStatus.Approved, true)]
    public async Task A_once_handed_over_record_is_not_archived_while_a_gate_holds_it(
        HandoverStatus status, int reopenCount, ProjectClosureGateStatus gate, bool allowed)
    {
        var created = await _sut.CreateAsync(Request(), _userId, false);
        var entity = await _db.HandoverRecords.SingleAsync(record => record.Id == created.Id);
        entity.Status = status;
        entity.ReopenCount = reopenCount;
        _db.ProjectClosureGates.Add(new ProjectClosureGate
        {
            OperationalProjectId = _operationalProjectId,
            Gate = ProjectClosureGateKind.HandoverSettlement,
            Status = gate,
        });
        await _db.SaveChangesAsync();
        Task<bool> Archive() => _sut.ArchiveAsync(created.Id, "Lập nhầm", _userId, false);

        if (allowed)
            Assert.True(await Archive());
        else
            Assert.Equal(RecordArchiving.GateEvidenceCode, (await Assert.ThrowsAsync<RecordArchiveException>(Archive)).Code);
    }

    [Fact]
    public async Task A_returned_dossier_can_be_cancelled_but_not_archived()
    {
        SeedReadyUpstream();
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        Task<HandoverRecordResponse?> Move(string status, string? note = null) => _sut.TransitionAsync(
            created.Id, new TransitionHandoverStatusRequest { Status = status, Note = note }, _userId, false);
        await Move("ReadyForHandover");
        await Move("ReturnedByClient", "Thiếu biên bản khu B");

        var locked = await Assert.ThrowsAsync<HandoverRecordOperationException>(() =>
            _sut.ArchiveAsync(created.Id, "Lập nhầm", _userId, false));
        Assert.Equal(ConstructionProjectKey.RecordLockedCode, locked.Code);

        Assert.Equal("Cancelled", (await Move("Cancelled"))!.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" a ")]
    public async Task A_record_without_a_trial_run_note_is_not_ready_until_it_was_handed_over(string? note)
    {
        SeedReadyUpstream();
        var request = Request(complete: true);
        request.CommissioningNotes = note;
        var created = await _sut.CreateAsync(request, _userId, false);

        Assert.False(created.Readiness.IsReady);
        var ready = await _sut.ListAsync(new HandoverRecordListParams { ReadyOnly = true }, _userId, true);
        Assert.Empty(ready.Items);
        Assert.Equal(0, (await _sut.ListAsync(new HandoverRecordListParams(), _userId, true)).ReadyCount);
        Assert.Empty(await _sut.ExportAsync(new HandoverRecordListParams { ReadyOnly = true }, _userId, true));

        (await _db.HandoverRecords.SingleAsync(record => record.Id == created.Id)).Status = HandoverStatus.HandedOver;
        await _db.SaveChangesAsync();
        Assert.True((await _sut.GetAsync(created.Id, _userId, true))!.Readiness.IsReady);
    }

    [Fact]
    public async Task Completion_files_one_handover_copy_that_survives_reopening_until_purge()
    {
        SeedReadyUpstream();
        _db.PunchItems.Add(new PunchItem
        {
            OperationalProjectId = _db.OperationalProjects.Single().Id,
            PunchCode = "PUNCH-BB12",
            Title = "Scratched door",
            Status = PunchStatus.Verified,
        });
        await _db.SaveChangesAsync();
        var pdfs = new LockedPdfFixture(_db);
        var categories = new AsBuiltDocumentCategoryService(_db, NullLogger<AsBuiltDocumentCategoryService>.Instance);
        var service = new HandoverRecordService(_db, NullLogger<HandoverRecordService>.Instance,
            categories, _access.Object, _documentStorage.Object, _projectDocuments.Object, lockedPdfs: pdfs.Service);
        var record = await service.CreateAsync(Request(complete: true), _userId, false);
        await service.TransitionAsync(record.Id,
            new TransitionHandoverStatusRequest { Status = "ReadyForHandover" }, _userId, false);
        Assert.Empty(pdfs.Files);

        await service.CompleteAsync(record.Id, new TransitionHandoverStatusRequest { Note = "Signed" }, _userId, false);
        var copy = pdfs.AssertCopy<HandoverRecord>(record.Id, $"OP-HO-001_BB-12_{record.HandoverCode}_v1.pdf",
            ProjectDocumentCategory.Handover);
        using (var pdf = UglyToad.PdfPig.PdfDocument.Open(Assert.Single(pdfs.Files)))
        {
            var text = string.Concat(pdf.GetPages().Select(page => page.Text));
            Assert.Contains("PUNCH-BB12", text);
        }

        await service.TransitionAsync(record.Id,
            new TransitionHandoverStatusRequest { Status = "Reopened", Note = "Duplicate" }, _userId, false);
        await service.TransitionAsync(record.Id,
            new TransitionHandoverStatusRequest { Status = "Cancelled", Note = "Duplicate" }, _userId, false);
        await service.ArchiveAsync(record.Id, "Duplicate", _userId, false);
        var impact = (await service.GetDeletionImpactAsync(record.Id, _userId, false))!;
        LockedPdfFixture.AssertPreview(impact, copy);
        await service.PurgeAsync(record.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, _userId, false);
        pdfs.AssertPurged(copy);
    }

    [Fact]
    public async Task Complete_writes_the_handover_date_of_the_display_time_zone()
    {
        // One of these two zones is always on another calendar date than UTC (issue #841).
        var zoneId = DateTime.UtcNow.Hour >= 10 ? "Etc/GMT-14" : "Etc/GMT+12";
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = zoneId });
        SeedReadyUpstream();
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        await _sut.TransitionAsync(created.Id,
            new TransitionHandoverStatusRequest { Status = "ReadyForHandover" }, _userId, false);

        await _sut.CompleteAsync(created.Id, new TransitionHandoverStatusRequest(), _userId, false);

        Assert.Equal(DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone(zoneId))),
            (await _db.HandoverRecords.AsNoTracking().SingleAsync(record => record.Id == created.Id)).ActualHandoverDate);
    }

    [Fact]
    public async Task Complete_then_reopen_clears_completion_and_increments_counter()
    {
        SeedReadyUpstream();
        var created = await _sut.CreateAsync(Request(complete: true), _userId, false);
        await _sut.TransitionAsync(created.Id,
            new TransitionHandoverStatusRequest { Status = "ReadyForHandover" }, _userId, false);
        var completed = await _sut.CompleteAsync(created.Id,
            new TransitionHandoverStatusRequest { Note = "Signed" }, _userId, false);

        Assert.Equal("HandedOver", completed!.Status);
        Assert.NotNull(completed.ActualHandoverDate);
        Assert.NotNull(completed.HandedOverAt);

        var reopened = await _sut.TransitionAsync(created.Id,
            new TransitionHandoverStatusRequest { Status = "Reopened", Note = "Warranty issue" }, _userId, false);
        Assert.Equal("Reopened", reopened!.Status);
        Assert.Equal(1, reopened.ReopenCount);
        Assert.Null(reopened.ActualHandoverDate);
        Assert.Null(reopened.HandedOverAt);
    }

    [Fact]
    public async Task Archive_locks_a_record_past_draft_frees_the_project_slot_and_purge_removes_history()
    {
        var request = Request();
        request.Documents = ["/files/business-documents/handover/handover.pdf"];
        var created = await _sut.CreateAsync(request, _userId, false);
        var outsider = AddUser("0900000149", "delete.outsider@example.com");
        Assert.False(await _sut.ArchiveAsync(created.Id, "Lập nhầm", outsider.Id, false));

        var entity = await _db.HandoverRecords.SingleAsync(record => record.Id == created.Id);
        entity.Status = HandoverStatus.HandedOver;
        await _db.SaveChangesAsync();
        var locked = await Assert.ThrowsAsync<HandoverRecordOperationException>(() =>
            _sut.ArchiveAsync(created.Id, "Lập nhầm", _userId, false));
        Assert.Equal(ConstructionProjectKey.RecordLockedCode, locked.Code);

        entity.Status = HandoverStatus.Draft;
        await _db.SaveChangesAsync();
        Assert.True(await _sut.ArchiveAsync(created.Id, "Lập nhầm", _userId, false));

        // The Project may hold a new handover; the old one can then not come back.
        var second = await _sut.CreateAsync(Request(), _userId, false);
        Assert.NotEqual(created.HandoverCode, second.HandoverCode);
        var taken = await Assert.ThrowsAsync<RecordArchiveException>(() =>
            _sut.RestoreAsync(created.Id, _userId, false));
        Assert.Equal("RECORD_HANDOVER_EXISTS", taken.Code);
        Assert.True(await _sut.ArchiveAsync(second.Id, "Lập trùng", _userId, false));

        // Two archived records of one Project list together.
        var archived = await _sut.ListAsync(new HandoverRecordListParams { Archived = true }, _userId, false);
        Assert.Equal(2, archived.Items.Count);
        Assert.Empty((await _sut.ListAsync(new HandoverRecordListParams(), _userId, false)).Items);

        var impact = (await _sut.GetDeletionImpactAsync(created.Id, _userId, false))!;
        Assert.True(await _sut.PurgeAsync(created.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, _userId, false));

        Assert.False(await _db.HandoverRecords.AnyAsync(record => record.Id == created.Id));
        Assert.False(await _db.HandoverStatusHistory.AnyAsync(history => history.HandoverRecordId == created.Id));
        Assert.True(await _db.DesignProjects.AnyAsync(project => project.Id == _projectId));
        _documentStorage.Verify(storage => storage.Delete(
            request.Documents[0], BusinessDocumentArea.Handover), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            It.IsAny<int>(), ProjectDocumentSourceModule.Handover, nameof(HandoverRecord), "documents",
            created.Id, request.Documents[0], _userId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListAsync_readyOnly_and_scope_use_canonical_readiness()
    {
        SeedReadyUpstream();
        var own = await _sut.CreateAsync(Request(complete: true), _userId, false);
        var scoped = await _sut.ListAsync(new HandoverRecordListParams { ReadyOnly = true }, _userId, false);

        Assert.Single(scoped.Items);
        Assert.Equal(own.Id, scoped.Items[0].Id);
        Assert.Equal(1, scoped.ReadyCount);

        var outsider = AddUser("0900000146", "other.handover@example.com");
        var hidden = await _sut.ListAsync(new HandoverRecordListParams(), outsider.Id, false);
        Assert.Empty(hidden.Items);
        Assert.NotNull(await _sut.GetAsync(own.Id, outsider.Id, true));
    }

    [Fact]
    public async Task ListAsync_summary_counts_match_the_active_filters()
    {
        SeedReadyUpstream();
        var matching = await _sut.CreateAsync(Request(complete: true), _userId, false);
        var otherUser = AddUser("0900000150", "summary.other@example.com");
        var otherCustomer = new Customer { Name = "Summary Other", Type = CustomerType.Company };
        _db.Customers.Add(otherCustomer);
        await _db.SaveChangesAsync();
        var otherOperational = new OperationalProject
        {
            Code = "OP-HO-002",
            Name = "Unrelated Project",
            CustomerId = otherCustomer.Id,
            ProjectManagerUserId = otherUser.Id,
        };
        _db.OperationalProjects.Add(otherOperational);
        await _db.SaveChangesAsync();
        var otherProject = new DesignProject
        {
            ProjectCode = "DP-2026-HO-B",
            Name = "Unrelated handover",
            CustomerId = otherCustomer.Id,
            ProjectManagerUserId = otherUser.Id,
            OperationalProjectId = otherOperational.Id,
            CurrentStage = DesignProjectStage.Completed,
        };
        _db.DesignProjects.Add(otherProject);
        await _db.SaveChangesAsync();
        _db.HandoverRecords.Add(new HandoverRecord
        {
            DesignProjectId = otherProject.Id,
            OperationalProjectId = otherOperational.Id,
            HandoverCode = "HO-9999",
            Title = "Unrelated record",
            PlannedHandoverDate = new DateOnly(2026, 9, 1),
            ResponsibleUserId = otherUser.Id,
            Status = HandoverStatus.HandedOver,
        });
        await _db.SaveChangesAsync();

        var statusView = await _sut.ListAsync(
            new HandoverRecordListParams { Status = nameof(HandoverStatus.HandedOver) }, _userId, true);
        Assert.Equal("HO-9999", Assert.Single(statusView.Items).HandoverCode);
        Assert.Equal(1, statusView.Total);
        Assert.Equal(1, statusView.ReadyCount);
        Assert.Equal(1, statusView.StatusCounts[nameof(HandoverStatus.Draft)]);
        Assert.Equal(1, statusView.StatusCounts[nameof(HandoverStatus.HandedOver)]);

        var readyView = await _sut.ListAsync(new HandoverRecordListParams { ReadyOnly = true }, _userId, true);
        Assert.Equal(matching.Id, Assert.Single(readyView.Items).Id);
        Assert.Equal(1, readyView.Total);
        Assert.Equal(1, readyView.ReadyCount);
        Assert.Equal(1, readyView.StatusCounts[nameof(HandoverStatus.HandedOver)]);

        var filtered = await _sut.ListAsync(
            new HandoverRecordListParams
            {
                Search = matching.HandoverCode,
                Status = nameof(HandoverStatus.HandedOver),
            }, _userId, true);
        Assert.Empty(filtered.Items);
        Assert.Equal(0, filtered.Total);
        Assert.Equal(1, filtered.ReadyCount);
        Assert.Equal(1, filtered.StatusCounts[nameof(HandoverStatus.Draft)]);
        Assert.DoesNotContain(nameof(HandoverStatus.HandedOver), filtered.StatusCounts.Keys);
    }

    private ApplicationUser AddUser(string phone, string email)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = "Other User",
            Email = email,
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    private void SeedReadyUpstream()
    {
        SeedApprovedAcceptance();
        SeedApprovedAsBuilt();
    }

    private void AddTeamMember(int userId)
    {
        _db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = _operationalProjectId,
            UserId = userId,
            Position = "Kỹ sư hiện trường",
            StartedAt = DateTime.UtcNow,
        });
        _db.SaveChanges();
    }

    private void SeedApprovedAcceptance(int? designProjectId = -1)
    {
        _db.AcceptanceRecords.Add(new AcceptanceRecord
        {
            DesignProjectId = designProjectId == -1 ? _projectId : designProjectId,
            OperationalProjectId = _operationalProjectId,
            AcceptanceCode = "A-HO-001",
            Title = "Approved partial acceptance",
            AcceptanceDate = new DateOnly(2026, 8, 1),
            Status = AcceptanceStatus.Approved,
        });
        _db.SaveChanges();
    }

    private void SeedApprovedAsBuilt()
        => SeedAsBuilt(AsBuiltStatus.Approved);

    private void SeedAsBuilt(AsBuiltStatus status, int? designProjectId = -1)
    {
        var categories = _db.AsBuiltDocumentCategories.Where(category => category.IsRequired).ToList();
        var documents = categories.Select((category, index) => new AsBuiltDocument
        {
            DesignProjectId = designProjectId == -1 ? _projectId : designProjectId,
            OperationalProjectId = _operationalProjectId,
            DocumentCode = $"AB-HO-{index + 1:000}",
            Title = category.Name,
            CategoryId = category.Id,
            Status = status,
        });
        _db.AsBuiltDocuments.AddRange(documents);
        _db.SaveChanges();
    }

    private void SeedCategories()
    {
        var codes = new[] { "Drawing", "AcceptanceMinute", "TestReport", "WarrantyCertificate" };
        _db.AsBuiltDocumentCategories.AddRange(codes.Select((code, index) =>
            new AsBuiltDocumentCategory
            {
                Code = code,
                Name = code,
                NameVi = code,
                NameEn = code,
                NameZh = code,
                NameJa = code,
                IsRequired = true,
                IsActive = true,
                SortOrder = index + 1,
            }));
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();
}
