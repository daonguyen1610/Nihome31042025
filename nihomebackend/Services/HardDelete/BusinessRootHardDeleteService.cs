using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.Services.HardDelete;

public sealed record BusinessRootHardDeletePlan(
    DeletionImpactResponse Impact,
    IReadOnlyList<HardDeleteItemDefinition> Items)
{
    internal byte[]? ConcurrencyToken { get; init; }
}

public interface IBusinessRootHardDeleteService
{
    Task<DeletionImpactResponse?> GetOpportunityImpactAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<HardDeleteOperationResult?> DeleteOpportunityAsync(int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetContractImpactAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<HardDeleteOperationResult?> DeleteContractAsync(int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetSurveyImpactAsync(int id, int callerUserId, bool canManageAll, CancellationToken ct = default);
    Task<HardDeleteOperationResult?> DeleteSurveyAsync(int id, ConfirmDeletionRequest request, int callerUserId, bool canManageAll, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetCapabilityImpactAsync(int id, CancellationToken ct = default);
    Task<HardDeleteOperationResult?> DeleteCapabilityAsync(int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetVendorImpactAsync(int id, CancellationToken ct = default);
    Task<HardDeleteOperationResult?> DeleteVendorAsync(int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default);
}

public interface IBusinessRootHardDeletePlanService
{
    Task<BusinessRootHardDeletePlan?> ForOpportunityAsync(int id, CancellationToken ct = default);
    Task<BusinessRootHardDeletePlan?> ForContractAsync(int id, CancellationToken ct = default);
    Task<BusinessRootHardDeletePlan?> ForSurveyAsync(int id, CancellationToken ct = default);
    Task<BusinessRootHardDeletePlan?> ForCapabilityAsync(int id, CancellationToken ct = default);
    Task<BusinessRootHardDeletePlan?> ForVendorAsync(int id, CancellationToken ct = default);
    Task<bool> CanAccessOpportunityAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<bool> CanAccessContractAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<bool> CanAccessSurveyAsync(int id, int callerUserId, bool canManageAll, CancellationToken ct = default);
}

/// <summary>
/// Removing the contract that keeps an opportunity Won reopens that win, so it takes the same right as cancelling it.
/// </summary>
internal static class WonContractDeletion
{
    public const string RequiredPermission = "crm.contracts.cancel-signed";
    private const string ImpactKey = "contract.wonOpportunityLosesContract";
    private const string QuoteImpactKey = "contract.quoteReopens";

    public static async Task<bool> IsAllowedAsync(
        IBusinessRootHardDeletePlanService plans, IPermissionService permissions, int contractId, int userId, CancellationToken ct)
    {
        var plan = await plans.ForContractAsync(contractId, ct);
        return plan is null || !plan.Impact.Items.Any(item => item.Key is ImpactKey or QuoteImpactKey) ||
            await permissions.HasAsync(userId, RequiredPermission, ct);
    }
}
public sealed class BusinessRootHardDeleteService(
    AppDbContext db,
    IBusinessRootHardDeletePlanService plans,
    IHardDeleteOperationService operations,
    IPermissionService permissions) : IBusinessRootHardDeleteService
{
    public async Task<DeletionImpactResponse?> GetOpportunityImpactAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var plan = await plans.ForOpportunityAsync(id, ct);
        if (plan is null || !await plans.CanAccessOpportunityAsync(id, callerUserId, canSeeAll, ct)) return null;
        await EnsureArchivedAsync<Opportunity>(id, ct);
        return plan.Impact;
    }

    public async Task<HardDeleteOperationResult?> DeleteOpportunityAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await plans.CanAccessOpportunityAsync(id, callerUserId, canSeeAll, ct)) return null;
        await EnsureArchivedAsync<Opportunity>(id, ct);
        return await StartAsync(() => plans.ForOpportunityAsync(id, ct), EntityTypes.Opportunity, id,
            request, callerUserId, requireConcurrency: true, ct);
    }

    /// <summary>A purge already under way may have removed the row; that run is resumed, not refused.</summary>
    private async Task EnsureArchivedAsync<T>(int id, CancellationToken ct) where T : class, IReadOnlyWhenArchived
    {
        var row = await db.Set<T>().AsNoTracking().Where(item => item.Id == id)
            .Select(item => new { item.ArchivedAt }).SingleOrDefaultAsync(ct);
        if (row is not null) RecordArchiving.EnsureArchived(row.ArchivedAt);
    }

    public async Task<DeletionImpactResponse?> GetContractImpactAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var plan = await plans.ForContractAsync(id, ct);
        return plan is not null && await plans.CanAccessContractAsync(id, callerUserId, canSeeAll, ct)
            ? plan.Impact
            : null;
    }

    public async Task<HardDeleteOperationResult?> DeleteContractAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        if (!await plans.CanAccessContractAsync(id, callerUserId, canSeeAll, ct)) return null;
        if (!await WonContractDeletion.IsAllowedAsync(plans, permissions, id, callerUserId, ct))
            throw new BusinessRootDeleteException(
                "Hợp đồng này giữ cơ hội ở trạng thái Đã thắng, nên chỉ người có quyền “Huỷ hợp đồng đã ký” mới xoá vĩnh viễn được. " +
                $"Nhờ quản trị viên cấp quyền {WonContractDeletion.RequiredPermission}, hoặc nhờ người đã có quyền này.");
        return await StartAsync(() => plans.ForContractAsync(id, ct), EntityTypes.Contract, id,
            request, callerUserId, requireConcurrency: true, ct);
    }

    public async Task<DeletionImpactResponse?> GetSurveyImpactAsync(
        int id, int callerUserId, bool canManageAll, CancellationToken ct = default)
    {
        var plan = await plans.ForSurveyAsync(id, ct);
        if (plan is null || !await plans.CanAccessSurveyAsync(id, callerUserId, canManageAll, ct)) return null;
        await EnsureArchivedAsync<Survey>(id, ct);
        return plan.Impact;
    }

    public async Task<HardDeleteOperationResult?> DeleteSurveyAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, bool canManageAll, CancellationToken ct = default)
    {
        if (!await plans.CanAccessSurveyAsync(id, callerUserId, canManageAll, ct)) return null;
        await EnsureArchivedAsync<Survey>(id, ct);
        return await StartAsync(() => plans.ForSurveyAsync(id, ct), EntityTypes.Survey, id,
            request, callerUserId, requireConcurrency: false, ct);
    }

    public async Task<DeletionImpactResponse?> GetCapabilityImpactAsync(int id, CancellationToken ct = default)
    {
        var plan = await plans.ForCapabilityAsync(id, ct);
        if (plan is null) return null;
        await EnsureArchivedAsync<CapabilityDocument>(id, ct);
        return plan.Impact;
    }

    public async Task<HardDeleteOperationResult?> DeleteCapabilityAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default)
    {
        await EnsureArchivedAsync<CapabilityDocument>(id, ct);
        return await StartAsync(() => plans.ForCapabilityAsync(id, ct), EntityTypes.CapabilityDocument, id,
            request, callerUserId, requireConcurrency: false, ct);
    }

    public async Task<DeletionImpactResponse?> GetVendorImpactAsync(int id, CancellationToken ct = default) =>
        (await plans.ForVendorAsync(id, ct))?.Impact;

    public Task<HardDeleteOperationResult?> DeleteVendorAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default) =>
        StartAsync(() => plans.ForVendorAsync(id, ct), EntityTypes.Vendor, id,
            request, callerUserId, requireConcurrency: true, ct);

    private async Task<HardDeleteOperationResult?> StartAsync(
        Func<Task<BusinessRootHardDeletePlan?>> createPlan,
        string resourceType,
        int id,
        ConfirmDeletionRequest request,
        int callerUserId,
        bool requireConcurrency,
        CancellationToken ct)
    {
        return await DurableHardDeleteStarter.StartAsync(db, operations, createPlan, plan =>
        {
            Validate(plan.Impact, request);
            if (requireConcurrency)
                CrmConcurrency.EnsureMatches(plan.ConcurrencyToken ?? [], request.RowVersion);
            return new CreateHardDeleteOperationRequest(
                resourceType,
                id.ToString(CultureInfo.InvariantCulture),
                plan.Impact.ResourceLabel,
                plan.Impact.PlanToken,
                request.Confirmation,
                callerUserId.ToString(CultureInfo.InvariantCulture),
                plan.Items);
        }, ct);
    }

    private static void Validate(DeletionImpactResponse impact, ConfirmDeletionRequest request)
    {
        if (!string.Equals(request.PlanToken?.Trim(), impact.PlanToken, StringComparison.Ordinal))
            throw new DeletionPlanChangedException("Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
        if (!impact.CanDelete)
            throw new BusinessRootDeleteException("Không thể xoá vì còn dữ liệu liên quan cần được xử lý an toàn trước.");
        if (!string.Equals(request.Confirmation, impact.RequiredConfirmation, StringComparison.Ordinal))
            throw new BusinessRootDeleteException($"Mã xác nhận không đúng. Vui lòng nhập chính xác '{impact.RequiredConfirmation}'.");
    }
}

