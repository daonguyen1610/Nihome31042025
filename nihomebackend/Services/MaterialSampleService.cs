using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>A business rule of the material sample slips broke. The client shows the message of <see cref="Code"/> in the user's language.</summary>
public sealed class MaterialSampleException(string code, string message, string? field = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
}

public static class MaterialSampleCodes
{
    public const string FieldRequired = "MATERIAL_SAMPLE_FIELD_REQUIRED";
    public const string ExportFormatInvalid = "MATERIAL_SAMPLE_EXPORT_FORMAT_INVALID";
    public const string FieldInvalid = "MATERIAL_SAMPLE_FIELD_INVALID";
    public const string DateInvalid = "MATERIAL_SAMPLE_DATE_INVALID";
    public const string FileRequired = "MATERIAL_SAMPLE_FILE_REQUIRED";
    public const string FileInvalid = "MATERIAL_SAMPLE_FILE_INVALID";
    public const string FileLimit = "MATERIAL_SAMPLE_FILE_LIMIT";
    public const string RecipientInvalid = "MATERIAL_SAMPLE_RECIPIENT_INVALID";
    public const string ResultInvalid = "MATERIAL_SAMPLE_RESULT_INVALID";
    public const string StatusInvalid = "MATERIAL_SAMPLE_STATUS_INVALID";
    public const string BoqLineInvalid = "MATERIAL_SAMPLE_BOQ_LINE_INVALID";
    public const string ProjectClosed = "MATERIAL_SAMPLE_PROJECT_CLOSED";
    public const string NumberConflict = "MATERIAL_SAMPLE_NUMBER_CONFLICT";
    public const string LineLocked = "MATERIAL_SAMPLE_LINE_LOCKED";
    public const string NothingToSubmit = "MATERIAL_SAMPLE_NOTHING_TO_SUBMIT";
    public const string FilingFailed = "MATERIAL_SAMPLE_FILING_FAILED";
}

/// <summary>
/// Material sample slips (NICON PH-06, form TC-M06). BCH submits materials to the
/// owner or consultant, records their answer with the confirmation file, and submits again after a
/// failed result. Every round keeps its own files, result and a snapshot of the material data.
/// </summary>
public interface IMaterialSampleService
{
    Task<IReadOnlyList<MaterialSampleSummaryResponse>> ListAsync(int projectId, CancellationToken ct,
        ConstructionProjectPage? page = null, string? status = null, IDictionary<string, int>? statusCounts = null);
    Task<MaterialSampleResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<IReadOnlyList<MaterialSampleBoqLineOption>> GetBoqLinesAsync(int projectId, CancellationToken ct);
    Task<IReadOnlyList<MaterialSampleBuyerOption>> GetBuyersAsync(int projectId, CancellationToken ct);
    Task<MaterialSampleResponse> CreateAsync(int projectId, MaterialSampleUpsertRequest request, int userId, CancellationToken ct);
    Task<MaterialSampleResponse?> UpdateAsync(int projectId, int id, MaterialSampleUpsertRequest request, CancellationToken ct);
    Task<MaterialSampleResponse?> SubmitAsync(int projectId, int id, MaterialSampleSubmitRequest request, int userId, CancellationToken ct);
    Task<MaterialSampleResponse?> RecordResultAsync(int projectId, int id, MaterialSampleResultRequest request, int userId, CancellationToken ct);
    Task<MaterialSampleResponse?> CancelAsync(int projectId, int id, MaterialSampleCancelRequest request, int userId, CancellationToken ct);
    /// <summary>A photo or certificate, only when the file belongs to the round, the round to the slip and the slip to the project.</summary>
    Task<ManagedDocumentContent?> GetFileAsync(int projectId, int id, int roundId, int fileId, CancellationToken ct);
    Task<ManagedDocumentContent?> GetConfirmationAsync(int projectId, int id, int roundId, CancellationToken ct);
}

