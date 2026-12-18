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
        _db.Roles.AddRange(new Role { Code = "SALES_LEAD", Name = "SALES_LEAD" }, new Role { Code = "BOARD", Name = "BOARD" });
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

    private void AddUser(string role, string email)
    {
        _db.Users.Add(new ApplicationUser
        {
            Email = email,
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            FullName = email,
            IsActive = true,
            RoleEntity = _db.Roles.Single(r => r.Code == role),
        });
        _db.SaveChanges();
    }

    private void GrantQuoteStep(string role, string stepPermission) =>
        Grant(role, [stepPermission, .. ApprovalPermissions.Required[stepPermission]]);

    [Theory]
    [InlineData("")]
    [InlineData("crm.quotes.approve")]
    [InlineData("BGD")]
    public async Task Create_RejectsAStepWithoutAnApprovalPermission(string permission)
    {
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(module: "contracts", action: "sign", steps: [(1, "Bước duyệt", permission)])));

        Assert.Equal("WORKFLOW_STEP_PERMISSION_INVALID", error.Code);
        Assert.Empty(_db.WorkflowConfigs);
    }

    [Fact]
    public async Task Create_RejectsAPermissionTwiceInOneStep()
    {
        var request = Req("contracts", "sign", "Ký hợp đồng", (1, "Pháp chế", ApprovalPermissions.ContractLegal));
        request.Steps[0].AdditionalApproverPermissions = [ApprovalPermissions.ContractLegal];

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(request));

        Assert.Equal("WORKFLOW_STEP_PERMISSION_TWICE", error.Code);
    }

    [Fact]
    public async Task Get_NamesStepsNobodyCanBePickedFor()
    {
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "contracts",
            Action = "sign",
            Name = "Ký hợp đồng",
            // A row written before the permissions existed, then a step nobody holds yet.
            StepsJson = """[{"order":1,"name":"Cũ","approverPermission":"PM","slaHours":24},{"order":2,"name":"Ký","approverPermission":"approval.contracts.board","slaHours":24}]""",
        });
        await _db.SaveChangesAsync();

        var issues = (await _sut.ListAsync()).Single().StepIssues;

        Assert.Equal([(1, "PermissionUnknown"), (2, "NoHolder")], issues.Select(x => (x.Order, x.Issue)));
    }

    [Fact]
    public async Task ApprovalPermissions_CountOnlyPeopleWhoCanAlsoOpenTheRecord()
    {
        Grant("SALES_LEAD", ApprovalPermissions.QuoteSalesCheck);
        GrantQuoteStep("BOARD", ApprovalPermissions.QuoteBoard);
        AddUser("SALES_LEAD", "kd@nicon.vn");
        AddUser("BOARD", "bgd@nicon.vn");

        var all = await _sut.ApprovalPermissionsAsync();

        Assert.Empty(all.Single(x => x.Code == ApprovalPermissions.QuoteSalesCheck).People);
        Assert.Equal(["bgd@nicon.vn"], all.Single(x => x.Code == ApprovalPermissions.QuoteBoard).People);
    }

    [Fact]
    public async Task ApprovalPermissions_ListTheRolesAndGroupThatGrantEachOne()
    {
        var group = _db.RoleGroups.Add(new RoleGroup { Code = "FINANCE", LabelKey = "rbac.group.finance" }).Entity;
        _db.SaveChanges();
        _db.Roles.Single(r => r.Code == "BOARD").RoleGroupId = group.Id;
        _db.SaveChanges();
        GrantQuoteStep("BOARD", ApprovalPermissions.QuoteBoard);
        Grant("SALES_LEAD", ApprovalPermissions.QuoteSalesCheck);

        var all = await _sut.ApprovalPermissionsAsync();

        var board = Assert.Single(all.Single(x => x.Code == ApprovalPermissions.QuoteBoard).Roles);
        Assert.Equal(("BOARD", group.Id, "rbac.group.finance"), (board.Name, board.GroupId, board.GroupLabelKey));
        // A role without the permissions that open the record cannot approve, so it is not offered.
        Assert.Empty(all.Single(x => x.Code == ApprovalPermissions.QuoteSalesCheck).Roles);
    }

    [Fact]
    public async Task ApprovalPermissions_NameTheHoldersWhateverTheirDepartment()
    {
        GrantQuoteStep("BOARD", ApprovalPermissions.QuoteBoard);
        AddUser("BOARD", "ngoc@nicon.vn");
        AddUser("BOARD", "an@nicon.vn");
        AddUser("SALES_LEAD", "khong-quyen@nicon.vn");

        var people = (await _sut.ApprovalPermissionsAsync())
            .Single(x => x.Code == ApprovalPermissions.QuoteBoard).People;

        Assert.Equal(["an@nicon.vn", "ngoc@nicon.vn"], people);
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
    public async Task Create_QuoteWorkflow_RejectsAnEveryoneStepPermissionRepeated()
    {
        var request = Req(steps: [(1, "Duyệt", ApprovalPermissions.QuoteBoard), (2, "Phê duyệt", ApprovalPermissions.QuoteBoard)]);
        request.Steps[1].RequireAllApprovers = true;

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(request));

        Assert.Equal("QUOTE_WORKFLOW_EVERYONE_ROLE_REPEATED", error.Code);
        // The same permission in two steps where one person is chosen each time is allowed.
        request.Steps[1].RequireAllApprovers = false;
        Assert.Equal(2, (await _sut.CreateAsync(request)).Steps.Count);
    }

    [Fact]
    public async Task QuoteWorkflow_HolderWithoutEmail_OnlyCountsAsMissing_WhileTheRequestEmailIsOn()
    {
        GrantQuoteStep("SALES_LEAD", ApprovalPermissions.QuoteSalesCheck);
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

    private static UpsertWorkflowConfigRequest IfcReq() => Req("design.shop", "issue-for-construction", "Phát hành IFC",
        (1, "Kiểm tra", ApprovalPermissions.IfcDesignCheck), (2, "Phê duyệt", ApprovalPermissions.IfcProjectApprove));

    [Fact]
    public async Task IfcFlow_TakesNoEveryoneStepOrCoApprover()
    {
        var everyone = IfcReq();
        everyone.Steps[0].RequireAllApprovers = true;
        var shared = IfcReq();
        shared.Steps[0].AdditionalApproverPermissions = [ApprovalPermissions.IfcProjectApprove];

        Assert.Equal("WORKFLOW_IFC_EVERYONE_NOT_ALLOWED",
            (await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(everyone))).Code);
        Assert.Equal("WORKFLOW_CO_APPROVER_NOT_ALLOWED",
            (await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(shared))).Code);
        Assert.NotNull(await _sut.CreateAsync(IfcReq()));
    }

    private static UpsertWorkflowConfigRequest Req(
        string module = "quotes",
        string action = "approve",
        string name = "Duyệt báo giá",
        params (int order, string name, string permission)[] steps)
    {
        if (steps.Length == 0)
        {
            steps = new[] { (1, "Trưởng nhóm", ApprovalPermissions.QuoteSalesCheck) };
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
                ApproverPermission = s.permission,
                SlaHours = 24,
                RequireAllApprovers = false,
            }).ToList(),
        };
    }

    // ---------------- Create ----------------

    [Fact]
    public async Task Create_PersistsWorkflow_WithSortedSteps()
    {
        var result = await _sut.CreateAsync(Req(
            steps: new[] { (2, "Giám đốc", ApprovalPermissions.QuoteBoard), (1, "Trưởng nhóm", ApprovalPermissions.QuoteSalesCheck) }));

        Assert.True(result.Id > 0);
        Assert.Equal("quotes", result.Module);
        Assert.Equal("approve", result.Action);
        Assert.Equal(2, result.Steps.Count);
        Assert.Equal(1, result.Steps[0].Order);
        Assert.Equal(ApprovalPermissions.QuoteSalesCheck, result.Steps[0].ApproverPermission);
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
        var req = Req(steps: new[] { (1, "A", ApprovalPermissions.QuoteSalesCheck), (1, "B", ApprovalPermissions.QuoteBoard) });
        await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(req));
    }

    [Fact]
    public async Task Create_WithUnknownApproverPermission_Throws()
    {
        var req = Req(steps: new[] { (1, "Trưởng nhóm", "approval.ghost.step") });
        await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(req));
    }

    // ---------------- Update ----------------

    [Fact]
    public async Task Update_ChangesFields_AndReserializesSteps()
    {
        var created = await _sut.CreateAsync(Req());

        var req = Req(module: "quotes", action: "approve", name: "Renamed",
            steps: new[] { (1, "Trưởng nhóm", ApprovalPermissions.QuoteSalesCheck), (2, "Giám đốc", ApprovalPermissions.QuoteBoard) });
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
