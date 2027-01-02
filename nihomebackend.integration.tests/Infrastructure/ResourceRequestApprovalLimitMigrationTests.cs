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
    private const string BeforeResourceLines = "20270101122000_SiteWorkPlan";
    private const string Previous = "20261227133156_AddPurgeAuditSnapshot";
    private const string HintKey = "procurement.limit.hint";
    private const string OldHint = "Ma trận phê duyệt NICON: yêu cầu vật tư có giá trị theo BOQ (trước VAT) đến hạn mức này do PM dự án " +
        "duyệt, vượt thì BGĐ duyệt. Để trống thì PM duyệt mọi yêu cầu. Hạn mức được ghi vào yêu cầu lúc gửi duyệt.";

    private const string PreviousHintZh = "金额不超过限额 A 时由项目经理审批，超过时由董事会审批。若留空，材料申请由项目经理审批，供应商选择由董事会审批。与限额比较的金额均为税前金额，材料申请按工程量清单单价计算。提交时记录限额。";

    [SqlEvidenceFact]
    public async Task ResourceLines_RoundTripsAnApprovedEquipmentRequestAndBlocksLossyDowngrade()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        { InitialCatalog = $"NiconResourceLines_{Guid.NewGuid():N}", Pooling = false };
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
            db.Database.HasPendingModelChanges().Should().BeFalse();
            var preparer = new ApplicationUser { PhoneNumber = "0911000079", FullName = "Site QS", IsActive = true };
            db.Add(preparer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = "PJ-MIG-RESOURCE",
                Name = "Resource migration",
                Customer = new Customer { Name = "Customer", Type = CustomerType.Company, SourceCode = "referral" },
            };
            var boq = new ProjectBoqRevision
            {
                OperationalProject = project,
                RevisionNumber = 1,
                PreparedByUserId = preparer.Id,
                Status = ProjectBoqRevisionStatus.Approved,
                Lines = [new ProjectBoqLine { ItemCode = "EQ-1", Description = "Crane", Unit = "set", ApprovedQuantity = 10m }],
            };
            var request = new ConstructionResourceRequest
            {
                OperationalProject = project,
                Code = "RR-MIG-RESOURCE",
                CreatedByUserId = preparer.Id,
                LastEditedByUserId = preparer.Id,
                Type = ConstructionResourceType.Equipment,
                Status = ConstructionReviewStatus.ResourceApproved,
                NeedByDate = DateTime.UtcNow.AddDays(10),
                Lines = [new ConstructionResourceRequestLine { ProjectBoqLine = boq.Lines[0], Quantity = 4m, Unit = "set" }],
            };
            db.AddRange(boq, request);
            await db.SaveChangesAsync();
            var boqId = boq.Lines[0].Id;
            db.ChangeTracker.Clear();

            await migrator.MigrateAsync(BeforeResourceLines);
            await migrator.MigrateAsync();

            var migrated = await db.ConstructionResourceRequestLines.SingleAsync();
            (migrated.ProjectBoqLineId, migrated.Quantity, migrated.Unit).Should().Be(((int?)boqId, 4m, "set"));
            db.ConstructionResourceRequestLines.Add(new ConstructionResourceRequestLine
            {
                ConstructionResourceRequestId = migrated.ConstructionResourceRequestId,
                Quantity = 1m,
                Unit = "set",
                SortOrder = 1,
            });
            await db.SaveChangesAsync();
            var downgrade = () => migrator.MigrateAsync(BeforeResourceLines);
            await downgrade.Should().ThrowAsync<SqlException>().WithMessage("*lose resource request line data*");
            (await db.ConstructionResourceRequestLines.CountAsync()).Should().Be(2);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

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
                new Translation { Key = HintKey, LanguageCode = "en", Value = "ADMIN wording", Category = "procurement" },
                new Translation { Key = HintKey, LanguageCode = "zh", Value = PreviousHintZh, Category = "procurement" });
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
            texts["zh"].Should().NotBe(PreviousHintZh);

            // A Board decision taken with no limit A lives only in the new column, so the downgrade stops.
            await db.ConstructionResourceRequests.Where(x => x.Code == "RR-BLANK")
                .ExecuteUpdateAsync(x => x.SetProperty(r => r.RequiresBoardApproval, true));
            var downgrade = () => migrator.MigrateAsync(Previous);
            await downgrade.Should().ThrowAsync<SqlException>();

            ConstructionResourceRequest Request(string code, decimal? amount, decimal? limit) => new()
            {
                Lines = [new ConstructionResourceRequestLine { Quantity = 1m, Unit = "set" }],
                OperationalProjectId = project.Id,
                Code = code,
                Type = ConstructionResourceType.Equipment,
                Status = amount is null ? ConstructionReviewStatus.Draft : ConstructionReviewStatus.PendingResourceApproval,
                SubmittedAmount = amount,
                ApprovalLimit = limit,
                CreatedByUserId = user.Id,
                LastEditedByUserId = user.Id,
            };
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
