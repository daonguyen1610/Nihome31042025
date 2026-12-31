using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public sealed class SurveyDocumentArchiveConcurrencyTests
{
    [SqlEvidenceTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ManualDriveWriteSerializesWithSurveyArchive(bool resolveConflict, bool archiveFirst)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconSurveyArchive_{Guid.NewGuid():N}",
            Pooling = false,
        }.ConnectionString;
        AppDbContext Context(SaveChangesInterceptor? interceptor = null)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection);
            if (interceptor is not null) options.AddInterceptors(interceptor);
            return new AppDbContext(options.Options);
        }

        await using var db = Context();
        try
        {
            await db.Database.EnsureCreatedAsync();
            var actor = new ApplicationUser { PhoneNumber = "0911000041", FullName = "NICON surveyor", IsActive = true };
            db.Users.Add(actor);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = "PJ-SURVEY-ARCHIVE",
                Name = "Nhà máy An Phú",
                Customer = new Customer { Name = "Công ty An Phú" },
                ProjectManagerUserId = actor.Id,
            };
            var survey = new Survey { Code = "SV-ARCHIVE", Location = "An Phú", OperationalProject = project };
            var media = new SurveyMedia { Survey = survey, OriginalFileName = "field.jpg", ContentType = "image/jpeg" };
            db.SurveyMedia.Add(media);
            await db.SaveChangesAsync();
            var document = new ProjectDocument
            {
                OperationalProjectId = project.Id,
                Category = ProjectDocumentCategory.Survey,
                SourceModule = ProjectDocumentSourceModule.Survey,
                SourceType = ProjectDocumentSourceType.ExistingManagedFile,
                SourceEntityType = nameof(SurveyMedia),
                SourceRecordId = media.Id,
                SyncStatus = resolveConflict ? ProjectDocumentSyncStatus.Conflict : ProjectDocumentSyncStatus.Failed,
                ConflictState = resolveConflict ? ProjectDocumentConflictState.PendingConfirmation : ProjectDocumentConflictState.None,
            };
            db.ProjectDocuments.Add(document);
            await db.SaveChangesAsync();
            var before = document.RowVersion.ToArray();

            await using var archiving = Context();
            await archiving.Database.OpenConnectionAsync();
            await archiving.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 1000");
            Task<int> ArchiveAsync() => archiving.Surveys.Where(item => item.Id == survey.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.ArchivedAt, DateTime.UtcNow)
                    .SetProperty(item => item.ArchivedByUserId, actor.Id)
                    .SetProperty(item => item.ArchiveReason, "Nhập nhầm")
                    .SetProperty(item => item.RestoreUntil, DateTime.UtcNow.AddDays(30)));

            var beforeSave = new BeforeDocumentSave(async () =>
            {
                // The source has already been read. Its write lock must wait until the document commits.
                // ExecuteUpdate uses EF Core's execution strategy, which wraps SQL lock timeouts.
                var wrapped = await Assert.ThrowsAsync<InvalidOperationException>(() => ArchiveAsync());
                var blocked = Assert.IsType<SqlException>(wrapped.InnerException);
                Assert.Equal(1222, blocked.Number);
            });
            await using var writing = Context(archiveFirst ? null : beforeSave);
            var documents = new ProjectDocumentService(writing, null!, null!, null!, null!);
            Task WriteAsync() => resolveConflict
                ? documents.ResolveConflictAsync(project.Id, document.Id, new ResolveProjectDocumentConflictRequest
                { ConfirmKeepBoth = true }, actor.Id, false)
                : documents.RetryAsync(project.Id, document.Id, actor.Id, false);

            if (archiveFirst)
            {
                await using (var archiveTransaction = await archiving.Database.BeginTransactionAsync())
                {
                    Assert.Equal(1, await ArchiveAsync());
                    await writing.Database.OpenConnectionAsync();
                    await writing.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 1000");
                    var blocked = await Assert.ThrowsAsync<SqlException>(WriteAsync);
                    Assert.Equal(1222, blocked.Number);
                    await archiveTransaction.CommitAsync();
                }
                var rejected = await Assert.ThrowsAsync<RecordArchiveException>(WriteAsync);
                Assert.Equal(RecordArchiving.ArchivedCode, rejected.Code);
            }
            else
            {
                await WriteAsync();
                Assert.Equal(1, await ArchiveAsync());
            }

            var persisted = await db.ProjectDocuments.AsNoTracking().SingleAsync();
            Assert.Equal(archiveFirst, before.SequenceEqual(persisted.RowVersion));
            Assert.Equal(archiveFirst
                ? document.SyncStatus
                : ProjectDocumentSyncStatus.Pending, persisted.SyncStatus);
            Assert.NotNull(await db.Surveys.AsNoTracking().Select(item => item.ArchivedAt).SingleAsync());
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class BeforeDocumentSave(Func<Task> check) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await check();
            return result;
        }
    }
}
