using ClosedXML.Excel;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// NICON N-05 (PRD v2 section 4): "Trưởng bộ phận" is one role tied to a department. A role with
/// GrantsByDepartment keeps one permission set per department, and each user receives only the set
/// of their own department. A wrong scope here would let one department head approve another's work.
/// </summary>
public sealed class DepartmentScopedGrantsTests : IDisposable
{
    private const string QuoteApprove = "crm.quotes.approve";
    private const string RfqAward = "proc.rfqs.award";
    private const string QuoteView = "crm.quotes.view";
    private const string Dashboard = "dashboard.view";

    private readonly AppDbContext _db;
    private readonly PermissionService _permissions;
    private readonly RoleService _roles;
    private readonly Role _head;
    private readonly int _salesGroupId;
    private readonly int _supplyGroupId;
    private readonly ApplicationUser _salesHead;
    private readonly ApplicationUser _supplyHead;

    public DepartmentScopedGrantsTests()
    {
        _db = DbContextFactory.Create();
        RbacSeeder.Seed(_db);
        _permissions = new PermissionService(_db);
        var notifications = new Mock<INotificationService>();
        _roles = new RoleService(_db, _permissions, new Mock<IAuditLogger>().Object, notifications.Object,
            new TranslationService(_db, new Microsoft.Extensions.Caching.Memory.MemoryCache(
                new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions())));

        _salesGroupId = _db.RoleGroups.Single(g => g.Code == RoleGroupCodes.Crm).Id;
        _supplyGroupId = _db.RoleGroups.Single(g => g.Code == RoleGroupCodes.Procurement).Id;
        _head = new Role { Code = "HEAD_TEST", Name = "Trưởng bộ phận (test)", GrantsByDepartment = true, IsActive = true };
        _db.Roles.Add(_head);
        _db.SaveChanges();
        Grant(QuoteApprove, _salesGroupId);
        Grant(QuoteView, _salesGroupId);
        Grant(RfqAward, _supplyGroupId);
        Grant(Dashboard, null);

        _salesHead = AddUser("0900100001", "Trần Quốc Huy", _head.Id, _salesGroupId);
        _supplyHead = AddUser("0900100002", "Nguyễn Thị Thu Trang", _head.Id, _supplyGroupId);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task EachHead_GetsOnlyTheSetOfTheirOwnDepartment()
    {
        var sales = await _permissions.GetForUserAsync(_salesHead.Id);
        var supply = await _permissions.GetForUserAsync(_supplyHead.Id);

        Assert.Contains(QuoteApprove, sales);
        Assert.DoesNotContain(RfqAward, sales);
        Assert.Contains(RfqAward, supply);
        Assert.DoesNotContain(QuoteApprove, supply);
        // A grant without a department applies to every head.
        Assert.Contains(Dashboard, sales);
        Assert.Contains(Dashboard, supply);
    }

    [Fact]
    public async Task HeadWithoutDepartment_GetsOnlyGrantsWithoutDepartment()
    {
        var unassigned = AddUser("0900100003", "Chưa có phòng", _head.Id, null);

        var granted = await _permissions.GetForUserAsync(unassigned.Id);

        Assert.Contains(Dashboard, granted);
        Assert.DoesNotContain(QuoteApprove, granted);
        Assert.DoesNotContain(RfqAward, granted);
    }

    [Fact]
    public async Task ApproverLookup_FindsOnlyTheHeadOfTheMatchingDepartment()
    {
        var approvers = await _permissions.FilterByRolePermissionAsync([_salesHead.Id, _supplyHead.Id], QuoteApprove);

        Assert.Equal([_salesHead.Id], approvers);
    }

    [Fact]
    public async Task MatrixEditor_ReadsAndWritesOneDepartmentAtATime()
    {
        var before = await _roles.GetRolePermissionsAsync(_head.Id, default, _salesGroupId);
        Assert.Equal([QuoteApprove, QuoteView], before!.Permissions);
        Assert.Equal(_salesGroupId, before.RoleGroupId);
        Assert.Empty((await _roles.GetRolePermissionsAsync(_head.Id))!.Permissions);

        var actor = AddSuperAdmin();
        var result = await _roles.UpdateRolePermissionsAsync(_head.Id,
            new UpdateRolePermissionsRequest { Permissions = [QuoteView] }, actor.Id, default, _salesGroupId);

        Assert.Equal(RoleWriteStatus.Success, result.Status);
        Assert.Equal([QuoteView], result.Value!.Permissions);
        // The supply department's set is untouched.
        Assert.Equal([RfqAward], (await _roles.GetRolePermissionsAsync(_head.Id, default, _supplyGroupId))!.Permissions);
        Assert.DoesNotContain(QuoteApprove, await _permissions.GetForUserAsync(_salesHead.Id));
    }

    [Fact]
    public async Task MatrixEditor_RequiresADepartmentOnlyForDepartmentRoles()
    {
        var actor = AddSuperAdmin();
        var request = new UpdateRolePermissionsRequest { Permissions = [QuoteView] };
        var ordinary = _db.Roles.Single(r => r.Code == RbacRoleCodes.Sale);

        var missing = await _roles.UpdateRolePermissionsAsync(_head.Id, request, actor.Id);
        var unexpected = await _roles.UpdateRolePermissionsAsync(ordinary.Id, request, actor.Id, default, _salesGroupId);

        Assert.Equal(RoleWriteStatus.InvalidRequest, missing.Status);
        Assert.Equal(RoleWriteStatus.InvalidRequest, unexpected.Status);
    }

    [Fact]
    public void Seed_GivesEachDepartmentItsDeclaredSet_AndIsIdempotent()
    {
        var defaults = RbacSeedData.Default;
        var bundle = new RbacSeedData.Bundle(
            defaults.BaseCatalog,
            defaults.BusinessRoles.Append(new PermissionCatalog.BusinessRole(
                "HEAD_SEED", "Head seed", "rbac.role.HEAD_SEED.label", "rbac.role.HEAD_SEED.description", null, true)).ToList(),
            new Dictionary<string, RbacSeedData.RolePermissionDefaults>(defaults.RolePermissions, StringComparer.OrdinalIgnoreCase)
            {
                ["HEAD_SEED"] = new([], [], new Dictionary<string, RbacSeedData.RolePermissionDefaults>
                {
                    [RoleGroupCodes.Crm] = new([QuoteApprove], []),
                    [RoleGroupCodes.Procurement] = new([RfqAward], []),
                }),
            },
            defaults.RoleGroups);

        RbacSeeder.Seed(_db, assemblies: null, seedData: bundle);
        var role = _db.Roles.Single(r => r.Code == "HEAD_SEED");
        var rows = _db.RolePermissions.Where(rp => rp.RoleId == role.Id)
            .Select(rp => new { rp.RoleGroupId, Code = rp.Permission.Module + "." + rp.Permission.Action }).ToList();

        Assert.True(role.GrantsByDepartment);
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.RoleGroupId == _salesGroupId && r.Code == QuoteApprove);
        Assert.Contains(rows, r => r.RoleGroupId == _supplyGroupId && r.Code == RfqAward);

        RbacSeeder.Seed(_db, assemblies: null, seedData: bundle);
        Assert.Equal(2, _db.RolePermissions.Count(rp => rp.RoleId == role.Id));
    }

