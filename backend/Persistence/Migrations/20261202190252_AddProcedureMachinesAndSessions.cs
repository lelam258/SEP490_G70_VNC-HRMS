using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vnc.HRMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProcedureMachinesAndSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "assigned_machine_id",
                schema: "dbo",
                table: "procedure_slips",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "procedure_machines",
                schema: "dbo",
                columns: table => new
                {
                    machine_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    machine_code = table.Column<string>(type: "nvarchar(30)", nullable: false),
                    machine_name = table.Column<string>(type: "nvarchar(150)", nullable: false),
                    machine_type = table.Column<string>(type: "nvarchar(50)", nullable: false, defaultValueSql: "'other'"),
                    model = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    serial_number = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    facility_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    department_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    room_name = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    telemetry_schema_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    calibration_expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "'active'"),
                    machine_api_key = table.Column<string>(type: "nvarchar(80)", nullable: false),
                    last_heartbeat_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procedure_machines", x => x.machine_id);
                    table.ForeignKey(
                        name: "FK_procedure_machines_ScheduleFacilities_facility_id",
                        column: x => x.facility_id,
                        principalTable: "ScheduleFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procedure_machines_departments_department_id",
                        column: x => x.department_id,
                        principalSchema: "dbo",
                        principalTable: "departments",
                        principalColumn: "department_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "procedure_execution_sessions",
                schema: "dbo",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    slip_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    machine_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    operator_staff_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    status = table.Column<string>(type: "nvarchar(30)", nullable: false, defaultValueSql: "'ready'"),
                    started_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    segment_started_at_utc = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    paused_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    accumulated_simulated_seconds = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    accumulated_paused_seconds = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    ended_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    actual_duration_minutes = table.Column<int>(type: "int", nullable: true),
                    actual_start_time_text = table.Column<string>(type: "nvarchar(10)", nullable: true),
                    actual_end_time_text = table.Column<string>(type: "nvarchar(10)", nullable: true),
                    is_simulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    time_scale = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    telemetry_summary_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    abort_reason = table.Column<string>(type: "nvarchar(500)", nullable: true),
                    last_heartbeat_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procedure_execution_sessions", x => x.session_id);
                    table.ForeignKey(
                        name: "FK_procedure_execution_sessions_procedure_machines_machine_id",
                        column: x => x.machine_id,
                        principalSchema: "dbo",
                        principalTable: "procedure_machines",
                        principalColumn: "machine_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procedure_execution_sessions_procedure_slips_slip_id",
                        column: x => x.slip_id,
                        principalSchema: "dbo",
                        principalTable: "procedure_slips",
                        principalColumn: "slip_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procedure_execution_sessions_staff_operator_staff_id",
                        column: x => x.operator_staff_id,
                        principalSchema: "dbo",
                        principalTable: "staff",
                        principalColumn: "staff_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "procedure_machine_services",
                schema: "dbo",
                columns: table => new
                {
                    machine_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    service_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procedure_machine_services", x => new { x.machine_id, x.service_id });
                    table.ForeignKey(
                        name: "FK_procedure_machine_services_procedure_machines_machine_id",
                        column: x => x.machine_id,
                        principalSchema: "dbo",
                        principalTable: "procedure_machines",
                        principalColumn: "machine_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_procedure_machine_services_procedure_services_service_id",
                        column: x => x.service_id,
                        principalSchema: "dbo",
                        principalTable: "procedure_services",
                        principalColumn: "service_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_procedure_slips_assigned_machine_id",
                schema: "dbo",
                table: "procedure_slips",
                column: "assigned_machine_id");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_execution_sessions_active_machine",
                schema: "dbo",
                table: "procedure_execution_sessions",
                column: "machine_id",
                unique: true,
                filter: "[status] IN ('ready', 'running', 'paused')");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_execution_sessions_active_slip",
                schema: "dbo",
                table: "procedure_execution_sessions",
                column: "slip_id",
                unique: true,
                filter: "[status] IN ('ready', 'running', 'paused')");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_execution_sessions_operator_staff_id",
                schema: "dbo",
                table: "procedure_execution_sessions",
                column: "operator_staff_id");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_machine_services_service_id",
                schema: "dbo",
                table: "procedure_machine_services",
                column: "service_id");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_machines_api_key",
                schema: "dbo",
                table: "procedure_machines",
                column: "machine_api_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_procedure_machines_department_id",
                schema: "dbo",
                table: "procedure_machines",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_machines_facility_id",
                schema: "dbo",
                table: "procedure_machines",
                column: "facility_id");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_machines_machine_code",
                schema: "dbo",
                table: "procedure_machines",
                column: "machine_code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_procedure_slips_procedure_machines_assigned_machine_id",
                schema: "dbo",
                table: "procedure_slips",
                column: "assigned_machine_id",
                principalSchema: "dbo",
                principalTable: "procedure_machines",
                principalColumn: "machine_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_procedure_slips_procedure_machines_assigned_machine_id",
                schema: "dbo",
                table: "procedure_slips");

            migrationBuilder.DropTable(
                name: "procedure_execution_sessions",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "procedure_machine_services",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "procedure_machines",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_procedure_slips_assigned_machine_id",
                schema: "dbo",
                table: "procedure_slips");

            migrationBuilder.DropColumn(
                name: "assigned_machine_id",
                schema: "dbo",
                table: "procedure_slips");
        }
    }
}
