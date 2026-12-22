/*
====================================================================================================
VNC HRMS - SEED DỮ LIỆU DEMO THÁNG 10/2026 CHO 8 NHÂN VIÊN (CƠ SỞ 1)
Bao gồm:
  1. Lịch làm việc tuần (ScheduleWeeks + ScheduleAssignments, Published = 1)
  2. Đơn nghỉ phép đã duyệt & áp dụng (leave_requests + staff_annual_leave_ledgers)
  3. Chấm công đã xác nhận (attendance_records) khớp lịch làm & loại trừ ngày/buổi nghỉ phép
  4. 8 Phiếu thủ thuật (manual, machine_optional không gắn máy, machine_required gắn máy có sẵn)
     kèm procedure_assignments, procedure_execution_sessions và audit_logs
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

-- Kiểm tra tránh chạy trùng
IF EXISTS (SELECT 1 FROM dbo.procedure_slips WHERE slip_number = N'TT-20261005-001')
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50001, N'Dữ liệu demo tháng 10/2026 (TT-20261005-001) đã tồn tại. Dừng script để tránh trùng lặp.', 1;
END;

-- ================================================================================================
-- 0. TRA CỨU CÁC ID CƠ SỞ, PHÒNG BAN, NHÂN SỰ, NGƯỜI DUYỆT
-- ================================================================================================
DECLARE @Cs1FacId uniqueidentifier = (SELECT TOP 1 Id FROM dbo.ScheduleFacilities WHERE Name = N'Cơ sở 1' AND Status = N'active');
IF @Cs1FacId IS NULL
    THROW 50002, N'Không tìm thấy Cơ sở 1 trong dbo.ScheduleFacilities.', 1;

DECLARE @AccountantUserId uniqueidentifier = (SELECT TOP 1 user_id FROM dbo.users WHERE username = N'luugialinh@gmail.com' OR role = N'accountant' ORDER BY CASE WHEN username = N'luugialinh@gmail.com' THEN 0 ELSE 1 END);
DECLARE @HrStaffUserId    uniqueidentifier = (SELECT TOP 1 user_id FROM dbo.users WHERE username = N'vudinhtho@gmail.com' OR role = N'hr_staff' ORDER BY CASE WHEN username = N'vudinhtho@gmail.com' THEN 0 ELSE 1 END);
DECLARE @HrManagerUserId  uniqueidentifier = (SELECT TOP 1 user_id FROM dbo.users WHERE username = N'nguyenvanbinh@gmail.com' OR role = N'hr_manager' ORDER BY CASE WHEN username = N'nguyenvanbinh@gmail.com' THEN 0 ELSE 1 END);
DECLARE @DeptHeadUserId   uniqueidentifier = (SELECT TOP 1 u.user_id FROM dbo.staff s JOIN dbo.users u ON u.user_id = s.user_id WHERE s.staff_code = N'0002');
DECLARE @AccountantUsername nvarchar(100)  = (SELECT username FROM dbo.users WHERE user_id = @AccountantUserId);

DECLARE @TargetStaff TABLE (
    staff_code nvarchar(20) PRIMARY KEY,
    staff_id uniqueidentifier NOT NULL,
    user_id uniqueidentifier NOT NULL,
    username nvarchar(100) NOT NULL,
    department_id uniqueidentifier NOT NULL,
    dept_code nvarchar(50) NOT NULL,
    coverage_id uniqueidentifier NOT NULL
);

INSERT INTO @TargetStaff (staff_code, staff_id, user_id, username, department_id, dept_code, coverage_id)
SELECT s.staff_code, s.staff_id, s.user_id, u.username, s.department_id, d.dept_code, cov.Id
FROM dbo.staff s
JOIN dbo.users u ON u.user_id = s.user_id
JOIN dbo.departments d ON d.department_id = s.department_id
JOIN dbo.ScheduleCoverage cov ON cov.DepartmentId = s.department_id AND cov.FacilityId = @Cs1FacId
WHERE s.staff_code IN (N'0002', N'0003', N'0022', N'0006', N'0018', N'0026', N'0012', N'0007')
  AND s.status = N'active';

IF (SELECT COUNT(*) FROM @TargetStaff) <> 8
    THROW 50003, N'Không tìm đủ 8 nhân viên mục tiêu hoặc thiếu ScheduleCoverage tại Cơ sở 1.', 1;

-- ================================================================================================
-- 1. ĐƠN NGHỈ PHÉP ĐÃ DUYỆT (leave_requests) + SỔ PHÉP NĂM 2026 (staff_annual_leave_ledgers)
-- ================================================================================================
DECLARE @RuleAnnual       uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE leave_type_code = N'annual' AND sub_code = N'annual_standard' AND is_active = 1);
DECLARE @RulePersonalPaid uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE leave_type_code = N'personal_paid' AND sub_code = N'cme_training' AND is_active = 1);
DECLARE @RuleSick         uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE leave_type_code = N'sick' AND sub_code = N'sick_self' AND is_active = 1);
DECLARE @RuleUnpaid       uniqueidentifier = (SELECT TOP 1 rule_id FROM dbo.leave_policy_rules WHERE leave_type_code = N'unpaid' AND sub_code = N'unpaid_agreed' AND is_active = 1);

-- Khởi tạo sổ phép năm 2026 nếu chưa có cho 8 nhân viên
INSERT INTO dbo.staff_annual_leave_ledgers (
    ledger_id, staff_id, [year], hazard_level_override, carry_over_days, manual_adjustment_days, note, updated_by, created_at, updated_at
)
SELECT
    NEWID(), t.staff_id, 2026, NULL, 0.0, 0.0, N'Khởi tạo sổ phép năm 2026 (seed tháng 10/2026)', @HrManagerUserId, SYSUTCDATETIME(), SYSUTCDATETIME()
FROM @TargetStaff t
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.staff_annual_leave_ledgers l WHERE l.staff_id = t.staff_id AND l.[year] = 2026
);

-- Bảng tạm định nghĩa 5 đơn nghỉ phép đã duyệt trong tháng 10/2026
DECLARE @LeavePlan TABLE (
    staff_code nvarchar(20) NOT NULL,
    leave_type nvarchar(30) NOT NULL,
    policy_rule_id uniqueidentifier NULL,
    policy_sub_code nvarchar(60) NULL,
    half_day_session nvarchar(20) NOT NULL,
    payer_type_snapshot nvarchar(30) NOT NULL,
    start_date date NOT NULL,
    end_date date NOT NULL,
    total_days decimal(4,1) NOT NULL,
    reason nvarchar(300) NOT NULL,
    approved_by uniqueidentifier NOT NULL
);

INSERT INTO @LeavePlan VALUES
(N'0003', N'annual',        @RuleAnnual,       N'annual_standard', N'full',    N'employer',         '2026-10-08', '2026-10-09', 2.0, N'Nghỉ phép năm giải quyết việc gia đình',       @DeptHeadUserId),
(N'0006', N'annual',        @RuleAnnual,       N'annual_standard', N'morning', N'employer',         '2026-10-14', '2026-10-14', 0.5, N'Nghỉ phép năm buổi sáng đưa con đi khám',      @HrManagerUserId),
(N'0022', N'personal_paid', @RulePersonalPaid, N'cme_training',    N'full',    N'employer',         '2026-10-15', '2026-10-15', 1.0, N'Tham dự hội thảo đào tạo CME chuyên ngành',    @DeptHeadUserId),
(N'0018', N'sick',          @RuleSick,         N'sick_self',       N'full',    N'social_insurance', '2026-10-20', '2026-10-21', 2.0, N'Nghỉ ốm đau có giấy xác nhận khám bệnh',       @HrManagerUserId),
(N'0012', N'unpaid',        @RuleUnpaid,       N'unpaid_agreed',   N'full',    N'unpaid',           '2026-10-27', '2026-10-27', 1.0, N'Nghỉ không lương theo thỏa thuận cá nhân',     @HrManagerUserId);

INSERT INTO dbo.leave_requests (
    request_id, staff_id, department_id, leave_type, policy_rule_id, policy_sub_code,
    half_day_session, event_date, payer_type_snapshot, start_date, end_date, total_days,
    reason, attachment_url, status, approved_by, approved_at, rejected_reason, created_at, updated_at
)
SELECT
    NEWID(), t.staff_id, t.department_id, lp.leave_type, lp.policy_rule_id, lp.policy_sub_code,
    lp.half_day_session, NULL, lp.payer_type_snapshot, lp.start_date, lp.end_date, lp.total_days,
    lp.reason, NULL, N'approved', lp.approved_by, DATEADD(HOUR, -12, CAST(lp.start_date AS datetime2)),
    NULL, DATEADD(DAY, -2, CAST(lp.start_date AS datetime2)), DATEADD(HOUR, -12, CAST(lp.start_date AS datetime2))
FROM @LeavePlan lp
JOIN @TargetStaff t ON t.staff_code = lp.staff_code;

-- ================================================================================================
-- 2. LỊCH LÀM VIỆC TUẦN (ScheduleWeeks + ScheduleAssignments) THÁNG 10/2026
-- ================================================================================================
DECLARE @Mondays TABLE (Monday date PRIMARY KEY);
INSERT INTO @Mondays (Monday) VALUES
('2026-09-28'), ('2026-10-05'), ('2026-10-12'), ('2026-10-19'), ('2026-10-26');

-- Tạo ScheduleWeeks (Published = 1) cho 4 phòng ban x 5 tuần
INSERT INTO dbo.ScheduleWeeks (Id, DepartmentId, Monday, Published, PublishedSnapshot)
SELECT NEWID(), d.department_id, m.Monday, 1, NULL
FROM (SELECT DISTINCT department_id FROM @TargetStaff) d
CROSS JOIN @Mondays m
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ScheduleWeeks w WHERE w.DepartmentId = d.department_id AND w.Monday = m.Monday
);

-- Sinh danh sách ngày Thứ 2 - Thứ 6 trong tháng 10/2026 (22 ngày công chuẩn)
DECLARE @OctWorkDays TABLE (work_date date PRIMARY KEY, week_monday date NOT NULL);
DECLARE @d date = '2026-10-01';
WHILE @d <= '2026-10-31'
BEGIN
    -- DATEDIFF(DAY, '2026-09-28', @d) % 7: 0=Mon, 1=Tue, 2=Wed, 3=Thu, 4=Fri, 5=Sat, 6=Sun
    DECLARE @dow int = DATEDIFF(DAY, '2026-09-28', @d) % 7;
    IF @dow BETWEEN 0 AND 4
    BEGIN
        INSERT INTO @OctWorkDays (work_date, week_monday)
        VALUES (@d, DATEADD(DAY, -@dow, @d));
    END
    SET @d = DATEADD(DAY, 1, @d);
END;

-- Phân ca sáng (morning) và chiều (afternoon), loại trừ ngày/buổi đã duyệt nghỉ phép
DECLARE @Shifts TABLE (ShiftName nvarchar(20) PRIMARY KEY);
INSERT INTO @Shifts VALUES (N'morning'), (N'afternoon');

INSERT INTO dbo.ScheduleAssignments (
    Id, WeekId, StaffId, CoverageId, [Date], Shift, Cancelled, Reason,
    TransferConsent, PatientConfirmed, PatientEvidence, ConfirmedBy, ConfirmedAt
)
SELECT
    NEWID(), w.Id, t.staff_id, t.coverage_id, wd.work_date, sh.ShiftName, 0, N'',
    NULL, 0, NULL, @DeptHeadUserId, DATEADD(DAY, -3, CAST(wd.week_monday AS datetime2))
FROM @TargetStaff t
CROSS JOIN @OctWorkDays wd
CROSS JOIN @Shifts sh
JOIN dbo.ScheduleWeeks w ON w.DepartmentId = t.department_id AND w.Monday = wd.week_monday
WHERE NOT EXISTS (
    SELECT 1 FROM @LeavePlan lp
    WHERE lp.staff_code = t.staff_code
      AND wd.work_date BETWEEN lp.start_date AND lp.end_date
      AND (lp.half_day_session = N'full' OR lp.half_day_session = sh.ShiftName)
);

-- ================================================================================================
-- 3. CHẤM CÔNG THÁNG 10/2026 (attendance_records) KHỚP LỊCH & NGHỈ PHÉP
-- ================================================================================================
INSERT INTO dbo.attendance_records (
    attendance_id, staff_id, staff_code, department_id, import_id, on_call_shift_id,
    work_date, shift_type, check_in, check_out, actual_hours, source, validation_status,
    note, confirmed_by, confirmed_at, created_at, FacilityId
)
SELECT
    NEWID(),
    t.staff_id,
    t.staff_code,
    t.department_id,
    NULL,
    NULL,
    wd.work_date,
    N'main' AS shift_type,
    CASE
        WHEN lp_half.half_day_session = N'morning'
            THEN DATEADD(MINUTE, 13 * 60 + 30, CAST(wd.work_date AS datetime2))
        ELSE DATEADD(MINUTE, 7 * 60 + 55, CAST(wd.work_date AS datetime2))
    END AS check_in,
    CASE
        WHEN lp_half.half_day_session = N'morning'
            THEN DATEADD(MINUTE, 17 * 60 + 30, CAST(wd.work_date AS datetime2))
        WHEN (t.staff_code = N'0007' AND wd.work_date IN ('2026-10-12', '2026-10-23'))
          OR (t.staff_code = N'0026' AND wd.work_date IN ('2026-10-16', '2026-10-19'))
            THEN DATEADD(MINUTE, 18 * 60 + 0, CAST(wd.work_date AS datetime2))
        ELSE DATEADD(MINUTE, 17 * 60 + 0, CAST(wd.work_date AS datetime2))
    END AS check_out,
    CASE
        WHEN lp_half.staff_code IS NOT NULL THEN CAST(4.00 AS decimal(5,2))
        WHEN (t.staff_code = N'0007' AND wd.work_date IN ('2026-10-12', '2026-10-23'))
          OR (t.staff_code = N'0026' AND wd.work_date IN ('2026-10-16', '2026-10-19'))
            THEN CAST(9.00 AS decimal(5,2))
        ELSE CAST(8.00 AS decimal(5,2))
    END AS actual_hours,
    N'manual',
    N'confirmed',
    CASE
        WHEN lp_half.half_day_session = N'morning' THEN N'Nghỉ phép năm buổi sáng, đi làm buổi chiều'
        WHEN (t.staff_code = N'0007' AND wd.work_date IN ('2026-10-12', '2026-10-23'))
          OR (t.staff_code = N'0026' AND wd.work_date IN ('2026-10-16', '2026-10-19'))
            THEN N'Chấm công xác nhận (có hỗ trợ thêm giờ)'
        ELSE N'Chấm công tháng 10/2026'
    END,
    @HrStaffUserId,
    DATEADD(DAY, 1, CAST(wd.work_date AS datetime2)),
    DATEADD(HOUR, 18, CAST(wd.work_date AS datetime2)),
    @Cs1FacId
FROM @TargetStaff t
CROSS JOIN @OctWorkDays wd
LEFT JOIN @LeavePlan lp_full
    ON lp_full.staff_code = t.staff_code
   AND wd.work_date BETWEEN lp_full.start_date AND lp_full.end_date
   AND lp_full.half_day_session = N'full'
LEFT JOIN @LeavePlan lp_half
    ON lp_half.staff_code = t.staff_code
   AND wd.work_date BETWEEN lp_half.start_date AND lp_half.end_date
   AND lp_half.half_day_session <> N'full'
WHERE lp_full.staff_code IS NULL;

-- ================================================================================================
-- 4. PHIẾU THỦ THUẬT THÁNG 10/2026 (KHÔNG MÁY, TÙY CHỌN KHÔNG GẮN MÁY, GẮN MÁY CÓ SẴN)
-- ================================================================================================
DECLARE @SlipPlan TABLE (
    slip_id uniqueidentifier NOT NULL,
    slip_number nvarchar(50) NOT NULL PRIMARY KEY,
    procedure_date date NOT NULL,
    start_time nvarchar(10) NOT NULL,
    end_time nvarchar(10) NOT NULL,
    duration_hours decimal(5,2) NOT NULL,
    duration_minutes int NOT NULL,
    patient_code nvarchar(50) NOT NULL,
    dept_code nvarchar(50) NOT NULL,
    service_code nvarchar(50) NOT NULL,
    machine_code nvarchar(50) NULL,
    creator_code nvarchar(20) NOT NULL,
    performing_code nvarchar(20) NOT NULL,
    assisting_code nvarchar(20) NULL,
    direct_cost decimal(15,2) NOT NULL
);

INSERT INTO @SlipPlan VALUES
(NEWID(), N'TT-20261005-001', '2026-10-05', N'08:30', N'09:00', 0.50, 30, N'BN20261001', N'CS1-D03', N'TT_CAT_CHI',    NULL,          N'0002', N'0003', NULL,    10000.00),
(NEWID(), N'TT-20261007-001', '2026-10-07', N'09:00', N'09:45', 0.75, 45, N'BN20261002', N'CS1-D03', N'TT_BO_BOT',     NULL,          N'0002', N'0022', N'0002', 50000.00),
(NEWID(), N'TT-20261012-001', '2026-10-12', N'14:00', N'14:45', 0.75, 45, N'BN20261003', N'CS1-D03', N'TT_CHICH_APXE', NULL,          N'0002', N'0002', N'0003', 60000.00),
(NEWID(), N'TT-20261013-001', '2026-10-13', N'10:00', N'10:30', 0.50, 30, N'BN20261004', N'CS1-D03', N'TT_KHI_DUNG',   NULL,          N'0003', N'0003', NULL,    15000.00),
(NEWID(), N'TT-20261006-001', '2026-10-06', N'09:00', N'09:30', 0.50, 30, N'BN20261005', N'CDHA',    N'TT_SA_OBUNG',   N'MAY-SA-01',  N'0006', N'0006', NULL,    20000.00),
(NEWID(), N'TT-20261016-001', '2026-10-16', N'14:00', N'14:45', 0.75, 45, N'BN20261006', N'CDHA',    N'TT_SA_DOPPLER', N'MAY-SA-01',  N'0006', N'0006', N'0026', 30000.00),
(NEWID(), N'TT-20261019-001', '2026-10-19', N'08:30', N'09:00', 0.50, 30, N'BN20261007', N'CDHA',    N'TT_XQ_NGUC',    N'MAY-XQ-01',  N'0018', N'0018', N'0026', 20000.00),
(NEWID(), N'TT-20261022-001', '2026-10-22', N'09:30', N'10:15', 0.75, 45, N'BN20261008', N'NOI_SOI', N'TT_NS_DADAY',   N'MAY-NS-01',  N'0012', N'0012', NULL,   200000.00);

-- Chèn procedure_slips
INSERT INTO dbo.procedure_slips (
    slip_id, service_id, department_id, assigned_machine_id, slip_number, procedure_date,
    patient_code, charged_amount, direct_cost, is_after_hours, duration_hours,
    indicating_staff_id, status, recorded_by, verified_by, verified_at, rejected_reason, created_at
)
SELECT
    sp.slip_id,
    ps.service_id,
    d.department_id,
    pm.machine_id,
    sp.slip_number,
    sp.procedure_date,
    sp.patient_code,
    ISNULL(ps.base_price, 200000.00),
    sp.direct_cost,
    0,
    sp.duration_hours,
    creator.staff_id,
    N'completed',
    creator.user_id,
    @AccountantUserId,
    DATEADD(HOUR, 8, CAST(sp.procedure_date AS datetime2)),
    NULL,
    DATEADD(MINUTE, 7 * 60 + 45, CAST(sp.procedure_date AS datetime2))
FROM @SlipPlan sp
JOIN dbo.procedure_services ps ON ps.service_code = sp.service_code AND (ps.status = N'active' OR ps.status IS NULL)
JOIN dbo.departments d ON d.dept_code = sp.dept_code
JOIN @TargetStaff creator ON creator.staff_code = sp.creator_code
LEFT JOIN dbo.procedure_machines pm ON pm.machine_code = sp.machine_code AND pm.status = N'active';

IF (SELECT COUNT(*) FROM dbo.procedure_slips WHERE slip_number LIKE N'TT-202610%') <> 8
    THROW 50004, N'Không chèn đủ 8 phiếu thủ thuật (kiểm tra mã dịch vụ hoặc mã máy).', 1;

-- Chèn procedure_assignments (người thực hiện chính + phụ tá nếu có) và tính hoa hồng theo commission_rules
;WITH AssignmentInputs AS (
    SELECT sp.slip_id, sp.procedure_date, sp.service_code, sp.direct_cost, sp.performing_code AS staff_code, N'performing' AS role_name
    FROM @SlipPlan sp
    UNION ALL
    SELECT sp.slip_id, sp.procedure_date, sp.service_code, sp.direct_cost, sp.assisting_code AS staff_code, N'assisting' AS role_name
    FROM @SlipPlan sp
    WHERE sp.assisting_code IS NOT NULL
)
INSERT INTO dbo.procedure_assignments (
    assignment_id, slip_id, staff_id, role, rule_id, commission_amount, payslip_id, status
)
SELECT
    NEWID(),
    ai.slip_id,
    st.staff_id,
    ai.role_name,
    best_rule.rule_id,
    CASE
        WHEN best_rule.value_type = N'fixed' THEN best_rule.commission_value
        WHEN best_rule.value_type = N'percent_net' THEN ROUND((ISNULL(ps.base_price, 200000.00) - ai.direct_cost) * best_rule.commission_value / 100.0, 0)
        WHEN best_rule.value_type = N'percent_gross' THEN ROUND(ISNULL(ps.base_price, 200000.00) * best_rule.commission_value / 100.0, 0)
        ELSE ROUND((ISNULL(ps.base_price, 200000.00) - ai.direct_cost) * CASE WHEN ai.role_name = N'performing' THEN 0.10 ELSE 0.04 END, 0)
    END,
    NULL,
    N'completed'
FROM AssignmentInputs ai
JOIN @TargetStaff st ON st.staff_code = ai.staff_code
JOIN dbo.procedure_services ps ON ps.service_code = ai.service_code
OUTER APPLY (
    SELECT TOP 1 cr.rule_id, cr.value_type, cr.commission_value
    FROM dbo.commission_rules cr
    WHERE cr.status = N'active'
      AND cr.role = ai.role_name
      AND cr.effective_from <= ai.procedure_date
      AND (cr.effective_to IS NULL OR cr.effective_to >= ai.procedure_date)
      AND (cr.service_id = ps.service_id OR (cr.service_id IS NULL AND cr.service_category = ps.category))
    ORDER BY CASE WHEN cr.service_id = ps.service_id THEN 0 ELSE 1 END, cr.effective_from DESC
) best_rule;

-- Chèn procedure_execution_sessions cho 4 phiếu có gắn máy
INSERT INTO dbo.procedure_execution_sessions (
    session_id, slip_id, machine_id, operator_staff_id, status,
    started_at, segment_started_at_utc, paused_at,
    accumulated_simulated_seconds, accumulated_paused_seconds,
    ended_at, actual_duration_minutes, actual_start_time_text, actual_end_time_text,
    is_simulated, time_scale, telemetry_summary_json, abort_reason, last_heartbeat_at, created_at
)
SELECT
    NEWID(),
    sp.slip_id,
    pm.machine_id,
    perf.staff_id,
    N'machine_completed',
    DATEADD(MINUTE, CAST(LEFT(sp.start_time, 2) AS int) * 60 + CAST(RIGHT(sp.start_time, 2) AS int), CAST(sp.procedure_date AS datetime2)),
    NULL,
    NULL,
    sp.duration_minutes * 60,
    0,
    DATEADD(MINUTE, CAST(LEFT(sp.end_time, 2) AS int) * 60 + CAST(RIGHT(sp.end_time, 2) AS int), CAST(sp.procedure_date AS datetime2)),
    sp.duration_minutes,
    sp.start_time,
    sp.end_time,
    1,
    1,
    N'{"status":"ok","seeded":true}',
    NULL,
    DATEADD(MINUTE, CAST(LEFT(sp.end_time, 2) AS int) * 60 + CAST(RIGHT(sp.end_time, 2) AS int), CAST(sp.procedure_date AS datetime2)),
    DATEADD(MINUTE, CAST(LEFT(sp.start_time, 2) AS int) * 60 + CAST(RIGHT(sp.start_time, 2) AS int) - 5, CAST(sp.procedure_date AS datetime2))
FROM @SlipPlan sp
JOIN dbo.procedure_machines pm ON pm.machine_code = sp.machine_code
JOIN @TargetStaff perf ON perf.staff_code = sp.performing_code
WHERE sp.machine_code IS NOT NULL;

-- Chèn audit_logs (create, accountant_verify_approve, complete) để UI hiển thị khung giờ & luồng duyệt
INSERT INTO dbo.audit_logs (
    log_id, user_id, username, action, entity_type, entity_id, old_value, new_value,
    created_at, DepartmentId, FacilityId, Module, Result, StaffId, WorkDate
)
SELECT
    NEWID(),
    creator.user_id,
    creator.username,
    N'create',
    N'ProcedureSlip',
    sp.slip_id,
    NULL,
    CONCAT(
        N'{"slipNumber":"', sp.slip_number,
        N'","procedureDate":"', CONVERT(varchar(10), sp.procedure_date, 23),
        N'","patientCode":"', sp.patient_code,
        N'","facilityId":"', CAST(@Cs1FacId AS nvarchar(36)),
        N'","facilityName":"Cơ sở 1","startTime":"', sp.start_time,
        N'","endTime":"', sp.end_time,
        N'","durationHours":', CAST(sp.duration_hours AS nvarchar(20)),
        N',"status":"pending","note":"Tạo mới phiếu thủ thuật và gửi Kế toán xác minh viện phí."}'
    ),
    DATEADD(MINUTE, 7 * 60 + 45, CAST(sp.procedure_date AS datetime2)),
    creator.department_id,
    @Cs1FacId,
    N'Payroll',
    N'Success',
    creator.staff_id,
    sp.procedure_date
FROM @SlipPlan sp
JOIN @TargetStaff creator ON creator.staff_code = sp.creator_code;

INSERT INTO dbo.audit_logs (
    log_id, user_id, username, action, entity_type, entity_id, old_value, new_value,
    created_at, DepartmentId, FacilityId, Module, Result, StaffId, WorkDate
)
SELECT
    NEWID(),
    @AccountantUserId,
    @AccountantUsername,
    N'accountant_verify_approve',
    N'ProcedureSlip',
    sp.slip_id,
    NULL,
    CONCAT(
        N'{"status":"verified","verifiedBy":"', CAST(@AccountantUserId AS nvarchar(36)),
        N'","note":"Kế toán đã đối soát viện phí và xác minh hoa hồng hợp lệ (Chuyển Bác sĩ thực hiện)."}'
    ),
    DATEADD(HOUR, 8, CAST(sp.procedure_date AS datetime2)),
    perf.department_id,
    @Cs1FacId,
    N'Payroll',
    N'Success',
    perf.staff_id,
    sp.procedure_date
FROM @SlipPlan sp
JOIN @TargetStaff perf ON perf.staff_code = sp.performing_code;

INSERT INTO dbo.audit_logs (
    log_id, user_id, username, action, entity_type, entity_id, old_value, new_value,
    created_at, DepartmentId, FacilityId, Module, Result, StaffId, WorkDate
)
SELECT
    NEWID(),
    perf.user_id,
    perf.username,
    N'complete',
    N'ProcedureSlip',
    sp.slip_id,
    NULL,
    CONCAT(
        N'{"status":"completed","actualStartTime":"', sp.start_time,
        N'","actualEndTime":"', sp.end_time,
        N'","note":"Bác sĩ đã hoàn thành ca thủ thuật theo đúng quy trình."}'
    ),
    DATEADD(MINUTE, CAST(LEFT(sp.end_time, 2) AS int) * 60 + CAST(RIGHT(sp.end_time, 2) AS int) + 5, CAST(sp.procedure_date AS datetime2)),
    perf.department_id,
    @Cs1FacId,
    N'Payroll',
    N'Success',
    perf.staff_id,
    sp.procedure_date
FROM @SlipPlan sp
JOIN @TargetStaff perf ON perf.staff_code = sp.performing_code;

COMMIT TRANSACTION;
PRINT N'Seed dữ liệu tháng 10/2026 thành công!';
GO
