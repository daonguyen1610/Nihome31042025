using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddQuoteItemSheet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PriceMissing",
                table: "quote_items",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SheetName",
                table: "quote_items",
                type: "nvarchar(31)",
                maxLength: 31,
                nullable: true);

            // Quotes already made show the sheet tabs too. A line is filled only when its position,
            // code and name still match the BOQ line it was copied from.
            migrationBuilder.Sql("""
                UPDATE item SET item.SheetName = line.SheetName, item.PriceMissing = line.PriceMissing
                FROM quote_items item
                JOIN quotes quote ON quote.Id = item.QuoteId
                JOIN (SELECT ProjectBoqRevisionId, ItemCode, Description, SheetName, PriceMissing,
                             ROW_NUMBER() OVER (PARTITION BY ProjectBoqRevisionId ORDER BY SortOrder, Id) AS Position
                      FROM project_boq_lines) line
                  ON line.ProjectBoqRevisionId = quote.ProjectBoqRevisionId AND line.Position = item.SortOrder
                 AND line.ItemCode = item.ItemCode AND line.Description = item.Name;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PriceMissing",
                table: "quote_items");

            migrationBuilder.DropColumn(
                name: "SheetName",
                table: "quote_items");
        }
    }
}
