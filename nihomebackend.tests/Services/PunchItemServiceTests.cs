using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Unit coverage for the NIH-146 Punch List service: CRUD validation,
/// state-machine transitions, reopen counter, overdue roll-up on list,
/// verified/cancelled lock on edits and hard-delete rules.
/// </summary>
public class PunchItemServiceTests : IDisposable
{
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly AppDbContext _db;
    private readonly PunchItemService _sut;
    private readonly int _userId;
    private readonly int _projectId;

    public PunchItemServiceTests()
    {
        _db = DbContextFactory.Create(_dbName);
        // No view-all permission: people reach the Project only through its team.
        _sut = new PunchItemService(_db, NullLogger<PunchItemService>.Instance,
            new ProjectAccessService(_db, new PermissionService(_db)));

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000146",
            FullName = "Punch Tester",
            Email = "punch.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);

        var customer = new Customer { Name = "PunchCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();

        var operationalProject = new OperationalProject { Code = "OP-PUNCH-A", Name = "Punch operational", CustomerId = customer.Id };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();

        var project = new DesignProject
        {
            ProjectCode = "DP-2026-PUNCH-A",
            Name = "Punch fixture",
            CustomerId = customer.Id,
            OperationalProjectId = operationalProject.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        _db.DesignProjects.Add(project);
        _db.SaveChanges();

        _userId = user.Id;
        _projectId = project.Id;
    }

    private CreatePunchItemRequest Req(string? title = null, string severity = "Medium")
        => new()
        {
            DesignProjectId = _projectId,
            Title = title ?? "Broken tile",
            Severity = severity,
        };

    [Fact]
    public async Task CreateAsync_allocates_sequential_code()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(Req("B"), _userId);
        Assert.Equal("P-001", a.PunchCode);
        Assert.Equal("P-002", b.PunchCode);
    }

    [Fact]
    public async Task CreateAsync_rejects_blank_title()
    {
        await Assert.ThrowsAsync<PunchItemOperationException>(() =>
            _sut.CreateAsync(Req(title: "  "), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_severity()
    {
        await Assert.ThrowsAsync<PunchItemOperationException>(() =>
            _sut.CreateAsync(Req(severity: "Nuclear"), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_project()
    {
        var missing = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() =>
            _sut.CreateAsync(new CreatePunchItemRequest
            {
                DesignProjectId = 999_999,
                Title = "orphan",
                Severity = "Medium",
            }, _userId));
        Assert.Equal(ConstructionProjectKey.DossierNotFoundCode, missing.Code);
    }

    [Fact]
    public async Task CreateAsync_rejects_duplicate_code_in_project()
    {
        await _sut.CreateAsync(new CreatePunchItemRequest
        {
            DesignProjectId = _projectId,
            PunchCode = "CUSTOM-1",
            Title = "one",
            Severity = "Low",
        }, _userId);
        await Assert.ThrowsAsync<PunchItemOperationException>(() =>
            _sut.CreateAsync(new CreatePunchItemRequest
            {
                DesignProjectId = _projectId,
                PunchCode = "CUSTOM-1",
                Title = "two",
                Severity = "Low",
            }, _userId));
    }

    [Fact]
    public async Task TransitionStatusAsync_walks_full_lifecycle()
    {
        var p = await _sut.CreateAsync(Req(), _userId);
        var inp = await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);
        Assert.Equal("InProgress", inp!.Status);

        var fixedRow = await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "Fixed" }, _userId);
        Assert.Equal("Fixed", fixedRow!.Status);

        var verified = await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest
        {
            Status = "Verified",
            RootCause = "Construction",
        }, _userId);
        Assert.Equal("Verified", verified!.Status);
        Assert.NotNull(verified.VerifiedAt);

        // Reopen from Verified goes back to Open + bumps reopenCount.
        var reopened = await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "Open" }, _userId);
        Assert.Equal("Open", reopened!.Status);
        Assert.Equal(1, reopened.ReopenCount);
        Assert.Null(reopened.VerifiedAt);
    }

