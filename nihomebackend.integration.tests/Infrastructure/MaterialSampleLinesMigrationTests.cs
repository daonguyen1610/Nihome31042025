using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>Issue #751: every single-material slip, its rounds and BOQ links survive the move to lines.</summary>
public class MaterialSampleLinesMigrationTests
{
    private const string Previous = "20261226123450_AddQuoteItemSheet";

    [SqlEvidenceFact]
    public async Task DowngradeThenUpgrade_KeepsTextResultsAndBoqLinks()
    {
        await using var db = NewDatabase();
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
            db.Database.HasPendingModelChanges().Should().BeFalse();
            var sample = await SeedAsync(db);
            db.ChangeTracker.Clear();
            const string key = "materialSamples.searchPlaceholder";
            db.Translations.AddRange(
                new Translation { Key = key, LanguageCode = "vi", Value = "Số phiếu, mã hoặc tên vật tư", Category = "materialSamples" },
                new Translation { Key = key, LanguageCode = "en", Value = "ADMIN wording", Category = "materialSamples" });
            await db.SaveChangesAsync();

            await migrator.MigrateAsync(Previous);
            await migrator.MigrateAsync();

            var texts = await db.Translations.AsNoTracking().Where(x => x.Key == key).ToDictionaryAsync(x => x.LanguageCode, x => x.Value);
            texts["vi"].Should().Be("Số phiếu, mã hoặc tên vật tư");
            texts["en"].Should().Be("ADMIN wording");
            var line = await db.MaterialSampleLines.AsNoTracking().Include(x => x.BoqLines).SingleAsync();
            (line.MaterialSampleId, line.LineNumber, line.Name, line.MaterialCode)
                .Should().Be((sample.Id, 1, "Gạch ốp lát ", (string?)null));
            line.BoqLines.Should().ContainSingle().Which.ProjectBoqLineId
                .Should().Be((await db.ProjectBoqLines.SingleAsync()).Id);
            var round = await db.MaterialSampleRoundLines.AsNoTracking().SingleAsync();
            (round.Name, round.BoqItemCodes, round.Result, round.ResultComment)
                .Should().Be(("Gạch ốp lát ", "GACH-01", MaterialSampleResult.Failed, "Sai màu"));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    [SqlEvidenceFact]
    public async Task Downgrade_IsRefusedForASlipWithSeveralMaterials()
    {
        await using var db = NewDatabase();
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
            var sample = await SeedAsync(db);
            db.MaterialSampleLines.Add(Line(2, "Sơn nước", sample.Id));
            await db.SaveChangesAsync();

            var downgrade = () => migrator.MigrateAsync(Previous);

            await downgrade.Should().ThrowAsync<SqlException>().WithMessage("*multiple materials*");
            (await db.MaterialSampleLines.CountAsync()).Should().Be(2);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    [SqlEvidenceFact]
    public async Task IdempotentScript_UpgradesAndReplays()
    {
        await using var db = NewDatabase();
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
            await SeedAsync(db);
            await migrator.MigrateAsync(Previous);
            var batches = Regex.Split(migrator.GenerateScript(Previous, options: MigrationsSqlGenerationOptions.Idempotent),
                @"^\s*GO\s*$", RegexOptions.Multiline).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

            await db.Database.OpenConnectionAsync();
            foreach (var batch in batches.Concat(batches))
            {
                await using var command = db.Database.GetDbConnection().CreateCommand();
                command.CommandText = batch;
                await command.ExecuteNonQueryAsync();
            }

            (await db.MaterialSampleLines.CountAsync()).Should().Be(1);
            (await db.MaterialSampleRoundLines.CountAsync()).Should().Be(1);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static MaterialSampleLine Line(int number, string name, int sampleId = 0) => new()
    {
        MaterialSampleId = sampleId,
        LineNumber = number,
        Name = name,
        Specification = "600x600",
        Brand = "Viglacera",
        Origin = "Việt Nam",
        Supplier = "NCC gạch",
        UsageLocation = "Sảnh tầng 1",
    };

    private static async Task<MaterialSample> SeedAsync(AppDbContext db)
    {
        var user = new ApplicationUser { PhoneNumber = "0911000077", FullName = "NICON site engineer", IsActive = true };
        var project = new OperationalProject
        {
            Code = "PJ-MIG",
            Name = "Nhà máy",
            Customer = new Customer { Name = "Chủ đầu tư", Type = CustomerType.Company, SourceCode = "referral" },
        };
        var boqLine = new ProjectBoqLine { ItemCode = "GACH-01", Description = "Gạch", Unit = "m2", ApprovedQuantity = 10, SortOrder = 1 };
        db.AddRange(user, project, new ProjectBoqRevision
        {
            OperationalProject = project,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedBy = user,
            Lines = [boqLine],
        });
        var line = Line(1, "Gạch ốp lát ");
        line.BoqLines = [new MaterialSampleBoqLine { ProjectBoqLine = boqLine }];
        var sample = new MaterialSample
        {
            OperationalProject = project,
            Number = 1,
            CreatedBy = user,
            Status = MaterialSampleStatus.Failed,
            Lines = [line],
            Rounds =
            [
                new MaterialSampleRound
                {
                    Round = 1, SubmittedDate = DateTime.UtcNow.Date, NeedByDate = DateTime.UtcNow.Date,
                    Recipient = MaterialSampleRecipient.Owner, Result = MaterialSampleResult.Failed, SubmittedBy = user,
                    Lines =
                    [
                        new MaterialSampleRoundLine
                        {
                            LineNumber = 1, Name = "Gạch ốp lát ", BoqItemCodes = "GACH-01",
                            Result = MaterialSampleResult.Failed, ResultComment = "Sai màu",
                        },
                    ],
                },
            ],
        };
        db.Add(sample);
        await db.SaveChangesAsync();
        return sample;
    }

    private static AppDbContext NewDatabase()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        { InitialCatalog = $"NiconSampleLinesTest_{Guid.NewGuid():N}", Pooling = false };
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
    }
}
