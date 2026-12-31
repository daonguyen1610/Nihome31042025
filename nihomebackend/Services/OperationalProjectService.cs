using System.Data;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

public class OperationalProjectService(
    AppDbContext db,
    ILegacyProjectTeamSyncService projectTeamSync,
    ILogger<OperationalProjectService> logger,
    IProjectHardDeletePlanService hardDeletePlans,
    IHardDeleteOperationService hardDeleteOperations,
    IRequestLanguage? requestLanguage = null,
    GoogleDrive.IProjectDriveFolderService? driveFolders = null,
    IProjectAccessService? access = null,
    IPermissionService? permissions = null) : IOperationalProjectService
{
    private static readonly Regex ProjectCodePattern = new(
        "^[A-Z0-9][A-Z0-9_-]{1,39}$",
        RegexOptions.CultureInvariant);

    public async Task<string> SuggestCodeAsync(CancellationToken ct = default) =>
        await NextCodeAsync(await DisplaySettings.YearAsync(db, ct), ct);

    private const int MaxPageSize = 100;
    public const string ContractsOpenBlockerCode = "completionContractsOpen";

    public async Task<OperationalProjectListResponse> ListAsync(
        OperationalProjectListParams parameters,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var page = Math.Max(parameters.Page, 1);
        var pageSize = Math.Clamp(parameters.PageSize, 1, MaxPageSize);
        var query = db.OperationalProjects.AsNoTracking().AsQueryable();

        if (!canSeeAll)
        {
            query = query.Where(project =>
                project.ProjectManagerUserId == callerUserId ||
                project.CreatedByUserId == callerUserId ||
                project.TeamMembers.Any(member => member.UserId == callerUserId && member.EndedAt == null));
        }
        else if (parameters.ProjectManagerUserId.HasValue)
        {
            query = query.Where(project =>
                project.ProjectManagerUserId == parameters.ProjectManagerUserId.Value);
        }

        if (parameters.ProjectId is int projectId)
        {
            query = query.Where(project => project.Id == projectId);
        }
        if (parameters.CustomerId.HasValue)
        {
            query = query.Where(project => project.CustomerId == parameters.CustomerId.Value);
        }
        if (parameters.Status.HasValue)
        {
            query = query.Where(project => project.Status == parameters.Status.Value);
        }
        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var term = $"%{parameters.Search.Trim()}%";
            query = query.Where(project =>
                EF.Functions.Like(project.Code, term) ||
                project.CodeChanges.Any(change => EF.Functions.Like(change.OldCode, term)) ||
                EF.Functions.Like(project.Name, term) ||
                EF.Functions.Like(project.Customer.Name, term));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(project => project.UpdatedAt)
            .ThenByDescending(project => project.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(project => new OperationalProjectListItemResponse
            {
                Id = project.Id,
                Code = project.Code,
                Name = project.Name,
                CustomerId = project.CustomerId,
                CustomerName = project.Customer.Name,
                CustomerArchived = project.Customer.ArchivedAt != null,
                ProjectManagerUserId = project.ProjectManagerUserId,
                ProjectManagerName = project.ProjectManager != null
                    ? project.ProjectManager.FullName
                    : null,
                Status = project.Status.ToString(),
                StartDate = project.StartDate,
                EndDate = project.EndDate,
                SiteAddress = project.SiteAddress,
                ConstructionKind = project.ConstructionKind,
                BusinessSectorCode = project.BusinessSectorCode,
                SiteAreaM2 = project.SiteAreaM2,
                OpportunityCount = project.Opportunities.Count(o => o.ArchivedAt == null),
                QuoteCount = project.Quotes.Count(q => q.ArchivedAt == null),
                ContractCount = project.Contracts.Count,
                UpdatedAt = project.UpdatedAt,
            })
            .ToListAsync(ct);

        return new OperationalProjectListResponse
        {
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = items,
        };
    }

    public async Task<OperationalProjectResponse?> GetAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var project = await db.OperationalProjects
            .AsNoTracking()
            .AsSplitQuery()
            .Include(item => item.Customer)
            .Include(item => item.ProjectManager)
            .Include(item => item.DesignProjects)
            .Include(item => item.Opportunities)
                .ThenInclude(o => o.Customer)
            .Include(item => item.Opportunities)
                .ThenInclude(o => o.Owner)
            .Include(item => item.Quotes)
                .ThenInclude(q => q.Owner)
            .Include(item => item.Quotes)
                .ThenInclude(q => q.Customer)
            .Include(item => item.Quotes)
                .ThenInclude(q => q.Items)
            .Include(item => item.Contracts)
                .ThenInclude(c => c.Customer)
            .Include(item => item.Contracts)
                .ThenInclude(c => c.Owner)
            .Include(item => item.Contracts)
                .ThenInclude(c => c.Vendor)
            .Include(item => item.CodeChanges)
            .Include(item => item.TeamMembers)
            .FirstOrDefaultAsync(item => item.Id == id, ct);

        if (project is null || !await OpensAsync(project, callerUserId, canSeeAll, ct)) return null;
        var allContracts = project.Contracts;
        var canReadContracts = await CanReadContractsAsync(callerUserId, ct);
        if (!canReadContracts) project.Contracts = [];
        var contractIds = project.Contracts.Select(contract => contract.Id).ToList();
        var approvedVoRows = await db.ContractAppendices
            .AsNoTracking()
            .Where(appendix => contractIds.Contains(appendix.ContractId) &&
                appendix.Status == ContractAppendixStatus.Approved)
            .Select(appendix => new { appendix.ContractId, appendix.ValueDelta })
            .ToListAsync(ct);
        var approvedVoTotals = approvedVoRows
            .GroupBy(appendix => appendix.ContractId)
            .ToDictionary(group => group.Key, group => group.Sum(appendix => appendix.ValueDelta));
        var milestoneRows = await db.ContractPaymentMilestones
            .AsNoTracking()
            .Where(milestone => contractIds.Contains(milestone.ContractId))
            .Select(milestone => new
            {
                milestone.ContractId,
                milestone.PercentValue,
                milestone.Status,
                ContractValue = milestone.Contract.Value,
                milestone.Contract.Currency,
                milestone.Contract.Direction,
                Receipts = milestone.Receipts.Where(x => x.ReversedOn == null).Select(x => x.Amount).ToList(),
            })
            .ToListAsync(ct);
        var milestoneSummaries = milestoneRows
            .GroupBy(milestone => milestone.ContractId)
            .ToDictionary(
                group => group.Key,
                group => new ContractPaymentSummary(
                    group.Count(),
                    group.Count(milestone => milestone.Status == PaymentMilestoneStatus.Paid),
                    group.Sum(m => CashRules.Share(m.ContractValue, m.PercentValue, m.Currency)),
                    group.Sum(m => m.Direction == ContractDirection.Upstream ? m.Receipts.Sum() :
                        m.Status == PaymentMilestoneStatus.Paid ? CashRules.Share(m.ContractValue, m.PercentValue, m.Currency) : 0m),
                    group.Where(milestone => milestone.Status == PaymentMilestoneStatus.Paid)
                        .Sum(milestone => milestone.PercentValue)));
        var (displayCurrency, usdVndRate) = await SystemCurrency.ResolveDisplayAsync(db, ct);
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        var canReadOpportunities = permissions is not null &&
            await permissions.HasAsync(callerUserId, "crm.opportunities.view", ct);
        var canReadQuotes = permissions is not null &&
            await QuoteListVisibility.CanListProjectQuotesAsync(permissions, callerUserId, ct);
        var response = Map(project, approvedVoTotals, milestoneSummaries, displayCurrency, usdVndRate, today,
            canReadContracts, canReadOpportunities, canReadQuotes);
        response.ContractCount = allContracts.Count;
        response.CodeLocked = allContracts.Any(LocksProjectCodeInMemory);
        response.CanManage = CanManage(project, callerUserId, canSeeAll);
        response.CanAssignWork = await CanAssignWorkAsync(project, callerUserId, canSeeAll, ct);
        var contractFrame = ContractFrame(allContracts);
        response.StartFromContracts = contractFrame.Start is not null;
        response.EndFromContracts = contractFrame.End is not null;
        if (await db.GoogleDriveCredentials.AnyAsync(settings => settings.Enabled, ct))
        {
            var folders = db.ProjectDriveFolders.Where(folder => folder.OperationalProjectId == id);
            response.DriveFoldersDeleted = await folders.AnyAsync(folder => folder.MissingSince != null, ct);
            response.DriveFoldersReady = !response.DriveFoldersDeleted.Value &&
                await folders.CountAsync(ct) >= Enum.GetValues<ProjectDocumentCategory>().Length - 1;
        }
        response.BusinessSectorName =
            await BusinessSectors.NameAsync(db, project.BusinessSectorCode, requestLanguage?.Lang ?? "vi", ct);
        if (!CanManage(project, callerUserId, canSeeAll) && !await db.OperationalProjectMemberRoles.AnyAsync(role =>
            role.Member.OperationalProjectId == id && role.Member.UserId == callerUserId &&
            role.Member.DesignProjectId == null && role.Member.EndedAt == null && role.EndedAt == null &&
            role.Scope == ProjectRoleScope.Project, ct))
        {
            var allowedIds = project.DesignProjects.Where(design => design.ProjectManagerUserId == callerUserId ||
                design.DesignLeadUserId == callerUserId || project.TeamMembers.Any(member =>
                    member.UserId == callerUserId && member.EndedAt == null && member.DesignProjectId == design.Id))
                .Select(design => design.Id).ToHashSet();
            response.DesignProjects = response.DesignProjects.Where(design => allowedIds.Contains(design.Id)).ToList();
            response.DesignProjectId = response.DesignProjects.FirstOrDefault()?.Id;
            response.DesignProjectCode = response.DesignProjects.FirstOrDefault()?.ProjectCode;
        }
        return response;
    }

    public async Task<IReadOnlyList<OperationalProjectTimelineItemResponse>?> GetTimelineAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var project = await db.OperationalProjects
            .AsNoTracking()
            .Include(item => item.TeamMembers)
            .FirstOrDefaultAsync(item => item.Id == id, ct);
        if (project is null || !await OpensAsync(project, callerUserId, canSeeAll, ct)) return null;
        if (!await CanReadContractsAsync(callerUserId, ct)) return [];

        var milestones = await db.ContractPaymentMilestones
            .AsNoTracking()
            .Where(item => item.Contract.OperationalProjectId == id)
            .Select(item => new
            {
                item.Id,
                item.ContractId,
                item.Contract.ContractNumber,
                item.Contract.Currency,
                item.Order,
                item.Name,
                item.PercentValue,
                ContractValue = item.Contract.Value,
                item.DueDate,
                item.ActualPaymentDate,
                item.Status,
                item.Note,
                item.UpdatedAt,
            })
            .ToListAsync(ct);

        return milestones
            .OrderBy(item => item.DueDate.HasValue ? 0 : 1)
            .ThenBy(item => item.DueDate)
            .ThenBy(item => item.ContractNumber)
            .ThenBy(item => item.Order)
            .Select(item => new OperationalProjectTimelineItemResponse
            {
                Id = item.Id,
                ContractId = item.ContractId,
                ContractNumber = item.ContractNumber,
                Currency = item.Currency,
                Order = item.Order,
                Name = item.Name,
                PercentValue = item.PercentValue,
                Amount = CashRules.Share(item.ContractValue, item.PercentValue, item.Currency),
                PlannedDate = item.DueDate,
                ActualDate = item.ActualPaymentDate,
                Status = item.Status.ToString(),
                Source = nameof(ContractPaymentMilestone),
                Note = item.Note,
                UpdatedAt = item.UpdatedAt,
            })
            .ToList();
    }

    public async Task<OperationalProjectResponse> CreateAsync(
        CreateOperationalProjectRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        await ValidateAsync(request, callerUserId, canSeeAll, ct);
        // A project not given a sector takes its customer's (quick creates ask only for a name).
        var sector = await ValidateSectorAsync(request.BusinessSectorCode, null, ct) ??
            await db.Customers.Where(customer => customer.Id == request.CustomerId)
                .Select(customer => customer.BusinessSectorCode).FirstOrDefaultAsync(ct);
        var now = DateTime.UtcNow;
        var year = await DisplaySettings.YearAsync(db, ct);
        await using var allocationTransaction = await BeginCodeAllocationAsync(year, ct);
        var code = await ResolveCreateCodeAsync(request.Code, year, ct);

        var project = new OperationalProject
        {
            Code = code,
            Name = request.Name.Trim(),
            CustomerId = request.CustomerId,
            ProjectManagerUserId = request.ProjectManagerUserId!.Value,
            Status = OperationalProjectStatus.Planning,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Note = TrimOrNull(request.Note),
            SiteAddress = TrimOrNull(request.SiteAddress),
            ConstructionKind = request.ConstructionKind,
            BusinessSectorCode = sector,
            SiteAreaM2 = request.SiteAreaM2,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        db.OperationalProjects.Add(project);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            throw new OperationalProjectOperationException(
                $"Mã dự án '{code}' đã tồn tại. Vui lòng chọn mã khác.");
        }
        await projectTeamSync.SyncOperationalProjectManagerAsync(
            project.Id, project.ProjectManagerUserId, callerUserId, ct);
        await db.SaveChangesAsync(ct);
        if (allocationTransaction is not null) await allocationTransaction.CommitAsync(ct);

        logger.LogInformation(
            "OperationalProject {ProjectId} ({ProjectCode}) created by user {UserId}",
            project.Id,
            project.Code,
            callerUserId);
        return (await GetAsync(project.Id, callerUserId, canSeeAll, ct))!;
    }

    public async Task<OperationalProjectResponse?> UpdateAsync(
        int id,
        UpdateOperationalProjectRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        await ProjectMutationLock.AcquireAsync(db, id, ct);
        var project = await db.OperationalProjects.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (project is null || !CanManage(project, callerUserId, canSeeAll)) return null;
        if (project.Status == OperationalProjectStatus.Completed)
            throw new OperationalProjectOperationException(
                "Dự án đã đóng nên chỉ xem, không sửa được. Người giữ quyền duyệt cổng dự án có thể mở lại dự án kèm lý do nếu cần sửa.",
                "PROJECT_CLOSED_READ_ONLY");

        CrmConcurrency.EnsureMatches(project.RowVersion, request.RowVersion);

        // An unchanged manager stays allowed: the creator may keep editing a project handed to someone else.
        await ValidateAsync(request, callerUserId, canSeeAll, ct, keptManagerUserId: project.ProjectManagerUserId);
        var sector = await ValidateSectorAsync(request.BusinessSectorCode, project.BusinessSectorCode, ct);
        ValidateTransition(project.Status, request.Status);
        if (project.Status != OperationalProjectStatus.Completed &&
            request.Status == OperationalProjectStatus.Completed)
        {
            throw new OperationalProjectOperationException(
                "Dự án chỉ chuyển sang Hoàn thành khi cổng 7 (đóng dự án) được duyệt. Mở thẻ Bàn giao và bảo hành của dự án để trình cổng 7.",
                "PROJECT_COMPLETE_VIA_GATE_7");
        }
        var previousStatus = project.Status;
        var cancelReason = previousStatus != OperationalProjectStatus.Cancelled &&
            request.Status == OperationalProjectStatus.Cancelled
                ? request.Reason?.Trim() ?? string.Empty
                : null;
        if (cancelReason is not null)
        {
            if (cancelReason.Length < 3)
                throw new OperationalProjectOperationException(
                    "Lý do hủy Dự án phải có ít nhất 3 ký tự.", "PROJECT_CANCEL_REASON_REQUIRED");
            await EnsureCancellableAsync(project, callerUserId, ct);
        }
        CrmConcurrency.Apply(db, project, request.RowVersion);
        if (project.CustomerId != request.CustomerId)
        {
            await EnsureCustomerCanChangeAsync(project.Id, ct);
            // The project's documents were filed under the old customer: they follow it.
            foreach (var document in await db.ProjectDocuments
                         .Where(item => item.OperationalProjectId == project.Id && item.CustomerId == project.CustomerId)
                         .ToListAsync(ct))
                document.CustomerId = request.CustomerId;
        }

        project.Name = request.Name.Trim();
        project.CustomerId = request.CustomerId;
        project.ProjectManagerUserId = request.ProjectManagerUserId!.Value;
        project.Status = request.Status;
        var frame = await ContractFrameAsync(db, project.Id, ct);
        project.StartDate = frame.Start ?? request.StartDate;
        project.EndDate = frame.End ?? request.EndDate;
        project.Note = TrimOrNull(request.Note);
        project.SiteAddress = TrimOrNull(request.SiteAddress);
        project.ConstructionKind = request.ConstructionKind;
        project.BusinessSectorCode = sector;
        project.SiteAreaM2 = request.SiteAreaM2;
        project.UpdatedAt = DateTime.UtcNow;
        project.UpdatedByUserId = callerUserId;
        if (cancelReason is not null)
            RecordStatusChange(project, ProjectHistoryAction.Cancelled, previousStatus, cancelReason, callerUserId);

        await projectTeamSync.SyncOperationalProjectManagerAsync(
            project.Id, project.ProjectManagerUserId, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(id, callerUserId, canSeeAll, ct);
    }

    private void RecordStatusChange(OperationalProject project, string action,
        OperationalProjectStatus from, string reason, int userId) =>
        db.OperationalProjectTeamHistory.Add(new OperationalProjectTeamHistory
        {
            OperationalProjectId = project.Id,
            EntityType = ProjectHistoryEntity.Project,
            EntityId = project.Id,
            Action = action,
            SnapshotJson = JsonSerializer.Serialize(new
            {
                FromStatus = from.ToString(),
                ToStatus = project.Status.ToString(),
                Reason = reason,
            }),
            ChangedAt = project.UpdatedAt,
            ChangedByUserId = userId,
        });

    /// <summary>
    /// 001 FR-100: a project is cancelled only when nothing on it is still being worked on. Every
    /// such record blocks; the reply names only the ones the caller may read and counts the rest.
    /// </summary>
    private async Task EnsureCancellableAsync(OperationalProject project, int userId, CancellationToken ct)
    {
        var contracts = await db.Contracts.AsNoTracking()
            .Where(item => item.OperationalProjectId == project.Id && item.Status != ContractStatus.Cancelled)
            .Select(item => new { item.Id, item.ContractNumber, item.Status, item.OwnerUserId })
            .ToListAsync(ct);
        var requests = await db.MaterialRequests.AsNoTracking()
            .Where(item => item.OperationalProjectId == project.Id &&
                (item.Status == MaterialRequestStatus.PendingSiteCheck ||
                 item.Status == MaterialRequestStatus.Submitted ||
                 item.Status == MaterialRequestStatus.Approved ||
                 item.Status == MaterialRequestStatus.PartiallyFulfilled))
            .Select(item => item.Code)
            .ToListAsync(ct);
        var payments = await db.PaymentRequests.AsNoTracking()
            .Where(item => item.Contract.OperationalProjectId == project.Id &&
                (item.Status == PaymentRequestStatus.UnderValidation ||
                 item.Status == PaymentRequestStatus.ReadyForApproval ||
                 item.Status == PaymentRequestStatus.Approved))
            .Select(item => new { item.Code, item.Status })
            .ToListAsync(ct);
        var orders = await db.VariationOrders.AsNoTracking()
            .Where(item => item.OperationalProjectId == project.Id &&
                (item.Status == VariationOrderStatus.Submitted || item.Status == VariationOrderStatus.Checked))
            .Select(item => item.Number)
            .ToListAsync(ct);
        if (contracts.Count == 0 && requests.Count == 0 && payments.Count == 0 && orders.Count == 0) return;

        async Task<bool> HasAsync(string permission) =>
            access is not null && permissions is not null && await permissions.HasAsync(userId, permission, ct);

        var readableContracts = new List<(string Number, bool Settled)>();
        if (await HasAsync("crm.contracts.view"))
        {
            foreach (var contract in contracts)
                if (contract.OwnerUserId == userId ||
                    await access!.CanReadContractAcrossOwnersAsync(userId, contract.Id, ct))
                    readableContracts.Add((contract.ContractNumber, ContractStatuses.Closed.Contains(contract.Status)));
        }
        var seesRequests = await HasAsync("proc.material-requests.view") &&
            await access!.CanViewOperationalProjectAsync(userId, project.Id, ct);
        var seesPayments = await HasAsync("finance.payments.view") &&
            (await access!.GetAccessibleOperationalProjectIdsAsync(userId, ct)).Contains(project.Id);
        var seesOrders = await HasAsync("construction.variation-orders.view") &&
            await access!.CanViewOperationalProjectAsync(userId, project.Id, ct);

        static string[] Sorted(IEnumerable<string> codes) => [.. codes.Order(StringComparer.Ordinal)];
        var cancellable = Sorted(readableContracts.Where(item => !item.Settled).Select(item => item.Number));
        var settled = Sorted(readableContracts.Where(item => item.Settled).Select(item => item.Number));
        var visibleRequests = Sorted(seesRequests ? requests : []);
        var toReject = Sorted(payments.Where(item => seesPayments && item.Status != PaymentRequestStatus.Approved)
            .Select(item => item.Code));
        var approved = Sorted(payments.Where(item => seesPayments && item.Status == PaymentRequestStatus.Approved)
            .Select(item => item.Code));
        var visibleOrders = Sorted(seesOrders ? orders.Select(VariationOrderService.Code) : []);
        var hiddenContracts = contracts.Count - readableContracts.Count;
        var hiddenRequests = requests.Count - visibleRequests.Length;
        var hiddenPayments = payments.Count - toReject.Length - approved.Length;
        var hiddenOrders = orders.Count - visibleOrders.Length;

        var message = new List<string> { $"Chưa thể hủy Dự án {project.Code}." };
        void Named(string[] codes, Func<string, string> line)
        {
            if (codes.Length > 0) message.Add(line(string.Join(", ", codes)));
        }
        void Hidden(int count, string line)
        {
            if (count > 0) message.Add($"Còn {count} {line}");
        }
        Named(cancellable, codes => $"Hợp đồng {codes} còn xử lý. Hủy hợp đồng theo quyền của bạn.");
        Named(settled, codes => $"Hợp đồng {codes} đã quyết toán hoặc thanh lý. Đóng Dự án qua cổng 6 nếu áp dụng và cổng 7, hoặc để Dự án ở Tạm dừng đến khi đủ điều kiện.");
        Named(visibleRequests, codes => $"Hủy yêu cầu vật tư {codes} và ghi lý do.");
        Named(toReject, codes => $"Từ chối đề nghị {codes}. Khoản đã vào đợt chi thì trả lại trong đợt.");
        Named(approved, codes => $"Ghi đã chi hoặc hủy đề nghị đã duyệt {codes}.");
        Named(visibleOrders, codes => $"Trả lại phát sinh {codes} ở bước hiện tại và ghi lý do.");
        Hidden(hiddenContracts, "hợp đồng ngoài phạm vi xem. Nhờ người có quyền xem hợp đồng của Dự án kiểm tra.");
        Hidden(hiddenRequests, "yêu cầu vật tư ngoài phạm vi xem. Nhờ người có quyền xem yêu cầu vật tư kiểm tra.");
        Hidden(hiddenPayments, "đề nghị thanh toán ngoài phạm vi xem. Nhờ người có quyền xem đề nghị thanh toán kiểm tra.");
        Hidden(hiddenOrders, "phát sinh ngoài phạm vi xem. Nhờ người có quyền xem phát sinh kiểm tra.");

        throw new OperationalProjectOperationException(string.Join(' ', message), "PROJECT_CANCEL_BLOCKED",
            new Dictionary<string, object>
            {
                ["projectCode"] = project.Code,
                ["contracts"] = new { cancellable, settled, hiddenCount = hiddenContracts },
                ["materialRequests"] = new { visible = visibleRequests, hiddenCount = hiddenRequests },
                ["paymentRequests"] = new { toReject, approved, hiddenCount = hiddenPayments },
                ["variationOrders"] = new { visible = visibleOrders, hiddenCount = hiddenOrders },
            });
    }

    /// <summary>
    /// A signed customer contract puts the project past gate 3. Purchase contracts (Downstream)
    /// do not count. A cancelled contract does not either: no history tells a cancelled signed
    /// contract from a cancelled draft (a draft may already carry its planned SignedDate).
    /// </summary>
    private static readonly Expression<Func<Contract, bool>> LocksProjectCode = contract =>
        contract.Direction == ContractDirection.Upstream && ContractStatuses.Signed.Contains(contract.Status);

    private static readonly Func<Contract, bool> LocksProjectCodeInMemory = LocksProjectCode.Compile();

    /// <summary>
    /// The project's date frame (M-04): the earliest start and the latest end of its signed sale
    /// contracts. A contract without a date adds nothing for that date. The one rule: contracts,
    /// the master schedule and the design file all read it from here.
    /// </summary>
    public static (DateTime? Start, DateTime? End) ContractFrame(IEnumerable<Contract> contracts)
    {
        var signed = contracts.Where(LocksProjectCodeInMemory).ToList();
        return (signed.Min(contract => contract.StartDate), signed.Max(contract => contract.EndDate));
    }

    public static async Task<(DateTime? Start, DateTime? End)> ContractFrameAsync(
        AppDbContext db, int projectId, CancellationToken ct = default) =>
        ContractFrame(await db.Contracts.AsNoTracking()
            .Where(contract => contract.OperationalProjectId == projectId)
            .ToListAsync(ct));

    /// <summary>
    /// Writes the contract frame into the project's dates (rule 2). A project with no frame keeps
    /// its own dates. The caller owns the transaction.
    /// </summary>
    public static async Task ApplyContractFrameAsync(AppDbContext db, int? projectId, CancellationToken ct = default)
    {
        if (projectId is null) return;
        var project = await db.OperationalProjects.FirstOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null) return;
        var (start, end) = await ContractFrameAsync(db, project.Id, ct);
        if (start is null && end is null) return;
        project.StartDate = start ?? project.StartDate;
        project.EndDate = end ?? project.EndDate;
        await db.SaveChangesAsync(ct);
    }

    public async Task<OperationalProjectResponse?> RenameCodeAsync(
        int id,
        RenameOperationalProjectRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var project = await db.OperationalProjects.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (project is null || !CanManage(project, callerUserId, canSeeAll)) return null;
        if (project.Status is OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw new OperationalProjectOperationException(
                "Không thể đổi mã Dự án đã hoàn thành hoặc hủy. Hãy mở lại Dự án theo quy trình trước khi đổi mã.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 3)
            throw new OperationalProjectOperationException("Lý do đổi mã Dự án phải có ít nhất 3 ký tự.");
        // NICON (Góp ý lập trình v2, answer 2): the code changes only before gate 3, the signed contract.
        var signed = await db.Contracts.AsNoTracking()
            .Where(contract => contract.OperationalProjectId == id)
            .Where(LocksProjectCode)
            .Select(contract => contract.ContractNumber)
            .FirstOrDefaultAsync(ct);
        if (signed is not null)
        {
            if (!await CanReadContractsAsync(callerUserId, ct))
                throw new OperationalProjectOperationException(
                    "Dự án đã ký hợp đồng nên không đổi mã được nữa.",
                    "OPERATIONAL_PROJECT_CODE_LOCKED");
            throw new OperationalProjectOperationException(
                $"Không đổi được mã: dự án đã ký hợp đồng {signed}. Mã dự án chỉ được đổi trước khi ký hợp đồng.",
                "OPERATIONAL_PROJECT_CODE_LOCKED",
                new Dictionary<string, object> { ["contract"] = signed });
        }

        var newCode = await ValidateProjectCodeAsync(request.NewCode, id, ct);
        if (string.Equals(project.Code, newCode, StringComparison.Ordinal))
            throw new OperationalProjectOperationException("Mã Dự án mới phải khác mã hiện tại.");

        CrmConcurrency.EnsureMatches(project.RowVersion, request.RowVersion);
        CrmConcurrency.Apply(db, project, request.RowVersion);
        var oldCode = project.Code;
        project.Code = newCode;
        project.UpdatedAt = DateTime.UtcNow;
        project.UpdatedByUserId = callerUserId;
        var hasDriveFolders = await db.ProjectDriveFolders.AsNoTracking()
            .AnyAsync(item => item.OperationalProjectId == id, ct);
        db.OperationalProjectCodeChanges.Add(new OperationalProjectCodeChange
        {
            OperationalProjectId = id,
            OldCode = oldCode,
            NewCode = newCode,
            Reason = request.Reason.Trim(),
            DriveRenameStatus = hasDriveFolders
                ? ProjectDriveRenameStatus.Pending
                : ProjectDriveRenameStatus.NotRequired,
            ChangedByUserId = callerUserId,
            ChangedAt = DateTime.UtcNow,
        });
        try
        {
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            throw new OperationalProjectOperationException(
                $"Mã dự án '{newCode}' đã tồn tại. Vui lòng chọn mã khác.");
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation(
            "OperationalProject {ProjectId} code changed from {OldCode} to {NewCode} by user {UserId}",
            id, oldCode, newCode, callerUserId);
        return await GetAsync(id, callerUserId, canSeeAll, ct);
    }

    public async Task<OperationalProjectResponse?> EnsureDriveFoldersAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var project = await db.OperationalProjects.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, ct);
        if (project is null || !CanManage(project, callerUserId, canSeeAll)) return null;
        await driveFolders!.RepairTreeAsync(project, callerUserId, ct);
        return await GetAsync(id, callerUserId, canSeeAll, ct);
    }

    public async Task<OperationalProjectResponse?> RetryDriveRenameAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var project = await db.OperationalProjects.Include(item => item.TeamMembers)
            .FirstOrDefaultAsync(item => item.Id == id, ct);
        if (project is null || !CanManage(project, callerUserId, canSeeAll)) return null;
        var change = await db.OperationalProjectCodeChanges
            .Where(item => item.OperationalProjectId == id)
            .OrderByDescending(item => item.ChangedAt).ThenByDescending(item => item.Id)
            .FirstOrDefaultAsync(ct);
        if (change is null || change.DriveRenameStatus == ProjectDriveRenameStatus.NotRequired)
            throw new OperationalProjectOperationException("Dự án không có yêu cầu đổi tên thư mục Drive.");
        if (change.DriveRenameStatus == ProjectDriveRenameStatus.Succeeded)
            return await GetAsync(id, callerUserId, canSeeAll, ct);
        if (change.DriveRenameStatus == ProjectDriveRenameStatus.Processing)
            throw new OperationalProjectOperationException(
                "Yêu cầu đổi tên thư mục Drive đang được xử lý. Vui lòng thử lại sau.");
        change.DriveRenameStatus = ProjectDriveRenameStatus.Pending;
        change.DriveRenameError = null;
        change.NextDriveRenameAttemptAt = null;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, callerUserId, canSeeAll, ct);
    }

    public async Task<OperationalProjectResponse?> ReopenAsync(
        int id,
        ReopenOperationalProjectRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var project = await db.OperationalProjects.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (project is null || !CanManage(project, callerUserId, canSeeAll)) return null;
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, project.CustomerId, ct);
        if (project.Status != OperationalProjectStatus.Completed)
        {
            throw new OperationalProjectOperationException(
                "Chỉ Dự án đã hoàn thành mới có thể mở lại.");
        }
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 3)
        {
            throw new OperationalProjectOperationException(
                "Lý do mở lại Dự án phải có ít nhất 3 ký tự.");
        }

        CrmConcurrency.Apply(db, project, request.RowVersion);
        project.Status = OperationalProjectStatus.Active;
        project.CompletedAt = null;
        project.FinalProjectBoqRevisionId = null;
        project.Note = string.IsNullOrWhiteSpace(project.Note)
            ? $"[Reopened] {request.Reason.Trim()}"
            : $"{project.Note.TrimEnd()}\n[Reopened] {request.Reason.Trim()}";
        project.UpdatedAt = DateTime.UtcNow;
        project.UpdatedByUserId = callerUserId;
        RecordStatusChange(project, ProjectHistoryAction.Reopened, OperationalProjectStatus.Completed,
            request.Reason.Trim(), callerUserId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(id, callerUserId, canSeeAll: true, ct);
    }

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int id,
        int callerUserId,
        CancellationToken ct = default)
    {
        var impact = (await hardDeletePlans.ForOperationalProjectAsync(id, ct))?.Impact;
        if (impact is null || permissions is null ||
            !await DesignProjectHardDeleteHandler.LacksRecordDeletionPermissionAsync(db, permissions,
                db.DesignProjects.Where(item => item.OperationalProjectId == id).Select(item => item.Id), callerUserId, ct))
            return impact;
        // Show the missing right up front, so nobody types the code and then meets a refusal.
        // The plan token covers the data only, so adding this caller-specific item does not change it.
        impact.Items.Add(new DeletionImpactItemResponse { Key = "operations.designRecordsRight", Action = DeletionImpactActions.Block, Count = 1 });
        impact.CanDelete = false;
        return impact;
    }

    public async Task<HardDeleteOperationResult?> DeleteAsync(
        int id,
        ConfirmDeletionRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var project = await db.OperationalProjects.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (project is null) return null;
        // Say no now, not in the background job: a project with design records needs their delete right too.
        if (permissions is not null)
            await DesignProjectHardDeleteHandler.RequireRecordDeletionPermissionAsync(db, permissions,
                db.DesignProjects.Where(item => item.OperationalProjectId == id).Select(item => item.Id), callerUserId, ct);
        var plan = await hardDeletePlans.ForOperationalProjectAsync(id, ct);
        if (plan is null) return null;
        if (!string.Equals(request.PlanToken?.Trim(), plan.Impact.PlanToken, StringComparison.Ordinal))
            throw new DeletionPlanChangedException(
                "Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
        if (!plan.Impact.CanDelete)
            throw new OperationalProjectOperationException(
                "Không thể xoá Dự án khi còn mục bị chặn (tệp, thư mục Drive hoặc email duyệt chờ gửi). Vui lòng xem danh sách ảnh hưởng và xử lý các mục đó trước.");
        if (!string.Equals(request.Confirmation, plan.Impact.RequiredConfirmation, StringComparison.Ordinal))
            throw new OperationalProjectOperationException(
                $"Mã xác nhận không đúng. Vui lòng nhập chính xác '{plan.Impact.RequiredConfirmation}'.");
        CrmConcurrency.EnsureMatches(project.RowVersion, request.RowVersion);
        var operation = await hardDeleteOperations.CreateAsync(new CreateHardDeleteOperationRequest(
            EntityTypes.OperationalProject,
            id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            plan.Impact.ResourceLabel,
            plan.Impact.PlanToken,
            request.Confirmation!,
            callerUserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            plan.Items), ct);
        var result = await hardDeleteOperations.ProcessAsync(operation.OperationId, ct);
        logger.LogInformation("OperationalProject {ProjectId} durable hard-delete is {Status}", id, result.Status);
        return result;
    }

    /// <summary>
    /// A project created with the wrong customer can be moved to the right one until records
    /// that belong to that customer hang off it: opportunities (with their quotes), contracts and
    /// design dossiers. Its team, assignments and documents do not depend on the customer, so
    /// they do not block it (NICON feedback row 35). When blocked, the message says what blocks
    /// and what to do.
    /// </summary>
    private async Task EnsureCustomerCanChangeAsync(int projectId, CancellationToken ct)
    {
        var opportunities = await db.Opportunities.CountAsync(item => item.OperationalProjectId == projectId, ct);
        var quotes = await db.Quotes.CountAsync(item => item.OperationalProjectId == projectId, ct);
        var contracts = await db.Contracts.CountAsync(item => item.OperationalProjectId == projectId, ct);
        var designs = await db.DesignProjects.CountAsync(item => item.OperationalProjectId == projectId, ct);
        // A tender keeps the customer it was opened for; moving the project would strand it.
        var tenders = await db.Tenders.CountAsync(item => item.OperationalProjectId == projectId, ct);
        if (opportunities + quotes + contracts + designs + tenders == 0) return;
        throw new OperationalProjectOperationException(
            $"Chưa đổi được khách hàng vì dự án đã có {opportunities:#,##0} cơ hội, {quotes:#,##0} báo giá, {tenders:#,##0} gói thầu, {contracts:#,##0} hợp đồng, {designs:#,##0} hồ sơ thiết kế của khách hàng hiện tại (tính cả bản đã lưu trữ). Nếu chỉ nhập sai tên khách hàng, hãy sửa tên tại Quản lý Khách hàng. Nếu đúng là khách hàng khác, hãy xử lý các bản ghi trên (mở từ trang chi tiết dự án) rồi đổi lại.",
            "OPERATIONAL_PROJECT_CUSTOMER_IN_USE",
            new Dictionary<string, object>
            {
                ["opportunities"] = opportunities,
                ["quotes"] = quotes,
                ["tenders"] = tenders,
                ["contracts"] = contracts,
                ["designs"] = designs,
            });
    }

    public async Task CompleteAsync(OperationalProject project, CancellationToken ct = default)
    {
        var blockers = await CompletionBlockersAsync(project.Id, ct);
        if (blockers.Count > 0) throw new OperationalProjectOperationException(blockers[0].Message);
        project.FinalProjectBoqRevisionId = await db.ProjectBoqRevisions
            .Where(item => item.OperationalProjectId == project.Id &&
                item.Status == ProjectBoqRevisionStatus.Approved)
            .OrderByDescending(item => item.ApprovedAt)
            .ThenByDescending(item => item.RevisionNumber)
            .Select(item => (int?)item.Id)
            .FirstOrDefaultAsync(ct);
        project.Status = OperationalProjectStatus.Completed;
        project.CompletedAt = DateTime.UtcNow;
    }

    public async Task<IReadOnlyList<CompletionBlocker>> CompletionBlockersAsync(int projectId, CancellationToken ct = default)
    {
        var blockers = new List<CompletionBlocker>();
        var contracts = await db.Contracts.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Status)
            .ToListAsync(ct);
        if (contracts.Count == 0 || !contracts.Any(ContractStatuses.Closed.Contains) ||
            contracts.Any(status => status != ContractStatus.Cancelled && !ContractStatuses.Closed.Contains(status)))
        {
            blockers.Add(new(ContractsOpenBlockerCode,
                "Dự án cần ít nhất một Hợp đồng đã quyết toán hoặc thanh lý và không còn Hợp đồng đang xử lý.",
                "/admin/contracts"));
        }

        if (await db.OperationalProjectAssignments.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId &&
            item.Status != ProjectAssignmentStatus.Completed &&
            item.Status != ProjectAssignmentStatus.Cancelled &&
            item.Status != ProjectAssignmentStatus.Reassigned, ct))
        {
            blockers.Add(new("completionAssignmentsOpen", "Dự án còn công việc phân công chưa hoàn tất.",
                $"/admin/work-packages?kind=Project&projectId={projectId}"));
        }
        if (await db.ProjectBoqRevisions.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId, ct) &&
            !await db.ProjectBoqRevisions.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId && item.Status == ProjectBoqRevisionStatus.Approved, ct))
        {
            blockers.Add(new("completionBoqNotApproved", "Dự án có BOQ thi công nhưng chưa có phiên bản được duyệt.",
                $"/admin/operational-projects/{projectId}"));
        }
        if (await db.MaterialRequests.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId &&
            (item.Status == MaterialRequestStatus.Draft ||
             item.Status == MaterialRequestStatus.Submitted ||
             item.Status == MaterialRequestStatus.PendingSiteCheck ||
             item.Status == MaterialRequestStatus.ReturnedForRevision ||
             item.Status == MaterialRequestStatus.Approved ||
             item.Status == MaterialRequestStatus.PartiallyFulfilled), ct))
        {
            blockers.Add(new("completionMaterialRequestsOpen", "Dự án còn yêu cầu vật tư chưa hoàn tất hoặc chưa hủy.",
                "/admin/procurement-control"));
        }
        if (await db.WarehouseReceipts.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId && item.Status == WarehouseLedgerStatus.Draft, ct) ||
            await db.WarehouseIssues.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId && item.Status == WarehouseLedgerStatus.Draft, ct))
        {
            blockers.Add(new("completionWarehouseDraft", "Dự án còn phiếu nhập hoặc xuất kho chưa ghi sổ.",
                "/admin/procurement-control"));
        }
        if (await db.DesignSchedulePhases.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId &&
            item.Status != DesignScheduleStatus.Completed, ct) ||
            await db.DesignScheduleTasks.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId &&
                item.Status != DesignScheduleStatus.Completed, ct))
        {
            blockers.Add(new("completionDesignScheduleOpen", "Tiến độ thiết kế của Dự án chưa hoàn tất.",
                "/admin/design-projects"));
        }

        // Q-16: construction tasks belong to the Project, with or without a source dossier.
        if (await db.ConstructionTasks.AsNoTracking().AnyAsync(item =>
            item.ArchivedAt == null && item.OperationalProjectId == projectId &&
            item.Status != ConstructionTaskStatus.Completed &&
            item.Status != ConstructionTaskStatus.Cancelled, ct))
        {
            blockers.Add(new("completionConstructionTasksOpen", "Dự án còn công việc thi công chưa hoàn tất.",
                "/admin/construction/tasks"));
        }

        // Q-16: the handover belongs to the Project, so it is checked even without a design dossier.
        if (await db.HandoverRecords.AsNoTracking().AnyAsync(item =>
            item.OperationalProjectId == projectId && item.ArchivedAt == null &&
            item.Status != HandoverStatus.HandedOver &&
            item.Status != HandoverStatus.Cancelled, ct))
        {
            blockers.Add(new("completionHandoverOpen", "Hồ sơ bàn giao của Dự án chưa hoàn tất.",
                "/admin/construction/handover"));
        }

        if (await db.DesignProjects.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId &&
                item.Status != DesignProjectStatus.Completed && item.Status != DesignProjectStatus.Cancelled, ct))
        {
            blockers.Add(new("completionDesignProjectOpen", "Dự án thiết kế chưa ở trạng thái hoàn tất.",
                "/admin/design-projects"));
        }
        return blockers;
    }

    private async Task<string?> ValidateSectorAsync(string? code, string? current, CancellationToken ct)
    {
        var (allowed, normalized) = await BusinessSectors.CheckAsync(db, code, current, ct);
        if (!allowed) throw new OperationalProjectOperationException(BusinessSectors.NotInListMessage);
        return normalized;
    }

    private async Task ValidateAsync(
        OperationalProjectFieldsRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct,
        int? keptManagerUserId = null)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new OperationalProjectOperationException("Tên Dự án là bắt buộc.");
        }
        if (request.StartDate.HasValue && request.EndDate.HasValue &&
            request.EndDate.Value.Date < request.StartDate.Value.Date)
        {
            throw new OperationalProjectOperationException(
                "Ngày kết thúc Dự án phải bằng hoặc sau ngày bắt đầu.");
        }
        if (!await db.Customers.AnyAsync(customer => customer.Id == request.CustomerId, ct))
        {
            throw new OperationalProjectOperationException(
                $"Khách hàng #{request.CustomerId} không tồn tại.");
        }

        var managerId = request.ProjectManagerUserId
            ?? throw new OperationalProjectOperationException("Hãy chọn Quản lý dự án.");
        if (!await db.Users.AnyAsync(user => user.Id == managerId && user.IsActive, ct))
        {
            throw new OperationalProjectOperationException(
                $"PM #{managerId} không tồn tại hoặc đã ngừng hoạt động.");
        }
        if (!canSeeAll && managerId != callerUserId && managerId != keptManagerUserId)
        {
            throw new OperationalProjectOperationException(
                "Bạn không có quyền phân công Dự án cho người khác.");
        }
    }

    private async Task<string> ResolveCreateCodeAsync(
        string? requestedCode,
        int year,
        CancellationToken ct)
    {
        if (requestedCode is null) return await NextCodeAsync(year, ct);
        if (string.IsNullOrWhiteSpace(requestedCode))
        {
            throw new OperationalProjectOperationException(
                "Mã dự án là bắt buộc. Ví dụ: DB-2026-009.");
        }

        var code = requestedCode.Trim().ToUpperInvariant();
        if (!ProjectCodePattern.IsMatch(code))
        {
            throw new OperationalProjectOperationException(
                "Mã dự án phải có 2-40 ký tự, bắt đầu bằng chữ hoặc số và chỉ gồm A-Z, 0-9, dấu gạch ngang hoặc gạch dưới. Ví dụ: DB-2026-009.");
        }
        if (await db.OperationalProjects.AsNoTracking().AnyAsync(project => project.Code == code, ct))
        {
            throw new OperationalProjectOperationException(
                $"Mã dự án '{code}' đã tồn tại. Vui lòng chọn mã khác.");
        }

        return code;
    }

    private async Task<string> ValidateProjectCodeAsync(
        string requestedCode,
        int excludedProjectId,
        CancellationToken ct)
    {
        var code = requestedCode.Trim().ToUpperInvariant();
        if (!ProjectCodePattern.IsMatch(code))
            throw new OperationalProjectOperationException(
                "Mã dự án phải có 2-40 ký tự, bắt đầu bằng chữ hoặc số và chỉ gồm A-Z, 0-9, dấu gạch ngang hoặc gạch dưới. Ví dụ: DB-2026-009.");
        if (await db.OperationalProjects.AsNoTracking()
            .AnyAsync(project => project.Id != excludedProjectId && project.Code == code, ct))
            throw new OperationalProjectOperationException(
                $"Mã dự án '{code}' đã tồn tại. Vui lòng chọn mã khác.");
        return code;
    }

    private static void ValidateTransition(
        OperationalProjectStatus current,
        OperationalProjectStatus requested)
    {
        if (current == requested) return;
        var allowed = current switch
        {
            OperationalProjectStatus.Planning => requested is OperationalProjectStatus.Active or
                OperationalProjectStatus.Cancelled,
            OperationalProjectStatus.Active => requested is OperationalProjectStatus.OnHold or
                OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled,
            OperationalProjectStatus.OnHold => requested is OperationalProjectStatus.Active or
                OperationalProjectStatus.Cancelled,
            _ => false,
        };
        if (!allowed)
        {
            throw new OperationalProjectOperationException(
                $"Không thể chuyển trạng thái Dự án từ {current} sang {requested}.");
        }
    }

    private Task<string> NextCodeAsync(int year, CancellationToken ct) =>
        OperationalProjectCodeAllocator.NextCodeAsync(db, year, ct);

    private async Task<IDbContextTransaction?> BeginCodeAllocationAsync(
        int year,
        CancellationToken ct)
    {
        if (!db.Database.IsRelational()) return null;
        var transaction = await db.Database.BeginTransactionAsync(
            OperationalProjectCodeAllocator.IsSqlServer(db)
                ? IsolationLevel.ReadCommitted
                : IsolationLevel.Serializable,
            ct);
        try
        {
            await OperationalProjectCodeAllocator.AcquireLockAsync(db, year, ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static bool CanManage(
        OperationalProject project,
        int callerUserId,
        bool canSeeAll) => canSeeAll ||
            project.ProjectManagerUserId == callerUserId ||
            project.CreatedByUserId == callerUserId;

    // Mirrors the project-scope check of DepartmentWorkPackageService.CreateAsync.
    // Mirrors the server rule for the project page's button, which names no opportunity or tender.
    private async Task<bool> CanAssignWorkAsync(OperationalProject project, int callerUserId, bool canSeeAll,
        CancellationToken ct) =>
        project.ProjectManagerUserId == callerUserId ||
        permissions is not null &&
        await permissions.HasAsync(callerUserId, DepartmentWorkPackageService.ManageAllPermission, ct) ||
        permissions is not null && CanView(project, callerUserId, canSeeAll) &&
        await permissions.HasAsync(callerUserId, "work.packages.assign", ct);

    // A schedule approver or a delegate who is not on the team opens the project while a record waits.
    private async Task<bool> OpensAsync(OperationalProject project, int callerUserId, bool canSeeAll,
        CancellationToken ct) =>
        CanView(project, callerUserId, canSeeAll) ||
        access is not null && await access.CanViewOperationalProjectAsync(callerUserId, project.Id, ct);

    // Whoever opens a project reads its contracts in both directions with this right, as GET /contracts
    // does for one project; the direction permissions only widen lists that span projects.
    private async Task<bool> CanReadContractsAsync(int callerUserId, CancellationToken ct) =>
        permissions is not null && await permissions.HasAsync(callerUserId, "crm.contracts.view", ct);

    /// <summary>
    /// Who may open a project (given project view): all-projects view, its manager, its creator
    /// and its active team members (TeamMembers loaded). The one rule; ProjectAccessService
    /// uses it too, for the project's site details on contracts.
    /// </summary>
    public static bool CanView(
        OperationalProject project,
        int callerUserId,
        bool canSeeAll) => CanManage(project, callerUserId, canSeeAll) ||
            project.TeamMembers.Any(member => member.UserId == callerUserId && member.EndedAt == null);

    private static OperationalProjectResponse Map(
        OperationalProject project,
        IReadOnlyDictionary<int, decimal> approvedVoTotals,
        IReadOnlyDictionary<int, ContractPaymentSummary> milestoneSummaries,
        string displayCurrency,
        decimal usdVndRate,
        DateTime today,
        bool canReadContracts,
        bool canReadOpportunities,
        bool canReadQuotes)
    {
        var activeContracts = project.Contracts
            .Where(contract => contract.Status != ContractStatus.Cancelled)
            .ToList();
        // Project cards roll several contracts together; convert each contract's
        // figure to the display currency before summing mixed-currency totals.
        decimal InDisplayCurrency(Contract contract, decimal amount) =>
            MoneyDisplay.Convert(amount, contract.Currency, displayCurrency, usdVndRate);
        var scheduledPaymentAmount = activeContracts.Sum(contract =>
            InDisplayCurrency(contract, milestoneSummaries.GetValueOrDefault(contract.Id)?.ScheduledAmount ?? 0m));
        var paidPaymentAmount = activeContracts.Sum(contract =>
            InDisplayCurrency(contract, milestoneSummaries.GetValueOrDefault(contract.Id)?.PaidAmount ?? 0m));

        return new OperationalProjectResponse
        {
            Id = project.Id,
            Code = project.Code,
            Name = project.Name,
            CustomerId = project.CustomerId,
            CustomerName = project.Customer.Name,
            CustomerArchived = project.Customer.ArchivedAt != null,
            ProjectManagerUserId = project.ProjectManagerUserId,
            ProjectManagerName = project.ProjectManager?.FullName,
            Status = project.Status.ToString(),
            StartDate = project.StartDate,
            EndDate = project.EndDate,
            CompletedAt = project.CompletedAt,
            FinalProjectBoqRevisionId = project.FinalProjectBoqRevisionId,
            Note = project.Note,
            SiteAddress = project.SiteAddress,
            ConstructionKind = project.ConstructionKind,
            BusinessSectorCode = project.BusinessSectorCode,
            SiteAreaM2 = project.SiteAreaM2,
            OpportunityCount = project.Opportunities.Count(o => o.ArchivedAt == null),
            QuoteCount = project.Quotes.Count(q => q.ArchivedAt == null),
            ContractCount = project.Contracts.Count,
            // Preserve the legacy single-link fields deterministically for old clients.
            DesignProjectId = project.DesignProjects.OrderBy(item => item.Id).FirstOrDefault()?.Id,
            DesignProjectCode = project.DesignProjects.OrderBy(item => item.Id).FirstOrDefault()?.ProjectCode,
            DesignProjects = project.DesignProjects.OrderBy(item => item.Id).Select(item => new OperationalProjectDesignResponse
            {
                Id = item.Id,
                ProjectCode = item.ProjectCode,
                Name = !canReadContracts && item.ContractId.HasValue ? item.ProjectCode : item.Name,
                ContractId = canReadContracts ? item.ContractId : null,
                Status = item.Status.ToString(),
            }).ToList(),
            RowVersion = CrmConcurrency.Encode(project.RowVersion),
            CreatedAt = project.CreatedAt,
            UpdatedAt = project.UpdatedAt,
            LatestCodeChange = project.CodeChanges
                .OrderByDescending(item => item.ChangedAt)
                .ThenByDescending(item => item.Id)
                .Select(item => new ProjectDriveRenameResponse
                {
                    Id = item.Id,
                    OldCode = item.OldCode,
                    NewCode = item.NewCode,
                    Reason = item.Reason,
                    Status = item.DriveRenameStatus.ToString(),
                    AttemptCount = item.DriveRenameAttemptCount,
                    Error = item.DriveRenameError,
                    ChangedAt = item.ChangedAt,
                    RenamedAt = item.DriveRenamedAt,
                })
                .FirstOrDefault(),
            ContractSummary = new OperationalProjectContractSummaryResponse
            {
                ActiveContractCount = activeContracts.Count,
                UpstreamContractCount = activeContracts.Count(contract => contract.Direction == ContractDirection.Upstream),
                UpstreamCurrentValue = activeContracts
                .Where(contract => contract.Direction == ContractDirection.Upstream)
                .Sum(contract => InDisplayCurrency(contract, CurrentContractValue(contract, approvedVoTotals))),
                DownstreamContractCount = activeContracts.Count(contract => contract.Direction == ContractDirection.Downstream),
                DownstreamCurrentValue = activeContracts
                .Where(contract => contract.Direction == ContractDirection.Downstream)
                .Sum(contract => InDisplayCurrency(contract, CurrentContractValue(contract, approvedVoTotals))),
                ScheduledPaymentAmount = scheduledPaymentAmount,
                PaidPaymentAmount = paidPaymentAmount,
                PaymentProgressPercent = scheduledPaymentAmount == 0m
                ? 0m
                : Math.Round(paidPaymentAmount / scheduledPaymentAmount * 100m, 2, MidpointRounding.AwayFromZero),
            },
            Opportunities = !canReadOpportunities ? [] : project.Opportunities
                .Where(o => o.ArchivedAt == null)
            .OrderByDescending(item => item.UpdatedAt)
            .Select(item => new OperationalProjectOpportunityResponse
            {
                Id = item.Id,
                Name = item.Name,
                Stage = item.Stage.ToString(),
                EstimatedValue = item.EstimatedValue,
                Currency = item.Currency,
                WinProbability = item.WinProbability,
                ExpectedCloseDate = item.ExpectedCloseDate,
                CustomerName = item.Customer?.Name,
                OwnerName = item.Owner?.FullName,
                LostReasonCode = item.LostReasonCode,
            })
            .ToList(),
            Quotes = !canReadQuotes ? [] : project.Quotes
                .Where(q => q.ArchivedAt == null)
            .OrderByDescending(item => item.UpdatedAt)
            .Select(item => new OperationalProjectQuoteResponse
            {
                Id = item.Id,
                Code = item.Code,
                Status = item.Status.ToString(),
                Method = item.Method.ToString(),
                Version = item.Version,
                AreaSqm = item.AreaSqm,
                UnitPricePerSqm = item.UnitPricePerSqm,
                PackageDescription = item.PackageDescription,
                Subtotal = item.Subtotal,
                DiscountPercent = item.DiscountPercent,
                VatPercent = item.VatPercent,
                GrandTotal = item.GrandTotal,
                Currency = item.Currency,
                ValidUntil = item.ValidUntil,
                IsExpired = item.ValidUntil < today && item.Status is not
                    (QuoteStatus.CustomerApproved or QuoteStatus.Cancelled or QuoteStatus.Rejected),
                Note = item.Note,
                CustomerName = item.Customer?.Name,
                OwnerName = item.Owner?.FullName,
                SubmittedAt = item.SubmittedAt,
                ApprovedAt = item.ApprovedAt,
                SentAt = item.SentAt,
                CreatedAt = item.CreatedAt,
                Items = item.Items
                    .OrderBy(i => i.SortOrder)
                    .Select(i => new OperationalProjectQuoteItemResponse
                    {
                        Id = i.Id,
                        ItemCode = i.ItemCode,
                        Name = i.Name,
                        Unit = i.Unit,
                        Quantity = i.Quantity,
                        UnitPrice = i.UnitPrice,
                        Amount = i.Amount,
                        SheetName = i.SheetName,
                        PriceMissing = i.PriceMissing,
                    })
                    .ToList(),
            })
            .ToList(),
            Contracts = project.Contracts
            .OrderByDescending(item => item.UpdatedAt)
            .Select(item => new OperationalProjectContractResponse
            {
                ApprovedVoTotal = approvedVoTotals.GetValueOrDefault(item.Id),
                CurrentValue = CurrentContractValue(item, approvedVoTotals),
                PaymentMilestoneCount = milestoneSummaries.GetValueOrDefault(item.Id)?.Count ?? 0,
                PaidMilestoneCount = milestoneSummaries.GetValueOrDefault(item.Id)?.PaidCount ?? 0,
                ScheduledPaymentAmount = milestoneSummaries.GetValueOrDefault(item.Id)?.ScheduledAmount ?? 0m,
                PaidPaymentAmount = milestoneSummaries.GetValueOrDefault(item.Id)?.PaidAmount ?? 0m,
                Id = item.Id,
                ContractNumber = item.ContractNumber,
                Direction = item.Direction,
                Type = item.Type,
                VendorId = item.VendorId,
                VendorCode = item.Vendor?.VendorCode,
                VendorName = item.Vendor?.CompanyName,
                Status = item.Status.ToString(),
                Value = item.Value,
                Currency = item.Currency,
                SignedDate = item.SignedDate,
                StartDate = item.StartDate,
                EndDate = item.EndDate,
                ScopeOfWork = item.ScopeOfWork,
                Note = item.Note,
                CustomerName = item.Customer?.Name,
                OwnerName = item.Owner?.FullName,
                CreatedAt = item.CreatedAt,
                PaymentProgressPercent = Math.Round(
                    milestoneSummaries.GetValueOrDefault(item.Id)?.PaidPercent ?? 0m,
                    2,
                    MidpointRounding.AwayFromZero),
            })
            .ToList(),
        };
    }

    private static decimal CurrentContractValue(
        Contract contract,
        IReadOnlyDictionary<int, decimal> approvedVoTotals) =>
        contract.Value + approvedVoTotals.GetValueOrDefault(contract.Id);

    private sealed record ContractPaymentSummary(
        int Count,
        int PaidCount,
        decimal ScheduledAmount,
        decimal PaidAmount,
        decimal PaidPercent);

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
