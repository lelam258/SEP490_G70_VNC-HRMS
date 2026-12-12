/*
====================================================================================================
VNC HRMS - RESET & SEED 34 NHÂN VIÊN + TÀI KHOẢN CƠ SỞ 1 (CS1)
- Giữ lại tài khoản admin hiện tại.
- Xóa toàn bộ nhân viên cũ, tài khoản khác, thủ thuật, lịch làm việc, chấm công, bảng lương, nhật ký.
- Tạo mới 34 nhân viên & tài khoản thuộc Cơ sở 1 (CS1).
- Mật khẩu chung cho tất cả 34 tài khoản: Vnc@123456
- Chạy trực tiếp trong SSMS hoặc: sqlcmd -S localhost -d VNC_HRMS_Iteration1 -E -C -f 65001 -i ResetAndSeedStaffCS1.sql
====================================================================================================
*/

USE [VNC_HRMS_Iteration1];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

BEGIN TRANSACTION;

-- 1. Kiểm tra tài khoản admin & Cơ sở 1 (CS1)
DECLARE @AdminId uniqueidentifier = (SELECT TOP 1 user_id FROM dbo.users WHERE role = N'admin' ORDER BY created_at);
IF @AdminId IS NULL
    THROW 50001, N'Không tìm thấy tài khoản admin trong dbo.users.', 1;

DECLARE @Cs1SiteId uniqueidentifier = (SELECT TOP 1 site_id FROM dbo.sites WHERE site_code = N'CS1');
IF @Cs1SiteId IS NULL
BEGIN
    SET @Cs1SiteId = NEWID();
    INSERT INTO dbo.sites (site_id, site_code, name, address, status)
    VALUES (@Cs1SiteId, N'CS1', N'Cơ sở 1 - Phòng khám Đa khoa Việt Nhật', N'58 Phố Mới, Như Quỳnh, Văn Lâm, Hưng Yên', N'active');
END;

-- 2. Xóa toàn bộ dữ liệu nhân viên, tài khoản (trừ admin), thủ thuật, lịch làm việc & dữ liệu liên quan
UPDATE dbo.departments SET manager_id = NULL WHERE manager_id IS NOT NULL;
UPDATE dbo.payroll_rate_configs SET staff_id = NULL WHERE staff_id IS NOT NULL;
UPDATE dbo.system_policies SET updated_by = NULL WHERE updated_by IS NOT NULL;

DELETE FROM dbo.on_call_shifts;
DELETE FROM dbo.ScheduleChanges;
DELETE FROM dbo.ScheduleAssignments;
DELETE FROM dbo.ScheduleWeeks;
DELETE FROM dbo.work_schedule_templates;

DELETE FROM dbo.procedure_execution_sessions;
DELETE FROM dbo.procedure_assignments;
DELETE FROM dbo.procedure_slips;
DELETE FROM dbo.staff_commission_overrides;
DELETE FROM dbo.his_simulated_orders;
DELETE FROM dbo.his_sync_logs;

DELETE FROM dbo.attendance_import_rows;
DELETE FROM dbo.attendance_records;
DELETE FROM dbo.attendance_imports;
DELETE FROM dbo.leave_requests;
DELETE FROM dbo.monthly_timesheets;
DELETE FROM dbo.staff_annual_leave_ledgers;
DELETE FROM dbo.maternity_cases;

DELETE FROM dbo.complaint_attachments;
DELETE FROM dbo.complaints;
DELETE FROM dbo.payslip_allowances;
DELETE FROM dbo.payslip_deductions;
DELETE FROM dbo.payslips;
DELETE FROM dbo.payroll_locks;
DELETE FROM dbo.bank_exports;
DELETE FROM dbo.contract_salary_histories;
DELETE FROM dbo.contracts;
DELETE FROM dbo.staff_allowances;

DELETE FROM dbo.compliance_scans;
DELETE FROM dbo.cme_records;
DELETE FROM dbo.cme_cycles;
DELETE FROM dbo.certificates;
DELETE FROM dbo.dependent_documents;
DELETE FROM dbo.staff_dependents;
DELETE FROM dbo.dependents;
DELETE FROM dbo.degrees;

DELETE FROM dbo.notifications;
DELETE FROM dbo.audit_logs;
DELETE FROM dbo.password_reset_tokens;
DELETE FROM dbo.refresh_tokens;

