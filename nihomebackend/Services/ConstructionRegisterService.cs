using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class ConstructionRegisterQuery
{
    public int? ProjectId { get; init; }
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? ResourceType { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed record ConstructionRegisterItem(int Id, int ProjectId, string ProjectCode, string ProjectName,
    string? Code, string? Title, string? Status, DateTime UpdatedAt, DateOnly? WeekStart = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MaterialSampleRegisterDetails? MaterialSample = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ResourceRegisterDetails? Resource = null);

public sealed record ResourceRegisterDetails(string Type, int LineCount, DateTime? NeedByDate,
    string? Buyer, bool Overdue);

public sealed record MaterialSampleRegisterDetails(string Brand, string Origin, DateOnly? NeedByDate,
    string? Recipient, int? DaysUntilReply, DateOnly? ResultDate, int LineCount, int? PassedCount);

public sealed record ConstructionContractTotal(ContractDirection Direction, string Currency, int Count, decimal Amount);

public sealed record ConstructionRegisterPage(IReadOnlyList<ConstructionRegisterItem> Items, int Total, int Page, int PageSize,
    IReadOnlyList<ConstructionContractTotal>? ContractTotals = null, IReadOnlyList<string>? StatusOptions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, int>? StatusCounts = null);

public interface IConstructionRegisterService
{
    Task<ConstructionRegisterPage?> ListAsync(string register, ConstructionRegisterQuery parameters,
        int userId, CancellationToken ct);
}

public sealed class ConstructionRegisterService(
    AppDbContext db,
    IPermissionService permissions,
    IProjectAccessService access) : IConstructionRegisterService
{
    private static readonly IReadOnlyDictionary<string, string> ViewPermissions = new Dictionary<string, string>
    {
        ["resources"] = "construction.resource-request.view",
        ["rollingPlan"] = "construction.rolling-plans.view",
        ["dossiers"] = "construction.qa-qc.view",
        ["qs"] = "construction.qs.view",
        ["hse"] = "construction.hse.view",
        ["rfis"] = "construction.rfis.view",
        ["variationOrders"] = "construction.variation-orders.view",
        ["scheduleExtensions"] = "construction.schedule-extensions.view",
        ["materialSamples"] = "construction.material-samples.view",
        ["siteSubmittals"] = "construction.shop-drawings.view",
        ["contracts"] = "crm.contracts.view",
    };

    public async Task<ConstructionRegisterPage?> ListAsync(string register, ConstructionRegisterQuery parameters,
        int userId, CancellationToken ct)
    {
        if (!ViewPermissions.TryGetValue(register, out var permission) ||
            !await permissions.HasAsync(userId, permission, ct))
            return null;

        var projects = await access.HasAdministrativeBypassAsync(userId, ct)
            ? db.OperationalProjects.AsQueryable()
            : ProjectAccessService.TeamProjects(db, userId);
        if (parameters.ProjectId is int projectId)
            projects = projects.Where(project => project.Id == projectId);

        if (register == "materialSamples")
            return await ListMaterialSamplesAsync(projects, parameters, ct);

        if (register == "resources")
            return await ListResourcesAsync(projects, parameters, userId, ct);

        var rows = from item in GetRegister(register)
                   join project in projects.AsNoTracking() on item.ProjectId equals project.Id
                   select new { item, project };

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var term = parameters.Search.Trim();
            rows = rows.Where(row =>
                row.project.Code.Contains(term) || row.project.Name.Contains(term) ||
                (row.item.Code != null && row.item.Code.Contains(term)) ||
                (row.item.Title != null && row.item.Title.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(parameters.Status))
        {
            var statusValue = StatusValue(register, parameters.Status);
            rows = statusValue.HasValue
                ? rows.Where(row => row.item.StatusValue == statusValue.Value)
                : rows.Where(_ => false);
        }

        var total = await rows.CountAsync(ct);
        var pageSize = Math.Clamp(parameters.PageSize, 1, 100);
        var page = Math.Clamp(parameters.Page, 1, total == 0 ? 1 : (total - 1) / pageSize + 1);
        var items = await rows.OrderByDescending(row => row.item.UpdatedAt)
            .ThenByDescending(row => row.item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(row => new ConstructionRegisterItem(row.item.Id, row.item.ProjectId,
                row.project.Code, row.project.Name, row.item.Code, row.item.Title, row.item.Status, row.item.UpdatedAt, row.item.WeekStart, null, null))
            .ToListAsync(ct);

        var contractTotals = register == "contracts" ? await GetContractTotalsAsync(projects, ct) : null;
        return new ConstructionRegisterPage(items, total, page, pageSize, contractTotals, StatusOptions(register));
    }

    private async Task<ConstructionRegisterPage> ListResourcesAsync(
        IQueryable<OperationalProject> projects, ConstructionRegisterQuery parameters, int userId, CancellationToken ct)
    {
        const string sampleType = "Sample";
        var resourceType = Enum.TryParse<ConstructionResourceType>(parameters.ResourceType, true, out var type)
            ? type : (ConstructionResourceType?)null;
        var allTypes = string.IsNullOrWhiteSpace(parameters.ResourceType);
        var includeSamples = (allTypes || parameters.ResourceType == sampleType) &&
            await permissions.HasAsync(userId, MaterialSampleReminderService.ViewPermission, ct);
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        var term = parameters.Search?.Trim() ?? "";
        var rows = from request in db.ConstructionResourceRequests.AsNoTracking()
                   join project in projects.AsNoTracking() on request.OperationalProjectId equals project.Id
                   where request.ArchivedAt == null && (allTypes || request.Type == resourceType)
                   where term == "" || project.Code.Contains(term) || project.Name.Contains(term) ||
                       request.Code.Contains(term) || request.Reason.Contains(term)
                   select new ResourceRegisterRow
                   {
                       Id = request.Id, ProjectId = project.Id, ProjectCode = project.Code, ProjectName = project.Name,
                       Code = request.Code, Title = request.Reason, Status = request.Status.ToString(),
                       UpdatedAt = request.UpdatedAt, Type = request.Type.ToString(), NeedByDate = request.NeedByDate,
                       LineCount = request.Lines.Count,
                       Buyer = db.Users.Where(u => u.Id == request.AssignedProcurementUserId)
                           .Select(u => u.FullName ?? u.Email).FirstOrDefault(),
                       Overdue = request.NeedByDate.Date < today && request.SuppliedAt == null &&
                           request.Status != ConstructionReviewStatus.CmRejected &&
                           !db.MaterialRequests.Any(m => request.HandoffEntityType == "MaterialRequest" &&
                               m.Id == request.HandoffEntityId && m.OperationalProjectId == project.Id &&
                               (m.Status == MaterialRequestStatus.Fulfilled || m.Status == MaterialRequestStatus.Cancelled ||
                                m.Status == MaterialRequestStatus.Rejected)),
                   };
        if (includeSamples)
        {
            var matchingSamples = MaterialSampleService.Search(db.MaterialSamples.AsNoTracking(), term);
            var samples = from sample in db.MaterialSamples.AsNoTracking()
                          join project in projects.AsNoTracking() on sample.OperationalProjectId equals project.Id
                          where term == "" || project.Code.Contains(term) || project.Name.Contains(term) ||
                              matchingSamples.Any(match => match.Id == sample.Id)
                          select new ResourceRegisterRow
                          {
                              Id = sample.Id, ProjectId = project.Id, ProjectCode = project.Code, ProjectName = project.Name,
                              Code = null, Title = sample.Lines.OrderBy(line => line.LineNumber).Select(line => line.Name).FirstOrDefault(),
                              Status = sample.Status.ToString(), UpdatedAt = sample.UpdatedAt, Type = sampleType,
                              NeedByDate = sample.SampleNeededOn, LineCount = sample.Lines.Count,
                              Buyer = sample.SampleBuyer == null ? null : sample.SampleBuyer.FullName ?? sample.SampleBuyer.Email,
                              Overdue = sample.Status == MaterialSampleStatus.Draft && sample.SampleNeededOn < today,
                              SampleNumber = sample.Number,
                          };
            rows = rows.Select(row => new ResourceRegisterRow
            {
                Id = row.Id, ProjectId = row.ProjectId, ProjectCode = row.ProjectCode, ProjectName = row.ProjectName,
                Code = row.Code, Title = row.Title, Status = row.Status, UpdatedAt = row.UpdatedAt, Type = row.Type,
                NeedByDate = row.NeedByDate, LineCount = row.LineCount, Buyer = row.Buyer, Overdue = row.Overdue,
                SampleNumber = null,
            }).Concat(samples);
        }
        var counts = await rows.GroupBy(x => x.Status)
            .Select(x => new { Status = x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Status, x => x.Count, ct);
        if (!string.IsNullOrWhiteSpace(parameters.Status))
            rows = rows.Where(x => x.Status == parameters.Status);
        var total = await rows.CountAsync(ct);
        var size = Math.Clamp(parameters.PageSize, 1, 100);
        var page = Math.Clamp(parameters.Page, 1, total == 0 ? 1 : (total - 1) / size + 1);
        var data = await rows.OrderBy(x => x.NeedByDate == null).ThenBy(x => x.NeedByDate).ThenBy(x => x.Id)
            .ThenBy(x => x.Type).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = data.Select(x => new ConstructionRegisterItem(x.Id, x.ProjectId, x.ProjectCode, x.ProjectName,
            x.SampleNumber is int number ? MaterialSampleService.Code(number) : x.Code,
            x.SampleNumber.HasValue ? MaterialSampleService.Summary(x.Title ?? "", x.LineCount) : x.Title,
            x.Status, x.UpdatedAt, Resource: new ResourceRegisterDetails(x.Type, x.LineCount, x.NeedByDate, x.Buyer, x.Overdue))).ToList();
        var statuses = allTypes || resourceType.HasValue ? StatusOptions("resources") : [];
        if (includeSamples)
            statuses = statuses.Concat(Enum.GetNames<MaterialSampleStatus>()).Distinct().ToArray();
        return new ConstructionRegisterPage(items, total, page, size, StatusOptions: statuses, StatusCounts: counts);
    }

    private sealed class ResourceRegisterRow
    {
        public int Id { get; init; }
        public int ProjectId { get; init; }
        public string ProjectCode { get; init; } = "";
        public string ProjectName { get; init; } = "";
        public string? Code { get; init; }
        public string? Title { get; init; }
        public string Status { get; init; } = "";
        public DateTime UpdatedAt { get; init; }
        public string Type { get; init; } = "";
        public DateTime? NeedByDate { get; init; }
        public int LineCount { get; init; }
        public string? Buyer { get; init; }
        public bool Overdue { get; init; }
        public int? SampleNumber { get; init; }
    }

    private async Task<ConstructionRegisterPage> ListMaterialSamplesAsync(
        IQueryable<OperationalProject> projects, ConstructionRegisterQuery parameters, CancellationToken ct)
    {
        var visibleProjects = projects.AsNoTracking();
        var scopedSamples = db.MaterialSamples.AsNoTracking()
            .Where(sample => visibleProjects.Any(project => project.Id == sample.OperationalProjectId));
        var samples = MaterialSampleService.Search(scopedSamples, parameters.Search);
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        var counts = await MaterialSampleService.ReadStatusCountsAsync(samples, today, ct);
        var total = MaterialSampleService.TotalForStatus(counts, parameters.Status);
        var pageSize = Math.Clamp(parameters.PageSize, 1, 100);
        var page = Math.Clamp(parameters.Page, 1, total == 0 ? 1 : (total - 1) / pageSize + 1);
        var filtered = MaterialSampleService.FilterStatus(samples, parameters.Status, today);
        var rows = await MaterialSampleService.OrderByPriority(filtered, today)
            .ThenByDescending(sample => sample.UpdatedAt).ThenByDescending(sample => sample.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(sample => new
            {
                sample.Id,
                sample.Number,
                First = sample.Lines.OrderBy(line => line.LineNumber)
                    .Select(line => new { line.Name, line.Brand, line.Origin }).First(),
                LineCount = sample.Lines.Count,
                sample.Status,
                sample.UpdatedAt,
                sample.NeedByDate,
                ProjectId = sample.OperationalProjectId,
                ProjectCode = sample.OperationalProject.Code,
                ProjectName = sample.OperationalProject.Name,
                Recipient = sample.Rounds.OrderByDescending(round => round.Round)
                    .Select(round => (MaterialSampleRecipient?)round.Recipient).FirstOrDefault(),
                ResultDate = sample.Rounds.OrderByDescending(round => round.Round)
                    .Select(round => round.ResultDate).FirstOrDefault(),
            }).ToListAsync(ct);
        var failedIds = rows.Where(row => row.Status == MaterialSampleStatus.Failed).Select(row => row.Id).ToArray();
        var passedCounts = await MaterialSampleService.ReadPassedCountsAsync(scopedSamples, failedIds, ct);
        var items = rows.Select(row => new ConstructionRegisterItem(row.Id, row.ProjectId, row.ProjectCode, row.ProjectName,
            MaterialSampleService.Code(row.Number),
            MaterialSampleService.Summary(row.First.Name, row.LineCount), row.Status.ToString(), row.UpdatedAt, null,
            new MaterialSampleRegisterDetails(row.First.Brand, row.First.Origin,
                row.NeedByDate is { } due ? DateOnly.FromDateTime(due) : null,
                row.Recipient?.ToString(), MaterialSampleService.DaysUntilReply(row.Status, row.NeedByDate, today),
                row.ResultDate is { } resultDate ? DateOnly.FromDateTime(resultDate) : null, row.LineCount,
                passedCounts.TryGetValue(row.Id, out var passedCount) ? passedCount : null))).ToList();
        return new ConstructionRegisterPage(items, total, page, pageSize,
            StatusOptions: Enum.GetNames<MaterialSampleStatus>(), StatusCounts: counts);
    }

    private async Task<IReadOnlyList<ConstructionContractTotal>> GetContractTotalsAsync(
        IQueryable<OperationalProject> projects, CancellationToken ct)
    {
        var committed = from contract in db.Contracts.AsNoTracking()
                        join project in projects on contract.OperationalProjectId equals (int?)project.Id
                        where contract.Status != ContractStatus.Draft && contract.Status != ContractStatus.Cancelled
                        select contract;
        var totals = await committed.GroupBy(contract => new { contract.Direction, contract.Currency })
            .Select(group => new ConstructionContractTotal(group.Key.Direction, group.Key.Currency,
                group.Count(), group.Sum(contract => contract.Value))).ToListAsync(ct);
        var adjustments = await (from appendix in db.ContractAppendices.AsNoTracking()
                                 join contract in committed on appendix.ContractId equals contract.Id
                                 where appendix.Status == ContractAppendixStatus.Approved
                                 group appendix by new { contract.Direction, contract.Currency } into amounts
                                 select new
                                 {
                                     amounts.Key.Direction,
                                     amounts.Key.Currency,
                                     Delta = amounts.Sum(appendix => appendix.ValueDelta),
                                 })
            .ToDictionaryAsync(row => (row.Direction, row.Currency), row => row.Delta, ct);
        return totals.Select(row => row with
        {
            Amount = row.Amount + adjustments.GetValueOrDefault((row.Direction, row.Currency)),
        }).ToList();
    }

    private static string[] StatusOptions(string register) => register switch
    {
        "resources" => Enum.GetNames<ConstructionReviewStatus>()
            .Where(x => x != nameof(ConstructionReviewStatus.PendingQsPmApproval)).ToArray(),
        "rollingPlan" => ["open", "closed"],
        "dossiers" => Enum.GetNames<QaQcDossierStatus>(),
        "qs" => ["Draft", "PendingCmReview", "PendingQsPmApproval", "CmApproved", "CmRejected"],
        "hse" => Enum.GetNames<HseViolationStatus>(),
        "rfis" => Enum.GetNames<RfiStatus>(),
        "variationOrders" => Enum.GetNames<VariationOrderStatus>(),
        "scheduleExtensions" => Enum.GetNames<ScheduleExtensionStatus>(),
        "siteSubmittals" => Enum.GetNames<SiteSubmittalStatus>(),
        "contracts" => Enum.GetNames<ContractStatus>(),
        _ => [],
    };

    private static int? StatusValue(string register, string status) => register switch
    {
        "resources" or "qs" => StatusValue<ConstructionReviewStatus>(status),
        "rollingPlan" => status switch { "open" => 0, "closed" => 1, _ => null },
        "dossiers" => StatusValue<QaQcDossierStatus>(status),
        "hse" => StatusValue<HseViolationStatus>(status),
        "rfis" => StatusValue<RfiStatus>(status),
        "variationOrders" => StatusValue<VariationOrderStatus>(status),
        "scheduleExtensions" => StatusValue<ScheduleExtensionStatus>(status),
        "siteSubmittals" => StatusValue<SiteSubmittalStatus>(status),
        "contracts" => StatusValue<ContractStatus>(status),
        _ => null,
    };

    private static int? StatusValue<T>(string status) where T : struct, Enum =>
        Enum.TryParse<T>(status, out var value) && Enum.IsDefined(value) ? Convert.ToInt32(value) : null;

    private IQueryable<RegisterRow> GetRegister(string register) => register switch
    {
        "rollingPlan" => db.RollingPlans.AsNoTracking().Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = null,
            Title = null,
            WeekStart = row.WeekStart,
            Status = row.FrozenAt.HasValue ? "closed" : "open",
            StatusValue = row.FrozenAt.HasValue ? 1 : 0,
            UpdatedAt = row.UpdatedAt,
        }),
        "dossiers" => db.QaQcDossiers.AsNoTracking().Where(row => row.ArchivedAt == null).Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = row.Code,
            Title = row.Title,
            Status = row.Status.ToString(),
            StatusValue = (int)row.Status,
            UpdatedAt = row.UpdatedAt,
            WeekStart = null,
        }),
        "qs" => db.ConstructionQsBatches.AsNoTracking().Where(row => row.ArchivedAt == null).Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = row.Code,
            Title = row.Description,
            Status = row.Status.ToString(),
            StatusValue = (int)row.Status,
            UpdatedAt = row.UpdatedAt,
            WeekStart = null,
        }),
        "hse" => db.HseViolations.AsNoTracking().Where(row => row.ArchivedAt == null).Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = row.Code,
            Title = row.Description,
            Status = row.Status.ToString(),
            StatusValue = (int)row.Status,
            UpdatedAt = row.UpdatedAt,
            WeekStart = null,
        }),
        "rfis" => db.Rfis.AsNoTracking().Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = "RFI-" + (row.Number < 10 ? "0" : "") + row.Number,
            Title = row.Subject,
            Status = row.Status.ToString(),
            StatusValue = (int)row.Status,
            UpdatedAt = row.UpdatedAt,
            WeekStart = null,
        }),
        "variationOrders" => db.VariationOrders.AsNoTracking().Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = "VO-" + (row.Number < 10 ? "0" : "") + row.Number,
            Title = row.Title,
            Status = row.Status.ToString(),
            StatusValue = (int)row.Status,
            UpdatedAt = row.UpdatedAt,
            WeekStart = null,
        }),
        "scheduleExtensions" => db.ScheduleExtensionRequests.AsNoTracking().Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = "GH-" + (row.Number < 10 ? "0" : "") + row.Number,
            Title = row.ConstructionTask.Name,
            Status = row.Status.ToString(),
            StatusValue = (int)row.Status,
            UpdatedAt = row.UpdatedAt,
            WeekStart = null,
        }),
        "siteSubmittals" => db.SiteSubmittals.AsNoTracking().Select(row => new RegisterRow
        {
            Id = row.Id,
            ProjectId = row.OperationalProjectId,
            Code = row.Number.ToString(),
            Title = row.WorkItem,
            Status = row.Status.ToString(),
            StatusValue = (int)row.Status,
            UpdatedAt = row.UpdatedAt,
            WeekStart = null,
        }),
        "contracts" => db.Contracts.AsNoTracking().Where(row => row.OperationalProjectId != null)
            .Select(row => new RegisterRow
            {
                Id = row.Id,
                ProjectId = row.OperationalProjectId!.Value,
                Code = row.ContractNumber,
                Title = row.Customer.Name,
                Status = row.Status.ToString(),
                StatusValue = (int)row.Status,
                UpdatedAt = row.UpdatedAt,
                WeekStart = null,
            }),
        _ => throw new ArgumentOutOfRangeException(nameof(register)),
    };

    private sealed class RegisterRow
    {
        public int Id { get; init; }
        public int ProjectId { get; init; }
        public string? Code { get; init; }
        public string? Title { get; init; }
        public string? Status { get; init; }
        public int StatusValue { get; init; }
        public DateTime UpdatedAt { get; init; }
        public DateOnly? WeekStart { get; init; }
    }
}
