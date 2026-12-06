using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// M2 IFC Release service (NIH-118 slice 1) — see
/// <see cref="IIfcReleaseService"/>.
/// </summary>
public partial class IfcReleaseService(
    AppDbContext db,
    ILogger<IfcReleaseService> logger, ProcurementIfcService? procurementInbox = null,
    IShopDrawingService? shopDrawings = null,
    INotificationService? notifications = null,
    IPermissionService? permissions = null) : IIfcReleaseService
{
    /// <summary>Tells procurement recipients that a released IFC packet is waiting for them.</summary>
    public const string ReleasedTemplateCode = "design-ifc.released";
    /// <summary>Tells the site that a drawing in force was replaced by a newer Rev.</summary>
    public const string RevisionReleasedTemplateCode = "design-ifc.revision-released";

    private const int MaxPageSize = 200;
    private const string PrimaryUnavailableCode = "IFC_PRIMARY_FILE_UNAVAILABLE";
    private const string PrimaryNotApprovedCode = "IFC_PRIMARY_FILE_NOT_APPROVED";
    private const string DisciplineCategory = "design_discipline";
    private const string RecipientCategory = "ifc_recipient_type";

    public async Task<IfcReleaseListResponse> ListAsync(IfcReleaseListParams p, CancellationToken ct = default,
        int? viewerUserId = null)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 50 : p.PageSize, 1, MaxPageSize);

        var q = db.IfcReleases
            .AsNoTracking()
            .Include(r => r.DesignProject)
            .Include(r => r.IssuedBy)
            .Include(r => r.Items).ThenInclude(i => i.ShopDrawing)
            .Include(r => r.Recipients).ThenInclude(x => x.AcknowledgedByUser)
            .Include(r => r.Decisions)
            .AsQueryable();

        if (p.DesignProjectId.HasValue) q = q.Where(r => r.DesignProjectId == p.DesignProjectId.Value);
        if (!string.IsNullOrWhiteSpace(p.Status))
        {
            var statuses = p.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<IfcReleaseStatus>(s, true, out var v) ? (IfcReleaseStatus?)v : null)
                .Where(v => v.HasValue)
                .Select(v => v!.Value)
                .ToList();
            if (statuses.Count > 0) q = q.Where(r => statuses.Contains(r.Status));
        }
        if (p.DateFrom.HasValue)
        {
            var from = p.DateFrom.Value;
            q = q.Where(r => r.ReleaseDate >= from);
        }
        if (p.DateTo.HasValue)
        {
            var to = p.DateTo.Value;
            q = q.Where(r => r.ReleaseDate <= to);
        }
        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            q = q.Where(r => EF.Functions.Like(r.Title, $"%{term}%")
                          || EF.Functions.Like(r.ReleaseNumber, $"%{term}%"));
        }

        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderByDescending(r => r.ReleaseDate ?? r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var labels = await LookupLabelsAsync(rows, ct);
        var scope = db.IfcReleases.AsNoTracking();
        if (p.DesignProjectId.HasValue) scope = scope.Where(r => r.DesignProjectId == p.DesignProjectId.Value);
        var statusCounts = await scope
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status.ToString(), x => x.Count, ct);

        var lookups = await ApprovalLookupsAsync(rows, viewerUserId, ct);
        var items = rows.Select(row => WithApproval(row, Map(row, labels.DisciplineByCode, labels.RecipientByCode),
            viewerUserId, lookups)).ToList();

        return new IfcReleaseListResponse
        {
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = items,
            StatusCounts = statusCounts,
        };
    }

    public async Task<IfcReleaseResponse?> GetAsync(int id, CancellationToken ct = default, int? viewerUserId = null)
    {
        var entity = await db.IfcReleases
            .AsNoTracking()
            .Include(r => r.DesignProject)
            .Include(r => r.IssuedBy)
            .Include(r => r.Items).ThenInclude(i => i.ShopDrawing)
            .Include(r => r.Recipients).ThenInclude(x => x.AcknowledgedByUser)
            .Include(r => r.Decisions)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return null;

        var labels = await LookupLabelsAsync(new[] { entity }, ct);
        return WithApproval(entity, Map(entity, labels.DisciplineByCode, labels.RecipientByCode), viewerUserId,
            await ApprovalLookupsAsync([entity], viewerUserId, ct));
    }

    public async Task<IfcReleaseResponse> CreateAsync(CreateIfcReleaseRequest request, int callerUserId, CancellationToken ct = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new IfcReleaseOperationException("Tên phiếu là bắt buộc.");
        }
        var project = await db.DesignProjects.FirstOrDefaultAsync(dp => dp.Id == request.DesignProjectId, ct);
        if (project is null)
        {
            throw new IfcReleaseOperationException($"Dự án #{request.DesignProjectId} không tồn tại.");
        }
        // Guard: only meaningful when the project has reached Shop Drawing
        // (a release requires approved shop drawings underneath).
        if (project.CurrentStage != DesignProjectStage.ShopDrawing &&
            project.CurrentStage != DesignProjectStage.Completed)
        {
            throw new IfcReleaseOperationException(
                "Chỉ tạo phiếu IFC khi dự án đang ở giai đoạn Thiết kế chi tiết.");
        }

        var releaseNumber = await AllocateReleaseNumberAsync(request.DesignProjectId, ct);
        var entity = new IfcRelease
        {
            DesignProjectId = request.DesignProjectId,
            ReleaseNumber = releaseNumber,
            Title = title,
            Note = TrimOrNull(request.Note),
            Status = IfcReleaseStatus.Draft,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        db.IfcReleases.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("IfcRelease {Id} ({Number}) created for project {ProjectId} by user {UserId}",
            entity.Id, entity.ReleaseNumber, request.DesignProjectId, callerUserId);
        return (await GetAsync(entity.Id, ct))!;
    }

    public async Task<IfcReleaseResponse?> UpdateAsync(int id, UpdateIfcReleaseRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return null;
        EnsureDraft(entity, "chỉnh sửa");

        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new IfcReleaseOperationException("Tên phiếu là bắt buộc.");
        }

        entity.Title = title;
        entity.Note = TrimOrNull(request.Note);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(id, ct);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases
            .Include(r => r.Items)
            .Include(r => r.Recipients).ThenInclude(x => x.AcknowledgedByUser)
            .Include(r => r.Decisions)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return false;
        if (entity.Status != IfcReleaseStatus.Cancelled)
            throw new IfcReleaseOperationException(
                "Chỉ phiếu IFC đã hủy trước khi phát hành mới được xóa vĩnh viễn.", "IFC_NOT_DRAFT");
        await RemoveDecisionsAsync(db, entity.Decisions.ToList(), ct);
        db.IfcReleases.Remove(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return true;
    }

    public async Task<IfcReleaseResponse> AddItemsAsync(int id, AddIfcReleaseItemsRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases
            .Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new IfcReleaseOperationException($"Phiếu IFC #{id} không tồn tại.");
        EnsureDraft(entity, "thêm bản vẽ");

        var distinctIds = request.ShopDrawingIds?.Distinct().ToList() ?? new List<int>();
        if (distinctIds.Count == 0)
        {
            throw new IfcReleaseOperationException("Danh sách bản vẽ bắt buộc.");
        }

        var drawings = await db.ShopDrawings
            .Where(d => distinctIds.Contains(d.Id))
            .ToListAsync(ct);
        var byId = drawings.ToDictionary(d => d.Id);

        foreach (var did in distinctIds)
        {
            if (!byId.TryGetValue(did, out var drawing))
            {
                throw new IfcReleaseOperationException($"Bản vẽ #{did} không tồn tại.");
            }
            if (drawing.DesignProjectId != entity.DesignProjectId)
            {
                throw new IfcReleaseOperationException(
                    $"Bản vẽ #{did} không thuộc dự án của phiếu.");
            }
            // Only approved or already-queued drawings can enter an IFC packet.
            if (drawing.Status != ShopDrawingStatus.Approved && drawing.Status != ShopDrawingStatus.PendingIfc)
            {
                throw new IfcReleaseOperationException(
                    $"Bản vẽ {drawing.DrawingCode} chưa ở trạng thái Đã duyệt hoặc Chờ IFC.");
            }
            if (entity.Items.Any(i => i.ShopDrawingId == did))
            {
                continue; // idempotent — silently skip duplicate adds
            }
            entity.Items.Add(new IfcReleaseItem { ShopDrawingId = did });
        }
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetAsync(id, ct))!;
    }

    public async Task<IfcReleaseResponse> RemoveItemAsync(int id, int itemId, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases
            .Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new IfcReleaseOperationException($"Phiếu IFC #{id} không tồn tại.");
        EnsureDraft(entity, "xóa bản vẽ khỏi phiếu");

        var item = entity.Items.FirstOrDefault(i => i.Id == itemId)
            ?? throw new IfcReleaseOperationException($"Dòng #{itemId} không tồn tại trong phiếu.");
        entity.Items.Remove(item);
        db.Remove(item);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetAsync(id, ct))!;
    }

    public async Task<IfcReleaseResponse> AddRecipientAsync(int id, AddIfcReleaseRecipientRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases
            .Include(r => r.Recipients).ThenInclude(x => x.AcknowledgedByUser)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new IfcReleaseOperationException($"Phiếu IFC #{id} không tồn tại.");
        EnsureDraft(entity, "thêm nơi nhận");

        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new IfcReleaseOperationException("Tên nơi nhận là bắt buộc.");
        }
        var typeCode = (request.RecipientTypeCode ?? string.Empty).Trim();
        var typeExists = await db.MasterDataOptions
            .AnyAsync(m => m.Category == RecipientCategory && m.Code == typeCode && m.IsActive, ct);
        if (!typeExists)
        {
            throw new IfcReleaseOperationException($"Loại nơi nhận '{typeCode}' không hợp lệ.");
        }

        if (request.RecipientUserId.HasValue)
        {
            if (procurementInbox is null || !await procurementInbox.CanReceiveAsync(entity.DesignProjectId, request.RecipientUserId.Value, ct))
                throw new IfcReleaseOperationException("Chọn người Cung ứng đang được phân công trong dự án và có quyền nhận IFC.");
            if (entity.Recipients.Any(x => x.RecipientUserId == request.RecipientUserId))
                throw new IfcReleaseOperationException("Người nhận đã có trong phiếu IFC.");
        }
        entity.Recipients.Add(new IfcReleaseRecipient
        {
            RecipientUserId = request.RecipientUserId,
            Name = name,
            RecipientTypeCode = typeCode,
        });
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetAsync(id, ct))!;
    }

    public async Task<IfcReleaseResponse> RemoveRecipientAsync(int id, int recipientId, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases
            .Include(r => r.Recipients).ThenInclude(x => x.AcknowledgedByUser)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new IfcReleaseOperationException($"Phiếu IFC #{id} không tồn tại.");
        EnsureDraft(entity, "xóa nơi nhận khỏi phiếu");

        var recipient = entity.Recipients.FirstOrDefault(x => x.Id == recipientId)
            ?? throw new IfcReleaseOperationException($"Nơi nhận #{recipientId} không tồn tại.");
        entity.Recipients.Remove(recipient);
        db.Remove(recipient);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetAsync(id, ct))!;
    }

    public async Task<IfcReleaseResponse> AcknowledgeRecipientAsync(int id, int recipientId,
        AcknowledgeIfcReleaseRecipientRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases
            .Include(r => r.Recipients).ThenInclude(x => x.AcknowledgedByUser)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new IfcReleaseOperationException($"Phiếu IFC #{id} không tồn tại.");
        if (entity.Status != IfcReleaseStatus.Released)
        {
            throw new IfcReleaseOperationException("Chỉ xác nhận được sau khi phiếu đã được phát hành.");
        }
        var recipient = entity.Recipients.FirstOrDefault(x => x.Id == recipientId)
            ?? throw new IfcReleaseOperationException($"Nơi nhận #{recipientId} không tồn tại.");
        if (recipient.RecipientUserId.HasValue)
            throw new IfcReleaseOperationException("Người nhận nội bộ phải tự xác nhận tại hộp IFC Cung ứng.");
        if (recipient.AcknowledgedAt.HasValue) return (await GetAsync(id, ct))!;
        recipient.AcknowledgedByUserId = callerUserId;
        recipient.AcknowledgedAt = DateTime.UtcNow;
        recipient.AcknowledgementNote = TrimOrNull(request.AcknowledgementNote);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetAsync(id, ct))!;
    }

    /// <summary>
    /// Everything a packet needs to be released, checked when it is sent and again before the last approval.
    /// Returns the hash of each primary file; nothing is changed.
    /// </summary>
    private async Task<Dictionary<int, string>> CheckReleasableAsync(IfcRelease entity, CancellationToken ct)
    {
        if (entity.Items.Count == 0)
        {
            throw new IfcReleaseOperationException("Phiếu chưa có bản vẽ nào. Thêm bản vẽ rồi gửi duyệt.", "IFC_NO_ITEMS");
        }
        if (entity.Recipients.Count == 0)
        {
            throw new IfcReleaseOperationException("Phiếu chưa có nơi nhận nào. Thêm nơi nhận rồi gửi duyệt.", "IFC_NO_RECIPIENTS");
        }

        var drawingIds = entity.Items.Select(item => item.ShopDrawingId).Distinct().ToList();
        var review = await db.DesignReviews.AsNoTracking()
            .Where(item => item.DesignProjectId == entity.DesignProjectId &&
                item.Stage == DesignReviewStage.ShopDrawing)
            .Include(item => item.Documents).ThenInclude(item => item.ProjectDocument)
            .OrderByDescending(item => item.RevisionNumber)
            .FirstOrDefaultAsync(ct);
        var approvedDrawingIds = review?.Documents.Where(document =>
                document.SourceEntityTypeSnapshot == nameof(ShopDrawing) &&
                document.ProjectDocument.DeletedAt == null &&
                document.ProjectDocument.SyncStatus == ProjectDocumentSyncStatus.Synced &&
                document.ProjectDocument.Sha256 == document.Sha256Snapshot)
            .Select(document => (int)document.SourceRecordIdSnapshot).Distinct().ToHashSet() ?? [];
        var uncovered = review?.Status != DesignReviewStatus.ClientApproved
            ? entity.Items.FirstOrDefault()
            : entity.Items.FirstOrDefault(item => !approvedDrawingIds.Contains(item.ShopDrawingId));
        if (uncovered is not null)
            throw new IfcReleaseOperationException(
                $"Hồ sơ khách duyệt phải bao phủ đúng mọi bản vẽ Thiết kế chi tiết trong gói IFC (thiếu {uncovered.ShopDrawing.DrawingCode}).",
                "IFC_CLIENT_APPROVAL_MISSING", uncovered.ShopDrawing.DrawingCode);

        var invalid = entity.Items
            .Where(i => i.ShopDrawing.Status != ShopDrawingStatus.Approved
                     && i.ShopDrawing.Status != ShopDrawingStatus.PendingIfc)
            .Select(i => i.ShopDrawing.DrawingCode)
            .ToList();
        if (invalid.Count > 0)
        {
            throw new IfcReleaseOperationException(
                $"Bản vẽ chưa sẵn sàng để phát hành: {string.Join(", ", invalid)}.", "IFC_DRAWING_NOT_READY",
                context: new Dictionary<string, object> { ["drawingCodes"] = invalid });
        }

        foreach (var recipient in entity.Recipients.Where(x => x.RecipientUserId.HasValue))
            if (procurementInbox is null || !await procurementInbox.CanReceiveAsync(entity.DesignProjectId, recipient.RecipientUserId!.Value, ct))
                throw new IfcReleaseOperationException(
                    $"Người nhận {recipient.Name} không còn quyền hoặc phân công dự án. Cập nhật danh sách nơi nhận.",
                    "IFC_RECIPIENT_NOT_ELIGIBLE",
                    context: new Dictionary<string, object> { ["recipientName"] = recipient.Name });
        // Validate the exact primary bytes served by the download endpoint, not
        // an arbitrary attachment sharing the drawing's source record ID.
        // Collect everything before mutating the tracked release/drawings.
        var releasedHashes = new Dictionary<int, string>();
        foreach (var item in entity.Items.Where(x => !string.IsNullOrWhiteSpace(x.ShopDrawing.FilePath)))
        {
            var content = shopDrawings?.ResolvePrimaryContent(item.ShopDrawing);
            if (content is null)
                throw PrimaryFileError(item, PrimaryUnavailableCode,
                    "Không đọc được tệp chính. Kiểm tra hoặc tải lại tệp chính trước khi phát hành IFC.");
            string hash;
            try
            {
                await using var stream = new FileStream(content.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "IFC release blocked for drawing {DrawingId}: primary file unavailable. Restore the source file before retrying.", item.ShopDrawingId);
                throw PrimaryFileError(item, PrimaryUnavailableCode,
                    "Không đọc được tệp chính. Kiểm tra hoặc tải lại tệp chính trước khi phát hành IFC.");
            }
            var approved = review!.Documents.Any(document =>
                document.SourceRecordIdSnapshot == item.ShopDrawingId &&
                document.SourceEntityTypeSnapshot == nameof(ShopDrawing) &&
                document.ProjectDocument.DeletedAt == null &&
                document.ProjectDocument.SyncStatus == ProjectDocumentSyncStatus.Synced &&
                document.ProjectDocument.Sha256 == document.Sha256Snapshot &&
                string.Equals(document.Sha256Snapshot, hash, StringComparison.OrdinalIgnoreCase));
            if (!approved)
                throw PrimaryFileError(item, PrimaryNotApprovedCode,
                    "Tệp chính chưa khớp tài liệu khách đã duyệt. Trình duyệt đúng tệp chính hoặc khôi phục tệp đã duyệt rồi phát hành lại.");
            releasedHashes.Add(item.Id, hash);
        }
        return releasedHashes;
    }

    /// <summary>The only writer of the Released state, for the packet and its drawings.</summary>
    private static void Publish(IfcRelease entity, IReadOnlyDictionary<int, string> releasedHashes, int userId,
        DateTime now)
    {
        foreach (var item in entity.Items)
        {
            item.ReleasedFileSha256 = releasedHashes.GetValueOrDefault(item.Id);
            item.ShopDrawing.Status = ShopDrawingStatus.Released;
            item.ShopDrawing.UpdatedAt = now;
            item.ShopDrawing.UpdatedByUserId = userId;
        }
        entity.Status = IfcReleaseStatus.Released;
        entity.ReleaseDate = now;
        entity.IssuedByUserId = userId;
    }

    /// <summary>The drawings a released Rev replaces stop being in force on site; their rows and files are not changed.</summary>
    private async Task<List<ShopDrawing>> ExpireReplacedAsync(IfcRelease release, DateTime now, CancellationToken ct)
    {
        var oldIds = release.Items.Select(item => item.ShopDrawing.SupersedesShopDrawingId).OfType<int>().ToList();
        if (oldIds.Count == 0) return [];
        var replaced = await db.ShopDrawings.Where(drawing => oldIds.Contains(drawing.Id)).ToListAsync(ct);
        foreach (var drawing in replaced) drawing.SupersededAt = now;
        return replaced;
    }

    /// <summary>Once a Rev is released: the recipients of the replaced packets, the site manager and the owners of tasks linked to the replaced drawings hear of it once each.</summary>
    private async Task NotifyRevisionReleasedAsync(IfcRelease release, List<ShopDrawing> replaced, CancellationToken ct)
    {
        if (notifications is null || replaced.Count == 0) return;
        try
        {
            var oldIds = replaced.Select(drawing => drawing.Id).ToList();
            var project = await db.DesignProjects.AsNoTracking().Where(item => item.Id == release.DesignProjectId)
                .Select(item => new { item.ProjectCode, item.OperationalProjectId }).SingleAsync(ct);
            var oldItems = db.IfcReleaseItems.AsNoTracking().Where(item => oldIds.Contains(item.ShopDrawingId));
            var oldItemIds = await oldItems.Select(item => item.Id).ToListAsync(ct);
            var recipients = await oldItems.SelectMany(item => item.IfcRelease.Recipients)
                .Where(recipient => recipient.RecipientUserId != null).Select(recipient => recipient.RecipientUserId!.Value).ToListAsync(ct);
            var taskOwners = await db.ConstructionTaskDrawings.AsNoTracking()
                .Where(link => oldItemIds.Contains(link.IfcReleaseItemId) && link.ConstructionTask.OwnerUserId != null)
                .Select(link => link.ConstructionTask.OwnerUserId!.Value).ToListAsync(ct);
            var siteManager = project.OperationalProjectId.HasValue
                ? await db.CmScheduleBaselines.AsNoTracking()
                    .Where(item => item.OperationalProjectId == project.OperationalProjectId && item.Status == "Published")
                    .OrderByDescending(item => item.Version).Select(item => (int?)item.SiteManagerUserId).FirstOrDefaultAsync(ct)
                : null;
            if (siteManager is null) logger.LogWarning("IFC release {Id}: project {Project} has no published CM schedule, so no site manager was told of the new Rev.", release.Id, project.ProjectCode);
            var userIds = recipients.Concat(taskOwners).Concat(siteManager.HasValue ? [siteManager.Value] : []).Distinct().ToList();
            if (userIds.Count == 0) return;
            var reasons = await db.MasterDataOptions.AsNoTracking().Where(option => option.Category == "drawing_revision_reason")
                .ToDictionaryAsync(option => option.Code, option => option.Name, ct);
            var recordIds = release.Items.Select(item => item.ShopDrawing.RevisionRecordId).OfType<int>().ToList();
            var records = await db.DrawingRevisions.AsNoTracking().Where(record => recordIds.Contains(record.Id)).ToListAsync(ct);
            var lines = release.Items.Where(item => item.ShopDrawing.SupersedesShopDrawingId != null).Select(item =>
            {
                var old = replaced.First(drawing => drawing.Id == item.ShopDrawing.SupersedesShopDrawingId);
                var record = records.FirstOrDefault(r => r.Id == item.ShopDrawing.RevisionRecordId);
                var reason = record is not null && reasons.TryGetValue(record.ReasonCode, out var name) ? name : record?.ReasonCode;
                return $"{item.ShopDrawing.DrawingCode} R{old.RevisionNumber} → R{item.ShopDrawing.RevisionNumber}" + (reason is null ? "" : $" ({reason})");
            });
            await notifications.NotifyManyFromTemplateAsync(userIds, RevisionReleasedTemplateCode,
                new Dictionary<string, string>
                {
                    ["releaseNumber"] = release.ReleaseNumber,
                    ["projectCode"] = project.ProjectCode,
                    ["drawings"] = string.Join("; ", lines),
                },
                "IfcRelease", release.Id,
                $"/admin/construction-tasks?designProjectId={release.DesignProjectId}");
        }
        catch (Exception exception)
        {
            // The release is already committed; a missed notice must not undo it.
            logger.LogWarning(exception, "IFC release {Id} replaced drawings but the site was not notified.", release.Id);
        }
    }

    private async Task NotifyReleasedAsync(IfcRelease release, CancellationToken ct)
    {
        var recipientIds = release.Recipients
            .Where(recipient => recipient.RecipientUserId.HasValue)
            .Select(recipient => recipient.RecipientUserId!.Value)
            .Distinct()
            .ToList();
        if (notifications is null || recipientIds.Count == 0) return;
        try
        {
            var project = await db.DesignProjects.AsNoTracking()
                .Where(item => item.Id == release.DesignProjectId)
                .Select(item => new { item.ProjectCode, item.OperationalProjectId })
                .SingleAsync(ct);
            await notifications.NotifyManyFromTemplateAsync(recipientIds, ReleasedTemplateCode,
                new Dictionary<string, string>
                {
                    ["releaseNumber"] = release.ReleaseNumber,
                    ["title"] = release.Title,
                    ["projectCode"] = project.ProjectCode,
                    ["drawingCount"] = release.Items.Count.ToString(),
                },
                "IfcRelease", release.Id,
                $"/admin/procurement-control?projectId={project.OperationalProjectId}&tab=ifc");
        }
        catch (Exception exception)
        {
            // The release is already committed; a missed notice must not undo it.
            logger.LogWarning(exception, "IFC release {Id} was issued but recipients were not notified.", release.Id);
        }
    }

    public async Task<IfcReleaseResponse> CancelAsync(int id, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.IfcReleases.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new IfcReleaseOperationException($"Phiếu IFC #{id} không tồn tại.");
        EnsureDraft(entity, "huỷ");
        entity.Status = IfcReleaseStatus.Cancelled;
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetAsync(id, ct))!;
    }

    // ------------------------------ Helpers ---------------------------------

    private static void EnsureDraft(IfcRelease entity, string action)
    {
        if (entity.Status is IfcReleaseStatus.PendingCheck or IfcReleaseStatus.PendingApproval)
            throw Refusal("IFC_PENDING_LOCKED");
        if (entity.Status != IfcReleaseStatus.Draft)
        {
            throw new IfcReleaseOperationException(
                $"Không thể {action}: phiếu đã ở trạng thái {entity.Status}.", "IFC_NOT_DRAFT");
        }
    }

    private async Task<string> AllocateReleaseNumberAsync(int designProjectId, CancellationToken ct)
    {
        var year = DateTime.UtcNow.Year;
        var prefix = $"IFC-{year}-";
        var used = await db.IfcReleases
            .Where(r => r.DesignProjectId == designProjectId
                     && r.ReleaseNumber.StartsWith(prefix))
            .Select(r => r.ReleaseNumber)
            .ToListAsync(ct);
        var maxSeq = used
            .Select(c =>
            {
                var idx = c.LastIndexOf('-');
                if (idx < 0 || idx == c.Length - 1) return 0;
                return int.TryParse(c[(idx + 1)..], out var n) ? n : 0;
            })
            .DefaultIfEmpty(0)
            .Max();
        return $"{prefix}{maxSeq + 1:D3}";
    }

    private record LabelBundle(
        Dictionary<string, string> DisciplineByCode,
        Dictionary<string, string> RecipientByCode);

    private async Task<LabelBundle> LookupLabelsAsync(IEnumerable<IfcRelease> rows, CancellationToken ct)
    {
        var disciplineCodes = rows.SelectMany(r => r.Items.Select(i => i.ShopDrawing?.DisciplineCode))
            .Where(c => !string.IsNullOrEmpty(c))
            .Cast<string>()
            .Distinct().ToList();
        var recipientCodes = rows.SelectMany(r => r.Recipients.Select(x => x.RecipientTypeCode))
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct().ToList();
        var disciplineMap = disciplineCodes.Count == 0
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : await db.MasterDataOptions.AsNoTracking()
                .Where(m => m.Category == DisciplineCategory && disciplineCodes.Contains(m.Code))
                .ToDictionaryAsync(m => m.Code, m => m.Name, StringComparer.OrdinalIgnoreCase, ct);
        var recipientMap = recipientCodes.Count == 0
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : await db.MasterDataOptions.AsNoTracking()
                .Where(m => m.Category == RecipientCategory && recipientCodes.Contains(m.Code))
                .ToDictionaryAsync(m => m.Code, m => m.Name, StringComparer.OrdinalIgnoreCase, ct);
        return new LabelBundle(disciplineMap, recipientMap);
    }

    private static IfcReleaseOperationException PrimaryFileError(IfcReleaseItem item, string code, string message) =>
        new($"{item.ShopDrawing.DrawingCode}: {message}", code, item.ShopDrawing.DrawingCode);

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static IfcReleaseResponse Map(
        IfcRelease r,
        IReadOnlyDictionary<string, string> disciplineByCode,
        IReadOnlyDictionary<string, string> recipientByCode) => new()
        {
            Id = r.Id,
            DesignProjectId = r.DesignProjectId,
            DesignProjectCode = r.DesignProject?.ProjectCode,
            ReleaseNumber = r.ReleaseNumber,
            Title = r.Title,
            ReleaseDate = r.ReleaseDate.HasValue ? DateTime.SpecifyKind(r.ReleaseDate.Value, DateTimeKind.Utc) : null,
            IssuedByUserId = r.IssuedByUserId,
            IssuedByName = r.IssuedBy?.FullName,
            Status = r.Status.ToString(),
            Note = r.Note,
            Items = r.Items.Select(i => new IfcReleaseItemResponse
            {
                Id = i.Id,
                ShopDrawingId = i.ShopDrawingId,
                DrawingCode = i.ShopDrawing?.DrawingCode,
                Title = i.ShopDrawing?.Title,
                DisciplineCode = i.ShopDrawing?.DisciplineCode,
                DisciplineLabel = i.ShopDrawing?.DisciplineCode is null ? null
                    : disciplineByCode.TryGetValue(i.ShopDrawing.DisciplineCode, out var dl) ? dl : null,
                Status = i.ShopDrawing?.Status.ToString(),
            }).ToList(),
            Recipients = r.Recipients.Select(x => new IfcReleaseRecipientResponse
            {
                Id = x.Id,
                RecipientUserId = x.RecipientUserId,
                AcknowledgedByUserId = x.AcknowledgedByUserId,
                AcknowledgedByName = x.AcknowledgedByUser?.FullName,
                Name = x.Name,
                RecipientTypeCode = x.RecipientTypeCode,
                RecipientTypeLabel = recipientByCode.TryGetValue(x.RecipientTypeCode, out var rl) ? rl : null,
                AcknowledgedAt = x.AcknowledgedAt.HasValue ? DateTime.SpecifyKind(x.AcknowledgedAt.Value, DateTimeKind.Utc) : null,
                AcknowledgementNote = x.AcknowledgementNote,
            }).ToList(),
            CreatedAt = r.CreatedAt,
            UpdatedAt = r.UpdatedAt,
        };
}
