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
    public sealed class CompanyEmailDomainRequest
    {
        public string? Domain { get; set; }
        public required bool Restrict { get; set; }
    }

    [HttpGet("company-email-domain"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> GetCompanyEmailDomain([FromServices] CompanyEmailRule rule, CancellationToken ct) =>
        Ok(await rule.GetAsync(ct));

    [HttpGet("company-email-domain/blocked-accounts"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> BlockedAccounts([FromQuery] string? domain, [FromServices] CompanyEmailRule rule,
        CancellationToken ct)
    {
        try { return Ok(await rule.BlockedAccountsAsync(domain, ct)); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    [HttpPut("company-email-domain"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateCompanyEmailDomain([FromBody] CompanyEmailDomainRequest request,
        [FromServices] CompanyEmailRule rule, CancellationToken ct)
    {
        var actorId = PermissionAuthorizationFilter.ResolveUserId(User);
        try { return Ok(await rule.UpdateAsync(request.Domain, request.Restrict, actorId, ct)); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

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
        try { return Ok(new { limit = await svc.UpdateProcurementApprovalLimitAsync(request.Limit, ct) }); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    /// <summary>Quotes an RFQ award needs before it must state why there are fewer.</summary>
    [HttpGet("rfq-minimum-quotes"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> RfqMinimumQuotes(CancellationToken ct) =>
        Ok(RfqMinimumQuotesBody(await svc.GetRfqMinimumQuotedVendorsAsync(ct)));

    [HttpPut("rfq-minimum-quotes"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateRfqMinimumQuotes([FromBody] DaysSettingRequest request, CancellationToken ct)
    {
        try { return Ok(RfqMinimumQuotesBody(await svc.UpdateRfqMinimumQuotedVendorsAsync(request.Days, ct))); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    // The shared whole-number setting form reads "days", so the count travels under that name.
    private static object RfqMinimumQuotesBody(int count) =>
        DaysBody(count, SiteSettings.MinRfqMinimumQuotedVendors, SiteSettings.MaxRfqMinimumQuotedVendors);

    /// <summary>What a purchase contract or RFQ award over the contract BOQ does: Warn lets it through, Block stops it (#643).</summary>
    [HttpGet("contract-boq-ceiling"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> ContractBoqCeiling(CancellationToken ct) =>
        Ok(new { mode = (await svc.GetContractBoqCeilingModeAsync(ct)).ToString() });

    [HttpPut("contract-boq-ceiling"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateContractBoqCeiling([FromBody] ContractBoqCeilingRequest request, CancellationToken ct)
    {
        try { return Ok(new { mode = (await svc.UpdateContractBoqCeilingModeAsync(request.Mode, ct)).ToString() }); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    public sealed class ContractBoqCeilingRequest
    {
        public string? Mode { get; set; }
    }

    public sealed class ProcurementLimitRequest
    {
        public decimal? Limit { get; set; }
    }

    [HttpGet("quote-margin-threshold"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> QuoteMarginThreshold(CancellationToken ct) =>
        Ok(new { percent = await svc.GetQuoteMinMarginPercentAsync(ct) });

    [HttpPut("quote-margin-threshold"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateQuoteMarginThreshold([FromBody] QuoteMarginThresholdRequest request, CancellationToken ct)
    {
        try { return Ok(new { percent = await svc.UpdateQuoteMinMarginPercentAsync(request.Percent, ct) }); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }
    public sealed class QuoteMarginThresholdRequest
    {
        public decimal? Percent { get; set; }
    }

    [HttpGet("warranty-reminder"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> WarrantyReminder(CancellationToken ct) =>
        Ok(new { days = await svc.GetWarrantyReminderDaysAsync(ct), max = SiteSettings.MaxWarrantyReminderDays });

    [HttpPut("warranty-reminder"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateWarrantyReminder([FromBody] WarrantyReminderRequest request, CancellationToken ct)
    {
        try { return Ok(new { days = await svc.UpdateWarrantyReminderDaysAsync(request.Days, ct), max = SiteSettings.MaxWarrantyReminderDays }); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }
    public sealed class WarrantyReminderRequest
    {
        public int Days { get; set; }
    }

    public sealed class ArchiveRetentionRequest
    {
        public int Days { get; set; }
    }

    [HttpGet("archive-retention"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> ArchiveRetention(CancellationToken ct) =>
        Ok(new { days = await svc.GetArchiveRetentionDaysAsync(ct), max = SiteSettings.MaxArchiveRetentionDays });

    [HttpPut("archive-retention"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateArchiveRetention([FromBody] ArchiveRetentionRequest request, CancellationToken ct)
    {
        try { return Ok(new { days = await svc.UpdateArchiveRetentionDaysAsync(request.Days, ct), max = SiteSettings.MaxArchiveRetentionDays }); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    [HttpGet("equipment-reminder"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> EquipmentReminder(CancellationToken ct) =>
        Ok(new { days = await svc.GetEquipmentReminderDaysAsync(ct), max = SiteSettings.MaxEquipmentReminderDays });

    [HttpPut("equipment-reminder"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateEquipmentReminder([FromBody] EquipmentReminderRequest request, CancellationToken ct)
    {
        try { return Ok(new { days = await svc.UpdateEquipmentReminderDaysAsync(request.Days, ct), max = SiteSettings.MaxEquipmentReminderDays }); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }
    public sealed class EquipmentReminderRequest
    {
        public int Days { get; set; }
    }

    private static object ResourceRequestLeadSetting(int days) =>
        new { days, min = SiteSettings.MinResourceRequestLeadDays, max = SiteSettings.MaxResourceRequestLeadDays };

    [HttpGet("resource-request-lead"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> ResourceRequestLead(CancellationToken ct) =>
        Ok(ResourceRequestLeadSetting(await svc.GetResourceRequestLeadDaysAsync(ct)));

    [HttpPut("resource-request-lead"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateResourceRequestLead([FromBody] ResourceRequestLeadRequest request, CancellationToken ct)
    {
        try { return Ok(ResourceRequestLeadSetting(await svc.UpdateResourceRequestLeadDaysAsync(request.Days, ct))); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }
    public sealed class ResourceRequestLeadRequest
    {
        public int Days { get; set; }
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
    public async Task<IActionResult> UpdateMyWorkDueSoon([FromBody] DaysSettingRequest request, CancellationToken ct)
    {
        try { return Ok(DueSoonBody(await svc.UpdateMyWorkDueSoonDaysAsync(request.Days, ct))); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    /// <summary>Days to handle a PH-12 ticket of one kind (#748); 0 is no deadline.</summary>
    [HttpGet("complaint-handling-days/{kind}"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> ComplaintHandlingDays(ComplaintKind kind, CancellationToken ct) =>
        Enum.IsDefined(kind) ? Ok(HandlingDaysBody(await svc.GetComplaintHandlingDaysAsync(kind, ct))) : NotFound();

    [HttpPut("complaint-handling-days/{kind}"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateComplaintHandlingDays(ComplaintKind kind, [FromBody] DaysSettingRequest request,
        CancellationToken ct)
    {
        if (!Enum.IsDefined(kind)) return NotFound();
        try { return Ok(HandlingDaysBody(await svc.UpdateComplaintHandlingDaysAsync(kind, request.Days, ct))); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    private static object HandlingDaysBody(int days) => DaysBody(days, 0, SiteSettings.MaxComplaintHandlingDays);

    /// <summary>Days between overdue reminders of one work task.</summary>
    [HttpGet("work-task-overdue-reminder"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> WorkTaskOverdueReminder(CancellationToken ct) =>
        Ok(OverdueReminderBody(await svc.GetWorkTaskOverdueReminderIntervalDaysAsync(ct)));

    [HttpPut("work-task-overdue-reminder"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateWorkTaskOverdueReminder([FromBody] DaysSettingRequest request, CancellationToken ct)
    {
        try { return Ok(OverdueReminderBody(await svc.UpdateWorkTaskOverdueReminderIntervalDaysAsync(request.Days, ct))); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    /// <summary>Time on Monday when the weekly meeting summary is sent.</summary>
    [HttpGet("weekly-summary-time"), Authorize, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> WeeklySummaryTime(CancellationToken ct) =>
        Ok(TimeBody(await svc.GetWeeklySummaryTimeAsync(ct)));

    [HttpPut("weekly-summary-time"), Authorize, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> UpdateWeeklySummaryTime([FromBody] TimeSettingRequest request, CancellationToken ct)
    {
        try { return Ok(TimeBody(await svc.UpdateWeeklySummaryTimeAsync(request.Time, ct))); }
        catch (SiteSettingsValidationException ex) { return BadRequest(ex.ToResponse()); }
    }

    private static object TimeBody(TimeOnly time) =>
        new { time = time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) };

    /// <summary>A setting given as a time of day, "HH:mm".</summary>
    public sealed class TimeSettingRequest
    {
        public string? Time { get; set; }
    }

    private static object OverdueReminderBody(int days) =>
        DaysBody(days, SiteSettings.MinWorkTaskOverdueReminderIntervalDays, SiteSettings.MaxWorkTaskOverdueReminderIntervalDays);

    private static object DueSoonBody(int days) =>
        DaysBody(days, SiteSettings.MinMyWorkDueSoonDays, SiteSettings.MaxMyWorkDueSoonDays);

    /// <summary>A whole-day setting with the range Admin may choose from.</summary>
    private static object DaysBody(int days, int min, int max) => new { days, min, max };

    /// <summary>A setting given in whole days.</summary>
    public sealed class DaysSettingRequest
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
            return BadRequest(new { code = "UPLOAD_LIMIT_INVALID", field = "maxFileSizeMb", maxAllowedFileSizeMb = maxAllowed, message = $"Giới hạn tệp phải từ 1 đến {maxAllowed:#,##0} MB. Ví dụ: 50 MB." });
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
        });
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
                req.QuoteEmailBodyTemplate);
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
                message = "Tỷ giá phải lớn hơn 0 và tối đa 4 chữ số thập phân. Ví dụ: 25,000.",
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
