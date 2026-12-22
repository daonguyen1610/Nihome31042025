using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>A business rule of the site register broke. The client shows the message of <see cref="Code"/> in the user's language.</summary>
public sealed class SiteSubmittalException(string code, string message, string? field = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
}

public static class SiteSubmittalCodes
{
    public const string FieldRequired = "SITE_SUBMITTAL_FIELD_REQUIRED";
    public const string FileRequired = "SITE_SUBMITTAL_FILE_REQUIRED";
    public const string FileInvalid = "SITE_SUBMITTAL_FILE_INVALID";
    public const string DateInvalid = "SITE_SUBMITTAL_DATE_INVALID";
    public const string SourceInvalid = "SITE_SUBMITTAL_SOURCE_INVALID";
    public const string StatusInvalid = "SITE_SUBMITTAL_STATUS_INVALID";
    public const string MemberInvalid = "SITE_SUBMITTAL_MEMBER_INVALID";
    public const string RecipientNoAccess = "SITE_SUBMITTAL_RECIPIENT_NO_ACCESS";
    public const string ProjectClosed = "SITE_SUBMITTAL_PROJECT_CLOSED";
    public const string NumberConflict = "SITE_SUBMITTAL_NUMBER_CONFLICT";
    public const string RecipientAlreadyReceived = "SITE_SUBMITTAL_RECIPIENT_ALREADY_RECEIVED";
    public const string IssuedNotResubmittable = "SITE_SUBMITTAL_ISSUED_NOT_RESUBMITTABLE";
}

/// <summary>
/// Site register of shop drawing submittals (NICON PH-07, form TC-M04). BCH plans each drawing,
/// submits it to the owner or consultant, records their opinion and approval, distributes the
/// approved copy to the team and recalls it when it is replaced. Every round keeps its own file,
/// opinion, recipients and recall.
/// </summary>
public interface ISiteSubmittalService
{
    Task<IReadOnlyList<SiteSubmittalResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null);
    Task<SiteSubmittalResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<IReadOnlyList<SiteSubmittalMemberOption>> GetMembersAsync(int projectId, CancellationToken ct);
    Task<SiteSubmittalResponse> CreateAsync(int projectId, SiteSubmittalCreateRequest request, int userId, CancellationToken ct);
    Task<SiteSubmittalResponse> CreateIssuedAsync(int projectId, SiteSubmittalIssuedRequest request, int userId, CancellationToken ct);
    Task<SiteSubmittalResponse?> UpdateAsync(int projectId, int id, SiteSubmittalUpdateRequest request, CancellationToken ct);
    Task<SiteSubmittalResponse?> SubmitAsync(int projectId, int id, SiteSubmittalSubmitRequest request, int userId, CancellationToken ct);
    Task<SiteSubmittalResponse?> RequestChangesAsync(int projectId, int id, SiteSubmittalChangesRequest request, CancellationToken ct);
    Task<SiteSubmittalResponse?> ApproveAsync(int projectId, int id, SiteSubmittalApproveRequest request, CancellationToken ct);
    Task<SiteSubmittalResponse?> DistributeAsync(int projectId, int id, SiteSubmittalDistributeRequest request, int userId, CancellationToken ct);
    Task<SiteSubmittalResponse?> RecallAsync(int projectId, int id, SiteSubmittalReasonRequest request, int userId, CancellationToken ct);
    Task<SiteSubmittalResponse?> CancelAsync(int projectId, int id, SiteSubmittalReasonRequest request, int userId, CancellationToken ct);
    /// <summary>The stored file of one round, only when the round belongs to the row and the row to the project.</summary>
    Task<ManagedDocumentContent?> GetFileAsync(int projectId, int id, int submissionId, bool approved, CancellationToken ct);
}

