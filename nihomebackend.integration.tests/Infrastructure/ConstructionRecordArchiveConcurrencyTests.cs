using System.Data;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

// SQL Server owns the filtered unique index and the concurrency check; InMemory proves neither.
public sealed class ConstructionRecordArchiveConcurrencyTests
{
    [SqlEvidenceFact]
    public async Task ArchivedHandover_FreesTheProject_AndAStaleArchiveLosesToATransition()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = "NiconRecordArchive_" + Guid.NewGuid().ToString("N"),
            Pooling = false,
        }.ConnectionString;
        AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);

        await using var db = Context();
        try
        {
            await db.Database.EnsureCreatedAsync();
            var author = new ApplicationUser
            {
                PhoneNumber = "0911000042",
                Email = "project.manager@nicon.test",
                FullName = "Quản lý dự án NICON",
                IsActive = true,
            };
            var project = new OperationalProject
            {
                Code = "PJ-SQL-HANDOVER",
                Name = "Nhà xưởng Tân Uyên",
                Customer = new Customer { Name = "Công ty Gỗ Tân Uyên" },
            };
            db.AddRange(author, project);
            await db.SaveChangesAsync();
            HandoverRecord Handover(string code) => new()
            {
                OperationalProjectId = project.Id,
                HandoverCode = code,
                Title = "Bàn giao nhà xưởng",
                PlannedHandoverDate = new DateOnly(2026, 12, 20),
                ResponsibleUserId = author.Id,
                CreatedByUserId = author.Id,
            };
            var first = Handover("HO-001");
            db.Add(first);
            await db.SaveChangesAsync();
            first.ArchivedAt = DateTime.UtcNow;
            first.RestoreUntil = DateTime.UtcNow.AddDays(30);
            first.ArchivedByUserId = author.Id;
            first.ArchiveReason = "Lập nhầm";
            await db.SaveChangesAsync();

            db.Add(Handover("HO-002"));
            await db.SaveChangesAsync();
            await using var third = Context();
            third.Add(Handover("HO-003"));
            await third.Invoking(context => context.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>();

            var record = new AcceptanceRecord
            {
                OperationalProjectId = project.Id,
                AcceptanceCode = "A-001",
                Title = "Nghiệm thu móng",
                AcceptanceDate = new DateOnly(2026, 12, 1),
                CreatedByUserId = author.Id,
            };
            db.Add(record);
            await db.SaveChangesAsync();
            await using var late = Context();
            var draft = await late.AcceptanceRecords.SingleAsync(item => item.Id == record.Id);
            record.Status = AcceptanceStatus.Submitted;
            await db.SaveChangesAsync();
            draft.ArchivedAt = DateTime.UtcNow;
            draft.ArchiveReason = "Lập nhầm";
            await late.Invoking(context => context.SaveChangesAsync())
                .Should().ThrowAsync<DbUpdateConcurrencyException>();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [SqlEvidenceFact]
    public async Task APaymentBeingCreated_HoldsOffTheArchiveOfItsQsBatch()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = "NiconRecordArchive_" + Guid.NewGuid().ToString("N"),
            Pooling = false,
        }.ConnectionString;
        AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);

        await using var db = Context();
        try
        {
            await db.Database.EnsureCreatedAsync();
            var author = new ApplicationUser { PhoneNumber = "0911000043", FullName = "QS công trường NICON", IsActive = true };
            var project = new OperationalProject
            {
                Code = "PJ-SQL-QS",
                Name = "Nhà xưởng Tân Uyên",
                Customer = new Customer { Name = "Công ty Gỗ Tân Uyên" },
            };
            db.AddRange(author, project);
            await db.SaveChangesAsync();
            var contract = new Contract
            {
                ContractNumber = "HD-SQL-739",
                CustomerId = project.CustomerId,
                OperationalProjectId = project.Id,
                Direction = ContractDirection.Downstream,
            };
            db.Add(contract);
            await db.SaveChangesAsync();
            var batch = new ConstructionQsBatch
            {
                OperationalProjectId = project.Id,
                Code = "QS-SQL-739",
                Direction = ConstructionQsDirection.Downstream,
                Status = ConstructionReviewStatus.CmApproved,
                ContractId = contract.Id,
                IsActiveLineage = true,
                CreatedByUserId = author.Id,
                LastEditedByUserId = author.Id,
            };
            db.Add(batch);
            await db.SaveChangesAsync();

            await using var paying = Context();
            await using var payment = await paying.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            (await FinanceService.IsPaymentQsValidAsync(paying, batch.Id, contract.Id, default)).Should().BeTrue();

            await using var archiving = Context();
            var row = await archiving.ConstructionQsBatches.SingleAsync(x => x.Id == batch.Id);
            row.ArchivedAt = DateTime.UtcNow;
            var archive = archiving.SaveChangesAsync();
            (await Task.WhenAny(archive, Task.Delay(TimeSpan.FromSeconds(3)))).Should().NotBeSameAs(archive);
            await payment.CommitAsync();
            (await archive).Should().Be(1);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [SqlEvidenceFact]
    public async Task ARollingPlanSavedOnSqlServer_IsStillThereForTheNextRequest()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = "NiconRollingPlan_" + Guid.NewGuid().ToString("N"),
            Pooling = false,
        }.ConnectionString;
        AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
        static RollingPlanService Plans(AppDbContext context) =>
            new(context, new ProjectAccessService(context, new PermissionService(context)), TimeProvider.System);

        await using var db = Context();
        try
        {
            await db.Database.EnsureCreatedAsync();
            var engineer = new ApplicationUser
            {
                PhoneNumber = "0911000043",
                Email = "site.engineer@nicon.test",
                FullName = "Kỹ sư công trường NICON",
                IsActive = true,
            };
            db.AddRange(engineer, new SiteSettings { CmScheduleDelayThresholdPercent = 5m });
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = "PJ-SQL-PLAN",
                Name = "Nhà xưởng Bàu Bàng",
                Customer = new Customer { Name = "Công ty Cơ khí Bàu Bàng" },
                ProjectManagerUserId = engineer.Id,
            };
            db.Add(project);
            await db.SaveChangesAsync();
            var task = new ConstructionTask { OperationalProjectId = project.Id, TaskCode = "1.1", Name = "Đổ bê tông sàn", Wbs = "1.1" };
            db.Add(task);
            await db.SaveChangesAsync();
            var week = RollingPlanMath.MondayOf(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)));
            db.Add(new CmScheduleBaseline
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = "Published",
                SiteManagerUserId = engineer.Id,
                ItemsJson = JsonSerializer.Serialize(new List<CmScheduleLine>
                {
                    new(task.Id, null, Guid.NewGuid(), "1.1", task.Name, week, week.AddDays(5), week, week.AddDays(5), 100, true, []),
                }),
            });
            await db.SaveChangesAsync();

            int planId;
            await using (var writing = Context())
                planId = (await Plans(writing).CreateAsync(project.Id, new RollingPlanCreateRequest
                {
                    WeekStart = week,
                    Lines = [new() { TaskId = task.Id, ResponsibleUserId = engineer.Id, ExpectedWeek1Percent = 40, ExpectedWeek2Percent = 80 }],
                }, engineer.Id, default)).Id;

            await using var reading = Context();
            (await reading.RollingPlans.AnyAsync(x => x.Id == planId)).Should().BeTrue();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