DELETE FROM dbo.staff;
DELETE FROM dbo.users WHERE role <> N'admin';

-- 3. Danh sách 34 nhân viên Cơ sở 1 (CS1)
-- Password hash ASP.NET Core Identity V3 của mật khẩu: Vnc@123456
DECLARE @DefaultPasswordHash nvarchar(255) = N'AQAAAAIAAzRQAAAAEJNYxm6XWSLjKtAYOGDDDYzGzG+mk9S+ombuNcuUBS8/E6UHjkehghkwlAawIATjng==';

DECLARE @Roster TABLE (
    StaffCode  nvarchar(20)  NOT NULL PRIMARY KEY,
    FullName   nvarchar(100) NOT NULL,
    LoginEmail nvarchar(100) NOT NULL,
    RoleName   nvarchar(30)  NOT NULL,
    PosName    nvarchar(100) NOT NULL,
    DeptName   nvarchar(100) NOT NULL,
    ScopeText  nvarchar(200) NOT NULL,
    DateJoined date          NOT NULL
);

INSERT INTO @Roster (StaffCode, FullName, LoginEmail, RoleName, PosName, DeptName, ScopeText, DateJoined)
VALUES
(N'NV-02', N'Lê Ngọc Mai',          N'lengocmai@gmail.com',         N'employee',   N'Bác sĩ',            N'Khoa Bác sĩ',                      N'BS',          '2021-07-19'),
(N'NV-03', N'BS Khương',            N'bskhuong@gmail.com',          N'employee',   N'Bác sĩ',            N'Khoa Bác sĩ',                      N'BS',          '2023-04-01'),
(N'NV-05', N'Nguyễn Văn Thịnh',     N'nguyenvanthinh@gmail.com',    N'employee',   N'Bác sĩ',            N'Khoa Bác sĩ',                      N'BS',          '2023-11-06'),
(N'NV-06', N'Trương Đình Hoàng',    N'truongdinhhoang@gmail.com',   N'employee',   N'Kỹ thuật viên',     N'Khoa Chẩn đoán hình ảnh',          N'Siêu âm',     '2021-02-23'),
(N'NV-07', N'Vũ Thị Thủy',          N'vuthithuy@gmail.com',         N'employee',   N'Y tá',              N'Khoa Điều Dưỡng',                  N'Y Tá',        '2019-07-19'),
(N'NV-08', N'Nguyễn Thị Mai',       N'nguyenthimai@gmail.com',      N'employee',   N'Kỹ thuật viên',     N'Khoa Xét nghiệm',                  N'Xét nghiệm',  '2019-08-25'),
(N'NV-10', N'Đỗ Liên Hương',        N'dolienhuong@gmail.com',       N'employee',   N'Y tá',              N'Khoa Điều Dưỡng',                  N'Y Tá',        '2019-12-12'),
(N'NV-11', N'Phan Thị Ngát',        N'phanthingat@gmail.com',       N'employee',   N'Điều dưỡng',        N'Khoa Điều Dưỡng',                  N'Điều dưỡng',  '2020-06-12'),
(N'NV-12', N'Đỗ Thị Hương Liên',    N'dothihuonglien@gmail.com',    N'employee',   N'Điều dưỡng',        N'Khoa Điều Dưỡng',                  N'Điều dưỡng',  '2021-03-31'),
(N'NV-13', N'Lý Văn Đoàn',          N'lyvandoan@gmail.com',         N'employee',   N'Y sĩ',              N'Khoa Thăm dò chức năng - Nội soi', N'Nội soi',     '2020-11-05'),
(N'NV-14', N'Trần Thị Hải',         N'tranthihai@gmail.com',        N'employee',   N'Kỹ thuật viên',     N'Khoa Xét nghiệm',                  N'Xét Nghiệm',  '2021-02-23'),
(N'NV-16', N'Lê Thị Thu Trang',     N'lethithutrang@gmail.com',     N'employee',   N'Kỹ thuật viên',     N'Khoa Xét nghiệm',                  N'Xét Nghiệm',  '2023-09-30'),
(N'NV-17', N'Cô Mười',              N'comuoi@gmail.com',            N'employee',   N'Nhân viên vệ sinh', N'Bộ phận Hậu cần',                  N'Vệ sinh',     '2022-06-12'),
(N'NV-18', N'Nguyễn Thị Hằng',      N'nguyenthihang@gmail.com',     N'employee',   N'Điều dưỡng',        N'Khoa Điều Dưỡng',                  N'Điều dưỡng',  '2022-12-12'),
(N'NV-19', N'Vũ Thị Thu',           N'vuthithu@gmail.com',          N'employee',   N'Dược sĩ',           N'Bộ phận Dược',                     N'Dược sĩ',     '2023-09-30'),
(N'NV-20', N'Đỗ Ngọc Mai',          N'dongocmai@gmail.com',         N'accountant', N'Kế toán',           N'Hành chính - Kế toán',             N'Kế toán',     '2023-12-12'),
(N'NV-21', N'Nam',                  N'nam@gmail.com',               N'employee',   N'Kỹ thuật viên',     N'Khoa Chẩn đoán hình ảnh',          N'Xquang',      '2023-12-12'),
(N'NV-22', N'Trần Đức Mạnh',        N'tranducmanh@gmail.com',       N'employee',   N'Hành chính',        N'Hành chính - Kế toán',             N'HC',          '2024-02-23'),
(N'NV-23', N'Nguyễn Văn Bình',      N'nguyenvanbinh@gmail.com',     N'hr_manager', N'Phó Giám đốc',      N'Ban Giám đốc',                     N'P.Giám Đốc',  '2020-11-05'),
(N'NV-24', N'Nguyễn Quỳnh Nga',     N'nguyenquynhnga@gmail.com',    N'employee',   N'Bác sĩ',            N'Khoa Bác sĩ',                      N'BS',          '2022-12-12'),
(N'NV-25', N'Trần Văn Ba',          N'tranvanba@gmail.com',         N'employee',   N'Bác sĩ',            N'Khoa Bác sĩ',                      N'BS',          '2023-04-01'),
(N'NV-26', N'Nguyễn Thị Thu Hiền',  N'nguyenthithuhien@gmail.com',  N'employee',   N'Hành chính',        N'Hành chính - Kế toán',             N'HC',          '2019-05-07'),
(N'NV-27', N'Trần Thành Trung',     N'tranthanhtrung@gmail.com',    N'employee',   N'Kỹ thuật viên',     N'Khoa Chẩn đoán hình ảnh',          N'XQ',          '2020-09-30'),
(N'NV-28', N'Đỗ Thị Hằng',          N'dothihang@gmail.com',         N'employee',   N'Kỹ thuật viên',     N'Khoa Xét nghiệm',                  N'Xét Nghiệm',  '2021-03-31'),
(N'NV-29', N'Nguyễn Thị Hậu',       N'nguyenthihau@gmail.com',      N'employee',   N'Điều dưỡng',        N'Khoa Điều Dưỡng',                  N'Điều dưỡng',  '2021-07-19'),
(N'NV-31', N'Đỗ Thuỳ Chi',          N'dothuychi@gmail.com',         N'employee',   N'Y tá',              N'Khoa Điều Dưỡng',                  N'Y Tá',        '2022-06-12'),
(N'NV-32', N'Dương Thị Hoa',        N'duongthihoa@gmail.com',       N'employee',   N'Y tá',              N'Khoa Điều Dưỡng',                  N'Y Tá',        '2019-05-07'),
(N'NV-33', N'Nguyễn Thị Nga',       N'nguyenthinga@gmail.com',      N'employee',   N'Y tá',              N'Khoa Điều Dưỡng',                  N'Y Tá',        '2021-01-17'),
(N'NV-34', N'Trần Đức Duy',         N'tranducduy@gmail.com',        N'employee',   N'Hành chính',        N'Hành chính - Kế toán',             N'HC',          '2023-09-30'),
(N'NV-36', N'Phùng Thị Tuyến',      N'phungthituyen@gmail.com',     N'employee',   N'Nhân viên vệ sinh', N'Bộ phận Hậu cần',                  N'Vệ sinh',     '2023-09-30'),
(N'NV-37', N'Trịnh Thị Thanh Thảo', N'trinhthithanhthao@gmail.com', N'employee',   N'Kỹ thuật viên',     N'Khoa Chẩn đoán hình ảnh',          N'XQ',          '2020-12-12'),
(N'NV-38', N'Đới Duy Khánh',        N'doiduykhanh@gmail.com',       N'hr_manager', N'Quản lý nhân sự',   N'Hành chính - Kế toán',             N'HR Manager',  '2024-01-01'),
(N'NV-39', N'Lưu Gia Linh',         N'luugialinh@gmail.com',        N'accountant', N'Kế toán',           N'Hành chính - Kế toán',             N'Accountant',  '2024-01-01'),
(N'NV-40', N'Vũ Đình Thọ',          N'vudinhtho@gmail.com',         N'hr_staff',   N'Nhân viên nhân sự', N'Hành chính - Kế toán',             N'HR Staff',    '2024-01-01');