public sealed class SiteSubmittalService(
    AppDbContext db,
    INotificationService notifications,
    IPermissionService permissions,
    IRfiService rfis,
    IBusinessDocumentStorageService storage,
    ILogger<SiteSubmittalService> logger) : ISiteSubmittalService
{
    public const string DistributedTemplate = "construction.siteSubmittal.distributed";
    public const string RecalledTemplate = "construction.siteSubmittal.recalled";
    public const string ViewPermission = "construction.shop-drawings.view";

    public async Task<IReadOnlyList<SiteSubmittalResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        var query = Query().AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            ;
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        var ordered = query.OrderBy(x => x.Number);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        var today = await TodayAsync(ct);
        var names = await RecallerNamesAsync(items, ct);
        return items.Select(x => Map(x, today, names)).ToList();
    }

    public async Task<SiteSubmittalResponse?> GetAsync(int projectId, int id, CancellationToken ct)
    {
        var entity = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        return Map(entity, await TodayAsync(ct), await RecallerNamesAsync([entity], ct));
    }

    public async Task<IReadOnlyList<SiteSubmittalMemberOption>> GetMembersAsync(int projectId, CancellationToken ct)
    {
        var members = (await rfis.GetRespondersAsync(projectId, ct)).Members;
        var allowed = await permissions.FilterByRolePermissionAsync(members.Select(x => x.UserId).ToList(), ViewPermission, ct);
        return members.Select(x => new SiteSubmittalMemberOption(x.UserId, x.Name, x.Position, allowed.Contains(x.UserId))).ToList();
    }

    public async Task<SiteSubmittalResponse> CreateAsync(int projectId, SiteSubmittalCreateRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var source = ParseSource(request.Source);
        if (source is not (SiteSubmittalSource.Nicon or SiteSubmittalSource.Subcontractor))
            throw Error(SiteSubmittalCodes.SourceInvalid, "Bản do chủ đầu tư hoặc tư vấn giám sát phát hành ghi bằng nút \"Ghi bản phát hành\".", "source");
        var workItem = Required(request.WorkItem, "workItem", "Nhập công tác.");
        var planned = request.PlannedSubmitDate ?? throw Error(SiteSubmittalCodes.FieldRequired, "Nhập ngày trình theo kế hoạch.", "plannedSubmitDate");
        await EnsureMemberAsync(projectId, request.ResponsibleUserId, "responsibleUserId", ct);
        var entity = new SiteSubmittal
        {
            OperationalProjectId = projectId,
            WorkItem = workItem,
            Source = source.Value,
            ContractStartDate = ToDateTime(request.ContractStartDate),
            PlannedSubmitDate = ToDateTime(planned),
            Note = Trimmed(request.Note),
            ResponsibleUserId = request.ResponsibleUserId,
            CreatedByUserId = userId,
        };
        await AddWithNextNumberAsync(entity, ct);
        return (await GetAsync(projectId, entity.Id, ct))!;
    }

    public async Task<SiteSubmittalResponse> CreateIssuedAsync(int projectId, SiteSubmittalIssuedRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var source = ParseSource(request.Source);
        if (source is not (SiteSubmittalSource.Owner or SiteSubmittalSource.Consultant))
            throw Error(SiteSubmittalCodes.SourceInvalid, "Chỉ bản do chủ đầu tư hoặc tư vấn giám sát phát hành mới ghi thẳng Đã duyệt.", "source");
        var workItem = Required(request.WorkItem, "workItem", "Nhập công tác.");
        var issuer = Required(request.Issuer, "issuer", "Nhập bên phát hành.");
        var received = request.ReceivedDate ?? throw Error(SiteSubmittalCodes.FieldRequired, "Nhập ngày nhận.", "receivedDate");
        await EnsureNotAfterTodayAsync(received, "receivedDate", ct);
        await EnsureMemberAsync(projectId, request.ResponsibleUserId, "responsibleUserId", ct);
        var stored = new List<BusinessDocumentUploadResponse>();
        int created;
        try
        {
            var file = await StoreAsync(request.File, stored, "Đính kèm bản vẽ đã nhận.", ct);
            var entity = new SiteSubmittal
            {
                OperationalProjectId = projectId,
                WorkItem = workItem,
                Source = source.Value,
                ActualApprovalDate = ToDateTime(received),
                Note = Trimmed(request.Note),
                Status = SiteSubmittalStatus.Approved,
                ResponsibleUserId = request.ResponsibleUserId,
                CreatedByUserId = userId,
                Submissions =
                [
                    new()
                    {
                        Round = 1,
                        Kind = SiteSubmittalKind.Issued,
                        SubmittedDate = ToDateTime(received)!.Value,
                        Recipient = issuer,
                        FilePath = file.Path,
                        FileName = file.OriginalFileName,
                        FileSize = file.FileSize,
                        ContentType = file.ContentType,
                        RecordedByUserId = userId,
                    },
                ],
            };
            await AddWithNextNumberAsync(entity, ct);
            created = entity.Id;
        }
        catch
        {
            DeleteStored(stored);
            throw;
        }
        return (await GetAsync(projectId, created, ct))!;
    }

    public async Task<SiteSubmittalResponse?> UpdateAsync(int projectId, int id, SiteSubmittalUpdateRequest request, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status == SiteSubmittalStatus.Cancelled)
            throw Error(SiteSubmittalCodes.StatusInvalid, "Dòng đã hủy, không sửa được.");
        await EnsureMemberAsync(projectId, request.ResponsibleUserId, "responsibleUserId", ct);
        if (entity.Status == SiteSubmittalStatus.Planned)
        {
            var source = ParseSource(request.Source);
            if (source is not (SiteSubmittalSource.Nicon or SiteSubmittalSource.Subcontractor))
                throw Error(SiteSubmittalCodes.SourceInvalid, "Dòng kế hoạch chỉ có nguồn NICON hoặc thầu phụ.", "source");
            entity.WorkItem = Required(request.WorkItem, "workItem", "Nhập công tác.");
            entity.Source = source.Value;
            entity.ContractStartDate = ToDateTime(request.ContractStartDate);
            entity.PlannedSubmitDate = ToDateTime(request.PlannedSubmitDate
                ?? throw Error(SiteSubmittalCodes.FieldRequired, "Nhập ngày trình theo kế hoạch.", "plannedSubmitDate"));
        }
        else if (Changed(request, entity))
        {
            throw Error(SiteSubmittalCodes.StatusInvalid, "Dòng đã trình, chỉ sửa được ghi chú và người phụ trách.");
        }
        entity.ResponsibleUserId = request.ResponsibleUserId;
        entity.Note = Trimmed(request.Note);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<SiteSubmittalResponse?> SubmitAsync(int projectId, int id, SiteSubmittalSubmitRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        var fromRecall = entity.Status == SiteSubmittalStatus.Recalled;
        if (entity.Status is not (SiteSubmittalStatus.Planned or SiteSubmittalStatus.ChangesRequested) && !fromRecall)
            throw Error(SiteSubmittalCodes.StatusInvalid, "Chỉ trình được dòng Kế hoạch, Yêu cầu sửa hoặc Đã thu hồi.");
        if (entity.Source is SiteSubmittalSource.Owner or SiteSubmittalSource.Consultant)
            throw Error(SiteSubmittalCodes.IssuedNotResubmittable, "Bản do chủ đầu tư hoặc tư vấn giám sát phát hành không trình lại. Cần bản mới thì ghi một dòng phát hành mới.");
        var submitted = request.SubmittedDate ?? throw Error(SiteSubmittalCodes.FieldRequired, "Nhập ngày trình.", "submittedDate");
        await EnsureNotAfterTodayAsync(submitted, "submittedDate", ct);
        var recipient = Required(request.Recipient, "recipient", "Nhập nơi nhận (chủ đầu tư hoặc tư vấn giám sát).");
        var required = request.ApprovalRequiredDate ?? throw Error(SiteSubmittalCodes.FieldRequired, "Nhập ngày yêu cầu xét duyệt.", "approvalRequiredDate");
        if (required < submitted)
            throw Error(SiteSubmittalCodes.DateInvalid, "Ngày yêu cầu xét duyệt không được trước ngày trình.", "approvalRequiredDate");
        var stored = new List<BusinessDocumentUploadResponse>();
        try
        {
            var file = await StoreAsync(request.File, stored, "Đính kèm tệp bản vẽ cần trình.", ct);
            entity.Submissions.Add(new()
            {
                Round = entity.Submissions.Count == 0 ? 1 : entity.Submissions.Max(x => x.Round) + 1,
                Kind = SiteSubmittalKind.Submitted,
                SubmittedDate = ToDateTime(submitted)!.Value,
                Recipient = recipient,
                FilePath = file.Path,
                FileName = file.OriginalFileName,
                FileSize = file.FileSize,
                ContentType = file.ContentType,
                RecordedByUserId = userId,
            });
            entity.ActualSubmitDate = ToDateTime(submitted);
            entity.ApprovalRequiredDate = ToDateTime(required);
            // The row is pending again, so the earlier approval date no longer stands.
            entity.ActualApprovalDate = null;
            entity.Status = SiteSubmittalStatus.Submitted;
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

    public async Task<SiteSubmittalResponse?> RequestChangesAsync(int projectId, int id, SiteSubmittalChangesRequest request, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        var round = CurrentRound(entity, SiteSubmittalStatus.Submitted, "Chỉ ghi ý kiến sửa cho dòng Đã trình.");
        var comment = Required(request.ReviewComment, "reviewComment", "Nhập ý kiến sửa của chủ đầu tư hoặc tư vấn giám sát.");
        round.ReviewedAt = ToDateTime(await ReviewDateAsync(request.ReviewedAt, round, ct));
        round.ReviewComment = comment;
        entity.Status = SiteSubmittalStatus.ChangesRequested;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<SiteSubmittalResponse?> ApproveAsync(int projectId, int id, SiteSubmittalApproveRequest request, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        var round = CurrentRound(entity, SiteSubmittalStatus.Submitted, "Chỉ ghi duyệt cho dòng Đã trình.");
        var reviewed = await ReviewDateAsync(request.ReviewedAt, round, ct);
        var stored = new List<BusinessDocumentUploadResponse>();
        try
        {
            var file = await StoreAsync(request.ApprovedFile, stored, "Đính kèm bản có xác nhận của chủ đầu tư hoặc tư vấn giám sát.", ct);
            round.ReviewedAt = ToDateTime(reviewed);
            round.ApprovedFilePath = file.Path;
            round.ApprovedFileName = file.OriginalFileName;
            round.ApprovedFileSize = file.FileSize;
            round.ApprovedContentType = file.ContentType;
            entity.ActualApprovalDate = ToDateTime(reviewed);
            entity.Status = SiteSubmittalStatus.Approved;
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

    public async Task<SiteSubmittalResponse?> DistributeAsync(int projectId, int id, SiteSubmittalDistributeRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status is not (SiteSubmittalStatus.Approved or SiteSubmittalStatus.Distributed))
            throw Error(SiteSubmittalCodes.StatusInvalid, "Chỉ phân phối được bản đã duyệt.");
        var round = entity.Submissions.OrderByDescending(x => x.Round).First();
        var wanted = request.RecipientUserIds.Distinct().ToList();
        if (wanted.Count == 0)
            throw Error(SiteSubmittalCodes.FieldRequired, "Chọn ít nhất một người nhận.", "recipientUserIds");
        var members = (await rfis.GetRespondersAsync(projectId, ct)).Members.Select(x => x.UserId).ToHashSet();
        if (wanted.Any(x => !members.Contains(x)))
            throw Error(SiteSubmittalCodes.MemberInvalid, "Người nhận phải là thành viên đang tham gia dự án.", "recipientUserIds");
        var allowed = await permissions.FilterByRolePermissionAsync(wanted, ViewPermission, ct);
        if (wanted.Any(x => !allowed.Contains(x)))
            throw Error(SiteSubmittalCodes.RecipientNoAccess, "Có người nhận không có quyền xem sổ shop drawing, nên không mở được tệp. Chọn người khác.", "recipientUserIds");
        var already = round.Recipients.Select(x => x.UserId).ToHashSet();
        var added = wanted.Where(x => !already.Contains(x)).ToList();
        if (added.Count == 0)
            throw Error(SiteSubmittalCodes.RecipientAlreadyReceived, "Những người này đã nhận bản vẽ. Chọn thêm người chưa nhận.", "recipientUserIds");
        var now = DateTime.UtcNow;
        foreach (var user in added)
            round.Recipients.Add(new() { UserId = user, DistributedAt = now, DistributedByUserId = userId });
        entity.Status = SiteSubmittalStatus.Distributed;
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        foreach (var user in added) await NotifyAsync(entity, DistributedTemplate, user, null, CancellationToken.None);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<SiteSubmittalResponse?> RecallAsync(int projectId, int id, SiteSubmittalReasonRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        var round = CurrentRound(entity, SiteSubmittalStatus.Distributed, "Chỉ thu hồi được bản đã phân phối.");
        var reason = Required(request.Reason, "reason", "Nhập lý do thu hồi.");
        var now = DateTime.UtcNow;
        round.RecalledAt = now;
        round.RecalledByUserId = userId;
        round.RecallReason = reason;
        entity.Status = SiteSubmittalStatus.Recalled;
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        foreach (var recipient in round.Recipients) await NotifyAsync(entity, RecalledTemplate, recipient.UserId, reason, CancellationToken.None);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<SiteSubmittalResponse?> CancelAsync(int projectId, int id, SiteSubmittalReasonRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status != SiteSubmittalStatus.Planned)
            throw Error(SiteSubmittalCodes.StatusInvalid, "Chỉ hủy được dòng còn ở Kế hoạch. Dòng đã trình thì giữ lại trong sổ.");
        entity.CancelReason = Required(request.Reason, "reason", "Nhập lý do hủy.");
        entity.CancelledAt = DateTime.UtcNow;
        entity.CancelledByUserId = userId;
        entity.Status = SiteSubmittalStatus.Cancelled;
        entity.UpdatedAt = entity.CancelledAt.Value;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<ManagedDocumentContent?> GetFileAsync(int projectId, int id, int submissionId, bool approved, CancellationToken ct)
    {
        var round = await db.SiteSubmittalSubmissions.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == submissionId && x.SiteSubmittalId == id && x.SiteSubmittal.OperationalProjectId == projectId, ct);
        var path = approved ? round?.ApprovedFilePath : round?.FilePath;
        if (string.IsNullOrEmpty(path)) return null;
        return storage.GetContent(BusinessDocumentArea.SiteSubmittals, Path.GetFileName(path));
    }

    /// <summary>
    /// Days past due, 0 when the row is on time. A planned row is due on its planned submit date; a
    /// submitted row, or one with changes requested, on the approval-required date. Approved,
    /// distributed and cancelled rows are never late, and a recalled row is not until it is submitted again.
    /// </summary>
    public static int LateDays(SiteSubmittal x, DateTime today)
    {
        var due = x.Status switch
        {
            SiteSubmittalStatus.Planned => x.PlannedSubmitDate,
            SiteSubmittalStatus.Submitted or SiteSubmittalStatus.ChangesRequested => x.ApprovalRequiredDate,
            _ => null,
        };
        return due is { } date && today.Date > date.Date ? (int)(today.Date - date.Date).TotalDays : 0;
    }

    private static SiteSubmittalSubmission CurrentRound(SiteSubmittal entity, SiteSubmittalStatus expected, string message)
    {
        if (entity.Status != expected) throw Error(SiteSubmittalCodes.StatusInvalid, message);
        return entity.Submissions.OrderByDescending(x => x.Round).First();
    }

    private async Task<DateOnly> ReviewDateAsync(DateOnly? value, SiteSubmittalSubmission round, CancellationToken ct)
    {
        var date = value ?? throw Error(SiteSubmittalCodes.FieldRequired, "Nhập ngày chủ đầu tư hoặc tư vấn giám sát xét duyệt.", "reviewedAt");
        await EnsureNotAfterTodayAsync(date, "reviewedAt", ct);
        if (date < DateOnly.FromDateTime(round.SubmittedDate))
            throw Error(SiteSubmittalCodes.DateInvalid, "Ngày xét duyệt không được trước ngày trình.", "reviewedAt");
        return date;
    }

    private static bool Changed(SiteSubmittalUpdateRequest request, SiteSubmittal entity) =>
        (request.WorkItem is not null && request.WorkItem.Trim() != entity.WorkItem) ||
        (request.Source is not null && ParseSource(request.Source) != entity.Source) ||
        (request.ContractStartDate is { } start && ToDateTime(start) != entity.ContractStartDate) ||
        (request.PlannedSubmitDate is { } plan && ToDateTime(plan) != entity.PlannedSubmitDate);

    private async Task AddWithNextNumberAsync(SiteSubmittal entity, CancellationToken ct)
    {
        // Two creates at once can pick the same number; the unique index stops the second, which retries once.
        for (var attempt = 0; ; attempt++)
        {
            entity.Number = (await db.SiteSubmittals.Where(x => x.OperationalProjectId == entity.OperationalProjectId)
                .MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
            db.SiteSubmittals.Add(entity);
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException exception) when (IsNumberCollision(exception))
            {
                db.Entry(entity).State = EntityState.Detached;
                if (attempt >= 1)
                    throw Error(SiteSubmittalCodes.NumberConflict, "Có người vừa thêm dòng cùng lúc. Thử lại.");
            }
        }
    }

    private static bool IsNumberCollision(DbUpdateException exception) =>
        exception.InnerException?.Message.Contains("IX_site_submittals_OperationalProjectId_Number", StringComparison.Ordinal) == true;

    private async Task<BusinessDocumentUploadResponse> StoreAsync(
        IFormFile? file, List<BusinessDocumentUploadResponse> stored, string missingMessage, CancellationToken ct)
    {
        if (file is null || file.Length == 0) throw Error(SiteSubmittalCodes.FileRequired, missingMessage, "file");
        // The columns hold 260 and 200 characters, and both values come from the client.
        if (Path.GetFileName(file.FileName).Length > 260 || file.ContentType?.Length > 200)
            throw Error(SiteSubmittalCodes.FileInvalid, "Tên tệp quá dài. Đổi tên tệp ngắn hơn 260 ký tự rồi tải lên lại.", "file");
        try
        {
            var uploaded = await storage.StoreAsync(file, BusinessDocumentArea.SiteSubmittals, ct);
            stored.Add(uploaded);
            return uploaded;
        }
        catch (BusinessDocumentStorageException exception)
        {
            throw Error(SiteSubmittalCodes.FileInvalid, exception.Message, "file");
        }
    }

    private void DeleteStored(IEnumerable<BusinessDocumentUploadResponse> stored)
    {
        foreach (var file in stored) storage.Delete(file.Path, BusinessDocumentArea.SiteSubmittals);
    }

    private async Task NotifyAsync(SiteSubmittal entity, string template, int recipientId, string? reason, CancellationToken ct)
    {
        try
        {
            var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == entity.OperationalProjectId)
                .Select(x => x.Code).SingleAsync(ct);
            await notifications.NotifyFromTemplateAsync(recipientId, template, new Dictionary<string, string>
            {
                ["number"] = entity.Number.ToString(),
                ["workItem"] = entity.WorkItem,
                ["projectCode"] = project,
                ["reason"] = reason ?? "",
            }, nameof(SiteSubmittal), entity.Id,
                $"/admin/construction/site-submittals?projectId={entity.OperationalProjectId}&id={entity.Id}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The step is saved; a failed notification must not undo it.
            logger.LogWarning(exception, "Site submittal {SubmittalId} notification {Template} to user {UserId} failed.", entity.Id, template, recipientId);
        }
    }

    private async Task<SiteSubmittal?> LoadAsync(int projectId, int id, string? rowVersion, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = await db.SiteSubmittals.Include(x => x.Submissions).ThenInclude(x => x.Recipients)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is not null) CrmConcurrency.Apply(db, entity, rowVersion);
        return entity;
    }

    private async Task EnsureOpenProjectAsync(int projectId, CancellationToken ct)
    {
        var status = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => (OperationalProjectStatus?)x.Status).SingleOrDefaultAsync(ct);
        if (status is null or OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw Error(SiteSubmittalCodes.ProjectClosed, "Dự án đã đóng, sổ shop drawing chỉ để xem.");
    }

    private async Task EnsureMemberAsync(int projectId, int userId, string field, CancellationToken ct)
    {
        if (!(await rfis.GetRespondersAsync(projectId, ct)).Members.Any(x => x.UserId == userId))
            throw Error(SiteSubmittalCodes.MemberInvalid, "Người phụ trách phải là thành viên đang tham gia dự án.", field);
    }

    private async Task EnsureNotAfterTodayAsync(DateOnly date, string field, CancellationToken ct)
    {
        if (date > DateOnly.FromDateTime(await TodayAsync(ct)))
            throw Error(SiteSubmittalCodes.DateInvalid, "Ngày này không được sau hôm nay.", field);
    }

    private async Task<DateTime> TodayAsync(CancellationToken ct) =>
        DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));

    private async Task<Dictionary<int, string>> RecallerNamesAsync(IEnumerable<SiteSubmittal> items, CancellationToken ct)
    {
        var ids = items.SelectMany(x => x.Submissions).Where(x => x.RecalledByUserId.HasValue)
            .Select(x => x.RecalledByUserId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName ?? x.PhoneNumber ?? "", ct);
    }

    private IQueryable<SiteSubmittal> Query() => db.SiteSubmittals
        .Include(x => x.ResponsibleUser)
        .Include(x => x.Submissions).ThenInclude(x => x.RecordedBy)
        .Include(x => x.Submissions).ThenInclude(x => x.Recipients).ThenInclude(x => x.User)
        .AsSplitQuery();

    private static SiteSubmittalResponse Map(SiteSubmittal x, DateTime today, IReadOnlyDictionary<int, string> recallers) => new(
        x.Id, x.OperationalProjectId, x.Number, x.WorkItem, x.Source.ToString(),
        ToDateOnly(x.ContractStartDate), ToDateOnly(x.PlannedSubmitDate), ToDateOnly(x.ActualSubmitDate),
        ToDateOnly(x.ApprovalRequiredDate), ToDateOnly(x.ActualApprovalDate), x.Note, x.Status.ToString(),
        LateDays(x, today), x.ResponsibleUserId, Name(x.ResponsibleUser), x.CancelReason, UtcOrNull(x.CancelledAt),
        Utc(x.CreatedAt), Utc(x.UpdatedAt), CrmConcurrency.Encode(x.RowVersion),
        x.Submissions.OrderBy(s => s.Round).Select(s => new SiteSubmittalSubmissionResponse(
            s.Id, s.Round, s.Kind.ToString(), DateOnly.FromDateTime(s.SubmittedDate), s.Recipient, s.FileName, s.FileSize,
            s.ReviewComment, ToDateOnly(s.ReviewedAt), s.ApprovedFileName, s.ApprovedFileSize,
            UtcOrNull(s.RecalledAt), s.RecalledByUserId is { } by && recallers.TryGetValue(by, out var name) ? name : null,
            s.RecallReason, Name(s.RecordedBy), Utc(s.CreatedAt),
            s.Recipients.OrderBy(r => r.DistributedAt).ThenBy(r => r.Id)
                .Select(r => new SiteSubmittalRecipientResponse(r.UserId, Name(r.User), Utc(r.DistributedAt))).ToList())).ToList());

    private static SiteSubmittalSource? ParseSource(string? value) =>
        Enum.TryParse<SiteSubmittalSource>(value?.Trim(), true, out var source) && Enum.IsDefined(source) ? source
            : throw Error(SiteSubmittalCodes.SourceInvalid, "Chọn nguồn bản vẽ: NICON, chủ đầu tư, tư vấn giám sát hoặc thầu phụ.", "source");

    private static string Required(string? value, string field, string message) =>
        string.IsNullOrWhiteSpace(value) ? throw Error(SiteSubmittalCodes.FieldRequired, message, field) : value.Trim();

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static DateTime? ToDateTime(DateOnly? value) => value?.ToDateTime(TimeOnly.MinValue);
    private static DateOnly? ToDateOnly(DateTime? value) => value is { } date ? DateOnly.FromDateTime(date) : null;
    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static DateTime? UtcOrNull(DateTime? value) => value.HasValue ? Utc(value.Value) : null;
    private static SiteSubmittalException Error(string code, string message, string? field = null) => new(code, message, field);
}
