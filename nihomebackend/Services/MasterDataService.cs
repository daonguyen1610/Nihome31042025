using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Generic master-data catalogue for CRM / Design / Permitting dropdowns.
///
/// Read paths are cached for 5 minutes via <see cref="IMemoryCache"/>.
/// Every write invalidates the affected category and the
/// <c>categories</c> summary entry, so admins see edits immediately.
/// </summary>
public class MasterDataService(
    AppDbContext db,
    IMemoryCache cache,
    EntityTranslationService entityTranslations,
    ILogger<MasterDataService> logger) : IMasterDataService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);
    private const string CategoriesCacheKey = "master-data:categories";

    public async Task<List<MasterDataCategoryResponse>> GetCategoriesAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CategoriesCacheKey, out List<MasterDataCategoryResponse>? cached) && cached != null)
        {
            return cached;
        }

        var rows = await db.MasterDataOptions
            .AsNoTracking()
            .GroupBy(o => o.Category)
            .Select(g => new MasterDataCategoryResponse
            {
                Category = g.Key,
                TotalCount = g.Count(),
                ActiveCount = g.Count(o => o.IsActive),
            })
            .OrderBy(r => r.Category)
            .ToListAsync(ct);

        cache.Set(CategoriesCacheKey, rows, CacheTtl);
        return rows;
    }

    public async Task<List<MasterDataOptionResponse>> GetByCategoryAsync(
        string category,
        bool includeInactive = false,
        string lang = "vi",
        CancellationToken ct = default)
    {
        var normalized = NormalizeCategory(category);
        // Only the source language is cached: entity translations bypass this
        // service's cache, so caching localized names would delay edits.
        var cacheKey = BuildCategoryCacheKey(normalized, includeInactive, lang);
        var useCache = lang == "vi";
        if (useCache && cache.TryGetValue(cacheKey, out List<MasterDataOptionResponse>? cached) && cached != null)
        {
            return cached;
        }

        var query = db.MasterDataOptions
            .AsNoTracking()
            .Where(o => o.Category == normalized);

        if (!includeInactive)
        {
            query = query.Where(o => o.IsActive);
        }

        var entities = await query
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.Name)
            .ToListAsync(ct);

        // The same naming rule every record that shows an option uses.
        var names = await MasterDataNames.LocalizeAsync(db, entities, lang, ct);

        var items = entities
            .Select(o => MapToResponse(o, names[o.Id]))
            .ToList();

        if (useCache)
        {
            cache.Set(cacheKey, items, CacheTtl);
        }

        return items;
    }

    public async Task<MasterDataOptionResponse?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.MasterDataOptions
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        return entity == null ? null : MapToResponse(entity);
    }

    public async Task<MasterDataOptionResponse> CreateAsync(
        string category,
        UpsertMasterDataOptionRequest req,
        CancellationToken ct = default)
    {
        var normalizedCategory = NormalizeCategory(category);
        var normalizedCode = MasterDataOption.NormalizeCode(normalizedCategory, req.Code);
        ValidateHolidayDate(normalizedCategory, normalizedCode);

        if (await CodeExistsAsync(normalizedCategory, normalizedCode, excludeId: null, ct))
        {
            throw new MasterDataDuplicateCodeException(normalizedCategory, normalizedCode);
        }

        var entity = new MasterDataOption
        {
            Category = normalizedCategory,
            Code = normalizedCode,
            Name = req.Name.Trim(),
            LabelKey = normalizedCategory == MasterDataOption.VietnamHolidayCategory || string.IsNullOrWhiteSpace(req.LabelKey)
                ? null : req.LabelKey.Trim(),
            Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim(),
            IsActive = req.IsActive,
            SortOrder = req.SortOrder,
        };

        db.MasterDataOptions.Add(entity);
        await db.SaveChangesAsync(ct);
        InvalidateCache(normalizedCategory);
        logger.LogInformation(
            "Created master-data option {Id} ({Category}/{Code})", entity.Id, entity.Category, entity.Code);
        return MapToResponse(entity);
    }

    public async Task<MasterDataOptionResponse?> UpdateAsync(
        int id,
        UpsertMasterDataOptionRequest req,
        CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;
        var entity = await db.MasterDataOptions.FindAsync(new object?[] { id }, ct);
        if (entity == null)
        {
            return null;
        }

        var normalizedCode = MasterDataOption.NormalizeCode(entity.Category, req.Code);
        ValidateHolidayDate(entity.Category, normalizedCode);

        if (await CodeExistsAsync(entity.Category, normalizedCode, excludeId: id, ct))
        {
            throw new MasterDataDuplicateCodeException(entity.Category, normalizedCode);
        }

        if (entity.Code != normalizedCode)
            await EnsureTenderPlanSectionUnusedAsync(entity, ct);

        entity.Code = normalizedCode;
        entity.Name = req.Name.Trim();
        if (entity.Category != MasterDataOption.VietnamHolidayCategory)
            entity.LabelKey = string.IsNullOrWhiteSpace(req.LabelKey) ? null : req.LabelKey.Trim();
        entity.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        entity.IsActive = req.IsActive;
        entity.SortOrder = req.SortOrder;
        entity.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        InvalidateCache(entity.Category);
        logger.LogInformation(
            "Updated master-data option {Id} ({Category}/{Code})", entity.Id, entity.Category, entity.Code);
        return MapToResponse(entity);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;
        var entity = await db.MasterDataOptions.FindAsync(new object?[] { id }, ct);
        if (entity == null)
        {
            return false;
        }

        await EnsureTenderPlanSectionUnusedAsync(entity, ct);

        if (entity.Category == MasterDataOption.VietnamHolidayCategory)
            throw new MasterDataInUseException(entity.Category, entity.Code);

        if (entity.Category == "capability_document_tag" &&
            await db.CapabilityDocuments.AsNoTracking().AnyAsync(d => d.TagCode == entity.Code, ct))
        {
            throw new MasterDataInUseException(entity.Category, entity.Code);
        }

        // A template keeps matching by these codes, so a used one can only be deactivated.
        if (entity.Category is "legal_project_type" or "legal_scale_band" &&
            await db.LegalChecklistTemplates.AsNoTracking()
                .AnyAsync(t => t.ProjectTypeCode == entity.Code || t.ScaleBandCode == entity.Code, ct))
        {
            throw new MasterDataInUseException(entity.Category, entity.Code);
        }

        if (entity.Category == PermitChecklistService.PermitTypeCategory)
            db.EntityTranslations.RemoveRange(await db.EntityTranslations
                .Where(t => t.EntityType == EntityTypes.PermitType && t.EntityId == entity.Id).ToListAsync(ct));
        db.MasterDataOptions.Remove(entity);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await entityTranslations.DeleteEntityTranslationsAsync(EntityTypes.MasterDataOption, entity.Id);
        InvalidateCache(entity.Category);
        logger.LogInformation(
            "Deleted master-data option {Id} ({Category}/{Code})", entity.Id, entity.Category, entity.Code);
        return true;
    }

    private static void ValidateHolidayDate(string category, string code)
    {
        if (category == MasterDataOption.VietnamHolidayCategory &&
            !DateOnly.TryParseExact(code, MasterDataOption.HolidayDateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _))
            throw new MasterDataHolidayDateException();
    }

    private async Task<bool> CodeExistsAsync(string category, string code, int? excludeId, CancellationToken ct)
    {
        return await db.MasterDataOptions
            .AsNoTracking()
            .AnyAsync(o => o.Category == category && o.Code == code && (excludeId == null || o.Id != excludeId), ct);
    }

    private void InvalidateCache(string category)
    {
        cache.Remove(CategoriesCacheKey);
        foreach (var lang in new[] { "vi", "en", "zh", "ja" })
        {
            cache.Remove(BuildCategoryCacheKey(category, includeInactive: true, lang));
            cache.Remove(BuildCategoryCacheKey(category, includeInactive: false, lang));
        }
    }

    private static string BuildCategoryCacheKey(string category, bool includeInactive, string lang) =>
        $"master-data:category:{category}:{(includeInactive ? "all" : "active")}:{lang}";

    private static string NormalizeCategory(string value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant();

    private async Task EnsureTenderPlanSectionUnusedAsync(MasterDataOption entity, CancellationToken ct)
    {
        if (entity.Category == MasterDataOption.TenderPlanSectionCategory &&
            (await db.TenderChecklistItems.AnyAsync(item => item.SectionCode == entity.Code, ct) ||
             await db.TenderSubmissionItems.AnyAsync(item => item.SectionCode == entity.Code, ct)))
            throw new MasterDataInUseException(entity.Category, entity.Code);
    }

    private static MasterDataOptionResponse MapToResponse(
        MasterDataOption entity, string? name = null) => new()
        {
            Id = entity.Id,
            Category = entity.Category,
            Code = entity.Code,
            Name = name ?? entity.Name,
            LabelKey = entity.LabelKey,
            Description = entity.Description,
            IsActive = entity.IsActive,
            SortOrder = entity.SortOrder,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
        };
}
