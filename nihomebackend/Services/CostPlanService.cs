using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface ICostPlanService
{
    /// <summary>The cost plan of one project; the caller has checked the user may view it.</summary>
    Task<CostPlanReport?> GetAsync(int projectId, int userId, CancellationToken ct);

    Task<CostPlanExport?> ExportAsync(int projectId, int userId, string language, CancellationToken ct);
}

/// <summary>
/// The cost plan purchasing and construction management read (#951, 006-procurement-boq FR-066): the contract BOQ
/// with approved variations, against what has been bought. Same figures as the finance cost report.
/// </summary>
public sealed class CostPlanService(AppDbContext db, IPermissionService permissions, IProjectProfitService costs)
    : ICostPlanService
{
    private const string SpendPermission = "proc.contract-lines.view";
    private const string ContractPermission = "crm.contracts.view";

    public async Task<CostPlanReport?> GetAsync(int projectId, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Id, x.Code, x.Name }).SingleOrDefaultAsync(ct);
        if (project == null) return null;

        var report = await costs.CostAsync(project.Id, project.Code, project.Name, true, ct);
        var showSpend = await permissions.HasAsync(userId, SpendPermission, ct);
        var showContracts = await permissions.HasAsync(userId, ContractPermission, ct);
        var places = await PlacesAsync(projectId, ct);

        var lines = report.Lines.Select(line =>
        {
            var place = places.GetValueOrDefault(BoqComparisonMath.Key(line.ItemCode, line.Unit));
            var percent = line.InBoq && line.CurrentQuantity > 0
                ? Math.Round(line.BoughtQuantity / line.CurrentQuantity * 100, 1, MidpointRounding.AwayFromZero)
                : (decimal?)null;
            var projected = showSpend ? line.Projected : (decimal?)null;
            // A BOQ file can list an item with no quantity; only an item no file lists was added by VOs.
            var kind = !line.InBoq ? CostPlanLineKinds.Outside
                : line.OriginalQuantity == 0 && !place.Uploaded ? CostPlanLineKinds.Variation
                : CostPlanLineKinds.Boq;
            // A partly priced item has too small an amount to divide or to compare with.
            var amount = line.PartialBudget ? null : line.CurrentBudget;
            // A discount line has a negative amount; buying nothing against it is not going over.
            var limit = amount < 0 ? 0 : amount;
            var supplied = line.Sources.Any(x => x.Signed && x.Type == ContractType.Supply);
            var missingPrice = line.PartialBudget || line.InBoq && line.CurrentBudget == null;
            // Contract and QS amounts are each rounded to the đồng, so allow one đồng per contract.
            var overMoney = line.InBoq && projected > limit + Math.Max(line.Sources.Count, 1);
            // Anything bought beyond the plan, including with no plan at all. Money is null without the right.
            // Without a BOQ there is no plan to go over.
            var overPlan = report.HasApprovedBoq &&
                (line.BoughtQuantity > Math.Max(line.CurrentQuantity, 0) || overMoney);
            return new CostPlanLine(line.ItemCode, line.Description, line.Unit, place.Sheet, place.Group, kind,
                line.OriginalQuantity, line.CurrentQuantity, line.UnconfirmedQuantity,
                line.CurrentQuantity == 0 || amount == null
                    ? null
                    : Math.Round(amount.Value / line.CurrentQuantity, 0, MidpointRounding.AwayFromZero),
                line.CurrentBudget, line.BoughtQuantity, line.PendingQuantity, percent, projected, overPlan,
                supplied && line.Sources.Any(x => x.Signed && x.Type == ContractType.Subcontract),
                missingPrice,
                showContracts
                    ? line.Sources.Select(x => new CostPlanContract(x.ContractId, x.ContractNumber, x.Counterparty,
                        x.Signed, x.Ordered, x.Delivered)
                    { Cancelled = x.Cancelled }).ToList()
                    : null)
            {
                Basis = showSpend && line.Basis != CostBasis.Contract ? line.Basis.ToString() : null,
            };
        })
            .OrderBy(x => x.Kind == CostPlanLineKinds.Outside).ThenBy(x => x.Kind == CostPlanLineKinds.Variation)
            .ThenBy(x => places.GetValueOrDefault(BoqComparisonMath.Key(x.ItemCode, x.Unit)).Order)
            .ThenBy(x => x.ItemCode, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new CostPlanReport(await StateAsync(projectId, report.HasApprovedBoq, ct), project.Code, project.Name,
            report.Totals.OriginalBudget, report.Totals.CurrentBudget,
            report.Lines.Any(x => x.UncountedVo is not null) ? report.Lines.Sum(x => x.UncountedVo ?? 0) : null,
            showSpend ? report.Totals.Projected : null,
            report.UsdVndRate,
            report.HasApprovedBoq && await RequestsUseOtherQuantitiesAsync(projectId, report.Lines, ct), lines,
            report.Unallocated.Select(x => new CostPlanUnallocated(showContracts ? x.ContractId : null,
                showContracts ? x.ContractNumber : null, showContracts ? x.Counterparty : null, x.HasLines,
                showSpend ? x.AmountVnd : null)).ToList());
    }

    public async Task<CostPlanExport?> ExportAsync(int projectId, int userId, string language, CancellationToken ct)
    {
        if (await GetAsync(projectId, userId, ct) is not { } plan) return null;
        var texts = await db.Translations.AsNoTracking()
            .Where(x => (x.Key.StartsWith("costPlan.") || x.Key.StartsWith(BasisKeys)) && x.LanguageCode == language)
            .ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        string Text(string key) => texts.GetValueOrDefault(key, key);

        var vatAmounts = plan.Unallocated.Any(x => x.Amount != null);
        var columns = ExportColumns(Text)
            .Where(x => x.Key != ProjectedColumn || plan.ProjectedAmount != null)
            .Where(x => x.Key != VatAmountColumn || vatAmounts).ToList();
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Cost plan");
        for (var i = 0; i < columns.Count; i++)
            sheet.Cell(1, i + 1).Value = Text($"costPlan.column.{columns[i].Key}");
        var row = 1;
        foreach (var line in plan.Lines)
        {
            row++;
            for (var i = 0; i < columns.Count; i++) sheet.Cell(row, i + 1).Value = columns[i].Value(line);
        }
        foreach (var contract in plan.Unallocated)
        {
            row++;
            sheet.Cell(row, 1).Value = contract.ContractNumber;
            sheet.Cell(row, 2).Value = string.Join(" · ", new[] { Text("costPlan.unallocated"), contract.Counterparty }
                .Where(x => x != null));
            if (contract.Amount is { } amount)
                sheet.Cell(row, columns.FindIndex(x => x.Key == VatAmountColumn) + 1).Value = amount;
        }
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        sheet.Columns(5, columns.Count).Style.NumberFormat.Format = "#,##0.##";
        sheet.Columns().AdjustToContents(1, row, 8, 60);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(1, 1);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new CostPlanExport(stream.ToArray(), $"cost-plan-{plan.ProjectCode}.xlsx");
    }

    private const string ProjectedColumn = "projected";
    private const string BasisKeys = "projectProfit.costBasis.";

    /// <summary>Unallocated money includes VAT, so it must not share a column with amounts before VAT.</summary>
    private const string VatAmountColumn = "vatAmount";

    private static IEnumerable<(string Key, Func<CostPlanLine, XLCellValue> Value)> ExportColumns(
        Func<string, string> text) =>
    [
        ("code", x => x.ItemCode),
        ("description", x => x.Description),
        ("group", x => x.Kind == CostPlanLineKinds.Boq
            ? string.Join(" / ", new[] { x.SheetName, x.GroupName }.Where(name => !string.IsNullOrWhiteSpace(name)))
            : text($"costPlan.group.{x.Kind.ToLowerInvariant()}")),
        ("unit", x => x.Unit),
        ("unitPrice", x => x.UnitPrice),
        ("original", x => x.OriginalQuantity),
        ("current", x => x.CurrentQuantity),
        ("unconfirmed", x => x.UnconfirmedQuantity),
        ("amount", x => x.CurrentAmount),
        ("bought", x => x.BoughtQuantity),
        ("pending", x => x.PendingQuantity),
        ("percent", x => x.Percent),
        (ProjectedColumn, x => x.ProjectedAmount),
        (VatAmountColumn, _ => Blank.Value),
        ("warning", x => string.Join("; ", new[]
        {
            x.OverPlan ? "costPlan.warning.over" : null,
            x.PartialPrice ? "costPlan.warning.missingPrice" : null,
            x.MixedSources ? "costPlan.warning.mixed" : null,
            x.Basis == null ? null : BasisKeys + x.Basis,
        }.OfType<string>().Select(text))),
    ];

    private async Task<string> StateAsync(int projectId, bool hasBoq, CancellationToken ct)
    {
        if (hasBoq) return "Ready";
        var signed = await db.Contracts.AsNoTracking().AnyAsync(x => x.OperationalProjectId == projectId &&
            x.Direction == ContractDirection.Upstream && ContractStatuses.Signed.Contains(x.Status), ct);
        if (!signed) return "NoContract";
        var keptFile = await db.ProjectBoqRevisions.AsNoTracking().AnyAsync(x => x.OperationalProjectId == projectId &&
            x.Status == ProjectBoqRevisionStatus.Approved && x.TemplateCode == ProjectBoqRevision.KeptFileTemplateCode, ct);
        return keptFile ? "OtherTemplate" : "NoApprovedBoq";
    }

    /// <summary>Sheet, group and file order of each item, from its newest approved BOQ line, and whether any
    /// uploaded BOQ lists it.</summary>
    private async Task<Dictionary<(string, string), (string? Sheet, string? Group, int Order, bool Uploaded)>>
        PlacesAsync(int projectId, CancellationToken ct) =>
        (await db.ProjectBoqLines.AsNoTracking()
            .Where(x => x.ProjectBoqRevision.OperationalProjectId == projectId &&
                x.ProjectBoqRevision.Status == ProjectBoqRevisionStatus.Approved)
            .OrderByDescending(x => x.ProjectBoqRevision.ApprovedAt)
            .ThenByDescending(x => x.ProjectBoqRevision.RevisionNumber).ThenBy(x => x.SortOrder)
            .Select(x => new
            {
                x.ItemCode,
                x.Unit,
                x.SheetName,
                x.GroupName,
                x.SortOrder,
                Uploaded = !db.VariationOrders.Any(order => order.ResultBoqRevisionId == x.ProjectBoqRevisionId),
            })
            .ToListAsync(ct))
        .GroupBy(x => BoqComparisonMath.Key(x.ItemCode, x.Unit))
        .ToDictionary(x => x.Key, x => (x.First().SheetName, x.First().GroupName, x.First().SortOrder,
            x.Any(line => line.Uploaded)));

    /// <summary>
    /// True when material requests are limited by a BOQ whose quantities differ from the plan, which happens after
    /// a re-upload once the plan is frozen (006-procurement-boq FR-066).
    /// </summary>
    private async Task<bool> RequestsUseOtherQuantitiesAsync(int projectId, IReadOnlyList<ProjectCostLine> lines,
        CancellationToken ct)
    {
        // With one BOQ per owner contract, requests are limited by only one of them, and a VO would not help.
        if (await BoqLineage.ContractBoqOwners(db, projectId).CountAsync(ct) > 1) return false;
        var current = await BoqLineage.CurrentApprovedRevisionIdAsync(db, projectId, ct);
        var allowed = (await db.ProjectBoqLines.AsNoTracking().Where(x => x.ProjectBoqRevisionId == current)
                .Select(x => new { x.ItemCode, x.Unit, x.ApprovedQuantity }).ToListAsync(ct))
            .GroupBy(x => BoqComparisonMath.Key(x.ItemCode, x.Unit))
            .ToDictionary(x => x.Key, x => x.Sum(line => line.ApprovedQuantity));
        var planned = lines.Where(x => x.InBoq)
            .ToDictionary(x => BoqComparisonMath.Key(x.ItemCode, x.Unit), x => x.CurrentQuantity);
        return allowed.Keys.Union(planned.Keys)
            .Any(key => allowed.GetValueOrDefault(key) != planned.GetValueOrDefault(key));
    }
}
