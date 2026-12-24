using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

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
}