public sealed class MaterialSampleService(
    AppDbContext db,
    IBusinessDocumentStorageService storage,
    IProjectDocumentStagingService documents,
    IAuditLogger audit,
    ILogger<MaterialSampleService> logger,
    IPermissionService? permissions = null,
    INotificationService? notifications = null,
    IProjectAccessService? access = null) : IMaterialSampleService
{
    public const int MaxFilesPerRound = 10;
    /// <summary>Ceiling for the body of a submit: every file at the per-file limit plus the form fields. The storage service still checks each file.</summary>
    public const long MaxRequestBytes = MaxFilesPerRound * BusinessDocumentStorageService.MaxFileSize + 6L * 1024 * 1024;
    public const int MaxLines = 50;
    public const int MaxBoqLines = 50;
    private const int NameMax = 200, SpecificationMax = 1000, BrandMax = 200, OriginMax = 200, SupplierMax = 200,
        MaterialCodeMax = 100, NoteMax = 1000, UsageLocationMax = 300,
        CancelReasonMax = 500, ResultCommentMax = 2000, FileNameMax = 260, ContentTypeMax = 200;
    internal const string LateView = "Late";
    private const string DateFormat = "yyyy-MM-dd";
    internal static readonly string[] BuyerPermissions =
        [MaterialSampleReminderService.ViewPermission, ProcurementService.BuyerPermission];

    public async Task<IReadOnlyList<MaterialSampleSummaryResponse>> ListAsync(int projectId, CancellationToken ct,
        ConstructionProjectPage? page = null, string? status = null, IDictionary<string, int>? statusCounts = null)
    {
        var projectSamples = db.MaterialSamples.AsNoTracking().Where(x => x.OperationalProjectId == projectId);
        var query = Search(projectSamples, page?.Search);
        var today = await TodayAsync(ct);
        var counts = statusCounts is null ? null : await ReadStatusCountsAsync(query, today, ct);
        if (counts is not null)
        {
            foreach (var (key, count) in counts) statusCounts!.Add(key, count);
        }

        query = FilterStatus(query, status, today);
        var projected = OrderByPriority(query, today).ThenByDescending(x => x.Number)
            .Select(x => new
            {
                x.Id,
                x.Number,
                x.Status,
                x.NeedByDate,
                x.SampleNeededOn,
                FirstLine = x.Lines.OrderBy(l => l.LineNumber)
                    .Select(l => new { l.Name, l.Brand, l.Origin }).First(),
                LineCount = x.Lines.Count,
                Recipient = x.Rounds.OrderByDescending(r => r.Round)
                    .Select(r => (MaterialSampleRecipient?)r.Recipient).FirstOrDefault(),
                ResultDate = x.Rounds.OrderByDescending(r => r.Round)
                    .Select(r => r.ResultDate).FirstOrDefault(),
            });
        var total = counts is null ? (int?)null : TotalForStatus(counts, status);
        var items = page is null ? await projected.ToListAsync(ct) : await page.ReadAsync(projected, ct, total);
        var failedIds = items.Where(x => x.Status == MaterialSampleStatus.Failed).Select(x => x.Id).ToArray();
        var passedCounts = await ReadPassedCountsAsync(projectSamples, failedIds, ct);
        return items.Select(x => new MaterialSampleSummaryResponse(
            x.Id, Code(x.Number), Summary(x.FirstLine.Name, x.LineCount), x.LineCount, x.FirstLine.Brand, x.FirstLine.Origin,
            x.Status.ToString(), ToDateOnly(x.NeedByDate), DaysUntilReply(x.Status, x.NeedByDate, today),
            LateDays(x.Status, x.NeedByDate, today), x.Recipient?.ToString(), ToDateOnly(x.ResultDate),
            passedCounts.TryGetValue(x.Id, out var passedCount) ? passedCount : null,
            x.Status == MaterialSampleStatus.Draft && x.SampleNeededOn < today)).ToList();
    }

    internal static async Task<Dictionary<int, int>> ReadPassedCountsAsync(
        IQueryable<MaterialSample> samples, int[] failedIds, CancellationToken ct)
    {
        if (failedIds.Length == 0) return [];

        var failed = await samples.Where(x => x.Status == MaterialSampleStatus.Failed && failedIds.Contains(x.Id))
            .Include(x => x.Lines)
            .Include(x => x.Rounds).ThenInclude(x => x.Lines.Where(l => l.Result != null))
            .AsSplitQuery().ToListAsync(ct);
        return failed.ToDictionary(x => x.Id, x =>
        {
            var latest = MaterialSampleApproval.LatestAnswers(x.Rounds);
            return x.Lines.Count(line => MaterialSampleApproval.IsPassed(line, latest));
        });
    }

    internal static IQueryable<MaterialSample> Search(IQueryable<MaterialSample> query, string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return query;
        var term = search.Trim().ToUpperInvariant();
        return query.Where(x => x.Lines.Any(line => line.Name.ToUpper().Contains(term)
                || (line.MaterialCode != null && line.MaterialCode.ToUpper().Contains(term)))
            || ("MV-" + (x.Number < 10 ? "0" : "") + x.Number).Contains(term));
    }

    private static System.Linq.Expressions.Expression<Func<MaterialSample, bool>> IsLate(DateTime today) =>
        x => x.Status == MaterialSampleStatus.Submitted && x.NeedByDate < today;

    internal static IOrderedQueryable<MaterialSample> OrderByPriority(IQueryable<MaterialSample> query, DateTime today) =>
        query.OrderByDescending(IsLate(today))
            .ThenByDescending(x => x.Status == MaterialSampleStatus.Submitted)
            .ThenByDescending(x => x.Status == MaterialSampleStatus.Failed)
            .ThenByDescending(x => x.Status == MaterialSampleStatus.Draft);

    internal static IQueryable<MaterialSample> FilterStatus(IQueryable<MaterialSample> query, string? status, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(status)) return query;
        if (string.Equals(status.Trim(), LateView, StringComparison.OrdinalIgnoreCase)) return query.Where(IsLate(today));
        return Enum.TryParse<MaterialSampleStatus>(status.Trim(), true, out var value) && Enum.IsDefined(value)
            ? query.Where(x => x.Status == value)
            : query.Where(_ => false);
    }

    internal static async Task<Dictionary<string, int>> ReadStatusCountsAsync(
        IQueryable<MaterialSample> query, DateTime today, CancellationToken ct)
    {
        var counts = await query.GroupBy(x => x.Status)
            .Select(group => new { Status = group.Key, Count = group.Count(), Late = group.Count(x => x.NeedByDate < today) })
            .ToListAsync(ct);
        var byStatus = counts.ToDictionary(row => row.Status, row => row.Count);
        var result = Enum.GetValues<MaterialSampleStatus>()
            .ToDictionary(value => value.ToString(), value => byStatus.GetValueOrDefault(value), StringComparer.OrdinalIgnoreCase);
        result[LateView] = counts.SingleOrDefault(row => row.Status == MaterialSampleStatus.Submitted)?.Late ?? 0;
        return result;
    }

    internal static int TotalForStatus(Dictionary<string, int> counts, string? status) =>
        string.IsNullOrWhiteSpace(status) ? counts.Values.Sum() - counts.GetValueOrDefault(LateView) :
            Enum.TryParse<MaterialSampleStatus>(status.Trim(), true, out var value)
                ? counts.GetValueOrDefault(value.ToString()) : counts.GetValueOrDefault(status.Trim());

    public async Task<MaterialSampleResponse?> GetAsync(int projectId, int id, CancellationToken ct)
    {
        var entity = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        return entity is null ? null : Map(entity, await TodayAsync(ct));
    }

    public async Task<IReadOnlyList<MaterialSampleBoqLineOption>> GetBoqLinesAsync(int projectId, CancellationToken ct)
    {
        var revisionId = await BoqLineage.CurrentApprovedRevisionIdAsync(db, projectId, ct);
        if (revisionId is null) return [];
        return await db.ProjectBoqLines.AsNoTracking().Where(x => x.ProjectBoqRevisionId == revisionId)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => new MaterialSampleBoqLineOption(x.Id, x.ItemCode, x.Description, x.Unit)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<MaterialSampleBuyerOption>> GetBuyersAsync(int projectId, CancellationToken ct)
    {
        var active = db.Users.AsNoTracking().Where(user => user.IsActive);
        var ids = await active.Select(user => user.Id).ToListAsync(ct);
        var eligible = await permissions!.FilterByRolePermissionsAsync(ids, BuyerPermissions, ct);
        var candidates = await active.Where(user => eligible.Contains(user.Id))
            .OrderBy(user => user.FullName).ThenBy(user => user.Id)
            .Select(user => new MaterialSampleBuyerOption(user.Id, user.FullName ?? user.Email ?? ""))
            .ToListAsync(ct);
        var buyers = new List<MaterialSampleBuyerOption>();
        foreach (var candidate in candidates)
            if (await access!.CanViewOperationalProjectAsync(candidate.Id, projectId, ct))
                buyers.Add(candidate);
        return buyers;
    }

    private async Task<bool> ApplyPreparationAsync(MaterialSample entity, MaterialSampleUpsertRequest request, CancellationToken ct)
    {
        var hasDate = !string.IsNullOrWhiteSpace(request.SampleNeededOn);
        if (request.SampleBuyerUserId.HasValue != hasDate)
            throw Error(MaterialSampleCodes.FieldRequired, "Nhập cả người chuẩn bị và ngày cần mẫu.",
                hasDate ? "sampleBuyerUserId" : "sampleNeededOn");
        DateTime? date = hasDate
            ? ParseDate(request.SampleNeededOn, "sampleNeededOn", "Nhập ngày cần mẫu.").ToDateTime(TimeOnly.MinValue)
            : null;
        EnsurePreparationDate(date, entity.NeedByDate, "sampleNeededOn");
        var changed = entity.SampleBuyerUserId != request.SampleBuyerUserId || entity.SampleNeededOn != date;
        if (changed && request.SampleBuyerUserId is int buyer &&
            (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == buyer && user.IsActive, ct) ||
             !(await permissions!.FilterByRolePermissionsAsync([buyer], BuyerPermissions, ct)).Contains(buyer) ||
             !await access!.CanViewOperationalProjectAsync(buyer, entity.OperationalProjectId, ct)))
            throw Error(MaterialSampleCodes.FieldInvalid, "Chọn người mua hàng đang hoạt động và có quyền xem phiếu mẫu.",
                "sampleBuyerUserId");
        entity.SampleBuyerUserId = request.SampleBuyerUserId;
        entity.SampleNeededOn = date;
        return changed && date.HasValue;
    }

    private static void EnsurePreparationDate(DateTime? sampleNeededOn, DateTime? replyNeededOn, string field)
    {
        if (sampleNeededOn > replyNeededOn)
            throw Error(MaterialSampleCodes.DateInvalid, "Ngày cần mẫu phải cùng ngày hoặc trước ngày cần có ý kiến.", field);
    }

    private async Task NotifyPreparationAsync(MaterialSample entity)
    {
        try
        {
            await notifications!.TryNotifyFromTemplateAsync(entity.SampleBuyerUserId!.Value,
                MaterialSampleReminderService.PreparationAssignedTemplate, new Dictionary<string, string>
                {
                    ["code"] = Code(entity.Number),
                    ["sampleNeededOn"] = entity.SampleNeededOn!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                }, refEntityType: nameof(MaterialSample), refEntityId: entity.Id,
                linkUrl: $"/admin/construction/material-samples?projectId={entity.OperationalProjectId}&id={entity.Id}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Material sample {SampleId} was saved but its preparation notification failed.", entity.Id);
        }
    }

    public async Task<MaterialSampleResponse> CreateAsync(int projectId, MaterialSampleUpsertRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = new MaterialSample { OperationalProjectId = projectId, CreatedByUserId = userId };
        var notify = await ApplyPreparationAsync(entity, request, ct);
        entity.Lines = await ResolveLinesAsync(entity, request.Lines, ct);
        await AddWithNextNumberAsync(entity, ct);
        if (notify) await NotifyPreparationAsync(entity);
        return (await GetAsync(projectId, entity.Id, ct))!;
    }

    public async Task<MaterialSampleResponse?> UpdateAsync(int projectId, int id, MaterialSampleUpsertRequest request, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status is not (MaterialSampleStatus.Draft or MaterialSampleStatus.Failed))
            throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ sửa được phiếu Nháp hoặc Không đạt.");
        var lines = await ResolveLinesAsync(entity, request.Lines, ct);
        var notify = await ApplyPreparationAsync(entity, request, ct);
        entity.UpdatedAt = DateTime.UtcNow;
        List<int> removed = [];
        var closed = false;
        if (entity.Status == MaterialSampleStatus.Draft)
        {
            // Free the unique line numbers before inserting the replacement collection.
            db.MaterialSampleLines.RemoveRange(entity.Lines);
            await CrmConcurrency.SaveChangesAsync(db, ct);
            entity.Lines = lines;
        }
        else
        {
            var latest = MaterialSampleApproval.LatestAnswers(entity.Rounds);
            var approved = entity.Lines.Where(x => MaterialSampleApproval.IsPassed(x, latest)).Select(x => x.Id).ToHashSet();
            removed = ApplyFailedLines(entity, lines);
            // Only lines approved before this save may close the slip without another round, so a line
            // restored to its approved material by this save waits for the next, confirmed one.
            closed = entity.Lines.All(x => approved.Contains(x.Id));
            if (closed) entity.Status = MaterialSampleApproval.Status(entity);
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        // The audit queue is outside the transaction, so it only hears about a committed save.
        if (closed) LogClosed(entity, removed);
        if (notify) await NotifyPreparationAsync(entity);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<MaterialSampleResponse?> SubmitAsync(int projectId, int id, MaterialSampleSubmitRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status is not (MaterialSampleStatus.Draft or MaterialSampleStatus.Failed))
            throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ trình được phiếu Nháp hoặc Không đạt.");
        CheckCount(entity.Lines.Count);
        var latest = MaterialSampleApproval.LatestAnswers(entity.Rounds);
        var lines = entity.Lines.Where(x => !MaterialSampleApproval.IsPassed(x, latest)).OrderBy(x => x.LineNumber).ToList();
        if (lines.Count == 0)
            throw Error(MaterialSampleCodes.NothingToSubmit, "Mọi dòng vật tư đã đạt. Mở Sửa phiếu rồi lưu để hoàn tất phiếu.");
        for (var i = 0; i < lines.Count; i++) ValidateMaterial(lines[i], i);
        var submitted = await ParseDateAsync(request.SubmittedDate, "submittedDate", "Nhập ngày trình.", ct);
        var recipient = ParseChoice<MaterialSampleRecipient>(request.Recipient)
            ?? throw Error(MaterialSampleCodes.RecipientInvalid, "Chọn nơi nhận: chủ đầu tư hoặc tư vấn giám sát.", "recipient");
        var needBy = ParseDate(request.NeedByDate, "needByDate", "Nhập ngày cần có ý kiến.");
        if (needBy < submitted)
            throw Error(MaterialSampleCodes.DateInvalid, "Ngày cần có ý kiến không được trước ngày trình.", "needByDate");
        EnsurePreparationDate(entity.SampleNeededOn, needBy.ToDateTime(TimeOnly.MinValue), "needByDate");
        var files = request.Files?.Where(x => x is not null).ToList() ?? [];
        if (files.Count == 0)
            throw Error(MaterialSampleCodes.FileRequired, "Đính kèm ít nhất một ảnh hoặc chứng chỉ của mẫu.", "files");
        if (files.Count > MaxFilesPerRound)
            throw Error(MaterialSampleCodes.FileLimit, $"Mỗi lần trình tối đa {MaxFilesPerRound} tệp. Bỏ bớt tệp rồi trình lại.", "files");
        var stored = new List<BusinessDocumentUploadResponse>();
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var round = new MaterialSampleRound
            {
                Round = entity.Rounds.Count == 0 ? 1 : entity.Rounds.Max(x => x.Round) + 1,
                SubmittedDate = submitted.ToDateTime(TimeOnly.MinValue),
                Recipient = recipient,
                NeedByDate = needBy.ToDateTime(TimeOnly.MinValue),
                Lines = lines.Select(Snapshot).ToList(),
                SubmittedByUserId = userId,
            };
            foreach (var file in files)
            {
                var uploaded = await StoreAsync(file, stored, "files", ct);
                round.Files.Add(new MaterialSampleFile
                {
                    FilePath = uploaded.Path,
                    FileName = uploaded.OriginalFileName,
                    FileSize = uploaded.FileSize,
                    ContentType = uploaded.ContentType,
                });
            }
            entity.Rounds.Add(round);
            entity.NeedByDate = round.NeedByDate;
            entity.Status = MaterialSampleStatus.Submitted;
            entity.UpdatedAt = DateTime.UtcNow;
            // Copying the files takes a while; the project may have closed meanwhile.
            await EnsureOpenProjectAsync(projectId, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
            await FileAsync(entity, round.Round, "files",
                round.Files.Select((x, i) => (nameof(MaterialSampleFile), x.Id, x.FilePath, $"{i + 1}", x.FileName)), userId, ct);
            if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        }
        catch
        {
            DeleteStored(stored);
            throw;
        }
        return await GetAsync(projectId, id, ct);
    }

    public async Task<MaterialSampleResponse?> RecordResultAsync(int projectId, int id, MaterialSampleResultRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        var round = entity.Rounds.MaxBy(x => x.Round);
        if (entity.Status != MaterialSampleStatus.Submitted || round is null || round.Result is not null)
            throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ ghi kết quả cho phiếu Đã trình chủ đầu tư.");
        if (request.HasUnboundResults) throw Error(MaterialSampleCodes.ResultInvalid, "Nhập đủ kết quả từng dòng.", "results");
        var answers = ResolveResults(round, request.Results);
        var date = await ParseDateAsync(request.ResultDate, "resultDate", "Nhập ngày chủ đầu tư hoặc tư vấn giám sát trả lời.", ct);
        if (date < DateOnly.FromDateTime(round.SubmittedDate))
            throw Error(MaterialSampleCodes.DateInvalid, "Ngày trả lời không được trước ngày trình.", "resultDate");
        if (request.Confirmation is null || request.Confirmation.Length == 0)
            throw Error(MaterialSampleCodes.FileRequired, "Đính kèm bản xác nhận của chủ đầu tư hoặc tư vấn giám sát.", "confirmation");
        var stored = new List<BusinessDocumentUploadResponse>();
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var file = await StoreAsync(request.Confirmation, stored, "confirmation", ct);
            foreach (var (line, outcome, comment, materialCode) in answers)
            {
                line.Result = outcome;
                line.ResultComment = comment;
                if (materialCode is null) continue;
                line.MaterialCode = materialCode;
                entity.Lines.Single(x => x.LineNumber == line.LineNumber).MaterialCode = materialCode;
            }
            var result = answers.Any(x => x.Outcome == MaterialSampleResult.Failed)
                ? MaterialSampleResult.Failed
                : answers.Any(x => x.Outcome == MaterialSampleResult.PassedWithComments)
                    ? MaterialSampleResult.PassedWithComments
                    : MaterialSampleResult.Passed;
            round.Result = result;
            round.ResultDate = date.ToDateTime(TimeOnly.MinValue);
            round.ConfirmationFilePath = file.Path;
            round.ConfirmationFileName = file.OriginalFileName;
            round.ConfirmationFileSize = file.FileSize;
            round.ConfirmationContentType = file.ContentType;
            round.ResultRecordedByUserId = userId;
            round.ResultRecordedAt = DateTime.UtcNow;
            // Lines approved in an earlier round are not in this one, so the slip is judged on all its lines.
            entity.Status = MaterialSampleApproval.Status(entity, round);
            entity.UpdatedAt = round.ResultRecordedAt.Value;
            // Copying the files takes a while; the project may have closed meanwhile.
            await EnsureOpenProjectAsync(projectId, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
            await FileAsync(entity, round.Round, "confirmation",
                [(nameof(MaterialSampleRound), round.Id, file.Path, "XacNhan", file.OriginalFileName)], userId, ct);
            if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        }
        catch
        {
            DeleteStored(stored);
            throw;
        }
        return await GetAsync(projectId, id, ct);
    }

    public async Task<MaterialSampleResponse?> CancelAsync(int projectId, int id, MaterialSampleCancelRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status != MaterialSampleStatus.Draft)
            throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ hủy được phiếu Nháp. Phiếu đã trình thì giữ lại.");
        entity.CancelReason = Text(request.Reason, "reason", "Nhập lý do hủy.", CancelReasonMax);
        entity.CancelledAt = DateTime.UtcNow;
        entity.CancelledByUserId = userId;
        entity.Status = MaterialSampleStatus.Cancelled;
        entity.UpdatedAt = entity.CancelledAt.Value;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<ManagedDocumentContent?> GetFileAsync(int projectId, int id, int roundId, int fileId, CancellationToken ct)
    {
        var path = await db.MaterialSampleFiles.AsNoTracking().Where(x => x.Id == fileId && x.MaterialSampleRoundId == roundId &&
                x.Round.MaterialSampleId == id && x.Round.MaterialSample.OperationalProjectId == projectId)
            .Select(x => x.FilePath).SingleOrDefaultAsync(ct);
        return string.IsNullOrEmpty(path) ? null : storage.GetContent(BusinessDocumentArea.MaterialSamples, Path.GetFileName(path));
    }

    public async Task<ManagedDocumentContent?> GetConfirmationAsync(int projectId, int id, int roundId, CancellationToken ct)
    {
        var path = await db.MaterialSampleRounds.AsNoTracking().Where(x => x.Id == roundId && x.MaterialSampleId == id &&
                x.MaterialSample.OperationalProjectId == projectId)
            .Select(x => x.ConfirmationFilePath).SingleOrDefaultAsync(ct);
        return string.IsNullOrEmpty(path) ? null : storage.GetContent(BusinessDocumentArea.MaterialSamples, Path.GetFileName(path));
    }

    /// <summary>Days past due, 0 when on time. Only a slip waiting for the owner or consultant can be late.</summary>
    public static int LateDays(MaterialSampleStatus status, DateTime? needByDate, DateTime today) =>
        status == MaterialSampleStatus.Submitted && needByDate is { } date && today.Date > date.Date
            ? (int)(today.Date - date.Date).TotalDays
            : 0;

    internal static int? DaysUntilReply(MaterialSampleStatus status, DateTime? needByDate, DateTime today) =>
        status == MaterialSampleStatus.Submitted && needByDate is { } date ? (date.Date - today.Date).Days : null;

    private static void CheckCount(int count)
    {
        if (count == 0) throw Error(MaterialSampleCodes.FieldRequired, "Nhập ít nhất một dòng vật tư.", "lines");
        if (count > MaxLines) throw Error(MaterialSampleCodes.FieldInvalid, $"Mỗi phiếu tối đa {MaxLines} dòng vật tư.", "lines");
    }

    private async Task<List<MaterialSampleLine>> ResolveLinesAsync(
        MaterialSample entity, List<MaterialSampleLineRequest>? requests, CancellationToken ct)
    {
        requests ??= [];
        CheckCount(requests.Count);
        var failed = entity.Status == MaterialSampleStatus.Failed;
        var remaining = entity.Lines.ToDictionary(x => x.Id);
        var linked = entity.Lines.SelectMany(x => x.BoqLines).Select(x => x.ProjectBoqLineId).ToHashSet();
        var lines = new List<MaterialSampleLine>();
        var linkCount = 0;
        for (var i = 0; i < requests.Count; i++)
        {
            var field = $"lines[{i}]";
            var request = requests[i] ?? throw Error(MaterialSampleCodes.FieldInvalid, "Dòng vật tư không hợp lệ.", field);
            MaterialSampleLine? previous = null;
            if (request.Id is not null)
            {
                if (!TryId(request.Id, out var id) || !remaining.Remove(id, out previous))
                    throw Error(MaterialSampleCodes.FieldInvalid, "Dòng vật tư không hợp lệ.", $"{field}.id");
            }
            else if (failed)
                throw Error(MaterialSampleCodes.FieldRequired, "Chọn dòng vật tư đã trình.", $"{field}.id");

            var line = new MaterialSampleLine
            {
                Id = failed ? previous!.Id : 0,
                MaterialSampleId = entity.Id,
                LineNumber = failed ? previous!.LineNumber : i + 1,
                MaterialCode = request.MaterialCode,
                Note = request.Note,
                Name = request.Name ?? "",
                Specification = request.Specification ?? "",
                Brand = request.Brand ?? "",
                Origin = request.Origin ?? "",
                Supplier = request.Supplier ?? "",
                UsageLocation = request.UsageLocation ?? "",
            };
            ValidateMaterial(line, i);
            line.ContractStartDate = string.IsNullOrWhiteSpace(request.ContractStartDate) ? null
                : ParseDate(request.ContractStartDate, $"{field}.contractStartDate", "Nhập ngày khởi công.").ToDateTime(TimeOnly.MinValue);
            line.PlannedSubmitDate = ParseDate(request.PlannedSubmitDate, $"{field}.plannedSubmitDate",
                "Nhập ngày trình theo kế hoạch.").ToDateTime(TimeOnly.MinValue);

            var ids = ResolveBoqIds(request.BoqLineIds, previous, i);
            linkCount += ids.Count;
            if (linkCount > MaxBoqLines) throw InvalidBoq(i);
            line.BoqLines = ids.Select(id => new MaterialSampleBoqLine { ProjectBoqLineId = id }).ToList();
            lines.Add(line);
        }

        if (failed)
        {
            var latest = MaterialSampleApproval.LatestAnswers(entity.Rounds);
            if (remaining.Values.Any(x => MaterialSampleApproval.IsPassed(x, latest)))
                throw LineLocked("lines");
            if (remaining.Values.Any(x => latest.GetValueOrDefault(x.LineNumber)?.Result != MaterialSampleResult.Failed))
                throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ được bỏ dòng không đạt.", "lines");
        }

        // A previously linked BOQ item may move to another line after a revision change.
        var added = lines.SelectMany(x => x.BoqLines).Select(x => x.ProjectBoqLineId).Except(linked).ToList();
        if (added.Count > 0)
        {
            var revisionId = await BoqLineage.CurrentApprovedRevisionIdAsync(db, entity.OperationalProjectId, ct);
            var valid = await db.ProjectBoqLines.Where(x => x.ProjectBoqRevisionId == revisionId && added.Contains(x.Id))
                .Select(x => x.Id).ToListAsync(ct);
            linked.UnionWith(valid);
            for (var i = 0; i < lines.Count; i++)
                if (lines[i].BoqLines.Any(x => !linked.Contains(x.ProjectBoqLineId))) throw InvalidBoq(i);
        }
        return lines;
    }

    private static HashSet<int> ResolveBoqIds(List<string>? values, MaterialSampleLine? previous, int index)
    {
        if (values is null) return previous?.BoqLines.Select(x => x.ProjectBoqLineId).ToHashSet() ?? [];
        if (values.Count > MaxBoqLines) throw InvalidBoq(index);
        var ids = new HashSet<int>();
        foreach (var value in values)
            if (!TryId(value, out var id) || !ids.Add(id)) throw InvalidBoq(index);
        return ids;
    }

    private static MaterialSampleException InvalidBoq(int index) =>
        Error(MaterialSampleCodes.BoqLineInvalid, "Kiểm tra các dòng BOQ đã chọn.", $"lines[{index}].boqLineIds");

    private List<int> ApplyFailedLines(MaterialSample entity, List<MaterialSampleLine> lines)
    {
        var retained = lines.ToDictionary(x => x.Id);
        var latest = MaterialSampleApproval.LatestAnswers(entity.Rounds);
        var removed = new List<int>();
        foreach (var current in entity.Lines.ToList())
        {
            if (!retained.TryGetValue(current.Id, out var replacement))
            {
                removed.Add(current.LineNumber);
                entity.Lines.Remove(current);
                continue;
            }
            // Judged before the new values land: an edit must not be able to make the line look unapproved.
            var locked = MaterialSampleApproval.IsPassed(current, latest);
            db.Entry(current).CurrentValues.SetValues(replacement);
            var wanted = replacement.BoqLines.ToDictionary(x => x.ProjectBoqLineId);
            if (locked && (db.Entry(current).State != EntityState.Unchanged ||
                !wanted.Keys.ToHashSet().SetEquals(current.BoqLines.Select(x => x.ProjectBoqLineId))))
                throw LineLocked($"lines[{lines.IndexOf(replacement)}]");
            foreach (var link in current.BoqLines.ToList())
                if (!wanted.Remove(link.ProjectBoqLineId)) current.BoqLines.Remove(link);
            current.BoqLines.AddRange(wanted.Values);
        }
        return removed;
    }

    private static MaterialSampleException LineLocked(string field) => Error(MaterialSampleCodes.LineLocked,
        "Dòng vật tư đã đạt không sửa hoặc bỏ được. Vật tư khác thì lập phiếu mới.", field);

    private void LogClosed(MaterialSample sample, List<int> removed) => audit.Log(new AuditEvent
    {
        Action = "material-sample.close",
        ResourceType = nameof(MaterialSample),
        ResourceId = sample.Id.ToString(CultureInfo.InvariantCulture),
        Message = $"Slip {Code(sample.Number)} closed: every line left on it is approved.",
        OldValue = new { Status = nameof(MaterialSampleStatus.Failed) },
        NewValue = new { Status = sample.Status.ToString() },
        Metadata = new { sample.OperationalProjectId, RemovedLines = removed },
    });

    /// <summary>Files the evidence of a round as locked Project documents, which also queues the Drive copy (FR-043i).</summary>
    private async Task FileAsync(MaterialSample sample, int round, string field,
        IEnumerable<(string Entity, int RecordId, string Path, string Tag, string FileName)> files, int userId, CancellationToken ct)
    {
        try
        {
            var code = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == sample.OperationalProjectId)
                .Select(x => x.Code).SingleAsync(ct);
            foreach (var file in files)
            {
                var row = await documents.StageExistingManagedFileAsync(
                    sample.OperationalProjectId, ProjectDocumentCategory.ConstructionAcceptance,
                    ProjectDocumentSourceModule.Construction, file.Entity, LockedRecordPdfs.Slot, file.RecordId, file.Path,
                    FiledName($"{code}_PH-06_{Code(sample.Number)}_L{round}_{file.Tag}_", file.FileName),
                    customerId: null, contractId: null, userId, ct);
                // An existing file is filed as octet-stream, and the type the browser sent may be empty or too long.
                row.ContentType = storage.GetContent(BusinessDocumentArea.MaterialSamples, Path.GetFileName(file.Path))?.ContentType
                    ?? row.ContentType;
            }
            await db.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && !SqlErrors.IsDeadlock(exception))
        {
            logger.LogError(exception, "Filing material sample {SampleId} round {Round} failed. Check file storage.", sample.Id, round);
            throw Error(MaterialSampleCodes.FilingFailed,
                "Không lưu được tệp vào tài liệu dự án. Phiếu chưa thay đổi, hãy thử lại.", field);
        }
    }

    /// <summary>The prefix and the extension are kept; a long original name is cut to fit the column.</summary>
    internal static string FiledName(string prefix, string original)
    {
        var extension = Path.GetExtension(original);
        var stem = Path.GetFileNameWithoutExtension(original);
        var room = Math.Max(0, FileNameMax - prefix.Length - extension.Length);
        return prefix + (stem.Length <= room ? stem : stem[..room]) + extension;
    }

    private static void ValidateMaterial(MaterialSampleLine line, int index)
    {
        var field = $"lines[{index}]";
        // TC-M06 leaves the choice to the recipient, so the code may only arrive with the answer.
        line.MaterialCode = OptionalText(line.MaterialCode, $"{field}.materialCode", MaterialCodeMax);
        line.Note = OptionalText(line.Note, $"{field}.note", NoteMax);
        line.Name = Text(line.Name, $"{field}.name", "Nhập tên vật tư.", NameMax);
        line.Specification = Text(line.Specification, $"{field}.specification", "Nhập quy cách.", SpecificationMax);
        line.Brand = Text(line.Brand, $"{field}.brand", "Nhập hãng.", BrandMax);
        line.Origin = Text(line.Origin, $"{field}.origin", "Nhập xuất xứ.", OriginMax);
        line.Supplier = Text(line.Supplier, $"{field}.supplier", "Nhập nhà cung cấp.", SupplierMax);
        line.UsageLocation = Text(line.UsageLocation, $"{field}.usageLocation", "Nhập vị trí dùng.", UsageLocationMax);
    }

    internal static MaterialSampleRoundLine Snapshot(MaterialSampleLine line) => new()
    {
        LineNumber = line.LineNumber,
        MaterialCode = line.MaterialCode,
        Name = line.Name,
        Specification = line.Specification,
        Brand = line.Brand,
        Origin = line.Origin,
        Supplier = line.Supplier,
        UsageLocation = line.UsageLocation,
        Note = line.Note,
        ContractStartDate = line.ContractStartDate,
        PlannedSubmitDate = line.PlannedSubmitDate,
        BoqItemCodes = string.Join(", ", line.BoqLines.OrderBy(x => x.ProjectBoqLineId).Select(x => x.ProjectBoqLine.ItemCode)),
    };

    private static List<(MaterialSampleRoundLine Line, MaterialSampleResult Outcome, string? Comment, string? MaterialCode)> ResolveResults(
        MaterialSampleRound round, List<MaterialSampleLineResultRequest>? requests)
    {
        if (requests is null or { Count: 0 })
            throw Error(MaterialSampleCodes.FieldRequired, "Nhập kết quả từng dòng.", "results");
        var pending = round.Lines.ToDictionary(x => x.Id);
        var answers = new List<(MaterialSampleRoundLine, MaterialSampleResult, string?, string?)>();
        for (var i = 0; i < requests.Count; i++)
        {
            var field = $"results[{i}]";
            var request = requests[i] ?? throw Error(MaterialSampleCodes.FieldInvalid, "Kết quả không hợp lệ.", field);
            if (string.IsNullOrWhiteSpace(request.RoundLineId))
                throw Error(MaterialSampleCodes.FieldRequired, "Chọn dòng vật tư.", $"{field}.roundLineId");
            if (!TryId(request.RoundLineId, out var id))
                throw Error(MaterialSampleCodes.FieldInvalid, "Mã dòng không hợp lệ.", $"{field}.roundLineId");
            if (!pending.Remove(id, out var line))
                throw Error(MaterialSampleCodes.ResultInvalid, "Dòng không thuộc lần trình này hoặc bị lặp.", $"{field}.roundLineId");
            var result = ParseChoice<MaterialSampleResult>(request.Result)
                ?? throw Error(MaterialSampleCodes.ResultInvalid, "Chọn kết quả.", $"{field}.result");
            var comment = OptionalText(request.Comment, $"{field}.comment", ResultCommentMax);
            if (comment is null && result != MaterialSampleResult.Passed)
                throw Error(MaterialSampleCodes.FieldRequired, "Nhập ý kiến của chủ đầu tư hoặc tư vấn giám sát.", $"{field}.comment");
            var materialCode = OptionalText(request.MaterialCode, $"{field}.materialCode", MaterialCodeMax);
            if (materialCode is not null && (line.MaterialCode is not null || result == MaterialSampleResult.Failed))
                throw Error(MaterialSampleCodes.FieldInvalid, "Chỉ ghi mã cho dòng đạt chưa có mã.", $"{field}.materialCode");
            answers.Add((line, result, comment, materialCode));
        }
        if (pending.Count != 0) throw Error(MaterialSampleCodes.ResultInvalid, "Nhập đủ kết quả từng dòng.", "results");
        return answers;
    }

    private static T? ParseChoice<T>(string? value) where T : struct, Enum
    {
        var name = value?.Trim();
        return Enum.TryParse<T>(name, true, out var parsed) && Enum.IsDefined(parsed) &&
            parsed.ToString().Equals(name, StringComparison.OrdinalIgnoreCase) ? parsed : null;
    }

    private static bool TryId(string? value, out int id) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;

    private static string? OptionalText(string? value, string field, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : Text(value, field, "", max);

    private async Task AddWithNextNumberAsync(MaterialSample entity, CancellationToken ct)
    {
        // Retry the entire tracked graph if a concurrent create takes the same number.
        db.MaterialSamples.Add(entity);
        for (var attempt = 0; ; attempt++)
        {
            entity.Number = (await db.MaterialSamples.Where(x => x.OperationalProjectId == entity.OperationalProjectId)
                .MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException exception) when (IsNumberCollision(exception))
            {
                if (attempt >= 1)
                    throw Error(MaterialSampleCodes.NumberConflict, "Có người vừa thêm phiếu cùng lúc. Thử lại.");
            }
        }
    }

    private static bool IsNumberCollision(DbUpdateException exception) =>
        exception.InnerException?.Message.Contains("IX_material_samples_OperationalProjectId_Number", StringComparison.Ordinal) == true;

    private async Task<BusinessDocumentUploadResponse> StoreAsync(
        IFormFile file, List<BusinessDocumentUploadResponse> stored, string field, CancellationToken ct)
    {
        // The columns hold 260 and 200 characters, and both values come from the client.
        if (Path.GetFileName(file.FileName).Length > FileNameMax || file.ContentType?.Length > ContentTypeMax)
            throw Error(MaterialSampleCodes.FileInvalid, $"Tên tệp quá dài. Đổi tên tệp ngắn hơn {FileNameMax:#,##0} ký tự rồi tải lên lại.", field);
        try
        {
            var uploaded = await storage.StoreAsync(file, BusinessDocumentArea.MaterialSamples, ct);
            stored.Add(uploaded);
            return uploaded;
        }
        catch (BusinessDocumentStorageException exception)
        {
            throw Error(MaterialSampleCodes.FileInvalid, exception.Message, field);
        }
    }

    private void DeleteStored(IEnumerable<BusinessDocumentUploadResponse> stored)
    {
        foreach (var file in stored)
        {
            try
            {
                storage.Delete(file.Path, BusinessDocumentArea.MaterialSamples);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Material sample file {Path} could not be removed after a failed save.", file.Path);
            }
        }
    }

    private async Task<MaterialSample?> LoadAsync(int projectId, int id, string? rowVersion, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = await WithLines()
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is not null)
        {
            CrmConcurrency.EnsureMatches(entity.RowVersion, rowVersion);
            CrmConcurrency.Apply(db, entity, rowVersion);
        }
        return entity;
    }

    private async Task EnsureOpenProjectAsync(int projectId, CancellationToken ct)
    {
        var status = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => (OperationalProjectStatus?)x.Status).SingleOrDefaultAsync(ct);
        if (status is null or OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw Error(MaterialSampleCodes.ProjectClosed, "Dự án đã đóng, phiếu trình duyệt mẫu vật tư chỉ để xem.");
    }

    private async Task<DateTime> TodayAsync(CancellationToken ct) =>
        DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));

    private async Task<DateOnly> ParseDateAsync(string? value, string field, string missing, CancellationToken ct)
    {
        var date = ParseDate(value, field, missing);
        if (date > DateOnly.FromDateTime(await TodayAsync(ct)))
            throw Error(MaterialSampleCodes.DateInvalid, "Ngày này không được sau hôm nay.", field);
        return date;
    }

    private static DateOnly ParseDate(string? value, string field, string missing)
    {
        if (string.IsNullOrWhiteSpace(value)) throw Error(MaterialSampleCodes.FieldRequired, missing, field);
        return DateOnly.TryParseExact(value.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw Error(MaterialSampleCodes.DateInvalid, "Nhập ngày theo dạng năm-tháng-ngày, ví dụ 2026-12-31.", field);
    }

    private static string Text(string? value, string field, string missing, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) throw Error(MaterialSampleCodes.FieldRequired, missing, field);
        var text = value.Trim();
        return text.Length <= max ? text : throw Error(MaterialSampleCodes.FieldInvalid, $"Tối đa {max:#,##0} ký tự.", field);
    }

    private IQueryable<MaterialSample> WithLines() => db.MaterialSamples
        .Include(x => x.Lines).ThenInclude(x => x.BoqLines).ThenInclude(x => x.ProjectBoqLine)
        .Include(x => x.Rounds).ThenInclude(x => x.Lines)
        .AsSplitQuery();

    private IQueryable<MaterialSample> Query() => WithLines()
        .Include(x => x.CreatedBy)
        .Include(x => x.SampleBuyer)
        .Include(x => x.Rounds).ThenInclude(x => x.SubmittedBy)
        .Include(x => x.Rounds).ThenInclude(x => x.ResultRecordedBy)
        .Include(x => x.Rounds).ThenInclude(x => x.Files);

    private static MaterialSampleResponse Map(MaterialSample x, DateTime today)
    {
        var answers = MaterialSampleApproval.LatestAnswers(x.Rounds);
        return new(
        x.Id, x.OperationalProjectId, x.Number, Code(x.Number),
        Summary(x.Lines.MinBy(l => l.LineNumber)!.Name, x.Lines.Count), x.Lines.Count, ToDateOnly(x.NeedByDate),
        x.Status.ToString(), LateDays(x.Status, x.NeedByDate, today), DaysUntilReply(x.Status, x.NeedByDate, today),
        x.CancelReason, UtcOrNull(x.CancelledAt), x.CreatedByUserId, Name(x.CreatedBy), Utc(x.CreatedAt), Utc(x.UpdatedAt),
        CrmConcurrency.Encode(x.RowVersion),
        x.Lines.OrderBy(l => l.LineNumber).Select(l => new MaterialSampleLineResponse(
            l.Id, l.LineNumber, l.MaterialCode, l.Name, l.Specification, l.Brand, l.Origin, l.Supplier, l.UsageLocation,
            l.Note, ToDateOnly(l.ContractStartDate), ToDateOnly(l.PlannedSubmitDate),
            l.BoqLines.Select(link => new MaterialSampleBoqLineResponse(link.ProjectBoqLineId, link.ProjectBoqLine.ItemCode,
                link.ProjectBoqLine.Description, link.ProjectBoqLine.Unit)).OrderBy(link => link.ItemCode, StringComparer.Ordinal).ToList(),
            MaterialSampleApproval.IsPassed(l, answers))).ToList(),
        x.Rounds.OrderBy(r => r.Round).Select(r => new MaterialSampleRoundResponse(
            r.Id, r.Round, DateOnly.FromDateTime(r.SubmittedDate), r.Recipient.ToString(), DateOnly.FromDateTime(r.NeedByDate),
            r.Result?.ToString(), ToDateOnly(r.ResultDate), Name(r.SubmittedBy),
            r.ResultRecordedBy is null ? null : Name(r.ResultRecordedBy), UtcOrNull(r.ResultRecordedAt),
            r.Lines.OrderBy(l => l.LineNumber).Select(l => new MaterialSampleRoundLineResponse(
                l.Id, l.LineNumber, l.MaterialCode, l.Name, l.Specification, l.Brand, l.Origin, l.Supplier, l.UsageLocation,
                l.Note, ToDateOnly(l.ContractStartDate), ToDateOnly(l.PlannedSubmitDate), l.BoqItemCodes,
                l.Result?.ToString(), l.ResultComment)).ToList(),
            r.Files.OrderBy(f => f.Id).Select(f => new MaterialSampleFileResponse(f.Id, f.FileName, f.FileSize, f.ContentType)).ToList(),
            r.ConfirmationFileName is null
                ? null
                : new MaterialSampleConfirmationResponse(r.ConfirmationFileName, r.ConfirmationFileSize ?? 0, r.ConfirmationContentType))).ToList(),
        x.SampleBuyerUserId, x.SampleBuyer is null ? null : Name(x.SampleBuyer), ToDateOnly(x.SampleNeededOn),
        x.Status == MaterialSampleStatus.Draft && x.SampleNeededOn < today);
    }

    /// <summary>The number as NICON writes it: MV-01, MV-02… MV-100.</summary>
    public static string Code(int number) => $"MV-{number:00}";

    internal static string Summary(string first, int count) => count == 1 ? first : $"{first} (+{count - 1})";

    private static DateOnly? ToDateOnly(DateTime? value) => value is { } date ? DateOnly.FromDateTime(date) : null;
    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static DateTime? UtcOrNull(DateTime? value) => value.HasValue ? Utc(value.Value) : null;
    private static MaterialSampleException Error(string code, string message, string? field = null) => new(code, message, field);
}
