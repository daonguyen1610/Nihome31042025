using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Unit coverage for the NIH-116 Shop Drawing workflow: per-discipline
/// code allocation, status state-machine enforcement (incl. Released
/// being reachable only via the NIH-118 IFC flow), and cleanup of rejected
/// drawings with partial-success reporting.
/// </summary>
public class ShopDrawingServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ShopDrawingService _sut;
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly string _contentRoot;
    private readonly int _userId;
    private readonly int _projectId;
    private readonly int _operationalProjectId;

    public ShopDrawingServiceTests()
    {
        _db = DbContextFactory.Create();
        _contentRoot = Path.Combine(Path.GetTempPath(), $"nihome-shop-drawing-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_contentRoot);
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(item => item.ContentRootPath).Returns(_contentRoot);
        _sut = new ShopDrawingService(
            _db,
            NullLogger<ShopDrawingService>.Instance,
            _projectDocuments.Object,
            environment.Object);
        _projectDocuments.Setup(staging => staging.StageExistingManagedFileDeleteAsync(
                It.IsAny<int>(), It.IsAny<ProjectDocumentSourceModule>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000060",
            FullName = "Shop Tester",
            Email = "shop.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);

        _db.MasterDataOptions.AddRange(
            new MasterDataOption { Category = "design_discipline", Code = "architecture", Name = "Kiến trúc", IsActive = true, SortOrder = 1 },
            new MasterDataOption { Category = "design_discipline", Code = "structure", Name = "Kết cấu", IsActive = true, SortOrder = 2 },
            new MasterDataOption { Category = "design_discipline", Code = "mep", Name = "MEP", IsActive = true, SortOrder = 3 },
            new MasterDataOption { Category = "design_discipline", Code = "interior", Name = "Nội thất", IsActive = true, SortOrder = 4 }
        );

        var customer = new Customer { Name = "ShopCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();

        var operationalProject = new OperationalProject
        {
            Code = "OP-SHOP",
            Name = "Shop operational project",
            CustomerId = customer.Id,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();

        var project = new DesignProject
        {
            OperationalProjectId = operationalProject.Id,
            ProjectCode = "DP-2026-SD-TEST",
            Name = "Shop drawing fixture",
            CustomerId = customer.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        _db.DesignProjects.Add(project);
        _db.SaveChanges();

        _userId = user.Id;
        _projectId = project.Id;
        _operationalProjectId = operationalProject.Id;
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_contentRoot)) Directory.Delete(_contentRoot, recursive: true);
    }

    private CreateShopDrawingRequest ValidCreate(
        string? title = null,
        string discipline = "architecture",
        string constructionItem = "Móng cọc",
        int? projectId = null) => new()
        {
            DesignProjectId = projectId ?? _projectId,
            DisciplineCode = discipline,
            ConstructionItem = constructionItem,
            Title = title ?? "Test drawing",
        };

    // ---------------- Create ----------------

    [Fact]
    public async Task CreateAsync_HappyPath_AllocatesPrefixedCode()
    {
        var resp = await _sut.CreateAsync(ValidCreate(), _userId);
        Assert.StartsWith("KT-SD-", resp.DrawingCode);
        Assert.EndsWith("-001", resp.DrawingCode);
        Assert.Equal("Drafting", resp.Status);
        Assert.Equal("Móng cọc", resp.ConstructionItem);
    }

    [Fact]
    public async Task CreateAsync_SequentialCodesPerDiscipline()
    {
        var a = await _sut.CreateAsync(ValidCreate(title: "A", discipline: "architecture"), _userId);
        var b = await _sut.CreateAsync(ValidCreate(title: "B", discipline: "architecture"), _userId);
        var s = await _sut.CreateAsync(ValidCreate(title: "S", discipline: "structure"), _userId);
        var m = await _sut.CreateAsync(ValidCreate(title: "M", discipline: "mep"), _userId);
        var i = await _sut.CreateAsync(ValidCreate(title: "I", discipline: "interior"), _userId);
        Assert.EndsWith("-001", a.DrawingCode);
        Assert.EndsWith("-002", b.DrawingCode);
        Assert.EndsWith("-001", s.DrawingCode);
        Assert.StartsWith("KC-SD-", s.DrawingCode);
        Assert.StartsWith("MEP-SD-", m.DrawingCode);
        Assert.StartsWith("NT-SD-", i.DrawingCode);
    }

    [Fact]
    public async Task ListAsync_AccessibleDisciplines_FiltersItemsCountsAndTotal()
    {
        await _sut.CreateAsync(ValidCreate(title: "Architecture", discipline: "architecture"), _userId);
        await _sut.CreateAsync(ValidCreate(title: "Structure", discipline: "structure"), _userId);

        var result = await _sut.ListAsync(
            new ShopDrawingListParams { DesignProjectId = _projectId },
            accessibleDisciplines: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "architecture" });

        var item = Assert.Single(result.Items);
        Assert.Equal("architecture", item.DisciplineCode);
        Assert.Equal(1, result.Total);
        Assert.Equal(1, result.StatusCounts[nameof(ShopDrawingStatus.Drafting)]);
    }

    [Fact]
    public async Task CreateAsync_MissingTitle_Throws()
    {
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.CreateAsync(ValidCreate(title: "   "), _userId));
    }

    [Fact]
    public async Task CreateAsync_MissingConstructionItem_Throws()
    {
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.CreateAsync(ValidCreate(constructionItem: "  "), _userId));
    }

    [Fact]
    public async Task CreateAsync_UnknownDiscipline_Throws()
    {
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.CreateAsync(ValidCreate(discipline: "not-a-discipline"), _userId));
    }

    [Fact]
    public async Task CreateAsync_ProjectNotInShopStage_Throws()
    {
        var dp = await _db.DesignProjects.FirstAsync(x => x.Id == _projectId);
        dp.CurrentStage = DesignProjectStage.BasicDesign;
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.CreateAsync(ValidCreate(), _userId));
    }

    // ---------------- Transition state machine ----------------

    [Fact]
    public async Task TransitionStatus_InvalidJump_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        // Drafting → Approved is not allowed; must go via InReview.
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.TransitionStatusAsync(created.Id,
                new TransitionShopDrawingStatusRequest { Status = "Approved" }, _userId));
    }

    [Fact]
    public async Task TransitionStatus_HappyPath_ToPendingIfc()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await Transition(created.Id, "InReview");
        await Transition(created.Id, "Approved");
        var queued = await Transition(created.Id, "PendingIfc");
        Assert.Equal("PendingIfc", queued!.Status);
    }

    [Fact]
    public async Task TransitionStatus_KeepsTheFirstApprovalDate()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        async Task<DateTime?> ApprovedAtAfter(string status)
        {
            await Transition(created.Id, status);
            return (await _db.ShopDrawings.FindAsync(created.Id))!.ApprovedAt;
        }

        Assert.Null(await ApprovedAtAfter("InReview"));
        var approvedAt = await ApprovedAtAfter("Approved");
        Assert.NotNull(approvedAt);
        await ApprovedAtAfter("PendingIfc");
        Assert.Equal(approvedAt, await ApprovedAtAfter("Approved"));
    }

    [Fact]
    public async Task TransitionStatus_CanBounceBackFromInReviewToDrafting()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await Transition(created.Id, "InReview");
        var back = await Transition(created.Id, "Drafting");
        Assert.Equal("Drafting", back!.Status);
    }

    [Fact]
    public async Task TransitionStatus_Released_NotReachable_Via_StatusEndpoint()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await Transition(created.Id, "InReview");
        await Transition(created.Id, "Approved");
        await Transition(created.Id, "PendingIfc");
        // Released is reserved for the NIH-118 IFC release flow.
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.TransitionStatusAsync(created.Id,
                new TransitionShopDrawingStatusRequest { Status = "Released" }, _userId));
    }

    [Fact]
    public async Task TransitionStatus_RejectedIsTerminal()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await Transition(created.Id, "Rejected");
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.TransitionStatusAsync(created.Id,
                new TransitionShopDrawingStatusRequest { Status = "Drafting" }, _userId));
    }

    // ---------------- Delete + guard ----------------

    [Fact]
    public async Task UpdateAndTransition_AfterShopStage_Throw()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var project = await _db.DesignProjects.FindAsync(_projectId);
        project!.CurrentStage = DesignProjectStage.Completed;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.UpdateAsync(created.Id, new UpdateShopDrawingRequest
            {
                DisciplineCode = created.DisciplineCode,
                ConstructionItem = created.ConstructionItem,
                Title = created.Title,
            }, _userId));
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.TransitionStatusAsync(created.Id,
                new TransitionShopDrawingStatusRequest { Status = "InReview" }, _userId));
    }

    [Theory]
    [InlineData(ShopDrawingStatus.Approved)]
    [InlineData(ShopDrawingStatus.PendingIfc)]
    public async Task UploadFileAsync_FirstFileClearsApproval(ShopDrawingStatus status)
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var record = await _db.ShopDrawings.SingleAsync(item => item.Id == created.Id);
        Assert.Null(record.FilePath);
        record.Status = status;
        record.ApprovedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var uploaded = await _sut.UploadFileAsync(created.Id, FormFile("first", "first.pdf"), _userId);

        Assert.Equal("Drafting", uploaded!.Status);
        Assert.Null(await _db.ShopDrawings.AsNoTracking().Where(item => item.Id == created.Id)
            .Select(item => item.ApprovedAt).SingleAsync());
    }

    [Fact]
    public async Task UploadFileAsync_Replacement_CleansTheReplacedFile()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var first = await _sut.UploadFileAsync(created.Id, FormFile("first", "first.pdf"), _userId);
        var firstPath = ManagedPath(first!.FilePath!);
        Assert.True(File.Exists(firstPath));

        var replacement = await _sut.UploadFileAsync(created.Id, FormFile("second", "second.pdf"), _userId);
        var replacementPath = ManagedPath(replacement!.FilePath!);
        Assert.False(File.Exists(firstPath));
        Assert.True(File.Exists(replacementPath));

        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _operationalProjectId, ProjectDocumentSourceModule.Design, nameof(ShopDrawing), "file",
            created.Id, first.FilePath!, _userId, It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            _operationalProjectId, ProjectDocumentCategory.DesignShopDrawing, ProjectDocumentSourceModule.Design,
            nameof(ShopDrawing), "file", created.Id, replacement.FilePath!, "second.pdf",
            It.IsAny<int?>(), It.IsAny<int?>(), _userId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UploadFileAsync_ACancelledDrawing_IsRefused()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        (await _db.ShopDrawings.FindAsync(created.Id))!.Status = ShopDrawingStatus.Cancelled;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.UploadFileAsync(created.Id, FormFile("late", "late.pdf"), _userId));
    }

    [Fact]
    public async Task UploadFileAsync_ProjectOutsideShopStage_IsRejected()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var project = await _db.DesignProjects.FindAsync(_projectId);
        project!.CurrentStage = DesignProjectStage.Completed;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.UploadFileAsync(created.Id, FormFile("blocked", "blocked.pdf"), _userId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UploadFileAsync_ReleasedIfc_PreservesOriginalFile(bool releasedStatus)
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var original = await _sut.UploadFileAsync(created.Id, FormFile("issued-content", "issued.pdf"), _userId);
        var entity = await _db.ShopDrawings.SingleAsync(x => x.Id == created.Id);
        if (releasedStatus) entity.Status = ShopDrawingStatus.Released;
        else _db.IfcReleaseItems.Add(new IfcReleaseItem
        {
            ShopDrawingId = entity.Id,
            IfcRelease = new IfcRelease
            {
                DesignProjectId = _projectId,
                ReleaseNumber = "IFC-MONG-F1",
                Status = IfcReleaseStatus.Released,
                ReleaseDate = DateTime.UtcNow,
            },
        });
        await _db.SaveChangesAsync();
        var path = Path.Combine(_contentRoot, "wwwroot", original!.FilePath!.TrimStart('/'));
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.UploadFileAsync(created.Id, FormFile("unissued-change", "replacement.pdf"), _userId));
        Assert.Equal("issued-content", await File.ReadAllTextAsync(path));
        Assert.Equal(original.FilePath, entity.FilePath);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public async Task UploadFileAsync_ConcurrentRelease_RejectsStaleUploadAndKeepsIssuedFile()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var original = await _sut.UploadFileAsync(created.Id, FormFile("issued-content", "issued.pdf"), _userId);
        await using var stale = new AppDbContext((DbContextOptions<AppDbContext>)_db.GetService<IDbContextOptions>());
        await stale.ShopDrawings.Include(x => x.DesignProject).SingleAsync(x => x.Id == created.Id);
        var entity = await _db.ShopDrawings.SingleAsync(x => x.Id == created.Id);
        entity.Status = ShopDrawingStatus.Released;
        await _db.SaveChangesAsync();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(x => x.ContentRootPath).Returns(_contentRoot);
        var service = new ShopDrawingService(stale, NullLogger<ShopDrawingService>.Instance, _projectDocuments.Object, environment.Object);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            service.UploadFileAsync(created.Id, FormFile("stale", "stale.pdf"), _userId));
        Assert.Equal("issued-content", await File.ReadAllTextAsync(ManagedPath(original!.FilePath!)));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(ManagedPath(original.FilePath!))!));
    }

    [Fact]
    public async Task Release_ConcurrentFileReplacement_RejectsStaleDrawing()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await using var release = new AppDbContext((DbContextOptions<AppDbContext>)_db.GetService<IDbContextOptions>());
        var stale = await release.ShopDrawings.SingleAsync(x => x.Id == created.Id);
        await _sut.UploadFileAsync(created.Id, FormFile("new-content", "new.pdf"), _userId);
        stale.Status = ShopDrawingStatus.Released;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => release.SaveChangesAsync());
    }

    // ---------------- Bulk delete ----------------

    // ---------------- Update ----------------

    [Fact]
    public async Task UpdateAsync_ChangingDisciplineAfterReview_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await Transition(created.Id, "InReview");
        await Assert.ThrowsAsync<ShopDrawingOperationException>(() =>
            _sut.UpdateAsync(created.Id, new UpdateShopDrawingRequest
            {
                DisciplineCode = "structure",
                ConstructionItem = created.ConstructionItem,
                Title = created.Title,
            }, _userId));
    }

    private string ManagedPath(string relativePath) =>
        Path.Combine(_contentRoot, "wwwroot", relativePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    private static FormFile FormFile(string content, string fileName)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(content);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf",
        };
    }

    [Fact]
    public async Task UpdateAsync_ChangingDisciplineWhileDrafting_ReallocatesCode()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var updated = await _sut.UpdateAsync(created.Id, new UpdateShopDrawingRequest
        {
            DisciplineCode = "structure",
            ConstructionItem = "Móng cọc",
            Title = "Repurposed drawing",
        }, _userId);
        Assert.NotNull(updated);
        Assert.StartsWith("KC-SD-", updated!.DrawingCode);
    }

    // ---------------- List roll-up ----------------

    [Fact]
    public async Task List_ReturnsStatusCounts_MatchingScope()
    {
        await _sut.CreateAsync(ValidCreate(title: "d1"), _userId);
        var r2 = await _sut.CreateAsync(ValidCreate(title: "d2"), _userId);
        await Transition(r2.Id, "InReview");

        var page = await _sut.ListAsync(new ShopDrawingListParams { DesignProjectId = _projectId });
        Assert.Equal(1, page.StatusCounts["Drafting"]);
        Assert.Equal(1, page.StatusCounts["InReview"]);
    }

    [Fact]
    public async Task List_CountsEveryStatusUnderTheActiveFilters()
    {
        await _sut.CreateAsync(ValidCreate(title: "Slab draft"), _userId);
        var sent = await _sut.CreateAsync(ValidCreate(title: "Slab sent"), _userId);
        await Transition(sent.Id, "InReview");
        await _sut.CreateAsync(ValidCreate(title: "Column draft"), _userId);

        var page = await _sut.ListAsync(new ShopDrawingListParams
        {
            DesignProjectId = _projectId,
            Search = "Slab",
            Status = "InReview",
        });

        Assert.Equal("Slab sent", Assert.Single(page.Items).Title);
        Assert.Equal(1, page.StatusCounts["Drafting"]);
        Assert.Equal(1, page.StatusCounts["InReview"]);
    }

    // ---------------- helpers ----------------

    private Task<ShopDrawingResponse?> Transition(int id, string status) =>
        _sut.TransitionStatusAsync(id,
            new TransitionShopDrawingStatusRequest { Status = status }, _userId);
}
