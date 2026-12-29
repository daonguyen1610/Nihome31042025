using System.Text.Json;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Models;

public sealed class ConstructionPreparationChange : IConcurrencyTracked
{
    public const string Pending = "PendingApproval";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Withdrawn = "Withdrawn";

    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public int BasePreparationId { get; set; }
    public ConstructionPreparation BasePreparation { get; set; } = null!;
    public string Status { get; set; } = Pending;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public string Reason { get; set; } = "";
    public string RequestJson { get; set; } = "";
    public int? VariationOrderId { get; set; }
    public int ApproverUserId { get; set; }
    public int SubmittedByUserId { get; set; }
    public int? DecidedByUserId { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public UpsertConstructionPreparationRequest Proposal() =>
        JsonSerializer.Deserialize<UpsertConstructionPreparationRequest>(RequestJson)!;
}
