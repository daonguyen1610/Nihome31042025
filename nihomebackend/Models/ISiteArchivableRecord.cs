namespace NihomeBackend.Models;

public interface ISiteArchivableRecord
{
    int Id { get; }
    int OperationalProjectId { get; }
    DateTime? ArchivedAt { get; set; }
    int? ArchivedByUserId { get; set; }
    string? ArchiveReason { get; set; }
    DateTime? RestoreUntil { get; set; }
}

/// <summary>A record that every new schedule publication holds to its WBS item.</summary>
public interface IScheduleLinkedRecord
{
    /// <summary>The item the next publication must still have; null when the record does not count.</summary>
    Guid? LinkedNodeId { get; }
}
