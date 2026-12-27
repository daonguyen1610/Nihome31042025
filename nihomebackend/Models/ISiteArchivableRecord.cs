namespace NihomeBackend.Models;

public interface ISiteArchivableRecord : IArchivableRecord
{
    int OperationalProjectId { get; }
}

/// <summary>A record that every new schedule publication holds to its WBS item.</summary>
public interface IScheduleLinkedRecord
{
    /// <summary>The item the next publication must still have; null when the record does not count.</summary>
    Guid? LinkedNodeId { get; }
}
