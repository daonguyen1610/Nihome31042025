using System.Text.Json;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class ProjectBoqWorkbookPreview
{
    public string TemplateCode { get; init; } = string.Empty;
    public string SourceHash { get; init; } = string.Empty;
    public List<BoqWorkbookSheetSummary> Sheets { get; init; } = [];
    public int ItemCount { get; init; }
    public int SkippedCount { get; init; }
    public int MissingPriceCount { get; init; }
    public int MissingUnitCount { get; init; }
    public decimal Total { get; init; }
    public int WarningCount { get; init; }
    public List<BoqWorkbookIssue> Warnings { get; init; } = [];
}

public sealed class ProjectBoqWorkbookService(IProcurementService procurement, IBusinessDocumentStorageService storage)
{
    // The sheets and columns of a workbook, so the person can confirm or change them before checking it.
    public async Task<IReadOnlyList<BoqSheetLayout>> LayoutAsync(int projectId, IFormFile? file, CancellationToken ct)
    {
        await procurement.EnsureBoqUploadAllowedAsync(projectId, null, ct);
        return ProjectBoqWorkbookParser.Layouts(await ReadAsync(file, ct));
    }

    public async Task<ProjectBoqWorkbookPreview> PreviewAsync(
        int projectId, string? templateCode, IFormFile? file, string? mapping, CancellationToken ct)
    {
        await procurement.EnsureBoqUploadAllowedAsync(projectId, null, ct);
        var (template, parsed) = await ParseAsync(templateCode, file, mapping, ct);
        return new()
        {
            TemplateCode = template.Code,
            SourceHash = parsed.Sha256,
            Sheets = parsed.Sheets,
            ItemCount = parsed.Sheets.Sum(sheet => sheet.ItemCount),
            SkippedCount = parsed.Sheets.Sum(sheet => sheet.SkippedCount),
            MissingPriceCount = parsed.Sheets.Sum(sheet => sheet.MissingPriceCount),
            MissingUnitCount = parsed.Sheets.Sum(sheet => sheet.MissingUnitCount),
            Total = parsed.Sheets.Sum(sheet => sheet.Total),
            WarningCount = parsed.WarningCount,
            Warnings = parsed.Warnings,
        };
    }

    public async Task<ProjectBoqRevisionResponse> ImportAsync(
        int projectId, string? templateCode, IFormFile? file, string? sourceHash, int? upstreamContractId, int userId, CancellationToken ct,
        int? sourceWorkPackageId = null, string? mapping = null, bool acceptWarnings = false)
    {
        await procurement.EnsureBoqUploadAllowedAsync(projectId, upstreamContractId, ct);
        var (template, parsed) = await ParseAsync(templateCode, file, mapping, ct);
        if (!string.Equals(sourceHash, parsed.Sha256, StringComparison.OrdinalIgnoreCase)) throw new BoqWorkbookException("changedFile");
        // The server holds the confirmation: a warning that was not accepted stops the import, whatever the screen did.
        if (parsed.WarningCount > 0 && !acceptWarnings) throw new BoqWorkbookException("warningsNotAccepted", parsed);
        var existing = await procurement.FindDraftWorkbookRevisionAsync(
            projectId, template.Code, parsed.Sha256, upstreamContractId, ct, sourceWorkPackageId);
        if (existing != null) return existing;
        var stored = await storage.StoreAsync(file, BusinessDocumentArea.Boq, ct);
        try
        {
            return await procurement.CreateBoqRevisionFromWorkbookAsync(projectId,
                new(template, Path.GetFileName(file!.FileName), stored.Path, upstreamContractId, parsed, sourceWorkPackageId), userId, ct);
        }
        catch
        {
            storage.Delete(stored.Path, BusinessDocumentArea.Boq);
            throw;
        }
    }

    public async Task<ManagedDocumentContent?> GetWorkbookAsync(int projectId, int revisionId, CancellationToken ct)
    {
        var path = await procurement.GetBoqWorkbookPathAsync(projectId, revisionId, ct);
        return path == null ? null : storage.GetContent(BusinessDocumentArea.Boq, Path.GetFileName(path));
    }

    private static async Task<(BoqTemplate Template, BoqWorkbookParseResult Parsed)> ParseAsync(
        string? templateCode, IFormFile? file, string? mapping, CancellationToken ct)
    {
        var other = string.Equals(templateCode, ProjectBoqTemplateCatalog.Other.Code, StringComparison.OrdinalIgnoreCase);
        var template = other ? ProjectBoqTemplateCatalog.Other : ProjectBoqTemplateCatalog.Find(templateCode) ?? throw new BoqWorkbookException("template");
        var chosen = other ? ReadMapping(mapping) : null;
        var parsed = ProjectBoqWorkbookParser.Parse(await ReadAsync(file, ct), template, chosen);
        if (!parsed.IsValid) throw new BoqWorkbookException("invalidRows", parsed);
        return (template, parsed);
    }

    private static async Task<byte[]> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file == null || file.Length is <= 0 or > ProjectBoqWorkbookParser.MaxFileBytes ||
            !Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new BoqWorkbookException("file");
        using var bytes = new MemoryStream();
        await file.CopyToAsync(bytes, ct);
        return bytes.ToArray();
    }

    // The columns the person chose arrive as JSON; the parser checks that they are real before reading.
    private static List<BoqSheetMapping>? ReadMapping(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var chosen = JsonSerializer.Deserialize<List<BoqSheetMapping>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return chosen is null || chosen.Any(item => item is null) ? throw new BoqWorkbookException("mapping") : chosen;
        }
        catch (JsonException) { throw new BoqWorkbookException("mapping"); }
    }
}
