using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class BoqTemplateSheet
{
    public string Name { get; set; } = string.Empty;
    public Dictionary<string, string> Headers { get; set; } = [];
    public int FirstRow { get; set; }
    public string SttColumn { get; set; } = string.Empty;
    public string DescriptionColumn { get; set; } = string.Empty;
    // Use only the first line as the item name; the scope text below it stays in the stored file.
    public bool DescriptionFirstLine { get; set; }
    public string UnitColumn { get; set; } = string.Empty;
    public string QuantityColumn { get; set; } = string.Empty;
    public string UnitPriceColumn { get; set; } = string.Empty;
    public string AmountColumn { get; set; } = string.Empty;
    public string SubtotalPrefix { get; set; } = string.Empty;
    public string TotalLabel { get; set; } = string.Empty;
    // A fixed total cell above the rows (GNF), instead of a total label that ends the sheet.
    public string? TotalCell { get; set; }
    // Excel ROUND digits the sheet applies to its total (GNF C4 rounds to 100,000).
    public int? TotalDecimals { get; set; }
    // The layout numbers headings and leaves items unnumbered (GNF): a row is an item when its
    // price or amount cell is filled in and it has a unit or a quantity.
    public bool ItemsWithoutStt { get; set; }
    // Unit-price columns added to the first (ME base: labour and machines; Trọn gói: labour, then machines).
    public List<string> ExtraPriceColumns { get; set; } = [];
    // Text appended to the item name, such as the pipe size in the ME base's PCCC sheet.
    public string? SpecColumn { get; set; }
    // Unnumbered rows with a quantity break down the item above them (count × length × width × height):
    // they are not items or headings, and a price on one is an error.
    public bool MeasurementRows { get; set; }
    // The column measurement rows fill in, when it is not the quantity column (Trọn gói: KL beside KL TỔNG).
    public string? MeasurementColumn { get; set; }
}

public sealed class BoqTemplate
{
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    public string File { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public decimal AmountTolerance { get; set; }
    // Sheets kept in the form but not read, such as the cover and the summary.
    public List<string> IgnoredSheets { get; set; } = [];
    public List<BoqTemplateSheet> Sheets { get; set; } = [];
    // A header-driven template (BMA, 18 columns) is read by the titles in row 1 of any sheet, not by
    // named sheets and fixed cells: HeaderColumns lists every title in order, RequiredHeaders the six a sheet must have.
    public List<string> HeaderColumns { get; set; } = [];
    public List<string> RequiredHeaders { get; set; } = [];
    public string? DescriptionKey { get; set; }
    // FR-045: a BOQ of this template may be sent for approval with lines that have no unit price, once the submitter confirms.
    public bool AllowUnpricedSubmit { get; set; }
    public bool IsHeaderDriven => HeaderColumns.Count > 0;
}

// Each template is an edited copy of a customer workbook; templates.json says how to read it.
public static class ProjectBoqTemplateCatalog
{
    private const string ResourcePrefix = "nihomebackend.Data.BoqTemplates.";
    private static readonly Lazy<IReadOnlyList<BoqTemplate>> Templates = new(Load);

    public static IReadOnlyList<BoqTemplate> All => Templates.Value;

    // "Mẫu BOQ khác" (#575): the file is kept as it is and no line is read; the uploader may type the total.
    public const string OtherCode = ProjectBoqRevision.KeptFileTemplateCode;
    // The largest total a kept-file BOQ or the quote built from it may hold (decimal 18,4).
    public const decimal MaxKeptFileTotal = 99_999_999_999_999m;
    public static readonly BoqTemplate Other = new() { Code = OtherCode, NameKey = "boqWorkbook.template.other", Currency = "VND" };

    public static BoqTemplate? Find(string? code) =>
        All.FirstOrDefault(template => string.Equals(template.Code, code, StringComparison.OrdinalIgnoreCase));

    // The download is the stored file itself, so it keeps the customer's exact formatting.
    public static byte[] ReadFile(BoqTemplate template)
    {
        using var stream = Resource(template.File);
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    // Templates never change at runtime, so each outline is read once.
    public static IReadOnlyList<BoqOutlineSheet> Outline(BoqTemplate template) =>
        Outlines.GetOrAdd(template.Code, _ => ProjectBoqWorkbookParser.Outline(ReadFile(template), template));

    private static readonly ConcurrentDictionary<string, IReadOnlyList<BoqOutlineSheet>> Outlines = new(StringComparer.OrdinalIgnoreCase);

    // Column titles and the fixed total row of each template sheet, to read a file the customer cut down (FR-004a).
    public static IReadOnlyDictionary<string, BoqSheetShape> Shapes(BoqTemplate template) =>
        ShapeCache.GetOrAdd(template.Code, _ => ProjectBoqWorkbookParser.Shapes(ReadFile(template), template));

    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, BoqSheetShape>> ShapeCache = new(StringComparer.OrdinalIgnoreCase);

    // Reading every template workbook takes about a second, so the app does it once at start-up
    // instead of on the first person who opens the template list or uploads a BOQ.
    public static void WarmUp() => Parallel.ForEach(All, template =>
    {
        Outline(template);
        Shapes(template);
    });

    private static IReadOnlyList<BoqTemplate> Load()
    {
        using var stream = Resource("templates.json");
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.GetProperty("templates").Deserialize<List<BoqTemplate>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static Stream Resource(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + name)
        ?? throw new InvalidOperationException($"Missing BOQ template resource {name}.");
}
