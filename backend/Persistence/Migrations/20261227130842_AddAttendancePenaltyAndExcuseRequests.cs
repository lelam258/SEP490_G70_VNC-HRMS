using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vnc.HRMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendancePenaltyAndExcuseRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsTemporaryFromAttendance",
                table: "ScheduleAssignments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "early_minutes",
                schema: "dbo",
                table: "attendance_records",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "late_minutes",
                schema: "dbo",
                table: "attendance_records",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "attendance_excuse_requests",
                schema: "dbo",
                columns: table => new
                {
                    excuse_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    staff_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    department_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    facility_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    excuse_date = table.Column<DateOnly>(type: "date", nullable: false),
                    excuse_type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "late"),
                    shift_session = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "full_day"),
                    reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    proof_image_url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "recorded"),
                    reviewed_by = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    review_note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attendance_excuse_requests", x => x.excuse_id);
                    table.ForeignKey(
                        name: "FK_attendance_excuse_requests_staff_staff_id",
                        column: x => x.staff_id,
                        principalSchema: "dbo",
                        principalTable: "staff",
                        principalColumn: "staff_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_attendance_excuse_requests_date_status",
                schema: "dbo",
                table: "attendance_excuse_requests",
                columns: new[] { "excuse_date", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_attendance_excuse_requests_staff_date",
                schema: "dbo",
                table: "attendance_excuse_requests",
                columns: new[] { "staff_id", "excuse_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attendance_excuse_requests",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "IsTemporaryFromAttendance",
                table: "ScheduleAssignments");

            migrationBuilder.DropColumn(
                name: "early_minutes",
                schema: "dbo",
                table: "attendance_records");

            migrationBuilder.DropColumn(
                name: "late_minutes",
                schema: "dbo",
                table: "attendance_records");
        }
    }
}
