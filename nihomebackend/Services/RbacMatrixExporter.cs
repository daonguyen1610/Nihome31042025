using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public interface IRbacMatrixExporter
{
    Task<(byte[] Content, string FileName)> ExportAsync(CancellationToken ct);
}

/// <summary>
/// Exports the role × permission matrix to Excel (NICON N-05: "ma trận quyền xuất ra khớp PRD v2").
/// Permissions are grouped and numbered as on the roles page. A role with GrantsByDepartment (DEPT_HEAD)
/// gets one column per department. A second sheet lists each role, its department and its user count.
/// </summary>
public sealed class RbacMatrixExporter(AppDbContext db, IRequestLanguage language) : IRbacMatrixExporter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Granted = "✓";

    private sealed record Column(int RoleId, int? RoleGroupId, string Header);

    public async Task<(byte[] Content, string FileName)> ExportAsync(CancellationToken ct)
    {
        var permissions = await db.Permissions.AsNoTracking().Where(p => p.IsActive)
            .OrderBy(p => p.Module).ThenBy(p => p.Action)
            .Select(p => new { p.Id, p.Module, p.Action }).ToListAsync(ct);
        var roles = await db.Roles.AsNoTracking().Where(r => r.IsActive)
            .OrderBy(r => r.RoleGroup == null ? 0 : r.RoleGroup.SortOrder).ThenBy(r => r.Code)
            .Select(r => new
            {
                r.Id,
                r.Code,
                r.Name,
                r.LabelKey,
                r.GrantsByDepartment,
                GroupLabelKey = r.RoleGroup != null ? r.RoleGroup.LabelKey : null,
                Users = db.Users.Count(u => u.RoleEntityId == r.Id && u.IsActive),
            }).ToListAsync(ct);
        var groups = await db.RoleGroups.AsNoTracking().Where(g => g.IsActive)
            .OrderBy(g => g.SortOrder).Select(g => new { g.Id, g.LabelKey }).ToListAsync(ct);
        var grants = (await db.RolePermissions.AsNoTracking()
                .Select(rp => new { rp.RoleId, rp.RoleGroupId, rp.PermissionId }).ToListAsync(ct))
            .Select(rp => (rp.RoleId, rp.RoleGroupId, rp.PermissionId)).ToHashSet();

        var modules = permissions.Select(p => FirstSegment(p.Module)).Distinct().ToList();
        var keys = new HashSet<string>(StringComparer.Ordinal)
        {
            "adminRbac.export.number", "adminRbac.export.module", "adminRbac.export.permission",
            "adminRbac.export.code", "adminRbac.export.matrixSheet", "adminRbac.export.rolesSheet",
            "adminRbac.export.role", "adminRbac.export.department", "adminRbac.export.users",
        };
        keys.UnionWith(modules.Select(m => $"adminRbac.module.{m}"));
        keys.UnionWith(permissions.Select(p => $"rbac.perm.{p.Module}.{p.Action}.label"));
        keys.UnionWith(roles.Select(r => r.LabelKey).OfType<string>());
        keys.UnionWith(groups.Select(g => g.LabelKey));
        var text = await TranslateAsync(keys, ct);
        string T(string key, string fallback) => text.GetValueOrDefault(key) ?? fallback;
        string RoleName(string? labelKey, string name) => labelKey is null ? name : T(labelKey, name);

        var columns = new List<Column>();
        foreach (var role in roles)
        {
            if (role.GrantsByDepartment)
                columns.AddRange(groups.Select(g =>
                    new Column(role.Id, g.Id, $"{RoleName(role.LabelKey, role.Name)} · {T(g.LabelKey, g.LabelKey)}")));
            else
                columns.Add(new Column(role.Id, null, RoleName(role.LabelKey, role.Name)));
        }

        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(SheetName(T("adminRbac.export.matrixSheet", "Ma trận quyền")));
        string[] fixedHeaders =
        [
            T("adminRbac.export.number", "STT"), T("adminRbac.export.module", "Phân hệ"),
            T("adminRbac.export.permission", "Quyền"), T("adminRbac.export.code", "Mã quyền"),
        ];
        for (var i = 0; i < fixedHeaders.Length; i++) sheet.Cell(1, i + 1).Value = fixedHeaders[i];
        for (var c = 0; c < columns.Count; c++) sheet.Cell(1, fixedHeaders.Length + c + 1).Value = columns[c].Header;

        var row = 1;
        var number = 0;
        string? currentModule = null;
        foreach (var permission in permissions)
        {
            var module = FirstSegment(permission.Module);
            number = module == currentModule ? number + 1 : 1;
            currentModule = module;
            row++;
            var code = $"{permission.Module}.{permission.Action}";
            sheet.Cell(row, 1).Value = number;
            sheet.Cell(row, 2).Value = T($"adminRbac.module.{module}", module);
            sheet.Cell(row, 3).Value = T($"rbac.perm.{code}.label", code);
            sheet.Cell(row, 4).Value = code;
            for (var c = 0; c < columns.Count; c++)
                if (grants.Contains((columns[c].RoleId, columns[c].RoleGroupId, permission.Id)))
                    sheet.Cell(row, fixedHeaders.Length + c + 1).Value = Granted;
        }
        var header = sheet.Range(1, 1, 1, fixedHeaders.Length + columns.Count);
        header.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray).Alignment.SetWrapText();
        sheet.SheetView.FreezeRows(1);
        sheet.SheetView.FreezeColumns(fixedHeaders.Length);
        sheet.Columns(1, fixedHeaders.Length).AdjustToContents();
        sheet.Columns(fixedHeaders.Length + 1, fixedHeaders.Length + columns.Count).Width = 14;
        sheet.Range(2, fixedHeaders.Length + 1, Math.Max(row, 2), fixedHeaders.Length + columns.Count)
            .Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

        var roleSheet = workbook.AddWorksheet(SheetName(T("adminRbac.export.rolesSheet", "Vai trò")));
        roleSheet.Cell(1, 1).Value = T("adminRbac.export.code", "Mã");
        roleSheet.Cell(1, 2).Value = T("adminRbac.export.role", "Vai trò");
        roleSheet.Cell(1, 3).Value = T("adminRbac.export.department", "Phòng ban");
        roleSheet.Cell(1, 4).Value = T("adminRbac.export.users", "Số người dùng");
        var r = 1;
        foreach (var role in roles)
        {
            r++;
            roleSheet.Cell(r, 1).Value = role.Code;
            roleSheet.Cell(r, 2).Value = RoleName(role.LabelKey, role.Name);
            roleSheet.Cell(r, 3).Value = role.GroupLabelKey is null ? "" : T(role.GroupLabelKey, role.GroupLabelKey);
            roleSheet.Cell(r, 4).SetValue(role.Users).Style.NumberFormat.Format = "#,##0";
        }
        roleSheet.Range(1, 1, 1, 4).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray);
        roleSheet.Columns(1, 4).AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return (stream.ToArray(), $"Ma-tran-quyen-{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    private static string FirstSegment(string module)
    {
        var dot = module.IndexOf(RbacConventions.CodeSeparator, StringComparison.Ordinal);
        return dot < 0 ? module : module[..dot];
    }

    /// <summary>Excel sheet names are at most 31 characters and cannot hold : \ / ? * [ ].</summary>
    private static string SheetName(string name)
    {
        var clean = new string(name.Where(ch => !":\\/?*[]".Contains(ch)).ToArray()).Trim();
        return clean.Length == 0 ? "Sheet" : clean[..Math.Min(clean.Length, 31)];
    }

    private async Task<Dictionary<string, string>> TranslateAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var lang = language.Lang;
        var rows = await db.Translations.AsNoTracking()
            .Where(t => keys.Contains(t.Key) && (t.LanguageCode == lang || t.LanguageCode == "vi"))
            .Select(t => new { t.Key, t.LanguageCode, t.Value }).ToListAsync(ct);
        return rows.GroupBy(t => t.Key).ToDictionary(
            g => g.Key,
            g => (g.FirstOrDefault(t => t.LanguageCode == lang) ?? g.First()).Value,
            StringComparer.Ordinal);
    }
}
