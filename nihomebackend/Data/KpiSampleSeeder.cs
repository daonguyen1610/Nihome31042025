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
        foreach (var definition in db.KpiDefinitions.Where(item => item.Version == 1 && item.TargetValue == null).ToList())
        {
            if (!samples.Targets.TryGetValue(definition.Code, out var sample)) continue;
            definition.TargetValue = sample.Target;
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

    private static void SeedMonth(AppDbContext db, DateTime month, bool reviewEveryone, bool lockReady)
    {
        var existing = db.KpiPeriods.Where(item => item.Year == month.Year && item.Month == month.Month)
            .Select(item => item.UserId).ToHashSet();
        var employees = (from user in db.Users.AsNoTracking()
                         where user.IsActive && user.RoleEntity != null
                         join mapping in db.KpiPositionRoles.AsNoTracking() on user.RoleEntity!.Code equals mapping.RoleCode
                         where mapping.KpiPosition.IsActive
                         select new
                         {
                             user.Id,
                             user.DepartmentRoleGroupId,
                             Department = user.Department != null ? user.Department.Code : null,
                             mapping.KpiPosition.QuantitativeSharePercent,
                         })
            .ToList()
            .Where(item => !existing.Contains(item.Id))
            .ToList();
        if (employees.Count == 0) return;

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
                period = calculator.CalculateAsync(month.Year, month.Month, employee.Id, CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (KpiOperationException)
            {
                continue;
            }
            if (!reviewEveryone && (employee.Department is null || !reviewedDepartments.Contains(employee.Department))) continue;
            var reviewer = heads.FirstOrDefault(head => head.DepartmentRoleGroupId == employee.DepartmentRoleGroupId)?.Id ?? board;
            if (reviewer is null || reviewer == employee.Id || criteria.Count == 0) continue;
            var scored = criteria.Select((criterion, index) => new KpiCriterionSample(
                criterion.Code, criterion.NameKey, criterion.Weight, SampleScore(employee.Id, index))).ToList();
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
        foreach (var period in periods.Where(item => employees.Any(employee => employee.Id == item.UserId)))
        {
            var quantitative = KpiScoring.WeightedMean(period.ScoreSnapshots
                .Where(item => item.Status == KpiScoreStatus.Available && item.Score.HasValue)
                .Select(item => (item.DefinitionWeight, item.Score!.Value)));
            var blocked = period.ScoreSnapshots.Any(item =>
                item.Status is KpiScoreStatus.MissingConfiguration or KpiScoreStatus.DataError) ||
                quantitative is null || period.ManagerReview is null;
            if (blocked) continue;
            period.Status = KpiPeriodStatus.Locked;
            period.QuantitativeSharePercent = employees.Single(employee => employee.Id == period.UserId)
                .QuantitativeSharePercent ?? settings.QuantitativeSharePercent;
            period.LockedAt = DateTime.UtcNow;
            period.LockedByUserId = hr;
            period.LockNote = $"Chốt KPI tháng {month:MM/yyyy} (dữ liệu mẫu Development).";
        }
        db.SaveChanges();
    }

    /// <summary>Plausible manager scores between 70 and 95 that differ per person and criterion.</summary>
    private static decimal SampleScore(int userId, int index) => 70 + (userId * 7 + index * 11) % 26;

    private sealed record KpiCriterionSample(string Code, string NameKey, decimal Weight, decimal Score);
}
