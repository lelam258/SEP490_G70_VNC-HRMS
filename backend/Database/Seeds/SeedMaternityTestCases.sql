-- Script seed mẫu dữ liệu bảng dbo.maternity_cases để test Luồng B (Điều 137 BLLĐ 2019)
-- Cách chạy:
--   sqlcmd -S localhost -E -C -d VNC_HRMS_Iteration1 -i "F:\SEP490_G70_VNC-HRMS\backend\Database\Seeds\SeedMaternityTestCases.sql"
-- Lưu ý: Chạy xong test có thể khôi phục DB gốc bằng file Restore_VNC_HRMS_Iteration1_20270102.sql.

USE [VNC_HRMS_Iteration1];
GO

DECLARE @Today DATE = CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'SE Asia Standard Time' AS DATE);

-- 1) Chuẩn hóa mã hazard_level của Phòng Xét nghiệm & Chẩn đoán hình ảnh thành 'hazardous_14'
--    để kích hoạt đúng Điều 137 khoản 2 cho thai phụ tháng 7+ làm công việc nặng nhọc/độc hại.
UPDATE dbo.departments
SET hazard_level = 'hazardous_14'
WHERE hazard_level = 'hazardous';

-- 2) Case B1: NV-09 (Vũ Thị Thủy - vuthithuy@gmail.com, Khoa Khám bệnh) — Nuôi con dưới 12 tháng tuổi
DECLARE @StaffB1 UNIQUEIDENTIFIER = (SELECT TOP 1 staff_id FROM dbo.staff WHERE staff_code = 'NV-09');
IF @StaffB1 IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.maternity_cases WHERE staff_id = @StaffB1 AND notes LIKE N'%TEST_CASE_B1%')
BEGIN
    DECLARE @BirthB1 DATE = DATEADD(MONTH, -6, @Today);
    INSERT INTO dbo.maternity_cases
        (maternity_case_id, staff_id, leave_request_id, expected_due_date, actual_birth_date,
         leave_start_date, leave_end_date, insurance_eligible, contribution_months,
         average_insurance_salary, benefit_amount, additional_benefit_amount, status, notes, created_at)
    VALUES
        (NEWID(), @StaffB1, NULL, @BirthB1, @BirthB1,
         DATEADD(MONTH, -7, @Today), DATEADD(MONTH, -1, @Today), 1, 24,
         7500000, 0, 0, 'approved', N'[TEST_CASE_B1] Nuôi con nhỏ < 12 tháng tuổi (Điều 137)', SYSUTCDATETIME());
END

-- 3) Case B2: NV-15 (Nguyễn Hà Chi - nguyenhachi@gmail.com, Phòng Xét nghiệm - hazardous_14) — Thai phụ tháng 7+
DECLARE @StaffB2 UNIQUEIDENTIFIER = (SELECT TOP 1 staff_id FROM dbo.staff WHERE staff_code = 'NV-15');
IF @StaffB2 IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.maternity_cases WHERE staff_id = @StaffB2 AND notes LIKE N'%TEST_CASE_B2%')
BEGIN
    DECLARE @DueB2 DATE = DATEADD(DAY, 45, @Today); -- Nằm trong khung 90 ngày trước dự sinh (tháng thứ 7+)
    INSERT INTO dbo.maternity_cases
        (maternity_case_id, staff_id, leave_request_id, expected_due_date, actual_birth_date,
         leave_start_date, leave_end_date, insurance_eligible, contribution_months,
         average_insurance_salary, benefit_amount, additional_benefit_amount, status, notes, created_at)
    VALUES
        (NEWID(), @StaffB2, NULL, @DueB2, NULL,
         @DueB2, DATEADD(DAY, 180, @DueB2), 1, 24,
         6000000, 0, 0, 'approved', N'[TEST_CASE_B2] Thai phụ tháng 7+ khoa độc hại (Điều 137)', SYSUTCDATETIME());
END

SELECT s.staff_code, s.full_name, d.name AS dept_name, d.hazard_level,
       m.expected_due_date, m.actual_birth_date, m.status, m.notes
FROM dbo.maternity_cases m
JOIN dbo.staff s ON s.staff_id = m.staff_id
LEFT JOIN dbo.departments d ON d.department_id = s.department_id;
GO
