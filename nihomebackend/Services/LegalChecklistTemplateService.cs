using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class LegalChecklistTemplateService(AppDbContext db)
{
    private const string ProjectTypeCategory = "legal_project_type";
    private const string ScaleCategory = "legal_scale_band";

    public async Task<LegalChecklistOptionsResponse> OptionsAsync(string lang, CancellationToken ct)
    {
        var options = await db.MasterDataOptions.AsNoTracking()
            .Where(x => x.IsActive && (x.Category == ProjectTypeCategory || x.Category == ScaleCategory ||
                x.Category == PermitChecklistService.PermitTypeCategory))
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Code).ToListAsync(ct);
        var names = await MasterDataNames.LocalizeAsync(db, options, lang, ct);
        List<LegalOptionResponse> Choices(string category) => options.Where(x => x.Category == category)
            .Select(x => new LegalOptionResponse(x.Code, names[x.Id])).ToList();
        var translations = (await db.EntityTranslations.AsNoTracking()
            .Where(t => t.EntityType == EntityTypes.PermitType && t.FieldName == nameof(MasterDataOption.RequiredDocuments))
            .ToListAsync(ct)).ToDictionary(t => (t.EntityId, t.LanguageCode), t => t.Value);
        var permits = options.Where(x => x.Category == PermitChecklistService.PermitTypeCategory)
            .Select(x => new LegalPermitTypeOptionResponse
            {
                Code = x.Code,
                Name = names[x.Id],
                EditVersion = PermitTypeEditVersion(x),
                RequiredDocuments = x.RequiredDocuments,
                RequiredDocumentsEn = x.RequiredDocuments is null ? null : translations.GetValueOrDefault((x.Id, "en")),
                RequiredDocumentsZh = x.RequiredDocuments is null ? null : translations.GetValueOrDefault((x.Id, "zh")),
                RequiredDocumentsJa = x.RequiredDocuments is null ? null : translations.GetValueOrDefault((x.Id, "ja")),
                ProcessingDays = x.ProcessingDays,
            }).ToList();
        return new(Choices(ProjectTypeCategory), Choices(ScaleCategory), permits);
    }

    public async Task<LegalPermitTypeOptionResponse?> UpdatePermitTypeAsync(
        string code, UpdatePermitTypeRequest request, int actor, string lang, CancellationToken ct)
    {
        var documents = string.IsNullOrWhiteSpace(request.RequiredDocuments) ? null : request.RequiredDocuments.Trim();
        if (documents?.Length > MasterDataOption.MaxDocumentsLength)
            throw Error("LEGAL_DOCUMENTS_TOO_LONG", "Hồ sơ cần nộp dài tối đa 2.000 ký tự.");
        if (request.ProcessingDays is < 1 or > 3650)
            throw Error("LEGAL_PROCESSING_DAYS_INVALID", "Nhập số ngày xử lý từ 1 đến 3.650.");
        var option = await db.MasterDataOptions.SingleOrDefaultAsync(x =>
            x.Category == PermitChecklistService.PermitTypeCategory && x.Code == code && x.IsActive, ct);
        if (option is null) return null;
        if (!string.Equals(request.EditVersion, PermitTypeEditVersion(option), StringComparison.Ordinal))
            throw new CrmConcurrencyException("Thông tin giấy phép đã thay đổi. Vui lòng tải lại trước khi sửa.");

        if (option.RequiredDocuments != documents || option.ProcessingDays != request.ProcessingDays)
        {
            var before = JsonSerializer.Serialize(new { option.RequiredDocuments, option.ProcessingDays });
            option.RequiredDocuments = documents;
            option.ProcessingDays = request.ProcessingDays;
            var now = DateTime.UtcNow;
            option.UpdatedAt = option.UpdatedAt is { } previous && previous >= now ? previous.AddTicks(1) : now;
            db.AuditLogs.Add(new AuditLog
            {
                AuditId = Guid.NewGuid().ToString("N"),
                CreatedAt = DateTime.UtcNow,
                ActorUserId = actor,
                Action = "legal.permitType.updated",
                ResourceType = EntityTypes.PermitType,
                ResourceId = option.Id.ToString(),
                Message = option.Code,
                OldValueJson = before,
                NewValueJson = JsonSerializer.Serialize(new { option.RequiredDocuments, option.ProcessingDays }),
            });
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        return (await OptionsAsync(lang, ct)).PermitTypes.SingleOrDefault(x => x.Code == option.Code);
    }

    private static string PermitTypeEditVersion(MasterDataOption option) =>
        FormattableString.Invariant($"{option.Id}:{option.UpdatedAt?.Ticks ?? 0}");

    public async Task<List<LegalChecklistTemplateResponse>> ListAsync(bool publishedOnly, CancellationToken ct)
    {
        var query = publishedOnly ? InForce(db) : db.LegalChecklistTemplates.AsNoTracking();
        var rows = (await query.OrderBy(x => x.Code).ThenByDescending(x => x.Version).ToListAsync(ct))
            .Select(Map).ToList();
        if (publishedOnly)
        {
            var activeCodes = (await db.MasterDataOptions.AsNoTracking()
                .Where(x => x.Category == PermitChecklistService.PermitTypeCategory && x.IsActive)
                .Select(x => x.Code).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            rows.RemoveAll(row => !HasActiveRequiredTypes(row, activeCodes.Contains));
        }
        await FillPeopleAsync(rows, ct);
        return rows;
    }

    internal static bool HasActiveRequiredTypes(LegalChecklistTemplateResponse template, Func<string, bool> isActive) =>
        template.Items.All(item => !item.IsRequired || isActive(item.PermitTypeCode));

    /// <summary>
    /// Versions a new legal package may use: published, with no later published or retired version of the same
    /// code. Retiring the latest version does not bring an older one back (#756).
    /// </summary>
    public static IQueryable<LegalChecklistTemplate> InForce(AppDbContext db) =>
        db.LegalChecklistTemplates.AsNoTracking().Where(x => x.Status == LegalChecklistTemplateStatus.Published &&
            !db.LegalChecklistTemplates.Any(later => later.Code == x.Code && later.Version > x.Version &&
                later.Status != LegalChecklistTemplateStatus.Draft));

    /// <summary>Reviewers decide on people, so the list names them instead of showing user ids.</summary>
    private async Task FillPeopleAsync(List<LegalChecklistTemplateResponse> rows, CancellationToken ct)
    {
        var ids = rows.SelectMany(x => new[] { x.CreatedByUserId, x.UpdatedByUserId, x.PublishedByUserId ?? 0 })
            .Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName, ct);
        foreach (var row in rows)
        {
            row.CreatedByName = names.GetValueOrDefault(row.CreatedByUserId);
            row.UpdatedByName = names.GetValueOrDefault(row.UpdatedByUserId);
            row.PublishedByName = names.GetValueOrDefault(row.PublishedByUserId ?? 0);
        }
    }

    public async Task<LegalChecklistTemplateResponse?> GetAsync(int id, CancellationToken ct)
    {
        var entity = await db.LegalChecklistTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return entity is null ? null : Map(entity);
    }

    public async Task<LegalChecklistTemplateResponse?> SaveAsync(int? id, SaveLegalChecklistTemplateRequest request, int actor, CancellationToken ct)
    {
        await ValidateAsync(request, ct);
        LegalChecklistTemplate entity;
        if (id.HasValue)
        {
            entity = (await db.LegalChecklistTemplates.SingleOrDefaultAsync(x => x.Id == id, ct))!;
            if (entity is null) return null;
            RequireDraft(entity);
            CrmConcurrency.EnsureMatches(entity.RowVersion, request.RowVersion);
            CrmConcurrency.Apply(db, entity, request.RowVersion);
            if (!string.Equals(entity.Code, request.Code.Trim(), StringComparison.OrdinalIgnoreCase))
                throw Error("LEGAL_TEMPLATE_CODE_IMMUTABLE", "Không được đổi mã mẫu. Hãy tạo mẫu mới.");
        }
        else
        {
            if (await db.LegalChecklistTemplates.AnyAsync(x => x.Code == request.Code.Trim().ToUpper(), ct))
                throw Error("LEGAL_TEMPLATE_CODE_EXISTS", "Mã mẫu đã tồn tại. Hãy tạo phiên bản mới.");
            entity = new LegalChecklistTemplate { Code = request.Code.Trim().ToUpperInvariant(), CreatedByUserId = actor };
            db.LegalChecklistTemplates.Add(entity);
        }
        (entity.ProjectTypeCode, entity.ScaleBandCode) = await ValidateMatchingAsync(
            request.ProjectTypeCode, request.ScaleBandCode, request.Priority, ct);
        entity.Priority = request.Priority;
        await SetSourceAsync(entity, request.NameVi.Trim(), request.ScopeVi.Trim(), ct);
        var authors = Definition(entity.ItemsJson).Authors.Append(entity.CreatedByUserId)
            .Append(entity.UpdatedByUserId).Append(actor).Where(id => id > 0).Distinct().ToList();
        // Contributor IDs live with the definition, independently of audit-log retention.
        entity.UpdatedByUserId = actor;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.ItemsJson = JsonSerializer.Serialize(new StoredDefinition(request.Items.Select(x => new LegalChecklistTemplateItem
        {
            PermitTypeCode = x.PermitTypeCode.Trim(),
            IsRequired = x.IsRequired,
        }).ToList(), authors));
        await PersistAsync(entity, actor, id.HasValue ? "DraftUpdated" : "DraftCreated", ct);
        return Map(entity);
    }

    /// <summary>
    /// Saves the Vietnamese text. A language nobody has translated still holds the source and follows
    /// it; a translation saved in Dịch nội dung is left as it is.
    /// </summary>
    private async Task SetSourceAsync(LegalChecklistTemplate entity, string name, string scope, CancellationToken ct)
    {
        var saved = (await db.EntityTranslations.AsNoTracking()
            .Where(x => x.EntityType == EntityTypes.LegalChecklistTemplate && x.EntityId == entity.Id)
            .Select(x => new { x.FieldName, x.LanguageCode }).ToListAsync(ct))
            .Select(x => (x.FieldName, x.LanguageCode)).ToHashSet();
        foreach (var field in LegalChecklistTemplate.TranslatedFields)
            foreach (var language in LegalChecklistTemplate.TranslationLanguages)
                if (!saved.Contains((field, language)) && entity.Translation(field, language) == entity.Source(field))
                    entity.SetTranslation(field, language, field == nameof(entity.Name) ? name : scope);
        entity.NameVi = name;
        entity.ScopeVi = scope;
    }

    public async Task<LegalChecklistTemplateResponse?> NewVersionAsync(int id, string token, int actor, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var source = await db.LegalChecklistTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (source is null) return null;
        CrmConcurrency.EnsureMatches(source.RowVersion, token);
        if (source.Status == LegalChecklistTemplateStatus.Draft)
            throw Error("LEGAL_TEMPLATE_DRAFT_EXISTS", "Hãy chỉnh sửa bản nháp hiện có.");
        if (await db.LegalChecklistTemplates.AnyAsync(x => x.Code == source.Code && x.Status == LegalChecklistTemplateStatus.Draft, ct))
            throw Error("LEGAL_TEMPLATE_DRAFT_EXISTS", "Mã mẫu đã có phiên bản nháp.");
        var entity = new LegalChecklistTemplate
        {
            Code = source.Code,
            Version = await db.LegalChecklistTemplates.Where(x => x.Code == source.Code).MaxAsync(x => x.Version, ct) + 1,
            ProjectTypeCode = source.ProjectTypeCode,
            ScaleBandCode = source.ScaleBandCode,
            Priority = source.Priority,
            NameVi = source.NameVi,
            Name = source.Name,
            NameZh = source.NameZh,
            NameJa = source.NameJa,
            ScopeVi = source.ScopeVi,
            Scope = source.Scope,
            ScopeZh = source.ScopeZh,
            ScopeJa = source.ScopeJa,
            ItemsJson = JsonSerializer.Serialize(new StoredDefinition(Items(source.ItemsJson), [actor])),
            CreatedByUserId = actor,
            UpdatedByUserId = actor,
        };
        db.LegalChecklistTemplates.Add(entity);
        await PersistAsync(entity, actor, "VersionCreated", ct);
        await CopyTranslationMarkersAsync(source.Id, entity.Id, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(entity);
    }

    /// <summary>Without its marker, a translation equal to Vietnamese would follow the next edit.</summary>
    private async Task CopyTranslationMarkersAsync(int fromId, int toId, CancellationToken ct)
    {
        var rows = await db.EntityTranslations.AsNoTracking()
            .Where(x => x.EntityType == EntityTypes.LegalChecklistTemplate && x.EntityId == fromId)
            .ToListAsync(ct);
        foreach (var row in rows)
        {
            row.Id = 0;
            row.EntityId = toId;
        }
        db.EntityTranslations.AddRange(rows);
        await db.SaveChangesAsync(ct);
    }

    public async Task<LegalChecklistTemplateResponse?> DecideAsync(int id, LegalChecklistTemplateDecisionRequest request, int actor, bool retire, CancellationToken ct)
    {
        var entity = await db.LegalChecklistTemplates.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;
        CrmConcurrency.EnsureMatches(entity.RowVersion, request.RowVersion);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        if (retire)
        {
            if (entity.Status != LegalChecklistTemplateStatus.Published)
                throw Error("LEGAL_TEMPLATE_STATE_INVALID", "Chỉ ngừng sử dụng mẫu đã xuất bản.");
            entity.Status = LegalChecklistTemplateStatus.Retired;
        }
        else
        {
            RequireDraft(entity);
            if (actor == entity.CreatedByUserId || actor == entity.UpdatedByUserId || Definition(entity.ItemsJson).Authors.Contains(actor))
                throw Error("LEGAL_TEMPLATE_SELF_APPROVAL", "Người soạn hoặc chỉnh sửa mẫu không được tự xuất bản.");
            if (request.ApprovalReference?.Length > 1000)
                throw Error("LEGAL_TEMPLATE_APPROVAL_REFERENCE_TOO_LONG", "Số tham chiếu dài tối đa 1,000 ký tự.");
            await ValidateMatchingAsync(entity.ProjectTypeCode, entity.ScaleBandCode, entity.Priority, ct);
            await ValidateTypesAsync(Items(entity.ItemsJson), ct);
            entity.Status = LegalChecklistTemplateStatus.Published;
            entity.PublishedByUserId = actor; entity.PublishedAt = DateTime.UtcNow;
            entity.ApprovalReference = string.IsNullOrWhiteSpace(request.ApprovalReference)
                ? null : request.ApprovalReference.Trim();
        }
        entity.UpdatedAt = DateTime.UtcNow;
        await PersistAsync(entity, actor, retire ? "Retired" : "Published", ct);
        return Map(entity);
    }

    private async Task ValidateAsync(SaveLegalChecklistTemplateRequest request, CancellationToken ct)
    {
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), results, true))
            throw Error("LEGAL_TEMPLATE_INVALID", string.Join(" ", results.Select(x => x.ErrorMessage)));
        await ValidateTypesAsync(request.Items, ct);
    }

    private async Task<(string? Type, string? Band)> ValidateMatchingAsync(
        string? type, string? band, int priority, CancellationToken ct)
    {
        if (priority is < 0 or > 999)
            throw Error("LEGAL_TEMPLATE_PRIORITY_INVALID", "Nhập mức ưu tiên từ 0 đến 999.");
        if (band is not null && type is null)
            throw Error("LEGAL_TEMPLATE_TYPE_REQUIRED", "Chọn loại công trình trước khi chọn quy mô.");
        if (type is null) return (null, null);

        var choices = await db.MasterDataOptions.AsNoTracking()
            .Where(x => x.IsActive && (x.Category == ProjectTypeCategory || x.Category == ScaleCategory))
            .Select(x => new { x.Category, x.Code }).ToListAsync(ct);
        string Resolve(string category, string code) => choices.FirstOrDefault(x => x.Category == category &&
            string.Equals(x.Code, code.Trim(), StringComparison.OrdinalIgnoreCase))?.Code
            ?? throw Error("LEGAL_TEMPLATE_MATCH_INVALID", "Chọn loại và quy mô công trình còn hoạt động trong Danh mục.");
        return (Resolve(ProjectTypeCategory, type), band is null ? null : Resolve(ScaleCategory, band));
    }

    private async Task ValidateTypesAsync(List<LegalChecklistTemplateItem> items, CancellationToken ct)
    {
        if (items.Count is < 1 or > 100 || items.Any(x => x is null || string.IsNullOrWhiteSpace(x.PermitTypeCode) || x.PermitTypeCode.Trim().Length > 60))
            throw Error("LEGAL_TEMPLATE_ITEMS_INVALID", "Chọn từ 1 đến 100 loại giấy phép hợp lệ.");
        var codes = items.Select(x => x.PermitTypeCode.Trim()).ToList();
        if (!items.Any(x => x.IsRequired) || codes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != codes.Count)
            throw Error("LEGAL_TEMPLATE_ITEMS_INVALID", "Mẫu cần ít nhất một mục bắt buộc và không được trùng loại giấy phép.");
        var active = await db.MasterDataOptions.AsNoTracking()
            .Where(x => x.Category == "permit_type" && x.IsActive).Select(x => x.Code).ToListAsync(ct);
        if (codes.Any(code => !active.Contains(code, StringComparer.OrdinalIgnoreCase)))
            throw Error("LEGAL_PERMIT_TYPE_INVALID", "Mẫu có loại giấy phép không tồn tại hoặc đã ngừng sử dụng.");
        foreach (var item in items)
            item.PermitTypeCode = active.Single(code => string.Equals(code, item.PermitTypeCode.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private async Task PersistAsync(LegalChecklistTemplate entity, int actor, string action, CancellationToken ct)
    {
        // A single SaveChanges keeps the definition and its audit in the same transaction.
        db.AuditLogs.Add(new AuditLog
        {
            AuditId = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.UtcNow,
            ActorUserId = actor,
            Action = $"legal.template.{action}",
            ResourceType = "LegalChecklistTemplate",
            ResourceId = $"{entity.Code}:{entity.Version}",
            Message = action,
            NewValueJson = JsonSerializer.Serialize(new
            {
                entity.Code,
                entity.Version,
                entity.Status,
                entity.ProjectTypeCode,
                entity.ScaleBandCode,
                entity.Priority,
                entity.ItemsJson,
                entity.NameVi,
                entity.Name,
                entity.NameZh,
                entity.NameJa,
                entity.ScopeVi,
                entity.Scope,
                entity.ScopeZh,
                entity.ScopeJa,
                entity.ApprovalReference
            }),
        });
        await CrmConcurrency.SaveChangesAsync(db, ct);
    }

    private sealed record StoredDefinition(List<LegalChecklistTemplateItem> Items, List<int> Authors);

    private static StoredDefinition Definition(string json)
    {
        using var document = JsonDocument.Parse(json);
        // Array definitions are retained for existing seed/fixture compatibility.
        return document.RootElement.ValueKind == JsonValueKind.Array
            ? new(JsonSerializer.Deserialize<List<LegalChecklistTemplateItem>>(json)!, [])
            : JsonSerializer.Deserialize<StoredDefinition>(json)!;
    }

    public static List<LegalChecklistTemplateItem> Items(string json) => Definition(json).Items;
    public static LegalChecklistTemplateResponse Map(LegalChecklistTemplate x) => new()
    {
        Id = x.Id,
        Code = x.Code,
        Version = x.Version,
        ProjectTypeCode = x.ProjectTypeCode,
        ScaleBandCode = x.ScaleBandCode,
        Priority = x.Priority,
        NameVi = x.NameVi,
        Name = x.Name,
        NameZh = x.NameZh,
        NameJa = x.NameJa,
        ScopeVi = x.ScopeVi,
        Scope = x.Scope,
        ScopeZh = x.ScopeZh,
        ScopeJa = x.ScopeJa,
        Status = x.Status.ToString(),
        Items = Items(x.ItemsJson),
        CreatedByUserId = x.CreatedByUserId,
        UpdatedByUserId = x.UpdatedByUserId,
        PublishedByUserId = x.PublishedByUserId,
        PublishedAt = x.PublishedAt,
        ApprovalReference = x.ApprovalReference,
        RowVersion = CrmConcurrency.Encode(x.RowVersion),
    };

    private static void RequireDraft(LegalChecklistTemplate entity)
    {
        if (entity.Status != LegalChecklistTemplateStatus.Draft)
            throw Error("LEGAL_TEMPLATE_IMMUTABLE", "Mẫu đã xuất bản không được sửa. Hãy tạo phiên bản mới.");
    }
    private static LegalActivationException Error(string code, string message) => new(code, message);
}
