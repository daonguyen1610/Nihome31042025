using System.Text.Json;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class QuoteApprovalChainTests
{
    private static string Rule(params string[] roles) => new ApproverRule(roles, []).Key;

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
            StepsJson = """[{"order":1,"name":null,"approverRoles":["DEPT_HEAD:CRM"],"slaHours":24}]""",
        });
        await db.SaveChangesAsync();

        var steps = await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None);

        Assert.Equal("", Assert.Single(steps).Name);
        Assert.Equal(DefaultApproverRules.CrmHead.Key, steps[0].RuleKey);
    }

    [Fact]
    public async Task Configured_WithoutAnActiveWorkflow_IsASalesCheckThenTheBoard()
    {
        using var db = DbContextFactory.Create();

        var steps = await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None);

        Assert.Equal([(DefaultApproverRules.CrmHead.Key, 24), (DefaultApproverRules.Board.Key, 48)],
            steps.Select(step => (step.RuleKey, step.SlaHours)));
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
                new ApproverRule(step.GetProperty("approverRoles").EnumerateArray().Select(role => role.GetString()!).ToList(), []).Key,
                step.GetProperty("slaHours").GetInt32()))
            .ToList();
        using var db = DbContextFactory.Create();

        Assert.Equal(seeded, await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None));
    }

    [Fact]
    public void CurrentRuleKey_IsTheStepInProgress_AndEmptyWithoutAChain()
    {
        Assert.Equal("", QuoteApprovalChain.CurrentRuleKey(null, null));
        Assert.Equal("", QuoteApprovalChain.CurrentRuleKey("", 0));

        var chain = QuoteApprovalChain.Write(
        [
            new QuoteApprovalStep(1, "Kiểm tra", DefaultApproverRules.CrmHead.Key, 24, 5, "A", null, null),
            new QuoteApprovalStep(2, "Duyệt", DefaultApproverRules.Board.Key, 48, 6, "B", null, null),
        ]);
        Assert.Equal(DefaultApproverRules.CrmHead.Key, QuoteApprovalChain.CurrentRuleKey(chain, 0));
        Assert.Equal(DefaultApproverRules.Board.Key, QuoteApprovalChain.CurrentRuleKey(chain, 1));
    }

    private static void Grant(AppDbContext db, Role role, params string[] codes)
    {
        foreach (var code in codes)
        {
            var at = code.LastIndexOf('.');
            var (module, action) = (code[..at], code[(at + 1)..]);
            var permission = db.Permissions.Local.SingleOrDefault(p => p.Module == module && p.Action == action)
                ?? db.Permissions.Add(new Permission { Module = module, Action = action }).Entity;
            db.RolePermissions.Add(new RolePermission { Role = role, Permission = permission });
        }
    }

    private static ApplicationUser User(string name, Role role, bool active = true) => new()
    {
        FullName = name,
        Email = $"{name}@nicon.vn",
        PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
        RoleEntity = role,
        IsActive = active,
    };

    [Fact]
    public async Task WithCandidates_ExcludesCreatorSenderAndOwnerFromEveryStep()
    {
        using var db = DbContextFactory.Create();
        var sale = new Role { Code = "SALE", Name = "Kinh doanh" };
        var viewer = new Role { Code = "VIEWER", Name = "Chỉ xem" };
        var retired = new Role { Code = "OLD_SALE", Name = "Kinh doanh cũ", IsActive = false };
        var board = new Role { Code = "BOARD", Name = "Ban Giám đốc" };
        string[] open = ["crm.quotes.view", "crm.quotes.approve"];
        Grant(db, sale, open);
        // In the step's role, but cannot open a quote.
        Grant(db, viewer);
        Grant(db, retired, open);
        Grant(db, board, open);
        var holder = User("nv-co-quyen", sale);
        var sender = User("nguoi-gui", sale);
        var owner = User("nguoi-phu-trach", sale);
        var creator = User("nguoi-lap", board);
        var director = User("bgd", board);
        db.Users.AddRange(holder, sender, owner, creator, director, User("nv-khong-quyen", viewer),
            User("nv-da-nghi", sale, active: false), User("nv-vai-tro-cu", retired));
        await db.SaveChangesAsync();
        var steps = new QuoteWorkflowStep[]
        {
            new(1, "Kiểm tra", Rule("SALE", "VIEWER", "OLD_SALE"), 24),
            new(2, "Phê duyệt", Rule("BOARD"), 48),
        };

        var chain = await QuoteApprovalChain.WithCandidatesAsync(db, new PermissionService(db), steps,
            [sender.Id, owner.Id, creator.Id], open, CancellationToken.None);

        Assert.Equal(holder.Id, Assert.Single(chain[0].Candidates).Id);
        Assert.Equal(director.Id, Assert.Single(chain[1].Candidates).Id);
    }

    [Fact]
    public async Task CanDecide_ChecksTheStepRolesAtDecisionTime()
    {
        using var db = DbContextFactory.Create();
        var sale = new Role { Code = "SALE", Name = "Kinh doanh" };
        var viewer = new Role { Code = "VIEWER", Name = "Chỉ xem" };
        Grant(db, sale, "crm.quotes.approve");
        Grant(db, viewer, "crm.quotes.approve");
        var inRole = User("trong-vai-tro", sale);
        var moved = User("doi-vai-tro", viewer);
        db.Users.AddRange(inRole, moved);
        await db.SaveChangesAsync();
        var step = Rule("SALE");

        var allowed = await QuoteApprovalChain.CanDecideAsync(db, new PermissionService(db),
            [(inRole.Id, step), (moved.Id, step), (moved.Id, "")], ["crm.quotes.approve"],
            CancellationToken.None);

        // An empty key is a person tagged by name: only the record permission applies.
        Assert.Equal([(inRole.Id, step), (moved.Id, "")], allowed.OrderBy(item => item.UserId));
    }

    [Fact]
    public async Task ChainMembers_ReadTheQuote_UntilTheChainEnds()
    {
        using var db = DbContextFactory.Create();
        var quote = new Quote { Code = "QT-2026-0101", OwnerUserId = 7 };
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        QuoteApprovalStep Step(int order, int userId) => new(order, $"Bước {order}", DefaultApproverRules.CrmHead.Key, 24,
            userId, $"Người {userId}", null, null);

        // Sent with a chain in which 12 approves twice (two steps) and 120 once.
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
