using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Phát sinh (VO, NICON PH-05 / M-10). Approval matrix (Bộ quy trình §6): CHT/QS prepare,
/// Phòng CM checks, the PM approves up to limit B and BGĐ above it. Nobody decides a VO they
/// prepared or checked. Approval writes the contract appendix and a new approved BOQ revision.
/// </summary>
public interface IVariationOrderService
{
    Task<IReadOnlyList<VariationOrderResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null);
    Task<VariationOrderResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<VariationOrderReferencesResponse> GetReferencesAsync(int projectId, CancellationToken ct);
    Task<VariationOrderResponse> CreateAsync(int projectId, VariationOrderUpsertRequest request, int userId, CancellationToken ct);
    Task<VariationOrderResponse?> UpdateAsync(int projectId, int id, VariationOrderUpsertRequest request, int userId, CancellationToken ct);
    Task<VariationOrderResponse?> SubmitAsync(int projectId, int id, string? rowVersion, int userId, CancellationToken ct);
    Task<VariationOrderResponse?> CheckAsync(int projectId, int id, VariationOrderDecisionRequest request, int userId, CancellationToken ct,
        int? actedByUserId = null);
    Task<VariationOrderResponse?> DecideAsync(int projectId, int id, VariationOrderDecisionRequest request, int userId, CancellationToken ct,
        int? actedByUserId = null);
    Task<decimal?> GetApprovalLimitAsync(CancellationToken ct);
    Task<decimal?> SetApprovalLimitAsync(decimal? limit, CancellationToken ct);
}

