using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class WorkflowConfigServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly WorkflowConfigService _sut;

    public WorkflowConfigServiceTests()
    {
        _db = DbContextFactory.Create();
        _db.Roles.AddRange(new Role { Code = "SALES_LEAD", Name = "SALES_LEAD" }, new Role { Code = "BOARD", Name = "BOARD" },
            new Role { Code = "DEPT_HEAD", Name = "Trưởng bộ phận", GrantsByDepartment = true },
            new Role { Code = "ADMIN", Name = "ADMIN", IsSystem = true });
        _db.RoleGroups.AddRange(new RoleGroup { Code = "CRM", LabelKey = "rbac.group.crm" },
            new RoleGroup { Code = "FINANCE", LabelKey = "rbac.group.finance" });
        _db.SaveChanges();
        _sut = new WorkflowConfigService(_db, new PermissionService(_db), NullLogger<WorkflowConfigService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private void Grant(string role, params string[] codes)
    {
        foreach (var code in codes)
        {
            var at = code.LastIndexOf('.');
            var (module, action) = (code[..at], code[(at + 1)..]);
            var permission = _db.Permissions.SingleOrDefault(p => p.Module == module && p.Action == action)
                ?? _db.Permissions.Add(new Permission { Module = module, Action = action }).Entity;
            _db.SaveChanges();
            _db.RolePermissions.Add(new RolePermission
            {
                RoleId = _db.Roles.Single(r => r.Code == role).Id,
                PermissionId = permission.Id,
            });
            _db.SaveChanges();
        }
    }

    private static readonly string[] OpenQuote = ["crm.quotes.view", "crm.quotes.approve"];

    private void AddUser(string role, string email, string? department = null)
    {
        _db.Users.Add(new ApplicationUser
        {
            Email = email,
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            FullName = email,
            IsActive = true,
            RoleEntity = _db.Roles.Single(r => r.Code == role),
            DepartmentRoleGroupId = department is null ? null : _db.RoleGroups.Single(g => g.Code == department).Id,
        });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Create_RejectsAStepWithoutRoles()
    {
        var request = Req(module: "contracts", action: "sign", steps: [(1, "Bước duyệt", "")]);

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(request));

        Assert.Equal("WORKFLOW_STEP_ROLES_REQUIRED", error.Code);
        Assert.Empty(_db.WorkflowConfigs);
    }

    [Fact]
    public async Task Create_RejectsAStepWithoutAName()
    {
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "  ", "BOARD")])));

        Assert.Equal("WORKFLOW_STEP_NAME_REQUIRED", error.Code);
    }

    [Theory]
    [InlineData("GHOST")]
    [InlineData("ADMIN")]
    [InlineData("BOARD:CRM")]
    [InlineData("DEPT_HEAD:NOPE")]
    public async Task Create_RejectsARoleThatIsMissingSystemOrNotPerDepartment(string role)
    {
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Duyệt", role)])));

        Assert.Equal("WORKFLOW_STEP_ROLE_INVALID", error.Code);
    }

    [Fact]
    public async Task Create_KeepsSeveralRolesAndRoleGroupsOnOneStep()
    {
        var request = Req(steps: [(1, "Soát xét", "BOARD")]);
        request.Steps[0].ApproverRoles = ["board", "DEPT_HEAD:CRM"];
        request.Steps[0].ApproverRoleGroups = ["FINANCE"];

        var step = Assert.Single((await _sut.CreateAsync(request)).Steps);

        Assert.Equal(["board", "DEPT_HEAD:CRM"], step.ApproverRoles);
        Assert.Equal(["FINANCE"], step.ApproverRoleGroups);
    }

    [Fact]
    public async Task Get_NamesStepsNobodyCanBePickedFor()
    {
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "contracts",
            Action = "sign",
            Name = "Ký hợp đồng",
            StepsJson = """[{"order":1,"name":"Cũ","approverRoles":["GHOST"],"slaHours":24},{"order":2,"name":"Ký","approverRoles":["BOARD"],"slaHours":24}]""",
        });
        await _db.SaveChangesAsync();

        var issues = (await _sut.ListAsync()).Single().StepIssues;

        Assert.Equal([(1, "RoleMissing"), (2, "NoHolder")], issues.Select(x => (x.Order, x.Issue)));
    }

    [Fact]
    public async Task ApproverOptions_OfferEachRoleWithOnlyThePeopleWhoCanAlsoOpenTheRecord()
    {
        Grant("BOARD", OpenQuote);
        Grant("SALES_LEAD", "crm.quotes.approve");
        AddUser("BOARD", "bgd@nicon.vn");
        AddUser("SALES_LEAD", "khong-xem-duoc@nicon.vn");

        var options = await _sut.ApproverOptionsAsync("quotes", "approve");

        Assert.Equal(["bgd@nicon.vn"], options.Roles.Single(role => role.Value == "BOARD").People.Select(person => person.Name));
        Assert.Empty(options.Roles.Single(role => role.Value == "SALES_LEAD").People);
        Assert.DoesNotContain(options.Roles, role => role.Value == "ADMIN");
    }

    [Fact]
    public async Task ApproverOptions_OfferADepartmentRoleOncePerDepartment_AndEveryRoleGroup()
    {
        Grant("DEPT_HEAD", OpenQuote);
        AddUser("DEPT_HEAD", "tbp-kd@nicon.vn", department: "CRM");
        AddUser("DEPT_HEAD", "tbp-tc@nicon.vn", department: "FINANCE");

        var options = await _sut.ApproverOptionsAsync("quotes", "approve");

        Assert.Equal(["DEPT_HEAD", "DEPT_HEAD:CRM", "DEPT_HEAD:FINANCE"],
            options.Roles.Where(role => role.Value.StartsWith("DEPT_HEAD")).Select(role => role.Value));
        Assert.Equal(["tbp-kd@nicon.vn"], options.Roles.Single(role => role.Value == "DEPT_HEAD:CRM").People.Select(person => person.Name));
        Assert.Equal(["CRM", "FINANCE"], options.RoleGroups.Select(group => group.Value));
        Assert.Equal(["tbp-tc@nicon.vn"], options.RoleGroups.Single(group => group.Value == "FINANCE").People.Select(person => person.Name));
    }

    [Fact]
    public async Task Update_AWorkflowThatIsOff_CarriesNoWarnings()
    {
        var created = await _sut.CreateAsync(Req());
        var off = Req();
        off.IsActive = false;

        Assert.Empty((await _sut.UpdateAsync(created.Id, off))!.StepIssues);
    }

    [Fact]
    public async Task QuoteWorkflow_HolderWithoutEmail_OnlyCountsAsMissing_WhileTheRequestEmailIsOn()
    {
        Grant("SALES_LEAD", OpenQuote);
        AddUser("SALES_LEAD", "khong-co-email");
        var template = ApprovalEmailCatalog.Find(QuoteApprovalEmailService.Requested)!;
        _db.ApprovalEmailTemplates.Add(new ApprovalEmailTemplate { Code = template.Code, SubjectVi = template.DefaultSubject, BodyVi = template.DefaultBody });
        _db.SaveChanges();
        var saved = await _sut.CreateAsync(Req());
        Assert.Equal([(1, "NoHolder")], saved.StepIssues.Select(x => (x.Order, x.Issue)));

        // Decision 11/12/2026: a switched-off email never needs an address.
        _db.ApprovalEmailTemplates.Single(t => t.Code == QuoteApprovalEmailService.Requested).Enabled = false;
        _db.SaveChanges();

        Assert.Empty((await _sut.GetByIdAsync(saved.Id))!.StepIssues);
    }

    private static UpsertWorkflowConfigRequest Req(
        string module = "quotes",
        string action = "approve",
        string name = "Duyệt báo giá",
        params (int order, string name, string role)[] steps)
    {
        if (steps.Length == 0)
        {
            steps = new[] { (1, "Trưởng nhóm", "SALES_LEAD") };
        }
        return new UpsertWorkflowConfigRequest
        {
            Module = module,
            Action = action,
            Name = name,
            IsActive = true,
            SortOrder = 0,
            Steps = steps.Select(s => new WorkflowStepRequest
            {
                Order = s.order,
                Name = s.name,
                ApproverRoles = s.role.Length == 0 ? [] : [s.role],
                SlaHours = 24,
            }).ToList(),
        };
    }

    // ---------------- Create ----------------

    [Fact]
    public async Task Create_PersistsWorkflow_WithSortedSteps()
    {
        var result = await _sut.CreateAsync(Req(
            steps: new[] { (2, "Giám đốc", "BOARD"), (1, "Trưởng nhóm", "SALES_LEAD") }));

        Assert.True(result.Id > 0);
        Assert.Equal("quotes", result.Module);
        Assert.Equal("approve", result.Action);
        Assert.Equal(2, result.Steps.Count);
        Assert.Equal(1, result.Steps[0].Order);
        Assert.Equal(["SALES_LEAD"], result.Steps[0].ApproverRoles);
        Assert.Equal(2, result.Steps[1].Order);
    }

    [Fact]
    public async Task Create_NormalizesModuleAndActionToLowercase()
    {
        var result = await _sut.CreateAsync(Req(module: "QUOTES", action: "Approve"));
        Assert.Equal("quotes", result.Module);
        Assert.Equal("approve", result.Action);
    }

    [Fact]
    public async Task Create_DuplicateModuleActionPair_Throws()
    {
        await _sut.CreateAsync(Req());
        await Assert.ThrowsAsync<WorkflowConfigDuplicateException>(
            () => _sut.CreateAsync(Req()));
    }

    [Fact]
    public async Task Create_WithEmptySteps_Throws()
    {
        var req = Req();
        req.Steps.Clear();
        await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(req));
    }

    [Fact]
    public async Task Create_WithDuplicateStepOrder_Throws()
    {
        var req = Req(steps: new[] { (1, "A", "SALES_LEAD"), (1, "B", "BOARD") });
        await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(req));
    }

    // ---------------- Update ----------------

    [Fact]
    public async Task Update_ChangesFields_AndReserializesSteps()
    {
        var created = await _sut.CreateAsync(Req());

        var req = Req(module: "quotes", action: "approve", name: "Renamed",
            steps: new[] { (1, "Trưởng nhóm", "SALES_LEAD"), (2, "Giám đốc", "BOARD") });
        req.Description = "Updated";
        req.IsActive = false;

        var updated = await _sut.UpdateAsync(created.Id, req);

        Assert.NotNull(updated);
        Assert.Equal("Renamed", updated!.Name);
        Assert.False(updated.IsActive);
        Assert.Equal("Updated", updated.Description);
        Assert.Equal(2, updated.Steps.Count);
    }

    [Fact]
    public async Task Update_MissingId_ReturnsNull()
    {
        var result = await _sut.UpdateAsync(9999, Req());
        Assert.Null(result);
    }

    [Fact]
    public async Task Update_DuplicateModuleActionPairOnDifferentRow_Throws()
    {
        var a = await _sut.CreateAsync(Req(module: "quotes", action: "approve"));
        await _sut.CreateAsync(Req(module: "quotes", action: "sign"));

        var req = Req(module: "quotes", action: "sign");
        await Assert.ThrowsAsync<WorkflowConfigDuplicateException>(
            () => _sut.UpdateAsync(a.Id, req));
    }

    // ---------------- List / Get / Delete ----------------

    [Fact]
    public async Task ListAsync_ExcludesInactiveByDefault()
    {
        var a = await _sut.CreateAsync(Req(action: "approve"));
        var b = await _sut.CreateAsync(Req(action: "sign"));
        var reqInactive = Req(action: "sign");
        reqInactive.IsActive = false;
        await _sut.UpdateAsync(b.Id, reqInactive);

        var active = await _sut.ListAsync();
        Assert.Single(active);
        Assert.Equal(a.Id, active[0].Id);
    }

    [Fact]
    public async Task ListAsync_IncludeInactive_ReturnsAll()
    {
        await _sut.CreateAsync(Req(action: "approve"));
        var b = await _sut.CreateAsync(Req(action: "sign"));
        var reqInactive = Req(action: "sign");
        reqInactive.IsActive = false;
        await _sut.UpdateAsync(b.Id, reqInactive);

        var all = await _sut.ListAsync(includeInactive: true);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task DeleteAsync_RemovesRow_AndSecondCallReturnsFalse()
    {
        var created = await _sut.CreateAsync(Req());
        Assert.True(await _sut.DeleteAsync(created.Id));
        Assert.False(await _sut.DeleteAsync(created.Id));
        Assert.Null(await _sut.GetByIdAsync(created.Id));
    }
}
