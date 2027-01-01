/*
====================================================================================================
VNC HRMS - RESET DỮ LIỆU (GIỮ ADMIN) & SEED CƠ SỞ 1 THEO DANH SÁCH + DỮ LIỆU THÁNG 10/2026
- Giữ nguyên tài khoản admin và các danh mục chính sách/thuế/BHXH/ngày lễ/dịch vụ thủ thuật.
- Xóa toàn bộ dữ liệu nhân sự, phòng khoa, tài khoản (trừ admin), hợp đồng, lịch, chấm công,
  đơn nghỉ, đơn đi muộn/về sớm, bảng lương, thủ thuật, chứng chỉ, nhật ký cũ.
- Lập 7 phòng khoa tập trung Cơ sở 1 (CS1):
    1. Ban Giám đốc
    2. Phòng Hành chính - Kế toán
    3. Phòng Dược
    4. Phòng Xét nghiệm
    5. Phòng Chẩn đoán hình ảnh (Siêu âm, XQ)
    6. Khoa Khám bệnh (Phòng Cấp cứu, Khám Nội, Ngoại, Nhi)
    7. Khoa Y học cổ truyền
- Lập 29 nhân sự CS1 (23 theo danh sách ảnh + 2 HR Phòng HC-KT + 4 BS Khoa Khám bệnh 4 loại HĐ).
- Mật khẩu chung toàn bộ 29 tài khoản: Vnc@123456
- Dữ liệu chi tiết Tháng 10/2026 cho 4 Bác sĩ Khoa Khám bệnh (BS-01..BS-04):
  Lịch làm việc, Chấm công (đúng giờ, đi muộn, về sớm, OT, trực trưa/tối), Đơn nghỉ phép,
  Đơn xin đi muộn/về sớm.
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

-- ================================================================================================
-- 0. KIỂM TRA ADMIN & CƠ SỞ 1 (CS1)
-- ================================================================================================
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

DECLARE @Cs1FacId uniqueidentifier = (SELECT TOP 1 Id FROM dbo.ScheduleFacilities WHERE Name = N'Cơ sở 1' AND Status = N'active');
IF @Cs1FacId IS NULL
BEGIN
    SET @Cs1FacId = '11111111-1111-4111-8111-111111111111';
    INSERT INTO dbo.ScheduleFacilities (Id, Name, Status) VALUES (@Cs1FacId, N'Cơ sở 1', N'active');
END;

-- ================================================================================================
-- 1. XÓA TOÀN BỘ DỮ LIỆU HIỆN TẠI (TRỪ ADMIN & DANH MỤC HỆ THỐNG)
-- ================================================================================================
UPDATE dbo.departments SET manager_id = NULL WHERE manager_id IS NOT NULL;
UPDATE dbo.payroll_rate_configs SET staff_id = NULL WHERE staff_id IS NOT NULL;
UPDATE dbo.payroll_rate_configs SET created_by = @AdminId WHERE created_by IS NOT NULL AND created_by <> @AdminId;
UPDATE dbo.system_policies SET updated_by = NULL WHERE updated_by IS NOT NULL;
UPDATE dbo.procedure_machines SET department_id = NULL WHERE department_id IS NOT NULL;

DELETE FROM dbo.attendance_excuse_requests;
DELETE FROM dbo.on_call_shifts;
DELETE FROM dbo.ScheduleChanges;
DELETE FROM dbo.ScheduleAssignments;
DELETE FROM dbo.ScheduleWeeks;
DELETE FROM dbo.ScheduleCoverage;
DELETE FROM dbo.work_schedule_templates;

DELETE FROM dbo.procedure_execution_sessions;
DELETE FROM dbo.procedure_assignments;
DELETE FROM dbo.procedure_slips;
DELETE FROM dbo.staff_commission_overrides;
IF OBJECT_ID(N'dbo.his_simulated_orders', N'U') IS NOT NULL DELETE FROM dbo.his_simulated_orders;
IF OBJECT_ID(N'dbo.his_sync_logs', N'U') IS NOT NULL DELETE FROM dbo.his_sync_logs;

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
DELETE FROM dbo.system_policies WHERE policy_key LIKE N'DEPT_FACILITIES:%';
DELETE FROM dbo.departments;
DELETE FROM dbo.users WHERE role <> N'admin';

-- Dọn trùng bản ghi sick_unpaid trong leave_policy_rules (nếu có) để hiển thị sạch sẽ
;WITH DupSickUnpaid AS (
    SELECT rule_id,
           ROW_NUMBER() OVER (PARTITION BY leave_type_code, sub_code ORDER BY created_at ASC, rule_id ASC) AS rn
    FROM dbo.leave_policy_rules
    WHERE sub_code = N'sick_unpaid' AND is_active = 1
)
DELETE FROM dbo.leave_policy_rules
WHERE rule_id IN (SELECT rule_id FROM DupSickUnpaid WHERE rn > 1);

-- ================================================================================================
-- 2. TẠO 7 PHÒNG / KHOA TẬP TRUNG CƠ SỞ 1 (CS1) + SCHEDULE COVERAGE + DEPT_FACILITIES
-- ================================================================================================
DECLARE @Now datetime2 = SYSUTCDATETIME();

DECLARE @DeptBgd  uniqueidentifier = NEWID();
DECLARE @DeptHckt uniqueidentifier = NEWID();
DECLARE @DeptDuoc uniqueidentifier = NEWID();
DECLARE @DeptXn   uniqueidentifier = NEWID();
DECLARE @DeptCdha uniqueidentifier = NEWID();
DECLARE @DeptKkb  uniqueidentifier = NEWID();
DECLARE @DeptYhct uniqueidentifier = NEWID();

INSERT INTO dbo.departments (department_id, dept_code, name, manager_id, status, hazard_level, created_at, updated_at)
VALUES
(@DeptBgd,  N'BGD',   N'Ban Giám đốc',                                           NULL, N'active', N'normal',    @Now, @Now),
(@DeptHckt, N'HC_KT', N'Phòng Hành chính - Kế toán',                             NULL, N'active', N'normal',    @Now, @Now),
(@DeptDuoc, N'DUOC',  N'Phòng Dược',                                             NULL, N'active', N'normal',    @Now, @Now),
(@DeptXn,   N'XN',    N'Phòng Xét nghiệm',                                       NULL, N'active', N'hazardous', @Now, @Now),
(@DeptCdha, N'CDHA',  N'Phòng Chẩn đoán hình ảnh (Siêu âm, XQ)',                 NULL, N'active', N'hazardous', @Now, @Now),
(@DeptKkb,  N'KKB',   N'Khoa Khám bệnh (Phòng Cấp cứu, Khám Nội, Ngoại, Nhi)',   NULL, N'active', N'normal',    @Now, @Now),
(@DeptYhct, N'YHCT',  N'Khoa Y học cổ truyền',                                   NULL, N'active', N'normal',    @Now, @Now);

-- Gắn toàn bộ 7 phòng/khoa chỉ thuộc Cơ sở 1
DECLARE @Cs1FacJson nvarchar(200) = N'["' + LOWER(CAST(@Cs1FacId AS nvarchar(36))) + N'"]';
INSERT INTO dbo.system_policies (policy_id, policy_key, policy_value, value_type, description, updated_by, updated_at)
SELECT NEWID(),
       N'DEPT_FACILITIES:' + LOWER(CAST(d.department_id AS nvarchar(36))),
       @Cs1FacJson,
       N'json',
       N'Cơ sở áp dụng cho phòng/khoa (CS1)',
       @AdminId,
       @Now
FROM dbo.departments d;

-- Tạo ScheduleCoverage Cơ sở 1 cho cả 7 phòng/khoa
INSERT INTO dbo.ScheduleCoverage (Id, FacilityId, DepartmentId, Name)
SELECT NEWID(), @Cs1FacId, d.department_id, N'Ca chính - Cơ sở 1'
FROM dbo.departments d;

-- Ánh xạ lại máy thủ thuật Cơ sở 1 vào các khoa mới (nếu có)
UPDATE dbo.procedure_machines
SET department_id = CASE
    WHEN machine_type LIKE N'%ultrasound%' OR machine_type LIKE N'%xray%' OR machine_type LIKE N'%x_ray%' OR machine_code LIKE N'%SA%' OR machine_code LIKE N'%XQ%' OR machine_code LIKE N'%NS%' THEN @DeptCdha
    WHEN machine_type LIKE N'%lab%' OR machine_code LIKE N'%XN%' THEN @DeptXn
    ELSE @DeptKkb
END
WHERE facility_id = @Cs1FacId OR facility_id IS NULL;

-- ================================================================================================
-- 3. ĐẢM BẢO ĐỦ DANH MỤC CHỨC DANH (dbo.positions)
-- ================================================================================================
DECLARE @ReqPositions TABLE (PosName nvarchar(100) PRIMARY KEY, ScopeTag nvarchar(50) NULL);
INSERT INTO @ReqPositions (PosName, ScopeTag) VALUES
(N'Giám đốc',               N'doctor'),
(N'Phó Giám đốc',           N'doctor'),
(N'Kế toán trưởng',         NULL),
(N'Bác sĩ',                 N'doctor'),
(N'Kỹ thuật viên',          NULL),
(N'Y sĩ',                   NULL),
(N'Điều dưỡng trưởng',      NULL),
(N'Điều dưỡng',             NULL),
(N'Trưởng phòng Xét nghiệm', NULL),
(N'Dược sĩ',                NULL),
(N'Kế toán',                NULL),
(N'Nhân viên vệ sinh',      NULL),
(N'Quản lý nhân sự',        NULL),
(N'Nhân viên nhân sự',      NULL);

INSERT INTO dbo.positions (position_id, name, scope_tag, status)
SELECT NEWID(), rp.PosName, rp.ScopeTag, N'active'
FROM @ReqPositions rp
WHERE NOT EXISTS (SELECT 1 FROM dbo.positions p WHERE p.name = rp.PosName);

UPDATE p
SET p.scope_tag = rp.ScopeTag
FROM dbo.positions p
JOIN @ReqPositions rp ON rp.PosName = p.name
WHERE p.scope_tag IS NULL AND rp.ScopeTag IS NOT NULL;

-- ================================================================================================
-- 4. TẠO 29 NHÂN SỰ + TÀI KHOẢN CS1 (23 THEO ẢNH + 2 HR + 4 BS KHOA KHÁM BỆNH)
-- ================================================================================================
-- ASP.NET Core Identity V3 PBKDF2-HMAC-SHA512 hash của mật khẩu: Vnc@123456
DECLARE @DefaultPasswordHash nvarchar(255) = N'AQAAAAIAAzRQAAAAEJNYxm6XWSLjKtAYOGDDDYzGzG+mk9S+ombuNcuUBS8/E6UHjkehghkwlAawIATjng==';

DECLARE @Roster TABLE (
    StaffCode      nvarchar(20)   NOT NULL PRIMARY KEY,
    FullName       nvarchar(100)  NOT NULL,
    LoginEmail     nvarchar(100)  NOT NULL,
    Gender         nvarchar(10)   NOT NULL,
    Dob            date           NOT NULL,
    Phone          nvarchar(20)   NOT NULL,
    IdCard         nvarchar(20)   NOT NULL,
    RoleName       nvarchar(30)   NOT NULL,
    PosName        nvarchar(100)  NOT NULL,
    DeptCode       nvarchar(20)   NOT NULL,
    ScopeText      nvarchar(200)  NOT NULL,
    DateJoined     date           NOT NULL,
    IsDeptManager  bit            NOT NULL,
    DependentCount int            NOT NULL,
    IsUnion        bit            NOT NULL,
    -- Thông tin hợp đồng
    ContractCode   nvarchar(40)   NOT NULL,
    ContractType   nvarchar(100)  NOT NULL,
    EmpGroup       nvarchar(20)   NOT NULL,
    ProbPercent    decimal(5,2)   NULL,
    SalaryType     nvarchar(20)   NOT NULL,
    MonthlySalary  decimal(15,2)  NULL,
    DailyRate      decimal(15,2)  NOT NULL,
    StdDays        decimal(5,2)   NULL,
    TaxMethod      nvarchar(20)   NOT NULL,
    InsEligible    bit            NOT NULL,
    InsBasis       decimal(15,2)  NULL,
    EffFrom        date           NOT NULL,
    EffTo          date           NULL
);

INSERT INTO @Roster VALUES
-- 23 nhân sự theo danh sách ảnh CS1
(N'NV-01', N'Nguyễn Mạnh Tuyến',  N'nguyenmanhtuyen@gmail.com', N'male',   '1974-05-12', N'0912000101', N'033074000101', N'department_head', N'Giám đốc',               N'BGD',   N'Giám đốc',                                               '2018-01-01', 1, 2, 1, N'HD-CS1-001', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 30000000, 1153846.15, 26, N'progressive', 1, 15000000, '2018-01-01', NULL),
(N'NV-02', N'Trần Thị Chính',     N'tranthichinh@gmail.com',    N'female', '1978-08-20', N'0912000102', N'033178000102', N'accountant',      N'Kế toán trưởng',         N'HC_KT', N'Quản lý nhân sự + Kế toán trưởng + Chủ đầu tư',          '2018-01-01', 0, 1, 1, N'HD-CS1-002', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 22000000,  846153.85, 26, N'progressive', 1, 12000000, '2018-01-01', NULL),
(N'NV-03', N'Lê Ngọc Mai',        N'lengocmai@gmail.com',       N'female', '1980-03-15', N'0912000103', N'033180000103', N'employee',        N'Phó Giám đốc',           N'BGD',   N'Phó Giám đốc, Bác sĩ',                                   '2019-03-01', 0, 1, 1, N'HD-CS1-003', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 25000000,  961538.46, 26, N'progressive', 1, 12000000, '2019-03-01', NULL),
(N'NV-04', N'Nguyễn Văn Thịnh',   N'nguyenvanthinh@gmail.com',  N'male',   '1982-09-10', N'0912000104', N'033082000104', N'department_head', N'Bác sĩ',                 N'KKB',   N'Bác sĩ - Trưởng khoa Khám bệnh',                         '2020-01-15', 1, 2, 1, N'HD-CS1-004', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 22000000,  846153.85, 26, N'progressive', 1, 10000000, '2020-01-15', NULL),
(N'NV-05', N'Đỗ Tấn Phú',         N'dotanphu@gmail.com',        N'male',   '1986-11-22', N'0912000105', N'033086000105', N'employee',        N'Bác sĩ',                 N'KKB',   N'Bác sĩ',                                                 '2022-04-01', 0, 1, 1, N'HD-CS1-005', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 18000000,  692307.69, 26, N'progressive', 1,  9000000, '2025-04-01', '2027-03-31'),
(N'NV-06', N'Trương Đình Hoàng',  N'truongdinhhoang@gmail.com', N'male',   '1988-02-18', N'0912000106', N'033088000106', N'department_head', N'Kỹ thuật viên',          N'CDHA',  N'Kĩ thuật viên Chẩn đoán hình ảnh',                       '2020-06-01', 1, 1, 1, N'HD-CS1-006', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 14000000,  538461.54, 26, N'progressive', 1,  7500000, '2020-06-01', NULL),
(N'NV-07', N'Lý Văn Đoàn',        N'lyvandoan@gmail.com',       N'male',   '1987-07-04', N'0912000107', N'033087000107', N'employee',        N'Y sĩ',                   N'CDHA',  N'Y sĩ, Kĩ thuật viên Nội soi Tai Mũi Họng, Tiêu hóa',     '2020-11-05', 0, 1, 1, N'HD-CS1-007', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 13000000,  500000.00, 26, N'progressive', 1,  7000000, '2025-11-05', '2027-11-04'),
(N'NV-08', N'Đinh Hà Nam',        N'dinhhanam@gmail.com',       N'male',   '1993-12-09', N'0912000108', N'033093000108', N'employee',        N'Kỹ thuật viên',          N'CDHA',  N'Kĩ thuật viên Chẩn đoán hình ảnh',                       '2023-06-01', 0, 0, 1, N'HD-CS1-008', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 11000000,  423076.92, 26, N'progressive', 1,  6500000, '2025-06-01', '2027-05-31'),
(N'NV-09', N'Vũ Thị Thủy',        N'vuthithuy@gmail.com',       N'female', '1985-04-25', N'0912000109', N'033185000109', N'employee',        N'Điều dưỡng trưởng',      N'KKB',   N'Điều dưỡng trưởng',                                      '2019-07-19', 0, 2, 1, N'HD-CS1-009', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 13500000,  519230.77, 26, N'progressive', 1,  7500000, '2019-07-19', NULL),
(N'NV-10', N'Phan Thị Ngát',      N'phanthingat@gmail.com',     N'female', '1989-01-14', N'0912000110', N'033189000110', N'employee',        N'Điều dưỡng',             N'KKB',   N'Điều dưỡng, Chủ tịch Công đoàn',                         '2020-06-12', 0, 1, 1, N'HD-CS1-010', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 11500000,  442307.69, 26, N'progressive', 1,  6500000, '2020-06-12', NULL),
(N'NV-11', N'Đỗ Thị Hương Liên',  N'dothihuonglien@gmail.com',  N'female', '1992-08-30', N'0912000111', N'033192000111', N'employee',        N'Điều dưỡng',             N'KKB',   N'Điều dưỡng',                                             '2021-03-31', 0, 1, 1, N'HD-CS1-011', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 10500000,  403846.15, 26, N'progressive', 1,  6000000, '2025-04-01', '2027-03-31'),
(N'NV-12', N'Nguyễn Phương Thảo', N'nguyenphuongthao@gmail.com',N'female', '1995-10-11', N'0912000112', N'033195000112', N'employee',        N'Điều dưỡng',             N'KKB',   N'Điều dưỡng',                                             '2023-02-01', 0, 0, 1, N'HD-CS1-012', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 10000000,  384615.38, 26, N'progressive', 1,  6000000, '2025-02-01', '2027-01-31'),
(N'NV-13', N'Nguyễn Thị Hằng',    N'nguyenthihang@gmail.com',   N'female', '1994-06-05', N'0912000113', N'033194000113', N'employee',        N'Điều dưỡng',             N'YHCT',  N'Điều dưỡng',                                             '2022-12-12', 0, 0, 1, N'HD-CS1-013', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 10000000,  384615.38, 26, N'progressive', 1,  6000000, '2025-12-12', '2027-12-11'),
(N'NV-14', N'Nguyễn Thị Hải',     N'nguyenthihai@gmail.com',    N'female', '1986-03-21', N'0912000114', N'033186000114', N'department_head', N'Trưởng phòng Xét nghiệm',N'XN',    N'Kỹ thuật viên Xét nghiệm, Trưởng phòng Xét nghiệm',      '2020-02-23', 1, 2, 1, N'HD-CS1-014', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 14500000,  557692.31, 26, N'progressive', 1,  8000000, '2020-02-23', NULL),
(N'NV-15', N'Nguyễn Hà Chi',      N'nguyenhachi@gmail.com',     N'female', '1996-05-19', N'0912000115', N'033196000115', N'employee',        N'Kỹ thuật viên',          N'XN',    N'Kĩ thuật viên Xét nghiệm',                               '2023-05-01', 0, 0, 1, N'HD-CS1-015', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 10500000,  403846.15, 26, N'progressive', 1,  6000000, '2025-05-01', '2027-04-30'),
(N'NV-16', N'Lê Thu Trang',       N'lethutrang@gmail.com',      N'female', '1997-09-02', N'0912000116', N'033197000116', N'employee',        N'Kỹ thuật viên',          N'XN',    N'Kĩ thuật viên Xét nghiệm',                               '2023-09-30', 0, 0, 1, N'HD-CS1-016', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 10500000,  403846.15, 26, N'progressive', 1,  6000000, '2025-09-30', '2027-09-29'),
(N'NV-17', N'Nguyễn Thị Mai',     N'nguyenthimai@gmail.com',    N'female', '1990-11-17', N'0912000117', N'033190000117', N'employee',        N'Kỹ thuật viên',          N'XN',    N'Kĩ thuật viên Xét nghiệm',                               '2019-08-25', 0, 1, 1, N'HD-CS1-017', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 11500000,  442307.69, 26, N'progressive', 1,  6500000, '2019-08-25', NULL),
(N'NV-18', N'Vũ Thị Thu',         N'vuthithu@gmail.com',        N'female', '1991-07-08', N'0912000118', N'033191000118', N'department_head', N'Dược sĩ',                N'DUOC',  N'Dược sĩ',                                                '2021-09-30', 1, 1, 1, N'HD-CS1-018', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 12500000,  480769.23, 26, N'progressive', 1,  7000000, '2021-09-30', NULL),
(N'NV-19', N'Phạm Thị Thu Trang', N'phamthithutrang@gmail.com', N'female', '1998-01-24', N'0912000119', N'033198000119', N'employee',        N'Dược sĩ',                N'DUOC',  N'Dược sĩ',                                                '2024-03-01', 0, 0, 1, N'HD-CS1-019', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 10000000,  384615.38, 26, N'progressive', 1,  6000000, '2025-03-01', '2027-02-28'),
(N'NV-20', N'Đỗ Ngọc Mai',        N'dongocmai@gmail.com',       N'female', '1994-04-12', N'0912000120', N'033194000120', N'accountant',      N'Kế toán',                N'HC_KT', N'Kế toán',                                                '2023-12-12', 0, 0, 1, N'HD-CS1-020', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 12000000,  461538.46, 26, N'progressive', 1,  6500000, '2025-12-12', '2027-12-11'),
(N'NV-21', N'Nguyễn Công Minh',   N'nguyencongminh@gmail.com',  N'male',   '1995-08-15', N'0912000121', N'033095000121', N'employee',        N'Kỹ thuật viên',          N'YHCT',  N'Kỹ thuật viên',                                          '2023-07-01', 0, 0, 1, N'HD-CS1-021', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 10500000,  403846.15, 26, N'progressive', 1,  6000000, '2025-07-01', '2027-06-30'),
(N'NV-22', N'Bà Mười',            N'bamuoi@gmail.com',          N'female', '1970-06-10', N'0912000122', N'033170000122', N'employee',        N'Nhân viên vệ sinh',      N'HC_KT', N'Nhân viên vệ sinh',                                      '2022-06-12', 0, 0, 1, N'HD-CS1-022', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly',  7500000,  288461.54, 26, N'progressive', 1,  5500000, '2025-06-12', '2027-06-11'),
(N'NV-23', N'Trần Hữu Hoàn',      N'tranhuuhoan@gmail.com',     N'male',   '1979-10-03', N'0912000123', N'033079000123', N'employee',        N'Bác sĩ',                 N'KKB',   N'Bác sĩ làm Partime',                                     '2024-01-01', 0, 0, 0, N'HD-CS1-023', N'Hợp đồng bán thời gian / CTV',     N'part_time', NULL,  N'daily',   NULL,     1100000.00, 26, N'flat_10',     0,  NULL,    '2026-01-01', '2026-12-31'),

-- 2 nhân sự HR thêm vào Phòng Hành chính - Kế toán
(N'NV-24', N'Nguyễn Minh Anh',    N'nguyenminhanh@gmail.com',   N'female', '1991-02-14', N'0912000124', N'033191000124', N'hr_manager',      N'Quản lý nhân sự',        N'HC_KT', N'Quản lý nhân sự (HR Manager)',                           '2022-01-01', 0, 1, 1, N'HD-CS1-024', N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 16000000,  615384.62, 26, N'progressive', 1,  8500000, '2022-01-01', NULL),
(N'NV-25', N'Trần Thanh Hương',   N'tranthanhhuong@gmail.com',  N'female', '1997-07-22', N'0912000125', N'033197000125', N'hr_staff',        N'Nhân viên nhân sự',      N'HC_KT', N'Chuyên viên nhân sự (HR Staff)',                         '2024-01-15', 0, 0, 1, N'HD-CS1-025', N'Hợp đồng xác định thời hạn',       N'official',  NULL,  N'monthly', 11000000,  423076.92, 26, N'progressive', 1,  6000000, '2025-01-15', '2027-01-14'),

-- 4 Bác sĩ Khoa Khám bệnh với 4 loại hợp đồng khác nhau (dữ liệu tháng 10/2026)
(N'BS-01', N'Phạm Quốc Bảo',      N'phamquocbao@gmail.com',     N'male',   '1988-05-16', N'0912000201', N'033088000201', N'employee',        N'Bác sĩ',                 N'KKB',   N'Bác sĩ Khám Nội - Cấp cứu (Chính thức dài hạn)',         '2021-06-01', 0, 1, 1, N'HD-BS-001',  N'Hợp đồng không xác định thời hạn', N'official',  NULL,  N'monthly', 20000000,  769230.77, 26, N'progressive', 1, 10000000, '2021-06-01', NULL),
(N'BS-02', N'Lê Hoàng Long',      N'lehoanglong@gmail.com',     N'male',   '1995-09-09', N'0912000202', N'033095000202', N'employee',        N'Bác sĩ',                 N'KKB',   N'Bác sĩ Khám Ngoại (Thử việc 85%)',                       '2026-09-15', 0, 0, 0, N'HD-BS-002',  N'Hợp đồng thử việc',                N'official',  85.00, N'monthly', 16000000,  615384.62, 26, N'flat_10',     0,  NULL,    '2026-09-15', '2026-11-13'),
(N'BS-03', N'Đặng Thu Hà',        N'dangthuha@gmail.com',       N'female', '1984-11-28', N'0912000203', N'033184000203', N'employee',        N'Bác sĩ',                 N'KKB',   N'Bác sĩ Khám Nhi (Bán thời gian / CTV)',                  '2026-01-01', 0, 0, 0, N'HD-BS-003',  N'Hợp đồng bán thời gian / CTV',     N'part_time', NULL,  N'daily',   NULL,     1200000.00, 26, N'flat_10',     0,  NULL,    '2026-01-01', '2026-12-31'),
(N'BS-04', N'Vũ Đức Anh',         N'vuducanh@gmail.com',        N'male',   '2001-04-03', N'0912000204', N'033001000204', N'employee',        N'Bác sĩ',                 N'KKB',   N'Bác sĩ Thực tập sinh Khoa Khám bệnh',                    '2026-09-01', 0, 0, 0, N'HD-BS-004',  N'Hợp đồng thực tập',                N'intern',    NULL,  N'monthly', 0,               0.00, 26, N'progressive', 0,  NULL,    '2026-09-01', '2026-12-31');

-- Chèn users, staff, contracts, contract_salary_histories
DECLARE @CreatedStaff TABLE (
    StaffCode nvarchar(20) PRIMARY KEY,
    StaffId   uniqueidentifier NOT NULL,
    UserId    uniqueidentifier NOT NULL,
    DeptId    uniqueidentifier NOT NULL,
    DeptCode  nvarchar(20) NOT NULL,
    IsMgr     bit NOT NULL,
    EmpGroup  nvarchar(20) NOT NULL,
    ContractType nvarchar(100) NOT NULL
);

DECLARE
    @StaffCode nvarchar(20), @FullName nvarchar(100), @LoginEmail nvarchar(100),
    @Gender nvarchar(10), @Dob date, @Phone nvarchar(20), @IdCard nvarchar(20),
    @RoleName nvarchar(30), @PosName nvarchar(100), @DeptCode nvarchar(20),
    @ScopeText nvarchar(200), @DateJoined date, @IsDeptManager bit, @DepCount int, @IsUnion bit,
    @ContractCode nvarchar(40), @ContractType nvarchar(100), @EmpGroup nvarchar(20),
    @ProbPercent decimal(5,2), @SalaryType nvarchar(20), @MonthlySalary decimal(15,2),
    @DailyRate decimal(15,2), @StdDays decimal(5,2), @TaxMethod nvarchar(20),
    @InsEligible bit, @InsBasis decimal(15,2), @EffFrom date, @EffTo date;

DECLARE roster_cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT StaffCode, FullName, LoginEmail, Gender, Dob, Phone, IdCard, RoleName, PosName, DeptCode,
           ScopeText, DateJoined, IsDeptManager, DependentCount, IsUnion,
           ContractCode, ContractType, EmpGroup, ProbPercent, SalaryType, MonthlySalary,
           DailyRate, StdDays, TaxMethod, InsEligible, InsBasis, EffFrom, EffTo
    FROM @Roster
    ORDER BY StaffCode;

OPEN roster_cur;
FETCH NEXT FROM roster_cur INTO
    @StaffCode, @FullName, @LoginEmail, @Gender, @Dob, @Phone, @IdCard, @RoleName, @PosName, @DeptCode,
    @ScopeText, @DateJoined, @IsDeptManager, @DepCount, @IsUnion,
    @ContractCode, @ContractType, @EmpGroup, @ProbPercent, @SalaryType, @MonthlySalary,
    @DailyRate, @StdDays, @TaxMethod, @InsEligible, @InsBasis, @EffFrom, @EffTo;

WHILE @@FETCH_STATUS = 0
BEGIN
    DECLARE @UserId uniqueidentifier = NEWID();
    DECLARE @StaffId uniqueidentifier = NEWID();
    DECLARE @ContractId uniqueidentifier = NEWID();
    DECLARE @DeptId uniqueidentifier = (SELECT TOP 1 department_id FROM dbo.departments WHERE dept_code = @DeptCode);
    DECLARE @PosId uniqueidentifier = (SELECT TOP 1 position_id FROM dbo.positions WHERE name = @PosName);

    INSERT INTO dbo.users (
        user_id, username, normalized_username, email, full_name,
        role, account_status, is_provisioned, security_version, password_hash, failed_login_count
    )
    VALUES (
        @UserId, @LoginEmail, UPPER(@LoginEmail), @LoginEmail, @FullName,
        @RoleName, N'active', 1, 1, @DefaultPasswordHash, 0
    );

    INSERT INTO dbo.staff (
        staff_id, user_id, staff_code, full_name, date_of_birth, gender, phone, email, id_card_number,
        department_id, position_id, site_id, is_union_member,
        scope_of_practice, date_joined, dependent_count, status, created_by, created_at, updated_at
    )
    VALUES (
        @StaffId, @UserId, @StaffCode, @FullName, @Dob, @Gender, @Phone, @LoginEmail, @IdCard,
        @DeptId, @PosId, @Cs1SiteId, @IsUnion,
        @ScopeText, @DateJoined, @DepCount, N'active', @AdminId, @Now, @Now
    );

    INSERT INTO dbo.contracts (
        contract_id, staff_id, contract_code, contract_type, employment_group, probation_percent,
        salary_type, daily_rate, monthly_salary, standard_working_days, tax_method,
        effective_from, effective_to, is_insurance_eligible, insurance_salary_basis, status, created_at, updated_at
    )
    VALUES (
        @ContractId, @StaffId, @ContractCode, @ContractType, @EmpGroup, @ProbPercent,
        @SalaryType, @DailyRate, @MonthlySalary, @StdDays, @TaxMethod,
        @EffFrom, @EffTo, @InsEligible, @InsBasis, N'active', @Now, @Now
    );

    -- Luôn tạo bản ghi lịch sử lương khởi tạo khớp hợp đồng
    INSERT INTO dbo.contract_salary_histories (
        history_id, contract_id, salary_type, daily_rate, monthly_salary,
        insurance_salary_basis, standard_working_days, tax_method,
        effective_from, effective_to, note, created_by, created_at, is_insurance_eligible
    )
    VALUES (
        NEWID(), @ContractId, @SalaryType, @DailyRate, @MonthlySalary,
        @InsBasis, @StdDays, @TaxMethod,
        @EffFrom, @EffTo, N'Mức lương khởi tạo theo hợp đồng', @AdminId, @Now, @InsEligible
    );

    INSERT INTO @CreatedStaff VALUES (@StaffCode, @StaffId, @UserId, @DeptId, @DeptCode, @IsDeptManager, @EmpGroup, @ContractType);

    FETCH NEXT FROM roster_cur INTO
        @StaffCode, @FullName, @LoginEmail, @Gender, @Dob, @Phone, @IdCard, @RoleName, @PosName, @DeptCode,
        @ScopeText, @DateJoined, @IsDeptManager, @DepCount, @IsUnion,
        @ContractCode, @ContractType, @EmpGroup, @ProbPercent, @SalaryType, @MonthlySalary,
        @DailyRate, @StdDays, @TaxMethod, @InsEligible, @InsBasis, @EffFrom, @EffTo;
END;

CLOSE roster_cur;
DEALLOCATE roster_cur;

-- Gán Trưởng phòng / Trưởng khoa cho các đơn vị
UPDATE d
SET d.manager_id = cs.StaffId, d.updated_at = @Now
FROM dbo.departments d
JOIN @CreatedStaff cs ON cs.DeptId = d.department_id AND cs.IsMgr = 1;

-- Tham chiếu các vai trò chính để seed dữ liệu tháng 10/2026
DECLARE @HrMgrUserId  uniqueidentifier = (SELECT UserId FROM @CreatedStaff WHERE StaffCode = N'NV-24');
DECLARE @HrStaffUserId uniqueidentifier = (SELECT UserId FROM @CreatedStaff WHERE StaffCode = N'NV-25');
DECLARE @AccUserId    uniqueidentifier = (SELECT UserId FROM @CreatedStaff WHERE StaffCode = N'NV-20');
DECLARE @KkbMgrStaffId uniqueidentifier = (SELECT StaffId FROM @CreatedStaff WHERE StaffCode = N'NV-04');
DECLARE @KkbMgrUserId  uniqueidentifier = (SELECT UserId FROM @CreatedStaff WHERE StaffCode = N'NV-04');
DECLARE @KkbCovId     uniqueidentifier = (SELECT TOP 1 Id FROM dbo.ScheduleCoverage WHERE DepartmentId = @DeptKkb AND FacilityId = @Cs1FacId);

DECLARE @Bs01StaffId uniqueidentifier = (SELECT StaffId FROM @CreatedStaff WHERE StaffCode = N'BS-01');
DECLARE @Bs02StaffId uniqueidentifier = (SELECT StaffId FROM @CreatedStaff WHERE StaffCode = N'BS-02');
DECLARE @Bs03StaffId uniqueidentifier = (SELECT StaffId FROM @CreatedStaff WHERE StaffCode = N'BS-03');
DECLARE @Bs04StaffId uniqueidentifier = (SELECT StaffId FROM @CreatedStaff WHERE StaffCode = N'BS-04');

-- Phụ cấp cho BS-01 (Chính thức) và BS-02 (Thử việc)
DECLARE @AllowCertId uniqueidentifier = (SELECT TOP 1 allowance_id FROM dbo.allowance_types WHERE code = N'ALLOW_PRACTICE_CERT' AND status = N'active');
DECLARE @AllowRespId uniqueidentifier = (SELECT TOP 1 allowance_id FROM dbo.allowance_types WHERE code = N'ALLOW_RESPONSIBILITY' AND status = N'active');

IF @AllowCertId IS NOT NULL
BEGIN
    INSERT INTO dbo.staff_allowances (staff_allowance_id, staff_id, allowance_id, value_type, amount_value, effective_from, effective_to, status, approved_by, created_at, calc_method)
    VALUES
    (NEWID(), @Bs01StaffId, @AllowCertId, N'fixed', 2000000, '2026-01-01', NULL,         N'active', @AccUserId, @Now, N'fixed'),
    (NEWID(), @Bs02StaffId, @AllowCertId, N'fixed', 1500000, '2026-09-15', '2026-11-13', N'active', @AccUserId, @Now, N'fixed');
END;
IF @AllowRespId IS NOT NULL
BEGIN
    INSERT INTO dbo.staff_allowances (staff_allowance_id, staff_id, allowance_id, value_type, amount_value, effective_from, effective_to, status, approved_by, created_at, calc_method)
    VALUES
    (NEWID(), @Bs01StaffId, @AllowRespId, N'fixed', 1000000, '2026-01-01', NULL, N'active', @AccUserId, @Now, N'fixed');
END;

-- 1 người phụ thuộc đã xác minh cho BS-01 (Phạm Quốc Bảo)
DECLARE @DepId uniqueidentifier = NEWID();
DECLARE @StaffDepId uniqueidentifier = NEWID();
INSERT INTO dbo.dependents (dependent_id, full_name, date_of_birth, gender, id_card_number, tax_code, created_at)
VALUES (@DepId, N'Phạm Minh Khôi', '2020-08-15', N'male', NULL, N'8820200815', @Now);
INSERT INTO dbo.staff_dependents (staff_dependent_id, registered_by, dependent_id, staff_id, relationship, is_active, created_at, updated_at)
VALUES (@StaffDepId, @HrMgrUserId, @DepId, @Bs01StaffId, N'child', 1, @Now, @Now);
INSERT INTO dbo.dependent_documents (document_id, staff_dependent_id, document_type, file_name, file_url, verification_status, uploaded_at, verified_by)
VALUES (NEWID(), @StaffDepId, N'birth_certificate', N'giay_khai_sinh_bs01.png', N'/api/files/excuse_demo_oct2026.png', N'verified', @Now, @HrMgrUserId);

-- Khởi tạo sổ phép năm 2026 cho tất cả nhân sự chính thức dài hạn
INSERT INTO dbo.staff_annual_leave_ledgers (
    ledger_id, staff_id, [year], hazard_level_override, carry_over_days, manual_adjustment_days, note, updated_by, created_at, updated_at
)
SELECT NEWID(), cs.StaffId, 2026, NULL, 0.0, 0.0, N'Khởi tạo sổ phép năm 2026 CS1', @HrMgrUserId, @Now, @Now
FROM @CreatedStaff cs
WHERE cs.EmpGroup = N'official' AND cs.ContractType <> N'Hợp đồng thử việc';

-- ================================================================================================
-- 5. DỮ LIỆU THÁNG 10/2026 CHO 4 BÁC SĨ KHOA KHÁM BỆNH (BS-01, BS-02, BS-03, BS-04)
-- ================================================================================================
DECLARE @RuleAnnual      uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE sub_code = N'annual_standard'       AND is_active = 1);
DECLARE @RuleCme         uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE sub_code = N'cme_training'          AND is_active = 1);
DECLARE @RuleBereave     uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE sub_code = N'bereavement_immediate' AND is_active = 1);
DECLARE @RuleSickUnpaid  uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE sub_code = N'sick_unpaid'           AND is_active = 1);
DECLARE @RuleUnpaidAgree uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE sub_code = N'unpaid_agreed'         AND is_active = 1);
DECLARE @RuleOther       uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE sub_code = N'other_special'         AND is_active = 1);

-- 5.1. Đơn xin nghỉ phép tháng 10/2026 (9 đơn phủ cả 4 nhánh hợp đồng, cả approved và pending)
DECLARE @LeavePlan TABLE (
    StaffCode   nvarchar(20) NOT NULL,
    LeaveType   nvarchar(30) NOT NULL,
    RuleId      uniqueidentifier NULL,
    SubCode     nvarchar(60) NULL,
    HalfSession nvarchar(20) NOT NULL,
    EventDate   date NULL,
    PayerSnap   nvarchar(30) NOT NULL,
    StartDate   date NOT NULL,
    EndDate     date NOT NULL,
    TotalDays   decimal(4,1) NOT NULL,
    Reason      nvarchar(300) NOT NULL,
    Status      nvarchar(20) NOT NULL,
    AttachUrl   nvarchar(300) NULL
);

INSERT INTO @LeavePlan VALUES
-- BS-01 (Chính thức dài hạn): Phép năm cả ngày, phép năm nửa sáng, và 1 đơn đào tạo CME chờ duyệt
(N'BS-01', N'annual',        @RuleAnnual,      N'annual_standard',       N'full',      NULL,         N'employer', '2026-10-05', '2026-10-06', 2.0, N'Nghỉ phép năm giải quyết việc gia đình',                          N'approved', NULL),
(N'BS-01', N'annual',        @RuleAnnual,      N'annual_standard',       N'morning',   NULL,         N'employer', '2026-10-14', '2026-10-14', 0.5, N'Nghỉ phép năm buổi sáng đưa con đi khám sức khỏe định kỳ',        N'approved', NULL),
(N'BS-01', N'personal_paid', @RuleCme,         N'cme_training',          N'full',      NULL,         N'employer', '2026-10-29', '2026-10-29', 1.0, N'Đăng ký tham dự hội thảo đào tạo CME chuyên khoa Nội',            N'pending',  N'/api/files/excuse_demo_oct2026.png'),

-- BS-02 (Thử việc 85%): Việc riêng hưởng lương (tang chế) + Ốm không lương (chưa đóng BHXH)
(N'BS-02', N'personal_paid', @RuleBereave,     N'bereavement_immediate', N'full',      '2026-10-09', N'employer', '2026-10-09', '2026-10-09', 1.0, N'Nghỉ việc riêng hưởng lương theo chế độ gia đình có việc hiếu',   N'approved', N'/api/files/excuse_demo_oct2026.png'),
(N'BS-02', N'unpaid',        @RuleSickUnpaid,  N'sick_unpaid',           N'full',      NULL,         N'unpaid',   '2026-10-19', '2026-10-20', 2.0, N'Nghỉ ốm không hưởng lương (nhân sự thử việc bị cảm cúm sốt cao)', N'approved', NULL),

-- BS-03 (Bán thời gian / CTV): Nghỉ không lương trùng Chủ nhật + Nghỉ khác (hội nghị) + 1 đơn chờ duyệt
(N'BS-03', N'unpaid',        @RuleUnpaidAgree, N'unpaid_agreed',         N'full',      NULL,         N'unpaid',   '2026-10-11', '2026-10-11', 1.0, N'Nghỉ không lương ngày Chủ nhật do bận lịch gia đình',             N'approved', NULL),
(N'BS-03', N'other',         @RuleOther,       N'other_special',         N'full',      NULL,         N'unpaid',   '2026-10-23', '2026-10-23', 1.0, N'Nghỉ khác: Tham dự hội thảo chuyên khoa Nhi tại bệnh viện tuyến trên', N'approved', NULL),
(N'BS-03', N'unpaid',        @RuleSickUnpaid,  N'sick_unpaid',           N'full',      NULL,         N'unpaid',   '2026-10-30', '2026-10-30', 1.0, N'Xin nghỉ ốm không lương do viêm họng cấp cần nghỉ ngơi',          N'pending',  NULL),

-- BS-04 (Thực tập sinh): Nghỉ không lương đi thi + Nghỉ nửa chiều khám sức khỏe
(N'BS-04', N'unpaid',        @RuleUnpaidAgree, N'unpaid_agreed',         N'full',      NULL,         N'unpaid',   '2026-10-13', '2026-10-13', 1.0, N'Thực tập sinh xin nghỉ không lương để thi học phần tại trường Y', N'approved', NULL),
(N'BS-04', N'unpaid',        @RuleSickUnpaid,  N'sick_unpaid',           N'afternoon', NULL,         N'unpaid',   '2026-10-21', '2026-10-21', 0.5, N'Thực tập sinh xin nghỉ buổi chiều đi khám sức khỏe định kỳ',      N'approved', NULL);

INSERT INTO dbo.leave_requests (
    request_id, staff_id, department_id, leave_type, policy_rule_id, policy_sub_code,
    half_day_session, event_date, payer_type_snapshot, start_date, end_date, total_days,
    reason, attachment_url, status, approved_by, approved_at, rejected_reason, created_at, updated_at
)
SELECT
    NEWID(), cs.StaffId, cs.DeptId, lp.LeaveType, lp.RuleId, lp.SubCode,
    lp.HalfSession, lp.EventDate, lp.PayerSnap, lp.StartDate, lp.EndDate, lp.TotalDays,
    lp.Reason, lp.AttachUrl, lp.Status,
    CASE WHEN lp.Status = N'approved' THEN @KkbMgrStaffId ELSE NULL END,
    CASE WHEN lp.Status = N'approved' THEN DATEADD(HOUR, -12, CAST(lp.StartDate AS datetime2)) ELSE NULL END,
    NULL,
    DATEADD(DAY, -2, CAST(lp.StartDate AS datetime2)),
    CASE WHEN lp.Status = N'approved' THEN DATEADD(HOUR, -12, CAST(lp.StartDate AS datetime2)) ELSE DATEADD(DAY, -2, CAST(lp.StartDate AS datetime2)) END
FROM @LeavePlan lp
JOIN @CreatedStaff cs ON cs.StaffCode = lp.StaffCode;

-- 5.2. Lịch làm việc 5 tuần tháng 10/2026 (ScheduleWeeks Published = 1 + ScheduleAssignments)
DECLARE @Mondays TABLE (Monday date PRIMARY KEY);
INSERT INTO @Mondays VALUES ('2026-09-28'), ('2026-10-05'), ('2026-10-12'), ('2026-10-19'), ('2026-10-26');

INSERT INTO dbo.ScheduleWeeks (Id, DepartmentId, Monday, Published, PublishedSnapshot)
SELECT NEWID(), @DeptKkb, m.Monday, 1, NULL
FROM @Mondays m;

-- Sinh danh sách ngày tháng 10/2026 kèm thứ trong tuần (0=T2, 1=T3, 2=T4, 3=T5, 4=T6, 5=T7, 6=CN)
DECLARE @OctDays TABLE (WorkDate date PRIMARY KEY, Dow int NOT NULL, WeekMonday date NOT NULL);
DECLARE @cur date = '2026-10-01';
WHILE @cur <= '2026-10-31'
BEGIN
    DECLARE @dow int = DATEDIFF(DAY, '2026-09-28', @cur) % 7;
    INSERT INTO @OctDays VALUES (@cur, @dow, DATEADD(DAY, -@dow, @cur));
    SET @cur = DATEADD(DAY, 1, @cur);
END;

-- Lịch ca chính theo từng bác sĩ:
--   BS-01 (Chính thức): T2-T7 (Dow 0..5)
--   BS-02 (Thử việc):   T2-T7 (Dow 0..5)
--   BS-03 (Part-time):  T2, T4, T6, CN (Dow IN (0, 2, 4, 6)) — có lịch Chủ nhật
--   BS-04 (Thực tập):   T2-T6 (Dow 0..4)
DECLARE @DoctorScheduleDays TABLE (
    StaffCode  nvarchar(20) NOT NULL,
    StaffId    uniqueidentifier NOT NULL,
    WorkDate   date NOT NULL,
    WeekMonday date NOT NULL,
    PRIMARY KEY (StaffCode, WorkDate)
);

INSERT INTO @DoctorScheduleDays (StaffCode, StaffId, WorkDate, WeekMonday)
SELECT cs.StaffCode, cs.StaffId, d.WorkDate, d.WeekMonday
FROM @CreatedStaff cs
CROSS JOIN @OctDays d
WHERE (cs.StaffCode IN (N'BS-01', N'BS-02') AND d.Dow BETWEEN 0 AND 5)
   OR (cs.StaffCode = N'BS-03' AND d.Dow IN (0, 2, 4, 6))
   OR (cs.StaffCode = N'BS-04' AND d.Dow BETWEEN 0 AND 4);

DECLARE @MainShifts TABLE (ShiftName nvarchar(20) PRIMARY KEY);
INSERT INTO @MainShifts VALUES (N'morning'), (N'afternoon');

INSERT INTO dbo.ScheduleAssignments (
    Id, WeekId, StaffId, CoverageId, [Date], Shift, Cancelled, Reason,
    TransferConsent, PatientConfirmed, PatientEvidence, ConfirmedBy, ConfirmedAt, IsTemporaryFromAttendance
)
SELECT
    NEWID(), w.Id, ds.StaffId, @KkbCovId, ds.WorkDate, sh.ShiftName, 0, N'',
    NULL, 0, NULL, @HrStaffUserId, DATEADD(DAY, -3, CAST(ds.WeekMonday AS datetime2)), 0
FROM @DoctorScheduleDays ds
CROSS JOIN @MainShifts sh
JOIN dbo.ScheduleWeeks w ON w.DepartmentId = @DeptKkb AND w.Monday = ds.WeekMonday
WHERE NOT EXISTS (
    SELECT 1 FROM @LeavePlan lp
    WHERE lp.StaffCode = ds.StaffCode
      AND lp.Status = N'approved'
      AND ds.WorkDate BETWEEN lp.StartDate AND lp.EndDate
      AND (lp.HalfSession = N'full' OR lp.HalfSession = sh.ShiftName)
);

-- 5.3. Lịch trực chuyên môn (trực trưa & trực tối) + on_call_shifts + chấm công trực
DECLARE @DutyPlan TABLE (
    StaffCode nvarchar(20) NOT NULL,
    StaffId   uniqueidentifier NOT NULL,
    WorkDate  date NOT NULL,
    ShiftName nvarchar(20) NOT NULL, -- 'noon' | 'evening'
    StartHour int NOT NULL,
    StartMin  int NOT NULL,
    EndHour   int NOT NULL,
    EndMin    int NOT NULL,
    Note      nvarchar(200) NOT NULL
);

INSERT INTO @DutyPlan VALUES
(N'BS-01', @Bs01StaffId, '2026-10-08', N'noon',    11, 30, 13, 30, N'Trực trưa Khoa Khám bệnh - Cấp cứu'),
(N'BS-01', @Bs01StaffId, '2026-10-15', N'evening', 17,  0, 19,  0, N'Trực tối Khoa Khám bệnh - Cấp cứu'),
(N'BS-02', @Bs02StaffId, '2026-10-16', N'evening', 17,  0, 19,  0, N'Trực tối hỗ trợ Khoa Khám bệnh (Thử việc 85%)');

DECLARE @dStaffCode nvarchar(20), @dStaffId uniqueidentifier, @dDate date, @dShift nvarchar(20),
        @dSH int, @dSM int, @dEH int, @dEM int, @dNote nvarchar(200);
DECLARE duty_cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT StaffCode, StaffId, WorkDate, ShiftName, StartHour, StartMin, EndHour, EndMin, Note FROM @DutyPlan;

OPEN duty_cur;
FETCH NEXT FROM duty_cur INTO @dStaffCode, @dStaffId, @dDate, @dShift, @dSH, @dSM, @dEH, @dEM, @dNote;
WHILE @@FETCH_STATUS = 0
BEGIN
    DECLARE @AssignId uniqueidentifier = NEWID();
    DECLARE @ShiftId  uniqueidentifier = NEWID();
    DECLARE @AttDutyId uniqueidentifier = NEWID();
    DECLARE @dWeekId  uniqueidentifier = (
        SELECT w.Id FROM dbo.ScheduleWeeks w
        JOIN @OctDays od ON od.WorkDate = @dDate AND w.Monday = od.WeekMonday
        WHERE w.DepartmentId = @DeptKkb
    );
    DECLARE @dStart datetime2 = DATEADD(MINUTE, @dSH * 60 + @dSM, CAST(@dDate AS datetime2));
    DECLARE @dEnd   datetime2 = DATEADD(MINUTE, @dEH * 60 + @dEM, CAST(@dDate AS datetime2));

    INSERT INTO dbo.ScheduleAssignments (
        Id, WeekId, StaffId, CoverageId, [Date], Shift, Cancelled, Reason,
        TransferConsent, PatientConfirmed, PatientEvidence, ConfirmedBy, ConfirmedAt, IsTemporaryFromAttendance
    )
    VALUES (
        @AssignId, @dWeekId, @dStaffId, @KkbCovId, @dDate, @dShift, 0, N'',
        NULL, 1, N'Đã xác nhận ca trực có bệnh nhân', @HrStaffUserId, DATEADD(HOUR, 1, @dEnd), 0
    );

    INSERT INTO dbo.on_call_shifts (
        shift_id, staff_id, department_id, shift_date, shift_category, shift_start, shift_end,
        recorded_by, confirmed_by, confirmed_at, status, note, created_at,
        FacilityId, ScheduleAssignmentId, SupervisorEvidence, UpdatedAt
    )
    VALUES (
        @ShiftId, @dStaffId, @DeptKkb, @dDate, @dShift, @dStart, @dEnd,
        @HrStaffUserId, @HrStaffUserId, DATEADD(HOUR, 2, @dEnd), N'confirmed', @dNote, @dEnd,
        @Cs1FacId, @AssignId, N'Trưởng khoa Nguyễn Văn Thịnh đã xác nhận ca trực', @Now
    );

    INSERT INTO dbo.attendance_records (
        attendance_id, staff_id, staff_code, department_id, on_call_shift_id,
        work_date, shift_type, check_in, check_out, actual_hours, source, validation_status,
        note, confirmed_by, confirmed_at, created_at, FacilityId, late_minutes, early_minutes
    )
    VALUES (
        @AttDutyId, @dStaffId, @dStaffCode, @DeptKkb, @ShiftId,
        @dDate, @dShift, @dStart, @dEnd, 2.00, N'manual', N'confirmed',
        @dNote, @HrStaffUserId, DATEADD(HOUR, 2, @dEnd), @dEnd, @Cs1FacId, 0, 0
    );

    UPDATE dbo.on_call_shifts SET AttendanceEvidenceId = @AttDutyId WHERE shift_id = @ShiftId;

    FETCH NEXT FROM duty_cur INTO @dStaffCode, @dStaffId, @dDate, @dShift, @dSH, @dSM, @dEH, @dEM, @dNote;
END;
CLOSE duty_cur;
DEALLOCATE duty_cur;

-- 5.4. Chấm công ca chính tháng 10/2026 (đúng giờ, nửa buổi, đi muộn, về sớm, OT)
-- Bảng ngoại lệ giờ chấm công chi tiết cho từng ngày đặc biệt
DECLARE @CustomPunch TABLE (
    StaffCode   nvarchar(20) NOT NULL,
    WorkDate    date NOT NULL,
    InMin       int NOT NULL,   -- số phút từ 00:00
    OutMin      int NOT NULL,
    ActualHours decimal(5,2) NOT NULL,
    LateMin     int NOT NULL,
    EarlyMin    int NOT NULL,
    Note        nvarchar(250) NOT NULL,
    PRIMARY KEY (StaffCode, WorkDate)
);

INSERT INTO @CustomPunch VALUES
-- BS-01 (Chính thức dài hạn)
(N'BS-01', '2026-10-10',  7*60 + 18, 17*60 +  5, 7.70, 18,  0, N'Đi muộn 18 phút do tắc đường (đã nộp đơn xin đi muộn hợp lệ)'),
(N'BS-01', '2026-10-14', 13*60 + 25, 17*60 +  5, 4.00,  0,  0, N'Nghỉ phép năm buổi sáng, đi làm đủ ca chiều'),
(N'BS-01', '2026-10-20',  6*60 + 55, 16*60 + 45, 7.75,  0, 15, N'Về sớm 15 phút không có đơn xin phép (bị trừ 0.5 công theo quy chế bác sĩ)'),
(N'BS-01', '2026-10-22',  6*60 + 55, 18*60 + 30, 9.50,  0,  0, N'Làm thêm giờ (OT 1.5h ngày thường) xử lý hồ sơ bệnh án cấp cứu'),

-- BS-02 (Thử việc 85%)
(N'BS-02', '2026-10-07',  7*60 + 25, 17*60 +  5, 7.58, 25,  0, N'Đi muộn 25 phút do xe hỏng giữa đường (đã nộp đơn hợp lệ - miễn phạt)'),
(N'BS-02', '2026-10-24',  7*60 + 25, 17*60 +  0, 7.58, 25,  0, N'Đi muộn 25 phút - đơn xin đi muộn bị hậu kiểm vô hiệu hóa (vẫn tính phạt)'),
(N'BS-02', '2026-10-27',  6*60 + 55, 16*60 + 44, 7.73,  0, 16, N'Về sớm 16 phút không có đơn xin phép'),

-- BS-03 (Bán thời gian / CTV)
(N'BS-03', '2026-10-14',  7*60 + 15, 17*60 +  5, 7.75, 15,  0, N'Đi muộn 15 phút do kẹt xe giờ cao điểm (đã có đơn hợp lệ)'),
(N'BS-03', '2026-10-26',  6*60 + 55, 16*60 + 38, 7.63,  0, 22, N'Về sớm 22 phút không có đơn xin phép'),

-- BS-04 (Thực tập sinh)
(N'BS-04', '2026-10-08',  7*60 + 14, 17*60 +  5, 7.77, 14,  0, N'Đi muộn 14 phút do kẹt xe buýt (đã nộp đơn xin đi muộn)'),
(N'BS-04', '2026-10-21',  6*60 + 58, 11*60 + 30, 4.50,  0,  0, N'Đi làm đủ ca sáng, nghỉ không lương buổi chiều'),
(N'BS-04', '2026-10-28',  6*60 + 58, 16*60 + 40, 7.67,  0, 20, N'Về sớm 20 phút để kịp nộp báo cáo thực tập (đã nộp đơn xin về sớm)');

INSERT INTO dbo.attendance_records (
    attendance_id, staff_id, staff_code, department_id, import_id, on_call_shift_id,
    work_date, shift_type, check_in, check_out, actual_hours, source, validation_status,
    note, confirmed_by, confirmed_at, created_at, FacilityId, late_minutes, early_minutes
)
SELECT
    NEWID(),
    ds.StaffId,
    ds.StaffCode,
    @DeptKkb,
    NULL,
    NULL,
    ds.WorkDate,
    N'main',
    DATEADD(MINUTE, COALESCE(cp.InMin,  6*60 + 56), CAST(ds.WorkDate AS datetime2)),
    DATEADD(MINUTE, COALESCE(cp.OutMin, 17*60 + 3), CAST(ds.WorkDate AS datetime2)),
    COALESCE(cp.ActualHours, 8.00),
    N'manual',
    N'confirmed',
    COALESCE(cp.Note, N'Chấm công đầy đủ đúng giờ tháng 10/2026'),
    @HrStaffUserId,
    DATEADD(DAY, 1, CAST(ds.WorkDate AS datetime2)),
    DATEADD(HOUR, 18, CAST(ds.WorkDate AS datetime2)),
    @Cs1FacId,
    COALESCE(cp.LateMin, 0),
    COALESCE(cp.EarlyMin, 0)
FROM @DoctorScheduleDays ds
LEFT JOIN @CustomPunch cp ON cp.StaffCode = ds.StaffCode AND cp.WorkDate = ds.WorkDate
LEFT JOIN @LeavePlan lp_full
    ON lp_full.StaffCode = ds.StaffCode
   AND lp_full.Status = N'approved'
   AND lp_full.HalfSession = N'full'
   AND ds.WorkDate BETWEEN lp_full.StartDate AND lp_full.EndDate
WHERE lp_full.StaffCode IS NULL;

-- 5.5. Đơn xin phép đi muộn / về sớm tháng 10/2026 (attendance_excuse_requests)
INSERT INTO dbo.attendance_excuse_requests (
    excuse_id, staff_id, department_id, facility_id, excuse_date, excuse_type, shift_session,
    reason, proof_image_url, status, reviewed_by, reviewed_at, review_note, created_at, updated_at
)
VALUES
-- BS-01: Đơn hợp lệ miễn phạt ngày 10/10
(NEWID(), @Bs01StaffId, @DeptKkb, @Cs1FacId, '2026-10-10', N'late',  N'morning',
 N'Kẹt xe nghiêm trọng tại ngã tư Phố Nối, xin đi muộn 18 phút.',
 N'/api/files/excuse_demo_oct2026.png', N'recorded', NULL, NULL, NULL,
 '2026-10-10T07:10:00', '2026-10-10T07:10:00'),

-- BS-02: 1 đơn hợp lệ (07/10) + 1 đơn bị kế toán hậu kiểm vô hiệu hóa (24/10)
(NEWID(), @Bs02StaffId, @DeptKkb, @Cs1FacId, '2026-10-07', N'late',  N'morning',
 N'Xe máy bị thủng lốp trên đường đi làm, đã gửi ảnh tại tiệm sửa xe.',
 N'/api/files/excuse_demo_oct2026.png', N'recorded', NULL, NULL, NULL,
 '2026-10-07T07:15:00', '2026-10-07T07:15:00'),

(NEWID(), @Bs02StaffId, @DeptKkb, @Cs1FacId, '2026-10-24', N'late',  N'morning',
 N'Xin đi muộn 25 phút do bận việc cá nhân buổi sáng.',
 N'/api/files/excuse_demo_oct2026.png', N'invalidated', @AccUserId, '2026-10-25T09:00:00',
 N'Ảnh minh chứng không thể hiện lý do bất khả kháng hợp lệ, giữ nguyên khấu trừ đi muộn.',
 '2026-10-24T07:20:00', '2026-10-25T09:00:00'),

-- BS-03: Đơn hợp lệ ngày 14/10
(NEWID(), @Bs03StaffId, @DeptKkb, @Cs1FacId, '2026-10-14', N'late',  N'morning',
 N'Tắc đường giờ cao điểm tuyến QL5, xin phép vào ca muộn 15 phút.',
 N'/api/files/excuse_demo_oct2026.png', N'recorded', NULL, NULL, NULL,
 '2026-10-14T07:05:00', '2026-10-14T07:05:00'),

-- BS-04: 1 đơn đi muộn (08/10) + 1 đơn về sớm (28/10)
(NEWID(), @Bs04StaffId, @DeptKkb, @Cs1FacId, '2026-10-08', N'late',  N'morning',
 N'Xe buýt bị chậm chuyến do trời mưa lớn, xin đến muộn 14 phút.',
 N'/api/files/excuse_demo_oct2026.png', N'recorded', NULL, NULL, NULL,
 '2026-10-08T07:05:00', '2026-10-08T07:05:00'),

(NEWID(), @Bs04StaffId, @DeptKkb, @Cs1FacId, '2026-10-28', N'early', N'afternoon',
 N'Xin phép về sớm 20 phút để kịp nộp sổ nhật ký thực tập tại trường Đại học Y.',
 N'/api/files/excuse_demo_oct2026.png', N'recorded', NULL, NULL, NULL,
 '2026-10-28T15:30:00', '2026-10-28T15:30:00');

-- 5.6. Chốt bảng công tháng 10/2026 (monthly_timesheets = locked) & mở kỳ tính lương 2026-10
INSERT INTO dbo.monthly_timesheets (timesheet_id, pay_month, status, locked_by, locked_at, created_at, updated_at)
VALUES (NEWID(), N'2026-10', N'locked', @HrStaffUserId, @Now, @Now, @Now);

INSERT INTO dbo.payroll_locks (lock_id, pay_month, status, locked_by, locked_at, created_at)
VALUES (NEWID(), N'2026-10', N'draft', @AccUserId, NULL, @Now);

COMMIT TRANSACTION;
GO
