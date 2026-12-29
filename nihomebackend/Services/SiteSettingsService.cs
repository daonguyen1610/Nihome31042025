using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public class SiteSettingsService(AppDbContext db)
{
    public async Task<SiteSettings?> GetAsync()
    {
        return await db.SiteSettings.AsNoTracking().FirstOrDefaultAsync();
    }

    public async Task<(string TimeZoneId, string Currency, decimal UsdVndRate)> GetDisplayAsync(
        CancellationToken ct = default)
    {
        var settings = await db.SiteSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return (
            DisplaySettings.CanonicalTimeZoneId(settings?.DisplayTimeZoneId),
            DisplaySettings.NormalizeCurrencyOrDefault(settings?.CurrencyCode),
            settings?.UsdVndRate > 0 ? settings.UsdVndRate : SiteSettings.DefaultUsdVndRate);
    }

    public async Task<(string TimeZoneId, string Currency, decimal UsdVndRate)> UpdateDisplayAsync(
        string timeZoneId,
        string currency,
        decimal usdVndRate,
        CancellationToken ct = default)
    {
        var settings = await db.SiteSettings.FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("SiteSettings chưa được khởi tạo.");
        settings.DisplayTimeZoneId = DisplaySettings.CanonicalTimeZoneId(timeZoneId);
        settings.CurrencyCode = DisplaySettings.NormalizeCurrency(currency);
        settings.UsdVndRate = usdVndRate;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return (settings.DisplayTimeZoneId, settings.CurrencyCode, settings.UsdVndRate);
    }

    public async Task<AccountingLayout> GetAccountingLayoutAsync(CancellationToken ct) =>
        AccountingExport.Read((await db.SiteSettings.AsNoTracking().FirstOrDefaultAsync(ct))?.AccountingExportLayout);

    public async Task<AccountingLayout> UpdateAccountingLayoutAsync(AccountingLayout? layout, CancellationToken ct)
    {
        var clean = AccountingExport.Validate(layout);
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.AccountingExportLayout = System.Text.Json.JsonSerializer.Serialize(clean);
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return clean;
    }

    public async Task<decimal> UpdateCmScheduleThresholdAsync(decimal threshold, CancellationToken ct)
    {
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.CmScheduleDelayThresholdPercent = threshold;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return threshold;
    }

    /// <summary>The "sắp đến hạn" window of Việc của tôi, in days, as ADMIN set it.</summary>
    public static async Task<int> GetMyWorkDueSoonDaysAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (int?)settings.MyWorkDueSoonDays).FirstOrDefaultAsync(ct)
        ?? ReminderDefaults.DaysBefore;

    public async Task<int> GetMyWorkDueSoonDaysAsync(CancellationToken ct) => await GetMyWorkDueSoonDaysAsync(db, ct);

    public async Task<int> UpdateMyWorkDueSoonDaysAsync(int? value, CancellationToken ct)
    {
        const int min = SiteSettings.MinMyWorkDueSoonDays, max = SiteSettings.MaxMyWorkDueSoonDays;
        var days = DaysInRange(value, min, max, "MY_WORK_DUE_SOON_DAYS_INVALID",
            $"Số ngày báo sắp đến hạn phải từ {min:#,##0} đến {max:#,##0}. Ví dụ: 3.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.MyWorkDueSoonDays = days;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return days;
    }

    /// <summary>Days to handle a PH-12 ticket of this kind, or 0 when ADMIN set no deadline.</summary>
    public static async Task<int> GetComplaintHandlingDaysAsync(AppDbContext db, ComplaintKind kind, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking()
            .Select(settings => kind == ComplaintKind.Warranty ? settings.WarrantyHandlingDays : settings.ComplaintHandlingDays)
            .FirstOrDefaultAsync(ct);

    public async Task<int> GetComplaintHandlingDaysAsync(ComplaintKind kind, CancellationToken ct) =>
        await GetComplaintHandlingDaysAsync(db, kind, ct);

    public async Task<int> UpdateComplaintHandlingDaysAsync(ComplaintKind kind, int? value, CancellationToken ct)
    {
        const int max = SiteSettings.MaxComplaintHandlingDays;
        var days = DaysInRange(value, 0, max, "COMPLAINT_HANDLING_DAYS_INVALID",
            $"Số ngày xử lý phiếu phải từ 0 đến {max:#,##0}; 0 là không đặt hạn. Ví dụ: 7.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        if (kind == ComplaintKind.Warranty) settings.WarrantyHandlingDays = days;
        else settings.ComplaintHandlingDays = days;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return days;
    }

    /// <summary>Days between overdue reminders of one work task, as ADMIN set it.</summary>
    public static async Task<int> GetWorkTaskOverdueReminderIntervalDaysAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (int?)settings.WorkTaskOverdueReminderIntervalDays)
            .FirstOrDefaultAsync(ct) ?? 1;

    public async Task<int> GetWorkTaskOverdueReminderIntervalDaysAsync(CancellationToken ct) =>
        await GetWorkTaskOverdueReminderIntervalDaysAsync(db, ct);

    public async Task<int> UpdateWorkTaskOverdueReminderIntervalDaysAsync(int? value, CancellationToken ct)
    {
        const int min = SiteSettings.MinWorkTaskOverdueReminderIntervalDays, max = SiteSettings.MaxWorkTaskOverdueReminderIntervalDays;
        var days = DaysInRange(value, min, max, "WORK_TASK_OVERDUE_INTERVAL_INVALID",
            $"Số ngày giữa hai lần nhắc việc quá hạn phải từ {min:#,##0} đến {max:#,##0}. Ví dụ: 1.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.WorkTaskOverdueReminderIntervalDays = days;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return days;
    }

    public static async Task<TimeOnly> GetWeeklySummaryTimeAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (TimeOnly?)settings.WeeklySummaryTime).FirstOrDefaultAsync(ct)
        ?? SiteSettings.DefaultWeeklySummaryTime;

    public async Task<TimeOnly> GetWeeklySummaryTimeAsync(CancellationToken ct) => await GetWeeklySummaryTimeAsync(db, ct);

    public async Task<TimeOnly> UpdateWeeklySummaryTimeAsync(string? value, CancellationToken ct)
    {
        if (!TimeOnly.TryParseExact(value?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new SiteSettingsValidationException("WEEKLY_SUMMARY_TIME_INVALID", "time",
                "Giờ gửi tổng hợp tuần phải theo dạng giờ:phút 24 giờ. Ví dụ: 07:00.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.WeeklySummaryTime = time;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return time;
    }

    /// <summary>Limit A of the approval matrix for material requests (VND before VAT), or null when none is set.</summary>
    public static async Task<decimal?> GetProcurementApprovalLimitAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => settings.ProcurementApprovalLimit).FirstOrDefaultAsync(ct);

    public async Task<decimal?> GetProcurementApprovalLimitAsync(CancellationToken ct) =>
        await GetProcurementApprovalLimitAsync(db, ct);

    public async Task<decimal?> UpdateProcurementApprovalLimitAsync(decimal? limit, CancellationToken ct)
    {
        if (limit is < 0m or > MaxMoney || (limit is { } amount && decimal.Round(amount, 0) != amount))
            throw new SiteSettingsValidationException("PROCUREMENT_LIMIT_INVALID", "limit",
                "Hạn mức A phải là số tiền VND không âm, không có phần lẻ. Ví dụ: 100,000,000.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.ProcurementApprovalLimit = limit;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return limit;
    }

    public static async Task<BoqCeilingMode> GetContractBoqCeilingModeAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => settings.ContractBoqCeilingMode).FirstOrDefaultAsync(ct);

    public async Task<BoqCeilingMode> GetContractBoqCeilingModeAsync(CancellationToken ct) =>
        await GetContractBoqCeilingModeAsync(db, ct);

    public async Task<BoqCeilingMode> UpdateContractBoqCeilingModeAsync(string? mode, CancellationToken ct)
    {
        if (!Enum.TryParse<BoqCeilingMode>(mode, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed) ||
            int.TryParse(mode, out _))
            throw new SiteSettingsValidationException("CONTRACT_BOQ_CEILING_MODE_INVALID", "mode",
                "Chế độ mức trần BOQ phải là Warn (cảnh báo) hoặc Block (chặn).");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.ContractBoqCeilingMode = parsed;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return parsed;
    }

    public async Task<(int NoticeDays, int LetterDays)> GetPaymentDemandDaysAsync(CancellationToken ct)
    {
        var settings = await db.SiteSettings.AsNoTracking().FirstAsync(ct);
        return (settings.PaymentNoticeOverdueDays, settings.PaymentLetterOverdueDays);
    }

    public async Task UpdatePaymentDemandDaysAsync(int noticeDays, int letterDays, CancellationToken ct)
    {
        if (noticeDays < 1 || letterDays > SiteSettings.MaxPaymentDemandOverdueDays || noticeDays > letterDays)
            throw new SiteSettingsValidationException("PAYMENT_DEMAND_DAYS_INVALID", "noticeDays",
                $"Số ngày phải từ 1 đến {SiteSettings.MaxPaymentDemandOverdueDays}, ngày tạo thông báo không lớn hơn ngày tạo công văn. Ví dụ: 1 và 15.",
                new { max = SiteSettings.MaxPaymentDemandOverdueDays });
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.PaymentNoticeOverdueDays = noticeDays;
        settings.PaymentLetterOverdueDays = letterDays;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public static async Task<int> GetWarrantyReminderDaysAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (int?)settings.WarrantyReminderDays).FirstOrDefaultAsync(ct) ?? SiteSettings.DefaultWarrantyReminderDays;

    public async Task<int> GetWarrantyReminderDaysAsync(CancellationToken ct) => await GetWarrantyReminderDaysAsync(db, ct);

    public async Task<int> UpdateWarrantyReminderDaysAsync(int days, CancellationToken ct)
    {
        if (days < 1 || days > SiteSettings.MaxWarrantyReminderDays)
            throw new SiteSettingsValidationException("WARRANTY_REMINDER_DAYS_INVALID", "days",
                $"Số ngày nhắc phải là số nguyên từ 1 đến {SiteSettings.MaxWarrantyReminderDays}, ví dụ 30.",
                new { max = SiteSettings.MaxWarrantyReminderDays });
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.WarrantyReminderDays = days;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return days;
    }

    public static async Task<int> GetArchiveRetentionDaysAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (int?)settings.ArchiveRetentionDays).FirstOrDefaultAsync(ct)
        ?? SiteSettings.DefaultArchiveRetentionDays;

    public async Task<int> GetArchiveRetentionDaysAsync(CancellationToken ct) => await GetArchiveRetentionDaysAsync(db, ct);

    public async Task<int> UpdateArchiveRetentionDaysAsync(int days, CancellationToken ct)
    {
        if (days < 1 || days > SiteSettings.MaxArchiveRetentionDays)
            throw new SiteSettingsValidationException("ARCHIVE_RETENTION_DAYS_INVALID", "days",
                $"Số ngày được khôi phục phải là số nguyên từ 1 đến {SiteSettings.MaxArchiveRetentionDays}, ví dụ 30.",
                new { max = SiteSettings.MaxArchiveRetentionDays });
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.ArchiveRetentionDays = days;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return days;
    }

    public static async Task<int> GetResourceRequestLeadDaysAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (int?)settings.ResourceRequestLeadDays).FirstOrDefaultAsync(ct)
            ?? SiteSettings.DefaultResourceRequestLeadDays;

    public async Task<int> GetResourceRequestLeadDaysAsync(CancellationToken ct) => await GetResourceRequestLeadDaysAsync(db, ct);

    public async Task<int> UpdateResourceRequestLeadDaysAsync(int days, CancellationToken ct)
    {
        if (days < SiteSettings.MinResourceRequestLeadDays || days > SiteSettings.MaxResourceRequestLeadDays)
            throw new SiteSettingsValidationException("RESOURCE_REQUEST_LEAD_DAYS_INVALID", "days",
                $"Số ngày báo trước phải là số nguyên từ {SiteSettings.MinResourceRequestLeadDays} đến {SiteSettings.MaxResourceRequestLeadDays}.",
                new { min = SiteSettings.MinResourceRequestLeadDays, max = SiteSettings.MaxResourceRequestLeadDays });
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.ResourceRequestLeadDays = days;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return days;
    }

    public static async Task<int> GetEquipmentReminderDaysAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (int?)settings.EquipmentReminderDays).FirstOrDefaultAsync(ct) ?? SiteSettings.DefaultEquipmentReminderDays;

    public async Task<int> GetEquipmentReminderDaysAsync(CancellationToken ct) => await GetEquipmentReminderDaysAsync(db, ct);

    public async Task<int> UpdateEquipmentReminderDaysAsync(int days, CancellationToken ct)
    {
        if (days < 1 || days > SiteSettings.MaxEquipmentReminderDays)
            throw new SiteSettingsValidationException("EQUIPMENT_REMINDER_DAYS_INVALID", "days",
                $"Số ngày nhắc phải là số nguyên từ 1 đến {SiteSettings.MaxEquipmentReminderDays}, ví dụ 7.",
                new { max = SiteSettings.MaxEquipmentReminderDays });
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.EquipmentReminderDays = days;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return days;
    }

    /// <summary>Lowest expected margin (percent) a quote may have to be sent for approval, or null when none is set.</summary>
    public static async Task<decimal?> GetQuoteMinMarginPercentAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => settings.QuoteMinMarginPercent).FirstOrDefaultAsync(ct);

    public async Task<decimal?> GetQuoteMinMarginPercentAsync(CancellationToken ct) =>
        await GetQuoteMinMarginPercentAsync(db, ct);

    public async Task<decimal?> UpdateQuoteMinMarginPercentAsync(decimal? percent, CancellationToken ct)
    {
        if (percent is < 0m or > 100m || (percent is { } value && decimal.Round(value, 1) != value))
            throw new SiteSettingsValidationException("QUOTE_MARGIN_THRESHOLD_INVALID", "percent",
                "Ngưỡng biên lợi nhuận phải từ 0 đến 100, tối đa 1 chữ số thập phân. Ví dụ: 25.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.QuoteMinMarginPercent = percent;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return percent;
    }

    // The largest whole amount a decimal(18,2) column holds.
    private const decimal MaxMoney = 9_999_999_999_999_999m;

    public static async Task<int> GetRfqMinimumQuotedVendorsAsync(AppDbContext db, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking().Select(settings => (int?)settings.RfqMinimumQuotedVendors)
            .FirstOrDefaultAsync(ct) ?? SiteSettings.DefaultRfqMinimumQuotedVendors;

    public async Task<int> GetRfqMinimumQuotedVendorsAsync(CancellationToken ct) =>
        await GetRfqMinimumQuotedVendorsAsync(db, ct);

    public async Task<int> UpdateRfqMinimumQuotedVendorsAsync(int? value, CancellationToken ct)
    {
        const int min = SiteSettings.MinRfqMinimumQuotedVendors, max = SiteSettings.MaxRfqMinimumQuotedVendors;
        var count = DaysInRange(value, min, max, "RFQ_MIN_QUOTES_INVALID",
            $"Số báo giá tối thiểu phải từ {min:#,##0} đến {max:#,##0}. Ví dụ: 3.");
        var settings = await db.SiteSettings.FirstAsync(ct);
        settings.RfqMinimumQuotedVendors = count;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return count;
    }

    private static int DaysInRange(int? value, int min, int max, string code, string message) =>
        value is { } days && days >= min && days <= max
            ? days
            : throw new SiteSettingsValidationException(code, "days", message, new { min, max });

    public async Task<int> UpdateUploadLimitAsync(UploadLimitKind kind, int maxFileSizeMb, CancellationToken ct)
    {
        var settings = await db.SiteSettings.FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("SiteSettings chưa được khởi tạo.");
        switch (kind)
        {
            case UploadLimitKind.Design: settings.DesignMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.Tenders: settings.TenderMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.Capability: settings.CapabilityMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.Contracts: settings.ContractMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.Quotes: settings.QuoteMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.Rfqs: settings.RfqMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.Customers: settings.CustomerMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.WorkTasks: settings.WorkTaskMaxFileSizeMb = maxFileSizeMb; break;
            case UploadLimitKind.ProjectDocuments: settings.ProjectDocumentMaxFileSizeMb = maxFileSizeMb; break;
        }
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return maxFileSizeMb;
    }

    /// <summary>
    /// The administrator's per-file limit for a module, used as saved. The settings
    /// endpoint accepts 1 to <see cref="BusinessFileRules.MaxAllowedMb"/>, or up to
    /// <see cref="ProjectDocumentStorageService.ContractMaxFileSizeMb"/> for contracts.
    /// </summary>
    public async Task<int> GetUploadLimitMbAsync(UploadLimitKind kind, CancellationToken ct = default) =>
        (await GetUploadLimitsMbAsync(ct))[kind];

    /// <summary>The largest per-file limit of any module, read in one query.</summary>
    public async Task<int> GetLargestUploadLimitMbAsync(CancellationToken ct = default) =>
        (await GetUploadLimitsMbAsync(ct)).Values.Max();

    private async Task<Dictionary<UploadLimitKind, int>> GetUploadLimitsMbAsync(CancellationToken ct)
    {
        var limits = await db.SiteSettings.AsNoTracking()
            .Select(settings => new
            {
                settings.DesignMaxFileSizeMb,
                settings.TenderMaxFileSizeMb,
                settings.CapabilityMaxFileSizeMb,
                settings.ContractMaxFileSizeMb,
                settings.QuoteMaxFileSizeMb,
                settings.RfqMaxFileSizeMb,
                settings.CustomerMaxFileSizeMb,
                settings.WorkTaskMaxFileSizeMb,
                settings.ProjectDocumentMaxFileSizeMb,
            })
            .FirstOrDefaultAsync(ct);
        return new Dictionary<UploadLimitKind, int>
        {
            [UploadLimitKind.Design] = limits?.DesignMaxFileSizeMb ?? SiteSettings.DefaultDesignMaxFileSizeMb,
            [UploadLimitKind.Tenders] = limits?.TenderMaxFileSizeMb ?? SiteSettings.DefaultTenderMaxFileSizeMb,
            [UploadLimitKind.Capability] = limits?.CapabilityMaxFileSizeMb ?? SiteSettings.DefaultCapabilityMaxFileSizeMb,
            [UploadLimitKind.Contracts] = limits?.ContractMaxFileSizeMb ?? SiteSettings.DefaultContractMaxFileSizeMb,
            [UploadLimitKind.Quotes] = limits?.QuoteMaxFileSizeMb ?? SiteSettings.DefaultQuoteMaxFileSizeMb,
            [UploadLimitKind.Rfqs] = limits?.RfqMaxFileSizeMb ?? SiteSettings.DefaultRfqMaxFileSizeMb,
            [UploadLimitKind.Customers] = limits?.CustomerMaxFileSizeMb ?? SiteSettings.DefaultCustomerMaxFileSizeMb,
            [UploadLimitKind.WorkTasks] = limits?.WorkTaskMaxFileSizeMb ?? SiteSettings.DefaultWorkTaskMaxFileSizeMb,
            [UploadLimitKind.ProjectDocuments] = limits?.ProjectDocumentMaxFileSizeMb ?? SiteSettings.DefaultProjectDocumentMaxFileSizeMb,
        };
    }

    public async Task<SiteSettings> UpdateEmailTemplatesAsync(
        string? newApplicationSubject,
        string? newApplicationBody,
        string? notificationEmail,
        string? otpEmailSubject = null,
        string? otpEmailBody = null,
        string? quoteEmailSubject = null,
        string? quoteEmailBody = null)
    {
        var settings = await db.SiteSettings.FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("SiteSettings chưa được khởi tạo.");

        settings.NewApplicationEmailSubjectTemplate = newApplicationSubject?.Trim();
        settings.NewApplicationEmailBodyTemplate = newApplicationBody?.Trim();
        settings.NotificationEmail = notificationEmail?.Trim();
        settings.OtpEmailSubjectTemplate = otpEmailSubject?.Trim();
        settings.OtpEmailBodyTemplate = otpEmailBody?.Trim();
        if (quoteEmailSubject is not null)
            settings.QuoteEmailSubjectTemplate = ValidateQuoteTemplate(quoteEmailSubject, 200, "Tiêu đề mẫu email báo giá");
        if (quoteEmailBody is not null)
        {
            var quoteBody = ValidateQuoteTemplate(quoteEmailBody, 8000, "Nội dung mẫu email báo giá");
            if (!quoteBody.Contains("{{quoteLines}}", StringComparison.OrdinalIgnoreCase) ||
                !quoteBody.Contains("{{grandTotal}}", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Nội dung mẫu email báo giá phải có {{quoteLines}} và {{grandTotal}} để khách thấy hạng mục và tổng giá trị.");
            if (!EmailTemplateFormatter.IsSafeQuoteHtml(quoteBody))
                throw new ArgumentException("Nội dung mẫu email báo giá chỉ hỗ trợ HTML cơ bản, CSS nội tuyến an toàn; không cho phép script, liên kết hoặc thuộc tính sự kiện.");
            settings.QuoteEmailBodyTemplate = quoteBody;
        }
        settings.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        return settings;
    }

    private static string ValidateQuoteTemplate(string value, int maxLength, string field)
    {
        var trimmed = value.Trim();
        if (trimmed.Length is 0 || trimmed.Length > maxLength)
            throw new ArgumentException($"{field} phải có từ 1 đến {maxLength:#,##0} ký tự.");
        if (EmailTemplateFormatter.HasInvalidQuoteTokens(trimmed))
            throw new ArgumentException($"{field} chứa biến không được hỗ trợ hoặc sai cú pháp. Dùng các biến có sẵn trong màn hình Mẫu email.");
        return trimmed;
    }

    public async Task<SiteSettings> UpdateOtpSettingsAsync(
        bool enableOtpForRegistration,
        bool enableOtpForForgotPassword)
    {
        var settings = await db.SiteSettings.FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("SiteSettings chưa được khởi tạo.");

        settings.EnableOtpForRegistration = enableOtpForRegistration;
        settings.EnableOtpForForgotPassword = enableOtpForForgotPassword;
        settings.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        return settings;
    }

    public async Task<SiteSettings> UpdateMapEmbedAsync(string? mapEmbedUrl)
    {
        var settings = await db.SiteSettings.FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("SiteSettings chưa được khởi tạo.");

        var trimmed = mapEmbedUrl?.Trim();
        if (!string.IsNullOrEmpty(trimmed) && trimmed.Length > 1000)
        {
            throw new InvalidOperationException("MapEmbedUrl không được vượt quá 1,000 ký tự.");
        }

        settings.MapEmbedUrl = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        settings.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        return settings;
    }
}

/// <summary>A setting value outside its allowed range; the controller returns it as a coded 400.</summary>
public sealed class SiteSettingsValidationException(string code, string field, string message, object? parameters = null)
    : InvalidOperationException(message)
{
    public object ToResponse() => new { code, field, @params = parameters, message = Message };
}
