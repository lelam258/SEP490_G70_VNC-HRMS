SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
BEGIN TRANSACTION;

DECLARE @DeptId uniqueidentifier = 'D5E50AB5-074C-4950-A819-C745D7F14218';
DECLARE @CovCs1 uniqueidentifier = 'A8D457AC-DFD1-46FA-84DE-DC950ADAF5D6';
DECLARE @CovCs2 uniqueidentifier = 'B3F63532-2DEF-49F0-AFE2-C44DED197C30';
DECLARE @FacCs1 uniqueidentifier = '11111111-1111-4111-8111-111111111111';
DECLARE @FacCs2 uniqueidentifier = '22222222-2222-4222-8222-222222222222';

DECLARE @KhuongStaffId uniqueidentifier = '5898FBC7-4F27-4527-9D6F-D80CE6B1A5FC';
DECLARE @KhuongUserId  uniqueidentifier = '8C549546-E26E-4AAC-B39E-0438A90F6175';
DECLARE @MaiStaffId    uniqueidentifier = '0CB5EAB6-8AD2-4E97-84C6-339A698279E7';
DECLARE @MaiUserId     uniqueidentifier = 'DA0089BF-3C45-412E-A4DA-E6C4CF646C0D';
DECLARE @PhuStaffId    uniqueidentifier = '5B3391A6-373E-472F-BEE0-18FF742400BC';
DECLARE @HoanStaffId   uniqueidentifier = '09A58A59-4584-413C-8707-611A75E24830';
DECLARE @ThinhStaffId  uniqueidentifier = 'C944B2C1-86E4-48B1-94F2-26D376A45ADB';

-- ============================================================================
-- 1. LICH LAM VIEC TUAN NAY (2026-12-21 .. 2026-12-27) - Published = 1
-- ============================================================================
DECLARE @WeekId uniqueidentifier;
SELECT @WeekId = Id FROM ScheduleWeeks WHERE DepartmentId = @DeptId AND Monday = '2026-12-21';

IF @WeekId IS NULL
BEGIN
    SET @WeekId = NEWID();
    INSERT INTO ScheduleWeeks (Id, DepartmentId, Monday, Published, PublishedSnapshot)
    VALUES (@WeekId, @DeptId, '2026-12-21', 1, NULL);
END
ELSE
BEGIN
    UPDATE ScheduleWeeks SET Published = 1 WHERE Id = @WeekId;
END

DECLARE @Assign TABLE (
    StaffId uniqueidentifier,
    CoverageId uniqueidentifier,
    WorkDate date,
    Shift nvarchar(32),
    Reason nvarchar(200)
);

-- BS Le Duy Khuong (T2 -> T7)
INSERT INTO @Assign VALUES
(@KhuongStaffId, @CovCs1, '2026-12-21', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs1, '2026-12-21', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs1, '2026-12-22', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs1, '2026-12-22', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs1, '2026-12-22', 'evening',   N'Trực tối phòng khám CS1'),
(@KhuongStaffId, @CovCs1, '2026-12-23', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs1, '2026-12-23', 'noon',      N'Trực trưa phòng khám CS1'),
(@KhuongStaffId, @CovCs1, '2026-12-23', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs2, '2026-12-24', 'morning',   N'Khám chuyên khoa tại CS2'),
(@KhuongStaffId, @CovCs2, '2026-12-24', 'afternoon', N'Khám chuyên khoa tại CS2'),
(@KhuongStaffId, @CovCs1, '2026-12-25', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs1, '2026-12-25', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@KhuongStaffId, @CovCs1, '2026-12-25', 'evening',   N'Trực tối phòng khám CS1'),
(@KhuongStaffId, @CovCs1, '2026-12-26', 'morning',   N'Khám sáng Thứ Bảy CS1');

