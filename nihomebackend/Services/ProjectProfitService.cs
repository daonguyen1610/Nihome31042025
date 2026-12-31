using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IProjectProfitService
{
    Task<List<ProfitProject>> ListAsync(int year, int userId, CancellationToken ct);
    Task<ProfitReport?> GetAsync(int projectId, int year, int userId, CancellationToken ct);

    /// <summary>Budget, commitments and actual cost per BOQ item, to date (007-finance FR-059).</summary>
    Task<ProjectCostReport?> GetCostAsync(int projectId, int userId, CancellationToken ct);

    /// <summary>The cost figures of the items on one contract, or why there are none (FR-072).</summary>
    Task<BudgetPositionResponse?> BudgetPositionAsync(int contractId, int userId, CancellationToken ct);

    /// <summary>
    /// The same figures without a permission check, for a caller that has its own. Pending also counts contracts
    /// that are not signed yet (006-procurement-boq FR-066).
    /// </summary>
    Task<ProjectCostReport> CostAsync(int projectId, string code, string name, bool pending, CancellationToken ct);
}

/// <summary>
/// Project profit and cost against the BOQ (#753, 007-finance FR-055 to FR-060). Revenue is the owner QS, cost is
/// the subcontractor QS plus the materials issued to site; money received or paid is never revenue or cost.
/// </summary>
public sealed class ProjectProfitService(AppDbContext db, IPermissionService permissions, IBoqComparisonService boq)
    : IProjectProfitService
{
    private const string ViewAllPermission = "finance.profit.view.all";
    private const string Vnd = "VND";

    private sealed record ContractInfo(int Id, int? ProjectId, string Number, ContractDirection Direction,
        ContractStatus Status, string Currency, decimal Value, string Counterparty, DateTime? SignedDate,
        ContractType Type)
    {
        public bool IsSigned => ContractStatuses.Signed.Contains(Status);
        public bool IsOpen => IsSigned && !ContractStatuses.Closed.Contains(Status);
    }

    private sealed record Batch(int Id, int ProjectId, int ContractId, string Code, ConstructionQsDirection Direction,
        DateTime PeriodTo, decimal CertifiedAmount);

    private sealed record PricedLine(int ContractId, string ItemCode, string Description, string Unit, decimal Quantity,
        decimal UnitPrice);

    /// <summary>One cost of one item, before it is grouped by document or by BOQ item.</summary>
    private sealed record Cost(int ProjectId, ProfitDocumentKind Kind, CostBasis Basis, DateOnly Date, int? ContractId,
        int SourceId, string SourceCode, string ItemCode, string Description, string Unit, decimal AmountVnd);

    /// <summary>A quantity a purchase QS measured on one BOQ item.</summary>
    private sealed record Measure(int ProjectId, int ContractId, string ItemCode, string Unit, decimal Quantity);

    /// <param name="Stock">Value still in the store; meaningful only when one project is loaded.</param>
    private sealed record Ledger(IReadOnlyDictionary<int, ContractInfo> Contracts, IReadOnlyList<Batch> Batches,
        IReadOnlyList<PricedLine> ContractLines, IReadOnlyList<(int ProjectId, StockMove Move)> Receipts,
        IReadOnlyList<(StockMove LastReceipt, decimal Value)> Stock, IReadOnlyList<Cost> Costs,
        IReadOnlyList<Measure> Measures, decimal UsdVndRate)
    {
        public decimal ToVnd(decimal amount, int contractId) =>
            MoneyDisplay.Convert(amount, Contracts.GetValueOrDefault(contractId)?.Currency, Vnd, UsdVndRate);
    }

    public async Task<List<ProfitProject>> ListAsync(int year, int userId, CancellationToken ct) =>
        (await ReportsAsync(null, year, userId, ct)).Select(x => x.Project).ToList();

    public async Task<ProfitReport?> GetAsync(int projectId, int year, int userId, CancellationToken ct) =>
        (await ReportsAsync(projectId, year, userId, ct)).SingleOrDefault();

    private Task<IQueryable<OperationalProject>> VisibleAsync(int userId, CancellationToken ct) =>
        CashRules.VisibleProjectsAsync(db, permissions, userId, ViewAllPermission, ct);

    private async Task<List<ProfitReport>> ReportsAsync(int? projectId, int year, int userId, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        CashRules.EnsureYear(year, today.Year);
        var visible = await VisibleAsync(userId, ct);
        if (projectId.HasValue) visible = visible.Where(x => x.Id == projectId);
        var projects = await visible.OrderBy(x => x.Code).Select(x => new { x.Id, x.Code, x.Name }).ToListAsync(ct);
        if (projects.Count == 0) return [];
        var ids = projects.Select(x => x.Id).ToList();
        var ledger = await LoadAsync(ids, null, ct);
        var documents = Documents(ledger).ToLookup(x => x.ProjectId, x => x.Document);
        var gaps = (await GapsAsync(ids, ledger, year, ct)).ToLookup(x => x.ProjectId, x => x.Gap);

        return projects.Select(project =>
        {
            var toDate = documents[project.Id].Where(x => x.Date.Year <= year)
                .OrderBy(x => x.Date).ThenBy(x => x.Kind).ThenBy(x => x.SourceId).ToList();
            var annual = toDate.Where(x => x.Date.Year == year).ToList();
            // A QS period may end later in the current month or year than today.
            var lastMonth = year < today.Year ? 12
                : Math.Max(today.Month, annual.Count == 0 ? 0 : annual.Max(x => x.Date.Month));
            var months = Enumerable.Range(1, lastMonth).Select(month => new ProfitMonth(month,
                ProjectCostMath.Totals(annual.Where(x => x.Date.Month == month).ToList()))).ToList();
            var projectGaps = gaps[project.Id].ToList();
            var summary = new ProfitProject(project.Id, project.Code, project.Name, ProjectCostMath.Totals(annual),
                ProjectCostMath.Totals(toDate), projectGaps.Count, ledger.UsdVndRate);
            return new ProfitReport(summary, year, months, annual, projectGaps);
        }).ToList();
    }

    public async Task<ProjectCostReport?> GetCostAsync(int projectId, int userId, CancellationToken ct)
    {
        var project = await (await VisibleAsync(userId, ct)).Where(x => x.Id == projectId)
            .Select(x => new { x.Id, x.Code, x.Name }).SingleOrDefaultAsync(ct);
        return project == null ? null : await CostAsync(project.Id, project.Code, project.Name, false, ct);
    }

    public async Task<BudgetPositionResponse?> BudgetPositionAsync(int contractId, int userId, CancellationToken ct)
    {
        var contract = await db.Contracts.AsNoTracking().Where(x => x.Id == contractId)
            .Select(x => new { x.OperationalProjectId }).SingleOrDefaultAsync(ct);
        if (contract == null) return null;
        static BudgetPositionResponse Nothing(string state, int? projectId) => new(state, projectId, []);
        if (contract.OperationalProjectId is not int projectId)
            return Nothing(BudgetPositionResponse.NotLinked, null);
        // Approving a payment batch does not open cost figures: the reach is the profit report's (FR-061).
        var report = await permissions.HasAsync(userId, "finance.profit.view", ct)
            ? await GetCostAsync(projectId, userId, ct)
            : null;
        if (report == null) return Nothing(BudgetPositionResponse.NoPermission, null);
        var items = (await db.ContractLines.AsNoTracking().Where(x => x.ContractId == contractId)
                .Select(x => new { x.ProjectBoqLine.ItemCode, x.ProjectBoqLine.Unit }).ToListAsync(ct))
            .Select(x => BoqComparisonMath.Key(x.ItemCode, x.Unit)).ToHashSet();
        if (items.Count == 0) return Nothing(BudgetPositionResponse.NotLinked, projectId);
        if (report.Totals.CurrentBudget == null) return Nothing(BudgetPositionResponse.NoBudget, projectId);
        var rows = report.Lines.Where(x => items.Contains(BoqComparisonMath.Key(x.ItemCode, x.Unit)))
            .OrderBy(x => x.ItemCode)
            .Select(x => new BudgetPositionRow(x.ItemCode, x.Description, x.Unit, x.CurrentBudget, x.Projected,
                x.Remaining, x.Projected > 0 && x.Remaining < 0))
            .ToList();
        return new BudgetPositionResponse(BudgetPositionResponse.Ok, projectId, rows);
    }

    public async Task<ProjectCostReport> CostAsync(int projectId, string code, string name, bool pending,
        CancellationToken ct)
    {
        var ledger = await LoadAsync([projectId], await DisplaySettings.TodayAsync(db, ct), ct);
        var budget = (await boq.BudgetRowsAsync(projectId, ct)).ToLookup(x => BoqComparisonMath.Key(x.ItemCode, x.Unit));

        var signed = ledger.Contracts.Values
            .Where(x => x.ProjectId == projectId && x.Direction == ContractDirection.Downstream && x.IsSigned)
            .ToDictionary(x => x.Id);
        var ordered = ledger.ContractLines.Where(x => signed.ContainsKey(x.ContractId)).ToList();
        var received = ledger.Receipts.Select(x => x.Move).ToLookup(x => BoqComparisonMath.Key(x.ItemCode, x.Unit));
        var stock = ledger.Stock.ToLookup(x => BoqComparisonMath.Key(x.LastReceipt.ItemCode, x.LastReceipt.Unit),
            x => x.Value);
        var costs = ledger.Costs.ToLookup(x => BoqComparisonMath.Key(x.ItemCode, x.Unit));
        var committed = ordered.ToLookup(x => BoqComparisonMath.Key(x.ItemCode, x.Unit));
        var drafts = ledger.Contracts.Values
            .Where(x => pending && x.ProjectId == projectId && x.Direction == ContractDirection.Downstream &&
                ContractStatuses.Pending.Contains(x.Status))
            .ToDictionary(x => x.Id);
        var drafted = ledger.ContractLines.Where(x => drafts.ContainsKey(x.ContractId))
            .ToLookup(x => BoqComparisonMath.Key(x.ItemCode, x.Unit));
        // A contract measured by QS is counted there, so its deliveries are not counted again.
        var measuredContracts = ledger.Batches.Where(x => x.Direction == ConstructionQsDirection.Downstream)
            .Select(x => x.ContractId).ToHashSet();
        var measures = ledger.Measures.ToLookup(x => BoqComparisonMath.Key(x.ItemCode, x.Unit));
        // Read from every contract line, so a cancelled contract still shows what it ordered.
        var written = ledger.ContractLines.ToLookup(
            x => (Item: BoqComparisonMath.Key(x.ItemCode, x.Unit), x.ContractId), x => x.Quantity);

        var lines = budget.Select(x => x.Key).Union(committed.Select(x => x.Key)).Union(costs.Select(x => x.Key))
            .Union(received.Select(x => x.Key)).Union(drafted.Select(x => x.Key)).Select(key =>
            {
                var rows = budget[key].ToList();
                var orders = committed[key].ToLookup(x => x.ContractId, x => ledger.ToVnd(x.Quantity * x.UnitPrice, x.ContractId));
                var itemCosts = costs[key].ToList();
                var receipts = received[key].ToList();
                // Money already owed per contract: certified work and goods received.
                var delivered = itemCosts.Where(x => x.Kind == ProfitDocumentKind.SubcontractCost)
                    .Select(x => (ContractId: x.ContractId ?? 0, x.AmountVnd))
                    .Concat(receipts.Select(x => (ContractId: x.ContractId ?? 0, AmountVnd: x.Quantity * x.PriceVnd)))
                    .ToLookup(x => x.ContractId, x => x.AmountVnd);
                var actual = itemCosts.Sum(x => x.AmountVnd);
                // An open contract still costs its full price; a closed one costs only what it delivered.
                var projected = Committed(orders, delivered, signed);
                var quantities = committed[key].ToLookup(x => x.ContractId, x => x.Quantity);
                var arrived = measures[key].Select(x => (x.ContractId, x.Quantity))
                    .Concat(receipts.Where(x => !measuredContracts.Contains(x.ContractId ?? 0))
                        .Select(x => (ContractId: x.ContractId ?? 0, x.Quantity)))
                    .ToLookup(x => x.ContractId, x => x.Quantity);
                var waiting = drafted[key].ToLookup(x => x.ContractId, x => x.Quantity);
                var sources = quantities.Select(x => x.Key).Union(arrived.Select(x => x.Key))
                    .Union(waiting.Select(x => x.Key))
                    .Where(ledger.Contracts.ContainsKey)
                    .Select(id => ledger.Contracts[id])
                    .OrderBy(x => x.Number)
                    .Select(x => new CostSource(x.Id, x.Number, x.Counterparty, x.Type, x.IsSigned,
                        written[(key, x.Id)].Sum(), arrived[x.Id].Sum())
                    { Cancelled = x.Status == ContractStatus.Cancelled })
                    .ToList();
                var named = rows.Select(x => (x.ItemCode, x.Description, x.Unit))
                    .Concat(committed[key].Select(x => (x.ItemCode, x.Description, x.Unit)))
                    .Concat(itemCosts.Select(x => (x.ItemCode, x.Description, x.Unit)))
                    .Concat(receipts.Select(x => (x.ItemCode, x.Description, x.Unit)))
                    .Concat(drafted[key].Select(x => (x.ItemCode, x.Description, x.Unit))).First();
                var priced = rows.Where(x => x.Price != null).ToList();
                // The cost plan takes every approved VO. UncountedVo is the part the owner has not confirmed.
                return new ProjectCostLine(named.ItemCode, named.Description, named.Unit, rows.Count > 0,
                    priced.Count == 0 ? null : Dong(priced.Sum(x => x.Original * x.Price!.Value)),
                    priced.Count == 0 ? null : Dong(priced.Sum(x => (x.Current + x.UncountedVo) * x.Price!.Value)),
                    priced.Count == 0 ? null : Dong(priced.Sum(x => x.UncountedVo * x.Price!.Value)),
                    Dong(orders.Sum(x => x.Sum())), actual,
                    Dong(stock[key].Sum()),
                    Math.Max(Dong(projected), actual),
                    itemCosts.Select(x => x.Basis).Concat(receipts.Select(x => x.Basis)).DefaultIfEmpty().Max(),
                    // A BOQ without a price for the item adds nothing to the budget, so the budget is too low.
                    priced.Count > 0 && rows.Any(x => x.Price == null && (x.Original != 0 || x.Current + x.UncountedVo != 0)))
                {
                    OriginalQuantity = rows.Sum(x => x.Original),
                    CurrentQuantity = rows.Sum(x => x.Current + x.UncountedVo),
                    UnconfirmedQuantity = rows.Sum(x => x.UncountedVo),
                    BoughtQuantity = Committed(quantities, arrived, signed),
                    PendingQuantity = drafted[key].Sum(x => x.Quantity),
                    Sources = sources,
                };
            }).ToList();

        var unallocated = await UnallocatedAsync(signed.Values.Where(x => x.IsOpen).ToList(), ledger,
            ordered.Select(x => x.ContractId).ToHashSet(), ct);
        var hasBudget = lines.Any(x => x.CurrentBudget != null);
        var totals = new ProjectCostTotals(
            hasBudget ? lines.Sum(x => x.OriginalBudget ?? 0) : null,
            hasBudget ? lines.Sum(x => x.CurrentBudget ?? 0) : null,
            lines.Sum(x => x.Committed), lines.Sum(x => x.Actual), lines.Sum(x => x.InStock),
            lines.Sum(x => x.Projected), unallocated.Sum(x => x.AmountVnd), lines.Count(x => x.Projected > 0 && x.Remaining < 0),
            lines.Count(x => !x.InBoq), lines.Count(x => x.InBoq && (x.CurrentBudget == null || x.PartialBudget)));
        return new ProjectCostReport(projectId, code, name, budget.Count > 0, totals, lines, unallocated,
            ledger.UsdVndRate);
    }

    /// <summary>The QS batches that count as performed work (FR-055).</summary>
    internal static readonly Expression<Func<ConstructionQsBatch, bool>> ValidBatch = x => x.ArchivedAt == null &&
        x.Status == ConstructionReviewStatus.CmApproved && x.RecordState == ConstructionQsRecordState.Active &&
        x.IsActiveLineage && x.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal;

    private static decimal Dong(decimal amount) => Math.Round(amount, 0, MidpointRounding.AwayFromZero);

    /// <summary>An open contract counts what it ordered or already delivered, whichever is more; any other
    /// contract counts only what it delivered. Used for money and for quantity.</summary>
    private static decimal Committed(ILookup<int, decimal> ordered, ILookup<int, decimal> delivered,
        IReadOnlyDictionary<int, ContractInfo> signed) =>
        ordered.Select(x => x.Key).Union(delivered.Select(x => x.Key)).Sum(id =>
            signed.GetValueOrDefault(id)?.IsOpen == true
                ? Math.Max(ordered[id].Sum(), delivered[id].Sum()) : delivered[id].Sum());

    /// <param name="until">Leaves out QS periods that end after this day; null keeps them all.</param>
    private async Task<Ledger> LoadAsync(List<int> projectIds, DateOnly? until, CancellationToken ct)
    {
        var rate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var valid = db.ConstructionQsBatches.AsNoTracking().Where(ValidBatch)
            .Where(x => projectIds.Contains(x.OperationalProjectId));
        if (until is DateOnly last)
        {
            var end = last.AddDays(1).ToDateTime(TimeOnly.MinValue);
            valid = valid.Where(x => x.PeriodTo < end);
        }
        var batches = await valid.Select(x => new Batch(x.Id, x.OperationalProjectId, x.ContractId, x.Code, x.Direction,
            x.PeriodTo, x.CertifiedAmount)).ToListAsync(ct);
        var work = await valid.Where(x => x.Direction == ConstructionQsDirection.Downstream).SelectMany(x => x.Lines)
            .Select(x => new { x.ConstructionQsBatchId, x.ItemCode, x.Description, x.Unit, x.Quantity, x.Amount })
            .ToListAsync(ct);
        var batchContractIds = batches.Select(x => x.ContractId).Distinct().ToList();
        var contracts = await db.Contracts.AsNoTracking()
            .Where(x => x.OperationalProjectId != null && projectIds.Contains(x.OperationalProjectId.Value) ||
                batchContractIds.Contains(x.Id))
            .Select(x => new ContractInfo(x.Id, x.OperationalProjectId, x.ContractNumber, x.Direction, x.Status,
                x.Currency, x.Value, x.Direction == ContractDirection.Upstream ? x.Customer.Name
                    : x.Vendor != null ? x.Vendor.CompanyName : string.Empty, x.SignedDate, x.Type))
            .ToDictionaryAsync(x => x.Id, ct);
        var contractIds = contracts.Keys.ToList();
        var contractLines = await db.ContractLines.AsNoTracking().Where(x => contractIds.Contains(x.ContractId))
            .Select(x => new PricedLine(x.ContractId, x.ProjectBoqLine.ItemCode, x.ProjectBoqLine.Description,
                x.ProjectBoqLine.Unit, x.Quantity, x.NegotiatedUnitPrice)).ToListAsync(ct);

        // A contract measured by QS is costed there, so its deliveries enter the stock free and are not counted twice.
        var measured = batches.Where(x => x.Direction == ConstructionQsDirection.Downstream)
            .Select(x => x.ContractId).ToHashSet();
        var receipts = (await db.WarehouseReceiptLines.AsNoTracking()
            .Where(x => projectIds.Contains(x.WarehouseReceipt.OperationalProjectId) &&
                x.WarehouseReceipt.Status == WarehouseLedgerStatus.Posted &&
                x.WarehouseReceipt.ReversalOfReceiptId == null && x.WarehouseReceipt.PostedAt != null)
            .Select(x => new
            {
                x.WarehouseReceipt.OperationalProjectId,
                PostedAt = x.WarehouseReceipt.PostedAt!.Value,
                x.WarehouseReceiptId,
                x.WarehouseReceipt.Code,
                x.ReceivedQuantity,
                ContractId = x.ContractLine != null ? (int?)x.ContractLine.ContractId : null,
                Price = x.ContractLine != null ? (decimal?)x.ContractLine.NegotiatedUnitPrice : null,
                Item = x.MaterialRequestLine.ProjectBoqLine,
                BoqCurrency = x.MaterialRequestLine.ProjectBoqLine.ProjectBoqRevision.Currency,
            }).ToListAsync(ct))
            .Select(x =>
            {
                var (price, basis) = x.ContractId is int id && measured.Contains(id) ? (0m, CostBasis.Contract)
                    : x.Price != null ? (MoneyDisplay.ConvertExact(x.Price.Value,
                        contracts.GetValueOrDefault(x.ContractId!.Value)?.Currency, Vnd, rate), CostBasis.Contract)
                    : BudgetPrice(x.Item, x.BoqCurrency, rate);
                return (x.OperationalProjectId, Move: new StockMove(true, x.PostedAt, x.Item.ItemCode, x.Item.Description,
                    x.Item.Unit, x.ReceivedQuantity, price, basis, x.ContractId, x.WarehouseReceiptId, x.Code));
            }).ToList();
        var issues = (await db.WarehouseIssueLines.AsNoTracking()
            .Where(x => projectIds.Contains(x.WarehouseIssue.OperationalProjectId) &&
                x.WarehouseIssue.Status == WarehouseLedgerStatus.Posted &&
                x.WarehouseIssue.ReversalOfIssueId == null && x.WarehouseIssue.PostedAt != null)
            .Select(x => new
            {
                x.WarehouseIssue.OperationalProjectId,
                PostedAt = x.WarehouseIssue.PostedAt!.Value,
                x.WarehouseIssueId,
                x.WarehouseIssue.Code,
                x.IssuedQuantity,
                Item = x.ProjectBoqLine,
                BoqCurrency = x.ProjectBoqLine.ProjectBoqRevision.Currency,
            }).ToListAsync(ct))
            .Select(x =>
            {
                var (price, basis) = BudgetPrice(x.Item, x.BoqCurrency, rate);
                return (x.OperationalProjectId, Move: new StockMove(false, x.PostedAt, x.Item.ItemCode, x.Item.Description,
                    x.Item.Unit, x.IssuedQuantity, price, basis, null, x.WarehouseIssueId, x.Code));
            }).ToList();

        var stores = receipts.Concat(issues).GroupBy(x => x.OperationalProjectId)
            .Select(x => (ProjectId: x.Key, Ledger: ProjectCostMath.CostIssues(x.Select(move => move.Move)))).ToList();
        var costs = stores.SelectMany(store => store.Ledger.Issues.Select(x => new Cost(store.ProjectId,
                ProfitDocumentKind.MaterialCost, x.Basis, CashRules.LocalDate(x.Issue.PostedAt, zone), null,
                x.Issue.SourceId, x.Issue.SourceCode, x.Issue.ItemCode, x.Issue.Description, x.Issue.Unit, Dong(x.Cost))))
            .ToList();

        // Purchase QS prices include VAT; the contract line price does not, so the measured quantity uses that one.
        var netPrices = contractLines.Where(x => x.Quantity > 0)
            .GroupBy(x => (x.ContractId, Key: BoqComparisonMath.Key(x.ItemCode, x.Unit)))
            .ToDictionary(x => x.Key, x => x.Sum(line => line.Quantity * line.UnitPrice) / x.Sum(line => line.Quantity));
        var byId = batches.ToDictionary(x => x.Id);
        costs.AddRange(work.Select(line =>
        {
            var batch = byId[line.ConstructionQsBatchId];
            var net = netPrices.TryGetValue((batch.ContractId, BoqComparisonMath.Key(line.ItemCode, line.Unit)), out var price);
            return new Cost(batch.ProjectId, ProfitDocumentKind.SubcontractCost,
                net ? CostBasis.Contract : CostBasis.VatInclusive, DateOnly.FromDateTime(batch.PeriodTo), batch.ContractId,
                batch.Id, batch.Code, line.ItemCode, line.Description, line.Unit,
                Dong(MoneyDisplay.Convert(net ? line.Quantity * price : line.Amount,
                    contracts.GetValueOrDefault(batch.ContractId)?.Currency, Vnd, rate)));
        }));
        return new Ledger(contracts, batches, contractLines,
            receipts.Select(x => (x.OperationalProjectId, x.Move)).ToList(),
            stores.SelectMany(x => x.Ledger.Stock).ToList(), costs,
            work.Select(line => new Measure(byId[line.ConstructionQsBatchId].ProjectId,
                byId[line.ConstructionQsBatchId].ContractId, line.ItemCode, line.Unit, line.Quantity)).ToList(), rate);
    }

    private static (decimal Price, CostBasis Basis) BudgetPrice(ProjectBoqLine line, string currency, decimal rate) =>
        !line.PriceMissing && line.BudgetUnitPrice > 0
            ? (MoneyDisplay.ConvertExact(line.BudgetUnitPrice, currency, Vnd, rate), CostBasis.BoqEstimate)
            : (0m, CostBasis.Unpriced);

    private static IEnumerable<(int ProjectId, ProfitDocument Document)> Documents(Ledger ledger)
    {
        var revenue = ledger.Batches.Where(x => x.Direction == ConstructionQsDirection.Upstream).Select(x =>
            (x.ProjectId, Kind: ProfitDocumentKind.Revenue, Basis: CostBasis.Contract, Date: DateOnly.FromDateTime(x.PeriodTo),
                ContractId: (int?)x.ContractId, x.Id, x.Code, Amount: Dong(ledger.ToVnd(x.CertifiedAmount, x.ContractId))));
        // One document shows once per price basis, so a flagged part never hides inside a firm one.
        var costs = ledger.Costs.GroupBy(x => (x.ProjectId, x.Kind, x.Basis, x.Date, x.ContractId, x.SourceId, x.SourceCode))
            .Select(x => (x.Key.ProjectId, x.Key.Kind, x.Key.Basis, x.Key.Date, x.Key.ContractId, Id: x.Key.SourceId,
                Code: x.Key.SourceCode, Amount: x.Sum(cost => cost.AmountVnd)));
        return revenue.Concat(costs).Select(x =>
        {
            var contract = x.ContractId is int id ? ledger.Contracts.GetValueOrDefault(id) : null;
            return (x.ProjectId, new ProfitDocument(x.Date, x.Kind, x.Basis, x.Amount, contract?.Counterparty, x.ContractId,
                contract?.Number, x.Id, x.Code));
        });
    }

    private async Task<List<(int ProjectId, ProfitGap Gap)>> GapsAsync(List<int> projectIds, Ledger ledger, int year,
        CancellationToken ct)
    {
        // Gaps are as of the end of the report year, so later work does not change an earlier report.
        var end = DisplaySettings.UtcStartOf(new DateOnly(year + 1, 1, 1), await DisplaySettings.ZoneAsync(db, ct));
        var billed = ledger.Batches.Where(x => x.PeriodTo.Year <= year).Select(x => x.ContractId).ToHashSet();
        var gaps = ledger.Contracts.Values
            .Where(x => x.ProjectId is int id && projectIds.Contains(id) && x.Direction == ContractDirection.Upstream &&
                x.IsSigned && !(x.SignedDate?.Year > year) && !billed.Contains(x.Id))
            .OrderBy(x => x.Number)
            .Select(x => (x.ProjectId!.Value, new ProfitGap(ProfitGapKind.SaleContractWithoutQs, x.Id, x.Number,
                x.Counterparty, null, null, null))).ToList();
        // Supply contracts are costed from the warehouse, so their payments need no QS batch.
        var paid = await db.PaymentRequests.AsNoTracking()
            .Where(x => x.Status == PaymentRequestStatus.Paid && x.ConstructionQsBatchId == null &&
                (x.PaidAt == null || x.PaidAt < end) &&
                x.Contract.Type != ContractType.Supply && x.Contract.OperationalProjectId != null &&
                projectIds.Contains(x.Contract.OperationalProjectId.Value))
            .OrderBy(x => x.Code)
            .Select(x => new
            {
                ProjectId = x.Contract.OperationalProjectId!.Value,
                x.ContractId,
                x.Contract.ContractNumber,
                x.Vendor.CompanyName,
                x.Id,
                x.Code,
                NetAmount = x.InvoiceAmount - x.FineDeduction,
                x.Currency,
                x.ExchangeRateToVnd,
            }).ToListAsync(ct);
        gaps.AddRange(paid.Select(x => (x.ProjectId, new ProfitGap(ProfitGapKind.PaymentWithoutQs, x.ContractId,
            x.ContractNumber, x.CompanyName, x.Id, x.Code,
            Dong(x.NetAmount * (x.ExchangeRateToVnd ?? CashRules.Rate(x.Currency, ledger.UsdVndRate)))))));
        // A receipt is unpriced only with no purchase contract line and no BOQ price.
        gaps.AddRange(ledger.Receipts.Where(x => x.Move.Basis == CostBasis.Unpriced && x.Move.PostedAt < end)
            .DistinctBy(x => x.Move.SourceId).OrderBy(x => x.Move.SourceCode)
            .Select(x => (x.ProjectId, new ProfitGap(ProfitGapKind.UnpricedReceipt, null, null, null, x.Move.SourceId,
                x.Move.SourceCode, null))));
        return gaps;
    }

    /// <summary>What open purchase contracts still hold outside the BOQ items, as recorded with VAT.</summary>
    private async Task<List<UnallocatedCommitment>> UnallocatedAsync(List<ContractInfo> open, Ledger ledger,
        HashSet<int> withLines, CancellationToken ct)
    {
        var ids = open.Select(x => x.Id).ToList();
        var appendices = (await db.ContractAppendices.AsNoTracking()
                .Where(x => ids.Contains(x.ContractId) && x.Status == ContractAppendixStatus.Approved && x.ArchivedAt == null)
                .Select(x => new { x.ContractId, x.ValueDelta }).ToListAsync(ct))
            .ToLookup(x => x.ContractId, x => x.ValueDelta);
        var certified = ledger.Batches.ToLookup(x => x.ContractId, x => x.CertifiedAmount);
        return open.OrderBy(x => x.Number).Select(x =>
        {
            var hasLines = withLines.Contains(x.Id);
            var amount = hasLines ? appendices[x.Id].Sum()
                : Math.Max(0, x.Value + appendices[x.Id].Sum() - certified[x.Id].Sum());
            return new UnallocatedCommitment(x.Id, x.Number, x.Counterparty, hasLines, Dong(ledger.ToVnd(amount, x.Id)));
        }).Where(x => x.AmountVnd != 0).ToList();
    }
}