    [Fact]
    public async Task TransitionStatusAsync_rejects_invalid_transition()
    {
        var p = await _sut.CreateAsync(Req(), _userId);
        // Open → Verified is not allowed — must go through Fixed.
        await Assert.ThrowsAsync<PunchItemOperationException>(() =>
            _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "Verified" }, _userId));
    }

    [Fact]
    public async Task TransitionStatusAsync_cancelled_is_terminal()
    {
        var p = await _sut.CreateAsync(Req(), _userId);
        await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "Cancelled" }, _userId);
        await Assert.ThrowsAsync<PunchItemOperationException>(() =>
            _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "Open" }, _userId));
    }

    [Fact]
    public async Task UpdateAsync_locked_on_verified_and_cancelled()
    {
        var p = await _sut.CreateAsync(Req(), _userId);
        await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);
        await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "Fixed" }, _userId);
        await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest
        {
            Status = "Verified",
            RootCause = "Construction",
        }, _userId);

        var body = new UpdatePunchItemRequest
        {
            Title = "changed",
            Severity = "Low",
        };
        await Assert.ThrowsAsync<PunchItemOperationException>(() => _sut.UpdateAsync(p.Id, body, _userId));
    }

    [Fact]
    public async Task DeleteAsync_removes_non_open_item_and_preserves_shared_principals()
    {
        var p = await _sut.CreateAsync(Req(), _userId);
        await _sut.TransitionStatusAsync(p.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);

        Assert.True(await _sut.DeleteAsync(p.Id));
        Assert.False(await _db.PunchItems.AnyAsync(item => item.Id == p.Id));
        Assert.True(await _db.DesignProjects.AnyAsync(project => project.Id == _projectId));
        Assert.True(await _db.Users.AnyAsync(user => user.Id == _userId));
    }

    [Fact]
    public async Task BulkDeleteAsync_removes_all_statuses_and_reports_only_missing()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(Req("B"), _userId);
        var c = await _sut.CreateAsync(Req("C"), _userId);
        await _sut.TransitionStatusAsync(b.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);

        var response = await _sut.BulkDeleteAsync(new[] { a.Id, b.Id, c.Id, 999 });
        Assert.Equal(4, response.Requested);
        Assert.Equal(3, response.Deleted);
        var failure = Assert.Single(response.Failures);
        Assert.Equal(999, failure.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsync_keeps_an_item_that_has_a_file_or_a_pin(bool file)
    {
        var p = await _sut.CreateAsync(Req(), _userId);
        if (file)
            _db.PunchEvidence.Add(new PunchEvidence { PunchItemId = p.Id, Sha256 = new string('a', 64) });
        else
            _db.PunchPins.Add(new PunchPin { PunchItemId = p.Id, Page = 1 });
        await _db.SaveChangesAsync();
        var free = await _sut.CreateAsync(Req("Free"), _userId);

        var single = await Assert.ThrowsAsync<PunchItemOperationException>(() => _sut.DeleteAsync(p.Id));
        Assert.Equal(PunchItemService.HasHistoryCode, single.Code);

        var bulk = await _sut.BulkDeleteAsync(new[] { p.Id, free.Id });
        Assert.Equal(1, bulk.Deleted);
        var failure = Assert.Single(bulk.Failures);
        Assert.Equal(p.Id, failure.Id);
        Assert.Equal(p.PunchCode, failure.PunchCode);
        Assert.Equal(PunchItemService.HasHistoryCode, failure.Code);
        Assert.True(await _db.PunchItems.AnyAsync(item => item.Id == p.Id));
    }

    [Fact]
    public async Task BulkDeleteAsync_rejects_empty_input()
    {
        await Assert.ThrowsAsync<PunchItemOperationException>(() => _sut.BulkDeleteAsync(Array.Empty<int>()));
    }

    [Theory]
    [InlineData(PunchStatus.Open, -3, 3)]
    [InlineData(PunchStatus.InProgress, -2, 2)]
    [InlineData(PunchStatus.Fixed, -1, 1)]
    [InlineData(PunchStatus.Verified, -1, 0)]
    [InlineData(PunchStatus.Cancelled, -1, 0)]
    [InlineData(PunchStatus.Open, 0, 0)]
    [InlineData(PunchStatus.Open, 1, 0)]
    [InlineData(PunchStatus.Open, null, 0)]
    public async Task Overdue_days_match_detail_filter_and_count(PunchStatus status, int? offset, int expectedDays)
    {
        var created = await _sut.CreateAsync(Req(), _userId);
        var item = await _db.PunchItems.SingleAsync(p => p.Id == created.Id);
        item.Status = status;
        item.Deadline = offset.HasValue ? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offset.Value) : null;
        await _db.SaveChangesAsync();

        var detail = await _sut.GetAsync(item.Id);
        Assert.NotNull(detail);
        Assert.Equal(expectedDays, detail.OverdueDays);
        Assert.Equal(expectedDays > 0, detail.IsOverdue);
        var overdue = await _sut.ListAsync(new PunchItemListParams { OverdueOnly = true });
        Assert.Equal(expectedDays > 0 ? 1 : 0, overdue.OverdueCount);
        Assert.Equal(overdue.OverdueCount, overdue.Items.Count);
        if (expectedDays > 0) Assert.Equal(expectedDays, Assert.Single(overdue.Items).OverdueDays);
    }

    [Fact]
    public async Task ListAsync_flags_overdue_and_filters()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // Overdue: deadline yesterday, still Open.
        var late = await _sut.CreateAsync(new CreatePunchItemRequest
        {
            DesignProjectId = _projectId,
            Title = "Late fix",
            Severity = "High",
            Deadline = today.AddDays(-1),
        }, _userId);

        // On-time
        await _sut.CreateAsync(new CreatePunchItemRequest
        {
            DesignProjectId = _projectId,
            Title = "Cabinet install",
            Severity = "Low",
            Deadline = today.AddDays(5),
        }, _userId);

        // No deadline
        await _sut.CreateAsync(Req("Loose"), _userId);

        var listAll = await _sut.ListAsync(new PunchItemListParams { DesignProjectId = _projectId });
        Assert.Equal(3, listAll.Total);
        Assert.Equal(1, listAll.OverdueCount);

        var lateItem = listAll.Items.First(i => i.Id == late.Id);
        Assert.True(lateItem.IsOverdue);

        var overdueOnly = await _sut.ListAsync(new PunchItemListParams { DesignProjectId = _projectId, OverdueOnly = true });
        Assert.Single(overdueOnly.Items);

        var bySeverity = await _sut.ListAsync(new PunchItemListParams { DesignProjectId = _projectId, Severity = "Low" });
        Assert.Single(bySeverity.Items);
    }

    [Fact]
    public async Task ListAsync_search_matches_title_code_and_location()
    {
        await _sut.CreateAsync(new CreatePunchItemRequest
        {
            DesignProjectId = _projectId,
            Title = "Broken outlet",
            Location = "Floor 3",
            Severity = "Medium",
        }, _userId);
        await _sut.CreateAsync(new CreatePunchItemRequest
        {
            DesignProjectId = _projectId,
            Title = "Cabinet",
            Location = "Kitchen",
            Severity = "Low",
        }, _userId);

        var byTitle = await _sut.ListAsync(new PunchItemListParams { DesignProjectId = _projectId, Search = "outlet" });
        Assert.Single(byTitle.Items);
        var byLocation = await _sut.ListAsync(new PunchItemListParams { DesignProjectId = _projectId, Search = "Kitchen" });
        Assert.Single(byLocation.Items);
    }

    [Fact]
    public async Task CreateAsync_on_the_project_alone_counts_codes_by_project_and_needs_a_dossier_for_design_causes()
    {
        var projectId = _db.DesignProjects.Single(x => x.Id == _projectId).OperationalProjectId!.Value;
        await _sut.CreateAsync(Req("Từ hồ sơ"), _userId);
        var projectOnly = Req("Chỉ theo Dự án");
        projectOnly.DesignProjectId = null;
        projectOnly.OperationalProjectId = projectId;
        var designCause = Req("Lỗi thiết kế");
        designCause.DesignProjectId = null;
        designCause.OperationalProjectId = projectId;
        designCause.RootCause = nameof(PunchRootCause.Design);
        designCause.ResponsibleDesignUserId = _userId;

        var created = await _sut.CreateAsync(projectOnly, _userId);
        var refused = await Assert.ThrowsAsync<PunchItemOperationException>(() => _sut.CreateAsync(designCause, _userId));

        Assert.Equal("P-002", created.PunchCode);
        Assert.Null(created.DesignProjectId);
        Assert.Equal(PunchItemService.DesignPunchRequiresDossierCode, refused.Code);
        Assert.Equal(2, _db.PunchItems.Count());
    }

    [Fact]
    public async Task Verify_as_a_design_fault_attaches_a_source_dossier_of_the_same_project_once()
    {
        var dossier = _db.DesignProjects.Single(x => x.Id == _projectId);
        dossier.DesignLeadUserId = _userId;
        var otherProject = new OperationalProject { Code = "OP-PUNCH-B", Name = "Other", CustomerId = dossier.CustomerId };
        var otherDossier = new DesignProject { ProjectCode = "DP-2026-PUNCH-B", Name = "Other dossier", CustomerId = dossier.CustomerId, OperationalProject = otherProject };
        _db.DesignProjects.Add(otherDossier);
        await _db.SaveChangesAsync();
        var request = Req("Dầm lệch tim so với bản vẽ");
        request.DesignProjectId = null;
        request.OperationalProjectId = dossier.OperationalProjectId;
        var item = await _sut.CreateAsync(request, _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "Fixed" }, _userId);
        TransitionPunchStatusRequest Verify(int dossierId) => new()
        {
            Status = "Verified",
            RootCause = nameof(PunchRootCause.Design),
            ResponsibleDesignUserId = _userId,
            DesignProjectId = dossierId,
        };

        var notDesign = await Assert.ThrowsAsync<PunchItemOperationException>(() => _sut.TransitionStatusAsync(
            item.Id, new TransitionPunchStatusRequest { Status = "Verified", RootCause = "Construction", DesignProjectId = _projectId }, _userId));
        Assert.Equal(PunchItemService.SourceDossierDesignOnlyCode, notDesign.Code);
        _db.ChangeTracker.Clear();
        var refused = await Assert.ThrowsAsync<PunchItemOperationException>(
            () => _sut.TransitionStatusAsync(item.Id, Verify(otherDossier.Id), _userId));
        Assert.Equal(ConstructionProjectKey.OtherProjectCode, refused.Code);
        _db.ChangeTracker.Clear();
        Assert.Null(_db.PunchItems.Single(x => x.Id == item.Id).DesignProjectId);

        var hidden = await Assert.ThrowsAsync<PunchItemOperationException>(
            () => _sut.TransitionStatusAsync(item.Id, Verify(_projectId), _userId + 100));
        Assert.Equal(ConstructionProjectKey.DossierForbiddenCode, hidden.Code);
        _db.ChangeTracker.Clear();

        var verified = await _sut.TransitionStatusAsync(item.Id, Verify(_projectId), _userId);
        Assert.Equal(PunchStatus.Verified.ToString(), verified!.Status);
        Assert.Equal(_projectId, verified.DesignProjectId);
        await Assert.ThrowsAsync<PunchItemOperationException>(() => _sut.TransitionStatusAsync(
            item.Id, new TransitionPunchStatusRequest { Status = "Verified", RootCause = "Construction" }, _userId));

        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "Open" }, _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "Fixed" }, _userId);
        var changed = await Assert.ThrowsAsync<PunchItemOperationException>(
            () => _sut.TransitionStatusAsync(item.Id, Verify(otherDossier.Id), _userId));
        Assert.Equal(PunchItemService.SourceDossierFixedCode, changed.Code);
    }

    [Fact]
    public async Task UpdateAsync_keeps_an_unchanged_design_cause_after_the_dossier_is_unlinked()
    {
        _db.DesignProjects.Single(x => x.Id == _projectId).DesignLeadUserId = _userId;
        await _db.SaveChangesAsync();
        var request = Req("Cửa sổ sai kích thước");
        request.RootCause = nameof(PunchRootCause.Design);
        request.ResponsibleDesignUserId = _userId;
        var item = await _sut.CreateAsync(request, _userId);
        _db.PunchItems.Single(x => x.Id == item.Id).DesignProjectId = null;
        await _db.SaveChangesAsync();
        UpdatePunchItemRequest Edit(int? designer) => new()
        {
            Title = "Cửa sổ tầng 3 sai kích thước",
            Severity = "Medium",
            RootCause = nameof(PunchRootCause.Design),
            ResponsibleDesignUserId = designer,
        };

        var updated = await _sut.UpdateAsync(item.Id, Edit(_userId), _userId);
        var changed = await Assert.ThrowsAsync<PunchItemOperationException>(() => _sut.UpdateAsync(item.Id, Edit(null), _userId));

        var noted = Edit(_userId);
        noted.RootCauseNote = "Bản vẽ ghi sai kích thước ô cửa";
        Assert.Equal(noted.RootCauseNote, (await _sut.UpdateAsync(item.Id, noted, _userId))!.RootCauseNote);

        Assert.Equal("Cửa sổ tầng 3 sai kích thước", updated!.Title);
        Assert.Equal(PunchItemService.DesignPunchRequiresDossierCode, changed.Code);
    }

    [Fact]
    public async Task Assignee_must_be_able_to_see_the_project_when_it_is_set()
    {
        var outsider = new ApplicationUser { PhoneNumber = "0900000147", FullName = "Outsider", PasswordHash = "x", IsActive = true };
        _db.Users.Add(outsider);
        await _db.SaveChangesAsync();
        var request = Req("Giao cho người ngoài đội");
        request.AssigneeUserId = outsider.Id;

        var refused = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.CreateAsync(request, _userId));
        request.AssigneeUserId = null;
        var item = await _sut.CreateAsync(request, _userId);
        var assign = new UpdatePunchItemRequest { Title = "x", Severity = "Low", AssigneeUserId = outsider.Id };
        await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.UpdateAsync(item.Id, assign, _userId));
        // Someone who left the team stays on the record, and the record stays editable.
        _db.PunchItems.Single(x => x.Id == item.Id).AssigneeUserId = outsider.Id;
        await _db.SaveChangesAsync();

        Assert.Equal(ConstructionProjectKey.AssigneeOutsideProjectCode, refused.Code);
        Assert.Equal("assigneeUserId", refused.Field);
        Assert.Equal("x", (await _sut.UpdateAsync(item.Id, assign, _userId))!.Title);
    }

    [Fact]
    public async Task Verify_does_not_replace_a_dossier_attached_by_someone_else_meanwhile()
    {
        var first = _db.DesignProjects.Single(x => x.Id == _projectId);
        first.DesignLeadUserId = _userId;
        var second = new DesignProject { ProjectCode = "DP-2026-PUNCH-C", Name = "Second dossier", CustomerId = first.CustomerId, OperationalProjectId = first.OperationalProjectId, DesignLeadUserId = _userId };
        _db.DesignProjects.Add(second);
        await _db.SaveChangesAsync();
        var request = Req("Cột lệch trục");
        request.DesignProjectId = null;
        request.OperationalProjectId = first.OperationalProjectId;
        var item = await _sut.CreateAsync(request, _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "Fixed" }, _userId);
        _db.ChangeTracker.Clear();
        await _db.PunchItems.SingleAsync(x => x.Id == item.Id); // this request read it before the other one saved
        await using (var other = DbContextFactory.Create(_dbName))
        {
            other.PunchItems.Single(x => x.Id == item.Id).DesignProjectId = first.Id;
            await other.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest
        {
            Status = "Verified",
            RootCause = nameof(PunchRootCause.Design),
            ResponsibleDesignUserId = _userId,
            DesignProjectId = second.Id,
        }, _userId));
    }

    [Fact]
    public async Task Assignee_with_a_switched_off_account_is_refused()
    {
        var left = new ApplicationUser { PhoneNumber = "0900000148", FullName = "Left", PasswordHash = "x", IsActive = false };
        _db.Users.Add(left);
        await _db.SaveChangesAsync();
        var dossier = _db.DesignProjects.Single(x => x.Id == _projectId);
        _db.OperationalProjects.Single(x => x.Id == dossier.OperationalProjectId).ProjectManagerUserId = left.Id;
        await _db.SaveChangesAsync();
        var request = Req("Giao cho tài khoản đã khóa");
        request.AssigneeUserId = left.Id;

        var refused = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.CreateAsync(request, _userId));

        Assert.Equal(ConstructionProjectKey.AssigneeOutsideProjectCode, refused.Code);
    }

    [Fact]
    public async Task Verify_does_not_overwrite_a_sign_off_made_meanwhile()
    {
        var item = await _sut.CreateAsync(Req("Sơn bong tróc"), _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "InProgress" }, _userId);
        await _sut.TransitionStatusAsync(item.Id, new TransitionPunchStatusRequest { Status = "Fixed" }, _userId);
        _db.ChangeTracker.Clear();
        await _db.PunchItems.SingleAsync(x => x.Id == item.Id); // this request read it before the other one saved
        await using (var other = DbContextFactory.Create(_dbName))
        {
            other.PunchItems.Single(x => x.Id == item.Id).Status = PunchStatus.Verified;
            await other.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _sut.TransitionStatusAsync(item.Id,
            new TransitionPunchStatusRequest { Status = "Verified", RootCause = nameof(PunchRootCause.Construction) }, _userId));
    }

    public void Dispose() => _db.Dispose();
}