    [Fact]
    public async Task MatrixExport_ShowsTheDepartmentRoleOnceForEachDepartment()
    {
        var exporter = new RbacMatrixExporter(_db, new FixedLanguage("vi"));

        var (content, fileName) = await exporter.ExportAsync(default);

        Assert.StartsWith("Ma-tran-quyen-", fileName);
        using var workbook = new XLWorkbook(new MemoryStream(content));
        var sheet = workbook.Worksheet(1);
        var headers = sheet.Row(1).CellsUsed().Select(c => c.GetString()).ToList();
        var salesColumn = headers.IndexOf($"{_head.Name} · rbac.group.crm") + 1;
        var supplyColumn = headers.IndexOf($"{_head.Name} · rbac.group.procurement") + 1;
        Assert.True(salesColumn > 0 && supplyColumn > 0, string.Join(" | ", headers));
        var approveRow = sheet.RowsUsed().Single(r => r.Cell(4).GetString() == QuoteApprove);
        Assert.Equal("✓", approveRow.Cell(salesColumn).GetString());
        Assert.Equal("", approveRow.Cell(supplyColumn).GetString());
        var roleSheet = workbook.Worksheet(2);
        Assert.Contains(roleSheet.RowsUsed(), r => r.Cell(1).GetString() == "HEAD_TEST" && r.Cell(4).GetValue<int>() == 2);
    }

    private void Grant(string code, int? roleGroupId)
    {
        var permission = _db.Permissions.Single(p => p.Module + "." + p.Action == code);
        _db.RolePermissions.Add(new RolePermission { RoleId = _head.Id, PermissionId = permission.Id, RoleGroupId = roleGroupId });
        _db.SaveChanges();
    }

    private ApplicationUser AddUser(string phone, string name, int roleId, int? departmentId)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = name,
            PasswordHash = "x",
            Role = UserRole.USER,
            RoleEntityId = roleId,
            DepartmentRoleGroupId = departmentId,
            IsActive = true,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    private ApplicationUser AddSuperAdmin()
    {
        var role = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        return AddUser("0900100009", "Quản trị hệ thống", role.Id, null);
    }

    private sealed class FixedLanguage(string lang) : IRequestLanguage
    {
        public string Lang { get; } = lang;
    }
}
