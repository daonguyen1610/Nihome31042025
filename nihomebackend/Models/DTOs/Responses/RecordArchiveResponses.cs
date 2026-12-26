namespace NihomeBackend.Models.DTOs.Responses;

public class BulkArchiveRecordsResponse
{
    public int Requested { get; set; }
    public List<int> ArchivedIds { get; set; } = new();
    public List<BulkArchiveRecordFailure> Failures { get; set; } = new();
}

public class BulkArchiveRecordFailure
{
    public int Id { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Code { get; set; }
}
