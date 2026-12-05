using System.Text.Json;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class QuoteApprovalChainTests
{
    [Fact]
    public async Task Configured_StepWithoutAName_StillReads()
    {
        using var db = DbContextFactory.Create();
        db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "quotes",
            Action = "approve",
            Name = "Duyệt báo giá",
            IsActive = true,
            StepsJson = """[{"order":1,"name":null,"approverRoleCode":"DEPT_HEAD:PROCUREMENT","slaHours":24,"requireAllApprovers":false}]""",
        });
        await db.SaveChangesAsync();

        var steps = await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None);

        Assert.Equal("", Assert.Single(steps).Name);
        Assert.Equal("DEPT_HEAD:PROCUREMENT", steps[0].RoleCode);
    }

    [Fact]
    public async Task Configured_WithoutAnActiveWorkflow_IsAKinhDoanhMemberThenTheBoard()
    {
        using var db = DbContextFactory.Create();

        var steps = await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None);

        Assert.Equal([("*:CRM", 24), ("BGD", 48)], steps.Select(step => (step.RoleCode, step.SlaHours)));
        Assert.All(steps, step => Assert.False(step.EveryoneApproves));
    }

    [Fact]
    public async Task Configured_WithoutAnActiveWorkflow_EqualsTheSeededWorkflow()
    {
        // The fallback lives in code (Principle III exception): this keeps it equal to the seed.
        var assembly = typeof(WorkflowConfigSeeder).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(name =>
            name.EndsWith(".workflows.defaults.json", StringComparison.OrdinalIgnoreCase));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var document = JsonDocument.Parse(stream);
        var seeded = document.RootElement.GetProperty("workflows").EnumerateArray()
            .Single(workflow => workflow.GetProperty("module").GetString() == "quotes" &&
                workflow.GetProperty("action").GetString() == "approve")
            .GetProperty("steps").EnumerateArray()
            .Select(step => new QuoteWorkflowStep(step.GetProperty("order").GetInt32(), step.GetProperty("name").GetString()!,
                step.GetProperty("approverRoleCode").GetString()!, step.GetProperty("slaHours").GetInt32(),
                step.GetProperty("requireAllApprovers").GetBoolean()))
            .ToList();
        using var db = DbContextFactory.Create();

        Assert.Equal(seeded, await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None));
    }

    [Fact]
    public void CurrentRoleCode_ForAQuoteSentBeforeChains_IsTheProcurementManager()
    {
        Assert.Equal("DEPT_HEAD:PROCUREMENT", QuoteApprovalChain.CurrentRoleCode(null, null));
        Assert.Equal("DEPT_HEAD:PROCUREMENT", QuoteApprovalChain.CurrentRoleCode("", 0));

        var chain = QuoteApprovalChain.Write(
        [
            new QuoteApprovalStep(1, "Kiểm tra", "*:CRM", null, 24, 5, "A", null, null),
            new QuoteApprovalStep(2, "Duyệt", "BGD", null, 48, 6, "B", null, null),
        ]);
        Assert.Equal("*:CRM", QuoteApprovalChain.CurrentRoleCode(chain, 0));
        Assert.Equal("BGD", QuoteApprovalChain.CurrentRoleCode(chain, 1));
    }

    [Fact]
    public async Task WithCandidates_AnyMemberStep_TakesPermittedMembersOfTheDepartmentOnly()
    {
        using var db = DbContextFactory.Create();
        var crm = new RoleGroup { Code = "CRM", LabelKey = "rbac.group.crm" };
        var procurement = new RoleGroup { Code = "PROCUREMENT", LabelKey = "rbac.group.procurement" };
        var head = new Role { Code = "DEPT_HEAD", Name = "Trưởng bộ phận", GrantsByDepartment = true };
        var sale = new Role { Code = "SALE", Name = "Kinh doanh" };
        var retired = new Role { Code = "OLD_SALE", Name = "Kinh doanh cũ", IsActive = false };
        var board = new Role { Code = "BGD", Name = "Ban Giám đốc" };
        ApplicationUser User(string name, Role role, RoleGroup? department, bool active = true) => new()
        {
            FullName = name,
            Email = $"{name}@nicon.vn",
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            RoleEntity = role,
            Department = department,
            IsActive = active,
        };
        var crmHead = User("truong-kd", head, crm);
        var member = User("nv-co-quyen", sale, crm);
        var noGrant = User("nv-khong-quyen", sale, crm);
        var sender = User("nguoi-gui", sale, crm);
        var owner = User("nguoi-phu-trach", sale, crm);
        var stoppedMember = User("nv-da-nghi", sale, crm, active: false);
        var retiredRole = User("nv-vai-tro-cu", retired, crm);
        var otherDepartment = User("truong-cung-ung", head, procurement);
        var boardMember = User("bgd", board, null);
        db.Users.AddRange(crmHead, member, noGrant, sender, owner, stoppedMember, retiredRole, otherDepartment, boardMember);
        await db.SaveChangesAsync();
        var permitted = new[] { crmHead, member, sender, owner, stoppedMember, retiredRole, otherDepartment, boardMember }
            .Select(user => user.Id).ToHashSet();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.FilterByRolePermissionsAsync(
                It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, IReadOnlyCollection<string> _, CancellationToken _) =>
                (IReadOnlySet<int>)ids.Where(permitted.Contains).ToHashSet());
        var steps = new QuoteWorkflowStep[]
        {
            new(1, "Phòng Kinh doanh kiểm tra", "*:CRM", 24, false),
            new(2, "Ban Giám đốc phê duyệt", "BGD", 48, false),
        };

        var chain = await QuoteApprovalChain.WithCandidatesAsync(db, permissions.Object, steps,
            [sender.Id, owner.Id], ["crm.quotes.view", "crm.quotes.approve"], CancellationToken.None);

        // The head and a member whose role holds the grants; never the sender, the owner, someone
        // without the grants, a stopped account or role, another department, or a non-member.
        Assert.Equal(["nv-co-quyen@nicon.vn", "truong-kd@nicon.vn"],
            chain[0].Candidates.Select(person => person.Email).OrderBy(email => email));
        Assert.Equal("workflow.anyMemberRole", chain[0].RoleLabelKey);
        Assert.Equal("rbac.group.crm", chain[0].DepartmentLabelKey);
        Assert.Equal(boardMember.Id, Assert.Single(chain[1].Candidates).Id);
        Assert.All(chain[1].Candidates, person => Assert.NotEqual(sender.Id, person.Id));
    }

    [Fact]
    public async Task CanDecide_AnyMemberStep_ChecksTheDepartmentAtDecisionTime()
    {
        using var db = DbContextFactory.Create();
        var crm = new RoleGroup { Code = "CRM", LabelKey = "rbac.group.crm" };
        var procurement = new RoleGroup { Code = "PROCUREMENT", LabelKey = "rbac.group.procurement" };
        var sale = new Role { Code = "SALE", Name = "Kinh doanh" };
        var inCrm = new ApplicationUser { Email = "a@nicon.vn", PhoneNumber = "0911000101", RoleEntity = sale, Department = crm, IsActive = true };
        var moved = new ApplicationUser { Email = "b@nicon.vn", PhoneNumber = "0911000102", RoleEntity = sale, Department = procurement, IsActive = true };
        db.Users.AddRange(inCrm, moved);
        await db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.FilterByRolePermissionsAsync(
                It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, IReadOnlyCollection<string> _, CancellationToken _) =>
                (IReadOnlySet<int>)ids.ToHashSet());

        var allowed = await QuoteApprovalChain.CanDecideAsync(db, permissions.Object,
            [(inCrm.Id, "*:CRM"), (moved.Id, "*:CRM")], ["crm.quotes.approve"], CancellationToken.None);

        Assert.Equal([(inCrm.Id, "*:CRM")], allowed);
    }

    [Fact]
    public async Task ChainMembers_ReadTheQuote_UntilTheChainEnds()
    {
        using var db = DbContextFactory.Create();
        var quote = new Quote { Code = "QT-2026-0101", OwnerUserId = 7 };
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        QuoteApprovalStep Step(int order, int userId) => new(order, $"Bước {order}", "DEPT_HEAD:PROCUREMENT", null, 24,
            userId, $"Người {userId}", null, null);

        // Sent with a chain in which 12 approves twice (an "everyone approves" step) and 120 once.
        await QuoteApprovalChain.SetApproversAsync(db, quote, [Step(1, 12), Step(2, 120), Step(3, 12)], CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal([12, 120], db.QuoteChainApprovers.Where(item => item.QuoteId == quote.Id)
            .Select(item => item.UserId).OrderBy(id => id).ToList());
        Assert.True(await QuoteApprovalChain.CanReadAsync(db, quote.Id, 7, null, 120, CancellationToken.None));
        Assert.True(await QuoteApprovalChain.CanReadAsync(db, quote.Id, 7, null, 7, CancellationToken.None));
        Assert.False(await QuoteApprovalChain.CanReadAsync(db, quote.Id, 7, null, 20, CancellationToken.None));

        // Rejected or withdrawn: the chain ends, and so does their access.
        await QuoteApprovalChain.ClearApproversAsync(db, quote.Id, CancellationToken.None);
        await db.SaveChangesAsync();
        Assert.False(await QuoteApprovalChain.CanReadAsync(db, quote.Id, 7, null, 120, CancellationToken.None));
    }
}
