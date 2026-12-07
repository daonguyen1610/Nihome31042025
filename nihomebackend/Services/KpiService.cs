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
    KpiCalculator calculator,
    TranslationService translations,
    INotificationService notifications,
    IPermissionService permissions,
    ILogger<KpiService> logger) : IKpiService
{
    public const string ReviewPermission = "analytics.kpi.review";
    public const string ViewAllPermission = "analytics.kpi.view.all";
    public const string LockPermission = "analytics.kpi.lock";
    public const string ApproveExclusionPermission = "analytics.kpi.exclusions.approve";
    private const string ExclusionReasonCategory = "kpi_exclusion_reason";
    private const string RevisionReasonCategory = "drawing_revision_reason";
    private const decimal WeightTolerance = 0.0001m;
    private static readonly string[] Languages = ["vi", "en", "zh", "ja"];

    public async Task<IReadOnlyList<KpiUserOptionResponse>> ListEligibleUsersAsync(
        int? year, int? month, int callerUserId, CancellationToken ct = default)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        ValidatePeriod(year ?? today.Year, month ?? today.Month);
        var members = await VisibleMembersAsync(year ?? today.Year, month ?? today.Month, callerUserId, ct);
        return members.Where(item => item.IsActive || year is not null).Select(item => new KpiUserOptionResponse
        {
            UserId = item.UserId,
            UserName = item.Name,
            PositionCode = item.Position.Code,
            PositionNameKey = item.Position.NameKey,
            RoleCode = item.RoleCode,
            RoleName = item.RoleName ?? item.RoleCode,
            RoleLabelKey = item.RoleLabelKey,
            DepartmentId = item.DepartmentLabelKey is null ? null : item.DepartmentId,
            DepartmentLabelKey = item.DepartmentLabelKey,
        }).ToList();
    }

    /// <summary>The month's employees the caller may see: everyone, or themselves and the people they review.</summary>
    private async Task<List<KpiMember>> VisibleMembersAsync(int year, int month, int callerUserId, CancellationToken ct)
    {
        var members = await KpiPeriodRules.MembersAsync(db, year, month, ct);
        if (await permissions.HasAsync(callerUserId, ViewAllPermission, ct)) return members;
        var reviewer = await ReviewerAsync(callerUserId, ct);
        return members.Where(item => item.UserId == callerUserId || reviewer is not null && CanReview(reviewer, item)).ToList();
    }

    /// <summary>
    /// For a month that has ended, only the people who were at work then. The daily job gives everyone
    /// at work a period in the running month, so someone without one had not joined or had left.
    /// </summary>
    private async Task<List<KpiMember>> EmployedMembersAsync(int year, int month, int callerUserId, CancellationToken ct)
    {
        var members = await VisibleMembersAsync(year, month, callerUserId, ct);
        return new DateOnly(year, month, 1).AddMonths(1) <= await DisplaySettings.TodayAsync(db, ct)
            ? members.Where(item => item.HasPeriod).ToList()
            : members;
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
            .Select(item => new KpiOptionResponse { Code = item.Code, Name = item.Name, LabelKey = item.LabelKey })
            .ToListAsync(ct);
        var revisionReasons = await RevisionReasonsAsync(ct);
        var response = new KpiConfigurationResponse
        {
            Settings = MapSettings(settings),
            Positions = positions.Select(MapPosition).ToList(),
            Criteria = criteria.Select(MapCriterion).ToList(),
            Roles = roles,
            RevisionReasons = revisionReasons,
            EvaluatorRoleCodes = await EvaluatorRoles().ToListAsync(ct),
            Metrics = KpiMetrics.All.Where(item => item.Value.Load is not null)
                .Select(item => new KpiMetricResponse
                {
                    Code = item.Key,
                    Unit = item.Value.Unit.ToString(),
                    SourceModule = item.Value.SourceModule,
                }).ToList(),
        };
        await FillNamesAsync([.. response.Positions, .. response.Positions.SelectMany(item => item.Indicators), .. response.Criteria], ct);
        return response;
    }

    private async Task FillNamesAsync(List<IKpiNamed> items, CancellationToken ct)
    {
        var keys = items.Select(item => item.NameKey).ToList();
        var names = (await db.Translations.AsNoTracking().Where(row => keys.Contains(row.Key)).ToListAsync(ct)).ToLookup(row => row.Key);
        foreach (var item in items)
            item.Names = names[item.NameKey].ToDictionary(row => row.LanguageCode, row => row.Value);
    }

    /// <summary>Active business roles holding the permission to score, in any department.</summary>
    private IQueryable<string> EvaluatorRoles() => db.Roles.AsNoTracking()
        .Where(role => !role.IsSystem && role.IsActive && db.RolePermissions.Any(grant => grant.RoleId == role.Id &&
            grant.Permission.Module + RbacConventions.CodeSeparator + grant.Permission.Action == ReviewPermission))
        .Select(role => role.Code);

    /// <summary>
    /// Adds an item, turned off and without weight until the administrator sets it up, or changes the
    /// name and order of an existing one. Items are never deleted: earlier months refer to them.
    /// </summary>
    public async Task<int> SaveCatalogueItemAsync(
        SaveKpiCatalogueItemRequest request, int callerUserId, CancellationToken ct = default)
    {
        var names = request.Names.Where(item => !string.IsNullOrWhiteSpace(item.Value))
            .ToDictionary(item => item.Key, item => item.Value!.Trim());
        if (!names.TryGetValue("vi", out var vietnamese) || names.Keys.Any(language => !Languages.Contains(language)) ||
            names.Values.Any(name => name.Length is < 2 or > 100))
            throw new KpiOperationException(KpiErrorCodes.NameInvalid,
                "Nhập tên tiếng Việt, mỗi tên từ 2 đến 100 ký tự.", "names");
        // Other languages are translated later in Content translations; a new item has none yet.
        names.Remove("vi");

        var now = DateTime.UtcNow;
        var code = $"CUSTOM_{Guid.NewGuid():N}"[..19].ToUpperInvariant();
        IConcurrencyTracked item;
        string nameKey;
        switch (request.Kind)
        {
            case KpiCatalogueKind.Position:
                var position = request.Id is null
                    ? new KpiPosition { Code = code, NameKey = $"kpi.position.{code}", IsActive = false, EvaluatorRoleCode = await DefaultEvaluatorAsync(ct) }
                    : await db.KpiPositions.SingleOrDefaultAsync(row => row.Id == request.Id, ct) ?? throw Unknown();
                position.SortOrder = request.SortOrder;
                (item, nameKey) = (position, position.NameKey);
                break;
            case KpiCatalogueKind.Criterion:
                var criterion = request.Id is null
                    ? new KpiManagerCriterion { Code = code, NameKey = $"kpi.criterion.{code}", IsActive = false }
                    : await db.KpiManagerCriteria.SingleOrDefaultAsync(row => row.Id == request.Id, ct) ?? throw Unknown();
                criterion.SortOrder = request.SortOrder;
                (item, nameKey) = (criterion, criterion.NameKey);
                break;
            default:
                var definition = request.Id is null
                    ? await NewIndicatorAsync(request, code, callerUserId, ct)
                    : await db.KpiDefinitions.SingleOrDefaultAsync(row => row.Id == request.Id, ct) ?? throw Unknown();
                definition.SortOrder = request.SortOrder;
                (item, nameKey) = (definition, definition.NameKey);
                break;
        }
        if (request.Id is null) db.Add(item);
        else
        {
            // Someone else saved the item after this form was opened; the save also gives it a new version.
            if (string.IsNullOrWhiteSpace(request.RowVersion))
                throw new KpiOperationException(KpiErrorCodes.RowVersionRequired,
                    "Thiếu phiên bản dữ liệu. Vui lòng tải lại trang trước khi lưu.", "rowVersion");
            CrmConcurrency.EnsureMatches(item.RowVersion, request.RowVersion);
            CrmConcurrency.Apply(db, item, request.RowVersion);
            db.Entry(item).Property("SortOrder").IsModified = true;
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await translations.UpsertPairAsync(nameKey, vietnamese, names, "kpi");
        return (int)db.Entry(item).Property("Id").CurrentValue!;

        static KpiOperationException Unknown() => new(KpiErrorCodes.CatalogueItemUnknown,
            "Mục này không còn trong cấu hình KPI. Tải lại trang rồi thử lại.");
    }

    private async Task<KpiDefinition> NewIndicatorAsync(
        SaveKpiCatalogueItemRequest request, string code, int callerUserId, CancellationToken ct)
    {
        if (KpiMetrics.All.GetValueOrDefault(request.MetricCode ?? string.Empty) is not { Load: not null } metric)
            throw new KpiOperationException(KpiErrorCodes.MetricUnknown, "Chọn cách tính có trong danh mục.", "metricCode");
        if (!await db.KpiPositions.AnyAsync(row => row.Id == request.PositionId, ct))
            throw new KpiOperationException(KpiErrorCodes.CatalogueItemUnknown,
                "Vị trí KPI không còn. Tải lại trang rồi thử lại.", "positionId");
        return new KpiDefinition
        {
            Code = code,
            NameKey = $"kpi.definition.{code}",
            KpiPositionId = request.PositionId,
            MetricCode = request.MetricCode!,
            SourceModule = metric.SourceModule,
            IsActive = false,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
    }

    /// <summary>The evaluator of the first position; the administrator changes it on the new one.</summary>
    private async Task<string> DefaultEvaluatorAsync(CancellationToken ct) =>
        await db.KpiPositions.OrderBy(item => item.SortOrder).Select(item => item.EvaluatorRoleCode).FirstOrDefaultAsync(ct) ?? string.Empty;

    private Task<List<KpiOptionResponse>> RevisionReasonsAsync(CancellationToken ct) => OptionsAsync(RevisionReasonCategory, ct);

    private Task<List<KpiOptionResponse>> OptionsAsync(string category, CancellationToken ct) => db.MasterDataOptions.AsNoTracking()
        .Where(item => item.Category == category && item.IsActive)
        .OrderBy(item => item.SortOrder)
        .Select(item => new KpiOptionResponse { Code = item.Code, Name = item.Name, LabelKey = item.LabelKey })
        .ToListAsync(ct);

    public async Task<KpiSettingsResponse> UpdateSettingsAsync(
        UpdateKpiSettingsRequest request, int callerUserId, CancellationToken ct = default)
    {
        if (request.QuantitativeSharePercent is null or < 0 or > 100)
            throw new KpiOperationException(KpiErrorCodes.ShareInvalid,
                "Tỷ lệ định lượng phải là số nguyên từ 0 đến 100, ví dụ 70.", "quantitativeSharePercent");
        if (request.ScoreFloor is null or < 0 or >= 100)
            throw new KpiOperationException(KpiErrorCodes.FloorInvalid,
                "Điểm sàn phải từ 0 đến dưới 100, ví dụ 0.", "scoreFloor");
        if (request.ScoreCap is null or < 100 or > 1000)
            throw new KpiOperationException(KpiErrorCodes.CapInvalid,
                "Điểm trần phải từ 100 đến 1000, ví dụ 120.", "scoreCap");
        if (request.LockDayOfMonth is null or < 1 or > 28)
            throw new KpiOperationException(KpiErrorCodes.LockDayInvalid,
                "Ngày khóa kỳ phải từ 1 đến 28, ví dụ 5.", "lockDayOfMonth");
        if (request.ComplaintDays is null or < 0 or > 27)
            throw new KpiOperationException(KpiErrorCodes.ComplaintDaysInvalid,
                "Số ngày khiếu nại phải từ 0 đến 27, ví dụ 2.", "complaintDays");
        if (request.PaymentRunCutoffDay is null or < 0 or > 6 || request.PaymentRunPayDay is null or < 0 or > 6)
            throw new KpiOperationException(KpiErrorCodes.PaymentRunDayInvalid,
                "Chọn một ngày trong tuần cho đợt chi.", "paymentRunPayDay");
        var reasons = await RevisionReasonsAsync(ct);
        if (request.InternalRevisionReasonCodes.Any(code => reasons.All(item => item.Code != code)))
            throw new KpiOperationException(KpiErrorCodes.RevisionReasonUnknown,
                "Lý do sửa bản vẽ không còn trong danh mục. Tải lại trang rồi chọn lại.", "internalRevisionReasonCodes");
        var settings = await db.KpiSettings.OrderBy(item => item.Id).FirstOrDefaultAsync(ct)
            ?? throw new KpiOperationException(KpiErrorCodes.SettingsMissing, "Chưa có cài đặt KPI.");
        CrmConcurrency.Apply(db, settings, request.RowVersion);
        // Settings the stored scores depend on. The share and the data rule apply when the month is evaluated.
        var scoring = (settings.ScoreFloor, settings.ScoreCap, settings.LockDayOfMonth, settings.InternalRevisionReasonCodes,
            settings.PaymentRunCutoffDay, settings.PaymentRunPayDay);
        settings.QuantitativeSharePercent = request.QuantitativeSharePercent.GetValueOrDefault();
        settings.ScoreFloor = request.ScoreFloor.GetValueOrDefault();
        settings.ScoreCap = request.ScoreCap.GetValueOrDefault();
        settings.LockDayOfMonth = request.LockDayOfMonth.GetValueOrDefault();
        settings.AutoCalculationEnabled = request.AutoCalculationEnabled;
        settings.RequireQuantitativeData = request.RequireQuantitativeData;
        settings.InternalRevisionReasonCodes = string.Join(',', request.InternalRevisionReasonCodes);
        settings.PaymentRunCutoffDay = request.PaymentRunCutoffDay.GetValueOrDefault();
        settings.PaymentRunPayDay = request.PaymentRunPayDay.GetValueOrDefault();
        settings.ComplaintDays = request.ComplaintDays.GetValueOrDefault();
        settings.UpdatedAt = DateTime.UtcNow;
        if (scoring != (settings.ScoreFloor, settings.ScoreCap, settings.LockDayOfMonth, settings.InternalRevisionReasonCodes,
                settings.PaymentRunCutoffDay, settings.PaymentRunPayDay))
            settings.ScoringUpdatedAt = settings.UpdatedAt;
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
        var evaluatorRoles = await EvaluatorRoles().ToListAsync(ct);
        if (!evaluatorRoles.Contains(evaluator, StringComparer.OrdinalIgnoreCase))
            throw new KpiOperationException(KpiErrorCodes.EvaluatorRoleInvalid,
                "Vai trò người đánh giá phải đang hoạt động và có quyền chấm KPI, ví dụ Trưởng bộ phận.", "evaluatorRoleCode");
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
            definition.Weight = indicator.Weight.GetValueOrDefault();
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
        position.EvaluatorRoleCode = evaluatorRoles.First(role => string.Equals(role, evaluator, StringComparison.OrdinalIgnoreCase));
        position.UpdatedAt = now;
        position.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);

        var saved = await db.KpiPositions.AsNoTracking().Include(item => item.Roles).Include(item => item.Definitions)
            .SingleAsync(item => item.Id == id, ct);
        var response = MapPosition(saved);
        await FillNamesAsync([response, .. response.Indicators], ct);
        return response;
    }

    private static void ValidateIndicator(KpiDefinition definition, UpdateKpiIndicatorRequest request)
    {
        var field = $"indicators[{definition.Code}]";
        if (request.Weight is null or < 0 or > 1 || request.IsActive && request.Weight == 0)
            throw new KpiOperationException(KpiErrorCodes.WeightInvalid,
                $"Trọng số của chỉ số {definition.Code} phải lớn hơn 0% và không quá 100%, ví dụ 40%.", $"{field}.weight");
        if (request.TargetValue is { } target)
        {
            var invalid = request.TargetDirection == KpiTargetDirection.HigherIsBetter ? target <= 0 : target < 0;
            if (invalid)
                throw new KpiOperationException(KpiErrorCodes.TargetInvalid,
                    $"Mục tiêu của chỉ số {definition.Code} phải lớn hơn 0 (chiều cao hơn là tốt) hoặc từ 0 trở lên (chiều thấp hơn là tốt).", $"{field}.targetValue");
            if (request.TargetDirection == KpiTargetDirection.LowerIsBetter)
            {
                if (target == 0 && request.ZeroScoreValue is null)
                    throw new KpiOperationException(KpiErrorCodes.ZeroScoreValueRequired,
                        $"Mục tiêu của chỉ số {definition.Code} là 0 nên phải nhập mức 0 điểm, ví dụ 3.", $"{field}.zeroScoreValue");
                if (request.ZeroScoreValue is { } zero && zero <= target)
                    throw new KpiOperationException(KpiErrorCodes.ZeroScoreValueInvalid,
                        $"Mức 0 điểm của chỉ số {definition.Code} phải lớn hơn mục tiêu.", $"{field}.zeroScoreValue");
            }
        }
        else if (request.TargetDirection == KpiTargetDirection.LowerIsBetter && request.ZeroScoreValue is <= 0)
        {
            throw new KpiOperationException(KpiErrorCodes.ZeroScoreValueInvalid,
                $"Mức 0 điểm của chỉ số {definition.Code} phải lớn hơn 0.", $"{field}.zeroScoreValue");
        }
        if (request.MinimumAcceptableScore is < 0 or > 100)
            throw new KpiOperationException(KpiErrorCodes.ThresholdInvalid,
                $"Ngưỡng cảnh báo của chỉ số {definition.Code} phải từ 0 đến 100.", $"{field}.minimumAcceptableScore");
    }

    public async Task<IReadOnlyList<KpiManagerCriterionResponse>> UpdateManagerCriteriaAsync(
        UpdateKpiManagerCriteriaRequest request, int callerUserId, CancellationToken ct = default)
    {
        var criteria = await db.KpiManagerCriteria.ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var item in request.Criteria)
        {
            var criterion = criteria.SingleOrDefault(row => row.Id == item.Id)
                ?? throw new KpiOperationException(KpiErrorCodes.CriterionUnknown,
                    "Tiêu chí không tồn tại. Tải lại trang rồi thử lại.", "criteria");
            if (item.Weight < 0 || item.Weight > 1 || item.IsActive && item.Weight == 0)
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
        var response = criteria.OrderBy(item => item.SortOrder).ThenBy(item => item.Code).Select(MapCriterion).ToList();
        await FillNamesAsync([.. response], ct);
        return response;
    }

    public async Task<KpiDashboardResponse> CalculateAsync(
        int year, int month, int userId, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        await CalculatePeriodAsync(year, month, userId, ct);
        return (await GetDashboardAsync(year, month, userId, callerUserId, ct))!;
    }

    private async Task CalculatePeriodAsync(int year, int month, int userId, CancellationToken ct)
    {
        // Joins the transaction of an exclusion decision, so both are saved or neither.
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var period = await calculator.CalculateAsync(year, month, userId, ct);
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
    }

    public async Task<KpiCalculateAllResponse> CalculateAllAsync(
        int year, int month, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var members = await EmployedMembersAsync(year, month, callerUserId, ct);
        return await CalculateMembersAsync(year, month, members, ct);
    }

    public async Task RunDailyAsync(CancellationToken ct = default)
    {
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var members = await KpiPeriodRules.MembersAsync(db, today.Year, today.Month, ct);
        // Even without automatic scoring, the period records who held which position this month.
        foreach (var member in members)
            await KpiPeriodRules.GetOrCreatePeriodAsync(db, today.Year, today.Month, member, ct);
        if (!settings.AutoCalculationEnabled) return;
        await CalculateMembersAsync(today.Year, today.Month, members, ct);
        var previous = today.AddMonths(-1);
        var worked = (await KpiPeriodRules.MembersAsync(db, previous.Year, previous.Month, ct)).Where(item => item.HasPeriod);
        await CalculateMembersAsync(previous.Year, previous.Month, worked.ToList(), ct);
    }

    /// <summary>Calculates each person in their own transaction, so one failure does not stop the rest.</summary>
    private async Task<KpiCalculateAllResponse> CalculateMembersAsync(
        int year, int month, List<KpiMember> members, CancellationToken ct)
    {
        var locked = await db.KpiPeriods.AsNoTracking()
            .Where(item => item.Year == year && item.Month == month && item.Status == KpiPeriodStatus.Locked)
            .Select(item => item.UserId).ToListAsync(ct);
        var result = new KpiCalculateAllResponse { LockedCount = members.Count(item => locked.Contains(item.UserId)) };
        foreach (var member in members.Where(item => !locked.Contains(item.UserId)))
        {
            try
            {
                await CalculatePeriodAsync(year, month, member.UserId, ct);
                result.CalculatedCount++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "KPI {Year}-{Month} not calculated for user {UserId}", year, month, member.UserId);
                result.Failed.Add(new KpiCalculateFailure
                {
                    UserId = member.UserId,
                    UserName = member.Name,
                    Code = (exception as KpiOperationException)?.Code ?? KpiErrorCodes.CalculationFailed,
                });
            }
            db.ChangeTracker.Clear();
        }
        return result;
    }

    public async Task<KpiDashboardResponse?> GetDashboardAsync(
        int year, int month, int userId, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var period = await db.KpiPeriods.AsNoTracking()
            .Include(item => item.User).ThenInclude(user => user.RoleEntity)
            .Include(item => item.LockedByUser)
            .Include(item => item.ScoreSnapshots)
            .Include(item => item.ManagerReview).ThenInclude(review => review!.ReviewerUser)
            .Include(item => item.Exclusions).ThenInclude(exclusion => exclusion.KpiDefinition)
            .Include(item => item.Exclusions).ThenInclude(exclusion => exclusion.RequestedByUser)
            .Include(item => item.Exclusions).ThenInclude(exclusion => exclusion.DecidedByUser)
            .Include(item => item.Complaints).ThenInclude(complaint => complaint.ResolvedByUser)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.Year == year && item.Month == month && item.UserId == userId, ct);
        if (period is null) return null;
        var member = await KpiPeriodRules.MemberAsync(db, year, month, userId, ct);
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        var result = KpiPeriodRules.Evaluate(period, member?.Position, settings);
        var snapshots = period.ScoreSnapshots.OrderBy(item => item.DefinitionCode).ToList();
        var availableWeight = snapshots.Where(item => item.Status == KpiScoreStatus.Available).Sum(item => item.DefinitionWeight);
        var canReview = period.Status == KpiPeriodStatus.Open && member is not null &&
            await ReviewerAsync(callerUserId, ct) is { } reviewer && CanReview(reviewer, member);
        var criteria = canReview
            ? await db.KpiManagerCriteria.AsNoTracking().Where(item => item.IsActive)
                .OrderBy(item => item.SortOrder).ThenBy(item => item.Code).ToListAsync(ct)
            : new List<KpiManagerCriterion>();
        var isOpen = period.Status == KpiPeriodStatus.Open;
        var decidable = new HashSet<int>();
        if (isOpen && period.UserId != callerUserId && await permissions.HasAsync(callerUserId, ApproveExclusionPermission, ct))
            foreach (var item in period.Exclusions.Where(item => item.Status == KpiAppealStatus.Open && item.RequestedByUserId != callerUserId))
                if (await MayDecideAsync(item, callerUserId, ct)) decidable.Add(item.Id);
        var complaintDeadline = ComplaintDeadline(period, settings);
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
            UserName = period.User.FullName ?? period.User.Email,
            RoleCode = period.User.RoleEntity?.Code ?? period.User.Role.ToString(),
            PositionCode = member?.Position.Code,
            PositionNameKey = member?.Position.NameKey,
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
            Exclusions = period.Exclusions.OrderByDescending(item => item.RequestedAt)
                .Select(item => ExclusionResponse(item, decidable.Contains(item.Id))).ToList(),
            Complaints = period.Complaints.OrderByDescending(item => item.CreatedAt).Select(item => new KpiComplaintResponse
            {
                Id = item.Id,
                Content = item.Content,
                Status = item.Status,
                CreatedAt = item.CreatedAt,
                ResolvedByName = item.ResolvedByUser?.FullName ?? item.ResolvedByUser?.Email,
                ResolvedAt = item.ResolvedAt,
                Resolution = item.Resolution,
            }).ToList(),
            ExclusionReasons = isOpen ? await OptionsAsync(ExclusionReasonCategory, ct) : [],
            CanRequestExclusion = isOpen,
            CanComplain = isOpen && callerUserId == userId && await DisplaySettings.TodayAsync(db, ct) <= complaintDeadline,
            ComplaintDeadline = complaintDeadline,
            CanResolveComplaints = isOpen && callerUserId != userId && member is not null &&
                await CanResolveComplaintAsync(callerUserId, member, ct),
            WorkTasks = await WorkTasksAsync(period, ct),
        };
    }

    public async Task<bool> CanViewAsync(int year, int month, int callerUserId, int userId, CancellationToken ct = default)
    {
        if (callerUserId == userId || await permissions.HasAsync(callerUserId, ViewAllPermission, ct)) return true;
        var reviewer = await ReviewerAsync(callerUserId, ct);
        return reviewer is not null && await KpiPeriodRules.MemberAsync(db, year, month, userId, ct) is { } member &&
            CanReview(reviewer, member);
    }

    public async Task<KpiDashboardResponse> ReviewAsync(
        int year, int month, SaveKpiManagerReviewRequest request, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        if (request.UserId == callerUserId)
            throw new KpiOperationException(KpiErrorCodes.ReviewSelf, "Không tự đánh giá KPI của chính mình.", "userId", forbidden: true);
        var member = await KpiPeriodRules.MemberAsync(db, year, month, request.UserId, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.NoPosition,
                "Người này không có vị trí KPI trong tháng đã chọn.", "userId");
        var reviewer = await ReviewerAsync(callerUserId, ct);
        if (reviewer is null || !CanReview(reviewer, member))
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

        var period = await KpiPeriodRules.GetOrCreatePeriodAsync(db, year, month, member, ct);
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
            // Someone saved a review after this form was opened: an empty version must not overwrite it.
            if (CrmConcurrency.Encode(review.RowVersion) != (request.RowVersion ?? string.Empty).Trim('"'))
                throw new CrmConcurrencyException("Người khác vừa chấm kỳ này. Tải lại trang để xem điểm mới trước khi chấm lại.");
            CrmConcurrency.Apply(db, review, request.RowVersion);
        }
        review.ReviewerUserId = callerUserId;
        review.Score = KpiScoring.WeightedMean(scored.Select(item => (item.Weight, item.Score)))!.Value;
        review.CriteriaJson = JsonSerializer.Serialize(scored);
        review.Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        review.ReviewedAt = DateTime.UtcNow;
        period.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetDashboardAsync(year, month, member.UserId, callerUserId, ct))!;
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
        var member = await KpiPeriodRules.MemberAsync(db, year, month, targetUserId, ct);
        var result = KpiPeriodRules.Evaluate(period, member?.Position, settings);
        if (result.Blockers.Count > 0) throw LockBlocked(result.Blockers[0]);
        CrmConcurrency.Apply(db, period, request.RowVersion);
        await FreezeNamesAsync([period], ct);
        KpiPeriodRules.Lock(period, result.Share, note, callerUserId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetDashboardAsync(year, month, targetUserId, callerUserId, ct);
    }

    public async Task<KpiLockReadinessResponse> GetLockReadinessAsync(
        int year, int month, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var (rows, _) = await ReadinessAsync(year, month, callerUserId, tracked: false, ct);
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
        var (rows, ready) = await ReadinessAsync(year, month, callerUserId, tracked: true, ct);
        await FreezeNamesAsync(ready.Select(item => item.Period).ToList(), ct);
        // A complaint filed meanwhile gave its period a new version, so this save fails instead of locking past it.
        foreach (var (period, share) in ready) KpiPeriodRules.Lock(period, share, note, callerUserId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return new KpiLockAllResponse
        {
            LockedCount = ready.Count,
            AlreadyLockedCount = rows.Count(item => item.Status == "Locked"),
            Blocked = rows.Where(item => item.Status == "Blocked").ToList(),
        };
    }

    /// <summary>Every employee of the month the caller may see, and whether their period can be locked.</summary>
    private async Task<(List<KpiLockReadinessRow> Rows, List<(KpiPeriod Period, int Share)> Ready)> ReadinessAsync(
        int year, int month, int callerUserId, bool tracked, CancellationToken ct)
    {
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        var query = PeriodsForEvaluation(year, month);
        var periods = await (tracked ? query : query.AsNoTracking()).ToDictionaryAsync(item => item.UserId, ct);
        var rows = new List<KpiLockReadinessRow>();
        var ready = new List<(KpiPeriod, int)>();
        foreach (var member in await EmployedMembersAsync(year, month, callerUserId, ct))
        {
            var row = new KpiLockReadinessRow
            {
                UserId = member.UserId,
                UserName = member.Name,
                PositionCode = member.Position.Code,
                PositionNameKey = member.Position.NameKey,
            };
            rows.Add(row);
            if (!periods.TryGetValue(member.UserId, out var period))
            {
                row.Status = "Blocked";
                row.Blockers.Add(KpiErrorCodes.NotCalculated);
                continue;
            }
            var result = KpiPeriodRules.Evaluate(period, member.Position, settings);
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
        return (rows.OrderBy(item => item.Status == "Blocked" ? 0 : item.Status == "Ready" ? 1 : 2)
            .ThenBy(item => item.UserName).ToList(), ready);
    }

    /// <summary>Keeps each indicator's name as it reads now, so a later rename leaves the locked month as it was.</summary>
    private async Task FreezeNamesAsync(IReadOnlyCollection<KpiPeriod> periods, CancellationToken ct)
    {
        var snapshots = periods.SelectMany(item => item.ScoreSnapshots).ToList();
        var keys = snapshots.Select(item => item.DefinitionNameKey).Distinct().ToList();
        var names = (await db.Translations.AsNoTracking().Where(row => keys.Contains(row.Key)).ToListAsync(ct)).ToLookup(row => row.Key);
        foreach (var snapshot in snapshots)
            snapshot.DefinitionNamesJson = JsonSerializer.Serialize(
                names[snapshot.DefinitionNameKey].ToDictionary(row => row.LanguageCode, row => row.Value));
    }

    private IQueryable<KpiPeriod> PeriodsForEvaluation(int year, int month) => db.KpiPeriods
        .Include(item => item.ScoreSnapshots)
        .Include(item => item.ManagerReview)
        .Include(item => item.Complaints)
        .Include(item => item.Exclusions)
        .AsSplitQuery()
        .Where(item => item.Year == year && item.Month == month);

    private static string RequireLockNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length < 3)
            throw new KpiOperationException(KpiErrorCodes.LockNoteRequired,
                "Lý do khóa kỳ KPI phải có ít nhất 3 ký tự, ví dụ \"Chốt KPI tháng 11\".", "note");
        return note.Trim();
    }

    private static KpiOperationException LockBlocked(string code) => new(code, code switch
    {
        KpiErrorCodes.LockMonthNotEnded => "Tháng này chưa kết thúc nên chưa khóa được.",
        KpiErrorCodes.LockRecalculate => "Điểm được tính trước khi tháng kết thúc hoặc trước khi đổi cấu hình. Tính lại KPI rồi khóa.",
        KpiErrorCodes.NotCalculated => "Kỳ KPI chưa có kết quả tính. Bấm Tính KPI trước khi khóa.",
        KpiErrorCodes.LockMissingConfiguration => "Còn chỉ số chưa có mục tiêu. Quản trị viên nhập mục tiêu rồi tính lại.",
        KpiErrorCodes.LockDataError => "Còn chỉ số có dữ liệu nguồn lỗi. Sửa dữ liệu nguồn rồi tính lại.",
        KpiErrorCodes.LockNoQuantitativeData => "Chưa có chỉ số định lượng nào có dữ liệu trong kỳ.",
        KpiErrorCodes.LockComplaintOpen => "Nhân viên còn khiếu nại chưa xử lý.",
        KpiErrorCodes.LockExclusionPending => "Còn đề nghị loại trừ chưa được duyệt.",
        _ => "Chưa có đánh giá của quản lý trực tiếp cho kỳ này.",
    });

    public async Task<KpiDashboardResponse> RequestExclusionAsync(
        int year, int month, RequestKpiExclusionRequest request, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        if (!await CanViewAsync(year, month, callerUserId, request.UserId, ct))
            throw new KpiOperationException(KpiErrorCodes.ReviewNotAllowed, "Bạn không xem được KPI của người này.", "userId", forbidden: true);
        var period = await OpenPeriodAsync(year, month, request.UserId, ct);
        if ((await OptionsAsync(ExclusionReasonCategory, ct)).All(item => item.Code != request.ReasonCode))
            throw new KpiOperationException(KpiErrorCodes.ExclusionReasonUnknown,
                "Chọn một lý do loại trừ có trong danh mục.", "reasonCode");
        var snapshot = await db.KpiScoreSnapshots.AsNoTracking()
            .SingleOrDefaultAsync(item => item.KpiPeriodId == period.Id && item.DefinitionCode == request.IndicatorCode, ct);
        var record = snapshot is null ? null : JsonSerializer.Deserialize<EvidenceRecords>(snapshot.EvidenceJson)?.Records?
            .FirstOrDefault(item => item.Type == request.RecordType && item.Id == request.RecordId);
        if (snapshot is null || record is null)
            throw new KpiOperationException(KpiErrorCodes.ExclusionRecordUnknown,
                "Bản ghi không còn được tính trong chỉ số này. Tính lại KPI rồi thử lại.", "recordId");
        if (await db.KpiExclusions.AnyAsync(item => item.KpiPeriodId == period.Id && item.KpiDefinitionId == snapshot.KpiDefinitionId &&
                item.RecordType == record.Type && item.RecordId == record.Id && item.Status == KpiAppealStatus.Open, ct))
            throw new KpiOperationException(KpiErrorCodes.ExclusionDuplicate,
                "Bản ghi này đã có đề nghị loại trừ đang chờ duyệt.", "recordId");
        var exclusion = new KpiExclusion
        {
            KpiPeriodId = period.Id,
            KpiDefinitionId = snapshot.KpiDefinitionId,
            RecordType = record.Type,
            RecordId = record.Id,
            RecordCode = record.Code,
            RecordName = record.Name,
            ReasonCode = request.ReasonCode,
            Note = request.Note.Trim(),
            RequestedByUserId = callerUserId,
        };
        db.KpiExclusions.Add(exclusion);
        // A new version of the period makes a lock prepared before this request fail, as for a complaint.
        period.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyExclusionDecidersAsync(exclusion, period, ct);
        return (await GetDashboardAsync(year, month, request.UserId, callerUserId, ct))!;
    }

    private sealed record EvidenceRecords(List<KpiRecord>? Records);

    private static KpiExclusionResponse ExclusionResponse(KpiExclusion item, bool canDecide) => new()
    {
        Id = item.Id,
        IndicatorCode = item.KpiDefinition.Code,
        IndicatorNameKey = item.KpiDefinition.NameKey,
        RecordType = item.RecordType,
        RecordId = item.RecordId,
        RecordCode = item.RecordCode,
        RecordName = item.RecordName,
        ReasonCode = item.ReasonCode,
        Note = item.Note,
        Status = item.Status,
        RequestedByName = item.RequestedByUser.FullName ?? item.RequestedByUser.Email,
        RequestedAt = item.RequestedAt,
        DecidedByName = item.DecidedByUser?.FullName ?? item.DecidedByUser?.Email,
        DecidedAt = item.DecidedAt,
        DecisionNote = item.DecisionNote,
        CanDecide = canDecide,
    };

    /// <summary>
    /// One request, for whoever may decide it or see the month. A project manager opens it from the
    /// notification without the right to see the person's whole KPI, so it carries only the request.
    /// </summary>
    public async Task<KpiExclusionDecisionResponse> GetExclusionAsync(int id, int callerUserId, CancellationToken ct = default)
    {
        var exclusion = await db.KpiExclusions.AsNoTracking()
            .Include(item => item.KpiPeriod).ThenInclude(period => period.User)
            .Include(item => item.KpiDefinition)
            .Include(item => item.RequestedByUser)
            .Include(item => item.DecidedByUser)
            .SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.CatalogueItemUnknown, "Đề nghị loại trừ không còn.", "id");
        var period = exclusion.KpiPeriod;
        var mayDecide = await MayDecideAsync(exclusion, callerUserId, ct);
        if (!mayDecide && !await CanViewAsync(period.Year, period.Month, callerUserId, period.UserId, ct))
            throw new KpiOperationException(KpiErrorCodes.ExclusionNotAllowed,
                "Chỉ BGĐ hoặc quản lý dự án của bản ghi này mới duyệt được.", forbidden: true);
        var canDecide = mayDecide && exclusion.Status == KpiAppealStatus.Open && period.Status == KpiPeriodStatus.Open &&
            exclusion.RequestedByUserId != callerUserId && period.UserId != callerUserId;
        return new KpiExclusionDecisionResponse
        {
            Exclusion = ExclusionResponse(exclusion, canDecide),
            UserId = period.UserId,
            UserName = period.User.FullName ?? period.User.Email,
            Year = period.Year,
            Month = period.Month,
        };
    }

    /// <summary>
    /// Tells everyone who may decide a new request (BGĐ, and the manager of the record's project),
    /// since the month cannot be locked until it is decided. Never the requester or the scored person.
    /// </summary>
    private async Task NotifyExclusionDecidersAsync(KpiExclusion exclusion, KpiPeriod period, CancellationToken ct)
    {
        var board = await db.Users.AsNoTracking()
            .Where(item => item.IsActive && item.RoleEntity != null && item.RoleEntity.Code == RbacRoleCodes.BoardOfDirectors)
            .Select(item => item.Id).ToListAsync(ct);
        var candidates = board.Concat(await ProjectManagersAsync(exclusion.RecordType, exclusion.RecordId, ct))
            .Where(item => item != exclusion.RequestedByUserId && item != period.UserId).Distinct().ToList();
        var active = await db.Users.AsNoTracking().Where(item => item.IsActive && candidates.Contains(item.Id))
            .Select(item => item.Id).ToListAsync(ct);
        var recipients = await permissions.FilterByRolePermissionAsync(active, ApproveExclusionPermission, ct);
        if (recipients.Count == 0) return;
        var name = await db.Users.Where(item => item.Id == period.UserId)
            .Select(item => item.FullName ?? item.Email).FirstAsync(ct);
        await notifications.NotifyManyFromTemplateAsync(recipients.ToList(), "kpi.exclusion.requested",
            new Dictionary<string, string>
            {
                ["name"] = name,
                ["period"] = $"{period.Year:D4}-{period.Month:D2}",
                ["record"] = string.IsNullOrWhiteSpace(exclusion.RecordCode) ? exclusion.RecordName : exclusion.RecordCode,
            },
            "KpiExclusion", exclusion.Id, $"/admin/kpi?year={period.Year}&month={period.Month}&exclusionId={exclusion.Id}");
    }

    /// <summary>Decides and recalculates together. Returns the month only to a caller who may see it.</summary>
    public async Task<KpiDashboardResponse?> DecideExclusionAsync(
        int id, DecideKpiExclusionRequest request, int callerUserId, CancellationToken ct = default)
    {
        var exclusion = await db.KpiExclusions.Include(item => item.KpiPeriod).SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.CatalogueItemUnknown, "Đề nghị loại trừ không còn.", "id");
        var period = exclusion.KpiPeriod;
        if (exclusion.RequestedByUserId == callerUserId || period.UserId == callerUserId)
            throw new KpiOperationException(KpiErrorCodes.ExclusionSelfDecision,
                "Người đề nghị và người được chấm KPI không tự duyệt được.", forbidden: true);
        if (exclusion.Status != KpiAppealStatus.Open || period.Status != KpiPeriodStatus.Open)
            throw new KpiOperationException(KpiErrorCodes.ExclusionDecided, "Đề nghị này đã được xử lý hoặc kỳ đã khóa.");
        if (!await MayDecideAsync(exclusion, callerUserId, ct))
            throw new KpiOperationException(KpiErrorCodes.ExclusionNotAllowed,
                "Chỉ BGĐ hoặc quản lý dự án của bản ghi này mới duyệt được.", forbidden: true);
        await using (var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null)
        {
            exclusion.Status = request.Approve ? KpiAppealStatus.Approved : KpiAppealStatus.Rejected;
            exclusion.DecidedByUserId = callerUserId;
            exclusion.DecidedAt = DateTime.UtcNow;
            exclusion.DecisionNote = request.Note.Trim();
            await CrmConcurrency.SaveChangesAsync(db, ct);
            if (request.Approve) await CalculatePeriodAsync(period.Year, period.Month, period.UserId, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        return await CanViewAsync(period.Year, period.Month, callerUserId, period.UserId, ct)
            ? await GetDashboardAsync(period.Year, period.Month, period.UserId, callerUserId, ct)
            : null;
    }

    /// <summary>
    /// The board (BGĐ) decides any record; a project manager only records of the projects they manage
    /// (PRD: "PM hoặc BGĐ duyệt").
    /// </summary>
    private async Task<bool> MayDecideAsync(KpiExclusion exclusion, int callerUserId, CancellationToken ct) =>
        string.Equals(await db.Users.Where(item => item.Id == callerUserId)
            .Select(item => item.RoleEntity != null ? item.RoleEntity.Code : item.Role.ToString()).FirstOrDefaultAsync(ct),
            RbacRoleCodes.BoardOfDirectors, StringComparison.OrdinalIgnoreCase) ||
        (await ProjectManagersAsync(exclusion.RecordType, exclusion.RecordId, ct)).Contains(callerUserId);

    /// <summary>Managers of the project a KPI source record belongs to; none for a record outside projects.</summary>
    private async Task<List<int>> ProjectManagersAsync(string type, int id, CancellationToken ct)
    {
        IQueryable<int?>? operational = type switch
        {
            nameof(OperationalProject) => db.OperationalProjects.Where(item => item.Id == id).Select(item => (int?)item.Id),
            nameof(CmProgressSnapshot) => db.CmProgressSnapshots.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(HseViolation) => db.HseViolations.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(QaQcDossier) => db.QaQcDossiers.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(ConstructionQsBatch) => db.ConstructionQsBatches.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(MaterialRequest) => db.MaterialRequests.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(VendorRating) => db.VendorRatings.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(AccountingCorrection) => db.AccountingCorrections.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(PermitChecklistItem) => db.PermitChecklistItems.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(ConstructionTask) => db.ConstructionTasks.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(PunchItem) => db.PunchItems.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(AcceptanceRecord) => db.AcceptanceRecords.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(DesignScheduleTask) => db.DesignScheduleTasks.Where(item => item.Id == id).Select(item => (int?)item.OperationalProjectId),
            nameof(Opportunity) => db.Opportunities.Where(item => item.Id == id).Select(item => item.OperationalProjectId),
            nameof(Quote) => db.Quotes.Where(item => item.Id == id).Select(item => item.OperationalProjectId),
            nameof(Tender) => db.Tenders.Where(item => item.Id == id).Select(item => item.OperationalProjectId),
            nameof(TenderChecklistItem) => db.TenderChecklistItems.Where(item => item.Id == id).Select(item => item.Tender.OperationalProjectId),
            nameof(Contract) => db.Contracts.Where(item => item.Id == id).Select(item => item.OperationalProjectId),
            nameof(ContractLine) => db.ContractLines.Where(item => item.Id == id).Select(item => item.Contract.OperationalProjectId),
            nameof(ContractPaymentMilestone) => db.ContractPaymentMilestones.Where(item => item.Id == id).Select(item => item.Contract.OperationalProjectId),
            nameof(PaymentRequest) => db.PaymentRequests.Where(item => item.Id == id).Select(item => item.Contract.OperationalProjectId),
            nameof(ProjectBoqLine) => db.ProjectBoqLines.Where(item => item.Id == id).Select(item => (int?)item.ProjectBoqRevision.OperationalProjectId),
            _ => null,
        };
        // An acceptance record answers to its Project's PM, and also to its source dossier's PM when it has one (Q-16).
        IQueryable<int?>? design = type switch
        {
            nameof(ShopDrawing) => db.ShopDrawings.Where(item => item.Id == id).Select(item => (int?)item.DesignProjectId),
            nameof(BasicDesignDoc) => db.BasicDesignDocs.Where(item => item.Id == id).Select(item => (int?)item.DesignProjectId),
            nameof(AcceptanceRecord) => db.AcceptanceRecords.Where(item => item.Id == id).Select(item => item.DesignProjectId),
            _ => null,
        };
        var operationalId = operational is null ? null : await operational.FirstOrDefaultAsync(ct);
        var designId = design is null ? null : await design.FirstOrDefaultAsync(ct);
        var managers = await db.DesignProjects.Where(item => item.Id == designId)
            .Select(item => new[] { item.ProjectManagerUserId, item.OperationalProject!.ProjectManagerUserId })
            .FirstOrDefaultAsync(ct) ?? [];
        var operationalManager = await db.OperationalProjects.Where(item => item.Id == operationalId)
            .Select(item => item.ProjectManagerUserId).FirstOrDefaultAsync(ct);
        return managers.Append(operationalManager).OfType<int>().ToList();
    }

    public async Task<KpiDashboardResponse> FileComplaintAsync(
        int year, int month, FileKpiComplaintRequest request, int callerUserId, CancellationToken ct = default)
    {
        ValidatePeriod(year, month);
        var period = await OpenPeriodAsync(year, month, callerUserId, ct);
        var settings = await KpiCalculator.SettingsAsync(db, ct);
        if (await DisplaySettings.TodayAsync(db, ct) > ComplaintDeadline(period, settings))
            throw new KpiOperationException(KpiErrorCodes.ComplaintWindowClosed,
                $"Đã quá hạn khiếu nại ({settings.ComplaintDays} ngày sau khi tháng kết thúc).");
        db.KpiComplaints.Add(new KpiComplaint { KpiPeriodId = period.Id, Content = request.Content.Trim(), CreatedByUserId = callerUserId });
        // A new version of the period makes a lock prepared before this complaint fail.
        period.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (await KpiPeriodRules.MemberAsync(db, year, month, callerUserId, ct) is { } member)
        {
            // Same rule as CanResolveComplaintAsync, read for everyone at once.
            var candidates = await db.Users.AsNoTracking().Where(item => item.IsActive && item.Id != callerUserId)
                .Select(item => new Reviewer(item.Id,
                    item.RoleEntity != null ? item.RoleEntity.Code : item.Role.ToString(),
                    item.DepartmentRoleGroupId))
                .ToListAsync(ct);
            var ids = candidates.Select(item => item.UserId).ToList();
            var lockers = await permissions.FilterByRolePermissionAsync(ids, LockPermission, ct);
            var reviewers = await permissions.FilterByRolePermissionAsync(ids, ReviewPermission, ct);
            var recipients = candidates
                .Where(item => lockers.Contains(item.UserId) || reviewers.Contains(item.UserId) && CanReview(item, member))
                .Select(item => item.UserId).ToList();
            await notifications.NotifyManyFromTemplateAsync(recipients, "kpi.complaint.filed",
                new Dictionary<string, string> { ["name"] = member.Name, ["period"] = $"{year:D4}-{month:D2}" },
                "KpiPeriod", period.Id, $"/admin/kpi?year={year}&month={month}&userId={callerUserId}");
        }
        return (await GetDashboardAsync(year, month, callerUserId, callerUserId, ct))!;
    }

    public async Task<KpiDashboardResponse> ResolveComplaintAsync(
        int id, ResolveKpiComplaintRequest request, int callerUserId, CancellationToken ct = default)
    {
        var complaint = await db.KpiComplaints.Include(item => item.KpiPeriod).SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.CatalogueItemUnknown, "Khiếu nại không còn.", "id");
        var period = complaint.KpiPeriod;
        var member = await KpiPeriodRules.MemberAsync(db, period.Year, period.Month, period.UserId, ct);
        if (callerUserId == period.UserId || member is null || !await CanResolveComplaintAsync(callerUserId, member, ct))
            throw new KpiOperationException(KpiErrorCodes.ComplaintNotAllowed,
                "Chỉ người chấm hoặc người khóa kỳ KPI mới đóng được khiếu nại.", forbidden: true);
        if (complaint.Status != KpiAppealStatus.Open)
            throw new KpiOperationException(KpiErrorCodes.ComplaintResolved, "Khiếu nại này đã được xử lý.");
        complaint.Status = KpiAppealStatus.Resolved;
        complaint.ResolvedByUserId = callerUserId;
        complaint.ResolvedAt = DateTime.UtcNow;
        complaint.Resolution = request.Resolution.Trim();
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetDashboardAsync(period.Year, period.Month, period.UserId, callerUserId, ct))!;
    }

    private async Task<KpiPeriod> OpenPeriodAsync(int year, int month, int userId, CancellationToken ct)
    {
        var period = await db.KpiPeriods.SingleOrDefaultAsync(item => item.Year == year && item.Month == month && item.UserId == userId, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.NotCalculated, "Kỳ KPI chưa có kết quả tính. Bấm Tính KPI trước.");
        if (period.Status != KpiPeriodStatus.Open)
            throw new KpiOperationException(KpiErrorCodes.PeriodLocked, "Kỳ KPI đã khóa.");
        return period;
    }

    /// <summary>The employee can complain until this many days after the month ends.</summary>
    private static DateOnly ComplaintDeadline(KpiPeriod period, KpiSettings settings) =>
        new DateOnly(period.Year, period.Month, 1).AddMonths(1).AddDays(settings.ComplaintDays - 1);

    /// <summary>The person's manager for KPI, or whoever locks KPI months.</summary>
    private async Task<bool> CanResolveComplaintAsync(int userId, KpiMember member, CancellationToken ct) =>
        await permissions.HasAsync(userId, LockPermission, ct) ||
        await ReviewerAsync(userId, ct) is { } reviewer && CanReview(reviewer, member);

    /// <summary>Department work due in the month: done by the deadline, late or not done after it, still open.</summary>
    private async Task<KpiWorkTaskSummary> WorkTasksAsync(KpiPeriod period, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var first = new DateTime(period.Year, period.Month, 1);
        var tasks = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(item => item.AssigneeUserId == period.UserId && item.PlannedEnd >= first && item.PlannedEnd < first.AddMonths(1) &&
                item.Status != WorkTaskStatus.Cancelled && item.Status != WorkTaskStatus.Disabled)
            .Select(item => new { item.PlannedEnd, item.CompletedAt })
            .ToListAsync(ct);
        var summary = new KpiWorkTaskSummary();
        foreach (var task in tasks)
        {
            var due = DateOnly.FromDateTime(task.PlannedEnd);
            DateOnly? done = task.CompletedAt is { } completed
                ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(completed, DateTimeKind.Utc), zone))
                : null;
            if (done <= due) summary.OnTime++;
            else if (done is not null || due < today) summary.Overdue++;
            else summary.Open++;
        }
        return summary;
    }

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
    private static bool CanReview(Reviewer reviewer, KpiMember member) =>
        reviewer.UserId != member.UserId &&
        (string.Equals(reviewer.RoleCode, RbacRoleCodes.BoardOfDirectors, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(reviewer.RoleCode, member.Position.EvaluatorRoleCode, StringComparison.OrdinalIgnoreCase) &&
         reviewer.DepartmentId is not null && reviewer.DepartmentId == member.DepartmentId);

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
        RequireQuantitativeData = item.RequireQuantitativeData,
        InternalRevisionReasonCodes = item.InternalRevisionReasonCodes.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(),
        PaymentRunCutoffDay = item.PaymentRunCutoffDay,
        PaymentRunPayDay = item.PaymentRunPayDay,
        ComplaintDays = item.ComplaintDays,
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
        var metric = KpiMetrics.All.GetValueOrDefault(item.MetricCode);
        return new KpiDefinitionResponse
        {
            Id = item.Id,
            Code = item.Code,
            NameKey = item.NameKey,
            SortOrder = item.SortOrder,
            SourceModule = item.SourceModule,
            MetricCode = item.MetricCode,
            Unit = (metric?.Unit ?? KpiMetricUnit.Points).ToString(),
            HasSource = metric?.Load is not null,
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
        Names = item.DefinitionNamesJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(item.DefinitionNamesJson),
        SourceModule = item.SourceModule,
        Unit = (KpiMetrics.All.GetValueOrDefault(item.MetricCode)?.Unit ?? KpiMetricUnit.Points).ToString(),
        Aggregation = (KpiMetrics.All.GetValueOrDefault(item.MetricCode)?.Aggregation ?? KpiAggregation.Sum).ToString(),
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
