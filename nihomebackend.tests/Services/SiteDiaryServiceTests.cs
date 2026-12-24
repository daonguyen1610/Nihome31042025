using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Unit coverage for the NIH-142 Site Diary service: CRUD validation,
/// weather-code lookup, one-per-day guard, Draft → Submitted → Confirmed
/// lifecycle, edit gates, archive, restore and permanent delete.
/// </summary>
public class SiteDiaryServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly SiteDiaryService _sut;
    private readonly int _userId;
    // The site commander (_userId) keeps the diary; the PM confirms it.
    private readonly int _pmId;
    private readonly int _projectId;
    private readonly int _otherProjectId;

    public SiteDiaryServiceTests()
    {
        _db = DbContextFactory.Create();
        _sut = new SiteDiaryService(_db, NullLogger<SiteDiaryService>.Instance);

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000142",
            FullName = "Diary Tester",
            Email = "diary.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);
        var pm = new ApplicationUser
        {
            PhoneNumber = "0900000143",
            FullName = "Diary PM",
            Email = "diary.pm@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(pm);

        _db.MasterDataOptions.AddRange(
            new MasterDataOption { Category = "diary_weather", Code = "sunny", Name = "Nắng", IsActive = true, SortOrder = 1 },
            new MasterDataOption { Category = "diary_weather", Code = "rain", Name = "Mưa", IsActive = true, SortOrder = 2 },
            new MasterDataOption { Category = "diary_weather", Code = "storm", Name = "Giông", IsActive = false, SortOrder = 3 });

        var customer = new Customer { Name = "DiaryCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();
        _db.OperationalProjects.AddRange(
            new OperationalProject { Id = OperationalA, Code = "PJ-DIARY-A", Name = "Diary A", CustomerId = customer.Id },
            new OperationalProject { Id = OperationalB, Code = "PJ-DIARY-B", Name = "Diary B", CustomerId = customer.Id },
            new OperationalProject { Id = OperationalNoHandover, Code = "PJ-DIARY-C", Name = "Diary C", CustomerId = customer.Id });

        var project = new DesignProject
        {
            ProjectCode = "DP-2026-DIARY-A",
            Name = "Diary fixture A",
            CustomerId = customer.Id,
            OperationalProjectId = OperationalA,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        var other = new DesignProject
        {
            ProjectCode = "DP-2026-DIARY-B",
            Name = "Diary fixture B",
            CustomerId = customer.Id,
            OperationalProjectId = OperationalB,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        _db.DesignProjects.AddRange(project, other);
        // The diary opens once BB-04 is attached, so both fixture projects carry it.
        AttachHandover(OperationalA, documentId: 1);
        AttachHandover(OperationalB, documentId: 2);
        _db.SaveChanges();

        _userId = user.Id;
        _pmId = pm.Id;
        _projectId = project.Id;
        _otherProjectId = other.Id;
    }

    private const int OperationalA = 7001;
    private const int OperationalB = 7002;
    private const int OperationalNoHandover = 7003;

    private void AttachHandover(int operationalProjectId, long documentId)
    {
        _db.ProjectDocuments.Add(new ProjectDocument
        {
            Id = documentId,
            OperationalProjectId = operationalProjectId,
            Category = ProjectDocumentCategory.Handover,
            LocalPath = $"/files/project-documents/bb04-{documentId}.pdf",
            OriginalFileName = $"bb04-{documentId}.pdf",
            Sha256 = new string('a', 64),
        });
        _db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            OperationalProjectId = operationalProjectId,
            Version = 1,
            SiteHandoverDocumentId = documentId,
        });
    }

    private async Task<int> NewProjectAsync(string code, int? operationalProjectId)
    {
        var project = new DesignProject
        {
            ProjectCode = code,
            Name = code,
            CustomerId = _db.Customers.Select(c => c.Id).First(),
            CurrentStage = DesignProjectStage.ShopDrawing,
            OperationalProjectId = operationalProjectId,
        };
        _db.DesignProjects.Add(project);
        await _db.SaveChangesAsync();
        return project.Id;
    }

    private CreateSiteDiaryRequest Req(DateOnly? date = null, int? projectId = null, string weather = "sunny", string work = "Đổ bê tông móng trục A")
        => new()
        {
            DesignProjectId = projectId ?? _projectId,
            DiaryDate = date ?? new DateOnly(2026, 7, 1),
            WeatherCode = weather,
            WorkPerformed = work,
            HeadcountLabor = 10,
            HeadcountEngineers = 1,
            HeadcountSupervisors = 1,
            HeadcountSubcontractors = 0,
        };

    [Fact]
    public async Task CreateAsync_happy_path_returns_draft_row()
    {
        var r = await _sut.CreateAsync(Req(), _userId);
        Assert.Equal("Draft", r.Status);
        Assert.Equal("sunny", r.WeatherCode);
        Assert.Equal("Nắng", r.WeatherLabel);
        Assert.Equal(12, r.HeadcountTotal);
    }

    [Fact]
    public async Task CreateAsync_blocks_first_diary_when_project_has_no_bb04()
    {
        var projectId = await NewProjectAsync("DP-2026-DIARY-NOBB04", OperationalNoHandover);
        _db.ConstructionPreparations.Add(new ConstructionPreparation { OperationalProjectId = OperationalNoHandover, Version = 1 });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(projectId: projectId), _userId));

        Assert.Equal(SiteDiaryService.HandoverRequiredCode, error.Code);
        Assert.Empty(_db.SiteDiaries.Where(d => d.DesignProjectId == projectId));
    }

    [Fact]
    public async Task CreateAsync_asks_for_a_project_before_the_handover_when_design_project_has_none()
    {
        var projectId = await NewProjectAsync("DP-2026-DIARY-NOOP", null);

        await Assert.ThrowsAsync<DesignProjectWithoutProjectException>(() =>
            _sut.CreateAsync(Req(projectId: projectId), _userId));
        Assert.Empty(_db.SiteDiaries.Where(d => d.DesignProjectId == projectId));
    }

    [Fact]
    public async Task CreateAsync_keeps_writing_for_a_project_that_already_has_a_diary()
    {
        var projectId = await NewProjectAsync("DP-2026-DIARY-KEEP", OperationalNoHandover);
        _db.SiteDiaries.Add(new SiteDiary
        {
            DesignProjectId = projectId,
            OperationalProjectId = OperationalNoHandover,
            DiaryDate = new DateOnly(2026, 6, 30),
            WeatherCode = "sunny",
            WorkPerformed = "Nhật ký có từ trước khi có cổng BB-04",
            CreatedByUserId = _userId,
        });
        await _db.SaveChangesAsync();

        var created = await _sut.CreateAsync(Req(projectId: projectId), _userId);

        Assert.Equal("Draft", created.Status);
        Assert.Equal(OperationalNoHandover, _db.SiteDiaries.Single(d => d.Id == created.Id).OperationalProjectId);
    }

    [Fact]
    public async Task CreateAsync_blocks_first_diary_when_bb04_document_was_deleted()
    {
        AttachHandover(OperationalNoHandover, documentId: 3);
        var projectId = await NewProjectAsync("DP-2026-DIARY-DELBB04", OperationalNoHandover);
        _db.ProjectDocuments.Single(d => d.Id == 3).DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(projectId: projectId), _userId));

        Assert.Equal(SiteDiaryService.HandoverRequiredCode, error.Code);
    }

    [Fact]
    public async Task CreateAsync_rejects_a_dossier_without_a_project_even_when_it_has_a_diary()
    {
        var projectId = await NewProjectAsync("DP-2026-DIARY-LEGACY", null);
        _db.SiteDiaries.Add(new SiteDiary
        {
            DesignProjectId = projectId,
            DiaryDate = new DateOnly(2026, 6, 30),
            WeatherCode = "sunny",
            WorkPerformed = "Nhật ký có từ trước khi có cổng BB-04",
            CreatedByUserId = _userId,
        });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<DesignProjectWithoutProjectException>(() =>
            _sut.CreateAsync(Req(projectId: projectId), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_blank_work()
    {
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(work: "   "), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_missing_weather()
    {
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(weather: ""), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_weather_code()
    {
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(weather: "meteor-shower"), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_inactive_weather_code()
    {
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(weather: "storm"), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_negative_headcount()
    {
        var req = Req();
        req.HeadcountLabor = -1;
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(req, _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_project()
    {
        var missing = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() =>
            _sut.CreateAsync(Req(projectId: 999_999), _userId));
        Assert.Equal(ConstructionProjectKey.DossierNotFoundCode, missing.Code);
    }

    [Fact]
    public async Task CreateAsync_rejects_duplicate_date_per_project()
    {
        var date = new DateOnly(2026, 7, 1);
        await _sut.CreateAsync(Req(date: date), _userId);
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(date: date), _userId));

        // Same date on a DIFFERENT project must succeed — the guard is
        // scoped per project.
        var other = await _sut.CreateAsync(Req(date: date, projectId: _otherProjectId), _userId);
        Assert.Equal("Draft", other.Status);
    }

    [Fact]
    public async Task UpdateAsync_only_allowed_on_draft()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        var submitted = await _sut.SubmitAsync(d.Id, _userId);
        Assert.Equal("Submitted", submitted.Status);

        var body = new UpdateSiteDiaryRequest
        {
            DiaryDate = d.DiaryDate,
            WeatherCode = "sunny",
            WorkPerformed = "changed",
            HeadcountLabor = 5,
            HeadcountEngineers = 1,
            HeadcountSupervisors = 0,
            HeadcountSubcontractors = 0,
        };
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.UpdateAsync(d.Id, body, _userId));
    }

    [Fact]
    public async Task UpdateAsync_can_move_date_when_no_conflict()
    {
        var d = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 1)), _userId);
        var body = new UpdateSiteDiaryRequest
        {
            DiaryDate = new DateOnly(2026, 7, 3),
            WeatherCode = "sunny",
            WorkPerformed = "moved",
            HeadcountLabor = 10,
            HeadcountEngineers = 1,
            HeadcountSupervisors = 1,
            HeadcountSubcontractors = 0,
        };
        var updated = await _sut.UpdateAsync(d.Id, body, _userId);
        Assert.Equal(new DateOnly(2026, 7, 3), updated!.DiaryDate);
    }

    [Fact]
    public async Task UpdateAsync_rejects_date_that_collides_with_another_diary()
    {
        var a = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 1)), _userId);
        var b = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 2)), _userId);
        var body = new UpdateSiteDiaryRequest
        {
            DiaryDate = a.DiaryDate,
            WeatherCode = "sunny",
            WorkPerformed = "would collide",
            HeadcountLabor = 1,
            HeadcountEngineers = 0,
            HeadcountSupervisors = 0,
            HeadcountSubcontractors = 0,
        };
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.UpdateAsync(b.Id, body, _userId));
    }

    [Fact]
    public async Task Confirmation_files_one_diary_copy_until_purge()
    {
        var pdfs = new LockedPdfFixture(_db);
        var service = new SiteDiaryService(_db, NullLogger<SiteDiaryService>.Instance, pdfs.Service);
        var diary = await service.CreateAsync(Req(), _userId);
        await service.SubmitAsync(diary.Id, _userId);
        Assert.Empty(pdfs.Files);

        await service.ConfirmAsync(diary.Id, _pmId);
        var copy = pdfs.AssertCopy<SiteDiary>(diary.Id, $"PJ-DIARY-A_BB05_NK-20260701-{diary.Id}_v1.pdf",
            ProjectDocumentCategory.ConstructionDiary);

        await service.ArchiveAsync(diary.Id, "Duplicate", _pmId, hasConfirm: true);
        var impact = (await service.GetDeletionImpactAsync(diary.Id))!;
        LockedPdfFixture.AssertPreview(impact, copy);
        await service.PurgeAsync(diary.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken, Confirmation = impact.RequiredConfirmation,
        }, _pmId);
        pdfs.AssertPurged(copy, BusinessDocumentArea.Construction);
    }

    [Fact]
    public async Task SubmitConfirmReopen_state_machine()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        var s = await _sut.SubmitAsync(d.Id, _userId);
        Assert.Equal("Submitted", s.Status);
        Assert.NotNull(s.SubmittedAt);

        // The author does not confirm their own diary.
        var own = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.ConfirmAsync(d.Id, _userId));
        Assert.Equal("SITE_DIARY_SELF_CONFIRM", own.Code);

        var c = await _sut.ConfirmAsync(d.Id, _pmId);
        Assert.Equal("Confirmed", c.Status);
        Assert.NotNull(c.ConfirmedAt);
        Assert.Equal(_pmId, c.ConfirmedByUserId);

        // Confirm again should fail (already Confirmed).
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.ConfirmAsync(d.Id, _pmId));

        // Reopen clears the confirm/submit stamps so a resubmit recaptures
        // the fresh timeline.
        var r = await _sut.ReopenAsync(d.Id, _pmId);
        Assert.Equal("Draft", r.Status);
        Assert.Null(r.SubmittedAt);
        Assert.Null(r.ConfirmedAt);
    }

    [Fact]
    public async Task ConfirmAsync_rejects_when_not_submitted()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.ConfirmAsync(d.Id, _userId));
    }

    [Fact]
    public async Task ArchiveAsync_keeps_the_diary_and_its_status_but_hides_it_from_the_default_list()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        await _sut.SubmitAsync(d.Id, _userId);
        await _sut.ConfirmAsync(d.Id, _pmId);

        Assert.True(await _sut.ArchiveAsync(d.Id, "  Nhập nhầm ngày  ", _pmId, hasConfirm: true));

        var archived = await _sut.GetAsync(d.Id);
        Assert.Equal("Confirmed", archived!.Status);
        Assert.Equal("Nhập nhầm ngày", archived.ArchiveReason);
        Assert.Equal(30, (archived.RestoreUntil!.Value - archived.ArchivedAt!.Value).TotalDays, 3);
        Assert.Equal(0, (await _sut.ListAsync(new SiteDiaryListParams())).Total);
        Assert.Equal(1, (await _sut.ListAsync(new SiteDiaryListParams { Archived = true })).Total);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ab  ")]
    public async Task ArchiveAsync_requires_a_reason(string reason)
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        var error = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.ArchiveAsync(d.Id, reason, _userId, hasConfirm: true));
        Assert.Equal(SiteDiaryService.ArchiveReasonCode, error.Code);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public async Task ArchiveAsync_bounds_the_reason_length(int length, bool accepted)
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        var error = await Record.ExceptionAsync(() =>
            _sut.ArchiveAsync(d.Id, new string('a', length), _userId, hasConfirm: true));
        Assert.Equal(accepted, error is null);
    }

    [Fact]
    public async Task A_submitted_diary_moves_in_or_out_of_the_archive_only_with_the_confirm_right()
    {
        var draft = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 1)), _userId);
        var submitted = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 2)), _userId);
        await _sut.SubmitAsync(submitted.Id, _userId);

        var refused = await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.ArchiveAsync(submitted.Id, "Nhập nhầm", _userId, hasConfirm: false));
        var bulk = await _sut.BulkArchiveAsync(new[] { draft.Id, submitted.Id }, "Nhập nhầm", _userId, hasConfirm: false);
        await _sut.ArchiveAsync(submitted.Id, "Nhập nhầm", _pmId, hasConfirm: true);
        var restore = await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.RestoreAsync(submitted.Id, _userId, hasConfirm: false));

        Assert.Equal(SiteDiaryService.LockedNeedsConfirmCode, refused.Code);
        Assert.Equal(new[] { draft.Id }, bulk.ArchivedIds);
        Assert.Equal(SiteDiaryService.LockedNeedsConfirmCode, Assert.Single(bulk.Failures).Code);
        Assert.Equal(SiteDiaryService.LockedNeedsConfirmCode, restore.Code);
        Assert.NotNull(await _sut.RestoreAsync(draft.Id, _userId, hasConfirm: false));
    }

    [Fact]
    public async Task A_changed_retention_setting_applies_only_to_later_archives()
    {
        var first = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 1)), _userId);
        var second = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 2)), _userId);
        await _sut.ArchiveAsync(first.Id, "Trùng nội dung", _userId, hasConfirm: true);
        _db.SiteSettings.Add(new SiteSettings { ArchiveRetentionDays = 10 });
        await _db.SaveChangesAsync();
        await _sut.ArchiveAsync(second.Id, "Trùng nội dung", _userId, hasConfirm: true);

        var a = await _sut.GetAsync(first.Id);
        var b = await _sut.GetAsync(second.Id);
        Assert.Equal(30, (a!.RestoreUntil!.Value - a.ArchivedAt!.Value).TotalDays, 3);
        Assert.Equal(10, (b!.RestoreUntil!.Value - b.ArchivedAt!.Value).TotalDays, 3);
    }

    [Fact]
    public async Task Archived_diary_takes_no_workflow_step_and_cannot_be_archived_twice()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        await _sut.ArchiveAsync(d.Id, "Nhập nhầm", _userId, hasConfirm: true);

        var submit = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.SubmitAsync(d.Id, _userId));
        Assert.Equal(SiteDiaryService.AlreadyArchivedCode, submit.Code);
        var again = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.ArchiveAsync(d.Id, "Nhập nhầm", _userId, hasConfirm: true));
        Assert.Equal(SiteDiaryService.AlreadyArchivedCode, again.Code);
    }

    [Fact]
    public async Task RestoreAsync_brings_the_diary_back_with_its_status_once()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        await _sut.SubmitAsync(d.Id, _userId);
        await _sut.ArchiveAsync(d.Id, "Nhập nhầm", _userId, hasConfirm: true);

        var restored = await _sut.RestoreAsync(d.Id, _userId, hasConfirm: true);

        Assert.Equal("Submitted", restored!.Status);
        Assert.Null(restored.ArchivedAt);
        Assert.Null(restored.ArchiveReason);
        Assert.Null(restored.RestoreUntil);
        var again = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.RestoreAsync(d.Id, _userId, hasConfirm: true));
        Assert.Equal(SiteDiaryService.NotArchivedCode, again.Code);
    }

    [Fact]
    public async Task RestoreAsync_refuses_after_the_deadline()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        await _sut.ArchiveAsync(d.Id, "Nhập nhầm", _userId, hasConfirm: true);
        (await _db.SiteDiaries.FindAsync(d.Id))!.RestoreUntil = DateTime.UtcNow.AddMinutes(-1);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.RestoreAsync(d.Id, _userId, hasConfirm: true));
        Assert.Equal(SiteDiaryService.RestoreExpiredCode, error.Code);
    }

    [Fact]
    public async Task An_archived_date_is_free_again_and_the_old_diary_cannot_take_it_back()
    {
        var old = await _sut.CreateAsync(Req(), _userId);
        await _sut.ArchiveAsync(old.Id, "Nhập nhầm", _userId, hasConfirm: true);

        await _sut.CreateAsync(Req(), _userId);

        var error = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.RestoreAsync(old.Id, _userId, hasConfirm: true));
        Assert.Equal(SiteDiaryService.RestoreDateTakenCode, error.Code);
    }

    [Fact]
    public async Task An_archived_diary_does_not_open_a_project_without_BB04()
    {
        _db.SiteDiaries.Add(new SiteDiary
        {
            OperationalProjectId = OperationalNoHandover,
            DiaryDate = new DateOnly(2026, 6, 1),
            WeatherCode = "sunny",
            WorkPerformed = "Trước khi lưu trữ",
            ArchivedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
        var projectId = await NewProjectAsync("DP-2026-DIARY-C", OperationalNoHandover);

        var error = await Assert.ThrowsAsync<SiteDiaryOperationException>(
            () => _sut.CreateAsync(Req(projectId: projectId), _userId));
        Assert.Equal(SiteDiaryService.HandoverRequiredCode, error.Code);
    }

    [Fact]
    public async Task PurgeAsync_deletes_only_an_archived_diary_with_the_current_plan_and_code()
    {
        var d = await _sut.CreateAsync(Req(), _userId);
        var active = await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.GetDeletionImpactAsync(d.Id));
        Assert.Equal(SiteDiaryService.NotArchivedCode, active.Code);

        await _sut.ArchiveAsync(d.Id, "Nhập nhầm", _userId, hasConfirm: true);
        var stale = await _sut.GetDeletionImpactAsync(d.Id);
        await _sut.RestoreAsync(d.Id, _userId, hasConfirm: true);
        await _sut.ArchiveAsync(d.Id, "Nhập nhầm lần nữa", _userId, hasConfirm: true);
        await Assert.ThrowsAsync<DeletionPlanChangedException>(() => _sut.PurgeAsync(d.Id,
            new ConfirmDeletionRequest { PlanToken = stale!.PlanToken, Confirmation = stale.RequiredConfirmation }, _userId));

        var impact = await _sut.GetDeletionImpactAsync(d.Id);
        Assert.Equal("PJ-DIARY-A 2026-07-01", impact!.RequiredConfirmation);
        await Assert.ThrowsAsync<SiteDiaryOperationException>(() => _sut.PurgeAsync(d.Id,
            new ConfirmDeletionRequest { PlanToken = impact.PlanToken, Confirmation = "sai" }, _userId));
        Assert.True(await _sut.PurgeAsync(d.Id,
            new ConfirmDeletionRequest { PlanToken = impact.PlanToken, Confirmation = impact.RequiredConfirmation }, _userId));
        Assert.Null(await _sut.GetAsync(d.Id));
    }

    [Fact]
    public async Task BulkArchiveAsync_archives_all_statuses_and_reports_missing_rows()
    {
        var a = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 1)), _userId);
        var b = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 2)), _userId);
        await _sut.SubmitAsync(b.Id, _userId);

        var response = await _sut.BulkArchiveAsync(new[] { a.Id, b.Id, 999 }, "Dọn dữ liệu thử", _userId, hasConfirm: true);

        Assert.Equal(3, response.Requested);
        Assert.Equal(new[] { a.Id, b.Id }, response.ArchivedIds.Order());
        Assert.Equal(999, Assert.Single(response.Failures).Id);
    }

    [Fact]
    public async Task BulkArchiveAsync_rejects_empty_input()
    {
        await Assert.ThrowsAsync<SiteDiaryOperationException>(
            () => _sut.BulkArchiveAsync(Array.Empty<int>(), "Lý do", _userId, hasConfirm: true));
    }

    [Fact]
    public async Task ListAsync_filters_by_project_status_date_and_search()
    {
        await _sut.CreateAsync(Req(date: new DateOnly(2026, 6, 1), work: "Lắp cốt thép"), _userId);
        await _sut.CreateAsync(Req(date: new DateOnly(2026, 6, 15), work: "Đổ bê tông trục A"), _userId);
        var late = await _sut.CreateAsync(Req(date: new DateOnly(2026, 7, 1), work: "Hoàn thiện"), _userId);
        await _sut.SubmitAsync(late.Id, _userId);

        var byProject = await _sut.ListAsync(new SiteDiaryListParams { DesignProjectId = _projectId });
        Assert.Equal(3, byProject.Total);
        Assert.Equal(2, byProject.StatusCounts["Draft"]);
        Assert.Equal(1, byProject.StatusCounts["Submitted"]);

        var byStatus = await _sut.ListAsync(new SiteDiaryListParams { DesignProjectId = _projectId, Status = "Submitted" });
        Assert.Single(byStatus.Items);

        var byDate = await _sut.ListAsync(new SiteDiaryListParams
        {
            DesignProjectId = _projectId,
            DateFrom = new DateOnly(2026, 6, 10),
            DateTo = new DateOnly(2026, 6, 30),
        });
        Assert.Single(byDate.Items);

        var bySearch = await _sut.ListAsync(new SiteDiaryListParams { DesignProjectId = _projectId, Search = "cốt thép" });
        Assert.Single(bySearch.Items);
    }

    [Fact]
    public async Task CreateAsync_keeps_one_diary_per_project_per_day_across_its_dossiers()
    {
        var secondDossier = await NewProjectAsync("DP-2026-DIARY-A2", OperationalA);
        await _sut.CreateAsync(Req(new DateOnly(2026, 7, 2)), _userId);

        await Assert.ThrowsAsync<SiteDiaryOperationException>(() =>
            _sut.CreateAsync(Req(new DateOnly(2026, 7, 2), secondDossier), _userId));
        Assert.Single(_db.SiteDiaries.Where(d => d.OperationalProjectId == OperationalA));
    }

    public void Dispose() => _db.Dispose();
}
