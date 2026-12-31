using System.Text.Json;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed partial class DepartmentWorkPackageService(
    AppDbContext db,
    IProjectAccessService projectAccess,
    IPermissionService permissions,
    INotificationService notifications,
    ILogger<DepartmentWorkPackageService> logger,
    WorkPackageApprovalEmailService approvalEmails,
    IBusinessDocumentStorageService taskStorage,
    WorkTaskEmails? taskEmails = null) : IDepartmentWorkPackageService
{
    private const string NotTiedToContract =
        "Nhóm công việc gắn theo Dự án và giai đoạn, không gắn với hợp đồng. Bỏ chọn hợp đồng rồi lưu lại.";

    private const int MaxPageSize = 100;
    private const string ManagePermission = "work.packages.manage";
    private const string AssignPermission = "work.packages.assign";
    private const string ProgressPermission = "work.packages.progress";
    private const string ArchivePermission = "work.packages.archive";
    private const string RestorePermission = "work.packages.restore";
    private const string PurgePermission = "work.packages.purge";
    private const string OperateForbiddenCode = "WORK_TASK_OPERATE_FORBIDDEN";
    public const string ManageAllPermission = "work.packages.manage-all";

    public async Task<DepartmentWorkPackageListResponse> ListAsync(
        DepartmentWorkPackageQuery query,
        int callerUserId,
        bool canViewAll,
        CancellationToken ct = default)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var packages = await ApplyViewScopeAsync(BaseQuery(), callerUserId, canViewAll, ct);
        // Work is filed under the project, never a contract (NICON, 19/11/2026);
        // the retired "Contract" list now shows the project list.
        if (string.Equals(query.Kind, "Contract", StringComparison.OrdinalIgnoreCase))
            packages = packages.Where(item => item.Kind == WorkPackageKind.Project);
        else if (Enum.TryParse<WorkPackageKind>(query.Kind, true, out var kind))
            packages = packages.Where(item => item.Kind == kind);
        if (query.OperationalProjectId.HasValue)
            packages = packages.Where(item => item.OperationalProjectId == query.OperationalProjectId);
        if (query.ContractId.HasValue) packages = packages.Where(item => item.ContractId == query.ContractId);
        if (query.SourceOpportunityId.HasValue)
            packages = packages.Where(item => item.SourceOpportunityId == query.SourceOpportunityId);
        if (query.SourceQuoteId.HasValue) packages = packages.Where(item => item.SourceQuoteId == query.SourceQuoteId);
        if (query.SourceTenderId.HasValue) packages = packages.Where(item => item.SourceTenderId == query.SourceTenderId);
        if (!string.IsNullOrWhiteSpace(query.Purpose) && Enum.TryParse<WorkPackagePurpose>(query.Purpose, true, out var purpose))
            packages = packages.Where(item => item.Purpose == purpose);
        if (query.DepartmentRoleGroupId.HasValue)
            packages = packages.Where(item => item.DepartmentRoleGroupId == query.DepartmentRoleGroupId);
        if (!string.IsNullOrWhiteSpace(query.Status) && Enum.TryParse<WorkPackageStatus>(query.Status, true, out var status))
            packages = packages.Where(item => item.Status == status);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            packages = packages.Where(item => item.Code.Contains(search) || item.Name.Contains(search));
        }

        var total = await packages.CountAsync(ct);
        var rows = await packages.OrderByDescending(item => item.UpdatedAt).ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        await TrimTaxTasksAsync(rows, callerUserId, ct);
        var admin = await IsAdministratorAsync(callerUserId, ct);
        var callerGroupId = await UserRoleGroupIdAsync(callerUserId, ct);
        var rights = await CallerRightsAsync(callerUserId, ct);
        var clock = await DisplayClockAsync(ct);
        var removed = await RemovedPermitTasksAsync(rows.SelectMany(item => item.Tasks), ct);
        var items = rows.Select(item => MapPackage(item, callerUserId, admin, callerGroupId, rights, clock, removed)).ToList();
        await AttachFramesAsync(rows, items, ct);
        return new DepartmentWorkPackageListResponse
        {
            Page = page,
            PageSize = pageSize,
            TotalCount = total,
            Items = items,
        };
    }

    private async Task<IQueryable<DepartmentWorkPackage>> ApplyViewScopeAsync(
        IQueryable<DepartmentWorkPackage> packages, int callerUserId, bool canViewAll, CancellationToken ct)
    {
        var seesTax = await SeesAllTaxAsync(callerUserId, ct);
        // The tax package opens by tax permission or by an own task, whatever else the caller holds.
        if (!seesTax)
            packages = packages.Where(item => item.Purpose != WorkPackagePurpose.Tax || item.Tasks.Any(task =>
                task.AssigneeUserId == callerUserId || task.ApproverUserId == callerUserId ||
                task.CcUsers.Any(cc => cc.UserId == callerUserId)));
        if (!canViewAll && !await IsAdministratorAsync(callerUserId, ct))
        {
            var projectIds = await projectAccess.GetAccessibleOperationalProjectIdsAsync(callerUserId, ct);
            var groupId = await UserRoleGroupIdAsync(callerUserId, ct);
            var manages = await permissions.HasAsync(callerUserId, ManagePermission, ct);
            packages = packages.Where(item =>
                seesTax && item.Purpose == WorkPackagePurpose.Tax ||
                item.CreatedByUserId == callerUserId || item.LeadUserId == callerUserId ||
                // Whoever may edit the owning department's packages may also open them.
                manages && item.DepartmentRoleGroupId == groupId ||
                // Any member of the department may prepare an input price, not only its approver.
                item.Purpose == WorkPackagePurpose.ProcurementInputPricing && item.DepartmentRoleGroupId == groupId ||
                // The approver a sender chose may sit outside the department and project.
                db.ProcurementInputPriceOffers.Any(offer => offer.WorkPackageId == item.Id && offer.ApprovalApproverUserId == callerUserId) ||
                db.ProjectBoqRevisions.Any(boq => boq.SourceWorkPackageId == item.Id && boq.ApprovalApproverUserId == callerUserId) ||
                db.DepartmentFinanceReviews.Any(review => review.WorkPackageId == item.Id && review.ApprovalApproverUserId == callerUserId) ||
                // A project package opens to the project team, not to a task's whole department (FR-097).
                item.Tasks.Any(task => item.OperationalProjectId == null && task.DepartmentRoleGroupId == groupId ||
                    task.AssigneeUserId == callerUserId || task.ApproverUserId == callerUserId ||
                    task.CcUsers.Any(cc => cc.UserId == callerUserId)) ||
                item.OperationalProjectId.HasValue && projectIds.Contains(item.OperationalProjectId.Value));
        }
        return packages;
    }

    public async Task<List<int>> VisiblePackageIdsAsync(IReadOnlyCollection<int> packageIds, int callerUserId, CancellationToken ct)
    {
        if (packageIds.Count == 0) return [];
        var canViewAll = await permissions.HasAsync(callerUserId, "work.packages.view.all", ct);
        var packages = await ApplyViewScopeAsync(db.DepartmentWorkPackages.AsNoTracking()
            .Where(item => packageIds.Contains(item.Id)), callerUserId, canViewAll, ct);
        var visibleIds = await packages.Select(item => item.Id).ToListAsync(ct);
        foreach (var packageId in packageIds.Except(visibleIds).ToList())
        {
            if (await projectAccess.ReachesDelegatedRecordAsync(callerUserId, entry => entry.WorkPackageId == packageId, ct))
                visibleIds.Add(packageId);
        }
        return visibleIds;
    }

    public async Task<ContractWorkProgress> GetContractProgressAsync(int contractId, int callerUserId, bool canViewAll, CancellationToken ct = default)
    {
        var packages = await ApplyViewScopeAsync(db.DepartmentWorkPackages.AsNoTracking()
            .Where(item => item.ContractId == contractId), callerUserId, canViewAll, ct);
        var packageCount = await packages.CountAsync(ct);
        var cancelled = await packages.CountAsync(item => item.Status == WorkPackageStatus.Cancelled, ct);
        var tasks = db.DepartmentWorkTasks.AsNoTracking().Where(item =>
            packages.Any(package => package.Id == item.WorkPackageId && package.Status != WorkPackageStatus.Cancelled) &&
            item.Status != WorkTaskStatus.Disabled && !item.Subtasks.Any());
        var counts = await tasks.GroupBy(item => item.Status).Select(group => new { Status = group.Key, Count = group.Count() }).ToListAsync(ct);
        var sources = await packages.OrderByDescending(item => item.UpdatedAt).ThenByDescending(item => item.Id).Take(10)
            .Select(item => new { item.Id, item.Code, item.Name, item.Status }).ToListAsync(ct);
        return new(packageCount, cancelled, counts.Sum(item => item.Count),
            counts.Where(item => item.Status == WorkTaskStatus.Completed).Sum(item => item.Count),
            counts.Where(item => item.Status == WorkTaskStatus.Verified).Sum(item => item.Count),
            counts.Where(item => item.Status == WorkTaskStatus.Cancelled).Sum(item => item.Count),
            sources.Select(item => new ContractProgressSource(item.Id, item.Code, item.Name, item.Status.ToString())).ToList());
    }

    public async Task<DepartmentWorkPackageResponse?> GetAsync(
        int id,
        int callerUserId,
        bool canViewAll,
        CancellationToken ct = default)
    {
        var item = await BaseQuery().SingleOrDefaultAsync(package => package.Id == id, ct);
        if (item is null || !await CanViewAsync(item, callerUserId, canViewAll, ct)) return null;
        await TrimTaxTasksAsync([item], callerUserId, ct);
        var admin = await IsAdministratorAsync(callerUserId, ct);
        var callerGroupId = await UserRoleGroupIdAsync(callerUserId, ct);
        var rights = await CallerRightsAsync(callerUserId, ct);
        var response = MapPackage(item, callerUserId, admin, callerGroupId, rights, await DisplayClockAsync(ct),
            await RemovedPermitTasksAsync(item.Tasks, ct));
        await AttachFramesAsync([item], [response], ct, withConfirmers: true);
        if (item.Purpose == WorkPackagePurpose.ProcurementInputPricing)
            response.BoqWorkbooks = await ListBoqWorkbooksAsync(id, ct);
        // Decide buttons show only for the approver the sender chose (the
        // assigner for records sent earlier), never for the record's author.
        bool Decides(string status, int? approverId, int authorId) => status == "Submitted" &&
            authorId != callerUserId && (admin || ApprovalDecisionRules.IsNamedApprover(approverId, item.LeadUserId, callerUserId));
        foreach (var offer in response.InputPriceOffers)
            offer.CanDecide = Decides(offer.Status, offer.ApprovalApproverUserId, offer.CreatedByUserId);
        foreach (var boq in response.BoqWorkbooks)
            boq.CanDecide = Decides(boq.Status, boq.ApprovalApproverUserId, boq.PreparedByUserId);
        if (response.FinanceReview is { } review)
            review.CanDecide = Decides(review.Status, review.ApprovalApproverUserId, review.CreatedByUserId);
        var emails = await WorkPackageApprovalEmailService.EmailsOf(db, id).AsNoTracking()
            .OrderByDescending(email => email.Id).Take(50)
            .Select(email => new
            {
                email.Id,
                email.RefEntityType,
                email.RefEntityId,
                email.ToEmail,
                email.Status,
                email.CreatedAt,
                email.SentAt,
                email.CcEmailsJson
            }).ToListAsync(ct);
        response.ApprovalEmails = emails.Select(email => new WorkPackageApprovalEmailResponse(email.Id,
            WorkPackageApprovalEmailService.RecordTypeOf(email.RefEntityType), email.RefEntityId, email.ToEmail,
            email.Status, email.CreatedAt, email.SentAt,
            JsonSerializer.Deserialize<string[]>(email.CcEmailsJson) ?? [])).ToList();
        return response;
    }

    public async Task<List<DepartmentOptionResponse>> DepartmentsAsync(CancellationToken ct = default)
    {
        return await db.RoleGroups.AsNoTracking().Where(item => item.IsActive)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Code)
            .Select(item => new DepartmentOptionResponse
            {
                Id = item.Id,
                Code = item.Code,
                LabelKey = item.LabelKey,
                CanReceiveProjectPackage = true,
            })
            .ToListAsync(ct);
    }

    public async Task<DepartmentWorkPackageOptionsResponse> OptionsAsync(
        int callerUserId,
        CancellationToken ct = default)
    {
        var departments = await DepartmentsAsync(ct);
        var thisMonth = await DisplaySettings.TodayAsync(db, ct);
        var positionByUser = (await KpiPeriodRules.MembersAsync(db, thisMonth.Year, thisMonth.Month, ct))
            .ToDictionary(item => item.UserId, item => item.Position.Id);
        var users = await db.Users.AsNoTracking()
            .Where(item => item.IsActive && item.RoleEntity != null && item.RoleEntity.IsActive && item.DepartmentRoleGroupId != null)
            .OrderBy(item => item.FullName ?? item.Email)
            .Select(item => new DepartmentUserOptionResponse
            {
                UserId = item.Id,
                Name = item.FullName ?? item.Email,
                Email = item.Email,
                RoleGroupId = item.DepartmentRoleGroupId!.Value,
                RoleCode = item.RoleEntity!.Code,
                RoleName = item.RoleEntity.Name,
                RoleLabelKey = item.RoleEntity.LabelKey,
                DepartmentLabelKey = item.Department!.LabelKey,
                CanLead = item.RoleEntity.RolePermissions.Any(rolePermission =>
                    (rolePermission.RoleGroupId == null || rolePermission.RoleGroupId == item.DepartmentRoleGroupId) &&
                    rolePermission.Permission.IsActive &&
                    rolePermission.Permission.Module == "work.packages" &&
                    rolePermission.Permission.Action == "assign"),
            }).ToListAsync(ct);
        foreach (var user in users)
            user.KpiPositionId = positionByUser.TryGetValue(user.UserId, out var positionId) ? positionId : null;
        var definitions = await db.KpiDefinitions.AsNoTracking()
            .Where(item => item.IsActive && item.MetricCode == "VerifiedWorkTaskCount")
            .OrderBy(item => item.KpiPositionId).ThenBy(item => item.SortOrder).ThenBy(item => item.Code)
            .Select(item => new KpiDefinitionOptionResponse
            {
                Id = item.Id,
                Code = item.Code,
                NameKey = item.NameKey,
                KpiPositionId = item.KpiPositionId,
            })
            .ToListAsync(ct);
        return new DepartmentWorkPackageOptionsResponse
        {
            Departments = departments,
            Users = users,
            KpiDefinitions = definitions,
            Vendors = await db.Vendors.AsNoTracking().Where(item => item.IsActive)
                .OrderBy(item => item.CompanyName)
                .Select(item => new VendorOptionResponse
                {
                    Id = item.Id,
                    Code = item.VendorCode,
                    Name = item.CompanyName,
                    Type = item.VendorType.ToString(),
                }).ToListAsync(ct),
        };
    }

    public async Task<IReadOnlyList<DepartmentWorkPackageHistoryResponse>?> HistoryAsync(
        int id,
        int callerUserId,
        bool canViewAll,
        CancellationToken ct = default)
    {
        var package = await BaseQuery().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (package is null || !await CanViewAsync(package, callerUserId, canViewAll, ct)) return null;
        var history = db.DepartmentWorkPackageHistory.AsNoTracking().Where(item => item.WorkPackageId == id);
        if (IsTax(package) && !await SeesAllTaxAsync(callerUserId, ct))
        {
            await TrimTaxTasksAsync([package], callerUserId, ct);
            var own = package.Tasks.Select(task => task.Id).ToList();
            history = history.Where(item => item.EntityType == "Task" && own.Contains(item.EntityId));
        }
        return await history
            .OrderByDescending(item => item.ChangedAt).ThenByDescending(item => item.Id)
            .Select(item => new DepartmentWorkPackageHistoryResponse
            {
                Id = item.Id,
                EntityType = item.EntityType,
                EntityId = item.EntityId,
                Action = item.Action,
                SnapshotJson = item.SnapshotJson,
                ChangedAt = item.ChangedAt,
                ChangedByUserId = item.ChangedByUserId,
                ChangedByName = item.ChangedByUser.FullName ?? item.ChangedByUser.Email,
            }).ToListAsync(ct);
    }

    private async Task EnsureSourceCustomerActiveAsync(int? opportunityId, int? quoteId, int? tenderId, CancellationToken ct)
    {
        if (opportunityId is null && quoteId is null && tenderId is null) return;

        var customers = await db.Opportunities.Where(x => x.Id == opportunityId).Select(x => x.CustomerId)
            .Union(db.Quotes.Where(x => x.Id == quoteId).Select(x => x.CustomerId))
            .Union(db.Tenders.Where(x => x.Id == tenderId).Select(x => x.CustomerId)).ToArrayAsync(ct);
        await CustomerArchivePolicy.EnsureCustomersActiveAsync(db, customers, ct);
    }

    public async Task<DepartmentWorkPackageResponse> CreateAsync(
        CreateDepartmentWorkPackageRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        if (string.Equals(request.Kind, "Contract", StringComparison.OrdinalIgnoreCase) || request.ContractId.HasValue)
            throw Error(NotTiedToContract);
        if (!Enum.TryParse<WorkPackageKind>(request.Kind, true, out var kind))
            throw Error("Loại nhóm công việc không hợp lệ. Giá trị hợp lệ: Project hoặc Internal.");
        if (!Enum.TryParse<WorkPackagePurpose>(request.Purpose, true, out var purpose))
            throw Error("Mục đích nhóm công việc không hợp lệ.");
        if (purpose == WorkPackagePurpose.LegalPermitting)
            throw Error("Gói Pháp lý phải được tạo qua Thiết lập Pháp lý cùng mẫu checklist đã xuất bản.");
        if (purpose == WorkPackagePurpose.Tax)
            throw Error("Nhóm công việc thuế được hệ thống tạo khi có việc thuế đầu tiên. Hãy tạo việc ở Quản lý thuế.");
        ValidateDates(request.PlannedStart, request.PlannedEnd);
        var admin = await IsAdministratorAsync(callerUserId, ct);
        await ValidateDepartmentLeadAsync(request.LeadUserId, request.DepartmentRoleGroupId, ct);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;

        if (kind == WorkPackageKind.Internal)
        {
            if (purpose != WorkPackagePurpose.General)
                throw Error("Công việc nội bộ chỉ sử dụng mục đích General.");
            if (request.OperationalProjectId.HasValue || request.ContractId.HasValue || request.SourceOpportunityId.HasValue ||
                request.SourceQuoteId.HasValue || request.SourceTenderId.HasValue)
                throw Error("Công việc nội bộ không được gắn Dự án, Hợp đồng, Cơ hội, Báo giá hoặc Gói thầu.");
            var callerGroup = await UserRoleGroupIdAsync(callerUserId, ct);
            if (!admin && (callerGroup != request.DepartmentRoleGroupId || request.LeadUserId != callerUserId))
                throw Error("Công việc nội bộ phải do người phân công của chính phòng ban tạo.");
        }
        else
        {
            if (request.ParticipantDepartmentRoleGroupIds.Count > 0)
                throw Error("Nhóm công việc dự án chỉ có một phòng ban nhận việc.");
            if (!request.OperationalProjectId.HasValue)
                throw Error("Nhóm công việc dự án phải chọn Dự án.");
            await ValidateProjectScopeAsync(request, purpose, callerUserId, admin, ct);
            await ValidatePurposeAsync(request, purpose, ct);
        }

        await EnsureSourceCustomerActiveAsync(request.SourceOpportunityId, request.SourceQuoteId, request.SourceTenderId, ct);
        var now = DateTime.UtcNow;
        var entity = new DepartmentWorkPackage
        {
            Code = await WorkPackageCode.NewAsync(db, ct),
            Kind = kind,
            Purpose = purpose,
            Name = request.Name.Trim(),
            Description = TrimOrNull(request.Description),
            OperationalProjectId = request.OperationalProjectId,
            ContractId = request.ContractId,
            SourceOpportunityId = request.SourceOpportunityId,
            SourceQuoteId = request.SourceQuoteId,
            SourceTenderId = request.SourceTenderId,
            DepartmentRoleGroupId = request.DepartmentRoleGroupId,
            LeadUserId = request.LeadUserId,
            PlannedStart = AsUtcDate(request.PlannedStart),
            PlannedEnd = AsUtcDate(request.PlannedEnd),
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        entity.ParticipantGroups = await BuildParticipantGroupsAsync(request, kind, ct);
        db.DepartmentWorkPackages.Add(entity);
        await db.SaveChangesAsync(ct);
        var response = await LoadAndMapAsync(entity.Id, callerUserId, admin, ct);
        await AddHistoryAsync(entity.Id, "Package", entity.Id, "Created", response, callerUserId, ct);
        await CommitAsync(transaction, ct);
        var packagePath = $"/admin/work-packages/{entity.Id}";
        if (entity.Purpose == WorkPackagePurpose.ProcurementInputPricing)
        {
            // The whole Procurement department hears about an input-price request,
            // by email as well, not only inside the admin; the mail names the approver.
            var opportunityName = await db.Opportunities.AsNoTracking()
                .Where(item => item.Id == entity.SourceOpportunityId)
                .Select(item => item.Name).SingleOrDefaultAsync(ct);
            string? NameOf(ApplicationUser user) => user.FullName ?? user.Email ?? user.PhoneNumber;
            var people = await db.Users.AsNoTracking()
                .Where(item => item.Id == callerUserId || item.Id == entity.LeadUserId)
                .ToDictionaryAsync(item => item.Id, ct);
            var data = new Dictionary<string, string>
            {
                ["packageName"] = entity.Name,
                ["packageCode"] = entity.Code,
                ["opportunityName"] = opportunityName ?? "—",
                ["requesterName"] = people.TryGetValue(callerUserId, out var caller) ? NameOf(caller) ?? "—" : "—",
                ["approverName"] = people.TryGetValue(entity.LeadUserId, out var lead) ? NameOf(lead) ?? "—" : "—",
                ["plannedEnd"] = entity.PlannedEnd?.ToString("dd/MM/yyyy") ?? "—",
                ["packageLink"] = approvalEmails.PublicLinkOrPath(packagePath),
            };
            var department = await db.Users.AsNoTracking()
                .Where(item => item.IsActive && item.RoleEntity != null && item.RoleEntity.IsActive &&
                    item.DepartmentRoleGroupId == entity.DepartmentRoleGroupId)
                .Select(item => item.Id).ToListAsync(ct);
            foreach (var userId in department.Append(entity.LeadUserId).Distinct())
                await NotifySafelyAsync(userId, "work-package.input-pricing-requested", data,
                    "DepartmentWorkPackage", entity.Id, packagePath, ct);
        }
        else
        {
            await NotifySafelyAsync(entity.LeadUserId, "work-package.assigned",
                new Dictionary<string, string> { ["packageName"] = entity.Name, ["packageCode"] = entity.Code },
                "DepartmentWorkPackage", entity.Id, packagePath, ct);
        }
        return response;
    }

    private async Task<List<DepartmentWorkPackageParticipantGroup>> BuildParticipantGroupsAsync(
        CreateDepartmentWorkPackageRequest request,
        WorkPackageKind kind,
        CancellationToken ct)
    {
        var ids = kind == WorkPackageKind.Project
            ? new[] { request.DepartmentRoleGroupId }.ToHashSet()
            : request.ParticipantDepartmentRoleGroupIds
                .Append(request.DepartmentRoleGroupId)
                .Where(id => id > 0)
                .ToHashSet();
        var validIds = await db.RoleGroups.AsNoTracking()
            .Where(group => group.IsActive && ids.Contains(group.Id))
            .Select(group => group.Id)
            .ToListAsync(ct);
        if (validIds.Count != ids.Count)
            throw Error("Danh sách phòng ban tham gia có phòng ban không tồn tại hoặc đã ngừng hoạt động.");
        return validIds.Select(roleGroupId => new DepartmentWorkPackageParticipantGroup
        {
            RoleGroupId = roleGroupId,
        }).ToList();
    }

    public async Task<DepartmentWorkPackageResponse?> UpdateAsync(
        int id,
        UpdateDepartmentWorkPackageRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await db.DepartmentWorkPackages.Include(item => item.Tasks)
            .SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        var admin = await IsAdministratorAsync(callerUserId, ct);
        if (!await CanManagePackageAsync(entity, callerUserId, admin, ct)) throw ScopeError();
        await EnsureTenderIsMutableAsync(entity, ct);
        if (!Enum.TryParse<WorkPackageStatus>(request.Status, true, out var status))
            throw Error("Trạng thái nhóm công việc không hợp lệ.");
        ValidatePackageTransition(entity, status, await RemovedPermitTasksAsync(entity.Tasks, ct));
        var reopening = entity.Status == WorkPackageStatus.Completed && status == WorkPackageStatus.Active;
        ValidateDates(request.PlannedStart, request.PlannedEnd);
        if (IsTenderPlanningPackage(entity))
        {
            if (!request.PlannedStart.HasValue || !request.PlannedEnd.HasValue)
                throw Error("Kế hoạch đấu thầu phải có ngày bắt đầu và ngày kết thúc.");
            var deadline = await db.Tenders.AsNoTracking()
                .Where(item => item.Id == entity.SourceTenderId)
                .Select(item => item.SubmissionDeadline).SingleAsync(ct);
            if (deadline.HasValue && AsUtcDate(request.PlannedEnd.Value) > DisplaySettings.DateIn(deadline.Value, await DisplaySettings.ZoneAsync(db, ct)))
                throw Error("Ngày kết thúc nhóm hồ sơ không được sau hạn nộp thầu.");
            if (entity.Tasks.Any(task => task.Status is not (WorkTaskStatus.Cancelled or WorkTaskStatus.Disabled) &&
                    (task.PlannedStart < AsUtcDate(request.PlannedStart.Value) ||
                     task.PlannedEnd > AsUtcDate(request.PlannedEnd.Value))))
                throw Error("Khoảng thời gian kế hoạch phải bao gồm các đầu việc đang có.");
        }
        // A legacy link may be resent unchanged or cleared, never set anew.
        if (request.ContractId.HasValue && request.ContractId != entity.ContractId)
            throw Error(NotTiedToContract);
        var newLeadId = request.LeadUserId is { } leadId && leadId != entity.LeadUserId ? leadId : (int?)null;
        if (newLeadId.HasValue)
        {
            // Internal work is created and assigned by the same person.
            if (entity.Kind == WorkPackageKind.Internal)
                throw Error("Công việc nội bộ giữ người tạo làm người phân công; không đổi được người phân công.");
            await ValidateDepartmentLeadAsync(newLeadId.Value, entity.DepartmentRoleGroupId, ct);
        }
        // Serializable when reopening: the source must not be archived between this check and the commit.
        await using var transaction = reopening && db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : await BeginTransactionAsync(ct);
        if (reopening)
        {
            await EnsureSourceCustomerActiveAsync(entity.SourceOpportunityId, entity.SourceQuoteId, entity.SourceTenderId, ct);
            RecordArchiving.EnsureActive(await db.DepartmentWorkPackages.Where(item => item.Id == entity.Id)
                .Select(item => item.SourceOpportunity!.ArchivedAt ?? item.SourceQuote!.ArchivedAt
                    ?? item.SourceTender!.ArchivedAt).SingleAsync(ct));
        }
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Name = request.Name.Trim();
        entity.Description = TrimOrNull(request.Description);
        entity.ContractId = request.ContractId;
        if (newLeadId.HasValue) entity.LeadUserId = newLeadId.Value;
        entity.Status = status;
        entity.PlannedStart = AsUtcDate(request.PlannedStart);
        entity.PlannedEnd = AsUtcDate(request.PlannedEnd);
        entity.CompletedAt = status == WorkPackageStatus.Completed ? DateTime.UtcNow : null;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = await LoadAndMapAsync(id, callerUserId, admin, ct);
        await AddHistoryAsync(id, "Package", id, reopening ? "Reopened" : "Updated", response, callerUserId, ct);
        await CommitAsync(transaction, ct);
        if (newLeadId.HasValue)
            await NotifySafelyAsync(newLeadId.Value, "work-package.assigned",
                new Dictionary<string, string> { ["packageName"] = entity.Name, ["packageCode"] = entity.Code },
                "DepartmentWorkPackage", entity.Id, $"/admin/work-packages/{entity.Id}", ct);
        return response;
    }

    public async Task<DepartmentWorkTaskResponse> AddTaskAsync(
        int packageId,
        UpsertDepartmentWorkTaskRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var package = await db.DepartmentWorkPackages.SingleOrDefaultAsync(item => item.Id == packageId, ct)
            ?? throw Error("Không tìm thấy nhóm công việc.");
        await EnsureCanAssignAsync(package, callerUserId, ct);
        await EnsureTenderIsMutableAsync(package, ct);
        if (package.Purpose == WorkPackagePurpose.LegalPermitting)
            throw Error("Đầu việc Pháp lý phải được tạo cùng giấy phép qua bước Thiết lập Pháp lý.");
        if (package.Status is WorkPackageStatus.Completed or WorkPackageStatus.Cancelled)
            throw Error("Nhóm công việc đã kết thúc và không thể thêm đầu việc.");
        // Inside the transaction, so the schedule lock it takes lasts until the task is written.
        await using var transaction = await BeginTransactionAsync(ct);
        var frame = await ValidateTaskAsync(package, null, request, ct);
        var now = DateTime.UtcNow;
        var task = new DepartmentWorkTask
        {
            WorkPackageId = packageId,
            ParentTaskId = request.ParentTaskId,
            WbsCode = request.WbsCode.Trim(),
            Title = request.Title.Trim(),
            Description = TrimOrNull(request.Description),
            DepartmentRoleGroupId = ResolveTaskDepartmentRoleGroupId(package, request),
            AssigneeUserId = request.AssigneeUserId,
            ApproverUserId = request.ApproverUserId,
            KpiDefinitionId = request.KpiDefinitionId,
            ProjectScheduleNodeId = request.ProjectScheduleNodeId,
            Priority = ReadPriority(request.Priority, TaskPriority.Medium),
            PlannedStart = AsUtcDate(request.PlannedStart),
            PlannedEnd = AsUtcDate(request.PlannedEnd),
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        SetTaskLinks(task, request);
        TouchPackage(package, callerUserId, now);
        db.DepartmentWorkTasks.Add(task);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        // The history row needs the task id, so it is added after the first save, in the same transaction.
        var overrun = await RecordOverrunAsync(package, frame, task.Id, callerUserId, ct);
        if (overrun is not null) await CrmConcurrency.SaveChangesAsync(db, ct);
        if (task.ParentTaskId.HasValue)
        {
            await RollupParentTasksAsync(packageId, task.ParentTaskId.Value, callerUserId, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        var response = await LoadTaskAsync(task.Id, callerUserId, await IsAdministratorAsync(callerUserId, ct), ct);
        await AddHistoryAsync(packageId, "Task", task.Id, "Created", response, callerUserId, ct);
        await CommitAsync(transaction, ct);
        await NotifyTaskAssignedAsync(package, task, ct);
        await ProjectScheduleFrame.NotifyAsync(
            db, notifications, logger, overrun, task.Title, package.LeadUserId, callerUserId, ct);
        return response;
    }

    public async Task<DepartmentWorkTaskResponse?> UpdateTaskAsync(
        int packageId,
        int taskId,
        UpsertDepartmentWorkTaskRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var package = await db.DepartmentWorkPackages.SingleOrDefaultAsync(item => item.Id == packageId, ct)
            ?? throw Error("Không tìm thấy nhóm công việc.");
        await EnsureCanAssignAsync(package, callerUserId, ct);
        if (package.Status is WorkPackageStatus.Completed or WorkPackageStatus.Cancelled)
            throw Error("Nhóm công việc đã kết thúc và không thể chỉnh sửa đầu việc.");
        var task = await db.DepartmentWorkTasks.Include(item => item.CcUsers).Include(item => item.Predecessors)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.WorkPackageId == packageId, ct);
        if (task is null) return null;
        if (task.Status == WorkTaskStatus.Disabled)
            throw Error("Đầu việc đã vô hiệu hóa. Hãy khôi phục trước khi chỉnh sửa.");
        if (task.Status is WorkTaskStatus.Completed or WorkTaskStatus.Verified or WorkTaskStatus.Cancelled)
            throw Error("Đầu việc đã kết thúc và không thể chỉnh sửa nội dung phân công.");
        if (request.ParentTaskId.HasValue && request.ParentTaskId != task.ParentTaskId)
            throw Error("Không thể chuyển đầu việc sang công việc cha khác sau khi tạo.");
        await using var transaction = await BeginTransactionAsync(ct);
        var frame = await ValidateTaskAsync(package, task, request, ct);
        CrmConcurrency.Apply(db, task, request.RowVersion);
        var assigneeChanged = task.AssigneeUserId != request.AssigneeUserId;
        task.WbsCode = request.WbsCode.Trim();
        task.Title = request.Title.Trim();
        task.Description = TrimOrNull(request.Description);
        task.DepartmentRoleGroupId = ResolveTaskDepartmentRoleGroupId(package, request);
        task.AssigneeUserId = request.AssigneeUserId;
        task.ApproverUserId = request.ApproverUserId;
        task.KpiDefinitionId = request.KpiDefinitionId;
        task.ProjectScheduleNodeId = request.ProjectScheduleNodeId;
        task.Priority = await TaskPriorityHistory.ChangeAsync(db, TaskPrioritySources.WorkTask, task.Id, task.Priority,
            request.Priority, request.PriorityReason, callerUserId, message => Error(message), ct);
        task.PlannedStart = AsUtcDate(request.PlannedStart);
        task.PlannedEnd = AsUtcDate(request.PlannedEnd);
        task.UpdatedAt = DateTime.UtcNow;
        task.UpdatedByUserId = callerUserId;
        SyncTaskLinks(task, request);
        TouchPackage(package, callerUserId, DateTime.UtcNow);
        var overrun = await RecordOverrunAsync(package, frame, task.Id, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = await LoadTaskAsync(task.Id, callerUserId, await IsAdministratorAsync(callerUserId, ct), ct);
        await AddHistoryAsync(packageId, "Task", task.Id, "Updated", response, callerUserId, ct);
        await CommitAsync(transaction, ct);
        if (assigneeChanged) await NotifyTaskAssignedAsync(package, task, ct);
        await ProjectScheduleFrame.NotifyAsync(
            db, notifications, logger, overrun, task.Title, package.LeadUserId, callerUserId, ct);
        return response;
    }

    public async Task<DepartmentWorkTaskResponse?> SetTaskPriorityAsync(
        int packageId,
        int taskId,
        SetTaskPriorityRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var package = await db.DepartmentWorkPackages.SingleOrDefaultAsync(item => item.Id == packageId, ct)
            ?? throw Error("Không tìm thấy nhóm công việc.");
        var task = await db.DepartmentWorkTasks
            .SingleOrDefaultAsync(item => item.Id == taskId && item.WorkPackageId == packageId, ct);
        if (task is null) return null;
        // The assignee re-ranks their own task; anyone else needs the right to edit it.
        if (task.AssigneeUserId != callerUserId || !await permissions.HasAsync(callerUserId, ProgressPermission, ct))
        {
            if (!await permissions.HasAsync(callerUserId, AssignPermission, ct)) throw ScopeError();
            await EnsureCanAssignAsync(package, callerUserId, ct);
        }
        await EnsureTenderIsMutableAsync(package, ct);
        if (package.Status is WorkPackageStatus.Completed or WorkPackageStatus.Cancelled)
            throw Error("Nhóm công việc đã kết thúc và không thể chỉnh sửa đầu việc.");
        if (task.Status is not (WorkTaskStatus.Planned or WorkTaskStatus.InProgress))
            throw Error("Chỉ đổi được mức ưu tiên của đầu việc chưa bắt đầu hoặc đang thực hiện.");
        await using var transaction = await BeginTransactionAsync(ct);
        var priority = await TaskPriorityHistory.ChangeAsync(db, TaskPrioritySources.WorkTask, task.Id, task.Priority,
            request.Priority, request.Reason, callerUserId, message => Error(message), ct);
        var admin = await IsAdministratorAsync(callerUserId, ct);
        if (task.Priority == priority) return await LoadTaskAsync(task.Id, callerUserId, admin, ct);
        CrmConcurrency.Apply(db, task, request.RowVersion);
        task.Priority = priority;
        task.UpdatedAt = DateTime.UtcNow;
        task.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = await LoadTaskAsync(task.Id, callerUserId, admin, ct);
        await AddHistoryAsync(packageId, "Task", task.Id, "Updated", response, callerUserId, ct);
        await CommitAsync(transaction, ct);
        return response;
    }

    public async Task<IReadOnlyList<TaskPriorityChangeResponse>?> GetTaskPriorityHistoryAsync(
        int packageId, int taskId, int callerUserId, bool canViewAll, CancellationToken ct = default)
    {
        var package = await GetAsync(packageId, callerUserId, canViewAll, ct);
        if (package is null || package.Tasks.All(task => task.Id != taskId)) return null;
        return await TaskPriorityHistory.ListAsync(db, TaskPrioritySources.WorkTask, taskId, ct);
    }

    public async Task<IReadOnlyList<ScheduleOverrunResponse>?> GetTaskScheduleOverrunsAsync(
        int packageId, int taskId, int callerUserId, bool canViewAll, CancellationToken ct = default)
    {
        var package = await GetAsync(packageId, callerUserId, canViewAll, ct);
        if (package is null || package.Tasks.All(task => task.Id != taskId)) return null;
        return await ProjectScheduleFrame.ListAsync(db, TaskPrioritySources.WorkTask, taskId, ct);
    }

    private static TaskPriority ReadPriority(string? value, TaskPriority current) =>
        TaskPriorityRules.TryRead(value, current, out var priority)
            ? priority
            : throw Error(TaskPriorityRules.InvalidMessage);

    public async Task<DepartmentWorkTaskResponse?> UpdateProgressAsync(
        int packageId,
        int taskId,
        UpdateDepartmentWorkTaskProgressRequest request,
        int callerUserId,
        CancellationToken ct = default)
    {
        var tasks = await db.DepartmentWorkTasks
            .Include(item => item.WorkPackage)
            .Include(item => item.Predecessors).ThenInclude(link => link.PredecessorTask)
            .Where(item => item.WorkPackageId == packageId)
            .ToListAsync(ct);
        var task = tasks.SingleOrDefault(item => item.Id == taskId);
        if (task is null) return null;
        if (task.Status == WorkTaskStatus.Disabled)
            throw Error("Đầu việc đã vô hiệu hóa. Hãy khôi phục trước khi cập nhật tiến độ.");
        var statusBefore = task.Status;
        var admin = await IsAdministratorAsync(callerUserId, ct);
        if (!await CanOperateTaskAsync(task, callerUserId, admin, ct))
        {
            if (task.WorkPackage.Purpose == WorkPackagePurpose.LegalPermitting) throw ScopeError();
            throw Error("Chỉ người được giao, trưởng nhóm, PM dự án hoặc người quản lý nhóm công việc mới được thao tác đầu việc này.",
                OperateForbiddenCode);
        }
        var hasSubtasks = tasks.Any(item => item.ParentTaskId == taskId);
        await EnsureTenderIsMutableAsync(task.WorkPackage, ct);
        if (task.WorkPackage.Status != WorkPackageStatus.Active)
            throw Error("Nhóm công việc phải ở trạng thái Đang thực hiện trước khi cập nhật tiến độ.");
        if (!Enum.TryParse<WorkTaskStatus>(request.Status, true, out var status) ||
            status is not (WorkTaskStatus.InProgress or WorkTaskStatus.Completed or WorkTaskStatus.Cancelled))
            throw Error("Người phụ trách chỉ được chuyển đầu việc sang Đang thực hiện, Hoàn thành hoặc Hủy.");
        if (hasSubtasks && status is not (WorkTaskStatus.Completed or WorkTaskStatus.Cancelled))
            throw Error("Công việc cha chỉ được hoàn thành hoặc hủy cùng các công việc con.");
        if (hasSubtasks && status == WorkTaskStatus.Completed && !request.ConfirmSubtasksCompletion)
            throw Error("Cần xác nhận hoàn thành các công việc con trước khi tiếp tục.",
                "WORK_TASK_SUBTASK_CONFIRMATION_REQUIRED");
        if (task.Status == WorkTaskStatus.Cancelled && (await RemovedPermitTasksAsync([task], ct)).Contains(task.Id))
            throw Error("Không thể mở lại công việc của giấy phép đã bỏ. Hãy thêm lại giấy phép qua Thiết lập Pháp lý.");
        // Reopening resumes where the task stopped, whatever percent the client sent.
        var progressPercent = status == WorkTaskStatus.InProgress &&
            task.Status is WorkTaskStatus.Completed or WorkTaskStatus.Cancelled
                ? task.ReopenedProgress()
                : request.ProgressPercent;
        if (!hasSubtasks)
            ValidateTaskProgressTransition(task, status, progressPercent);
        else if (status == WorkTaskStatus.Completed && request.ProgressPercent != 100)
            throw Error("Công việc cha phải đạt tiến độ 100% trước khi hoàn thành.");

        if (status == WorkTaskStatus.Completed && task.WorkPackage.Purpose == WorkPackagePurpose.LegalPermitting)
        {
            var completionIds = hasSubtasks
                ? GetTaskDescendants(taskId, tasks)
                    .Where(item => item.Status == WorkTaskStatus.InProgress)
                    .Select(item => item.Id).ToHashSet()
                : new HashSet<int> { taskId };
            var permits = await db.PermitChecklistItems.AsNoTracking()
                .Where(item => item.WorkTaskId.HasValue && completionIds.Contains(item.WorkTaskId.Value))
                .ToListAsync(ct);
            var readyTaskIds = permits.Where(item => item.Status == PermitStatus.Issued &&
                    item.IssuedAt.HasValue && item.IssuedFilePath != null)
                .Select(item => item.WorkTaskId!.Value).ToHashSet();
            if (completionIds.Any(id => !readyTaskIds.Contains(id)))
                throw Error("Chỉ được trình duyệt khi giấy phép đã được cấp, có ngày cấp và tệp giấy phép.");
        }

        var hierarchyRelatedIds = GetHierarchyRelatedTaskIds(taskId,
            tasks.Select(item => new TaskHierarchyNode(item.Id, item.ParentTaskId)).ToList());
        var reopeningTask = !hasSubtasks && status == WorkTaskStatus.InProgress &&
            task.Status is WorkTaskStatus.Completed or WorkTaskStatus.Cancelled;
        var descendantTasks = hasSubtasks ? GetTaskDescendants(taskId, tasks) : new List<DepartmentWorkTask>();
        // A disabled subtree is pending restore or permanent deletion; cancelling
        // the parent must not overwrite its retention metadata.
        var cascadeDescendants = descendantTasks
            .Where(item => item.Status != WorkTaskStatus.Disabled)
            .ToList();
        var completionTasks = descendantTasks
            .Where(item => item.Status == WorkTaskStatus.InProgress)
            .ToList();
        if (hasSubtasks && status == WorkTaskStatus.Completed &&
            descendantTasks.Any(item => item.Status == WorkTaskStatus.Planned))
            throw Error("Công việc con chưa bắt đầu phải được bắt đầu hoặc hủy trước khi hoàn thành công việc cha.",
                "WORK_TASK_SUBTASKS_NOT_READY");
        if (status is WorkTaskStatus.InProgress or WorkTaskStatus.Completed)
        {
            var completingIds = completionTasks.Select(item => item.Id).ToHashSet();
            completingIds.Add(taskId);
            var blocked = tasks.Where(item => completingIds.Contains(item.Id))
                .SelectMany(item => item.Predecessors)
                .Any(link => !hierarchyRelatedIds.Contains(link.PredecessorTaskId) &&
                    !completingIds.Contains(link.PredecessorTaskId) &&
                    link.PredecessorTask.Status is not (WorkTaskStatus.Completed or WorkTaskStatus.Verified or WorkTaskStatus.Disabled));
            if (blocked)
                throw Error("Chỉ được bắt đầu đầu việc sau khi mọi công tác tiên quyết đã hoàn thành.");
        }
        // Read before the change: the tasks that start waiting for an approver, and those that stop waiting.
        var awaitingTasks = (status != WorkTaskStatus.Completed ? new List<DepartmentWorkTask>()
                : hasSubtasks ? completionTasks : [task])
            .Where(item => AwaitsApprover(item, tasks)).ToList();
        var withdrawnTasks = (reopeningTask || status == WorkTaskStatus.Cancelled
                ? hasSubtasks ? cascadeDescendants : [task]
                : new List<DepartmentWorkTask>())
            .Where(item => item.Status == WorkTaskStatus.Completed && AwaitsApprover(item, tasks)).ToList();
        if (taskEmails is not null) await taskEmails.EnsureReachableAsync(awaitingTasks, callerUserId, ct);

        await using var transaction = await BeginTransactionAsync(ct);
        CrmConcurrency.Apply(db, task, request.RowVersion);
        var now = DateTime.UtcNow;
        if (hasSubtasks && status == WorkTaskStatus.Completed)
        {
            foreach (var child in completionTasks)
            {
                child.MarkCompleted(now);
                child.VerifiedAt = null;
                child.VerifiedByUserId = null;
                child.UpdatedAt = now;
                child.UpdatedByUserId = callerUserId;
            }
        }
        else if (hasSubtasks && status == WorkTaskStatus.Cancelled)
        {
            foreach (var child in cascadeDescendants)
            {
                child.Status = WorkTaskStatus.Cancelled;
                child.CompletedAt = null;
                child.VerifiedAt = null;
                child.VerifiedByUserId = null;
                child.UpdatedAt = now;
                child.UpdatedByUserId = callerUserId;
            }
            task.Status = WorkTaskStatus.Cancelled;
            task.CompletedAt = null;
            task.VerifiedAt = null;
            task.VerifiedByUserId = null;
            task.UpdatedAt = now;
            task.UpdatedByUserId = callerUserId;
        }
        else
        {
            if (status == WorkTaskStatus.Completed)
            {
                task.MarkCompleted(now);
            }
            else
            {
                task.Status = status;
                if (status == WorkTaskStatus.InProgress)
                {
                    task.ProgressPercent = progressPercent;
                    task.ActualStart ??= now;
                }
                task.CompletedAt = null;
            }
            if (status == WorkTaskStatus.InProgress)
            {
                task.VerifiedAt = null;
                task.VerifiedByUserId = null;
            }
            task.UpdatedAt = now;
            task.UpdatedByUserId = callerUserId;
        }
        TouchPackage(task.WorkPackage, callerUserId, now);
        if (taskEmails is not null)
        {
            foreach (var item in awaitingTasks) await taskEmails.EnqueueRequestAsync(item, callerUserId, ct);
            foreach (var item in withdrawnTasks) await taskEmails.EnqueueWithdrawnAsync(item, callerUserId, ct);
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (hasSubtasks && status != WorkTaskStatus.Cancelled)
        {
            await RollupParentTasksAsync(packageId, taskId, callerUserId, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        else if (task.ParentTaskId.HasValue)
        {
            await RollupParentTasksAsync(packageId, task.ParentTaskId.Value, callerUserId, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }

        var changedChildren = hasSubtasks && status == WorkTaskStatus.Cancelled
            ? cascadeDescendants
            : completionTasks;
        foreach (var child in changedChildren)
        {
            var childResponse = await LoadTaskAsync(child.Id, callerUserId, admin, ct);
            await AddHistoryAsync(packageId, "Task", child.Id,
                status == WorkTaskStatus.Cancelled ? "CancelledByParent" : "CompletedByParent", childResponse,
                callerUserId, ct);
        }
        var response = await LoadTaskAsync(task.Id, callerUserId, admin, ct);
        await AddHistoryAsync(packageId, "Task", task.Id,
            hasSubtasks ? status == WorkTaskStatus.Cancelled ? "CancelledWithSubtasks" : "CompletedWithSubtasks" :
            reopeningTask ? "Reopened" : status switch
            {
                WorkTaskStatus.Completed => "Progressed",
                WorkTaskStatus.Cancelled => "Cancelled",
                _ => "Progressed",
            }, response, callerUserId, ct);
        await CommitAsync(transaction, ct);

        var completedTasks = hasSubtasks && status == WorkTaskStatus.Completed
            ? completionTasks
            : status == WorkTaskStatus.Completed ? new List<DepartmentWorkTask> { task } : new List<DepartmentWorkTask>();
        foreach (var completedTask in completedTasks.Where(item =>
                     RequiresConfirmation(item.WorkPackage, item.KpiDefinitionId, item.ApproverUserId, item.AssigneeUserId)))
        {
            var verifierId = completedTask.ApproverUserId ?? completedTask.WorkPackage.LeadUserId;
            await NotifySafelyAsync(verifierId, completedTask.WorkPackage.Kind == WorkPackageKind.Project
                    ? "work-task.project-awaiting-verification"
                    : "work-task.awaiting-verification",
                new Dictionary<string, string>
                {
                    ["taskTitle"] = completedTask.Title,
                    ["packageName"] = completedTask.WorkPackage.Name,
                },
                "DepartmentWorkTask", completedTask.Id,
                $"/admin/work-packages/{packageId}?taskId={completedTask.Id}", ct);
        }
        if (task.Status != statusBefore) await NotifyRelatedAsync(task, callerUserId, ct);
        return response;
    }

    public async Task<DepartmentWorkTaskResponse?> VerifyTaskAsync(
        int packageId,
        int taskId,
        VerifyDepartmentWorkTaskRequest request,
        int callerUserId,
        CancellationToken ct = default,
        int? actedByUserId = null)
    {
        var task = await db.DepartmentWorkTasks.Include(item => item.WorkPackage)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.WorkPackageId == packageId, ct);
        if (task is null) return null;
        // Managing every package does not open a tax task to someone without the tax permission.
        var admin = await IsAdministratorAsync(callerUserId, ct) &&
            (!IsTax(task.WorkPackage) || await SeesAllTaxAsync(callerUserId, ct));
        var isLegal = task.WorkPackage.Purpose == WorkPackagePurpose.LegalPermitting;
        if (!admin && !ApprovalDecisionRules.IsNamedApprover(task.ApproverUserId, task.WorkPackage.LeadUserId, callerUserId))
            throw Error("Chỉ người duyệt được chỉ định hoặc người phân công của phòng mới được xác nhận đầu việc.");
        if (await db.DepartmentWorkTasks.AsNoTracking().AnyAsync(item => item.ParentTaskId == taskId, ct))
            throw Error("Công việc cha được xác nhận tự động khi các công việc con đã được xác nhận.");
        await EnsureTenderIsMutableAsync(task.WorkPackage, ct);
        if (task.AssigneeUserId == callerUserId)
            throw Error("Người thực hiện không được tự xác nhận đầu việc của chính mình.");
        if (task.WorkPackage.Status != WorkPackageStatus.Active)
            throw Error("Chỉ được xác nhận đầu việc khi nhóm công việc đang thực hiện.");
        if (task.Status != WorkTaskStatus.Completed ||
            !RequiresConfirmation(task.WorkPackage, task.KpiDefinitionId, task.ApproverUserId, task.AssigneeUserId))
            throw Error("Chỉ đầu việc đã hoàn thành và thuộc luồng có duyệt mới được xác nhận.");
        if (!request.Confirm && string.IsNullOrWhiteSpace(request.Reason))
            throw Error("Trả lại đầu việc phải có lý do.");
        await using var transaction = await BeginTransactionAsync(ct);
        CrmConcurrency.Apply(db, task, request.RowVersion);
        task.Status = request.Confirm ? WorkTaskStatus.Verified : WorkTaskStatus.InProgress;
        task.ProgressPercent = request.Confirm ? 100 : task.ReopenedProgress();
        task.CompletedAt = request.Confirm ? task.CompletedAt : null;
        task.VerifiedAt = request.Confirm ? DateTime.UtcNow : null;
        task.VerifiedByUserId = request.Confirm ? callerUserId : null;
        task.UpdatedAt = DateTime.UtcNow;
        task.UpdatedByUserId = callerUserId;
        TouchPackage(task.WorkPackage, callerUserId, DateTime.UtcNow);
        if (taskEmails is not null)
            await taskEmails.EnqueueResultAsync(request.Confirm ? WorkTaskEmails.Confirmed : WorkTaskEmails.Returned, task,
                callerUserId, actedByUserId, request.Reason?.Trim(), ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (task.ParentTaskId.HasValue)
        {
            await RollupParentTasksAsync(packageId, task.ParentTaskId.Value, callerUserId, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        var response = await LoadTaskAsync(task.Id, callerUserId, admin, ct);
        await AddHistoryAsync(packageId, "Task", task.Id, request.Confirm ? "Verified" : "Returned",
            new { Task = response, Reason = request.Reason?.Trim() }, callerUserId, ct);
        await CommitAsync(transaction, ct);
        await NotifySafelyAsync(task.AssigneeUserId,
            request.Confirm && isLegal ? "work-task.legal-verified" :
                request.Confirm && task.WorkPackage.Kind == WorkPackageKind.Project ? "work-task.project-verified" :
                request.Confirm ? "work-task.verified" :
                isLegal ? "work-task.returned" : "work-task.review-returned",
            new Dictionary<string, string> { ["taskTitle"] = task.Title, ["packageName"] = task.WorkPackage.Name },
            "DepartmentWorkTask", task.Id, $"/admin/work-packages/{packageId}?taskId={task.Id}", ct);
        await NotifyRelatedAsync(task, callerUserId, ct);
        return response;
    }

    /// <summary>
    /// Tells the people the task shows to under "Liên quan" (CC, and assignees of its predecessor and
    /// successor tasks) that its status changed. Never its own assignee or the person who changed it;
    /// inactive people are skipped by the notification service.
    /// </summary>
    private async Task NotifyRelatedAsync(DepartmentWorkTask task, int callerUserId, CancellationToken ct)
    {
        var recipients = await db.DepartmentWorkTaskCcUsers.AsNoTracking()
            .Where(cc => cc.WorkTaskId == task.Id).Select(cc => cc.UserId)
            .Concat(db.DepartmentWorkTaskDependencies.AsNoTracking()
                .Where(link => link.WorkTaskId == task.Id && link.PredecessorTask.Status != WorkTaskStatus.Disabled)
                .Select(link => link.PredecessorTask.AssigneeUserId))
            .Concat(db.DepartmentWorkTaskDependencies.AsNoTracking()
                .Where(link => link.PredecessorTaskId == task.Id && link.WorkTask.Status != WorkTaskStatus.Disabled)
                .Select(link => link.WorkTask.AssigneeUserId))
            .Distinct().ToListAsync(ct);
        var data = new Dictionary<string, string> { ["taskTitle"] = task.Title, ["packageName"] = task.WorkPackage.Name };
        foreach (var userId in recipients.Where(id => id != task.AssigneeUserId && id != callerUserId))
            await NotifySafelyAsync(userId, RelatedStatusChangedTemplate, data, "DepartmentWorkTask", task.Id,
                $"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}", ct);
    }

    public const string RelatedStatusChangedTemplate = "work-task.related-status-changed";

    private IQueryable<DepartmentWorkPackage> BaseQuery() => db.DepartmentWorkPackages.AsNoTracking()
        .Include(item => item.OperationalProject)
        .Include(item => item.Contract)
        .Include(item => item.SourceOpportunity)
        .Include(item => item.SourceQuote)
        .Include(item => item.SourceTender)
        .Include(item => item.DepartmentRoleGroup)
        .Include(item => item.ParticipantGroups).ThenInclude(participant => participant.RoleGroup)
        .Include(item => item.LeadUser)
        .Include(item => item.Tasks).ThenInclude(task => task.AssigneeUser)
        .Include(item => item.Tasks).ThenInclude(task => task.ApproverUser)
        .Include(item => item.Tasks).ThenInclude(task => task.KpiDefinition)
        .Include(item => item.Tasks).ThenInclude(task => task.DepartmentRoleGroup)
        .Include(item => item.Tasks).ThenInclude(task => task.CcUsers).ThenInclude(cc => cc.User)
        .Include(item => item.Tasks).ThenInclude(task => task.Predecessors)
        .Include(item => item.InputPriceOffers).ThenInclude(offer => offer.Vendor)
        .Include(item => item.InputPriceOffers).ThenInclude(offer => offer.ApprovalApprover)
        .Include(item => item.InputPriceOffers).ThenInclude(offer => offer.Lines)
        .Include(item => item.FinanceReview).ThenInclude(review => review!.ReviewedByUser)
        .Include(item => item.FinanceReview).ThenInclude(review => review!.ApprovalApprover);

    private async Task ValidatePurposeAsync(
        CreateDepartmentWorkPackageRequest request,
        WorkPackagePurpose purpose,
        CancellationToken ct)
    {
        var groupCode = await db.RoleGroups.AsNoTracking()
            .Where(group => group.Id == request.DepartmentRoleGroupId)
            .Select(group => group.Code)
            .SingleAsync(ct);
        var expectedGroup = purpose switch
        {
            WorkPackagePurpose.ProcurementInputPricing => RoleGroupCodes.Procurement,
            WorkPackagePurpose.FinanceCommercialReview or WorkPackagePurpose.FinanceTenderReview => RoleGroupCodes.Finance,
            WorkPackagePurpose.LegalPermitting => RoleGroupCodes.Construction,
            _ => null,
        };
        if (expectedGroup is not null && !string.Equals(groupCode, expectedGroup, StringComparison.OrdinalIgnoreCase))
            throw Error("Mục đích nghiệp vụ không phù hợp với phòng ban nhận việc.");
        if ((purpose is WorkPackagePurpose.ProcurementInputPricing or WorkPackagePurpose.FinanceCommercialReview or WorkPackagePurpose.FinanceTenderReview) &&
            request.ContractId.HasValue)
            throw Error("Nhóm công việc tiền hợp đồng không được gắn hợp đồng thực hiện.");
        if (purpose == WorkPackagePurpose.TenderPlanning)
        {
            if (!request.SourceTenderId.HasValue)
                throw Error("Kế hoạch đấu thầu phải gắn với một Gói thầu nguồn.");
            if (request.ContractId.HasValue || request.SourceOpportunityId.HasValue || request.SourceQuoteId.HasValue)
                throw Error("Kế hoạch đấu thầu chỉ được gắn với Gói thầu và Dự án nguồn.");
            if (!request.PlannedStart.HasValue || !request.PlannedEnd.HasValue)
                throw Error("Nhóm hồ sơ trong Kế hoạch đấu thầu phải có ngày bắt đầu và ngày kết thúc.");

            var tender = await db.Tenders.AsNoTracking()
                .Where(item => item.Id == request.SourceTenderId.Value)
                .Select(item => new { item.Status, item.SubmissionDeadline })
                .SingleOrDefaultAsync(ct) ?? throw Error("Gói thầu nguồn không tồn tại.");
            if (tender.Status != TenderStatus.Preparing)
                throw Error("Chỉ được lập hoặc bổ sung Kế hoạch đấu thầu khi Gói thầu đang chuẩn bị.");
            if (tender.SubmissionDeadline is DateTime deadline &&
                AsUtcDate(request.PlannedEnd.Value) > DisplaySettings.DateIn(deadline, await DisplaySettings.ZoneAsync(db, ct)))
                throw Error("Ngày kết thúc nhóm hồ sơ không được sau hạn nộp thầu.");
            if (await db.DepartmentWorkPackages.AsNoTracking().AnyAsync(item =>
                    item.SourceTenderId == request.SourceTenderId &&
                    (item.Purpose == WorkPackagePurpose.TenderPlanning ||
                        item.Purpose == WorkPackagePurpose.General) &&
                    item.DepartmentRoleGroupId == request.DepartmentRoleGroupId &&
                    item.Status != WorkPackageStatus.Cancelled, ct))
                throw Error("Phòng ban này đã có một nhóm hồ sơ đang hoạt động trong Kế hoạch đấu thầu.");
        }
        else if (purpose == WorkPackagePurpose.General && request.SourceTenderId.HasValue)
        {
            throw Error("Nhóm hồ sơ của Gói thầu phải dùng mục đích Kế hoạch đấu thầu.");
        }

        if (request.SourceQuoteId.HasValue)
        {
            var quote = await db.Quotes.AsNoTracking().Where(item => item.Id == request.SourceQuoteId)
                .Select(item => new { item.OperationalProjectId, item.OpportunityId }).SingleOrDefaultAsync(ct)
                ?? throw Error("Báo giá nguồn không tồn tại.");
            if (quote.OperationalProjectId != request.OperationalProjectId ||
                request.SourceOpportunityId.HasValue && quote.OpportunityId != request.SourceOpportunityId)
                throw Error("Báo giá nguồn phải thuộc đúng Dự án và Cơ hội của nhóm công việc.");
        }
        if (request.SourceTenderId.HasValue)
        {
            var tenderProjectId = await db.Tenders.AsNoTracking().Where(item => item.Id == request.SourceTenderId)
                .Select(item => item.OperationalProjectId).SingleOrDefaultAsync(ct);
            if (!tenderProjectId.HasValue || tenderProjectId != request.OperationalProjectId)
                throw Error("Gói thầu nguồn phải thuộc đúng Dự án của nhóm công việc.");
        }
        if (purpose == WorkPackagePurpose.FinanceCommercialReview && !request.SourceQuoteId.HasValue)
            throw Error("Rà soát thương mại phải gắn với một Báo giá.");
        if (purpose == WorkPackagePurpose.FinanceTenderReview && !request.SourceTenderId.HasValue)
            throw Error("Rà soát hồ sơ tài chính dự thầu phải gắn với một Gói thầu.");
        if (purpose == WorkPackagePurpose.ProcurementInputPricing && !request.SourceOpportunityId.HasValue)
            throw Error("Yêu cầu giá đầu vào phải gắn với Cơ hội của Dự án.");
        if (purpose == WorkPackagePurpose.ProcurementInputPricing && request.SourceQuoteId.HasValue &&
            await db.DepartmentWorkPackages.AsNoTracking().AnyAsync(item =>
                item.Purpose == WorkPackagePurpose.ProcurementInputPricing &&
                item.SourceQuoteId == request.SourceQuoteId &&
                item.Status != WorkPackageStatus.Cancelled, ct))
            throw Error("Báo giá này đã có một yêu cầu giá đầu vào đang hoạt động.");
    }

    private async Task ValidateProjectScopeAsync(
        CreateDepartmentWorkPackageRequest request,
        WorkPackagePurpose purpose,
        int callerUserId,
        bool admin,
        CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.Id == request.OperationalProjectId)
            .Select(item => new { item.Id, item.ProjectManagerUserId })
            .SingleOrDefaultAsync(ct) ?? throw Error("Dự án không tồn tại.");
        if (purpose == WorkPackagePurpose.TenderPlanning &&
            (!await permissions.HasAsync(callerUserId, "crm.tenders.manage", ct) ||
             !await projectAccess.CanViewOperationalProjectAsync(callerUserId, project.Id, ct)))
            throw ScopeError();
        var receivingGroupCode = await db.RoleGroups.AsNoTracking()
            .Where(group => group.Id == request.DepartmentRoleGroupId && group.IsActive)
            .Select(group => group.Code)
            .SingleOrDefaultAsync(ct);
        if (receivingGroupCode is null)
            throw Error("Phòng ban nhận việc không tồn tại hoặc đã ngừng hoạt động.");
        var isOpportunityOwner = false;
        var isTenderOwner = false;
        if (request.SourceOpportunityId.HasValue)
        {
            var opportunity = await db.Opportunities.AsNoTracking()
                .Where(item => item.Id == request.SourceOpportunityId)
                .Select(item => new { item.OperationalProjectId, item.OwnerUserId, item.Stage })
                .SingleOrDefaultAsync(ct);
            var quoteHasOwnProject = purpose == WorkPackagePurpose.FinanceCommercialReview &&
                request.SourceQuoteId.HasValue && opportunity?.OperationalProjectId is null &&
                await db.Quotes.AsNoTracking().AnyAsync(quote => quote.Id == request.SourceQuoteId &&
                    quote.OpportunityId == request.SourceOpportunityId && quote.OperationalProjectId == project.Id, ct);
            if (opportunity is null || (opportunity.OperationalProjectId != project.Id && !quoteHasOwnProject) ||
                opportunity.Stage == OpportunityStage.Lost)
                throw Error("Cơ hội phải đang hoạt động và gắn đúng Dự án.");
            isOpportunityOwner = opportunity.OwnerUserId == callerUserId;
        }
        if (request.SourceTenderId.HasValue)
        {
            isTenderOwner = await db.Tenders.AsNoTracking().AnyAsync(tender =>
                tender.Id == request.SourceTenderId && tender.OperationalProjectId == project.Id &&
                (tender.PreparerUserId == callerUserId || tender.CreatedByUserId == callerUserId), ct);
        }
        if (purpose == WorkPackagePurpose.FinanceCommercialReview && request.SourceQuoteId is int quoteId)
        {
            var source = await db.Quotes.AsNoTracking().Where(quote => quote.Id == quoteId)
                .Select(quote => new { quote.Method, quote.Status }).SingleOrDefaultAsync(ct);
            if (await CanManageQuoteReviewAsync(quoteId, project.Id, callerUserId, ct))
            {
                if (source?.Method == QuoteMethod.File && source.Status != QuoteStatus.Approved)
                    throw Error("Hãy duyệt nội bộ báo giá tệp trước khi yêu cầu Tài chính rà soát.",
                        "QUOTE_FILE_FINANCE_APPROVAL_REQUIRED");
                return;
            }
            if (source?.Method == QuoteMethod.File) throw ScopeError();
        }
        if (!admin && project.ProjectManagerUserId != callerUserId && !isOpportunityOwner && !isTenderOwner &&
            !await CanAssignOnProjectAsync(callerUserId, project.Id, ct))
            throw Error("Chỉ PM Dự án, Kinh doanh phụ trách Cơ hội, người lập Gói thầu hoặc người có quyền phân công nhóm công việc (và xem được Dự án) được giao việc cho phòng ban.");
    }

    // RBAC route: the assign permission, limited to Projects the caller can see.
    private async Task<bool> CanAssignOnProjectAsync(int callerUserId, int projectId, CancellationToken ct) =>
        await permissions.HasAsync(callerUserId, AssignPermission, ct) &&
        await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct);

    private async Task<FrameEvaluation?> ValidateTaskAsync(
        DepartmentWorkPackage package,
        DepartmentWorkTask? existing,
        UpsertDepartmentWorkTaskRequest request,
        CancellationToken ct)
    {
        var taskId = existing?.Id;
        await EnsureTenderIsMutableAsync(package, ct);
        if (!taskId.HasValue && request.ParentTaskId.HasValue)
        {
            var parent = await db.DepartmentWorkTasks.AsNoTracking()
                .Where(item => item.Id == request.ParentTaskId && item.WorkPackageId == package.Id)
                .Select(item => new { item.Status, item.KpiDefinitionId })
                .SingleOrDefaultAsync(ct);
            if (parent is null)
                throw Error("Công việc cha phải thuộc cùng nhóm công việc.");
            if (parent.Status is not (WorkTaskStatus.Planned or WorkTaskStatus.InProgress))
                throw Error("Chỉ công việc cha chưa hoàn thành mới được thêm công việc con.");
            if (parent.KpiDefinitionId.HasValue)
                throw Error("Công việc cha đang ghi nhận KPI; hãy bỏ KPI trước khi thêm công việc con.");
        }
        if (taskId.HasValue && request.KpiDefinitionId.HasValue &&
            await db.DepartmentWorkTasks.AsNoTracking().AnyAsync(item => item.ParentTaskId == taskId, ct))
            throw Error("Công việc cha không ghi nhận KPI trực tiếp; KPI thuộc các công việc con.");
        var taskGroupId = ResolveTaskDepartmentRoleGroupId(package, request);
        var isTax = IsTax(package);
        // A hidden sibling would leave its parent or follower unreadable, so tax tasks stand alone.
        if (isTax && (request.ParentTaskId.HasValue || request.PredecessorTaskIds.Count > 0))
            throw Error("Việc thuế không chia việc con và không chờ đầu việc khác.");
        if (isTax && !request.ApproverUserId.HasValue)
            throw Error("Hãy chọn người duyệt việc thuế.", "TAX_APPROVER_REQUIRED");
        if (isTax)
            await TaxTaskService.EnsurePeopleAsync(db, permissions, request.AssigneeUserId,
                request.ApproverUserId, request.CcUserIds, ct);
        if (package.Kind == WorkPackageKind.Internal && !isTax)
        {
            var participant = await db.DepartmentWorkPackageParticipantGroups.AsNoTracking().AnyAsync(item =>
                item.WorkPackageId == package.Id && item.RoleGroupId == taskGroupId, ct);
            if (!participant)
                throw Error("Phòng ban của đầu việc phải thuộc danh sách phòng ban tham gia công việc nội bộ.");
        }
        if (request.PlannedEnd < request.PlannedStart)
            throw Error("Ngày kết thúc đầu việc không được trước ngày bắt đầu.");
        if (request.ApproverUserId == request.AssigneeUserId)
            throw Error("Người duyệt phải khác người phụ trách đầu việc.");
        // Nobody is defaulted to the confirmer: the requester picks one. Only a task its own assigner
        // gave to themselves in an internal package has nobody to confirm it.
        if (!request.ApproverUserId.HasValue && RequiresConfirmation(package, request.KpiDefinitionId, null, request.AssigneeUserId))
            throw Error("Hãy chọn người xác nhận đầu việc.");
        if (IsTenderPlanningPackage(package))
        {
            if (package.PlannedStart.HasValue && AsUtcDate(request.PlannedStart) < AsUtcDate(package.PlannedStart.Value) ||
                package.PlannedEnd.HasValue && AsUtcDate(request.PlannedEnd) > AsUtcDate(package.PlannedEnd.Value))
                throw Error("Thời gian đầu việc phải nằm trong khoảng thời gian của nhóm hồ sơ đấu thầu.");
        }
        if (package.Purpose == WorkPackagePurpose.LegalPermitting)
        {
            await ValidateActiveProjectMemberAsync(package.OperationalProjectId!.Value, request.AssigneeUserId, "Người phụ trách", "assigneeUserId", ct);
            if (!request.ApproverUserId.HasValue)
                throw Error("Đầu việc Pháp lý phải có người duyệt độc lập.");
            await ValidateActiveProjectMemberAsync(package.OperationalProjectId.Value, request.ApproverUserId.Value, "Người duyệt", "approverUserId", ct);
        }
        else
        {
            await ValidateDepartmentUserAsync(request.AssigneeUserId, taskGroupId, "Người phụ trách", ct);
            // A design task raised by Pháp lý for a permit is verified by the permit owner, who is outside Thiết kế.
            if (existing?.SourceMeetingConclusionId is not null)
            {
                // A task from meeting minutes is confirmed by someone of the Project team (BB-13), not of the department.
                if (request.ApproverUserId != existing.ApproverUserId && !(request.ApproverUserId is { } confirmer &&
                        (await ProjectMeetingService.ConfirmersAsync(db, permissions, package.OperationalProjectId!.Value, ct))
                            .Any(person => person.Id == confirmer)))
                    throw Error("Người xác nhận phải thuộc đội ngũ Dự án và có quyền xác nhận công việc.");
            }
            else if (!isTax && request.ApproverUserId.HasValue && existing?.SourcePermitId is null)
            {
                await ValidateDepartmentUserAsync(request.ApproverUserId.Value, taskGroupId, "Người duyệt", ct);
            }
        }
        foreach (var ccUserId in request.CcUserIds.Distinct())
            await EnsureActiveUserAsync(ccUserId, "Người CC", ct);
        var normalizedWbsCode = request.WbsCode.Trim().ToUpper();
        if (await db.DepartmentWorkTasks.AsNoTracking().AnyAsync(item =>
            item.WorkPackageId == package.Id && item.WbsCode.Trim().ToUpper() == normalizedWbsCode && item.Id != taskId, ct))
            throw Error("Mã WBS đã tồn tại trong nhóm công việc.");
        if (request.KpiDefinitionId.HasValue && package.Kind == WorkPackageKind.Internal)
            throw Error("Công việc nội bộ không tính KPI.");
        // A link saved earlier stays while neither side of it changes, even if the indicator was turned off.
        var keepsKpiLink = taskId.HasValue && await db.DepartmentWorkTasks.AsNoTracking().AnyAsync(item =>
            item.Id == taskId && item.KpiDefinitionId == request.KpiDefinitionId &&
            item.AssigneeUserId == request.AssigneeUserId, ct);
        if (request.KpiDefinitionId.HasValue && !keepsKpiLink)
        {
            var definitionPositionId = await db.KpiDefinitions.AsNoTracking()
                .Where(item => item.Id == request.KpiDefinitionId && item.IsActive &&
                    item.MetricCode == "VerifiedWorkTaskCount")
                .Select(item => item.KpiPositionId)
                .SingleOrDefaultAsync(ct);
            var thisMonth = await DisplaySettings.TodayAsync(db, ct);
            var assigneePositionId = (await KpiPeriodRules.MemberAsync(
                db, thisMonth.Year, thisMonth.Month, request.AssigneeUserId, ct))?.Position.Id;
            if (definitionPositionId is null || definitionPositionId != assigneePositionId)
                throw Error("KPI phải đang hoạt động, hỗ trợ đầu việc và phù hợp với vị trí của người phụ trách.");
        }
        var predecessorIds = request.PredecessorTaskIds.Distinct().ToList();
        if (taskId.HasValue && predecessorIds.Contains(taskId.Value))
            throw Error("Đầu việc không thể phụ thuộc chính nó.");
        var validCount = await db.DepartmentWorkTasks.AsNoTracking().CountAsync(item =>
            item.WorkPackageId == package.Id && predecessorIds.Contains(item.Id), ct);
        if (validCount != predecessorIds.Count)
            throw Error("Tất cả công tác trước phải thuộc cùng nhóm công việc.");
        if (predecessorIds.Count > 0)
        {
            var hierarchy = await db.DepartmentWorkTasks.AsNoTracking()
                .Where(item => item.WorkPackageId == package.Id)
                .Select(item => new TaskHierarchyNode(item.Id, item.ParentTaskId, item.Status))
                .ToListAsync(ct);
            var relatedIds = taskId.HasValue
                ? GetHierarchyRelatedTaskIds(taskId, hierarchy).ToHashSet()
                : GetHierarchyAncestorTaskIds(request.ParentTaskId, hierarchy).ToHashSet();
            if (!taskId.HasValue && request.ParentTaskId.HasValue)
                relatedIds.Add(request.ParentTaskId.Value);
            if (predecessorIds.Any(relatedIds.Contains))
                throw Error("Đầu việc không thể phụ thuộc vào công việc cha hoặc công việc con.",
                    "WORK_TASK_HIERARCHY_DEPENDENCY_INVALID");
        }
        if (taskId.HasValue && await CreatesDependencyCycleAsync(taskId.Value, predecessorIds, ct))
            throw Error("Quan hệ công tác trước tạo thành vòng lặp không hợp lệ.");
        // Last, so nobody types an overrun reason for a save that another rule refuses anyway.
        FrameEvaluation? frame = null;
        if (package.OperationalProjectId.HasValue)
            frame = await ProjectScheduleFrame.EvaluateAsync(db, package.OperationalProjectId.Value,
                TaskPrioritySources.WorkTask, taskId,
                new FrameInput(request.ProjectScheduleNodeId,
                    DateOnly.FromDateTime(AsUtcDate(request.PlannedStart)),
                    DateOnly.FromDateTime(AsUtcDate(request.PlannedEnd)),
                    existing?.ProjectScheduleNodeId,
                    existing is null ? null : DateOnly.FromDateTime(existing.PlannedStart),
                    existing is null ? null : DateOnly.FromDateTime(existing.PlannedEnd),
                    Reason: request.ScheduleOverrunReason),
                FrameRefused, ct);
        else if (request.ProjectScheduleNodeId.HasValue)
            throw Error("Chỉ đầu việc thuộc dự án mới được liên kết với mốc WBS của tiến độ tổng thể.");
        return frame;
    }

    private DepartmentWorkPackageOperationException FrameRefused(FrameRefusal refusal, FrameWindow? frame) =>
        Error(refusal switch
        {
            FrameRefusal.NoPublishedSchedule => "Chưa có tiến độ tổng thể đã phát hành để liên kết đầu việc.",
            FrameRefusal.NodeRequired => "Cần liên kết đầu việc với một mốc WBS trong tiến độ tổng thể đã phát hành.",
            FrameRefusal.NodeNotPublished => "Mốc WBS đã bị gỡ khỏi tiến độ tổng thể hiện hành. Chọn lại mốc đang phát hành.",
            _ => $"Ngày bắt đầu của đầu việc không được trước ngày bắt đầu của WBS {frame!.WbsCode} ({frame.ItemStart:yyyy-MM-dd}).",
        });

    private async Task<ProjectScheduleOverrun?> RecordOverrunAsync(
        DepartmentWorkPackage package, FrameEvaluation? frame, int taskId, int callerUserId, CancellationToken ct) =>
        package.OperationalProjectId is { } projectId
            ? await ProjectScheduleFrame.RecordAsync(
                db, frame, projectId, TaskPrioritySources.WorkTask, taskId, callerUserId, ct)
            : null;

    private static int ResolveTaskDepartmentRoleGroupId(
        DepartmentWorkPackage package,
        UpsertDepartmentWorkTaskRequest request)
    {
        if (package.Kind == WorkPackageKind.Project && package.Purpose != WorkPackagePurpose.LegalPermitting)
            return package.DepartmentRoleGroupId;
        if (!request.DepartmentRoleGroupId.HasValue || request.DepartmentRoleGroupId.Value <= 0)
            throw Error("Đầu việc phải chọn phòng ban phụ trách.");
        return request.DepartmentRoleGroupId.Value;
    }

    private static void TouchPackage(DepartmentWorkPackage package, int callerUserId, DateTime now)
    {
        package.UpdatedAt = now;
        package.UpdatedByUserId = callerUserId;
    }

    private async Task RollupParentTasksAsync(int packageId, int parentTaskId, int callerUserId, CancellationToken ct)
    {
        var tasks = await db.DepartmentWorkTasks
            .Where(item => item.WorkPackageId == packageId).ToListAsync(ct);
        var package = await db.DepartmentWorkPackages.SingleAsync(item => item.Id == packageId, ct);
        // A child is settled when it is confirmed, or completed with nobody else to confirm it.
        bool Settled(DepartmentWorkTask item) => item.Status == WorkTaskStatus.Verified ||
            item.Status == WorkTaskStatus.Completed &&
            !RequiresConfirmation(package, item.KpiDefinitionId, item.ApproverUserId, item.AssigneeUserId);
        var byId = tasks.ToDictionary(item => item.Id);
        var now = DateTime.UtcNow;
        var currentId = (int?)parentTaskId;
        while (currentId.HasValue)
        {
            var parent = byId[currentId.Value];
            var children = tasks.Where(item => item.ParentTaskId == currentId.Value).ToList();
            var visibleChildren = children.Where(item => item.Status != WorkTaskStatus.Disabled).ToList();
            // Disabling or permanently deleting every child leaves no visible signal
            // to roll up; the parent keeps its own status and progress.
            if (visibleChildren.Count == 0)
            {
                currentId = parent.ParentTaskId;
                continue;
            }
            var active = visibleChildren.Where(item => item.Status != WorkTaskStatus.Cancelled).ToList();
            parent.ProgressPercent = active.Count == 0
                ? (parent.Status == WorkTaskStatus.Completed ? 100 : 0)
                : (int)Math.Round(active.Average(item => item.ProgressPercent));
            parent.Status = active.Count == 0
                ? (parent.Status == WorkTaskStatus.Completed ? WorkTaskStatus.Completed : WorkTaskStatus.Cancelled)
                : active.All(Settled) ? WorkTaskStatus.Verified :
                active.All(item => item.Status is WorkTaskStatus.Completed or WorkTaskStatus.Verified)
                    ? WorkTaskStatus.Completed :
                active.Any(item => item.Status != WorkTaskStatus.Planned) ? WorkTaskStatus.InProgress :
                WorkTaskStatus.Planned;
            parent.ActualStart = active.Where(item => item.ActualStart.HasValue)
                .Select(item => item.ActualStart).Min();
            parent.CompletedAt = parent.Status is WorkTaskStatus.Completed or WorkTaskStatus.Verified
                ? active.Max(item => item.CompletedAt) : null;
            parent.VerifiedAt = parent.Status == WorkTaskStatus.Verified
                ? active.Max(item => item.VerifiedAt ?? item.CompletedAt) : null;
            parent.VerifiedByUserId = null;
            parent.UpdatedAt = now;
            parent.UpdatedByUserId = callerUserId;
            currentId = parent.ParentTaskId;
        }
    }

    private static List<DepartmentWorkTask> GetTaskDescendants(
        int taskId,
        IReadOnlyCollection<DepartmentWorkTask> tasks)
    {
        var descendants = new List<DepartmentWorkTask>();
        var parentIds = new HashSet<int> { taskId };
        var remaining = tasks.Where(item => item.ParentTaskId.HasValue).ToList();
        while (true)
        {
            var next = remaining.Where(item => parentIds.Contains(item.ParentTaskId!.Value)).ToList();
            if (next.Count == 0) return descendants;
            descendants.AddRange(next);
            parentIds.UnionWith(next.Select(item => item.Id));
            remaining.RemoveAll(item => parentIds.Contains(item.Id));
        }
    }

    private static IReadOnlySet<int> GetHierarchyRelatedTaskIds(
        int? taskId,
        IReadOnlyCollection<TaskHierarchyNode> hierarchy)
    {
        if (!taskId.HasValue) return new HashSet<int>();
        var byId = hierarchy.ToDictionary(item => item.Id);
        if (!byId.ContainsKey(taskId.Value)) return new HashSet<int>();
        var related = GetHierarchyAncestorTaskIds(taskId, hierarchy).ToHashSet();
        related.Add(taskId.Value);
        var parentIds = new HashSet<int> { taskId.Value };
        while (true)
        {
            var children = hierarchy.Where(item => item.ParentTaskId.HasValue &&
                parentIds.Contains(item.ParentTaskId.Value) && !related.Contains(item.Id)).ToList();
            if (children.Count == 0) return related;
            related.UnionWith(children.Select(item => item.Id));
            parentIds.UnionWith(children.Select(item => item.Id));
        }
    }

    private static IReadOnlySet<int> GetHierarchyAncestorTaskIds(
        int? taskId,
        IReadOnlyCollection<TaskHierarchyNode> hierarchy)
    {
        if (!taskId.HasValue) return new HashSet<int>();
        var byId = hierarchy.ToDictionary(item => item.Id);
        if (!byId.TryGetValue(taskId.Value, out var current)) return new HashSet<int>();
        var related = new HashSet<int>();
        while (current.ParentTaskId.HasValue && byId.TryGetValue(current.ParentTaskId.Value, out var parent))
        {
            related.Add(parent.Id);
            current = parent;
        }
        return related;
    }

    private sealed record TaskHierarchyNode(int Id, int? ParentTaskId, WorkTaskStatus Status = WorkTaskStatus.Planned);

    private static IReadOnlySet<int> GetAncestorTaskIdsWithDisabledDescendant(
        IReadOnlyCollection<TaskHierarchyNode> hierarchy)
    {
        var byId = hierarchy.ToDictionary(item => item.Id);
        var related = new HashSet<int>();
        foreach (var disabled in hierarchy.Where(item => item.Status == WorkTaskStatus.Disabled))
        {
            var parentId = disabled.ParentTaskId;
            while (parentId.HasValue && byId.TryGetValue(parentId.Value, out var parent))
            {
                if (!related.Add(parent.Id)) break;
                parentId = parent.ParentTaskId;
            }
        }
        return related;
    }

    private async Task<bool> CreatesDependencyCycleAsync(int taskId, IReadOnlyCollection<int> predecessors, CancellationToken ct)
    {
        var edges = await db.DepartmentWorkTaskDependencies.AsNoTracking()
            .Where(item => item.WorkTaskId != taskId)
            .Select(item => new { item.WorkTaskId, item.PredecessorTaskId }).ToListAsync(ct);
        var map = edges.GroupBy(item => item.WorkTaskId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.PredecessorTaskId).ToList());
        map[taskId] = predecessors.ToList();
        var stack = new HashSet<int>();
        var visited = new HashSet<int>();
        bool Visit(int current)
        {
            if (!stack.Add(current)) return true;
            if (visited.Contains(current)) { stack.Remove(current); return false; }
            if (map.TryGetValue(current, out var next) && next.Any(Visit)) return true;
            stack.Remove(current);
            visited.Add(current);
            return false;
        }
        return Visit(taskId);
    }

    private static void SetTaskLinks(DepartmentWorkTask task, UpsertDepartmentWorkTaskRequest request)
    {
        task.CcUsers = request.CcUserIds.Distinct().Select(userId => new DepartmentWorkTaskCc { UserId = userId }).ToList();
        task.Predecessors = request.PredecessorTaskIds.Distinct()
            .Select(predecessorTaskId => new DepartmentWorkTaskDependency { PredecessorTaskId = predecessorTaskId }).ToList();
    }

    private void SyncTaskLinks(DepartmentWorkTask task, UpsertDepartmentWorkTaskRequest request)
    {
        var requestedCc = request.CcUserIds.Distinct().ToHashSet();
        db.DepartmentWorkTaskCcUsers.RemoveRange(task.CcUsers.Where(item => !requestedCc.Contains(item.UserId)));
        foreach (var userId in requestedCc.Except(task.CcUsers.Select(item => item.UserId)))
            task.CcUsers.Add(new DepartmentWorkTaskCc { WorkTaskId = task.Id, UserId = userId });

        var requestedPredecessors = request.PredecessorTaskIds.Distinct().ToHashSet();
        db.DepartmentWorkTaskDependencies.RemoveRange(task.Predecessors
            .Where(item => !requestedPredecessors.Contains(item.PredecessorTaskId)));
        foreach (var predecessorId in requestedPredecessors.Except(task.Predecessors.Select(item => item.PredecessorTaskId)))
            task.Predecessors.Add(new DepartmentWorkTaskDependency
            {
                WorkTaskId = task.Id,
                PredecessorTaskId = predecessorId,
            });
    }

    private static void ValidateTaskProgressTransition(DepartmentWorkTask task, WorkTaskStatus status, int progress)
    {
        var reopening = status == WorkTaskStatus.InProgress &&
            task.Status is WorkTaskStatus.Completed or WorkTaskStatus.Cancelled;
        if (task.Status == WorkTaskStatus.Verified ||
            task.Status is WorkTaskStatus.Completed or WorkTaskStatus.Cancelled && !reopening)
            throw Error("Đầu việc đã kết thúc và không thể cập nhật tiến độ.");
        if (status == WorkTaskStatus.Planned && progress != 0)
            throw Error("Đầu việc chưa bắt đầu phải có tiến độ 0%.");
        if (status == WorkTaskStatus.InProgress && (progress < 1 || progress > 99))
            throw Error("Đầu việc đang thực hiện phải có tiến độ từ 1% đến 99%.");
        if (status == WorkTaskStatus.Completed && progress != 100)
            throw Error("Đầu việc hoàn thành phải có tiến độ 100%.");
        if (!reopening && progress < task.ProgressPercent)
            throw Error("Tiến độ đầu việc không được giảm.");
    }

    private async Task EnsureTenderIsMutableAsync(DepartmentWorkPackage package, CancellationToken ct)
    {
        if (!package.SourceTenderId.HasValue) return;
        var tender = await db.Tenders.AsNoTracking().Where(item => item.Id == package.SourceTenderId)
            .Select(item => new { item.ArchivedAt, item.Status }).SingleOrDefaultAsync(ct);
        // An archived tender answers as archived, whatever result it had (002-crm-sales FR-047).
        RecordArchiving.EnsureActive(tender?.ArchivedAt);
        if (tender?.Status is TenderStatus.Won or TenderStatus.Lost or TenderStatus.Cancelled)
            throw Error("Gói thầu đã có kết quả cuối hoặc đã hủy; không thể sửa kế hoạch và đầu việc.");
    }

    private const string NotCompletableCode = "WORK_PACKAGE_NOT_COMPLETABLE";

    private async Task<HashSet<int>> RemovedPermitTasksAsync(IEnumerable<DepartmentWorkTask> tasks, CancellationToken ct)
    {
        var ids = tasks.Where(t => t.Status == WorkTaskStatus.Cancelled &&
            t.WorkPackage.Purpose == WorkPackagePurpose.LegalPermitting).Select(t => t.Id).ToList();
        if (ids.Count == 0) return [];
        var linked = await db.PermitChecklistItems.Where(p => p.WorkTaskId.HasValue && ids.Contains(p.WorkTaskId.Value))
            .Select(p => p.WorkTaskId!.Value).ToListAsync(ct);
        return ids.Except(linked).ToHashSet();
    }

    private static void ValidatePackageTransition(DepartmentWorkPackage package, WorkPackageStatus status, IReadOnlySet<int> removed)
    {
        if (status == package.Status) return;
        if (package.Status == WorkPackageStatus.Cancelled)
            throw Error("Nhóm công việc đã hủy và không thể chuyển trạng thái.");
        var transitionAllowed = package.Status switch
        {
            WorkPackageStatus.Planned => status is WorkPackageStatus.Active or WorkPackageStatus.Cancelled,
            WorkPackageStatus.Active => status is WorkPackageStatus.Completed or WorkPackageStatus.Cancelled,
            WorkPackageStatus.Completed => status == WorkPackageStatus.Active,
            _ => false,
        };
        if (!transitionAllowed)
            throw Error($"Không thể chuyển nhóm công việc từ {package.Status} sang {status}.");
        // A personal package has no one else to hand its open tasks to (009-reports-kpi FR-032).
        if (status is WorkPackageStatus.Completed or WorkPackageStatus.Cancelled &&
            PersonalTaskService.IsPersonal(package.Code))
        {
            var open = package.Tasks.Count(task => task.Status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress);
            if (open > 0)
                throw Error($"Nhóm việc cá nhân còn {open} việc chưa xong. Hãy làm xong hoặc hủy các việc đó trước.",
                    NotCompletableCode);
        }
        if (status == WorkPackageStatus.Completed)
        {
            var activeTasks = package.Tasks.Where(task => task.Status != WorkTaskStatus.Disabled && !removed.Contains(task.Id)).ToList();
            if (package.Tasks.Count == removed.Count)
                throw Error("Nhóm công việc phải có ít nhất một đầu việc trước khi hoàn thành.",
                    NotCompletableCode);
            if (IsTenderPlanningPackage(package) &&
                activeTasks.Any(task => task.Status != WorkTaskStatus.Verified))
                throw Error("Mọi đầu việc trong Kế hoạch đấu thầu phải được người duyệt độc lập xác nhận trước khi đóng nhóm.",
                    NotCompletableCode);
            if (package.Purpose == WorkPackagePurpose.LegalPermitting &&
                activeTasks.Any(task => task.Status != WorkTaskStatus.Verified))
                throw Error("Mọi giấy phép phải được người duyệt độc lập xác nhận trước khi đóng gói Pháp lý.",
                    NotCompletableCode);
            if (activeTasks.Any(task => task.Status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress ||
                RequiresConfirmation(package, task.KpiDefinitionId, task.ApproverUserId, task.AssigneeUserId) &&
                task.Status != WorkTaskStatus.Verified))
                throw Error("Mọi đầu việc phải hoàn tất; đầu việc thuộc luồng có duyệt phải được xác nhận trước khi đóng nhóm.",
                    NotCompletableCode);
        }
        if (status == WorkPackageStatus.Cancelled && package.Tasks.Any(task => task.Status == WorkTaskStatus.Verified))
            throw Error("Không thể hủy nhóm công việc đã có đầu việc được xác nhận.");
    }

    private async Task<bool> CanViewAsync(DepartmentWorkPackage item, int callerUserId, bool canViewAll, CancellationToken ct)
    {
        if (IsTax(item))
            return await SeesAllTaxAsync(callerUserId, ct) ||
                (await OwnTaxTasksAsync(item.Tasks, callerUserId, ct)).Count > 0;
        if (canViewAll || await IsAdministratorAsync(callerUserId, ct)) return true;
        var callerGroupId = await UserRoleGroupIdAsync(callerUserId, ct);
        if (item.CreatedByUserId == callerUserId || item.LeadUserId == callerUserId ||
            item.Tasks.Any(task => item.OperationalProjectId == null && task.DepartmentRoleGroupId == callerGroupId ||
                task.AssigneeUserId == callerUserId || task.ApproverUserId == callerUserId ||
                task.CcUsers.Any(cc => cc.UserId == callerUserId))) return true;
        if (item.DepartmentRoleGroupId == callerGroupId &&
            await permissions.HasAsync(callerUserId, ManagePermission, ct)) return true;
        if (item.Purpose == WorkPackagePurpose.ProcurementInputPricing &&
            item.DepartmentRoleGroupId == await UserRoleGroupIdAsync(callerUserId, ct)) return true;
        if (await db.ProcurementInputPriceOffers.AnyAsync(offer =>
                offer.WorkPackageId == item.Id && offer.ApprovalApproverUserId == callerUserId, ct) ||
            await db.ProjectBoqRevisions.AnyAsync(boq =>
                boq.SourceWorkPackageId == item.Id && boq.ApprovalApproverUserId == callerUserId, ct) ||
            await db.DepartmentFinanceReviews.AnyAsync(review =>
                review.WorkPackageId == item.Id && review.ApprovalApproverUserId == callerUserId, ct)) return true;
        // A delegate reads the package while one of its records waits for the person they decide for.
        if (await projectAccess.ReachesDelegatedRecordAsync(callerUserId, entry => entry.WorkPackageId == item.Id, ct)) return true;
        return item.OperationalProjectId.HasValue &&
            await projectAccess.CanViewOperationalProjectAsync(callerUserId, item.OperationalProjectId.Value, ct);
    }

    private async Task<bool> CanOperateTaskAsync(
        DepartmentWorkTask task, int callerUserId, bool admin, CancellationToken ct)
    {
        var isProjectManager = task.WorkPackage.OperationalProjectId.HasValue &&
            await db.OperationalProjects.AsNoTracking().AnyAsync(project =>
                project.Id == task.WorkPackage.OperationalProjectId &&
                project.ProjectManagerUserId == callerUserId, ct);
        return CanOperate(task, callerUserId, admin, isProjectManager, task.WorkPackage.LeadUserId,
            await UserRoleGroupIdAsync(callerUserId, ct), await permissions.HasAsync(callerUserId, ManagePermission, ct),
            await permissions.HasAsync(callerUserId, TaxManagePermission, ct));
    }

    /// <summary>
    /// Who works on a task (001-projects FR-097): sharing its department is not enough. A permit task stops at
    /// the assignee and the project manager (004-permits FR-007).
    /// </summary>
    private static bool CanOperate(DepartmentWorkTask task, int callerUserId, bool admin, bool isProjectManager,
        int packageLeadUserId, int? callerGroupId, bool managesDepartment, bool managesTax) =>
        task.WorkPackage.Purpose == WorkPackagePurpose.Tax
            ? managesTax || task.AssigneeUserId == callerUserId
            : admin || task.AssigneeUserId == callerUserId || isProjectManager ||
                task.WorkPackage.Purpose != WorkPackagePurpose.LegalPermitting &&
                (packageLeadUserId == callerUserId ||
                    managesDepartment && task.WorkPackage.DepartmentRoleGroupId == callerGroupId);

    /// <summary>The caller's rights a task's actions depend on, besides their tie to the task.</summary>
    private sealed record CallerRights(bool ManagesDepartment, bool Archive, bool Restore, bool Purge, bool ManagesTax);

    private async Task<CallerRights> CallerRightsAsync(int userId, CancellationToken ct) => new(
        await permissions.HasAsync(userId, ManagePermission, ct),
        await permissions.HasAsync(userId, ArchivePermission, ct),
        await permissions.HasAsync(userId, RestorePermission, ct),
        await permissions.HasAsync(userId, PurgePermission, ct),
        await permissions.HasAsync(userId, TaxManagePermission, ct));

    private async Task<bool> CanManagePackageAsync(DepartmentWorkPackage item, int callerUserId, bool admin, CancellationToken ct)
    {
        // Nobody edits, closes or deletes the tax package by hand.
        if (IsTax(item)) return false;
        if (admin) return true;
        // RBAC route: who holds the manage permission in the department that owns the package.
        if (item.DepartmentRoleGroupId == await UserRoleGroupIdAsync(callerUserId, ct) &&
            await permissions.HasAsync(callerUserId, ManagePermission, ct)) return true;
        if (item.Purpose == WorkPackagePurpose.FinanceCommercialReview && item.SourceQuoteId is int quoteId &&
            item.OperationalProjectId is int projectId && await CanManageQuoteReviewAsync(quoteId, projectId, callerUserId, ct))
            return true;
        if (item.Kind == WorkPackageKind.Internal) return item.CreatedByUserId == callerUserId && item.LeadUserId == callerUserId;
        if (item.Purpose == WorkPackagePurpose.LegalPermitting && item.LeadUserId == callerUserId) return true;
        if (item.OperationalProjectId.HasValue && await db.OperationalProjects.AsNoTracking().AnyAsync(project =>
            project.Id == item.OperationalProjectId && project.ProjectManagerUserId == callerUserId, ct)) return true;
        if (item.SourceTenderId.HasValue && await db.Tenders.AsNoTracking().AnyAsync(tender =>
            tender.Id == item.SourceTenderId &&
            (tender.PreparerUserId == callerUserId || tender.CreatedByUserId == callerUserId), ct)) return true;
        return item.SourceOpportunityId.HasValue && await db.Opportunities.AsNoTracking().AnyAsync(opportunity =>
            opportunity.Id == item.SourceOpportunityId && opportunity.OwnerUserId == callerUserId, ct);
    }

    private async Task<bool> CanManageQuoteReviewAsync(int quoteId, int projectId, int callerUserId, CancellationToken ct)
    {
        var quote = await db.Quotes.AsNoTracking().Where(item => item.Id == quoteId &&
                item.OperationalProjectId == projectId && item.ArchivedAt == null)
            .Select(item => new { item.OpportunityId, item.OwnerUserId, item.ApprovalApproverUserId }).SingleOrDefaultAsync(ct);
        if (quote is null || !await permissions.HasAsync(callerUserId, "crm.quotes.view", ct) ||
            !await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct))
            return false;
        if (quote.OpportunityId is null && quote.OwnerUserId == callerUserId) return true;
        return await permissions.HasAsync(callerUserId, ManagePermission, ct) &&
            (await permissions.HasAsync(callerUserId, "crm.quotes.view.all", ct) ||
             await QuoteApprovalChain.CanReadAsync(db, quoteId, quote.OwnerUserId, quote.ApprovalApproverUserId, callerUserId, ct));
    }

    private async Task EnsureCanAssignAsync(DepartmentWorkPackage package, int callerUserId, CancellationToken ct)
    {
        if (IsTax(package))
        {
            if (!await permissions.HasAsync(callerUserId, TaxManagePermission, ct)) throw ScopeError();
            return;
        }
        if (await IsAdministratorAsync(callerUserId, ct)) return;
        if (package.LeadUserId != callerUserId)
            throw ScopeError();
    }

    private async Task ValidateDepartmentUserAsync(int userId, int roleGroupId, string field, CancellationToken ct)
    {
        var group = await UserRoleGroupIdAsync(userId, ct);
        if (group != roleGroupId) throw Error($"{field} phải là người dùng đang hoạt động thuộc đúng phòng ban nhận việc.");
    }

    private async Task ValidateActiveProjectMemberAsync(
        int projectId, int userId, string field, string fieldKey, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!await db.OperationalProjectMembers.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId && item.DesignProjectId == null && item.UserId == userId && item.User.IsActive &&
                item.StartedAt <= now && (!item.EndedAt.HasValue || item.EndedAt > now), ct))
            throw new DepartmentWorkPackageOperationException(
                $"{field} phải là thành viên đang hoạt động trong đội ngũ chung của đúng Dự án. Chọn người trong đội ngũ chung của Dự án.",
                "LEGAL_MEMBER_INVALID", fieldKey);
    }

    private async Task ValidateDepartmentLeadAsync(int userId, int roleGroupId, CancellationToken ct)
    {
        var canLead = await db.Users.AsNoTracking().AnyAsync(item =>
            item.Id == userId && item.IsActive && item.RoleEntity != null && item.RoleEntity.IsActive &&
            item.DepartmentRoleGroupId == roleGroupId && item.RoleEntity.RolePermissions.Any(rolePermission =>
                (rolePermission.RoleGroupId == null || rolePermission.RoleGroupId == item.DepartmentRoleGroupId) &&
                rolePermission.Permission.IsActive &&
                rolePermission.Permission.Module == "work.packages" &&
                rolePermission.Permission.Action == "assign"), ct);
        if (!canLead)
            throw Error("Người phân công phải là người dùng đang hoạt động thuộc phòng ban nhận việc và có quyền phân công.");
    }

    private async Task EnsureActiveUserAsync(int userId, string field, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(item => item.Id == userId && item.IsActive, ct))
            throw Error($"{field} không tồn tại hoặc đã ngừng hoạt động.");
    }

    private async Task<int?> UserRoleGroupIdAsync(int userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(item => item.Id == userId && item.IsActive)
            .Select(item => new { item.Role, GroupId = item.DepartmentRoleGroupId })
            .SingleOrDefaultAsync(ct);
        if (user is null) return null;
        if (user.GroupId.HasValue) return user.GroupId;
        var code = user.Role.ToString();
        return await db.Roles.AsNoTracking().Where(item => item.Code == code && item.IsActive)
            .Select(item => item.RoleGroupId).SingleOrDefaultAsync(ct);
    }

    private Task<bool> IsAdministratorAsync(int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, ManageAllPermission, ct);

    public async Task RecordCreationAsync(int packageId, bool newPackage, int taskId, int callerUserId, CancellationToken ct)
    {
        var admin = await IsAdministratorAsync(callerUserId, ct);
        if (newPackage)
            await AddHistoryAsync(packageId, "Package", packageId, "Created",
                await LoadAndMapAsync(packageId, callerUserId, admin, ct), callerUserId, ct);
        await AddHistoryAsync(packageId, "Task", taskId, "Created",
            await LoadTaskAsync(taskId, callerUserId, admin, ct), callerUserId, ct);
    }

    public async Task RecordTaskUpdateAsync(int packageId, int taskId, int callerUserId, CancellationToken ct) =>
        await AddHistoryAsync(packageId, "Task", taskId, "Updated",
            await LoadTaskAsync(taskId, callerUserId, await IsAdministratorAsync(callerUserId, ct), ct), callerUserId, ct);

    public Task<int?> RoleGroupIdAsync(int userId, CancellationToken ct) => UserRoleGroupIdAsync(userId, ct);

    private async Task<DepartmentWorkPackageResponse> LoadAndMapAsync(int id, int callerUserId, bool admin, CancellationToken ct)
    {
        var callerGroupId = await UserRoleGroupIdAsync(callerUserId, ct);
        var rights = await CallerRightsAsync(callerUserId, ct);
        var package = await BaseQuery().SingleAsync(item => item.Id == id, ct);
        await TrimTaxTasksAsync([package], callerUserId, ct);
        var response = MapPackage(package, callerUserId, admin, callerGroupId, rights, await DisplayClockAsync(ct),
            await RemovedPermitTasksAsync(package.Tasks, ct));
        await AttachFramesAsync([package], [response], ct);
        return response;
    }

    private async Task<DepartmentWorkTaskResponse> LoadTaskAsync(int taskId, int callerUserId, bool admin, CancellationToken ct)
    {
        var task = await db.DepartmentWorkTasks.AsNoTracking()
            .Include(item => item.WorkPackage).ThenInclude(item => item.SourceTender)
            .Include(item => item.AssigneeUser).Include(item => item.ApproverUser)
            .Include(item => item.DepartmentRoleGroup).Include(item => item.KpiDefinition)
            .Include(item => item.CcUsers).ThenInclude(cc => cc.User).Include(item => item.Predecessors)
            .SingleAsync(item => item.Id == taskId, ct);
        var hasSubtasks = await db.DepartmentWorkTasks.AsNoTracking().AnyAsync(item => item.ParentTaskId == taskId, ct);
        var predecessorIds = task.Predecessors.Select(link => link.PredecessorTaskId).ToList();
        var taskStatuses = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(item => predecessorIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Status, ct);
        var hierarchy = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(item => item.WorkPackageId == task.WorkPackageId)
            .Select(item => new TaskHierarchyNode(item.Id, item.ParentTaskId, item.Status))
            .ToListAsync(ct);
        var ancestorsWithDisabledSubtree = GetAncestorTaskIdsWithDisabledDescendant(hierarchy);
        var callerGroupId = await UserRoleGroupIdAsync(callerUserId, ct);
        var isProjectManager = task.WorkPackage.OperationalProjectId.HasValue &&
            await db.OperationalProjects.AsNoTracking().AnyAsync(project =>
                project.Id == task.WorkPackage.OperationalProjectId && project.ProjectManagerUserId == callerUserId, ct);
        var response = MapTask(task, callerUserId, admin, callerGroupId, isProjectManager,
            task.WorkPackage.LeadUserId, hasSubtasks, await DisplayClockAsync(ct), taskStatuses,
            GetHierarchyRelatedTaskIds(task.Id, hierarchy), ancestorsWithDisabledSubtree.Contains(task.Id),
            (await RemovedPermitTasksAsync([task], ct)).Contains(task.Id), await CallerRightsAsync(callerUserId, ct));
        var states = await ProjectScheduleFrame.StatesAsync(db, TaskPrioritySources.WorkTask,
            FrameRows(task.WorkPackage, [task]), ct);
        response.ScheduleFrame = states.GetValueOrDefault(task.Id);
        await AttachMeetingSourcesAsync([response], ct);
        return response;
    }

    /// <summary>
    /// The way back from a task to the meeting minutes it came from. Only the open package asks for the confirmer
    /// picker: lists have no use for it, and history snapshots must not keep people and their emails.
    /// </summary>
    private async Task AttachMeetingSourcesAsync(
        IReadOnlyCollection<DepartmentWorkTaskResponse> tasks, CancellationToken ct, bool withConfirmers = false)
    {
        var ids = tasks.Select(task => task.Id).ToList();
        var sources = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => ids.Contains(task.Id) && task.SourceMeetingConclusionId != null)
            .Select(task => new
            {
                task.Id,
                task.SourceMeetingConclusion!.MinuteId,
                task.SourceMeetingConclusion.Minute.OperationalProjectId,
                task.SourceMeetingConclusion.Minute.Title,
                task.SourceMeetingConclusion.Minute.MeetingDate,
            }).ToDictionaryAsync(row => row.Id, ct);
        var confirmers = new Dictionary<int, List<MeetingPersonOption>>();
        foreach (var projectId in withConfirmers ? sources.Values.Select(row => row.OperationalProjectId).Distinct() : [])
            confirmers[projectId] = await ProjectMeetingService.ConfirmersAsync(db, permissions, projectId, ct);
        foreach (var task in tasks)
            task.MeetingSource = sources.TryGetValue(task.Id, out var row)
                ? new MeetingSourceResponse(
                    row.MinuteId, row.OperationalProjectId, row.Title, row.MeetingDate,
                    confirmers.GetValueOrDefault(row.OperationalProjectId) ?? [])
                : null;
    }

    private static List<FrameRow> FrameRows(DepartmentWorkPackage package, IEnumerable<DepartmentWorkTask> tasks) =>
        package.OperationalProjectId is { } projectId
            ? tasks.Where(task => task.ProjectScheduleNodeId.HasValue)
                .Select(task => new FrameRow(task.Id, projectId, task.ProjectScheduleNodeId!.Value,
                    DateOnly.FromDateTime(task.PlannedStart), DateOnly.FromDateTime(task.PlannedEnd),
                    ProjectScheduleLinkedWork.IsOpen(task.Status, package.Status)))
                .ToList()
            : [];

    private async Task AttachFramesAsync(
        IReadOnlyList<DepartmentWorkPackage> packages, IReadOnlyList<DepartmentWorkPackageResponse> responses,
        CancellationToken ct, bool withConfirmers = false)
    {
        var states = await ProjectScheduleFrame.StatesAsync(db, TaskPrioritySources.WorkTask,
            packages.SelectMany(package => FrameRows(package, package.Tasks)).ToList(), ct);
        foreach (var task in responses.SelectMany(response => response.Tasks))
            task.ScheduleFrame = states.GetValueOrDefault(task.Id);
        await AttachMeetingSourcesAsync(responses.SelectMany(response => response.Tasks).ToList(), ct, withConfirmers);
    }

    /// <summary>
    /// The configured display time zone plus today's calendar date in it. Overdue
    /// work is evaluated in the same zone the UI renders dates in.
    /// </summary>
    private async Task<DisplayClock> DisplayClockAsync(CancellationToken ct)
    {
        var timeZoneId = await db.SiteSettings.AsNoTracking()
            .Select(settings => settings.DisplayTimeZoneId).FirstOrDefaultAsync(ct);
        var zone = DisplaySettings.ResolveTimeZone(timeZoneId);
        return new DisplayClock(zone, DateOnly.FromDateTime(DisplaySettings.TodayIn(zone)));
    }

    /// <summary>Planned dates are calendar dates stored at UTC midnight.</summary>
    private static DateTime AsUtcDate(DateTime value) =>
        DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);

    private static DateTime? AsUtcDate(DateTime? value) => value.HasValue ? AsUtcDate(value.Value) : null;

    private static (bool IsOverdue, int? OverdueDays) OverdueState(
        DateTime? plannedEnd, DisplayClock clock, bool isTerminal)
    {
        if (isTerminal || plannedEnd is null) return (false, null);
        var days = clock.Today.DayNumber - DateOnly.FromDateTime(AsUtcDate(plannedEnd.Value)).DayNumber;
        return days > 0 ? (true, days) : (false, null);
    }

    private sealed record DisplayClock(TimeZoneInfo Zone, DateOnly Today);

    private static DepartmentWorkPackageResponse MapPackage(
        DepartmentWorkPackage item, int callerUserId, bool admin, int? callerGroupId, CallerRights rights,
        DisplayClock clock, IReadOnlySet<int> removed)
    {
        var activeTasks = item.Tasks.Where(task => task.Status is not (WorkTaskStatus.Cancelled or WorkTaskStatus.Disabled)).ToList();
        var parentIds = item.Tasks.Where(task => task.ParentTaskId.HasValue)
            .Select(task => task.ParentTaskId!.Value).ToHashSet();
        var leafTasks = activeTasks.Where(task => !parentIds.Contains(task.Id)).ToList();
        var taskStatuses = item.Tasks.ToDictionary(task => task.Id, task => task.Status);
        var hierarchy = item.Tasks
            .Select(task => new TaskHierarchyNode(task.Id, task.ParentTaskId, task.Status)).ToList();
        var ancestorsWithDisabledSubtree = GetAncestorTaskIdsWithDisabledDescendant(hierarchy);
        var overdue = OverdueState(item.PlannedEnd, clock,
            item.Status is WorkPackageStatus.Completed or WorkPackageStatus.Cancelled);
        return new DepartmentWorkPackageResponse
        {
            Id = item.Id,
            Code = item.Code,
            Kind = item.Kind.ToString(),
            Purpose = item.Purpose.ToString(),
            Name = item.Name,
            Description = item.Description,
            OperationalProjectId = item.OperationalProjectId,
            OperationalProjectCode = item.OperationalProject?.Code,
            OperationalProjectName = item.OperationalProject?.Name,
            ContractId = item.ContractId,
            ContractNumber = item.Contract?.ContractNumber,
            SourceOpportunityId = item.SourceOpportunityId,
            SourceOpportunityName = item.SourceOpportunity?.Name,
            SourceQuoteId = item.SourceQuoteId,
            SourceQuoteCode = item.SourceQuote?.Code,
            SourceQuoteVersion = item.SourceQuote?.Version,
            SourceQuoteArchived = item.SourceQuote?.ArchivedAt != null,
            SourceTenderId = item.SourceTenderId,
            SourceTenderCode = item.SourceTender?.Code,
            SourceTenderArchived = item.SourceTender?.ArchivedAt != null,
            DepartmentRoleGroupId = item.DepartmentRoleGroupId,
            DepartmentCode = item.DepartmentRoleGroup.Code,
            DepartmentLabelKey = item.DepartmentRoleGroup.LabelKey,
            ParticipantDepartments = item.ParticipantGroups
                .OrderBy(participant => participant.RoleGroup.SortOrder)
                .Select(participant => new DepartmentOptionResponse
                {
                    Id = participant.RoleGroupId,
                    Code = participant.RoleGroup.Code,
                    LabelKey = participant.RoleGroup.LabelKey,
                    CanReceiveProjectPackage = participant.RoleGroup.IsActive,
                }).ToList(),
            LeadUserId = item.LeadUserId,
            LeadUserName = item.LeadUser.FullName ?? item.LeadUser.Email,
            Status = item.Status.ToString(),
            PlannedStart = item.PlannedStart,
            PlannedEnd = item.PlannedEnd,
            CompletedAt = item.CompletedAt,
            ProgressPercent = leafTasks.Count == 0 ? 0 : (int)Math.Round(leafTasks.Average(task => task.ProgressPercent)),
            IsOverdue = overdue.IsOverdue,
            OverdueDays = overdue.OverdueDays,
            CompletionBlockers = PackageCompletionBlockers(item, removed),
            CanManagePackage = !IsTax(item) && IsTenderMutable(item) && (admin ||
                rights.ManagesDepartment && item.DepartmentRoleGroupId == callerGroupId ||
                (item.Kind == WorkPackageKind.Internal && item.CreatedByUserId == callerUserId &&
                    item.LeadUserId == callerUserId) ||
                item.Purpose == WorkPackagePurpose.FinanceCommercialReview &&
                    item.SourceQuote is { OpportunityId: null } quote && quote.OwnerUserId == callerUserId ||
                item.OperationalProject?.ProjectManagerUserId == callerUserId ||
                item.SourceOpportunity?.OwnerUserId == callerUserId ||
                item.SourceTender != null &&
                    (item.SourceTender.PreparerUserId == callerUserId || item.SourceTender.CreatedByUserId == callerUserId)),
            CanAssignTasks = IsTax(item)
                ? rights.ManagesTax
                : IsTenderMutable(item) && (admin || item.LeadUserId == callerUserId),
            RowVersion = CrmConcurrency.Encode(item.RowVersion),
            Tasks = item.Tasks.OrderBy(task => task.WbsCode).ThenBy(task => task.Id)
                .Select(task => MapTask(task, callerUserId, admin, callerGroupId,
                    item.OperationalProject?.ProjectManagerUserId == callerUserId,
                    item.LeadUserId, parentIds.Contains(task.Id), clock,
                    taskStatuses, GetHierarchyRelatedTaskIds(task.Id, hierarchy),
                    ancestorsWithDisabledSubtree.Contains(task.Id), removed.Contains(task.Id), rights)).ToList(),
            InputPriceOffers = item.InputPriceOffers.OrderByDescending(offer => offer.UpdatedAt)
                .Select(MapInputPriceOffer).ToList(),
            FinanceReview = item.FinanceReview is null ? null : MapFinanceReview(item.FinanceReview),
        };
    }

    private static DepartmentWorkTaskResponse MapTask(
        DepartmentWorkTask task,
        int callerUserId,
        bool admin,
        int? callerGroupId,
        bool isProjectManager,
        int packageLeadUserId,
        bool hasSubtasks,
        DisplayClock clock,
        IReadOnlyDictionary<int, WorkTaskStatus> taskStatuses,
        IReadOnlySet<int> hierarchyRelatedTaskIds,
        bool hasDisabledDescendant,
        bool removedPermit,
        CallerRights rights)
    {
        var verifier = task.ApproverUserId ?? packageLeadUserId;
        var canOperate = CanOperate(task, callerUserId, admin, isProjectManager, packageLeadUserId, callerGroupId,
            rights.ManagesDepartment, rights.ManagesTax);
        var isTax = IsTax(task.WorkPackage);
        // Only the tax manager archives, restores or purges a tax task; its assignee just works on it.
        var canRemove = isTax ? rights.ManagesTax : canOperate;
        var overdue = OverdueState(task.PlannedEnd, clock,
            task.Status is WorkTaskStatus.Completed or WorkTaskStatus.Verified or WorkTaskStatus.Cancelled);
        return new DepartmentWorkTaskResponse
        {
            Id = task.Id,
            WorkPackageId = task.WorkPackageId,
            ParentTaskId = task.ParentTaskId,
            HasSubtasks = hasSubtasks,
            WbsCode = task.WbsCode,
            Title = task.Title,
            Description = task.Description,
            DepartmentRoleGroupId = task.DepartmentRoleGroupId,
            DepartmentCode = task.DepartmentRoleGroup.Code,
            DepartmentLabelKey = task.DepartmentRoleGroup.LabelKey,
            AssigneeUserId = task.AssigneeUserId,
            AssigneeName = task.AssigneeUser.FullName ?? task.AssigneeUser.Email,
            ApproverUserId = task.ApproverUserId,
            ApproverName = task.ApproverUser == null ? null : task.ApproverUser.FullName ?? task.ApproverUser.Email,
            KpiDefinitionId = task.KpiDefinitionId,
            ProjectScheduleNodeId = task.ProjectScheduleNodeId,
            KpiDefinitionCode = task.KpiDefinition?.Code,
            KpiDefinitionNameKey = task.KpiDefinition?.NameKey,
            Status = task.Status.ToString(),
            ProgressPercent = task.ProgressPercent,
            Priority = task.Priority.ToString(),
            CanSetPriority = task.Status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress &&
                task.WorkPackage.Status is not (WorkPackageStatus.Completed or WorkPackageStatus.Cancelled) &&
                IsTenderMutable(task.WorkPackage) &&
                (task.AssigneeUserId == callerUserId ||
                    (isTax ? rights.ManagesTax : admin || packageLeadUserId == callerUserId)),
            PlannedStart = task.PlannedStart,
            PlannedEnd = task.PlannedEnd,
            ActualStart = task.ActualStart,
            CompletedAt = task.CompletedAt,
            VerifiedAt = task.VerifiedAt,
            VerifiedByUserId = task.VerifiedByUserId,
            CcUserIds = task.CcUsers.Select(item => item.UserId).ToList(),
            CcUserNames = task.CcUsers.Where(item => item.User is not null)
                .Select(item => item.User.FullName ?? item.User.Email).ToList(),
            PredecessorTaskIds = task.Predecessors.Select(item => item.PredecessorTaskId).ToList(),
            BlockingPredecessorTaskIds = task.Status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress
                ? task.Predecessors
                    .Where(link => !hierarchyRelatedTaskIds.Contains(link.PredecessorTaskId) &&
                        (!taskStatuses.TryGetValue(link.PredecessorTaskId, out var status) ||
                        status is not (WorkTaskStatus.Completed or WorkTaskStatus.Verified or WorkTaskStatus.Disabled))
                    )
                    .Select(link => link.PredecessorTaskId).ToList()
                : [],
            DisabledAt = task.DisabledAt,
            RestoreUntil = task.RestoreUntil,
            IsDisabledRoot = task.Status == WorkTaskStatus.Disabled && task.DisabledRootTaskId == task.Id,
            CanUpdateProgress = !removedPermit && task.Status != WorkTaskStatus.Disabled && !hasSubtasks && IsTenderMutable(task.WorkPackage) &&
                task.Status != WorkTaskStatus.Verified &&
                canOperate,
            CanCancel = task.Status != WorkTaskStatus.Disabled && IsTenderMutable(task.WorkPackage) &&
                task.Status is not (WorkTaskStatus.Cancelled or WorkTaskStatus.Verified) &&
                canOperate,
            CanDisable = rights.Archive && task.Status != WorkTaskStatus.Disabled && !hasDisabledDescendant &&
                IsTenderMutable(task.WorkPackage) &&
                task.WorkPackage.Status is not (WorkPackageStatus.Completed or WorkPackageStatus.Cancelled) &&
                canRemove,
            CanRestore = rights.Restore && task.Status == WorkTaskStatus.Disabled && task.DisabledRootTaskId == task.Id &&
                task.RestoreUntil > DateTime.UtcNow &&
                IsTenderMutable(task.WorkPackage) && task.WorkPackage.Status is not (WorkPackageStatus.Completed or WorkPackageStatus.Cancelled) &&
                canRemove,
            CanPermanentlyDelete = rights.Purge && task.Status == WorkTaskStatus.Disabled && task.DisabledRootTaskId == task.Id &&
                IsTenderMutable(task.WorkPackage) &&
                canRemove,
            CanDeleteAttachments = task.Status == WorkTaskStatus.Disabled && canOperate,
            CanComplete = !removedPermit && task.Status != WorkTaskStatus.Disabled && IsTenderMutable(task.WorkPackage) && canOperate,
            CanVerify = !hasSubtasks && IsTenderMutable(task.WorkPackage) &&
                RequiresConfirmation(task.WorkPackage, task.KpiDefinitionId, task.ApproverUserId, task.AssigneeUserId) &&
                task.Status == WorkTaskStatus.Completed &&
                task.AssigneeUserId != callerUserId && (admin || verifier == callerUserId),
            IsOverdue = overdue.IsOverdue,
            OverdueDays = overdue.OverdueDays,
            RowVersion = CrmConcurrency.Encode(task.RowVersion),
        };
    }

    private static bool IsTenderMutable(DepartmentWorkPackage package) =>
        package.SourceTender?.Status is not (TenderStatus.Won or TenderStatus.Lost or TenderStatus.Cancelled);

    private static bool IsTenderPlanningPackage(DepartmentWorkPackage package) =>
        IsTenderPlanning(package.Purpose, package.SourceTenderId);

    private static bool IsTenderPlanning(WorkPackagePurpose purpose, int? sourceTenderId) =>
        sourceTenderId.HasValue && purpose is WorkPackagePurpose.TenderPlanning or WorkPackagePurpose.General;

    /// <summary>
    /// Machine-readable reasons the package cannot be closed yet, mirroring
    /// <see cref="ValidatePackageTransition"/>. The UI disables the close action
    /// and explains each reason instead of letting the request fail.
    /// </summary>
    private static List<string> PackageCompletionBlockers(DepartmentWorkPackage package, IReadOnlySet<int> removed)
    {
        var blockers = new List<string>();
        var activeTasks = package.Tasks.Where(task => task.Status != WorkTaskStatus.Disabled && !removed.Contains(task.Id)).ToList();
        if (activeTasks.Count == 0)
        {
            blockers.Add("NO_TASKS");
            return blockers;
        }
        if (IsTenderPlanningPackage(package) && activeTasks.Any(task => task.Status != WorkTaskStatus.Verified))
            blockers.Add("TENDER_TASKS_NOT_VERIFIED");
        if (package.Purpose == WorkPackagePurpose.LegalPermitting &&
            activeTasks.Any(task => task.Status != WorkTaskStatus.Verified))
            blockers.Add("LEGAL_PERMITS_NOT_VERIFIED");
        if (blockers.Count == 0 && activeTasks.Any(task =>
                task.Status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress ||
                RequiresConfirmation(package, task.KpiDefinitionId, task.ApproverUserId, task.AssigneeUserId) &&
                task.Status != WorkTaskStatus.Verified))
            blockers.Add("TASKS_NOT_COMPLETED");
        return blockers;
    }

    /// <summary>
    /// Tasks whose confirmer must be someone other than the assignee: project work, tasks with a KPI,
    /// tender planning and legal permits. A task in these flows cannot be created for its own confirmer.
    /// </summary>
    public static bool RequiresIndependentVerification(DepartmentWorkPackage package, int? kpiDefinitionId) =>
        RequiresIndependentVerification(package.Kind, package.Purpose, package.SourceTenderId, kpiDefinitionId);

    public static bool RequiresIndependentVerification(WorkPackageKind kind, WorkPackagePurpose purpose,
        int? sourceTenderId, int? kpiDefinitionId) =>
        kind == WorkPackageKind.Project || kpiDefinitionId.HasValue || IsTenderPlanning(purpose, sourceTenderId) ||
        purpose == WorkPackagePurpose.LegalPermitting;

    /// <summary>
    /// Whether a completed task waits for its assigner's confirmation ("Chờ xác nhận" → "Xong", Góp ý v2 item 4).
    /// Every task does, except an internal task its assigner gave to themselves: nobody else is there to confirm it,
    /// so completing it is the end.
    /// </summary>
    private static bool NeedsConfirmation(DepartmentWorkTask task) =>
        RequiresConfirmation(task.WorkPackage, task.KpiDefinitionId, task.ApproverUserId, task.AssigneeUserId);

    /// <summary>A completed task waits for its approver only as a leaf: a parent is confirmed by its children.</summary>
    private static bool AwaitsApprover(DepartmentWorkTask task, IEnumerable<DepartmentWorkTask> packageTasks) =>
        NeedsConfirmation(task) && !packageTasks.Any(child => child.ParentTaskId == task.Id);

    public static bool RequiresConfirmation(DepartmentWorkPackage package, int? kpiDefinitionId, int? approverUserId,
        int assigneeUserId) =>
        RequiresConfirmation(package.Kind, package.Purpose, package.SourceTenderId, package.LeadUserId,
            kpiDefinitionId, approverUserId, assigneeUserId);

    public static bool RequiresConfirmation(WorkPackageKind kind, WorkPackagePurpose purpose, int? sourceTenderId,
        int leadUserId, int? kpiDefinitionId, int? approverUserId, int assigneeUserId) =>
        RequiresIndependentVerification(kind, purpose, sourceTenderId, kpiDefinitionId) ||
        (approverUserId ?? leadUserId) != assigneeUserId;

    private async Task AddHistoryAsync(int packageId, string entityType, int entityId, string action, object snapshot, int callerUserId, CancellationToken ct)
    {
        db.DepartmentWorkPackageHistory.Add(new DepartmentWorkPackageHistory
        {
            WorkPackageId = packageId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            SnapshotJson = JsonSerializer.Serialize(snapshot),
            ChangedAt = DateTime.UtcNow,
            ChangedByUserId = callerUserId,
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;

    private static async Task CommitAsync(IDbContextTransaction? transaction, CancellationToken ct)
    {
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task NotifyTaskAssignedAsync(DepartmentWorkPackage package, DepartmentWorkTask task, CancellationToken ct)
    {
        var data = new Dictionary<string, string> { ["taskTitle"] = task.Title, ["packageName"] = package.Name };
        var link = $"/admin/work-packages/{package.Id}?taskId={task.Id}";
        await NotifySafelyAsync(task.AssigneeUserId, "work-task.assigned", data, "DepartmentWorkTask", task.Id, link, ct);
        foreach (var userId in task.CcUsers.Select(item => item.UserId).Distinct().Where(id => id != task.AssigneeUserId))
            await NotifySafelyAsync(userId, "work-task.cc", data, "DepartmentWorkTask", task.Id, link, ct);
    }

    private async Task NotifySafelyAsync(int userId, string template, IDictionary<string, string> data,
        string entityType, int entityId, string link, CancellationToken ct)
    {
        try { await notifications.NotifyFromTemplateAsync(userId, template, data, entityType, entityId, link); }
        catch (Exception exception) { logger.LogWarning(exception, "Work notification {Template} failed for user {UserId}", template, userId); }
    }

    private static void ValidateDates(DateTime? start, DateTime? end)
    {
        if (start.HasValue && end.HasValue && end < start)
            throw Error("Ngày kết thúc không được trước ngày bắt đầu.");
    }

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static DepartmentWorkPackageOperationException Error(string message, string? code = null) =>
        new(message, code);
    private static DepartmentWorkPackageScopeException ScopeError() =>
        new("Không tìm thấy nhóm công việc hoặc bạn không có quyền thao tác.");
}
