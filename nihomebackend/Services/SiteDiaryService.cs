using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.Services;

/// <summary>
/// Slice-1 implementation of <see cref="ISiteDiaryService"/> for the
/// NIH-142 daily site diary. Enforces the one-per-day-per-project rule,
/// the Draft → Submitted → Confirmed transitions and locks edits when a
/// diary is out of Draft. A diary in any status is archived and can be restored (010-platform FR-022);
/// only an archived one can be deleted for good.
/// </summary>
public partial class SiteDiaryService(
    AppDbContext db,
    ILogger<SiteDiaryService> logger,
    ILockedRecordPdfService? lockedPdfs = null,
    IGoogleDriveSettingsStore? driveSettings = null,
    IProjectDocumentService? projectDocuments = null,
    IProjectDocumentStorageService? documentStorage = null,
    SiteSettingsService? siteSettings = null,
    IProjectDocumentStagingService? documentStaging = null) : ISiteDiaryService
{
    private const int MaxPageSize = 200;
    private const int MaxBulkArchive = 100;
    internal const string WeatherCategory = "diary_weather";

    public const string HandoverRequiredCode = "SITE_DIARY_HANDOVER_REQUIRED";
    public const string DateTakenCode = "SITE_DIARY_DATE_TAKEN";
    public const string ArchiveReasonCode = "SITE_DIARY_ARCHIVE_REASON_INVALID";
    public const string AlreadyArchivedCode = "SITE_DIARY_ALREADY_ARCHIVED";
    public const string RestoreExpiredCode = "SITE_DIARY_RESTORE_EXPIRED";
    public const string RestoreDateTakenCode = "SITE_DIARY_RESTORE_DATE_TAKEN";
    public const string NotArchivedCode = "SITE_DIARY_NOT_ARCHIVED";
    public const string LockedNeedsConfirmCode = "SITE_DIARY_LOCKED_NEEDS_CONFIRM";
    public const string DeletionPlanChangedCode = "SITE_DIARY_DELETION_PLAN_CHANGED";
    private const int MinArchiveReason = 3;
    private const int MaxArchiveReason = 500;
    private const string RestoreDateTakenMessage =
        "Ngày này đã có nhật ký khác đang dùng. Lưu trữ nhật ký đó trước, rồi khôi phục.";
    private const string DateTakenMessage = "Dự án đã có nhật ký cho ngày này. Mở nhật ký đó để sửa, hoặc chọn ngày khác.";

    private const string HandoverRequiredMessage =
        "Dự án chưa có biên bản giao nhận mặt bằng (BB-04) nên chưa mở được nhật ký công trường. "
        + "Gắn BB-04 trong mục Điều kiện khởi công của dự án.";

    public async Task<SiteDiaryListResponse> ListAsync(SiteDiaryListParams p, CancellationToken ct = default,
        IReadOnlySet<int>? accessibleProjectIds = null)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 50 : p.PageSize, 1, MaxPageSize);

        var q = db.SiteDiaries
            .AsNoTracking()
            .Include(d => d.DesignProject)
            .Include(d => d.OperationalProject)
            .Include(d => d.SubmittedBy)
            .Include(d => d.ConfirmedBy)
            .Include(d => d.ArchivedBy)
            .Where(d => (d.ArchivedAt != null) == p.Archived);

        if (accessibleProjectIds is not null) q = q.Where(d => accessibleProjectIds.Contains(d.OperationalProjectId));
        if (p.OperationalProjectId.HasValue) q = q.Where(d => d.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) q = q.Where(d => d.DesignProjectId == p.DesignProjectId.Value);
        if (!string.IsNullOrWhiteSpace(p.WeatherCode))
        {
            var code = p.WeatherCode.Trim();
            q = q.Where(d => d.WeatherCode == code);
        }
        if (!string.IsNullOrWhiteSpace(p.Status))
        {
            var statuses = p.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<SiteDiaryStatus>(s, true, out var v) ? (SiteDiaryStatus?)v : null)
                .Where(v => v.HasValue)
                .Select(v => v!.Value)
                .ToList();
            if (statuses.Count > 0) q = q.Where(d => statuses.Contains(d.Status));
        }
        if (p.DateFrom.HasValue) q = q.Where(d => d.DiaryDate >= p.DateFrom.Value);
        if (p.DateTo.HasValue) q = q.Where(d => d.DiaryDate <= p.DateTo.Value);
        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            q = q.Where(d => EF.Functions.Like(d.WorkPerformed, $"%{term}%")
                          || (d.Incidents != null && EF.Functions.Like(d.Incidents, $"%{term}%"))
                          || (d.MaterialsReceived != null && EF.Functions.Like(d.MaterialsReceived, $"%{term}%")));
        }

        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderByDescending(d => d.DiaryDate)
            .ThenByDescending(d => d.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var weatherCodes = rows.Select(r => r.WeatherCode).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
        var weatherLabels = weatherCodes.Count == 0
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : await db.MasterDataOptions.AsNoTracking()
                .Where(m => m.Category == WeatherCategory && weatherCodes.Contains(m.Code))
                .ToDictionaryAsync(m => m.Code, m => m.Name, StringComparer.OrdinalIgnoreCase, ct);

        // Per-status roll-up on the project-scoped set only — dropping
        // the status/date/search filters so the header pills track the
        // whole project workload, not the current filter view.
        var scope = db.SiteDiaries.AsNoTracking().Where(d => (d.ArchivedAt != null) == p.Archived);
        if (accessibleProjectIds is not null) scope = scope.Where(d => accessibleProjectIds.Contains(d.OperationalProjectId));
        if (p.OperationalProjectId.HasValue) scope = scope.Where(d => d.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) scope = scope.Where(d => d.DesignProjectId == p.DesignProjectId.Value);
        var statusCounts = await scope
            .GroupBy(d => d.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status.ToString(), x => x.Count, ct);

        return new SiteDiaryListResponse
        {
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = rows.Select(r => Map(r, weatherLabels)).ToList(),
            StatusCounts = statusCounts,
        };
    }

    public async Task<SiteDiaryResponse?> GetAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.SiteDiaries
            .AsNoTracking()
            .Include(d => d.DesignProject)
            .Include(d => d.OperationalProject)
            .Include(d => d.SubmittedBy)
            .Include(d => d.ConfirmedBy)
            .Include(d => d.ArchivedBy)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return null;

        var label = string.IsNullOrEmpty(entity.WeatherCode)
            ? null
            : await db.MasterDataOptions.AsNoTracking()
                .Where(m => m.Category == WeatherCategory && m.Code == entity.WeatherCode)
                .Select(m => m.Name)
                .FirstOrDefaultAsync(ct);
        var lookup = label is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [entity.WeatherCode] = label };
        var response = Map(entity, lookup);
        var photos = await PhotoResponses(db.SiteDiaryPhotos.Where(x => x.SiteDiaryId == id)).ToListAsync(ct);
        response.Photos = photos.Select(x => x.Photo).ToList();
        return response;
    }

    public async Task<SiteDiaryResponse> CreateAsync(CreateSiteDiaryRequest request, int callerUserId, CancellationToken ct = default)
    {
        ValidateWritable(request.WeatherCode, request.WorkPerformed,
            request.HeadcountLabor, request.HeadcountEngineers,
            request.HeadcountSupervisors, request.HeadcountSubcontractors);

        var dossier = await ConstructionProjectKey.FindDossierAsync(db, request.DesignProjectId, ct);
        var operationalProjectId = await ConstructionProjectKey.ResolveAsync(db, request.OperationalProjectId, dossier, ct);

        // Site diaries open once the owner handed the site over (BB-04); a project that already writes diaries keeps going.
        if (!await db.SiteDiaries.AnyAsync(d => d.OperationalProjectId == operationalProjectId && d.ArchivedAt == null, ct)
            && !await ConstructionOperationsService.HasActiveSiteHandoverAsync(db, operationalProjectId, ct))
        {
            throw new SiteDiaryOperationException(HandoverRequiredMessage, HandoverRequiredCode);
        }

        await EnsureWeatherCodeValidAsync(request.WeatherCode, ct);

        // One diary per project per calendar day — enforce here plus a
        // unique index at the DB level so a race can't sneak past.
        var duplicate = await db.SiteDiaries.AnyAsync(
            d => d.OperationalProjectId == operationalProjectId && d.DiaryDate == request.DiaryDate &&
                d.ArchivedAt == null, ct);
        if (duplicate)
        {
            throw new SiteDiaryOperationException(DateTakenMessage, DateTakenCode);
        }

        var entity = new SiteDiary
        {
            DesignProjectId = request.DesignProjectId,
            OperationalProjectId = operationalProjectId,
            DiaryDate = request.DiaryDate,
            WeatherCode = request.WeatherCode.Trim(),
            WeatherNote = TrimOrNull(request.WeatherNote),
            HeadcountLabor = request.HeadcountLabor,
            HeadcountEngineers = request.HeadcountEngineers,
            HeadcountSupervisors = request.HeadcountSupervisors,
            HeadcountSubcontractors = request.HeadcountSubcontractors,
            MachinesSummary = TrimOrNull(request.MachinesSummary),
            MaterialsReceived = TrimOrNull(request.MaterialsReceived),
            WorkPerformed = request.WorkPerformed.Trim(),
            Incidents = TrimOrNull(request.Incidents),
            Note = TrimOrNull(request.Note),
            Status = SiteDiaryStatus.Draft,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        db.SiteDiaries.Add(entity);
        await SaveDiaryDateAsync(ct);
        logger.LogInformation("SiteDiary {Id} created on project {ProjectId} for {Date:yyyy-MM-dd}",
            entity.Id, entity.OperationalProjectId, entity.DiaryDate);
        return (await GetAsync(entity.Id, ct))!;
    }

    public async Task<SiteDiaryResponse?> UpdateAsync(int id, UpdateSiteDiaryRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await FindActiveAsync(id, ct);
        if (entity is null) return null;
        if (entity.Status != SiteDiaryStatus.Draft)
        {
            throw new SiteDiaryOperationException(
                "Chỉ chỉnh sửa được nhật ký ở trạng thái Nháp. Mở lại nhật ký trước khi sửa.");
        }

        ValidateWritable(request.WeatherCode, request.WorkPerformed,
            request.HeadcountLabor, request.HeadcountEngineers,
            request.HeadcountSupervisors, request.HeadcountSubcontractors);
        await EnsureWeatherCodeValidAsync(request.WeatherCode, ct);

        if (request.DiaryDate != entity.DiaryDate)
        {
            var duplicate = await ActiveDiaries().AnyAsync(
                d => d.Id != id && d.OperationalProjectId == entity.OperationalProjectId && d.DiaryDate == request.DiaryDate, ct);
            if (duplicate)
            {
                throw new SiteDiaryOperationException(DateTakenMessage, DateTakenCode);
            }
        }

        entity.DiaryDate = request.DiaryDate;
        entity.WeatherCode = request.WeatherCode.Trim();
        entity.WeatherNote = TrimOrNull(request.WeatherNote);
        entity.HeadcountLabor = request.HeadcountLabor;
        entity.HeadcountEngineers = request.HeadcountEngineers;
        entity.HeadcountSupervisors = request.HeadcountSupervisors;
        entity.HeadcountSubcontractors = request.HeadcountSubcontractors;
        entity.MachinesSummary = TrimOrNull(request.MachinesSummary);
        entity.MaterialsReceived = TrimOrNull(request.MaterialsReceived);
        entity.WorkPerformed = request.WorkPerformed.Trim();
        entity.Incidents = TrimOrNull(request.Incidents);
        entity.Note = TrimOrNull(request.Note);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await SaveDiaryDateAsync(ct);
        return await GetAsync(id, ct);
    }

    // Two people saving the same date of one Project at once: the second gets the duplicate-date answer.
    private async Task SaveDiaryDateAsync(CancellationToken ct)
    {
        try
        {
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            throw new SiteDiaryOperationException(DateTakenMessage, DateTakenCode);
        }
    }

    public async Task<SiteDiaryResponse> SubmitAsync(int id, int callerUserId, CancellationToken ct = default)
    {
        var entity = await FindActiveAsync(id, ct)
            ?? throw new SiteDiaryOperationException($"Nhật ký #{id} không tồn tại.");
        if (entity.Status != SiteDiaryStatus.Draft)
        {
            throw new SiteDiaryOperationException("Chỉ gửi được nhật ký từ trạng thái Nháp.");
        }
        entity.Status = SiteDiaryStatus.Submitted;
        entity.SubmittedAt = DateTime.UtcNow;
        entity.SubmittedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("SiteDiary {Id} submitted by user {UserId}", id, callerUserId);
        return (await GetAsync(id, ct))!;
    }

    public async Task<SiteDiaryResponse> ConfirmAsync(int id, int callerUserId, CancellationToken ct = default)
    {
        var entity = await FindActiveAsync(id, ct)
            ?? throw new SiteDiaryOperationException($"Nhật ký #{id} không tồn tại.");
        if (entity.Status != SiteDiaryStatus.Submitted)
        {
            throw new SiteDiaryOperationException("Chỉ xác nhận được nhật ký ở trạng thái Đã gửi.");
        }
        // User guide 4.4: the author of a site record does not approve it, whatever their role.
        if (callerUserId == entity.CreatedByUserId || callerUserId == entity.SubmittedByUserId)
        {
            throw new SiteDiaryOperationException(
                "Người lập hoặc người gửi nhật ký không tự xác nhận được. Nhờ PM khác hoặc Phòng CM xác nhận.",
                "SITE_DIARY_SELF_CONFIRM");
        }
        entity.Status = SiteDiaryStatus.Confirmed;
        entity.ConfirmedAt = DateTime.UtcNow;
        entity.ConfirmedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        using var pdf = lockedPdfs is null ? null : await lockedPdfs.StageAsync(entity, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        pdf?.Keep();
        logger.LogInformation("SiteDiary {Id} confirmed by user {UserId}", id, callerUserId);
        return (await GetAsync(id, ct))!;
    }

    public async Task<SiteDiaryResponse> ReopenAsync(int id, int callerUserId, CancellationToken ct = default)
    {
        var entity = await FindActiveAsync(id, ct)
            ?? throw new SiteDiaryOperationException($"Nhật ký #{id} không tồn tại.");
        if (entity.Status == SiteDiaryStatus.Draft)
        {
            throw new SiteDiaryOperationException("Nhật ký đã ở trạng thái Nháp.");
        }
        // Reopening blows away the confirm/submit stamps so a subsequent
        // resubmit records the fresh reviewer + timestamp.
        entity.Status = SiteDiaryStatus.Draft;
        entity.SubmittedAt = null;
        entity.SubmittedByUserId = null;
        entity.ConfirmedAt = null;
        entity.ConfirmedByUserId = null;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("SiteDiary {Id} reopened by user {UserId}", id, callerUserId);
        return (await GetAsync(id, ct))!;
    }

    private const string LockedNeedsConfirmMessage =
        "Nhật ký đã gửi hoặc đã xác nhận: cần thêm quyền xác nhận nhật ký để lưu trữ hoặc khôi phục.";

    // Submitting locks a diary (MoM 19/11), so moving it needs the same right as reopening it.
    private static bool IsLockedFor(SiteDiary diary, bool hasConfirm) =>
        !hasConfirm && diary.Status != SiteDiaryStatus.Draft;

    public async Task<bool> ArchiveAsync(
        int id, string reason, int callerUserId, bool hasConfirm, CancellationToken ct = default)
    {
        var text = RequireArchiveReason(reason);
        var entity = await db.SiteDiaries.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return false;
        if (entity.ArchivedAt is not null)
            throw new SiteDiaryOperationException("Nhật ký này đã được lưu trữ.", AlreadyArchivedCode);
        if (IsLockedFor(entity, hasConfirm))
            throw new SiteDiaryOperationException(LockedNeedsConfirmMessage, LockedNeedsConfirmCode);
        await MarkArchivedAsync([entity], text, callerUserId, ct);
        return true;
    }

    public async Task<SiteDiaryBulkArchiveResponse> BulkArchiveAsync(
        IReadOnlyList<int> ids, string reason, int callerUserId, bool hasConfirm, CancellationToken ct = default)
    {
        if (ids is null || ids.Count == 0)
            throw new SiteDiaryOperationException("Danh sách nhật ký cần lưu trữ là bắt buộc.");
        if (ids.Count > MaxBulkArchive)
            throw new SiteDiaryOperationException($"Chỉ lưu trữ tối đa {MaxBulkArchive} nhật ký mỗi lần.");
        var text = RequireArchiveReason(reason);

        var distinctIds = ids.Distinct().ToList();
        var rows = await ActiveDiaries().Where(d => distinctIds.Contains(d.Id)).ToListAsync(ct);
        var response = new SiteDiaryBulkArchiveResponse { Requested = distinctIds.Count };
        var found = rows.Select(r => r.Id).ToHashSet();
        foreach (var missing in distinctIds.Where(id => !found.Contains(id)))
        {
            response.Failures.Add(new SiteDiaryBulkArchiveFailure
            {
                Id = missing,
                Message = $"Nhật ký #{missing} không tồn tại hoặc đã được lưu trữ.",
            });
        }
        foreach (var locked in rows.Where(r => IsLockedFor(r, hasConfirm)).ToList())
        {
            rows.Remove(locked);
            response.Failures.Add(new SiteDiaryBulkArchiveFailure
            {
                Id = locked.Id,
                Message = LockedNeedsConfirmMessage,
                Code = LockedNeedsConfirmCode,
            });
        }
        if (rows.Count > 0) await MarkArchivedAsync(rows, text, callerUserId, ct);
        response.ArchivedIds.AddRange(rows.Select(r => r.Id));
        return response;
    }

    public async Task<SiteDiaryResponse?> RestoreAsync(
        int id, int callerUserId, bool hasConfirm, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var entity = await db.SiteDiaries.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return null;
        if (entity.ArchivedAt is null)
            throw new SiteDiaryOperationException("Nhật ký này không nằm trong lưu trữ.", NotArchivedCode);
        if (IsLockedFor(entity, hasConfirm))
            throw new SiteDiaryOperationException(LockedNeedsConfirmMessage, LockedNeedsConfirmCode);
        if (entity.RestoreUntil <= DateTime.UtcNow)
            throw new SiteDiaryOperationException("Đã hết thời hạn khôi phục nhật ký này.", RestoreExpiredCode);
        if (await ActiveDiaries().AnyAsync(d => d.OperationalProjectId == entity.OperationalProjectId &&
                d.DiaryDate == entity.DiaryDate, ct))
            throw new SiteDiaryOperationException(RestoreDateTakenMessage, RestoreDateTakenCode);

        entity.ArchivedAt = null;
        entity.ArchivedByUserId = null;
        entity.ArchiveReason = null;
        entity.RestoreUntil = null;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        try
        {
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            throw new SiteDiaryOperationException(RestoreDateTakenMessage, RestoreDateTakenCode);
        }
        // Read before the commit, so nothing can fail between the restore and its audit entry.
        var restored = await GetAsync(id, ct);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        logger.LogInformation("SiteDiary {Id} restored by user {UserId}", id, callerUserId);
        return restored;
    }

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.SiteDiaries.Include(d => d.OperationalProject).FirstOrDefaultAsync(d => d.Id == id, ct);
        return entity is null ? null : await ImpactAsync(entity, ct);
    }

    public async Task<bool> PurgeAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var entity = await db.SiteDiaries.Include(d => d.OperationalProject).FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return false;
        var impact = await ImpactAsync(entity, ct);
        if (!string.Equals(request.PlanToken?.Trim(), impact.PlanToken, StringComparison.Ordinal))
            throw new DeletionPlanChangedException("Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
        if (!string.Equals(request.Confirmation, impact.RequiredConfirmation, StringComparison.Ordinal))
            throw new SiteDiaryOperationException($"Mã xác nhận không đúng. Vui lòng nhập chính xác '{impact.RequiredConfirmation}'.");

        db.EntityTranslations.RemoveRange(await db.EntityTranslations
            .Where(x => x.EntityType == EntityTypes.SiteDiary && x.EntityId == id).ToListAsync(ct));
        var deletePdfs = lockedPdfs is null
            ? null
            : await lockedPdfs.StageDeleteAsync(nameof(SiteDiary), id, callerUserId, ct);
        var removedPhotos = await RemovePhotosAsync(id, null, callerUserId, ct);
        db.SiteDiaries.Remove(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        deletePdfs?.Invoke();
        DeleteLocalPhotoCopies(removedPhotos);
        logger.LogInformation("SiteDiary {Id} permanently deleted", id);
        return true;
    }

    // An archived diary takes no edit or workflow step, and the answer says why.
    private async Task<SiteDiary?> FindActiveAsync(int id, CancellationToken ct)
    {
        var entity = await db.SiteDiaries.FirstOrDefaultAsync(d => d.Id == id, ct);
        return entity?.ArchivedAt is null
            ? entity
            : throw new SiteDiaryOperationException(
                "Nhật ký này đã được lưu trữ. Khôi phục trước khi thao tác tiếp.", AlreadyArchivedCode);
    }

    private IQueryable<SiteDiary> ActiveDiaries() => db.SiteDiaries.Where(d => d.ArchivedAt == null);

    private async Task<DeletionImpactResponse> ImpactAsync(SiteDiary entity, CancellationToken ct) =>
        entity.ArchivedAt is null
            ? throw new SiteDiaryOperationException(
                "Chỉ xoá vĩnh viễn được nhật ký đã lưu trữ. Hãy lưu trữ nhật ký trước.", NotArchivedCode)
            : await DeletionImpactPlanner.ForSiteDiaryAsync(db, entity, driveSettings, ct);

    private async Task MarkArchivedAsync(
        IReadOnlyCollection<SiteDiary> rows, string reason, int callerUserId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var restoreUntil = now.AddDays(await SiteSettingsService.GetArchiveRetentionDaysAsync(db, ct));
        foreach (var row in rows)
        {
            row.ArchivedAt = now;
            row.ArchivedByUserId = callerUserId;
            row.ArchiveReason = reason;
            row.RestoreUntil = restoreUntil;
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("SiteDiary archived ({Ids}) by user {UserId}",
            string.Join(",", rows.Select(r => r.Id)), callerUserId);
    }

    private static string RequireArchiveReason(string? reason)
    {
        var text = reason?.Trim() ?? string.Empty;
        return text.Length is >= MinArchiveReason and <= MaxArchiveReason
            ? text
            : throw new SiteDiaryOperationException(
                $"Ghi lý do lưu trữ, từ {MinArchiveReason} đến {MaxArchiveReason} ký tự.", ArchiveReasonCode);
    }

    private async Task<IDbContextTransaction?> BeginSerializableAsync(CancellationToken ct) =>
        db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

    // ------------------------------ Helpers ---------------------------------

    private static void ValidateWritable(
        string weather, string workPerformed,
        int labor, int engineers, int supervisors, int subs)
    {
        if (string.IsNullOrWhiteSpace(weather))
        {
            throw new SiteDiaryOperationException("Thời tiết là bắt buộc.");
        }
        if (string.IsNullOrWhiteSpace(workPerformed))
        {
            throw new SiteDiaryOperationException("Nội dung công việc thực hiện là bắt buộc.");
        }
        // Sanity — daily crew counts can't go negative. Not enforcing an
        // upper bound; a mega-project can have thousands on site.
        if (labor < 0 || engineers < 0 || supervisors < 0 || subs < 0)
        {
            throw new SiteDiaryOperationException("Số nhân sự không được âm.");
        }
    }

    private async Task EnsureWeatherCodeValidAsync(string code, CancellationToken ct)
    {
        var exists = await db.MasterDataOptions
            .AnyAsync(m => m.Category == WeatherCategory && m.Code == code.Trim() && m.IsActive, ct);
        if (!exists)
        {
            throw new SiteDiaryOperationException(
                $"Mã thời tiết '{code}' không hợp lệ.");
        }
    }

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static SiteDiaryResponse Map(SiteDiary d, IReadOnlyDictionary<string, string> weatherLabels) => new()
    {
        Id = d.Id,
        OperationalProjectId = d.OperationalProjectId,
        OperationalProjectCode = d.OperationalProject?.Code,
        OperationalProjectName = d.OperationalProject?.Name,
        DesignProjectId = d.DesignProjectId,
        DesignProjectCode = d.DesignProject?.ProjectCode,
        DesignProjectName = d.DesignProject?.Name,
        DiaryDate = d.DiaryDate,
        WeatherCode = d.WeatherCode,
        WeatherLabel = weatherLabels.TryGetValue(d.WeatherCode, out var l) ? l : null,
        WeatherNote = d.WeatherNote,
        HeadcountLabor = d.HeadcountLabor,
        HeadcountEngineers = d.HeadcountEngineers,
        HeadcountSupervisors = d.HeadcountSupervisors,
        HeadcountSubcontractors = d.HeadcountSubcontractors,
        HeadcountTotal = d.HeadcountLabor + d.HeadcountEngineers + d.HeadcountSupervisors + d.HeadcountSubcontractors,
        MachinesSummary = d.MachinesSummary,
        MaterialsReceived = d.MaterialsReceived,
        WorkPerformed = d.WorkPerformed,
        Incidents = d.Incidents,
        Note = d.Note,
        Status = d.Status.ToString(),
        SubmittedAt = d.SubmittedAt,
        SubmittedByUserId = d.SubmittedByUserId,
        CreatedByUserId = d.CreatedByUserId,
        SubmittedByName = d.SubmittedBy?.FullName,
        ConfirmedAt = d.ConfirmedAt,
        ConfirmedByUserId = d.ConfirmedByUserId,
        ConfirmedByName = d.ConfirmedBy?.FullName,
        CreatedAt = d.CreatedAt,
        UpdatedAt = d.UpdatedAt,
        ArchivedAt = d.ArchivedAt,
        ArchivedByName = d.ArchivedBy?.FullName,
        ArchiveReason = d.ArchiveReason,
        RestoreUntil = d.RestoreUntil,
    };
}