public sealed class BusinessRootHardDeletePlanService(
    AppDbContext db,
    IGoogleDriveSettingsStore settingsStore,
    IHardDeleteFileService files) : IBusinessRootHardDeletePlanService
{
    public async Task<BusinessRootHardDeletePlan?> ForOpportunityAsync(int id, CancellationToken ct = default)
    {
        var root = await db.Opportunities.AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new { item.Id, item.Name, item.RowVersion, item.SourceContractId, item.ArchivedAt })
            .SingleOrDefaultAsync(ct);
        if (root is null) return null;

        var activities = await db.OpportunityActivities.AsNoTracking()
            .Where(item => item.OpportunityId == id).OrderBy(item => item.Id)
            .Select(item => item.Id).ToListAsync(ct);
        var translations = await db.EntityTranslations.AsNoTracking()
            .Where(item => item.EntityType == EntityTypes.Opportunity && item.EntityId == id)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);
        var assessments = await db.OpportunityAssessments.AsNoTracking().Where(item => item.OpportunityId == id)
            .Select(item => item.Id).ToListAsync(ct);
        var quotes = await db.Quotes.AsNoTracking().Where(item => item.OpportunityId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Code }).ToListAsync(ct);
        var contracts = await db.Contracts.AsNoTracking().Where(item => item.OpportunityId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.ContractNumber }).ToListAsync(ct);
        var surveys = await db.Surveys.AsNoTracking().Where(item => item.LinkedOpportunityId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Code }).ToListAsync(ct);
        var leads = await db.Leads.AsNoTracking().Where(item => item.ConvertedOpportunityId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Name }).ToListAsync(ct);
        var tenders = await db.Tenders.AsNoTracking().Where(item => item.WonOpportunityId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Code, item.Name }).ToListAsync(ct);
        var workPackages = await db.DepartmentWorkPackages.AsNoTracking()
            .Where(item => item.SourceOpportunityId == id).OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.Code }).ToListAsync(ct);
        var approvalEmails = await db.ApprovalEmails.AsNoTracking()
            .Where(item => item.RefEntityType == "Opportunity" && item.RefEntityId == id).OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.Status }).ToListAsync(ct);

        var detail = $"/admin/opportunities/{id}";
        var items = new List<DeletionImpactItemResponse>();
        Add(items, "opportunity.continuationSource", root.SourceContractId.HasValue ? [Id(root.SourceContractId.Value)] : [],
            DeletionImpactActions.Block, null, []);
        Add(items, "opportunity.activities", activities.Select(Id).ToList(), DeletionImpactActions.Delete,
            detail, [Link(root.Name, detail)]);
        Add(items, "opportunity.translations", translations.Select(Id).ToList());
        Add(items, "opportunity.assessment", assessments.Select(Id).ToList());
        Add(items, "opportunity.quotes", quotes.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            null, quotes.Select(item => Link(item.Code, $"/admin/quotes/{item.Id}")).ToList());
        Add(items, "opportunity.contracts", contracts.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, contracts.Select(item => Link(item.ContractNumber, $"/admin/contracts/{item.Id}")).ToList());
        Add(items, "opportunity.surveys", surveys.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, surveys.Select(item => Link(item.Code, $"/admin/surveys/{item.Id}")).ToList());
        Add(items, "opportunity.convertedLeads", leads.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, leads.Select(item => Link(item.Name, $"/admin/leads/{item.Id}")).ToList());
        Add(items, "opportunity.winningTenders", tenders.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, tenders.Select(item => Link($"{item.Code} · {item.Name}", $"/admin/tenders/{item.Id}")).ToList());
        Add(items, "opportunity.workPackages", workPackages.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, workPackages.Select(item => Link(item.Code, $"/admin/work-packages/{item.Id}")).ToList());
        Add(items, "opportunity.approvalEmails", approvalEmails.Where(item => item.Status is not (ApprovalEmail.Pending or ApprovalEmail.Sending))
            .Select(item => $"{item.Id}:{item.Status}").ToList(), DeletionImpactActions.Delete);
        Add(items, "opportunity.approvalEmailsPending", approvalEmails.Where(item => item.Status is ApprovalEmail.Pending or ApprovalEmail.Sending)
            .Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block, detail, [Link(root.Name, detail)]);

        var identities = new[]
        {
            $"continuation-source:{root.SourceContractId}",
            Part("approval-emails", approvalEmails.Select(item => item.Id)),
            Part("activities", activities), Part("translations", translations),
            Part("assessments", assessments),
            Part("quotes", quotes.Select(item => item.Id)), Part("contracts", contracts.Select(item => item.Id)),
            Part("surveys", surveys.Select(item => item.Id)), Part("leads", leads.Select(item => item.Id)),
            Part("tenders", tenders.Select(item => item.Id)),
            Part("work-packages", workPackages.Select(item => item.Id)),
        };
        var plan = Plan(EntityTypes.Opportunity, id, root.Name, $"OPPORTUNITY-{id}",
            root.RowVersion, quotes.Count == 0 && root.SourceContractId is null &&
                !approvalEmails.Any(item => item.Status is ApprovalEmail.Pending or ApprovalEmail.Sending), items, identities, []);
        RecordArchiving.Stamp(plan.Impact, root.ArchivedAt, "");
        return plan;
    }

    public async Task<BusinessRootHardDeletePlan?> ForVendorAsync(int id, CancellationToken ct = default)
    {
        var root = await db.Vendors.AsNoTracking().Where(item => item.Id == id)
            .Select(item => new { item.Id, item.VendorCode, item.CompanyName, item.CapabilityFileUrl, item.DriveFolder, item.RowVersion })
            .SingleOrDefaultAsync(ct);
        if (root is null) return null;

        var rfqs = await db.RfqInvitations.AsNoTracking().Where(item => item.VendorId == id)
            .Select(item => item.RfqId).Distinct().OrderBy(item => item).ToListAsync(ct);
        var contracts = await db.Contracts.AsNoTracking().Where(item => item.VendorId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.ContractNumber }).ToListAsync(ct);
        var ratings = await db.VendorRatings.AsNoTracking().Where(item => item.VendorId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.ContractId }).ToListAsync(ct);
        var payments = await db.PaymentRequests.AsNoTracking().Where(item => item.VendorId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Code }).ToListAsync(ct);
        var scheduleTasks = await db.DesignScheduleTasks.AsNoTracking().Where(item => item.VendorId == id)
            .OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.OperationalProjectId, item.Name }).ToListAsync(ct);
        var offers = await db.ProcurementInputPriceOffers.AsNoTracking().Where(item => item.VendorId == id)
            .OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.WorkPackageId, item.SupplierReference }).ToListAsync(ct);

        var approvals = await db.VendorApprovalEvents.AsNoTracking().Where(item => item.VendorId == id)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);

        var localPaths = new List<string>();
        var fileBlockers = new List<string>();
        var externalLinks = new List<string>();
        if (!string.IsNullOrWhiteSpace(root.CapabilityFileUrl) && root.CapabilityFileUrl.StartsWith("/", StringComparison.Ordinal))
        {
            try
            {
                var path = files.ValidateManagedPath(root.CapabilityFileUrl);
                if (!path.StartsWith("/files/business-documents/vendors/", StringComparison.Ordinal)) fileBlockers.Add($"outside-root:{path}");
                else localPaths.Add(path);
            }
            catch (HardDeleteFileException)
            {
                fileBlockers.Add($"invalid:{root.CapabilityFileUrl}");
            }
        }
        else if (!string.IsNullOrWhiteSpace(root.CapabilityFileUrl)) externalLinks.Add(root.CapabilityFileUrl);
        if (!string.IsNullOrWhiteSpace(root.DriveFolder)) externalLinks.Add(root.DriveFolder);
        var sharedPaths = await db.Vendors.AsNoTracking()
            .Where(item => item.Id != id && item.CapabilityFileUrl != null && localPaths.Contains(item.CapabilityFileUrl))
            .Select(item => item.CapabilityFileUrl!).Distinct().OrderBy(path => path).ToListAsync(ct);
        fileBlockers.AddRange(sharedPaths.Select(path => $"shared:{path}"));
        localPaths = localPaths.Except(sharedPaths, StringComparer.Ordinal).ToList();

        var detail = $"/admin/vendors/{id}";
        var items = new List<DeletionImpactItemResponse>();
        Add(items, "vendor.rfqs", rfqs.Select(Id).ToList(), DeletionImpactActions.Block,
            "/admin/procurement-control/rfqs", [Link(root.CompanyName, detail)]);
        Add(items, "vendor.contracts", contracts.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            "/admin/contracts", contracts.Select(item => Link(item.ContractNumber, $"/admin/contracts/{item.Id}")).ToList());
        Add(items, "vendor.ratings", ratings.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            "/admin/procurement-control", [Link(root.CompanyName, detail)]);
        Add(items, "vendor.paymentRequests", payments.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            "/admin/finance-control", payments.Select(item => Link(item.Code, "/admin/finance-control")).ToList());
        Add(items, "vendor.scheduleTasks", scheduleTasks.Select(item => Id(item.Id)).ToList(),
            DeletionImpactActions.Block, "/admin/operational-projects",
            scheduleTasks.Select(item => Link(item.Name, $"/admin/operational-projects/{item.OperationalProjectId}")).ToList());
        Add(items, "vendor.inputPriceOffers", offers.Select(item => Id(item.Id)).ToList(),
            DeletionImpactActions.Block, "/admin/work-packages",
            offers.Select(item => Link(item.SupplierReference, $"/admin/work-packages/{item.WorkPackageId}")).ToList());
        Add(items, "vendor.approvalEvents", approvals.Select(Id).ToList(), DeletionImpactActions.Delete, detail,
            [Link(root.CompanyName, detail)]);
        Add(items, "vendor.capabilityFile", localPaths, DeletionImpactActions.Delete, detail, [Link(root.CompanyName, detail)]);
        Add(items, "vendor.externalLinks", externalLinks.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            DeletionImpactActions.Unlink, detail, [Link(root.CompanyName, detail)]);
        Add(items, "vendor.fileBlockers", fileBlockers, DeletionImpactActions.Block, detail, [Link(root.CompanyName, detail)]);

        var identities = new[]
        {
            Part("rfqs", rfqs), Part("contracts", contracts.Select(item => item.Id)), Part("ratings", ratings.Select(item => item.Id)),
            Part("payments", payments.Select(item => item.Id)), Part("paths", localPaths), Part("external-links", externalLinks),
            Part("file-blockers", fileBlockers), Part("schedule-tasks", scheduleTasks.Select(item => item.Id)),
            Part("offers", offers.Select(item => item.Id)), Part("approvals", approvals),
        };
        var definitions = localPaths.Select((path, index) =>
            new HardDeleteItemDefinition(HardDeleteItemKind.LocalFile, path, index)).ToList();
        return Plan(EntityTypes.Vendor, id, $"{root.VendorCode} · {root.CompanyName}", root.VendorCode,
            root.RowVersion, rfqs.Count == 0 && contracts.Count == 0 && ratings.Count == 0 && payments.Count == 0 && fileBlockers.Count == 0 &&
                scheduleTasks.Count == 0 && offers.Count == 0,
            items, identities, definitions);
    }

    public async Task<BusinessRootHardDeletePlan?> ForContractAsync(int id, CancellationToken ct = default)
    {
        var root = await db.Contracts.AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id,
                item.ContractNumber,
                item.RowVersion,
                item.OpportunityId,
                item.QuoteId,
                item.CustomerId,
                item.Status,
                item.SignedDate,
                item.OperationalProjectId,
            }).SingleOrDefaultAsync(ct);
        if (root is null) return null;
        var rfqs = (await db.Rfqs.AsNoTracking().Where(item => item.ContractId == id)
                .Select(item => item.Id).ToListAsync(ct))
            .Concat(await db.RfqAwards.AsNoTracking().Where(item => item.ContractId == id)
                .Select(item => item.RfqId).ToListAsync(ct))
            .Distinct().OrderBy(item => item).ToList();
        var driveOptions = await settingsStore.GetRuntimeAsync(ct);

        var milestones = await db.ContractPaymentMilestones.AsNoTracking()
            .Where(item => item.ContractId == id).OrderBy(item => item.Id)
            .Select(item => item.Id).ToListAsync(ct);
        var paymentDemands = await db.PaymentDemandDocuments.AsNoTracking()
            .Where(item => item.Milestone.ContractId == id).OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.SentDate }).ToListAsync(ct);
        // A document sent to the customer is a record to keep (ISO TQT: up to 10 years).
        var sentDemands = paymentDemands.Where(item => item.SentDate != null).Select(item => item.Id).ToList();
        var unsentDemands = paymentDemands.Where(item => item.SentDate == null).Select(item => item.Id).ToList();
        var careActivities = await db.ContractCareActivities.AsNoTracking()
            .Where(item => item.ContractId == id).OrderBy(item => item.Id)
            .Select(item => item.Id).ToListAsync(ct);
        var reminders = await db.ContractReminders.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Status }).ToListAsync(ct);
        var approvalEmails = await db.ApprovalEmails.AsNoTracking()
            .Where(item => item.RefEntityType == "Contract" && item.RefEntityId == id ||
                item.RefEntityType == "ContractAppendix" &&
                db.ContractAppendices.Any(appendix => appendix.Id == item.RefEntityId && appendix.ContractId == id))
            .OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.Status }).ToListAsync(ct);
        var attachments = await db.ContractAttachments.AsNoTracking()
            .Where(item => item.ContractId == id).OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.FilePath, item.OriginalFileName }).ToListAsync(ct);
        var appendices = await db.ContractAppendices.AsNoTracking()
            .Where(item => item.ContractId == id).OrderBy(item => item.Id).ToListAsync(ct);
        var appendixFiles = appendices.SelectMany(item => ContractAppendixService.StoredFiles(item)
            .Select(file => new { item.Id, file.FilePath })).ToList();
        var projects = await db.DesignProjects.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.ProjectCode, item.Name }).ToListAsync(ct);
        var procurementLines = await db.ContractLines.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.ProjectBoqLine.ItemCode }).ToListAsync(ct);
        var vendorRatings = await db.VendorRatings.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);
        // Fine events retain the payment even after a revision moves it to another contract.
        var payments = await db.PaymentRequests.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => new
            {
                item.Id,
                item.Code,
                Committed = item.Status == PaymentRequestStatus.Approved || item.Status == PaymentRequestStatus.Paid ||
                    item.Status == PaymentRequestStatus.Reversed || item.FineAllocations.Any() ||
                    db.PaymentBatchItems.Any(line => line.PaymentRequestId == item.Id),
            }).ToListAsync(ct);
        var openPayments = payments.Where(item => !item.Committed).ToList();
        var committedPayments = payments.Where(item => item.Committed).ToList();
        var openPaymentIds = openPayments.Select(item => (long)item.Id).ToList();
        var paymentDocuments = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.SourceEntityType == nameof(PaymentRequestAttachment) && item.SourceRecordId.HasValue &&
                openPaymentIds.Contains(item.SourceRecordId.Value))
            .OrderBy(item => item.Id).ToListAsync(ct);
        var hseFines = await db.HseFines.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.HseViolation.Code }).ToListAsync(ct);
        // Money received is history: even a reversed receipt keeps the contract.
        var receipts = await db.ContractReceipts.AsNoTracking().Where(item => item.Milestone.ContractId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Reference }).ToListAsync(ct);
        var boqRevisions = await db.ProjectBoqRevisions.AsNoTracking().Where(item =>
                item.SourceContractAppendixId.HasValue && item.SourceContractAppendix!.ContractId == id)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);
        // The contract's own BOQ goes back to the approved tender BOQ, as when the contract is cancelled.
        var contractBoqs = await db.ProjectBoqRevisions.AsNoTracking().Where(item =>
                item.UpstreamContractId == id && item.SourceContractAppendixId == null)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);
        var workPackages = await db.DepartmentWorkPackages.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.Code }).ToListAsync(ct);
        var continuationContracts = await db.Contracts.AsNoTracking().Where(x => x.SourceContractId == id ||
            db.Contracts.Any(source => source.Id == id && source.SourceContractId == x.Id))
            .OrderBy(x => x.Id).Select(x => x.Id).ToListAsync(ct);
        var continuationOpportunities = await db.Opportunities.AsNoTracking().Where(x => x.SourceContractId == id)
            .OrderBy(x => x.Id).Select(x => x.Id).ToListAsync(ct);
        var legalActivations = await db.ContractLegalActivations.AsNoTracking().Where(item => item.ContractId == id)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);

        var attachmentIds = attachments.Select(item => (long)item.Id).ToList();
        var appendixIds = appendices.Select(item => (long)item.Id).ToList();
        var sourcePaths = attachments.Select(item => item.FilePath)
            .Concat(appendixFiles.Select(item => item.FilePath))
            .Distinct(StringComparer.Ordinal).ToList();
        var sidecars = await db.ProjectDocuments.AsNoTracking()
            .Where(item => sourcePaths.Contains(item.LocalPath) ||
                root.OperationalProjectId.HasValue && item.OperationalProjectId == root.OperationalProjectId.Value &&
                item.SourceRecordId.HasValue && (attachmentIds.Contains(item.SourceRecordId.Value) || appendixIds.Contains(item.SourceRecordId.Value)) ||
                item.SourceModule == ProjectDocumentSourceModule.Crm && item.SourceSlot == "file" &&
                item.SourceRecordId.HasValue &&
                (item.SourceEntityType == nameof(ContractAttachment) && attachmentIds.Contains(item.SourceRecordId.Value) ||
                 item.SourceEntityType == nameof(ContractAppendix) && appendixIds.Contains(item.SourceRecordId.Value)))
            .OrderBy(item => item.Id).ToListAsync(ct);

        var pathEntries = attachments.Select(item => new { item.Id, item.FilePath })
            .Concat(appendixFiles).ToList();
        var localPaths = new List<string>();
        var blockers = new List<string>();
        foreach (var entry in pathEntries)
        {
            try
            {
                var path = files.ValidateManagedPath(entry.FilePath);
                if (!path.StartsWith("/files/contracts/", StringComparison.Ordinal)) blockers.Add($"outside-root:{entry.Id}:{path}");
                else localPaths.Add(path);
            }
            catch (HardDeleteFileException)
            {
                blockers.Add($"invalid:{entry.Id}:{entry.FilePath}");
            }
        }
        foreach (var document in paymentDocuments)
        {
            if (document.DriveFileId is not null || document.SyncStatus == ProjectDocumentSyncStatus.Processing)
            {
                blockers.Add($"payment-document:{document.Id}");
                continue;
            }
            if (string.IsNullOrWhiteSpace(document.LocalPath)) continue;
            try
            {
                var path = files.ValidateManagedPath(document.LocalPath);
                if (!path.StartsWith($"{ProjectDocumentStorageService.ManagedPrefix}/{document.OperationalProjectId}/", StringComparison.Ordinal))
                    blockers.Add($"payment-document:{document.Id}");
                else localPaths.Add(path);
            }
            catch (HardDeleteFileException)
            {
                blockers.Add($"payment-document:{document.Id}");
            }
        }
        localPaths = localPaths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var sharedPaths = await ContractAppendixService.SharedFilePathsAsync(
            db.ContractAppendices.Where(item => item.ContractId != id),
            db.ContractAttachments.Where(item => item.ContractId != id), localPaths, ct);
        blockers.AddRange(sharedPaths.Select(path => $"shared:{path}"));
        localPaths = localPaths.Except(sharedPaths, StringComparer.OrdinalIgnoreCase).ToList();

        var attachmentPaths = attachments.ToLookup(item => (long)item.Id, item => item.FilePath);
        var appendixPaths = appendixFiles.ToLookup(item => (long)item.Id, item => item.FilePath);
        var candidateDriveIds = sidecars.Where(item => !string.IsNullOrWhiteSpace(item.DriveFileId))
            .Select(item => item.DriveFileId!).Distinct(StringComparer.Ordinal).ToList();
        var matchingDriveIds = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.DriveFileId != null && candidateDriveIds.Contains(item.DriveFileId))
            .Select(item => item.DriveFileId!).ToListAsync(ct);
        var duplicateDriveIds = matchingDriveIds.GroupBy(item => item, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var sidecarIdentifiers = new List<string>();
        var sidecarBlockers = new List<string>();
        var driveIdentifiers = new List<string>();
        var driveDefinitions = new List<HardDeleteItemDefinition>();
        var sidecarIds = sidecars.Select(x => x.Id).ToList();
        var supplyEvidenceIds = await db.ConstructionResourceRequests.AsNoTracking()
            .Where(x => x.SupplyDocumentId.HasValue && sidecarIds.Contains(x.SupplyDocumentId.Value))
            .Select(x => x.SupplyDocumentId!.Value).ToListAsync(ct);
        foreach (var sidecar in sidecars)
        {
            var identity = SidecarIdentity(sidecar);
            if (!IsSafeContractSidecar(sidecar, attachmentPaths, appendixPaths,
                    root.OperationalProjectId, driveOptions.InstanceId) ||
                sidecar.DriveFileId is not null && duplicateDriveIds.Contains(sidecar.DriveFileId) || supplyEvidenceIds.Contains(sidecar.Id))
            {
                sidecarBlockers.Add(identity);
                continue;
            }

            sidecarIdentifiers.Add(identity);
            // A file that never reached Drive has nothing there to delete.
            if (sidecar.SyncStatus == ProjectDocumentSyncStatus.Deleted ||
                string.IsNullOrWhiteSpace(sidecar.DriveFileId)) continue;
            driveIdentifiers.Add(sidecar.DriveFileId);
            if (driveOptions.DeleteDriveFilesOnWebDelete)
            {
                driveDefinitions.Add(new HardDeleteItemDefinition(
                    HardDeleteItemKind.DriveFile,
                    sidecar.DriveFileId!,
                    localPaths.Count + driveDefinitions.Count,
                    new Dictionary<string, string>
                    {
                        ["niconInstance"] = driveOptions.InstanceId,
                        ["niconReplicaKey"] = $"project-document:{sidecar.Id}",
                        ["niconGeneration"] = sidecar.Generation.ToString(CultureInfo.InvariantCulture),
                    },
                    sidecar.DriveFolderId));
            }
        }
        sidecarIdentifiers.Sort(StringComparer.Ordinal);
        sidecarBlockers.Sort(StringComparer.Ordinal);
        driveIdentifiers.Sort(StringComparer.Ordinal);

        var wonOpportunities = new List<(int Id, string Name)>();
        if (root.OpportunityId.HasValue && root.SignedDate.HasValue &&
            root.Status is not ContractStatus.Draft and not ContractStatus.Cancelled)
        {
            var opportunity = await db.Opportunities.AsNoTracking()
                .Where(item => item.Id == root.OpportunityId.Value && item.Stage == OpportunityStage.Won && item.CustomerId == root.CustomerId)
                .Select(item => new { item.Id, item.Name }).SingleOrDefaultAsync(ct);
            if (opportunity is not null && !await db.Contracts.AsNoTracking().AnyAsync(item =>
                    item.Id != id && item.OpportunityId == opportunity.Id && item.CustomerId == root.CustomerId &&
                    item.SignedDate.HasValue && item.Status != ContractStatus.Draft && item.Status != ContractStatus.Cancelled, ct))
                wonOpportunities.Add((opportunity.Id, opportunity.Name));
        }

        var reopenedQuote = root.QuoteId.HasValue && root.SignedDate.HasValue &&
            root.Status is not (ContractStatus.Draft or ContractStatus.Cancelled)
            ? await OpportunityClosureInvariantService.QuotesToReopen(db, id, root.QuoteId).AsNoTracking()
                .Select(quote => new { quote.Id, quote.Code, quote.RowVersion }).SingleOrDefaultAsync(ct)
            : null;

        var archivedCustomerReopen = wonOpportunities.Count > 0 && await db.Customers
            .AnyAsync(x => x.Id == root.CustomerId && x.ArchivedAt != null, ct);
        var detail = $"/admin/contracts/{id}";
        var constructionResources = await db.ConstructionResourceRequests.AsNoTracking()
            .Where(x => x.ProcurementContractId == id || x.HandoffEvents.Any(e => e.ContractId == id || e.PreviousContractId == id))
            .OrderBy(x => x.Id).Select(x => new { x.Id, x.Code }).ToListAsync(ct);
        var items = new List<DeletionImpactItemResponse>();
        Add(items, "contract.constructionResources", constructionResources.Select(x => Id(x.Id)).ToList(),
            DeletionImpactActions.Block, detail, constructionResources.Select(x => Link(x.Code, detail)).ToList());
        Add(items, "contract.rfqs", rfqs.Select(Id).ToList(), DeletionImpactActions.Block,
            "/admin/procurement-control/rfqs", [Link(root.ContractNumber, detail)]);
        Add(items, "contract.paymentMilestones", milestones.Select(Id).ToList(), DeletionImpactActions.Delete, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.reminders", reminders.Where(item => item.Status != "Sending")
            .Select(item => $"{item.Id}:{item.Status}").ToList(), DeletionImpactActions.Delete);
        Add(items, "contract.remindersSending", reminders.Where(item => item.Status == "Sending")
            .Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block);
        Add(items, "contract.approvalEmails", approvalEmails.Where(item => item.Status is not (ApprovalEmail.Pending or ApprovalEmail.Sending))
            .Select(item => $"{item.Id}:{item.Status}").ToList(), DeletionImpactActions.Delete);
        Add(items, "contract.approvalEmailsPending", approvalEmails.Where(item => item.Status is ApprovalEmail.Pending or ApprovalEmail.Sending)
            .Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.careActivities", careActivities.Select(Id).ToList(), DeletionImpactActions.Delete,
            detail + "?tab=care", [Link(root.ContractNumber, detail + "?tab=care")]);
        Add(items, "contract.attachments", attachments.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Delete, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.appendices", appendices.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Delete, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.localFiles", localPaths, DeletionImpactActions.Delete, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.paymentDemands", unsentDemands.Select(Id).ToList(), DeletionImpactActions.Delete, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.sentPaymentDemands", sentDemands.Select(Id).ToList(), DeletionImpactActions.Block, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.fileBlockers", blockers, DeletionImpactActions.Block, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.driveFiles", driveIdentifiers,
            driveOptions.DeleteDriveFilesOnWebDelete ? DeletionImpactActions.Delete : DeletionImpactActions.Unlink,
            detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.projectDocumentSidecars", sidecarIdentifiers, DeletionImpactActions.Unlink, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.projectDocumentSidecarBlockers", sidecarBlockers, DeletionImpactActions.Block, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.designProjects", projects.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, projects.Select(item => Link($"{item.ProjectCode} · {item.Name}", $"/admin/design-projects/{item.Id}")).ToList());
        Add(items, "contract.procurementLines", procurementLines.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            detail, procurementLines.Select(item => Link(item.ItemCode, detail)).ToList());
        Add(items, "contract.vendorRatings", vendorRatings.Select(Id).ToList(), DeletionImpactActions.Block,
            detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.financePaymentDocuments", paymentDocuments.Select(item => Id(item.Id)).ToList(),
            DeletionImpactActions.Delete, detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.financeOpenPayments", openPayments.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Delete,
            detail, openPayments.Select(item => Link(item.Code, "/admin/finance-control")).ToList());
        Add(items, "contract.financeCommittedPayments", committedPayments.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            "/admin/finance-control", committedPayments.Select(item => Link(item.Code, "/admin/finance-control")).ToList());
        Add(items, "construction.hseFines", hseFines.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            detail, hseFines.Select(item => Link(item.Code, detail)).ToList());
        Add(items, "contract.receipts", receipts.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            detail, receipts.Select(item => Link(item.Reference, detail)).ToList());
        Add(items, "contract.boqRevisions", boqRevisions.Select(Id).ToList(), DeletionImpactActions.Block,
            detail, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.boqReleased", contractBoqs.Select(Id).ToList(), DeletionImpactActions.Unlink,
            null, [Link(root.ContractNumber, detail)]);
        Add(items, "contract.archivedCustomerReopen",
            archivedCustomerReopen ? wonOpportunities.Select(item => Id(item.Id)).ToList() : [],
            DeletionImpactActions.Block);
        Add(items, "contract.wonOpportunityLosesContract", wonOpportunities.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, wonOpportunities.Select(item => Link(item.Name, $"/admin/opportunities/{item.Id}")).ToList());
        if (reopenedQuote is not null)
            Add(items, "contract.quoteReopens", [Id(reopenedQuote.Id)], DeletionImpactActions.Unlink,
                null, [Link(reopenedQuote.Code, $"/admin/quotes/{reopenedQuote.Id}")]);
        Add(items, "contract.workPackages", workPackages.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Unlink,
            null, workPackages.Select(item => Link(item.Code, $"/admin/work-packages/{item.Id}")).ToList());
        Add(items, "contract.legalActivations", legalActivations.Select(Id).ToList(), DeletionImpactActions.Delete,
            detail, [Link(root.ContractNumber, detail)]);

        Add(items, "contract.continuationContracts", continuationContracts.Select(Id).ToList(), DeletionImpactActions.Block,
            null, []);
        Add(items, "contract.continuationOpportunities", continuationOpportunities.Select(Id).ToList(), DeletionImpactActions.Block,
            null, []);
        var identities = new[]
        {
            Part("continuation-contracts", continuationContracts), Part("continuation-opportunities", continuationOpportunities),
            Part("milestones", milestones), Part("payment-demands", unsentDemands), Part("sent-payment-demands", sentDemands), Part("attachments", attachments.Select(item => item.Id)),
            Part("care-activities", careActivities),
            Part("reminders", reminders),
            Part("approval-emails", approvalEmails),
            Part("appendices", appendices.Select(item => item.Id)), Part("paths", localPaths),
            Part("file-blockers", blockers), Part("projects", projects.Select(item => item.Id)),
            Part("lifecycle", wonOpportunities.Select(item => item.Id)), $"drive-instance:{driveOptions.InstanceId}",
            $"drive-delete-from-web:{driveOptions.DeleteDriveFilesOnWebDelete}",
            Part("drive-files", driveIdentifiers), Part("sidecars", sidecarIdentifiers),
            Part("sidecar-blockers", sidecarBlockers),
            Part("procurement-lines", procurementLines.Select(item => item.Id)),
            Part("rfqs", rfqs), Part("vendor-ratings", vendorRatings), Part("finance-open-payments", openPayments.Select(item => item.Id)),
            Part("finance-committed-payments", committedPayments.Select(item => item.Id)), Part("receipts", receipts.Select(item => item.Id)), Part("boq-revisions", boqRevisions), Part("contract-boqs", contractBoqs),
            Part("work-packages", workPackages.Select(item => item.Id)),
            Part("legal-activations", legalActivations),
            Part("construction-resources", constructionResources.Select(x => x.Id)),
        };
        if (paymentDocuments.Count != 0)
            identities = [.. identities, Part("payment-documents", paymentDocuments.Select(SidecarIdentity))];
        if (hseFines.Count != 0) identities = [.. identities, Part("hse-fines", hseFines.Select(item => item.Id))];
        if (reopenedQuote is not null)
            identities = [.. identities, $"quote-reopen:{reopenedQuote.Id}:{CrmConcurrency.Encode(reopenedQuote.RowVersion)}"];
        if (archivedCustomerReopen) identities = [.. identities, "customer-archived"];
        var definitions = localPaths.Select((path, index) =>
                new HardDeleteItemDefinition(HardDeleteItemKind.LocalFile, path, index))
            .Concat(driveDefinitions).ToList();
        return Plan(EntityTypes.Contract, id, root.ContractNumber, root.ContractNumber,
            root.RowVersion, !archivedCustomerReopen && hseFines.Count == 0 && rfqs.Count == 0 && blockers.Count == 0 && sidecarBlockers.Count == 0 &&
                procurementLines.Count == 0 && vendorRatings.Count == 0 && committedPayments.Count == 0 && receipts.Count == 0 && boqRevisions.Count == 0 && constructionResources.Count == 0 && sentDemands.Count == 0 &&
                !reminders.Any(item => item.Status == "Sending") &&
                !approvalEmails.Any(item => item.Status is ApprovalEmail.Pending or ApprovalEmail.Sending) && continuationContracts.Count == 0 && continuationOpportunities.Count == 0,
            items, identities, definitions);
    }

    public async Task<BusinessRootHardDeletePlan?> ForSurveyAsync(int id, CancellationToken ct = default)
    {
        var root = await db.Surveys.AsNoTracking().Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id,
                item.Code,
                item.DriveFolderId,
                item.OperationalProjectId,
                item.ArchivedAt,
                item.Status,
                item.LinkedOpportunityId,
            }).SingleOrDefaultAsync(ct);
        if (root is null) return null;
        var media = await db.SurveyMedia.AsNoTracking().Where(item => item.SurveyId == id)
            .OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.OriginalFileName, item.RelativePath, item.SyncStatus })
            .ToListAsync(ct);
        var mediaIds = media.Select(item => item.Id).ToList();
        var mediaDocuments = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.SourceEntityType == EntityTypes.SurveyMedia && item.SourceRecordId.HasValue &&
                mediaIds.Contains(item.SourceRecordId.Value))
            .Select(item => new { item.Id, MediaId = item.SourceRecordId!.Value, item.SyncStatus }).ToListAsync(ct);
        // shortcut: one evidence check per file, add a batch check if surveys reach hundreds of files.
        var evidenceDocumentIds = new HashSet<long>();
        foreach (var document in mediaDocuments)
            if (await ProjectDocumentService.IsDeletionEvidenceAsync(db, root.OperationalProjectId, document.Id, ct))
                evidenceDocumentIds.Add(document.Id);
        var syncingMediaIds = mediaDocuments.Where(item => item.SyncStatus == ProjectDocumentSyncStatus.Processing)
            .Select(item => item.MediaId).ToHashSet();
        var evidenceMediaIds = mediaDocuments.Where(item => evidenceDocumentIds.Contains(item.Id))
            .Select(item => item.MediaId).ToHashSet();
        // The files go with the survey. One that is syncing, construction evidence, outside the managed roots
        // or used elsewhere stays and blocks.
        var definitions = new List<HardDeleteItemDefinition>();
        var blockedMedia = new List<(long Id, string FileName)>();
        foreach (var item in media)
        {
            var path = files.TryValidateManagedPath(item.RelativePath);
            if (path is null || item.SyncStatus == SurveyMediaSyncStatus.Processing ||
                syncingMediaIds.Contains(item.Id) || evidenceMediaIds.Contains(item.Id) ||
                await db.SurveyMedia.AsNoTracking().AnyAsync(other =>
                    other.SurveyId != id && other.RelativePath == item.RelativePath, ct) ||
                await db.ProjectDocuments.AsNoTracking().AnyAsync(document => document.LocalPath == path &&
                    !(document.SourceEntityType == EntityTypes.SurveyMedia && document.SourceRecordId.HasValue &&
                        mediaIds.Contains(document.SourceRecordId.Value)), ct))
            {
                blockedMedia.Add((item.Id, item.OriginalFileName));
                continue;
            }
            definitions.AddLocalFile(path);
        }
        var deletableMedia = media.Where(item => blockedMedia.All(blocked => blocked.Id != item.Id)).ToList();
        var checklist = await db.SurveyChecklistResults.AsNoTracking().Where(item => item.SurveyId == id)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);
        var conditions = await db.SurveySiteConditions.AsNoTracking().Where(item => item.SurveyId == id)
            .OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);
        var detail = $"/admin/surveys/{id}";
        var items = new List<DeletionImpactItemResponse>();
        Add(items, "survey.checklistResults", checklist.Select(Id).ToList(), DeletionImpactActions.Delete, detail, [Link(root.Code, detail)]);
        Add(items, "survey.siteConditions", conditions.Select(Id).ToList(), DeletionImpactActions.Delete, detail, [Link(root.Code, detail)]);
        Add(items, "survey.mediaFiles", deletableMedia.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Delete, detail,
            [Link(root.Code, detail)]);
        Add(items, "survey.mediaBlocked", blockedMedia.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block, detail,
            blockedMedia.Select(item => Link(item.FileName, $"{detail}?mediaId={item.Id}")).ToList());
        var folders = string.IsNullOrWhiteSpace(root.DriveFolderId) ? new List<string>() : ["drive-folder"];
        Add(items, "survey.driveFolder", folders, DeletionImpactActions.Unlink, detail, [Link(root.Code, detail)]);
        // A completed survey is the evidence an approved Gate 1 was judged on (002-crm-sales FR-052).
        var gateEvidence = root.Status == SurveyStatus.Completed && await db.OpportunityAssessments.AsNoTracking()
            .AnyAsync(item => item.OpportunityId == root.LinkedOpportunityId &&
                item.Status == OpportunityAssessmentStatus.Approved, ct);
        if (gateEvidence)
        {
            var opportunity = $"/admin/opportunities/{root.LinkedOpportunityId}";
            Add(items, "survey.gateEvidence", [Id(root.LinkedOpportunityId!.Value)], DeletionImpactActions.Block,
                opportunity, [Link(root.Code, opportunity)]);
        }
        var identities = new[]
        {
            $"gate-evidence:{gateEvidence}",
            Part("media", media.Select(item => $"{item.Id}:{item.RelativePath}:{item.SyncStatus}")),
            Part("checklist", checklist), Part("conditions", conditions),
            $"folder:{root.DriveFolderId ?? "none"}",
        };
        var plan = Plan(EntityTypes.Survey, id, root.Code, root.Code, null,
            blockedMedia.Count == 0 && !gateEvidence, items, identities, definitions);
        RecordArchiving.Stamp(plan.Impact, root.ArchivedAt, "");
        return plan;
    }

    public async Task<BusinessRootHardDeletePlan?> ForCapabilityAsync(int id, CancellationToken ct = default)
    {
        var root = await db.CapabilityDocuments.AsNoTracking().Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.FilePath,
                item.ArchivedAt,
                IsSeeded = item.Description != null && item.Description.StartsWith("[SAMPLE_CAP]"),
            }).SingleOrDefaultAsync(ct);
        if (root is null) return null;
        var versions = await db.CapabilityDocumentVersions.AsNoTracking().Where(item => item.CapabilityDocumentId == id)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.FilePath }).ToListAsync(ct);
        var rawPaths = versions.Select(item => item.FilePath).Append(root.FilePath).Distinct(StringComparer.Ordinal).ToList();
        var localPaths = new List<string>();
        var fileBlockers = new List<string>();
        foreach (var rawPath in rawPaths)
        {
            try
            {
                var path = files.ValidateManagedPath(rawPath);
                if (!path.StartsWith("/files/capability/", StringComparison.Ordinal)) fileBlockers.Add($"outside-root:{path}");
                else localPaths.Add(path);
            }
            catch (HardDeleteFileException)
            {
                fileBlockers.Add($"invalid:{rawPath}");
            }
        }
        localPaths = localPaths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var sharedPaths = await db.CapabilityDocuments.AsNoTracking()
            .Where(item => item.Id != id && localPaths.Contains(item.FilePath)).Select(item => item.FilePath)
            .Concat(db.CapabilityDocumentVersions.AsNoTracking()
                .Where(item => item.CapabilityDocumentId != id && localPaths.Contains(item.FilePath))
                .Select(item => item.FilePath))
            .Distinct().OrderBy(path => path).ToListAsync(ct);
        fileBlockers.AddRange(sharedPaths.Select(path => $"shared:{path}"));
        localPaths = localPaths.Except(sharedPaths, StringComparer.Ordinal).ToList();
        var currentTenderReferences = await db.TenderChecklistItems.AsNoTracking()
            .Where(item => item.CapabilityDocumentId == id || item.FilePath != null && rawPaths.Contains(item.FilePath))
            .OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.TenderId, item.Tender.Code, item.Tender.Name }).ToListAsync(ct);
        var historicalTenderReferences = await db.TenderChecklistEvidence.AsNoTracking()
            .Where(item => item.CapabilityDocumentId == id || rawPaths.Contains(item.FilePath))
            .OrderBy(item => item.Id)
            .Select(item => new
            {
                Id = item.ChecklistItemId,
                item.ChecklistItem.TenderId,
                item.ChecklistItem.Tender.Code,
                item.ChecklistItem.Tender.Name,
            }).ToListAsync(ct);
        var submittedReferences = await db.TenderSubmissionItems.AsNoTracking()
            .Where(item => item.CapabilityDocumentId == id || item.FilePath != null && rawPaths.Contains(item.FilePath))
            .Select(item => new
            {
                Id = item.ChecklistItemId,
                item.TenderSubmission.TenderId,
                item.TenderSubmission.Tender.Code,
                item.TenderSubmission.Tender.Name,
            }).ToListAsync(ct);
        var tenderReferences = currentTenderReferences.Concat(historicalTenderReferences).Concat(submittedReferences)
            .GroupBy(item => new { item.Id, item.TenderId, item.Code, item.Name })
            .Select(group => group.Key)
            .OrderBy(item => item.Id)
            .ToList();
        fileBlockers = fileBlockers.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        var detail = $"/admin/capability-documents?documentId={id}";
        var items = new List<DeletionImpactItemResponse>();
        Add(items, "capability.versions", versions.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Delete, detail, [Link(root.Name, detail)]);
        Add(items, "capability.localFiles", localPaths, DeletionImpactActions.Delete, detail, [Link(root.Name, detail)]);
        Add(items, "capability.fileBlockers", fileBlockers, DeletionImpactActions.Block, detail, [Link(root.Name, detail)]);
        Add(items, "capability.tenderReferences", tenderReferences.Select(item => Id(item.Id)).ToList(), DeletionImpactActions.Block,
            null, tenderReferences.Select(item => Link($"{item.Code} · {item.Name}", $"/admin/tenders/{item.TenderId}")).ToList());
        var identities = new[]
        {
            Part("versions", versions.Select(item => item.Id)), Part("paths", localPaths),
            Part("file-blockers", fileBlockers), Part("tenders", tenderReferences.Select(item => item.Id)),
            $"seeded:{root.IsSeeded}",
        };
        var definitions = localPaths.Select((path, index) =>
                new HardDeleteItemDefinition(HardDeleteItemKind.LocalFile, path, index)).ToList();
        var plan = Plan(EntityTypes.CapabilityDocument, id, root.Name, $"CAPABILITY-{id}", null,
            fileBlockers.Count == 0 && tenderReferences.Count == 0, items, identities, definitions);
        RecordArchiving.Stamp(plan.Impact, root.ArchivedAt, "");
        return plan;
    }

    private static BusinessRootHardDeletePlan Plan(
        string resourceType,
        int id,
        string label,
        string confirmation,
        byte[]? concurrencyToken,
        bool canDelete,
        List<DeletionImpactItemResponse> items,
        IEnumerable<string> identities,
        IReadOnlyList<HardDeleteItemDefinition> externalItems)
    {
        var concurrency = concurrencyToken is null ? string.Empty : CrmConcurrency.Encode(concurrencyToken);
        var source = string.Join('|', new[] { $"root:{id}:{label}:{concurrency}" }.Concat(identities));
        var token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{resourceType}:{source}"))).ToLowerInvariant();
        var definitions = externalItems.Append(new HardDeleteItemDefinition(
            HardDeleteItemKind.DatabaseAggregate, $"delete-{resourceType.ToLowerInvariant()}-aggregate", externalItems.Count)).ToList();
        return new BusinessRootHardDeletePlan(new DeletionImpactResponse
        {
            ResourceType = resourceType,
            ResourceId = id,
            ResourceLabel = label,
            RequiredConfirmation = confirmation,
            PlanToken = token,
            CanDelete = canDelete,
            TotalAffected = 1 + items.Sum(item => item.Count),
            Items = items,
        }, definitions)
        {
            ConcurrencyToken = concurrencyToken?.ToArray(),
        };
    }

    public Task<bool> CanAccessOpportunityAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default) =>
        db.Opportunities.AsNoTracking().AnyAsync(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId), ct);

    public Task<bool> CanAccessContractAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default) =>
        db.Contracts.AsNoTracking().AnyAsync(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId), ct);

    public Task<bool> CanAccessSurveyAsync(int id, int callerUserId, bool canManageAll, CancellationToken ct = default) =>
        (canManageAll ? db.Surveys.AsNoTracking() : db.Surveys.AsNoTracking().Where(SurveyArchivePolicy.Scope(callerUserId)))
            .AnyAsync(item => item.Id == id, ct);

    private static bool IsSafeContractSidecar(
        ProjectDocument sidecar,
        ILookup<long, string> attachmentPaths,
        ILookup<long, string> appendixPaths,
        int? operationalProjectId,
        string instanceId)
    {
        var expectedPaths = string.Equals(sidecar.SourceEntityType, nameof(ContractAttachment), StringComparison.Ordinal)
            ? attachmentPaths
            : string.Equals(sidecar.SourceEntityType, nameof(ContractAppendix), StringComparison.Ordinal)
                ? appendixPaths
                : null;
        if (!operationalProjectId.HasValue || sidecar.OperationalProjectId != operationalProjectId.Value ||
            sidecar.SourceModule != ProjectDocumentSourceModule.Crm ||
            sidecar.SourceType != ProjectDocumentSourceType.ExistingManagedFile ||
            !string.Equals(sidecar.SourceSlot, "file", StringComparison.Ordinal) ||
            sidecar.Origin != ProjectDocumentOrigin.Nicon ||
            sidecar.ConflictState != ProjectDocumentConflictState.None ||
            sidecar.ConflictWithDocumentId.HasValue ||
            !string.IsNullOrWhiteSpace(sidecar.ConflictObservedDriveFileId) ||
            !string.IsNullOrWhiteSpace(sidecar.ConflictObservedDriveVersion) ||
            sidecar.DesiredOperation != ProjectDocumentDesiredOperation.None && !NeverReachedDrive(sidecar) ||
            sidecar.SyncStatus == ProjectDocumentSyncStatus.Processing ||
            sidecar.ClaimToken.HasValue || sidecar.ClaimExpiresAt.HasValue ||
            !sidecar.SourceRecordId.HasValue || expectedPaths is null ||
            !expectedPaths[sidecar.SourceRecordId.Value].Contains(sidecar.LocalPath, StringComparer.Ordinal)) return false;

        return sidecar.SyncStatus switch
        {
            ProjectDocumentSyncStatus.Synced or ProjectDocumentSyncStatus.Missing or ProjectDocumentSyncStatus.Damaged =>
                !string.IsNullOrWhiteSpace(instanceId) &&
                !string.IsNullOrWhiteSpace(sidecar.DriveFileId) &&
                !string.IsNullOrWhiteSpace(sidecar.DriveFolderId) && sidecar.Generation > 0,
            ProjectDocumentSyncStatus.Deleted => string.IsNullOrWhiteSpace(sidecar.DriveFileId),
            ProjectDocumentSyncStatus.Pending => NeverReachedDrive(sidecar),
            _ => false,
        };
    }

    // Queued for its first upload while Drive is off or slow: nothing exists outside the database yet.
    private static bool NeverReachedDrive(ProjectDocument sidecar) =>
        sidecar.SyncStatus == ProjectDocumentSyncStatus.Pending &&
        sidecar.DesiredOperation == ProjectDocumentDesiredOperation.Upsert &&
        string.IsNullOrWhiteSpace(sidecar.DriveFileId);

    private static string SidecarIdentity(ProjectDocument document) => string.Join(':',
        "project-document", document.Id, document.OperationalProjectId, document.SourceModule,
        document.SourceType, document.SourceEntityType, document.SourceSlot, document.SourceRecordId,
        document.LocalPath, document.Origin, document.Generation, document.SyncStatus,
        document.DesiredOperation, document.ConflictState, document.DriveFileId,
        document.DriveFolderId, document.ClaimToken, document.ClaimExpiresAt?.ToString("O"),
        document.ConflictWithDocumentId, document.ConflictObservedDriveFileId,
        document.ConflictObservedDriveVersion, document.SyncAttemptCount, document.SyncError,
        document.NextSyncAttemptAt?.ToString("O"), document.LastSyncAttemptAt?.ToString("O"),
        document.DeletedAt?.ToString("O"), document.DeletedByUserId);

    private static void Add(
        ICollection<DeletionImpactItemResponse> items,
        string key,
        IReadOnlyList<string> identifiers,
        string action = DeletionImpactActions.Delete,
        string? resolutionUrl = null,
        IReadOnlyList<DeletionImpactLinkResponse>? links = null)
    {
        if (identifiers.Count == 0) return;
        items.Add(new DeletionImpactItemResponse
        {
            Key = key,
            Action = action,
            Count = identifiers.Count,
            Examples = identifiers.Take(3).ToList(),
            ResolutionUrl = resolutionUrl,
            ResolutionLinks = links?.DistinctBy(item => item.Url).Take(3).ToList() ?? [],
        });
    }

    private static DeletionImpactLinkResponse Link(string label, string url) => new() { Label = label, Url = url };
    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Part<T>(string name, IEnumerable<T> values) => $"{name}:{string.Join(',', values)}";
}

