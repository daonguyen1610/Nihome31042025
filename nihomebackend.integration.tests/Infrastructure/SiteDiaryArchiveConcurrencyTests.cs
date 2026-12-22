using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

// SQL Server owns the filtered unique index and the concurrency check; InMemory proves neither.
public sealed class SiteDiaryArchiveConcurrencyTests
{
    [SqlEvidenceFact]
    public async Task ArchivedDiary_FreesItsDate_AndRefusesAStaleWrite()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = "NiconSiteDiaryArchive_" + Guid.NewGuid().ToString("N"),
            Pooling = false,
        }.ConnectionString;
        AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);

        await using var db = Context();
        try
        {
            await db.Database.EnsureCreatedAsync();
            var author = new ApplicationUser
            {
                PhoneNumber = "0911000041",
                Email = "site.commander@nicon.test",
                FullName = "Chỉ huy trưởng NICON",
                IsActive = true,
            };
            var project = new OperationalProject
            {
                Code = "PJ-SQL-DIARY",
                Name = "Nhà máy An Phú",
                Customer = new Customer { Name = "Công ty May An Phú" },
            };
            db.AddRange(author, project);
            await db.SaveChangesAsync();
            SiteDiary Diary() => new()
            {
                OperationalProjectId = project.Id,
                DiaryDate = new DateOnly(2026, 12, 1),
                WeatherCode = "sunny",
                WorkPerformed = "Đào móng trục A",
                CreatedByUserId = author.Id,
            };
            var first = Diary();
            db.SiteDiaries.Add(first);
            await db.SaveChangesAsync();

            await using var stale = Context();
            var staleCopy = await stale.SiteDiaries.SingleAsync(item => item.Id == first.Id);
            first.ArchivedAt = DateTime.UtcNow;
            first.RestoreUntil = DateTime.UtcNow.AddDays(30);
            first.ArchivedByUserId = author.Id;
            first.ArchiveReason = "Nhập nhầm ngày";
            await db.SaveChangesAsync();

            staleCopy.Status = SiteDiaryStatus.Submitted;
            await stale.Invoking(context => context.SaveChangesAsync())
                .Should().ThrowAsync<DbUpdateConcurrencyException>();

            var second = Diary();
            db.SiteDiaries.Add(second);
            await db.SaveChangesAsync();

            // A submit that lands first must fail an archive that was checked against the draft.
            await using var late = Context();
            var draft = await late.SiteDiaries.SingleAsync(item => item.Id == second.Id);
            second.Status = SiteDiaryStatus.Submitted;
            await db.SaveChangesAsync();
            draft.ArchivedAt = DateTime.UtcNow;
            draft.RestoreUntil = DateTime.UtcNow.AddDays(30);
            draft.ArchiveReason = "Nhập nhầm ngày";
            await late.Invoking(context => context.SaveChangesAsync())
                .Should().ThrowAsync<DbUpdateConcurrencyException>();
            db.SiteDiaries.Add(Diary());
            await db.Invoking(context => context.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
