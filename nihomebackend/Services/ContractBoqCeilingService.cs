using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>One BOQ item as a purchase contract or an RFQ award would use it (unit price in VND).</summary>
public sealed record BoqCeilingEntry(int ProjectBoqLineId, decimal Quantity, decimal NegotiatedUnitPrice);

/// <summary>One BOQ item compared with its ceiling. Prices are in VND; a null budget price means the BOQ has none.</summary>
public sealed record BoqCeilingLine(
    string ItemCode, string Description, string Unit, decimal Quantity, decimal CommittedElsewhere,
    decimal BoqQuantity, decimal NegotiatedUnitPrice, decimal? BudgetUnitPrice, bool RemovedFromBoq = false);

public sealed record BoqCeilingViolation(
    string ItemCode, string Description, string Unit, decimal Quantity, decimal CommittedElsewhere,
    decimal BoqQuantity, decimal NegotiatedUnitPrice, decimal? BudgetUnitPrice,
    bool PriceExceeded, bool QuantityExceeded, bool RemovedFromBoq,
    IReadOnlyList<string> OtherContractNumbers, int OtherContractCount);

public sealed record ContractBoqCeilingResponse(
    bool Applies, string Mode, bool Recorded, IReadOnlyList<BoqCeilingViolation> Violations);

/// <summary>The mode and the lines over the ceiling, as found when a contract is sent for review.</summary>
public sealed record BoqCeilingCheck(BoqCeilingMode Mode, IReadOnlyList<BoqCeilingViolation> Violations)
{
    public bool Blocks => Mode == BoqCeilingMode.Block && Violations.Count > 0;
}

/// <summary>The comparison with the BOQ: pure, so the display, the submit block and the award block cannot disagree.</summary>
public static class BoqCeilingRules
{
    public static bool PriceExceeded(BoqCeilingLine line) =>
        line.BudgetUnitPrice is decimal budget && line.NegotiatedUnitPrice > budget;

    public static bool QuantityExceeded(BoqCeilingLine line) =>
        line.Quantity + line.CommittedElsewhere > line.BoqQuantity;

    public static BoqCeilingViolation? Check(BoqCeilingLine line, IReadOnlyList<string> otherContracts, int otherCount)
    {
        var price = PriceExceeded(line);
        var quantity = QuantityExceeded(line);
        return price || quantity
            ? new BoqCeilingViolation(line.ItemCode, line.Description, line.Unit, line.Quantity, line.CommittedElsewhere,
                line.BoqQuantity, line.NegotiatedUnitPrice, line.BudgetUnitPrice, price, quantity, line.RemovedFromBoq, otherContracts, otherCount)
            : null;
    }
}

public interface IContractBoqCeilingService
{
    Task<BoqCeilingMode> GetModeAsync(CancellationToken ct);

    /// <summary>Compares entries with the BOQ of the project. A contract being edited is left out of "committed elsewhere".</summary>
    Task<IReadOnlyList<BoqCeilingViolation>> EvaluateAsync(
        int projectId, IReadOnlyList<BoqCeilingEntry> entries, int? excludeContractId, CancellationToken ct);

    /// <summary>The check for a contract about to be sent for review, or null when the ceiling does not apply to it.</summary>
    Task<BoqCeilingCheck?> CheckForSubmitAsync(Contract contract, CancellationToken ct);

    /// <summary>What the contract page shows: live for a draft, the recorded check once it went to review.</summary>
    Task<ContractBoqCeilingResponse?> GetForContractAsync(int contractId, bool canSeeOtherContracts, CancellationToken ct);
}

public sealed class ContractBoqCeilingService(AppDbContext db) : IContractBoqCeilingService
{
    public const string ExceededCode = "CONTRACT_BOQ_CEILING_EXCEEDED";

    private static readonly ContractType[] PurchaseTypes = [ContractType.Supply, ContractType.Subcontract];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<BoqCeilingMode> GetModeAsync(CancellationToken ct) =>
        SiteSettingsService.GetContractBoqCeilingModeAsync(db, ct);

    public static bool AppliesTo(Contract contract) =>
        contract.Direction == ContractDirection.Downstream && contract.OperationalProjectId is not null &&
        PurchaseTypes.Contains(contract.Type);

