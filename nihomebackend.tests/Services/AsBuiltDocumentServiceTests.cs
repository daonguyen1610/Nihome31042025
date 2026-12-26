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
/// Unit coverage for the NIH-145 as-built dossier service —
/// state machine, code allocation, completeness roll-up, update
/// lock on Approved/Archived, and hard-delete rules.
/// </summary>
public class AsBuiltDocumentServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<IBusinessDocumentStorageService> _documentStorage = new();
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly AsBuiltDocumentService _sut;
    private readonly int _userId;
    private readonly int _projectId;

    public AsBuiltDocumentServiceTests()
    {
        _db = DbContextFactory.Create();
        SeedCategories();
        var categoryService = new AsBuiltDocumentCategoryService(
            _db,
            NullLogger<AsBuiltDocumentCategoryService>.Instance);
        _sut = new AsBuiltDocumentService(
            _db,
            NullLogger<AsBuiltDocumentService>.Instance,
            categoryService,
            _documentStorage.Object,
            _projectDocuments.Object);

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000145",
            FullName = "As-built Tester",
            Email = "asbuilt.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);
        var customer = new Customer { Name = "AbCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();

        var project = new DesignProject
        {
            ProjectCode = "DP-2026-AB-A",
            Name = "As-built fixture",
            CustomerId = customer.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        var operationalProject = new OperationalProject
        {
            Code = "OP-AB-001",
            Name = "As-built operational project",
            CustomerId = customer.Id,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();
        project.OperationalProjectId = operationalProject.Id;
        _db.DesignProjects.Add(project);
        _db.SaveChanges();

        _userId = user.Id;
        _projectId = project.Id;
    }

    private CreateAsBuiltDocumentRequest Req(string? title = null, string category = "Drawing")
        => new()
        {
            DesignProjectId = _projectId,
            Title = title ?? "Bản vẽ hoàn công",
            Category = category,
        };

    private void SeedCategories()
    {
        var categories = new[]
        {
            ("Drawing", true),
            ("AcceptanceMinute", true),
            ("TestReport", true),
            ("WarrantyCertificate", true),
            ("Other", false),
        };
        _db.AsBuiltDocumentCategories.AddRange(categories.Select((category, index) =>
            new AsBuiltDocumentCategory
            {
                Code = category.Item1,
                Name = category.Item1,
                NameVi = category.Item1,
                NameEn = category.Item1,
                NameZh = category.Item1,
                NameJa = category.Item1,
                IsRequired = category.Item2,
                IsActive = true,
                SortOrder = index + 1,
            }));
        _db.SaveChanges();
    }

    [Fact]
    public async Task CreateAsync_allocates_sequential_code()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(Req("B"), _userId);
        var c = await _sut.CreateAsync(Req("C"), _userId);
        Assert.Equal("AB-001", a.DocumentCode);
        Assert.Equal("AB-002", b.DocumentCode);
        Assert.Equal("AB-003", c.DocumentCode);
        Assert.Equal("Draft", a.Status);
    }

    [Fact]
    public async Task ListAsync_counts_every_status_under_the_active_filters()
    {
        await _sut.CreateAsync(Req("Slab draft"), _userId);
        var sent = await _sut.CreateAsync(Req("Slab sent"), _userId);
        await _sut.TransitionAsync(sent.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.CreateAsync(Req("Column draft"), _userId);

        var list = await _sut.ListAsync(new AsBuiltDocumentListParams { Search = "Slab", Status = "Submitted" });

        Assert.Equal("Slab sent", Assert.Single(list.Items).Title);
        Assert.Equal(1, list.StatusCounts["Draft"]);
        Assert.Equal(1, list.StatusCounts["Submitted"]);
    }

    [Fact]
    public async Task CreateAsync_writes_the_project_key_and_refuses_a_dossier_without_a_project()
    {
        var created = await _sut.CreateAsync(Req("Bản vẽ hoàn công kết cấu"), _userId);
        var project = _db.DesignProjects.Single(dp => dp.Id == _projectId);
        Assert.Equal(project.OperationalProjectId, _db.AsBuiltDocuments.Single(d => d.Id == created.Id).OperationalProjectId);

        var orphan = new DesignProject
        {
            ProjectCode = "DP-2026-AB-NOOP",
            Name = "As-built without project",
            CustomerId = project.CustomerId,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        _db.DesignProjects.Add(orphan);
        _db.SaveChanges();
        var request = Req("Bản vẽ hoàn công ME");
        request.DesignProjectId = orphan.Id;

        await Assert.ThrowsAsync<DesignProjectWithoutProjectException>(() => _sut.CreateAsync(request, _userId));
        Assert.Empty(_db.AsBuiltDocuments.Where(d => d.DesignProjectId == orphan.Id));
    }

    [Fact]
    public async Task Codes_and_titles_are_unique_in_the_project_across_dossiers_and_without_one()
    {
        var project = _db.DesignProjects.Single(dp => dp.Id == _projectId);
        var sibling = new DesignProject
        {
            ProjectCode = "DP-2026-AB-SIB",
            Name = "Second dossier of the same Project",
            CustomerId = project.CustomerId,
            OperationalProjectId = project.OperationalProjectId,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        _db.DesignProjects.Add(sibling);
        _db.SaveChanges();

        var first = await _sut.CreateAsync(Req("Bản vẽ hoàn công điện"), _userId);
        var fromSibling = Req("Bản vẽ hoàn công nước");
        fromSibling.DesignProjectId = sibling.Id;
        var second = await _sut.CreateAsync(fromSibling, _userId);
        var noDossier = Req("Bản vẽ hoàn công PCCC");
        noDossier.DesignProjectId = null;
        noDossier.OperationalProjectId = project.OperationalProjectId;
        var third = await _sut.CreateAsync(noDossier, _userId);

        Assert.Equal(new[] { "AB-001", "AB-002", "AB-003" }, new[] { first.DocumentCode, second.DocumentCode, third.DocumentCode });
        Assert.Null(third.DesignProjectId);
        var duplicate = Req("BẢN VẼ HOÀN CÔNG ĐIỆN");
        duplicate.DesignProjectId = sibling.Id;
        await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(() => _sut.CreateAsync(duplicate, _userId));

        var list = await _sut.ListAsync(new AsBuiltDocumentListParams { OperationalProjectId = project.OperationalProjectId });
        Assert.Equal(3, list.Total);
    }

    [Fact]
    public async Task Create_and_update_stage_file_identity_and_replacement_diff()
    {
        var request = Req("Staged as-built");
        request.FileUrl = "/files/business-documents/as-built/old.pdf";
        var created = await _sut.CreateAsync(request, _userId);

        await _sut.UpdateAsync(created.Id, new UpdateAsBuiltDocumentRequest
        {
            Title = created.Title,
            Category = created.Category,
            FileUrl = "/files/business-documents/as-built/new.pdf",
        }, _userId);

        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            It.IsAny<int>(), ProjectDocumentCategory.Handover,
            ProjectDocumentSourceModule.Acceptance, nameof(AsBuiltDocument), "file", created.Id,
            "/files/business-documents/as-built/old.pdf", "old.pdf", It.IsAny<int?>(),
            It.IsAny<int?>(), _userId, It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            It.IsAny<int>(), ProjectDocumentSourceModule.Acceptance, nameof(AsBuiltDocument), "file",
            created.Id, "/files/business-documents/as-built/old.pdf", _userId,
            It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            It.IsAny<int>(), ProjectDocumentCategory.Handover,
            ProjectDocumentSourceModule.Acceptance, nameof(AsBuiltDocument), "file", created.Id,
            "/files/business-documents/as-built/new.pdf", "new.pdf", It.IsAny<int?>(),
            It.IsAny<int?>(), _userId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_staging_failure_rolls_back_generated_record()
    {
        _projectDocuments.Setup(staging => staging.StageExistingManagedFileAsync(
                It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(), It.IsAny<ProjectDocumentSourceModule>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("staging failed"));
        var request = Req("Rollback as-built");
        request.FileUrl = "/files/business-documents/as-built/rollback.pdf";

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.CreateAsync(request, _userId));

        Assert.Empty(await _db.AsBuiltDocuments.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_rejects_blank_title()
    {
        await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(
            () => _sut.CreateAsync(Req(title: "   "), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_category()
    {
        await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(
            () => _sut.CreateAsync(Req(category: "NotAThing"), _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_project()
    {
        var req = Req("X");
        req.DesignProjectId = 9999;
        var missing = await Assert.ThrowsAsync<ConstructionProjectKeyException>(
            () => _sut.CreateAsync(req, _userId));
        Assert.Equal(ConstructionProjectKey.DossierNotFoundCode, missing.Code);
    }

    [Fact]
    public async Task CreateAsync_rejects_duplicate_title_in_same_project()
    {
        await _sut.CreateAsync(Req("Bản vẽ tầng một"), _userId);

        var error = await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(
            () => _sut.CreateAsync(Req("  bản VẼ tầng MỘT  "), _userId));

        Assert.Contains("đã tồn tại", error.Message);
    }

    [Fact]
    public async Task UpdateAsync_rejects_duplicate_title_in_same_project()
    {
        await _sut.CreateAsync(Req("Hồ sơ A"), _userId);
        var second = await _sut.CreateAsync(Req("Hồ sơ B"), _userId);

        var error = await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(
            () => _sut.UpdateAsync(second.Id, new UpdateAsBuiltDocumentRequest
            {
                Title = "HỒ SƠ A",
                Category = "Drawing",
            }, _userId));

        Assert.Contains("đã tồn tại", error.Message);
    }

    [Fact]
    public async Task Transition_walks_draft_submitted_approved_archived()
    {
        var a = await _sut.CreateAsync(Req("Full flow"), _userId);
        var sub = await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        Assert.Equal("Submitted", sub!.Status);
        Assert.NotNull(sub.SubmittedAt);

        var app = await _sut.ApproveAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Approved", Note = "OK" }, _userId);
        Assert.Equal("Approved", app!.Status);
        Assert.Equal("OK", app.Note);

        var arch = await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Archived" }, _userId);
        Assert.Equal("Archived", arch!.Status);
        Assert.NotNull(arch.ArchivedAt);
    }

    [Fact]
    public async Task Transition_status_endpoint_refuses_Approved()
    {
        var a = await _sut.CreateAsync(Req("X"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        var ex = await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(
            () => _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId));
        Assert.Contains("/approve", ex.Message);
    }

    [Fact]
    public async Task Approved_to_Draft_clears_approval_signature()
    {
        var a = await _sut.CreateAsync(Req("Rev"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId);
        var revised = await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Draft" }, _userId,
            canApprove: true);
        Assert.Equal("Draft", revised!.Status);
        Assert.Null(revised.ApprovedAt);
        Assert.Null(revised.ApprovedByUserId);
    }

    [Fact]
    public async Task Archived_is_terminal()
    {
        var a = await _sut.CreateAsync(Req("Term"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Archived" }, _userId);
        await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(
            () => _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Draft" }, _userId));
    }

    [Fact]
    public async Task Cancelled_can_be_restored_to_Draft()
    {
        var a = await _sut.CreateAsync(Req("Restore"), _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Cancelled" }, _userId);
        var back = await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Draft" }, _userId);
        Assert.Equal("Draft", back!.Status);
    }

    [Fact]
    public async Task UpdateAsync_locked_after_approved()
    {
        const string originalFileUrl = "/files/business-documents/as-built/approved.pdf";
        var request = Req("Lock");
        request.Description = "Original description";
        request.FileUrl = originalFileUrl;
        var a = await _sut.CreateAsync(request, _userId);
        await _sut.TransitionAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(a.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId);
        var before = await _db.AsBuiltDocuments.AsNoTracking().SingleAsync(document => document.Id == a.Id);

        await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(
            () => _sut.UpdateAsync(a.Id, new UpdateAsBuiltDocumentRequest
            {
                Title = "New",
                Description = "Changed description",
                Category = "Other",
                FileUrl = "/files/business-documents/as-built/replacement.pdf",
            }, _userId));

        _db.ChangeTracker.Clear();
        var after = await _db.AsBuiltDocuments.AsNoTracking().SingleAsync(document => document.Id == a.Id);
        Assert.Equal(before.Title, after.Title);
        Assert.Equal(before.Description, after.Description);
        Assert.Equal(before.Category, after.Category);
        Assert.Equal(before.FileUrl, after.FileUrl);
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(before.ApprovedAt, after.ApprovedAt);
        Assert.Equal(before.ApprovedByUserId, after.ApprovedByUserId);
        Assert.Equal(before.UpdatedAt, after.UpdatedAt);
        Assert.Equal(before.UpdatedByUserId, after.UpdatedByUserId);
        _documentStorage.Verify(storage => storage.Delete(
            It.IsAny<string>(), BusinessDocumentArea.AsBuilt), Times.Never);
    }

    private static async Task<string> CodeOf(Func<Task> action) =>
        (await Assert.ThrowsAsync<RecordArchiveException>(action)).Code;

    [Theory]
    [InlineData("Draft")]
    [InlineData("Cancelled")]
    public async Task Approved_document_needs_approve_and_no_gate_to_be_reopened_or_cancelled(string next)
    {
        var doc = await _sut.CreateAsync(Req("Approved evidence"), _userId);
        await _sut.TransitionAsync(doc.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(doc.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId);
        var request = new TransitionAsBuiltStatusRequest { Status = next };

        Assert.Equal(RecordArchiving.LockedCode, await CodeOf(() => _sut.TransitionAsync(doc.Id, request, _userId)));
        var projectId = (await _db.AsBuiltDocuments.SingleAsync(x => x.Id == doc.Id)).OperationalProjectId;
        _db.ProjectClosureGates.Add(new ProjectClosureGate { OperationalProjectId = projectId });
        await _db.SaveChangesAsync();
        Assert.Equal(RecordArchiving.GateEvidenceCode,
            await CodeOf(() => _sut.TransitionAsync(doc.Id, request, _userId, canApprove: true)));
        Assert.Equal(RecordArchiving.GateEvidenceCode,
            await CodeOf(() => _sut.ArchiveAsync(doc.Id, "Lập nhầm", _userId, canApprove: true)));

        // Locking keeps the evidence, so it stays open to a manager.
        var locked = await _sut.TransitionAsync(
            doc.Id, new TransitionAsBuiltStatusRequest { Status = "Archived" }, _userId);
        Assert.Equal("Archived", locked!.Status);
    }

    [Fact]
    public async Task Archived_document_frees_its_title_and_restore_refuses_a_taken_one()
    {
        var first = await _sut.CreateAsync(Req("Same title"), _userId);
        await _sut.TransitionAsync(first.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        Assert.Equal(RecordArchiving.LockedCode,
            await CodeOf(() => _sut.ArchiveAsync(first.Id, "Lập nhầm", _userId, canApprove: false)));
        Assert.True(await _sut.ArchiveAsync(first.Id, "Lập nhầm", _userId, canApprove: true));
        Assert.Equal(RecordArchiving.ArchivedCode, await CodeOf(() => _sut.ApproveAsync(
            first.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId)));
        Assert.Empty((await _sut.ListAsync(new AsBuiltDocumentListParams())).Items);
        Assert.Single((await _sut.ListAsync(new AsBuiltDocumentListParams { Archived = true })).Items);

        var second = await _sut.CreateAsync(Req("Same title"), _userId);
        Assert.NotEqual(first.DocumentCode, second.DocumentCode);
        Assert.Equal("RECORD_TITLE_TAKEN",
            await CodeOf(() => _sut.RestoreAsync(first.Id, _userId, canApprove: true)));

        Assert.True(await _sut.ArchiveAsync(second.Id, "Lập trùng", _userId, canApprove: true));
        var restored = await _sut.RestoreAsync(first.Id, _userId, canApprove: true);
        Assert.Equal("Submitted", restored!.Status);
        Assert.Null(restored.RemovedAt);
    }

    [Fact]
    public async Task A_locked_document_is_never_archived_and_bulk_archive_reports_it()
    {
        var locked = await _sut.CreateAsync(Req("Locked"), _userId);
        var draft = await _sut.CreateAsync(Req("Draft"), _userId);
        (await _db.AsBuiltDocuments.SingleAsync(x => x.Id == locked.Id)).Status = AsBuiltStatus.Archived;
        await _db.SaveChangesAsync();

        var result = await _sut.BulkArchiveAsync([locked.Id, draft.Id, 999], "Lập nhầm", _userId, canApprove: true);

        Assert.Equal([draft.Id], result.ArchivedIds);
        Assert.Equal([locked.Id, 999], result.Failures.Select(x => x.Id));
        Assert.Equal(ConstructionProjectKey.RecordLockedCode, result.Failures[0].Code);
    }

    [Fact]
    public async Task Purge_removes_an_archived_document_and_its_file()
    {
        var request = Req("Purge");
        request.FileUrl = "/files/business-documents/as-built/del.pdf";
        var created = await _sut.CreateAsync(request, _userId);
        Assert.Equal(RecordArchiving.NotArchivedCode, await CodeOf(() => _sut.GetDeletionImpactAsync(created.Id)));
        await _sut.ArchiveAsync(created.Id, "Lập nhầm", _userId, canApprove: true);

        var impact = (await _sut.GetDeletionImpactAsync(created.Id))!;
        Assert.True(await _sut.PurgeAsync(created.Id, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        }, _userId));

        Assert.False(await _db.AsBuiltDocuments.AnyAsync(document => document.Id == created.Id));
        Assert.True(await _db.DesignProjects.AnyAsync(project => project.Id == _projectId));
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            It.IsAny<int>(), ProjectDocumentSourceModule.Acceptance, nameof(AsBuiltDocument), "file",
            created.Id, request.FileUrl, _userId, It.IsAny<CancellationToken>()), Times.Once);
        _documentStorage.Verify(storage => storage.Delete(request.FileUrl, BusinessDocumentArea.AsBuilt), Times.Once);
    }

    [Fact]
    public async Task ListAsync_completeness_reflects_approved_or_archived_categories()
    {
        // Approve a Drawing + a TestReport, leave others out.
        var draw = await _sut.CreateAsync(Req("Draw", "Drawing"), _userId);
        await _sut.TransitionAsync(draw.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(draw.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId);

        var test = await _sut.CreateAsync(Req("Test", "TestReport"), _userId);
        await _sut.TransitionAsync(test.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(test.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId);

        // A Draft AcceptanceMinute — doesn't count.
        await _sut.CreateAsync(Req("Minute-draft", "AcceptanceMinute"), _userId);

        var list = await _sut.ListAsync(new AsBuiltDocumentListParams { DesignProjectId = _projectId });
        // Required = 4 (Drawing, AcceptanceMinute, TestReport, WarrantyCertificate).
        Assert.Equal(4, list.TotalRequiredCategories);
        Assert.Equal(2, list.CompletedRequiredCategories);
    }

    [Fact]
    public async Task UpdateAsync_retains_existing_inactive_category_but_rejects_another_inactive_category()
    {
        var document = await _sut.CreateAsync(Req("Historical drawing"), _userId);
        var drawing = await _db.AsBuiltDocumentCategories.SingleAsync(item => item.Code == "Drawing");
        var other = await _db.AsBuiltDocumentCategories.SingleAsync(item => item.Code == "Other");
        drawing.IsActive = false;
        other.IsActive = false;
        await _db.SaveChangesAsync();

        var retained = await _sut.UpdateAsync(document.Id, new UpdateAsBuiltDocumentRequest
        {
            Title = "Updated historical drawing",
            Category = "Drawing",
        }, _userId);
        Assert.Equal("Drawing", retained!.Category);

        await Assert.ThrowsAsync<AsBuiltDocumentOperationException>(() => _sut.UpdateAsync(
            document.Id,
            new UpdateAsBuiltDocumentRequest
            {
                Title = "Invalid category switch",
                Category = "Other",
            },
            _userId));
    }

    [Fact]
    public async Task ListAsync_openOnly_returns_only_draft_or_submitted()
    {
        var a1 = await _sut.CreateAsync(Req("Draft"), _userId);
        var a2 = await _sut.CreateAsync(Req("Done"), _userId);
        await _sut.TransitionAsync(a2.Id, new TransitionAsBuiltStatusRequest { Status = "Submitted" }, _userId);
        await _sut.ApproveAsync(a2.Id, new TransitionAsBuiltStatusRequest { Status = "Approved" }, _userId);

        var list = await _sut.ListAsync(new AsBuiltDocumentListParams { DesignProjectId = _projectId, OpenOnly = true });
        Assert.Single(list.Items);
        Assert.Equal(a1.Id, list.Items[0].Id);
    }

    [Fact]
    public async Task ListAsync_search_matches_title_or_code()
    {
        await _sut.CreateAsync(Req("Ban ve kien truc"), _userId);
        await _sut.CreateAsync(Req("Bao cao thi nghiem"), _userId);

        var byTitle = await _sut.ListAsync(new AsBuiltDocumentListParams { DesignProjectId = _projectId, Search = "kien truc" });
        Assert.Single(byTitle.Items);

        var byCode = await _sut.ListAsync(new AsBuiltDocumentListParams { DesignProjectId = _projectId, Search = "AB-002" });
        Assert.Single(byCode.Items);
    }

    [Fact]
    public async Task ListAsync_applies_requested_sort()
    {
        await _sut.CreateAsync(Req("Zulu"), _userId);
        await _sut.CreateAsync(Req("Alpha"), _userId);

        var list = await _sut.ListAsync(new AsBuiltDocumentListParams
        {
            DesignProjectId = _projectId,
            SortBy = "title",
            SortDirection = "asc",
        });

        Assert.Equal(new[] { "Alpha", "Zulu" }, list.Items.Select(item => item.Title));
    }

    [Fact]
    public async Task ExportAsync_returns_all_filtered_rows_without_paging()
    {
        await _sut.CreateAsync(Req("Drawing one"), _userId);
        await _sut.CreateAsync(Req("Drawing two"), _userId);
        await _sut.CreateAsync(Req("Report", "TestReport"), _userId);

        var rows = await _sut.ExportAsync(new AsBuiltDocumentListParams
        {
            DesignProjectId = _projectId,
            Category = "Drawing",
            Page = 2,
            PageSize = 1,
        });

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal("Drawing", row.Category));
    }

    public void Dispose() => _db.Dispose();
}
