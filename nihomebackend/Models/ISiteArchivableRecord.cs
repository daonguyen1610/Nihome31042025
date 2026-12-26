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
