using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class ProjectBoqWorkbookPreview
{
    public string TemplateCode { get; init; } = string.Empty;
    public string SourceHash { get; init; } = string.Empty;
    public List<BoqWorkbookSheetSummary> Sheets { get; init; } = [];
    public int ItemCount { get; init; }
    public int NegativeQuantityCount { get; init; }
    public int SkippedCount { get; init; }
    public int MissingPriceCount { get; init; }
    public bool AllowsUnpricedSubmit { get; init; }
    public int MissingUnitCount { get; init; }
    public decimal Total { get; init; }
    public int WarningCount { get; init; }
    public List<BoqWorkbookIssue> Warnings { get; init; } = [];
}

public sealed class ProjectBoqWorkbookService(IProcurementService procurement, IBusinessDocumentStorageService storage)
{
    public async Task<ProjectBoqWorkbookPreview> PreviewAsync(int projectId, string? templateCode, IFormFile? file, CancellationToken ct)
    {
        await procurement.EnsureBoqUploadAllowedAsync(projectId, null, ct);
        var (template, parsed) = await ParseAsync(templateCode, file, ct);
        return new()
        {
            TemplateCode = template.Code,
            SourceHash = parsed.Sha256,
            AllowsUnpricedSubmit = template.AllowUnpricedSubmit,
            Sheets = parsed.Sheets,
            ItemCount = parsed.Sheets.Sum(sheet => sheet.ItemCount),
            NegativeQuantityCount = parsed.Sheets.Sum(sheet => sheet.NegativeQuantityCount),
            SkippedCount = parsed.Sheets.Sum(sheet => sheet.SkippedCount),
            MissingPriceCount = parsed.Sheets.Sum(sheet => sheet.MissingPriceCount),
            MissingUnitCount = parsed.Sheets.Sum(sheet => sheet.MissingUnitCount),
            Total = parsed.Sheets.Sum(sheet => sheet.Total),
            WarningCount = parsed.WarningCount,
            Warnings = parsed.Warnings,
        };
    }

    // Returns the notices the uploader confirmed, for the audit log (owner decision 2026-12-08).
    public async Task<(ProjectBoqRevisionResponse Revision, List<BoqWorkbookIssue> Warnings)> ImportAsync(
        int projectId, string? templateCode, IFormFile? file, string? sourceHash, int? upstreamContractId, int userId, CancellationToken ct,
        int? sourceWorkPackageId = null, bool acceptWarnings = false, string? manualTotalText = null)
    {
        var manualTotal = ParseManualTotal(manualTotalText);
        await procurement.EnsureBoqUploadAllowedAsync(projectId, upstreamContractId, ct);
        var (template, parsed) = await ParseAsync(templateCode, file, ct);
        if (!string.Equals(sourceHash, parsed.Sha256, StringComparison.OrdinalIgnoreCase)) throw new BoqWorkbookException("changedFile");
        // The server holds the confirmation (FR-004a): notices that were not accepted stop the import.
        if (parsed.WarningCount > 0 && !acceptWarnings) throw new BoqWorkbookException("warningsNotAccepted");
        var keptFile = template == ProjectBoqTemplateCatalog.Other;
        // For a kept file the typed total is part of the version: a new total makes a new draft.
        decimal? versionTotal = keptFile ? manualTotal ?? 0 : null;
        var existing = await procurement.FindDraftWorkbookRevisionAsync(
            projectId, template.Code, parsed.Sha256, upstreamContractId, userId, ct, sourceWorkPackageId, versionTotal);
        if (existing != null) return (existing, parsed.Warnings);
        var stored = await storage.StoreAsync(file, BusinessDocumentArea.Boq, ct);
        try
        {
            return (await procurement.CreateBoqRevisionFromWorkbookAsync(projectId,
                new(template, Path.GetFileName(file!.FileName), stored.Path, upstreamContractId, parsed, sourceWorkPackageId,
                    keptFile ? manualTotal : null), userId, ct),
                parsed.Warnings);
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

    // A typed total is optional; when given it must be a plain number above 0 (FR-004b). The form sends it
    // as text so a malformed value gets the same error code as an out-of-range one.
    private static decimal? ParseManualTotal(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!decimal.TryParse(text.Trim(), System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var total) ||
            Math.Round(total, 4) <= 0 || total > ProjectBoqTemplateCatalog.MaxKeptFileTotal)
            throw new BoqWorkbookException("manualTotal");
        return Math.Round(total, 4);
    }

    private static async Task<(BoqTemplate Template, BoqWorkbookParseResult Parsed)> ParseAsync(string? templateCode, IFormFile? file, CancellationToken ct)
    {
        var template = string.Equals(templateCode, ProjectBoqTemplateCatalog.OtherCode, StringComparison.OrdinalIgnoreCase)
            ? ProjectBoqTemplateCatalog.Other
            : ProjectBoqTemplateCatalog.Find(templateCode) ?? throw new BoqWorkbookException("template");
        if (file == null || file.Length is <= 0 or > ProjectBoqWorkbookParser.MaxFileBytes ||
            !Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new BoqWorkbookException("file");
        using var bytes = new MemoryStream();
        await file.CopyToAsync(bytes, ct);
        var parsed = template == ProjectBoqTemplateCatalog.Other
            ? ProjectBoqWorkbookParser.Keep(bytes.ToArray())
            : ProjectBoqWorkbookParser.Parse(bytes.ToArray(), template);
        if (!parsed.IsValid) throw new BoqWorkbookException("invalidRows", parsed);
        return (template, parsed);
    }
}
