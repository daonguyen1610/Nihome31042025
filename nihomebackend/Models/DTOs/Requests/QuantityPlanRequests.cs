namespace NihomeBackend.Models.DTOs.Requests;

public sealed class SaveQuantityPlanRequest : ConcurrencyRequest
{
    public int? ContractId { get; set; }
    public List<QuantityPlanEntry> Entries { get; set; } = [];
}

public sealed record QuantityPlanEntry(string ItemCode, string Unit, string Month, decimal? Quantity);

public sealed class SubmitQuantityPlanRequest : ConcurrencyRequest
{
    public string? Reason { get; set; }
    public string? PreviewToken { get; set; }
}

public sealed class QuantityPlanDecisionRequest : ConcurrencyRequest
{
    public bool Approve { get; set; }
    public string? Note { get; set; }
}
