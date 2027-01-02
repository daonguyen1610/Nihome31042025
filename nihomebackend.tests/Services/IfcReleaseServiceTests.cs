using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Moq;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Unit coverage for the NIH-118 IFC Release workflow: header CRUD +
/// draft guards, item / recipient management, atomic release flipping
/// shop drawings to Released, cancel semantics, and per-recipient
/// acknowledgement tracking after release.
/// </summary>
public class IfcReleaseServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly IfcReleaseService _sut;
    private readonly int _userId;
    private readonly int _designManagerId;
    private readonly int _projectManagerId;
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly int _projectId;
    private readonly int _approvedShopId;
    private readonly int _pendingIfcShopId;
    private readonly int _draftingShopId;
    private readonly Mock<IShopDrawingService> _drawingFiles = new();
    private readonly List<string> _temporaryFiles = [];

    public IfcReleaseServiceTests()
    {
        _db = DbContextFactory.Create();
        _permissions.Setup(item => item.FilterByRolePermissionsAsync(It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, IReadOnlyCollection<string> _, CancellationToken _) =>
                ids.ToHashSet());
        _permissions.Setup(item => item.FilterByApproverRuleAsync(It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<NihomeBackend.Models.Rbac.ApproverRule>(), It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, NihomeBackend.Models.Rbac.ApproverRule _,
                IReadOnlyCollection<string> _, CancellationToken _) => ids.ToHashSet());
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new Microsoft.AspNetCore.Http.HostString("nihome.test");
        var notifications = Mock.Of<INotificationService>();
        _sut = new IfcReleaseService(_db, NullLogger<IfcReleaseService>.Instance, shopDrawings: _drawingFiles.Object,
            permissions: _permissions.Object,
            approvalEmails: new IfcReleaseEmails(_db,
                new ApprovalEmailService(_db, Mock.Of<IEmailService>(), notifications, NullLogger<ApprovalEmailService>.Instance),
                Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>(a => a.HttpContext == http),
                NullLogger<IfcReleaseEmails>.Instance));

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000080",
            FullName = "IFC Tester",
            Email = "ifc.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        var designManager = Staff("0900000082", "Lê Thị Chủ Nhiệm", "ifc.manager@example.com");
        var projectManager = Staff("0900000083", "Trần Văn PM", "ifc.pm@example.com");
        _db.Users.AddRange(user, designManager, projectManager);
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = ApprovalDecisionRules.IfcModule,
            Action = ApprovalDecisionRules.IfcAction,
            Name = "Phát hành IFC",
            StepsJson = """
                [{"order":1,"name":"Chủ nhiệm kiểm tra","approverRoles":["DESIGN_MANAGER"],"slaHours":24},
                 {"order":2,"name":"PM phê duyệt","approverRoles":["PM"],"slaHours":24}]
                """,
        });

        _db.MasterDataOptions.AddRange(
            new MasterDataOption { Category = "design_discipline", Code = "architecture", Name = "Kiến trúc", IsActive = true, SortOrder = 1 },
            new MasterDataOption { Category = "ifc_recipient_type", Code = "main-contractor", Name = "Nhà thầu chính", IsActive = true, SortOrder = 1 },
            new MasterDataOption { Category = "ifc_recipient_type", Code = "supervisor", Name = "Giám sát", IsActive = true, SortOrder = 2 },
            new MasterDataOption { Category = "ifc_recipient_type", Code = "client", Name = "Chủ đầu tư", IsActive = true, SortOrder = 3 }
        );

        var customer = new Customer { Name = "IfcCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();

        var operationalProject = new OperationalProject
        {
            Code = "OP-IFC-TEST",
            Name = "IFC operational project",
            CustomerId = customer.Id,
            ProjectManagerUserId = projectManager.Id,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();

        var project = new DesignProject
        {
            OperationalProjectId = operationalProject.Id,
            ProjectCode = "DP-2026-IFC-TEST",
            Name = "IFC fixture",
            CustomerId = customer.Id,
            ProjectManagerUserId = designManager.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        _db.DesignProjects.Add(project);
        _db.SaveChanges();

        var approved = new ShopDrawing
        {
            DesignProjectId = project.Id,
            DisciplineCode = "architecture",
            ConstructionItem = "Móng cọc",
            DrawingCode = "KT-SD-001",
            Title = "approved fixture",
            Status = ShopDrawingStatus.Approved,
        };
        var pendingIfc = new ShopDrawing
        {
            DesignProjectId = project.Id,
            DisciplineCode = "architecture",
            ConstructionItem = "Móng cọc",
            DrawingCode = "KT-SD-002",
            Title = "pending ifc fixture",
            Status = ShopDrawingStatus.PendingIfc,
        };
        var drafting = new ShopDrawing
        {
            DesignProjectId = project.Id,
            DisciplineCode = "architecture",
            ConstructionItem = "Móng cọc",
            DrawingCode = "KT-SD-003",
            Title = "drafting fixture",
            Status = ShopDrawingStatus.Drafting,
        };
        _db.ShopDrawings.AddRange(approved, pendingIfc, drafting);
        _db.SaveChanges();
        var approvedDocument = ReviewDocument(operationalProject.Id, approved.Id, "approved");
        var pendingDocument = ReviewDocument(operationalProject.Id, pendingIfc.Id, "pending-ifc");
        var acceptance = ReviewDocument(operationalProject.Id, approved.Id, "signed-bb-02");
        _db.ProjectDocuments.AddRange(approvedDocument, pendingDocument, acceptance);
        _db.SaveChanges();
        _db.DesignReviews.Add(new DesignReview
        {
            DesignProjectId = project.Id,
            Stage = DesignReviewStage.ShopDrawing,
            RevisionNumber = 1,
            Title = "Shop Drawing client approval",
            Status = DesignReviewStatus.ClientApproved,
            ClientAcceptanceDocumentId = acceptance.Id,
            ClientAcceptanceSignedBy = "Đại diện chủ đầu tư",
            ClientAcceptanceSignedAt = DateTime.UtcNow,
            DesignManagerUserId = user.Id,
            CreatedByUserId = user.Id,
            UpdatedByUserId = user.Id,
            Documents = new[] { approvedDocument, pendingDocument }.Select(document => new DesignReviewDocument
            {
                ProjectDocumentId = document.Id,
                SourceEntityTypeSnapshot = nameof(ShopDrawing),
                SourceRecordIdSnapshot = document.SourceRecordId!.Value,
                Sha256Snapshot = document.Sha256,
            }).ToList(),
        });
        _db.SaveChanges();

        _userId = user.Id;
        _designManagerId = designManager.Id;
        _projectManagerId = projectManager.Id;
        _projectId = project.Id;
        _approvedShopId = approved.Id;
        _pendingIfcShopId = pendingIfc.Id;
        _draftingShopId = drafting.Id;
    }

    private static ApplicationUser Staff(string phone, string name, string email) => new()
    {
        PhoneNumber = phone,
        FullName = name,
        Email = email,
        Role = UserRole.USER,
        IsActive = true,
        PasswordHash = "x",
    };

    private Task<IfcReleaseResponse> SubmitAsync(int id, IfcReleaseService? service = null) =>
        (service ?? _sut).SubmitAsync(id,
            new SubmitIfcReleaseRequest { ApproverUserIds = [_designManagerId, _projectManagerId] }, _userId);

    private Task<IfcReleaseResponse> ApproveAsync(int id, int holder, IfcReleaseService? service = null) =>
        (service ?? _sut).ApproveAsync(id, new IfcReleaseDecisionRequest(), holder, holder);

    /// <summary>The preparer sends the packet, Chủ nhiệm checks it and the PM approves it.</summary>
    private async Task<IfcReleaseResponse> ReleaseAsync(int id, IfcReleaseService? service = null)
    {
        await SubmitAsync(id, service);
        await ApproveAsync(id, _designManagerId, service);
        return await ApproveAsync(id, _projectManagerId, service);
    }

    private static async Task<IfcReleaseOperationException> RefusedAsync(string code, Func<Task> act)
    {
        var error = await Assert.ThrowsAsync<IfcReleaseOperationException>(act);
        Assert.Equal(code, error.Code);
        return error;
    }

    public void Dispose()
    {
        _db.Dispose();
        foreach (var path in _temporaryFiles) File.Delete(path);
    }

    [Fact]
    public async Task ReleaseAsync_OnlySupplementApproved_RejectsBeforeLockingPrimaryDrawing()
    {
        await AddPrimaryFileAsync(includeInReview: false);
        var release = await FullDraftAsync();
        var error = await Assert.ThrowsAsync<IfcReleaseOperationException>(() => ReleaseAsync(release.Id));
        Assert.Equal("IFC_PRIMARY_FILE_NOT_APPROVED", error.Code);
        Assert.Equal("KT-SD-001", error.DrawingCode);
        Assert.Contains("tệp chính", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(IfcReleaseStatus.Draft, (await _db.IfcReleases.SingleAsync(x => x.Id == release.Id)).Status);
        Assert.Equal(ShopDrawingStatus.Approved, (await _db.ShopDrawings.FindAsync(_approvedShopId))!.Status);
        Assert.Null((await _db.IfcReleaseItems.SingleAsync(x => x.IfcReleaseId == release.Id)).ReleasedFileSha256);
    }

    [Fact]
    public async Task ReleaseAsync_SupplementFirst_SelectsApprovedPrimaryBytes()
    {
        var primaryHash = await AddPrimaryFileAsync(includeInReview: true);
        var release = await FullDraftAsync();
        await ReleaseAsync(release.Id);
        Assert.Equal(primaryHash, (await _db.IfcReleaseItems.SingleAsync(x => x.IfcReleaseId == release.Id)).ReleasedFileSha256);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReleaseAsync_PrimaryUnavailable_RejectsWithoutChangingWorkflow(bool removedAfterResolution)
    {
        await AddPrimaryFileAsync(includeInReview: true);
        if (removedAfterResolution) File.Delete(_temporaryFiles.Single());
        else _drawingFiles.Setup(x => x.ResolvePrimaryContent(It.Is<ShopDrawing>(drawing => drawing.Id == _approvedShopId)))
            .Returns((ManagedDocumentContent?)null);
        var release = await FullDraftAsync();
        var error = await Assert.ThrowsAsync<IfcReleaseOperationException>(() => ReleaseAsync(release.Id));
        Assert.Equal("IFC_PRIMARY_FILE_UNAVAILABLE", error.Code);
        Assert.Equal("KT-SD-001", error.DrawingCode);
        Assert.Equal(IfcReleaseStatus.Draft, (await _db.IfcReleases.FindAsync(release.Id))!.Status);
        Assert.Equal(ShopDrawingStatus.Approved, (await _db.ShopDrawings.FindAsync(_approvedShopId))!.Status);
    }

    [Fact]
    public async Task ReleaseAsync_LaterPrimaryNotApproved_LeavesWholePacketUnchanged()
    {
        await AddPrimaryFileAsync(includeInReview: true);
        var pending = (await _db.ShopDrawings.FindAsync(_pendingIfcShopId))!;
        pending.FilePath = "/files/design/shop/NICON-pending-ket-cau.pdf";
        _drawingFiles.Setup(x => x.ResolvePrimaryContent(It.Is<ShopDrawing>(drawing => drawing.Id == _pendingIfcShopId)))
            .Returns(new ManagedDocumentContent(_temporaryFiles.Single(), "NICON-pending-ket-cau.pdf", "application/pdf"));
        await _db.SaveChangesAsync();
        var release = await FullDraftAsync();
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest { ShopDrawingIds = [_pendingIfcShopId] }, _userId);
        var error = await Assert.ThrowsAsync<IfcReleaseOperationException>(() => ReleaseAsync(release.Id));
        Assert.Equal("IFC_PRIMARY_FILE_NOT_APPROVED", error.Code);
        Assert.Equal(pending.DrawingCode, error.DrawingCode);
        var stored = (await _db.IfcReleases.FindAsync(release.Id))!;
        Assert.Equal(IfcReleaseStatus.Draft, stored.Status);
        Assert.Null(stored.ReleaseDate);
        Assert.All(await _db.IfcReleaseItems.Where(x => x.IfcReleaseId == release.Id).ToListAsync(), x => Assert.Null(x.ReleasedFileSha256));
        Assert.Equal(ShopDrawingStatus.Approved, (await _db.ShopDrawings.FindAsync(_approvedShopId))!.Status);
        Assert.Equal(ShopDrawingStatus.PendingIfc, pending.Status);
    }

    private async Task<IfcReleaseResponse> FullDraftAsync()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest { ShopDrawingIds = [_approvedShopId] }, _userId);
        return await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "NICON – Giám sát kết cấu",
            RecipientTypeCode = "supervisor",
        }, _userId);
    }

    private async Task<string> AddPrimaryFileAsync(bool includeInReview)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nicon-ifc-primary-{Guid.NewGuid():N}.pdf");
        _temporaryFiles.Add(path);
        var bytes = System.Text.Encoding.UTF8.GetBytes("NICON – Bản vẽ kết cấu chính A");
        await File.WriteAllBytesAsync(path, bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var drawing = await _db.ShopDrawings.FindAsync(_approvedShopId);
        drawing!.FilePath = $"/files/design/shop/{Path.GetFileName(path)}";
        _drawingFiles.Setup(x => x.ResolvePrimaryContent(It.Is<ShopDrawing>(drawing => drawing.Id == _approvedShopId)))
            .Returns(new ManagedDocumentContent(path, "NICON-ban-ve-ket-cau.pdf", "application/pdf"));
        if (includeInReview)
        {
            var project = await _db.DesignProjects.FindAsync(_projectId);
            var primary = ReviewDocument(project!.OperationalProjectId!.Value, _approvedShopId, "primary-A");
            primary.LocalPath = drawing.FilePath;
            primary.Sha256 = hash;
            var review = await _db.DesignReviews.Include(x => x.Documents).SingleAsync();
            review.Documents.Add(new DesignReviewDocument
            {
                ProjectDocument = primary,
                SourceEntityTypeSnapshot = nameof(ShopDrawing),
                SourceRecordIdSnapshot = _approvedShopId,
                Sha256Snapshot = hash,
            });
        }
        await _db.SaveChangesAsync();
        return hash;
    }

    private CreateIfcReleaseRequest ValidCreate(string title = "Fixture release") => new()
    {
        DesignProjectId = _projectId,
        Title = title,
    };

    private static ProjectDocument ReviewDocument(int operationalProjectId, int shopDrawingId, string suffix) => new()
    {
        OperationalProjectId = operationalProjectId,
        Category = ProjectDocumentCategory.DesignShopDrawing,
        SourceModule = ProjectDocumentSourceModule.Design,
        SourceEntityType = nameof(ShopDrawing),
        SourceRecordId = shopDrawingId,
        LocalPath = $"/files/project-documents/shop-{suffix}.pdf",
        OriginalFileName = $"shop-{suffix}.pdf",
        ContentType = "application/pdf",
        Sha256 = new string(suffix[0], 64),
        SyncStatus = ProjectDocumentSyncStatus.Synced,
    };

    // ---------------- Create ----------------

    [Fact]
    public async Task CreateAsync_HappyPath_AllocatesReleaseNumber_AsDraft()
    {
        var resp = await _sut.CreateAsync(ValidCreate(), _userId);
        Assert.StartsWith("IFC-", resp.ReleaseNumber);
        Assert.EndsWith("-001", resp.ReleaseNumber);
        Assert.Equal("Draft", resp.Status);
    }

    [Fact]
    public async Task CreateAsync_ProjectNotAtShopStage_Throws()
    {
        var dp = await _db.DesignProjects.FirstAsync(x => x.Id == _projectId);
        dp.CurrentStage = DesignProjectStage.BasicDesign;
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() =>
            _sut.CreateAsync(ValidCreate(), _userId));
    }

    // ---------------- Items ----------------

    [Fact]
    public async Task AddItems_ApprovedDrawing_Succeeds()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        var updated = await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        Assert.Single(updated.Items);
        Assert.Equal(_approvedShopId, updated.Items[0].ShopDrawingId);
    }

    [Fact]
    public async Task AddItems_DraftingDrawing_Throws()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() =>
            _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
            {
                ShopDrawingIds = new List<int> { _draftingShopId },
            }, _userId));
    }

    [Fact]
    public async Task AddItems_DuplicateIsIdempotent()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        var again = await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        Assert.Single(again.Items);
    }

    [Fact]
    public async Task RemoveItem_Succeeds_WhileDraft()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        var full = (await _sut.GetAsync(release.Id))!;
        var updated = await _sut.RemoveItemAsync(release.Id, full.Items[0].Id, _userId);
        Assert.Empty(updated.Items);
    }

    // ---------------- Recipients ----------------

    [Fact]
    public async Task AddRecipient_UnknownType_Throws()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() =>
            _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
            {
                Name = "X",
                RecipientTypeCode = "not-a-type",
            }, _userId));
    }

    [Fact]
    public async Task AddRecipient_HappyPath_Succeeds()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        var updated = await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "ABC Corp",
            RecipientTypeCode = "main-contractor",
        }, _userId);
        Assert.Single(updated.Recipients);
        Assert.False(updated.Recipients[0].IsAcknowledged);
    }

    // ---------------- Release ----------------

    [Fact]
    public async Task ReleaseAsync_HappyPath_FlipsDrawingsAndLocksHeader()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId, _pendingIfcShopId },
        }, _userId);
        await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "ABC",
            RecipientTypeCode = "main-contractor",
        }, _userId);

        var released = await ReleaseAsync(release.Id);
        Assert.Equal("Released", released.Status);
        Assert.NotNull(released.ReleaseDate);
        // The PM's approval issues the packet, not the person who prepared it.
        Assert.Equal(_projectManagerId, released.IssuedByUserId);
        Assert.NotNull((await _db.IfcReleases.FindAsync(release.Id))!.ApprovalStepsJson);

        var approvedDrawing = await _db.ShopDrawings.FindAsync(_approvedShopId);
        var pendingDrawing = await _db.ShopDrawings.FindAsync(_pendingIfcShopId);
        Assert.Equal(ShopDrawingStatus.Released, approvedDrawing!.Status);
        Assert.Equal(ShopDrawingStatus.Released, pendingDrawing!.Status);
    }

    [Fact]
    public async Task ReleaseAsync_NotifiesProcurementRecipientsWhereToReceiveIt()
    {
        var buyer = new ApplicationUser
        {
            PhoneNumber = "0900000081",
            FullName = "Cung ứng IFC",
            Email = "ifc.buyer@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(buyer);
        var operationalProjectId = _db.DesignProjects.Single(item => item.Id == _projectId).OperationalProjectId!.Value;
        _db.SaveChanges();
        _db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = operationalProjectId,
            UserId = buyer.Id,
            Position = "Cung ứng",
            StartedAt = DateTime.UtcNow.AddDays(-1),
        });
        _db.SaveChanges();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.HasAsync(buyer.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var notifications = new Mock<INotificationService>();
        var service = new IfcReleaseService(_db, NullLogger<IfcReleaseService>.Instance,
            new ProcurementIfcService(_db, permissions.Object), _drawingFiles.Object, notifications.Object,
            _permissions.Object);
        var release = await service.CreateAsync(ValidCreate(), _userId);
        await service.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest { ShopDrawingIds = [_approvedShopId] }, _userId);
        await service.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "Cung ứng IFC",
            RecipientUserId = buyer.Id,
            RecipientTypeCode = "main-contractor",
        }, _userId);

        var released = await ReleaseAsync(release.Id, service);

        notifications.Verify(item => item.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { buyer.Id })),
            IfcReleaseService.ReleasedTemplateCode,
            It.Is<IDictionary<string, string>>(data =>
                data["releaseNumber"] == released.ReleaseNumber && data["projectCode"] == "DP-2026-IFC-TEST" &&
                data["drawingCount"] == "1"),
            "IfcRelease", release.Id,
            $"/admin/procurement-control?projectId={operationalProjectId}&tab=ifc", "vi"), Times.Once);
    }

    [Fact]
    public async Task ReleaseAsync_WithoutItems_Throws()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "ABC",
            RecipientTypeCode = "main-contractor",
        }, _userId);
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() =>
            ReleaseAsync(release.Id));
    }

    [Fact]
    public async Task ReleaseAsync_WithoutRecipients_Throws()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() =>
            ReleaseAsync(release.Id));
    }

    [Fact]
    public async Task ReleaseAsync_Twice_Throws()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "ABC",
            RecipientTypeCode = "main-contractor",
        }, _userId);
        await ReleaseAsync(release.Id);
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() =>
            ReleaseAsync(release.Id));
    }

    // ---------------- Acknowledge ----------------

    [Fact]
    public async Task Acknowledge_BeforeRelease_Throws()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "ABC",
            RecipientTypeCode = "main-contractor",
        }, _userId);
        var full = (await _sut.GetAsync(release.Id))!;
        var recipientId = full.Recipients[0].Id;
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() =>
            _sut.AcknowledgeRecipientAsync(release.Id, recipientId,
                new AcknowledgeIfcReleaseRecipientRequest(), _userId));
    }

    [Fact]
    public async Task Acknowledge_AfterRelease_Succeeds()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "ABC",
            RecipientTypeCode = "main-contractor",
        }, _userId);
        var full = (await _sut.GetAsync(release.Id))!;
        var recipientId = full.Recipients[0].Id;
        await ReleaseAsync(release.Id);

        var acked = await _sut.AcknowledgeRecipientAsync(release.Id, recipientId,
            new AcknowledgeIfcReleaseRecipientRequest { AcknowledgementNote = "email confirmed" },
            _userId);
        var recipient = acked.Recipients.First(r => r.Id == recipientId);
        Assert.True(recipient.IsAcknowledged);
        Assert.Equal("email confirmed", recipient.AcknowledgementNote);
    }

    // ---------------- Cancel + delete ----------------

    [Fact]
    public async Task RemoveItemAndRecipient_AfterRelease_Throws()
    {
        var release = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.AddItemsAsync(release.Id, new AddIfcReleaseItemsRequest
        {
            ShopDrawingIds = new List<int> { _approvedShopId },
        }, _userId);
        await _sut.AddRecipientAsync(release.Id, new AddIfcReleaseRecipientRequest
        {
            Name = "ABC",
            RecipientTypeCode = "main-contractor",
        }, _userId);
        var released = await ReleaseAsync(release.Id);

        await Assert.ThrowsAsync<IfcReleaseOperationException>(() => _sut.RemoveItemAsync(
            release.Id, released.Items.Single().Id, _userId));
        await Assert.ThrowsAsync<IfcReleaseOperationException>(() => _sut.RemoveRecipientAsync(
            release.Id, released.Recipients.Single().Id, _userId));
        Assert.NotNull(await _db.IfcReleases.FindAsync(release.Id));
    }

    // ---------------- Approval chain ----------------

    [Fact]
    public async Task Submit_WaitsForChuNhiem_ThenThePm_AndReleasesNothingBeforeTheLastStep()
    {
        var release = await FullDraftAsync();

        var sent = await SubmitAsync(release.Id);
        Assert.Equal("PendingCheck", sent.Status);
        await RefusedAsync("IFC_NOT_YOUR_TURN", () => ApproveAsync(release.Id, _projectManagerId));
        await RefusedAsync("IFC_NOT_YOUR_TURN", () => ApproveAsync(release.Id, _userId));

        var checkedByManager = await ApproveAsync(release.Id, _designManagerId);
        Assert.Equal("PendingApproval", checkedByManager.Status);
        Assert.Null(checkedByManager.ReleaseDate);
        Assert.Equal(ShopDrawingStatus.Approved, (await _db.ShopDrawings.FindAsync(_approvedShopId))!.Status);
    }

    [Fact]
    public async Task Submit_ClientApprovalMissing_IsRefused()
    {
        var release = await FullDraftAsync();
        (await _db.DesignReviews.SingleAsync()).Status = DesignReviewStatus.Draft;
        await _db.SaveChangesAsync();

        await RefusedAsync("IFC_CLIENT_APPROVAL_MISSING", () => SubmitAsync(release.Id));
    }

    [Fact]
    public async Task Submit_DrawingNoLongerReady_NamesIt()
    {
        var release = await FullDraftAsync();
        (await _db.ShopDrawings.FindAsync(_approvedShopId))!.Status = ShopDrawingStatus.Drafting;
        await _db.SaveChangesAsync();

        var error = await RefusedAsync("IFC_DRAWING_NOT_READY", () => SubmitAsync(release.Id));
        Assert.Contains("KT-SD-001", error.Message);
    }

    [Fact]
    public async Task Submit_RecipientWhoCannotReceive_IsRefused()
    {
        var release = await FullDraftAsync();
        (await _db.IfcReleaseRecipients.SingleAsync()).RecipientUserId = _userId;
        await _db.SaveChangesAsync();

        await RefusedAsync("IFC_RECIPIENT_NOT_ELIGIBLE", () => SubmitAsync(release.Id));
    }

    [Fact]
    public async Task Submit_PickedApproverWhoIsInactive_IsRefusedAndThePacketStaysADraft()
    {
        var release = await FullDraftAsync();
        (await _db.Users.FindAsync(_designManagerId))!.IsActive = false;
        await _db.SaveChangesAsync();

        await RefusedAsync("IFC_APPROVER_NOT_CHOSEN", () => SubmitAsync(release.Id));
        Assert.Equal(IfcReleaseStatus.Draft, (await _db.IfcReleases.FindAsync(release.Id))!.Status);
    }

    [Fact]
    public async Task ApprovalEmails_FollowTheChain_ThenTellTheSenderTheOutcome()
    {
        var release = await FullDraftAsync();

        await SubmitAsync(release.Id);
        await ApproveAsync(release.Id, _designManagerId);
        await ApproveAsync(release.Id, _projectManagerId);

        var emails = _db.ApprovalEmails.AsNoTracking().OrderBy(item => item.Id).ToList();
        // Saved for the overdue email, which the worker sends without a request.
        Assert.Equal("https://nihome.test", (await _db.IfcReleases.AsNoTracking().SingleAsync(item => item.Id == release.Id)).LinkOrigin);
        Assert.Equal([IfcReleaseEmails.Requested, IfcReleaseEmails.Requested, IfcReleaseEmails.Released],
            emails.Select(item => item.TemplateCode));
        Assert.Equal([_designManagerId, _projectManagerId, _userId], emails.Select(item => item.ToUserId));
        Assert.Contains("ifc.test@example.com", emails[0].CcEmailsJson);
        Assert.Contains("ifc.pm@example.com", emails[2].CcEmailsJson);
    }

    [Fact]
    public async Task Submit_WithTheRequestEmailSwitchedOff_StillSavesTheSiteAddressForTheOverdueEmail()
    {
        _db.ApprovalEmailTemplates.Single(item => item.Code == IfcReleaseEmails.Requested).Enabled = false;
        await _db.SaveChangesAsync();
        var release = await FullDraftAsync();

        await SubmitAsync(release.Id);

        Assert.Empty(_db.ApprovalEmails.AsNoTracking());
        Assert.Equal("https://nihome.test", (await _db.IfcReleases.AsNoTracking().SingleAsync(item => item.Id == release.Id)).LinkOrigin);
    }

    [Fact]
    public async Task ApprovalEmails_ReturnCarriesTheReason_AndWithdrawCopiesTheHolder()
    {
        var release = await FullDraftAsync();
        await SubmitAsync(release.Id);
        await _sut.ReturnAsync(release.Id, new IfcReleaseDecisionRequest { Reason = "Thiếu bản vẽ móng" },
            _designManagerId, _designManagerId);
        await SubmitAsync(release.Id);
        await _sut.WithdrawAsync(release.Id, new WithdrawIfcReleaseRequest(), _userId);

        var emails = _db.ApprovalEmails.AsNoTracking().OrderBy(item => item.Id).ToList();
        Assert.Equal([IfcReleaseEmails.Requested, IfcReleaseEmails.Returned, IfcReleaseEmails.Requested, IfcReleaseEmails.Withdrawn],
            emails.Select(item => item.TemplateCode));
        Assert.Equal(_userId, emails[1].ToUserId);
        Assert.Contains("Thiếu bản vẽ móng", System.Net.WebUtility.HtmlDecode(emails[1].Body));
        Assert.Equal(_userId, emails[3].ToUserId);
        Assert.Contains("ifc.manager@example.com", emails[3].CcEmailsJson);
    }

    [Fact]
    public async Task Submit_HolderWithoutEmail_IsBlockedAndThePacketStaysADraft()
    {
        var release = await FullDraftAsync();
        (await _db.Users.FindAsync(_projectManagerId))!.Email = "";
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => SubmitAsync(release.Id));

        Assert.Equal([_projectManagerId], error.People.Select(person => person.UserId));
        Assert.Equal(IfcReleaseStatus.Draft, (await _db.IfcReleases.FindAsync(release.Id))!.Status);
        Assert.Empty(_db.ApprovalEmails);
    }

    [Fact]
    public async Task Return_NeedsAReason_AndSendsThePacketBackToDraft()
    {
        var release = await FullDraftAsync();
        await SubmitAsync(release.Id);

        await RefusedAsync("IFC_RETURN_REASON_REQUIRED", () => _sut.ReturnAsync(release.Id,
            new IfcReleaseDecisionRequest { Reason = "   " }, _designManagerId, _designManagerId));
        var returned = await _sut.ReturnAsync(release.Id,
            new IfcReleaseDecisionRequest { Reason = "  Thiếu bản vẽ chi tiết móng.  " }, _designManagerId,
            _designManagerId);

        Assert.Equal("Draft", returned.Status);
        var stored = (await _db.IfcReleases.FindAsync(release.Id))!;
        Assert.Null(stored.ApprovalStepsJson);
        Assert.Equal("Thiếu bản vẽ chi tiết móng.",
            (await _db.IfcReleaseDecisions.SingleAsync(d => d.Action == IfcReleaseDecisionActions.Return)).Reason);
    }

    [Fact]
    public async Task PendingPacket_IsLocked_UntilItsAuthorWithdrawsIt()
    {
        var release = await FullDraftAsync();
        await SubmitAsync(release.Id);

        await RefusedAsync("IFC_PENDING_LOCKED", () => _sut.AddItemsAsync(release.Id,
            new AddIfcReleaseItemsRequest { ShopDrawingIds = [_pendingIfcShopId] }, _userId));
        await RefusedAsync("IFC_WITHDRAW_NOT_AUTHOR",
            () => _sut.WithdrawAsync(release.Id, new WithdrawIfcReleaseRequest(), _designManagerId));
        var withdrawn = await _sut.WithdrawAsync(release.Id, new WithdrawIfcReleaseRequest(), _userId);

        Assert.Equal("Draft", withdrawn.Status);
        // The next send starts again at Chủ nhiệm.
        Assert.Equal("PendingCheck", (await SubmitAsync(release.Id)).Status);
    }

    [Fact]
    public async Task ReleasedPacket_CannotBeWithdrawnReturnedOrSentAgain()
    {
        var release = await FullDraftAsync();
        await ReleaseAsync(release.Id);

        await RefusedAsync("IFC_NOT_PENDING",
            () => _sut.WithdrawAsync(release.Id, new WithdrawIfcReleaseRequest(), _userId));
        await RefusedAsync("IFC_NOT_PENDING", () => _sut.ReturnAsync(release.Id,
            new IfcReleaseDecisionRequest { Reason = "Phát hiện sai trục." }, _projectManagerId, _projectManagerId));
        await RefusedAsync("IFC_NOT_DRAFT", () => SubmitAsync(release.Id));
    }
}
