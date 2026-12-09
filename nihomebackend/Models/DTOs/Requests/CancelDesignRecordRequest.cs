namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>Cancels a design record before it reaches the customer; the reason is required (N-03).</summary>
public class CancelDesignRecordRequest
{
    public string? Reason { get; set; }
}
