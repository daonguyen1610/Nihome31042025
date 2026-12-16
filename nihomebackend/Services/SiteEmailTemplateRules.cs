using System.Text.RegularExpressions;

namespace NihomeBackend.Services;

/// <summary>The same checks the Vietnamese text of each site email gets, applied to its English, Chinese and Japanese texts (issue #680).</summary>
public static partial class SiteEmailTemplateRules
{
    private static readonly string[] OtpTokens = ["siteName", "otpCode", "otpExpireMinutes"];

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex TokenRegex();

    /// <summary>The trimmed text, or an <see cref="ArgumentException"/> whose message names the rule.</summary>
    public static string Validate(string code, string value, bool body) => code switch
    {
        SiteEmailTemplateCodes.Otp => ValidateOtp(value, body),
        SiteEmailTemplateCodes.Quote => body ? SiteSettingsService.ValidateQuoteBody(value) : SiteSettingsService.ValidateQuoteSubject(value),
        SiteEmailTemplateCodes.ContractRenewal or SiteEmailTemplateCodes.ContractEnd => ContractReminderTemplates.Validate(value, body),
        _ => throw new ArgumentException("Không có mẫu email với mã này."),
    };

    private static string ValidateOtp(string value, bool body)
    {
        var text = value.Trim();
        if (text.Length < 1 || text.Length > (body ? 8000 : 200) || (!body && (text.Contains('\r') || text.Contains('\n'))))
            throw new ArgumentException(body ? "Nội dung mẫu email OTP cần 1–8,000 ký tự." : "Tiêu đề mẫu email OTP cần 1–200 ký tự trên một dòng.");
        var rest = TokenRegex().Replace(text, "");
        if (TokenRegex().Matches(text).Any(match => !OtpTokens.Contains(match.Groups[1].Value, StringComparer.OrdinalIgnoreCase)) ||
            rest.Contains("{{") || rest.Contains("}}"))
            throw new ArgumentException("Mẫu email OTP chỉ dùng biến: " + string.Join(", ", OtpTokens) + ".");
        if (body && !text.Contains("{{otpCode}}", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Nội dung mẫu email OTP phải có {{otpCode}} để người dùng thấy mã.");
        return text;
    }
}
