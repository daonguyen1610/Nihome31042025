using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IVoucherService
{
    Task<List<VoucherLine>> ListAsync(DateOnly from, DateOnly to, int userId, CancellationToken ct);

    Task<List<VoucherContractOption>> EntryContractsAsync(ContractDirection direction, int userId,
        CancellationToken ct);
}

/// <summary>007-finance FR-070 and FR-071. Built on the cash flow lines, so no voucher is stored twice.</summary>
public sealed class VoucherService(AppDbContext db, IPermissionService permissions,
    IProjectAccessService projectAccess, ICashFlowService cashFlow) : IVoucherService
{
    public async Task<List<VoucherLine>> ListAsync(DateOnly from, DateOnly to, int userId, CancellationToken ct)
    {
        CashRules.EnsureVoucherRange(from, to);
        var lines = (await cashFlow.ProjectReportsAsync(from.Year, userId, ct))
            .SelectMany(report => report.Transactions.Select(line => Map(line, report.Project)))
            .ToList();
        // Money of a contract without a project has no report, so only who sees every project gets it.
        if (await permissions.HasAsync(userId, "finance.cashflow.view.all", ct))
            lines.AddRange((await cashFlow.UnassignedLinesAsync(from.Year, ct)).Select(line => Map(line, null)));
        return lines.Where(x => x.Date >= from && x.Date <= to)
            .OrderByDescending(x => x.Date).ThenBy(x => x.SourceCode).ToList();
    }

    public async Task<List<VoucherContractOption>> EntryContractsAsync(ContractDirection direction, int userId,
        CancellationToken ct)
    {
        var contracts = db.Contracts.AsNoTracking().Include(x => x.Customer).Include(x => x.Vendor)
            .Include(x => x.OperationalProject)
            .Where(x => x.Direction == direction && ContractBalances.Signed.Contains(x.Status));
        // The same reach as the form the choice opens.
        if (direction == ContractDirection.Downstream)
        {
            var projects = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
            contracts = contracts.Where(x => x.VendorId != null && x.OperationalProjectId.HasValue &&
                projects.Contains(x.OperationalProjectId.Value));
        }
        else if (!await ContractAccess.CanListAcrossOwnersAsync(permissions, userId, direction, ct))
        {
            // shortcut: a project member who is not the owner starts from the contract page instead.
            contracts = contracts.Where(x => x.OwnerUserId == userId);
        }
        var rows = await contracts.OrderBy(x => x.ContractNumber).ThenBy(x => x.Id).ToListAsync(ct);

        // A liquidated contract takes a voucher only while a reversal left money open (FR-067).
        var liquidated = rows.Where(x => x.Status == ContractStatus.Liquidated).ToList();
        var ids = liquidated.Select(x => x.Id).ToList();
        var deltas = (await db.ContractAppendices.AsNoTracking()
            .Where(x => ids.Contains(x.ContractId) && x.Status == ContractAppendixStatus.Approved && x.ArchivedAt == null)
            .Select(x => new { x.ContractId, x.ValueDelta }).ToListAsync(ct))
            .GroupBy(x => x.ContractId).ToDictionary(x => x.Key, x => x.Sum(a => a.ValueDelta));
        var rate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;
        var balances = await ContractBalances.LoadAsync(db, liquidated, deltas, rate, ct);

        return rows.Where(x => x.Status != ContractStatus.Liquidated || balances[x.Id].LiquidatedWithMoney)
            .Select(x => new VoucherContractOption(x.Id, x.ContractNumber,
                direction == ContractDirection.Downstream ? x.Vendor!.CompanyName : x.Customer.Name,
                x.OperationalProject?.Code))
            .ToList();
    }

    private static VoucherLine Map(CashFlowTransaction line, CashFlowProject? project) => new(line.Date, line.Kind,
        line.Counterparty, line.ContractId, line.ContractNumber, project?.ProjectId, project?.ProjectCode,
        project?.ProjectName, line.Amount, line.Currency, line.AmountVnd, line.Unverified, !line.CountedInBalance,
        line.SourceId, line.SourceCode);
}
