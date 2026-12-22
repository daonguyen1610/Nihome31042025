using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Services;

namespace nihomebackend.tests.Helpers;

/// <summary>The real handover service, so gate tests read as-built groups and punch items from the database.</summary>
public static class HandoverRecordServiceFactory
{
    public static HandoverRecordService Create(AppDbContext db) => new(
        db,
        NullLogger<HandoverRecordService>.Instance,
        new AsBuiltDocumentCategoryService(db, NullLogger<AsBuiltDocumentCategoryService>.Instance),
        Mock.Of<IProjectAccessService>());
}
