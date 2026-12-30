using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Unit coverage for the NIH-137 permit checklist slice — auto-generation
/// against the master-data catalogue, patch semantics + risk-flag rules.
/// </summary>
public class PermitChecklistServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<IBusinessDocumentStorageService> _documentStorage = new();
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly Mock<IProjectTeamService> _team = new();
    private readonly PermitDesignTaskService _designTasks;
    private readonly PermitChecklistService _sut;
    private readonly int _userId;
    private readonly int _designProjectId;
    private readonly int _operationalProjectId;

    public PermitChecklistServiceTests()
    {
        _db = DbContextFactory.Create();
        _designTasks = new PermitDesignTaskService(
            _db, _notifications.Object, _access.Object, _team.Object, new PermissionService(_db),
            NullLogger<PermitDesignTaskService>.Instance);
        _sut = new PermitChecklistService(
            _db,
            _documentStorage.Object,
            NullLogger<PermitChecklistService>.Instance,
            _projectDocuments.Object,
            _designTasks);

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000030",
            FullName = "Legal Tester",
            Email = "legal.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);

        _db.MasterDataOptions.AddRange(
            new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD", IsActive = true, SortOrder = 1 },
            new MasterDataOption { Category = "permit_type", Code = "pccc", Name = "PCCC", IsActive = true, SortOrder = 2 },
            new MasterDataOption { Category = "permit_type", Code = "electricity", Name = "Cấp điện", IsActive = true, SortOrder = 3 },
            new MasterDataOption { Category = "permit_type", Code = "retired-perm", Name = "Retired", IsActive = false, SortOrder = 4 }
        );

        var customer = new Customer { Name = "PermitCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();

        var operationalProject = new OperationalProject
        {
            Code = "OP-PERMIT",
            Name = "Permit operational project",
            CustomerId = customer.Id,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();

        var dp = new DesignProject
        {
            OperationalProjectId = operationalProject.Id,
            ProjectCode = "DP-2026-TEST",
            Name = "Test project",
            CustomerId = customer.Id,
        };
        _db.DesignProjects.Add(dp);
        _db.SaveChanges();

        _userId = user.Id;
        _designProjectId = dp.Id;
        _operationalProjectId = operationalProject.Id;
    }

    public void Dispose() => _db.Dispose();

    // ---------------- QT-04 bước 4: the authority asks for drawing changes ----------------

    private (int Head, int Designer) SeedDesignDepartment(bool designerInTeam)
    {
        var design = new RoleGroup { Code = RoleGroupCodes.Design, LabelKey = "rbac.group.design" };
        _db.RoleGroups.Add(design);
        _db.SaveChanges();
        var headRole = new Role { Code = RbacRoleCodes.DepartmentHead, Name = "Trưởng bộ phận", GrantsByDepartment = true };
        var architectRole = new Role { Code = "ARCHITECT", Name = "Architect", RoleGroupId = design.Id };
        _db.Roles.AddRange(headRole, architectRole);
        _db.SaveChanges();
        _db.Grant(headRole, design.Id, "construction.rfis.assign", "construction.rfis.answer");
        _db.Grant(architectRole, null, "construction.rfis.answer");
        var head = new ApplicationUser { PhoneNumber = "0900000031", FullName = "Trưởng phòng TK", IsActive = true, RoleEntityId = headRole.Id, DepartmentRoleGroupId = design.Id };
        var designer = new ApplicationUser { PhoneNumber = "0900000032", FullName = "KTS Lan", IsActive = true, RoleEntityId = architectRole.Id, DepartmentRoleGroupId = design.Id };
        _db.Users.AddRange(head, designer);
        _db.SaveChanges();
        if (designerInTeam)
        {
            _db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = _operationalProjectId,
                UserId = designer.Id,
                Position = "KTS",
                StartedAt = DateTime.UtcNow.AddDays(-10),
            });
            _db.SaveChanges();
        }
        return (head.Id, designer.Id);
    }

    private async Task<int> SubmittedPermitAsync(int? ownerUserId)
    {
        var permit = new PermitChecklistItem
        {
            OperationalProjectId = _operationalProjectId,
            PermitTypeCode = "gpxd",
            Status = PermitStatus.Submitted,
            SubmittedAt = DateTime.UtcNow.AddDays(-3),
            SubmittedFilePath = "/files/business-documents/permits/gpxd.pdf",
            OwnerUserId = ownerUserId,
        };
        _db.PermitChecklistItems.Add(permit);
        await _db.SaveChangesAsync();
        return permit.Id;
    }

    private static UpdatePermitChecklistItemRequest SendBack(bool needsRevision, int? designerUserId = null) => new()
    {
        Status = "NeedMoreDocs",
        AgencyRequest = "Bổ sung mặt bằng thoát hiểm tầng 2",
        NeedsDrawingRevision = needsRevision,
        DesignDeadline = needsRevision ? DateTime.UtcNow.Date.AddDays(5) : null,
        DesignerUserId = designerUserId,
    };

    [Fact]
    public async Task NeedMoreDocs_WithDesignerInTeam_CreatesTheTaskAndVerifiedByThePermitOwner()
    {
        var (_, designer) = SeedDesignDepartment(designerInTeam: true);
        var id = await SubmittedPermitAsync(_userId);

        var response = await _sut.UpdateAsync(id, SendBack(true, designer), _userId);

        Assert.Equal("NeedMoreDocs", response!.Status);
        var task = await _db.DepartmentWorkTasks.Include(x => x.WorkPackage).SingleAsync(x => x.SourcePermitId == id);
        Assert.Equal(designer, task.AssigneeUserId);
        Assert.Equal(_userId, task.ApproverUserId);
        Assert.False(task.AwaitingAssignment);
        Assert.Equal(_operationalProjectId, task.WorkPackage.OperationalProjectId);
        Assert.Equal(WorkPackageStatus.Active, task.WorkPackage.Status);
        Assert.Contains("mặt bằng thoát hiểm", task.Description);
        _notifications.Verify(x => x.NotifyFromTemplateAsync(designer, "work-task.assigned",
            It.IsAny<IDictionary<string, string>>(), nameof(DepartmentWorkTask), task.Id, It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task NeedMoreDocs_WithoutDesigner_WaitsInTheDesignHeadQueueUntilAssigned()
    {
        var (head, designer) = SeedDesignDepartment(designerInTeam: false);
        var id = await SubmittedPermitAsync(_userId);

        await _sut.UpdateAsync(id, SendBack(true), _userId);

        var queue = await _designTasks.ListQueueAsync(head, default);
        var item = Assert.Single(queue);
        Assert.Empty(await _designTasks.ListQueueAsync(designer, default));

        _access.Setup(x => x.CanViewOperationalProjectAsync(designer, _operationalProjectId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        await Assert.ThrowsAsync<PermitChecklistOperationException>(() =>
            _designTasks.AssignAsync(item.TaskId, designer, item.RowVersion, designer, default));
        await _designTasks.AssignAsync(item.TaskId, designer, item.RowVersion, head, default);

        var task = await _db.DepartmentWorkTasks.SingleAsync(x => x.Id == item.TaskId);
        Assert.Equal(designer, task.AssigneeUserId);
        Assert.False(task.AwaitingAssignment);
        Assert.Empty(await _designTasks.ListQueueAsync(head, default));
    }

    [Fact]
    public async Task NeedMoreDocs_WithoutDrawingChange_CreatesNoTask()
    {
        SeedDesignDepartment(designerInTeam: true);
        var id = await SubmittedPermitAsync(_userId);

        var response = await _sut.UpdateAsync(id, SendBack(false), _userId);

        Assert.Equal("NeedMoreDocs", response!.Status);
        Assert.Empty(_db.DepartmentWorkTasks);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("Bổ sung mặt bằng", null)]
    public async Task NeedMoreDocs_WithoutTheRequestOrTheRevisionAnswer_KeepsTheStatus(string request, bool? needsRevision)
    {
        SeedDesignDepartment(designerInTeam: true);
        var id = await SubmittedPermitAsync(_userId);

        await Assert.ThrowsAsync<PermitChecklistOperationException>(() => _sut.UpdateAsync(id,
            new UpdatePermitChecklistItemRequest { Status = "NeedMoreDocs", AgencyRequest = request, NeedsDrawingRevision = needsRevision }, _userId));

        Assert.Equal(PermitStatus.Submitted, (await _db.PermitChecklistItems.AsNoTracking().SingleAsync(x => x.Id == id)).Status);
    }

    [Fact]
    public async Task NeedMoreDocs_WhenTheTaskCannotBeMade_KeepsTheStatus()
    {
        var (_, designer) = SeedDesignDepartment(designerInTeam: true);
        var noOwner = await SubmittedPermitAsync(null);
        var ownerIsDesigner = await SubmittedPermitAsync(designer);

        await Assert.ThrowsAsync<PermitChecklistOperationException>(() => _sut.UpdateAsync(noOwner, SendBack(true, designer), _userId));
        await Assert.ThrowsAsync<PermitChecklistOperationException>(() => _sut.UpdateAsync(ownerIsDesigner, SendBack(true, designer), _userId));

        Assert.All(_db.PermitChecklistItems.AsNoTracking(), x => Assert.Equal(PermitStatus.Submitted, x.Status));
        Assert.Empty(_db.DepartmentWorkTasks);
    }

    [Fact]
    public async Task ReturnCount_CountsEverySendBack()
    {
        var (_, designer) = SeedDesignDepartment(designerInTeam: true);
        var id = await SubmittedPermitAsync(_userId);

        await _sut.UpdateAsync(id, SendBack(true, designer), _userId);
        await _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { Status = "Submitted" }, _userId);
        await _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { Status = "Rejected" }, _userId);
        await _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { Note = "ghi chú không đổi trạng thái" }, _userId);

        Assert.Equal(2, (await _sut.GetAsync(id))!.ReturnCount);
        var list = await _sut.ListAsync(new PermitChecklistListParams { OperationalProjectId = _operationalProjectId });
        Assert.Equal(2, list.Items.Single().ReturnCount);
    }

    [Fact]
    public async Task Update_PermitNeverSent_CannotBeRejected()
    {
        var id = await SubmittedPermitAsync(_userId);
        var permit = await _db.PermitChecklistItems.SingleAsync(x => x.Id == id);
        permit.Status = PermitStatus.Preparing;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<PermitChecklistOperationException>(() =>
            _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { Status = "Rejected" }, _userId));

        Assert.Equal(0, (await _sut.GetAsync(id))!.ReturnCount);
    }

    // ---------------- Create / Delete ----------------

    [Fact]
    public async Task CreateAsync_CreatesRequestedChecklistItem()
    {
        var response = await _sut.CreateAsync(new CreatePermitChecklistItemRequest
        {
            OperationalProjectId = _operationalProjectId,
            DesignProjectId = _designProjectId,
            PermitTypeCode = "gpxd",
            Status = "Preparing",
            OwnerUserId = _userId,
            IssuingAgency = " Sở Xây dựng ",
        }, _userId);

        Assert.Equal("gpxd", response.PermitTypeCode);
        Assert.Equal("Preparing", response.Status);
        Assert.Equal("Sở Xây dựng", response.IssuingAgency);
        Assert.Equal(_userId, response.OwnerUserId);
    }

    [Fact]
    public async Task CreateAsync_DuplicateProjectAndType_Throws()
    {
        var request = new CreatePermitChecklistItemRequest
        {
            OperationalProjectId = _operationalProjectId,
            DesignProjectId = _designProjectId,
            PermitTypeCode = "gpxd",
        };
        await _sut.CreateAsync(request, _userId);

        await Assert.ThrowsAsync<PermitChecklistDuplicateException>(() =>
            _sut.CreateAsync(request, _userId));
    }

    [Fact]
    public async Task DeleteAsync_RemovesRowAndReturnsSnapshot()
    {
        var created = await _sut.CreateAsync(new CreatePermitChecklistItemRequest
        {
            OperationalProjectId = _operationalProjectId,
            DesignProjectId = _designProjectId,
            PermitTypeCode = "pccc",
        }, _userId);
        var entity = await _db.PermitChecklistItems.FindAsync(created.Id);
        entity!.SubmittedFilePath = "/files/business-documents/permits/submitted.pdf";
        entity.IssuedFilePath = "/files/business-documents/permits/issued.pdf";
        await _db.SaveChangesAsync();

        var deleted = await _sut.DeleteAsync(created.Id);

        Assert.NotNull(deleted);
        Assert.Equal(created.Id, deleted!.Id);
        Assert.Null(await _db.PermitChecklistItems.FindAsync(created.Id));
        Assert.Null(await _sut.DeleteAsync(created.Id));
        _documentStorage.Verify(storage => storage.Delete(
            "/files/business-documents/permits/submitted.pdf", BusinessDocumentArea.Permits), Times.Once);
        _documentStorage.Verify(storage => storage.Delete(
            "/files/business-documents/permits/issued.pdf", BusinessDocumentArea.Permits), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _operationalProjectId, ProjectDocumentSourceModule.Legal, nameof(PermitChecklistItem),
            "submittedPackage", created.Id, "/files/business-documents/permits/submitted.pdf",
            It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _operationalProjectId, ProjectDocumentSourceModule.Legal, nameof(PermitChecklistItem),
            "issuedPermit", created.Id, "/files/business-documents/permits/issued.pdf",
            It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ---------------- Update ----------------

    [Fact]
    public async Task UpdateAsync_UnknownReturnsNull()
    {
        Assert.Null(await _sut.UpdateAsync(999999, new UpdatePermitChecklistItemRequest(), _userId));
    }

    [Fact]
    public async Task UpdateAsync_InvalidStatus_Throws()
    {
        await SeedPermitsAsync();
        var id = _db.PermitChecklistItems.First().Id;
        await Assert.ThrowsAsync<PermitChecklistOperationException>(() =>
            _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { Status = "NotAStatus" }, _userId));
    }

    [Fact]
    public async Task UpdateAsync_MoveToIssued_RequiresDateAndDocument()
    {
        await SeedPermitsAsync();
        var id = _db.PermitChecklistItems.First().Id;
        await Assert.ThrowsAsync<PermitChecklistOperationException>(() => _sut.UpdateAsync(id,
            new UpdatePermitChecklistItemRequest { Status = "Issued" }, _userId));
    }

    [Fact]
    public async Task UpdateAsync_UnknownOwner_Throws()
    {
        await SeedPermitsAsync();
        var id = _db.PermitChecklistItems.First().Id;
        await Assert.ThrowsAsync<PermitChecklistOperationException>(() =>
            _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { OwnerUserId = 999999 }, _userId));
    }

    [Fact]
    public async Task UpdateAsync_ClearOwner_ClearsPreviouslyAssigned()
    {
        await SeedPermitsAsync();
        var id = _db.PermitChecklistItems.First().Id;
        await _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { OwnerUserId = _userId }, _userId);
        var resp = await _sut.UpdateAsync(id, new UpdatePermitChecklistItemRequest { ClearOwner = true }, _userId);
        Assert.NotNull(resp);
        Assert.Null(resp!.OwnerUserId);
    }

    [Fact]
    public async Task UploadDocumentAsync_StoresAndAssignsRequestedDocumentKind()
    {
        await SeedPermitsAsync();
        var id = _db.PermitChecklistItems.First().Id;
        var entity = await _db.PermitChecklistItems.FindAsync(id);
        entity!.SubmittedFilePath = "/files/business-documents/permits/old.pdf";
        await _db.SaveChangesAsync();
        var file = new FormFile(new MemoryStream("permit"u8.ToArray()), 0, 6, "file", "permit.pdf");
        _documentStorage
            .Setup(storage => storage.StoreAsync(file, BusinessDocumentArea.Permits, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BusinessDocumentUploadResponse
            {
                Path = "/files/business-documents/permits/permit.pdf",
                OriginalFileName = "permit.pdf",
            });

        var response = await _sut.UploadDocumentAsync(
            id, PermitDocumentKind.SubmittedPackage, file, _userId);

        Assert.NotNull(response);
        Assert.Equal("/files/business-documents/permits/permit.pdf", response!.SubmittedFilePath);
        Assert.Null(response.IssuedFilePath);
        _documentStorage.Verify(storage => storage.Delete(
            "/files/business-documents/permits/old.pdf", BusinessDocumentArea.Permits), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _operationalProjectId, ProjectDocumentSourceModule.Legal, nameof(PermitChecklistItem),
            "submittedPackage", id, "/files/business-documents/permits/old.pdf",
            _userId, It.IsAny<CancellationToken>()), Times.Once);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            _operationalProjectId, ProjectDocumentCategory.LegalPermits, ProjectDocumentSourceModule.Legal,
            nameof(PermitChecklistItem), "submittedPackage", id,
            "/files/business-documents/permits/permit.pdf", "permit.pdf",
            It.IsAny<int?>(), It.IsAny<int?>(), _userId, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ---------------- Risk flags ----------------

    [Fact]
    public async Task ListAsync_ComputesRiskAggregates()
    {
        await SeedPermitsAsync();
        var items = await _db.PermitChecklistItems.ToListAsync();
        var now = DateTime.UtcNow;
        items[0].TargetDeadline = now.AddDays(-1);   // overdue
        items[1].TargetDeadline = now.AddDays(3);    // due soon
        items[2].Status = PermitStatus.Issued;
        items[2].IssuedAt = now.AddDays(-10);
        items[2].ExpiresAt = now.AddDays(20);        // expiring soon
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(new PermitChecklistListParams { PageSize = 100 });
        Assert.Equal(1, list.Risk.Overdue);
        Assert.Equal(1, list.Risk.DueSoon);
        Assert.Equal(1, list.Risk.ExpiringSoon);
        Assert.Equal(2, list.Risk.TotalOpen); // items 0 + 1 (item 2 is Issued)

        var other = await _sut.ListAsync(new PermitChecklistListParams
        {
            OperationalProjectId = _operationalProjectId + 1,
        });
        Assert.Equal(0, other.Risk.TotalOpen);

        var hidden = await _sut.ListAsync(
            new PermitChecklistListParams { OperationalProjectId = _operationalProjectId },
            accessibleOperationalProjectIds: new HashSet<int>());
        Assert.Equal(0, hidden.Risk.TotalOpen);
    }

    [Fact]
    public async Task ListAsync_OverdueFilter_RestrictsToOverdueOpenRows()
    {
        await SeedPermitsAsync();
        var items = await _db.PermitChecklistItems.ToListAsync();
        var now = DateTime.UtcNow;
        items[0].TargetDeadline = now.AddDays(-1); // overdue
        items[1].TargetDeadline = now.AddDays(-2);
        items[1].Status = PermitStatus.Issued;      // overdue but Issued → excluded
        items[2].TargetDeadline = now.AddDays(3);
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(new PermitChecklistListParams { Overdue = true, PageSize = 100 });
        Assert.Single(list.Items);
        Assert.Equal(items[0].Id, list.Items[0].Id);
    }

    [Theory]
    [InlineData(PermitExemptionStatus.Pending)]
    [InlineData(PermitExemptionStatus.Approved)]
    public async Task Issuing_a_permit_supersedes_its_open_exemption_even_if_it_later_expires(PermitExemptionStatus status)
    {
        await SeedPermitsAsync();
        var permit = _db.PermitChecklistItems.First();
        permit.Status = PermitStatus.Submitted;
        permit.SubmittedAt = DateTime.UtcNow.AddDays(-1);
        permit.SubmittedFilePath = "/files/business-documents/permits/submitted.pdf";
        permit.IssuedFilePath = "/files/business-documents/permits/issued.pdf";
        var row = new PermitExemption
        {
            PermitChecklistItemId = permit.Id,
            Status = status,
            Reason = "Không áp dụng",
            RequestedByUserId = _userId,
        };
        _db.PermitExemptions.Add(row);
        await _db.SaveChangesAsync();
        var page = await _sut.ListAsync(new PermitChecklistListParams());
        Assert.Equal(status.ToString(), page.Items.Single(x => x.Id == permit.Id).ExemptionStatus);
        Assert.Equal(status.ToString(), (await _sut.GetAsync(permit.Id))!.ExemptionStatus);

        var issued = await _sut.UpdateAsync(permit.Id, new UpdatePermitChecklistItemRequest
        {
            Status = "Issued",
            IssuedAt = DateTime.UtcNow,
        }, _userId);

        Assert.Null(issued!.ExemptionStatus);
        Assert.Equal(PermitExemptionStatus.Superseded, row.Status);
        Assert.Equal(_userId, row.RevokedByUserId);
        Assert.NotNull(row.RevokedAt);
        Assert.Contains(_db.PermitChecklistHistory, x => x.Action == "ExemptionSuperseded");
        var expired = await _sut.UpdateAsync(permit.Id, new UpdatePermitChecklistItemRequest { Status = "Expired" }, _userId);
        Assert.Null(expired!.ExemptionStatus);
    }

    [Theory]
    [InlineData(null, PermitExemptionStatus.Superseded)]
    [InlineData("Rejected", PermitExemptionStatus.Superseded)]
    [InlineData("Expired", PermitExemptionStatus.Approved)]
    public async Task Renewal_or_rejection_ends_an_exemption_but_expiry_alone_keeps_it(string? status, PermitExemptionStatus expected)
    {
        await SeedPermitsAsync();
        var permit = _db.PermitChecklistItems.First();
        var today = DateTime.UtcNow.Date;
        permit.Status = status == "Rejected" ? PermitStatus.Submitted : PermitStatus.Issued;
        permit.SubmittedAt = today.AddDays(-3);
        permit.SubmittedFilePath = "/files/business-documents/permits/submitted.pdf";
        if (permit.Status == PermitStatus.Issued)
        {
            permit.IssuedAt = today.AddDays(-2);
            permit.IssuedFilePath = "/files/business-documents/permits/issued.pdf";
            permit.ExpiresAt = today.AddDays(-1);
        }
        var row = new PermitExemption
        {
            PermitChecklistItemId = permit.Id,
            Status = PermitExemptionStatus.Approved,
            RequestedByUserId = _userId,
        };
        _db.PermitExemptions.Add(row);
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(permit.Id, new UpdatePermitChecklistItemRequest
        {
            Status = status,
            ExpiresAt = status is null ? today.AddDays(30) : null,
        }, _userId);

        Assert.Equal(expected, row.Status);
        Assert.Equal(expected == PermitExemptionStatus.Superseded,
            await _db.PermitChecklistHistory.AnyAsync(x => x.Action == "ExemptionSuperseded"));
        Assert.Empty(_db.ApprovalEmails);
    }

    [Theory]
    [InlineData(ConstructionPreparationStatus.Draft, true)]
    [InlineData(ConstructionPreparationStatus.InConstruction, false)]
    public async Task Ending_an_exemption_touches_the_preparation_only_before_the_start(
        ConstructionPreparationStatus status, bool touched)
    {
        await SeedPermitsAsync();
        var permit = _db.PermitChecklistItems.First();
        var preparation = new ConstructionPreparation
        {
            OperationalProjectId = _operationalProjectId,
            Version = 1,
            Status = status,
        };
        _db.ConstructionPreparations.Add(preparation);
        _db.PermitExemptions.Add(new PermitExemption
        {
            PermitChecklistItemId = permit.Id,
            Status = PermitExemptionStatus.Approved,
            RequestedByUserId = _userId,
        });
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(permit.Id,
            new UpdatePermitChecklistItemRequest { ExpiresAt = DateTime.UtcNow.Date.AddDays(30) }, _userId);

        Assert.Equal(touched, preparation.UpdatedByUserId == _userId);
    }

    [Fact]
    public async Task Deadlines_CountByTheCompanyCalendarDay()
    {
        await SeedPermitsAsync();
        // In UTC-12 the company day began in the past, so comparing instants would call today's deadline overdue.
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Etc/GMT+12" });
        var today = DateTime.SpecifyKind(
            DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone("Etc/GMT+12")), DateTimeKind.Utc);
        var items = await _db.PermitChecklistItems.ToListAsync();
        items[0].TargetDeadline = today;
        items[1].TargetDeadline = today.AddDays(-1);
        items[2].Status = PermitStatus.Issued;
        items[2].ExpiresAt = today;
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(new PermitChecklistListParams { PageSize = 100 });
        var rows = list.Items.ToDictionary(x => x.Id);

        Assert.True(rows[items[0].Id].IsDueSoon);
        Assert.False(rows[items[0].Id].IsOverdue);
        Assert.True(rows[items[1].Id].IsOverdue);
        Assert.True(rows[items[2].Id].IsExpiringSoon);
        Assert.Equal((1, 1, 1), (list.Risk.Overdue, list.Risk.DueSoon, list.Risk.ExpiringSoon));
    }

    private async Task SeedPermitsAsync()
    {
        if (await _db.PermitChecklistItems.AnyAsync()) return;
        var now = DateTime.UtcNow;
        _db.PermitChecklistItems.AddRange(new[] { "gpxd", "pccc", "electricity" }
            .Select(code => new PermitChecklistItem
            {
                OperationalProjectId = _operationalProjectId,
                DesignProjectId = _designProjectId,
                PermitTypeCode = code,
                Status = PermitStatus.NotStarted,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedByUserId = _userId,
                UpdatedByUserId = _userId,
            }));
        await _db.SaveChangesAsync();
    }
}
