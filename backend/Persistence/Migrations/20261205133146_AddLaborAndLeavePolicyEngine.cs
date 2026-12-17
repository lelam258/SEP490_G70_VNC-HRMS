using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vnc.HRMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLaborAndLeavePolicyEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "event_date",
                schema: "dbo",
                table: "leave_requests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "half_day_session",
                schema: "dbo",
                table: "leave_requests",
                type: "nvarchar(20)",
                nullable: false,
                defaultValue: "full");

            migrationBuilder.AddColumn<string>(
                name: "payer_type_snapshot",
                schema: "dbo",
                table: "leave_requests",
                type: "nvarchar(30)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "policy_rule_id",
                schema: "dbo",
                table: "leave_requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "policy_sub_code",
                schema: "dbo",
                table: "leave_requests",
                type: "nvarchar(80)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "hazard_level",
                schema: "dbo",
                table: "departments",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "normal_12");

            migrationBuilder.CreateTable(
                name: "labor_policy_configs",
                schema: "dbo",
                columns: table => new
                {
                    config_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    category = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    policy_key = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    display_name = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    description = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    numeric_value = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    unit = table.Column<string>(type: "nvarchar(25)", maxLength: 25, nullable: false, defaultValue: "days"),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    legal_reference = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    is_active = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    updated_by = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_labor_policy_configs", x => x.config_id);
                });

            migrationBuilder.CreateTable(
                name: "leave_policy_rules",
                schema: "dbo",
                columns: table => new
                {
                    rule_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    leave_type_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    sub_code = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    name = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    description = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    payer_type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, defaultValue: "employer"),
                    benefit_rate_percent = table.Column<decimal>(type: "decimal(5,2)", nullable: false, defaultValue: 100m),
                    max_days_per_request = table.Column<decimal>(type: "decimal(5,1)", nullable: true),
                    max_days_per_year = table.Column<decimal>(type: "decimal(5,1)", nullable: true),
                    counting_mode = table.Column<string>(type: "nvarchar(25)", maxLength: 25, nullable: false, defaultValue: "working_days"),
                    allow_half_day = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    require_attachment = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    claim_window_days = table.Column<int>(type: "int", nullable: true),
                    allow_retroactive_days = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    event_date_label = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    legal_reference = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    display_order = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    is_active = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    updated_by = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leave_policy_rules", x => x.rule_id);
                });

            migrationBuilder.CreateTable(
                name: "public_holidays",
                schema: "dbo",
                columns: table => new
                {
                    holiday_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    holiday_date = table.Column<DateOnly>(type: "date", nullable: false),
                    year = table.Column<int>(type: "int", nullable: false),
                    name = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    is_compensatory_day = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    is_active = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_public_holidays", x => x.holiday_id);
                });

            migrationBuilder.CreateTable(
                name: "staff_annual_leave_ledgers",
                schema: "dbo",
                columns: table => new
                {
                    ledger_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    staff_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    year = table.Column<int>(type: "int", nullable: false),
                    hazard_level_override = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    carry_over_days = table.Column<decimal>(type: "decimal(5,1)", nullable: false, defaultValue: 0m),
                    manual_adjustment_days = table.Column<decimal>(type: "decimal(5,1)", nullable: false, defaultValue: 0m),
                    note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    updated_by = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff_annual_leave_ledgers", x => x.ledger_id);
                    table.ForeignKey(
                        name: "FK_staff_annual_leave_ledgers_staff_staff_id",
                        column: x => x.staff_id,
                        principalSchema: "dbo",
                        principalTable: "staff",
                        principalColumn: "staff_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_policy_rule_id",
                schema: "dbo",
                table: "leave_requests",
                column: "policy_rule_id");

            migrationBuilder.CreateIndex(
                name: "IX_labor_policy_configs_key_effective",
                schema: "dbo",
                table: "labor_policy_configs",
                columns: new[] { "policy_key", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "IX_leave_policy_rules_sub_code_effective",
                schema: "dbo",
                table: "leave_policy_rules",
                columns: new[] { "sub_code", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "IX_public_holidays_date",
                schema: "dbo",
                table: "public_holidays",
                column: "holiday_date",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_staff_annual_leave_ledgers_staff_year",
                schema: "dbo",
                table: "staff_annual_leave_ledgers",
                columns: new[] { "staff_id", "year" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_leave_requests_leave_policy_rules_policy_rule_id",
                schema: "dbo",
                table: "leave_requests",
                column: "policy_rule_id",
                principalSchema: "dbo",
                principalTable: "leave_policy_rules",
                principalColumn: "rule_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_leave_requests_leave_policy_rules_policy_rule_id",
                schema: "dbo",
                table: "leave_requests");

            migrationBuilder.DropTable(
                name: "labor_policy_configs",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "leave_policy_rules",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "public_holidays",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "staff_annual_leave_ledgers",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_leave_requests_policy_rule_id",
                schema: "dbo",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "event_date",
                schema: "dbo",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "half_day_session",
                schema: "dbo",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "payer_type_snapshot",
                schema: "dbo",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "policy_rule_id",
                schema: "dbo",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "policy_sub_code",
                schema: "dbo",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "hazard_level",
                schema: "dbo",
                table: "departments");
        }
    }
}
