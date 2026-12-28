using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

public class LeadService(
    AppDbContext db,
    IPermissionService permissions,
    INotificationService notifications,
    ILogger<LeadService> logger,
    ICrmHardDeletePlanService hardDeletePlans,
    IHardDeleteOperationService hardDeleteOperations) : ILeadService
{
    private const int MaxPageSize = 100;
    private const string LeadAssignedTemplate = "lead.assigned";
    private const string SourceMasterDataCategory = "customer_source";
    private const string SegmentMasterDataCategory = "lead_segment";
    private const string ManageLeadsPermission = "crm.leads.manage";

    public async Task<LeadListResponse> ListAsync(
        int callerUserId,
        bool canSeeAll,
        LeadStatus? status = null,
        string? sourceCode = null,
        string? segmentCode = null,
        int? ownerUserId = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        bool archived = false,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 1;
        if (pageSize > MaxPageSize) pageSize = MaxPageSize;

        var query = db.Leads.AsNoTracking().Where(l => (l.ArchivedAt != null) == archived);

        if (!canSeeAll)
        {
            // Sales sees only leads assigned to themselves — DoD "Sales chỉ thấy lead của mình".
            query = query.Where(l => l.OwnerUserId == callerUserId);
        }
        else if (ownerUserId.HasValue)
        {
            query = query.Where(l => l.OwnerUserId == ownerUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(sourceCode))
        {
            var normalized = sourceCode.Trim();
            query = query.Where(l => l.SourceCode == normalized);
        }

        if (!string.IsNullOrWhiteSpace(segmentCode))
        {
            var normalized = segmentCode.Trim();
            query = query.Where(l => l.SegmentCode == normalized);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var like = $"%{term}%";
            query = query.Where(l =>
                EF.Functions.Like(l.Name, like) ||
                (l.CompanyName != null && EF.Functions.Like(l.CompanyName, like)) ||
                (l.Phone != null && EF.Functions.Like(l.Phone, like)) ||
                (l.Email != null && EF.Functions.Like(l.Email, like)));
        }

        // Quick views show what each would hold, so count before applying the chosen one.
        var statusCounts = await query.GroupBy(l => l.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(ct);
        if (status.HasValue) query = query.Where(l => l.Status == status.Value);

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new
            {
                Lead = l,
                OwnerName = l.Owner != null ? l.Owner.FullName : null,
            })
            .ToListAsync(ct);

        var today = await DisplaySettings.TodayAsync(db, ct);
        return new LeadListResponse
        {
            Total = total,
            StatusCounts = statusCounts.ToDictionary(row => row.Key.ToString(), row => row.Count),
            Page = page,
            PageSize = pageSize,
            Items = rows.Select(r => MapLead(r.Lead, r.OwnerName, activities: null, today)).ToList(),
        };
    }

    public async Task<LeadResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var lead = await db.Leads
            .AsNoTracking()
            .Include(l => l.Owner)
            .Include(l => l.Activities)
                .ThenInclude(a => a.CreatedBy)
            .FirstOrDefaultAsync(l => l.Id == id, ct);

        if (lead is null) return null;

        if (!canSeeAll && lead.OwnerUserId != callerUserId)
        {
            return null; // hide existence from other Sales users
        }

        var today = await DisplaySettings.TodayAsync(db, ct);
        var response = MapLead(lead, lead.Owner?.FullName, lead.Activities, today);
        response.ConvertedOpportunityArchived = lead.ConvertedOpportunityId is int opportunityId
            && await db.Opportunities.AnyAsync(o => o.Id == opportunityId && o.ArchivedAt != null, ct);
        if (lead.ConvertedCustomerId is int customerId)
        {
            var customer = await db.Customers.AsNoTracking().Where(c => c.Id == customerId)
                .Select(c => new { c.Name, c.ArchivedAt, c.OwnerUserId }).SingleOrDefaultAsync(ct);
            // Seeing the lead does not give the right to see who the customer is (FR-053).
            if (customer is not null && await CanViewCustomerAsync(callerUserId, customer.OwnerUserId, ct))
            {
                response.ConvertedCustomerName = customer.Name;
                response.CustomerArchived = customer.ArchivedAt != null;
            }
        }
        return response;
    }

    public async Task<IReadOnlyList<OpportunityOwnerOptionResponse>> ListOwnerOptionsAsync(
        int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var handlers = await permissions.ActiveHoldersAsync(db, ManageLeadsPermission, ct);
        var ids = handlers.Where(id => canSeeAll || id == callerUserId).ToList();
        return await db.Users.AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .OrderBy(user => user.FullName)
            .Select(OpportunityOwnerOptionResponse.FromUser)
            .ToListAsync(ct);
    }

    public async Task<LeadResponse> CreateAsync(
        CreateLeadRequest request,
        int callerUserId,
        bool canManage,
        string languageCode = "vi",
        CancellationToken ct = default)
    {
        if (!canManage)
        {
            throw new LeadOperationException("Bạn chưa có quyền tạo Lead. Hãy liên hệ quản trị viên nếu cần quyền này.");
        }

        ValidateContact(request.Phone, request.Email);
        var sourceCode = await ValidateSourceCodeAsync(request.SourceCode, ct);
        var segmentCode = await ValidateSegmentCodeAsync(request.SegmentCode, ct);

        var ownerId = request.OwnerUserId
            ?? throw new LeadOperationException("Hãy chọn người phụ trách Lead.");
        await EnsureOwnerCanManageLeadsAsync(ownerId, ct);

        var today = await DisplaySettings.TodayAsync(db, ct);
        EnsureResponseDateNotPast(request.ResponseDueDate, today);
        var now = DateTime.UtcNow;
        var lead = new Lead
        {
            Name = request.Name.Trim(),
            CompanyName = string.IsNullOrWhiteSpace(request.CompanyName) ? null : request.CompanyName.Trim(),
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
            SourceCode = sourceCode,
            SegmentCode = segmentCode,
            Status = LeadStatus.New,
            OwnerUserId = ownerId,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ResponseDueDate = request.ResponseDueDate,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };

        db.Leads.Add(lead);
        await db.SaveChangesAsync(ct);

        await FireLeadAssignedAsync(lead, ownerId, languageCode);

        var owner = await db.Users.AsNoTracking().Where(u => u.Id == ownerId).Select(u => u.FullName).FirstOrDefaultAsync(ct);

        return MapLead(lead, owner, activities: null, today);
    }

    public async Task<LeadResponse?> UpdateAsync(
        int id,
        UpdateLeadRequest request,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        string languageCode = "vi",
        CancellationToken ct = default)
    {
        var lead = await db.Leads.Include(l => l.Owner).FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null) return null;

        // Sales users can only update leads they own.
        if (!canSeeAll && lead.OwnerUserId != callerUserId)
        {
            return null;
        }
        RecordArchiving.EnsureActive(lead.ArchivedAt);

        if (!canManage)
        {
            throw new LeadOperationException("Bạn chưa có quyền sửa Lead. Hãy liên hệ quản trị viên nếu cần quyền này.");
        }

        CrmConcurrency.Apply(db, lead, request.RowVersion);

        if (lead.Status == LeadStatus.Converted)
        {
            throw new LeadOperationException("Lead đã chuyển đổi nên không sửa được nữa. Hãy cập nhật trên Khách hàng hoặc Cơ hội đã tạo từ Lead này.");
        }

        // Only Sales Manager (canSeeAll proxy) may transition to NotInterested or Junk —
        // DoD says these are irreversible dead-end statuses.
        if ((request.Status == LeadStatus.NotInterested || request.Status == LeadStatus.Junk) &&
            lead.Status != request.Status &&
            !canSeeAll)
        {
            throw new LeadOperationException("Chỉ Trưởng phòng Kinh doanh được loại Lead. Hãy báo Trưởng phòng nếu Lead không còn tiềm năng.");
        }

        // /convert is the only entry point to LeadStatus.Converted — reject direct writes.
        if (request.Status == LeadStatus.Converted && lead.Status != LeadStatus.Converted)
        {
            throw new LeadOperationException("Không đổi trạng thái sang Đã chuyển đổi tại đây. Hãy dùng nút Chuyển đổi trên Lead.");
        }

        ValidateContact(request.Phone, request.Email);
        var sourceCode = await ValidateSourceCodeAsync(request.SourceCode, ct);
        var segmentCode = await ValidateSegmentCodeAsync(request.SegmentCode, ct);

        var previousOwnerId = lead.OwnerUserId;
        int? newOwnerId = request.OwnerUserId;

        // Sales user cannot re-assign the lead to somebody else; managers can.
        if (!canSeeAll && newOwnerId != previousOwnerId && newOwnerId != callerUserId)
        {
            throw new LeadOperationException("Chỉ Trưởng phòng Kinh doanh được giao lại Lead cho người khác.");
        }

        if (newOwnerId.HasValue && newOwnerId != previousOwnerId)
        {
            await EnsureOwnerCanManageLeadsAsync(newOwnerId.Value, ct);
        }

        var today = await DisplaySettings.TodayAsync(db, ct);
        lead.Name = request.Name.Trim();
        lead.CompanyName = string.IsNullOrWhiteSpace(request.CompanyName) ? null : request.CompanyName.Trim();
        lead.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        lead.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        lead.SourceCode = sourceCode;
        lead.SegmentCode = segmentCode;
        lead.Status = request.Status;
        lead.OwnerUserId = newOwnerId;
        lead.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (lead.ResponseDueDate != request.ResponseDueDate)
        {
            // Only a newly chosen date must lie ahead; an unchanged past date may stay overdue.
            EnsureResponseDateNotPast(request.ResponseDueDate, today);
            lead.ResponseDueDate = request.ResponseDueDate;
        }
        lead.UpdatedAt = DateTime.UtcNow;
        lead.UpdatedByUserId = callerUserId;

        await CrmConcurrency.SaveChangesAsync(db, ct);

        if (newOwnerId.HasValue && newOwnerId != previousOwnerId)
        {
            await FireLeadAssignedAsync(lead, newOwnerId.Value, languageCode);
        }

        var ownerName = newOwnerId.HasValue
            ? await db.Users.AsNoTracking().Where(u => u.Id == newOwnerId.Value).Select(u => u.FullName).FirstOrDefaultAsync(ct)
            : null;

        return MapLead(lead, ownerName, activities: null, today);
    }

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int id,
        int callerUserId,
        bool canPurge,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        if (!canPurge) throw new LeadOperationException("Bạn chưa có quyền xoá Lead. Hãy liên hệ quản trị viên nếu cần quyền này.");
        var row = await db.Leads.AsNoTracking()
            .Where(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId))
            .Select(item => new { item.ArchivedAt })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;
        RecordArchiving.EnsureArchived(row.ArchivedAt);
        return (await hardDeletePlans.ForLeadAsync(id, ct))?.Impact;
    }

    public async Task<HardDeleteOperationResult?> DeleteAsync(
        int id,
        ConfirmDeletionRequest request,
        int callerUserId,
        bool canPurge,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        if (!canPurge) throw new LeadOperationException("Bạn chưa có quyền xoá Lead. Hãy liên hệ quản trị viên nếu cần quyền này.");
        var lead = await db.Leads.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId), ct);
        if (lead is null) return null;
        RecordArchiving.EnsureArchived(lead.ArchivedAt);
        var plan = await hardDeletePlans.ForLeadAsync(id, ct);
        if (plan is null) return null;
        if (!string.Equals(request.PlanToken?.Trim(), plan.Impact.PlanToken, StringComparison.Ordinal))
            throw new DeletionPlanChangedException(
                "Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
        var confirmation = request.Confirmation;
        if (!string.Equals(confirmation, plan.Impact.RequiredConfirmation, StringComparison.Ordinal))
            throw new LeadOperationException(
                $"Mã xác nhận không đúng. Vui lòng nhập chính xác '{plan.Impact.RequiredConfirmation}'.");
        CrmConcurrency.EnsureMatches(lead.RowVersion, request.RowVersion);
        var operation = await hardDeleteOperations.CreateAsync(new CreateHardDeleteOperationRequest(
            EntityTypes.Lead,
            id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            plan.Impact.ResourceLabel,
            plan.Impact.PlanToken,
            confirmation!,
            callerUserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            plan.Items), ct);
        return await hardDeleteOperations.ProcessAsync(operation.OperationId, ct);
    }

    public async Task<LeadResponse?> ConvertAsync(
        int id,
        ConvertLeadRequest request,
        int callerUserId,
        bool canConvert,
        CancellationToken ct = default)
    {
        if (!canConvert)
        {
            throw new LeadOperationException("Bạn chưa có quyền chuyển đổi Lead. Hãy liên hệ quản trị viên nếu cần quyền này.");
        }

        var lead = await db.Leads
            .Include(l => l.Owner)
            .Include(l => l.Activities)
            .FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null) return null;
        RecordArchiving.EnsureActive(lead.ArchivedAt);

        if (lead.Status == LeadStatus.Converted)
        {
            throw new LeadOperationException("Lead này đã được chuyển đổi trước đó. Mở Khách hàng hoặc Cơ hội liên quan để làm tiếp.");
        }

        if (lead.Status == LeadStatus.Junk || lead.Status == LeadStatus.NotInterested)
        {
            throw new LeadOperationException("Lead đã bị loại nên không chuyển đổi được. Nếu khách hàng quay lại, hãy đổi trạng thái Lead trước.");
        }

        // One timestamp for all three rows. UnconvertAsync identifies the rows this
        // convert created by matching CreatedAt against the lead's ConvertedAt, so
        // do not replace this with several DateTime.UtcNow calls.
        var now = DateTime.UtcNow;

        // Convert writes two aggregates before stamping the lead, so it has to be
        // atomic. The in-memory provider used by unit tests rejects transactions,
        // hence the provider guard: SQL Server gets one, tests skip it.
        //
        // `await using` matters here: the validation below throws for a missing
        // opportunity, a customer mismatch, a duplicate customer or a company lead
        // without its required fields, and the controller turns those into 400 or
        // 409. Disposal rolls the transaction back on every one of those paths.
        await using IDbContextTransaction? transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        // An existing opportunity already belongs to a customer, so creating a new
        // customer and attaching it to that opportunity is incoherent.
        int? customerIdFromOpportunity = null;
        if (request.OpportunityId.HasValue)
        {
            var existingOpportunity = await db.Opportunities.AsNoTracking()
                .Where(o => o.Id == request.OpportunityId.Value)
                .Select(o => new { o.Id, o.CustomerId })
                .FirstOrDefaultAsync(ct);

            if (existingOpportunity is null)
            {
                throw new LeadOperationException("Không tìm thấy Cơ hội đã chọn. Có thể Cơ hội đã bị xoá; hãy tải lại và chọn lại.");
            }

            if (request.CustomerId.HasValue && request.CustomerId.Value != existingOpportunity.CustomerId)
            {
                throw new LeadOperationException(
                    "Khách hàng đã chọn khác khách hàng của Cơ hội. Hãy chọn đúng khách hàng của Cơ hội hoặc bỏ trống.");
            }

            customerIdFromOpportunity = existingOpportunity.CustomerId;
        }

        var linkedCustomerId = request.CustomerId ?? customerIdFromOpportunity;

        Customer? createdCustomer = null;
        OperationalProject? createdProject = null;
        Opportunity? createdOpportunity = null;

        if (linkedCustomerId.HasValue)
        {
            var customer = await ArchivedRecordGuard.Locked<Customer>(db).AsNoTracking()
                .Where(c => c.Id == linkedCustomerId.Value)
                .Select(c => new { c.ArchivedAt, c.OwnerUserId })
                .SingleOrDefaultAsync(ct);
            // A caller outside the customer's scope must not learn that it is archived.
            if (customer is null
                || customer.ArchivedAt != null && !await CanViewCustomerAsync(callerUserId, customer.OwnerUserId, ct))
            {
                throw new LeadOperationException("Không tìm thấy Khách hàng đã chọn. Có thể Khách hàng đã bị xoá; hãy tải lại và chọn lại.");
            }
            CustomerArchivePolicy.EnsureCustomerActive(customer.ArchivedAt != null);
        }
        else
        {
            await EnsureNoDuplicateCustomerAsync(lead, request, callerUserId, ct);
            createdCustomer = BuildCustomerFromLead(lead, request, callerUserId, now);
            db.Customers.Add(createdCustomer);
        }

        if (!request.OpportunityId.HasValue)
        {
            // Customer → Project → Contract: the project is the key every later
            // step needs (survey, quote, contract, design, Drive folder), so it is
            // opened here in Planning together with the opportunity rather than
            // left for the user to discover at contract time.
            var projectName = string.IsNullOrWhiteSpace(lead.CompanyName)
                ? $"Dự án {lead.Name.Trim()}"
                : $"Dự án {lead.CompanyName.Trim()}";
            var year = await DisplaySettings.YearAsync(db, ct);
            await OperationalProjectCodeAllocator.AcquireLockAsync(db, year, ct);
            createdProject = new OperationalProject
            {
                Code = await OperationalProjectCodeAllocator.NextTemporaryCodeAsync(db, year, ct),
                Name = projectName.Length > 300 ? projectName[..300] : projectName,
                Status = OperationalProjectStatus.Planning,
                CreatedAt = now,
                CreatedByUserId = callerUserId,
                UpdatedAt = now,
                UpdatedByUserId = callerUserId,
            };
            if (createdCustomer is not null)
            {
                createdProject.Customer = createdCustomer;
            }
            else
            {
                createdProject.CustomerId = linkedCustomerId!.Value;
            }
            db.OperationalProjects.Add(createdProject);

            createdOpportunity = new Opportunity
            {
                OperationalProject = createdProject,
                Name = string.IsNullOrWhiteSpace(lead.CompanyName)
                    ? $"Cơ hội từ lead {lead.Name}"
                    : $"Cơ hội từ lead {lead.CompanyName}",
                Stage = OpportunityStage.Prospecting,
                OwnerUserId = lead.OwnerUserId,
                EstimatedValue = 0m,
                WinProbability = 0,
                CreatedAt = now,
                CreatedByUserId = callerUserId,
                UpdatedAt = now,
                UpdatedByUserId = callerUserId,
            };

            // Assign through the navigation property when the customer is new too,
            // so EF inserts the customer first within the same SaveChanges.
            if (createdCustomer is not null)
            {
                createdOpportunity.Customer = createdCustomer;
            }
            else
            {
                createdOpportunity.CustomerId = linkedCustomerId!.Value;
            }

            db.Opportunities.Add(createdOpportunity);
        }

        // Save #1 — customer, project and opportunity. The lead is stamped afterwards, never
        // before, so a failure cannot leave it pointing at rows that never landed.
        if (createdCustomer is not null || createdOpportunity is not null)
        {
            await db.SaveChangesAsync(ct);
        }

        // Carried over from main: the care history recorded against the lead
        // belongs to the customer it became, otherwise it is stranded.
        if (createdCustomer is not null)
        {
            var representative = createdCustomer.Contacts.SingleOrDefault(contact =>
                contact.IsLegalRepresentative);
            if (representative is not null)
            {
                db.CustomerActivities.Add(new CustomerActivity
                {
                    CustomerId = createdCustomer.Id,
                    Type = CustomerActivityType.LegalRepresentativeAssigned,
                    Content = representative.FullName,
                    OccurredAt = now,
                    CreatedByUserId = callerUserId,
                    CreatedAt = now,
                });
            }
            foreach (var leadActivity in lead.Activities)
            {
                db.CustomerActivities.Add(new CustomerActivity
                {
                    CustomerId = createdCustomer.Id,
                    Type = (CustomerActivityType)leadActivity.Type, // same enum values
                    Content = leadActivity.Content,
                    OccurredAt = leadActivity.CreatedAt,
                    CreatedByUserId = leadActivity.CreatedByUserId,
                    CreatedAt = now,
                });
            }
        }

        lead.Status = LeadStatus.Converted;
        lead.ConvertedAt = now;
        lead.ConvertedCustomerId = createdCustomer?.Id ?? linkedCustomerId;
        lead.ConvertedOpportunityId = createdOpportunity?.Id ?? request.OpportunityId;
        lead.UpdatedAt = now;
        lead.UpdatedByUserId = callerUserId;

        var summary =
            $"[Convert] customerId={lead.ConvertedCustomerId}, " +
            $"opportunityId={lead.ConvertedOpportunityId}";
        if (!string.IsNullOrWhiteSpace(request.Note))
        {
            summary += $" — {request.Note.Trim()}";
        }

        db.LeadActivities.Add(new LeadActivity
        {
            LeadId = lead.Id,
            Type = LeadActivityType.Note,
            Content = summary,
            CreatedByUserId = callerUserId,
            CreatedAt = now,
        });

        // Save #2 — the lead only.
        await CrmConcurrency.SaveChangesAsync(db, ct);

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        var today = await DisplaySettings.TodayAsync(db, ct);
        return MapLead(lead, lead.Owner?.FullName, activities: null, today);
    }

    public async Task<LeadActivityResponse?> AddActivityAsync(
        int leadId,
        CreateLeadActivityRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == leadId, ct);
        if (lead is null) return null;

        if (!canSeeAll && lead.OwnerUserId != callerUserId)
        {
            return null;
        }
        RecordArchiving.EnsureActive(lead.ArchivedAt);

        var activity = new LeadActivity
        {
            LeadId = leadId,
            Type = request.Type,
            Content = request.Content.Trim(),
            CreatedByUserId = callerUserId,
            CreatedAt = DateTime.UtcNow,
        };
        db.LeadActivities.Add(activity);
        await db.SaveChangesAsync(ct);

        var creator = await db.Users.AsNoTracking()
            .Where(u => u.Id == callerUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct);

        return new LeadActivityResponse
        {
            Id = activity.Id,
            Type = activity.Type,
            Content = activity.Content,
            CreatedByUserId = activity.CreatedByUserId,
            CreatedByName = creator,
            CreatedAt = activity.CreatedAt,
        };
    }

    private const int UnconvertWindowHours = 24;

    public async Task<UnconvertLeadResponse?> UnconvertAsync(
        int id,
        int callerUserId,
        bool canConvert,
        CancellationToken ct = default,
        string? rowVersion = null)
    {
        if (!canConvert)
        {
            throw new LeadOperationException("Bạn chưa có quyền chuyển đổi Lead. Hãy liên hệ quản trị viên nếu cần quyền này.");
        }

        // Serializable: a note or assessment saved after the "still unused" check would be deleted with the opportunity.
        await using IDbContextTransaction? transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var lead = await db.Leads.Include(l => l.Owner).FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null) return null;
        RecordArchiving.EnsureActive(lead.ArchivedAt);

        if (lead.Status != LeadStatus.Converted || lead.ConvertedAt is null)
        {
            throw new LeadOperationException("Chỉ hoàn tác được Lead đã chuyển đổi.");
        }

        var convertedAt = lead.ConvertedAt.Value;
        var now = DateTime.UtcNow;
        var withinWindow = (now - convertedAt).TotalHours < UnconvertWindowHours;

        var customer = lead.ConvertedCustomerId is null
            ? null
            : await db.Customers.FirstOrDefaultAsync(c => c.Id == lead.ConvertedCustomerId, ct);

        var opportunity = lead.ConvertedOpportunityId is null
            ? null
            : await db.Opportunities
                .FirstOrDefaultAsync(o => o.Id == lead.ConvertedOpportunityId, ct);

        // Auto-created rows are recognised by a CreatedAt matching the convert
        // stamp exactly. ConvertAsync writes all three from one timestamp for
        // precisely this reason; a unit test pins that contract.
        var opportunityAutoCreated = opportunity is not null && opportunity.CreatedAt == convertedAt;

        var opportunityClean = opportunity is not null
            && withinWindow
            && opportunity.Stage == OpportunityStage.Prospecting
            // Notes and the Gate 1 assessment would be deleted with it (SC-011).
            && !await db.OpportunityActivities.AnyAsync(a => a.OpportunityId == opportunity.Id, ct)
            && !await db.OpportunityAssessments.AnyAsync(a => a.OpportunityId == opportunity.Id, ct)
            && !await db.Quotes.AnyAsync(q => q.OpportunityId == opportunity.Id, ct)
            && !await db.Surveys.AnyAsync(sv => sv.LinkedOpportunityId == opportunity.Id, ct)
            && !await db.Contracts.AnyAsync(c => c.OpportunityId == opportunity.Id, ct)
            && !await db.Tenders.AnyAsync(tn => tn.WonOpportunityId == opportunity.Id, ct);

        var outcome = UnconvertOutcome.UnlinkedOnly;

        if (opportunityAutoCreated && opportunityClean)
        {
            await RemoveAutoCreatedProjectIfEmptyAsync(opportunity!, convertedAt, ct);
            db.Opportunities.Remove(opportunity!);
            outcome = UnconvertOutcome.DeletedOpportunity;
        }

        var keptCustomerId = customer?.Id;
        var keptOpportunityId = outcome == UnconvertOutcome.UnlinkedOnly ? lead.ConvertedOpportunityId : null;

        db.LeadActivities.Add(new LeadActivity
        {
            LeadId = lead.Id,
            Type = LeadActivityType.Note,
            Content = $"[Unconvert] outcome={outcome}",
            CreatedByUserId = callerUserId,
            CreatedAt = now,
        });

        lead.Status = LeadStatus.Interested;
        lead.ConvertedAt = null;
        lead.ConvertedCustomerId = null;
        lead.ConvertedOpportunityId = null;
        lead.UpdatedAt = now;
        lead.UpdatedByUserId = callerUserId;

        CrmConcurrency.Apply(db, lead, rowVersion);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);

        var today = await DisplaySettings.TodayAsync(db, ct);
        return new UnconvertLeadResponse
        {
            Outcome = outcome,
            KeptCustomerId = keptCustomerId,
            KeptOpportunityId = keptOpportunityId,
            Lead = MapLead(lead, lead.Owner?.FullName, activities: null, today),
        };
    }

    // ---------- helpers ----------

    /// <summary>
    /// The project opened by ConvertAsync goes with its opportunity only while
    /// nothing else has been attached to it. The deletion-impact plan is the
    /// authoritative inventory of a project's dependents; anything beyond this
    /// opportunity (survey, team, document, Drive folder...) keeps the project.
    /// </summary>
    private async Task RemoveAutoCreatedProjectIfEmptyAsync(
        Opportunity opportunity,
        DateTime convertedAt,
        CancellationToken ct)
    {
        if (!opportunity.OperationalProjectId.HasValue) return;
        var project = await db.OperationalProjects
            .FirstOrDefaultAsync(item => item.Id == opportunity.OperationalProjectId.Value, ct);
        if (project is null || project.CreatedAt != convertedAt) return;

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, ct);
        if (impact is null) return;
        var onlyThisOpportunity = impact.Items.All(item =>
            item.Key == "operations.opportunities" && item.Count == 1);
        if (!onlyThisOpportunity) return;

        opportunity.OperationalProjectId = null;
        db.OperationalProjects.Remove(project);
    }

    /// <summary>
    /// Builds the customer a convert creates. A lead with a company name yields a
    /// Company customer. Tax id, address and representative are optional: a prospect
    /// often has not supplied them yet, and contracts require them before signing.
    /// </summary>
    private static Customer BuildCustomerFromLead(
        Lead lead,
        ConvertLeadRequest request,
        int callerUserId,
        DateTime now)
    {
        var isCompany = !string.IsNullOrWhiteSpace(lead.CompanyName);
        var representativeName = isCompany && !string.IsNullOrWhiteSpace(request.RepresentativeName)
            ? request.RepresentativeName.Trim()
            : null;

        var primaryContact = new CustomerContact
        {
            FullName = lead.Name.Trim(),
            Phone = lead.Phone,
            Email = lead.Email,
            IsPrimary = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var contacts = new List<CustomerContact> { primaryContact };
        if (representativeName is not null)
        {
            if (string.Equals(primaryContact.FullName, representativeName, StringComparison.OrdinalIgnoreCase))
            {
                primaryContact.IsLegalRepresentative = true;
                primaryContact.LegalRepresentativeSince = now;
            }
            else
            {
                contacts.Add(new CustomerContact
                {
                    FullName = representativeName,
                    IsLegalRepresentative = true,
                    LegalRepresentativeSince = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }
        }

        return new Customer
        {
            Type = isCompany ? CustomerType.Company : CustomerType.Individual,
            Name = isCompany ? lead.CompanyName!.Trim() : lead.Name.Trim(),
            TaxId = string.IsNullOrWhiteSpace(request.TaxId) ? null : request.TaxId.Trim(),
            Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim(),
            RepresentativeName = representativeName,
            SourceCode = lead.SourceCode,
            RelationshipStatus = CustomerRelationshipStatus.Prospect,
            OwnerUserId = lead.OwnerUserId,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
            Contacts = contacts,
        };
    }

    /// <summary>
    /// Mirrors <c>CustomerService.EnsureNoDuplicateAsync</c>: Company matches on
    /// TaxId, Individual on the primary contact phone. Throws the same
    /// <see cref="CustomerDuplicateException"/> so the controller can answer 409
    /// with the conflicting record and let the caller link to it instead.
    /// </summary>
    private async Task EnsureNoDuplicateCustomerAsync(
        Lead lead,
        ConvertLeadRequest request,
        int callerUserId,
        CancellationToken ct)
    {
        var isCompany = !string.IsNullOrWhiteSpace(lead.CompanyName);
        Customer? conflict = null;
        var field = string.Empty;
        var value = string.Empty;

        if (isCompany && !string.IsNullOrWhiteSpace(request.TaxId))
        {
            var taxId = request.TaxId.Trim();
            conflict = await db.Customers.AsNoTracking()
                .OrderBy(c => c.ArchivedAt != null).ThenBy(c => c.Id)
                .FirstOrDefaultAsync(c => c.TaxId == taxId, ct);
            if (conflict is not null)
            {
                field = "TaxId";
                value = taxId;
            }
        }
        else if (!isCompany && !string.IsNullOrWhiteSpace(lead.Phone))
        {
            var phone = lead.Phone.Trim();
            conflict = await db.Customers.AsNoTracking()
                .Where(c => c.Type == CustomerType.Individual)
                .OrderBy(c => c.ArchivedAt != null).ThenBy(c => c.Id)
                .FirstOrDefaultAsync(c => c.Contacts.Any(x => x.IsPrimary && x.Phone == phone), ct);
            if (conflict is not null)
            {
                field = "Phone";
                value = phone;
            }
        }

        if (conflict is null) return;

        var archived = conflict.ArchivedAt is not null;
        var visible = !archived || await CanViewCustomerAsync(callerUserId, conflict.OwnerUserId, ct);
        var purgeBlocking = archived && await CustomerArchivePolicy.IsPurgeBlockingAsync(db, conflict.Id, ct);
        throw new CustomerDuplicateException(new CustomerDuplicateResponse
        {
            Field = field,
            Value = value,
            ExistingCustomerId = visible ? conflict.Id : null,
            ExistingCustomerName = visible ? conflict.Name : null,
            ExistingCustomerArchived = archived,
            ExistingCustomerPurgeBlocking = purgeBlocking,
            Message = purgeBlocking ? "Tác vụ xóa vĩnh viễn đang chặn khôi phục khách hàng trùng. Chờ tác vụ xong hoặc nhờ người có quyền tạo khách hàng mới kèm lý do tạo trùng."
                : archived ? "Đề nghị người có quyền khôi phục khách hàng trùng trước khi chuyển đổi."
                : $"Khách hàng có {field} '{value}' đã tồn tại (#{conflict.Id} — {conflict.Name}). "
                + "Hãy chuyển đổi bằng cách gắn vào khách hàng này.",
        });
    }

    private async Task<bool> CanViewCustomerAsync(int callerUserId, int? ownerUserId, CancellationToken ct) =>
        await permissions.HasAsync(callerUserId, "crm.customers.view", ct)
        && (ownerUserId == callerUserId || await permissions.HasAsync(callerUserId, "crm.customers.view.all", ct));

    private static void ValidateContact(string? phone, string? email)
    {
        // Shared with customers, so a lead cannot carry a phone that its own
        // converted customer would later reject.
        var error = ContactValidation.Validate(phone, email);
        if (error is not null)
        {
            throw new LeadOperationException(error);
        }
    }

    private async Task<string> ValidateSourceCodeAsync(string sourceCode, CancellationToken ct)
    {
        var normalized = (sourceCode ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new LeadOperationException("SourceCode is required.");
        }

        var exists = await db.MasterDataOptions
            .AsNoTracking()
            .AnyAsync(o => o.Category == SourceMasterDataCategory && o.Code == normalized && o.IsActive, ct);

        if (!exists)
        {
            throw new LeadOperationException($"SourceCode '{normalized}' is not an active option in master data '{SourceMasterDataCategory}'.");
        }

        return normalized;
    }

    private async Task<string> ValidateSegmentCodeAsync(string segmentCode, CancellationToken ct)
    {
        var normalized = (segmentCode ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new LeadOperationException("Vui lòng chọn phân khúc Lead, ví dụ: unclassified.");
        }

        var exists = await db.MasterDataOptions.AsNoTracking().AnyAsync(option =>
            option.Category == SegmentMasterDataCategory && option.Code == normalized && option.IsActive, ct);
        if (!exists)
        {
            throw new LeadOperationException($"Phân khúc Lead '{normalized}' không tồn tại hoặc đã ngừng hoạt động.");
        }
        return normalized;
    }

    private async Task EnsureOwnerCanManageLeadsAsync(int ownerUserId, CancellationToken ct)
    {
        var userActive = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == ownerUserId)
            .Select(u => (bool?)u.IsActive)
            .FirstOrDefaultAsync(ct);

        if (userActive is null || userActive == false)
        {
            throw new LeadOperationException($"Owner user #{ownerUserId} does not exist or is inactive.");
        }

        if (!await permissions.HasAsync(ownerUserId, ManageLeadsPermission, ct))
        {
            throw new LeadOperationException($"Owner user #{ownerUserId} does not have permission '{ManageLeadsPermission}'.");
        }
    }

    private async Task FireLeadAssignedAsync(Lead lead, int ownerUserId, string languageCode)
    {
        try
        {
            var sourceName = await db.MasterDataOptions
                .AsNoTracking()
                .Where(o => o.Category == SourceMasterDataCategory && o.Code == lead.SourceCode)
                .Select(o => o.Name)
                .FirstOrDefaultAsync();

            await notifications.NotifyFromTemplateAsync(
                ownerUserId,
                LeadAssignedTemplate,
                new Dictionary<string, string>
                {
                    ["leadName"] = string.IsNullOrWhiteSpace(lead.CompanyName)
                        ? lead.Name
                        : $"{lead.Name} ({lead.CompanyName})",
                    ["leadSource"] = sourceName ?? lead.SourceCode,
                },
                refEntityType: EntityTypes.Lead,
                refEntityId: lead.Id,
                linkUrl: $"/admin/leads/{lead.Id}",
                languageCode: languageCode);
        }
        catch (Exception ex)
        {
            // Notification failure must NOT block the lead operation itself.
            logger.LogWarning(ex, "Lead {LeadId} assigned to user {OwnerId} but notification dispatch failed.", lead.Id, ownerUserId);
        }
    }

    private static void EnsureResponseDateNotPast(DateOnly? responseDueDate, DateOnly today)
    {
        if (responseDueDate < today)
            throw new LeadOperationException("Hạn phản hồi phải từ hôm nay trở đi. Hãy kiểm tra lại ngày đã nhập.");
    }

    private static LeadResponse MapLead(Lead lead, string? ownerName, IEnumerable<LeadActivity>? activities, DateOnly today)
    {
        return new LeadResponse
        {
            Id = lead.Id,
            Name = lead.Name,
            CompanyName = lead.CompanyName,
            Phone = lead.Phone,
            Email = lead.Email,
            SourceCode = lead.SourceCode,
            SegmentCode = lead.SegmentCode,
            Status = lead.Status,
            OwnerUserId = lead.OwnerUserId,
            OwnerName = ownerName,
            Note = lead.Note,
            ResponseDueDate = lead.ResponseDueDate,
            ResponseOverdue = LeadResponseDeadline.IsOverdue(lead.Status, lead.ResponseDueDate, today),
            ConvertedAt = lead.ConvertedAt,
            ConvertedCustomerId = lead.ConvertedCustomerId,
            ConvertedOpportunityId = lead.ConvertedOpportunityId,
            ArchivedAt = lead.ArchivedAt,
            ArchiveReason = lead.ArchiveReason,
            RestoreUntil = lead.RestoreUntil,
            CreatedAt = lead.CreatedAt,
            UpdatedAt = lead.UpdatedAt,
            RowVersion = CrmConcurrency.Encode(lead.RowVersion),
            Activities = activities is null
                ? new List<LeadActivityResponse>()
                : activities
                    .OrderByDescending(a => a.CreatedAt)
                    .Select(a => new LeadActivityResponse
                    {
                        Id = a.Id,
                        Type = a.Type,
                        Content = a.Content,
                        CreatedByUserId = a.CreatedByUserId,
                        CreatedByName = a.CreatedBy?.FullName,
                        CreatedAt = a.CreatedAt,
                    })
                    .ToList(),
        };
    }
}
