using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>An employee scored in a month, with the position and department that count for that month.</summary>
public sealed record KpiMember(
    int UserId,
    string Name,
    string RoleCode,
    string? RoleName,
    string? RoleLabelKey,
    int? DepartmentId,
    string? DepartmentLabelKey,
    KpiPosition Position,
    bool IsActive,
    bool HasPeriod);

/// <summary>
/// The rules of a KPI month shared by scoring, review, lock and the sample seed: who is scored with
/// which position, what the total is and what still prevents the lock.
/// </summary>
public static class KpiPeriodRules
{
    public sealed record Evaluation(int Share, decimal? Quantitative, decimal? Total, List<string> Blockers);

    /// <summary>
    /// The people scored in a month. While the month runs, an active employee has the position of
    /// their current role. Once it has ended, or the employee has left, the position stored on the
    /// period stays: a later role change never reinterprets an earlier month.
    /// </summary>
    public static async Task<List<KpiMember>> MembersAsync(
        AppDbContext db, int year, int month, CancellationToken ct, int? userId = null)
    {
        var users = await (
            from user in db.Users.AsNoTracking()
            where userId == null || user.Id == userId
            join monthPeriod in db.KpiPeriods.AsNoTracking().Where(item => item.Year == year && item.Month == month)
                on user.Id equals monthPeriod.UserId into periods
            from period in periods.DefaultIfEmpty()
            where user.IsActive || period != null
            orderby user.FullName ?? user.Email
            select new
            {
                user.Id,
                user.IsActive,
                Name = user.FullName ?? user.Email,
                RoleCode = user.RoleEntity != null ? user.RoleEntity.Code : user.Role.ToString(),
                RoleName = user.RoleEntity != null ? user.RoleEntity.Name : null,
                RoleLabelKey = user.RoleEntity != null ? user.RoleEntity.LabelKey : null,
                user.DepartmentRoleGroupId,
                HasPeriod = period != null,
                StoredPositionId = period != null ? period.KpiPositionId : null,
                StoredDepartmentId = period != null ? period.DepartmentRoleGroupId : null,
                IsClosed = period != null && (period.Status == KpiPeriodStatus.Locked || period.PeriodEndUtc <= DateTime.UtcNow),
            }).ToListAsync(ct);
        var positions = await db.KpiPositions.AsNoTracking().ToDictionaryAsync(item => item.Id, ct);
        var positionByRole = await db.KpiPositionRoles.AsNoTracking().Where(item => item.KpiPosition.IsActive)
            .ToDictionaryAsync(item => item.RoleCode, item => item.KpiPositionId, StringComparer.OrdinalIgnoreCase, ct);
        var departmentLabels = await db.RoleGroups.AsNoTracking().Where(item => item.IsActive)
            .ToDictionaryAsync(item => item.Id, item => item.LabelKey, ct);

        var members = new List<KpiMember>();
        foreach (var user in users)
        {
            int? current = user.IsActive && positionByRole.TryGetValue(user.RoleCode, out var mapped) ? mapped : null;
            var useStored = user.StoredPositionId is not null && (user.IsClosed || current is null);
            var positionId = useStored ? user.StoredPositionId : current;
            if (positionId is null) continue;
            var departmentId = useStored ? user.StoredDepartmentId ?? user.DepartmentRoleGroupId : user.DepartmentRoleGroupId;
            var departmentLabel = departmentId is { } id ? departmentLabels.GetValueOrDefault(id) : null;
            members.Add(new KpiMember(user.Id, user.Name, user.RoleCode, user.RoleName, user.RoleLabelKey,
                departmentId, departmentLabel, positions[positionId.Value], user.IsActive, user.HasPeriod));
        }
        return members;
    }

    public static async Task<KpiMember?> MemberAsync(AppDbContext db, int year, int month, int userId, CancellationToken ct) =>
        (await MembersAsync(db, year, month, ct, userId)).SingleOrDefault();