-- 4. Đảm bảo đủ danh mục phòng ban & chức danh
INSERT INTO dbo.departments (department_id, dept_code, name, status)
SELECT NEWID(), N'DEPT_' + RIGHT(N'00' + CAST(ROW_NUMBER() OVER (ORDER BY r.DeptName) AS nvarchar(2)), 2), r.DeptName, N'active'
FROM (SELECT DISTINCT DeptName FROM @Roster) r
WHERE NOT EXISTS (SELECT 1 FROM dbo.departments d WHERE d.name = r.DeptName);

INSERT INTO dbo.positions (position_id, name, status)
SELECT NEWID(), r.PosName, N'active'
FROM (SELECT DISTINCT PosName FROM @Roster) r
WHERE NOT EXISTS (SELECT 1 FROM dbo.positions p WHERE p.name = r.PosName);

-- 5. Tạo tài khoản (dbo.users) và hồ sơ nhân viên (dbo.staff)
DECLARE @StaffCode nvarchar(20), @FullName nvarchar(100), @LoginEmail nvarchar(100),
        @RoleName nvarchar(30), @PosName nvarchar(100), @DeptName nvarchar(100),
        @ScopeText nvarchar(200), @DateJoined date;

DECLARE roster_cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT StaffCode, FullName, LoginEmail, RoleName, PosName, DeptName, ScopeText, DateJoined
    FROM @Roster
    ORDER BY StaffCode;

