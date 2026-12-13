using System.Text.Json;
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
            StepsJson = """[{"order":1,"name":null,"approverPermission":"approval.quotes.sales-check","slaHours":24,"requireAllApprovers":false}]""",
        });
        await db.SaveChangesAsync();

        var steps = await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None);

        Assert.Equal("", Assert.Single(steps).Name);
        Assert.Equal(ApprovalPermissions.QuoteSalesCheck, steps[0].Permission);
    }

    [Fact]
    public async Task Configured_WithoutAnActiveWorkflow_IsASalesCheckThenTheBoard()
    {
        using var db = DbContextFactory.Create();

        var steps = await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None);

        Assert.Equal([(ApprovalPermissions.QuoteSalesCheck, 24), (ApprovalPermissions.QuoteBoard, 48)],
            steps.Select(step => (step.Permission, step.SlaHours)));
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
                step.GetProperty("approverPermission").GetString()!, step.GetProperty("slaHours").GetInt32(),
                step.GetProperty("requireAllApprovers").GetBoolean()))
            .ToList();
        using var db = DbContextFactory.Create();

        Assert.Equal(seeded, await QuoteApprovalChain.ConfiguredAsync(db, CancellationToken.None));
    }

    [Fact]
    public void CurrentPermission_IsTheStepInProgress_AndEmptyWithoutAChain()
    {
        Assert.Equal("", QuoteApprovalChain.CurrentPermission(null, null));
        Assert.Equal("", QuoteApprovalChain.CurrentPermission("", 0));

        var chain = QuoteApprovalChain.Write(
        [
            new QuoteApprovalStep(1, "Kiểm tra", ApprovalPermissions.QuoteSalesCheck, null, 24, 5, "A", null, null),
            new QuoteApprovalStep(2, "Duyệt", ApprovalPermissions.QuoteBoard, null, 48, 6, "B", null, null),
        ]);
        Assert.Equal(ApprovalPermissions.QuoteSalesCheck, QuoteApprovalChain.CurrentPermission(chain, 0));
        Assert.Equal(ApprovalPermissions.QuoteBoard, QuoteApprovalChain.CurrentPermission(chain, 1));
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
    public async Task WithCandidates_ListsEveryActiveHolderExceptTheSenderAndOwner()
    {
        using var db = DbContextFactory.Create();
        var sale = new Role { Code = "SALE", Name = "Kinh doanh" };
        var viewer = new Role { Code = "VIEWER", Name = "Chỉ xem" };
        var retired = new Role { Code = "OLD_SALE", Name = "Kinh doanh cũ", IsActive = false };
        var board = new Role { Code = "BOARD", Name = "Ban Giám đốc" };
        string[] open = ["crm.quotes.view", "crm.quotes.approve"];
        Grant(db, sale, [ApprovalPermissions.QuoteSalesCheck, .. open]);
        // Holds the step, but cannot open a quote.
        Grant(db, viewer, ApprovalPermissions.QuoteSalesCheck);
        Grant(db, retired, [ApprovalPermissions.QuoteSalesCheck, .. open]);
        Grant(db, board, [ApprovalPermissions.QuoteBoard, .. open]);
        var holder = User("nv-co-quyen", sale);
        var sender = User("nguoi-gui", sale);
        var owner = User("nguoi-phu-trach", sale);
        var director = User("bgd", board);
        db.Users.AddRange(holder, sender, owner, director, User("nv-khong-quyen", viewer),
            User("nv-da-nghi", sale, active: false), User("nv-vai-tro-cu", retired));
        await db.SaveChangesAsync();
        var steps = new QuoteWorkflowStep[]
        {
            new(1, "Kiểm tra", ApprovalPermissions.QuoteSalesCheck, 24, false),
            new(2, "Phê duyệt", ApprovalPermissions.QuoteBoard, 48, false),
        };

        var chain = await QuoteApprovalChain.WithCandidatesAsync(db, new PermissionService(db), steps,
            [sender.Id, owner.Id], open, CancellationToken.None);

        Assert.Equal(holder.Id, Assert.Single(chain[0].Candidates).Id);
        Assert.Equal(director.Id, Assert.Single(chain[1].Candidates).Id);
    }

    [Fact]
    public async Task CanDecide_ChecksTheStepPermissionAtDecisionTime()
    {
        using var db = DbContextFactory.Create();
        var sale = new Role { Code = "SALE", Name = "Kinh doanh" };
        var viewer = new Role { Code = "VIEWER", Name = "Chỉ xem" };
        Grant(db, sale, ApprovalPermissions.QuoteSalesCheck, "crm.quotes.approve");
        Grant(db, viewer, "crm.quotes.approve");
        var holds = User("co-quyen", sale);
        var lost = User("mat-quyen", viewer);
        db.Users.AddRange(holds, lost);
        await db.SaveChangesAsync();
        var step = ApprovalPermissions.QuoteSalesCheck;

        var allowed = await QuoteApprovalChain.CanDecideAsync(db, new PermissionService(db),
            [(holds.Id, step), (lost.Id, step), (lost.Id, "DEPT_HEAD:CRM")], ["crm.quotes.approve"],
            CancellationToken.None);

        // A chain sent before steps named a permission still needs only the record permission.
        Assert.Equal([(holds.Id, step), (lost.Id, "DEPT_HEAD:CRM")], allowed.OrderBy(item => item.UserId));
    }

    [Fact]
    public async Task ChainMembers_ReadTheQuote_UntilTheChainEnds()
    {
        using var db = DbContextFactory.Create();
        var quote = new Quote { Code = "QT-2026-0101", OwnerUserId = 7 };
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        QuoteApprovalStep Step(int order, int userId) => new(order, $"Bước {order}", ApprovalPermissions.QuoteSalesCheck, null, 24,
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
