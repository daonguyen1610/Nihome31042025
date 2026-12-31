using System.Globalization;

namespace NihomeBackend.Services;

/// <summary>
/// Type and size rules for business documents uploaded to design records,
/// tenders and capability documents. Each module's size limit is an
/// administrator setting (Cài đặt → Giới hạn tệp …, see <see cref="UploadLimitKind"/>).
/// </summary>
public static class BusinessFileRules
{
    public sealed record FileProblem(string Message, string? Code = null, object? Params = null);

    /// <summary>Highest limit an administrator may set, as for other project documents.</summary>
    public const int MaxAllowedMb = (int)(ProjectDocumentStorageService.MaxFileSize / (1024 * 1024));

    public static readonly IReadOnlySet<string> AllowedExtensions = new HashSet<string>(
        [".pdf", ".doc", ".docx", ".xls", ".xlsx", ".png", ".jpg", ".jpeg"],
        StringComparer.OrdinalIgnoreCase);


    /// <summary>Why the file cannot be attached, in Vietnamese; null when it can.</summary>
    public static string? Problem(IFormFile file, int maxMb) => Validate(file, maxMb)?.Message;

    public static FileProblem? Validate(IFormFile file, int maxMb)
    {
        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            var shown = string.IsNullOrWhiteSpace(extension) ? "không có đuôi" : extension.ToLowerInvariant();
            return new($"Tệp “{file.FileName}” ({shown}) chưa được nhận. " +
                "Chỉ nhận PDF, Word (.doc, .docx), Excel (.xls, .xlsx) và ảnh PNG, JPG.");
        }
        return ValidateSize(file, maxMb);
    }

    /// <summary>
    /// Why the file is empty or larger than the Settings limit, in Vietnamese; null when
    /// its size is fine. For modules with their own type rule (e.g. RFQ evidence).
    /// </summary>
    public static string? SizeProblem(IFormFile file, int maxMb) => ValidateSize(file, maxMb)?.Message;

    private static FileProblem? ValidateSize(IFormFile file, int maxMb)
    {
        if (file.Length == 0)
            return new($"Tệp “{file.FileName}” trống. Hãy kiểm tra lại tệp rồi tải lên.");
        if (file.Length > (long)maxMb * 1024 * 1024)
        {
            var megabytes = (file.Length / 1024d / 1024d).ToString("#,##0.0", CultureInfo.InvariantCulture);
            return new($"Tệp “{file.FileName}” nặng {megabytes} MB, vượt giới hạn {maxMb:#,##0} MB. " +
                "Hãy nén hoặc tách tệp, hoặc nhờ ADMIN tăng giới hạn, rồi tải lên lại.", "BUSINESS_FILE_TOO_LARGE",
                new { name = file.FileName, size = megabytes, max = maxMb });
        }
        return null;
    }
}
