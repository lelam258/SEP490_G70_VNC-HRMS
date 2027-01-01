using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vnc.HRMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveRuleContractScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "applicable_contract_scopes",
                schema: "dbo",
                table: "leave_policy_rules",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "all");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "applicable_contract_scopes",
                schema: "dbo",
                table: "leave_policy_rules");
        }
    }
}