    /// <summary>The member's period of the month, created when missing, carrying the member's position.</summary>
    public static async Task<KpiPeriod> GetOrCreatePeriodAsync(
        AppDbContext db, int year, int month, KpiMember member, CancellationToken ct)
    {
        var period = await db.KpiPeriods.SingleOrDefaultAsync(item =>
            item.Year == year && item.Month == month && item.UserId == member.UserId, ct);
        if (period is null)
        {
            var timeZone = await DisplaySettings.ZoneAsync(db, ct);
            var localStart = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified);
            period = new KpiPeriod
            {
                Year = year,
                Month = month,
                UserId = member.UserId,
                TimeZoneId = DisplaySettings.CanonicalTimeZoneId(timeZone.Id),
                PeriodStartUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone),
                PeriodEndUtc = TimeZoneInfo.ConvertTimeToUtc(localStart.AddMonths(1), timeZone),
            };
            db.KpiPeriods.Add(period);
        }
        if (period.Status == KpiPeriodStatus.Open)
        {
            period.KpiPositionId = member.Position.Id;
            period.DepartmentRoleGroupId = member.DepartmentId;
        }
        await db.SaveChangesAsync(ct);
        return period;
    }

    /// <summary>Totals and lock blockers of a period, with the frozen share once locked.</summary>
    public static Evaluation Evaluate(KpiPeriod period, KpiPosition? position, KpiSettings settings)
    {
        var share = period.Status == KpiPeriodStatus.Locked && period.QuantitativeSharePercent is { } frozen
            ? frozen
            : position?.QuantitativeSharePercent ?? settings.QuantitativeSharePercent;
        var snapshots = period.ScoreSnapshots;
        var quantitative = KpiScoring.WeightedMean(snapshots
            .Where(item => item.Status == KpiScoreStatus.Available && item.Score.HasValue)
            .Select(item => (item.DefinitionWeight, item.Score!.Value)));
        var manager = period.ManagerReview?.Score;
        var blockers = new List<string>();
        if (period.PeriodEndUtc > DateTime.UtcNow) blockers.Add(KpiErrorCodes.LockMonthNotEnded);
        if (snapshots.Count == 0) blockers.Add(KpiErrorCodes.NotCalculated);
        // Scores must cover the whole month, the configuration in force now and every approved exclusion.
        else if (period.PeriodEndUtc <= DateTime.UtcNow && snapshots.Min(item => item.CalculatedAt) is var calculated &&
                 (calculated < period.PeriodEndUtc || calculated < settings.ScoringUpdatedAt || calculated < position?.UpdatedAt ||
                  period.Exclusions.Any(item => item.Status == KpiAppealStatus.Approved && calculated < item.DecidedAt)))
            blockers.Add(KpiErrorCodes.LockRecalculate);
        if (snapshots.Any(item => item.Status == KpiScoreStatus.MissingConfiguration)) blockers.Add(KpiErrorCodes.LockMissingConfiguration);
        if (snapshots.Any(item => item.Status == KpiScoreStatus.DataError)) blockers.Add(KpiErrorCodes.LockDataError);
        if (settings.RequireQuantitativeData && snapshots.Count > 0 && share > 0 && quantitative is null)
            blockers.Add(KpiErrorCodes.LockNoQuantitativeData);
        if (share < 100 && manager is null) blockers.Add(KpiErrorCodes.LockReviewMissing);
        if (period.Complaints.Any(item => item.Status == KpiAppealStatus.Open)) blockers.Add(KpiErrorCodes.LockComplaintOpen);
        if (period.Exclusions.Any(item => item.Status == KpiAppealStatus.Open)) blockers.Add(KpiErrorCodes.LockExclusionPending);
        return new Evaluation(share, quantitative, KpiScoring.Total(share, quantitative, manager), blockers);
    }

    public static void Lock(KpiPeriod period, int share, string note, int? callerUserId)
    {
        period.Status = KpiPeriodStatus.Locked;
        period.QuantitativeSharePercent = share;
        period.LockedAt = DateTime.UtcNow;
        period.LockedByUserId = callerUserId;
        period.LockNote = note;
        period.UpdatedAt = DateTime.UtcNow;
    }
}
