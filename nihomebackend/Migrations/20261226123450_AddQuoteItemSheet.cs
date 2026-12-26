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

            // Quotes already made show the sheet tabs too. A quote is filled only when the position,
            // code and name of every line still match the BOQ line it was copied from: filling some
            // lines would show the rest under a sheet that does not exist.
            migrationBuilder.Sql("""
                WITH source AS (
                    SELECT ProjectBoqRevisionId, ItemCode, Description, SheetName, PriceMissing,
                           ROW_NUMBER() OVER (PARTITION BY ProjectBoqRevisionId ORDER BY SortOrder, Id) AS Position
                    FROM project_boq_lines),
                matched AS (
                    SELECT item.Id, source.SheetName, source.PriceMissing,
                           COUNT(*) OVER (PARTITION BY item.QuoteId) AS Items,
                           COUNT(source.Position) OVER (PARTITION BY item.QuoteId) AS Matches
                    FROM quote_items item
                    JOIN quotes quote ON quote.Id = item.QuoteId AND quote.ProjectBoqRevisionId IS NOT NULL
                    LEFT JOIN source
                      ON source.ProjectBoqRevisionId = quote.ProjectBoqRevisionId AND source.Position = item.SortOrder
                     AND source.ItemCode = item.ItemCode AND source.Description = item.Name)
                UPDATE item SET item.SheetName = matched.SheetName, item.PriceMissing = matched.PriceMissing
                FROM quote_items item
                JOIN matched ON matched.Id = item.Id AND matched.Items = matched.Matches;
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