public sealed class BusinessRootDeleteException(string message) : InvalidOperationException(message);

public abstract class BusinessRootHardDeleteHandler(
    AppDbContext db,
    IBusinessRootHardDeletePlanService plans,
    IPermissionService permissions) : IHardDeleteResourceHandler
{
    protected AppDbContext Db { get; } = db;
    protected IBusinessRootHardDeletePlanService Plans { get; } = plans;
    protected IPermissionService Permissions { get; } = permissions;
    public abstract string ResourceType { get; }
    protected abstract string PermissionResource { get; }
    /// <summary>The action that allows permanent deletion; kinds that archive first use <c>purge</c>.</summary>
    protected virtual string PurgeAction => "manage";
    protected abstract Task<BusinessRootHardDeletePlan?> CurrentPlanAsync(int id, CancellationToken ct);
    protected abstract Task<bool> HasScopeAsync(int id, int requestedBy, CancellationToken ct);
    protected abstract Task FinalizeRootAsync(int id, int requestedBy, CancellationToken ct);

    public async Task AuthorizeAsync(HardDeleteResourceContext context, CancellationToken ct = default)
    {
        var (id, requestedBy) = Parse(context);
        if (!await Permissions.HasAsync(requestedBy, $"{PermissionResource}.{PurgeAction}", ct) ||
            (PurgeAction == "purge" && !await Permissions.HasAsync(requestedBy, $"{PermissionResource}.view", ct)))
            throw new HardDeleteAuthorizationException("Quyền xoá hoặc phạm vi dữ liệu đã thay đổi. Cần người có thẩm quyền xem xét tác vụ.");
        var current = await CurrentPlanAsync(id, ct);
        if (current is null)
            throw new HardDeleteAuthorizationException("Tài nguyên cần xoá không còn tồn tại trước khi tác vụ bắt đầu.");
        if (!await HasScopeAsync(id, requestedBy, ct))
            throw new HardDeleteAuthorizationException("Quyền xoá hoặc phạm vi dữ liệu đã thay đổi. Cần người có thẩm quyền xem xét tác vụ.");
        DesignProjectHardDeleteHandler.EnsurePlan(context.PlanToken, current.Impact.PlanToken);
        if (!current.Impact.CanDelete)
            throw new BusinessRootDeleteException("Dữ liệu phụ thuộc đã thay đổi và đang chặn thao tác xoá.");
    }

    public async Task FinalizeAsync(HardDeleteResourceContext context, CancellationToken ct = default)
    {
        var (id, requestedBy) = Parse(context);
        await using var transaction = Db.Database.IsRelational()
            ? await Db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;
        try
        {
            var current = await CurrentPlanAsync(id, ct);
            if (current is null)
            {
                if (transaction is not null) await transaction.CommitAsync(ct);
                return;
            }
            DesignProjectHardDeleteHandler.EnsurePlan(context.PlanToken, current.Impact.PlanToken);
            if (!current.Impact.CanDelete)
                throw new BusinessRootDeleteException("Dữ liệu phụ thuộc đã thay đổi và đang chặn thao tác xoá.");
            await FinalizeRootAsync(id, requestedBy, ct);
            await Db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            DesignProjectHardDeleteHandler.DetachRolledBackDomainEntries(Db);
            throw;
        }
    }

    protected async Task AddSeedTombstoneAsync(
        string resourceType, string resourceKey, bool isSeeded, int requestedBy, CancellationToken ct)
    {
        if (!isSeeded || await Db.SeededRootDeletions.AnyAsync(item =>
                item.ResourceType == resourceType && item.ResourceKey == resourceKey, ct)) return;
        Db.SeededRootDeletions.Add(new SeededRootDeletion
        {
            ResourceType = resourceType,
            ResourceKey = resourceKey,
            DeletedByUserId = requestedBy,
        });
    }

    private static (int Id, int RequestedBy) Parse(HardDeleteResourceContext context)
    {
        if (!int.TryParse(context.ResourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
            !int.TryParse(context.RequestedBy, NumberStyles.None, CultureInfo.InvariantCulture, out var requestedBy))
            throw new HardDeleteOperationException("invalid_resource_context", "Thông tin tác vụ xoá không hợp lệ.");
        return (id, requestedBy);
    }
}

public sealed class OpportunityHardDeleteHandler(
    AppDbContext db, IBusinessRootHardDeletePlanService plans, IPermissionService permissions)
    : BusinessRootHardDeleteHandler(db, plans, permissions)
{
    public override string ResourceType => EntityTypes.Opportunity;
    protected override string PermissionResource => "crm.opportunities";
    protected override string PurgeAction => "purge";
    protected override Task<BusinessRootHardDeletePlan?> CurrentPlanAsync(int id, CancellationToken ct) => Plans.ForOpportunityAsync(id, ct);
    protected override async Task<bool> HasScopeAsync(int id, int requestedBy, CancellationToken ct) =>
        await Permissions.HasAsync(requestedBy, "crm.opportunities.view.all", ct) ||
        await Db.Opportunities.AnyAsync(item => item.Id == id && item.OwnerUserId == requestedBy, ct);

    protected override async Task FinalizeRootAsync(int id, int requestedBy, CancellationToken ct)
    {
        var root = await Db.Opportunities.SingleAsync(item => item.Id == id, ct);
        foreach (var contract in await Db.Contracts.Where(item => item.OpportunityId == id).ToListAsync(ct)) contract.OpportunityId = null;
        foreach (var survey in await Db.Surveys.Where(item => item.LinkedOpportunityId == id).ToListAsync(ct)) survey.LinkedOpportunityId = null;
        foreach (var lead in await Db.Leads.Where(item => item.ConvertedOpportunityId == id).ToListAsync(ct)) lead.ConvertedOpportunityId = null;
        foreach (var tender in await Db.Tenders.Where(item => item.WonOpportunityId == id).ToListAsync(ct)) tender.WonOpportunityId = null;
        foreach (var workPackage in await Db.DepartmentWorkPackages.Where(item => item.SourceOpportunityId == id).ToListAsync(ct))
            workPackage.SourceOpportunityId = null;
        Db.ApprovalEmails.RemoveRange(await Db.ApprovalEmails
            .Where(item => item.RefEntityType == "Opportunity" && item.RefEntityId == id).ToListAsync(ct));
        await Db.EntityTranslations.Where(item => item.EntityType == EntityTypes.Opportunity && item.EntityId == id)
            .ExecuteDeleteOrRemoveAsync(Db, ct);
        await AddSeedTombstoneAsync(EntityTypes.Opportunity, root.Name,
            root.Name.StartsWith("[SAMPLE]", StringComparison.Ordinal), requestedBy, ct);
        Db.Opportunities.Remove(root);
    }
}

public sealed class ContractHardDeleteHandler(
    AppDbContext db,
    IBusinessRootHardDeletePlanService plans,
    IPermissionService permissions,
    IOpportunityClosureInvariantService closureInvariant)
    : BusinessRootHardDeleteHandler(db, plans, permissions)
{
    public override string ResourceType => EntityTypes.Contract;
    protected override string PermissionResource => "crm.contracts";
    protected override Task<BusinessRootHardDeletePlan?> CurrentPlanAsync(int id, CancellationToken ct) => Plans.ForContractAsync(id, ct);
    protected override async Task<bool> HasScopeAsync(int id, int requestedBy, CancellationToken ct) =>
        await WonContractDeletion.IsAllowedAsync(Plans, Permissions, id, requestedBy, ct) &&
        (await Permissions.HasAsync(requestedBy, "crm.contracts.view.all", ct) ||
         await Db.Contracts.AnyAsync(item => item.Id == id && item.OwnerUserId == requestedBy, ct));

    protected override async Task FinalizeRootAsync(int id, int requestedBy, CancellationToken ct)
    {
        var root = await Db.Contracts.SingleAsync(item => item.Id == id, ct);
        Db.ContractReminders.RemoveRange(await Db.ContractReminders.Where(item => item.ContractId == id).ToListAsync(ct));
        Db.ApprovalEmails.RemoveRange(await Db.ApprovalEmails
            .Where(item => item.RefEntityType == "Contract" && item.RefEntityId == id ||
                item.RefEntityType == "ContractAppendix" &&
                Db.ContractAppendices.Any(appendix => appendix.Id == item.RefEntityId && appendix.ContractId == id))
            .ToListAsync(ct));
        Db.ContractCareActivities.RemoveRange(
            await Db.ContractCareActivities.Where(item => item.ContractId == id).ToListAsync(ct));
        Db.ContractLegalActivations.RemoveRange(
            await Db.ContractLegalActivations.Where(item => item.ContractId == id).ToListAsync(ct));
        foreach (var workPackage in await Db.DepartmentWorkPackages.Where(item => item.ContractId == id).ToListAsync(ct))
            workPackage.ContractId = null;
        foreach (var boq in await Db.ProjectBoqRevisions
                     .Where(item => item.UpstreamContractId == id && item.SourceContractAppendixId == null).ToListAsync(ct))
        {
            if (boq.Status == ProjectBoqRevisionStatus.Approved) boq.Status = ProjectBoqRevisionStatus.TenderApproved;
            boq.UpstreamContractId = null;
        }
        var removablePayments = await Db.PaymentRequests.Where(item => item.ContractId == id &&
            item.Status != PaymentRequestStatus.Approved && item.Status != PaymentRequestStatus.Paid &&
            item.Status != PaymentRequestStatus.Reversed && !item.FineAllocations.Any() &&
            !Db.PaymentBatchItems.Any(line => line.PaymentRequestId == item.Id)).Include(item => item.Attachments).ToListAsync(ct);
        var removablePaymentIds = removablePayments.Select(item => (long)item.Id).ToList();
        Db.PaymentRequestAttachments.RemoveRange(removablePayments.SelectMany(item => item.Attachments));
        Db.PaymentRequests.RemoveRange(removablePayments);
        Db.ProjectDocuments.RemoveRange(await Db.ProjectDocuments.Where(item =>
            item.SourceEntityType == nameof(PaymentRequestAttachment) && item.SourceRecordId.HasValue &&
            removablePaymentIds.Contains(item.SourceRecordId.Value)).ToListAsync(ct));
        var attachmentIds = await Db.ContractAttachments.Where(item => item.ContractId == id)
            .Select(item => (long)item.Id).ToListAsync(ct);
        var appendices = await Db.ContractAppendices.Where(item => item.ContractId == id).ToListAsync(ct);
        var appendixIds = appendices.Select(item => (long)item.Id).ToList();
        var sidecars = await Db.ProjectDocuments.Where(item =>
            item.SourceModule == ProjectDocumentSourceModule.Crm && item.SourceSlot == "file" &&
            item.SourceRecordId.HasValue &&
            (item.SourceEntityType == nameof(ContractAttachment) && attachmentIds.Contains(item.SourceRecordId.Value) ||
             item.SourceEntityType == nameof(ContractAppendix) && appendixIds.Contains(item.SourceRecordId.Value)))
            .ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var sidecar in sidecars)
        {
            sidecar.DesiredOperation = ProjectDocumentDesiredOperation.None;
            sidecar.SyncStatus = ProjectDocumentSyncStatus.Deleted;
            sidecar.DriveFileId = null;
            sidecar.DriveWebViewLink = null;
            sidecar.DriveVersion = null;
            sidecar.DriveModifiedAt = null;
            sidecar.SyncAttemptCount = 0;
            sidecar.SyncError = null;
            sidecar.NextSyncAttemptAt = null;
            sidecar.LastSyncAttemptAt = null;
            sidecar.ClaimToken = null;
            sidecar.ClaimExpiresAt = null;
            sidecar.DeletedAt = now;
            sidecar.DeletedByUserId = requestedBy;
            sidecar.UpdatedAt = now;
            sidecar.UpdatedByUserId = requestedBy;
        }
        await AddSeedTombstoneAsync(EntityTypes.Contract, root.ContractNumber,
            root.ContractNumber.StartsWith("HD-SAMPLE-", StringComparison.Ordinal), requestedBy, ct);
        try
        {
            var historyNote = $"Hợp đồng {root.ContractNumber} bị xóa vĩnh viễn";
            await closureInvariant.ReopenQuoteWithoutContractAsync(root, historyNote, requestedBy, now, ct);
            await closureInvariant.ReopenWonWithoutContractAsync(root, historyNote, requestedBy, now, ct);
        }
        catch (RecordArchiveException ex) when (ex.Code == CustomerArchivePolicy.ParentCode)
        {
            throw new DeletionPlanChangedException(ex.Message);
        }
        Db.ContractAppendices.RemoveRange(appendices);
        Db.Contracts.Remove(root);
        // M-04: the project dates follow the signed sale contracts, so the frame is read after the delete.
        if (root.Direction == ContractDirection.Upstream)
        {
            using (Db.AllowArchivedChanges())
                await Db.SaveChangesAsync(ct);
            await OperationalProjectService.ApplyContractFrameAsync(Db, root.OperationalProjectId, ct);
        }
    }
}