    public async Task<IReadOnlyList<BoqCeilingViolation>> EvaluateAsync(
        int projectId, IReadOnlyList<BoqCeilingEntry> entries, int? excludeContractId, CancellationToken ct)
    {
        if (entries.Count == 0) return [];

        var targets = await ResolveCurrentLinesAsync(projectId, entries.Select(e => e.ProjectBoqLineId).Distinct().ToList(), ct);
        if (targets.Count == 0) return [];
        var targetIds = targets.Values.Select(t => t.Id).Distinct().ToList();
        var lineage = await BoqLineage.SameItemLinesAsync(db, targetIds, ct);
        var lineageIds = lineage.Keys.ToList();
        var others = await db.ContractLines.AsNoTracking()
            .Where(line => line.Contract.OperationalProjectId == projectId &&
                line.Contract.Direction == ContractDirection.Downstream &&
                PurchaseTypes.Contains(line.Contract.Type) && line.Contract.Status != ContractStatus.Cancelled &&
                (excludeContractId == null || line.ContractId != excludeContractId) &&
                lineageIds.Contains(line.ProjectBoqLineId))
            .Select(line => new { line.ProjectBoqLineId, line.Quantity, line.Contract.ContractNumber })
            .ToListAsync(ct);
        var committed = BoqLineage.Fold(others.Select(o => (o.ProjectBoqLineId, o.Quantity)), lineage);
        var numbers = others.GroupBy(o => lineage[o.ProjectBoqLineId])
            .ToDictionary(g => g.Key, g => g.Select(o => o.ContractNumber).Distinct().Order().ToList());
        var usdVndRate = await db.SiteSettings.AsNoTracking().Select(s => s.UsdVndRate).FirstOrDefaultAsync(ct);

        var violations = new List<BoqCeilingViolation>();
        foreach (var group in entries.GroupBy(e => targets[e.ProjectBoqLineId].Id))
        {
            var target = targets[group.First().ProjectBoqLineId];
            if (!target.Removed && !BoqLimitRules.IsSelectable(target.ApprovedQuantity)) continue; // a discount or a VO reduction is not something to buy
            var budget = target.PriceMissing
                ? (decimal?)null
                : MoneyDisplay.Convert(target.BudgetUnitPrice, target.Currency, "VND", usdVndRate);
            var line = new BoqCeilingLine(target.ItemCode, target.Description, target.Unit, group.Sum(e => e.Quantity),
                committed.GetValueOrDefault(target.Id), target.Removed ? 0 : target.ApprovedQuantity, group.Max(e => e.NegotiatedUnitPrice), budget,
                target.Removed);
            var contracts = numbers.GetValueOrDefault(target.Id) ?? [];
            if (BoqCeilingRules.Check(line, contracts, contracts.Count) is { } violation) violations.Add(violation);
        }
        return violations;
    }

    public async Task<BoqCeilingCheck?> CheckForSubmitAsync(Contract contract, CancellationToken ct)
    {
        if (!AppliesTo(contract)) return null;
        var entries = await ContractEntriesAsync(contract.Id, ct);
        if (entries.Count == 0 || await CeilingRevisionIdAsync(contract.OperationalProjectId!.Value, ct) is null) return null;
        var violations = await EvaluateAsync(contract.OperationalProjectId!.Value, entries, contract.Id, ct);
        return new BoqCeilingCheck(await GetModeAsync(ct), violations);
    }

    public async Task<ContractBoqCeilingResponse?> GetForContractAsync(
        int contractId, bool canSeeOtherContracts, CancellationToken ct)
    {
        var contract = await db.Contracts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contractId, ct);
        if (contract is null) return null;
        if (!AppliesTo(contract)) return Hidden;

