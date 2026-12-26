using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IMaterialRateService
{
    Task<MaterialRateRevisionResponse?> SaveConfiguredRowsAsync(int catalogId, int revisionId, SaveBoqRowsRequest request, int userId, string? sourceFile = null, string? sourceHash = null, CancellationToken ct = default);
    Task<List<MaterialRateCatalogResponse>> ListCatalogsAsync(string? search, bool includeInactive, MaterialRateCatalogType? catalogType = null, CancellationToken ct = default);
    Task<MaterialRateCatalogResponse?> GetCatalogAsync(int id, CancellationToken ct = default);
    Task<MaterialRateCatalogResponse> CreateCatalogAsync(UpsertMaterialRateCatalogRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRateCatalogResponse?> UpdateCatalogAsync(int id, UpsertMaterialRateCatalogRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRateCatalogResponse?> DeleteCatalogAsync(int id, CancellationToken ct = default);
    Task<List<MaterialRateRevisionResponse>?> ListRevisionsAsync(int catalogId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> GetRevisionAsync(int catalogId, int revisionId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> CreateRevisionAsync(int catalogId, CreateMaterialRateRevisionRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> CreateInvestmentLineAsync(int catalogId, int revisionId, UpsertInvestmentRateLineRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> UpdateInvestmentLineAsync(int catalogId, int revisionId, int lineId, UpsertInvestmentRateLineRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> DeleteInvestmentLineAsync(int catalogId, int revisionId, int lineId, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> CreateBoqLineAsync(int catalogId, int revisionId, UpsertBoqMaterialRateLineRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> UpdateBoqLineAsync(int catalogId, int revisionId, int lineId, UpsertBoqMaterialRateLineRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> DeleteBoqLineAsync(int catalogId, int revisionId, int lineId, int userId, CancellationToken ct = default);
    Task<MaterialRateImportResponse?> ImportAsync(
        int catalogId,
        int revisionId,
        Stream stream,
        int userId,
        string fileName = "upload.csv",
        CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> ReplaceBoqLinesAsync(
        int catalogId,
        int revisionId,
        IReadOnlyList<UpsertBoqMaterialRateLineRequest> requests,
        string sourceFileName,
        string sourceHash,
        string mappingJson,
        int userId,
        CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> ApproveAsync(int catalogId, int revisionId, string? note, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> RejectAsync(int catalogId, int revisionId, string? note, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> RetireAsync(int catalogId, int revisionId, string? note, int userId, CancellationToken ct = default);
    Task<MaterialRateRevisionResponse?> GetEffectiveAsync(int catalogId, DateOnly? onDate, CancellationToken ct = default);
}

public sealed partial class MaterialRateService(
    AppDbContext db,
    IUtf8CsvParser csvParser,
    IMaterialRateSpreadsheetService spreadsheetService) : IMaterialRateService
{
    public static readonly IReadOnlyList<string> CsvHeaders =
    [
        "MaterialCode",
        "MaterialName",
        "Unit",
        "NormPerSqm",
        "UnitRate",
        "WastePercent",
    ];

    public static readonly IReadOnlyList<string> BoqCsvHeaders =
    [
        "ItemCode",
        "ItemName",
        "Unit",
        "Quantity",
        "UnitPrice",
    ];

    private const decimal MaxQuantity = 999999999999.999999m;
    private const decimal MaxRate = 99999999999999.9999m;
    private const decimal MaxAmount = 99999999999999.9999m;

    public Task<List<MaterialRateCatalogResponse>> ListCatalogsAsync(
        string? search,
        bool includeInactive,
        MaterialRateCatalogType? catalogType = null,
        CancellationToken ct = default)
    {
        var query = db.MaterialRateCatalogs.AsNoTracking().AsQueryable();
        if (!includeInactive) query = query.Where(catalog => catalog.IsActive);
        if (catalogType.HasValue) query = query.Where(catalog => catalog.CatalogType == catalogType.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(catalog =>
                EF.Functions.Like(catalog.Code, pattern) || EF.Functions.Like(catalog.Name, pattern));
        }

        return query
            .OrderBy(catalog => catalog.Code)
            .Select(catalog => new MaterialRateCatalogResponse
            {
                Id = catalog.Id,
                BoqConfiguration = BoqConfigurationRules.Read(catalog.BoqConfigurationJson),
                BoqConfigurationHash = BoqConfigurationRules.Hash(catalog.BoqConfigurationJson),
                CatalogType = catalog.CatalogType,
                Code = catalog.Code,
                Name = catalog.Name,
                Description = catalog.Description,
                Currency = catalog.Currency,
                IsActive = catalog.IsActive,
                RevisionCount = catalog.Revisions.Count,
                CreatedAt = catalog.CreatedAt,
                UpdatedAt = catalog.UpdatedAt,
            })
            .ToListAsync(ct);
    }

    public async Task<MaterialRateCatalogResponse?> GetCatalogAsync(int id, CancellationToken ct = default)
    {
        var catalog = await db.MaterialRateCatalogs
            .AsNoTracking()
            .Include(item => item.Revisions)
            .FirstOrDefaultAsync(item => item.Id == id, ct);
        return catalog is null ? null : MapCatalog(catalog);
    }

    public async Task<MaterialRateCatalogResponse> CreateCatalogAsync(
        UpsertMaterialRateCatalogRequest request,
        int userId,
        CancellationToken ct = default)
    {
        ValidateCatalogName(request.Name);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.MaterialRateCatalogs.AnyAsync(item => item.Code == code, ct))
        {
            throw new MaterialRateOperationException($"Mã danh mục đơn giá '{code}' đã tồn tại.");
        }

        var now = DateTime.UtcNow;
        var catalog = new MaterialRateCatalog
        {
            CatalogType = request.CatalogType,
            Code = code,
            Name = request.Name.Trim(),
            Description = Clean(request.Description),
            Currency = await SystemCurrency.ResolveAsync(db, ct),
            IsActive = request.IsActive,
            CreatedAt = now,
            CreatedByUserId = userId,
            UpdatedAt = now,
            UpdatedByUserId = userId,
        };
        db.MaterialRateCatalogs.Add(catalog);
        await db.SaveChangesAsync(ct);
        return MapCatalog(catalog);
    }

    public async Task<MaterialRateCatalogResponse?> UpdateCatalogAsync(
        int id,
        UpsertMaterialRateCatalogRequest request,
        int userId,
        CancellationToken ct = default)
    {
        var catalog = await db.MaterialRateCatalogs.Include(item => item.Revisions).FirstOrDefaultAsync(item => item.Id == id, ct);
        if (catalog is null) return null;

        ValidateCatalogName(request.Name);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.MaterialRateCatalogs.AnyAsync(item => item.Id != id && item.Code == code, ct))
        {
            throw new MaterialRateOperationException($"Mã danh mục đơn giá '{code}' đã tồn tại.");
        }
        // Keep the catalog's stored currency: a settings change must not relabel
        // historical approved prices, and editing must not require a match.
        var currency = catalog.Currency;
        if (catalog.Revisions.Any(revision => revision.Status is MaterialRateRevisionStatus.Approved or MaterialRateRevisionStatus.Retired) &&
            (!string.Equals(catalog.Code, code, StringComparison.Ordinal) ||
             !string.Equals(catalog.Currency, currency, StringComparison.Ordinal) ||
             catalog.CatalogType != request.CatalogType))
        {
            throw new MaterialRateOperationException("Không được đổi loại, mã danh mục hoặc tiền tệ sau khi đã có phiên bản được duyệt.");
        }

        if (catalog.BoqConfigurationJson != null && request.CatalogType != MaterialRateCatalogType.Boq) throw BoqConfigurationRules.Error("categoryLocked");
        catalog.CatalogType = request.CatalogType;
        catalog.Code = code;
        catalog.Name = request.Name.Trim();
        catalog.Description = Clean(request.Description);
        catalog.Currency = currency;
        catalog.IsActive = request.IsActive;
        catalog.UpdatedAt = DateTime.UtcNow;
        catalog.UpdatedByUserId = userId;
        await db.SaveChangesAsync(ct);
        return MapCatalog(catalog);
    }

    public async Task<MaterialRateCatalogResponse?> DeleteCatalogAsync(int id, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var catalog = await db.MaterialRateCatalogs
            .Include(item => item.Revisions)
            .ThenInclude(revision => revision.Lines)
            .FirstOrDefaultAsync(item => item.Id == id, ct);
        if (catalog is null) return null;

        if (catalog.BoqConfigurationJson != null) throw DeleteBlocked();
        var revisionIds = catalog.Revisions.Select(revision => revision.Id).ToList();
        if (revisionIds.Count > 0 &&
            (await db.Quotes.AnyAsync(quote =>
                 quote.MaterialRateRevisionId.HasValue && revisionIds.Contains(quote.MaterialRateRevisionId.Value), ct) ||
             await db.QuoteVersionSnapshots.AnyAsync(snapshot =>
                 snapshot.MaterialRateRevisionId.HasValue && revisionIds.Contains(snapshot.MaterialRateRevisionId.Value), ct)))
        {
            throw DeleteBlocked();
        }

        var response = MapCatalog(catalog);
        db.MaterialRateCatalogs.Remove(catalog);
        try
        {
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw DeleteBlocked();
        }
        return response;
    }

    public async Task<List<MaterialRateRevisionResponse>?> ListRevisionsAsync(int catalogId, CancellationToken ct = default)
    {
        if (!await db.MaterialRateCatalogs.AnyAsync(item => item.Id == catalogId, ct)) return null;
        var revisions = await db.MaterialRateRevisions
            .AsNoTracking()
            .Include(item => item.Catalog)
            .Include(item => item.Lines)
            .Where(item => item.CatalogId == catalogId)
            .OrderByDescending(item => item.Version)
            .ToListAsync(ct);
        return revisions.Select(MapRevision).ToList();
    }

    public async Task<MaterialRateRevisionResponse?> GetRevisionAsync(
        int catalogId,
        int revisionId,
        CancellationToken ct = default)
    {
        var revision = await RevisionQuery()
            .FirstOrDefaultAsync(item => item.Id == revisionId && item.CatalogId == catalogId, ct);
        return revision is null ? null : MapRevision(revision);
    }

    public async Task<MaterialRateRevisionResponse?> CreateRevisionAsync(
        int catalogId,
        CreateMaterialRateRevisionRequest request,
        int userId,
        CancellationToken ct = default)
    {
        if (!await db.MaterialRateCatalogs.AnyAsync(item => item.Id == catalogId, ct)) return null;
        ValidateEffectiveRange(request.EffectiveFrom, request.EffectiveTo);

        var version = 1 + (await db.MaterialRateRevisions
            .Where(item => item.CatalogId == catalogId)
            .Select(item => (int?)item.Version)
            .MaxAsync(ct) ?? 0);
        var now = DateTime.UtcNow;
        var revision = new MaterialRateRevision
        {
            CatalogId = catalogId,
            Version = version,
            EffectiveFrom = request.EffectiveFrom,
            EffectiveTo = request.EffectiveTo,
            Note = Clean(request.Note),
            CreatedAt = now,
            CreatedByUserId = userId,
            UpdatedAt = now,
            UpdatedByUserId = userId,
        };
        db.MaterialRateRevisions.Add(revision);
        await db.SaveChangesAsync(ct);
        return await GetRevisionAsync(catalogId, revision.Id, ct);
    }

    public async Task<MaterialRateRevisionResponse?> CreateInvestmentLineAsync(
        int catalogId,
        int revisionId,
        UpsertInvestmentRateLineRequest request,
        int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await GetEditableInvestmentRevisionAsync(catalogId, revisionId, ct);
        if (revision is null) return null;
        var values = ValidateInvestmentLine(request);
        EnsureUniqueLineCode(revision, values.Code, DuplicateInvestmentCode);
        revision.Lines.Add(new MaterialRateLine
        {
            MaterialCode = values.Code,
            MaterialName = values.Name,
            Unit = values.Unit,
            NormPerSqm = values.Norm,
            UnitRate = values.Rate,
            WastePercent = values.Waste,
            AmountPerSqm = values.Amount,
            SortOrder = revision.Lines.Count == 0 ? 1 : revision.Lines.Max(line => line.SortOrder) + 1,
        });
        TouchRevision(revision, userId);
        try
        {
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw DuplicateInvestmentCode();
        }
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public async Task<MaterialRateRevisionResponse?> UpdateInvestmentLineAsync(
        int catalogId,
        int revisionId,
        int lineId,
        UpsertInvestmentRateLineRequest request,
        int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await GetEditableInvestmentRevisionAsync(catalogId, revisionId, ct);
        if (revision is null) return null;
        var line = revision.Lines.FirstOrDefault(item => item.Id == lineId);
        if (line is null) return null;
        var values = ValidateInvestmentLine(request);
        EnsureUniqueLineCode(revision, values.Code, DuplicateInvestmentCode, lineId);
        line.MaterialCode = values.Code;
        line.MaterialName = values.Name;
        line.Unit = values.Unit;
        line.NormPerSqm = values.Norm;
        line.UnitRate = values.Rate;
        line.WastePercent = values.Waste;
        line.AmountPerSqm = values.Amount;
        TouchRevision(revision, userId);
        try
        {
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw DuplicateInvestmentCode();
        }
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public async Task<MaterialRateRevisionResponse?> DeleteInvestmentLineAsync(
        int catalogId,
        int revisionId,
        int lineId,
        int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await GetEditableInvestmentRevisionAsync(catalogId, revisionId, ct);
        if (revision is null) return null;
        var line = revision.Lines.FirstOrDefault(item => item.Id == lineId);
        if (line is null) return null;
        db.MaterialRateLines.Remove(line);
        revision.Lines.Remove(line);
        var remainingLines = revision.Lines.OrderBy(item => item.SortOrder).ToList();
        for (var index = 0; index < remainingLines.Count; index++) remainingLines[index].SortOrder = index + 1;
        TouchRevision(revision, userId);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public async Task<MaterialRateRevisionResponse?> CreateBoqLineAsync(
        int catalogId,
        int revisionId,
        UpsertBoqMaterialRateLineRequest request,
        int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await GetEditableBoqRevisionAsync(catalogId, revisionId, ct);
        if (revision is null) return null;
        var values = ValidateBoqLine(request);
        EnsureUniqueLineCode(revision, values.Code, DuplicateBoqCode);
        revision.Lines.Add(new MaterialRateLine
        {
            MaterialCode = values.Code,
            MaterialName = values.Name,
            Unit = values.Unit,
            Quantity = values.Quantity,
            UnitRate = values.UnitPrice,
            AmountPerSqm = values.Amount,
            SortOrder = revision.Lines.Count == 0 ? 1 : revision.Lines.Max(line => line.SortOrder) + 1,
        });
        TouchRevision(revision, userId);
        try
        {
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw DuplicateBoqCode();
        }
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public async Task<MaterialRateRevisionResponse?> UpdateBoqLineAsync(
        int catalogId,
        int revisionId,
        int lineId,
        UpsertBoqMaterialRateLineRequest request,
        int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await GetEditableBoqRevisionAsync(catalogId, revisionId, ct);
        if (revision is null) return null;
        var line = revision.Lines.FirstOrDefault(item => item.Id == lineId);
        if (line is null) return null;
        var values = ValidateBoqLine(request);
        EnsureUniqueLineCode(revision, values.Code, DuplicateBoqCode, lineId);
        line.MaterialCode = values.Code;
        line.MaterialName = values.Name;
        line.Unit = values.Unit;
        line.Quantity = values.Quantity;
        line.UnitRate = values.UnitPrice;
        line.AmountPerSqm = values.Amount;
        TouchRevision(revision, userId);
        try
        {
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw DuplicateBoqCode();
        }
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public async Task<MaterialRateRevisionResponse?> DeleteBoqLineAsync(
        int catalogId,
        int revisionId,
        int lineId,
        int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await GetEditableBoqRevisionAsync(catalogId, revisionId, ct);
        if (revision is null) return null;
        var line = revision.Lines.FirstOrDefault(item => item.Id == lineId);
        if (line is null) return null;
        db.MaterialRateLines.Remove(line);
        revision.Lines.Remove(line);
        var remainingLines = revision.Lines.OrderBy(item => item.SortOrder).ToList();
        for (var index = 0; index < remainingLines.Count; index++) remainingLines[index].SortOrder = index + 1;
        TouchRevision(revision, userId);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public async Task<MaterialRateImportResponse?> ImportAsync(
        int catalogId,
        int revisionId,
        Stream stream,
        int userId,
        string fileName = "upload.csv",
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await db.MaterialRateRevisions
            .Include(item => item.Catalog)
            .Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == revisionId && item.CatalogId == catalogId, ct);
        if (revision is null) return null;
        if (revision.Status != MaterialRateRevisionStatus.Draft)
        {
            throw new MaterialRateOperationException("Chỉ phiên bản Nháp mới được phép nhập dữ liệu đơn giá.");
        }

        if (revision.Catalog.BoqConfigurationJson != null) throw BoqConfigurationRules.Error("configuredOnly");
        var isExcel = Path.GetExtension(fileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
        var headers = revision.Catalog.CatalogType == MaterialRateCatalogType.Boq ? BoqCsvHeaders : CsvHeaders;
        var parsed = isExcel
            ? spreadsheetService.Parse(stream, revision.Catalog.CatalogType)
            : await csvParser.ParseAsync(stream, headers, maxBytes: 5 * 1024 * 1024, ct: ct);
        if (!parsed.IsValid) return new MaterialRateImportResponse { Errors = parsed.Errors };

        var errors = new List<CsvImportError>();
        var lines = new List<MaterialRateLine>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < parsed.Rows.Count; index++)
        {
            var rowNumber = index < parsed.SourceRowNumbers.Count ? parsed.SourceRowNumbers[index] : index + 2;
            var row = parsed.Rows[index];
            var isBoq = revision.Catalog.CatalogType == MaterialRateCatalogType.Boq;
            var codeField = isBoq ? "ItemCode" : "MaterialCode";
            var nameField = isBoq ? "ItemName" : "MaterialName";
            var code = row[codeField].Trim();
            var name = row[nameField].Trim();
            var unit = row["Unit"].Trim();

            ValidateText(code, isBoq ? 60 : 50, codeField, rowNumber, errors);
            ValidateText(name, isBoq ? 300 : 200, nameField, rowNumber, errors);
            ValidateText(unit, 30, "Unit", rowNumber, errors);
            if (code.Length > 0 && !codes.Add(code))
            {
                errors.Add(Error(rowNumber, 1, $"{codeField} '{code}' bị trùng trong tệp.",
                    "materialRates.csvError.duplicateCode", new() { ["code"] = code }));
            }

            var quantity = isBoq ? ParseDecimal(row["Quantity"], "Quantity", rowNumber, 4, 4, errors) : 0m;
            var norm = isBoq ? 0m : ParseDecimal(row["NormPerSqm"], "NormPerSqm", rowNumber, 4, 6, errors);
            var rateField = isBoq ? "UnitPrice" : "UnitRate";
            var rate = ParseDecimal(row[rateField], rateField, rowNumber, 5, isBoq ? 2 : 4, errors);
            var waste = isBoq ? 0m : ParseDecimal(row["WastePercent"], "WastePercent", rowNumber, 6, 4, errors);
            if (isBoq && quantity is <= 0) errors.Add(Error(rowNumber, 4, "Quantity phải lớn hơn 0.", "materialRates.csvError.quantityPositive", new() { ["field"] = "Quantity" }));
            if (isBoq && quantity is > MaxQuantity) errors.Add(Error(rowNumber, 4, "Quantity vượt quá giới hạn lưu trữ.", "materialRates.csvError.quantityMaximum", new() { ["field"] = "Quantity" }));
            if (!isBoq && norm is <= 0) errors.Add(Error(rowNumber, 4, "NormPerSqm phải lớn hơn 0.", "materialRates.csvError.normPositive", new() { ["field"] = "NormPerSqm" }));
            if (!isBoq && norm is > 999999999999.999999m) errors.Add(Error(rowNumber, 4, "NormPerSqm vượt quá giới hạn lưu trữ.", "materialRates.csvError.normMaximum", new() { ["field"] = "NormPerSqm" }));
            if (rate is < 0) errors.Add(Error(rowNumber, 5, $"{rateField} không được nhỏ hơn 0.", "materialRates.csvError.rateNonNegative", new() { ["field"] = rateField }));
            if (rate is > MaxRate) errors.Add(Error(rowNumber, 5, $"{rateField} vượt quá giới hạn lưu trữ.", "materialRates.csvError.rateMaximum", new() { ["field"] = rateField }));
            if (!isBoq && waste is (< 0 or > 100)) errors.Add(Error(rowNumber, 6, "WastePercent phải nằm trong khoảng từ 0 đến 100.", "materialRates.csvError.wasteRange", new() { ["field"] = "WastePercent" }));

            if (code.Length == 0 || name.Length == 0 || unit.Length == 0 || quantity is null || norm is null || rate is null || waste is null)
            {
                continue;
            }

            try
            {
                var amount = decimal.Round(
                    isBoq ? quantity.Value * rate.Value : norm.Value * rate.Value * (1m + waste.Value / 100m),
                    4,
                    MidpointRounding.AwayFromZero);
                if (amount > MaxAmount)
                {
                    var amountField = isBoq ? "TotalAmount" : "AmountPerSqm";
                    errors.Add(Error(rowNumber, null, $"{amountField} vượt quá giới hạn lưu trữ.", "materialRates.csvError.amountMaximum", new() { ["field"] = amountField }));
                    continue;
                }
                lines.Add(new MaterialRateLine
                {
                    MaterialCode = code,
                    MaterialName = name,
                    Unit = unit,
                    Quantity = quantity.Value,
                    NormPerSqm = norm.Value,
                    UnitRate = rate.Value,
                    WastePercent = waste.Value,
                    AmountPerSqm = amount,
                    SortOrder = index + 1,
                });
            }
            catch (OverflowException)
            {
                errors.Add(Error(rowNumber, null, "Giá trị dòng vượt quá giới hạn tính toán AmountPerSqm.", "materialRates.csvError.calculationOverflow"));
            }
        }

        if (parsed.Rows.Count == 0)
        {
            var firstDataRow = isExcel ? 5 : 2;
            errors.Add(Error(firstDataRow, null, "Tệp phải có ít nhất một dòng dữ liệu.", "materialRates.csvError.dataRequired"));
        }
        if (errors.Count > 0) return new MaterialRateImportResponse { Errors = errors };

        db.MaterialRateLines.RemoveRange(revision.Lines);
        revision.Lines = lines;
        revision.UpdatedAt = DateTime.UtcNow;
        revision.UpdatedByUserId = userId;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new MaterialRateImportResponse { ImportedCount = lines.Count };
    }

    public async Task<MaterialRateRevisionResponse?> ReplaceBoqLinesAsync(
        int catalogId,
        int revisionId,
        IReadOnlyList<UpsertBoqMaterialRateLineRequest> requests,
        string sourceFileName,
        string sourceHash,
        string mappingJson,
        int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await GetEditableBoqRevisionAsync(catalogId, revisionId, ct);
        if (revision is null) return null;
        if (requests.Count == 0)
            throw new MaterialRateOperationException("Workbook không có dòng BOQ hợp lệ để nhập.", "materialRates.boqWorkbook.noRows");

        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = new List<MaterialRateLine>(requests.Count);
        for (var index = 0; index < requests.Count; index++)
        {
            var values = ValidateBoqLine(requests[index]);
            if (!codes.Add(values.Code)) throw DuplicateBoqCode();
            lines.Add(new MaterialRateLine
            {
                MaterialCode = values.Code,
                MaterialName = values.Name,
                Unit = values.Unit,
                Quantity = values.Quantity,
                UnitRate = values.UnitPrice,
                AmountPerSqm = values.Amount,
                SortOrder = index + 1,
            });
        }

        db.MaterialRateLines.RemoveRange(revision.Lines);
        revision.Lines = lines;
        revision.ImportSourceFileName = sourceFileName;
        revision.ImportSourceHash = sourceHash;
        revision.ImportMappingJson = mappingJson;
        revision.ImportedAt = DateTime.UtcNow;
        revision.ImportedByUserId = userId;
        TouchRevision(revision, userId);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public Task<MaterialRateRevisionResponse?> ApproveAsync(
        int catalogId,
        int revisionId,
        string? note,
        int userId,
        CancellationToken ct = default) => DecideAsync(catalogId, revisionId, MaterialRateRevisionStatus.Approved, note, userId, ct);

    public Task<MaterialRateRevisionResponse?> RejectAsync(
        int catalogId,
        int revisionId,
        string? note,
        int userId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            throw new MaterialRateOperationException("Vui lòng nhập lý do từ chối phiên bản đơn giá.");
        }
        return DecideAsync(catalogId, revisionId, MaterialRateRevisionStatus.Rejected, note, userId, ct);
    }

    public async Task<MaterialRateRevisionResponse?> RetireAsync(
        int catalogId,
        int revisionId,
        string? note,
        int userId,
        CancellationToken ct = default)
    {
        var revision = await db.MaterialRateRevisions
            .FirstOrDefaultAsync(item => item.Id == revisionId && item.CatalogId == catalogId, ct);
        if (revision is null) return null;
        if (revision.Status != MaterialRateRevisionStatus.Approved)
        {
            throw new MaterialRateOperationException("Chỉ phiên bản Đã duyệt mới có thể chuyển sang Ngừng áp dụng.");
        }
        ApplyDecision(revision, MaterialRateRevisionStatus.Retired, note, userId);
        await db.SaveChangesAsync(ct);
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    public async Task<MaterialRateRevisionResponse?> GetEffectiveAsync(
        int catalogId,
        DateOnly? onDate,
        CancellationToken ct = default)
    {
        var effectiveDate = onDate ?? await DisplaySettings.TodayAsync(db, ct);
        var revision = await RevisionQuery()
            .Where(item => item.CatalogId == catalogId &&
                item.Catalog.IsActive &&
                item.Status == MaterialRateRevisionStatus.Approved &&
                item.EffectiveFrom <= effectiveDate &&
                (item.EffectiveTo == null || item.EffectiveTo >= effectiveDate))
            .OrderByDescending(item => item.EffectiveFrom)
            .FirstOrDefaultAsync(ct);
        return revision is null ? null : MapRevision(revision);
    }

    private async Task<MaterialRateRevisionResponse?> DecideAsync(
        int catalogId,
        int revisionId,
        MaterialRateRevisionStatus status,
        string? note,
        int userId,
        CancellationToken ct)
    {
        await using var transaction = await BeginRevisionMutationAsync(revisionId, ct);
        var revision = await db.MaterialRateRevisions
            .Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == revisionId && item.CatalogId == catalogId, ct);
        if (revision is null) return null;
        if (revision.Status != MaterialRateRevisionStatus.Draft)
        {
            throw new MaterialRateOperationException("Chỉ phiên bản Nháp mới có thể được phê duyệt hoặc từ chối.");
        }
        if (status == MaterialRateRevisionStatus.Approved)
        {
            if (revision.Lines.Count == 0)
            {
                throw new MaterialRateOperationException("Phiên bản phải có ít nhất một dòng đơn giá trước khi phê duyệt.");
            }
            var overlaps = await db.MaterialRateRevisions.AsNoTracking().AnyAsync(item =>
                item.Id != revisionId &&
                item.CatalogId == catalogId &&
                item.Status == MaterialRateRevisionStatus.Approved &&
                (item.EffectiveTo == null || item.EffectiveTo >= revision.EffectiveFrom) &&
                (revision.EffectiveTo == null || item.EffectiveFrom <= revision.EffectiveTo), ct);
            if (overlaps)
            {
                throw new MaterialRateOperationException("Khoảng thời gian hiệu lực bị trùng với một phiên bản đã duyệt của cùng danh mục.");
            }
        }

        ApplyDecision(revision, status, note, userId);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetRevisionAsync(catalogId, revisionId, ct);
    }

    private static void ApplyDecision(MaterialRateRevision revision, MaterialRateRevisionStatus status, string? note, int userId)
    {
        var now = DateTime.UtcNow;
        revision.Status = status;
        revision.DecisionNote = Clean(note);
        revision.DecidedAt = now;
        revision.DecidedByUserId = userId;
        revision.UpdatedAt = now;
        revision.UpdatedByUserId = userId;
    }

    private IQueryable<MaterialRateRevision> RevisionQuery() => db.MaterialRateRevisions
        .AsNoTracking()
        .Include(item => item.Catalog)
        .Include(item => item.Lines);

    private static void ValidateEffectiveRange(DateOnly from, DateOnly? to)
    {
        if (from == default)
        {
            throw new MaterialRateOperationException("Vui lòng nhập ngày bắt đầu hiệu lực, ví dụ: 2026-09-01.");
        }
        if (to < from)
        {
            throw new MaterialRateOperationException("Ngày kết thúc hiệu lực không được trước ngày bắt đầu.");
        }
    }

    private static void ValidateCatalogName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new MaterialRateOperationException("Vui lòng nhập tên danh mục đơn giá, ví dụ: Đơn giá nội thất 2026.");
        }
    }

    private static decimal? ParseDecimal(
        string value,
        string field,
        int row,
        int column,
        int maxScale,
        List<CsvImportError> errors)
    {
        if (!decimal.TryParse(value.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            errors.Add(Error(row, column, $"{field} phải là số thập phân theo định dạng invariant, ví dụ: 12.5.",
                "materialRates.csvError.decimal", new() { ["field"] = field }));
            return null;
        }
        if (decimal.Round(parsed, maxScale) != parsed)
        {
            errors.Add(Error(row, column,
                $"{field} chỉ được có tối đa {maxScale} chữ số thập phân, ví dụ: 12.5.",
                "materialRates.csvError.scale", new() { ["field"] = field, ["max"] = maxScale }));
            return null;
        }
        return parsed;
    }

    private async Task<MaterialRateRevision?> GetEditableBoqRevisionAsync(
        int catalogId,
        int revisionId,
        CancellationToken ct)
    {
        var revision = await db.MaterialRateRevisions
            .Include(item => item.Catalog)
            .Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == revisionId && item.CatalogId == catalogId, ct);
        if (revision is null) return null;
        if (revision.Catalog.CatalogType != MaterialRateCatalogType.Boq)
        {
            throw new MaterialRateOperationException(
                "Chỉ danh mục BOQ mới cho phép nhập tay các dòng hạng mục.",
                "materialRates.line.boqOnly");
        }
        if (revision.Status != MaterialRateRevisionStatus.Draft)
        {
            throw new MaterialRateOperationException(
                "Chỉ phiên bản Nháp mới cho phép thêm, sửa hoặc xoá dòng BOQ.",
                "materialRates.line.draftOnly");
        }
        if (revision.Catalog.BoqConfigurationJson != null) throw BoqConfigurationRules.Error("configuredOnly");
        return revision;
    }

    private async Task<MaterialRateRevision?> GetEditableInvestmentRevisionAsync(
        int catalogId,
        int revisionId,
        CancellationToken ct)
    {
        var revision = await db.MaterialRateRevisions
            .Include(item => item.Catalog)
            .Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == revisionId && item.CatalogId == catalogId, ct);
        if (revision is null) return null;
        if (revision.Catalog.CatalogType != MaterialRateCatalogType.InvestmentRate)
        {
            throw new MaterialRateOperationException(
                "Chỉ danh mục Suất đầu tư mới cho phép nhập tay các dòng vật liệu.",
                "materialRates.investmentLine.investmentOnly");
        }
        if (revision.Status != MaterialRateRevisionStatus.Draft)
        {
            throw new MaterialRateOperationException(
                "Chỉ phiên bản Nháp mới cho phép thêm, sửa hoặc xoá dòng đơn giá.",
                "materialRates.line.draftOnly");
        }
        return revision;
    }

    private static (string Code, string Name, string Unit, decimal Norm, decimal Rate, decimal Waste, decimal Amount) ValidateInvestmentLine(
        UpsertInvestmentRateLineRequest request)
    {
        var code = request.MaterialCode?.Trim() ?? string.Empty;
        var name = request.MaterialName?.Trim() ?? string.Empty;
        var unit = request.Unit?.Trim() ?? string.Empty;
        if (code.Length is < 1 or > 50)
            throw LineError("Mã vật liệu phải có từ 1 đến 50 ký tự, ví dụ: VL-XM-PC40.", "materialRates.investmentLine.validation.code");
        if (name.Length is < 1 or > 200)
            throw LineError("Tên vật liệu phải có từ 1 đến 200 ký tự, ví dụ: Xi măng Portland PCB40.", "materialRates.investmentLine.validation.name");
        if (unit.Length is < 1 or > 30)
            throw LineError("Đơn vị phải có từ 1 đến 30 ký tự, ví dụ: kg.", "materialRates.line.validation.unit");
        if (request.NormPerSqm is null)
            throw LineError("Vui lòng nhập định mức/m², ví dụ: 2.5.", "materialRates.investmentLine.validation.normRequired");
        if (request.NormPerSqm <= 0)
            throw LineError("Định mức/m² phải lớn hơn 0, ví dụ: 2.5.", "materialRates.investmentLine.validation.normPositive");
        if (decimal.Round(request.NormPerSqm.Value, 6) != request.NormPerSqm.Value)
            throw LineError("Định mức/m² chỉ được có tối đa 6 chữ số thập phân.", "materialRates.investmentLine.validation.normScale");
        if (request.NormPerSqm.Value > MaxQuantity)
            throw LineError("Định mức/m² vượt quá giới hạn lưu trữ.", "materialRates.investmentLine.validation.normMaximum");
        if (request.UnitRate is null)
            throw LineError("Vui lòng nhập đơn giá, ví dụ: 15,000.25.", "materialRates.investmentLine.validation.rateRequired");
        if (request.UnitRate < 0)
            throw LineError("Đơn giá không được nhỏ hơn 0, ví dụ: 15,000.25.", "materialRates.investmentLine.validation.rateNonNegative");
        if (decimal.Round(request.UnitRate.Value, 4) != request.UnitRate.Value)
            throw LineError("Đơn giá chỉ được có tối đa 4 chữ số thập phân.", "materialRates.investmentLine.validation.rateScale");
        if (request.UnitRate.Value > MaxRate)
            throw LineError("Đơn giá vượt quá giới hạn lưu trữ.", "materialRates.investmentLine.validation.rateMaximum");
        if (request.WastePercent is null)
            throw LineError("Vui lòng nhập hao hụt, ví dụ: 5.", "materialRates.investmentLine.validation.wasteRequired");
        if (request.WastePercent is < 0 or > 100)
            throw LineError("Hao hụt phải nằm trong khoảng từ 0 đến 100.", "materialRates.investmentLine.validation.wasteRange");
        if (decimal.Round(request.WastePercent.Value, 4) != request.WastePercent.Value)
            throw LineError("Hao hụt chỉ được có tối đa 4 chữ số thập phân.", "materialRates.investmentLine.validation.wasteScale");
        decimal amount;
        try
        {
            amount = decimal.Round(
                request.NormPerSqm.Value * request.UnitRate.Value * (1m + request.WastePercent.Value / 100m),
                4,
                MidpointRounding.AwayFromZero);
        }
        catch (OverflowException)
        {
            throw LineError("Thành tiền/m² vượt quá giới hạn tính toán.", "materialRates.investmentLine.validation.amountMaximum");
        }
        if (amount > MaxAmount)
            throw LineError("Thành tiền/m² vượt quá giới hạn lưu trữ.", "materialRates.investmentLine.validation.amountMaximum");
        return (code, name, unit, request.NormPerSqm.Value, request.UnitRate.Value, request.WastePercent.Value, amount);
    }

    private static (string Code, string Name, string Unit, decimal Quantity, decimal UnitPrice, decimal Amount) ValidateBoqLine(
        UpsertBoqMaterialRateLineRequest request)
    {
        var code = request.ItemCode?.Trim() ?? string.Empty;
        var name = request.ItemName?.Trim() ?? string.Empty;
        var unit = request.Unit?.Trim() ?? string.Empty;
        if (code.Length is < 1 or > 60)
            throw LineError("Mã hạng mục phải có từ 1 đến 60 ký tự, ví dụ: BT-MONG-M300.", "materialRates.line.validation.code");
        if (name.Length is < 1 or > 300)
            throw LineError("Tên hạng mục phải có từ 1 đến 300 ký tự, ví dụ: Bê tông móng M300.", "materialRates.line.validation.name");
        if (unit.Length is < 1 or > 30)
            throw LineError("Đơn vị phải có từ 1 đến 30 ký tự, ví dụ: m3.", "materialRates.line.validation.unit");
        if (request.Quantity is null or <= 0)
            throw LineError("Khối lượng phải lớn hơn 0, ví dụ: 12.5.", "materialRates.line.validation.quantityPositive");
        if (decimal.Round(request.Quantity.Value, 4) != request.Quantity.Value)
            throw LineError("Khối lượng chỉ được có tối đa 4 chữ số thập phân, ví dụ: 12.5.", "materialRates.line.validation.quantityScale");
        if (request.Quantity.Value > MaxQuantity)
            throw LineError("Khối lượng vượt quá giới hạn lưu trữ.", "materialRates.line.validation.quantityMaximum");
        if (request.UnitPrice is null or < 0)
            throw LineError("Đơn giá không được nhỏ hơn 0, ví dụ: 1,500,000.25.", "materialRates.line.validation.priceNonNegative");
        if (decimal.Round(request.UnitPrice.Value, 2) != request.UnitPrice.Value)
            throw LineError("Đơn giá chỉ được có tối đa 2 chữ số thập phân, ví dụ: 1,500,000.25.", "materialRates.line.validation.priceScale");
        if (request.UnitPrice.Value > MaxRate)
            throw LineError("Đơn giá vượt quá giới hạn lưu trữ.", "materialRates.line.validation.priceMaximum");
        decimal amount;
        try
        {
            amount = decimal.Round(request.Quantity.Value * request.UnitPrice.Value, 4, MidpointRounding.AwayFromZero);
        }
        catch (OverflowException)
        {
            throw LineError("Thành tiền vượt quá giới hạn tính toán.", "materialRates.line.validation.amountMaximum");
        }
        if (amount > MaxAmount)
            throw LineError("Thành tiền vượt quá giới hạn lưu trữ.", "materialRates.line.validation.amountMaximum");
        return (code, name, unit, request.Quantity.Value, request.UnitPrice.Value, amount);
    }

    private static void EnsureUniqueLineCode(
        MaterialRateRevision revision,
        string code,
        Func<MaterialRateOperationException> duplicateError,
        int? excludedLineId = null)
    {
        if (revision.Lines.Any(line => line.Id != excludedLineId &&
            string.Equals(line.MaterialCode, code, StringComparison.OrdinalIgnoreCase)))
        {
            throw duplicateError();
        }
    }

    private async Task<IDbContextTransaction?> BeginRevisionMutationAsync(int revisionId, CancellationToken ct)
    {
        if (!db.Database.IsRelational()) return null;
        var isSqlServer = string.Equals(
            db.Database.ProviderName,
            "Microsoft.EntityFrameworkCore.SqlServer",
            StringComparison.Ordinal);
        var transaction = await db.Database.BeginTransactionAsync(
            isSqlServer ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable,
            ct);
        if (!isSqlServer) return transaction;
        try
        {
            var resource = $"material-rate-revision-{revisionId}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock
                    @Resource = {resource},
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = 15000;
                IF @result < 0
                    THROW 51000, 'Unable to acquire the material rate revision lock.', 1;
                """, ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    private static MaterialRateOperationException DuplicateBoqCode() =>
        LineError("Mã hạng mục đã tồn tại trong phiên bản BOQ này.", "materialRates.line.validation.duplicateCode");

    private static MaterialRateOperationException DuplicateInvestmentCode() =>
        LineError("Mã vật liệu đã tồn tại trong phiên bản Suất đầu tư này.", "materialRates.investmentLine.validation.duplicateCode");

    private static void TouchRevision(MaterialRateRevision revision, int userId)
    {
        revision.UpdatedAt = DateTime.UtcNow;
        revision.UpdatedByUserId = userId;
    }

    private static MaterialRateOperationException LineError(string message, string messageKey) => new(message, messageKey);

    private static void ValidateText(string value, int maxLength, string field, int row, List<CsvImportError> errors)
    {
        if (value.Length == 0)
        {
            errors.Add(Error(row, null, $"{field} không được để trống.",
                "materialRates.csvError.required", new() { ["field"] = field }));
        }
        else if (value.Length > maxLength)
        {
            errors.Add(Error(row, null, $"{field} không được vượt quá {maxLength:#,##0} ký tự.",
                "materialRates.csvError.maxLength", new() { ["field"] = field, ["max"] = maxLength }));
        }
    }

    private static CsvImportError Error(
        int row,
        int? column,
        string message,
        string messageKey,
        Dictionary<string, object>? messageArgs = null) => new()
        {
            Row = row,
            Column = column,
            Message = message,
            MessageKey = messageKey,
            MessageArgs = messageArgs,
        };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static MaterialRateOperationException DeleteBlocked() => new(
        "Không thể xoá danh mục đơn giá đã được sử dụng trong Báo giá hoặc lịch sử phiên bản Báo giá.",
        "materialRates.catalog.deleteBlocked");

    private static MaterialRateCatalogResponse MapCatalog(MaterialRateCatalog catalog) => new()
    {
        Id = catalog.Id,
        BoqConfiguration = BoqConfigurationRules.Read(catalog.BoqConfigurationJson),
        BoqConfigurationHash = BoqConfigurationRules.Hash(catalog.BoqConfigurationJson),
        CatalogType = catalog.CatalogType,
        Code = catalog.Code,
        Name = catalog.Name,
        Description = catalog.Description,
        Currency = catalog.Currency,
        IsActive = catalog.IsActive,
        RevisionCount = catalog.Revisions.Count,
        CreatedAt = catalog.CreatedAt,
        UpdatedAt = catalog.UpdatedAt,
    };

    private static MaterialRateRevisionResponse MapRevision(MaterialRateRevision revision) => new()
    {
        Id = revision.Id,
        BoqRows = BoqConfigurationRules.ReadRows(revision.BoqRowsJson),
        CatalogId = revision.CatalogId,
        CatalogCode = revision.Catalog.Code,
        CatalogName = revision.Catalog.Name,
        CatalogType = revision.Catalog.CatalogType,
        Currency = revision.Catalog.Currency,
        Version = revision.Version,
        Status = revision.Status,
        EffectiveFrom = revision.EffectiveFrom,
        EffectiveTo = revision.EffectiveTo,
        Note = revision.Note,
        DecisionNote = revision.DecisionNote,
        DecidedAt = revision.DecidedAt,
        CreatedAt = revision.CreatedAt,
        UpdatedAt = revision.UpdatedAt,
        ImportSourceFileName = revision.ImportSourceFileName,
        ImportSourceHash = revision.ImportSourceHash,
        ImportedAt = revision.ImportedAt,
        TotalRatePerSqm = revision.TotalRatePerSqm,
        TotalAmount = revision.Lines.Sum(line => line.AmountPerSqm),
        Lines = revision.Lines
            .OrderBy(line => line.SortOrder)
            .Select(line => new MaterialRateLineResponse
            {
                Id = line.Id,
                MaterialCode = line.MaterialCode,
                MaterialName = line.MaterialName,
                Unit = line.Unit,
                Quantity = line.Quantity,
                NormPerSqm = line.NormPerSqm,
                UnitRate = line.UnitRate,
                WastePercent = line.WastePercent,
                AmountPerSqm = line.AmountPerSqm,
                SortOrder = line.SortOrder,
            })
            .ToList(),
    };
}

public class MaterialRateOperationException(string message, string? messageKey = null) : InvalidOperationException(message)
{
    public string? MessageKey { get; } = messageKey;
}