public sealed class SurveyHardDeleteHandler(
    AppDbContext db, IBusinessRootHardDeletePlanService plans, IPermissionService permissions,
    IProjectDocumentStagingService projectDocuments)
    : BusinessRootHardDeleteHandler(db, plans, permissions)
{
    public override string ResourceType => EntityTypes.Survey;
    protected override string PermissionResource => "crm.surveys";
    protected override string PurgeAction => "purge";
    protected override Task<BusinessRootHardDeletePlan?> CurrentPlanAsync(int id, CancellationToken ct) => Plans.ForSurveyAsync(id, ct);
    protected override async Task<bool> HasScopeAsync(int id, int requestedBy, CancellationToken ct) =>
        await Plans.CanAccessSurveyAsync(id, requestedBy,
            await Permissions.HasAsync(requestedBy, SurveyArchivePolicy.ManageAllPermission, ct), ct);
    protected override async Task FinalizeRootAsync(int id, int requestedBy, CancellationToken ct)
    {
        var root = await Db.Surveys.Include(item => item.Media).SingleAsync(item => item.Id == id, ct);
        // The queue removes the Drive copy of each file, as when one file is deleted from the survey.
        foreach (var media in root.Media)
            await projectDocuments.StageExistingManagedFileDeleteAsync(
                root.OperationalProjectId, ProjectDocumentSourceModule.Survey, EntityTypes.SurveyMedia,
                SurveyMediaService.ProjectDocumentSlot, media.Id, media.RelativePath, requestedBy, ct);
        await AddSeedTombstoneAsync(EntityTypes.Survey, root.Code,
            root.Code.StartsWith("SV-SAMPLE-", StringComparison.Ordinal), requestedBy, ct);
        Db.Surveys.Remove(root);
    }
}

