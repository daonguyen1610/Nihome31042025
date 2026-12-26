using Microsoft.EntityFrameworkCore;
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

/// <summary>M-03 / QT-02: a new tender hands one tender-plan package to each responsible department.</summary>
public sealed class TenderPlanningServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IDepartmentWorkPackageService> _packages = new();
    private readonly List<CreateDepartmentWorkPackageRequest> _requests = [];
    private readonly Dictionary<string, int> _groups = [];
    private int _nextPackageId = 100;

    public TenderPlanningServiceTests()
    {
        _packages.Setup(x => x.CreateAsync(It.IsAny<CreateDepartmentWorkPackageRequest>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CreateDepartmentWorkPackageRequest request, int _, CancellationToken _) =>
            {
                _requests.Add(request);
                return new DepartmentWorkPackageResponse { Id = _nextPackageId++ };
            });
    }

    public void Dispose() => _db.Dispose();

    private TenderPlanningService Service() =>
        new(_db, _packages.Object, new PermissionService(_db), NullLogger<TenderPlanningService>.Instance);

    [Fact]
    public async Task NewTender_HandsOnePackagePerDepartment_ToThePickedLead_UntilTheSubmissionDay()
    {
        var assign = await SeedPermissionAsync();
        var heads = new Dictionary<string, int>();
        foreach (var code in new[] { RoleGroupCodes.Crm, RoleGroupCodes.Design, RoleGroupCodes.Construction, RoleGroupCodes.Procurement })
        {
            heads[code] = await AddHeadAsync(code, assign);
            await AddUserAsync(code, $"{code}_STAFF", null); // no assign permission: never the head
        }
        // The plan ends on the submission day itself, which the work-package rule accepts.
        // 23:30 UTC is 06:30 the next day in Vietnam, so that day is the submission day (issue #841).
        var tenderId = await AddTenderAsync(TenderStatus.Preparing, withProject: true,
            deadline: DateTime.UtcNow.Date.AddDays(10).AddHours(23).AddMinutes(30));

        var result = await Service().CreateDefaultPlanAsync(tenderId, callerUserId: 1, heads, CancellationToken.None);

        Assert.All(result.Departments, item => Assert.NotNull(item.WorkPackageId));
        Assert.Equal([RoleGroupCodes.Crm, RoleGroupCodes.Design, RoleGroupCodes.Construction, RoleGroupCodes.Procurement],
            result.Departments.Select(item => item.DepartmentCode));
        Assert.All(_requests, request =>
        {
            Assert.Equal(nameof(WorkPackagePurpose.TenderPlanning), request.Purpose);
            Assert.Equal(nameof(WorkPackageKind.Project), request.Kind);
            Assert.Equal(tenderId, request.SourceTenderId);
            Assert.Equal(DateTime.UtcNow.Date.AddDays(11), request.PlannedEnd);
        });
        Assert.Equal(heads.Values, _requests.Select(request => request.LeadUserId));
    }

    [Fact]
    public async Task PickOutsideTheLeadHolders_IsRejected_AndNoPackageIsCreated()
    {
        // Someone who may only assign work does not hold the lead permission: the requester cannot pick them.
        var lead = await SeedPermissionAsync();
        var assign = await SeedAssignPermissionAsync();
        await AddHeadAsync(RoleGroupCodes.Crm, lead);
        var pm = await AddUserAsync(RoleGroupCodes.Crm, "PM", assign);
        var tenderId = await AddTenderAsync(TenderStatus.Preparing, withProject: true, DateTime.UtcNow.AddDays(5));
        var result = await Service().CreateDefaultPlanAsync(
            tenderId, 1, new Dictionary<string, int> { [RoleGroupCodes.Crm] = pm }, CancellationToken.None);
        Assert.Equal("Rejected", result.Departments.Single(x => x.DepartmentCode == RoleGroupCodes.Crm).SkippedReason);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task Department_WithoutAPickOrAlreadyPlanned_IsSkippedWithAReason()
    {
        var assign = await SeedPermissionAsync();
        var crm = await AddHeadAsync(RoleGroupCodes.Crm, assign);
        var design = await AddHeadAsync(RoleGroupCodes.Design, assign);
        // Construction has a holder but the requester picked nobody: no one is chosen for them.
        await AddHeadAsync(RoleGroupCodes.Construction, assign);
        var procurement = await AddHeadAsync(RoleGroupCodes.Procurement, assign);
        var picks = new Dictionary<string, int>
        {
            [RoleGroupCodes.Crm] = crm,
            [RoleGroupCodes.Design] = design,
            [RoleGroupCodes.Procurement] = procurement,
        };
        var tenderId = await AddTenderAsync(TenderStatus.Preparing, withProject: true, DateTime.UtcNow.AddDays(5));
        _packages.Setup(x => x.CreateAsync(It.Is<CreateDepartmentWorkPackageRequest>(r => r.DepartmentRoleGroupId == _groups[RoleGroupCodes.Procurement]),
                It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DepartmentWorkPackageOperationException("Lead is not allowed."));

        var first = await Service().CreateDefaultPlanAsync(tenderId, 1, picks, CancellationToken.None);

        Assert.Equal("NoLeadPicked", first.Departments.Single(x => x.DepartmentCode == RoleGroupCodes.Construction).SkippedReason);
        Assert.Equal("Rejected", first.Departments.Single(x => x.DepartmentCode == RoleGroupCodes.Procurement).SkippedReason);
        Assert.Equal(2, first.Departments.Count(x => x.WorkPackageId.HasValue));

        // Running again never doubles a department's package.
        await AddPlanPackageAsync(tenderId, _groups[RoleGroupCodes.Crm]);
        var second = await Service().CreateDefaultPlanAsync(tenderId, 1, picks, CancellationToken.None);
        Assert.Equal("AlreadyPlanned", second.Departments.Single(x => x.DepartmentCode == RoleGroupCodes.Crm).SkippedReason);
    }

    [Fact]
    public async Task LeadOptions_ListEveryHolderOfTheLeadPermission_PerDepartment_AndPickNobody()
    {
        var lead = await SeedPermissionAsync();
        var assign = await SeedAssignPermissionAsync();
        var first = await AddHeadAsync(RoleGroupCodes.Crm, lead);
        var second = await AddHeadAsync(RoleGroupCodes.Crm, lead);
        await AddUserAsync(RoleGroupCodes.Crm, "PM", assign);
        var options = await Service().ListLeadOptionsAsync(CancellationToken.None);
        Assert.Equal([RoleGroupCodes.Crm, RoleGroupCodes.Design, RoleGroupCodes.Construction, RoleGroupCodes.Procurement],
            options.Select(item => item.DepartmentCode));
        Assert.Equal([first, second], options.Single(item => item.DepartmentCode == RoleGroupCodes.Crm).Users.Select(user => user.Id).Order());
        Assert.Empty(options.Single(item => item.DepartmentCode == RoleGroupCodes.Design).Users);
    }

    [Theory]
    [InlineData(false, TenderStatus.Preparing)]
    [InlineData(true, TenderStatus.Submitted)]
    public async Task TenderWithoutProjectOrNoLongerPreparing_GetsNoPlan(bool withProject, TenderStatus status)
    {
        var assign = await SeedPermissionAsync();
        await AddHeadAsync(RoleGroupCodes.Crm, assign);
        var tenderId = await AddTenderAsync(status, withProject, DateTime.UtcNow.AddDays(5));

        var result = await Service().CreateDefaultPlanAsync(tenderId, 1, new Dictionary<string, int>(), CancellationToken.None);

        Assert.Empty(result.Departments);
        Assert.Empty(_requests);
    }

    private async Task<Permission> SeedPermissionAsync()
    {
        foreach (var code in new[] { RoleGroupCodes.Crm, RoleGroupCodes.Design, RoleGroupCodes.Construction, RoleGroupCodes.Procurement })
        {
            var group = new RoleGroup { Code = code, LabelKey = $"rbac.group.{code.ToLowerInvariant()}" };
            _db.RoleGroups.Add(group);
            await _db.SaveChangesAsync();
            _groups[code] = group.Id;
        }
        var permission = new Permission { Module = "work.packages", Action = TenderPlanningService.LeadPermission[("work.packages.".Length)..] };
        _db.Permissions.Add(permission);
        await _db.SaveChangesAsync();
        return permission;
    }

    private async Task<Permission> SeedAssignPermissionAsync()
    {
        var permission = new Permission { Module = "work.packages", Action = "assign" };
        _db.Permissions.Add(permission);
        await _db.SaveChangesAsync();
        return permission;
    }

    private async Task<int> AddUserAsync(string groupCode, string roleCode, Permission? permission)
    {
        var role = new Role { Code = roleCode, Name = roleCode, RoleGroupId = _groups[groupCode] };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        if (permission is not null)
            _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        var user = new ApplicationUser
        {
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            Email = $"{roleCode.ToLowerInvariant()}@nicon.test",
            RoleEntityId = role.Id,
            IsActive = true,
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<int> AddHeadAsync(string groupCode, Permission permission)
    {
        var role = await _db.Roles.SingleOrDefaultAsync(r => r.Code == RbacRoleCodes.DepartmentHead);
        if (role is null)
        {
            role = new Role { Code = RbacRoleCodes.DepartmentHead, Name = "Department Head", GrantsByDepartment = true };
            _db.Roles.Add(role);
            await _db.SaveChangesAsync();
        }
        _db.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = permission.Id,
            RoleGroupId = _groups[groupCode],
        });
        var user = new ApplicationUser
        {
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            Email = $"head.{groupCode.ToLowerInvariant()}@nicon.test",
            RoleEntityId = role.Id,
            DepartmentRoleGroupId = _groups[groupCode],
            IsActive = true,
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<int> AddTenderAsync(TenderStatus status, bool withProject, DateTime deadline, int? projectManagerUserId = null)
    {
        var customer = new Customer { Name = "Chủ đầu tư", Type = CustomerType.Company, SourceCode = "referral" };
        OperationalProject? project = withProject ? new OperationalProject { Code = "PJ-T", Name = "Nhà xưởng", Customer = customer, ProjectManagerUserId = projectManagerUserId } : null;
        var tender = new Tender
        {
            Code = "GT-001",
            Name = "Gói thầu nhà xưởng",
            Customer = customer,
            OperationalProject = project,
            InvitationSource = "Direct",
            InvitationReceivedByUserId = 1,
            SubmissionDeadline = deadline,
            Status = status,
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();
        return tender.Id;
    }

    private async Task AddPlanPackageAsync(int tenderId, int groupId)
    {
        _db.DepartmentWorkPackages.Add(new DepartmentWorkPackage
        {
            Code = "WP-CRM",
            Name = "Kế hoạch đấu thầu",
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.TenderPlanning,
            Status = WorkPackageStatus.Planned,
            LeadUserId = 1,
            CreatedByUserId = 1,
            SourceTenderId = tenderId,
            DepartmentRoleGroupId = groupId,
        });
        await _db.SaveChangesAsync();
    }
}
