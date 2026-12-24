using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class AsBuiltDocumentCategoryServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task GetAllAsync_DoesNotSeedDefaults_WhenTableIsEmpty()
    {
        var service = new AsBuiltDocumentCategoryService(
            _db, NullLogger<AsBuiltDocumentCategoryService>.Instance);

        var result = await service.GetAllAsync(includeInactive: true);

        Assert.Empty(result);
        Assert.Empty(_db.AsBuiltDocumentCategories);
    }

    [Fact]
    public async Task GetAllAsync_DoesNotCountArchivedDocuments()
    {
        _db.AsBuiltDocumentCategories.Add(new AsBuiltDocumentCategory { Id = 1, Code = "Drawing", Name = "Bản vẽ" });
        _db.AsBuiltDocuments.AddRange(
            new AsBuiltDocument { Id = 1, CategoryId = 1 },
            new AsBuiltDocument { Id = 2, CategoryId = 1, RemovedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();
        var service = new AsBuiltDocumentCategoryService(
            _db, NullLogger<AsBuiltDocumentCategoryService>.Instance);

        var result = await service.GetAllAsync(includeInactive: true);

        Assert.Equal(1, Assert.Single(result).DocumentCount);
    }
}
