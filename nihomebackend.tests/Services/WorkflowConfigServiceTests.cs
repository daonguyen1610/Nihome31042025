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
        SeedRoles("SUPER_ADMIN", "ADMIN", "DEPT_HEAD", "BGD", "PM");
        // NICON N-05: one Trưởng bộ phận role; a step names it with the department (DEPT_HEAD:CRM).
        _db.Roles.Single(role => role.Code == "DEPT_HEAD").GrantsByDepartment = true;
        _db.RoleGroups.Add(new RoleGroup { Code = "CRM", LabelKey = "rbac.group.crm", IsActive = true });
        _db.SaveChanges();
        // The quote workflow needs approvers who can view and approve quotes; PM cannot.
        GrantQuoteApproval("SUPER_ADMIN", "ADMIN", "DEPT_HEAD", "BGD");
        _sut = new WorkflowConfigService(_db, NullLogger<WorkflowConfigService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private void SeedRoles(params string[] codes)
    {
        foreach (var c in codes)
        {
            _db.Roles.Add(new Role { Code = c, Name = c });
        }
        _db.SaveChanges();
    }

    private void GrantQuoteApproval(params string[] codes)
    {
        var permissions = new[] { "view", "approve" }
            .Select(action => new Permission { Module = "crm.quotes", Action = action }).ToList();
        _db.Permissions.AddRange(permissions);
        _db.SaveChanges();
        var crm = _db.RoleGroups.Single(group => group.Code == "CRM").Id;
        foreach (var role in _db.Roles.Where(role => codes.Contains(role.Code)).ToList())
            foreach (var permission in permissions)
                _db.RolePermissions.Add(new RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = permission.Id,
                    // A department role holds its rights per department.
                    RoleGroupId = role.GrantsByDepartment ? crm : null,
                });
        _db.SaveChanges();
    }

    [Theory]
    [InlineData("DEPT_HEAD")]
    [InlineData("DEPT_HEAD:NO_SUCH_DEPARTMENT")]
    [InlineData("BGD:CRM")]
    public async Task Create_RejectsAStepWithAMissingOrWrongDepartment(string approverRoleCode)
    {
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(module: "contracts", action: "sign", steps: [(1, "Bước duyệt", approverRoleCode)])));

        Assert.Equal("WORKFLOW_STEP_DEPARTMENT_INVALID", error.Code);
        Assert.Empty(_db.WorkflowConfigs);
    }

    [Fact]
    public async Task Create_QuoteWorkflow_RejectsARoleThatCannotApproveQuotes()
    {
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Trưởng phòng Kinh doanh duyệt", "DEPT_HEAD:CRM"), (2, "Quản lý dự án duyệt", "PM")])));

        Assert.Equal("QUOTE_WORKFLOW_STEPS_BLOCKED", error.Code);
        Assert.Contains("Bước 2 (PM): vai trò chưa có quyền", error.Message);
        // Other business actions are not applied to quotes, so their roles are not checked.
        var contracts = await _sut.CreateAsync(Req(module: "contracts", action: "sign",
            steps: [(1, "Quản lý dự án duyệt", "PM")]));
        Assert.Equal("contracts", contracts.Module);
    }

    [Fact]
    public async Task Create_QuoteWorkflow_RejectsAnInactiveRole()
    {
        _db.Roles.Single(role => role.Code == "BGD").IsActive = false;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Trưởng phòng Kinh doanh duyệt", "DEPT_HEAD:CRM"), (2, "Ban Giám đốc duyệt", "BGD")])));

        Assert.Equal("QUOTE_WORKFLOW_STEPS_BLOCKED", error.Code);
        Assert.Contains("Bước 2 (BGD): vai trò đã ngừng dùng.", error.Message);
    }

    [Fact]
    public async Task Create_QuoteWorkflow_NamesEveryBlockedStepInOrder()
    {
        _db.Roles.Single(role => role.Code == "BGD").IsActive = false;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Quản lý dự án duyệt", "PM"), (2, "Trưởng phòng Kinh doanh duyệt", "DEPT_HEAD:CRM"),
                (3, "Ban Giám đốc duyệt", "BGD")])));

        // Both blocked steps at once, so the administrator fixes them in one go.
        var message = error.Message;
        Assert.True(message.IndexOf("Bước 1 (PM)", StringComparison.Ordinal) <
            message.IndexOf("Bước 3 (BGD)", StringComparison.Ordinal), message);
        Assert.DoesNotContain("Bước 2", message);
    }

    [Fact]
    public async Task Get_QuoteWorkflow_FlagsAStepWhoseRoleWasDeleted()
    {
        var created = await _sut.CreateAsync(Req(steps: [(1, "Trưởng phòng Kinh doanh duyệt", "DEPT_HEAD:CRM")]));
        var row = _db.WorkflowConfigs.Single(item => item.Id == created.Id);
        row.StepsJson = row.StepsJson.Replace("DEPT_HEAD:CRM", "RETIRED_ROLE");
        await _db.SaveChangesAsync();

        var issue = Assert.Single((await _sut.GetByIdAsync(created.Id))!.StepIssues);

        Assert.Equal((1, "RoleMissing"), (issue.Order, issue.Issue));
        // Saving it while on names the step, as for any other blocked step.
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() =>
            _sut.UpdateAsync(created.Id, Req(steps: [(1, "Bước cũ", "RETIRED_ROLE")])));
        Assert.Equal("QUOTE_WORKFLOW_STEPS_BLOCKED", error.Code);
        Assert.Contains("Bước 1: vai trò của bước đã bị xoá.", error.Message);
    }

    [Fact]
    public async Task Update_QuoteWorkflow_CanBeTurnedOffWhileAStepIsBlocked()
    {
        var created = await _sut.CreateAsync(Req(steps: [(1, "Ban Giám đốc duyệt", "BGD")]));
        _db.Roles.Single(role => role.Code == "BGD").IsActive = false;
        await _db.SaveChangesAsync();

        var off = Req(steps: [(1, "Ban Giám đốc duyệt", "BGD")]);
        off.IsActive = false;
        var saved = await _sut.UpdateAsync(created.Id, off);

        Assert.False(saved!.IsActive);
        // A workflow that is off is not applied, so it carries no warnings.
        Assert.Empty(saved.StepIssues);
    }

    [Fact]
    public async Task Create_QuoteWorkflow_RejectsAnEveryoneStepRoleRepeated()
    {
        var request = Req(steps: [(1, "Ban Giám đốc duyệt", "BGD"), (2, "Ban Giám đốc phê duyệt", "BGD")]);
        request.Steps[1].RequireAllApprovers = true;

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(request));

        Assert.Equal("QUOTE_WORKFLOW_EVERYONE_ROLE_REPEATED", error.Code);
        // The same role in two steps where one person is chosen each time is allowed.
        request.Steps[1].RequireAllApprovers = false;
        Assert.Equal(2, (await _sut.CreateAsync(request)).Steps.Count);
    }

    [Fact]
    public async Task Get_QuoteWorkflow_NamesStepsNobodyCanApproveToday()
    {
        // As a row saved before the checks existed: a role without the grants, and a role
        // with them but nobody in it.
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "quotes",
            Action = "approve",
            Name = "Duyệt báo giá",
            StepsJson = """[{"order":1,"name":"Quản lý dự án duyệt","approverRoleCode":"PM","slaHours":24,"requireAllApprovers":false},{"order":2,"name":"Ban Giám đốc duyệt","approverRoleCode":"BGD","slaHours":24,"requireAllApprovers":false}]""",
        });
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "contracts",
            Action = "sign",
            Name = "Ký hợp đồng",
            StepsJson = """[{"order":1,"name":"Quản lý dự án duyệt","approverRoleCode":"PM","slaHours":24,"requireAllApprovers":false}]""",
        });
        await _db.SaveChangesAsync();

        var all = await _sut.ListAsync(includeInactive: true);

        var quote = all.Single(item => item.Module == "quotes");
        Assert.Equal([(1, "RoleCannotApprove"), (2, "NoEligibleUser")],
            quote.StepIssues.Select(issue => (issue.Order, issue.Issue)).ToList());
        // Other workflows are not applied, so they carry no issues.
        Assert.Empty(all.Single(item => item.Module == "contracts").StepIssues);
    }

    private ApplicationUser AddCrmMember(string roleCode, string email)
    {
        var user = new ApplicationUser
        {
            Email = email,
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            FullName = email,
            IsActive = true,
            RoleEntity = _db.Roles.Single(role => role.Code == roleCode),
            Department = _db.RoleGroups.Single(group => group.Code == "CRM"),
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    [Fact]
    public async Task Create_QuoteWorkflow_AcceptsAnyMemberOfADepartmentThenTheBoard()
    {
        AddCrmMember("DEPT_HEAD", "truong-kd@nicon.vn");

        var saved = await _sut.CreateAsync(Req(steps: [(1, "Phòng Kinh doanh kiểm tra", "*:CRM"), (2, "Ban Giám đốc phê duyệt", "BGD")]));

        Assert.Equal(["*:CRM", "BGD"], saved.Steps.Select(step => step.ApproverRoleCode));
        // The head of Kinh doanh can decide step 1; step 2 has the role but nobody in it yet.
        Assert.Equal([(2, "NoEligibleUser")], saved.StepIssues.Select(issue => (issue.Order, issue.Issue)));
    }

    [Fact]
    public async Task Create_AnyMemberOfADepartment_IsRefusedOutsideTheQuoteWorkflow()
    {
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(module: "contracts", action: "sign", steps: [(1, "Kinh doanh kiểm tra", "*:CRM")])));

        Assert.Equal("WORKFLOW_STEP_ANY_MEMBER_NOT_ALLOWED", error.Code);
        Assert.Empty(_db.WorkflowConfigs);
    }

    [Fact]
    public async Task Create_AnyMemberOfADepartment_NeedsADepartmentStillInUse()
    {
        var missing = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Kinh doanh kiểm tra", "*:NO_SUCH_DEPARTMENT")])));
        Assert.Equal("WORKFLOW_STEP_DEPARTMENT_INVALID", missing.Code);

        _db.RoleGroups.Single(group => group.Code == "CRM").IsActive = false;
        await _db.SaveChangesAsync();
        var inactive = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Kinh doanh kiểm tra", "*:CRM")])));
        Assert.Equal("WORKFLOW_STEP_DEPARTMENT_INVALID", inactive.Code);
        Assert.Empty(_db.WorkflowConfigs);
    }

    [Fact]
    public async Task Create_QuoteWorkflow_WithAnyMemberStep_StillAllowsAtMostThreeSteps()
    {
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Một", "*:CRM"), (2, "Hai", "DEPT_HEAD:CRM"), (3, "Ba", "BGD"), (4, "Bốn", "BGD")])));

        Assert.Equal("WORKFLOW_TOO_MANY_STEPS", error.Code);
    }

    [Fact]
    public async Task Create_QuoteWorkflow_BlocksAnyMemberStepWhenNoRoleOfTheDepartmentCanApprove()
    {
        // Members exist, but their role holds neither "Xem báo giá" nor "Duyệt báo giá".
        SeedRoles("SALE");
        AddCrmMember("SALE", "nv-kd@nicon.vn");

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(
            Req(steps: [(1, "Phòng Kinh doanh kiểm tra", "*:CRM"), (2, "Ban Giám đốc phê duyệt", "BGD")])));

        Assert.Equal("QUOTE_WORKFLOW_STEPS_BLOCKED", error.Code);
        Assert.Contains("Bước 1 (Thành viên", error.Message);
        Assert.Contains("vai trò chưa có quyền", error.Message);
        Assert.Empty(_db.WorkflowConfigs);
        var items = Assert.IsAssignableFrom<System.Collections.IEnumerable>(error.Parameters!["items"]).Cast<object>().ToList();
        var item = Assert.Single(items);
        Assert.Equal("rbac.group.crm", item.GetType().GetProperty("departmentLabelKey")!.GetValue(item));
    }

    [Fact]
    public async Task QuoteWorkflow_MemberWithoutEmail_OnlyCountsAsMissing_WhileTheRequestEmailIsOn()
    {
        AddCrmMember("DEPT_HEAD", "khong-co-email");
        var request = ApprovalEmailCatalog.Find(QuoteApprovalEmailService.Requested)!;
        _db.ApprovalEmailTemplates.Add(new ApprovalEmailTemplate { Code = request.Code, SubjectVi = request.DefaultSubject, BodyVi = request.DefaultBody });
        _db.SaveChanges();
        var saved = await _sut.CreateAsync(Req(steps: [(1, "Phòng Kinh doanh kiểm tra", "*:CRM")]));
        Assert.Equal([(1, "NoEligibleUser")], saved.StepIssues.Select(issue => (issue.Order, issue.Issue)));

        // Decision 11/12/2026: a switched-off email never needs an address.
        _db.ApprovalEmailTemplates.Single(t => t.Code == QuoteApprovalEmailService.Requested).Enabled = false;
        _db.SaveChanges();

        Assert.Empty((await _sut.GetByIdAsync(saved.Id))!.StepIssues);
    }

    [Fact]
    public async Task Get_QuoteWorkflow_FlagsAnyMemberStepOfADepartmentWithNoMembers()
    {
        var saved = await _sut.CreateAsync(Req(steps: [(1, "Phòng Kinh doanh kiểm tra", "*:CRM")]));

        var issue = Assert.Single((await _sut.GetByIdAsync(saved.Id))!.StepIssues);

        Assert.Equal((1, "NoEligibleUser", "workflow.anyMemberRole"), (issue.Order, issue.Issue, issue.RoleLabelKey));
    }

    [Fact]
    public async Task Create_QuoteWorkflow_NamesARepeatedAnyMemberEveryoneStepInsteadOfFailing()
    {
        AddCrmMember("DEPT_HEAD", "truong-kd@nicon.vn");
        var request = Req(steps: [(1, "Kiểm tra", "*:CRM"), (2, "Kiểm tra lại", "*:CRM")]);
        request.Steps[1].RequireAllApprovers = true;

        // The check names the step instead of failing to look up a role called "*".
        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(request));

        Assert.Equal("QUOTE_WORKFLOW_EVERYONE_ROLE_REPEATED", error.Code);
    }

    private async Task<UpsertWorkflowConfigRequest> IfcReqAsync(params string[] roles)
    {
        foreach (var code in new[] { "DESIGN_MANAGER", "PM" })
            if (!_db.Roles.Any(role => role.Code == code))
                _db.Roles.Add(new Role { Code = code, Name = code, IsActive = true });
        await _db.SaveChangesAsync();
        return Req("design.shop", "issue-for-construction", "Phát hành IFC",
            roles.Select((role, index) => (index + 1, $"Bước {index + 1}", role)).ToArray());
    }

    [Theory]
    [InlineData("DESIGN_MANAGER", "PM")]
    // ADMIN may drop Chủ nhiệm's check; only the PM's approval is locked.
    [InlineData("PM")]
    public async Task IfcFlow_EndingWithThePm_IsSaved(params string[] roles) =>
        Assert.NotNull(await _sut.CreateAsync(await IfcReqAsync(roles)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IfcFlow_WithoutThePmLast_IsRefusedEvenWhenOff(bool isActive)
    {
        var request = await IfcReqAsync("PM", "DESIGN_MANAGER");
        request.IsActive = isActive;

        var error = await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(request));

        Assert.Equal("WORKFLOW_IFC_PM_LAST_STEP_REQUIRED", error.Code);
    }

    [Fact]
    public async Task IfcFlow_TakesNoEveryoneStepOrCoApprover()
    {
        var everyone = await IfcReqAsync("DESIGN_MANAGER", "PM");
        everyone.Steps[0].RequireAllApprovers = true;
        var shared = await IfcReqAsync("DESIGN_MANAGER", "PM");
        shared.Steps[0].AdditionalApproverRoleCodes = ["PM"];

        Assert.Equal("WORKFLOW_IFC_EVERYONE_NOT_ALLOWED",
            (await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(everyone))).Code);
        Assert.Equal("WORKFLOW_CO_APPROVER_NOT_ALLOWED",
            (await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(shared))).Code);
    }

    private static UpsertWorkflowConfigRequest Req(
        string module = "quotes",
        string action = "approve",
        string name = "Duyệt báo giá",
        params (int order, string name, string role)[] steps)
    {
        if (steps.Length == 0)
        {
            steps = new[] { (1, "Trưởng nhóm", "DEPT_HEAD:CRM") };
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
                ApproverRoleCode = s.role,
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
            steps: new[] { (2, "Giám đốc", "BGD"), (1, "Trưởng nhóm", "DEPT_HEAD:CRM") }));

        Assert.True(result.Id > 0);
        Assert.Equal("quotes", result.Module);
        Assert.Equal("approve", result.Action);
        Assert.Equal(2, result.Steps.Count);
        Assert.Equal(1, result.Steps[0].Order);
        Assert.Equal("DEPT_HEAD:CRM", result.Steps[0].ApproverRoleCode);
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
        var req = Req(steps: new[] { (1, "A", "DEPT_HEAD:CRM"), (1, "B", "BGD") });
        await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(req));
    }

    [Fact]
    public async Task Create_WithUnknownApproverRole_Throws()
    {
        var req = Req(steps: new[] { (1, "Trưởng nhóm", "GHOST_ROLE") });
        await Assert.ThrowsAsync<WorkflowConfigValidationException>(() => _sut.CreateAsync(req));
    }

    // ---------------- Update ----------------

    [Fact]
    public async Task Update_ChangesFields_AndReserializesSteps()
    {
        var created = await _sut.CreateAsync(Req());

        var req = Req(module: "quotes", action: "approve", name: "Renamed",
            steps: new[] { (1, "Trưởng nhóm", "DEPT_HEAD:CRM"), (2, "Giám đốc", "BGD") });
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
