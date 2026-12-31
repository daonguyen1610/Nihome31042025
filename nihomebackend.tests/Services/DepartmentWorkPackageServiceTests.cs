using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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

public sealed class DepartmentWorkPackageServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly DepartmentWorkPackageService _service;
    private readonly Mock<IEmailService> _email = new();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IBusinessDocumentStorageService> _taskStorage = new();
    private readonly WorkPackageApprovalEmailService _approvalEmails;
    private readonly RoleGroup _procurementGroup;
    private readonly RoleGroup _crmGroup;
    private readonly RoleGroup _financeGroup;
    private readonly ApplicationUser _pm;
    private readonly ApplicationUser _admin;
    private readonly ApplicationUser _procurementLead;
    private readonly ApplicationUser _warehouseStaff;
    private readonly ApplicationUser _sales;
    private readonly ApplicationUser _accountantLead;
    private readonly ApplicationUser _accountantStaff;
    private readonly OperationalProject _project;
    private readonly Vendor _vendor;

    public DepartmentWorkPackageServiceTests()
    {
        _procurementGroup = AddGroup("PROCUREMENT");
        _crmGroup = AddGroup("CRM");
        _financeGroup = AddGroup("FINANCE");
        var constructionGroup = AddGroup("CONSTRUCTION");
        _pm = AddUser("PM", constructionGroup);
        _admin = AddUser("SUPER_ADMIN", constructionGroup);
        _admin.Role = UserRole.ADMIN;
        _db.SaveChanges();
        _procurementLead = AddUser("PROCUREMENT", _procurementGroup);
        _warehouseStaff = AddUser("WAREHOUSE", _procurementGroup);
        _sales = AddUser("SALE", _crmGroup);
        _accountantLead = AddHead(_financeGroup);
        _accountantStaff = AddUser("ACCOUNTANT", _financeGroup);
        var customer = new Customer { Name = "NICON Industrial Client", Type = CustomerType.Company, SourceCode = "referral" };
        _project = new OperationalProject
        {
            Code = "DB-2026-009",
            Name = "Nhà máy sản xuất linh kiện",
            Customer = customer,
            ProjectManagerUserId = _pm.Id,
        };
        _db.OperationalProjects.Add(_project);
        _vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = "NCC-MEP-001", CompanyName = "Công ty Thiết bị MEP An Phát", VendorType = VendorType.Supplier, IsActive = true };
        _db.Vendors.Add(_vendor);
        _db.SaveChanges();

        _access.Setup(item => item.GetAccessibleOperationalProjectIdsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { _project.Id });
        _access.Setup(item => item.CanViewOperationalProjectAsync(It.IsAny<int>(), _project.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _notifications.Setup(item => item.NotifyFromTemplateAsync(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(),
                It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((NihomeBackend.Models.DTOs.Responses.NotificationResponse?)null);
        _permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "work.packages.verify", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "crm.tenders.manage", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        foreach (var lifecycle in new[] { "work.packages.archive", "work.packages.restore", "work.packages.purge" })
            _permissions.Setup(item => item.HasAsync(It.IsAny<int>(), lifecycle, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.review-finance", It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) =>
                ids.Where(id => id == _accountantLead.Id || id == _accountantStaff.Id).ToHashSet());
        // Everyone may approve prices here; WorkPackageApprovalEmailTests covers who may not.
        _permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "work.packages.approve-price", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.approve-price", It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) => ids.ToHashSet());
        _approvalEmails = new WorkPackageApprovalEmailService(_db, new EphemeralDataProtectionProvider(), _permissions.Object,
            new ApprovalEmailService(_db, _email.Object, _notifications.Object, NullLogger<ApprovalEmailService>.Instance),
            NullLogger<WorkPackageApprovalEmailService>.Instance,
            TestHttpContext.ServedFrom("https://nicon.example.test"));
        _service = new DepartmentWorkPackageService(
            _db, _access.Object, _permissions.Object, _notifications.Object, NullLogger<DepartmentWorkPackageService>.Instance, _approvalEmails,
            _taskStorage.Object);
    }

    [Fact]
    public async Task ProjectManager_CreatesPackageForReceivingDepartment()
    {
        var result = await _service.CreateAsync(ProjectRequest(), _pm.Id);

        Assert.Equal("Project", result.Kind);
        Assert.Equal(_project.Id, result.OperationalProjectId);
        Assert.Equal(_procurementGroup.Id, result.DepartmentRoleGroupId);
        Assert.Equal(_procurementLead.Id, result.LeadUserId);
        Assert.Equal("Planned", result.Status);
    }

    [Fact]
    public async Task Update_IsOpenToWhoHoldsManageInTheOwningDepartment_NotToOtherDepartmentsOrOtherStaff()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        UpdateDepartmentWorkPackageRequest Rename(string rowVersion) => new()
        {
            Name = "Chuẩn bị vật tư đợt 2",
            Status = package.Status,
            PlannedStart = package.PlannedStart,
            PlannedEnd = package.PlannedEnd,
            RowVersion = rowVersion,
        };

        // Same department but no manage permission, and another department with it: both refused.
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.UpdateAsync(package.Id, Rename(package.RowVersion), _warehouseStaff.Id));
        _permissions.Setup(item => item.HasAsync(_sales.Id, "work.packages.manage", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.UpdateAsync(package.Id, Rename(package.RowVersion), _sales.Id));

        // The permission in the owning department is enough, neither creator, lead nor project manager.
        _permissions.Setup(item => item.HasAsync(_warehouseStaff.Id, "work.packages.manage", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var updated = await _service.UpdateAsync(package.Id, Rename(package.RowVersion), _warehouseStaff.Id);

        Assert.Equal("Chuẩn bị vật tư đợt 2", updated!.Name);
        Assert.True(updated.CanManagePackage);
    }

    [Fact]
    public async Task EditingAPackage_CanHandItToAnotherAssignerInTheReceivingDepartment()
    {
        var manager = AddHead(_procurementGroup, canAssign: true);
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        UpdateDepartmentWorkPackageRequest Edit(int leadUserId, string rowVersion) => new()
        {
            Name = package.Name,
            Status = package.Status,
            PlannedStart = package.PlannedStart,
            PlannedEnd = package.PlannedEnd,
            LeadUserId = leadUserId,
            RowVersion = rowVersion,
        };

        // Someone outside the receiving department, or without the right to assign, is refused.
        var outsider = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateAsync(package.Id, Edit(_accountantLead.Id, package.RowVersion), _pm.Id));
        Assert.Contains("Người phân công", outsider.Message);
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateAsync(package.Id, Edit(_warehouseStaff.Id, package.RowVersion), _pm.Id));

        var updated = await _service.UpdateAsync(package.Id, Edit(manager.Id, package.RowVersion), _pm.Id);

        Assert.Equal(manager.Id, updated!.LeadUserId);
        _notifications.Verify(item => item.NotifyFromTemplateAsync(
            manager.Id, "work-package.assigned", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        // Leaving the assigner out keeps the current one.
        var unchanged = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = updated.Name,
            Status = updated.Status,
            PlannedStart = updated.PlannedStart,
            PlannedEnd = updated.PlannedEnd,
            RowVersion = updated.RowVersion,
        }, _pm.Id);
        Assert.Equal(manager.Id, unchanged!.LeadUserId);
    }

    [Fact]
    public async Task InternalWork_KeepsItsCreatorAsAssigner()
    {
        var request = ProjectRequest();
        request.Kind = "Internal";
        request.OperationalProjectId = null;
        var package = await _service.CreateAsync(request, _procurementLead.Id);
        var colleague = AddHead(_procurementGroup, canAssign: true);

        var refused = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
            {
                Name = package.Name,
                Status = package.Status,
                PlannedStart = package.PlannedStart,
                PlannedEnd = package.PlannedEnd,
                LeadUserId = colleague.Id,
                RowVersion = package.RowVersion,
            }, _procurementLead.Id));
        Assert.Contains("nội bộ", refused.Message);
    }

    [Fact]
    public async Task ProjectManager_AssignsQuoteLinkedPackageOwnedBySales()
    {
        var opportunity = new Opportunity
        {
            Name = "Cơ hội nhà máy NICON do Kinh doanh phụ trách",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Stage = OpportunityStage.Proposal,
        };
        var quote = new Quote
        {
            Code = "QT-2026-PM-INPUT-01",
            Opportunity = opportunity,
            Customer = opportunity.Customer,
            CustomerId = opportunity.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Status = QuoteStatus.Draft,
            CreatedByUserId = _sales.Id,
            UpdatedByUserId = _sales.Id,
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "ProcurementInputPricing";
        request.Name = "Yêu cầu giá đầu vào cho báo giá nhà máy NICON";
        request.SourceOpportunityId = opportunity.Id;
        request.SourceQuoteId = quote.Id;

        // The project manager may hand work to a department even when the source
        // opportunity belongs to the salesperson who owns the deal.
        var result = await _service.CreateAsync(request, _pm.Id);

        Assert.Equal(quote.Id, result.SourceQuoteId);
        Assert.Equal(opportunity.Id, result.SourceOpportunityId);
        Assert.Equal(_procurementGroup.Id, result.DepartmentRoleGroupId);
    }

    [Fact]
    public async Task InputPriceRequest_EmailsTheWholeProcurementDepartment_NamingTheApprover()
    {
        var opportunity = new Opportunity
        {
            Name = "Nhà máy bao bì Long An",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Stage = OpportunityStage.Proposal,
        };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "ProcurementInputPricing";
        request.Name = "Yêu cầu giá đầu vào hệ thống PCCC";
        request.SourceOpportunityId = opportunity.Id;
        var sent = new Dictionary<int, IDictionary<string, string>>();
        _notifications.Setup(item => item.NotifyFromTemplateAsync(
                It.IsAny<int>(), "work-package.input-pricing-requested",
                It.IsAny<IDictionary<string, string>>(), It.IsAny<string>(), It.IsAny<int?>(),
                It.IsAny<string>(), It.IsAny<string>()))
            .Callback((int userId, string _, IDictionary<string, string>? data, string? _, int? _, string? _, string? _) =>
                sent[userId] = data!)
            .ReturnsAsync((NihomeBackend.Models.DTOs.Responses.NotificationResponse?)null);

        var result = await _service.CreateAsync(request, _pm.Id);

        // NICON: Procurement only saw this inside the admin. The template is
        // delivered by email too, to everyone in the department, once each.
        Assert.Equal(new[] { _procurementLead.Id, _warehouseStaff.Id }.Order(), sent.Keys.Order());
        var data = sent[_warehouseStaff.Id];
        Assert.Equal("Nhà máy bao bì Long An", data["opportunityName"]);
        Assert.Equal(_procurementLead.FullName, data["approverName"]);
        Assert.Equal(_pm.FullName, data["requesterName"]);
        Assert.Equal($"https://nicon.example.test/admin/work-packages/{result.Id}", data["packageLink"]);
        _notifications.Verify(item => item.NotifyFromTemplateAsync(
            It.IsAny<int>(), "work-package.assigned", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task OrdinaryPackage_KeepsTheInAppAssignmentNotice()
    {
        await _service.CreateAsync(ProjectRequest(), _pm.Id);

        _notifications.Verify(item => item.NotifyFromTemplateAsync(
            _procurementLead.Id, "work-package.assigned", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task UnrelatedUser_CannotAssignQuoteLinkedPackage()
    {
        var opportunity = new Opportunity
        {
            Name = "Cơ hội nhà máy NICON do Kinh doanh phụ trách",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Stage = OpportunityStage.Proposal,
        };
        var quote = new Quote
        {
            Code = "QT-2026-UNRELATED-01",
            Opportunity = opportunity,
            Customer = opportunity.Customer,
            CustomerId = opportunity.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Status = QuoteStatus.Draft,
            CreatedByUserId = _sales.Id,
            UpdatedByUserId = _sales.Id,
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "ProcurementInputPricing";
        request.SourceOpportunityId = opportunity.Id;
        request.SourceQuoteId = quote.Id;

        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _warehouseStaff.Id));

        Assert.Contains("Chỉ PM Dự án", error.Message);
        Assert.False(await _db.DepartmentWorkPackages.AnyAsync(item => item.SourceQuoteId == quote.Id));
    }

    [Fact]
    public async Task UnrelatedUser_CannotCreateProjectPackage()
    {
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(ProjectRequest(), _warehouseStaff.Id));

        Assert.Empty(await _db.DepartmentWorkPackages.ToListAsync());
    }

    [Fact]
    public async Task TenderPreparer_CanAssignPlanPackageForTenderProject()
    {
        var tender = new Tender
        {
            Code = "TD-PLAN-OWNER-001",
            Name = "Gói thầu trung tâm logistics NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            PreparerUserId = _sales.Id,
            CreatedByUserId = _sales.Id,
            SubmissionDeadline = DateTime.UtcNow.AddDays(30),
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "TenderPlanning";
        request.SourceTenderId = tender.Id;

        var result = await _service.CreateAsync(request, _sales.Id);

        Assert.Equal(tender.Id, result.SourceTenderId);
        Assert.Equal(_project.Id, result.OperationalProjectId);
    }

    [Fact]
    public async Task HolderOfTheAssignPermission_CreatesProjectPackage_OnlyOnAProjectTheyCanSee()
    {
        _permissions.Setup(item => item.HasAsync(_warehouseStaff.Id, "work.packages.assign", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _access.Setup(item => item.CanViewOperationalProjectAsync(_warehouseStaff.Id, _project.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(ProjectRequest(), _warehouseStaff.Id));
        Assert.Empty(await _db.DepartmentWorkPackages.ToListAsync());

        _access.Setup(item => item.CanViewOperationalProjectAsync(_warehouseStaff.Id, _project.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var result = await _service.CreateAsync(ProjectRequest(), _warehouseStaff.Id);

        Assert.Equal(_project.Id, result.OperationalProjectId);
    }

    [Fact]
    public async Task ProjectPackage_RejectsLeadWithoutAssignmentPermission()
    {
        var request = ProjectRequest();
        request.LeadUserId = _warehouseStaff.Id;

        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _pm.Id));

        Assert.Contains("quyền phân công", error.Message);
        Assert.Empty(await _db.DepartmentWorkPackages.ToListAsync());
    }

    [Fact]
    public async Task InternalPackage_CannotReferenceProjectOrUseAnotherLead()
    {
        var request = ProjectRequest();
        request.Kind = "Internal";

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _procurementLead.Id));

        request.OperationalProjectId = null;
        request.LeadUserId = _warehouseStaff.Id;
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _procurementLead.Id));
    }

    [Fact]
    public async Task InternalPackage_AssignsTasksAcrossParticipatingDepartments()
    {
        var package = await _service.CreateAsync(new CreateDepartmentWorkPackageRequest
        {
            Kind = "Internal",
            Name = "Đào tạo phối hợp liên phòng",
            DepartmentRoleGroupId = _procurementGroup.Id,
            ParticipantDepartmentRoleGroupIds = [_crmGroup.Id],
            LeadUserId = _procurementLead.Id,
        }, _procurementLead.Id);

        var request = TaskRequest(_sales.Id, _procurementLead.Id, "INT-CRM-01");
        request.DepartmentRoleGroupId = _crmGroup.Id;
        request.ApproverUserId = AddUser("SALE_REVIEWER", _crmGroup).Id;
        var task = await _service.AddTaskAsync(package.Id, request, _procurementLead.Id);

        Assert.Equal(_crmGroup.Id, task.DepartmentRoleGroupId);
        Assert.Equal(2, package.ParticipantDepartments.Count);
    }

    [Fact]
    public async Task OnlyLead_AssignsTaskToActiveMemberOfSameDepartment()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var valid = TaskRequest(_warehouseStaff.Id, _procurementLead.Id);

        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.AddTaskAsync(package.Id, valid, _pm.Id));

        var task = await _service.AddTaskAsync(package.Id, valid, _procurementLead.Id);
        Assert.Equal(_warehouseStaff.Id, task.AssigneeUserId);

        var duplicateWbs = TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "sup-01");
        var duplicateError = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddTaskAsync(package.Id, duplicateWbs, _procurementLead.Id));
        Assert.Contains("Mã WBS đã tồn tại", duplicateError.Message);

        var wrongDepartment = TaskRequest(_sales.Id, _procurementLead.Id, "SUP-02");
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddTaskAsync(package.Id, wrongDepartment, _procurementLead.Id));
    }

    [Fact]
    public async Task KpiTask_RequiresMatchingActiveDefinitionAndIndependentVerifier()
    {
        var definition = await AddWarehouseKpiAsync();
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var request = TaskRequest(_warehouseStaff.Id, _procurementLead.Id);
        request.KpiDefinitionId = definition.Id;

        var task = await _service.AddTaskAsync(package.Id, request, _procurementLead.Id);

        Assert.Equal(definition.Id, task.KpiDefinitionId);
        Assert.False(task.CanVerify);
    }

    /// <summary>Kho has no KPI by default; the administrator maps the role to a position first.</summary>
    private async Task<KpiDefinition> AddWarehouseKpiAsync()
    {
        var position = new KpiPosition
        {
            Code = "WAREHOUSE",
            NameKey = "kpi.position.WAREHOUSE",
            Roles = [new KpiPositionRole { RoleCode = "WAREHOUSE" }],
        };
        var definition = new KpiDefinition
        {
            Code = "WAREHOUSE_VERIFIED_WORK",
            KpiPosition = position,
            NameKey = "kpi.definition.WAREHOUSE_VERIFIED_WORK",
            SourceModule = "WORK",
            MetricCode = "VerifiedWorkTaskCount",
            Weight = .1m,
            TargetValue = 1m,
            IsActive = true,
            CreatedByUserId = _pm.Id,
            UpdatedByUserId = _pm.Id,
        };
        _db.KpiDefinitions.Add(definition);
        await _db.SaveChangesAsync();
        return definition;
    }

    [Fact]
    public async Task Options_TellWhichKpiPositionEachIndicatorAndPersonBelongsTo()
    {
        var definition = await AddWarehouseKpiAsync();

        var options = await _service.OptionsAsync(_procurementLead.Id);

        Assert.Equal(definition.KpiPositionId, Assert.Single(options.KpiDefinitions).KpiPositionId);
        Assert.Equal(definition.KpiPositionId, options.Users.Single(item => item.UserId == _warehouseStaff.Id).KpiPositionId);
        Assert.Null(options.Users.Single(item => item.UserId == _procurementLead.Id).KpiPositionId);
    }

    [Fact]
    public async Task KpiTask_KeepsItsTurnedOffIndicatorUntilTheAssigneeChanges()
    {
        var definition = await AddWarehouseKpiAsync();
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var request = TaskRequest(_warehouseStaff.Id, _procurementLead.Id);
        request.KpiDefinitionId = definition.Id;
        var task = await _service.AddTaskAsync(package.Id, request, _procurementLead.Id);
        definition.IsActive = false;
        await _db.SaveChangesAsync();

        request.Title = "Đổi tên đầu việc";
        request.RowVersion = task.RowVersion;
        var saved = await _service.UpdateTaskAsync(package.Id, task.Id, request, _procurementLead.Id);

        Assert.Equal(definition.Id, saved!.KpiDefinitionId);
        Assert.Equal(definition.NameKey, saved.KpiDefinitionNameKey);
        request.AssigneeUserId = AddUser("WAREHOUSE_HELPER", _procurementGroup).Id;
        request.RowVersion = saved.RowVersion;
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateTaskAsync(package.Id, task.Id, request, _procurementLead.Id));
    }

    [Fact]
    public async Task InternalTask_CannotCarryOrCountForKpi()
    {
        // Spec 009 FR-017: the quantitative KPI never counts internal work.
        var definition = await AddWarehouseKpiAsync();
        var package = await _service.CreateAsync(new CreateDepartmentWorkPackageRequest
        {
            Kind = "Internal",
            Name = "Kiểm kê nội bộ",
            DepartmentRoleGroupId = _procurementGroup.Id,
            ParticipantDepartmentRoleGroupIds = [_procurementGroup.Id],
            LeadUserId = _procurementLead.Id,
        }, _procurementLead.Id);
        var request = TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "INT-01");
        request.DepartmentRoleGroupId = _procurementGroup.Id;
        request.KpiDefinitionId = definition.Id;

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddTaskAsync(package.Id, request, _procurementLead.Id));

        // A row written before the rule existed must not score either.
        request.KpiDefinitionId = null;
        var task = await _service.AddTaskAsync(package.Id, request, _procurementLead.Id);
        var stored = await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id);
        stored.KpiDefinitionId = definition.Id;
        stored.Status = WorkTaskStatus.Verified;
        stored.VerifiedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var period = new KpiPeriod
        {
            Year = DateTime.UtcNow.Year,
            Month = DateTime.UtcNow.Month,
            PeriodStartUtc = DateTime.UtcNow.AddDays(-1),
            PeriodEndUtc = DateTime.UtcNow.AddDays(1),
        };

        var source = await KpiMetrics.All["VerifiedWorkTaskCount"].Load!(new KpiMetricContext(
            _db, _warehouseStaff.Id, definition.Id, period, new KpiSettings(), TimeZoneInfo.Utc, default));

        Assert.Empty(source.Records);
        Assert.False(source.HadWork);
    }

    [Fact]
    public async Task TaskConfirmation_EmailsTheApproverOnCompletionAndTheAssigneeOnEachDecision()
    {
        // Issue #571 phase 3 (FR-036): the assignee finishes, the approver confirms or returns it.
        var service = EmailingService();
        var (package, task) = await ActiveTaskAsync(service);
        Task<List<ApprovalEmail>> Rows(string code) =>
            _db.ApprovalEmails.AsNoTracking().Where(e => e.TemplateCode == code && e.RefEntityId == task.Id).ToListAsync();

        var completed = await service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest { Status = "Completed", ProgressPercent = 100, RowVersion = task.RowVersion },
            _warehouseStaff.Id);
        var request = Assert.Single(await Rows(WorkTaskEmails.Requested));
        Assert.Equal(_procurementLead.Id, request.ToUserId);
        Assert.Contains(_warehouseStaff.Email, request.CcEmailsJson);

        var returned = await service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = false, Reason = "Thiếu biên bản giao nhận", RowVersion = completed!.RowVersion },
            _procurementLead.Id);
        var back = Assert.Single(await Rows(WorkTaskEmails.Returned));
        Assert.Equal(_warehouseStaff.Id, back.ToUserId);
        Assert.Contains("Thiếu biên bản giao nhận", System.Net.WebUtility.HtmlDecode(back.Body));

        var again = await service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest { Status = "Completed", ProgressPercent = 100, RowVersion = returned!.RowVersion },
            _warehouseStaff.Id);
        await service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = true, RowVersion = again!.RowVersion }, _procurementLead.Id);

        Assert.Equal(2, (await Rows(WorkTaskEmails.Requested)).Count);
        Assert.Equal(_warehouseStaff.Id, Assert.Single(await Rows(WorkTaskEmails.Confirmed)).ToUserId);
    }

    [Fact]
    public async Task TaskConfirmation_ReopeningTellsTheApprover_AndAnApproverWithoutEmailBlocksCompletion()
    {
        // Decision 10/12/2026: a task that stops waiting for confirmation emails its approver.
        var service = EmailingService();
        var (package, task) = await ActiveTaskAsync(service);
        var completed = await service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest { Status = "Completed", ProgressPercent = 100, RowVersion = task.RowVersion },
            _warehouseStaff.Id);

        var reopened = await service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest { Status = "InProgress", ProgressPercent = 80, RowVersion = completed!.RowVersion },
            _warehouseStaff.Id);

        var withdrawn = Assert.Single(await _db.ApprovalEmails.AsNoTracking()
            .Where(e => e.TemplateCode == WorkTaskEmails.Withdrawn && e.RefEntityId == task.Id).ToListAsync());
        Assert.Equal(_procurementLead.Id, withdrawn.ToUserId);

        _procurementLead.Email = "";
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest { Status = "Completed", ProgressPercent = 100, RowVersion = reopened!.RowVersion },
            _warehouseStaff.Id));
        Assert.Equal(WorkTaskStatus.InProgress, (await _db.DepartmentWorkTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id)).Status);
    }

    [Fact]
    public async Task TaskConfirmation_OnlyLeavesAreAsked_AndRestoreAsksAgain()
    {
        // A > B > C: completing A asks C's approver only; B is confirmed by its child.
        var service = EmailingService();
        var (package, top) = await ActiveTaskAsync(service);
        async Task<DepartmentWorkTaskResponse> Child(int parentId, string wbs) => await service.AddTaskAsync(package.Id,
            new UpsertDepartmentWorkTaskRequest
            {
                ParentTaskId = parentId,
                WbsCode = wbs,
                Title = "Kiểm tra vật tư đầu vào",
                AssigneeUserId = _warehouseStaff.Id,
                ApproverUserId = _procurementLead.Id,
                PlannedStart = DateTime.UtcNow.Date,
                PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
            }, _procurementLead.Id);
        var middle = await Child(top.Id, "SUP-01.1");
        var leaf = await Child(middle.Id, "SUP-01.1.1");
        foreach (var stored in await _db.DepartmentWorkTasks.Where(t => t.Id == middle.Id || t.Id == leaf.Id).ToListAsync())
            stored.Status = WorkTaskStatus.InProgress;
        await _db.SaveChangesAsync();
        Task<List<int>> Asked(string code) => _db.ApprovalEmails.AsNoTracking()
            .Where(e => e.TemplateCode == code).Select(e => e.RefEntityId).ToListAsync();
        string Version(int id) => CrmConcurrency.Encode(_db.DepartmentWorkTasks.AsNoTracking().Single(t => t.Id == id).RowVersion);

        await service.UpdateProgressAsync(package.Id, top.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                ConfirmSubtasksCompletion = true,
                RowVersion = Version(top.Id),
            },
            _warehouseStaff.Id);
        Assert.Equal([leaf.Id], await Asked(WorkTaskEmails.Requested));

        Assert.True(await service.DisableTaskAsync(package.Id, top.Id, Version(top.Id), _warehouseStaff.Id));
        Assert.Equal([leaf.Id], await Asked(WorkTaskEmails.Withdrawn));

        Assert.True(await service.RestoreTaskAsync(package.Id, top.Id, Version(top.Id), _warehouseStaff.Id));
        Assert.Equal([leaf.Id, leaf.Id], await Asked(WorkTaskEmails.Requested));
    }

    /// <summary>
    /// A service that queues task confirmation emails. Synchronous on purpose: the site address lives in an
    /// AsyncLocal, which an async helper would drop on return.
    /// </summary>
    private DepartmentWorkPackageService EmailingService()
    {
        SeedApprovalEmailTemplates();
        var queue = new ApprovalEmailService(_db, _email.Object, _notifications.Object, NullLogger<ApprovalEmailService>.Instance);
        return new DepartmentWorkPackageService(_db, _access.Object, _permissions.Object, _notifications.Object,
            NullLogger<DepartmentWorkPackageService>.Instance, _approvalEmails, _taskStorage.Object,
            new WorkTaskEmails(queue, TestHttpContext.ServedFrom("https://nicon.example.test"), NullLogger<WorkTaskEmails>.Instance));
    }

    private void SeedApprovalEmailTemplates()
    {
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        _db.SaveChanges();
    }

    /// <summary>An active package with one task to confirm.</summary>
    private async Task<(DepartmentWorkPackageResponse Package, DepartmentWorkTaskResponse Task)> ActiveTaskAsync(
        DepartmentWorkPackageService service)
    {
        var package = await service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await service.AddTaskAsync(package.Id, TaskRequest(_warehouseStaff.Id, _procurementLead.Id), _procurementLead.Id);
        package = (await service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = package.Name,
            Status = "Active",
            PlannedStart = package.PlannedStart,
            PlannedEnd = package.PlannedEnd,
            RowVersion = package.RowVersion,
        }, _pm.Id))!;
        return (package, task);
    }

    [Fact]
    public async Task ProjectTaskWithoutKpi_RequiresIndependentVerificationBeforePackageClosure()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id), _procurementLead.Id);
        var active = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = package.Name,
            Status = "Active",
            PlannedStart = package.PlannedStart,
            PlannedEnd = package.PlannedEnd,
            RowVersion = package.RowVersion,
        }, _pm.Id);

        var completed = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                RowVersion = task.RowVersion,
            }, _warehouseStaff.Id);
        Assert.True((await _service.GetAsync(package.Id, _procurementLead.Id, false))!
            .Tasks.Single().CanVerify);

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
            {
                Name = active!.Name,
                Status = "Completed",
                PlannedStart = active.PlannedStart,
                PlannedEnd = active.PlannedEnd,
                RowVersion = active.RowVersion,
            }, _pm.Id));
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.VerifyTaskAsync(package.Id, task.Id,
                new VerifyDepartmentWorkTaskRequest { Confirm = true, RowVersion = completed!.RowVersion },
                _warehouseStaff.Id));
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.VerifyTaskAsync(package.Id, task.Id,
                new VerifyDepartmentWorkTaskRequest { Confirm = false, RowVersion = completed!.RowVersion },
                _procurementLead.Id));
        Assert.Equal(WorkTaskStatus.Completed,
            (await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id)).Status);

        var returned = await _service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest
            {
                Confirm = false,
                Reason = "Bổ sung biên bản xác nhận vật tư",
                RowVersion = completed!.RowVersion,
            }, _procurementLead.Id);
        Assert.Equal("InProgress", returned!.Status);
        var resubmitted = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                RowVersion = returned.RowVersion,
            }, _warehouseStaff.Id);
        var verified = await _service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = true, RowVersion = resubmitted!.RowVersion },
            _procurementLead.Id);
        var refreshed = await _service.GetAsync(package.Id, _pm.Id, false);
        var closed = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = refreshed!.Name,
            Status = "Completed",
            PlannedStart = refreshed.PlannedStart,
            PlannedEnd = refreshed.PlannedEnd,
            RowVersion = refreshed.RowVersion,
        }, _pm.Id);

        Assert.Equal("Verified", verified!.Status);
        Assert.Equal("Completed", closed!.Status);
        _notifications.Verify(item => item.NotifyFromTemplateAsync(
            _procurementLead.Id, "work-task.project-awaiting-verification",
            It.IsAny<IDictionary<string, string>>(), It.IsAny<string>(),
            It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ProjectTask_RejectsSelfApprovalWhenLeadIsAssignee()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var request = TaskRequest(_procurementLead.Id, _procurementLead.Id);
        request.ApproverUserId = null;

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddTaskAsync(package.Id, request, _procurementLead.Id));
        Assert.Empty(await _db.DepartmentWorkTasks.ToListAsync());
    }

    [Fact]
    public async Task TaskThatNeedsAConfirmer_IsRefusedUntilSomeoneIsPicked()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var request = TaskRequest(_warehouseStaff.Id, _procurementLead.Id);
        request.ApproverUserId = null;
        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddTaskAsync(package.Id, request, _procurementLead.Id));
        Assert.Contains("chọn người xác nhận", error.Message);
        Assert.Empty(await _db.DepartmentWorkTasks.ToListAsync());
    }

    private async Task<(DepartmentWorkPackageResponse Package, DepartmentWorkTaskResponse Task)> InternalTaskAsync(int assigneeId)
    {
        var package = await _service.CreateAsync(new CreateDepartmentWorkPackageRequest
        {
            Kind = "Internal",
            Name = "Đào tạo quy trình quản lý vật tư",
            DepartmentRoleGroupId = _procurementGroup.Id,
            LeadUserId = _procurementLead.Id,
        }, _procurementLead.Id);
        var taskRequest = TaskRequest(assigneeId, _procurementLead.Id);
        taskRequest.ApproverUserId = assigneeId == _procurementLead.Id ? null : _procurementLead.Id;
        taskRequest.DepartmentRoleGroupId = _procurementGroup.Id;
        var task = await _service.AddTaskAsync(package.Id, taskRequest, _procurementLead.Id);
        var active = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = package.Name,
            Status = "Active",
            RowVersion = package.RowVersion,
        }, _procurementLead.Id);
        return (active!, task);
    }

    private async Task<DepartmentWorkPackageResponse?> ClosePackageAsync(int packageId, string name) =>
        await _service.UpdateAsync(packageId, new UpdateDepartmentWorkPackageRequest
        {
            Name = name,
            Status = "Completed",
            RowVersion = (await _service.GetAsync(packageId, _procurementLead.Id, false))!.RowVersion,
        }, _procurementLead.Id);

    [Fact]
    public async Task InternalTaskGivenToSomeoneElse_WaitsForTheAssignerToConfirmIt()
    {
        var (package, task) = await InternalTaskAsync(_warehouseStaff.Id);
        var completed = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                RowVersion = task.RowVersion,
            }, _warehouseStaff.Id);

        Assert.False(completed!.CanVerify);
        Assert.True((await _service.GetAsync(package.Id, _procurementLead.Id, false))!.Tasks.Single().CanVerify);
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => ClosePackageAsync(package.Id, package.Name));

        var verified = await _service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = true, RowVersion = completed.RowVersion },
            _procurementLead.Id);
        var closed = await ClosePackageAsync(package.Id, package.Name);

        Assert.Equal("Verified", verified!.Status);
        Assert.Equal("Completed", closed!.Status);
    }

    [Fact]
    public async Task InternalTaskTheAssignerGaveThemselves_IsDoneWhenCompleted()
    {
        var (package, task) = await InternalTaskAsync(_procurementLead.Id);
        var completed = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                RowVersion = task.RowVersion,
            }, _procurementLead.Id);
        var closed = await ClosePackageAsync(package.Id, package.Name);

        Assert.False(completed!.CanVerify);
        Assert.Equal("Completed", closed!.Status);
    }

    [Theory]
    [InlineData(WorkPackageKind.Internal, WorkPackagePurpose.General, null, null, 7, 7, false)]
    [InlineData(WorkPackageKind.Internal, WorkPackagePurpose.General, null, null, 7, 8, true)]
    [InlineData(WorkPackageKind.Internal, WorkPackagePurpose.General, null, 9, null, 8, true)]
    [InlineData(WorkPackageKind.Internal, WorkPackagePurpose.General, 5, null, 7, 7, true)]
    [InlineData(WorkPackageKind.Internal, WorkPackagePurpose.LegalPermitting, null, null, 7, 7, true)]
    [InlineData(WorkPackageKind.Project, WorkPackagePurpose.General, null, null, 7, 7, true)]
    public void RequiresConfirmation_ExceptForAnInternalTaskItsAssignerGaveThemselves(WorkPackageKind kind,
        WorkPackagePurpose purpose, int? kpiDefinitionId, int? approverUserId, int? leadUserId, int assigneeUserId, bool expected)
    {
        var lead = leadUserId ?? 1;
        Assert.Equal(expected, DepartmentWorkPackageService.RequiresConfirmation(kind, purpose, sourceTenderId: null,
            lead, kpiDefinitionId, approverUserId, assigneeUserId));
    }

    [Fact]
    public async Task Task_CannotStartUntilPackageAndPredecessorAreReady()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var predecessor = await _service.AddTaskAsync(
            package.Id, TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-01"), _procurementLead.Id);
        var dependentRequest = TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-02");
        dependentRequest.PredecessorTaskIds = [predecessor.Id];
        var dependent = await _service.AddTaskAsync(package.Id, dependentRequest, _procurementLead.Id);
        var predecessorEntity = await _db.DepartmentWorkTasks.FindAsync(predecessor.Id);
        var dependentEntity = await _db.DepartmentWorkTasks.FindAsync(dependent.Id);
        var predecessorVersion = BitConverter.GetBytes(1L);
        var dependentVersion = BitConverter.GetBytes(2L);
        predecessorEntity!.RowVersion = predecessorVersion;
        dependentEntity!.RowVersion = dependentVersion;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateProgressAsync(package.Id, predecessor.Id, new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "InProgress",
                ProgressPercent = 10,
                RowVersion = Convert.ToBase64String(predecessorVersion),
            }, _warehouseStaff.Id));

        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();

        var active = await _service.GetAsync(package.Id, _pm.Id, true);
        Assert.Contains("TASKS_NOT_COMPLETED", active!.CompletionBlockers);
        Assert.Equal([predecessor.Id], active.Tasks.Single(task => task.Id == dependent.Id).BlockingPredecessorTaskIds);
        Assert.Empty(active.Tasks.Single(task => task.Id == predecessor.Id).BlockingPredecessorTaskIds);

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateProgressAsync(package.Id, dependent.Id, new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "InProgress",
                ProgressPercent = 10,
                RowVersion = Convert.ToBase64String(dependentVersion),
            }, _warehouseStaff.Id));

        await _service.UpdateProgressAsync(package.Id, predecessor.Id, new UpdateDepartmentWorkTaskProgressRequest
        {
            Status = "Completed",
            ProgressPercent = 100,
            RowVersion = Convert.ToBase64String(predecessorVersion),
        }, _warehouseStaff.Id);
        var started = await _service.UpdateProgressAsync(package.Id, dependent.Id, new UpdateDepartmentWorkTaskProgressRequest
        {
            Status = "InProgress",
            ProgressPercent = 10,
            RowVersion = Convert.ToBase64String(dependentVersion),
        }, _warehouseStaff.Id);

        Assert.Equal("InProgress", started!.Status);
        var ready = await _service.GetAsync(package.Id, _pm.Id, true);
        Assert.Empty(ready!.Tasks.Single(task => task.Id == dependent.Id).BlockingPredecessorTaskIds);
    }

    [Fact]
    public async Task CompletingParentTask_CompletesItsSubtasksAfterExplicitConfirmation()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-10"), _procurementLead.Id);
        var child = await _service.AddTaskAsync(package.Id, new UpsertDepartmentWorkTaskRequest
        {
            ParentTaskId = parent.Id,
            WbsCode = "SUP-10.1",
            Title = "Kiểm tra vật tư đầu vào",
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        }, _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        var storedChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id);
        storedChild.Status = WorkTaskStatus.InProgress;
        storedChild.ProgressPercent = 25;
        await _db.SaveChangesAsync();

        var confirmationRequired = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateProgressAsync(package.Id, parent.Id,
                new UpdateDepartmentWorkTaskProgressRequest
                {
                    Status = "Completed",
                    ProgressPercent = 100,
                    RowVersion = parent.RowVersion,
                }, _warehouseStaff.Id));
        Assert.Equal("WORK_TASK_SUBTASK_CONFIRMATION_REQUIRED", confirmationRequired.Code);

        var completed = await _service.UpdateProgressAsync(package.Id, parent.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                ConfirmSubtasksCompletion = true,
                RowVersion = parent.RowVersion,
            }, _warehouseStaff.Id);

        var storedParent = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == parent.Id);
        storedChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id);
        Assert.Equal("Completed", completed!.Status);
        Assert.Equal(WorkTaskStatus.Completed, storedParent.Status);
        Assert.Equal(WorkTaskStatus.Completed, storedChild.Status);
        Assert.Equal(100, storedChild.ProgressPercent);
    }

    [Fact]
    public async Task CancellingParentTask_CancelsItsSubtasks()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-11"), _procurementLead.Id);
        var child = await _service.AddTaskAsync(package.Id, new UpsertDepartmentWorkTaskRequest
        {
            ParentTaskId = parent.Id,
            WbsCode = "SUP-11.1",
            Title = "Kiểm tra vật tư đầu vào",
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        }, _procurementLead.Id);
        var verifiedChild = await _service.AddTaskAsync(package.Id, new UpsertDepartmentWorkTaskRequest
        {
            ParentTaskId = parent.Id,
            WbsCode = "SUP-11.2",
            Title = "Đối chiếu nghiệm thu vật tư",
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        }, _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        var storedVerifiedChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == verifiedChild.Id);
        storedVerifiedChild.Status = WorkTaskStatus.Verified;
        storedVerifiedChild.VerifiedAt = DateTime.UtcNow;
        storedVerifiedChild.VerifiedByUserId = _procurementLead.Id;
        await _db.SaveChangesAsync();

        await _service.UpdateProgressAsync(package.Id, parent.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Cancelled",
                ProgressPercent = 0,
                RowVersion = parent.RowVersion,
            }, _procurementLead.Id);

        Assert.Equal(WorkTaskStatus.Cancelled,
            (await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == parent.Id)).Status);
        Assert.Equal(WorkTaskStatus.Cancelled,
            (await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id)).Status);
        Assert.Equal(WorkTaskStatus.Cancelled,
            (await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == verifiedChild.Id)).Status);
    }

    [Fact]
    public async Task DisablingParentTask_DisablesDescendantsAndRestoreRecoversPriorStatuses()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-12"), _procurementLead.Id);
        var child = await _service.AddTaskAsync(package.Id, new UpsertDepartmentWorkTaskRequest
        {
            ParentTaskId = parent.Id,
            WbsCode = "SUP-12.1",
            Title = "Kiểm tra vật tư đầu vào",
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        }, _procurementLead.Id);
        var storedChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id);
        storedChild.Status = WorkTaskStatus.Cancelled;
        await _db.SaveChangesAsync();

        Assert.True(await _service.DisableTaskAsync(package.Id, parent.Id, parent.RowVersion, _warehouseStaff.Id));
        var disabledTasks = await _db.DepartmentWorkTasks.Where(task => task.WorkPackageId == package.Id).ToListAsync();
        Assert.All(disabledTasks, task => Assert.Equal(WorkTaskStatus.Disabled, task.Status));
        Assert.All(disabledTasks, task => Assert.Equal(parent.Id, task.DisabledRootTaskId));

        Assert.True(await _service.RestoreTaskAsync(package.Id, parent.Id,
            CrmConcurrency.Encode((await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == parent.Id)).RowVersion),
            _warehouseStaff.Id));
        Assert.Equal(WorkTaskStatus.Planned,
            (await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == parent.Id)).Status);
        var restoredChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id);
        Assert.Equal(WorkTaskStatus.Cancelled, restoredChild.Status);
        Assert.Null(restoredChild.DisabledAt);
        Assert.Null(restoredChild.DisabledRootTaskId);
    }

    [Fact]
    public async Task RestoreDisabledTask_RejectsAfterTheStoredDeadline()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-13"), _procurementLead.Id);
        var stored = await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id);
        stored.Status = WorkTaskStatus.Disabled;
        stored.DisabledAt = DateTime.UtcNow.AddDays(-31);
        stored.RestoreUntil = DateTime.UtcNow.AddDays(-1);
        stored.DisabledByUserId = _warehouseStaff.Id;
        stored.DisabledRootTaskId = task.Id;
        stored.StatusBeforeDisabled = WorkTaskStatus.Planned;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.RestoreTaskAsync(package.Id, task.Id, CrmConcurrency.Encode(stored.RowVersion), _warehouseStaff.Id));

        Assert.Contains("Thời hạn khôi phục đã hết", error.Message);
        Assert.Equal(WorkTaskStatus.Disabled,
            (await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id)).Status);
    }

    [Fact]
    public async Task PurgeExpiredDisabledTask_RemovesTheTreeAfterRetentionPeriod()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-14"), _procurementLead.Id);
        var stored = await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id);
        stored.Status = WorkTaskStatus.Disabled;
        stored.DisabledAt = DateTime.UtcNow.AddDays(-31);
        stored.RestoreUntil = DateTime.UtcNow.AddDays(-1);
        stored.DisabledByUserId = _warehouseStaff.Id;
        stored.DisabledRootTaskId = task.Id;
        stored.StatusBeforeDisabled = WorkTaskStatus.Planned;
        await _db.SaveChangesAsync();

        var purged = await _service.PurgeExpiredDisabledTasksAsync(DateTime.UtcNow);

        Assert.Equal(1, purged);
        Assert.False(await _db.DepartmentWorkTasks.AnyAsync(item => item.Id == task.Id));
        Assert.Contains(await _db.DepartmentWorkPackageHistory.Where(item => item.WorkPackageId == package.Id).ToListAsync(),
            item => item.Action == "PermanentlyDeletedAfterRetention");
    }

    [Fact]
    public async Task DisableTask_StoresTheDeadlineFromTheRetentionSettingOfThatDay()
    {
        _db.SiteSettings.Add(new SiteSettings { ArchiveRetentionDays = 7 });
        await _db.SaveChangesAsync();
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-16"), _procurementLead.Id);
        var stored = await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id);

        await _service.DisableTaskAsync(package.Id, task.Id, CrmConcurrency.Encode(stored.RowVersion), _procurementLead.Id);

        Assert.Equal(7, (stored.RestoreUntil!.Value - stored.DisabledAt!.Value).TotalDays, 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PermanentlyDeleteTask_RemovesAttachmentFilesOrStopsWithoutDeletingRows(bool fileRemoved)
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-15"), _procurementLead.Id);
        var stored = await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id);
        stored.Status = WorkTaskStatus.Disabled;
        stored.DisabledAt = DateTime.UtcNow;
        stored.RestoreUntil = DateTime.UtcNow.AddDays(30);
        stored.DisabledByUserId = _warehouseStaff.Id;
        stored.DisabledRootTaskId = task.Id;
        stored.StatusBeforeDisabled = WorkTaskStatus.Planned;
        var attachment = new DepartmentWorkTaskAttachment
        {
            WorkTaskId = task.Id,
            Path = $"/files/business-documents/work-tasks/{Guid.NewGuid():N}.pdf",
            OriginalFileName = "bien-ban.pdf",
            FileSize = 100,
            ContentType = "application/pdf",
            CreatedByUserId = _warehouseStaff.Id,
        };
        _db.DepartmentWorkTaskAttachments.Add(attachment);
        await _db.SaveChangesAsync();
        _taskStorage.Setup(storage => storage.Delete(attachment.Path, BusinessDocumentArea.WorkTasks))
            .Returns(fileRemoved);
        var impact = (await _service.GetTaskDeletionImpactAsync(package.Id, task.Id, _warehouseStaff.Id))!;
        var request = new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
            RowVersion = CrmConcurrency.Encode(stored.RowVersion),
        };

        if (fileRemoved)
        {
            Assert.True(await _service.PermanentlyDeleteTaskAsync(package.Id, task.Id, request, _warehouseStaff.Id));
            Assert.False(await _db.DepartmentWorkTasks.AnyAsync(item => item.Id == task.Id));
            Assert.False(await _db.DepartmentWorkTaskAttachments.AnyAsync(item => item.Id == attachment.Id));
        }
        else
        {
            await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
                _service.PermanentlyDeleteTaskAsync(package.Id, task.Id, request, _warehouseStaff.Id));
            Assert.True(await _db.DepartmentWorkTasks.AnyAsync(item => item.Id == task.Id));
            Assert.True(await _db.DepartmentWorkTaskAttachments.AnyAsync(item => item.Id == attachment.Id));
        }
    }

    [Fact]
    public async Task CancellingParentTask_KeepsDisabledSubtreeRetained()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-20"), _procurementLead.Id);
        var openChild = await AddChildAsync(package.Id, parent.Id, "SUP-20.1", "Đối chiếu khối lượng vật tư");
        var disabledChild = await AddChildAsync(package.Id, parent.Id, "SUP-20.2", "Hồ sơ vật tư đã hủy");
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();

        var detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var disabledView = detail!.Tasks.Single(task => task.Id == disabledChild.Id);
        Assert.True(await _service.DisableTaskAsync(package.Id, disabledChild.Id, disabledView.RowVersion,
            _procurementLead.Id));

        detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var parentView = detail!.Tasks.Single(task => task.Id == parent.Id);
        await _service.UpdateProgressAsync(package.Id, parent.Id, new UpdateDepartmentWorkTaskProgressRequest
        {
            Status = "Cancelled",
            ProgressPercent = 0,
            RowVersion = parentView.RowVersion,
        }, _procurementLead.Id);

        var storedDisabled = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == disabledChild.Id);
        Assert.Equal(WorkTaskStatus.Disabled, storedDisabled.Status);
        Assert.NotNull(storedDisabled.DisabledAt);
        Assert.Equal(disabledChild.Id, storedDisabled.DisabledRootTaskId);
        Assert.Equal(WorkTaskStatus.Planned, storedDisabled.StatusBeforeDisabled);
        Assert.Equal(WorkTaskStatus.Cancelled,
            (await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == parent.Id)).Status);
        Assert.Equal(WorkTaskStatus.Cancelled,
            (await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == openChild.Id)).Status);
    }

    [Fact]
    public async Task CompletingParentTask_ChecksTheParentsOwnPredecessors()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var predecessor = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-30"), _procurementLead.Id);
        var parentRequest = TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-31");
        parentRequest.PredecessorTaskIds = [predecessor.Id];
        var parent = await _service.AddTaskAsync(package.Id, parentRequest, _procurementLead.Id);
        var child = await AddChildAsync(package.Id, parent.Id, "SUP-31.1", "Kiểm tra hồ sơ thanh toán");
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        var storedChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id);
        storedChild.Status = WorkTaskStatus.InProgress;
        storedChild.ProgressPercent = 25;
        await _db.SaveChangesAsync();

        var detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var parentView = detail!.Tasks.Single(task => task.Id == parent.Id);
        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateProgressAsync(package.Id, parent.Id, new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                ConfirmSubtasksCompletion = true,
                RowVersion = parentView.RowVersion,
            }, _procurementLead.Id));
        Assert.Contains("tiên quyết", error.Message);

        var predecessorView = detail.Tasks.Single(task => task.Id == predecessor.Id);
        await _service.UpdateProgressAsync(package.Id, predecessor.Id, new UpdateDepartmentWorkTaskProgressRequest
        {
            Status = "Completed",
            ProgressPercent = 100,
            RowVersion = predecessorView.RowVersion,
        }, _warehouseStaff.Id);

        detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        parentView = detail!.Tasks.Single(task => task.Id == parent.Id);
        var completed = await _service.UpdateProgressAsync(package.Id, parent.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                ConfirmSubtasksCompletion = true,
                RowVersion = parentView.RowVersion,
            }, _procurementLead.Id);

        Assert.Equal("Completed", completed!.Status);
    }

    [Fact]
    public async Task DisabledPredecessor_DoesNotBlockTheDependentTask()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var predecessor = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-40"), _procurementLead.Id);
        var dependentRequest = TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-41");
        dependentRequest.PredecessorTaskIds = [predecessor.Id];
        var dependent = await _service.AddTaskAsync(package.Id, dependentRequest, _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();

        var detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var predecessorView = detail!.Tasks.Single(task => task.Id == predecessor.Id);
        Assert.True(await _service.DisableTaskAsync(package.Id, predecessor.Id, predecessorView.RowVersion,
            _procurementLead.Id));

        detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var dependentView = detail!.Tasks.Single(task => task.Id == dependent.Id);
        Assert.Empty(dependentView.BlockingPredecessorTaskIds);
        var started = await _service.UpdateProgressAsync(package.Id, dependent.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "InProgress",
                ProgressPercent = 10,
                RowVersion = dependentView.RowVersion,
            }, _warehouseStaff.Id);

        Assert.Equal("InProgress", started!.Status);
    }

    [Fact]
    public async Task DisablingTheLastActiveSubtask_KeepsTheParentStatusAndProgress()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-50"), _procurementLead.Id);
        var child = await AddChildAsync(package.Id, parent.Id, "SUP-50.1", "Đóng gói hồ sơ vật tư");
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        var storedChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id);
        storedChild.Status = WorkTaskStatus.InProgress;
        storedChild.ProgressPercent = 40;
        await _db.SaveChangesAsync();

        var detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var childView = detail!.Tasks.Single(task => task.Id == child.Id);
        await _service.UpdateProgressAsync(package.Id, child.Id, new UpdateDepartmentWorkTaskProgressRequest
        {
            Status = "InProgress",
            ProgressPercent = 40,
            RowVersion = childView.RowVersion,
        }, _warehouseStaff.Id);
        var parentBefore = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == parent.Id);
        Assert.Equal(WorkTaskStatus.InProgress, parentBefore.Status);
        Assert.Equal(40, parentBefore.ProgressPercent);

        detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        childView = detail!.Tasks.Single(task => task.Id == child.Id);
        Assert.True(await _service.DisableTaskAsync(package.Id, child.Id, childView.RowVersion,
            _procurementLead.Id));

        var parentAfter = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == parent.Id);
        Assert.Equal(WorkTaskStatus.InProgress, parentAfter.Status);
        Assert.Equal(40, parentAfter.ProgressPercent);
    }

    [Fact]
    public async Task RestoringDisabledTask_RejectsWhenTenderIsFinalized()
    {
        var tender = new Tender
        {
            Code = "TD-RESTORE-001",
            Name = "Gói thầu nhà máy NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            PreparerUserId = _sales.Id,
            CreatedByUserId = _sales.Id,
            SubmissionDeadline = DateTime.UtcNow.AddDays(30),
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "TenderPlanning";
        request.SourceTenderId = tender.Id;
        var package = await _service.CreateAsync(request, _sales.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "TD-01"), _procurementLead.Id);
        var detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var taskView = detail!.Tasks.Single(item => item.Id == task.Id);
        Assert.True(await _service.DisableTaskAsync(package.Id, task.Id, taskView.RowVersion,
            _procurementLead.Id));
        tender.Status = TenderStatus.Won;
        await _db.SaveChangesAsync();

        detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        taskView = detail!.Tasks.Single(item => item.Id == task.Id);
        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.RestoreTaskAsync(package.Id, task.Id, taskView.RowVersion, _procurementLead.Id));

        Assert.Contains("kết quả cuối", error.Message);
        Assert.Equal(WorkTaskStatus.Disabled,
            (await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id)).Status);
    }

    [Fact]
    public async Task Detail_HidesDisableWhenTheTreeHasADisabledSubtree()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-60"), _procurementLead.Id);
        var child = await AddChildAsync(package.Id, parent.Id, "SUP-60.1", "Kiểm tra chứng từ vật tư");

        var detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        var childView = detail!.Tasks.Single(task => task.Id == child.Id);
        Assert.True(await _service.DisableTaskAsync(package.Id, child.Id, childView.RowVersion,
            _procurementLead.Id));

        detail = await _service.GetAsync(package.Id, _pm.Id, canViewAll: true);
        Assert.False(detail!.Tasks.Single(task => task.Id == parent.Id).CanDisable);
        Assert.True(detail.Tasks.Single(task => task.Id == child.Id).CanRestore);
    }

    [Fact]
    public async Task Assignee_CanDeleteAttachmentOnAnActiveTask()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-70"), _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        var attachment = new DepartmentWorkTaskAttachment
        {
            WorkTaskId = task.Id,
            Path = "/files/business-documents/work-tasks/bien-ban-vat-tu.pdf",
            OriginalFileName = "bien-ban-vat-tu.pdf",
            FileSize = 128,
            ContentType = "application/pdf",
            CreatedByUserId = _warehouseStaff.Id,
        };
        _db.DepartmentWorkTaskAttachments.Add(attachment);
        await _db.SaveChangesAsync();
        _taskStorage.Setup(storage => storage.Delete(attachment.Path, BusinessDocumentArea.WorkTasks))
            .Returns(true);
        var attachments = new WorkTaskAttachmentService(_db, _service, _taskStorage.Object,
            NullLogger<WorkTaskAttachmentService>.Instance);

        Assert.True(await attachments.DeleteAsync(package.Id, task.Id, attachment.Id,
            _warehouseStaff.Id, canViewAll: false, default));
        Assert.NotNull((await _db.DepartmentWorkTaskAttachments
            .SingleAsync(item => item.Id == attachment.Id)).StorageDeletedAt);
    }

    private async Task<DepartmentWorkTaskResponse> AddChildAsync(
        int packageId, int parentId, string wbsCode, string title) =>
        await _service.AddTaskAsync(packageId, new UpsertDepartmentWorkTaskRequest
        {
            ParentTaskId = parentId,
            WbsCode = wbsCode,
            Title = title,
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        }, _procurementLead.Id);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletedTask_GoingBackToWork_KeepsThePercentItHadBefore(bool returnedByConfirmer)
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-12"), _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();
        task = await ReportAsync(package.Id, task, "InProgress", 40);
        task = await ReportAsync(package.Id, task, "Completed", 100);

        var back = returnedByConfirmer
            ? await _service.VerifyTaskAsync(package.Id, task.Id,
                new VerifyDepartmentWorkTaskRequest { Confirm = false, Reason = "Thiếu biên bản", RowVersion = task.RowVersion },
                _procurementLead.Id)
            // The board sends the stored 100 back; the server decides the percent.
            : await ReportAsync(package.Id, task, "InProgress", 100);

        Assert.Equal("InProgress", back!.Status);
        Assert.Equal(40, back.ProgressPercent);
    }

    private async Task<DepartmentWorkTaskResponse> ReportAsync(
        int packageId, DepartmentWorkTaskResponse task, string status, int progress) =>
        (await _service.UpdateProgressAsync(packageId, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = status,
                ProgressPercent = progress,
                RowVersion = task.RowVersion,
            }, _warehouseStaff.Id))!;

    [Theory]
    [InlineData(WorkTaskStatus.Completed, 100)]
    [InlineData(WorkTaskStatus.Cancelled, 0)]
    public async Task ChildTask_CanBeReopenedFromCompletedOrCancelled(WorkTaskStatus initialStatus, int initialProgress)
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-12"), _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        var storedTask = await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id);
        storedTask.Status = initialStatus;
        storedTask.ProgressPercent = initialProgress;
        await _db.SaveChangesAsync();

        var reopened = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "InProgress",
                ProgressPercent = 99,
                RowVersion = task.RowVersion,
            }, _warehouseStaff.Id);

        Assert.Equal("InProgress", reopened!.Status);
        // Neither task ever reported a percent, so both come back at the lowest one.
        Assert.Equal(1, reopened.ProgressPercent);
        var stored = await _db.DepartmentWorkTasks.SingleAsync(item => item.Id == task.Id);
        Assert.Null(stored.CompletedAt);
        Assert.Null(stored.VerifiedAt);
    }

    [Fact]
    public async Task DepartmentMember_CanUpdateTaskAssignedToAnotherMember()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-13"), _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();

        var updated = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "InProgress",
                ProgressPercent = 25,
                RowVersion = task.RowVersion,
            }, _procurementLead.Id);

        Assert.Equal("InProgress", updated!.Status);
        Assert.Equal(25, updated.ProgressPercent);
    }

    [Fact]
    public async Task ProjectManager_CanUpdateDepartmentTask()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-14"), _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();

        var updated = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "InProgress",
                ProgressPercent = 25,
                RowVersion = task.RowVersion,
            }, _pm.Id);

        Assert.Equal("InProgress", updated!.Status);
        Assert.Equal(25, updated.ProgressPercent);
    }

    [Theory]
    [InlineData("Cancelled", 0)]
    [InlineData("Completed", 100)]
    public async Task ChildTask_CanFinishIndependentlyOfItsParent(string status, int progress)
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-20"), _procurementLead.Id);
        var child = await _service.AddTaskAsync(package.Id, new UpsertDepartmentWorkTaskRequest
        {
            ParentTaskId = parent.Id,
            WbsCode = "SUP-20.1",
            Title = "Kiểm tra vật tư không còn cần dùng",
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        }, _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();
        _db.DepartmentWorkTaskDependencies.Add(new DepartmentWorkTaskDependency
        {
            WorkTaskId = child.Id,
            PredecessorTaskId = parent.Id,
        });
        await _db.SaveChangesAsync();
        var detail = await _service.GetAsync(package.Id, _pm.Id, true);
        Assert.Empty(detail!.Tasks.Single(task => task.Id == child.Id).BlockingPredecessorTaskIds);

        var cancelled = await _service.UpdateProgressAsync(package.Id, child.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = status,
                ProgressPercent = progress,
                RowVersion = child.RowVersion,
            }, _warehouseStaff.Id);

        Assert.Equal(status, cancelled!.Status);
        var storedChild = await _db.DepartmentWorkTasks.SingleAsync(task => task.Id == child.Id);
        Assert.Equal(Enum.Parse<WorkTaskStatus>(status), storedChild.Status);
        if (status == "Cancelled") Assert.Null(storedChild.ActualStart);
    }

    [Fact]
    public async Task ChildTask_CannotDependOnItsParent()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var parent = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-30"), _procurementLead.Id);
        var childRequest = new UpsertDepartmentWorkTaskRequest
        {
            ParentTaskId = parent.Id,
            WbsCode = "SUP-30.1",
            Title = "Thực hiện kiểm tra vật tư",
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
            PredecessorTaskIds = [parent.Id],
        };

        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddTaskAsync(package.Id, childRequest, _procurementLead.Id));
        Assert.Equal("WORK_TASK_HIERARCHY_DEPENDENCY_INVALID", error.Code);
    }

    [Fact]
    public async Task Overdue_UsesConfiguredTimeZoneAndSkipsClosedWork()
    {
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Asia/Ho_Chi_Minh" });
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.PlannedStart = DateTime.UtcNow.AddDays(-10);
        request.PlannedEnd = DateTime.UtcNow.AddDays(-2);
        var package = await _service.CreateAsync(request, _pm.Id);
        var taskRequest = TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-01");
        taskRequest.PlannedStart = DateTime.UtcNow.AddDays(-8);
        taskRequest.PlannedEnd = DateTime.UtcNow.AddDays(-3);
        await _service.AddTaskAsync(package.Id, taskRequest, _procurementLead.Id);

        var planned = await _service.GetAsync(package.Id, _pm.Id, true);
        Assert.True(planned!.IsOverdue);
        Assert.True(planned.OverdueDays > 0);
        Assert.True(planned.Tasks.Single().IsOverdue);
        Assert.True(planned.Tasks.Single().OverdueDays > 0);

        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();
        (await _db.DepartmentWorkTasks.SingleAsync(item => item.WorkPackageId == package.Id)).Status =
            WorkTaskStatus.Cancelled;
        await _db.SaveChangesAsync();

        var closed = await _service.GetAsync(package.Id, _pm.Id, true);
        Assert.False(closed!.Tasks.Single().IsOverdue);
        Assert.Null(closed.Tasks.Single().OverdueDays);
    }

    [Fact]
    public async Task PlannedDates_KeepTheCalendarDateWhateverKindTheClientSends()
    {
        // System.Text.Json yields Unspecified for "2026-03-02T00:00:00"; the date
        // must not shift by the server's own offset.
        var request = ProjectRequest();
        request.PlannedStart = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Unspecified);
        request.PlannedEnd = new DateTime(2026, 3, 16, 0, 0, 0, DateTimeKind.Unspecified);
        var package = await _service.CreateAsync(request, _pm.Id);

        Assert.Equal(new DateTime(2026, 3, 2, 0, 0, 0), package.PlannedStart);
        Assert.Equal(new DateTime(2026, 3, 16, 0, 0, 0), package.PlannedEnd);
        var persisted = await _db.DepartmentWorkPackages.SingleAsync(item => item.Id == package.Id);
        Assert.Equal(new DateTime(2026, 3, 2, 0, 0, 0), persisted.PlannedStart);
        Assert.Equal(new DateTime(2026, 3, 16, 0, 0, 0), persisted.PlannedEnd);
    }

    [Fact]
    public async Task Overdue_ComparesTheStoredCalendarDateNotTheZoneShift()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var zoneToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = zone.Id });
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.PlannedStart = zoneToday.AddDays(-10).ToDateTime(TimeOnly.MinValue);
        request.PlannedEnd = zoneToday.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        var package = await _service.CreateAsync(request, _pm.Id);

        var detail = await _service.GetAsync(package.Id, _pm.Id, true);

        Assert.True(detail!.IsOverdue);
        Assert.Equal(1, detail.OverdueDays);
    }

    [Fact]
    public async Task TenderPlan_CannotCloseUntilEveryTaskIsIndependentlyVerified()
    {
        var tender = new Tender
        {
            Code = "TD-PLAN-001",
            Name = "Gói thầu nhà máy NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            SubmissionDeadline = DateTime.UtcNow.AddDays(30),
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "TenderPlanning";
        request.SourceTenderId = tender.Id;
        var package = await _service.CreateAsync(request, _pm.Id);
        var task = await _service.AddTaskAsync(
            package.Id, TaskRequest(_warehouseStaff.Id, _procurementLead.Id), _procurementLead.Id);
        var entity = await _db.DepartmentWorkPackages.Include(item => item.Tasks)
            .SingleAsync(item => item.Id == package.Id);
        entity.Status = WorkPackageStatus.Active;
        entity.Tasks.Single().Status = WorkTaskStatus.Completed;
        entity.Tasks.Single().ProgressPercent = 100;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
            {
                Name = package.Name,
                Status = "Completed",
                PlannedStart = package.PlannedStart,
                PlannedEnd = package.PlannedEnd,
                RowVersion = package.RowVersion,
            }, _pm.Id));

        Assert.Contains("duyệt độc lập", error.Message);
        Assert.Equal("WORK_PACKAGE_NOT_COMPLETABLE", error.Code);
        Assert.Equal(WorkPackageStatus.Active, entity.Status);
        Assert.Equal(WorkTaskStatus.Completed, entity.Tasks.Single().Status);
    }

    [Fact]
    public async Task TenderPlan_AllowsAnyDepartmentAndVerifiesTaskWithoutKpi()
    {
        var designGroup = AddGroup("DESIGN");
        var designLead = AddHead(designGroup, canAssign: true);
        var designer = AddUser("ARCHITECT", designGroup);
        var tender = new Tender
        {
            Code = "TD-PLAN-DESIGN-001",
            Name = "Gói thầu thiết kế nhà máy NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            PreparerUserId = _sales.Id,
            CreatedByUserId = _sales.Id,
            SubmissionDeadline = DateTime.UtcNow.AddDays(30),
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "TenderPlanning";
        request.SourceTenderId = tender.Id;
        request.DepartmentRoleGroupId = designGroup.Id;
        request.LeadUserId = designLead.Id;

        var package = await _service.CreateAsync(request, _sales.Id);
        var started = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = package.Name,
            Status = "Active",
            PlannedStart = package.PlannedStart,
            PlannedEnd = package.PlannedEnd,
            RowVersion = package.RowVersion,
        }, _sales.Id);
        var taskRequest = TaskRequest(designer.Id, designLead.Id, "DES-01");
        taskRequest.KpiDefinitionId = null;
        var task = await _service.AddTaskAsync(package.Id, taskRequest, designLead.Id);
        var completed = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                RowVersion = task.RowVersion,
            }, designer.Id);
        var verified = await _service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = true, RowVersion = completed!.RowVersion }, designLead.Id);
        var closed = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = started!.Name,
            Status = "Completed",
            PlannedStart = started.PlannedStart,
            PlannedEnd = started.PlannedEnd,
            RowVersion = (await _service.GetAsync(package.Id, _sales.Id, canViewAll: true))!.RowVersion,
        }, _sales.Id);

        Assert.Equal("TenderPlanning", closed!.Purpose);
        Assert.Equal("Verified", verified!.Status);
        Assert.Equal("Completed", closed.Status);
    }

    [Fact]
    public async Task TenderPlan_RejectsSelfVerificationAndDuplicateDepartment()
    {
        var tender = new Tender
        {
            Code = "TD-PLAN-GUARD-001",
            Name = "Gói thầu kho vận NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            PreparerUserId = _sales.Id,
            CreatedByUserId = _sales.Id,
            SubmissionDeadline = DateTime.UtcNow.Date.AddDays(30),
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "TenderPlanning";
        request.SourceTenderId = tender.Id;
        var validEnd = request.PlannedEnd;
        request.PlannedEnd = tender.SubmissionDeadline!.Value.AddDays(1);
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _sales.Id));
        request.PlannedEnd = validEnd;
        var package = await _service.CreateAsync(request, _sales.Id);
        var legacyPackage = await _db.DepartmentWorkPackages.FindAsync(package.Id);
        legacyPackage!.Purpose = WorkPackagePurpose.General;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _sales.Id));
        var selfApproved = TaskRequest(_procurementLead.Id, _procurementLead.Id);
        selfApproved.ApproverUserId = null;
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddTaskAsync(package.Id, selfApproved, _procurementLead.Id));
    }

    [Fact]
    public async Task ProcurementInputOffer_RequiresIndependentApproval_AndCanFeedQuote()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var offer = await _service.AddInputPriceOfferAsync(package.Id, new UpsertInputPriceOfferRequest
        {
            VendorId = _vendor.Id,
            SupplierReference = "AP-MEP-2026-042",
            Currency = "VND",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Lines =
            [
                new() { ItemCode = "MEP-CABLE-01", Description = "Cáp điện chống cháy", Unit = "m", Quantity = 1200, UnitPrice = 85000, VatPercent = 10, SortOrder = 1 },
            ],
        }, _procurementLead.Id);
        var procurementHead = AddHead(_procurementGroup, canAssign: true);
        package.LeadUserId = procurementHead.Id;
        var storedOffer = await _db.ProcurementInputPriceOffers.SingleAsync(item => item.Id == offer.Id);
        storedOffer.RowVersion = BitConverter.GetBytes(1L);
        offer.RowVersion = Convert.ToBase64String(storedOffer.RowVersion);
        await _db.SaveChangesAsync();
        SeedApprovalEmailTemplates();
        var preview = await _service.PreviewApprovalEmailAsync(package.Id, offer.Id, _procurementLead.Id);
        offer = (await _service.SubmitInputPriceOfferAsync(package.Id, offer.Id,
            new SubmitBusinessRecordRequest { RowVersion = offer.RowVersion, PreviewToken = preview.PreviewToken }, _procurementLead.Id))!;
        var request = Assert.Single(await _db.ApprovalEmails.ToListAsync());
        Assert.Equal(procurementHead.Email, request.ToEmail);
        Assert.Equal(preview.Body, request.Body);
        await _service.SubmitInputPriceOfferAsync(package.Id, offer.Id,
            new SubmitBusinessRecordRequest { RowVersion = offer.RowVersion, PreviewToken = preview.PreviewToken }, _procurementLead.Id);
        Assert.Single(await _db.ApprovalEmails.ToListAsync());

        package.LeadUserId = _procurementLead.Id;
        await _db.SaveChangesAsync();
        // The author cannot decide: the offer went to the approver chosen when sending.
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.DecideInputPriceOfferAsync(package.Id, offer.Id,
                new DecideBusinessRecordRequest { Approved = true, RowVersion = offer.RowVersion }, _procurementLead.Id));

        var approved = await _service.DecideInputPriceOfferAsync(package.Id, offer.Id,
            new DecideBusinessRecordRequest { Approved = true, RowVersion = offer.RowVersion }, procurementHead.Id);

        Assert.Equal("Approved", approved!.Status);
        Assert.Equal(112_200_000m, approved.GrandTotal);
        var result = await _db.ApprovalEmails.SingleAsync(e => e.TemplateCode == "input-price-offer.approved");
        Assert.Equal(_procurementLead.Id, result.ToUserId);
    }

    [Fact]
    public async Task ProcurementInputOffer_CanBeSentThroughItsLastDayInTheCompanyZone()
    {
        // Issue #846: a supplier quote counts by calendar day, like a customer quote.
        SeedApprovalEmailTemplates();
        var zone = DisplaySettings.ResolveTimeZone("Etc/GMT+12");
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Etc/GMT+12" });
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var head = AddHead(_procurementGroup, canAssign: true);
        var offer = await _service.AddInputPriceOfferAsync(package.Id, new UpsertInputPriceOfferRequest
        {
            VendorId = _vendor.Id,
            SupplierReference = "AP-DAY-2026-001",
            Currency = "VND",
            // Today's date there; that midnight UTC is already behind.
            ValidUntil = DateTime.SpecifyKind(DisplaySettings.TodayIn(zone), DateTimeKind.Utc),
            Lines = [new() { ItemCode = "A", Description = "Thép", Unit = "kg", Quantity = 1, UnitPrice = 1000, SortOrder = 1 }],
        }, _procurementLead.Id);
        // The head approves; the author cannot.
        package.LeadUserId = head.Id;
        await _db.SaveChangesAsync();

        Assert.NotNull(await _service.PreviewApprovalEmailAsync(package.Id, offer.Id, _procurementLead.Id));
    }


    [Fact]
    public async Task OfferSentBeforePhase5_ResultGoesToTheAuthor()
    {
        SeedApprovalEmailTemplates();
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var approver = AddHead(_procurementGroup, canAssign: true);
        var offer = new ProcurementInputPriceOffer
        {
            WorkPackageId = package.Id,
            VendorId = _vendor.Id,
            SupplierReference = "AP-CU-2026-001",
            Currency = "VND",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Status = InputPriceOfferStatus.Submitted,
            ApprovalApproverUserId = approver.Id,
            CreatedByUserId = _procurementLead.Id,
            RowVersion = BitConverter.GetBytes(1L),
        };
        _db.ProcurementInputPriceOffers.Add(offer);
        await _db.SaveChangesAsync();

        await _service.DecideInputPriceOfferAsync(package.Id, offer.Id, new DecideBusinessRecordRequest
        {
            Approved = false,
            Reason = "Thiếu bảng so sánh giá",
            RowVersion = Convert.ToBase64String(offer.RowVersion),
        }, approver.Id);

        var result = await _db.ApprovalEmails.SingleAsync();
        Assert.Equal("input-price-offer.rejected", result.TemplateCode);
        Assert.Equal(_procurementLead.Id, result.ToUserId);
    }

    // NICON: the person sending input prices for approval names the approver,
    // who need not be the department lead nor in Procurement.
    [Fact]
    public async Task InputPriceOffer_GoesToTheApproverTheSenderChose_WhoAloneDecides()
    {
        _access.Setup(item => item.GetAccessibleOperationalProjectIdsAsync(_accountantLead.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        _access.Setup(item => item.CanViewOperationalProjectAsync(_accountantLead.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var offer = await _service.AddInputPriceOfferAsync(package.Id, new UpsertInputPriceOfferRequest
        {
            VendorId = _vendor.Id,
            SupplierReference = "AP-PCCC-2026-011",
            Currency = "VND",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Lines =
            [
                new() { ItemCode = "PCCC-02", Description = "Bình chữa cháy CO2", Unit = "bình", Quantity = 40, UnitPrice = 950000, VatPercent = 10, SortOrder = 1 },
            ],
        }, _warehouseStaff.Id);
        var stored = await _db.ProcurementInputPriceOffers.SingleAsync(item => item.Id == offer.Id);
        stored.RowVersion = BitConverter.GetBytes(1L);
        await _db.SaveChangesAsync();
        offer.RowVersion = Convert.ToBase64String(stored.RowVersion);

        var selfChosen = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.PreviewApprovalEmailAsync(package.Id, offer.Id, _warehouseStaff.Id, default,
                new WorkPackageApprovalRecipientsRequest { ApproverUserId = _warehouseStaff.Id }));
        Assert.Contains("người duyệt", selfChosen.Message, StringComparison.OrdinalIgnoreCase);

        SeedApprovalEmailTemplates();
        var preview = await _service.PreviewApprovalEmailAsync(package.Id, offer.Id, _warehouseStaff.Id, default,
            new WorkPackageApprovalRecipientsRequest { ApproverUserId = _accountantLead.Id });
        Assert.Equal(_accountantLead.Email, preview.ToEmail);
        var submitted = await _service.SubmitInputPriceOfferAsync(package.Id, offer.Id,
            new SubmitBusinessRecordRequest { RowVersion = offer.RowVersion, PreviewToken = preview.PreviewToken }, _warehouseStaff.Id);

        Assert.Equal(_accountantLead.Id, submitted!.ApprovalApproverUserId);
        Assert.Equal(_accountantLead.Id, (await _db.ApprovalEmails.SingleAsync()).ToUserId);
        // The chosen approver opens the package even outside the department and project,
        // and only they are offered the decision.
        var approverView = await _service.GetAsync(package.Id, _accountantLead.Id, canViewAll: false);
        Assert.True(approverView!.InputPriceOffers.Single().CanDecide);
        Assert.Equal(_accountantLead.FullName, approverView.InputPriceOffers.Single().ApprovalApproverName);
        var leadView = await _service.GetAsync(package.Id, _procurementLead.Id, canViewAll: false);
        Assert.False(leadView!.InputPriceOffers.Single().CanDecide);
        // The department lead was not chosen, so cannot decide.
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.DecideInputPriceOfferAsync(package.Id, offer.Id,
                new DecideBusinessRecordRequest { Approved = true, RowVersion = submitted.RowVersion }, _procurementLead.Id));
        // The chosen approver who has since lost the price right cannot approve (FR-099).
        _permissions.Setup(item => item.HasAsync(_accountantLead.Id, "work.packages.approve-price", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var revoked = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.DecideInputPriceOfferAsync(package.Id, offer.Id,
                new DecideBusinessRecordRequest { Approved = true, RowVersion = submitted.RowVersion }, _accountantLead.Id));
        Assert.Equal("WORK_PACKAGE_PRICE_APPROVAL_REVOKED", revoked.Code);
        _permissions.Setup(item => item.HasAsync(_accountantLead.Id, "work.packages.approve-price", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var approved = await _service.DecideInputPriceOfferAsync(package.Id, offer.Id,
            new DecideBusinessRecordRequest { Approved = true, RowVersion = submitted.RowVersion }, _accountantLead.Id);
        Assert.Equal("Approved", approved!.Status);
    }

    [Fact]
    public async Task ApproverPicker_ListsNiconApprovers_AssignerFirst()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var inactive = AddUser("FORMER_BUYER", _procurementGroup);
        inactive.IsActive = false;
        var noEmail = AddUser("SITE_CLERK", _financeGroup);
        noEmail.Email = "";
        await _db.SaveChangesAsync();
        // Only users whose role grants approval appear; the sales user lacks it.
        _permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.verify", It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) =>
                ids.Where(id => id != _sales.Id).ToHashSet());

        var options = await _service.ListInputPriceApproversAsync(package.Id, _warehouseStaff.Id);

        Assert.Equal(_procurementLead.Id, options[0].UserId);
        Assert.True(options[0].IsDepartmentLead);
        Assert.Contains(options, option => option.UserId == _accountantLead.Id);
        Assert.DoesNotContain(options, option => option.UserId == _sales.Id);
        Assert.DoesNotContain(options, option => option.UserId == inactive.Id);
        // An approver without an email is listed with an empty address, so the dialog can name them (FR-042).
        Assert.Contains(options, option => option.UserId == noEmail.Id && option.Email == "");
        // Someone outside the department cannot browse who approves its records.
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.ListInputPriceApproversAsync(package.Id, _sales.Id));
    }

    [Fact]
    public async Task FinanceReviewApprovers_HoldTheFinanceReviewRight_AndNeverTheSender()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.FinanceTenderReview, _financeGroup, _accountantLead);
        _permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.verify", It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) => ids.ToHashSet());

        var options = await _service.ListInputPriceApproversAsync(package.Id, _accountantStaff.Id);

        // Everyone holds the verify right, but only finance reviewers decide a Finance review, and not its sender.
        Assert.Equal([_accountantLead.Id], options.Select(option => option.UserId));

        await _service.SaveFinanceReviewAsync(package.Id, new UpsertFinanceReviewRequest
        {
            GuaranteesReviewed = true,
            FinancialDossierReviewed = true,
            Findings = "Đủ điều kiện trình duyệt.",
        }, _accountantStaff.Id);
        var refused = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.PreviewApprovalEmailAsync(package.Id, null, _accountantStaff.Id, default,
                new WorkPackageApprovalRecipientsRequest { ApproverUserId = _procurementLead.Id }));
        Assert.Equal(WorkPackageApprovalEmailService.FinanceApproverNotEligibleCode, refused.Code);
    }

    [Fact]
    public async Task CcSuggestions_ListActiveNiconUsersWithAnEmailWhoCanOpenThePackage()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var inactive = AddUser("FORMER_BUYER", _procurementGroup);
        inactive.IsActive = false;
        var noEmail = AddUser("SITE_CLERK", _financeGroup);
        noEmail.Email = "";
        var noView = AddUser("SITE_DRIVER", _financeGroup);
        await _db.SaveChangesAsync();
        // Approval rights do not matter for CC: nobody may approve here.
        _permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.verify", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        // The email links to the package page, so a CC must be able to open it (decision 11/12/2026).
        _permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.view", It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) =>
                ids.Where(id => id != noView.Id).ToHashSet());
        _permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.view.all", It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) => ids.ToHashSet());

        var contacts = await _service.ListEmailContactsAsync(package.Id, _warehouseStaff.Id);

        Assert.Contains(contacts, contact => contact.UserId == _sales.Id && contact.Email == _sales.Email);
        Assert.Contains(contacts, contact => contact.UserId == _accountantLead.Id);
        Assert.DoesNotContain(contacts, contact => contact.UserId == inactive.Id || contact.UserId == noEmail.Id);
        Assert.DoesNotContain(contacts, contact => contact.UserId == noView.Id);
        // Someone outside the department cannot browse the directory through this package.
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.ListEmailContactsAsync(package.Id, _sales.Id));
    }

    [Fact]
    public async Task ProcurementInputOffer_RejectsDuplicateSupplierReference()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        UpsertInputPriceOfferRequest Request() => new()
        {
            VendorId = _vendor.Id,
            SupplierReference = "AP-MEP-2026-042",
            Currency = "VND",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Lines =
            [
                new() { ItemCode = "MEP-CABLE-01", Description = "Cáp điện chống cháy", Unit = "m", Quantity = 100, UnitPrice = 85000, VatPercent = 10, SortOrder = 1 },
            ],
        };

        var first = await _service.AddInputPriceOfferAsync(package.Id, Request(), _procurementLead.Id);
        Assert.NotNull(first);

        var duplicate = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.AddInputPriceOfferAsync(package.Id, Request(), _procurementLead.Id));
        Assert.Contains("AP-MEP-2026-042", duplicate.Message);
    }

    [Fact]
    public async Task InputPriceRequest_IsOpenToEveryProcurementMember_NotOnlyTheApprover()
    {
        // A procurement member with no task in the package and outside the project team.
        _access.Setup(item => item.GetAccessibleOperationalProjectIdsAsync(_warehouseStaff.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        _access.Setup(item => item.CanViewOperationalProjectAsync(_warehouseStaff.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var inputPricing = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var ordinary = AddBusinessPackage(WorkPackagePurpose.General, _procurementGroup, _procurementLead);

        var listed = await _service.ListAsync(new DepartmentWorkPackageQuery(), _warehouseStaff.Id, canViewAll: false);
        var opened = await _service.GetAsync(inputPricing.Id, _warehouseStaff.Id, canViewAll: false);
        var offer = await _service.AddInputPriceOfferAsync(inputPricing.Id, new UpsertInputPriceOfferRequest
        {
            VendorId = _vendor.Id,
            SupplierReference = "AP-PCCC-2026-007",
            Currency = "VND",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Lines =
            [
                new() { ItemCode = "PCCC-01", Description = "Đầu phun sprinkler", Unit = "cái", Quantity = 300, UnitPrice = 120000, VatPercent = 10, SortOrder = 1 },
            ],
        }, _warehouseStaff.Id);

        Assert.Contains(listed.Items, item => item.Id == inputPricing.Id);
        Assert.NotNull(opened);
        Assert.NotNull(offer);
        // Other packages of the department keep their usual visibility.
        Assert.DoesNotContain(listed.Items, item => item.Id == ordinary.Id);
        Assert.Null(await _service.GetAsync(ordinary.Id, _warehouseStaff.Id, canViewAll: false));
    }

    [Fact]
    public async Task UpdateInputPriceOffer_KeepsTheStoredCurrencyAfterSettingsChange()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.ProcurementInputPricing, _procurementGroup, _procurementLead);
        var offer = await _service.AddInputPriceOfferAsync(package.Id, new UpsertInputPriceOfferRequest
        {
            VendorId = _vendor.Id,
            SupplierReference = "AP-MEP-2026-043",
            Currency = "VND",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Lines =
            [
                new() { ItemCode = "MEP-CABLE-01", Description = "Cáp điện chống cháy", Unit = "m", Quantity = 100, UnitPrice = 85000, VatPercent = 10, SortOrder = 1 },
            ],
        }, _procurementLead.Id);
        _db.SiteSettings.Add(new SiteSettings { CurrencyCode = "USD" });
        await _db.SaveChangesAsync();

        var updated = await _service.UpdateInputPriceOfferAsync(package.Id, offer.Id, new UpsertInputPriceOfferRequest
        {
            VendorId = _vendor.Id,
            SupplierReference = "AP-MEP-2026-043",
            Currency = "USD",
            ValidUntil = DateTime.UtcNow.AddDays(45),
            Lines =
            [
                new() { ItemCode = "MEP-CABLE-01", Description = "Cáp điện chống cháy", Unit = "m", Quantity = 100, UnitPrice = 90000, VatPercent = 10, SortOrder = 1 },
            ],
        }, _procurementLead.Id);

        Assert.NotNull(updated);
        var stored = await _db.ProcurementInputPriceOffers.SingleAsync(item => item.Id == offer.Id);
        Assert.Equal("VND", stored.Currency);
    }

    [Fact]
    public async Task QuoteLinkedInputPricing_RejectsDuplicateActiveRequest_ButAllowsReplacementAfterCancellation()
    {
        var opportunity = new Opportunity
        {
            Name = "Cơ hội mở rộng nhà máy NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Stage = OpportunityStage.Proposal,
        };
        var quote = new Quote
        {
            Code = "QT-2026-INPUT-01",
            Opportunity = opportunity,
            Customer = opportunity.Customer,
            CustomerId = opportunity.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Status = QuoteStatus.Draft,
            CreatedByUserId = _sales.Id,
            UpdatedByUserId = _sales.Id,
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "ProcurementInputPricing";
        request.Name = "Yêu cầu giá đầu vào cho báo giá nhà máy NICON";
        request.SourceOpportunityId = opportunity.Id;
        request.SourceQuoteId = quote.Id;

        var first = await _service.CreateAsync(request, _sales.Id);

        Assert.Equal(quote.Id, first.SourceQuoteId);
        Assert.Equal(opportunity.Id, first.SourceOpportunityId);
        var duplicate = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _sales.Id));
        Assert.Contains("đã có một yêu cầu giá đầu vào", duplicate.Message);
        Assert.Single(await _db.DepartmentWorkPackages.Where(item => item.SourceQuoteId == quote.Id).ToListAsync());

        var storedFirst = await _db.DepartmentWorkPackages.SingleAsync(item => item.Id == first.Id);
        storedFirst.Status = WorkPackageStatus.Cancelled;
        await _db.SaveChangesAsync();

        var replacement = await _service.CreateAsync(request, _sales.Id);

        Assert.NotEqual(first.Id, replacement.Id);
        Assert.Equal(2, await _db.DepartmentWorkPackages.CountAsync(item => item.SourceQuoteId == quote.Id));
    }

    [Fact]
    public async Task QuoteLinkedInputPricing_RejectsMismatchedOpportunityWithoutPersistence()
    {
        var sourceOpportunity = new Opportunity
        {
            Name = "Cơ hội nguồn của báo giá NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Stage = OpportunityStage.Proposal,
        };
        var otherOpportunity = new Opportunity
        {
            Name = "Cơ hội khác trong cùng dự án NICON",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Stage = OpportunityStage.Proposal,
        };
        var quote = new Quote
        {
            Code = "QT-2026-INPUT-02",
            Opportunity = sourceOpportunity,
            Customer = sourceOpportunity.Customer,
            CustomerId = sourceOpportunity.CustomerId,
            OperationalProjectId = _project.Id,
            OwnerUserId = _sales.Id,
            Status = QuoteStatus.Draft,
            CreatedByUserId = _sales.Id,
            UpdatedByUserId = _sales.Id,
        };
        _db.AddRange(otherOpportunity, quote);
        await _db.SaveChangesAsync();
        var request = ProjectRequest();
        request.Purpose = "ProcurementInputPricing";
        request.SourceOpportunityId = otherOpportunity.Id;
        request.SourceQuoteId = quote.Id;

        var error = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.CreateAsync(request, _sales.Id));

        Assert.Contains("đúng Dự án và Cơ hội", error.Message);
        Assert.False(await _db.DepartmentWorkPackages.AnyAsync(item => item.SourceQuoteId == quote.Id));
    }

    [Fact]
    public async Task FinanceReview_UsesPurposeSpecificChecklist_AndIndependentApproval()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.FinanceCommercialReview, _financeGroup, _accountantLead);
        var review = await _service.SaveFinanceReviewAsync(package.Id, new UpsertFinanceReviewRequest
        {
            ContractConditionsReviewed = true,
            GuaranteesReviewed = true,
            PaymentTermsReviewed = false,
            FinancialDossierReviewed = false,
            Findings = "Điều khoản tạm ứng cần đối chiếu với bảo lãnh.",
        }, _accountantStaff.Id);

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.SubmitFinanceReviewAsync(package.Id,
                new SubmitBusinessRecordRequest { RowVersion = review.RowVersion }, _accountantStaff.Id));

        review = await _service.SaveFinanceReviewAsync(package.Id, new UpsertFinanceReviewRequest
        {
            ContractConditionsReviewed = true,
            GuaranteesReviewed = true,
            PaymentTermsReviewed = true,
            FinancialDossierReviewed = false,
            Findings = "Đủ điều kiện trình duyệt.",
            RowVersion = review.RowVersion,
        }, _accountantStaff.Id);
        var storedReview = await _db.DepartmentFinanceReviews.SingleAsync(item => item.Id == review.Id);
        storedReview.RowVersion = BitConverter.GetBytes(1L);
        review.RowVersion = Convert.ToBase64String(storedReview.RowVersion);
        await _db.SaveChangesAsync();
        var preview = await _service.PreviewApprovalEmailAsync(package.Id, null, _accountantStaff.Id);
        review = (await _service.SubmitFinanceReviewAsync(package.Id,
            new SubmitBusinessRecordRequest { RowVersion = review.RowVersion, PreviewToken = preview.PreviewToken }, _accountantStaff.Id))!;
        var approved = await _service.DecideFinanceReviewAsync(package.Id,
            new DecideBusinessRecordRequest { Approved = true, RowVersion = review.RowVersion }, _accountantLead.Id);

        Assert.Equal("Approved", approved!.Status);
        Assert.Equal(_accountantLead.Id, approved.ReviewedByUserId);
    }

    [Fact]
    public async Task LegalTask_CannotBeSubmittedUntilPermitIsIssuedWithEvidence()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.LegalPermitting, _procurementGroup, _procurementLead);
        var task = new DepartmentWorkTask
        {
            WorkPackageId = package.Id,
            WbsCode = "L-01",
            Title = "Giấy phép xây dựng",
            DepartmentRoleGroupId = _procurementGroup.Id,
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            Status = WorkTaskStatus.InProgress,
            ProgressPercent = 80,
            PlannedStart = DateTime.UtcNow.Date.AddDays(-10),
            PlannedEnd = DateTime.UtcNow.Date.AddDays(10),
            CreatedByUserId = _procurementLead.Id,
            UpdatedByUserId = _warehouseStaff.Id,
        };
        var permit = new PermitChecklistItem
        {
            OperationalProjectId = _project.Id,
            WorkTask = task,
            PermitTypeCode = "gpxd",
            Status = PermitStatus.UnderReview,
            SubmittedAt = DateTime.UtcNow.AddDays(-3),
            SubmittedFilePath = "/files/business-documents/permits/gpxd-submitted.pdf",
            CreatedByUserId = _procurementLead.Id,
            UpdatedByUserId = _warehouseStaff.Id,
        };
        _db.PermitChecklistItems.Add(permit);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateProgressAsync(package.Id, task.Id,
                new UpdateDepartmentWorkTaskProgressRequest { Status = "Completed", ProgressPercent = 100 },
                _warehouseStaff.Id));

        permit.Status = PermitStatus.Issued;
        permit.IssuedAt = DateTime.UtcNow.AddDays(-1);
        permit.IssuedFilePath = "/files/business-documents/permits/gpxd-issued.pdf";
        await _db.SaveChangesAsync();
        var completed = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest { Status = "Completed", ProgressPercent = 100 },
            _warehouseStaff.Id);

        Assert.Equal("Completed", completed!.Status);
        Assert.Equal(100, completed.ProgressPercent);
    }

    [Fact]
    public async Task LegalTask_DepartmentMembershipAloneDoesNotAllowCancellation()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.LegalPermitting, _procurementGroup, _procurementLead);
        var task = new DepartmentWorkTask
        {
            WorkPackageId = package.Id,
            WbsCode = "L-01",
            Title = "Giấy phép xây dựng",
            DepartmentRoleGroupId = _procurementGroup.Id,
            AssigneeUserId = _procurementLead.Id,
            ApproverUserId = _pm.Id,
            Status = WorkTaskStatus.Planned,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        };
        _db.DepartmentWorkTasks.Add(task);
        await _db.SaveChangesAsync();
        var view = await _service.GetAsync(package.Id, _warehouseStaff.Id, canViewAll: false);
        var taskView = Assert.Single(view!.Tasks);
        Assert.False(taskView.CanUpdateProgress);
        Assert.False(taskView.CanCancel);

        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.UpdateProgressAsync(package.Id, task.Id,
                new UpdateDepartmentWorkTaskProgressRequest { Status = "Cancelled", RowVersion = taskView.RowVersion },
                _warehouseStaff.Id));

        Assert.Equal(WorkTaskStatus.Planned, task.Status);
    }

    [Fact]
    public async Task LegalTaskUpload_DiscardsTheFileIfThePermitIsRemovedBeforeTheAttachmentIsSaved()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.LegalPermitting, _procurementGroup, _procurementLead);
        var task = new DepartmentWorkTask
        {
            WorkPackageId = package.Id,
            WbsCode = "L-01",
            Title = "Hồ sơ PCCC",
            DepartmentRoleGroupId = _procurementGroup.Id,
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _pm.Id,
            Status = WorkTaskStatus.Planned,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
        };
        var permit = new PermitChecklistItem
        {
            OperationalProjectId = _project.Id,
            PermitTypeCode = "pccc",
            WorkTask = task,
        };
        _db.PermitChecklistItems.AddRange(permit, new PermitChecklistItem
        {
            OperationalProjectId = _project.Id,
            PermitTypeCode = "gpxd",
            IsRequired = true,
        });
        await _db.SaveChangesAsync();
        using var stream = new MemoryStream([1]);
        var file = new FormFile(stream, 0, stream.Length, "file", "evidence.pdf");
        var stored = new BusinessDocumentUploadResponse
        {
            Path = "/files/business-documents/work-tasks/evidence.pdf",
            OriginalFileName = "evidence.pdf",
            FileSize = stream.Length,
        };
        _taskStorage.Setup(storage => storage.StoreAsync(file, BusinessDocumentArea.WorkTasks, It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await new PermitRemovalService(_db).RemoveAsync(permit.Id, "Bỏ mục", _pm.Id);
                return stored;
            });
        _taskStorage.Setup(storage => storage.Delete(stored.Path, BusinessDocumentArea.WorkTasks)).Returns(true);
        var attachments = new WorkTaskAttachmentService(_db, _service, _taskStorage.Object,
            NullLogger<WorkTaskAttachmentService>.Instance);

        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            attachments.UploadAsync(package.Id, task.Id, file, _warehouseStaff.Id, canViewAll: false, default));

        Assert.Empty(_db.DepartmentWorkTaskAttachments);
        _taskStorage.Verify(storage => storage.Delete(stored.Path, BusinessDocumentArea.WorkTasks), Times.Once);
    }

    [Fact]
    public async Task LegalTask_ReturnRequiresReason_AndApproverCanVerify()
    {
        var package = AddBusinessPackage(WorkPackagePurpose.LegalPermitting, _procurementGroup, _procurementLead);
        var task = new DepartmentWorkTask
        {
            WorkPackageId = package.Id,
            WbsCode = "L-02",
            Title = "Thẩm duyệt PCCC",
            DepartmentRoleGroupId = _procurementGroup.Id,
            AssigneeUserId = _warehouseStaff.Id,
            ApproverUserId = _procurementLead.Id,
            Status = WorkTaskStatus.Completed,
            ProgressPercent = 100,
            PlannedStart = DateTime.UtcNow.Date.AddDays(-10),
            PlannedEnd = DateTime.UtcNow.Date.AddDays(10),
            CompletedAt = DateTime.UtcNow.AddHours(-1),
            CreatedByUserId = _procurementLead.Id,
            UpdatedByUserId = _warehouseStaff.Id,
        };
        _db.DepartmentWorkTasks.Add(task);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.VerifyTaskAsync(package.Id, task.Id,
                new VerifyDepartmentWorkTaskRequest { Confirm = false, Reason = "  " }, _procurementLead.Id));
        Assert.Equal(WorkTaskStatus.Completed, (await _db.DepartmentWorkTasks.FindAsync(task.Id))!.Status);

        var returned = await _service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = false, Reason = "Bổ sung bản đóng dấu." },
            _procurementLead.Id);
        Assert.Equal("InProgress", returned!.Status);
        Assert.Equal(1, returned.ProgressPercent);
        Assert.Null(returned.CompletedAt);

        task.Status = WorkTaskStatus.Completed;
        task.ProgressPercent = 100;
        task.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var verified = await _service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = true }, _procurementLead.Id);

        Assert.Equal("Verified", verified!.Status);
        Assert.Equal(_procurementLead.Id, verified.VerifiedByUserId);
        var history = await _db.DepartmentWorkPackageHistory
            .Where(item => item.EntityId == task.Id).Select(item => item.Action).ToListAsync();
        Assert.Contains("Returned", history);
        Assert.Contains("Verified", history);
    }

    private DepartmentWorkPackage AddBusinessPackage(WorkPackagePurpose purpose, RoleGroup group, ApplicationUser lead)
    {
        var package = new DepartmentWorkPackage
        {
            Code = $"WP-{purpose}-{Guid.NewGuid():N}"[..40],
            Kind = WorkPackageKind.Project,
            Purpose = purpose,
            Name = purpose.ToString(),
            OperationalProjectId = _project.Id,
            DepartmentRoleGroupId = group.Id,
            LeadUserId = lead.Id,
            Status = WorkPackageStatus.Active,
            CreatedByUserId = _pm.Id,
            UpdatedByUserId = _pm.Id,
        };
        _db.DepartmentWorkPackages.Add(package);
        _db.SaveChanges();
        return package;
    }

    [Theory]
    [InlineData("clear-both-dates")]
    [InlineData("clear-end-date")]
    [InlineData("after-tender-deadline")]
    public async Task TenderPlanningUpdate_RejectsInvalidDatesAndPreservesPlan(string scenario)
    {
        var tender = new Tender
        {
            Code = "TD-AUDIT-DATES-001",
            Name = "Goi thau nha may NICON - kiem tra ke hoach",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            SubmissionDeadline = DateTime.UtcNow.Date.AddDays(30),
            Status = TenderStatus.Preparing,
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        var create = ProjectRequest();
        create.Purpose = "TenderPlanning";
        create.SourceTenderId = tender.Id;
        var package = await _service.CreateAsync(create, _pm.Id);
        var originalStart = package.PlannedStart;
        var originalEnd = package.PlannedEnd;
        var originalHistoryCount = await _db.DepartmentWorkPackageHistory.CountAsync();
        var update = new UpdateDepartmentWorkPackageRequest
        {
            Name = package.Name,
            Status = package.Status,
            PlannedStart = scenario == "clear-both-dates" ? null : package.PlannedStart,
            PlannedEnd = scenario == "after-tender-deadline" ? tender.SubmissionDeadline!.Value.AddDays(1) : null,
            RowVersion = package.RowVersion,
        };

        // POST requires both dates and an end on/before the tender deadline.
        // PUT must enforce the same business invariant and preserve rejected data.
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateAsync(package.Id, update, _pm.Id));
        var persisted = await _db.DepartmentWorkPackages.AsNoTracking().SingleAsync(item => item.Id == package.Id);
        Assert.Equal(originalStart, persisted.PlannedStart);
        Assert.Equal(originalEnd, persisted.PlannedEnd);
        Assert.Equal(originalHistoryCount, await _db.DepartmentWorkPackageHistory.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletedPackage_IsNotReopenedWhileItsSourceIsArchived(bool fromTender)
    {
        var created = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var opportunity = new Opportunity { Name = "Nhà xưởng đã lưu trữ", CustomerId = _project.CustomerId };
        var package = await _db.DepartmentWorkPackages.SingleAsync(item => item.Id == created.Id);
        var tender = new Tender { Code = "TD-ARCHIVED", CustomerId = _project.CustomerId, Status = TenderStatus.Won };
        if (fromTender) package.SourceTender = tender;
        else package.SourceOpportunity = opportunity;
        package.Status = WorkPackageStatus.Completed;
        await _db.SaveChangesAsync();
        if (fromTender) tender.ArchivedAt = DateTime.UtcNow;
        else opportunity.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var current = (await _service.GetAsync(created.Id, _pm.Id, canViewAll: true))!;

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() => _service.UpdateAsync(created.Id,
            new UpdateDepartmentWorkPackageRequest
            {
                Name = current.Name,
                Status = "Active",
                PlannedStart = current.PlannedStart,
                PlannedEnd = current.PlannedEnd,
                RowVersion = current.RowVersion,
            }, _pm.Id));

        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
    }

    [Theory]
    [InlineData(TenderStatus.Won)]
    [InlineData(TenderStatus.Lost)]
    [InlineData(TenderStatus.Cancelled)]
    public async Task TerminalTender_RejectsReopeningCompletedPlanAndPreservesHistory(TenderStatus terminalStatus)
    {
        var tender = new Tender
        {
            Code = "TD-AUDIT-TERMINAL-001",
            Name = "Goi thau nha may NICON - ket qua cuoi",
            CustomerId = _project.CustomerId,
            OperationalProjectId = _project.Id,
            SubmissionDeadline = DateTime.UtcNow.Date.AddDays(30),
            Status = TenderStatus.Preparing,
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        var create = ProjectRequest();
        create.Purpose = "TenderPlanning";
        create.SourceTenderId = tender.Id;
        var package = await _service.CreateAsync(create, _pm.Id);
        var started = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = package.Name,
            Status = "Active",
            PlannedStart = package.PlannedStart,
            PlannedEnd = package.PlannedEnd,
            RowVersion = package.RowVersion,
        }, _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id), _procurementLead.Id);
        var completedTask = await _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest
            {
                Status = "Completed",
                ProgressPercent = 100,
                RowVersion = task.RowVersion,
            }, _warehouseStaff.Id);
        await _service.VerifyTaskAsync(package.Id, task.Id,
            new VerifyDepartmentWorkTaskRequest { Confirm = true, RowVersion = completedTask!.RowVersion },
            _procurementLead.Id);
        var closed = await _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
        {
            Name = started!.Name,
            Status = "Completed",
            PlannedStart = started.PlannedStart,
            PlannedEnd = started.PlannedEnd,
            RowVersion = (await _service.GetAsync(package.Id, _pm.Id, canViewAll: true))!.RowVersion,
        }, _pm.Id);
        tender.Status = terminalStatus;
        await _db.SaveChangesAsync();
        var originalHistoryCount = await _db.DepartmentWorkPackageHistory.CountAsync();

        // Customer requirement: a final tender result locks editing. Reopening its plan
        // through the generic work-package endpoint must not bypass that lock.
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() =>
            _service.UpdateAsync(package.Id, new UpdateDepartmentWorkPackageRequest
            {
                Name = closed!.Name,
                Status = "Active",
                PlannedStart = closed.PlannedStart,
                PlannedEnd = closed.PlannedEnd,
                RowVersion = closed.RowVersion,
            }, _pm.Id));
        Assert.Equal(WorkPackageStatus.Completed,
            (await _db.DepartmentWorkPackages.AsNoTracking().SingleAsync(item => item.Id == package.Id)).Status);
        Assert.Equal(terminalStatus,
            (await _db.Tenders.AsNoTracking().SingleAsync(item => item.Id == tender.Id)).Status);
        Assert.Equal(originalHistoryCount, await _db.DepartmentWorkPackageHistory.CountAsync());
        var readOnly = (await _service.GetAsync(package.Id, _procurementLead.Id, canViewAll: true))!;
        Assert.False(readOnly.CanManagePackage);
        Assert.False(readOnly.CanAssignTasks);
        Assert.All(readOnly.Tasks, item =>
        {
            Assert.False(item.CanUpdateProgress);
            Assert.False(item.CanVerify);
        });
    }

    [Fact]
    public async Task Task_IsNotOpenToAColleagueOfItsDepartment_ButToTheLeadAndThePackageManager()
    {
        var colleague = AddUser("PURCHASER", _procurementGroup);
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var task = await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-70"), _procurementLead.Id);
        (await _db.DepartmentWorkPackages.FindAsync(package.Id))!.Status = WorkPackageStatus.Active;
        await _db.SaveChangesAsync();
        Task<DepartmentWorkTaskResponse?> Progress(int caller, int percent) => _service.UpdateProgressAsync(package.Id, task.Id,
            new UpdateDepartmentWorkTaskProgressRequest { Status = "InProgress", ProgressPercent = percent }, caller);
        void GrantManage(int userId) => _permissions
            .Setup(item => item.HasAsync(userId, "work.packages.manage", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var refused = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => Progress(colleague.Id, 10));
        Assert.Equal("WORK_TASK_OPERATE_FORBIDDEN", refused.Code);
        var seen = Assert.Single((await _service.GetAsync(package.Id, colleague.Id, canViewAll: true))!.Tasks);
        Assert.False(seen.CanUpdateProgress);
        Assert.False(seen.CanDisable);
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() =>
            _service.DisableTaskAsync(package.Id, task.Id, seen.RowVersion, colleague.Id));
        // The manage right only counts in the department that owns the package.
        GrantManage(_sales.Id);
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => Progress(_sales.Id, 10));

        Assert.Equal(20, (await Progress(_procurementLead.Id, 20))!.ProgressPercent);
        GrantManage(colleague.Id);
        Assert.Equal(30, (await Progress(colleague.Id, 30))!.ProgressPercent);
    }

    [Fact]
    public async Task ProjectPackage_DoesNotOpenToATasksDepartmentOutsideTheProject()
    {
        var colleague = AddUser("PURCHASER", _procurementGroup);
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        await _service.AddTaskAsync(package.Id,
            TaskRequest(_warehouseStaff.Id, _procurementLead.Id, "SUP-71"), _procurementLead.Id);
        _access.Setup(item => item.GetAccessibleOperationalProjectIdsAsync(colleague.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        _access.Setup(item => item.CanViewOperationalProjectAsync(colleague.Id, _project.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        Assert.Null(await _service.GetAsync(package.Id, colleague.Id, canViewAll: false));
        Assert.Empty(await _service.VisiblePackageIdsAsync([package.Id], colleague.Id, CancellationToken.None));

        // The department's package manager may edit it, so may also open it.
        _permissions.Setup(item => item.HasAsync(colleague.Id, "work.packages.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        Assert.NotNull(await _service.GetAsync(package.Id, colleague.Id, canViewAll: false));
        Assert.Equal([package.Id], await _service.VisiblePackageIdsAsync([package.Id], colleague.Id, CancellationToken.None));
    }

    private CreateDepartmentWorkPackageRequest ProjectRequest() => new()
    {
        Kind = "Project",
        Name = "Chuẩn bị vật tư thi công",
        OperationalProjectId = _project.Id,
        DepartmentRoleGroupId = _procurementGroup.Id,
        LeadUserId = _procurementLead.Id,
        PlannedStart = DateTime.UtcNow.Date,
        PlannedEnd = DateTime.UtcNow.Date.AddDays(14),
    };

    [Fact]
    public async Task TaskPriority_IsSetByTheAssigneeOrTheAssignerAndKeptByAnEdit()
    {
        var package = await _service.CreateAsync(ProjectRequest(), _pm.Id);
        var request = TaskRequest(_warehouseStaff.Id, _procurementLead.Id);
        var task = await _service.AddTaskAsync(package.Id, request, _procurementLead.Id);
        Assert.Equal("Medium", task.Priority);
        var version = task.RowVersion;
        Task<DepartmentWorkTaskResponse?> Set(string priority, int caller) => _service.SetTaskPriorityAsync(
            package.Id, task.Id, new SetTaskPriorityRequest { Priority = priority, Reason = "Khách dời hạn bàn giao", RowVersion = version }, caller);

        // Assigned is not enough: the assignee also needs the progress permission.
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() => Set("Urgent", _warehouseStaff.Id));
        _permissions.Setup(item => item.HasAsync(_warehouseStaff.Id, "work.packages.progress", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var byAssignee = await Set("Urgent", _warehouseStaff.Id);
        Assert.Equal("Urgent", byAssignee!.Priority);
        Assert.True(byAssignee.CanSetPriority);
        await Assert.ThrowsAsync<DepartmentWorkPackageScopeException>(() => Set("Low", _sales.Id));
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => Set("Rất gấp", _warehouseStaff.Id));
        // A change needs a reason; the refusal keeps the level and writes no history.
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => _service.SetTaskPriorityAsync(
            package.Id, task.Id, new SetTaskPriorityRequest { Priority = "Low", Reason = "  ", RowVersion = version },
            _warehouseStaff.Id));

        _permissions.Setup(item => item.HasAsync(_procurementLead.Id, "work.packages.assign", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        version = byAssignee.RowVersion;
        var byLead = await Set("High", _procurementLead.Id);
        Assert.Equal("High", byLead!.Priority);
        var history = await _service.GetTaskPriorityHistoryAsync(package.Id, task.Id, _procurementLead.Id, canViewAll: true);
        Assert.Equal(new[] { "Urgent>High", "Medium>Urgent" }, history!.Select(item => $"{item.FromPriority}>{item.ToPriority}"));
        Assert.All(history!, item => Assert.Equal("Khách dời hạn bàn giao", item.Reason));

        request.RowVersion = byLead.RowVersion;
        var edited = await _service.UpdateTaskAsync(package.Id, task.Id, request, _procurementLead.Id);
        Assert.Equal("High", edited!.Priority);
    }

    private static UpsertDepartmentWorkTaskRequest TaskRequest(int assigneeId, int approverId, string wbs = "SUP-01") => new()
    {
        WbsCode = wbs,
        Title = "Lập kế hoạch cung ứng vật tư",
        AssigneeUserId = assigneeId,
        ApproverUserId = approverId,
        PlannedStart = DateTime.UtcNow.Date,
        PlannedEnd = DateTime.UtcNow.Date.AddDays(5),
    };

    private RoleGroup AddGroup(string code)
    {
        var group = new RoleGroup { Code = code, LabelKey = $"rbac.group.{code.ToLowerInvariant()}" };
        _db.RoleGroups.Add(group);
        _db.SaveChanges();
        return group;
    }

    private ApplicationUser AddUser(string roleCode, RoleGroup group, bool canAssign = false)
    {
        var role = new Role { Code = roleCode, Name = roleCode, RoleGroupId = group.Id, IsActive = true };
        if (roleCode == "PROCUREMENT" || canAssign)
        {
            var permission = _db.Permissions.SingleOrDefault(item =>
                item.Module == "work.packages" && item.Action == "assign") ??
                new Permission { Module = "work.packages", Action = "assign", IsActive = true };
            role.RolePermissions.Add(new RolePermission { Permission = permission });
        }
        var user = new ApplicationUser
        {
            PhoneNumber = $"09{_db.Users.Count() + 1:00000000}",
            Email = $"{roleCode.ToLowerInvariant()}@nihome.test",
            FullName = roleCode,
            Role = UserRole.USER,
            RoleEntity = role,
            IsActive = true,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    /// <summary>
    /// The Trưởng bộ phận of a department (NICON N-05): the one DEPT_HEAD role, with its rights
    /// held for that department only.
    /// </summary>
    private ApplicationUser AddHead(RoleGroup group, bool canAssign = false)
    {
        var role = _db.Roles.SingleOrDefault(item => item.Code == "DEPT_HEAD")
            ?? new Role { Code = "DEPT_HEAD", Name = "Department Head", IsActive = true, GrantsByDepartment = true };
        if (canAssign)
        {
            var permission = _db.Permissions.SingleOrDefault(item =>
                item.Module == "work.packages" && item.Action == "assign") ??
                new Permission { Module = "work.packages", Action = "assign", IsActive = true };
            role.RolePermissions.Add(new RolePermission { Permission = permission, RoleGroupId = group.Id });
        }
        var user = new ApplicationUser
        {
            PhoneNumber = $"09{_db.Users.Count() + 1:00000000}",
            Email = $"head.{group.Code.ToLowerInvariant()}.{_db.Users.Count() + 1}@nihome.test",
            FullName = $"Trưởng bộ phận {group.Code}",
            Role = UserRole.USER,
            RoleEntity = role,
            Department = group,
            IsActive = true,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    public void Dispose() => _db.Dispose();
}
