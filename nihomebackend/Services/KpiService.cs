using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed class KpiService(
    AppDbContext db,
    INotificationService notifications,
    IPermissionService permissions) : IKpiService
{
    public const string ReviewPermission = "analytics.kpi.review";
    public const string ViewAllPermission = "analytics.kpi.view.all";
    private const decimal WeightTolerance = 0.0001m;

    private sealed record Employee(int UserId, string Name, string RoleCode, string? RoleName, string? RoleLabelKey,
        int? DepartmentId, string? DepartmentLabelKey, int PositionId, string PositionCode, string PositionNameKey);

    /// <summary>Active employees whose role is mapped to an active position.</summary>
    private Task<List<Employee>> EmployeesAsync(CancellationToken ct) =>
        (from user in db.Users.AsNoTracking()
         where user.IsActive && user.RoleEntity != null
         join mapping in db.KpiPositionRoles.AsNoTracking() on user.RoleEntity!.Code equals mapping.RoleCode
         where mapping.KpiPosition.IsActive
         orderby user.FullName ?? user.Email
         select new Employee(
             user.Id,
             user.FullName ?? user.Email,
             user.RoleEntity!.Code,
             user.RoleEntity.Name,
             user.RoleEntity.LabelKey,
             user.Department != null && user.Department.IsActive ? user.DepartmentRoleGroupId : null,
             user.Department != null && user.Department.IsActive ? user.Department.LabelKey : null,
             mapping.KpiPositionId,
             mapping.KpiPosition.Code,
             mapping.KpiPosition.NameKey))
        .ToListAsync(ct);

    public async Task<IReadOnlyList<KpiUserOptionResponse>> ListEligibleUsersAsync(int callerUserId, CancellationToken ct = default)
    {
        var employees = await EmployeesAsync(ct);
        if (!await permissions.HasAsync(callerUserId, ViewAllPermission, ct))
        {
            var reviewer = await ReviewerAsync(callerUserId, ct);
            var positions = await db.KpiPositions.AsNoTracking().ToDictionaryAsync(item => item.Id, ct);
            employees = employees.Where(item => item.UserId == callerUserId ||
                reviewer is not null && CanReview(reviewer, item.UserId, item.DepartmentId, positions[item.PositionId])).ToList();
        }
        return employees.Select(item => new KpiUserOptionResponse
        {
            UserId = item.UserId,
            UserName = item.Name,
            PositionCode = item.PositionCode,
            PositionNameKey = item.PositionNameKey,
            RoleCode = item.RoleCode,
            RoleName = item.RoleName ?? item.RoleCode,
            RoleLabelKey = item.RoleLabelKey,
            DepartmentId = item.DepartmentId,
            DepartmentLabelKey = item.DepartmentLabelKey,
        }).ToList();
    }

    public async Task<KpiConfigurationResponse> GetConfigurationAsync(CancellationToken ct = default)
    {
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        var positions = await db.KpiPositions.AsNoTracking()
            .Include(item => item.Roles)
            .Include(item => item.Definitions)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Code)
            .ToListAsync(ct);
        var criteria = await db.KpiManagerCriteria.AsNoTracking()
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Code)
            .ToListAsync(ct);
        var roles = await db.Roles.AsNoTracking()
            .Where(item => !item.IsSystem && item.IsActive)
            .OrderBy(item => item.Name)
            .Select(item => new KpiRoleOptionResponse { Code = item.Code, Name = item.Name, LabelKey = item.LabelKey })
            .ToListAsync(ct);
        return new KpiConfigurationResponse
        {
            Settings = MapSettings(settings),
            Positions = positions.Select(MapPosition).ToList(),
            Criteria = criteria.Select(MapCriterion).ToList(),
            Roles = roles,
        };
    }

    public async Task<KpiSettingsResponse> UpdateSettingsAsync(
        UpdateKpiSettingsRequest request, int callerUserId, CancellationToken ct = default)
    {
        if (request.QuantitativeSharePercent is < 0 or > 100)
            throw new KpiOperationException(KpiErrorCodes.ShareInvalid,
                "Tỷ lệ định lượng phải là số nguyên từ 0 đến 100, ví dụ 70.", "quantitativeSharePercent");
        if (request.ScoreFloor is < 0 or >= 100)
            throw new KpiOperationException(KpiErrorCodes.FloorInvalid,
                "Điểm sàn phải từ 0 đến dưới 100, ví dụ 0.", "scoreFloor");
        if (request.ScoreCap is < 100 or > 1000)
            throw new KpiOperationException(KpiErrorCodes.CapInvalid,
                "Điểm trần phải từ 100 đến 1000, ví dụ 120.", "scoreCap");
        if (request.LockDayOfMonth is < 1 or > 28)
            throw new KpiOperationException(KpiErrorCodes.LockDayInvalid,
                "Ngày khóa kỳ phải từ 1 đến 28, ví dụ 5.", "lockDayOfMonth");
        var settings = await db.KpiSettings.OrderBy(item => item.Id).FirstOrDefaultAsync(ct)
            ?? throw new KpiOperationException(KpiErrorCodes.SettingsMissing, "Chưa có cài đặt KPI.");
        CrmConcurrency.Apply(db, settings, request.RowVersion);
        settings.QuantitativeSharePercent = request.QuantitativeSharePercent;
        settings.ScoreFloor = request.ScoreFloor;
        settings.ScoreCap = request.ScoreCap;
        settings.LockDayOfMonth = request.LockDayOfMonth;
        settings.AutoCalculationEnabled = request.AutoCalculationEnabled;
        settings.UpdatedAt = DateTime.UtcNow;
        settings.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return MapSettings(settings);
    }

    public async Task<KpiPositionResponse?> UpdatePositionAsync(
        int id, UpdateKpiPositionRequest request, int callerUserId, CancellationToken ct = default)
    {
        var position = await db.KpiPositions
            .Include(item => item.Roles)
            .Include(item => item.Definitions)
            .SingleOrDefaultAsync(item => item.Id == id, ct);
        if (position is null) return null;
        CrmConcurrency.Apply(db, position, request.RowVersion);

        if (request.QuantitativeSharePercent is < 0 or > 100)
            throw new KpiOperationException(KpiErrorCodes.ShareInvalid,
                "Tỷ lệ định lượng riêng phải từ 0 đến 100, hoặc để trống để dùng tỷ lệ chung.", "quantitativeSharePercent");
        var businessRoles = await db.Roles.AsNoTracking().Where(item => !item.IsSystem && item.IsActive)
            .Select(item => item.Code).ToListAsync(ct);
        var evaluator = request.EvaluatorRoleCode.Trim();
        if (!businessRoles.Contains(evaluator, StringComparer.OrdinalIgnoreCase))
            throw new KpiOperationException(KpiErrorCodes.EvaluatorRoleInvalid,
                "Vai trò người đánh giá phải là một vai trò đang hoạt động, ví dụ Trưởng bộ phận.", "evaluatorRoleCode");
        var roleCodes = request.RoleCodes.Select(item => item.Trim()).Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var unknownRole = roleCodes.FirstOrDefault(code => !businessRoles.Contains(code, StringComparer.OrdinalIgnoreCase));
        if (unknownRole is not null)
            throw new KpiOperationException(KpiErrorCodes.RoleUnknown,
                $"Vai trò {unknownRole} không tồn tại hoặc đã ngừng hoạt động.", "roleCodes");
        roleCodes = roleCodes.Select(code => businessRoles.First(role =>
            string.Equals(role, code, StringComparison.OrdinalIgnoreCase))).ToList();
        var takenElsewhere = await db.KpiPositionRoles.AsNoTracking()
            .Where(item => item.KpiPositionId != id && roleCodes.Contains(item.RoleCode))
            .Select(item => new { item.RoleCode, item.KpiPosition.Code })
            .FirstOrDefaultAsync(ct);
        if (takenElsewhere is not null)
            throw new KpiOperationException(KpiErrorCodes.RoleMappedElsewhere,
                $"Vai trò {takenElsewhere.RoleCode} đã gắn với vị trí {takenElsewhere.Code}. Gỡ ở vị trí đó trước.", "roleCodes");

        var changes = new List<(KpiDefinition Definition, UpdateKpiIndicatorRequest Request)>();
        foreach (var indicator in request.Indicators)
        {
            var definition = position.Definitions.SingleOrDefault(item => item.Id == indicator.Id)
                ?? throw new KpiOperationException(KpiErrorCodes.IndicatorUnknown,
                    "Chỉ số không thuộc vị trí này. Tải lại trang rồi thử lại.", "indicators");
            ValidateIndicator(definition, indicator);
            changes.Add((definition, indicator));
        }
        var activeWeight = position.Definitions.Sum(definition =>
        {
            var change = changes.FirstOrDefault(item => item.Definition.Id == definition.Id).Request;
            var isActive = change?.IsActive ?? definition.IsActive;
            return isActive ? change?.Weight ?? definition.Weight : 0m;
        });
        var anyActive = position.Definitions.Any(definition =>
            changes.FirstOrDefault(item => item.Definition.Id == definition.Id).Request?.IsActive ?? definition.IsActive);
        if ((request.IsActive || anyActive) && Math.Abs(activeWeight - 1m) > WeightTolerance)
            throw new KpiOperationException(KpiErrorCodes.WeightTotalInvalid,
                $"Tổng trọng số các chỉ số đang áp dụng phải bằng 100%, hiện là {activeWeight * 100m:0.##}%.", "indicators");

        var now = DateTime.UtcNow;
        foreach (var (definition, indicator) in changes)
        {
            var zero = indicator.TargetDirection == KpiTargetDirection.LowerIsBetter ? indicator.ZeroScoreValue : null;
            if (definition.Weight == indicator.Weight && definition.TargetValue == indicator.TargetValue &&
                definition.ZeroScoreValue == zero && definition.MinimumAcceptableScore == indicator.MinimumAcceptableScore &&
                definition.TargetDirection == indicator.TargetDirection && definition.IsActive == indicator.IsActive)
                continue;
            CrmConcurrency.Apply(db, definition, indicator.RowVersion);
            definition.Weight = indicator.Weight;
            definition.TargetValue = indicator.TargetValue;
            definition.ZeroScoreValue = zero;
            definition.MinimumAcceptableScore = indicator.MinimumAcceptableScore;
            definition.TargetDirection = indicator.TargetDirection;
            definition.IsActive = indicator.IsActive;
            definition.Version++;
            definition.UpdatedAt = now;
            definition.UpdatedByUserId = callerUserId;
        }

        db.KpiPositionRoles.RemoveRange(position.Roles.Where(role =>
            !roleCodes.Contains(role.RoleCode, StringComparer.OrdinalIgnoreCase)));
        foreach (var code in roleCodes.Where(code =>
                     !position.Roles.Any(role => string.Equals(role.RoleCode, code, StringComparison.OrdinalIgnoreCase))))
            db.KpiPositionRoles.Add(new KpiPositionRole { KpiPositionId = position.Id, RoleCode = code });
        position.IsActive = request.IsActive;
        position.QuantitativeSharePercent = request.QuantitativeSharePercent;
        position.EvaluatorRoleCode = businessRoles.First(role => string.Equals(role, evaluator, StringComparison.OrdinalIgnoreCase));
        position.UpdatedAt = now;
        position.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);

        var saved = await db.KpiPositions.AsNoTracking().Include(item => item.Roles).Include(item => item.Definitions)
            .SingleAsync(item => item.Id == id, ct);
        return MapPosition(saved);
    }

    private static void ValidateIndicator(KpiDefinition definition, UpdateKpiIndicatorRequest request)
    {
        var field = $"indicators[{definition.Code}]";
        if (request.Weight <= 0 || request.Weight > 1)
            throw new KpiOperationException(KpiErrorCodes.WeightInvalid,
                $"Trọng số của chỉ số {definition.Code} phải lớn hơn 0% và không quá 100%, ví dụ 40%.", field);
        if (request.TargetValue is { } target)
        {
            var invalid = request.TargetDirection == KpiTargetDirection.HigherIsBetter ? target <= 0 : target < 0;
            if (invalid)
                throw new KpiOperationException(KpiErrorCodes.TargetInvalid,
                    $"Mục tiêu của chỉ số {definition.Code} phải lớn hơn 0 (chiều cao hơn là tốt) hoặc từ 0 trở lên (chiều thấp hơn là tốt).", field);
            if (request.TargetDirection == KpiTargetDirection.LowerIsBetter)
            {
                if (target == 0 && request.ZeroScoreValue is null)
                    throw new KpiOperationException(KpiErrorCodes.ZeroScoreValueRequired,
                        $"Mục tiêu của chỉ số {definition.Code} là 0 nên phải nhập mức 0 điểm, ví dụ 3.", field);
                if (request.ZeroScoreValue is { } zero && zero <= target)
                    throw new KpiOperationException(KpiErrorCodes.ZeroScoreValueInvalid,
                        $"Mức 0 điểm của chỉ số {definition.Code} phải lớn hơn mục tiêu.", field);
            }
        }
        else if (request.TargetDirection == KpiTargetDirection.LowerIsBetter && request.ZeroScoreValue is <= 0)
        {
            throw new KpiOperationException(KpiErrorCodes.ZeroScoreValueInvalid,
                $"Mức 0 điểm của chỉ số {definition.Code} phải lớn hơn 0.", field);
        }
        if (request.MinimumAcceptableScore is < 0 or > 100)
            throw new KpiOperationException(KpiErrorCodes.ThresholdInvalid,
                $"Ngưỡng cảnh báo của chỉ số {definition.Code} phải từ 0 đến 100.", field);
    }

    public async Task<IReadOnlyList<KpiManagerCriterionResponse>> UpdateManagerCriteriaAsync(
        UpdateKpiManagerCriteriaRequest request, int callerUserId, CancellationToken ct = default)
    {
        var criteria = await db.KpiManagerCriteria.ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var item in request.Criteria)
        {
            var criterion = criteria.SingleOrDefault(row => row.Id == item.Id)
                ?? throw new KpiOperationException(KpiErrorCodes.IndicatorUnknown,
                    "Tiêu chí không tồn tại. Tải lại trang rồi thử lại.", "criteria");
            if (item.Weight <= 0 || item.Weight > 1)
                throw new KpiOperationException(KpiErrorCodes.WeightInvalid,
                    $"Trọng số tiêu chí {criterion.Code} phải lớn hơn 0% và không quá 100%, ví dụ 20%.", $"criteria[{criterion.Code}]");
            if (criterion.Weight == item.Weight && criterion.IsActive == item.IsActive) continue;
            CrmConcurrency.Apply(db, criterion, item.RowVersion);
            criterion.Weight = item.Weight;
            criterion.IsActive = item.IsActive;
            criterion.UpdatedAt = now;
            criterion.UpdatedByUserId = callerUserId;
        }
        var total = criteria.Where(item => item.IsActive).Sum(item => item.Weight);
        if (Math.Abs(total - 1m) > WeightTolerance)
            throw new KpiOperationException(KpiErrorCodes.CriteriaWeightTotalInvalid,
                $"Tổng trọng số các tiêu chí đang áp dụng phải bằng 100%, hiện là {total * 100m:0.##}%.", "criteria");
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return criteria.OrderBy(item => item.SortOrder).ThenBy(item => item.Code).Select(MapCriterion).ToList();
    }

    public async Task<KpiDashboardResponse> CalculateAsync(
        int year, int month, int userId, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var period = await new KpiCalculator(db).CalculateAsync(year, month, userId, ct);
        var lowScoreCount = await db.KpiScoreSnapshots.CountAsync(item =>
            item.KpiPeriodId == period.Id && item.UserId == userId &&
            item.Status == KpiScoreStatus.Available &&
            item.MinimumAcceptableScore != null &&
            item.Score < item.MinimumAcceptableScore, ct);
        if (lowScoreCount > 0 && !await db.Notifications.AnyAsync(item =>
            item.UserId == userId && item.Module == "analytics.kpi" &&
            item.RefEntityType == "KpiPeriod" && item.RefEntityId == period.Id, ct))
        {
            await notifications.NotifyFromTemplateAsync(
                userId,
                "kpi.low-score",
                new Dictionary<string, string>
                {
                    ["period"] = $"{year:D4}-{month:D2}",
                    ["count"] = lowScoreCount.ToString(CultureInfo.InvariantCulture),
                },
                "KpiPeriod",
                period.Id,
                $"/admin/kpi?year={year}&month={month}");
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetDashboardAsync(year, month, userId, callerUserId, ct))!;
    }

    public async Task<KpiDashboardResponse?> GetDashboardAsync(
        int year, int month, int userId, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var user = await KpiCalculator.UserPositionAsync(db, userId, ct);
        if (user is null) return null;
        var period = await db.KpiPeriods.AsNoTracking()
            .Include(item => item.LockedByUser)
            .Include(item => item.ScoreSnapshots)
            .Include(item => item.ManagerReview).ThenInclude(review => review!.ReviewerUser)
            .SingleOrDefaultAsync(item => item.Year == year && item.Month == month && item.UserId == userId, ct);
        if (period is null) return null;
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        var result = Evaluate(period, user.Position, settings);
        var snapshots = period.ScoreSnapshots.OrderBy(item => item.DefinitionCode).ToList();
        var availableWeight = snapshots.Where(item => item.Status == KpiScoreStatus.Available).Sum(item => item.DefinitionWeight);
        var canReview = period.Status == KpiPeriodStatus.Open && callerUserId != userId &&
            await ReviewerAsync(callerUserId, ct) is { } reviewer && user.Position is not null &&
            CanReview(reviewer, userId, user.DepartmentId, user.Position);
        var criteria = canReview
            ? await db.KpiManagerCriteria.AsNoTracking().Where(item => item.IsActive)
                .OrderBy(item => item.SortOrder).ThenBy(item => item.Code).ToListAsync(ct)
            : new List<KpiManagerCriterion>();
        var definitionIds = snapshots.Select(item => item.KpiDefinitionId).ToList();
        var sortOrder = await db.KpiDefinitions.AsNoTracking()
            .Where(item => definitionIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.SortOrder, ct);
        return new KpiDashboardResponse
        {
            PeriodId = period.Id,
            Year = year,
            Month = month,
            TimeZoneId = period.TimeZoneId,
            PeriodStatus = period.Status,
            PeriodRowVersion = CrmConcurrency.Encode(period.RowVersion),
            LockedAt = period.LockedAt,
            LockedByName = period.LockedByUser?.FullName ?? period.LockedByUser?.Email,
            LockNote = period.LockNote,
            UserId = userId,
            UserName = user.Name,
            RoleCode = user.RoleCode,
            PositionCode = user.Position?.Code,
            PositionNameKey = user.Position?.NameKey,
            QuantitativeScore = result.Quantitative,
            ManagerScore = period.ManagerReview?.Score,
            QuantitativeSharePercent = result.Share,
            TotalScore = result.Total,
            AvailableWeight = availableWeight,
            LastCalculatedAt = snapshots.Count == 0 ? null : snapshots.Max(item => item.CalculatedAt),
            Scores = snapshots
                .OrderBy(item => sortOrder.GetValueOrDefault(item.KpiDefinitionId))
                .ThenBy(item => item.DefinitionCode)
                .Select(item => MapScore(item, availableWeight)).ToList(),
            ManagerReview = period.ManagerReview is null ? null : MapReview(period.ManagerReview),
            Criteria = criteria.Select(MapCriterion).ToList(),
            CanReview = canReview,
            LockBlockers = period.Status == KpiPeriodStatus.Locked ? [] : result.Blockers,
        };
    }

    public async Task<bool> CanViewAsync(int callerUserId, int userId, CancellationToken ct = default)
    {
        if (callerUserId == userId || await permissions.HasAsync(callerUserId, ViewAllPermission, ct)) return true;
        var reviewer = await ReviewerAsync(callerUserId, ct);
        if (reviewer is null) return false;
        var user = await KpiCalculator.UserPositionAsync(db, userId, ct);
        return user?.Position is not null && CanReview(reviewer, userId, user.DepartmentId, user.Position);
    }

    public async Task<KpiDashboardResponse> ReviewAsync(
        int year, int month, SaveKpiManagerReviewRequest request, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        if (request.UserId == callerUserId)
            throw new KpiOperationException(KpiErrorCodes.ReviewSelf, "Không tự đánh giá KPI của chính mình.", "userId", forbidden: true);
        var user = await KpiCalculator.UserPositionAsync(db, request.UserId, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.UserNotFound,
                "Người dùng KPI không tồn tại hoặc đã ngừng hoạt động.", "userId");
        var reviewer = await ReviewerAsync(callerUserId, ct);
        if (reviewer is null || user.Position is null || !CanReview(reviewer, user.UserId, user.DepartmentId, user.Position))
            throw new KpiOperationException(KpiErrorCodes.ReviewNotAllowed,
                "Chỉ người đánh giá được cấu hình cho vị trí này (cùng phòng ban) hoặc Ban Giám đốc mới chấm được.",
                "userId", forbidden: true);
        var criteria = await db.KpiManagerCriteria.AsNoTracking().Where(item => item.IsActive)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Code).ToListAsync(ct);
        var scores = request.Scores.GroupBy(item => item.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last().Score, StringComparer.OrdinalIgnoreCase);
        if (criteria.Count == 0 || scores.Count != criteria.Count || criteria.Any(item => !scores.ContainsKey(item.Code)))
            throw new KpiOperationException(KpiErrorCodes.ReviewCriteriaMismatch,
                "Chấm đủ các tiêu chí đang áp dụng. Tải lại trang nếu danh sách tiêu chí vừa thay đổi.", "scores");
        if (scores.Values.Any(score => score is < 0 or > 100))
            throw new KpiOperationException(KpiErrorCodes.ReviewScoreInvalid,
                "Điểm mỗi tiêu chí phải từ 0 đến 100, ví dụ 85.", "scores");

        var period = await KpiCalculator.GetOrCreatePeriodAsync(db, year, month, user.UserId, ct);
        if (period.Status == KpiPeriodStatus.Locked)
            throw new KpiOperationException(KpiErrorCodes.PeriodLocked, "Kỳ KPI đã khóa nên không chấm lại được.");
        var scored = criteria.Select(item => new KpiCriterionScoreResponse
        {
            Code = item.Code,
            NameKey = item.NameKey,
            Weight = item.Weight,
            Score = scores[item.Code],
        }).ToList();
        var review = await db.KpiManagerReviews.SingleOrDefaultAsync(item => item.KpiPeriodId == period.Id, ct);
        if (review is null)
        {
            review = new KpiManagerReview { KpiPeriodId = period.Id };
            db.KpiManagerReviews.Add(review);
        }
        else
        {
            CrmConcurrency.Apply(db, review, request.RowVersion);
        }
        review.ReviewerUserId = callerUserId;
        review.Score = KpiScoring.WeightedMean(scored.Select(item => (item.Weight, item.Score)))!.Value;
        review.CriteriaJson = JsonSerializer.Serialize(scored);
        review.Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        review.ReviewedAt = DateTime.UtcNow;
        period.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetDashboardAsync(year, month, user.UserId, callerUserId, ct))!;
    }

    public async Task<KpiDashboardResponse?> LockAsync(
        int year, int month, LockKpiPeriodRequest request, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var note = RequireLockNote(request.Note);
        var targetUserId = request.UserId ?? callerUserId;
        var period = await PeriodsForEvaluation(year, month).SingleOrDefaultAsync(item => item.UserId == targetUserId, ct);
        if (period is null) return null;
        if (period.Status == KpiPeriodStatus.Locked)
            throw new KpiOperationException(KpiErrorCodes.PeriodLocked, "Kỳ KPI đã được khóa.");
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        var user = await KpiCalculator.UserPositionAsync(db, targetUserId, ct);
        var result = Evaluate(period, user?.Position, settings);
        if (result.Blockers.Count > 0) throw LockBlocked(result.Blockers[0]);
        CrmConcurrency.Apply(db, period, request.RowVersion);
        Lock(period, result.Share, note, callerUserId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetDashboardAsync(year, month, targetUserId, callerUserId, ct);
    }

    public async Task<KpiLockReadinessResponse> GetLockReadinessAsync(int year, int month, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var (rows, _) = await ReadinessAsync(year, month, tracked: false, ct);
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        return new KpiLockReadinessResponse
        {
            Year = year,
            Month = month,
            LockDeadline = new DateOnly(year, month, 1).AddMonths(1).AddDays(settings.LockDayOfMonth - 1),
            Rows = rows,
        };
    }

    public async Task<KpiLockAllResponse> LockAllAsync(
        int year, int month, LockAllKpiPeriodsRequest request, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var note = RequireLockNote(request.Note);
        var (rows, ready) = await ReadinessAsync(year, month, tracked: true, ct);
        foreach (var (period, share) in ready) Lock(period, share, note, callerUserId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return new KpiLockAllResponse
        {
            LockedCount = ready.Count,
            AlreadyLockedCount = rows.Count(item => item.Status == "Locked"),
            Blocked = rows.Where(item => item.Status == "Blocked").ToList(),
        };
    }

    /// <summary>Every employee with a position or a period in the month, and whether their period can be locked.</summary>
    private async Task<(List<KpiLockReadinessRow> Rows, List<(KpiPeriod Period, int Share)> Ready)> ReadinessAsync(
        int year, int month, bool tracked, CancellationToken ct)
    {
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        var employees = await EmployeesAsync(ct);
        var positions = await db.KpiPositions.AsNoTracking().ToDictionaryAsync(item => item.Id, ct);
        var query = PeriodsForEvaluation(year, month).Include(item => item.User);
        var periods = await (tracked ? query : query.AsNoTracking()).ToListAsync(ct);
        var rows = new List<KpiLockReadinessRow>();
        var ready = new List<(KpiPeriod, int)>();
        var userIds = employees.Select(item => item.UserId).Union(periods.Select(item => item.UserId)).Distinct();
        foreach (var userId in userIds)
        {
            var employee = employees.FirstOrDefault(item => item.UserId == userId);
            var period = periods.FirstOrDefault(item => item.UserId == userId);
            var position = employee is null ? null : positions[employee.PositionId];
            var row = new KpiLockReadinessRow
            {
                UserId = userId,
                UserName = employee?.Name ?? period?.User.FullName ?? period?.User.Email ?? string.Empty,
                PositionCode = employee?.PositionCode ?? string.Empty,
                PositionNameKey = employee?.PositionNameKey ?? string.Empty,
            };
            if (period is null)
            {
                row.Status = "Blocked";
                row.Blockers.Add(KpiErrorCodes.NotCalculated);
            }
            else
            {
                var result = Evaluate(period, position, settings);
                row.TotalScore = result.Total;
                if (period.Status == KpiPeriodStatus.Locked) row.Status = "Locked";
                else if (result.Blockers.Count > 0)
                {
                    row.Status = "Blocked";
                    row.Blockers.AddRange(result.Blockers);
                }
                else
                {
                    row.Status = "Ready";
                    ready.Add((period, result.Share));
                }
            }
            rows.Add(row);
        }
        return (rows.OrderBy(item => item.Status == "Blocked" ? 0 : item.Status == "Ready" ? 1 : 2)
            .ThenBy(item => item.UserName).ToList(), ready);
    }

    private IQueryable<KpiPeriod> PeriodsForEvaluation(int year, int month) => db.KpiPeriods
        .Include(item => item.ScoreSnapshots)
        .Include(item => item.ManagerReview)
        .Where(item => item.Year == year && item.Month == month);

    private sealed record Evaluation(int Share, decimal? Quantitative, decimal? Total, List<string> Blockers);

    /// <summary>Totals and lock blockers of a period, with the frozen share once locked.</summary>
    private static Evaluation Evaluate(KpiPeriod period, KpiPosition? position, KpiSettings settings)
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
        if (snapshots.Count == 0) blockers.Add(KpiErrorCodes.NotCalculated);
        if (snapshots.Any(item => item.Status == KpiScoreStatus.MissingConfiguration)) blockers.Add(KpiErrorCodes.LockMissingConfiguration);
        if (snapshots.Any(item => item.Status == KpiScoreStatus.DataError)) blockers.Add(KpiErrorCodes.LockDataError);
        if (snapshots.Count > 0 && share > 0 && quantitative is null) blockers.Add(KpiErrorCodes.LockNoQuantitativeData);
        if (share < 100 && manager is null) blockers.Add(KpiErrorCodes.LockReviewMissing);
        return new Evaluation(share, quantitative, KpiScoring.Total(share, quantitative, manager), blockers);
    }

    private static void Lock(KpiPeriod period, int share, string note, int callerUserId)
    {
        period.Status = KpiPeriodStatus.Locked;
        period.QuantitativeSharePercent = share;
        period.LockedAt = DateTime.UtcNow;
        period.LockedByUserId = callerUserId;
        period.LockNote = note;
        period.UpdatedAt = DateTime.UtcNow;
    }

    private static string RequireLockNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length < 3)
            throw new KpiOperationException(KpiErrorCodes.LockNoteRequired,
                "Lý do khóa kỳ KPI phải có ít nhất 3 ký tự, ví dụ \"Chốt KPI tháng 11\".", "note");
        return note.Trim();
    }

    private static KpiOperationException LockBlocked(string code) => new(code, code switch
    {
        KpiErrorCodes.NotCalculated => "Kỳ KPI chưa có kết quả tính. Bấm Tính KPI trước khi khóa.",
        KpiErrorCodes.LockMissingConfiguration => "Còn chỉ số chưa có mục tiêu. Quản trị viên nhập mục tiêu rồi tính lại.",
        KpiErrorCodes.LockDataError => "Còn chỉ số có dữ liệu nguồn lỗi. Sửa dữ liệu nguồn rồi tính lại.",
        KpiErrorCodes.LockNoQuantitativeData => "Chưa có chỉ số định lượng nào có dữ liệu trong kỳ.",
        _ => "Chưa có đánh giá của quản lý trực tiếp cho kỳ này.",
    });

    private sealed record Reviewer(int UserId, string RoleCode, int? DepartmentId);

    private async Task<Reviewer?> ReviewerAsync(int callerUserId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(callerUserId, ReviewPermission, ct)) return null;
        return await db.Users.AsNoTracking().Where(item => item.Id == callerUserId && item.IsActive)
            .Select(item => new Reviewer(item.Id,
                item.RoleEntity != null ? item.RoleEntity.Code : item.Role.ToString(),
                item.DepartmentRoleGroupId))
            .SingleOrDefaultAsync(ct);
    }

    /// <summary>
    /// The position's evaluator role in the employee's own department, or the board (BGĐ), scores
    /// the manager part; nobody scores themselves.
    /// </summary>
    private static bool CanReview(Reviewer reviewer, int userId, int? userDepartmentId, KpiPosition position) =>
        reviewer.UserId != userId &&
        (string.Equals(reviewer.RoleCode, RbacRoleCodes.BoardOfDirectors, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(reviewer.RoleCode, position.EvaluatorRoleCode, StringComparison.OrdinalIgnoreCase) &&
         reviewer.DepartmentId is not null && reviewer.DepartmentId == userDepartmentId);

    private static void ValidatePeriod(int year, int month)
    {
        if (year is < 2020 or > 2100 || month is < 1 or > 12)
            throw new KpiOperationException(KpiErrorCodes.PeriodInvalid, "Kỳ KPI không hợp lệ.", "month");
    }

    private static KpiSettingsResponse MapSettings(KpiSettings item) => new()
    {
        QuantitativeSharePercent = item.QuantitativeSharePercent,
        ScoreFloor = item.ScoreFloor,
        ScoreCap = item.ScoreCap,
        LockDayOfMonth = item.LockDayOfMonth,
        AutoCalculationEnabled = item.AutoCalculationEnabled,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static KpiPositionResponse MapPosition(KpiPosition item) => new()
    {
        Id = item.Id,
        Code = item.Code,
        NameKey = item.NameKey,
        SortOrder = item.SortOrder,
        IsActive = item.IsActive,
        QuantitativeSharePercent = item.QuantitativeSharePercent,
        EvaluatorRoleCode = item.EvaluatorRoleCode,
        RoleCodes = item.Roles.Select(role => role.RoleCode).OrderBy(code => code).ToList(),
        Indicators = item.Definitions.OrderBy(definition => definition.SortOrder).ThenBy(definition => definition.Code)
            .Select(MapDefinition).ToList(),
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static KpiDefinitionResponse MapDefinition(KpiDefinition item)
    {
        var metric = KpiCalculator.Metrics.GetValueOrDefault(item.MetricCode);
        return new KpiDefinitionResponse
        {
            Id = item.Id,
            Code = item.Code,
            NameKey = item.NameKey,
            SourceModule = item.SourceModule,
            MetricCode = item.MetricCode,
            Unit = (metric?.Unit ?? KpiMetricUnit.Points).ToString(),
            HasSource = metric?.Calculate is not null,
            Weight = item.Weight,
            TargetValue = item.TargetValue,
            ZeroScoreValue = item.ZeroScoreValue,
            MinimumAcceptableScore = item.MinimumAcceptableScore,
            TargetDirection = item.TargetDirection,
            Version = item.Version,
            IsActive = item.IsActive,
            RowVersion = CrmConcurrency.Encode(item.RowVersion),
        };
    }

    private static KpiManagerCriterionResponse MapCriterion(KpiManagerCriterion item) => new()
    {
        Id = item.Id,
        Code = item.Code,
        NameKey = item.NameKey,
        Weight = item.Weight,
        SortOrder = item.SortOrder,
        IsActive = item.IsActive,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static KpiManagerReviewResponse MapReview(KpiManagerReview item) => new()
    {
        ReviewerUserId = item.ReviewerUserId,
        ReviewerName = item.ReviewerUser?.FullName ?? item.ReviewerUser?.Email ?? string.Empty,
        Score = item.Score,
        Comment = item.Comment,
        ReviewedAt = item.ReviewedAt,
        Criteria = JsonSerializer.Deserialize<List<KpiCriterionScoreResponse>>(item.CriteriaJson) ?? [],
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static KpiScoreResponse MapScore(KpiScoreSnapshot item, decimal availableWeight) => new()
    {
        Id = item.Id,
        DefinitionId = item.KpiDefinitionId,
        Code = item.DefinitionCode,
        NameKey = item.DefinitionNameKey,
        SourceModule = item.SourceModule,
        Unit = (KpiCalculator.Metrics.GetValueOrDefault(item.MetricCode)?.Unit ?? KpiMetricUnit.Points).ToString(),
        Weight = item.DefinitionWeight,
        EffectiveWeight = item.Status == KpiScoreStatus.Available && availableWeight > 0
            ? Math.Round(item.DefinitionWeight / availableWeight, 4)
            : null,
        TargetValue = item.TargetValue,
        ZeroScoreValue = item.ZeroScoreValue,
        TargetDirection = item.TargetDirection,
        MinimumAcceptableScore = item.MinimumAcceptableScore,
        RawValue = item.RawValue,
        Numerator = item.Numerator,
        Denominator = item.Denominator,
        Score = item.Score,
        WeightedScore = item.WeightedScore,
        Status = item.Status,
        EvidenceJson = item.EvidenceJson,
        DefinitionVersion = item.DefinitionVersion,
        CalculatedAt = item.CalculatedAt,
    };
}
