using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public interface IOpportunityClosureInvariantService
{
    Task<bool> HasQualifyingContractAsync(int opportunityId, int customerId, int? excludingContractId = null, CancellationToken ct = default);
    Task EnsureContractMutationPreservesWonAsync(Contract current, int? newOpportunityId, int newCustomerId, ContractStatus newStatus, DateTime? newSignedDate, bool deleting, CancellationToken ct = default);

    /// <summary>
    /// A Won opportunity must keep a signed contract, so losing its last one takes it back to
    /// Negotiation, unlocks the winning quote link and leaves a history line. Returns whether it moved.
    /// </summary>
    Task ReopenQuoteWithoutContractAsync(Contract lost, string historyNote, int callerUserId, DateTime now, CancellationToken ct = default);

    Task<bool> ReopenWonWithoutContractAsync(Contract lost, string historyNote, int callerUserId, DateTime now, CancellationToken ct = default);
}

public sealed class OpportunityClosureInvariantService(AppDbContext db) : IOpportunityClosureInvariantService
{
    private const int WinProbabilityAfterReopen = 50;

    public Task<bool> HasQualifyingContractAsync(
        int opportunityId,
        int customerId,
        int? excludingContractId = null,
        CancellationToken ct = default) => db.Contracts.AsNoTracking().AnyAsync(contract =>
            contract.OpportunityId == opportunityId &&
            contract.CustomerId == customerId &&
            contract.SignedDate.HasValue &&
            contract.Status != ContractStatus.Draft &&
            contract.Status != ContractStatus.Cancelled &&
            (!excludingContractId.HasValue || contract.Id != excludingContractId.Value), ct);

    public async Task EnsureContractMutationPreservesWonAsync(
        Contract current,
        int? newOpportunityId,
        int newCustomerId,
        ContractStatus newStatus,
        DateTime? newSignedDate,
        bool deleting,
        CancellationToken ct = default)
    {
        if (!current.OpportunityId.HasValue) return;
        var wasQualifying = current.SignedDate.HasValue &&
            current.Status is not ContractStatus.Draft and not ContractStatus.Cancelled;
        if (!wasQualifying) return;

        var opportunity = await db.Opportunities.AsNoTracking()
            .Where(item => item.Id == current.OpportunityId.Value)
            .Select(item => new { item.Id, item.CustomerId, item.Stage })
            .SingleOrDefaultAsync(ct);
        if (opportunity is null || opportunity.Stage != OpportunityStage.Won || opportunity.CustomerId != current.CustomerId) return;

        var remainsQualifying = !deleting &&
            newOpportunityId == opportunity.Id &&
            newCustomerId == opportunity.CustomerId &&
            newSignedDate.HasValue &&
            newStatus is not ContractStatus.Draft and not ContractStatus.Cancelled;
        if (remainsQualifying) return;
        if (await HasQualifyingContractAsync(opportunity.Id, opportunity.CustomerId, current.Id, ct)) return;

        throw new ContractValidationException(
            "Không thể thay đổi hợp đồng hợp lệ cuối cùng của cơ hội Đã thắng. Hãy duy trì ít nhất một hợp đồng cùng khách hàng, đã ký và không ở trạng thái Nháp/Đã hủy. Nếu hợp đồng có sai sót, nhờ người có quyền Huỷ hợp đồng đã ký (mặc định là Admin) huỷ kèm lý do.");
    }

    internal static IQueryable<Quote> QuotesToReopen(AppDbContext db, int contractId, int? quoteId) =>
        db.Quotes.Where(quote => quote.Id == quoteId && quote.Status == QuoteStatus.CustomerApproved &&
            !db.Contracts.Any(other => other.Id != contractId && other.QuoteId == quote.Id &&
                other.SignedDate.HasValue && other.Status != ContractStatus.Draft && other.Status != ContractStatus.Cancelled));

    public async Task ReopenQuoteWithoutContractAsync(Contract lost, string historyNote, int callerUserId, DateTime now,
        CancellationToken ct = default)
    {
        if (!lost.QuoteId.HasValue || !lost.SignedDate.HasValue || lost.Status is ContractStatus.Draft or ContractStatus.Cancelled)
            return;
        var quote = await QuotesToReopen(db, lost.Id, lost.QuoteId).SingleOrDefaultAsync(ct);
        if (quote is null) return;

        var previous = await db.QuoteApprovalLogs.AsNoTracking()
            .Where(log => log.QuoteId == quote.Id && log.ToStatus == QuoteStatus.CustomerApproved)
            .OrderByDescending(log => log.CreatedAt).ThenByDescending(log => log.Id)
            .Select(log => log.FromStatus).FirstOrDefaultAsync(ct);
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        quote.Status = quote.ValidUntil < today ? QuoteStatus.Expired : previous switch
        {
            QuoteStatus.Approved => QuoteStatus.Approved,
            QuoteStatus.SentToCustomer or QuoteStatus.CustomerApproved => QuoteStatus.SentToCustomer,
            _ => quote.Method == QuoteMethod.File ? QuoteStatus.Approved : QuoteStatus.SentToCustomer,
        };
        quote.ClosedAt = null;
        quote.UpdatedAt = now;
        quote.UpdatedByUserId = callerUserId;
        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quote.Id,
            Action = QuoteWorkflowAction.Reopen,
            FromStatus = QuoteStatus.CustomerApproved,
            ToStatus = quote.Status,
            Note = historyNote,
            ByUserId = callerUserId,
            CreatedAt = now,
        });
    }

    public async Task<bool> ReopenWonWithoutContractAsync(
        Contract lost, string historyNote, int callerUserId, DateTime now, CancellationToken ct = default)
    {
        // A draft or unsigned contract never held the win, so losing it changes nothing.
        if (!lost.OpportunityId.HasValue || !lost.SignedDate.HasValue ||
            lost.Status is ContractStatus.Draft or ContractStatus.Cancelled) return false;
        var opportunity = await db.Opportunities.FirstOrDefaultAsync(o => o.Id == lost.OpportunityId.Value, ct);
        if (opportunity is null || opportunity.Stage != OpportunityStage.Won ||
            opportunity.CustomerId != lost.CustomerId) return false;
        if (await HasQualifyingContractAsync(opportunity.Id, opportunity.CustomerId, lost.Id, ct)) return false;
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, opportunity.CustomerId, ct);
        opportunity.Stage = OpportunityStage.Negotiation;
        opportunity.WinProbability = WinProbabilityAfterReopen;
        opportunity.ClosedAt = null;
        opportunity.WonQuoteId = null;
        opportunity.WonTenderId = null;
        opportunity.UpdatedAt = now;
        opportunity.UpdatedByUserId = callerUserId;
        db.OpportunityActivities.Add(new OpportunityActivity
        {
            OpportunityId = opportunity.Id,
            Type = OpportunityActivityType.StageChange,
            OccurredAt = now,
            Content = $"Stage Won → Negotiation · {historyNote}",
            CreatedByUserId = callerUserId,
            CreatedAt = now,
        });
        return true;
    }
}
