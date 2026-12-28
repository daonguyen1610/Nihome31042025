using NihomeBackend.Models.DTOs.Responses;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

// Issue #750. SQLite enforces the foreign keys that InMemory ignores, so it proves the delete order.
public sealed class PunchHistoryDeletionTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Mock<IProjectDocumentStagingService> staging = new();

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        await using var db = Context();
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = 1, PhoneNumber = "0911000075", FullName = "NICON site engineer" });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await connection.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProjectDeletion_RemovesOnlyThatProjectsHistory_AndRollsBackWhole(bool commit)
    {
        var mine = await SeedAsync("PJ-MINE");
        var other = await SeedAsync("PJ-OTHER");

        await using (var db = Context())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == mine.ProjectId);
            await AggregateDeletionService.DeleteOperationalProjectAsync(
                db, project, staging.Object, 1, default, stageExternalDeletes: false);
            await db.SaveChangesAsync();
            if (commit) await transaction.CommitAsync();
        }

        var expected = commit ? 1 : 2;
        await using var verify = Context();
        Assert.Equal(expected, await verify.PunchItems.CountAsync());
        Assert.Equal(expected, await verify.PunchEvidence.CountAsync());
        Assert.Equal(expected, await verify.PunchPins.CountAsync());
        Assert.Equal(expected, await verify.HseViolationEvidences.CountAsync());
        Assert.Equal(expected, await verify.ProjectDocuments.CountAsync());
        Assert.Equal(expected, await verify.IfcReleaseItems.CountAsync());
        Assert.True(await verify.PunchEvidence.AnyAsync(x => x.PunchItemId == other.PunchId));
    }

    [Fact]
    public async Task DesignDossierDeletion_RemovesItsPins_AndKeepsTheFiles()
    {
        var mine = await SeedAsync("PJ-MINE");

        await using (var db = Context())
        {
            await AggregateDeletionService.DeleteDesignProjectsAsync(
                db, [mine.DesignId], staging.Object, 1, default, stageExternalDeletes: false);
            await db.SaveChangesAsync();
        }

        await using var verify = Context();
        Assert.Equal(0, await verify.PunchPins.CountAsync());
        Assert.Equal(1, await verify.PunchEvidence.CountAsync());
        Assert.Equal(1, await verify.ProjectDocuments.CountAsync());
    }

    [Fact]
    public async Task DesignDossierDeletionPlan_IsBlockedWhileAPinStandsOnItsDrawings()
    {
        var mine = await SeedAsync("PJ-MINE");

        await using var db = Context();
        var plan = await DeletionImpactPlanner.ForDesignProjectAsync(db, mine.DesignId, default);

        Assert.False(plan!.CanDelete);
        var pins = plan.Items.Single(x => x.Key == "construction.punchPinsKept");
        Assert.Equal(DeletionImpactActions.Block, pins.Action);
        Assert.Equal($"/admin/design-projects/{mine.DesignId}", pins.ResolutionUrl);
    }

    [Fact]
    public async Task ProjectDeletionPlan_CountsEachPinOnce()
    {
        var mine = await SeedAsync("PJ-MINE");

        await using var db = Context();
        var plan = await DeletionImpactPlanner.ForOperationalProjectAsync(db, mine.ProjectId, default);

        Assert.Equal(1, plan!.Items.Single(x => x.Key == "construction.punchPins").Count);
    }

    private async Task<(int ProjectId, int DesignId, int PunchId)> SeedAsync(string code)
    {
        await using var db = Context();
        var customer = new Customer { Name = $"Client {code}", SourceCode = "referral" };
        var project = new OperationalProject { Code = code, Name = "An Phu works", Customer = customer };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var design = new DesignProject
        {
            OperationalProjectId = project.Id,
            ProjectCode = $"DA-{code}",
            Name = "Structure",
            CustomerId = customer.Id,
        };
        var punch = new PunchItem { OperationalProjectId = project.Id, PunchCode = "P-0001", Title = "Cracked base" };
        db.PunchEvidence.Add(new PunchEvidence
        {
            PunchItem = punch,
            ProjectDocument = new ProjectDocument
            {
                OperationalProjectId = project.Id,
                OriginalFileName = "crack.jpg",
                LocalPath = $"/files/{code}.jpg",
                SourceSlot = code,
            },
            Sha256 = new string('a', 64),
            CreatedByUserId = 1,
        });
        // An HSE photo row also restricts its document, so project deletion must remove it first.
        db.HseViolationEvidences.Add(new HseViolationEvidence
        {
            HseViolation = new HseViolation
            {
                OperationalProjectId = project.Id,
                Code = "HSE-0001",
                Category = "PPE",
                ResponsibleSiteUserId = 1,
                CreatedByUserId = 1,
                UpdatedByUserId = 1,
            },
            ProjectDocument = db.PunchEvidence.Local.Single().ProjectDocument,
            Sha256 = new string('b', 64),
            CreatedByUserId = 1,
        });
        db.PunchPins.Add(new PunchPin
        {
            PunchItem = punch,
            IfcReleaseItem = new IfcReleaseItem
            {
                IfcRelease = new IfcRelease { DesignProject = design, ReleaseNumber = $"IFC-{code}", Title = "Foundation" },
                ShopDrawing = new ShopDrawing
                {
                    DesignProject = design,
                    DrawingCode = $"KC-{code}",
                    Title = "Plan",
                    DisciplineCode = "structure",
                },
            },
            Page = 1,
            X = 0.5m,
            Y = 0.5m,
            CreatedByUserId = 1,
        });
        await db.SaveChangesAsync();
        return (project.Id, design.Id, punch.Id);
    }

    private SqliteContext Context() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    private sealed class SqliteContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
            {
                property.SetColumnType(null);
                if (property.IsConcurrencyToken && property.ClrType == typeof(byte[]))
                    property.ValueGenerated = ValueGenerated.Never;
            }
        }
    }
}
