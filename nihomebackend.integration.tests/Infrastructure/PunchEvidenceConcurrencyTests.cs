using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

// The unique index, the Status concurrency token and the rollback exist only on SQL Server.
public sealed class PunchEvidenceConcurrencyTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    [SqlEvidenceFact]
    public async Task SameFileTwiceAtOnce_KeepsOneEvidenceOneDocumentAndOneFile()
    {
        await using var database = await PunchDatabase.CreateAsync();
        var barrier = new BeforeEvidenceSave();
        await using var first = database.Context(barrier);
        var slow = database.Service(first).AddAsync(database.PunchId, Photo(), 0, database.UserId);
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await using var second = database.Context();
            (await database.Service(second).AddAsync(database.PunchId, Photo(), 0, database.UserId)).Should().BeTrue();
        }
        finally { barrier.Release.TrySetResult(); }

        (await slow).Should().BeFalse(); // the other upload already attached the file
        await database.ShouldHoldAsync(1);
    }

    [SqlEvidenceTheory]
    [InlineData(PunchStatus.Verified)]
    [InlineData(PunchStatus.Cancelled)]
    public async Task StatusChangeWinsOverAnUploadInFlight_AndLeavesNoRowOrFile(PunchStatus winner)
    {
        await using var database = await PunchDatabase.CreateAsync();
        var barrier = new BeforeEvidenceSave();
        await using var uploading = database.Context(barrier);
        var upload = database.Service(uploading).AddAsync(database.PunchId, Photo(), 0, database.UserId);
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await using var changing = database.Context();
            (await changing.PunchItems.SingleAsync()).Status = winner;
            await changing.SaveChangesAsync();
        }
        finally { barrier.Release.TrySetResult(); }

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => upload);
        await database.ShouldHoldAsync(0);
    }

    [SqlEvidenceTheory]
    [InlineData(PunchStatus.Fixed, PunchStatus.Verified)]
    [InlineData(PunchStatus.Fixed, PunchStatus.Open)]
    [InlineData(PunchStatus.Open, PunchStatus.Cancelled)]
    public async Task StatusChangeWinsOverAPinInFlight(PunchStatus from, PunchStatus winner)
    {
        await using var database = await PunchDatabase.CreateAsync();
        var (_, itemId) = await database.SeedHistoryAsync(database.PunchId);
        await using (var arranging = database.Context())
        {
            (await arranging.PunchItems.SingleAsync()).Status = from;
            await arranging.SaveChangesAsync();
        }
        var barrier = new BeforeAnySave();
        await using var pinning = database.Context(barrier);
        var pin = database.Service(pinning).PinAsync(database.PunchId,
            new SetPunchPinRequest { IfcReleaseItemId = itemId, ReopenCycle = 0, Page = 1, X = 0.1m, Y = 0.1m },
            database.UserId, await database.DossiersAsync());
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await using var changing = database.Context();
            var punch = await changing.PunchItems.SingleAsync();
            punch.Status = winner;
            if (winner == PunchStatus.Open) punch.ReopenCount++;
            await changing.SaveChangesAsync();
        }
        finally { barrier.Release.TrySetResult(); }

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => pin);
        await using var verify = database.Context();
        (await verify.PunchPins.CountAsync()).Should().Be(1);
    }

    [SqlEvidenceFact]
    public async Task PinsOnTwoPunchesAtTheSameMomentBothSave()
    {
        await using var database = await PunchDatabase.CreateAsync();
        var (_, itemId) = await database.SeedHistoryAsync(database.PunchId);
        var sibling = await database.SeedSiblingAsync();
        var request = new SetPunchPinRequest { IfcReleaseItemId = itemId, ReopenCycle = 0, Page = 1, X = 0.1m, Y = 0.1m };
        var dossiers = await database.DossiersAsync();
        BeforeAnySave first = new(), second = new();
        await using var one = database.Context(first);
        await using var other = database.Context(second);
        var pinOne = database.Service(one).PinAsync(database.PunchId, request, database.UserId, dossiers);
        var pinOther = database.Service(other).PinAsync(sibling, request, database.UserId, dossiers);
        try
        {
            await Task.WhenAll(first.Reached.Task, second.Reached.Task).WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            first.Release.TrySetResult();
            second.Release.TrySetResult();
        }

        (await pinOne).Should().BeTrue();
        (await pinOther).Should().BeTrue();
        // The same pin sent again changes nothing, so the caller writes no audit entry.
        await using var again = database.Context();
        (await database.Service(again).PinAsync(sibling, request, database.UserId, dossiers)).Should().BeFalse();
    }

    [SqlEvidenceFact]
    public async Task ANewRevWaitsForAPinInFlight()
    {
        await using var database = await PunchDatabase.CreateAsync();
        var (_, itemId) = await database.SeedHistoryAsync(database.PunchId);
        var barrier = new BeforeAnySave();
        await using var pinning = database.Context(barrier);
        var pin = database.Service(pinning).PinAsync(database.PunchId,
            new SetPunchPinRequest { IfcReleaseItemId = itemId, ReopenCycle = 0, Page = 1, X = 0.1m, Y = 0.1m },
            database.UserId, await database.DossiersAsync());
        await using var releasing = database.Context();
        Task<int> supersede;
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            supersede = releasing.ShopDrawings.ExecuteUpdateAsync(x => x.SetProperty(d => d.SupersededAt, DateTime.UtcNow));
            (await Task.WhenAny(supersede, Task.Delay(TimeSpan.FromSeconds(3)))).Should().NotBeSameAs(supersede);
        }
        finally { barrier.Release.TrySetResult(); }

        (await pin).Should().BeTrue();
        (await supersede).Should().Be(1);
    }

    [SqlEvidenceFact]
    public async Task DeletionWinsOverAnUploadInFlight_AndLeavesNoRowOrFile()
    {
        await using var database = await PunchDatabase.CreateAsync();
        var barrier = new BeforeEvidenceSave();
        await using var uploading = database.Context(barrier);
        var upload = database.Service(uploading).AddAsync(database.PunchId, Photo(), 0, database.UserId);
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await using var deleting = database.Context();
            (await PunchItems(deleting).DeleteAsync(database.PunchId)).Should().BeTrue();
        }
        finally { barrier.Release.TrySetResult(); }

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => upload);
        await database.ShouldHoldAsync(0);
    }

    [SqlEvidenceFact]
    public async Task FailureAfterTheFileIsStored_LeavesNothing_AndRetrySucceeds()
    {
        await using var database = await PunchDatabase.CreateAsync();
        await using (var failing = database.Context(new FailEvidenceSave()))
            await Assert.ThrowsAsync<IOException>(() =>
                database.Service(failing).AddAsync(database.PunchId, Photo(), 0, database.UserId));
        await database.ShouldHoldAsync(0);

        await using var retry = database.Context();
        (await database.Service(retry).AddAsync(database.PunchId, Photo(), 0, database.UserId)).Should().BeTrue();
        await database.ShouldHoldAsync(1);
    }

    [SqlEvidenceFact]
    public async Task UnrelatedUniqueViolation_IsNotReportedAsSuccess()
    {
        await using var database = await PunchDatabase.CreateAsync();
        await using var db = database.Context();
        // A second item with the same code is pending when the evidence is saved.
        var documents = new RowAndFileDocuments(db, database.Storage,
            () => db.PunchItems.Add(new PunchItem
            {
                OperationalProjectId = database.ProjectId,
                PunchCode = "P-0001",
                Title = "Duplicate code",
            }));
        var service = new PunchEvidenceService(db, documents, database.Storage, null!, NullLogger<PunchEvidenceService>.Instance);

        await Assert.ThrowsAsync<DbUpdateException>(() => service.AddAsync(database.PunchId, Photo(), 0, database.UserId));
        await database.ShouldHoldAsync(0);
    }

    [SqlEvidenceFact]
    public async Task APunchItemWithHistoryCannotBeDeleted_AndAnEmptyOneCan()
    {
        await using var database = await PunchDatabase.CreateAsync();
        await database.SeedHistoryAsync(database.PunchId);
        var empty = await database.SeedSiblingAsync();

        await using var db = database.Context();
        var response = await PunchItems(db).BulkDeleteAsync([database.PunchId, empty]);

        response.Deleted.Should().Be(1);
        response.Failures.Select(x => x.Id).Should().Equal(database.PunchId);
        await using var verify = database.Context();
        (await verify.PunchItems.Select(x => x.Id).ToListAsync()).Should().Equal(database.PunchId);
        (await verify.PunchEvidence.CountAsync()).Should().Be(1);
        (await verify.PunchPins.CountAsync()).Should().Be(1);
    }

    [SqlEvidenceFact]
    public async Task PunchDeletion_RacedByNewEvidence_RollsBackWhole()
    {
        await using var database = await PunchDatabase.CreateAsync();
        var barrier = new BeforeAnySave();
        await using var deleting = database.Context(barrier);
        var deletion = PunchItems(deleting).DeleteAsync(database.PunchId);
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await database.SeedHistoryAsync(database.PunchId);
        }
        finally { barrier.Release.TrySetResult(); }

        await Assert.ThrowsAsync<DbUpdateException>(() => deletion);
        await using var verify = database.Context();
        (await verify.PunchItems.CountAsync()).Should().Be(1);
        (await verify.PunchEvidence.CountAsync()).Should().Be(1);
        (await verify.PunchPins.CountAsync()).Should().Be(1);
    }

    [SqlEvidenceFact]
    public async Task TheSamePinSentTwiceAtOnceIsSavedOnce()
    {
        await using var database = await PunchDatabase.CreateAsync();
        var (_, itemId) = await database.SeedHistoryAsync(database.PunchId);
        var request = new SetPunchPinRequest { IfcReleaseItemId = itemId, ReopenCycle = 0, Page = 1, X = 0.2m, Y = 0.2m };
        var dossiers = await database.DossiersAsync();
        var barrier = new BeforeAnySave();
        await using var one = database.Context(barrier);
        await using var other = database.Context();
        var first = database.Service(one).PinAsync(database.PunchId, request, database.UserId, dossiers);
        Task<bool?> second;
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            second = database.Service(other).PinAsync(database.PunchId, request, database.UserId, dossiers);
            await Task.Delay(TimeSpan.FromSeconds(1));
            second.IsCompleted.Should().BeFalse("pins on one punch item take turns");
        }
        finally { barrier.Release.TrySetResult(); }

        (await first).Should().BeTrue();
        (await second).Should().BeFalse();
        await using var verify = database.Context();
        (await verify.PunchPins.CountAsync(x => x.X == 0.2m)).Should().Be(1);
    }

    // A pooled connection stays open in the pool, so a session lock left on it would block the next pin.
    [SqlEvidenceFact]
    public async Task APinOnAPooledConnectionLeavesNoLockBehind()
    {
        await using var database = await PunchDatabase.CreateAsync();
        var (_, itemId) = await database.SeedHistoryAsync(database.PunchId);
        var request = new SetPunchPinRequest { IfcReleaseItemId = itemId, ReopenCycle = 0, Page = 1, X = 0.3m, Y = 0.3m };

        await using (var pooled = database.Context(pooling: true))
            (await database.Service(pooled).PinAsync(database.PunchId, request, database.UserId,
                await database.DossiersAsync())).Should().BeTrue();

        await using var other = database.Context();
        var resource = $"punch-pin-{database.PunchId}";
        var free = await other.Database
            .SqlQuery<int>($"SELECT CAST(APPLOCK_TEST('public', {resource}, 'Exclusive', 'Session') AS int) AS Value")
            .SingleAsync();
        free.Should().Be(1);
    }

    private static PunchItemService PunchItems(AppDbContext db) =>
        new(db, Microsoft.Extensions.Logging.Abstractions.NullLogger<PunchItemService>.Instance, null!);

    private static IFormFile Photo() =>
        new FormFile(new MemoryStream(Jpeg), 0, Jpeg.Length, "file", "crack.jpg");

    private sealed class BeforeEvidenceSave : SaveChangesInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<PunchEvidence>().Any(x => x.State == EntityState.Added))
            {
                Reached.TrySetResult();
                await Release.Task;
            }
            return result;
        }
    }

    private sealed class FailEvidenceSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<PunchEvidence>().Any(x => x.State == EntityState.Added)
                ? throw new IOException("Injected failure after the file was stored.")
                : ValueTask.FromResult(result);
    }

    private sealed class MemoryStorage : IProjectDocumentStorageService
    {
        public System.Collections.Concurrent.ConcurrentDictionary<string, bool> Files { get; } = new();
        public void DeleteOwned(int projectId, string localPath) => Files.TryRemove(localPath, out _);

        public Task<StoredProjectDocument> InspectUploadAsync(IFormFile? file, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<StoredProjectDocument> StoreAsync(int projectId, IFormFile? file, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<StoredProjectDocument> StoreDriveImportAsync(int projectId, string fileName, string contentType,
            long? expectedLength, Func<Stream, CancellationToken, Task> writeContent, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<StoredProjectDocument> InspectExistingAsync(ProjectDocumentSourceModule sourceModule, string localPath,
            string originalFileName, CancellationToken ct = default) => throw new NotSupportedException();
        public ManagedDocumentContent? GetContent(int projectId, string localPath, string originalFileName, string contentType) => throw new NotSupportedException();
        public Stream OpenRead(int projectId, string localPath) => throw new NotSupportedException();
    }

    private sealed class BeforeAnySave : SaveChangesInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Reached.TrySetResult();
            await Release.Task;
            return result;
        }
    }

    private sealed class PunchDatabase(string connection) : IAsyncDisposable
    {
        public int PunchId { get; private set; }
        public int UserId { get; private set; }
        public int ProjectId { get; private set; }

        public async Task<(int PunchId, int ProjectId)> SeedPunchAsync(string code)
        {
            await using var db = Context();
            var punch = new PunchItem
            {
                OperationalProject = new OperationalProject
                {
                    Code = code,
                    Name = "Binh Duong works",
                    Customer = new Customer { Name = $"Client {code}" },
                },
                PunchCode = "P-0001",
                Title = "Leaking roof joint",
            };
            db.PunchItems.Add(punch);
            await db.SaveChangesAsync();
            return (punch.Id, punch.OperationalProjectId);
        }

        /// <summary>A second punch item of the first one's Project.</summary>
        public async Task<int> SeedSiblingAsync()
        {
            await using var db = Context();
            var punch = new PunchItem { OperationalProjectId = ProjectId, PunchCode = "P-0002", Title = "Cracked tile" };
            db.PunchItems.Add(punch);
            await db.SaveChangesAsync();
            return punch.Id;
        }

        public async Task<IReadOnlySet<int>> DossiersAsync()
        {
            await using var db = Context();
            return (await db.DesignProjects.Select(x => x.Id).ToListAsync()).ToHashSet();
        }

        // One evidence file and one pin on a released drawing of the punch item's own Project.
        public async Task<(long DocumentId, int ItemId)> SeedHistoryAsync(int punchId, char hash = 'a')
        {
            await using var db = Context();
            var punch = await db.PunchItems.Include(x => x.OperationalProject).SingleAsync(x => x.Id == punchId);
            var design = new DesignProject
            {
                OperationalProjectId = punch.OperationalProjectId,
                ProjectCode = $"DA-{Guid.NewGuid():N}"[..20],
                Name = "Structure dossier",
                CustomerId = punch.OperationalProject.CustomerId,
            };
            var item = new IfcReleaseItem
            {
                ReleasedFileSha256 = new string('b', 64),
                IfcRelease = new IfcRelease
                {
                    DesignProject = design,
                    ReleaseNumber = $"IFC-{Guid.NewGuid():N}"[..20],
                    Title = "Foundation",
                    Status = IfcReleaseStatus.Released,
                    ReleaseDate = DateTime.UtcNow,
                },
                ShopDrawing = new ShopDrawing
                {
                    DesignProject = design,
                    DrawingCode = $"KC-{Guid.NewGuid():N}"[..20],
                    Title = "Foundation plan",
                    DisciplineCode = "structure",
                    Status = ShopDrawingStatus.Released,
                    FilePath = "/files/design/shop/plan.pdf",
                },
            };
            var document = new ProjectDocument
            {
                OperationalProjectId = punch.OperationalProjectId,
                OriginalFileName = "crack.jpg",
                LocalPath = $"/files/{Guid.NewGuid():N}.jpg",
                SourceSlot = Guid.NewGuid().ToString("N"),
            };
            db.PunchEvidence.Add(new PunchEvidence
            {
                PunchItemId = punchId,
                ProjectDocument = document,
                Sha256 = new string(hash, 64),
                CreatedByUserId = UserId,
            });
            db.PunchPins.Add(new PunchPin
            {
                PunchItemId = punchId,
                IfcReleaseItem = item,
                Page = 1,
                X = 0.5m,
                Y = 0.5m,
                CreatedByUserId = UserId,
            });
            await db.SaveChangesAsync();
            return (document.Id, item.Id);
        }

        public AppDbContext Context(SaveChangesInterceptor? interceptor = null, bool pooling = false)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
                new SqlConnectionStringBuilder(connection) { Pooling = pooling }.ConnectionString);
            if (interceptor is not null) options.AddInterceptors(interceptor);
            return new AppDbContext(options.Options);
        }

        public MemoryStorage Storage { get; } = new();

        public PunchEvidenceService Service(AppDbContext db) => new(db, new RowAndFileDocuments(db, Storage),
            Storage, null!, NullLogger<PunchEvidenceService>.Instance);

        public async Task ShouldHoldAsync(int count)
        {
            await using var db = Context();
            (await db.PunchEvidence.CountAsync()).Should().Be(count);
            (await db.ProjectDocuments.Select(x => x.LocalPath).ToListAsync())
                .Should().HaveCount(count).And.BeEquivalentTo(Storage.Files.Keys);
        }

        public static async Task<PunchDatabase> CreateAsync()
        {
            var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
            { InitialCatalog = $"NiconPunchEvidenceTest_{Guid.NewGuid():N}", Pooling = false };
            var database = new PunchDatabase(builder.ConnectionString);
            await using var db = database.Context();
            await db.Database.EnsureCreatedAsync();
            var user = new ApplicationUser { PhoneNumber = "0911000075", FullName = "NICON site engineer", IsActive = true };
            var customer = new Customer { Name = "NICON industrial project client" };
            db.Users.Add(user);
            var punch = new PunchItem
            {
                OperationalProject = new OperationalProject { Code = "PJ-PUNCH-EVD", Name = "An Phu works", Customer = customer },
                PunchCode = "P-0001",
                Title = "Cracked column base",
            };
            db.PunchItems.Add(punch);
            await db.SaveChangesAsync();
            database.PunchId = punch.Id;
            database.UserId = user.Id;
            database.ProjectId = punch.OperationalProjectId;
            return database;
        }

        public async ValueTask DisposeAsync()
        {
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }

    // Stands in for the document service: one stored file and one row, with no Drive or disk.
    private sealed class RowAndFileDocuments(AppDbContext db, MemoryStorage storage, Action? afterSave = null)
        : IProjectDocumentService
    {
        public async Task<ProjectDocumentResponse?> UploadAsync(int projectId, ProjectDocumentUploadRequest request,
            int callerUserId, bool canSeeAll, CancellationToken ct = default)
        {
            var path = $"/files/{Guid.NewGuid():N}.jpg";
            storage.Files[path] = true;
            var document = new ProjectDocument
            {
                OperationalProjectId = projectId,
                OriginalFileName = request.File!.FileName,
                LocalPath = path,
                SourceSlot = path,
            };
            db.ProjectDocuments.Add(document);
            await db.SaveChangesAsync(ct);
            afterSave?.Invoke();
            return new ProjectDocumentResponse { Id = document.Id };
        }
        public Task<IReadOnlyList<ProjectDocumentResponse>?> ListAsync(int projectId, int callerUserId, bool canSeeAll, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProjectDocumentResponse>?> ListForDesignAsync(int projectId, int designProjectId, int callerUserId, bool canSeeAll, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ProjectDocumentDownload?> DownloadAsync(int projectId, long documentId, int callerUserId, bool canSeeAll, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ProjectDocumentResponse?> ClassifyAsync(int projectId, long documentId, ClassifyProjectDocumentRequest request, int callerUserId, bool canSeeAll, NihomeBackend.Services.ClearDriveFolderAccess clearAccess, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ProjectDocumentResponse?> ResolveConflictAsync(int projectId, long documentId, ResolveProjectDocumentConflictRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> DeleteAsync(int projectId, long documentId, int callerUserId, bool canSeeAll, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ProjectDocumentResponse?> RetryAsync(int projectId, long documentId, int callerUserId, bool canSeeAll, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
