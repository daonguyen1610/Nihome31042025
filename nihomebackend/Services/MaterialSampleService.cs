using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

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
}

/// <summary>
/// Material sample slips (NICON PH-06, form TC-M06). BCH submits the sample of one material to the
/// owner or consultant, records their answer with the confirmation file, and submits again after a
/// failed result. Every round keeps its own files, result and a snapshot of the material data.
/// </summary>
public interface IMaterialSampleService
{
    Task<IReadOnlyList<MaterialSampleResponse>> ListAsync(int projectId, CancellationToken ct,
        ConstructionProjectPage? page = null, string? status = null, IDictionary<string, int>? statusCounts = null);
    Task<MaterialSampleResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<IReadOnlyList<MaterialSampleBoqLineOption>> GetBoqLinesAsync(int projectId, CancellationToken ct);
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
    ILogger<MaterialSampleService> logger) : IMaterialSampleService
{
    public const int MaxFilesPerRound = 10;
    /// <summary>Ceiling for the body of a submit: every file at the per-file limit plus the form fields. The storage service still checks each file.</summary>
    public const long MaxRequestBytes = MaxFilesPerRound * BusinessDocumentStorageService.MaxFileSize + 6L * 1024 * 1024;
    public const int MaxBoqLines = 50;
    private const int NameMax = 200, SpecificationMax = 1000, BrandMax = 200, OriginMax = 200, SupplierMax = 200,
        UsageLocationMax = 300, CancelReasonMax = 500, ResultCommentMax = 2000, FileNameMax = 260, ContentTypeMax = 200;
    internal const string LateView = "Late";
    private const string DateFormat = "yyyy-MM-dd";

    public async Task<IReadOnlyList<MaterialSampleResponse>> ListAsync(int projectId, CancellationToken ct,
        ConstructionProjectPage? page = null, string? status = null, IDictionary<string, int>? statusCounts = null)
    {
        var query = Query().AsNoTracking().Where(x => x.OperationalProjectId == projectId);
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        query = Search(query, page?.Search);
        var today = await TodayAsync(ct);
        var counts = statusCounts is null ? null : await ReadStatusCountsAsync(query, today, ct);
        if (counts is not null)
        {
            foreach (var (key, count) in counts) statusCounts!.Add(key, count);
        }

        query = FilterStatus(query, status, today);
        var ordered = OrderByPriority(query, today).ThenByDescending(x => x.Number);
        var total = counts is null ? (int?)null : TotalForStatus(counts, status);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct, total);
        return items.Select(x => Map(x, today)).ToList();
    }

    internal static IQueryable<MaterialSample> Search(IQueryable<MaterialSample> query, string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return query;
        var term = search.Trim().ToUpperInvariant();
        return query.Where(x => x.Name.ToUpper().Contains(term)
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

    public async Task<MaterialSampleResponse> CreateAsync(int projectId, MaterialSampleUpsertRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = new MaterialSample { OperationalProjectId = projectId, CreatedByUserId = userId };
        ApplyDetails(entity, request);
        await ApplyBoqLinesAsync(entity, request.BoqLineIds, ct);
        await AddWithNextNumberAsync(entity, ct);
        return (await GetAsync(projectId, entity.Id, ct))!;
    }

    public async Task<MaterialSampleResponse?> UpdateAsync(int projectId, int id, MaterialSampleUpsertRequest request, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status is not (MaterialSampleStatus.Draft or MaterialSampleStatus.Failed))
            throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ sửa được phiếu Nháp hoặc Không đạt.");
        ApplyDetails(entity, request);
        await ApplyBoqLinesAsync(entity, request.BoqLineIds, ct);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<MaterialSampleResponse?> SubmitAsync(int projectId, int id, MaterialSampleSubmitRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status is not (MaterialSampleStatus.Draft or MaterialSampleStatus.Failed))
            throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ trình được phiếu Nháp hoặc Không đạt.");
        var submitted = await ParseDateAsync(request.SubmittedDate, "submittedDate", "Nhập ngày trình.", ct);
        var recipient = Enum.TryParse<MaterialSampleRecipient>(request.Recipient?.Trim(), true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw Error(MaterialSampleCodes.RecipientInvalid, "Chọn nơi nhận: chủ đầu tư hoặc tư vấn giám sát.", "recipient");
        var needBy = ParseDate(request.NeedByDate, "needByDate", "Nhập ngày cần có ý kiến.");
        if (needBy < submitted)
            throw Error(MaterialSampleCodes.DateInvalid, "Ngày cần có ý kiến không được trước ngày trình.", "needByDate");
        var files = request.Files?.Where(x => x is not null).ToList() ?? [];
        if (files.Count == 0)
            throw Error(MaterialSampleCodes.FileRequired, "Đính kèm ít nhất một ảnh hoặc chứng chỉ của mẫu.", "files");
        if (files.Count > MaxFilesPerRound)
            throw Error(MaterialSampleCodes.FileLimit, $"Mỗi lần trình tối đa {MaxFilesPerRound} tệp. Bỏ bớt tệp rồi trình lại.", "files");
        var stored = new List<BusinessDocumentUploadResponse>();
        try
        {
            var round = new MaterialSampleRound
            {
                Round = entity.Rounds.Count == 0 ? 1 : entity.Rounds.Max(x => x.Round) + 1,
                SubmittedDate = submitted.ToDateTime(TimeOnly.MinValue),
                Recipient = recipient,
                NeedByDate = needBy.ToDateTime(TimeOnly.MinValue),
                ContractStartDate = entity.ContractStartDate,
                PlannedSubmitDate = entity.PlannedSubmitDate,
                Name = entity.Name,
                Specification = entity.Specification,
                Brand = entity.Brand,
                Origin = entity.Origin,
                Supplier = entity.Supplier,
                UsageLocation = entity.UsageLocation,
                BoqItemCodes = string.Join(", ", entity.BoqLines.Select(x => x.ProjectBoqLine.ItemCode)),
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
            await CrmConcurrency.SaveChangesAsync(db, ct);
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
        var round = entity.Status == MaterialSampleStatus.Submitted ? entity.Rounds.OrderByDescending(x => x.Round).First() : null;
        if (round is null) throw Error(MaterialSampleCodes.StatusInvalid, "Chỉ ghi kết quả cho phiếu Đã trình chủ đầu tư.");
        var result = Enum.TryParse<MaterialSampleResult>(request.Result?.Trim(), true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw Error(MaterialSampleCodes.ResultInvalid, "Chọn kết quả: Đạt, Đạt có ý kiến hoặc Không đạt.", "result");
        var date = await ParseDateAsync(request.ResultDate, "resultDate", "Nhập ngày chủ đầu tư hoặc tư vấn giám sát trả lời.", ct);
        if (date < DateOnly.FromDateTime(round.SubmittedDate))
            throw Error(MaterialSampleCodes.DateInvalid, "Ngày trả lời không được trước ngày trình.", "resultDate");
        var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        if (comment is null && result != MaterialSampleResult.Passed)
            throw Error(MaterialSampleCodes.FieldRequired, "Nhập ý kiến của chủ đầu tư hoặc tư vấn giám sát.", "comment");
        if (comment?.Length > ResultCommentMax)
            throw Error(MaterialSampleCodes.FieldInvalid, $"Ý kiến tối đa {ResultCommentMax:#,##0} ký tự.", "comment");
        if (request.Confirmation is null || request.Confirmation.Length == 0)
            throw Error(MaterialSampleCodes.FileRequired, "Đính kèm bản xác nhận của chủ đầu tư hoặc tư vấn giám sát.", "confirmation");
        var stored = new List<BusinessDocumentUploadResponse>();
        try
        {
            var file = await StoreAsync(request.Confirmation, stored, "confirmation", ct);
            round.Result = result;
            round.ResultDate = date.ToDateTime(TimeOnly.MinValue);
            round.ResultComment = comment;
            round.ConfirmationFilePath = file.Path;
            round.ConfirmationFileName = file.OriginalFileName;
            round.ConfirmationFileSize = file.FileSize;
            round.ConfirmationContentType = file.ContentType;
            round.ResultRecordedByUserId = userId;
            round.ResultRecordedAt = DateTime.UtcNow;
            entity.Status = result switch
            {
                MaterialSampleResult.Passed => MaterialSampleStatus.Passed,
                MaterialSampleResult.PassedWithComments => MaterialSampleStatus.PassedWithComments,
                _ => MaterialSampleStatus.Failed,
            };
            entity.UpdatedAt = round.ResultRecordedAt.Value;
            await CrmConcurrency.SaveChangesAsync(db, ct);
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

    private void ApplyDetails(MaterialSample entity, MaterialSampleUpsertRequest request)
    {
        entity.Name = Text(request.Name, "name", "Nhập tên vật tư.", NameMax);
        entity.Specification = Text(request.Specification, "specification", "Nhập quy cách.", SpecificationMax);
        entity.Brand = Text(request.Brand, "brand", "Nhập hãng.", BrandMax);
        entity.Origin = Text(request.Origin, "origin", "Nhập xuất xứ.", OriginMax);
        entity.Supplier = Text(request.Supplier, "supplier", "Nhập nhà cung cấp.", SupplierMax);
        entity.UsageLocation = Text(request.UsageLocation, "usageLocation", "Nhập vị trí dùng.", UsageLocationMax);
        entity.ContractStartDate = string.IsNullOrWhiteSpace(request.ContractStartDate)
            ? null
            : ParseDate(request.ContractStartDate, "contractStartDate", "Nhập ngày khởi công theo tiến độ hợp đồng.").ToDateTime(TimeOnly.MinValue);
        entity.PlannedSubmitDate = ParseDate(request.PlannedSubmitDate, "plannedSubmitDate", "Nhập ngày trình theo kế hoạch.").ToDateTime(TimeOnly.MinValue);
    }

    /// <summary>Linked lines that are new must belong to the approved BOQ in force; lines already linked stay when the BOQ moves on.</summary>
    private async Task ApplyBoqLinesAsync(MaterialSample entity, List<int>? requested, CancellationToken ct)
    {
        // A request that sends no list leaves the linked lines alone; an empty list clears them.
        if (requested is null) return;
        var ids = requested.Distinct().ToList();
        if (ids.Count != requested.Count)
            throw Error(MaterialSampleCodes.BoqLineInvalid, "Mỗi dòng BOQ chỉ chọn một lần.", "boqLineIds");
        if (ids.Count > MaxBoqLines)
            throw Error(MaterialSampleCodes.BoqLineInvalid, $"Mỗi phiếu gắn tối đa {MaxBoqLines} dòng BOQ.", "boqLineIds");
        var linked = entity.BoqLines.Select(x => x.ProjectBoqLineId).ToHashSet();
        var added = ids.Where(x => !linked.Contains(x)).ToList();
        if (added.Count > 0)
        {
            var revisionId = await BoqLineage.CurrentApprovedRevisionIdAsync(db, entity.OperationalProjectId, ct);
            var valid = revisionId is null ? 0 : await db.ProjectBoqLines.AsNoTracking()
                .CountAsync(x => added.Contains(x.Id) && x.ProjectBoqRevisionId == revisionId, ct);
            if (valid != added.Count)
                throw Error(MaterialSampleCodes.BoqLineInvalid, "Chỉ gắn được dòng của BOQ thi công đã duyệt hiện hành của dự án.", "boqLineIds");
        }
        foreach (var line in entity.BoqLines.Where(x => !ids.Contains(x.ProjectBoqLineId)).ToList()) entity.BoqLines.Remove(line);
        foreach (var lineId in added) entity.BoqLines.Add(new MaterialSampleBoqLine { ProjectBoqLineId = lineId });
    }

    private async Task AddWithNextNumberAsync(MaterialSample entity, CancellationToken ct)
    {
        // Two creates at once can pick the same number; the unique index stops the second, which retries once.
        for (var attempt = 0; ; attempt++)
        {
            entity.Number = (await db.MaterialSamples.Where(x => x.OperationalProjectId == entity.OperationalProjectId)
                .MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
            db.MaterialSamples.Add(entity);
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException exception) when (IsNumberCollision(exception))
            {
                db.Entry(entity).State = EntityState.Detached;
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
        var entity = await db.MaterialSamples.Include(x => x.BoqLines).ThenInclude(x => x.ProjectBoqLine)
            .Include(x => x.Rounds)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is not null) CrmConcurrency.Apply(db, entity, rowVersion);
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

    private IQueryable<MaterialSample> Query() => db.MaterialSamples
        .Include(x => x.CreatedBy)
        .Include(x => x.BoqLines).ThenInclude(x => x.ProjectBoqLine)
        .Include(x => x.Rounds).ThenInclude(x => x.SubmittedBy)
        .Include(x => x.Rounds).ThenInclude(x => x.ResultRecordedBy)
        .Include(x => x.Rounds).ThenInclude(x => x.Files)
        .AsSplitQuery();

    private static MaterialSampleResponse Map(MaterialSample x, DateTime today) => new(
        x.Id, x.OperationalProjectId, x.Number, Code(x.Number), x.Name, x.Specification, x.Brand, x.Origin, x.Supplier,
        x.UsageLocation, ToDateOnly(x.ContractStartDate), ToDateOnly(x.PlannedSubmitDate), ToDateOnly(x.NeedByDate),
        x.Status.ToString(), LateDays(x.Status, x.NeedByDate, today), DaysUntilReply(x.Status, x.NeedByDate, today),
        x.CancelReason, UtcOrNull(x.CancelledAt), x.CreatedByUserId, Name(x.CreatedBy), Utc(x.CreatedAt), Utc(x.UpdatedAt),
        CrmConcurrency.Encode(x.RowVersion),
        x.BoqLines.Select(l => new MaterialSampleBoqLineResponse(l.ProjectBoqLineId, l.ProjectBoqLine.ItemCode,
            l.ProjectBoqLine.Description, l.ProjectBoqLine.Unit)).OrderBy(l => l.ItemCode, StringComparer.Ordinal).ToList(),
        x.Rounds.OrderBy(r => r.Round).Select(r => new MaterialSampleRoundResponse(
            r.Id, r.Round, DateOnly.FromDateTime(r.SubmittedDate), r.Recipient.ToString(), DateOnly.FromDateTime(r.NeedByDate),
            r.Name, r.Specification, r.Brand, r.Origin, r.Supplier, r.UsageLocation, r.BoqItemCodes, r.Result?.ToString(),
            ToDateOnly(r.ResultDate), r.ResultComment, Name(r.SubmittedBy), r.ResultRecordedBy is null ? null : Name(r.ResultRecordedBy),
            UtcOrNull(r.ResultRecordedAt),
            r.Files.OrderBy(f => f.Id).Select(f => new MaterialSampleFileResponse(f.Id, f.FileName, f.FileSize, f.ContentType)).ToList(),
            r.ConfirmationFileName is null
                ? null
                : new MaterialSampleConfirmationResponse(r.ConfirmationFileName, r.ConfirmationFileSize ?? 0, r.ConfirmationContentType))).ToList());

    /// <summary>The number as NICON writes it: MV-01, MV-02… MV-100.</summary>
    public static string Code(int number) => $"MV-{number:00}";

    private static DateOnly? ToDateOnly(DateTime? value) => value is { } date ? DateOnly.FromDateTime(date) : null;
    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static DateTime? UtcOrNull(DateTime? value) => value.HasValue ? Utc(value.Value) : null;
    private static MaterialSampleException Error(string code, string message, string? field = null) => new(code, message, field);
}