        BoqCeilingCheck? check;
        var recorded = false;
        if (contract.Status == ContractStatus.Draft)
        {
            check = await CheckForSubmitAsync(contract, ct);
        }
        else
        {
            check = Read(contract);
            recorded = true;
        }
        if (check is null) return Hidden;
        var violations = canSeeOtherContracts
            ? check.Violations
            : check.Violations.Select(v => v with { OtherContractNumbers = [] }).ToList();
        return new ContractBoqCeilingResponse(true, check.Mode.ToString(), recorded, violations);
    }

    /// <summary>Stores what the ceiling found on the contract, so the approvers see what was true when it was sent.</summary>
    public static void Record(Contract contract, BoqCeilingCheck? check)
    {
        contract.BoqCeilingMode = check?.Mode;
        contract.BoqCeilingSnapshotJson = check is null ? null : JsonSerializer.Serialize(check.Violations, Json);
    }

    public static void ClearRecord(Contract contract) => Record(contract, null);

    /// <summary>The audit entry that keeps what approvers saw, written before a return to Draft wipes the record.</summary>
    /// <summary>"mã hạng mục: a, b, c, ..." for the first three lines over the ceiling, shared by the submit and award messages.</summary>
    public static string ItemCodesPreview(IReadOnlyList<BoqCeilingViolation> violations) =>
        string.Join(", ", violations.Take(3).Select(v => v.ItemCode)) + (violations.Count > 3 ? ", ..." : "");

    public static AuditEvent? DroppedRecordEvent(Contract contract) =>
        Read(contract) is { } check
            ? new AuditEvent
            {
                Action = "contract.boq-ceiling-record-dropped",
                ResourceType = EntityTypes.Contract,
                ResourceId = contract.Id.ToString(),
                Message = $"Contract {contract.ContractNumber} went back to Draft; its BOQ ceiling record ({check.Violations.Count} lines over) was dropped.",
                OldValue = new { Mode = check.Mode.ToString(), check.Violations },
            }
            : null;

    private static ContractBoqCeilingResponse Hidden { get; } = new(false, nameof(BoqCeilingMode.Warn), false, []);

    private static BoqCeilingCheck? Read(Contract contract) =>
        contract.BoqCeilingMode is { } mode
            ? new BoqCeilingCheck(mode, contract.BoqCeilingSnapshotJson is { } json
                ? JsonSerializer.Deserialize<List<BoqCeilingViolation>>(json, Json) ?? []
                : [])
            : null;

    private async Task<List<BoqCeilingEntry>> ContractEntriesAsync(int contractId, CancellationToken ct) =>
        await db.ContractLines.AsNoTracking().Where(line => line.ContractId == contractId)
            .Select(line => new BoqCeilingEntry(line.ProjectBoqLineId, line.Quantity, line.NegotiatedUnitPrice))
            .ToListAsync(ct);

    private sealed record TargetLine(
        int Id, int ProjectBoqRevisionId, string ItemCode, string Description, string Unit, decimal ApprovedQuantity, decimal BudgetUnitPrice,
        bool PriceMissing, string Currency, bool Removed = false);

    /// <summary>The approved BOQ in force, or null when there is none or it holds no lines (a file-only upload has nothing to compare).</summary>
    private async Task<int?> CeilingRevisionIdAsync(int projectId, CancellationToken ct)
    {
        var revisionId = await BoqLineage.CurrentApprovedRevisionIdAsync(db, projectId, ct);
        return revisionId is not null && await db.ProjectBoqLines.AsNoTracking().AnyAsync(l => l.ProjectBoqRevisionId == revisionId, ct)
            ? revisionId
            : null;
    }

    /// <summary>
    /// A referenced line is judged against the same item in the BOQ revision in force now, so a VO that
    /// raised a quantity or a price counts. An item the current revision dropped has no quantity left to buy.
    /// A project without an approved BOQ has no ceiling.
    /// </summary>
    private async Task<Dictionary<int, TargetLine>> ResolveCurrentLinesAsync(
        int projectId, IReadOnlyCollection<int> lineIds, CancellationToken ct)
    {
        var referenced = await db.ProjectBoqLines.AsNoTracking().Where(line => lineIds.Contains(line.Id))
            .Select(line => new { line.Id, line.ItemCode }).ToListAsync(ct);
        var currentRevisionId = await CeilingRevisionIdAsync(projectId, ct);
        if (currentRevisionId is null) return [];
        var codes = referenced.Select(line => line.ItemCode).Distinct().ToList();
        var candidates = await db.ProjectBoqLines.AsNoTracking()
            .Where(line => lineIds.Contains(line.Id) ||
                (line.ProjectBoqRevisionId == currentRevisionId && codes.Contains(line.ItemCode)))
            .Select(line => new TargetLine(line.Id, line.ProjectBoqRevisionId, line.ItemCode, line.Description, line.Unit, line.ApprovedQuantity,
                line.BudgetUnitPrice, line.PriceMissing, line.ProjectBoqRevision.Currency, false))
            .ToListAsync(ct);
        var byId = candidates.ToDictionary(line => line.Id);
        var currentByCode = candidates.Where(line => line.ProjectBoqRevisionId == currentRevisionId)
            .ToDictionary(line => line.ItemCode);
        return referenced.ToDictionary(line => line.Id,
            line => currentByCode.TryGetValue(line.ItemCode, out var current) ? current : byId[line.Id] with { Removed = true });
    }
}
