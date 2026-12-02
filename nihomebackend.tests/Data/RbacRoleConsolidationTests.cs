using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// NICON N-05: the one-time conversion to 16 roles. A database from before N-05 still holds the
/// retired roles; after the next startup every person has one of the 16 roles, keeps the
/// permissions they had, and approval steps name the new roles.
/// </summary>
public sealed class RbacRoleConsolidationTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly PermissionService _permissions;

    public RbacRoleConsolidationTests()
    {
        _db = DbContextFactory.Create();
        RbacSeeder.Seed(_db);
        _permissions = new PermissionService(_db);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task SalesManager_BecomesHeadOfKinhDoanh_WithTheGrantsAnAdminGaveTheOldRole()
    {
        var crm = Group(RoleGroupCodes.Crm);
        var legacy = LegacyRole(LegacyRbacRoleCodes.SalesManager, crm, "crm.quotes.view", "crm.leads.manage",
            // An administrator added this to Sales Manager; the head of Kinh doanh keeps it.
            "finance.payments.view");
        var huy = AddUser("0911000010", "Trần Quốc Huy", legacy.Id);

        RbacRoleConsolidation.Apply(_db);

        var head = _db.Roles.Single(r => r.Code == RbacRoleCodes.DepartmentHead);
        var user = _db.Users.Single(u => u.Id == huy.Id);
        Assert.Equal(head.Id, user.RoleEntityId);
        Assert.Equal(crm, user.DepartmentRoleGroupId);
        Assert.False(_db.Roles.Any(r => r.Code == LegacyRbacRoleCodes.SalesManager));
        var granted = await _permissions.GetForUserAsync(huy.Id);
        Assert.Contains("finance.payments.view", granted);
        Assert.Contains("crm.leads.manage", granted);
    }

    [Fact]
    public void DesignLead_AndViceDesignManager_WithTheSameGrant_GiveTheHeadOfThietKeOneRow()
    {
        // Both retired roles become DEPT_HEAD of Thiết kế. A grant they share, which the head does not
        // have yet, is copied once; a second copy breaks the unique index on (RoleId, PermissionId,
        // RoleGroupId) and stopped startup on PROD.
        var design = Group(RoleGroupCodes.Design);
        LegacyRole(LegacyRbacRoleCodes.DesignLead, design, "finance.payments.view");
        LegacyRole(LegacyRbacRoleCodes.ViceDesignManager, design, "finance.payments.view");

        RbacRoleConsolidation.Apply(_db);

        var head = _db.Roles.Single(r => r.Code == RbacRoleCodes.DepartmentHead);
        var permission = _db.Permissions.Single(p => p.Module + "." + p.Action == "finance.payments.view");
        Assert.Equal(1, _db.RolePermissions.Count(rp =>
            rp.RoleId == head.Id && rp.RoleGroupId == design && rp.PermissionId == permission.Id));
    }

    [Fact]
    public void Design_BecomesArchitect_AndCivilEngineer_BecomesSiteQaQc()
    {
        var design = LegacyRole(LegacyRbacRoleCodes.Design, Group(RoleGroupCodes.Design), "design.ifc.release");
        var civil = LegacyRole(LegacyRbacRoleCodes.CivilEngineer, Group(RoleGroupCodes.Construction));
        var nam = AddUser("0911000004", "Lê Hoàng Nam", design.Id);
        var dat = AddUser("0911000030", "Phan Văn Đạt", civil.Id);

        RbacRoleConsolidation.Apply(_db);

        Assert.Equal(RbacRoleCodes.Architect, RoleOf(nam.Id));
        Assert.Equal(RbacRoleCodes.SiteQaQc, RoleOf(dat.Id));
        Assert.False(_db.Roles.Any(r => r.Code == LegacyRbacRoleCodes.Design || r.Code == LegacyRbacRoleCodes.CivilEngineer));
    }

    [Fact]
    public void Qs_InAProjectTeam_BecomesSiteQs_OthersTenderQs()
    {
        var qs = LegacyRole(LegacyRbacRoleCodes.QuantitySurveyor, Group(RoleGroupCodes.Construction));
        var bao = AddUser("0911000006", "Hoàng Gia Bảo", qs.Id);
        var truong = AddUser("0911000026", "Mai Xuân Trường", qs.Id);
        var leftTeam = AddUser("0911000031", "Đã rời đội", qs.Id);
        var project = AddProject();
        AddTeamQs(project.Id, bao.Id, ended: false);
        AddTeamQs(project.Id, leftTeam.Id, ended: true);

        RbacRoleConsolidation.Apply(_db);

        Assert.Equal(RbacRoleCodes.SiteQs, RoleOf(bao.Id));
        Assert.Equal(RbacRoleCodes.TenderQs, RoleOf(truong.Id));
        Assert.Equal(RbacRoleCodes.TenderQs, RoleOf(leftTeam.Id));
    }

    [Fact]
    public void ApprovalSteps_NameTheNewRoles_AndASecondRunChangesNothing()
    {
        LegacyRole(LegacyRbacRoleCodes.SalesManager, Group(RoleGroupCodes.Crm));
        var workflow = new WorkflowConfig
        {
            Module = "contracts",
            Action = "sign",
            Name = "Ký hợp đồng bán ra",
            StepsJson = """[{"order":1,"name":"Trưởng phòng Kinh doanh xác nhận","approverRoleCode":"SALES_MANAGER","slaHours":24},{"order":2,"name":"Ban Giám đốc ký","approverRoleCode":"BGD","slaHours":48}]""",
        };
        _db.WorkflowConfigs.Add(workflow);
        _db.SaveChanges();

        var log = RbacRoleConsolidation.Apply(_db);

        var steps = _db.WorkflowConfigs.Single(w => w.Id == workflow.Id).StepsJson;
        Assert.Contains("\"DEPT_HEAD:CRM\"", steps);
        Assert.Contains("\"BGD\"", steps);
        Assert.Contains(log, line => line.Contains("contracts/sign"));
        Assert.Empty(RbacRoleConsolidation.Apply(_db));
    }

    [Fact]
    public void QsStep_BecomesTenderQs_AndTheLogAsksToCheckIt()
    {
        // A step has no project team, so the conversion cannot tell site QS from tender QS.
        LegacyRole(LegacyRbacRoleCodes.QuantitySurveyor, Group(RoleGroupCodes.Construction));
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "tenders",
            Action = "submit",
            Name = "Nộp hồ sơ dự thầu",
            StepsJson = """[{"order":1,"name":"QS soát chi phí","approverRoleCode":"QS","slaHours":24}]""",
        });
        _db.SaveChanges();

        var log = RbacRoleConsolidation.Apply(_db);

        Assert.Contains("\"TENDER_QS\"", _db.WorkflowConfigs.Single(w => w.Module == "tenders").StepsJson);
        Assert.Contains(log, line => line.Contains("tenders/submit") && line.Contains("SITE_QS"));
    }

    [Theory]
    [InlineData("""[{"roleCode":"PROCUREMENT_MANAGER","approverUserId":7}]""", "DEPT_HEAD:PROCUREMENT")]
    [InlineData("""[{"roleCode":"QS"},{"roleCode":"DESIGN_LEAD"}]""", "DEPT_HEAD:DESIGN")]
    public void StepRewrite_MapsEachRetiredRole(string json, string expected)
    {
        var rewritten = RbacRoleConsolidation.RewriteSteps(json);

        Assert.NotNull(rewritten);
        Assert.Contains($"\"{expected}\"", rewritten);
        Assert.Null(RbacRoleConsolidation.RewriteSteps("""[{"roleCode":"BGD"}]"""));
    }

    private int Group(string code) => _db.RoleGroups.Single(g => g.Code == code).Id;

    private Role LegacyRole(string code, int groupId, params string[] grants)
    {
        var role = new Role { Code = code, Name = code, RoleGroupId = groupId, IsActive = true, InitialPermissionsSeeded = true };
        _db.Roles.Add(role);
        _db.SaveChanges();
        foreach (var grant in grants)
        {
            var permission = _db.Permissions.Single(p => p.Module + "." + p.Action == grant);
            _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        }
        _db.SaveChanges();
        return role;
    }

    private ApplicationUser AddUser(string phone, string name, int roleId)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = name,
            Email = $"{phone}@nicon.vn",
            PasswordHash = "x",
            Role = UserRole.USER,
            RoleEntityId = roleId,
            IsActive = true,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    private string RoleOf(int userId) =>
        _db.Users.Where(u => u.Id == userId).Select(u => u.RoleEntity!.Code).Single();

    private OperationalProject AddProject()
    {
        var customer = new Customer { Name = "Công ty May An Phú", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();
        var project = new OperationalProject { Code = "PJ-2026-0101", Name = "Nhà máy may An Phú", CustomerId = customer.Id };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        return project;
    }

    private void AddTeamQs(int projectId, int userId, bool ended)
    {
        var member = new OperationalProjectMember
        {
            OperationalProjectId = projectId,
            UserId = userId,
            Position = "QS công trường",
            StartedAt = DateTime.UtcNow.AddMonths(-2),
            EndedAt = ended ? DateTime.UtcNow.AddDays(-1) : null,
        };
        member.Roles.Add(new OperationalProjectMemberRole
        {
            RoleCode = ProjectTeamRoleCode.QuantitySurveyor,
            StartedAt = member.StartedAt,
            EndedAt = member.EndedAt,
        });
        _db.OperationalProjectMembers.Add(member);
        _db.SaveChanges();
    }
}
