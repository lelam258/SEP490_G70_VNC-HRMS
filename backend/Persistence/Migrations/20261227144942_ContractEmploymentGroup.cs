using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vnc.HRMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ContractEmploymentGroup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "employment_group",
                schema: "dbo",
                table: "contracts",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            // Keep existing payroll deductions where both flags agree. Don't infer
            // internship vs. part-time work from salary, hours or a missing deduction.
            migrationBuilder.Sql("""
                UPDATE c
                SET employment_group = CASE
                    WHEN contract_type IN (N'intern', N'Hợp đồng thực tập', N'Hợp đồng thực tập sinh') THEN N'intern'
                    WHEN contract_type IN (N'part_time', N'Hợp đồng bán thời gian / CTV', N'Hợp đồng bán thời gian', N'Hợp đồng hợp tác chuyên môn') THEN N'part_time'
                    WHEN contract_type IN (N'probation', N'Hợp đồng thử việc') THEN NULL
                    WHEN c.is_insurance_eligible = 1 AND s.is_union_member = 1 THEN N'official'
                    ELSE NULL
                END
                FROM dbo.contracts c
                JOIN dbo.staff s ON s.staff_id = c.staff_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "employment_group",
                schema: "dbo",
                table: "contracts");
        }
    }
}
