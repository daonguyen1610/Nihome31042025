using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// content.translations now covers interface text only (content has its own permission), so its
/// names in the role matrix change. A row changes only while it still holds the old seed text.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261213090000_RenameInterfaceTextPermission")]
public partial class RenameInterfaceTextPermission : Migration
{
    private static readonly (string Key, string Lang, string Old, string New)[] Changes =
    [
        ("rbac.perm.content.translations.view.label", "vi",
            "Xem bản dịch nội dung",
            "Xem chữ giao diện"),
        ("rbac.perm.content.translations.view.label", "en",
            "View content translations",
            "View interface text"),
        ("rbac.perm.content.translations.view.label", "zh",
            "查看内容翻译",
            "查看界面文字"),
        ("rbac.perm.content.translations.view.label", "ja",
            "コンテンツ翻訳を表示",
            "画面の文言を表示"),
        ("rbac.perm.content.translations.view.description", "vi",
            "Cho phép xem các cặp dịch tĩnh và bản dịch của thực thể.",
            "Cho phép xem chữ giao diện và bản dịch của chúng."),
        ("rbac.perm.content.translations.view.description", "en",
            "Allows viewing static translation pairs and entity translations.",
            "Allows viewing interface text and its translations."),
        ("rbac.perm.content.translations.view.description", "zh",
            "允许查看静态翻译键值对以及实体翻译。",
            "允许查看界面文字及其翻译。"),
        ("rbac.perm.content.translations.view.description", "ja",
            "静的翻訳ペアおよびエンティティ翻訳の閲覧を許可します。",
            "画面の文言とその翻訳の閲覧を許可します。"),
        ("rbac.perm.content.translations.manage.label", "vi",
            "Quản lý bản dịch nội dung",
            "Quản lý chữ giao diện"),
        ("rbac.perm.content.translations.manage.label", "en",
            "Manage content translations",
            "Manage interface text"),
        ("rbac.perm.content.translations.manage.label", "zh",
            "管理内容翻译",
            "管理界面文字"),
        ("rbac.perm.content.translations.manage.label", "ja",
            "コンテンツ翻訳を管理",
            "画面の文言を管理"),
        ("rbac.perm.content.translations.manage.description", "vi",
            "Tạo, sửa và xoá bản dịch tĩnh cũng như bản dịch của thực thể.",
            "Thêm, sửa, xóa chữ giao diện và bản dịch của chúng."),
        ("rbac.perm.content.translations.manage.description", "en",
            "Create, edit and delete static translation pairs and entity translations.",
            "Add, edit and delete interface text and its translations."),
        ("rbac.perm.content.translations.manage.description", "zh",
            "创建、编辑和删除静态翻译键值对及实体翻译。",
            "新增、编辑和删除界面文字及其翻译。"),
        ("rbac.perm.content.translations.manage.description", "ja",
            "静的翻訳ペアおよびエンティティ翻訳の作成・編集・削除を行います。",
            "画面の文言と翻訳の追加、編集、削除を許可します。"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: false);

    private static void Apply(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (key, lang, oldValue, newValue) in Changes)
        {
            var (from, to) = forward ? (oldValue, newValue) : (newValue, oldValue);
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = {Sql(key)} AND LanguageCode = {Sql(lang)} AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                """);
        }
    }

    private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
}