public sealed class VariationOrderService(
    AppDbContext db,
    IPermissionService permissions,
    ILogger<VariationOrderService> logger,
    VariationOrderEmails? approvalEmails = null,
    ContractAppendixEmails? appendixEmails = null,
    INotificationService? notifications = null) : IVariationOrderService
{
    public const string OverLimitPermission = "construction.variation-orders.approve-over-limit";

    public async Task<IReadOnlyList<VariationOrderResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        var query = Query().AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            ;
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        var ordered = query.OrderByDescending(x => x.Number);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        return Map(items);
    }

    public async Task<VariationOrderResponse?> GetAsync(int projectId, int id, CancellationToken ct)
    {
        var entity = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        return entity is null ? null : Map([entity])[0];
    }

    public async Task<VariationOrderReferencesResponse> GetReferencesAsync(int projectId, CancellationToken ct)
    {
        var contracts = await SignedContracts(projectId).OrderBy(x => x.ContractNumber)
            .Select(x => new VariationOrderContractOption(x.Id, x.ContractNumber, x.Customer.Name)).ToListAsync(ct);
        var revision = await CurrentBoqAsync(projectId, ct);
        var lines = new List<VariationOrderBoqLineOption>();
        if (revision is not null)
        {
            var source = await db.ProjectBoqLines.AsNoTracking().Where(x => x.ProjectBoqRevisionId == revision.Value.Id)
                .OrderBy(x => x.SortOrder).ToListAsync(ct);
            var committed = await CommittedAsync(source.Select(x => x.Id).ToList(), ct);
            lines.AddRange(source.Select(x => new VariationOrderBoqLineOption(x.Id, x.ItemCode, x.Description, x.Unit,
                x.ApprovedQuantity, x.BudgetUnitPrice, committed.GetValueOrDefault(x.Id))));
        }
        return new(contracts, revision?.Id, revision?.Number, lines, await GetApprovalLimitAsync(ct),
            await ProjectManagerAsync(projectId, ct));
    }

    public async Task<VariationOrderResponse> CreateAsync(int projectId, VariationOrderUpsertRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        await EnsureMutableProjectAsync(projectId, returning: false, ct);
        var revision = await CurrentBoqAsync(projectId, ct)
            ?? throw Error("Dự án chưa có BOQ thi công được duyệt để lập phát sinh.");
        var number = (await db.VariationOrders.Where(x => x.OperationalProjectId == projectId)
            .MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
        var entity = new VariationOrder
        {
            OperationalProjectId = projectId,
            Number = number,
            PreparedByUserId = userId,
            SourceBoqRevisionId = revision.Id,
        };
        await ApplyAsync(entity, request, projectId, revision.Id, ct);
        db.VariationOrders.Add(entity);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("VO {Number} created on project {ProjectId} by {UserId}", number, projectId, userId);
        return (await GetAsync(projectId, entity.Id, ct))!;
    }

    public async Task<VariationOrderResponse?> UpdateAsync(int projectId, int id, VariationOrderUpsertRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        await EnsureMutableProjectAsync(projectId, returning: false, ct);
        var entity = await db.VariationOrders.Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status is not (VariationOrderStatus.Draft or VariationOrderStatus.Returned))
            throw Error("Chỉ sửa được phát sinh đang nháp hoặc bị trả lại.");
        if (entity.PreparedByUserId != userId) throw Error("Chỉ người lập được sửa phát sinh này.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        // A returned VO is re-based on the BOQ approved since, so its quantities stay meaningful.
        var revision = await CurrentBoqAsync(projectId, ct) ?? throw Error("Dự án chưa có BOQ thi công được duyệt.");
        entity.SourceBoqRevisionId = revision.Id;
        db.VariationOrderLines.RemoveRange(entity.Lines);
        entity.Lines = [];
        await ApplyAsync(entity, request, projectId, revision.Id, ct);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<VariationOrderResponse?> SubmitAsync(int projectId, int id, string? rowVersion, int userId, CancellationToken ct)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        await EnsureMutableProjectAsync(projectId, returning: false, ct);
        var entity = await db.VariationOrders.Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status == VariationOrderStatus.Submitted) return await GetAsync(projectId, id, ct);
        if (entity.Status is not (VariationOrderStatus.Draft or VariationOrderStatus.Returned))
            throw Error("Chỉ gửi được phát sinh đang nháp hoặc bị trả lại.");
        if (entity.PreparedByUserId != userId) throw Error("Chỉ người lập được gửi phát sinh này.");
        EnsurePrices(entity);
        if (approvalEmails is not null) await approvalEmails.EnsureCheckersAsync(entity, ct);
        CrmConcurrency.Apply(db, entity, rowVersion);
        entity.Status = VariationOrderStatus.Submitted;
        entity.SubmittedAt = DateTime.UtcNow;
        entity.CheckedByUserId = null;
        entity.CheckedAt = null;
        entity.UpdatedAt = DateTime.UtcNow;
        if (approvalEmails is not null) await approvalEmails.EnqueueCheckRequestsAsync(entity, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<VariationOrderResponse?> CheckAsync(int projectId, int id, VariationOrderDecisionRequest request, int userId, CancellationToken ct,
        int? actedByUserId = null)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        await EnsureMutableProjectAsync(projectId, returning: !request.Approved, ct);
        var entity = await db.VariationOrders.Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status != VariationOrderStatus.Submitted) throw Error("Phát sinh không ở bước Phòng CM kiểm tra.");
        if (!ApprovalDecisionRules.VariationOrderMayBeChecked(entity.PreparedByUserId, userId))
            throw Error("Người lập không được tự kiểm tra phát sinh.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        if (!request.Approved)
        {
            Return(entity, request.Reason, userId, now);
            if (approvalEmails is not null)
                await approvalEmails.EnqueueResultAsync(VariationOrderEmails.CheckReturned, entity, userId, actedByUserId, entity.ReturnReason, ct);
        }
        else
        {
            EnsurePrices(entity);
            var limit = await GetApprovalLimitAsync(ct);
            entity.Status = VariationOrderStatus.Checked;
            entity.CheckedByUserId = userId;
            entity.CheckedAt = now;
            entity.ApprovalLimit = limit;
            // Increases and reductions both count, so one cannot hide the other.
            entity.RequiresBoardApproval = ApprovalDecisionRules.RequiresBoardApproval(GrossAbsoluteAmount(entity), limit);
            if (approvalEmails is not null)
            {
                await approvalEmails.EnsureDecidersAsync(entity, ct);
                await approvalEmails.EnqueueCheckedAsync(entity, userId, actedByUserId, ct);
            }
        }
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<VariationOrderResponse?> DecideAsync(int projectId, int id, VariationOrderDecisionRequest request, int userId, CancellationToken ct,
        int? actedByUserId = null)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        await EnsureMutableProjectAsync(projectId, returning: !request.Approved, ct);
        // Approval moves split requests to the new BOQ revision, so no submit may split one meanwhile.
        await ProcurementService.LockBoqReservationsAsync(db, projectId, ct);
        var entity = await db.VariationOrders.Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status != VariationOrderStatus.Checked) throw Error("Phát sinh chưa được Phòng CM kiểm tra.");
        var board = await permissions.HasAsync(userId, OverLimitPermission, ct);
        // Role 4 of the NICON role table: the PM who runs this project approves VOs up to limit B.
        switch (ApprovalDecisionRules.VariationOrderDecisionBlockOf(entity.PreparedByUserId, entity.CheckedByUserId,
                    entity.RequiresBoardApproval, board, await ProjectManagerAsync(projectId, ct), userId))
        {
            case VariationOrderDecisionBlock.Involved:
                throw Error("Người lập hoặc người kiểm tra không được phê duyệt phát sinh này.");
            case VariationOrderDecisionBlock.BoardOnly:
                throw BoardOnlyError(entity.ApprovalLimit);
            case VariationOrderDecisionBlock.ProjectManagerOnly:
                throw Error("Phát sinh trong hạn mức B do PM của dự án phê duyệt.");
        }
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        ContractAppendix? appendix = null;
        if (!request.Approved)
        {
            Return(entity, request.Reason, userId, now);
            if (approvalEmails is not null)
                await approvalEmails.EnqueueResultAsync(VariationOrderEmails.Returned, entity, userId, actedByUserId, entity.ReturnReason, ct);
        }
        else
        {
            EnsurePrices(entity);
            var current = await CurrentBoqAsync(projectId, ct);
            if (current?.Id != entity.SourceBoqRevisionId)
                throw Error("BOQ đã có phiên bản mới sau khi lập phát sinh. Trả lại để người lập cập nhật.");
            if (!await SignedContracts(projectId).AnyAsync(x => x.Id == entity.ContractId, ct))
                throw Error("Hợp đồng không còn ở trạng thái được ký phụ lục.");
            // Material requests may have been approved since the VO was prepared.
            await EnsureReductionsCoveredAsync(entity.Lines, ct);
            // The appendix opens the contract appendix approval: its approvers must be reachable too (FR-036 next step).
            if (entity.ChangesContractPrice && appendixEmails is not null)
                await appendixEmails.EnsureReachableAsync(entity.PreparedByUserId, ct);
            appendix = await ApproveAsync(entity, userId, now, ct);
            if (approvalEmails is not null)
                await approvalEmails.EnqueueResultAsync(VariationOrderEmails.Approved, entity, userId, actedByUserId, null, ct);
        }
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        // The appendix has its id only after the save; its request rows commit in the same transaction.
        if (appendix is not null && appendixEmails is not null)
        {
            await appendixEmails.EnqueueRequestsAsync(appendix, entity.PreparedByUserId, ct);
            await db.SaveChangesAsync(ct);
        }
        List<BoqExcess.Released> released = [];
        if (request.Approved && entity.ResultBoqRevisionId is { } revisionId)
        {
            released = await BoqExcess.RelinkAsync(db, projectId, revisionId, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (notifications is not null)
            await BoqLimitNotices.SendReleasedAsync(db, permissions, notifications, logger, projectId, released);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<decimal?> GetApprovalLimitAsync(CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(x => x.VariationOrderApprovalLimit).FirstOrDefaultAsync(ct);

    public async Task<decimal?> SetApprovalLimitAsync(decimal? limit, CancellationToken ct)
    {
        if (limit is < 0m || (limit.HasValue && decimal.Round(limit.Value, 0) != limit.Value))
            throw Error("Hạn mức B phải là số tiền VND không âm, không có phần lẻ.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.VariationOrderApprovalLimit = limit;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return limit;
    }

    /// <summary>
    /// The BOQ revision that becomes the new MR limit and, when the client pays, a contract appendix.
    /// The appendix is only submitted: it counts in the contract value once contract approvers
    /// approve it (QT-05 step 10, "ký theo luồng ký hợp đồng").
    /// </summary>
    private async Task<ContractAppendix?> ApproveAsync(VariationOrder entity, int userId, DateTime now, CancellationToken ct)
    {
        var code = Code(entity.Number);
        ContractAppendix? appendix = null;
        if (entity.ChangesContractPrice)
        {
            var voNumber = (await db.ContractAppendices.Where(x => x.ContractId == entity.ContractId)
                .MaxAsync(x => (int?)x.VoNumber, ct) ?? 0) + 1;
            appendix = new ContractAppendix
            {
                ContractId = entity.ContractId,
                VoNumber = voNumber,
                Title = $"{code} · {entity.Title}",
                Reason = entity.Reason,
                ValueDelta = entity.TotalAmount,
                Status = ContractAppendixStatus.Submitted,
                SubmittedAt = now,
                // The VO's author sends the appendix, so the person who approved the VO (PM or BGĐ) may still
                // approve it in the contract flow (QT-05 step 10), and the author may not.
                SubmittedByUserId = entity.PreparedByUserId,
                CreatedAt = now,
                CreatedByUserId = userId,
                UpdatedAt = now,
                UpdatedByUserId = userId,
            };
            db.ContractAppendices.Add(appendix);
        }

        var source = await db.ProjectBoqRevisions.AsNoTracking().Include(x => x.Lines).Include(x => x.Sheets)
            .SingleAsync(x => x.Id == entity.SourceBoqRevisionId, ct);
        var nextNumber = await db.ProjectBoqRevisions.Where(x => x.OperationalProjectId == entity.OperationalProjectId)
            .MaxAsync(x => x.RevisionNumber, ct) + 1;
        var deltas = entity.Lines.Where(x => x.ProjectBoqLineId.HasValue)
            .ToDictionary(x => x.ProjectBoqLineId!.Value);
        var lines = source.Lines.OrderBy(x => x.SortOrder).Select(line =>
        {
            var changed = deltas.TryGetValue(line.Id, out var delta);
            var quantity = line.ApprovedQuantity + (changed ? delta!.QuantityDelta : 0m);
            var copy = new ProjectBoqLine
            {
                ItemCode = line.ItemCode,
                Description = line.Description,
                Unit = line.Unit,
                ApprovedQuantity = quantity,
                BudgetUnitPrice = line.BudgetUnitPrice,
                // A line the VO does not touch keeps the amount of the file, which can differ from quantity × price.
                Amount = changed ? RevisedAmount(line, delta!.QuantityDelta) : line.Amount,
                SortOrder = line.SortOrder,
                SheetName = line.SheetName,
                SourceRow = line.SourceRow,
                Stt = line.Stt,
                GroupName = line.GroupName,
                PriceMissing = line.PriceMissing,
            };
            copy.ApplyDetail(line.Detail);
            return copy;
        }).ToList();
        var nextSort = lines.Count == 0 ? 0 : lines.Max(x => x.SortOrder) + 1;
        foreach (var added in entity.Lines.Where(x => !x.ProjectBoqLineId.HasValue).OrderBy(x => x.SortOrder))
        {
            lines.Add(new ProjectBoqLine
            {
                ItemCode = added.ItemCode,
                Description = added.Description,
                Unit = added.Unit,
                ApprovedQuantity = added.QuantityDelta,
                BudgetUnitPrice = added.UnitPrice,
                Amount = NewItemAmount(added),
                SortOrder = nextSort++,
                // A BOQ imported from a workbook keeps its sheets; the VO items get their own.
                SheetName = source.Sheets.Count > 0 ? code : null,
                GroupName = code,
            });
        }
        var sheets = source.Sheets.Count == 0 ? [] : lines.Where(x => x.SheetName != null)
            .GroupBy(x => x.SheetName!).Select((group, index) => new ProjectBoqSheet
            {
                Name = group.Key,
                ItemCount = group.Count(),
                MissingPriceCount = group.Count(x => x.PriceMissing),
                Total = group.Sum(x => x.Amount),
                SortOrder = source.Sheets.FirstOrDefault(sheet => sheet.Name == group.Key)?.SortOrder ?? 1000 + index,
            }).ToList();
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = entity.OperationalProjectId,
            UpstreamContractId = entity.ContractId,
            RevisionNumber = nextNumber,
            Currency = source.Currency,
            Status = ProjectBoqRevisionStatus.Approved,
            SourceContractAppendix = appendix,
            // A kept-file BOQ (FR-004b) totals more than its lines: carry its total and add only what the VO changes.
            CostTotal = source.IsKeptFile
                ? source.CostTotal + lines.Sum(x => x.Amount) - source.Lines.Sum(x => x.Amount)
                : lines.Sum(x => x.Amount),
            PreparedByUserId = entity.PreparedByUserId,
            SubmittedAt = entity.SubmittedAt,
            SubmittedByUserId = entity.PreparedByUserId,
            ApprovedAt = now,
            ApprovedByUserId = userId,
            DecisionReason = $"{code}: {entity.Title}",
            TemplateCode = source.TemplateCode,
            // The file is the content of a kept-file BOQ, so the new version keeps it.
            SourceFileName = source.IsKeptFile ? source.SourceFileName : null,
            SourceSha256 = source.IsKeptFile ? source.SourceSha256 : null,
            SourceWorkbookPath = source.IsKeptFile ? source.SourceWorkbookPath : null,
            // Status history reads prepared → submitted → approved, as for an uploaded BOQ.
            CreatedAt = entity.CreatedAt,
            UpdatedAt = now,
            Lines = lines,
            Sheets = sheets,
        };
        db.ProjectBoqRevisions.Add(revision);
        entity.Status = VariationOrderStatus.Approved;
        entity.ApprovedByUserId = userId;
        entity.ApprovedAt = now;
        entity.ContractAppendix = appendix;
        entity.ResultBoqRevision = revision;
        logger.LogInformation("VO {Code} on project {ProjectId} approved by {UserId}: BOQ revision {Revision}",
            code, entity.OperationalProjectId, userId, nextNumber);
        return appendix;
    }

    private async Task ApplyAsync(VariationOrder entity, VariationOrderUpsertRequest request, int projectId, int revisionId, CancellationToken ct)
    {
        if (!await SignedContracts(projectId).AnyAsync(x => x.Id == request.ContractId, ct))
            throw Error("Chọn hợp đồng khách hàng đã ký của dự án.");
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Reason))
            throw Error("Nhập tiêu đề và lý do phát sinh.");
        if (request.Lines.Count == 0) throw Error("Phát sinh phải có ít nhất một dòng khối lượng.");
        var boq = await db.ProjectBoqLines.AsNoTracking().Where(x => x.ProjectBoqRevisionId == revisionId).ToListAsync(ct);
        var byId = boq.ToDictionary(x => x.Id);
        var codes = boq.Select(x => x.ItemCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var committed = await CommittedAsync(request.Lines.Where(x => x.ProjectBoqLineId.HasValue)
            .Select(x => x.ProjectBoqLineId!.Value).ToList(), ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = new List<VariationOrderLine>();
        foreach (var (input, index) in request.Lines.Select((x, i) => (x, i)))
        {
            if (input.QuantityDelta == 0m || decimal.Round(input.QuantityDelta, 6) != input.QuantityDelta)
                throw Error("Khối lượng phát sinh phải khác 0 và tối đa 6 chữ số thập phân.");
            VariationOrderLine line;
            if (input.ProjectBoqLineId is int lineId)
            {
                if (!byId.TryGetValue(lineId, out var source))
                    throw Error("Dòng BOQ phải thuộc phiên bản BOQ đang được duyệt của dự án.");
                if (!BoqLimitRules.IsSelectable(source.ApprovedQuantity))
                    throw Error($"Mã '{source.ItemCode}' là dòng giảm giá hoặc không có khối lượng, không dùng để phát sinh.");
                var remaining = source.ApprovedQuantity + input.QuantityDelta;
                // A reduction cannot go below what material requests already took on this item.
                if (remaining < committed.GetValueOrDefault(lineId))
                    throw Error($"Không được giảm mã '{source.ItemCode}' xuống dưới khối lượng đã yêu cầu vật tư.");
                var unitPrice = RoundToStored(input.UnitPrice ?? source.BudgetUnitPrice);
                EnsurePrice(source.ItemCode, unitPrice, source.BudgetUnitPrice, request.ChangesContractPrice);
                line = new VariationOrderLine
                {
                    ProjectBoqLineId = lineId,
                    ItemCode = source.ItemCode,
                    Description = source.Description,
                    Unit = source.Unit,
                    UnitPrice = unitPrice,
                };
            }
            else
            {
                var code = input.ItemCode?.Trim().ToUpperInvariant();
                if (string.IsNullOrEmpty(code) || string.IsNullOrWhiteSpace(input.Description) || string.IsNullOrWhiteSpace(input.Unit))
                    throw Error("Hạng mục mới cần mã, mô tả và đơn vị.");
                if (codes.Contains(code)) throw Error($"Mã '{code}' đã có trong BOQ; chọn dòng BOQ đó thay vì thêm mới.");
                if (input.QuantityDelta < 0m) throw Error("Hạng mục mới phải có khối lượng dương.");
                var unitPrice = RoundToStored(input.UnitPrice ?? 0m);
                EnsurePrice(code, unitPrice, boqPrice: null, request.ChangesContractPrice);
                line = new VariationOrderLine
                {
                    ItemCode = code,
                    Description = input.Description.Trim(),
                    Unit = input.Unit.Trim(),
                    UnitPrice = unitPrice,
                };
            }
            if (!seen.Add(line.ItemCode)) throw Error($"Mã '{line.ItemCode}' xuất hiện hai lần trong phát sinh.");
            line.QuantityDelta = input.QuantityDelta;
            line.Amount = Math.Round(input.QuantityDelta * line.UnitPrice, 2, MidpointRounding.AwayFromZero);
            line.SortOrder = index;
            lines.Add(line);
        }
        entity.ContractId = request.ContractId;
        entity.ChangesContractPrice = request.ChangesContractPrice;
        entity.Title = request.Title.Trim();
        entity.Reason = request.Reason.Trim();
        entity.Lines = lines;
        entity.TotalAmount = lines.Sum(x => x.Amount);
    }

    /// <summary>A reduction may not take an item below what material requests already took.</summary>
    private async Task EnsureReductionsCoveredAsync(IEnumerable<VariationOrderLine> lines, CancellationToken ct)
    {
        var reductions = lines.Where(x => x.ProjectBoqLineId.HasValue && x.QuantityDelta < 0m).ToList();
        if (reductions.Count == 0) return;
        var ids = reductions.Select(x => x.ProjectBoqLineId!.Value).ToList();
        var approved = await db.ProjectBoqLines.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.ApprovedQuantity, ct);
        var committed = await CommittedAsync(ids, ct);
        foreach (var line in reductions)
            if (approved.GetValueOrDefault(line.ProjectBoqLineId!.Value) + line.QuantityDelta <
                committed.GetValueOrDefault(line.ProjectBoqLineId.Value))
                throw Error($"Không được giảm mã '{line.ItemCode}' xuống dưới khối lượng đã yêu cầu vật tư.");
    }

    private static void Return(VariationOrder entity, string? reason, int userId, DateTime now)
    {
        if ((reason?.Trim().Length ?? 0) < 3) throw Error("Ghi lý do trả lại (ít nhất 3 ký tự).");
        entity.Status = VariationOrderStatus.Returned;
        entity.ReturnedByUserId = userId;
        entity.ReturnedAt = now;
        entity.ReturnReason = reason!.Trim();
    }

    private IQueryable<VariationOrder> Query() => db.VariationOrders
        .Include(x => x.Contract).Include(x => x.SourceBoqRevision).Include(x => x.ResultBoqRevision)
        .Include(x => x.ContractAppendix)
        .Include(x => x.PreparedBy).Include(x => x.CheckedBy).Include(x => x.ApprovedBy)
        .Include(x => x.ClientConfirmedBy).Include(x => x.ClientConfirmationDocument)
        .Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine);

    private IQueryable<Contract> SignedContracts(int projectId) => db.Contracts.AsNoTracking().Where(x =>
        x.OperationalProjectId == projectId && x.Direction == ContractDirection.Upstream && x.SignedDate != null &&
        (x.Status == ContractStatus.Signed || x.Status == ContractStatus.InProgress || x.Status == ContractStatus.OnHold));

    /// <summary>The approved BOQ material requests are checked against (same rule as Cung ứng).</summary>
    private async Task<(int Id, int Number)?> CurrentBoqAsync(int projectId, CancellationToken ct)
    {
        var row = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved)
            .OrderByDescending(x => x.ApprovedAt).ThenByDescending(x => x.RevisionNumber)
            .Select(x => new { x.Id, x.RevisionNumber }).FirstOrDefaultAsync(ct);
        return row is null ? null : (row.Id, row.RevisionNumber);
    }

    private Task<Dictionary<int, decimal>> CommittedAsync(List<int> lineIds, CancellationToken ct) =>
        ResourceBoqCommitments.ReadAsync(db, lineIds, ct);

    private Task<int?> ProjectManagerAsync(int projectId, CancellationToken ct) =>
        db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => x.ProjectManagerUserId).SingleOrDefaultAsync(ct);

    /// <param name="returning">Sending the VO back stays open on a cancelled project (001 FR-101).</param>
    private async Task EnsureMutableProjectAsync(int projectId, bool returning, CancellationToken ct)
    {
        if (await ProjectMutationLock.CancelledCodeAsync(db, projectId, ct) is { } code)
        {
            if (returning) return;
            throw ProjectCancelledException.RecordAction(code);
        }
        var status = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => (OperationalProjectStatus?)x.Status).SingleOrDefaultAsync(ct);
        if (status is null or OperationalProjectStatus.Completed)
            throw Error("Dự án đã đóng, không lập hay duyệt phát sinh được.");
    }

    private static List<VariationOrderResponse> Map(List<VariationOrder> items) =>
        items.Select(x => new VariationOrderResponse(x.Id, x.OperationalProjectId, Code(x.Number), x.ContractId,
            x.Contract.ContractNumber, x.Title, x.Reason, x.Status.ToString(), x.TotalAmount, GrossAbsoluteAmount(x), x.SourceBoqRevisionId,
            x.SourceBoqRevision.RevisionNumber, x.PreparedByUserId, x.PreparedBy.FullName ?? x.PreparedBy.PhoneNumber ?? "",
            Utc(x.SubmittedAt), x.CheckedByUserId, x.CheckedBy?.FullName, Utc(x.CheckedAt), x.RequiresBoardApproval,
            x.ApprovalLimit, x.ApprovedByUserId, x.ApprovedBy?.FullName, Utc(x.ApprovedAt), Utc(x.ReturnedAt), x.ReturnReason,
            x.ContractAppendixId, x.ResultBoqRevisionId, x.ResultBoqRevision?.RevisionNumber,
            DateTime.SpecifyKind(x.UpdatedAt, DateTimeKind.Utc), CrmConcurrency.Encode(x.RowVersion),
            x.Lines.OrderBy(l => l.SortOrder).Select(l => new VariationOrderLineResponse(l.Id, l.ProjectBoqLineId,
                l.ItemCode, l.Description, l.Unit, l.ProjectBoqLine?.ApprovedQuantity, l.QuantityDelta, l.UnitPrice, l.Amount, BoqAmount(l)))
                .ToList(), x.ChangesContractPrice, x.ContractAppendix?.Status.ToString(), x.ClientConfirmedOn,
            x.ClientConfirmationDocument?.OriginalFileName, x.ClientConfirmedBy?.FullName)).ToList();

    public static string Code(int number) => $"VO-{number:00}";

    // The larger of the client value and the BOQ value counts, so a low price cannot hide a BOQ change from limit B.
    private static decimal GrossAbsoluteAmount(VariationOrder order) =>
        order.Lines.Sum(line => Math.Max(Math.Abs(line.Amount), Math.Abs(BoqAmount(line))));

    /// <summary>
    /// How much approval moves the BOQ line. The file's amount can differ from quantity × price, and approval
    /// recomputes the whole line, so this can differ from the changed quantity × price.
    /// </summary>
    private static decimal BoqAmount(VariationOrderLine line) =>
        Math.Round(line.ProjectBoqLine is { } boq
            ? RevisedAmount(boq, line.QuantityDelta) - boq.Amount
            : NewItemAmount(line), 2, MidpointRounding.AwayFromZero);

    private static decimal NewItemAmount(VariationOrderLine line) =>
        RoundToStored(line.QuantityDelta * line.UnitPrice);

    private static decimal RevisedAmount(ProjectBoqLine line, decimal quantityDelta) =>
        RoundToStored((line.ApprovedQuantity + quantityDelta) * line.BudgetUnitPrice);

    // The scale of the price and BOQ amount columns, decimal(18,4).
    private static decimal RoundToStored(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    // A VO saved before 007 FR-054 can still hold a price the rule refuses, so each later step checks again.
    private static void EnsurePrices(VariationOrder order)
    {
        foreach (var line in order.Lines.OrderBy(x => x.SortOrder))
            EnsurePrice(line.ItemCode, line.UnitPrice, line.ProjectBoqLine?.BudgetUnitPrice, order.ChangesContractPrice);
    }

    /// <summary>007 FR-054. <paramref name="boqPrice"/> is null for a new item and 0 for a BOQ item without a price.</summary>
    private static void EnsurePrice(string itemCode, decimal unitPrice, decimal? boqPrice, bool changesContractPrice)
    {
        var values = new Dictionary<string, object> { ["itemCode"] = itemCode };
        if (boqPrice is null && unitPrice <= 0m)
            throw new ConstructionOperationException($"Hạng mục mới '{itemCode}' cần đơn giá lớn hơn 0.", "VO_NEW_ITEM_PRICE_REQUIRED", values);
        if (boqPrice == 0m && unitPrice <= 0m)
            throw new ConstructionOperationException($"Mã '{itemCode}' chưa có đơn giá BOQ. Nhập đơn giá lớn hơn 0.", "VO_BOQ_PRICE_MISSING", values);
        if (unitPrice < 0m)
            throw new ConstructionOperationException($"Đơn giá của mã '{itemCode}' không được âm.", "VO_NEGATIVE_PRICE", values);
        // Another price is what the client pays, so it needs a VO that changes the client price.
        if (!changesContractPrice && boqPrice is not null and not 0m && unitPrice != boqPrice)
            throw new ConstructionOperationException(
                $"Mã '{itemCode}' phải giữ đơn giá BOQ vì phát sinh không thay đổi giá với chủ đầu tư.", "VO_BOQ_PRICE_LOCKED", values);
    }

    private static ConstructionOperationException BoardOnlyError(decimal? limit)
    {
        var values = new Dictionary<string, object> { ["limitName"] = "B" };
        return limit is null
            ? new("Chưa đặt hạn mức B. Hồ sơ cần Ban giám đốc duyệt.", "BOARD_APPROVAL_LIMIT_UNSET", values)
            : new("Hồ sơ vượt hạn mức B và cần Ban giám đốc duyệt.", "BOARD_APPROVAL_LIMIT_EXCEEDED", values);
    }
    private static DateTime? Utc(DateTime? value) => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null;
    private static ConstructionOperationException Error(string message) => new(message);
}
