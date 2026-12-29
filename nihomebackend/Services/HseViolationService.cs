using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class HseViolationService(
    AppDbContext db,
    ILockedRecordPdfService? lockedPdfs = null,
    INotificationService? notifications = null,
    ILogger<HseViolationService>? logger = null,
    IHseIncidentAlerts? alerts = null)
    : IHseViolationService
{
    public const string IncompleteRemediationCode = "HSE_REMEDIATION_INCOMPLETE";
    public const string CloseEvidenceRequiredCode = "HSE_CLOSE_EVIDENCE_REQUIRED";
    public const string ReopenStatusCode = "HSE_REOPEN_STATUS";
    public const string IncidentKindRequiredCode = "HSE_INCIDENT_KIND";
    public const string IncidentCauseRequiredCode = "HSE_INCIDENT_CAUSE_REQUIRED";
    public const string DeclarationsPendingCode = "HSE_DECLARATIONS_PENDING";
    public const string DeclarationInvalidCode = "HSE_DECLARATION_INVALID";
    public const string ExemptionByManagerCode = "HSE_EXEMPTION_PM_ONLY";
    private const string RejectedFixTemplate = "construction.hse.remediation-rejected";

    public async Task<HseViolationListResponse> ListAsync(
        int projectId,
        HseViolationListParams parameters,
        bool includeSensitive,
        CancellationToken ct = default)
    {
        var query = BaseQuery().Where(item => item.OperationalProjectId == projectId && (item.ArchivedAt != null) == parameters.Archived);
        if (!string.IsNullOrWhiteSpace(parameters.Status))
        {
            var statuses = ParseList<HseViolationStatus>(parameters.Status);
            if (statuses.Count > 0) query = query.Where(item => statuses.Contains(item.Status));
        }
        if (!string.IsNullOrWhiteSpace(parameters.Severity))
        {
            var severities = ParseList<HseViolationSeverity>(parameters.Severity);
            if (severities.Count > 0) query = query.Where(item => severities.Contains(item.Severity));
        }
        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var search = parameters.Search.Trim();
            query = query.Where(item => EF.Functions.Like(item.Code, $"%{search}%") ||
                EF.Functions.Like(item.Description, $"%{search}%") ||
                EF.Functions.Like(item.Location, $"%{search}%") ||
                EF.Functions.Like(item.Category, $"%{search}%"));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(item => item.OccurredAt)
            .ThenByDescending(item => item.Id)
            .Skip((parameters.Page - 1) * parameters.PageSize)
            .Take(parameters.PageSize)
            .ToListAsync(ct);
        var statusCounts = await db.HseViolations.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && (item.ArchivedAt != null) == parameters.Archived)
            .GroupBy(item => item.Status)
            .Select(group => new { Status = group.Key.ToString(), Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, ct);
        return new HseViolationListResponse
        {
            Total = total,
            Page = parameters.Page,
            PageSize = parameters.PageSize,
            Items = rows.Select(item => Map(item, includeSensitive)).ToList(),
            StatusCounts = statusCounts,
        };
    }

    public async Task<HseViolationResponse?> GetAsync(
        int projectId,
        int id,
        bool includeSensitive,
        CancellationToken ct = default)
    {
        var entity = await BaseQuery().SingleOrDefaultAsync(item =>
            item.OperationalProjectId == projectId && item.Id == id, ct);
        return entity is null ? null : Map(entity, includeSensitive);
    }

    public async Task<HseViolationResponse> CreateAsync(
        int projectId,
        CreateHseViolationRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        await DefaultResponsibleUserAsync(projectId, request, callerUserId, ct);
        await ValidateProjectAndFieldsAsync(projectId, request, ct);
        var offlineClientId = request.OfflineClientId.Trim();
        if (await db.HseViolations.AnyAsync(item =>
            item.OperationalProjectId == projectId && item.OfflineClientId == offlineClientId, ct))
            throw new HseViolationOperationException("Mã bản ghi ngoại tuyến đã được sử dụng trong dự án này.");

        var now = DateTime.UtcNow;
        var entity = new HseViolation
        {
            OperationalProjectId = projectId,
            Code = await AllocateCodeAsync(projectId, ct),
            OfflineClientId = offlineClientId,
            Status = HseViolationStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        ApplyFields(entity, request);
        entity.Events.Add(NewEvent(entity, HseViolationEventType.Created, null, HseViolationStatus.Draft, null, callerUserId, now));
        ReportIfSerious(entity, callerUserId, now);
        db.HseViolations.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await AlertOnNewKindsAsync(entity, HseIncidentKinds.None);
        return (await GetAsync(projectId, entity.Id, true, ct))!;
    }

    public async Task<HseViolationResponse?> UpdateAsync(
        int projectId,
        int id,
        UpdateHseViolationRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await db.HseViolations.SingleOrDefaultAsync(item =>
            item.OperationalProjectId == projectId && item.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (entity.Status != HseViolationStatus.Draft)
            throw new HseViolationOperationException("Chỉ được chỉnh sửa vi phạm HSE ở trạng thái Nháp.");
        await DefaultResponsibleUserAsync(projectId, request, callerUserId, ct);
        await ValidateProjectAndFieldsAsync(projectId, request, ct);
        if (!string.Equals(entity.OfflineClientId, request.OfflineClientId.Trim(), StringComparison.Ordinal))
            throw new HseViolationOperationException("Không được thay đổi mã bản ghi ngoại tuyến.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var kindsBefore = entity.IncidentKinds;
        ApplyFields(entity, request);
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        ReportIfSerious(entity, callerUserId, entity.UpdatedAt);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await AlertOnNewKindsAsync(entity, kindsBefore);
        return await GetAsync(projectId, id, true, ct);
    }

    public async Task<HseViolationResponse?> TransitionAsync(
        int projectId,
        int id,
        HseViolationStatus next,
        TransitionHseViolationRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await db.HseViolations.Include(item => item.Events)
            .Include(item => item.Evidences).ThenInclude(file => file.ProjectDocument)
            .Include(item => item.Declarations)
            .SingleOrDefaultAsync(item => item.OperationalProjectId == projectId && item.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (entity.Status == next) return await GetAsync(projectId, id, true, ct);
        EnsureTransitionAllowed(entity.Status, next, request.Reason);
        if ((next is HseViolationStatus.Confirmed or HseViolationStatus.Rejected) &&
            (entity.CreatedByUserId == callerUserId || entity.ReportedByUserId == callerUserId))
            throw new HseViolationOperationException(
                "Người lập hoặc gửi vi phạm HSE không được tự xác nhận hay từ chối. Hãy nhờ người khác có quyền kiểm tra hồ sơ này.",
                HseViolationOperationException.IndependentReviewRequiredCode);
        if (entity.IsSerious && next is HseViolationStatus.Remediated or HseViolationStatus.Closed)
            entity.IncidentCause = TrimOrNull(request.IncidentCause) ?? entity.IncidentCause;
        var reason = next == HseViolationStatus.Closed ? CheckClose(entity, request, callerUserId) : request.Reason;
        CrmConcurrency.Apply(db, entity, request.RowVersion);

        if (next == HseViolationStatus.Remediated)
        {
            var note = TrimOrNull(request.RemediationNote) ?? entity.RemediationNote;
            var ownerId = request.RemediationOwnerUserId ?? entity.RemediationOwnerUserId;
            if (!ownerId.HasValue || string.IsNullOrWhiteSpace(note))
                throw new HseViolationOperationException("Người phụ trách và ghi chú khắc phục là bắt buộc khi xác nhận đã khắc phục.");
            await ValidateProjectUserAsync(projectId, ownerId.Value, "Người phụ trách khắc phục", ct);
            entity.RemediationOwnerUserId = ownerId;
            entity.RemediationNote = note;
            entity.RemediationDeadline = request.RemediationDeadline ?? entity.RemediationDeadline;
        }

        var now = DateTime.UtcNow;
        var from = entity.Status;
        entity.Status = next;
        entity.DecisionReason = next is HseViolationStatus.Rejected or HseViolationStatus.Cancelled
            ? request.Reason!.Trim()
            : null;
        if (next == HseViolationStatus.Reported)
        {
            entity.ReportedAt = now;
            entity.ReportedByUserId = callerUserId;
        }
        if (next == HseViolationStatus.Confirmed)
        {
            entity.ConfirmedAt = now;
            entity.ConfirmedByUserId = callerUserId;
        }
        if (next == HseViolationStatus.Closed)
        {
            entity.ClosedAt = now;
            entity.ClosedByUserId = callerUserId;
        }
        entity.UpdatedAt = now;
        entity.UpdatedByUserId = callerUserId;
        entity.Events.Add(NewEvent(entity, HseViolationEventType.Transition, from, next, reason, callerUserId, now));
        await SaveWithLockedCopyAsync(entity, callerUserId, ct);
        return await GetAsync(projectId, id, true, ct);
    }

    public async Task<HseViolationResponse?> ReopenAsync(
        int projectId,
        int id,
        TransitionHseViolationRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await db.HseViolations.SingleOrDefaultAsync(item =>
            item.OperationalProjectId == projectId && item.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (entity.Status != HseViolationStatus.Remediated)
            throw new HseViolationOperationException(
                "Chỉ báo khắc phục chưa đạt khi vi phạm đang ở trạng thái Đã khắc phục. Tải lại trang để xem trạng thái mới.",
                ReopenStatusCode);
        var reason = TrimOrNull(request.Reason);
        if (reason is not { Length: >= 3 })
            throw new HseViolationOperationException("Lý do khắc phục chưa đạt phải từ 3 đến 2000 ký tự.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);

        var now = DateTime.UtcNow;
        entity.Status = HseViolationStatus.Confirmed;
        entity.RemediationNote = null;
        entity.RemediationRound++;
        entity.UpdatedAt = now;
        entity.UpdatedByUserId = callerUserId;
        entity.Events.Add(NewEvent(entity, HseViolationEventType.Transition, HseViolationStatus.Remediated,
            HseViolationStatus.Confirmed, reason, callerUserId, now));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyRejectedFixAsync(entity, reason);
        return await GetAsync(projectId, id, true, ct);
    }

    private async Task NotifyRejectedFixAsync(HseViolation entity, string reason)
    {
        if (notifications is null || entity.RemediationOwnerUserId is not int ownerId) return;
        try
        {
            await notifications.NotifyFromTemplateAsync(ownerId, RejectedFixTemplate, new Dictionary<string, string>
            {
                ["hseCode"] = entity.Code,
                ["reason"] = reason,
            }, nameof(HseViolation), entity.Id,
                $"/admin/construction/hse?projectId={entity.OperationalProjectId}&violationId={entity.Id}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The rejection is saved; a failed notification must not undo it.
            logger?.LogWarning(exception, "HSE violation {ViolationId} notification {Template} failed.", entity.Id, RejectedFixTemplate);
        }
    }

    /// <summary>Checks a close and returns the reason its history line keeps.</summary>
    private static string? CheckClose(HseViolation entity, TransitionHseViolationRequest request, int callerUserId)
    {
        if (CloseExcludedUserIds(entity).Contains(callerUserId))
            throw new HseViolationOperationException(
                "Người lập, người gửi, người khắc phục và người ghi đã khắc phục không được tự đóng. Hãy nhờ người khác có quyền đóng hồ sơ này.",
                HseViolationOperationException.IndependentReviewRequiredCode);
        CheckClosedRecord(entity);
        // A serious incident also needs photos of the scene, not video; one reason covers whichever file is missing.
        var proven = entity.Evidences.Any(file => file.Kind == HseEvidenceKind.Remediation && file.Round == entity.RemediationRound) &&
            (!entity.IsSerious || entity.Evidences.Any(file => file.Kind == HseEvidenceKind.Violation &&
                file.ProjectDocument.ContentType.StartsWith("image/", StringComparison.Ordinal)));
        if (proven) return request.Reason;
        var noEvidence = TrimOrNull(request.NoEvidenceReason);
        if (noEvidence is not { Length: >= 3 and <= 500 })
            throw new HseViolationOperationException(
                entity.IsSerious
                    ? "Chưa đủ ảnh hiện trường và tệp chứng minh đã khắc phục. Nhập lý do từ 3 đến 500 ký tự để đóng."
                    : "Chưa có tệp chứng minh đã khắc phục. Nhập lý do từ 3 đến 500 ký tự để đóng.", CloseEvidenceRequiredCode);
        return noEvidence;
    }

    /// <summary>What a closed record must still hold, at the close and after every correction of it.</summary>
    private static void CheckClosedRecord(HseViolation entity)
    {
        if (entity.RemediationOwnerUserId is null || string.IsNullOrWhiteSpace(entity.RemediationNote))
            throw new HseViolationOperationException(
                "Hồ sơ thiếu người khắc phục hoặc ghi chú khắc phục. Đính chính để bổ sung.", IncompleteRemediationCode);
        if (!entity.IsSerious) return;
        if (string.IsNullOrWhiteSpace(entity.IncidentCause))
            throw new HseViolationOperationException("Nhập nguyên nhân sự cố trước khi đóng.", IncidentCauseRequiredCode);
        if (HseIncidentRules.PendingDuties(entity).Count > 0)
            throw new HseViolationOperationException(
                "Còn việc khai báo hoặc biên bản điều tra chưa ghi. Ghi đủ, hoặc Giám đốc dự án (PM) ghi lý do không thuộc diện.",
                DeclarationsPendingCode);
    }

    /// <summary>Who did or asked for the work, so may not close it. A later correction does not free them.</summary>
    private static List<int> CloseExcludedUserIds(HseViolation entity)
    {
        var fix = entity.Events
            .Where(entry => entry.Type == HseViolationEventType.Transition && entry.ToStatus == HseViolationStatus.Remediated)
            .OrderBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id)
            .LastOrDefault();
        return new int?[]
        {
            entity.CreatedByUserId,
            entity.ReportedByUserId,
            entity.RemediationOwnerUserId,
            fix?.CreatedByUserId,
            fix is null ? null : SnapshotOwner(fix.SnapshotJson),
        }.OfType<int>().Distinct().ToList();
    }

    private static int? SnapshotOwner(string snapshotJson)
    {
        using var snapshot = JsonDocument.Parse(snapshotJson);
        return snapshot.RootElement.TryGetProperty(nameof(HseViolation.RemediationOwnerUserId), out var owner) &&
            owner.ValueKind == JsonValueKind.Number ? owner.GetInt32() : null;
    }

    public async Task<HseViolationResponse?> CorrectAsync(
        int projectId,
        int id,
        CorrectHseViolationRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await db.HseViolations.Include(item => item.Declarations).Include(item => item.Evidences)
            .SingleOrDefaultAsync(item => item.OperationalProjectId == projectId && item.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (entity.Status is not (HseViolationStatus.Confirmed or HseViolationStatus.Remediated or HseViolationStatus.Closed))
            throw new HseViolationOperationException("Chỉ được lập điều chỉnh chính thức sau khi vi phạm đã được xác nhận.");
        await DefaultResponsibleUserAsync(projectId, request, callerUserId, ct);
        await ValidateProjectAndFieldsAsync(projectId, request, ct);
        if (!string.Equals(entity.OfflineClientId, request.OfflineClientId.Trim(), StringComparison.Ordinal))
            throw new HseViolationOperationException("Không được thay đổi mã bản ghi ngoại tuyến.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var kindsBefore = entity.IncidentKinds;
        ApplyFields(entity, request);
        if (entity.Status == HseViolationStatus.Closed) CheckClosedRecord(entity);
        var now = DateTime.UtcNow;
        entity.UpdatedAt = now;
        entity.UpdatedByUserId = callerUserId;
        entity.Events.Add(NewEvent(entity, HseViolationEventType.Correction, entity.Status, entity.Status, request.Reason.Trim(), callerUserId, now));
        await SaveWithLockedCopyAsync(entity, callerUserId, ct);
        await AlertOnNewKindsAsync(entity, kindsBefore);
        return await GetAsync(projectId, id, true, ct);
    }

    public async Task<HseViolationResponse?> ResendAlertAsync(int projectId, int id, CancellationToken ct = default)
    {
        var entity = await db.HseViolations.SingleOrDefaultAsync(item =>
            item.OperationalProjectId == projectId && item.Id == id, ct);
        if (entity is null) return null;
        EnsureOpenIncident(entity);
        if (alerts is not null) await alerts.SendAsync(entity);
        return await GetAsync(projectId, id, true, ct);
    }

    public async Task<HseViolationResponse?> RecordDeclarationAsync(
        int projectId,
        int id,
        RecordHseDeclarationRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await db.HseViolations.Include(item => item.Declarations).Include(item => item.OperationalProject)
            .SingleOrDefaultAsync(item => item.OperationalProjectId == projectId && item.Id == id, ct);
        if (entity is null) return null;
        EnsureOpenIncident(entity);
        if (!Enum.TryParse<HseIncidentDuty>(request.Duty, true, out var duty) ||
            !HseIncidentRules.RequiredDuties(entity.IncidentKinds, entity.SeriouslyInjuredCount).Contains(duty))
            throw new HseViolationOperationException("Hồ sơ này không có việc khai báo đã chọn. Tải lại trang.", DeclarationInvalidCode);

        var exemption = TrimOrNull(request.ExemptionReason);
        var declaredBy = TrimOrNull(request.DeclaredBy);
        var agency = TrimOrNull(request.ReceivingAgency);
        var declaredAt = request.DeclaredAt?.ToUniversalTime();
        if (exemption is not null)
        {
            if (entity.OperationalProject.ProjectManagerUserId != callerUserId)
                throw new HseViolationOperationException(
                    "Chỉ Giám đốc dự án (PM) của dự án được ghi lý do không thuộc diện khai báo.", ExemptionByManagerCode);
            if (exemption.Length < 3)
                throw new HseViolationOperationException("Lý do không thuộc diện phải từ 3 đến 2000 ký tự.", DeclarationInvalidCode);
            (declaredBy, agency, declaredAt) = (null, null, null);
        }
        else if (duty == HseIncidentDuty.InvestigationMinutes)
        {
            throw new HseViolationOperationException("Biên bản điều tra được ghi bằng cách tải tệp lên.", DeclarationInvalidCode);
        }
        else if (declaredBy is null || agency is null || declaredAt is null ||
            declaredAt < entity.OccurredAt || declaredAt > DateTime.UtcNow.AddMinutes(5))
        {
            throw new HseViolationOperationException(
                "Nhập bên khai báo, cơ quan nhận và thời điểm khai báo (từ lúc xảy ra đến hiện tại).", DeclarationInvalidCode);
        }

        var now = DateTime.UtcNow;
        var row = entity.Declarations.SingleOrDefault(item => item.Duty == duty);
        if (row is null) entity.Declarations.Add(row = new HseIncidentDeclaration { Duty = duty });
        row.DeclaredBy = declaredBy;
        row.ReceivingAgency = agency;
        row.DeclaredAt = declaredAt;
        row.ExemptionReason = exemption;
        row.CreatedByUserId = callerUserId;
        row.CreatedAt = now;
        entity.UpdatedAt = now;
        entity.UpdatedByUserId = callerUserId;
        // The row holds the latest entry only, so the history line keeps what was entered each time.
        var summary = exemption is not null
            ? $"{duty}: {exemption}"
            : $"{duty}: {declaredBy} → {agency}, {declaredAt:yyyy-MM-dd HH:mm}Z";
        entity.Events.Add(NewEvent(entity, HseViolationEventType.Declaration, entity.Status, entity.Status,
            summary[..Math.Min(summary.Length, 2000)], callerUserId, now));
        await SaveWithLockedCopyAsync(entity, callerUserId, ct);
        return await GetAsync(projectId, id, true, ct);
    }

    private static void EnsureOpenIncident(HseViolation entity)
    {
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (!entity.IsSerious || entity.Status is HseViolationStatus.Rejected or HseViolationStatus.Cancelled)
            throw new HseViolationOperationException(
                "Chỉ áp dụng cho sự cố nghiêm trọng chưa bị từ chối hoặc hủy.", DeclarationInvalidCode);
    }

    /// <summary>A serious incident never waits as a draft (FR-024a).</summary>
    private static void ReportIfSerious(HseViolation entity, int callerUserId, DateTime now)
    {
        if (!entity.IsSerious) return;
        entity.Status = HseViolationStatus.Reported;
        entity.ReportedAt = now;
        entity.ReportedByUserId = callerUserId;
        entity.Events.Add(NewEvent(entity, HseViolationEventType.Transition, HseViolationStatus.Draft,
            HseViolationStatus.Reported, null, callerUserId, now));
    }

    private Task AlertOnNewKindsAsync(HseViolation entity, HseIncidentKinds before) =>
        alerts is not null && (entity.IncidentKinds & ~before) != 0 ? alerts.SendAsync(entity) : Task.CompletedTask;

    private async Task DefaultResponsibleUserAsync(
        int projectId, HseViolationFieldsRequest request, int callerUserId, CancellationToken ct)
    {
        if (request.ResponsibleSiteUserId != 0 || ParseKinds(request) == HseIncidentKinds.None) return;
        var onTeam = await db.OperationalProjectMembers.AsNoTracking().AnyAsync(member =>
            member.OperationalProjectId == projectId && member.UserId == callerUserId && member.EndedAt == null, ct);
        request.ResponsibleSiteUserId = onTeam
            ? callerUserId
            : await db.OperationalProjects.AsNoTracking().Where(project => project.Id == projectId)
                .Select(project => project.ProjectManagerUserId).SingleOrDefaultAsync(ct) ?? callerUserId;
    }

    private static HseIncidentKinds ParseKinds(HseViolationFieldsRequest request)
    {
        if (!Enum.TryParse<HseRecordType>(request.RecordType, true, out var type) || !Enum.IsDefined(type))
            throw new HseViolationOperationException($"Loại hồ sơ '{request.RecordType}' không hợp lệ.", IncidentKindRequiredCode);
        var kinds = HseIncidentKinds.None;
        foreach (var name in request.IncidentKinds)
        {
            if (!Enum.TryParse<HseIncidentKinds>(name, true, out var kind) || !Enum.IsDefined(kind))
                throw new HseViolationOperationException($"Loại sự cố '{name}' không hợp lệ.", IncidentKindRequiredCode);
            kinds |= kind;
        }
        if (type == HseRecordType.Violation && kinds != HseIncidentKinds.None)
            throw new HseViolationOperationException("Chỉ hồ sơ loại Sự cố mới chọn loại sự cố.", IncidentKindRequiredCode);
        return kinds;
    }

    // A closed violation is locked; an official correction of it is a new state, so a new copy.
    private async Task SaveWithLockedCopyAsync(HseViolation entity, int callerUserId, CancellationToken ct)
    {
        using var pdf = lockedPdfs is not null && entity.Status == HseViolationStatus.Closed
            ? await lockedPdfs.StageAsync(entity, callerUserId, ct)
            : null;
        await CrmConcurrency.SaveChangesAsync(db, pdf is null ? ct : CancellationToken.None);
        pdf?.Keep();
    }

    private IQueryable<HseViolation> BaseQuery() => db.HseViolations.AsNoTracking()
        .Include(item => item.OperationalProject)
        .Include(item => item.ResponsibleSiteUser)
        .Include(item => item.RemediationOwnerUser)
        .Include(item => item.ReportedBy)
        .Include(item => item.ConfirmedBy)
        .Include(item => item.ClosedBy)
        .Include(item => item.Evidences).ThenInclude(file => file.ProjectDocument)
        .Include(item => item.Evidences).ThenInclude(file => file.CreatedBy)
        .Include(item => item.Events.OrderBy(entry => entry.CreatedAt)).ThenInclude(entry => entry.CreatedBy)
        .Include(item => item.Declarations).ThenInclude(row => row.CreatedBy);

    private async Task ValidateProjectAndFieldsAsync(int projectId, HseViolationFieldsRequest request, CancellationToken ct)
    {
        if (!await db.OperationalProjects.AsNoTracking().AnyAsync(item => item.Id == projectId, ct))
            throw new HseViolationOperationException($"Dự án #{projectId} không tồn tại.");
        if (!request.OccurredAt.HasValue)
            throw new HseViolationOperationException("Thời điểm xảy ra là bắt buộc.");
        if (request.Severity is not null &&
            (!Enum.TryParse<HseViolationSeverity>(request.Severity, true, out var severity) || !Enum.IsDefined(severity)))
            throw new HseViolationOperationException($"Mức độ '{request.Severity}' không hợp lệ.");
        if (ParseKinds(request) == HseIncidentKinds.None && string.IsNullOrWhiteSpace(request.Category))
            throw new HseViolationOperationException("Nhóm vi phạm là bắt buộc.");
        if (request.RemediationDeadline.HasValue && request.RemediationDeadline < request.OccurredAt)
            throw new HseViolationOperationException("Hạn khắc phục không được trước thời điểm xảy ra.");
        await ValidateProjectUserAsync(projectId, request.ResponsibleSiteUserId, "Người chịu trách nhiệm tại công trường", ct);
        if (request.RemediationOwnerUserId.HasValue)
            await ValidateProjectUserAsync(projectId, request.RemediationOwnerUserId.Value, "Người phụ trách khắc phục", ct);
        ValidateEvidenceDocuments(request.EvidenceDocuments);
    }

    private async Task ValidateProjectUserAsync(int projectId, int userId, string fieldName, CancellationToken ct)
    {
        var valid = await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive &&
            (db.OperationalProjects.Any(project => project.Id == projectId && project.ProjectManagerUserId == userId) ||
             db.OperationalProjectMembers.Any(member => member.OperationalProjectId == projectId &&
                 member.UserId == userId && member.EndedAt == null)), ct);
        if (!valid)
            throw new HseViolationOperationException($"{fieldName} phải là thành viên đang hoạt động của dự án.");
    }

    private static void ValidateEvidenceDocuments(IReadOnlyList<string> documents)
    {
        if (documents.Any(path => string.IsNullOrWhiteSpace(path) || path.Length > 500 ||
            !path.StartsWith("/", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)))
            throw new HseViolationOperationException("Tài liệu minh chứng phải dùng đường dẫn nội bộ bắt đầu bằng '/'.");
    }

    private static void ApplyFields(HseViolation entity, HseViolationFieldsRequest request)
    {
        entity.RecordType = Enum.Parse<HseRecordType>(request.RecordType, true);
        entity.IncidentKinds = ParseKinds(request);
        var incident = entity.RecordType == HseRecordType.Incident;
        entity.SeriouslyInjuredCount = entity.IncidentKinds.HasFlag(HseIncidentKinds.SeriousInjury)
            ? request.SeriouslyInjuredCount
            : null;
        entity.IncidentCause = incident ? TrimOrNull(request.IncidentCause) : null;
        entity.OccurredAt = request.OccurredAt!.Value.ToUniversalTime();
        entity.Location = request.Location.Trim();
        entity.Category = request.Category.Trim();
        entity.Severity = request.Severity is not null
            ? Enum.Parse<HseViolationSeverity>(request.Severity, true)
            : entity.IsSerious ? HseViolationSeverity.Critical : HseViolationSeverity.Low;
        entity.Description = request.Description.Trim();
        entity.RegulatoryReference = TrimOrNull(request.RegulatoryReference);
        entity.EvidenceDocumentsJson = JsonSerializer.Serialize(request.EvidenceDocuments.Distinct().ToList());
        entity.ResponsibleSiteUserId = request.ResponsibleSiteUserId;
        entity.RemediationOwnerUserId = request.RemediationOwnerUserId;
        entity.RemediationDeadline = request.RemediationDeadline?.ToUniversalTime();
        entity.RemediationNote = TrimOrNull(request.RemediationNote);
        entity.PenaltyReference = TrimOrNull(request.PenaltyReference);
        entity.PenaltyAmount = request.PenaltyAmount;
    }

    private async Task<string> AllocateCodeAsync(int projectId, CancellationToken ct)
    {
        var codes = await db.HseViolations.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Code)
            .ToListAsync(ct);
        var sequence = codes.Select(code => code.StartsWith("HSE-", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(code[4..], out var value) ? value : 0)
            .DefaultIfEmpty(0).Max() + 1;
        return $"HSE-{sequence:D4}";
    }

    private static void EnsureTransitionAllowed(HseViolationStatus from, HseViolationStatus to, string? reason)
    {
        var allowed = (from, to) switch
        {
            (HseViolationStatus.Draft, HseViolationStatus.Reported) => true,
            (HseViolationStatus.Reported, HseViolationStatus.Confirmed) => true,
            (HseViolationStatus.Reported, HseViolationStatus.Rejected) => true,
            (HseViolationStatus.Confirmed, HseViolationStatus.Remediated) => true,
            (HseViolationStatus.Confirmed, HseViolationStatus.Cancelled) => true,
            (HseViolationStatus.Remediated, HseViolationStatus.Closed) => true,
            _ => false,
        };
        if (!allowed)
            throw new HseViolationOperationException($"Không thể chuyển vi phạm HSE từ '{from}' sang '{to}'.");
        if (to is HseViolationStatus.Rejected or HseViolationStatus.Cancelled && string.IsNullOrWhiteSpace(reason))
            throw new HseViolationOperationException("Lý do là bắt buộc khi từ chối hoặc hủy vi phạm HSE.");
    }

    private static HseViolationEvent NewEvent(
        HseViolation entity,
        HseViolationEventType type,
        HseViolationStatus? from,
        HseViolationStatus to,
        string? reason,
        int userId,
        DateTime now) => new()
        {
            Type = type,
            FromStatus = from,
            ToStatus = to,
            Reason = TrimOrNull(reason),
            SnapshotJson = JsonSerializer.Serialize(new
            {
                entity.OccurredAt,
                entity.Location,
                entity.Category,
                RecordType = entity.RecordType.ToString(),
                IncidentKinds = entity.IncidentKinds.ToString(),
                entity.SeriouslyInjuredCount,
                entity.IncidentCause,
                Severity = entity.Severity.ToString(),
                entity.Description,
                entity.ResponsibleSiteUserId,
                entity.RemediationOwnerUserId,
                entity.RemediationDeadline,
                entity.RemediationNote,
                Status = to.ToString(),
            }),
            CreatedByUserId = userId,
            CreatedAt = now,
        };

    private static HseViolationResponse Map(HseViolation item, bool includeSensitive) => new()
    {
        ArchivedAt = item.ArchivedAt,
        ArchivedByUserId = item.ArchivedByUserId,
        ArchiveReason = item.ArchiveReason,
        RestoreUntil = item.RestoreUntil,
        Id = item.Id,
        OperationalProjectId = item.OperationalProjectId,
        OperationalProjectCode = item.OperationalProject.Code,
        OperationalProjectName = item.OperationalProject.Name,
        Code = item.Code,
        OfflineClientId = item.OfflineClientId,
        OccurredAt = item.OccurredAt,
        Location = item.Location,
        Category = item.Category,
        Severity = item.Severity.ToString(),
        RecordType = item.RecordType.ToString(),
        IncidentKinds = Enum.GetValues<HseIncidentKinds>()
            .Where(kind => kind != HseIncidentKinds.None && item.IncidentKinds.HasFlag(kind))
            .Select(kind => kind.ToString()).ToList(),
        SeriouslyInjuredCount = item.SeriouslyInjuredCount,
        IncidentCause = item.IncidentCause,
        AlertSentAt = item.AlertSentAt,
        AlertRecipientCount = item.AlertRecipientCount,
        AlertFailedCount = item.AlertFailedCount,
        RequiredDuties = HseIncidentRules.RequiredDuties(item.IncidentKinds, item.SeriouslyInjuredCount)
            .Select(duty => duty.ToString()).ToList(),
        PendingDuties = HseIncidentRules.PendingDuties(item).Select(duty => duty.ToString()).ToList(),
        Declarations = item.Declarations.Select(row => new HseIncidentDeclarationResponse
        {
            Duty = row.Duty.ToString(),
            DeclaredBy = row.DeclaredBy,
            ReceivingAgency = row.ReceivingAgency,
            DeclaredAt = row.DeclaredAt,
            ExemptionReason = row.ExemptionReason,
            CreatedByName = row.CreatedBy.FullName ?? row.CreatedBy.Email,
            CreatedAt = row.CreatedAt,
        }).ToList(),
        Description = item.Description,
        RegulatoryReference = item.RegulatoryReference,
        EvidenceDocuments = JsonSerializer.Deserialize<List<string>>(item.EvidenceDocumentsJson) ?? [],
        ResponsibleSiteUserId = item.ResponsibleSiteUserId,
        ResponsibleSiteUserName = item.ResponsibleSiteUser.FullName,
        RemediationOwnerUserId = item.RemediationOwnerUserId,
        RemediationOwnerUserName = item.RemediationOwnerUser?.FullName,
        RemediationDeadline = item.RemediationDeadline,
        RemediationNote = item.RemediationNote,
        RemediationRound = item.RemediationRound,
        CloseExcludedUserIds = CloseExcludedUserIds(item),
        Evidence = item.Evidences.OrderByDescending(file => file.Id).Select(file => new HseViolationEvidenceResponse
        {
            DocumentId = file.ProjectDocumentId,
            FileName = file.ProjectDocument.OriginalFileName,
            ContentType = file.ProjectDocument.ContentType,
            Size = file.ProjectDocument.Size,
            Kind = file.Kind.ToString(),
            Round = file.Round,
            CreatedByName = file.CreatedBy.FullName,
            CreatedAt = file.CreatedAt,
        }).ToList(),
        PenaltyReference = includeSensitive ? item.PenaltyReference : null,
        PenaltyAmount = includeSensitive ? item.PenaltyAmount : null,
        Status = item.Status.ToString(),
        ReportedAt = item.ReportedAt,
        ReportedByUserId = item.ReportedByUserId,
        ReportedByName = item.ReportedBy?.FullName,
        ConfirmedAt = item.ConfirmedAt,
        ConfirmedByUserId = item.ConfirmedByUserId,
        ConfirmedByName = item.ConfirmedBy?.FullName,
        ClosedAt = item.ClosedAt,
        ClosedByUserId = item.ClosedByUserId,
        ClosedByName = item.ClosedBy?.FullName,
        DecisionReason = item.DecisionReason,
        CreatedAt = item.CreatedAt,
        UpdatedAt = item.UpdatedAt,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
        Events = item.Events.Select(entry => new HseViolationEventResponse
        {
            Id = entry.Id,
            Type = entry.Type.ToString(),
            FromStatus = entry.FromStatus?.ToString(),
            ToStatus = entry.ToStatus.ToString(),
            Reason = entry.Reason,
            CreatedByUserId = entry.CreatedByUserId,
            CreatedByName = entry.CreatedBy.FullName,
            CreatedAt = entry.CreatedAt,
        }).ToList(),
    };

    private static List<TEnum> ParseList<TEnum>(string value) where TEnum : struct, Enum =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => Enum.TryParse<TEnum>(entry, true, out var parsed) ? (TEnum?)parsed : null)
            .Where(entry => entry.HasValue)
            .Select(entry => entry!.Value)
            .ToList();

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