-- BS Le Ngoc Mai (Truong khoa)
INSERT INTO @Assign VALUES
(@MaiStaffId, @CovCs1, '2026-12-21', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-21', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-22', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-22', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-23', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-23', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-24', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-24', 'noon',      N'Trực trưa CS1'),
(@MaiStaffId, @CovCs1, '2026-12-24', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-25', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@MaiStaffId, @CovCs1, '2026-12-25', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026');

-- BS Do Tan Phu
INSERT INTO @Assign VALUES
(@PhuStaffId, @CovCs1, '2026-12-21', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@PhuStaffId, @CovCs1, '2026-12-21', 'noon',      N'Trực trưa CS1'),
(@PhuStaffId, @CovCs1, '2026-12-21', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@PhuStaffId, @CovCs2, '2026-12-22', 'morning',   N'Lịch làm việc CS2'),
(@PhuStaffId, @CovCs2, '2026-12-22', 'afternoon', N'Lịch làm việc CS2'),
(@PhuStaffId, @CovCs1, '2026-12-23', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@PhuStaffId, @CovCs1, '2026-12-23', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@PhuStaffId, @CovCs1, '2026-12-24', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@PhuStaffId, @CovCs1, '2026-12-24', 'evening',   N'Trực tối CS1'),
(@PhuStaffId, @CovCs1, '2026-12-26', 'morning',   N'Khám sáng Thứ Bảy CS1');

-- BS Tran Huu Hoan
INSERT INTO @Assign VALUES
(@HoanStaffId, @CovCs2, '2026-12-21', 'morning',   N'Lịch làm việc CS2'),
(@HoanStaffId, @CovCs2, '2026-12-21', 'afternoon', N'Lịch làm việc CS2'),
(@HoanStaffId, @CovCs1, '2026-12-22', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@HoanStaffId, @CovCs1, '2026-12-22', 'noon',      N'Trực trưa CS1'),
(@HoanStaffId, @CovCs1, '2026-12-22', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@HoanStaffId, @CovCs2, '2026-12-23', 'morning',   N'Lịch làm việc CS2'),
(@HoanStaffId, @CovCs2, '2026-12-23', 'evening',   N'Trực tối CS2'),
(@HoanStaffId, @CovCs1, '2026-12-25', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@HoanStaffId, @CovCs1, '2026-12-25', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026');

-- BS Nguyen Van Thinh
INSERT INTO @Assign VALUES
(@ThinhStaffId, @CovCs1, '2026-12-21', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@ThinhStaffId, @CovCs1, '2026-12-21', 'evening',   N'Trực tối CS1'),
(@ThinhStaffId, @CovCs2, '2026-12-22', 'morning',   N'Lịch làm việc CS2'),
(@ThinhStaffId, @CovCs2, '2026-12-22', 'afternoon', N'Lịch làm việc CS2'),
(@ThinhStaffId, @CovCs1, '2026-12-24', 'morning',   N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@ThinhStaffId, @CovCs1, '2026-12-24', 'afternoon', N'Lịch làm việc tuần 21/12 - 27/12/2026'),
(@ThinhStaffId, @CovCs2, '2026-12-25', 'morning',   N'Lịch làm việc CS2'),
(@ThinhStaffId, @CovCs2, '2026-12-25', 'noon',      N'Trực trưa CS2'),
(@ThinhStaffId, @CovCs1, '2026-12-26', 'afternoon', N'Khám chiều Thứ Bảy CS1');

INSERT INTO ScheduleAssignments (Id, WeekId, StaffId, CoverageId, [Date], Shift, Cancelled, Reason, PatientConfirmed)
SELECT NEWID(), @WeekId, a.StaffId, a.CoverageId, a.WorkDate, a.Shift, 0, a.Reason, 0
FROM @Assign a
WHERE NOT EXISTS (
    SELECT 1 FROM ScheduleAssignments sa
    WHERE sa.WeekId = @WeekId AND sa.StaffId = a.StaffId AND sa.[Date] = a.WorkDate AND sa.Shift = a.Shift
);

-- ============================================================================
-- 2. LICH TRUC THANG 10/2026 CHO BS LE DUY KHUONG (confirmed)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM on_call_shifts WHERE staff_id = @KhuongStaffId AND shift_date = '2026-10-08' AND shift_category = 'evening')
INSERT INTO on_call_shifts (shift_id, staff_id, department_id, shift_date, shift_category, shift_start, shift_end, recorded_by, confirmed_by, confirmed_at, status, note, created_at, FacilityId, UpdatedAt)
VALUES (NEWID(), @KhuongStaffId, @DeptId, '2026-10-08', 'evening', '2026-10-08 17:00:00', '2026-10-08 19:00:00', @MaiUserId, @MaiUserId, '2026-10-09 08:30:00', 'confirmed', N'Trực tối phòng khám CS1 - BS Lê Duy Khương', '2026-10-08 19:05:00', @FacCs1, '2026-10-09 08:30:00');

IF NOT EXISTS (SELECT 1 FROM on_call_shifts WHERE staff_id = @KhuongStaffId AND shift_date = '2026-10-15' AND shift_category = 'noon')
INSERT INTO on_call_shifts (shift_id, staff_id, department_id, shift_date, shift_category, shift_start, shift_end, recorded_by, confirmed_by, confirmed_at, status, note, created_at, FacilityId, UpdatedAt)
VALUES (NEWID(), @KhuongStaffId, @DeptId, '2026-10-15', 'noon', '2026-10-15 11:45:00', '2026-10-15 13:30:00', @MaiUserId, @MaiUserId, '2026-10-16 08:15:00', 'confirmed', N'Trực trưa tiếp nhận bệnh nhân CS1 - BS Lê Duy Khương', '2026-10-15 13:35:00', @FacCs1, '2026-10-16 08:15:00');

IF NOT EXISTS (SELECT 1 FROM on_call_shifts WHERE staff_id = @KhuongStaffId AND shift_date = '2026-10-22' AND shift_category = 'evening')
INSERT INTO on_call_shifts (shift_id, staff_id, department_id, shift_date, shift_category, shift_start, shift_end, recorded_by, confirmed_by, confirmed_at, status, note, created_at, FacilityId, UpdatedAt)
VALUES (NEWID(), @KhuongStaffId, @DeptId, '2026-10-22', 'evening', '2026-10-22 17:00:00', '2026-10-22 19:00:00', @MaiUserId, @MaiUserId, '2026-10-23 08:20:00', 'confirmed', N'Trực tối phòng khám CS2 - BS Lê Duy Khương', '2026-10-22 19:10:00', @FacCs2, '2026-10-23 08:20:00');

-- ============================================================================
-- 3. PHIEU THU THUAT THANG 10/2026 CHO BS LE DUY KHUONG (completed)
-- ============================================================================
DECLARE @Slips TABLE (
    SlipNumber nvarchar(50),
    ServiceId uniqueidentifier,
    ProcDate date,
    PatientCode nvarchar(50),
    Charged decimal(18,2),
    DirectCost decimal(18,2),
    DurationHours decimal(5,2),
    Commission decimal(18,2)
);

INSERT INTO @Slips VALUES
('TT-20261006-K01', 'B3003EAC-921E-4788-88EA-0AE6BB3B1B16', '2026-10-06', 'BN20261011', 600000.00, 80000.00, 0.75, 60000.00),
('TT-20261012-K02', 'CA6DC567-DF64-4C50-9286-0D793BA49713', '2026-10-12', 'BN20261018', 250000.00, 30000.00, 0.50, 25000.00),
('TT-20261019-K03', 'AEBC2C88-3EB4-44BC-9028-17F2993F0A35', '2026-10-19', 'BN20261024', 250000.00, 35000.00, 0.50, 25000.00),
('TT-20261026-K04', '33C15FA5-F36C-4684-8A68-23B68232A769', '2026-10-26', 'BN20261031', 400000.00, 50000.00, 0.50, 40000.00);

DECLARE @SlipNum nvarchar(50), @SvcId uniqueidentifier, @PDate date, @PCode nvarchar(50),
        @Charged decimal(18,2), @Cost decimal(18,2), @Dur decimal(5,2), @Comm decimal(18,2),
        @NewSlipId uniqueidentifier;

DECLARE cur CURSOR FOR SELECT SlipNumber, ServiceId, ProcDate, PatientCode, Charged, DirectCost, DurationHours, Commission FROM @Slips;
OPEN cur;
FETCH NEXT FROM cur INTO @SlipNum, @SvcId, @PDate, @PCode, @Charged, @Cost, @Dur, @Comm;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF NOT EXISTS (SELECT 1 FROM procedure_slips WHERE slip_number = @SlipNum)
    BEGIN
        SET @NewSlipId = NEWID();
        INSERT INTO procedure_slips (slip_id, service_id, department_id, slip_number, procedure_date, patient_code, status, recorded_by, verified_by, verified_at, created_at, charged_amount, direct_cost, duration_hours, indicating_staff_id, is_after_hours)
        VALUES (@NewSlipId, @SvcId, @DeptId, @SlipNum, @PDate, @PCode, 'completed', @KhuongUserId, @MaiUserId, DATEADD(HOUR, 10, CAST(@PDate AS datetime2)), DATEADD(HOUR, 9, CAST(@PDate AS datetime2)), @Charged, @Cost, @Dur, @KhuongStaffId, 0);

        INSERT INTO procedure_assignments (assignment_id, slip_id, staff_id, role, rule_id, commission_amount, payslip_id, status)
        VALUES (NEWID(), @NewSlipId, @KhuongStaffId, 'performing', NULL, @Comm, NULL, 'completed');
    END
    FETCH NEXT FROM cur INTO @SlipNum, @SvcId, @PDate, @PCode, @Charged, @Cost, @Dur, @Comm;
END
CLOSE cur;
DEALLOCATE cur;

COMMIT TRANSACTION;

SELECT 'ScheduleAssignments_ThisWeek' AS Item, COUNT(*) AS Cnt FROM ScheduleAssignments WHERE [Date] BETWEEN '2026-12-21' AND '2026-12-27'
UNION ALL
SELECT 'OnCall_Oct2026_Khuong', COUNT(*) FROM on_call_shifts WHERE staff_id = @KhuongStaffId AND FORMAT(shift_date,'yyyy-MM') = '2026-10'
UNION ALL
SELECT 'Procedures_Oct2026_Khuong', COUNT(*) FROM procedure_slips WHERE indicating_staff_id = @KhuongStaffId AND FORMAT(procedure_date,'yyyy-MM') = '2026-10';
