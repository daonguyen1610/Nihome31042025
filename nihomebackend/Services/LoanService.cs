using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface ILoanService
{
    Task<LoanListResponse> ListAsync(CancellationToken ct);
    Task<List<TaxTaskPerson>> PeopleAsync(CancellationToken ct);
    Task<LoanDetail?> GetAsync(int id, CancellationToken ct);
    Task<List<LoanHistoryRow>?> HistoryAsync(int id, CancellationToken ct);
    Task<LoanDetail> CreateAsync(UpsertLoanRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> UpdateAsync(int id, UpsertLoanRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> CancelAsync(int id, LoanActionRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> SettleAsync(int id, LoanActionRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> SaveDrawdownAsync(int id, int? drawdownId, UpsertLoanDrawdownRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> CancelDrawdownAsync(int id, int drawdownId, LoanActionRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> ReplaceScheduleAsync(int id, int drawdownId, LoanScheduleRequest request, int userId, CancellationToken ct);
    Task<LoanWriteResult?> RepayAsync(int id, int drawdownId, LoanRepaymentRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> ReverseAsync(int repaymentId, CashReversalRequest request, int userId, CancellationToken ct);
    Task<LoanDetail?> AddFileAsync(int id, IFormFile? file, int? drawdownId, string rowVersion, int userId, CancellationToken ct);
    Task<ManagedDocumentContent?> GetFileAsync(int id, int fileId, CancellationToken ct);
    Task<LoanDetail?> RemoveFileAsync(int id, int fileId, LoanActionRequest request, int userId, CancellationToken ct);
}

/// <summary>007-finance FR-075 to FR-078. Every write checks the version of the loan contract.</summary>
public sealed class LoanService(AppDbContext db, IBusinessDocumentStorageService storage,
    IPermissionService permissions) : ILoanService
{
    public const string InterestAboveSchedule = "LOAN_INTEREST_ABOVE_SCHEDULE";
    private const string ViewPermission = "finance.loans.view";

    private static readonly string[] Currencies = ["VND", "USD"];

    public async Task<LoanListResponse> ListAsync(CancellationToken ct)
    {
        var loans = await Query().AsNoTracking().OrderByDescending(item => item.SignedOn).ToListAsync(ct);
        var names = await NamesAsync(loans.Select(item => item.FollowerUserId), ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var rows = loans.Select(loan => Row(loan, today, names)).ToList();
        var rate = (await SystemCurrency.ResolveDisplayAsync(db, ct)).UsdVndRate;
        decimal Vnd(Func<LoanRow, decimal> value) => rows.Where(row => row.Status != nameof(LoanStatus.Cancelled))
            .Sum(row => Math.Round(value(row) * CashRules.Rate(row.Currency, rate), 0));
        return new LoanListResponse(rows, Vnd(row => row.Outstanding), Vnd(row => row.DueSoon),
            Vnd(row => row.Overdue), rate);
    }

    public async Task<List<TaxTaskPerson>> PeopleAsync(CancellationToken ct)
    {
        var holders = await permissions.ActiveHoldersAsync(db, ViewPermission, ct);
        return (await NamesAsync(holders.Select(id => (int?)id), ct))
            .Select(item => new TaxTaskPerson(item.Key, item.Value)).OrderBy(item => item.Name).ToList();
    }

    public async Task<LoanDetail?> GetAsync(int id, CancellationToken ct)
    {
        var loan = await Query().AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, ct);
        return loan is null ? null : await DetailAsync(loan, ct);
    }

    public async Task<List<LoanHistoryRow>?> HistoryAsync(int id, CancellationToken ct)
    {
        if (!await db.LoanContracts.AnyAsync(item => item.Id == id, ct)) return null;
        var entries = await db.LoanHistories.AsNoTracking().Where(item => item.LoanContractId == id)
            .OrderByDescending(item => item.At).ToListAsync(ct);
        var history = entries.Select(item => new
        {
            Entry = item,
            Before = FollowerId(item.BeforeJson),
            After = FollowerId(item.AfterJson),
        }).ToList();
        var names = await NamesAsync(history.SelectMany(item => new[]
            { item.Entry.ActorUserId, item.Before, item.After }), ct);
        string? FollowerName(int? id) => id is { } userId ? names.GetValueOrDefault(userId) : null;

        return history.Select(item => new LoanHistoryRow(item.Entry.Id, item.Entry.Action,
            item.Entry.BeforeJson, item.Entry.AfterJson, item.Entry.Reason,
            names.GetValueOrDefault(item.Entry.ActorUserId, ""), item.Entry.At,
            FollowerName(item.Before), FollowerName(item.After))).ToList();
    }

    public async Task<LoanDetail> CreateAsync(UpsertLoanRequest request, int userId, CancellationToken ct)
    {
        var loan = new LoanContract { CreatedByUserId = userId, UpdatedByUserId = userId };
        await ApplyAsync(loan, request, ct);
        db.LoanContracts.Add(loan);
        Record(loan, "Created", userId, null, Snapshot(loan), null);
        await db.SaveChangesAsync(ct);
        return await DetailAsync(loan, ct);
    }

    public Task<LoanDetail?> UpdateAsync(int id, UpsertLoanRequest request, int userId, CancellationToken ct) =>
        WriteAsync(id, request.RowVersion, userId, "Updated", async loan =>
        {
            EnsureActive(loan);
            var before = Snapshot(loan);
            var used = LoanMath.Used(loan);
            var (amount, expires, method, currency) = (loan.Amount, loan.ExpiresOn, loan.Method, loan.Currency);
            await ApplyAsync(loan, request, ct);
            if (loan.Drawdowns.Count > 0 && (loan.Method != method || loan.Currency != currency))
                throw Refuse("Đã có khế ước nên không đổi được tiền tệ và phương thức vay.", "LOAN_LOCKED_FIELD");
            if (loan.Amount < amount && loan.Amount < used)
                throw Refuse($"Số tiền không được thấp hơn phần đang dùng {Money(used)}.", "LOAN_AMOUNT_BELOW_USED",
                    ("used", Money(used)));
            foreach (var drawdown in loan.Drawdowns.Where(item => item.CancelledAt is null))
                EnsureDates(loan, drawdown.ReceivedOn, drawdown.MaturesOn);
            var reason = loan.Amount != amount || loan.ExpiresOn != expires ? Reason(request.Reason) : Trim(request.Reason);
            return new Change(before, Snapshot(loan), reason);
        }, ct);

    public Task<LoanDetail?> CancelAsync(int id, LoanActionRequest request, int userId, CancellationToken ct) =>
        WriteAsync(id, request.RowVersion, userId, "Cancelled", loan =>
        {
            EnsureActive(loan);
            if (loan.Drawdowns.Any(item => item.CancelledAt is null))
                throw Refuse("Hợp đồng vay còn khế ước nên không hủy được.", "LOAN_HAS_DRAWDOWNS");
            loan.CancelReason = Reason(request.Reason);
            loan.Status = LoanStatus.Cancelled;
            return Task.FromResult(new Change(null, null, loan.CancelReason));
        }, ct);

    public Task<LoanDetail?> SettleAsync(int id, LoanActionRequest request, int userId, CancellationToken ct) =>
        WriteAsync(id, request.RowVersion, userId, "Settled", async loan =>
        {
            EnsureActive(loan);
            var today = await DisplaySettings.TodayAsync(db, ct);
            var live = loan.Drawdowns.Where(item => item.CancelledAt is null).ToList();
            foreach (var drawdown in live)
            {
                var position = LoanMath.Position(drawdown, today);
                var interest = Math.Max(0, position.ScheduledInterest - position.InterestPaid);
                if (position.Outstanding > 0 || interest > 0)
                    throw Refuse($"Khế ước {drawdown.Number} còn dư nợ gốc {Money(position.Outstanding)} và thiếu {Money(interest)} tiền lãi. Ghi khoản trả, hoặc sửa lịch theo thông báo tất toán của ngân hàng kèm lý do.",
                        "LOAN_NOT_SETTLEABLE", ("drawdown", drawdown.Number), ("principal", Money(position.Outstanding)), ("interest", Money(interest)));
            }

            var settledOn = request.SettledOn ?? throw Invalid("settledOn");
            var lastPaid = live.SelectMany(item => item.Repayments).Where(item => item.ReversedOn is null)
                .Select(item => item.PaidOn).DefaultIfEmpty(loan.SignedOn).Max();
            if (settledOn < lastPaid || settledOn > today) throw DateOrder();
            loan.SettledOn = settledOn;
            loan.Status = LoanStatus.Settled;
            return new Change(null, JsonSerializer.Serialize(new { settledOn }), Trim(request.Reason));
        }, ct);

    public Task<LoanDetail?> SaveDrawdownAsync(int id, int? drawdownId, UpsertLoanDrawdownRequest request,
        int userId, CancellationToken ct) =>
        WriteAsync(id, request.RowVersion, userId, drawdownId is null ? "DrawdownAdded" : "DrawdownUpdated", async loan =>
        {
            EnsureActive(loan);
            var drawdown = drawdownId is null
                ? new LoanDrawdown { LoanContractId = loan.Id, CreatedByUserId = userId }
                : Drawdown(loan, drawdownId.Value);
            var before = drawdownId is null ? null : Snapshot(drawdown);
            var (amount, opening, matures) = (drawdown.Amount, drawdown.OpeningPrincipalPaid, drawdown.MaturesOn);
            var used = LoanMath.Used(loan);

            drawdown.Number = Required(request.Number, "number", 100);
            drawdown.NormalizedNumber = Normalize(drawdown.Number);
            if (loan.Drawdowns.Any(item => item != drawdown && item.CancelledAt is null &&
                    item.NormalizedNumber == drawdown.NormalizedNumber))
                throw Duplicate();
            drawdown.ReceivedOn = request.ReceivedOn ?? throw Invalid("receivedOn");
            drawdown.MaturesOn = request.MaturesOn ?? throw Invalid("maturesOn");
            EnsureDates(loan, drawdown.ReceivedOn, drawdown.MaturesOn);
            if (drawdown.ReceivedOn > await DisplaySettings.TodayAsync(db, ct)) throw DateOrder();
            drawdown.Amount = Positive(request.Amount, "amount");
            drawdown.RateText = Optional(request.RateText, "rateText", 200);
            drawdown.OpeningPrincipalPaid = request.OpeningPrincipalPaid ?? 0;
            drawdown.OpeningNote = Optional(request.OpeningNote, "openingNote", 500);
            if (!CashRules.ValidAmount(drawdown.OpeningPrincipalPaid) || drawdown.OpeningPrincipalPaid < 0 ||
                drawdown.OpeningPrincipalPaid >= drawdown.Amount)
                throw Invalid("openingPrincipalPaid");
            if (drawdown.OpeningPrincipalPaid > 0 && drawdown.OpeningNote is null)
                throw Refuse("Nhập ghi chú cho số gốc đã trả trước khi theo dõi.", "LOAN_OPENING_NOTE_REQUIRED");
            if (drawdownId is not null && drawdown.OpeningPrincipalPaid != opening && drawdown.Repayments.Count > 0)
                throw Refuse("Khế ước đã có khoản trả nên không đổi được gốc đã trả trước khi theo dõi.", "LOAN_LOCKED_FIELD");

            var repaid = drawdown.Repayments.Where(item => item.ReversedOn is null).Sum(item => item.Principal);
            var floor = drawdown.OpeningPrincipalPaid + Math.Max(repaid, drawdown.Schedule.Sum(item => item.Principal));
            if (drawdown.Amount < floor)
                throw Refuse($"Số tiền khế ước không được thấp hơn {Money(floor)}.", "LOAN_AMOUNT_BELOW_USED", ("used", Money(floor)));
            if (drawdown.Schedule.Any(item => item.DueOn < drawdown.ReceivedOn || item.DueOn > drawdown.MaturesOn) ||
                drawdown.Repayments.Any(item => item.ReversedOn is null && item.PaidOn < drawdown.ReceivedOn))
                throw DateOrder();
            if (drawdownId is null) loan.Drawdowns.Add(drawdown);

            var grows = drawdownId is null || drawdown.Amount > amount || drawdown.OpeningPrincipalPaid < opening;
            var after = LoanMath.Used(loan);
            if (grows && after > loan.Amount)
            {
                var available = Math.Max(0, loan.Amount - used);
                var left = $"{Money(available)} {loan.Currency}";
                throw Refuse($"Vượt số tiền vay hoặc hạn mức. Còn dùng được {left}. Cập nhật hợp đồng vay kèm lý do và tệp phụ lục.",
                    "LOAN_LIMIT_EXCEEDED", ("available", left));
            }

            var reason = drawdownId is not null && drawdown.MaturesOn != matures
                ? Reason(request.Reason) : Trim(request.Reason);
            return new Change(before, Snapshot(drawdown), reason);
        }, ct);

    public Task<LoanDetail?> CancelDrawdownAsync(int id, int drawdownId, LoanActionRequest request, int userId, CancellationToken ct) =>
        WriteAsync(id, request.RowVersion, userId, "DrawdownCancelled", loan =>
        {
            EnsureActive(loan);
            var drawdown = Drawdown(loan, drawdownId);
            if (drawdown.Repayments.Any(item => item.ReversedOn is null))
                throw Refuse("Khế ước còn khoản trả chưa đảo nên không hủy được.", "LOAN_DRAWDOWN_HAS_REPAYMENT");
            drawdown.CancelReason = Reason(request.Reason);
            drawdown.CancelledAt = DateTime.UtcNow;
            return Task.FromResult(new Change(Snapshot(drawdown), null, drawdown.CancelReason));
        }, ct);

    public Task<LoanDetail?> ReplaceScheduleAsync(int id, int drawdownId, LoanScheduleRequest request, int userId, CancellationToken ct) =>
        WriteAsync(id, request.RowVersion, userId, "ScheduleReplaced", loan =>
        {
            EnsureActive(loan);
            var drawdown = Drawdown(loan, drawdownId);
            var lines = request.Lines ?? throw Invalid("lines");
            if (lines.Any(line => !CashRules.ValidAmount(line.Principal) || !CashRules.ValidAmount(line.Interest) ||
                    line.Principal < 0 || line.Interest < 0 || line.Principal + line.Interest <= 0))
                throw Invalid("lines");
            if (lines.Any(line => line.DueOn < drawdown.ReceivedOn || line.DueOn > drawdown.MaturesOn))
                throw DateOrder();
            if (lines.Sum(line => line.Principal) > drawdown.Amount - drawdown.OpeningPrincipalPaid)
                throw Refuse("Tổng gốc trên lịch vượt số gốc còn phải theo dõi.", "LOAN_SCHEDULE_EXCEEDS");
            var reason = drawdown.Schedule.Count > 0 ? Reason(request.Reason) : Trim(request.Reason);
            var before = Lines(drawdown);
            db.LoanScheduleLines.RemoveRange(drawdown.Schedule.ToList());
            drawdown.Schedule = lines.OrderBy(line => line.DueOn).Select(line => new LoanScheduleLine
            {
                LoanDrawdownId = drawdown.Id,
                DueOn = line.DueOn,
                Principal = line.Principal,
                Interest = line.Interest,
                CreatedByUserId = userId,
            }).ToList();
            return Task.FromResult(new Change(before, Lines(drawdown), reason));
        }, ct);

    public async Task<LoanWriteResult?> RepayAsync(int id, int drawdownId, LoanRepaymentRequest request, int userId, CancellationToken ct)
    {
        var warns = false;
        var detail = await WriteAsync(id, request.RowVersion, userId, "Repaid", async loan =>
        {
            EnsureActive(loan);
            var drawdown = Drawdown(loan, drawdownId);
            var paidOn = request.PaidOn ?? throw Invalid("paidOn");
            var today = await DisplaySettings.TodayAsync(db, ct);
            if (paidOn < drawdown.ReceivedOn || paidOn > today) throw DateOrder();
            await CashRules.EnsureOpenAsync(db, paidOn, ct);
            if (!CashRules.ValidAmount(request.Principal) || !CashRules.ValidAmount(request.Interest) ||
                request.Principal < 0 || request.Interest < 0 || request.Principal + request.Interest <= 0)
                throw Invalid("amount");
            var position = LoanMath.Position(drawdown, today);
            if (request.Principal > position.Outstanding)
                throw Refuse($"Gốc trả vượt dư nợ gốc {Money(position.Outstanding)}.", "LOAN_REPAYMENT_EXCEEDS",
                    ("outstanding", Money(position.Outstanding)));
            warns = request.Interest > 0 && position.InterestPaid + request.Interest > position.ScheduledInterest;
            var repayment = new LoanRepayment
            {
                LoanDrawdownId = drawdown.Id,
                PaidOn = paidOn,
                Principal = request.Principal,
                Interest = request.Interest,
                BankReference = Required(request.BankReference, "bankReference", 100),
                CreatedByUserId = userId,
            };
            drawdown.Repayments.Add(repayment);
            return new Change(null, Snapshot(drawdown, repayment), null);
        }, ct);
        return detail is null ? null : new LoanWriteResult(detail, warns ? InterestAboveSchedule : null);
    }

    public async Task<LoanDetail?> ReverseAsync(int repaymentId, CashReversalRequest request, int userId, CancellationToken ct)
    {
        var loanId = await db.LoanDrawdowns.Where(item => item.Repayments.Any(row => row.Id == repaymentId))
            .Select(item => (int?)item.LoanContractId).FirstOrDefaultAsync(ct);
        if (loanId is null) return null;
        return await WriteAsync(loanId.Value, request.RowVersion, userId, "Reversed", async loan =>
        {
            var drawdown = loan.Drawdowns.Single(item => item.Repayments.Any(row => row.Id == repaymentId));
            var repayment = drawdown.Repayments.Single(row => row.Id == repaymentId);
            if (repayment.ReversedOn is not null)
                throw new FinanceOperationException("Khoản trả này đã được đảo.", "LOAN_REPAYMENT_REVERSED", 409);
            var reason = await CashRules.ReversalReasonAsync(db, request, repayment.PaidOn, ct);
            var before = Snapshot(drawdown, repayment);
            repayment.ReversedOn = request.ReversedOn;
            repayment.ReversalReason = reason;
            repayment.ReversedByUserId = userId;
            var reopenedFromSettledOn = loan.SettledOn;
            // Undoing a repayment makes a settled loan active again, even above its limit (FR-078).
            if (loan.Status == LoanStatus.Settled)
            {
                loan.Status = LoanStatus.Active;
                loan.SettledOn = null;
            }

            return new Change(before, Snapshot(drawdown, repayment, reopenedFromSettledOn), reason);
        }, ct);
    }

    public async Task<LoanDetail?> AddFileAsync(int id, IFormFile? file, int? drawdownId, string rowVersion, int userId, CancellationToken ct)
    {
        BusinessDocumentUploadResponse? stored = null;
        var saved = false;
        try
        {
            return await WriteAsync(id, rowVersion, userId, "FileAdded", async loan =>
            {
                if (loan.Status == LoanStatus.Cancelled) EnsureActive(loan);
                if (drawdownId is not null) Drawdown(loan, drawdownId.Value);
                stored = await storage.StoreAsync(file, BusinessDocumentArea.Loans, ct);
                loan.Files.Add(new LoanFile
                {
                    LoanContractId = loan.Id,
                    LoanDrawdownId = drawdownId,
                    FileName = stored.OriginalFileName,
                    Path = stored.Path,
                    ContentType = stored.ContentType,
                    Size = stored.FileSize,
                    CreatedByUserId = userId,
                });
                return new Change(null, JsonSerializer.Serialize(new { file = stored.OriginalFileName }), null);
            }, ct, () => saved = true);
        }
        catch
        {
            // The record was not saved, so the stored file would be an orphan.
            if (stored is not null && !saved) storage.Delete(stored.Path, BusinessDocumentArea.Loans);
            throw;
        }
    }

    public async Task<ManagedDocumentContent?> GetFileAsync(int id, int fileId, CancellationToken ct)
    {
        var file = await db.LoanFiles.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == fileId && item.LoanContractId == id && item.RemovedAt == null, ct);
        if (file is null) return null;
        var content = storage.GetContent(BusinessDocumentArea.Loans, Path.GetFileName(file.Path));
        return content is null ? null : content with { OriginalFileName = file.FileName };
    }

    public Task<LoanDetail?> RemoveFileAsync(int id, int fileId, LoanActionRequest request, int userId, CancellationToken ct) =>
        WriteAsync(id, request.RowVersion, userId, "FileRemoved", loan =>
        {
            EnsureActive(loan);
            var file = loan.Files.FirstOrDefault(item => item.Id == fileId && item.RemovedAt is null)
                ?? throw new FinanceOperationException("Không tìm thấy tệp.", null, 404);
            file.RemoveReason = Reason(request.Reason);
            file.RemovedAt = DateTime.UtcNow;
            file.RemovedByUserId = userId;
            return Task.FromResult(new Change(JsonSerializer.Serialize(new { file = file.FileName }), null, file.RemoveReason));
        }, ct);

    private sealed record Change(string? Before, string? After, string? Reason);

    /// <summary>Loads the loan, checks the version, applies one change and writes its history.</summary>
    private async Task<LoanDetail?> WriteAsync(int id, string? rowVersion, int userId, string action,
        Func<LoanContract, Task<Change>> change, CancellationToken ct, Action? saved = null)
    {
        var loan = await Query().FirstOrDefaultAsync(item => item.Id == id, ct);
        if (loan is null) return null;
        // Old data is refused before any rule runs, so the message names the real problem.
        CrmConcurrency.EnsureMatches(loan.RowVersion, rowVersion);
        CrmConcurrency.Apply(db, loan, rowVersion);
        var result = await change(loan);
        // Touching the contract moves its version, so a write based on older data is refused.
        loan.UpdatedAt = DateTime.UtcNow;
        loan.UpdatedByUserId = userId;
        Record(loan, action, userId, result.Before, result.After, result.Reason);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new CrmConcurrencyException("Hợp đồng vay đã được người khác cập nhật. Hãy tải lại rồi thử lại.");
        }

        saved?.Invoke();
        return await DetailAsync(loan, ct);
    }

    private IQueryable<LoanContract> Query() => db.LoanContracts
        .Include(item => item.Drawdowns).ThenInclude(item => item.Schedule)
        .Include(item => item.Drawdowns).ThenInclude(item => item.Repayments)
        .Include(item => item.Files)
        .AsSplitQuery();

    private static void Record(LoanContract loan, string action, int userId, string? before, string? after, string? reason) =>
        loan.History.Add(new LoanHistory
        {
            Action = action,
            BeforeJson = before,
            AfterJson = after,
            Reason = reason,
            ActorUserId = userId,
        });

    private async Task ApplyAsync(LoanContract loan, UpsertLoanRequest request, CancellationToken ct)
    {
        loan.Number = Required(request.Number, "number", 100);
        loan.NormalizedNumber = Normalize(loan.Number);
        loan.Lender = Required(request.Lender, "lender", 200);
        loan.NormalizedLender = Normalize(loan.Lender);
        loan.SignedOn = request.SignedOn ?? throw Invalid("signedOn");
        loan.ExpiresOn = request.ExpiresOn ?? throw Invalid("expiresOn");
        if (loan.SignedOn > loan.ExpiresOn) throw DateOrder();
        loan.Method = Enum.TryParse<LoanMethod>(request.Method, out var method) && Enum.IsDefined(method)
            ? method : throw Invalid("method");
        loan.Amount = Positive(request.Amount, "amount");
        loan.Currency = Currencies.FirstOrDefault(item => item == request.Currency) ?? throw Invalid("currency");
        loan.Purpose = Required(request.Purpose, "purpose", 500);
        loan.InterestTerms = Optional(request.InterestTerms, "interestTerms", 1000);
        loan.Collateral = Optional(request.Collateral, "collateral", 1000);
        loan.Note = Optional(request.Note, "note", 2000);
        if (request.FollowerUserId is { } follower && follower != loan.FollowerUserId &&
            !(await permissions.ActiveHoldersAsync(db, ViewPermission, ct)).Contains(follower))
            throw Invalid("followerUserId");
        loan.FollowerUserId = request.FollowerUserId;
        if (await db.LoanContracts.AnyAsync(item => item.Id != loan.Id && item.Status != LoanStatus.Cancelled &&
                item.NormalizedLender == loan.NormalizedLender && item.NormalizedNumber == loan.NormalizedNumber, ct))
            throw Duplicate();
    }

    private static void EnsureDates(LoanContract loan, DateOnly receivedOn, DateOnly maturesOn)
    {
        var lastAllowed = loan.Method == LoanMethod.PerDrawdown ? maturesOn : receivedOn;
        if (receivedOn < loan.SignedOn || maturesOn < receivedOn || lastAllowed > loan.ExpiresOn) throw DateOrder();
    }

    private static void EnsureActive(LoanContract loan)
    {
        if (loan.Status != LoanStatus.Active)
            throw Refuse("Hợp đồng vay đã tất toán hoặc đã hủy.", "LOAN_NOT_ACTIVE");
    }

    private static LoanDrawdown Drawdown(LoanContract loan, int drawdownId) =>
        loan.Drawdowns.FirstOrDefault(item => item.Id == drawdownId && item.CancelledAt is null)
        ?? throw new FinanceOperationException("Không tìm thấy khế ước.", null, 404);

    private async Task<Dictionary<int, string>> NamesAsync(IEnumerable<int?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<int>().Distinct().ToList();
        return await db.Users.AsNoTracking().Where(user => wanted.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName ?? "", ct);
    }

    private static LoanRow Row(LoanContract loan, DateOnly today, Dictionary<int, string> names)
    {
        var live = loan.Drawdowns.Where(item => item.CancelledAt is null)
            .Select(item => (Drawdown: item, Position: LoanMath.Position(item, today))).ToList();
        var next = live.Where(item => item.Position.NextDue is not null)
            .GroupBy(item => item.Position.NextDue!.DueOn).OrderBy(group => group.Key).FirstOrDefault();
        var used = LoanMath.Used(loan);
        return new LoanRow(loan.Id, loan.Number, loan.Lender, loan.SignedOn, loan.Method.ToString(), loan.Amount,
            loan.Currency, loan.ExpiresOn, loan.Status.ToString(),
            loan.FollowerUserId is { } follower ? names.GetValueOrDefault(follower) : null,
            live.Sum(item => item.Drawdown.Amount), live.Sum(item => item.Position.PrincipalPaid),
            live.Sum(item => item.Position.Outstanding), Math.Max(0, loan.Amount - used), used > loan.Amount,
            live.Sum(item => item.Position.Overdue), live.Sum(item => item.Position.DueSoon), next?.Key,
            next?.Sum(item => item.Position.NextDue!.Principal + item.Position.NextDue.Interest) ?? 0);
    }

    private async Task<LoanDetail> DetailAsync(LoanContract loan, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var names = await NamesAsync([loan.FollowerUserId], ct);
        return new LoanDetail(Row(loan, today, names), loan.Purpose, loan.InterestTerms, loan.Collateral, loan.Note,
            loan.FollowerUserId, loan.SettledOn, loan.CancelReason, CrmConcurrency.Encode(loan.RowVersion),
            loan.Drawdowns.OrderBy(item => item.ReceivedOn).ThenBy(item => item.Id)
                .Select(item => Map(item, today)).ToList(),
            loan.Files.Where(item => item.RemovedAt is null).OrderBy(item => item.CreatedAt)
                .Select(item => new LoanFileResponse(item.Id, item.LoanDrawdownId, item.FileName, item.Size, item.CreatedAt))
                .ToList());
    }

    private static LoanDrawdownResponse Map(LoanDrawdown item, DateOnly today)
    {
        var position = LoanMath.Position(item, today);
        var next = position.NextDue;
        return new LoanDrawdownResponse(item.Id, item.Number, item.ReceivedOn, item.Amount, item.MaturesOn,
            item.RateText, item.OpeningPrincipalPaid, item.OpeningNote, item.CancelledAt is not null, item.CancelReason,
            position.PrincipalPaid, position.InterestPaid, position.Outstanding, position.Unscheduled,
            position.ScheduledInterest, position.OverduePrincipal, position.OverdueInterest, position.DueSoon,
            next is null ? null : new LoanScheduleLineResponse(next.DueOn, next.Principal, next.Interest),
            item.Schedule.OrderBy(line => line.DueOn)
                .Select(line => new LoanScheduleLineResponse(line.DueOn, line.Principal, line.Interest)).ToList(),
            item.Repayments.OrderBy(row => row.PaidOn).ThenBy(row => row.Id)
                .Select(row => new LoanRepaymentResponse(row.Id, row.PaidOn, row.Principal, row.Interest,
                    row.BankReference, row.ReversedOn, row.ReversalReason)).ToList());
    }

    private static int? FollowerId(string? json) =>
        json is not null && JsonNode.Parse(json)?[nameof(LoanContract.FollowerUserId)] is JsonValue value &&
        value.TryGetValue(out int id) ? id : null;

    private static string Snapshot(LoanContract loan) => JsonSerializer.Serialize(new
    {
        loan.Number,
        loan.Lender,
        loan.SignedOn,
        method = loan.Method.ToString(),
        loan.Amount,
        loan.Currency,
        loan.Purpose,
        loan.ExpiresOn,
        loan.InterestTerms,
        loan.Collateral,
        loan.Note,
        loan.FollowerUserId,
    });

    private static string Snapshot(LoanDrawdown item) => JsonSerializer.Serialize(new
    {
        item.Number,
        item.ReceivedOn,
        item.Amount,
        item.MaturesOn,
        item.RateText,
        item.OpeningPrincipalPaid,
        item.OpeningNote,
    });

    private static string Snapshot(LoanDrawdown drawdown, LoanRepayment repayment, DateOnly? reopenedFromSettledOn = null) =>
        JsonSerializer.Serialize(new
        {
            drawdown = drawdown.Number,
            repayment.PaidOn,
            repayment.Principal,
            repayment.Interest,
            repayment.BankReference,
            repayment.ReversedOn,
            reopenedFromSettledOn,
        });

    private static string Lines(LoanDrawdown drawdown) => JsonSerializer.Serialize(new
    {
        drawdown = drawdown.Number,
        lines = drawdown.Schedule.OrderBy(line => line.DueOn).Select(line => new { line.DueOn, line.Principal, line.Interest }),
    });

    private static string Normalize(string value) => value.Trim().ToUpperInvariant();

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Optional(string? value, string field, int max) =>
        Trim(value) is { } text && text.Length > max ? throw Invalid(field) : Trim(value);

    private static string Required(string? value, string field, int max) =>
        Optional(value, field, max) ?? throw Invalid(field);

    private static decimal Positive(decimal? value, string field) =>
        value is { } amount && amount > 0 && CashRules.ValidAmount(amount) ? amount : throw Invalid(field);

    private static string Reason(string? value) => Trim(value) is { Length: >= 3 and <= 500 } reason
        ? reason : throw Refuse("Nhập lý do từ 3 đến 500 ký tự.", "LOAN_REASON_REQUIRED");

    private static string Money(decimal value) => value.ToString("#,##0.##", CultureInfo.InvariantCulture);

    private static FinanceOperationException Refuse(string message, string code, params (string Key, object Value)[] values) =>
        new(message, code, values: values.ToDictionary(item => item.Key, item => item.Value));

    private static FinanceOperationException Invalid(string field) =>
        Refuse($"Giá trị của trường {field} không hợp lệ.", "LOAN_FIELD_INVALID", ("field", field));

    private static FinanceOperationException DateOrder() =>
        Refuse("Ngày không đúng thứ tự: ngày ký, ngày nhận tiền, ngày đáo hạn, ngày hết hạn và hôm nay.", "LOAN_DATE_ORDER");

    private static FinanceOperationException Duplicate() =>
        Refuse("Số này đã có. Hãy kiểm tra lại số trên hợp đồng.", "LOAN_NUMBER_DUPLICATE");
}
