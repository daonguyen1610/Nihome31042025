using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// The last step of "contracts / sign" (Ban Giám đốc ký) was seeded as "everyone approves", so
    /// every holder of the permission, administrators included, became a step in turn and the
    /// director waited behind them. It now takes one person the sender chooses. The seeder never
    /// overwrites a row, so this moves existing databases, but only a row whose third step is still
    /// the seeded one: the board permission with "everyone approves" on, and no fourth step. A flow
    /// an administrator already edited stays as it is.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261215030000_ContractSignBoardChosenBySender")]
    public partial class ContractSignBoardChosenBySender : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(Update(everyoneApproves: false));

        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(Update(everyoneApproves: true));

        private static string Update(bool everyoneApproves) => $"""
            UPDATE workflow_configs
            SET StepsJson = JSON_MODIFY(StepsJson, '$[2].requireAllApprovers', CAST({(everyoneApproves ? 1 : 0)} AS bit)),
                UpdatedAt = SYSUTCDATETIME()
            WHERE Module = N'contracts' AND Action = N'sign'
              AND JSON_VALUE(StepsJson, '$[2].approverPermission') = N'approval.contracts.board'
              AND JSON_VALUE(StepsJson, '$[2].requireAllApprovers') = '{(everyoneApproves ? "false" : "true")}'
              AND JSON_QUERY(StepsJson, '$[3]') IS NULL;
            """;
    }
}
