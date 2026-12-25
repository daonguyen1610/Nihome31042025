using System.Text.Json;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Data;

public static class LegalChecklistTemplateSeeder
{
    public static void Seed(AppDbContext db)
    {
        var existing = db.LegalChecklistTemplates.Select(x => x.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = db.MasterDataOptions.Where(x => x.Category == "permit_type" && x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Code)
            .Select(x => new LegalChecklistTemplateItem { PermitTypeCode = x.Code }).ToList();
        var itemsJson = JsonSerializer.Serialize(items);

        Draft("industrial-park-factory", "Nhà xưởng trong khu công nghiệp",
            "Factory in an industrial park", "工业园区内厂房", "工業団地内の工場");
        Draft("standalone-factory", "Nhà xưởng ngoài khu công nghiệp",
            "Factory outside an industrial park", "工业园区外厂房", "工業団地外の工場");
        Draft("housing", "Nhà ở",
            "Housing", "住宅", "住宅");
        Draft("public-building", "Công trình công cộng",
            "Public building", "公共建筑", "公共施設");
        db.SaveChanges();

        void Draft(string type, string vi, string en, string zh, string ja)
        {
            var code = $"LEGAL-{type.ToUpperInvariant()}";
            if (existing.Contains(code)) return;
            db.LegalChecklistTemplates.Add(new LegalChecklistTemplate
            {
                Code = code,
                ProjectTypeCode = type,
                Status = LegalChecklistTemplateStatus.Draft,
                NameVi = $"Hồ sơ pháp lý: {vi}",
                Name = $"Legal dossier: {en}",
                NameZh = $"{zh}法律文件",
                NameJa = $"{ja}の法務書類",
                ScopeVi = $"Danh mục giấy phép cho {vi.ToLowerInvariant()}.",
                Scope = $"Permit checklist for {en.ToLowerInvariant()}.",
                ScopeZh = $"{zh}许可清单。",
                ScopeJa = $"{ja}の許可一覧。",
                ItemsJson = itemsJson,
            });
        }
    }
}
