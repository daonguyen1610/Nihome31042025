using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class VariationOrderUpsertRequest : IConcurrencyRequest
{
    [Range(1, int.MaxValue)] public int ContractId { get; set; }
    [Required, MaxLength(300)] public string Title { get; set; } = string.Empty;
    [Required, MaxLength(4000)] public string Reason { get; set; } = string.Empty;
    /// <summary>The client pays the change: approval sends a contract appendix for approval.</summary>
    public bool ChangesContractPrice { get; set; } = true;
    [Required, MinLength(1), MaxLength(500)] public List<VariationOrderLineRequest> Lines { get; set; } = [];
    public string? RowVersion { get; set; }
}

/// <summary>An existing BOQ line (<see cref="ProjectBoqLineId"/>) or a new item (code, description, unit).</summary>
public sealed class VariationOrderLineRequest
{
    [Range(1, int.MaxValue)] public int? ProjectBoqLineId { get; set; }
    [MaxLength(80)] public string? ItemCode { get; set; }
    [MaxLength(500)] public string? Description { get; set; }
    [MaxLength(50)] public string? Unit { get; set; }
    [Range(typeof(decimal), "-999999999999.999999", "999999999999.999999")] public decimal QuantityDelta { get; set; }
    /// <summary>VND before VAT; an existing line takes its BOQ price, or the client's price when the VO changes it.</summary>
    [Range(typeof(decimal), "0", "99999999999999")] public decimal? UnitPrice { get; set; }
}

public sealed class VariationOrderDecisionRequest : IConcurrencyRequest
{
    public bool Approved { get; set; }
    [MaxLength(1000)] public string? Reason { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class VariationOrderClientConfirmationRequest : IConcurrencyRequest
{
    public IFormFile? File { get; set; }
    /// <summary>The day the client confirmed; not after today in company time.</summary>
    public DateOnly? ConfirmedOn { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class VariationOrderConfirmationWithdrawRequest : IConcurrencyRequest
{
    [MaxLength(1000)] public string? Reason { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class VariationOrderLimitRequest
{
    /// <summary>Limit B in VND before VAT; null clears it so every VO goes to BGĐ.</summary>
    [Range(typeof(decimal), "0", "9999999999999999")] public decimal? Limit { get; set; }
}