OPEN roster_cur;
FETCH NEXT FROM roster_cur INTO @StaffCode, @FullName, @LoginEmail, @RoleName, @PosName, @DeptName, @ScopeText, @DateJoined;

WHILE @@FETCH_STATUS = 0
BEGIN
    DECLARE @UserId uniqueidentifier = NEWID();
    DECLARE @StaffId uniqueidentifier = NEWID();

    INSERT INTO dbo.users (
        user_id, username, normalized_username, email, full_name,
        role, account_status, is_provisioned, security_version, password_hash, failed_login_count
    )
    VALUES (
        @UserId, @LoginEmail, UPPER(@LoginEmail), @LoginEmail, @FullName,
        @RoleName, N'active', 1, 1, @DefaultPasswordHash, 0
    );

    INSERT INTO dbo.staff (
        staff_id, user_id, staff_code, full_name, email,
        department_id, position_id, site_id, is_union_member,
        scope_of_practice, date_joined, dependent_count, status, created_by
    )
    VALUES (
        @StaffId, @UserId, @StaffCode, @FullName, @LoginEmail,
        (SELECT TOP 1 department_id FROM dbo.departments WHERE name = @DeptName),
        (SELECT TOP 1 position_id FROM dbo.positions WHERE name = @PosName),
        @Cs1SiteId, 1,
        @ScopeText, @DateJoined, 0, N'active', @AdminId
    );

    FETCH NEXT FROM roster_cur INTO @StaffCode, @FullName, @LoginEmail, @RoleName, @PosName, @DeptName, @ScopeText, @DateJoined;
END;

CLOSE roster_cur;
DEALLOCATE roster_cur;

COMMIT TRANSACTION;
GO

-- 6. Kiểm tra kết quả
SELECT s.staff_code, s.full_name, st.site_code, d.name AS department, p.name AS position, u.role, u.username
FROM dbo.staff s
JOIN dbo.users u ON u.user_id = s.user_id
LEFT JOIN dbo.sites st ON st.site_id = s.site_id
LEFT JOIN dbo.departments d ON d.department_id = s.department_id
LEFT JOIN dbo.positions p ON p.position_id = s.position_id
ORDER BY s.staff_code;
GO