public sealed class VendorHardDeleteHandler(
    AppDbContext db, IBusinessRootHardDeletePlanService plans, IPermissionService permissions)
    : BusinessRootHardDeleteHandler(db, plans, permissions)
{
    public override string ResourceType => EntityTypes.Vendor;
    protected override string PermissionResource => "proc.vendors";
    protected override Task<BusinessRootHardDeletePlan?> CurrentPlanAsync(int id, CancellationToken ct) =>
        Plans.ForVendorAsync(id, ct);
    protected override Task<bool> HasScopeAsync(int id, int requestedBy, CancellationToken ct) =>
        Db.Vendors.AnyAsync(item => item.Id == id, ct);
    protected override async Task FinalizeRootAsync(int id, int requestedBy, CancellationToken ct)
    {
        var root = await Db.Vendors.SingleAsync(item => item.Id == id, ct);
        Db.Vendors.Remove(root);
    }
}

public sealed class CapabilityDocumentHardDeleteHandler(
    AppDbContext db, IBusinessRootHardDeletePlanService plans, IPermissionService permissions)
    : BusinessRootHardDeleteHandler(db, plans, permissions)
{
    public override string ResourceType => EntityTypes.CapabilityDocument;
    protected override string PermissionResource => "crm.capability-docs";
    protected override string PurgeAction => "purge";
    protected override Task<BusinessRootHardDeletePlan?> CurrentPlanAsync(int id, CancellationToken ct) => Plans.ForCapabilityAsync(id, ct);
    protected override Task<bool> HasScopeAsync(int id, int requestedBy, CancellationToken ct) => Task.FromResult(true);
    protected override async Task FinalizeRootAsync(int id, int requestedBy, CancellationToken ct)
    {
        var root = await Db.CapabilityDocuments.SingleAsync(item => item.Id == id, ct);
        await AddSeedTombstoneAsync(EntityTypes.CapabilityDocument, root.FilePath,
            root.Description?.StartsWith("[SAMPLE_CAP]", StringComparison.Ordinal) == true, requestedBy, ct);
        Db.CapabilityDocuments.Remove(root);
    }
}
