using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/kpi")]
[Route("api/v1/kpi")]
[Authorize]
public class KpiController(
    IKpiService service,
    IAuditLogger audit,
    ILogger<KpiController> logger) : ControllerBase
{
    [HttpGet("configuration")]
    [RequirePermission("analytics.kpi", "manage")]
    public async Task<ActionResult<KpiConfigurationResponse>> Configuration(CancellationToken ct) =>
        await Run(async () => Ok(await service.GetConfigurationAsync(ct)));

    [HttpPut("settings")]
    [RequirePermission("analytics.kpi", "manage")]
    public async Task<ActionResult<KpiSettingsResponse>> UpdateSettings(
        [FromBody] UpdateKpiSettingsRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var result = await service.UpdateSettingsAsync(request, userId.Value, ct);
            Audit("kpi.settings.update", "KpiSettings", "1", "KPI settings updated.", result);
            return Ok(result);
        });

    [HttpPut("catalogue")]
    [RequirePermission("analytics.kpi", "manage")]
    public async Task<ActionResult<KpiConfigurationResponse>> SaveCatalogueItem(
        [FromBody] SaveKpiCatalogueItemRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var id = await service.SaveCatalogueItemAsync(request, userId.Value, ct);
            Audit("kpi.catalogue.save", $"Kpi{request.Kind}", id.ToString(),
                $"KPI {request.Kind} '{request.Names["vi"]}' saved.", request);
            return Ok(await service.GetConfigurationAsync(ct));
        });

    [HttpPut("positions/{id:int}")]
    [RequirePermission("analytics.kpi", "manage")]
    public async Task<ActionResult<KpiPositionResponse>> UpdatePosition(
        int id, [FromBody] UpdateKpiPositionRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var result = await service.UpdatePositionAsync(id, request, userId.Value, ct);
            if (result is null) return NotFound();
            Audit("kpi.position.update", "KpiPosition", id.ToString(),
                $"KPI position {result.Code} updated.", result);
            return Ok(result);
        });

    [HttpPut("manager-criteria")]
    [RequirePermission("analytics.kpi", "manage")]
    public async Task<ActionResult<IReadOnlyList<KpiManagerCriterionResponse>>> UpdateManagerCriteria(
        [FromBody] UpdateKpiManagerCriteriaRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var result = await service.UpdateManagerCriteriaAsync(request, userId.Value, ct);
            Audit("kpi.criteria.update", "KpiManagerCriterion", "all", "KPI manager criteria updated.", result);
            return Ok(result);
        });

    [HttpGet("eligible-users")]
    [RequirePermission("analytics.kpi", "view")]
    public async Task<ActionResult<IReadOnlyList<KpiUserOptionResponse>>> EligibleUsers(
        [FromQuery] int? year, [FromQuery] int? month, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            return Ok(await service.ListEligibleUsersAsync(year, month, userId.Value, ct));
        });

    [HttpPost("calculate")]
    [RequirePermission("analytics.kpi", "view")]
    [Idempotency("analytics.kpi.calculate")]
    [ReplayGuard(typeof(KpiReplayGuard))]
    public async Task<ActionResult<KpiDashboardResponse>> Calculate(
        [FromBody] CalculateKpiPeriodRequest request,
        CancellationToken ct) =>
        await Run(async () =>
        {
            var callerUserId = GetUserId();
            if (callerUserId is null) return Unauthorized();
            var targetUserId = request.UserId ?? callerUserId.Value;
            if (!await service.CanViewAsync(request.Year, request.Month, callerUserId.Value, targetUserId, ct)) return Forbid();
            var result = await service.CalculateAsync(
                request.Year, request.Month, targetUserId, callerUserId.Value, ct);
            Audit("kpi.calculate", "KpiPeriod", result.PeriodId.ToString(),
                $"Calculated KPI {request.Year:D4}-{request.Month:D2} for user #{targetUserId}.",
                new { result.UserId, result.QuantitativeScore, result.TotalScore });
            return Ok(result);
        });

    [HttpGet("dashboard")]
    [RequirePermission("analytics.kpi", "view")]
    public async Task<ActionResult<KpiDashboardResponse>> Dashboard(
        [FromQuery] int year,
        [FromQuery] int month,
        [FromQuery] int? userId,
        CancellationToken ct) =>
        await Run(async () =>
        {
            var callerUserId = GetUserId();
            if (callerUserId is null) return Unauthorized();
            var targetUserId = userId ?? callerUserId.Value;
            if (!await service.CanViewAsync(year, month, callerUserId.Value, targetUserId, ct)) return Forbid();
            var result = await service.GetDashboardAsync(year, month, targetUserId, callerUserId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        });

    [HttpPut("periods/{year:int}/{month:int}/review")]
    [RequirePermission("analytics.kpi", "review")]
    public async Task<ActionResult<KpiDashboardResponse>> Review(
        int year,
        int month,
        [FromBody] SaveKpiManagerReviewRequest request,
        CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var result = await service.ReviewAsync(year, month, request, userId.Value, ct);
            Audit("kpi.review.save", "KpiPeriod", result.PeriodId.ToString(),
                $"Manager review of KPI {year:D4}-{month:D2} for user #{request.UserId} saved.",
                result.ManagerReview);
            return Ok(result);
        });

    [HttpPost("periods/{year:int}/{month:int}/exclusions")]
    [RequirePermission("analytics.kpi", "view")]
    public async Task<ActionResult<KpiDashboardResponse>> RequestExclusion(
        int year, int month, [FromBody] RequestKpiExclusionRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var result = await service.RequestExclusionAsync(year, month, request, userId.Value, ct);
            Audit("kpi.exclusion.request", "KpiPeriod", result.PeriodId.ToString(),
                $"Exclusion of {request.RecordType} #{request.RecordId} from {request.IndicatorCode} requested.", request);
            return Ok(result);
        });

    [HttpGet("exclusions/{id:int}")]
    [RequirePermission("analytics.kpi", "exclusions.approve")]
    public async Task<ActionResult<KpiExclusionDecisionResponse>> GetExclusion(int id, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            return Ok(await service.GetExclusionAsync(id, userId.Value, ct));
        });

    [HttpPost("exclusions/{id:int}/decide")]
    [RequirePermission("analytics.kpi", "exclusions.approve")]
    public async Task<ActionResult<KpiDashboardResponse?>> DecideExclusion(
        int id, [FromBody] DecideKpiExclusionRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var result = await service.DecideExclusionAsync(id, request, userId.Value, ct);
            Audit(request.Approve ? "kpi.exclusion.approve" : "kpi.exclusion.reject", "KpiExclusion", id.ToString(),
                $"KPI exclusion #{id} {(request.Approve ? "approved" : "rejected")}.", request);
            // A project manager who may not see this person's KPI gets no part of it back.
            return result is null ? NoContent() : Ok(result);
        });

    [HttpPost("periods/{year:int}/{month:int}/complaints")]
    [RequirePermission("analytics.kpi", "view")]
    public async Task<ActionResult<KpiDashboardResponse>> FileComplaint(
        int year, int month, [FromBody] FileKpiComplaintRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var result = await service.FileComplaintAsync(year, month, request, userId.Value, ct);
            Audit("kpi.complaint.file", "KpiPeriod", result.PeriodId.ToString(), "KPI complaint filed.", request);
            return Ok(result);
        });

    [HttpPost("complaints/{id:int}/resolve")]
    [RequirePermission("analytics.kpi", "view")]
    public async Task<ActionResult<KpiDashboardResponse>> ResolveComplaint(
        int id, [FromBody] ResolveKpiComplaintRequest request, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var result = await service.ResolveComplaintAsync(id, request, userId.Value, ct);
            Audit("kpi.complaint.resolve", "KpiComplaint", id.ToString(), $"KPI complaint #{id} resolved.", request);
            return Ok(result);
        });

    [HttpPost("periods/{year:int}/{month:int}/lock")]
    [RequirePermission("analytics.kpi", "lock")]
    public async Task<ActionResult<KpiDashboardResponse>> Lock(
        int year,
        int month,
        [FromBody] LockKpiPeriodRequest request,
        CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            if (!await service.CanViewAsync(year, month, userId.Value, request.UserId ?? userId.Value, ct)) return Forbid();
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var result = await service.LockAsync(year, month, request, userId.Value, ct);
            if (result is null) return NotFound();
            Audit("kpi.period.lock", "KpiPeriod", result.PeriodId.ToString(),
                $"Locked KPI period {year:D4}-{month:D2}: {request.Note.Trim()}", null);
            return Ok(result);
        });

    [HttpGet("periods/{year:int}/{month:int}/lock-readiness")]
    [RequirePermission("analytics.kpi", "lock")]
    public async Task<ActionResult<KpiLockReadinessResponse>> LockReadiness(int year, int month, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            return Ok(await service.GetLockReadinessAsync(year, month, userId.Value, ct));
        });

    [HttpPost("periods/{year:int}/{month:int}/calculate-all")]
    [RequirePermission("analytics.kpi", "lock")]
    public async Task<ActionResult<KpiCalculateAllResponse>> CalculateAll(int year, int month, CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var result = await service.CalculateAllAsync(year, month, userId.Value, ct);
            Audit("kpi.calculate-all", "KpiPeriod", $"{year:D4}-{month:D2}",
                $"Calculated {result.CalculatedCount:#,##0} KPI periods of {year:D4}-{month:D2}.", result);
            return Ok(result);
        });

    [HttpPost("periods/{year:int}/{month:int}/lock-all")]
    [RequirePermission("analytics.kpi", "lock")]
    public async Task<ActionResult<KpiLockAllResponse>> LockAll(
        int year,
        int month,
        [FromBody] LockAllKpiPeriodsRequest request,
        CancellationToken ct) =>
        await Run(async () =>
        {
            var userId = GetUserId();
            if (userId is null) return Unauthorized();
            var result = await service.LockAllAsync(year, month, request, userId.Value, ct);
            Audit("kpi.period.lock-all", "KpiPeriod", $"{year:D4}-{month:D2}",
                $"Locked {result.LockedCount:#,##0} KPI periods of {year:D4}-{month:D2}; {result.Blocked.Count:#,##0} blocked: {request.Note.Trim()}",
                new { result.LockedCount, result.AlreadyLockedCount, Blocked = result.Blocked.Select(item => new { item.UserId, item.Blockers }) });
            return Ok(result);
        });

    [HttpGet("export")]
    [RequirePermission("analytics.kpi", "export")]
    public async Task<IActionResult> Export(
        [FromQuery] int year,
        [FromQuery] int month,
        [FromQuery] int? userId,
        CancellationToken ct)
    {
        var callerUserId = GetUserId();
        if (callerUserId is null) return Unauthorized();
        var targetUserId = userId ?? callerUserId.Value;
        if (!await service.CanViewAsync(year, month, callerUserId.Value, targetUserId, ct)) return Forbid();
        KpiDashboardResponse? dashboard;
        try
        {
            dashboard = await service.GetDashboardAsync(year, month, targetUserId, callerUserId.Value, ct);
        }
        catch (KpiOperationException exception)
        {
            return Refused(exception);
        }
        if (dashboard is null) return NotFound();
        var csv = new StringBuilder("Year,Month,TimeZone,PeriodStatus,UserId,UserName,RoleCode,PositionCode,QuantitativeScore,ManagerScore,QuantitativeSharePercent,TotalScore,LockedAt,LockedBy,LockNote,Code,NameKey,Weight,TargetValue,ZeroScoreValue,RawValue,Score,WeightedScore,Status,DefinitionVersion,EvidenceJson\r\n");
        foreach (var score in dashboard.Scores)
        {
            csv.Append(dashboard.Year).Append(',')
                .Append(dashboard.Month).Append(',')
                .Append(Csv(dashboard.TimeZoneId)).Append(',')
                .Append(dashboard.PeriodStatus).Append(',')
                .Append(dashboard.UserId).Append(',')
                .Append(Csv(dashboard.UserName)).Append(',')
                .Append(Csv(dashboard.RoleCode)).Append(',')
                .Append(Csv(dashboard.PositionCode ?? string.Empty)).Append(',')
                .Append(dashboard.QuantitativeScore).Append(',')
                .Append(dashboard.ManagerScore).Append(',')
                .Append(dashboard.QuantitativeSharePercent).Append(',')
                .Append(dashboard.TotalScore).Append(',')
                .Append(dashboard.LockedAt?.ToString("O")).Append(',')
                .Append(Csv(dashboard.LockedByName ?? string.Empty)).Append(',')
                .Append(Csv(dashboard.LockNote ?? string.Empty)).Append(',')
                .Append(Csv(score.Code)).Append(',')
                .Append(Csv(score.NameKey)).Append(',')
                .Append(score.Weight).Append(',')
                .Append(score.TargetValue).Append(',')
                .Append(score.ZeroScoreValue).Append(',')
                .Append(score.RawValue).Append(',')
                .Append(score.Score).Append(',')
                .Append(score.WeightedScore).Append(',')
                .Append(score.Status).Append(',')
                .Append(score.DefinitionVersion).Append(',')
                .Append(Csv(score.EvidenceJson)).Append("\r\n");
        }
        Audit("kpi.export", "KpiPeriod", dashboard.PeriodId.ToString(),
            $"Exported KPI {year:D4}-{month:D2} for user #{targetUserId}.", null);
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv; charset=utf-8", $"kpi-{year:D4}-{month:D2}-user-{targetUserId}.csv");
    }

    private async Task<ActionResult> Run(Func<Task<ActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (KpiOperationException exception)
        {
            return Refused(exception);
        }
    }

    private ObjectResult Refused(KpiOperationException exception)
    {
        logger.LogInformation("KPI operation refused: {Code} on {Path}", exception.Code, Request.Path);
        return StatusCode(exception.Forbidden ? StatusCodes.Status403Forbidden : StatusCodes.Status400BadRequest,
            new { code = exception.Code, field = exception.Field, message = exception.Message });
    }

    private void Audit(string action, string resourceType, string resourceId, string message, object? newValue) =>
        audit.Log(new AuditEvent
        {
            Action = action,
            ResourceType = resourceType,
            ResourceId = resourceId,
            Message = message,
            NewValue = newValue,
        });

    private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";

    private int? GetUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("uid");
        return int.TryParse(value, out var userId) ? userId : null;
    }
}
