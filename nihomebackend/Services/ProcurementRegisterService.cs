using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal sealed class ProcurementRegisterRow
{
    public int Id { get; init; }
    public int ProjectId { get; init; }
    public string Code { get; init; } = string.Empty;
    public string? Title { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTime UpdatedAt { get; init; }
    public string? Kind { get; init; }
}

public sealed record ProcurementRegisterItem(int Id, int ProjectId, string ProjectCode, string ProjectName,
    string Code, string? Title, string Status, DateTime UpdatedAt, string? Kind)
{
    public bool FromSiteProposal { get; init; }
    public int? SiteProposalId { get; init; }
    public string? SiteProposalCode { get; init; }
}

public sealed record ProcurementRegisterPage(List<ProcurementRegisterItem> Items, int Total, int Page,
    int PageSize, string[] StatusOptions);

public interface IProcurementRegisterService
{
    Task<ProcurementRegisterPage?> ListAsync(string register, ConstructionRegisterQuery parameters, int userId, CancellationToken ct);
}

public sealed class ProcurementRegisterService(AppDbContext db, IPermissionService permissions,
    IProjectAccessService access) : IProcurementRegisterService
{
    private static readonly IReadOnlyDictionary<string, (string Permission, Type Status)> Registers =
        new Dictionary<string, (string, Type)>
        {
            ["rfqs"] = ("proc.rfqs.view", typeof(RfqStatus)),
            ["boq"] = ("proc.boq.view", typeof(ProjectBoqRevisionStatus)),
            ["requests"] = ("proc.material-requests.view", typeof(MaterialRequestStatus)),
            ["alerts"] = ("proc.material-alerts.view", typeof(MaterialAlertStatus)),
            ["resources"] = ("proc.resource-requests.view", typeof(SupplyStage)),
            ["ifc"] = ("proc.ifc.view", typeof(IfcStage)),
            ["contracts"] = ("proc.contract-lines.view", typeof(ContractStatus)),
            ["warehouse"] = ("proc.warehouse.view", typeof(WarehouseLedgerStatus)),
            ["ratings"] = ("proc.vendor-ratings.view", typeof(VendorRatingStatus)),
        };

    private enum SupplyStage { AwaitingContract, ContractLinked, Supplied }
    private enum IfcStage { pending, received }

    public async Task<ProcurementRegisterPage?> ListAsync(string register, ConstructionRegisterQuery parameters,
        int userId, CancellationToken ct)
    {
        if (!Registers.TryGetValue(register, out var entry) || !await permissions.HasAsync(userId, entry.Permission, ct) ||
            (register == "contracts" && !await permissions.HasAsync(userId, "crm.contracts.view", ct)))
            return null;

        var projects = await access.HasAdministrativeBypassAsync(userId, ct)
            ? db.OperationalProjects.AsQueryable()
            : ProjectAccessService.TeamProjects(db, userId);

        if (register == "ifc")
        {
            var now = DateTime.UtcNow;
            projects = db.OperationalProjects.Where(project => project.TeamMembers.Any(member =>
                member.UserId == userId && member.EndedAt == null && member.StartedAt <= now && member.User.IsActive));
        }

        if (parameters.ProjectId is int projectId)
            projects = projects.Where(project => project.Id == projectId);

        var status = parameters.Status;
        if (!string.IsNullOrWhiteSpace(status) && !Enum.GetNames(entry.Status).Contains(status))
            return new([], 0, 1, Math.Clamp(parameters.PageSize, 1, 100), Enum.GetNames(entry.Status));
        var records = Rows(register, userId, string.IsNullOrWhiteSpace(status) ? null : Enum.Parse(entry.Status, status));
        if (!string.IsNullOrWhiteSpace(status) && register is "resources" or "ifc")
            records = records.Where(row => row.Status == status);

        var rows = from row in records
                   join project in projects.AsNoTracking() on row.ProjectId equals project.Id
                   select new { Row = row, project.Code, project.Name };

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var term = parameters.Search.Trim();
            rows = rows.Where(item => item.Row.Code.Contains(term) ||
                (item.Row.Title != null && item.Row.Title.Contains(term)) ||
                item.Code.Contains(term) || item.Name.Contains(term));
        }

        var pageSize = Math.Clamp(parameters.PageSize, 1, 100);
        var total = await rows.CountAsync(ct);
        var page = Math.Clamp(parameters.Page, 1, total == 0 ? 1 : (total - 1) / pageSize + 1);
        var ordered = rows.OrderByDescending(item => item.Row.UpdatedAt).ThenByDescending(item => item.Row.Id);
        if (register == "warehouse") ordered = ordered.ThenBy(item => item.Row.Kind);
        var items = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var result = items.Select(item => new ProcurementRegisterItem(item.Row.Id, item.Row.ProjectId, item.Code, item.Name,
            item.Row.Code, item.Row.Title, item.Row.Status,
            DateTime.SpecifyKind(item.Row.UpdatedAt, DateTimeKind.Utc), item.Row.Kind)).ToList();
        if (register == "requests" && result.Count > 0)
        {
            var sources = await MaterialRequestSources.FindAsync(db, result.Select(item => item.Id).ToArray(), ct);
            var canReadSource = await permissions.HasAsync(userId, MaterialRequestSources.ViewPermission, ct);
            result = result.Select(item => sources[item.Id].FirstOrDefault() is { } source ? item with
            {
                FromSiteProposal = true,
                SiteProposalId = canReadSource ? source.Id : null,
                SiteProposalCode = canReadSource ? source.Code : null,
            } : item).ToList();
        }
        return new(result, total, page, pageSize, Enum.GetNames(entry.Status));
    }

    private IQueryable<ProcurementRegisterRow> Rows(string register, int userId, object? status) => register switch
    {
        "rfqs" => db.Rfqs.Where(x => status == null || x.Status == (RfqStatus?)status).Select(x => new ProcurementRegisterRow
        {
            Id = x.Id,
            ProjectId = x.OperationalProjectId,
            Code = x.Code,
            Title = x.Title,
            Status = x.Status.ToString(),
            UpdatedAt = x.UpdatedAt,
        }),
        "boq" => db.ProjectBoqRevisions.Where(x => status == null || x.Status == (ProjectBoqRevisionStatus?)status).Select(x => new ProcurementRegisterRow
        {
            Id = x.Id,
            ProjectId = x.OperationalProjectId,
            Code = "R" + x.RevisionNumber.ToString(),
            Title = x.SourceFileName,
            Status = x.Status.ToString(),
            UpdatedAt = x.UpdatedAt,
        }),
        "requests" => db.MaterialRequests.Where(x => status == null || x.Status == (MaterialRequestStatus?)status).Select(x => new ProcurementRegisterRow
        {
            Id = x.Id,
            ProjectId = x.OperationalProjectId,
            Code = x.Code,
            Title = x.Note,
            Status = x.Status.ToString(),
            UpdatedAt = x.UpdatedAt,
        }),
        "alerts" => db.MaterialAlerts.Where(x => status == null || x.Status == (MaterialAlertStatus?)status).Select(x => new ProcurementRegisterRow
        {
            Id = x.Id,
            ProjectId = x.OperationalProjectId,
            Code = x.Code,
            Title = x.ItemCode,
            Status = x.Status.ToString(),
            UpdatedAt = x.UpdatedAt,
        }),
        "resources" => db.ConstructionResourceRequests
            .Where(x => x.ArchivedAt == null && (x.Status == ConstructionReviewStatus.CmApproved || x.Status == ConstructionReviewStatus.ResourceApproved) &&
                (x.Type == ConstructionResourceType.Equipment || x.Type == ConstructionResourceType.Labour))
            .Select(x => new ProcurementRegisterRow
            {
                Id = x.Id,
                ProjectId = x.OperationalProjectId,
                Code = x.Code,
                Title = x.Reason,
                Status = x.SuppliedAt != null ? nameof(SupplyStage.Supplied) : x.ProcurementContractId != null
                    ? nameof(SupplyStage.ContractLinked) : nameof(SupplyStage.AwaitingContract),
                UpdatedAt = x.UpdatedAt,
            }),
        "ifc" => db.IfcReleaseRecipients
            .Where(x => x.RecipientUserId == userId && x.IfcRelease.Status == IfcReleaseStatus.Released &&
                x.IfcRelease.ReleaseDate != null && x.IfcRelease.DesignProject.OperationalProjectId != null)
            .Select(x => new ProcurementRegisterRow
            {
                Id = x.Id,
                ProjectId = x.IfcRelease.DesignProject.OperationalProjectId!.Value,
                Code = x.IfcRelease.ReleaseNumber,
                Title = x.IfcRelease.Title,
                Status = x.AcknowledgedAt != null ? nameof(IfcStage.received) : nameof(IfcStage.pending),
                UpdatedAt = x.IfcRelease.ReleaseDate!.Value,
            }),
        "contracts" => db.Contracts.Where(x => status == null || x.Status == (ContractStatus?)status).Where(x => x.OperationalProjectId != null && x.Direction == ContractDirection.Downstream)
            .Select(x => new ProcurementRegisterRow
            {
                Id = x.Id,
                ProjectId = x.OperationalProjectId!.Value,
                Code = x.ContractNumber,
                Title = x.Vendor == null ? null : x.Vendor.CompanyName,
                Status = x.Status.ToString(),
                UpdatedAt = x.UpdatedAt,
            }),
        "warehouse" => Warehouse((WarehouseLedgerStatus?)status),
        "ratings" => db.VendorRatings.Where(x => status == null || x.Status == (VendorRatingStatus?)status).Select(x => new ProcurementRegisterRow
        {
            Id = x.Id,
            ProjectId = x.OperationalProjectId,
            Code = x.Contract.ContractNumber,
            Title = x.Vendor.CompanyName,
            Status = x.Status.ToString(),
            UpdatedAt = x.UpdatedAt,
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(register)),
    };

    private IQueryable<ProcurementRegisterRow> Warehouse(WarehouseLedgerStatus? status)
    {
        var receipts = db.WarehouseReceipts.Select(x => new
        {
            x.Id,
            x.OperationalProjectId,
            x.Code,
            x.Status,
            x.UpdatedAt,
            Kind = "receipt",
        });
        var issues = db.WarehouseIssues.Select(x => new
        {
            x.Id,
            x.OperationalProjectId,
            x.Code,
            x.Status,
            x.UpdatedAt,
            Kind = "issue",
        });
        return receipts.Concat(issues).Where(x => status == null || x.Status == status)
            .Select(x => new ProcurementRegisterRow
            {
                Id = x.Id,
                ProjectId = x.OperationalProjectId,
                Code = x.Code,
                Title = null,
                Status = x.Status.ToString(),
                UpdatedAt = x.UpdatedAt,
                Kind = x.Kind,
            });
    }
}
