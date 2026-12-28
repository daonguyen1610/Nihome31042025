using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>#867: a request sent above limit A keeps the Board after the flag gets its own column.</summary>
public class ResourceRequestApprovalLimitMigrationTests
{
    private const string Previous = "20261227133156_AddPurgeAuditSnapshot";
    private const string HintKey = "procurement.limit.hint";
    private const string OldHint = "Ma trận phê duyệt NICON: yêu cầu vật tư có giá trị theo BOQ (trước VAT) đến hạn mức này do PM dự án " +
        "duyệt, vượt thì BGĐ duyệt. Để trống thì PM duyệt mọi yêu cầu. Hạn mức được ghi vào yêu cầu lúc gửi duyệt.";

    [SqlEvidenceFact]
    public async Task DowngradeThenUpgrade_FillsTheBoardFlagOnlyAboveLimitA_AndKeepsAdminWording()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        { InitialCatalog = $"NiconLimitATest_{Guid.NewGuid():N}", Pooling = false };
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
            db.Database.HasPendingModelChanges().Should().BeFalse();
            var user = new ApplicationUser { PhoneNumber = "0911000078", FullName = "NICON site QS", IsActive = true };
            var project = new OperationalProject
            {
                Code = "PJ-MIG-A",
                Name = "Nhà máy",
                Customer = new Customer { Name = "Chủ đầu tư", Type = CustomerType.Company, SourceCode = "referral" },
            };
            db.AddRange(user, project);
            await db.SaveChangesAsync();
            db.ConstructionResourceRequests.AddRange(
                Request("RR-BLANK", 500m, null),
                Request("RR-EQUAL", 1_000m, 1_000m),
                Request("RR-ABOVE", 1_000.0001m, 1_000m),
                Request("RR-DRAFT", null, null));
            db.Translations.RemoveRange(db.Translations.Where(x => x.Key == HintKey));
            await db.SaveChangesAsync();
            db.Translations.AddRange(
                new Translation { Key = HintKey, LanguageCode = "vi", Value = OldHint, Category = "procurement" },
                new Translation { Key = HintKey, LanguageCode = "en", Value = "ADMIN wording", Category = "procurement" });
            await db.SaveChangesAsync();

            await migrator.MigrateAsync(Previous);
            await migrator.MigrateAsync();

            db.ChangeTracker.Clear();
            (await db.ConstructionResourceRequests.Where(x => x.RequiresBoardApproval).Select(x => x.Code).ToListAsync())
                .Should().Equal("RR-ABOVE");
            var texts = await db.Translations.AsNoTracking().Where(x => x.Key == HintKey)
                .ToDictionaryAsync(x => x.LanguageCode, x => x.Value);
            texts["vi"].Should().NotBe(OldHint);
            texts["en"].Should().Be("ADMIN wording");

            ConstructionResourceRequest Request(string code, decimal? amount, decimal? limit) => new()
            {
                OperationalProjectId = project.Id,
                Code = code,
                Type = ConstructionResourceType.Equipment,
                Status = amount is null ? ConstructionReviewStatus.Draft : ConstructionReviewStatus.PendingResourceApproval,
                Quantity = 1m,
                Unit = "set",
                SubmittedAmount = amount,
                ApprovalLimit = limit,
                CreatedByUserId = user.Id,
                LastEditedByUserId = user.Id,
            };
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
