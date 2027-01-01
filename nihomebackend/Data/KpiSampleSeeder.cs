using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.Data;

/// <summary>
/// Development-only KPI samples (<c>Data/Seeds/kpi/development-samples.json</c>): sample targets,
/// a few leads of the seeded salesperson, and the two months before the first seed calculated for
/// every employee with a position. The older month is scored by each department head and locked by
/// HCNS; the latest month is scored only for some departments, so the lock screen shows what blocks.
/// Months that already have a period are never touched again.
/// </summary>
public static class KpiSampleSeeder
{
    private const string SampleMarker = "[KPI_SAMPLE]";
    private const string SalesPhone = "0911000003";
    private const string HrPhone = "0911000018";
    private const string SiteCommanderPhone = "0911000019";
    private const string SiteQaQcPhone = "0911000020";
    private const string LegalPhone = "0911000015";
    private const string TenderQsPhone = "0911000026";
    private const string SourceCodePrefix = "KPI-MAU-";

    private sealed record Samples(Dictionary<string, TargetSample> Targets, List<LeadSample> SalesLeads);

    private sealed record TargetSample(decimal Target, decimal? ZeroScoreValue);

    private sealed record LeadSample(
        int MonthsAgo, int Day, string Name, string Company, string Phone, bool Converted, int ResponseHours, string Activity);

    public static void Seed(AppDbContext db)
    {
        var samples = Load();
        ApplySampleTargets(db, samples);
        var zone = DisplaySettings.ResolveTimeZone(db.SiteSettings.Select(item => item.DisplayTimeZoneId).FirstOrDefault());
        var today = DisplaySettings.TodayIn(zone);
        var thisMonth = new DateTime(today.Year, today.Month, 1);
        SeedSalesLeads(db, samples, thisMonth, zone);
        SeedSourceRecords(db, thisMonth.AddMonths(-1), zone);
        // Reviews exist only once someone (or this seeder) scored a month: then the samples ran already.
        if (db.KpiManagerReviews.Any()) return;
        var older = thisMonth.AddMonths(-2);
        var latest = thisMonth.AddMonths(-1);
        SeedMonth(db, older, reviewEveryone: true, lockReady: true);
        SeedMonth(db, latest, reviewEveryone: false, lockReady: false);
    }

