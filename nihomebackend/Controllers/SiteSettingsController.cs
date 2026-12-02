using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/site-settings")]
public class SiteSettingsController(SiteSettingsService svc, IVariationOrderService variationOrders) : ControllerBase
{
    /// <summary>Limit B of the NICON approval matrix: a VO up to it is approved by the PM, above it by BGĐ.</summary>
    [HttpGet("variation-order-limit"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> VariationOrderLimit(CancellationToken ct) =>
        Ok(new { limit = await variationOrders.GetApprovalLimitAsync(ct) });

    [HttpPut("variation-order-limit"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateVariationOrderLimit([FromBody] VariationOrderLimitRequest request, CancellationToken ct)
    {
        try { return Ok(new { limit = await variationOrders.SetApprovalLimitAsync(request.Limit, ct) }); }
        catch (ConstructionOperationException ex) { return BadRequest(new { field = "limit", message = ex.Message }); }
    }

    /// <summary>Limit A of the NICON approval matrix: a material request up to it is approved by the PM, above it by BGĐ.</summary>
    [HttpGet("procurement-limit"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> ProcurementLimit(CancellationToken ct) =>
        Ok(new { limit = await svc.GetProcurementApprovalLimitAsync(ct) });

    [HttpPut("procurement-limit"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateProcurementLimit([FromBody] ProcurementLimitRequest request, CancellationToken ct)
    {
        if (request.Limit is < 0m or > MaxMoney || (request.Limit is { } limit && decimal.Round(limit, 0) != limit))
            return BadRequest(new
            {
                code = "PROCUREMENT_LIMIT_INVALID",
                field = "limit",
                message = "Hạn mức A phải là số tiền VND không âm, không có phần lẻ. Ví dụ: 100000000.",
            });
        return Ok(new { limit = await svc.UpdateProcurementApprovalLimitAsync(request.Limit, ct) });
    }

    // The largest whole amount a decimal(18,2) column holds.
    private const decimal MaxMoney = 9_999_999_999_999_999m;

    public sealed class ProcurementLimitRequest
    {
        public decimal? Limit { get; set; }
    }

    [HttpGet("cm-schedule"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> CmSchedulePolicy() => Ok(new { thresholdPercent = (await svc.GetAsync())?.CmScheduleDelayThresholdPercent });
    [HttpPut("cm-schedule"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateCmSchedulePolicy([FromBody] CmScheduleThresholdRequest request, CancellationToken ct)
    {
        if (request.ThresholdPercent != decimal.Round(request.ThresholdPercent!.Value, 4))
            return BadRequest(new { code = "CM_SCHEDULE_thresholdInvalid", field = "thresholdPercent", message = "Ngưỡng chậm phải từ 0 đến 100, tối đa 4 chữ số thập phân. Ví dụ: 5 hoặc 5,5." });
        return Ok(new { thresholdPercent = await svc.UpdateCmScheduleThresholdAsync(request.ThresholdPercent!.Value, ct) });
    }
    public sealed class CmScheduleThresholdRequest
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.Range(typeof(decimal), "0", "100")]
        public decimal? ThresholdPercent { get; set; }
    }

    /// <summary>"Sắp đến hạn" window of Việc của tôi, in days.</summary>
    [HttpGet("my-work-due-soon"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> MyWorkDueSoon(CancellationToken ct) =>
        Ok(DueSoonBody(await svc.GetMyWorkDueSoonDaysAsync(ct)));

    [HttpPut("my-work-due-soon"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateMyWorkDueSoon([FromBody] MyWorkDueSoonRequest request, CancellationToken ct)
    {
        if (request.Days is not { } days || days < SiteSettings.MinMyWorkDueSoonDays || days > SiteSettings.MaxMyWorkDueSoonDays)
            return BadRequest(new
            {
                code = "MY_WORK_DUE_SOON_DAYS_INVALID",
                field = "days",
                @params = new { min = SiteSettings.MinMyWorkDueSoonDays, max = SiteSettings.MaxMyWorkDueSoonDays },
                message = $"Số ngày báo sắp đến hạn phải từ {SiteSettings.MinMyWorkDueSoonDays} đến {SiteSettings.MaxMyWorkDueSoonDays}. Ví dụ: 3.",
            });
        return Ok(DueSoonBody(await svc.UpdateMyWorkDueSoonDaysAsync(days, ct)));
    }

    /// <summary>Days between overdue reminders of one work task.</summary>
    [HttpGet("work-task-overdue-reminder"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> WorkTaskOverdueReminder(CancellationToken ct) =>
        Ok(OverdueReminderBody(await svc.GetWorkTaskOverdueReminderIntervalDaysAsync(ct)));

    [HttpPut("work-task-overdue-reminder"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateWorkTaskOverdueReminder([FromBody] MyWorkDueSoonRequest request, CancellationToken ct)
    {
        const int min = SiteSettings.MinWorkTaskOverdueReminderIntervalDays, max = SiteSettings.MaxWorkTaskOverdueReminderIntervalDays;
        if (request.Days is not { } days || days < min || days > max)
            return BadRequest(new
            {
                code = "WORK_TASK_OVERDUE_INTERVAL_INVALID",
                field = "days",
                @params = new { min, max },
                message = $"Số ngày giữa hai lần nhắc việc quá hạn phải từ {min} đến {max}. Ví dụ: 1.",
            });
        return Ok(OverdueReminderBody(await svc.UpdateWorkTaskOverdueReminderIntervalDaysAsync(days, ct)));
    }

    private static object OverdueReminderBody(int days) => new
    {
        days,
        min = SiteSettings.MinWorkTaskOverdueReminderIntervalDays,
        max = SiteSettings.MaxWorkTaskOverdueReminderIntervalDays,
    };

    private static object DueSoonBody(int days) =>
        new { days, min = SiteSettings.MinMyWorkDueSoonDays, max = SiteSettings.MaxMyWorkDueSoonDays };

    public sealed class MyWorkDueSoonRequest
    {
        public int? Days { get; set; }
    }

    /// <summary>
    /// Per-file upload limit of a module (design, tenders, capability, contracts). Readable by
    /// every signed-in user because the upload forms check it before sending a file.
    /// </summary>
    [HttpGet("upload-limits/{kind}")]
    [Authorize]
    public async Task<IActionResult> GetUploadLimit(UploadLimitKind kind, CancellationToken ct) =>
        Ok(new { maxFileSizeMb = await svc.GetUploadLimitMbAsync(kind, ct), maxAllowedFileSizeMb = MaxAllowedMb(kind) });

    private static int MaxAllowedMb(UploadLimitKind kind) =>
        kind == UploadLimitKind.Contracts ? ProjectDocumentStorageService.ContractMaxFileSizeMb : BusinessFileRules.MaxAllowedMb;

    [HttpPut("upload-limits/{kind}")]
    [Authorize]
    [RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateUploadLimit(UploadLimitKind kind, [FromBody] UpdateContractUploadLimitRequest req, CancellationToken ct)
    {
        var maxAllowed = MaxAllowedMb(kind);
        if (req.MaxFileSizeMb < 1 || req.MaxFileSizeMb > maxAllowed)
            return BadRequest(new { code = "UPLOAD_LIMIT_INVALID", field = "maxFileSizeMb", maxAllowedFileSizeMb = maxAllowed, message = $"Giới hạn tệp phải từ 1 đến {maxAllowed} MB. Ví dụ: 50 MB." });
        var saved = await svc.UpdateUploadLimitAsync(kind, req.MaxFileSizeMb, ct);
        return Ok(new { maxFileSizeMb = saved, maxAllowedFileSizeMb = maxAllowed });
    }

    /// <summary>Get OTP verification settings.</summary>
    [HttpGet("otp-settings")]
    [AllowAnonymous]
    public async Task<ActionResult<OtpSettingsResponse>> GetOtpSettings()
    {
        var settings = await svc.GetAsync();
        if (settings == null)
        {
            // When settings are not initialized, return default OTP settings (feature enabled by default).
            return Ok(new OtpSettingsResponse
            {
                EnableOtpForRegistration = true,
                EnableOtpForForgotPassword = true
            });
        }

        return Ok(ToOtpSettingsResponse(settings));
    }

    /// <summary>Update OTP verification settings.</summary>
    [HttpPut("otp-settings")]
    [Authorize]
    [RequirePermission("system.settings", "manage")]
    public async Task<ActionResult<OtpSettingsResponse>> UpdateOtpSettings([FromBody] UpdateOtpSettingsRequest req)
    {
        var settings = await svc.UpdateOtpSettingsAsync(
            req.EnableOtpForRegistration,
            req.EnableOtpForForgotPassword);

        return Ok(ToOtpSettingsResponse(settings));
    }

    /// <summary>Get email templates and notification email.</summary>
    [HttpGet("email-templates")]
    [Authorize]
    [RequirePermission("system.settings", "view")]
    public async Task<IActionResult> GetEmailTemplates()
    {
        var settings = await svc.GetAsync();
        if (settings == null) return NotFound();

        return Ok(new
        {
            settings.NewApplicationEmailSubjectTemplate,
            NewApplicationEmailBodyTemplate = EmailTemplateBaseline.Apply(
                settings.NewApplicationEmailBodyTemplate ?? EmailTemplateFormatter.DefaultNewApplicationBody,
                "ĐƠN ỨNG TUYỂN MỚI", "Email tự động · vui lòng không trả lời"),
            settings.NotificationEmail,
            settings.OtpEmailSubjectTemplate,
            OtpEmailBodyTemplate = EmailTemplateBaseline.Apply(
                settings.OtpEmailBodyTemplate ?? EmailTemplateFormatter.DefaultOtpBody,
                "XÁC THỰC TÀI KHOẢN", "Email tự động · vui lòng không trả lời"),
            QuoteEmailSubjectTemplate = settings.QuoteEmailSubjectTemplate ?? EmailTemplateFormatter.DefaultQuoteSubject,
            QuoteEmailBodyTemplate = EmailTemplateBaseline.Apply(
                settings.QuoteEmailBodyTemplate ?? EmailTemplateFormatter.DefaultQuoteBody,
                "BÁO GIÁ DỰ ÁN · {{quoteCode}}", "NICON · Đối tác phát triển của Quý khách"),
            ProjectScheduleEmailSubjectTemplate = ProjectScheduleEmailTemplates.Get(settings).Subject,
            ProjectScheduleEmailBodyTemplate = ProjectScheduleEmailTemplates.Get(settings).Body,
        });
    }

    /// <summary>List schedule emails that exhausted retries for an administrator's manual review.</summary>
    [HttpGet("email-templates/project-schedule/needs-review")]
    [Authorize]
    [RequirePermission("system.settings", "view")]
    public async Task<ActionResult<List<ProjectScheduleEmailReviewItem>>> GetProjectScheduleEmailsNeedingReview(CancellationToken ct) =>
        Ok(await svc.GetScheduleEmailsNeedingReviewAsync(ct));

    /// <summary>Preview an unsaved project schedule template using the production renderer and sample data.</summary>
    [HttpPost("email-templates/project-schedule/preview")]
    [Authorize]
    [RequirePermission("system.settings", "manage")]
    public IActionResult PreviewProjectScheduleEmail([FromBody] PreviewProjectScheduleEmailRequest req)
    {
        try
        {
            var template = ProjectScheduleEmailTemplates.Validate(req.Subject, req.Body);
            return Ok(ProjectScheduleEmailTemplates.Preview(template with
            {
                Body = EmailTemplateBaseline.Apply(template.Body,
                    "TIẾN ĐỘ TỔNG THỂ · {{eventName}}", "NICON · Thông báo tiến độ dự án")
            }));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Update email templates and notification email.</summary>
    [HttpPut("email-templates")]
    [Authorize]
    [RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateEmailTemplates([FromBody] UpdateEmailTemplatesRequest req)
    {
        SiteSettings settings;
        try
        {
            settings = await svc.UpdateEmailTemplatesAsync(
                req.NewApplicationEmailSubjectTemplate,
                req.NewApplicationEmailBodyTemplate,
                req.NotificationEmail,
                req.OtpEmailSubjectTemplate,
                req.OtpEmailBodyTemplate,
                req.QuoteEmailSubjectTemplate,
                req.QuoteEmailBodyTemplate,
                req.ProjectScheduleEmailSubjectTemplate,
                req.ProjectScheduleEmailBodyTemplate);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        return Ok(new
        {
            settings.NewApplicationEmailSubjectTemplate,
            NewApplicationEmailBodyTemplate = EmailTemplateBaseline.Apply(
                settings.NewApplicationEmailBodyTemplate ?? EmailTemplateFormatter.DefaultNewApplicationBody,
                "ĐƠN ỨNG TUYỂN MỚI", "Email tự động · vui lòng không trả lời"),
            settings.NotificationEmail,
            settings.OtpEmailSubjectTemplate,
            OtpEmailBodyTemplate = EmailTemplateBaseline.Apply(
                settings.OtpEmailBodyTemplate ?? EmailTemplateFormatter.DefaultOtpBody,
                "XÁC THỰC TÀI KHOẢN", "Email tự động · vui lòng không trả lời"),
            settings.QuoteEmailSubjectTemplate,
            QuoteEmailBodyTemplate = EmailTemplateBaseline.Apply(
                settings.QuoteEmailBodyTemplate ?? EmailTemplateFormatter.DefaultQuoteBody,
                "BÁO GIÁ DỰ ÁN · {{quoteCode}}", "NICON · Đối tác phát triển của Quý khách"),
            ProjectScheduleEmailSubjectTemplate = ProjectScheduleEmailTemplates.Get(settings).Subject,
            ProjectScheduleEmailBodyTemplate = ProjectScheduleEmailTemplates.Get(settings).Body,
        });
    }

    private static OtpSettingsResponse ToOtpSettingsResponse(SiteSettings settings) => new()
    {
        EnableOtpForRegistration = settings.EnableOtpForRegistration,
        EnableOtpForForgotPassword = settings.EnableOtpForForgotPassword
    };

    /// <summary>
    /// Public display settings used by every client so dates, times and money
    /// values follow one configured time zone and currency.
    /// </summary>
    [HttpGet("display")]
    [AllowAnonymous]
    public async Task<IActionResult> GetDisplaySettings(CancellationToken ct)
    {
        var settings = await svc.GetDisplayAsync(ct);
        return Ok(new
        {
            timeZoneId = settings.TimeZoneId,
            currency = settings.Currency,
            usdVndRate = settings.UsdVndRate,
        });
    }

    /// <summary>Available time zones for the admin display settings screen.</summary>
    [HttpGet("time-zones")]
    [Authorize]
    [RequirePermission("system.settings", "view")]
    public IActionResult GetTimeZones() => Ok(DisplaySettings.ListTimeZones());

    /// <summary>Update the system-wide display time zone and currency.</summary>
    [HttpPut("display")]
    [Authorize]
    [RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateDisplaySettings(
        [FromBody] UpdateDisplaySettingsRequest req,
        CancellationToken ct)
    {
        if (!DisplaySettings.TryResolveTimeZone(req.TimeZoneId, out _))
            return BadRequest(new
            {
                code = "DISPLAY_TIMEZONE_INVALID",
                field = "timeZoneId",
                message = "Múi giờ không hợp lệ. Chọn một múi giờ trong danh sách hệ thống.",
            });
        if (!DisplaySettings.IsSupportedCurrency(req.Currency))
            return BadRequest(new
            {
                code = "DISPLAY_CURRENCY_INVALID",
                field = "currency",
                message = "Tiền tệ chỉ hỗ trợ VND hoặc USD.",
            });
        var currentRate = (await svc.GetDisplayAsync(ct)).UsdVndRate;
        var rate = req.UsdVndRate ?? currentRate;
        if (rate <= 0 || rate > 1_000_000_000m || decimal.Round(rate, 4) != rate)
            return BadRequest(new
            {
                code = "DISPLAY_RATE_INVALID",
                field = "usdVndRate",
                message = "Tỷ giá phải lớn hơn 0 và tối đa 4 chữ số thập phân. Ví dụ: 25000.",
            });

        var settings = await svc.UpdateDisplayAsync(req.TimeZoneId!, req.Currency!, rate, ct);
        return Ok(new
        {
            timeZoneId = settings.TimeZoneId,
            currency = settings.Currency,
            usdVndRate = settings.UsdVndRate,
        });
    }

    /// <summary>Get the embedded Google Map URL used on the public Contact page.</summary>
    [HttpGet("map-embed")]
    [AllowAnonymous]
    public async Task<IActionResult> GetMapEmbed()
    {
        var settings = await svc.GetAsync();
        return Ok(new { mapEmbedUrl = settings?.MapEmbedUrl });
    }

    /// <summary>Update the embedded Google Map URL.</summary>
    [HttpPut("map-embed")]
    [Authorize]
    [RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateMapEmbed([FromBody] UpdateMapEmbedRequest req)
    {
        var settings = await svc.UpdateMapEmbedAsync(req.MapEmbedUrl);
        return Ok(new { mapEmbedUrl = settings.MapEmbedUrl });
    }
}

public sealed record UpdateContractUploadLimitRequest(int MaxFileSizeMb);

public sealed record UpdateDisplaySettingsRequest(string? TimeZoneId, string? Currency, decimal? UsdVndRate);
