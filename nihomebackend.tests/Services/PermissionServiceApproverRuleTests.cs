using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class PermissionServiceApproverRuleTests : IDisposable
{
    private const string OpenRecord = "crm.contracts.view";
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly PermissionService _sut;
    private readonly RoleGroup _crm;
    private readonly RoleGroup _procurement;
    private readonly RoleGroup _finance;

    public PermissionServiceApproverRuleTests()
    {
        _sut = new PermissionService(_db);
        _crm = AddGroup("CRM");
        _procurement = AddGroup("PROCUREMENT");
        _finance = AddGroup("FINANCE");
        AddRole("LEGAL_OFFICER");
        AddRole("ACCOUNTANT", _finance);
        AddRole("DEPT_HEAD");
        AddRole("SALE", _crm);
    }

    public void Dispose() => _db.Dispose();

    private RoleGroup AddGroup(string code)
    {
        var group = _db.RoleGroups.Add(new RoleGroup { Code = code, LabelKey = "rbac.group." + code }).Entity;
        _db.SaveChanges();
        return group;
    }

    private Role AddRole(string code, RoleGroup? group = null, bool grantRecordView = true)
    {
        var role = _db.Roles.Add(new Role { Code = code, Name = code, RoleGroupId = group?.Id }).Entity;
        _db.SaveChanges();
        if (!grantRecordView) return role;
        var permission = _db.Permissions.SingleOrDefault(p => p.Module == "crm.contracts" && p.Action == "view")
            ?? _db.Permissions.Add(new Permission { Module = "crm.contracts", Action = "view" }).Entity;
        _db.SaveChanges();
        _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        _db.SaveChanges();
        return role;
    }

    private int AddUser(string roleCode, string email, RoleGroup? department = null, bool active = true)
    {
        var user = _db.Users.Add(new ApplicationUser
        {
            Email = email,
            FullName = email,
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            IsActive = active,
            RoleEntity = _db.Roles.Single(role => role.Code == roleCode),
            DepartmentRoleGroupId = department?.Id,
        }).Entity;
        _db.SaveChanges();
        // A user takes the department of the role's group on save; a hand-set department wins for roles with no group.
        user.DepartmentRoleGroupId = department?.Id ?? user.DepartmentRoleGroupId;
        _db.SaveChanges();
        return user.Id;
    }

    private async Task<HashSet<int>> Who(ApproverRule rule, params int[] among) =>
        (await _sut.FilterByApproverRuleAsync(among, rule, [OpenRecord])).ToHashSet();

    [Fact]
    public async Task ARoleOffersItsPeopleAndNobodyElse()
    {
        var legal = AddUser("LEGAL_OFFICER", "phap@nicon.vn");
        var accountant = AddUser("ACCOUNTANT", "kt@nicon.vn");

        var offered = await Who(new ApproverRule(["LEGAL_OFFICER"], []), legal, accountant);

        Assert.Equal([legal], offered);
    }

    [Fact]
    public async Task SeveralRolesOfferTheirPeopleTogether()
    {
        var legal = AddUser("LEGAL_OFFICER", "phap@nicon.vn");
        var accountant = AddUser("ACCOUNTANT", "kt@nicon.vn");
        var sale = AddUser("SALE", "kd@nicon.vn");

        var offered = await Who(new ApproverRule(["LEGAL_OFFICER", "ACCOUNTANT"], []), legal, accountant, sale);

        Assert.Equal([legal, accountant], offered.Order());
    }

    [Fact]
    public async Task ADepartmentEntryOffersOnlyThatDepartmentsHeads()
    {
        var crmHead = AddUser("DEPT_HEAD", "tbp-kd@nicon.vn", _crm);
        var procurementHead = AddUser("DEPT_HEAD", "tbp-cu@nicon.vn", _procurement);

        Assert.Equal([crmHead], await Who(new ApproverRule(["DEPT_HEAD:CRM"], []), crmHead, procurementHead));
        Assert.Equal([crmHead, procurementHead], (await Who(new ApproverRule(["DEPT_HEAD"], []), crmHead, procurementHead)).Order());
    }

    [Fact]
    public async Task ARoleGroupOffersItsDepartmentAndItsRoles()
    {
        var accountant = AddUser("ACCOUNTANT", "kt@nicon.vn");
        var financeHead = AddUser("DEPT_HEAD", "tbp-tc@nicon.vn", _finance);
        var crmHead = AddUser("DEPT_HEAD", "tbp-kd@nicon.vn", _crm);

        var offered = await Who(new ApproverRule([], ["FINANCE"]), accountant, financeHead, crmHead);

        Assert.Equal([accountant, financeHead], offered.Order());
    }

    [Fact]
    public async Task APersonWhoCannotOpenTheRecordIsNeverOffered()
    {
        AddRole("OUTSIDER", grantRecordView: false);
        var outsider = AddUser("OUTSIDER", "ngoai@nicon.vn");

        Assert.Empty(await Who(new ApproverRule(["OUTSIDER"], []), outsider));
    }

    [Fact]
    public async Task AnInactivePersonOrRoleIsNeverOffered()
    {
        var gone = AddUser("LEGAL_OFFICER", "nghi@nicon.vn", active: false);
        var stays = AddUser("ACCOUNTANT", "kt@nicon.vn");
        _db.Roles.Single(role => role.Code == "ACCOUNTANT").IsActive = false;
        _db.SaveChanges();

        Assert.Empty(await Who(new ApproverRule(["LEGAL_OFFICER", "ACCOUNTANT"], []), gone, stays));
    }

    [Fact]
    public async Task ARuleWithNoRolesOrGroupsOffersNobody()
    {
        var legal = AddUser("LEGAL_OFFICER", "phap@nicon.vn");

        Assert.Empty(await Who(ApproverRule.None, legal));
    }

    [Fact]
    public void TheKeyIgnoresOrderAndCase()
    {
        Assert.Equal(new ApproverRule(["b", "a:x"], ["g"]).Key, new ApproverRule(["A:X", "B"], ["G"]).Key);
        Assert.NotEqual(new ApproverRule(["a"], []).Key, new ApproverRule([], ["a"]).Key);
    }
}