    private static Samples Load()
    {
        var assembly = typeof(KpiSampleSeeder).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".kpi.development-samples.json", StringComparison.OrdinalIgnoreCase));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        return JsonSerializer.Deserialize<Samples>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("KPI development samples are empty.");
    }

    private static void ApplySampleTargets(AppDbContext db, Samples samples)
    {
        foreach (var definition in db.KpiDefinitions.Where(item => item.Version == 1).ToList())
        {
            if (!samples.Targets.TryGetValue(definition.Code, out var sample)) continue;
            definition.TargetValue ??= sample.Target;
            definition.ZeroScoreValue ??= definition.TargetDirection == KpiTargetDirection.LowerIsBetter ? sample.ZeroScoreValue : null;
        }
        db.SaveChanges();
    }

    private static void SeedSalesLeads(AppDbContext db, Samples samples, DateTime thisMonth, TimeZoneInfo zone)
    {
        var sale = db.Users.FirstOrDefault(user => user.PhoneNumber == SalesPhone);
        if (sale is null || db.Leads.Any(lead => lead.Note != null && lead.Note.StartsWith(SampleMarker))) return;
        foreach (var sample in samples.SalesLeads)
        {
            var localCreated = thisMonth.AddMonths(-sample.MonthsAgo).AddDays(sample.Day - 1).AddHours(9);
            var created = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localCreated, DateTimeKind.Unspecified), zone);
            var responded = created.AddHours(sample.ResponseHours);
            var lead = new Lead
            {
                Name = sample.Name,
                CompanyName = sample.Company,
                Phone = sample.Phone,
                SourceCode = "referral",
                SegmentCode = "commercial",
                Status = sample.Converted ? LeadStatus.Converted : LeadStatus.Contacted,
                OwnerUserId = sale.Id,
                Note = $"{SampleMarker} Lead mẫu cho màn hình KPI Kinh doanh.",
                ConvertedAt = sample.Converted ? responded.AddDays(5) : null,
                CreatedAt = created,
                UpdatedAt = responded,
            };
            lead.Activities.Add(new LeadActivity
            {
                Type = sample.ResponseHours <= 24 ? LeadActivityType.Call : LeadActivityType.Email,
                Content = sample.Activity,
                CreatedByUserId = sale.Id,
                CreatedAt = responded,
            });
            db.Leads.Add(lead);
        }
        db.SaveChanges();
    }

    /// <summary>
    /// Work of the site commander, the site QA/QC, the legal officer and the tender QS due in the
    /// last month, so their KPI shows numbers from real records: mostly on time, one late each.
    /// Added once; the codes start with <c>KPI-MAU-</c>.
    /// </summary>
    private static void SeedSourceRecords(AppDbContext db, DateTime month, TimeZoneInfo zone)
    {
        if (db.ConstructionTasks.Any(item => item.TaskCode.StartsWith(SourceCodePrefix))) return;
        var design = db.DesignProjects.Where(item => item.OperationalProjectId != null).OrderBy(item => item.Id).FirstOrDefault();
        if (design is null) return;
        int? UserId(string phone) => db.Users.Where(user => user.PhoneNumber == phone).Select(user => (int?)user.Id).FirstOrDefault();
        var first = DateOnly.FromDateTime(month);
        DateTime Utc(int day, int hour = 16) => TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(month.AddDays(day - 1).AddHours(hour), DateTimeKind.Unspecified), zone);

        if (UserId(SiteCommanderPhone) is { } commander)
        {
            foreach (var (code, name, due, done) in new[]
                     {
                         ("01", "Đổ bê tông móng trục A-C", 8, 7),
                         ("02", "Dựng cột thép tầng 1", 15, 15),
                         ("03", "Lắp kèo thép mái nhà xưởng", 22, 25),
                     })
                db.ConstructionTasks.Add(new ConstructionTask
                {
                    DesignProjectId = design.Id,
                    OperationalProjectId = design.OperationalProjectId!.Value,
                    TaskCode = $"{SourceCodePrefix}{code}",
                    Name = name,
                    PlannedStart = first,
                    PlannedEnd = first.AddDays(due - 1),
                    ActualStart = first,
                    ActualEnd = first.AddDays(done - 1),
                    ProgressPercent = 100,
                    Status = ConstructionTaskStatus.Completed,
                    OwnerUserId = commander,
                });
        }
        if (UserId(SiteQaQcPhone) is { } qaqc)
        {
            foreach (var (code, title, opened, verified) in new[]
                     {
                         ("01", "Bu lông neo chân cột thiếu đai ốc", 3, 6),
                         ("02", "Mối hàn kèo mái chưa đạt chiều cao", 10, 18),
                     })
                db.PunchItems.Add(new PunchItem
                {
                    DesignProjectId = design.Id,
                    OperationalProjectId = design.OperationalProjectId!.Value,
                    PunchCode = $"{SourceCodePrefix}{code}",
                    Title = title,
                    Location = "Nhà xưởng chính",
                    AssigneeUserId = qaqc,
                    Status = PunchStatus.Verified,
                    VerifiedAt = Utc(verified),
                    VerifiedByUserId = qaqc,
                    CreatedByUserId = qaqc,
                    UpdatedByUserId = qaqc,
                    CreatedAt = Utc(opened, 9),
                    UpdatedAt = Utc(verified),
                });
        }
        if (UserId(LegalPhone) is { } legal && design.OperationalProjectId is { } projectId)
        {
            // A project holds one permit of each type: use types it does not have yet.
            var used = db.PermitChecklistItems.Where(item => item.OperationalProjectId == projectId).Select(item => item.PermitTypeCode).ToList();
            var types = db.MasterDataOptions.Where(item => item.Category == "permit_type" && item.IsActive)
                .OrderBy(item => item.SortOrder).Select(item => item.Code).ToList().Except(used).Take(2).ToList();
            foreach (var (type, (due, issued)) in types.Zip(new[] { (12, 10), (26, 28) }))
                db.PermitChecklistItems.Add(new PermitChecklistItem
                {
                    OperationalProjectId = projectId,
                    DesignProjectId = design.Id,
                    PermitTypeCode = type,
                    Status = PermitStatus.Issued,
                    IssuingAgency = "Sở Xây dựng tỉnh Bình Dương",
                    OwnerUserId = legal,
                    TargetDeadline = Utc(due),
                    SubmittedAt = Utc(1, 9),
                    IssuedAt = Utc(issued),
                    Note = "Dữ liệu mẫu KPI Pháp lý (Development).",
                    CreatedByUserId = legal,
                    UpdatedByUserId = legal,
                });
        }
        var tender = db.Tenders.Where(item => item.Status != TenderStatus.Cancelled && item.ArchivedAt == null).OrderBy(item => item.Id).FirstOrDefault();
        if (UserId(TenderQsPhone) is { } tenderQs && tender is not null)
        {
            foreach (var (title, kind, due, done) in new[]
                     {
                         ("Bóc khối lượng BOQ dự thầu", TenderDocumentKind.Boq, 9, 8),
                         ("Biện pháp thi công", TenderDocumentKind.MethodStatement, 16, 16),
                         ("Tiến độ dự thầu", TenderDocumentKind.Schedule, 20, 23),
                     })
                db.TenderChecklistItems.Add(new TenderChecklistItem
                {
                    TenderId = tender.Id,
                    Title = title,
                    DocumentKind = kind,
                    SectionCode = TenderChecklistItem.DefaultSection(kind),
                    Status = TenderChecklistItemStatus.Done,
                    OwnerUserId = tenderQs,
                    InternalDeadline = Utc(due),
                    CompletedAt = Utc(done, 11),
                    SortOrder = 90 + due,
                });
        }
        db.SaveChanges();
    }

    private static void SeedMonth(AppDbContext db, DateTime month, bool reviewEveryone, bool lockReady)
    {
        var employees = KpiPeriodRules.MembersAsync(db, month.Year, month.Month, CancellationToken.None)
            .GetAwaiter().GetResult().Where(item => !item.HasPeriod).ToList();
        if (employees.Count == 0) return;
        var departments = db.RoleGroups.AsNoTracking().ToDictionary(item => item.Id, item => item.Code);

        var calculator = new KpiCalculator(db);
        var criteria = db.KpiManagerCriteria.AsNoTracking().Where(item => item.IsActive).OrderBy(item => item.SortOrder).ToList();
        var heads = db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.RoleEntity != null && user.RoleEntity.Code == RbacRoleCodes.DepartmentHead)
            .Select(user => new { user.Id, user.DepartmentRoleGroupId })
            .ToList();
        var board = db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.RoleEntity != null && user.RoleEntity.Code == RbacRoleCodes.BoardOfDirectors)
            .Select(user => (int?)user.Id).FirstOrDefault();
        var hr = db.Users.AsNoTracking().Where(user => user.PhoneNumber == HrPhone).Select(user => (int?)user.Id).FirstOrDefault();
        // The latest month is reviewed by the heads of Kinh doanh and Thiết kế only.
        var reviewedDepartments = new[] { RoleGroupCodes.Crm, RoleGroupCodes.Design };

        foreach (var employee in employees)
        {
            KpiPeriod period;
            try
            {
                period = calculator.CalculateAsync(month.Year, month.Month, employee.UserId, CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (KpiOperationException)
            {
                continue;
            }
            var department = employee.DepartmentId is { } id ? departments.GetValueOrDefault(id) : null;
            if (!reviewEveryone && !reviewedDepartments.Contains(department)) continue;
            var reviewer = heads.FirstOrDefault(head => head.DepartmentRoleGroupId == employee.DepartmentId)?.Id ?? board;
            if (reviewer is null || reviewer == employee.UserId || criteria.Count == 0) continue;
            var scored = criteria.Select((criterion, index) => new KpiCriterionSample(
                criterion.Code, criterion.NameKey, criterion.Weight, SampleScore(employee.UserId, index))).ToList();
            db.KpiManagerReviews.Add(new KpiManagerReview
            {
                KpiPeriodId = period.Id,
                ReviewerUserId = reviewer.Value,
                Score = KpiScoring.WeightedMean(scored.Select(item => (item.Weight, item.Score)))!.Value,
                CriteriaJson = JsonSerializer.Serialize(scored),
                Comment = "Đánh giá mẫu: hoàn thành đúng hạn phần lớn đầu việc, cần cập nhật hồ sơ lên hệ thống sớm hơn.",
                ReviewedAt = DateTime.UtcNow,
            });
            db.SaveChanges();
        }

        if (!lockReady || hr is null) return;
        var settings = db.KpiSettings.AsNoTracking().First();
        var periods = db.KpiPeriods.Include(item => item.ScoreSnapshots).Include(item => item.ManagerReview)
            .Where(item => item.Year == month.Year && item.Month == month.Month && item.Status == KpiPeriodStatus.Open)
            .ToList();
        foreach (var period in periods)
        {
            var employee = employees.FirstOrDefault(item => item.UserId == period.UserId);
            if (employee is null) continue;
            var result = KpiPeriodRules.Evaluate(period, employee.Position, settings);
            if (result.Blockers.Count == 0)
                KpiPeriodRules.Lock(period, result.Share, $"Chốt KPI tháng {month:MM/yyyy} (dữ liệu mẫu Development).", hr);
        }
        db.SaveChanges();
    }

    /// <summary>Plausible manager scores between 70 and 95 that differ per person and criterion.</summary>
    private static decimal SampleScore(int userId, int index) => 70 + (userId * 7 + index * 11) % 26;

    private sealed record KpiCriterionSample(string Code, string NameKey, decimal Weight, decimal Score);
}
