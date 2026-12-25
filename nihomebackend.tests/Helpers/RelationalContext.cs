using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NihomeBackend.Data;

namespace nihomebackend.tests.Helpers;

/// <summary>The app model on SQLite, for behaviour InMemory cannot show because it never builds SQL.</summary>
internal sealed class RelationalContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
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
