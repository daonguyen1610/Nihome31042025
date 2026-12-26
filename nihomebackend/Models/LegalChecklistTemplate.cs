namespace NihomeBackend.Models;

public enum LegalChecklistTemplateStatus { Draft, Published, Retired }

public sealed class LegalChecklistTemplate : IConcurrencyTracked
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public string? ProjectTypeCode { get; set; }
    public string? ScaleBandCode { get; set; }
    public int Priority { get; set; }
    public string NameVi { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string NameZh { get; set; } = string.Empty;
    public string NameJa { get; set; } = string.Empty;
    public string ScopeVi { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public string ScopeZh { get; set; } = string.Empty;
    public string ScopeJa { get; set; } = string.Empty;
    public string ItemsJson { get; set; } = "[]";
    public LegalChecklistTemplateStatus Status { get; set; }
    public int CreatedByUserId { get; set; }
    public int UpdatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? PublishedByUserId { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? ApprovalReference { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public const int MaxNameLength = 200;
    public const int MaxScopeLength = 2000;

    /// <summary>Fields written in Vietnamese on the template and translated in Dịch nội dung.</summary>
    public static readonly string[] TranslatedFields = ["Name", "Scope"];
    public static readonly string[] TranslationLanguages = ["en", "zh", "ja"];

    public string Source(string field) => field == nameof(Name) ? NameVi : ScopeVi;

    public string Translation(string field, string language) => (field, language) switch
    {
        (nameof(Name), "en") => Name,
        (nameof(Name), "zh") => NameZh,
        (nameof(Name), "ja") => NameJa,
        (nameof(Scope), "en") => Scope,
        (nameof(Scope), "zh") => ScopeZh,
        (nameof(Scope), "ja") => ScopeJa,
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    public void SetTranslation(string field, string language, string value)
    {
        switch (field, language)
        {
            case (nameof(Name), "en"): Name = value; break;
            case (nameof(Name), "zh"): NameZh = value; break;
            case (nameof(Name), "ja"): NameJa = value; break;
            case (nameof(Scope), "en"): Scope = value; break;
            case (nameof(Scope), "zh"): ScopeZh = value; break;
            case (nameof(Scope), "ja"): ScopeJa = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }
    }
}
