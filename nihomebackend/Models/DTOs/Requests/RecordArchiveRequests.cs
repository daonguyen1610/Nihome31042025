namespace NihomeBackend.Models.DTOs.Requests;

public class ArchiveRecordRequest
{
    public string Reason { get; set; } = string.Empty;
}

public class BulkArchiveRecordsRequest
{
    public List<int> Ids { get; set; } = new();
    public string Reason { get; set; } = string.Empty;
}
