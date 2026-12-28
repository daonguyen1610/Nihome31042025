using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace nihomebackend.tests.Helpers;

public static class DbContextFactory
{
    public static AppDbContext Create(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName ?? Guid.NewGuid().ToString())
            .Options;

        var context = new AppDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    /// <summary>
    /// <see cref="Create"/> with a new 8-byte row version on every save, as SQL Server assigns, for services
    /// that require the version the caller read.
    /// </summary>
    public static AppDbContext CreateVersioned()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new RowVersionInterceptor())
            .Options;

        var context = new AppDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    private sealed class RowVersionInterceptor : SaveChangesInterceptor
    {
        private long _version;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Assign(eventData.Context!);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Assign(eventData.Context!);
            return base.SavingChanges(eventData, result);
        }

        private void Assign(DbContext context)
        {
            foreach (var entry in context.ChangeTracker.Entries<IConcurrencyTracked>()
                         .Where(entry => entry.State is EntityState.Added or EntityState.Modified))
                entry.Entity.RowVersion = BitConverter.GetBytes(++_version);
        }
    }

    /// <summary>
    /// Relational in-memory database for services that use set-based operations
    /// (ExecuteUpdate/ExecuteDelete), which the InMemory provider cannot translate.
    /// The open connection keeps the schema alive for the context's lifetime.
    /// </summary>
    public static AppDbContext CreateRelational(params IInterceptor[] interceptors)
    {
        // Foreign keys stay off to match the InMemory provider these tests were
        // written against; fixtures intentionally omit unrelated parent rows
        // (for example a seeded customer for a project) that the tested service
        // never reads.
        var connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptors)
            .Options;

        var context = new SqliteAppDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }
}
