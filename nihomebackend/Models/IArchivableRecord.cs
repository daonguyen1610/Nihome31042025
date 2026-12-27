namespace NihomeBackend.Models;

/// <summary>A record that is archived instead of deleted (010-platform FR-022).</summary>
public interface IArchivableRecord
{
    int Id { get; }
    DateTime? ArchivedAt { get; set; }
    int? ArchivedByUserId { get; set; }
    string? ArchiveReason { get; set; }
    DateTime? RestoreUntil { get; set; }
}

/// <summary>
/// Once archived, every write to the record, its children and new links to it is refused when saving
/// (002-crm-sales FR-047).
/// </summary>
public interface IReadOnlyWhenArchived : IArchivableRecord
{
    /// <summary>The state the record keeps while archived, written to the audit log.</summary>
    string ArchiveStatus { get; }
}
