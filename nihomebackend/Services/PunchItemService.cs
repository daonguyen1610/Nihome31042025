using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Slice-1 implementation of <see cref="IPunchItemService"/> for the
/// NIH-146 punch list. Owns the Open → InProgress → Fixed → Verified
/// state machine, the reopen counter, and the overdue roll-up used by
/// the list header.
/// </summary>
public class PunchItemService(
    AppDbContext db,
    ILogger<PunchItemService> logger,
    IProjectAccessService access) : IPunchItemService
{
    private const int MaxPageSize = 200;
    private const int MaxBulkDelete = 100;
    public const string DesignPunchRequiresDossierCode = "DESIGN_PUNCH_REQUIRES_DOSSIER";
    public const string SourceDossierFixedCode = "PUNCH_SOURCE_DOSSIER_FIXED";
    public const string SourceDossierDesignOnlyCode = "PUNCH_SOURCE_DOSSIER_DESIGN_ONLY";

    public async Task<PunchItemListResponse> ListAsync(PunchItemListParams p, CancellationToken ct = default,
        IReadOnlySet<int>? accessibleProjectIds = null)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 50 : p.PageSize, 1, MaxPageSize);

        var q = db.PunchItems
            .AsNoTracking()
            .Include(pi => pi.DesignProject)
            .Include(pi => pi.OperationalProject)
            .Include(pi => pi.Assignee)
            .Include(pi => pi.VerifiedBy)
            .Include(pi => pi.ResponsibleDesignUser)
            .Include(pi => pi.RootCauseConfirmedBy)
            .AsQueryable();

        if (accessibleProjectIds is not null) q = q.Where(pi => accessibleProjectIds.Contains(pi.OperationalProjectId));
        if (p.OperationalProjectId.HasValue) q = q.Where(pi => pi.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) q = q.Where(pi => pi.DesignProjectId == p.DesignProjectId.Value);
        if (p.AssigneeUserId.HasValue) q = q.Where(pi => pi.AssigneeUserId == p.AssigneeUserId.Value);

        if (!string.IsNullOrWhiteSpace(p.Status))
        {
            var statuses = p.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<PunchStatus>(s, true, out var v) ? (PunchStatus?)v : null)
                .Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (statuses.Count > 0) q = q.Where(pi => statuses.Contains(pi.Status));
        }
        if (!string.IsNullOrWhiteSpace(p.Severity))
        {
            var severities = p.Severity.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<PunchSeverity>(s, true, out var v) ? (PunchSeverity?)v : null)
                .Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (severities.Count > 0) q = q.Where(pi => severities.Contains(pi.Severity));
        }

        var today = await DisplaySettings.TodayAsync(db, ct);
        if (p.DueFrom != null) q = q.Where(pi => pi.Deadline >= p.DueFrom);
        if (p.DueTo != null) q = q.Where(pi => pi.Deadline <= p.DueTo);
        if (p.OpenOnly == true)
        {
            q = q.Where(pi => pi.Status != PunchStatus.Verified && pi.Status != PunchStatus.Cancelled);
        }
        if (p.OverdueOnly == true)
        {
            q = q.Where(pi => pi.Deadline != null && pi.Deadline < today
                           && pi.Status != PunchStatus.Verified
                           && pi.Status != PunchStatus.Cancelled);
        }

        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            q = q.Where(pi => EF.Functions.Like(pi.Title, $"%{term}%")
                           || EF.Functions.Like(pi.PunchCode, $"%{term}%")
                           || (pi.Location != null && EF.Functions.Like(pi.Location, $"%{term}%"))
                           || (pi.Description != null && EF.Functions.Like(pi.Description, $"%{term}%")));
        }

        var total = await q.CountAsync(ct);
        var rows = await q
            // Critical + Overdue first — brings attention to what matters.
            // The column holds the name, so sorting on it would be alphabetical: rank by value.
            .OrderByDescending(pi => pi.Severity == PunchSeverity.Critical ? 3
                : pi.Severity == PunchSeverity.High ? 2
                : pi.Severity == PunchSeverity.Medium ? 1 : 0)
            .ThenBy(pi => pi.Deadline ?? DateOnly.MaxValue)
            .ThenBy(pi => pi.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        // Roll-up on the project-scoped set (drop status/severity/search
        // filters) so the header pills track the whole project workload.
        var scope = db.PunchItems.AsNoTracking();
        if (accessibleProjectIds is not null) scope = scope.Where(pi => accessibleProjectIds.Contains(pi.OperationalProjectId));
        if (p.OperationalProjectId.HasValue) scope = scope.Where(pi => pi.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) scope = scope.Where(pi => pi.DesignProjectId == p.DesignProjectId.Value);
        if (p.AssigneeUserId.HasValue) scope = scope.Where(pi => pi.AssigneeUserId == p.AssigneeUserId.Value);
        var statusCounts = await scope
            .GroupBy(pi => pi.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status.ToString(), x => x.Count, ct);
        var overdueCount = await scope.CountAsync(pi => pi.Deadline != null && pi.Deadline < today
            && pi.Status != PunchStatus.Verified
            && pi.Status != PunchStatus.Cancelled, ct);

        return new PunchItemListResponse
        {
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = rows.Select(r => Map(r, today)).ToList(),
            StatusCounts = statusCounts,
            OverdueCount = overdueCount,
        };
    }

    public async Task<PunchItemResponse?> GetAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.PunchItems
            .AsNoTracking()
            .Include(pi => pi.DesignProject)
            .Include(pi => pi.OperationalProject)
            .Include(pi => pi.Assignee)
            .Include(pi => pi.VerifiedBy)
            .Include(pi => pi.ResponsibleDesignUser)
            .Include(pi => pi.RootCauseConfirmedBy)
            .FirstOrDefaultAsync(pi => pi.Id == id, ct);
        return entity is null ? null : Map(entity, await DisplaySettings.TodayAsync(db, ct));
    }

    public async Task<PunchItemResponse> CreateAsync(CreatePunchItemRequest request, int callerUserId, CancellationToken ct = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new PunchItemOperationException("Tiêu đề là bắt buộc.");
        }
        if (!Enum.TryParse<PunchSeverity>(request.Severity, true, out var severity))
        {
            throw new PunchItemOperationException($"Mức độ '{request.Severity}' không hợp lệ.");
        }
        var rootCause = ParseRootCause(request.RootCause);
        var project = await ConstructionProjectKey.FindDossierAsync(db, request.DesignProjectId, ct);
        var operationalProjectId = await ConstructionProjectKey.ResolveAsync(db, request.OperationalProjectId, project, ct);
        if (request.AssigneeUserId.HasValue &&
            !await db.Users.AnyAsync(u => u.Id == request.AssigneeUserId.Value, ct))
        {
            throw new PunchItemOperationException($"Người xử lý #{request.AssigneeUserId} không tồn tại.");
        }
        await ConstructionProjectKey.RequireAssigneeAsync(access, request.AssigneeUserId, operationalProjectId, "assigneeUserId", ct);
        await ValidateRootCauseAsync(project, rootCause, request.ResponsibleDesignUserId, request.RootCauseNote, ct);

        var code = (request.PunchCode ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(code))
        {
            code = await AllocatePunchCodeAsync(operationalProjectId, ct);
        }
        else if (await db.PunchItems.AnyAsync(pi => pi.OperationalProjectId == operationalProjectId && pi.PunchCode == code, ct))
        {
            throw new PunchItemOperationException($"Mã lỗi '{code}' đã được dùng trong dự án này.");
        }

        var entity = new PunchItem
        {
            DesignProjectId = request.DesignProjectId,
            OperationalProjectId = operationalProjectId,
            PunchCode = code,
            Title = title,
            Description = TrimOrNull(request.Description),
            Location = TrimOrNull(request.Location),
            Severity = severity,
            RootCause = rootCause,
            ResponsibleDesignUserId = request.ResponsibleDesignUserId,
            RootCauseNote = TrimOrNull(request.RootCauseNote),
            AssigneeUserId = request.AssigneeUserId,
            Deadline = request.Deadline,
            Note = TrimOrNull(request.Note),
            Status = PunchStatus.Open,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        db.PunchItems.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            throw new ConstructionCodeConflictException();
        }
        logger.LogInformation("PunchItem {Id} ({Code}) raised on project {ProjectId}",
            entity.Id, entity.PunchCode, entity.OperationalProjectId);
        return (await GetAsync(entity.Id, ct))!;
    }

    public async Task<PunchItemResponse?> UpdateAsync(int id, UpdatePunchItemRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.PunchItems.FirstOrDefaultAsync(pi => pi.Id == id, ct);
        if (entity is null) return null;
        // Locked once Verified — the fix has been signed off, no more
        // metadata drift. Cancelled rows are also frozen.
        if (entity.Status == PunchStatus.Verified || entity.Status == PunchStatus.Cancelled)
        {
            throw new PunchItemOperationException(
                "Không chỉnh sửa được khi lỗi đã ở trạng thái Đã xác nhận hoặc Đã huỷ.");
        }

        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new PunchItemOperationException("Tiêu đề là bắt buộc.");
        }
        if (!Enum.TryParse<PunchSeverity>(request.Severity, true, out var severity))
        {
            throw new PunchItemOperationException($"Mức độ '{request.Severity}' không hợp lệ.");
        }
        var rootCause = ParseRootCause(request.RootCause);
        if (request.AssigneeUserId.HasValue &&
            !await db.Users.AnyAsync(u => u.Id == request.AssigneeUserId.Value, ct))
        {
            throw new PunchItemOperationException($"Người xử lý #{request.AssigneeUserId} không tồn tại.");
        }
        if (request.AssigneeUserId != entity.AssigneeUserId)
            await ConstructionProjectKey.RequireAssigneeAsync(access, request.AssigneeUserId, entity.OperationalProjectId, "assigneeUserId", ct);
        // An unchanged classification stays valid, so an item whose dossier was unlinked can still be edited.
        // The note only decides validity for the other causes.
        if (rootCause != entity.RootCause || request.ResponsibleDesignUserId != entity.ResponsibleDesignUserId ||
            rootCause != PunchRootCause.Design && TrimOrNull(request.RootCauseNote) != entity.RootCauseNote)
        {
            var project = await FindSourceDossierAsync(entity.DesignProjectId, ct);
            await ValidateRootCauseAsync(project, rootCause, request.ResponsibleDesignUserId, request.RootCauseNote, ct);
        }

        entity.Title = title;
        entity.Description = TrimOrNull(request.Description);
        entity.Location = TrimOrNull(request.Location);
        entity.Severity = severity;
        entity.RootCause = rootCause;
        entity.ResponsibleDesignUserId = request.ResponsibleDesignUserId;
        entity.RootCauseNote = TrimOrNull(request.RootCauseNote);
        entity.AssigneeUserId = request.AssigneeUserId;
        entity.Deadline = request.Deadline;
        entity.ResolutionNote = TrimOrNull(request.ResolutionNote);
        entity.Note = TrimOrNull(request.Note);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PunchItemResponse?> TransitionStatusAsync(int id, TransitionPunchStatusRequest request, int callerUserId, CancellationToken ct = default)
    {
        if (!Enum.TryParse<PunchStatus>(request.Status, true, out var next))
        {
            throw new PunchItemOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
        }
        var entity = await db.PunchItems.FirstOrDefaultAsync(pi => pi.Id == id, ct);
        if (entity is null) return null;

        EnsureTransitionAllowed(entity.Status, next);

        // Reopen bookkeeping — bumping the counter and clearing the
        // verification stamp so a subsequent verify records a fresh one.
        if (next == PunchStatus.Open && entity.Status != PunchStatus.Open)
        {
            entity.ReopenCount += 1;
            entity.VerifiedAt = null;
            entity.VerifiedByUserId = null;
            entity.RootCauseConfirmedAt = null;
            entity.RootCauseConfirmedByUserId = null;
        }
        if (next == PunchStatus.Verified)
        {
            if (!string.IsNullOrWhiteSpace(request.RootCause))
            {
                entity.RootCause = ParseRootCause(request.RootCause);
                entity.ResponsibleDesignUserId = request.ResponsibleDesignUserId;
                entity.RootCauseNote = TrimOrNull(request.RootCauseNote);
            }
            await AttachSourceDossierAsync(entity, request.DesignProjectId, callerUserId, ct);
            var project = await FindSourceDossierAsync(entity.DesignProjectId, ct);
            await ValidateRootCauseAsync(
                project,
                entity.RootCause,
                entity.ResponsibleDesignUserId,
                entity.RootCauseNote,
                ct,
                requireClassification: true);
            entity.VerifiedAt = DateTime.UtcNow;
            entity.VerifiedByUserId = callerUserId;
            entity.RootCauseConfirmedAt = entity.VerifiedAt;
            entity.RootCauseConfirmedByUserId = callerUserId;
        }

        if (!string.IsNullOrWhiteSpace(request.ResolutionNote))
        {
            entity.ResolutionNote = request.ResolutionNote.Trim();
        }
        entity.Status = next;
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("PunchItem {Id} transitioned to {Status} by user {UserId}",
            id, next, callerUserId);
        return await GetAsync(id, ct);
    }

    public const string HasHistoryCode = "PUNCH_HAS_HISTORY";
    private const string HasHistoryMessage =
        "Lỗi đã có ảnh, video hoặc ghim nên không xoá được, hồ sơ phải giữ lại. " +
        "Nếu ghi nhầm và lỗi chưa xác nhận thì dùng \"Huỷ lỗi\".";

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.PunchItems.FirstOrDefaultAsync(pi => pi.Id == id, ct);
        if (entity is null) return false;
        if ((await WithHistoryAsync([id], ct)).Count > 0)
            throw new PunchItemOperationException(HasHistoryMessage, HasHistoryCode);
        db.PunchItems.Remove(entity);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("PunchItem {Id} deleted", id);
        return true;
    }

    public async Task<PunchItemBulkDeleteResponse> BulkDeleteAsync(IReadOnlyList<int> ids, CancellationToken ct = default)
    {
        if (ids is null || ids.Count == 0)
        {
            throw new PunchItemOperationException("Danh sách lỗi cần xoá là bắt buộc.");
        }
        if (ids.Count > MaxBulkDelete)
        {
            throw new PunchItemOperationException(
                $"Chỉ xoá tối đa {MaxBulkDelete} lỗi mỗi lần.");
        }
        var distinctIds = ids.Distinct().ToList();
        var rows = await db.PunchItems.Where(pi => distinctIds.Contains(pi.Id)).ToListAsync(ct);
        var response = new PunchItemBulkDeleteResponse { Requested = distinctIds.Count };
        var found = rows.Select(r => r.Id).ToHashSet();
        foreach (var missing in distinctIds.Where(id => !found.Contains(id)))
        {
            response.Failures.Add(new PunchItemBulkDeleteFailure
            {
                Id = missing,
                Message = $"Lỗi #{missing} không tồn tại.",
            });
        }
        var kept = await WithHistoryAsync([.. found], ct);
        foreach (var row in rows.Where(r => kept.Contains(r.Id)))
        {
            response.Failures.Add(new PunchItemBulkDeleteFailure
            {
                Id = row.Id,
                PunchCode = row.PunchCode,
                Code = HasHistoryCode,
                Message = HasHistoryMessage,
            });
        }
        rows.RemoveAll(r => kept.Contains(r.Id));
        if (rows.Count > 0)
        {
            db.PunchItems.RemoveRange(rows);
            await db.SaveChangesAsync(ct);
            response.Deleted = rows.Count;
        }
        return response;
    }

    // A punch item with photos, videos or pins is a record to keep. The foreign keys stop a racing upload.
    private async Task<HashSet<int>> WithHistoryAsync(int[] ids, CancellationToken ct) =>
        [.. await db.PunchEvidence.Where(e => ids.Contains(e.PunchItemId)).Select(e => e.PunchItemId)
            .Union(db.PunchPins.Where(p => ids.Contains(p.PunchItemId)).Select(p => p.PunchItemId))
            .ToListAsync(ct)];

    // ------------------------------ Helpers ---------------------------------

    private async Task<string> AllocatePunchCodeAsync(int projectId, CancellationToken ct)
    {
        var used = await db.PunchItems
            .Where(pi => pi.OperationalProjectId == projectId)
            .Select(pi => pi.PunchCode)
            .ToListAsync(ct);
        var maxSeq = used
            .Select(c =>
            {
                var idx = c.LastIndexOf('-');
                if (idx < 0 || idx == c.Length - 1) return 0;
                return int.TryParse(c[(idx + 1)..], out var n) ? n : 0;
            })
            .DefaultIfEmpty(0).Max();
        return $"P-{maxSeq + 1:D3}";
    }

    /// <summary>
    /// Slice-1 state machine for a punch item:
    /// <list type="bullet">
    ///   <item>Open → InProgress | Cancelled</item>
    ///   <item>InProgress → Fixed | Open (reopen while still triaging) | Cancelled</item>
    ///   <item>Fixed → Verified (accept) | Open (rejection — fix wasn't right) | Cancelled</item>
    ///   <item>Verified → Open (post-acceptance defect appears)</item>
    ///   <item>Cancelled is terminal — reopen requires creating a new item</item>
    /// </list>
    /// </summary>
    private static void EnsureTransitionAllowed(PunchStatus from, PunchStatus to)
    {
        // Idempotent, except Verified: a second verify would restamp the sign-off and could reclassify it.
        if (from == to && to != PunchStatus.Verified) return;
        bool ok = (from, to) switch
        {
            (PunchStatus.Open, PunchStatus.InProgress) => true,
            (PunchStatus.Open, PunchStatus.Cancelled) => true,

            (PunchStatus.InProgress, PunchStatus.Fixed) => true,
            (PunchStatus.InProgress, PunchStatus.Open) => true,
            (PunchStatus.InProgress, PunchStatus.Cancelled) => true,

            (PunchStatus.Fixed, PunchStatus.Verified) => true,
            (PunchStatus.Fixed, PunchStatus.Open) => true,
            (PunchStatus.Fixed, PunchStatus.Cancelled) => true,

            (PunchStatus.Verified, PunchStatus.Open) => true,

            _ => false,
        };
        if (!ok)
        {
            throw new PunchItemOperationException($"Không thể chuyển từ '{from}' sang '{to}'.");
        }
    }

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static PunchRootCause ParseRootCause(string? value)
    {
        if (Enum.TryParse<PunchRootCause>(value, true, out var rootCause)) return rootCause;
        throw new PunchItemOperationException($"Nguyên nhân lỗi '{value}' không hợp lệ.");
    }

    // The CM verifier learns the cause at verify, so an item recorded without a source dossier gets one here, once.
    private async Task AttachSourceDossierAsync(PunchItem entity, int? dossierId, int callerUserId, CancellationToken ct)
    {
        if (dossierId is not { } id || id == entity.DesignProjectId) return;
        if (entity.RootCause != PunchRootCause.Design)
            throw new PunchItemOperationException(
                "Chỉ gắn hồ sơ thiết kế nguồn khi nguyên nhân lỗi là Thiết kế. Bỏ chọn hồ sơ, hoặc chọn nguyên nhân Thiết kế.",
                SourceDossierDesignOnlyCode, "designProjectId");
        if (entity.DesignProjectId is not null)
            throw new PunchItemOperationException(
                "Lỗi này đã có hồ sơ thiết kế nguồn và không đổi được. Bỏ chọn hồ sơ khác rồi xác nhận lại.",
                SourceDossierFixedCode, "designProjectId");
        if (!await db.DesignProjects.AnyAsync(project => project.Id == id && project.OperationalProjectId == entity.OperationalProjectId, ct))
            throw new PunchItemOperationException(
                "Hồ sơ thiết kế nguồn thuộc Dự án khác. Chọn hồ sơ thiết kế của Dự án này, hoặc bỏ trống.",
                ConstructionProjectKey.OtherProjectCode, "designProjectId");
        if (!await access.CanViewDesignProjectAsync(callerUserId, id, ct))
            throw new PunchItemOperationException(
                ConstructionProjectKey.DossierForbiddenMessage, ConstructionProjectKey.DossierForbiddenCode, "designProjectId");
        entity.DesignProjectId = id;
        logger.LogInformation("PunchItem {Id} source dossier {DossierId} attached at verify by user {UserId}",
            entity.Id, id, callerUserId);
    }

    private async Task<DesignProject?> FindSourceDossierAsync(int? dossierId, CancellationToken ct) =>
        dossierId is { } id ? await db.DesignProjects.FirstOrDefaultAsync(item => item.Id == id, ct) : null;

    private async Task ValidateRootCauseAsync(
        DesignProject? project,
        PunchRootCause rootCause,
        int? responsibleDesignUserId,
        string? rootCauseNote,
        CancellationToken ct,
        bool requireClassification = false)
    {
        if (requireClassification && rootCause == PunchRootCause.Unclassified)
            throw new PunchItemOperationException("Phải phân loại nguyên nhân trước khi xác nhận lỗi.");
        if (rootCause == PunchRootCause.Other && string.IsNullOrWhiteSpace(rootCauseNote))
            throw new PunchItemOperationException("Phải nhập ghi chú khi nguyên nhân lỗi là Khác.");
        if (rootCause != PunchRootCause.Design)
        {
            if (responsibleDesignUserId.HasValue)
                throw new PunchItemOperationException("Chỉ gán người thiết kế chịu trách nhiệm cho lỗi Thiết kế.");
            return;
        }
        if (project is null)
            throw new PunchItemOperationException(
                "Lỗi do Thiết kế cần hồ sơ thiết kế nguồn của Dự án. Chọn hồ sơ thiết kế nguồn, hoặc chọn nguyên nhân khác.",
                DesignPunchRequiresDossierCode, "designProjectId");
        if (!responsibleDesignUserId.HasValue)
            throw new PunchItemOperationException("Phải chọn người thiết kế chịu trách nhiệm cho lỗi Thiết kế.");
        var isActiveUser = await db.Users.AsNoTracking()
            .AnyAsync(user => user.Id == responsibleDesignUserId && user.IsActive, ct);
        var isDesignMember = isActiveUser && (project.DesignLeadUserId == responsibleDesignUserId ||
            (project.OperationalProjectId.HasValue && await db.OperationalProjectMembers.AsNoTracking()
                .AnyAsync(member => member.OperationalProjectId == project.OperationalProjectId &&
                    member.UserId == responsibleDesignUserId && member.EndedAt == null &&
                    member.Roles.Any(role => role.EndedAt == null &&
                        (member.DesignProjectId == project.Id || member.DesignProjectId == null && role.Scope == ProjectRoleScope.Project) &&
                        (role.RoleCode == ProjectTeamRoleCode.DesignLead ||
                         role.RoleCode == ProjectTeamRoleCode.Architect ||
                         role.RoleCode == ProjectTeamRoleCode.StructuralEngineer ||
                         role.RoleCode == ProjectTeamRoleCode.MepEngineer ||
                         role.RoleCode == ProjectTeamRoleCode.InteriorDesigner)), ct)));
        if (!isDesignMember)
            throw new PunchItemOperationException(
                "Người chịu trách nhiệm phải thuộc đội thiết kế đang hoạt động của đúng luồng hoặc có vai trò chung toàn Dự án. Chọn lại người chịu trách nhiệm phù hợp.",
                "PUNCH_DESIGN_MEMBER_INVALID", "responsibleDesignUserId");
    }

    private static PunchItemResponse Map(PunchItem pi, DateOnly today) => new()
    {
        Id = pi.Id,
        OperationalProjectId = pi.OperationalProjectId,
        OperationalProjectCode = pi.OperationalProject?.Code,
        OperationalProjectName = pi.OperationalProject?.Name,
        DesignProjectId = pi.DesignProjectId,
        DesignProjectCode = pi.DesignProject?.ProjectCode,
        DesignProjectName = pi.DesignProject?.Name,
        PunchCode = pi.PunchCode,
        Title = pi.Title,
        Description = pi.Description,
        Location = pi.Location,
        Severity = pi.Severity.ToString(),
        Status = pi.Status.ToString(),
        RootCause = pi.RootCause.ToString(),
        ResponsibleDesignUserId = pi.ResponsibleDesignUserId,
        ResponsibleDesignUserName = pi.ResponsibleDesignUser?.FullName,
        RootCauseNote = pi.RootCauseNote,
        RootCauseConfirmedAt = pi.RootCauseConfirmedAt,
        RootCauseConfirmedByUserId = pi.RootCauseConfirmedByUserId,
        RootCauseConfirmedByName = pi.RootCauseConfirmedBy?.FullName,
        AssigneeUserId = pi.AssigneeUserId,
        AssigneeName = pi.Assignee?.FullName,
        Deadline = pi.Deadline,
        ResolutionNote = pi.ResolutionNote,
        ReopenCount = pi.ReopenCount,
        VerifiedAt = pi.VerifiedAt,
        VerifiedByUserId = pi.VerifiedByUserId,
        VerifiedByName = pi.VerifiedBy?.FullName,
        Note = pi.Note,
        OverdueDays = pi.Deadline is { } deadline && deadline < today
            && pi.Status is not (PunchStatus.Verified or PunchStatus.Cancelled)
            ? today.DayNumber - deadline.DayNumber
            : 0,
        CreatedAt = pi.CreatedAt,
        UpdatedAt = pi.UpdatedAt,
    };
}
