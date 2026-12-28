using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// TranslationSeeder only inserts missing keys. The Vietnamese payment labels called the input
    /// contract an output contract. Each row updates only while it still holds the earlier seed
    /// value, so labels an administrator edited in /admin/translations are left alone.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261228140000_NameInputContractInPayments")]
    public partial class NameInputContractInPayments : Migration
    {
        private static readonly (string Key, string Previous, string Value)[] Renames =
        [
            ("finance.field.contract", "Hợp đồng đầu ra", "Hợp đồng đầu vào"),
            ("finance.lookup.contract", "Chọn hợp đồng đầu ra", "Chọn hợp đồng đầu vào"),
            ("finance.dialog.payment.description",
                "Liên kết hóa đơn với hợp đồng đầu ra, nhà cung cấp và kế toán phụ trách.",
                "Liên kết hóa đơn với hợp đồng đầu vào, nhà cung cấp và kế toán phụ trách."),
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (key, previous, value) in Renames)
                Rename(migrationBuilder, key, previous, value);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (key, previous, value) in Renames)
                Rename(migrationBuilder, key, value, previous);
        }

        private static void Rename(MigrationBuilder migrationBuilder, string key, string from, string to) =>
            migrationBuilder.Sql($"""
                UPDATE translations
                SET Value = N'{to}', UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = N'{key}' AND LanguageCode = N'vi' AND Value = N'{from}';
                """);
    }
}
