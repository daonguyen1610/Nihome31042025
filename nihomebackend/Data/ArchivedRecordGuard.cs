using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Data;

/// <summary>
/// Refuses writes to an archived record, to its children and new links to it (002-crm-sales FR-047).
/// Checked while saving because controllers, other services and background jobs all write these tables.
/// </summary>
internal static class ArchivedRecordGuard
{
    // Links the model keeps as plain columns, with no foreign key to find them by.
    private static readonly (Type Owner, string Property, Type Target)[] PlainLinks =
    [
        (typeof(Lead), nameof(Lead.ConvertedCustomerId), typeof(Customer)),
        (typeof(Lead), nameof(Lead.ConvertedOpportunityId), typeof(Opportunity)),
        (typeof(ProjectDocument), nameof(ProjectDocument.CustomerId), typeof(Customer)),
        (typeof(Opportunity), nameof(Opportunity.WonQuoteId), typeof(Quote)),
        (typeof(Tender), nameof(Tender.WonOpportunityId), typeof(Opportunity)),
        (typeof(Opportunity), nameof(Opportunity.WonTenderId), typeof(Tender)),
    ];

    private delegate Task Check(AppDbContext db, HashSet<int> ids, CancellationToken ct);

    /// <summary>One check per record a save can depend on; a child that has children of its own leads to its parent.</summary>
    private static readonly Dictionary<Type, Check> Checks = new()
    {
        [typeof(Customer)] = (db, ids, ct) => CustomerArchivePolicy.EnsureCustomersActiveAsync(db, ids.ToArray(), ct),
        [typeof(Lead)] = EnsureActiveAsync<Lead>,
        [typeof(Opportunity)] = EnsureActiveAsync<Opportunity>,
        [typeof(Quote)] = EnsureActiveAsync<Quote>,
        [typeof(Survey)] = EnsureActiveAsync<Survey>,
        [typeof(Tender)] = EnsureActiveAsync<Tender>,
        [typeof(CapabilityDocument)] = EnsureActiveAsync<CapabilityDocument>,
        [typeof(TenderEstimateRevision)] = async (db, ids, ct) => await EnsureActiveAsync<Tender>(db,
            [.. await db.TenderEstimateRevisions.Where(x => ids.Contains(x.Id)).Select(x => x.TenderId).ToListAsync(ct)], ct),
        [typeof(TenderSubmission)] = async (db, ids, ct) => await EnsureActiveAsync<Tender>(db,
            [.. await db.TenderSubmissions.Where(x => ids.Contains(x.Id)).Select(x => x.TenderId).ToListAsync(ct)], ct),
        [typeof(TenderChecklistItem)] = async (db, ids, ct) => await EnsureActiveAsync<Tender>(db,
            [.. await db.TenderChecklistItems.Where(x => ids.Contains(x.Id)).Select(x => x.TenderId).ToListAsync(ct)], ct),
    };

    public static IReadOnlyCollection<Type> GuardedTypes => Checks.Keys;

    /// <summary>
    /// The records this save depends on, by type. A change to an archived record itself is refused at once;
    /// its <c>ArchivedAt</c> concurrency token covers an archive made after it was loaded.
    /// </summary>
    public static Dictionary<Type, HashSet<int>> Collect(DbContext db)
    {
        var targets = new Dictionary<Type, HashSet<int>>();
        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (IsTaskUnlink(entry)) continue;
            if (entry.Entity is IReadOnlyWhenArchived && entry.State != EntityState.Added)
                RecordArchiving.EnsureActive((DateTime?)entry.Property(nameof(IArchivableRecord.ArchivedAt)).OriginalValue);

            if (entry.Entity is EntityTranslation { EntityType: EntityTypes.Customer })
                Add(targets, typeof(Customer), entry, entry.Property(nameof(EntityTranslation.EntityId)), isChild: true);

            foreach (var key in entry.Metadata.GetForeignKeys())
            {
                var target = key.PrincipalEntityType.ClrType;
                // A cascading key makes the row part of that record, so every change counts.
                var isChild = key.DeleteBehavior == DeleteBehavior.Cascade;
                if (!Checks.ContainsKey(target) || !isChild && !typeof(IReadOnlyWhenArchived).IsAssignableFrom(target)) continue;
                Add(targets, target, entry, entry.Property(key.Properties[0].Name), isChild);
            }

            foreach (var link in PlainLinks)
                if (link.Owner == entry.Metadata.ClrType)
                    Add(targets, link.Target, entry, entry.Property(link.Property), isChild: false);
        }

        return targets;
    }

    /// <summary>Deleting a department task clears its link on the checklist, whatever the tender's state (FR-047).</summary>
    private static bool IsTaskUnlink(EntityEntry entry) =>
        entry is { Entity: TenderChecklistItem { WorkTaskId: null }, State: EntityState.Modified } &&
        entry.Properties.Where(property => property.IsModified)
            .All(property => property.Metadata.Name == nameof(TenderChecklistItem.WorkTaskId));

    private static void Add(
        Dictionary<Type, HashSet<int>> targets, Type target, EntityEntry entry, PropertyEntry property, bool isChild)
    {
        var isNewLink = entry.State == EntityState.Added || property.IsModified;
        if (!isChild && (entry.State == EntityState.Deleted || !isNewLink)) return;

        if (!targets.TryGetValue(target, out var ids)) targets[target] = ids = [];
        if (property.CurrentValue is int current) ids.Add(current);
        if (isChild && entry.State != EntityState.Added && property.OriginalValue is int original) ids.Add(original);
    }

    public static async Task VerifyAsync(AppDbContext db, Dictionary<Type, HashSet<int>> targets, CancellationToken ct)
    {
        foreach (var (type, ids) in targets)
            if (ids.Count > 0) await Checks[type](db, ids, ct);
    }

    private static async Task EnsureActiveAsync<T>(AppDbContext db, HashSet<int> ids, CancellationToken ct)
        where T : class, IReadOnlyWhenArchived
    {
        RecordArchiving.EnsureActive(await Locked<T>(db).Where(x => ids.Contains(x.Id) && x.ArchivedAt != null)
            .Select(x => x.ArchivedAt).FirstOrDefaultAsync(ct));
    }

    internal static IQueryable<T> Locked<T>(AppDbContext db) where T : class
    {
        if (!db.Database.IsSqlServer()) return db.Set<T>();

        // Keep the lock until the enclosing write commits.
        var table = db.Model.FindEntityType(typeof(T))!.GetTableName();
        var sql = string.Concat("SELECT * FROM [", table, "] WITH (UPDLOCK, HOLDLOCK)");
        return db.Set<T>().FromSqlRaw(sql);
    }
}
