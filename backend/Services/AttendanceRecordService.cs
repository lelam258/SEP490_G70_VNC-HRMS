using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Attendance;
using Vnc.HRMS.Models;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Services.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Services;

public sealed class AttendanceRecordService(
    AppDbContext db,
    AttendanceAccess access,
    AttendanceImportService imports,
    IAuditLogHelper? audit = null,
    ILaborPolicyService? policyService = null)
{
    public async Task<object> Options(ClaimsPrincipal user, CancellationToken ct)
    {
        var scope = await access.StaffScope(user, ct, user.IsInRole("accountant"));
        var staff = await scope.OrderBy(x => x.FullName).Select(x => new {
            id = x.StaffId, code = x.StaffCode, name = x.FullName,
            x.DepartmentId, x.Status, x.DateJoined, x.DateLeft, x.DeviceEnrollId
        }).ToArrayAsync(ct);
        var departmentIds = staff.Where(x => x.DepartmentId.HasValue).Select(x => x.DepartmentId!.Value).Distinct().ToArray();
        return new {
            staff,
            departments = await db.Departments.AsNoTracking().Where(x => departmentIds.Contains(x.DepartmentId)).Select(x => new { id = x.DepartmentId, x.Name, x.Status }).ToArrayAsync(ct),
            facilities = await db.ScheduleFacilities.AsNoTracking().OrderBy(x => x.Name).ToArrayAsync(ct),
            serverNow = access.Now
        };
    }

    private async Task<IQueryable<AttendanceRecord>> Scope(ClaimsPrincipal user, CancellationToken ct)
    {
        var staff = await access.StaffScope(user, ct);
        if (user.IsInRole("department_head")) {
            var department = await access.Department(user, ct);
            return db.AttendanceRecords.AsNoTracking().Where(x => department.HasValue && (x.DepartmentId == department
                || (x.DepartmentId == null && staff.Any(s => s.StaffId == x.StaffId))));
        }
        return db.AttendanceRecords.AsNoTracking().Where(x => staff.Any(s => s.StaffId == x.StaffId));
    }

    private IQueryable<AttendanceItem> Items(IQueryable<AttendanceRecord> records)
        => from record in records join staff in db.Staff on record.StaffId equals staff.StaffId
           join department in db.Departments on record.DepartmentId equals department.DepartmentId into departments
           from department in departments.DefaultIfEmpty()
           join facility in db.ScheduleFacilities on record.FacilityId equals facility.Id into facilities
           from facility in facilities.DefaultIfEmpty()
           select new AttendanceItem(record.AttendanceId, record.StaffId, staff.StaffCode, staff.FullName,
               record.DepartmentId, department == null ? null : department.Name, record.FacilityId, facility == null ? null : facility.Name,
               record.WorkDate, record.ShiftType, record.CheckIn, record.CheckOut, record.ActualHours,
               record.Source, record.ValidationStatus, record.ImportId, record.OnCallShiftId,
               record.LateMinutes, record.EarlyMinutes);

    public async Task<object> List(ClaimsPrincipal user, AttendanceFilter filter, CancellationToken ct)
    {
        var month = string.IsNullOrWhiteSpace(filter.Month) ? access.Today.ToString("yyyy-MM") : filter.Month;
        var (start, end) = AttendanceRules.Month(month);
        var query = (await Scope(user, ct)).Where(x => x.WorkDate >= start && x.WorkDate <= end);
        if (filter.StaffId.HasValue) query = query.Where(x => x.StaffId == filter.StaffId);
        if (filter.DepartmentId.HasValue) query = query.Where(x => x.DepartmentId == filter.DepartmentId);
        if (filter.FacilityId.HasValue) query = query.Where(x => x.FacilityId == filter.FacilityId);
        if (!string.IsNullOrWhiteSpace(filter.Search)) {
            var search = AttendanceRules.Text(filter.Search, "Từ khóa", maximum: 100);
            query = query.Where(x => db.Staff.Any(s => s.StaffId == x.StaffId && (s.StaffCode.Contains(search) || s.FullName.Contains(search))));
        }
        if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(x => x.ValidationStatus == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Source)) query = query.Where(x => x.Source == filter.Source);
        var total = await query.CountAsync(ct);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var page = Math.Clamp(filter.Page, 1, Math.Max(1, (total + pageSize - 1) / pageSize));
        return new {
            total, page, pageSize, month, lockedReason = await access.LockReason(month!, ct),
            counts = new {
                confirmed = await query.CountAsync(x => x.ValidationStatus == "confirmed", ct),
                flagged = await query.CountAsync(x => x.ValidationStatus == "flagged", ct),
                reconciled = await query.CountAsync(x => x.ValidationStatus == "reconciled", ct),
                pending = await query.CountAsync(x => x.ValidationStatus == "pending" || x.ValidationStatus == "imported", ct),
                unconfirmed = await query.CountAsync(x => x.ValidationStatus != "confirmed", ct)
            },
            items = await Items(query.OrderByDescending(x => x.WorkDate).ThenBy(x => x.AttendanceId).Skip((page - 1) * pageSize).Take(pageSize)).ToArrayAsync(ct)
        };
    }

    public async Task<object> Detail(ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var scoped = (await Scope(user, ct)).Where(x => x.AttendanceId == id);
        var record = await scoped.SingleOrDefaultAsync(ct);
        if (record is null) {
            if (await db.AttendanceRecords.AnyAsync(x => x.AttendanceId == id, ct)) throw new AppException(403, "Bạn không có quyền xem bản ghi này.");
            throw new AppException(404, "Không tìm thấy bản ghi chấm công.");
        }
        var item = await Items(scoped).SingleAsync(ct);
        var batch = record.ImportId.HasValue ? await db.AttendanceImports.AsNoTracking().Where(x => x.ImportId == record.ImportId)
            .Select(x => new { id = x.ImportId, x.FileName, x.ImportDate, x.DeviceSource }).SingleOrDefaultAsync(ct) : null;
        var importRowEntity = await db.AttendanceImportRows.AsNoTracking()
            .Where(x => x.AttendanceId == record.AttendanceId
                || (record.ImportId.HasValue && x.ImportId == record.ImportId && x.StaffId == record.StaffId && x.WorkDate == record.WorkDate && x.ShiftType == record.ShiftType))
            .OrderByDescending(x => x.AttendanceId == record.AttendanceId)
            .FirstOrDefaultAsync(ct);
        var actorIds = new[] { record.ConfirmedBy, record.ReconciledBy }.Where(x => x.HasValue).Select(x => x!.Value).ToArray();
        var actors = await db.Users.AsNoTracking().Where(x => actorIds.Contains(x.UserId)).Select(x => new { id = x.UserId, name = x.FullName ?? x.Username }).ToArrayAsync(ct);
        var facilities = await db.ScheduleFacilities.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var plans = (await imports.PublishedPlans(record.WorkDate, record.WorkDate, ct)).Where(x => x.StaffId == record.StaffId).ToArray();
        var planIds = plans.Select(x => x.Id).ToArray();
        var liveAssignments = await db.ScheduleAssignments.AsNoTracking().Where(x => planIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var scheduleDetails = plans.Select(x => {
            liveAssignments.TryGetValue(x.Id, out var live);
            var hrs = ScheduleRules.Hours(x.Date, x.Shift);
            return new {
                x.Id, x.FacilityId, facilityName = facilities.GetValueOrDefault(x.FacilityId), x.Date, x.Shift,
                start = hrs.Start.ToString("HH:mm"), end = hrs.End.ToString("HH:mm"),
                patientConfirmed = live?.PatientConfirmed ?? false,
                patientEvidence = live?.PatientEvidence,
                actualEndAt = live?.ActualEndAt,
                endNote = live?.EndNote
            };
        }).ToArray();

        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.StaffId == record.StaffId && x.Status == "approved" && x.StartDate <= record.WorkDate && x.EndDate >= record.WorkDate)
            .Select(x => new { id = x.RequestId, x.LeaveType, x.StartDate, x.EndDate, x.TotalDays, x.Reason, x.Status })
            .ToArrayAsync(ct);

        var onCalls = await db.OnCallShifts.AsNoTracking()
            .Where(x => x.StaffId == record.StaffId && x.ShiftDate == record.WorkDate && x.Status != "cancelled" && x.Status != "rejected")
            .Select(x => new {
                id = x.ShiftId, x.FacilityId, x.ShiftDate, category = x.ShiftCategory, start = x.ShiftStart, end = x.ShiftEnd,
                x.Status, x.Note, x.DeviationReason, x.SupervisorEvidence, x.ReviewNote, x.ConfirmedBy, x.ConfirmedAt
            })
            .ToArrayAsync(ct);

        var pairs = ParsePairs(record);
        var machinePairs = importRowEntity is not null
            ? (JsonSerializer.Deserialize<AttendanceTimePair[]>(importRowEntity.TimePairsJson) ?? [])
            : (record.Source is "machine" or "fingerprint" ? pairs : []);

        var (discrepancies, suggestedClassification, supervisorConfirmed, supervisorEvidence) = InspectDiscrepancies(
            record, pairs, machinePairs, importRowEntity, plans, liveAssignments, leaves.Length > 0, onCalls.Select(x => (x.category, x.SupervisorEvidence, x.Status)).ToArray());

        var version = ComputeRecordVersion(record, plans, liveAssignments.Values, leaves.Select(x => x.id), onCalls.Select(x => (x.id, x.Status, x.SupervisorEvidence)));

        var events = await db.AuditLogs.AsNoTracking().Where(x => x.EntityId == id).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.LogId, x.Action, x.Username, x.CreatedAt, x.Result }).ToArrayAsync(ct);

        var importRow = importRowEntity is null ? null : new {
            importRowEntity.Id, importRowEntity.SheetName, importRowEntity.RowNumber, importRowEntity.DeviceEnrollId,
            importRowEntity.RawDate, rawValues = JsonSerializer.Deserialize<string[]>(importRowEntity.RawValuesJson) ?? [],
            pairs = machinePairs, importRowEntity.ActualHours, importRowEntity.ReportedHours,
            importRowEntity.LateMinutes, importRowEntity.EarlyMinutes, importRowEntity.AttendanceSymbol,
            importRowEntity.ValidationStatus, importRowEntity.ErrorCode, importRowEntity.ValidationNote,
            importRowEntity.CorrectionReason
        };

        return new {
            item, pairs, machinePairs, record.DeviceEnrollId, batch, importRow,
            record.Note, record.ReconcileNote, record.ReconciledAt, record.ReconciledBy,
            record.ConfirmedAt, record.ConfirmedBy, actors, record.CreatedAt, record.PayslipId,
            lockedReason = await access.LockReason(record.WorkDate.ToString("yyyy-MM"), ct),
            schedules = plans.Select(x => new { x.Id, x.FacilityId, x.Date, x.Shift }),
            scheduleDetails, leaves,
            onCalls = onCalls.Select(x => new {
                x.id, x.FacilityId, facilityName = x.FacilityId.HasValue ? facilities.GetValueOrDefault(x.FacilityId.Value) : null,
                date = x.ShiftDate, x.category, x.start, x.end, x.Status, x.Note, x.DeviationReason, x.SupervisorEvidence, x.ReviewNote, x.ConfirmedBy, x.ConfirmedAt
            }),
            discrepancies, suggestedClassification, supervisorConfirmed, supervisorEvidence,
            version, events
        };
    }

    // 4.12 Manual Attendance Context (Step 2)
    public async Task<object> ManualContext(ClaimsPrincipal user, Guid staffId, Guid facilityId, DateOnly date, CancellationToken ct)
    {
        RequireHrStaffWithMsg38(user);
        var facilities = await db.ScheduleFacilities.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var plans = (await imports.PublishedPlans(date, date, ct)).Where(x => x.StaffId == staffId).ToArray();
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.StaffId == staffId && x.Status == "approved" && x.StartDate <= date && x.EndDate >= date)
            .Select(x => new { id = x.RequestId, x.LeaveType, x.StartDate, x.EndDate, x.Reason })
            .ToArrayAsync(ct);
        var existingRecords = await db.AttendanceRecords.AsNoTracking()
            .Where(x => x.StaffId == staffId && x.WorkDate == date)
            .Select(x => new {
                id = x.AttendanceId, x.ShiftType, x.FacilityId,
                facilityName = x.FacilityId.HasValue ? facilities.GetValueOrDefault(x.FacilityId.Value) : null,
                x.CheckIn, x.CheckOut, x.ActualHours, x.Source, status = x.ValidationStatus
            })
            .ToArrayAsync(ct);
        var onCalls = await db.OnCallShifts.AsNoTracking()
            .Where(x => x.StaffId == staffId && x.ShiftDate == date && x.Status != "cancelled" && x.Status != "rejected")
            .Select(x => new { id = x.ShiftId, category = x.ShiftCategory, start = x.ShiftStart, end = x.ShiftEnd, x.Status, x.SupervisorEvidence })
            .ToArrayAsync(ct);
        return new {
            staffId, facilityId, date,
            schedules = plans.Select(x => new {
                x.Id, x.FacilityId, facilityName = facilities.GetValueOrDefault(x.FacilityId), x.Shift,
                start = ScheduleRules.Hours(date, x.Shift).Start.ToString("HH:mm"),
                end = ScheduleRules.Hours(date, x.Shift).End.ToString("HH:mm")
            }),
            approvedLeave = leaves.Length > 0,
            leaves,
            existingRecords,
            onCalls,
            lockedReason = await access.LockReason(date.ToString("yyyy-MM"), ct)
        };
    }

    // 4.12 Entry Manual Attendance
    public async Task<object> CreateManual(ClaimsPrincipal user, CreateManualAttendanceRequest request, CancellationToken ct)
    {
        RequireHrStaffWithMsg38(user);
        if (request.StaffId == Guid.Empty || request.FacilityId == Guid.Empty || request.WorkDate == default
            || string.IsNullOrWhiteSpace(request.ShiftType) || request.Pairs is null || request.Pairs.Length == 0
            || string.IsNullOrWhiteSpace(request.Reason))
            throw new AppException(400, "Trường thông tin này là bắt buộc (nhân viên, cơ sở, ngày làm việc, ca, giờ vào/ra và lý do).");

        var reason = AttendanceRules.Text(request.Reason, "Lý do / bằng chứng nhập thủ công", true);
        var sourceRef = AttendanceRules.Text(request.SourceReference, "Nguồn tham chiếu", false, 200);
        var supervisorEvidence = AttendanceRules.Text(request.SupervisorEvidence, "Xác nhận của quản lý", false, 500);
        var shiftType = request.ShiftType.Trim().ToLowerInvariant();
        if (shiftType is not ("main" or "noon" or "evening"))
            throw new AppException(400, "Loại ca không hợp lệ. Vui lòng chọn Ca chính (main), Trực trưa (noon) hoặc Trực tối (evening).");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await access.RequireOpenMonth(request.WorkDate.ToString("yyyy-MM"), ct);

        if (request.WorkDate > access.Today)
            throw new AppException(400, "Không thể nhập chấm công thủ công cho ngày trong tương lai.");

        // A5: Employee is inactive or mapping is missing (MSG25)
        var staff = await db.Staff.AsNoTracking().SingleOrDefaultAsync(x => x.StaffId == request.StaffId, ct);
        if (staff is null || staff.Status != "active" || !staff.DepartmentId.HasValue
            || !await db.Departments.AsNoTracking().AnyAsync(x => x.DepartmentId == staff.DepartmentId && x.Status == "active", ct)
            || request.WorkDate < staff.DateJoined || (staff.DateLeft.HasValue && request.WorkDate > staff.DateLeft.Value))
            throw new AppException(400, "Nhân viên hoặc khoa/phòng đã chọn không tồn tại, đã ngừng hoạt động hoặc ngoài thời gian công tác.");

        if (!await db.ScheduleFacilities.AsNoTracking().AnyAsync(x => x.Id == request.FacilityId && x.Status == "active", ct))
            throw new AppException(400, "Cơ sở làm việc không tồn tại hoặc đã ngừng hoạt động.");

        // A2: Check-out is not after check-in, or the shift overlaps a verified record (MSG04)
        AttendanceTimePair[] pairs;
        decimal actualHours;
        try {
            pairs = AttendanceRules.Pairs(request.WorkDate, request.Pairs);
            actualHours = AttendanceRules.WorkHours(pairs, request.WorkDate, request.ShiftType);
        } catch (AppException ex) {
            throw new AppException(400, $"Dữ liệu giờ vào/ra không hợp lệ — {ex.Message}");
        }

        var checkIn = pairs.Min(x => x.In)!.Value;
        var checkOut = pairs.Max(x => x.Out)!.Value;
        if (checkOut > access.Now.ToOffset(TimeSpan.FromHours(7)).DateTime)
            throw new AppException(400, "Giờ chấm công thực tế chưa diễn ra.");

        if (shiftType is "noon" or "evening") {
            var dutyWindow = ScheduleRules.Hours(request.WorkDate, shiftType);
            if (checkOut.TimeOfDay <= dutyWindow.Start.ToTimeSpan() || checkIn.TimeOfDay >= dutyWindow.End.ToTimeSpan())
                throw new AppException(400, $"Giờ vào/ra thực tế không thuộc khung giờ ca {(shiftType == "noon" ? "trực trưa" : "trực tối")}.");
        }

        var sameDayRecords = await db.AttendanceRecords.AsNoTracking()
            .Where(x => x.StaffId == staff.StaffId && x.WorkDate == request.WorkDate)
            .ToArrayAsync(ct);

        if (sameDayRecords.Any(x => x.ShiftType == shiftType))
            throw new AppException(400, "Nhân viên đã có bản ghi chấm công cho ngày và ca này. Vui lòng sử dụng luồng Đối chiếu (Reconcile).");

        foreach (var existing in sameDayRecords.Where(x => x.ValidationStatus == "confirmed")) {
            var existingPairs = ParsePairs(existing);
            if (existingPairs.Any(ep => ep.In.HasValue && ep.Out.HasValue && pairs.Any(np => np.In < ep.Out && np.Out > ep.In)))
                throw new AppException(400, "Khoảng thời gian nhập thủ công chồng lấn với một bản ghi đã được xác nhận trong ngày.");
        }

        // A3: Approved leave or other schedule conflict -> flags the record for supervisor review (MSG04, GB-05, GB-07)
        var approvedLeavesOnDay = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.StaffId == staff.StaffId && x.Status == "approved" && x.StartDate <= request.WorkDate && x.EndDate >= request.WorkDate)
            .Select(x => x.HalfDaySession)
            .ToArrayAsync(ct);
        var plans = (await imports.PublishedPlans(request.WorkDate, request.WorkDate, ct)).Where(x => x.StaffId == staff.StaffId).ToArray();
        var candidateShifts = shiftType == "main" ? new[] { "morning", "afternoon" } : [shiftType];
        var workedShifts = candidateShifts.Where(shift => {
            var (from, to) = ScheduleRules.Hours(request.WorkDate, shift);
            return pairs.Any(pair => pair.In < request.WorkDate.ToDateTime(to) && pair.Out > request.WorkDate.ToDateTime(from));
        }).ToArray();
        var hasApprovedLeave = approvedLeavesOnDay.Any(session =>
            session == "full"
            || (session == "morning" && workedShifts.Contains("morning"))
            || (session == "afternoon" && (workedShifts.Contains("afternoon") || workedShifts.Contains("evening"))));
        var matchingPlans = plans.Where(x => candidateShifts.Contains(x.Shift)).ToArray();
        var workedPlans = plans.Where(x => workedShifts.Contains(x.Shift)).ToArray();

        var conflicts = new List<string>();
        if (hasApprovedLeave)
            conflicts.Add("Trùng ngày nghỉ phép đã được duyệt");
        if (plans.Length == 0)
            conflicts.Add("Chưa có lịch phân công đã công bố trong ngày");
        else if (matchingPlans.Length == 0 || workedShifts.Length == 0 || workedShifts.Any(ws => !matchingPlans.Any(p => p.Shift == ws)))
            conflicts.Add("Ca hoặc buổi làm việc nhập thủ công không khớp với lịch phân công đã công bố");
        else if (workedPlans.Any(x => x.FacilityId != request.FacilityId) || matchingPlans.All(x => x.FacilityId != request.FacilityId))
            conflicts.Add("Cơ sở nhập thủ công khác với cơ sở trên lịch phân công");
        else if (shiftType == "main" && matchingPlans.Any(p => p.FacilityId == request.FacilityId && !workedShifts.Contains(p.Shift)))
            conflicts.Add("Thiếu cặp giờ vào/ra cho một buổi làm việc đã phân công tại cơ sở này");

        if (shiftType == "evening") {
            var plannedEveningEnd = ScheduleRules.Hours(request.WorkDate, "evening").End.ToTimeSpan();
            if (checkOut.TimeOfDay < plannedEveningEnd && string.IsNullOrWhiteSpace(supervisorEvidence))
                conflicts.Add("Ca tối kết thúc sớm chưa có xác nhận của quản lý trực");
        }

        var validationStatus = conflicts.Count > 0 ? "flagged" : "pending";
        var noteParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(sourceRef)) noteParts.Add($"Nguồn: {sourceRef}");
        if (conflicts.Count > 0) noteParts.Add("" + string.Join("; ", conflicts) + ". Cần đối chiếu và xác nhận của quản lý.");
        var reconcileText = reason
            + (!string.IsNullOrWhiteSpace(sourceRef) ? $" [Tham chiếu: {sourceRef}]" : "")
            + (!string.IsNullOrWhiteSpace(supervisorEvidence) ? $" [Xác nhận quản lý: {supervisorEvidence}]" : "");

        int? manualLateMin = null;
        int? manualEarlyMin = null;
        if (shiftType == "main")
        {
            var plannedMain = matchingPlans.Where(p => p.Shift is "morning" or "afternoon").Select(p => p.Shift).ToArray();
            var (l, e) = AttendancePenaltyRules.ComputeLateEarlyMinutes(request.WorkDate, pairs, plannedMain.Length > 0 ? plannedMain : null);
            manualLateMin = l;
            manualEarlyMin = e;
        }

        var actor = AttendanceAccess.Actor(user);
        var now = access.Now.UtcDateTime;
        var record = new AttendanceRecord {
            AttendanceId = Guid.NewGuid(),
            StaffId = staff.StaffId,
            StaffCode = staff.StaffCode,
            DepartmentId = staff.DepartmentId,
            FacilityId = request.FacilityId,
            DeviceEnrollId = staff.DeviceEnrollId,
            WorkDate = request.WorkDate,
            ShiftType = shiftType,
            CheckIn = checkIn,
            CheckOut = checkOut,
            TimePairsJson = JsonSerializer.Serialize(pairs),
            ActualHours = actualHours,
            LateMinutes = manualLateMin,
            EarlyMinutes = manualEarlyMin,
            Source = "manual",
            ValidationStatus = validationStatus,
            Note = noteParts.Count > 0 ? string.Join(" · ", noteParts) : "Nhập chấm công thủ công từ bảng công giấy.",
            ReconciledBy = actor,
            ReconciledAt = now,
            ReconcileNote = reconcileText,
            CreatedAt = now
        };

        db.AttendanceRecords.Add(record);
        await MarkTimesheetReopenedIfModified(request.WorkDate.ToString("yyyy-MM"), now, ct);
        WriteAudit(user, "create_manual_attendance", "AttendanceRecord", record.AttendanceId, null, new {
            record.StaffId, record.DepartmentId, record.FacilityId, record.WorkDate, record.ShiftType,
            status = record.ValidationStatus, record.Source, record.ActualHours, sourceReference = sourceRef,
            reason, supervisorEvidence, pairs
        });

        await access.RequireOpenMonth(request.WorkDate.ToString("yyyy-MM"), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new {
            id = record.AttendanceId,
            status = record.ValidationStatus,
            flagged = validationStatus == "flagged",
            conflicts,
            message = validationStatus == "flagged"
                ? "Đã lưu bản ghi thủ công nhưng gắn cờ Cần đối chiếu (Flagged) do có xung đột lịch/nghỉ phép."
                : "Đã lưu bản ghi chấm công thủ công chờ xác nhận."
        };
    }

    // 4.11 Reconcile Attendance
    public async Task<object> Reconcile(ClaimsPrincipal user, Guid id, ReconcileAttendanceRequest request, CancellationToken ct)
    {
        RequireHrStaffWithMsg38(user);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new AppException(400, "Vui lòng nhập lý do và căn cứ đối chiếu chấm công.");

        var action = request.Action?.Trim().ToLowerInvariant();
        if (action is not ("accept_machine" or "accept_manual" or "correct_time" or "mark_unresolved"))
            throw new AppException(400, "Chọn phương án đối chiếu hợp lệ (Accept Machine, Accept Manual, Correct Time hoặc Mark Unresolved).");

        var reason = AttendanceRules.Text(request.Reason, "Lý do đối chiếu", true);
        var supervisorText = AttendanceRules.Text(request.SupervisorEvidence, "Căn cứ xác nhận quản lý", false, 500);

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var record = await db.AttendanceRecords.SingleOrDefaultAsync(x => x.AttendanceId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy bản ghi chấm công.");

        // A4: Period is already locked (MSG11)
        await access.RequireOpenMonth(record.WorkDate.ToString("yyyy-MM"), ct);
        if (record.ValidationStatus == "confirmed")
            throw new AppException(400, "Bản ghi chấm công đã được xác nhận khóa; cần trả về trước khi đối chiếu lại.");

        // A3: New conflicting evidence appears during editing -> requests a refreshed record (MSG44)
        var plans = (await imports.PublishedPlans(record.WorkDate, record.WorkDate, ct)).Where(x => x.StaffId == record.StaffId).ToArray();
        var planIds = plans.Select(x => x.Id).ToArray();
        var liveAssignments = await db.ScheduleAssignments.AsNoTracking().Where(x => planIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var leaveRows = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.StaffId == record.StaffId && x.Status == "approved" && x.StartDate <= record.WorkDate && x.EndDate >= record.WorkDate)
            .Select(x => new { x.RequestId, x.HalfDaySession }).ToArrayAsync(ct);
        var leaves = leaveRows.Select(x => x.RequestId).ToArray();
        var onCalls = await db.OnCallShifts.AsNoTracking()
            .Where(x => x.StaffId == record.StaffId && x.ShiftDate == record.WorkDate && x.Status != "cancelled" && x.Status != "rejected")
            .Select(x => new { x.ShiftId, x.ShiftCategory, x.Status, x.SupervisorEvidence }).ToArrayAsync(ct);

        var currentVersion = ComputeRecordVersion(record, plans, liveAssignments.Values, leaves, onCalls.Select(x => (x.ShiftId, x.Status, x.SupervisorEvidence)));
        if (string.IsNullOrWhiteSpace(request.Version) || !string.Equals(currentVersion, request.Version, StringComparison.Ordinal))
            throw new AppException(409, "Phân công lịch hoặc bằng chứng liên quan đã thay đổi. Vui lòng tải lại bản ghi trước khi chỉnh sửa.");

        var previousSnapshot = RecordSnapshot(record);
        var actor = AttendanceAccess.Actor(user);
        var now = access.Now.UtcDateTime;

        if (request.FacilityId.HasValue && request.FacilityId != record.FacilityId) {
            if (!await db.ScheduleFacilities.AsNoTracking().AnyAsync(x => x.Id == request.FacilityId && x.Status == "active", ct))
                throw new AppException(400, "Cơ sở được chọn không tồn tại hoặc đã ngừng hoạt động.");
            record.FacilityId = request.FacilityId;
        }

        // A1: Original and manual times cannot be reconciled -> Record remains Flagged and is excluded from payroll (MSG04, MSG05)
        if (action == "mark_unresolved") {
            record.ValidationStatus = "flagged";
            record.ReconciledBy = actor;
            record.ReconciledAt = now;
            record.ReconcileNote = $"[Chưa giải quyết] {reason}";
            record.ConfirmedBy = null;
            record.ConfirmedAt = null;
            WriteAudit(user, "reconcile_attendance", "AttendanceRecord", record.AttendanceId, previousSnapshot, RecordSnapshot(record, action));
            await access.RequireOpenMonth(record.WorkDate.ToString("yyyy-MM"), ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new {
                id = record.AttendanceId,
                status = record.ValidationStatus,
                message = "Dữ liệu chưa thể đối chiếu thống nhất. Bản ghi được giữ ở trạng thái Cần đối chiếu (Flagged) và loại khỏi tính lương."
            };
        }

        var importRowEntity = await db.AttendanceImportRows.AsNoTracking()
            .Where(x => x.AttendanceId == record.AttendanceId
                || (record.ImportId.HasValue && x.ImportId == record.ImportId && x.StaffId == record.StaffId && x.WorkDate == record.WorkDate && x.ShiftType == record.ShiftType))
            .OrderByDescending(x => x.AttendanceId == record.AttendanceId)
            .FirstOrDefaultAsync(ct);

        AttendanceTimePair[] resolvedPairs;
        if (action == "accept_machine") {
            var rawMachinePairs = importRowEntity is not null
                ? (JsonSerializer.Deserialize<AttendanceTimePair[]>(importRowEntity.TimePairsJson) ?? [])
                : ParsePairs(record);
            var distinctMachinePairs = rawMachinePairs.Distinct().ToArray();
            if (distinctMachinePairs.Length == 0 || distinctMachinePairs.Any(x => x.In is null || x.Out is null))
                throw new AppException(400, "Dữ liệu máy chấm công đang thiếu giờ Vào/Ra; không thể chấp nhận nguyên trạng. Hãy chọn Chỉnh sửa giờ hoặc Chấp nhận thủ công kèm bằng chứng.");
            try { AttendanceRules.Hours(distinctMachinePairs, record.WorkDate); }
            catch (AppException ex) { throw new AppException(400, $"Dữ liệu giờ máy không hợp lệ — {ex.Message}"); }
            resolvedPairs = distinctMachinePairs;
        } else {
            if (request.Pairs is { Length: > 0 }) {
                try { resolvedPairs = AttendanceRules.Pairs(record.WorkDate, request.Pairs); }
                catch (AppException ex) { throw new AppException(400, $"Cặp giờ điều chỉnh không hợp lệ — {ex.Message}"); }
            } else {
                resolvedPairs = ParsePairs(record).Distinct().ToArray();
                if (resolvedPairs.Length == 0 || resolvedPairs.Any(x => x.In is null || x.Out is null))
                    throw new AppException(400, "Vui lòng nhập đầy đủ cặp giờ Vào/Ra hợp lệ để đối chiếu.");
                try { AttendanceRules.Hours(resolvedPairs, record.WorkDate); }
                catch (AppException ex) { throw new AppException(400, $"Cặp giờ hiện tại không hợp lệ — {ex.Message}"); }
            }
        }

        var actualHours = action == "accept_machine"
            ? AttendanceRules.ImportWorkHours(resolvedPairs, record.WorkDate, record.ShiftType, importRowEntity?.ReportedHours).Hours
            : AttendanceRules.WorkHours(resolvedPairs, record.WorkDate, record.ShiftType);
        var checkIn = resolvedPairs.Min(x => x.In)!.Value;
        var checkOut = resolvedPairs.Max(x => x.Out)!.Value;
        if (checkOut > access.Now.ToOffset(TimeSpan.FromHours(7)).DateTime)
            throw new AppException(400, "Giờ kết thúc không được nằm ở tương lai.");

        // Validate no overlap with another confirmed record on the same day
        var otherConfirmed = await db.AttendanceRecords.AsNoTracking()
            .Where(x => x.AttendanceId != record.AttendanceId && x.StaffId == record.StaffId && x.WorkDate == record.WorkDate && x.ValidationStatus == "confirmed")
            .ToArrayAsync(ct);
        foreach (var other in otherConfirmed) {
            if (other.ShiftType == record.ShiftType)
                throw new AppException(400, "Nhân viên đã có bản ghi được xác nhận cho cùng ca làm việc trong ngày này.");
            var otherPairs = ParsePairs(other);
            if (otherPairs.Any(op => op.In.HasValue && op.Out.HasValue && resolvedPairs.Any(rp => rp.In < op.Out && rp.Out > op.In)))
                throw new AppException(400, "Giờ đối chiếu chồng lấn với một bản ghi chấm công đã xác nhận khác trong ngày.");
        }

        // A2 (GB-13): Early-finished evening shift requires supervisor confirmation (MSG04)
        var isEveningShift = record.ShiftType == "evening"
            || (plans.Any(x => x.Shift == "evening") && checkOut.TimeOfDay > new TimeSpan(17, 0, 0) && checkOut.TimeOfDay < new TimeSpan(19, 0, 0));
        if (record.ShiftType == "evening") {
            var plannedEveningEnd = ScheduleRules.Hours(record.WorkDate, "evening").End.ToTimeSpan();
            if (checkOut.TimeOfDay < plannedEveningEnd) {
                var hasSupervisorConfirm = (request.SupervisorConfirmed && !string.IsNullOrWhiteSpace(supervisorText))
                    || !string.IsNullOrWhiteSpace(supervisorText)
                    || liveAssignments.Values.Any(x => x.Shift == "evening" && x.PatientConfirmed)
                    || onCalls.Any(x => !string.IsNullOrWhiteSpace(x.SupervisorEvidence));
                if (!hasSupervisorConfirm)
                    throw new AppException(400, "Ca trực tối kết thúc sớm do vắng bệnh nhân bắt buộc phải có xác nhận của trưởng khoa/quản lý trực.");
            }
        }

        record.CheckIn = checkIn;
        record.CheckOut = checkOut;
        record.TimePairsJson = JsonSerializer.Serialize(resolvedPairs);
        record.ActualHours = actualHours;
        if (record.ShiftType == "main")
        {
            var plannedMain = plans.Where(p => p.Shift is "morning" or "afternoon").Select(p => p.Shift).ToArray();
            var (reconciledLate, reconciledEarly) = AttendancePenaltyRules.ComputeLateEarlyMinutes(
                record.WorkDate,
                resolvedPairs,
                plannedMain.Length > 0 ? plannedMain : null);
            record.LateMinutes = reconciledLate;
            record.EarlyMinutes = reconciledEarly;
        }
        if (action is "accept_manual" or "correct_time")
            record.Source = "manual";
        else if (action == "accept_machine")
            record.Source = "machine";

        var formattedNote = $"[{action}] {reason}";
        if (!string.IsNullOrWhiteSpace(supervisorText))
            formattedNote += $" [Xác nhận quản lý: {supervisorText}]";
        else if (request.SupervisorConfirmed)
            formattedNote += " [Xác nhận quản lý: Đã xác nhận]";

        record.ReconciledBy = actor;
        record.ReconciledAt = now;
        record.ReconcileNote = formattedNote;
        record.ValidationStatus = "reconciled";

        await MarkTimesheetReopenedIfModified(record.WorkDate.ToString("yyyy-MM"), now, ct);
        WriteAudit(user, "reconcile_attendance", "AttendanceRecord", record.AttendanceId, previousSnapshot, RecordSnapshot(record, action));
        await access.RequireOpenMonth(record.WorkDate.ToString("yyyy-MM"), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new {
            id = record.AttendanceId,
            status = record.ValidationStatus,
            actualHours = record.ActualHours,
            message = "Đã đối chiếu chấm công thành công và chuyển sang trạng thái Sẵn sàng xác nhận (Ready for Verification)."
        };
    }

    public async Task<BulkAttendanceReview> PreviewBulkVerify(ClaimsPrincipal user, BulkAttendanceSelection request, CancellationToken ct)
    {
        RequireHrStaffWithMsg38(user);
        var (start, end) = AttendanceRules.Month(request.Month);
        await access.RequireOpenMonth(request.Month, ct);
        var byIds = request.Ids is { Length: > 0 };
        if (byIds == (request.Filter is not null) || request.Ids?.Length > 1000)
            throw new AppException(400, "Chọn danh sách bản ghi hoặc một bộ lọc; tối đa 1.000 dòng mỗi lần.");
        var query = (await Scope(user, ct)).Where(r => r.WorkDate >= start && r.WorkDate <= end);
        if (byIds) query = query.Where(r => request.Ids!.Contains(r.AttendanceId));
        else {
            var filter = request.Filter!;
            if (filter.Month != request.Month) throw new AppException(400, "Tháng của bộ lọc không khớp tháng xác nhận.");
            if (filter.FacilityId.HasValue) query = query.Where(r => r.FacilityId == filter.FacilityId);
            if (filter.DepartmentId.HasValue) query = query.Where(r => r.DepartmentId == filter.DepartmentId);
            if (filter.StaffId.HasValue) query = query.Where(r => r.StaffId == filter.StaffId);
            if (!string.IsNullOrWhiteSpace(filter.Source)) query = query.Where(r => r.Source == filter.Source);
            if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(r => r.ValidationStatus == filter.Status);
            if (!string.IsNullOrWhiteSpace(filter.Search)) {
                var search = AttendanceRules.Text(filter.Search, "Từ khóa", maximum: 100);
                query = query.Where(r => db.Staff.Any(s => s.StaffId == r.StaffId && (s.StaffCode.Contains(search) || s.FullName.Contains(search))));
            }
            query = query.Where(r => r.ValidationStatus != "confirmed");
        }
        var records = await query.Take(1001).ToArrayAsync(ct);
        if (records.Length > 1000) throw new AppException(400, "Có hơn 1.000 dòng. Hãy thu hẹp bộ lọc hoặc chọn ít dòng hơn.");
        var staffIds = records.Select(r => r.StaffId).Distinct().ToArray();
        var staff = await db.Staff.AsNoTracking().Where(s => staffIds.Contains(s.StaffId)).ToDictionaryAsync(s => s.StaffId, ct);
        var plans = await imports.PublishedPlans(start, end, ct);
        var planIds = plans.Select(p => p.Id).ToArray();
        var assignments = await db.ScheduleAssignments.AsNoTracking().Where(a => planIds.Contains(a.Id)).ToArrayAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking().Where(l => staffIds.Contains(l.StaffId) && l.Status == "approved" && l.StartDate <= end && l.EndDate >= start).ToArrayAsync(ct);
        var duties = await db.OnCallShifts.AsNoTracking().Where(d => staffIds.Contains(d.StaffId) && d.ShiftDate >= start && d.ShiftDate <= end && d.Status != "cancelled" && d.Status != "rejected").ToArrayAsync(ct);
        var recordIds = records.Select(r => r.AttendanceId).ToArray();
        var sourceRows = await db.AttendanceImportRows.AsNoTracking().Where(r => r.AttendanceId.HasValue && recordIds.Contains(r.AttendanceId.Value)).ToArrayAsync(ct);
        var items = new List<BulkAttendanceReviewItem>(); var skipped = new List<BulkAttendanceFailure>();
        foreach (var record in records.OrderBy(r => r.WorkDate).ThenBy(r => r.StaffCode)) {
            try {
                if (record.ValidationStatus is not ("imported" or "pending" or "reconciled")) throw new AppException(400, "Bản ghi đã xác nhận hoặc còn cần đối chiếu.");
                if (!staff.TryGetValue(record.StaffId, out var person) || person.Status != "active") throw new AppException(400, "Nhân viên không còn hoạt động.");
                if (!record.FacilityId.HasValue || string.IsNullOrWhiteSpace(record.ShiftType)) throw new AppException(400, "Thiếu cơ sở hoặc loại ca.");
                var pairs = ParsePairs(record); AttendanceRules.Hours(pairs, record.WorkDate);
                if (pairs.Max(p => p.Out) > access.Now.ToOffset(TimeSpan.FromHours(7)).DateTime) throw new AppException(400, "Giờ chấm công chưa diễn ra.");
                var dayPlans = plans.Where(p => p.StaffId == record.StaffId && p.Date == record.WorkDate).ToArray();
                var dayPlanIds = dayPlans.Select(p => p.Id).ToHashSet();
                var live = assignments.Where(a => dayPlanIds.Contains(a.Id)).ToDictionary(a => a.Id);
                var dayLeaves = leaves.Where(l => l.StaffId == record.StaffId && l.StartDate <= record.WorkDate && l.EndDate >= record.WorkDate).ToArray();
                var dayDuties = duties.Where(d => d.StaffId == record.StaffId && d.ShiftDate == record.WorkDate).ToArray();
                var source = sourceRows.FirstOrDefault(r => r.AttendanceId == record.AttendanceId);
                if (record.ReconciledAt is null) {
                    var machinePairs = source is null ? pairs : JsonSerializer.Deserialize<AttendanceTimePair[]>(source.TimePairsJson) ?? [];
                    var check = InspectDiscrepancies(record, pairs, machinePairs, source, dayPlans, live, dayLeaves.Length > 0,
                        dayDuties.Select(d => (d.ShiftCategory, d.SupervisorEvidence, d.Status)).ToArray());
                    var issues = JsonSerializer.SerializeToElement(check.Discrepancies);
                    if (issues.EnumerateArray().Any(i => i.GetProperty("severity").GetString() == "error"))
                        throw new AppException(400, "Còn sai lệch nguồn/lịch/giờ hoặc nghỉ phép. Cần đối chiếu riêng trước khi xác nhận hàng loạt.");
                }
                var version = ComputeRecordVersion(record, dayPlans, live.Values, dayLeaves.Select(l => l.RequestId), dayDuties.Select(d => (d.ShiftId, d.Status, d.SupervisorEvidence)));
                items.Add(new(record.AttendanceId, version, record.StaffCode, person.FullName, record.WorkDate, record.ShiftType, record.ActualHours));
            } catch (AppException error) { skipped.Add(new(record.AttendanceId, record.StaffCode, record.WorkDate, error.Message)); }
        }
        if (byIds) foreach (var id in request.Ids!.Distinct().Except(recordIds)) skipped.Add(new(id, null, null, "Không tìm thấy bản ghi trong tháng đã chọn."));
        return new(items.ToArray(), skipped.ToArray());
    }

    public async Task<BulkAttendanceResult> BulkVerify(ClaimsPrincipal user, BulkVerifyAttendanceRequest request, CancellationToken ct)
    {
        RequireHrStaffWithMsg38(user);
        var (start, end) = AttendanceRules.Month(request.Month);
        if (request.Items is null || request.Items.Length is < 1 or > 1000 || request.Items.Any(i => i is null || string.IsNullOrWhiteSpace(i.Version))
            || request.Items.Select(i => i.Id).Distinct().Count() != request.Items.Length) throw new AppException(400, "Cần từ 1 đến 1.000 bản ghi duy nhất, kèm phiên bản đã xem trước.");
        var reason = AttendanceRules.Text(request.Reason, "Ghi chú xác nhận", maximum: 1000);
        await access.RequireOpenMonth(request.Month, ct);
        var ids = request.Items.Select(i => i.Id).ToArray();
        var eligibility = await PreviewBulkVerify(user, new BulkAttendanceSelection(request.Month, ids), ct);
        var eligibleIds = eligibility.Items.Select(i => i.Id).ToHashSet();
        var ineligible = eligibility.Skipped.ToDictionary(i => i.Id);
        var rows = await db.AttendanceRecords.AsNoTracking().Where(r => ids.Contains(r.AttendanceId) && r.WorkDate >= start && r.WorkDate <= end).ToDictionaryAsync(r => r.AttendanceId, ct);
        var confirmed = 0; var failed = new List<BulkAttendanceFailure>();
        foreach (var item in request.Items) {
            ct.ThrowIfCancellationRequested();
            if (!eligibleIds.Contains(item.Id)) { failed.Add(ineligible.GetValueOrDefault(item.Id) ?? new(item.Id, null, null, "Bản ghi chưa đủ điều kiện xác nhận.")); continue; }
            if (!rows.TryGetValue(item.Id, out var record)) { failed.Add(new(item.Id, null, null, "Không tìm thấy bản ghi trong tháng đã chọn.")); continue; }
            // Each Verify owns its transaction and audit; failed tracked mutations must not leak to the next row.
            db.ChangeTracker.Clear();
            try {
                await Verify(user, item.Id, new VerifyAttendanceRequest("confirm", reason, null, item.Version), ct);
                confirmed++;
            } catch (AppException error) { failed.Add(new(item.Id, record.StaffCode, record.WorkDate, error.Message)); }
            finally { db.ChangeTracker.Clear(); }
        }
        return new(confirmed, failed.ToArray());
    }

    // 4.13 Verify Attendance Record
    public async Task<object> Verify(ClaimsPrincipal user, Guid id, VerifyAttendanceRequest request, CancellationToken ct)
    {
        // A5: Unauthorized user tries to confirm -> System denies access (MSG38, GB-41)
        RequireHrStaffWithMsg38(user);
        var decision = request.Decision?.Trim().ToLowerInvariant();
        if (decision is not ("confirm" or "return"))
            throw new AppException(400, "Chọn quyết định Xác nhận (confirm) hoặc Trả về đối chiếu (return).");

        if (decision == "return" && string.IsNullOrWhiteSpace(request.Reason))
            throw new AppException(400, "Vui lòng nhập lý do trả về để đối chiếu lại.");
        var reason = AttendanceRules.Text(request.Reason, "Lý do / ghi chú xác nhận", decision == "return");
        var supervisorText = AttendanceRules.Text(request.SupervisorEvidence, "Căn cứ xác nhận quản lý", false, 500);

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var record = await db.AttendanceRecords.SingleOrDefaultAsync(x => x.AttendanceId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy bản ghi chấm công.");

        // A4: Month locked or already finalized (MSG11)
        await access.RequireOpenMonth(record.WorkDate.ToString("yyyy-MM"), ct);

        var plans = (await imports.PublishedPlans(record.WorkDate, record.WorkDate, ct)).Where(x => x.StaffId == record.StaffId).ToArray();
        var planIds = plans.Select(x => x.Id).ToArray();
        var liveAssignments = await db.ScheduleAssignments.AsNoTracking().Where(x => planIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var leaveRows = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.StaffId == record.StaffId && x.Status == "approved" && x.StartDate <= record.WorkDate && x.EndDate >= record.WorkDate)
            .Select(x => new { x.RequestId, x.HalfDaySession }).ToArrayAsync(ct);
        var leaves = leaveRows.Select(x => x.RequestId).ToArray();
        var onCalls = await db.OnCallShifts.AsNoTracking()
            .Where(x => x.StaffId == record.StaffId && x.ShiftDate == record.WorkDate && x.Status != "cancelled" && x.Status != "rejected")
            .Select(x => new { x.ShiftId, x.ShiftCategory, x.Status, x.SupervisorEvidence }).ToArrayAsync(ct);

        var currentVersion = ComputeRecordVersion(record, plans, liveAssignments.Values, leaves, onCalls.Select(x => (x.ShiftId, x.Status, x.SupervisorEvidence)));
        if (string.IsNullOrWhiteSpace(request.Version) || !string.Equals(currentVersion, request.Version, StringComparison.Ordinal))
            throw new AppException(409, "Dữ liệu bản ghi hoặc lịch liên quan đã thay đổi. Vui lòng tải lại trước khi xác nhận.");

        var previousSnapshot = RecordSnapshot(record);
        var actor = AttendanceAccess.Actor(user);
        var now = access.Now.UtcDateTime;

        if (decision == "return") {
            record.ValidationStatus = "flagged";
            record.ConfirmedBy = null;
            record.ConfirmedAt = null;
            record.ReconcileNote = string.IsNullOrWhiteSpace(record.ReconcileNote)
                ? $"[Trả về đối chiếu] {reason}"
                : $"{record.ReconcileNote} | [Trả về đối chiếu] {reason}";
            WriteAudit(user, "return_attendance_record", "AttendanceRecord", record.AttendanceId, previousSnapshot, RecordSnapshot(record, "return"));
            await access.RequireOpenMonth(record.WorkDate.ToString("yyyy-MM"), ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new {
                id = record.AttendanceId,
                status = record.ValidationStatus,
                message = "Đã trả bản ghi về trạng thái Cần đối chiếu (Flagged) kèm lý do."
            };
        }

        // Confirm branch
        if (record.ValidationStatus == "confirmed")
            throw new AppException(409, "Bản ghi chấm công này đã được xác nhận trước đó.");

        // A1: Record still mismatched or incomplete -> refuses confirmation until reconciliation (MSG04, MSG05)
        if (record.ValidationStatus == "flagged")
            throw new AppException(400, "Bản ghi đang ở trạng thái Cần đối chiếu (Flagged). Vui lòng thực hiện Đối chiếu (Reconcile) giải quyết sai lệch trước khi xác nhận.");

        if (!record.FacilityId.HasValue || string.IsNullOrWhiteSpace(record.ShiftType))
            throw new AppException(400, "Bản ghi thiếu thông tin cơ sở hoặc loại ca làm việc. Cần đối chiếu trước khi xác nhận.");

        var pairs = ParsePairs(record);
        if (pairs.Length == 0 || pairs.Any(x => x.In is null || x.Out is null))
            throw new AppException(400, "Bản ghi thiếu giờ Vào/Ra đầy đủ. Vui lòng đối chiếu trước khi xác nhận.");
        if (pairs.Max(p => p.Out) > access.Now.ToOffset(TimeSpan.FromHours(7)).DateTime)
            throw new AppException(400, "Giờ chấm công thực tế chưa diễn ra.");

        try {
            var sourceRow = record.Source is "machine" or "fingerprint"
                ? await db.AttendanceImportRows.AsNoTracking().FirstOrDefaultAsync(x => x.AttendanceId == record.AttendanceId, ct) : null;
            record.ActualHours = sourceRow is not null
                ? AttendanceRules.ImportWorkHours(pairs, record.WorkDate, record.ShiftType, sourceRow.ReportedHours).Hours
                : AttendanceRules.WorkHours(pairs, record.WorkDate, record.ShiftType);

            // Điều 137 Khoản 2 & 4 BLLĐ 2019: Cộng +1.0h (tối đa 8h) cho mẹ nuôi con <12 tháng hoặc thai phụ tháng 7+ ở khoa nặng nhọc/độc hại.
            // Không cộng vào ngày đã có đơn nghỉ nửa ngày hoặc ca làm nửa ngày (<= 4.75h, gồm ca sáng mùa đông 4.58h) để tránh đẩy 0.5 công lên 1.0 công.
            bool hasHalfDayLeaveToday = leaveRows.Any(l => l.HalfDaySession is "morning" or "afternoon");
            if (policyService is not null
                && !hasHalfDayLeaveToday
                && string.Equals(record.ShiftType, "main", StringComparison.OrdinalIgnoreCase)
                && record.ActualHours is > 4.75m and < 8.0m)
            {
                var article137Tag = await policyService.GetArticle137HourReductionTagAsync(record.StaffId, record.WorkDate, ct);
                if (!string.IsNullOrWhiteSpace(article137Tag))
                {
                    record.ActualHours = Math.Min(8.0m, record.ActualHours.Value + 1.0m);
                    // Miễn giảm tối đa 60 phút đi muộn/về sớm theo Điều 137 BLLĐ 2019 để không phạt oan mẹ nuôi con nhỏ về sớm 1 giờ.
                    var (adjLate, adjEarly) = AttendancePenaltyRules.ApplyArticle137Allowance(
                        record.LateMinutes ?? 0, record.EarlyMinutes ?? 0, true);
                    if (record.LateMinutes.HasValue) record.LateMinutes = adjLate;
                    if (record.EarlyMinutes.HasValue) record.EarlyMinutes = adjEarly;
                    if (record.ReconcileNote is null || !record.ReconcileNote.Contains(article137Tag, StringComparison.Ordinal))
                    {
                        record.ReconcileNote = string.IsNullOrWhiteSpace(record.ReconcileNote)
                            ? article137Tag
                            : $"{record.ReconcileNote} | {article137Tag}";
                    }
                }
            }
        }
        catch (AppException ex) { throw new AppException(400, $"Cặp giờ Vào/Ra không hợp lệ — {ex.Message}"); }

        if (leaves.Length > 0 && record.ReconciledAt is null)
            throw new AppException(400, "Nhân viên có đơn nghỉ phép đã duyệt trong ngày này. Vui lòng thực hiện Đối chiếu (Reconcile) trước khi xác nhận.");

        // A2: Confirming duplicates another staff / date / shift record (MSG04)
        var duplicateConfirmed = await db.AttendanceRecords.AsNoTracking()
            .Where(x => x.AttendanceId != record.AttendanceId && x.StaffId == record.StaffId && x.WorkDate == record.WorkDate && x.ValidationStatus == "confirmed")
            .ToArrayAsync(ct);
        if (duplicateConfirmed.Any(x => x.ShiftType == record.ShiftType))
            throw new AppException(400, "Đã có bản ghi chấm công được xác nhận cho cùng nhân viên, ngày và ca làm việc. Vui lòng đối chiếu bản ghi trùng.");
        foreach (var dup in duplicateConfirmed) {
            var dupPairs = ParsePairs(dup);
            if (dupPairs.Any(dp => dp.In.HasValue && dp.Out.HasValue && pairs.Any(p => p.In < dp.Out && p.Out > dp.In)))
                throw new AppException(400, "Giờ chấm công trùng lặp với một bản ghi đã xác nhận khác của nhân viên trong ngày.");
        }

        // A3: On-call / evening early-end approval is missing -> requires supervisor confirmation (MSG04, GB-13)
        var checkOut = pairs.Max(x => x.Out)!.Value;
        if (record.ShiftType == "evening") {
            var plannedEveningEnd = ScheduleRules.Hours(record.WorkDate, "evening").End.ToTimeSpan();
            if (checkOut.TimeOfDay < plannedEveningEnd) {
                var hasSupervisorConfirm = !string.IsNullOrWhiteSpace(supervisorText)
                    || (record.ReconcileNote != null && record.ReconcileNote.Contains("Xác nhận quản lý", StringComparison.OrdinalIgnoreCase))
                    || liveAssignments.Values.Any(x => x.Shift == "evening" && x.PatientConfirmed)
                    || onCalls.Any(x => !string.IsNullOrWhiteSpace(x.SupervisorEvidence));
                if (!hasSupervisorConfirm)
                    throw new AppException(400, "Ca trực tối kết thúc sớm thiếu xác nhận của quản lý trực. Vui lòng bổ sung xác nhận quản lý trước khi xác nhận.");
            }
        }

        // Check maternity/infant protection (Article 137) + statutory monthly & yearly OT caps (Article 107)
        if (policyService is not null)
        {
            if (record.ShiftType == "evening")
            {
                var matReason = await policyService.GetPregnancyOrInfantProtectionReasonAsync(record.StaffId, record.WorkDate, ct);
                if (!string.IsNullOrWhiteSpace(matReason) && string.IsNullOrWhiteSpace(supervisorText))
                    throw new AppException(400, $"{matReason} Nếu là tình huống đặc biệt có sự đồng ý của NLĐ, vui lòng ghi rõ vào Căn cứ xác nhận quản lý.");
            }

            if (record.ShiftType is "main" or "overtime" || string.IsNullOrEmpty(record.ShiftType))
            {
                bool hasEveningDutyToday = plans.Any(p => p.Shift == "evening")
                    || duplicateConfirmed.Any(r => r.ShiftType == "evening")
                    || onCalls.Any(o => string.Equals(o.ShiftCategory, "evening", StringComparison.OrdinalIgnoreCase));
                var addedOt = OvertimeRules.Hours(record.WorkDate, pairs, hasEveningDutyToday);
                if (addedOt > 0m)
                {
                    var matReason = await policyService.GetPregnancyOrInfantProtectionReasonAsync(record.StaffId, record.WorkDate, ct);
                    if (!string.IsNullOrWhiteSpace(matReason) && string.IsNullOrWhiteSpace(supervisorText))
                        throw new AppException(400, $"{matReason} Vui lòng ghi rõ căn cứ xác nhận quản lý nếu phát sinh ngoài dự kiến.");

                    var yStart = new DateOnly(record.WorkDate.Year, 1, 1);
                    var yEnd = new DateOnly(record.WorkDate.Year, 12, 31);
                    var mStart = new DateOnly(record.WorkDate.Year, record.WorkDate.Month, 1);
                    var mEnd = mStart.AddMonths(1).AddDays(-1);

                    var yearConfirmed = await db.AttendanceRecords.AsNoTracking()
                        .Where(r => r.StaffId == record.StaffId && r.WorkDate >= yStart && r.WorkDate <= yEnd && r.ValidationStatus == "confirmed")
                        .ToListAsync(ct);
                    var yearDuties = await db.OnCallShifts.AsNoTracking()
                        .Where(o => o.StaffId == record.StaffId && o.ShiftDate >= yStart && o.ShiftDate <= yEnd)
                        .ToListAsync(ct);
                    var yearNightPlans = (await imports.PublishedPlans(yStart, yEnd, ct))
                        .Where(p => p.StaffId == record.StaffId && p.Shift == "evening")
                        .Select(p => p.Date)
                        .ToHashSet();

                    var monthConfirmed = yearConfirmed.Where(r => r.WorkDate >= mStart && r.WorkDate <= mEnd);
                    var monthDuties = yearDuties.Where(o => o.ShiftDate >= mStart && o.ShiftDate <= mEnd);
                    var monthNightPlans = yearNightPlans.Where(d => d >= mStart && d <= mEnd);

                    var existingMonthOt = OvertimeRules.ConfirmedHours(monthConfirmed, monthDuties, monthNightPlans);
                    var existingYearOt = OvertimeRules.ConfirmedHours(yearConfirmed, yearDuties, yearNightPlans);
                    var monthlyCap = await policyService.GetConfigValueAsync("ot_cap_monthly_hours", record.WorkDate, 40m, ct);
                    var yearlyCap = await policyService.GetConfigValueAsync("ot_cap_yearly_hours", record.WorkDate, 200m, ct);
                    var strictMode = await policyService.GetConfigValueAsync("ot_strict_monthly_block", record.WorkDate, 1m, ct);

                    bool hasEmergencyJustification = !string.IsNullOrWhiteSpace(supervisorText)
                        && (strictMode == 0m
                            || supervisorText.Contains("cấp cứu", StringComparison.OrdinalIgnoreCase)
                            || supervisorText.Contains("Điều 108", StringComparison.OrdinalIgnoreCase)
                            || supervisorText.Contains("khẩn cấp", StringComparison.OrdinalIgnoreCase));

                    if (existingMonthOt + addedOt > monthlyCap && !hasEmergencyJustification)
                    {
                        throw new AppException(400, strictMode >= 1m
                            ? $"Tổng giờ làm thêm trong tháng sẽ vượt trần pháp luật ({existingMonthOt + addedOt:0.##}/{monthlyCap:0.#} giờ/tháng — Điều 107 BLLĐ 2019). Chỉ cho phép xác nhận nếu thuộc trường hợp cấp cứu y tế khẩn cấp (nhập rõ từ khóa 'cấp cứu' hoặc 'Điều 108' vào Căn cứ xác nhận quản lý)."
                            : $"Tổng giờ làm thêm trong tháng vượt ngưỡng {monthlyCap:0.#} giờ ({existingMonthOt + addedOt:0.##} giờ). Vui lòng nhập lý do giải trình vào Căn cứ xác nhận quản lý.");
                    }

                    if (existingYearOt + addedOt > yearlyCap && !hasEmergencyJustification)
                    {
                        throw new AppException(400, $"Tổng giờ làm thêm lũy kế trong năm {record.WorkDate.Year} sẽ vượt trần chuẩn ({existingYearOt + addedOt:0.##}/{yearlyCap:0.#} giờ/năm — Điều 107 BLLĐ 2019). Nếu thuộc diện đặc thù chuyên môn cao / cấp cứu Điều 108, vui lòng ghi rõ căn cứ xác nhận quản lý.");
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(supervisorText)) {
            record.ReconcileNote = string.IsNullOrWhiteSpace(record.ReconcileNote)
                ? $"[Xác nhận quản lý: {supervisorText}]"
                : $"{record.ReconcileNote} [Xác nhận quản lý: {supervisorText}]";
        }
        if (!string.IsNullOrWhiteSpace(reason)) {
            record.ReconcileNote = string.IsNullOrWhiteSpace(record.ReconcileNote)
                ? reason
                : $"{record.ReconcileNote} | [Ghi chú xác nhận: {reason}]";
        }

        record.ValidationStatus = "confirmed";
        record.ConfirmedBy = actor;
        record.ConfirmedAt = now;

        // GB-12, GB-14: Synchronize linked pending OnCallShift if linked to this attendance evidence
        var linkedDuties = await db.OnCallShifts
            .Where(x => (x.ShiftId == record.OnCallShiftId || x.AttendanceEvidenceId == record.AttendanceId)
                && x.StaffId == record.StaffId && x.ShiftDate == record.WorkDate && x.Status == "pending")
            .ToArrayAsync(ct);
        foreach (var duty in linkedDuties) {
            var pairsCoverDuty = duty.ShiftStart.HasValue && duty.ShiftEnd.HasValue
                && pairs.Any(p => p.In <= duty.ShiftStart.Value && p.Out >= duty.ShiftEnd.Value);
            if ((duty.ShiftCategory == record.ShiftType || pairsCoverDuty) && duty.ShiftStart.HasValue && duty.ShiftEnd.HasValue) {
                var dutyPlanned = ScheduleRules.Hours(duty.ShiftDate, duty.ShiftCategory);
                var earlyDuty = duty.ShiftCategory == "evening" && duty.ShiftEnd.Value.TimeOfDay < dutyPlanned.End.ToTimeSpan();
                if (!earlyDuty || !string.IsNullOrWhiteSpace(duty.SupervisorEvidence) || !string.IsNullOrWhiteSpace(supervisorText)) {
                    if (string.IsNullOrWhiteSpace(duty.SupervisorEvidence) && !string.IsNullOrWhiteSpace(supervisorText))
                        duty.SupervisorEvidence = supervisorText;
                    duty.Status = "confirmed";
                    duty.ConfirmedBy = actor;
                    duty.ConfirmedAt = now;
                    duty.ReviewNote = null;
                }
            }
        }

        await MarkTimesheetReopenedIfModified(record.WorkDate.ToString("yyyy-MM"), now, ct);
        WriteAudit(user, "verify_attendance_record", "AttendanceRecord", record.AttendanceId, previousSnapshot, RecordSnapshot(record, "confirm"));
        await access.RequireOpenMonth(record.WorkDate.ToString("yyyy-MM"), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new {
            id = record.AttendanceId,
            status = record.ValidationStatus,
            confirmedAt = record.ConfirmedAt,
            message = "Đã xác nhận bản ghi chấm công thành công. Dữ liệu đã khóa chỉnh sửa thông thường và đủ điều kiện tổng hợp công tháng."
        };
    }

    // 4.14 Confirm Monthly Attendance — Read Consolidation Summary
    public async Task<object> MonthlySummary(ClaimsPrincipal user, string? month, Guid? departmentId, Guid? facilityId, CancellationToken ct)
    {
        if (!new[] { "admin", "hr_manager", "hr_staff", "department_head", "accountant" }.Any(user.IsInRole))
            throw new AppException(403, "Bạn không có quyền truy cập chức năng tổng hợp chấm công tháng.");

        var normalizedMonth = string.IsNullOrWhiteSpace(month) ? access.Today.ToString("yyyy-MM") : month.Trim();
        var (start, end) = AttendanceRules.Month(normalizedMonth);

        Guid? scopedDept = departmentId;
        if (user.IsInRole("department_head")) {
            scopedDept = await access.Department(user, ct);
            if (!scopedDept.HasValue) throw new AppException(403, "Tài khoản trưởng khoa chưa được gán khoa/phòng.");
        }

        var snapshot = await BuildMonthlyConsolidation(normalizedMonth, start, end, scopedDept, facilityId, ct);
        return snapshot;
    }

    // 4.14 Confirm Monthly Attendance — Lock Monthly Timesheet
    public async Task<object> LockMonthly(ClaimsPrincipal user, string month, LockMonthlyAttendanceRequest request, CancellationToken ct)
    {
        RequireHrStaffWithMsg38(user);
        var normalizedMonth = month?.Trim() ?? "";
        var (start, end) = AttendanceRules.Month(normalizedMonth);
        var note = AttendanceRules.Text(request?.Note, "Ghi chú chốt bảng chấm công tháng", false, 1000);

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        // A3 & A4: Check if month is already locked or outside consolidation / authorized correction window (MSG11, GB-52, GB-26, GB-59)
        await access.RequireConsolidationWindow(normalizedMonth, ct);

        var fullSummary = await BuildMonthlyConsolidation(normalizedMonth, start, end, null, null, ct);
        if (!string.IsNullOrWhiteSpace(request?.Version) && !string.Equals(fullSummary.Version, request.Version, StringComparison.Ordinal))
            throw new AppException(409, "Dữ liệu tổng hợp chấm công tháng đã thay đổi. Vui lòng tải lại bảng tổng hợp trước khi khóa.");

        // A1: Unverified or mismatched attendance remains -> refuses lock (MSG04, MSG05)
        if (fullSummary.Totals.FlaggedRecords > 0 || fullSummary.Totals.UnconfirmedRecords > 0 || fullSummary.Totals.PendingOnCalls > 0) {
            var affectedNames = fullSummary.Exceptions
                .Where(x => x.Category is "flagged_record" or "unconfirmed_record" or "pending_on_call")
                .Select(x => $"{x.StaffCode} ({x.StaffName})")
                .Distinct()
                .Take(8)
                .ToArray();
            throw new AppException(400, $"Còn {fullSummary.Totals.FlaggedRecords} bản ghi sai lệch (Flagged), {fullSummary.Totals.UnconfirmedRecords} bản ghi chưa xác nhận và {fullSummary.Totals.PendingOnCalls} ca trực chờ duyệt. Nhân viên bị ảnh hưởng: {string.Join(", ", affectedNames)}.");
        }

        // A2: A required department / site has not completed validation -> shows missing scope and keeps month Draft (MSG05)
        if (fullSummary.Totals.UnaccountedScheduledShifts > 0 || fullSummary.IncompleteScopes.Length > 0) {
            var scopes = fullSummary.IncompleteScopes.Take(6).ToArray();
            throw new AppException(400, $"Chưa hoàn tất đối chiếu và xác nhận toàn bộ phạm. Các khoa/cơ sở còn thiếu: {string.Join(", ", scopes)}.");
        }

        var actor = AttendanceAccess.Actor(user);
        var now = access.Now.UtcDateTime;
        var timesheet = await db.MonthlyTimesheets.SingleOrDefaultAsync(x => x.PayMonth == normalizedMonth, ct);
        object? previousSnapshot = null;

        if (timesheet is null) {
            timesheet = new MonthlyTimesheet {
                TimesheetId = Guid.NewGuid(),
                PayMonth = normalizedMonth,
                CreatedAt = now
            };
            db.MonthlyTimesheets.Add(timesheet);
        } else {
            // GB-26: Preserve prior finalized snapshot in audit trail when relocking an authorized correction period
            var previousLockAudit = await db.AuditLogs.AsNoTracking()
                .Where(x => x.EntityType == "MonthlyTimesheet" && x.EntityId == timesheet.TimesheetId && x.Action == "lock_monthly_timesheet")
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => x.NewValue)
                .FirstOrDefaultAsync(ct);
            previousSnapshot = new {
                timesheet.TimesheetId,
                timesheet.PayMonth,
                timesheet.Status,
                timesheet.LockedBy,
                timesheet.LockedAt,
                priorFinalizedSnapshot = previousLockAudit
            };
        }

        timesheet.Status = "locked";
        timesheet.LockedBy = actor;
        timesheet.LockedAt = now;
        timesheet.UpdatedAt = now;

        var finalizedPayload = new {
            timesheet.TimesheetId,
            payMonth = normalizedMonth,
            status = "locked",
            lockedBy = actor,
            lockedAt = now,
            note,
            totals = fullSummary.Totals,
            facilityTotals = fullSummary.FacilityTotals,
            departmentTotals = fullSummary.DepartmentTotals,
            staffCount = fullSummary.StaffSummaries.Length,
            staffSummaries = fullSummary.StaffSummaries.Select(s => new {
                s.StaffId, s.StaffCode, s.StaffName, s.DepartmentId, s.ConfirmedMainDays,
                s.ConfirmedNoonDuties, s.ConfirmedEveningDuties, s.ConfirmedHours, s.OvertimeHours,
                s.PaidLeaveDays, s.UnpaidLeaveDays
            }).ToArray()
        };

        WriteAudit(user, "lock_monthly_timesheet", "MonthlyTimesheet", timesheet.TimesheetId, previousSnapshot, finalizedPayload);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new {
            id = timesheet.TimesheetId,
            payMonth = normalizedMonth,
            status = timesheet.Status,
            lockedBy = timesheet.LockedBy,
            lockedAt = timesheet.LockedAt,
            message = "Đã tổng hợp và khóa bảng chấm công tháng thành công. Bản chụp dữ liệu đã sẵn sàng cho phân hệ Tính lương."
        };
    }

    private sealed record MonthlyExceptionItem(
        string Id, string Category, string Severity, Guid StaffId, string StaffCode, string StaffName,
        Guid? DepartmentId, string? DepartmentName, Guid? FacilityId, string? FacilityName,
        DateOnly Date, string ShiftType, string Message, string? TargetUrl);

    private sealed record StaffMonthlySummaryItem(
        Guid StaffId, string StaffCode, string StaffName, Guid? DepartmentId, string? DepartmentName,
        int PlannedMainDays, int ConfirmedMainDays, int ConfirmedNoonDuties, int ConfirmedEveningDuties,
        decimal ConfirmedHours, decimal OvertimeHours, decimal PaidLeaveDays, decimal UnpaidLeaveDays,
        int MachineRecordCount, int ManualRecordCount, int FlaggedCount, int UnconfirmedCount,
        int MissingPunchCount, int UnaccountedScheduleCount, bool ReadyForPayroll);

    private sealed record ScopeTotalItem(
        Guid Id, string Name, int StaffCount, int ConfirmedMainDays, int ConfirmedNoonDuties,
        int ConfirmedEveningDuties, decimal ConfirmedHours, decimal PaidLeaveDays,
        int FlaggedCount, int UnconfirmedCount, int UnaccountedScheduleCount, bool Completed);

    private sealed record MonthlyTotalsSummary(
        int TotalStaff, int ConfirmedMainDays, int ConfirmedNoonDuties, int ConfirmedEveningDuties,
        decimal ConfirmedHours, decimal OvertimeHours, decimal PaidLeaveDays, decimal UnpaidLeaveDays,
        int MachineRecords, int ManualRecords, int ConfirmedRecords, int FlaggedRecords,
        int UnconfirmedRecords, int MissingPunchRecords, int PendingOnCalls, int UnaccountedScheduledShifts);

    private sealed record MonthlyConsolidationResult(
        string PayMonth, string Status, Guid? TimesheetId, Guid? LockedBy, string? LockedByName, DateTime? LockedAt,
        DateOnly ConsolidationOpenDate, DateOnly StandardLockDate, DateOnly CorrectionDeadline,
        string WindowStatus, string? LockedReason, string? ConsolidationLockReason, bool CanLock,
        string Version, MonthlyTotalsSummary Totals, ScopeTotalItem[] FacilityTotals,
        ScopeTotalItem[] DepartmentTotals, StaffMonthlySummaryItem[] StaffSummaries,
        MonthlyExceptionItem[] Exceptions, string[] IncompleteScopes);

    private async Task<MonthlyConsolidationResult> BuildMonthlyConsolidation(
        string month, DateOnly start, DateOnly end, Guid? filterDeptId, Guid? filterFacilityId, CancellationToken ct)
    {
        var timesheet = await db.MonthlyTimesheets.AsNoTracking().SingleOrDefaultAsync(x => x.PayMonth == month, ct);
        string? lockedByName = null;
        if (timesheet?.LockedBy is Guid lockedById) {
            lockedByName = await db.Users.AsNoTracking().Where(x => x.UserId == lockedById).Select(x => x.FullName ?? x.Username).SingleOrDefaultAsync(ct);
        }

        var openDate = PayrollPeriodRules.GetConsolidationOpenDate(start.Year, start.Month);
        var standardLockDate = PayrollPeriodRules.GetStandardLockDate(start.Year, start.Month);
        var correctionDeadline = PayrollPeriodRules.GetCorrectionDeadline(start.Year, start.Month);
        var lockedReason = await access.LockReason(month, ct);
        var consolidationLockReason = await access.ConsolidationLockReason(month, ct);

        var isCurrentlyLocked = lockedReason is not null && timesheet?.Status == "locked";
        var windowStatus = isCurrentlyLocked ? "locked"
            : access.Today < openDate ? "early"
            : consolidationLockReason is not null ? "closed"
            : access.Today > standardLockDate ? "reopened" : "open";

        var departments = await db.Departments.AsNoTracking().Where(x => x.Status == "active").OrderBy(x => x.Name).ToArrayAsync(ct);
        var deptMap = departments.ToDictionary(x => x.DepartmentId, x => x.Name);
        var facilities = await db.ScheduleFacilities.AsNoTracking().Where(x => x.Status == "active").OrderBy(x => x.Name).ToArrayAsync(ct);
        var facilityMap = facilities.ToDictionary(x => x.Id, x => x.Name);

        var activeStaff = await db.Staff.AsNoTracking()
            .Where(x => x.Status == "active" && x.DateJoined <= end && (!x.DateLeft.HasValue || x.DateLeft >= start))
            .OrderBy(x => x.FullName)
            .ToArrayAsync(ct);
        var staffMap = activeStaff.ToDictionary(x => x.StaffId);

        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(x => x.WorkDate >= start && x.WorkDate <= end)
            .ToArrayAsync(ct);

        var onCalls = await db.OnCallShifts.AsNoTracking()
            .Where(x => x.ShiftDate >= start && x.ShiftDate <= end && x.Status != "cancelled" && x.Status != "rejected")
            .ToArrayAsync(ct);

        var leaveTypes = await db.LeaveTypes.AsNoTracking().ToDictionaryAsync(x => x.Code, x => x.IsPaid, StringComparer.OrdinalIgnoreCase, ct);
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.Status == "approved" && x.StartDate <= end && x.EndDate >= start)
            .ToArrayAsync(ct);

        var plans = await imports.PublishedPlans(start, end, ct);

        // Apply optional view filters for staff/records while keeping full awareness
        var filteredStaff = activeStaff
            .Where(x => !filterDeptId.HasValue || x.DepartmentId == filterDeptId)
            .ToArray();

        var recordsByStaff = records
            .Where(x => !filterFacilityId.HasValue || x.FacilityId == filterFacilityId)
            .ToLookup(x => x.StaffId);
        var onCallsByStaff = onCalls
            .Where(x => !filterFacilityId.HasValue || x.FacilityId == filterFacilityId)
            .ToLookup(x => x.StaffId);
        var leavesByStaff = leaves.ToLookup(x => x.StaffId);
        var plansByStaff = plans
            .Where(x => !filterFacilityId.HasValue || x.FacilityId == filterFacilityId)
            .ToLookup(x => x.StaffId);

        var exceptions = new List<MonthlyExceptionItem>();
        var staffSummaries = new List<StaffMonthlySummaryItem>();

        foreach (var person in filteredStaff) {
            var deptName = person.DepartmentId.HasValue ? deptMap.GetValueOrDefault(person.DepartmentId.Value) : null;
            var personRecords = recordsByStaff[person.StaffId].ToArray();
            var personDuties = onCallsByStaff[person.StaffId].ToArray();
            var personLeaves = leavesByStaff[person.StaffId].ToArray();
            var personPlans = plansByStaff[person.StaffId].ToArray();

            var leaveSessionCredited = new HashSet<(DateOnly Date, string Session)>();
            var leaveCoveredShifts = new HashSet<(DateOnly Date, string Shift)>();
            decimal paidLeaveDays = 0m;
            decimal unpaidLeaveDays = 0m;
            foreach (var lv in personLeaves) {
                var isPaid = !string.IsNullOrWhiteSpace(lv.PayerTypeSnapshot)
                    ? string.Equals(lv.PayerTypeSnapshot, "employer", StringComparison.OrdinalIgnoreCase)
                    : (leaveTypes.TryGetValue(lv.LeaveType, out var paidFlag) && paidFlag);
                var session = (lv.HalfDaySession ?? "full").Trim().ToLowerInvariant();
                for (var d = lv.StartDate < start ? start : lv.StartDate; d <= (lv.EndDate > end ? end : lv.EndDate); d = d.AddDays(1)) {
                    if (session == "morning") {
                        leaveCoveredShifts.Add((d, "morning"));
                    } else if (session == "afternoon") {
                        leaveCoveredShifts.Add((d, "afternoon"));
                        leaveCoveredShifts.Add((d, "evening"));
                    } else {
                        leaveCoveredShifts.Add((d, "morning"));
                        leaveCoveredShifts.Add((d, "afternoon"));
                        leaveCoveredShifts.Add((d, "noon"));
                        leaveCoveredShifts.Add((d, "evening"));
                    }
                }
                foreach (var (d, share) in LeaveRules.DailyShares(lv.StartDate, lv.EndDate, lv.TotalDays)) {
                    if (d < start || d > end) continue;
                    // Hỗ trợ 2 đơn nửa ngày (morning + afternoon) trong cùng 1 ngày cộng đủ 1.0 ngày.
                    if (session is "morning" or "afternoon") {
                        if (!leaveSessionCredited.Contains((d, "full")) && leaveSessionCredited.Add((d, session))) {
                            if (isPaid) paidLeaveDays += share;
                            else unpaidLeaveDays += share;
                        }
                    } else {
                        if (leaveSessionCredited.Add((d, "full"))
                            && !leaveSessionCredited.Contains((d, "morning"))
                            && !leaveSessionCredited.Contains((d, "afternoon"))) {
                            if (isPaid) paidLeaveDays += share;
                            else unpaidLeaveDays += share;
                        }
                    }
                }
            }
            paidLeaveDays = Math.Round(paidLeaveDays, 2, MidpointRounding.AwayFromZero);
            unpaidLeaveDays = Math.Round(unpaidLeaveDays, 2, MidpointRounding.AwayFromZero);

            // GB-06, GB-09 (Step 4): Multiple IN/OUT pairs on the same day do NOT count as multiple workdays
            var confirmedMainDates = personRecords
                .Where(x => x.ValidationStatus == "confirmed" && (x.ShiftType == "main" || string.IsNullOrEmpty(x.ShiftType)))
                .Select(x => x.WorkDate)
                .Distinct()
                .ToHashSet();

            var confirmedNoonDates = personRecords
                .Where(x => x.ValidationStatus == "confirmed" && x.ShiftType == "noon")
                .Select(x => x.WorkDate)
                .Concat(personDuties.Where(x => x.Status == "confirmed" && x.ShiftCategory == "noon").Select(x => x.ShiftDate))
                .Distinct()
                .ToHashSet();

            var confirmedEveningDates = personRecords
                .Where(x => x.ValidationStatus == "confirmed" && x.ShiftType == "evening")
                .Select(x => x.WorkDate)
                .Concat(personDuties.Where(x => x.Status == "confirmed" && x.ShiftCategory == "evening").Select(x => x.ShiftDate))
                .Distinct()
                .ToHashSet();

            var confirmedRecordIds = personRecords.Where(x => x.ValidationStatus == "confirmed").Select(x => x.AttendanceId).ToHashSet();
            var confirmedRecordHours = personRecords.Where(x => x.ValidationStatus == "confirmed").Sum(x => x.ActualHours ?? 0m);
            var standaloneDutyHours = personDuties
                .Where(x => x.Status == "confirmed" && (!x.AttendanceEvidenceId.HasValue || !confirmedRecordIds.Contains(x.AttendanceEvidenceId.Value)) && x.ShiftStart.HasValue && x.ShiftEnd.HasValue)
                .Sum(x => Math.Round((decimal)(x.ShiftEnd!.Value - x.ShiftStart!.Value).TotalHours, 2, MidpointRounding.AwayFromZero));

            var totalConfirmedHours = Math.Round(confirmedRecordHours + standaloneDutyHours, 2, MidpointRounding.AwayFromZero);
            var overtimeHours = OvertimeRules.ConfirmedHours(personRecords, personDuties,
                plans.Where(x => x.StaffId == person.StaffId && x.Shift == "evening").Select(x => x.Date));

            var machineCount = personRecords.Count(x => x.Source is "machine" or "fingerprint");
            var manualCount = personRecords.Count(x => x.Source == "manual");
            var flaggedRecords = personRecords.Where(x => x.ValidationStatus == "flagged").ToArray();
            var unconfirmedRecords = personRecords.Where(x => x.ValidationStatus is not ("confirmed" or "flagged")).ToArray();
            var pendingDuties = personDuties.Where(x => x.Status != "confirmed").ToArray();

            var missingPunchCount = personRecords.Count(x => {
                var p = ParsePairs(x);
                return p.Length == 0 || p.Any(pair => pair.In is null || pair.Out is null);
            });

            foreach (var rec in flaggedRecords) {
                var facName = rec.FacilityId.HasValue ? facilityMap.GetValueOrDefault(rec.FacilityId.Value) : null;
                exceptions.Add(new MonthlyExceptionItem(
                    $"rec-{rec.AttendanceId}", "flagged_record", "error", person.StaffId, person.StaffCode, person.FullName,
                    person.DepartmentId, deptName, rec.FacilityId, facName, rec.WorkDate, rec.ShiftType ?? "main",
                    rec.Note ?? "Bản ghi đang gắn cờ Cần đối chiếu (Flagged).", $"/attendance/records/{rec.AttendanceId}"));
            }

            foreach (var rec in unconfirmedRecords) {
                var facName = rec.FacilityId.HasValue ? facilityMap.GetValueOrDefault(rec.FacilityId.Value) : null;
                exceptions.Add(new MonthlyExceptionItem(
                    $"rec-{rec.AttendanceId}", "unconfirmed_record", "warning", person.StaffId, person.StaffCode, person.FullName,
                    person.DepartmentId, deptName, rec.FacilityId, facName, rec.WorkDate, rec.ShiftType ?? "main",
                    $"Bản ghi ở trạng thái '{rec.ValidationStatus}' chưa được xác nhận (Verify).", $"/attendance/records/{rec.AttendanceId}"));
            }

            foreach (var duty in pendingDuties) {
                var facName = duty.FacilityId.HasValue ? facilityMap.GetValueOrDefault(duty.FacilityId.Value) : null;
                exceptions.Add(new MonthlyExceptionItem(
                    $"duty-{duty.ShiftId}", "pending_on_call", "warning", person.StaffId, person.StaffCode, person.FullName,
                    person.DepartmentId, deptName, duty.FacilityId, facName, duty.ShiftDate, duty.ShiftCategory,
                    duty.ReviewNote ?? "Hồ sơ ca trực đang chờ xác nhận.", $"/attendance/on-call/{duty.ShiftId}"));
            }

            var plannedMainDates = personPlans
                .Where(x => x.Shift is "morning" or "afternoon")
                .Select(x => x.Date)
                .Distinct()
                .ToArray();

            var unaccountedSchedules = 0;
            foreach (var planGroup in personPlans.Where(x => x.Date <= access.Today).GroupBy(x => (x.Date, ShiftGroup: x.Shift is "morning" or "afternoon" ? "main" : x.Shift))) {
                var planDate = planGroup.Key.Date;
                var shiftGroup = planGroup.Key.ShiftGroup;
                var uncoveredShifts = planGroup.Where(p => !leaveCoveredShifts.Contains((planDate, p.Shift))).ToArray();
                if (uncoveredShifts.Length == 0) continue;
                var hasAnyRecordOrDuty = shiftGroup == "main"
                    ? personRecords.Any(x => x.WorkDate == planDate && (x.ShiftType == "main" || string.IsNullOrEmpty(x.ShiftType)))
                    : (personRecords.Any(x => x.WorkDate == planDate && x.ShiftType == shiftGroup)
                        || personDuties.Any(x => x.ShiftDate == planDate && x.ShiftCategory == shiftGroup));
                if (!hasAnyRecordOrDuty) {
                    unaccountedSchedules++;
                    var firstPlan = uncoveredShifts[0];
                    var facName = facilityMap.GetValueOrDefault(firstPlan.FacilityId);
                    exceptions.Add(new MonthlyExceptionItem(
                        $"plan-{firstPlan.Id}", "unaccounted_schedule", "error", person.StaffId, person.StaffCode, person.FullName,
                        person.DepartmentId, deptName, firstPlan.FacilityId, facName, planDate, shiftGroup,
                        "Ca làm việc đã công bố trên lịch nhưng chưa có chấm công hoặc đơn nghỉ phép đối ứng.",
                        $"/attendance/records/new?staffId={person.StaffId}&facilityId={firstPlan.FacilityId}&date={planDate:yyyy-MM-dd}&shift={shiftGroup}"));
                }
            }

            var totalMissingPunches = missingPunchCount + unaccountedSchedules;
            var totalUnconfirmed = unconfirmedRecords.Length + pendingDuties.Length;
            var ready = flaggedRecords.Length == 0 && totalUnconfirmed == 0 && unaccountedSchedules == 0;

            staffSummaries.Add(new StaffMonthlySummaryItem(
                person.StaffId, person.StaffCode, person.FullName, person.DepartmentId, deptName,
                plannedMainDates.Length, confirmedMainDates.Count, confirmedNoonDates.Count, confirmedEveningDates.Count,
                totalConfirmedHours, overtimeHours, paidLeaveDays, unpaidLeaveDays,
                machineCount, manualCount, flaggedRecords.Length, totalUnconfirmed,
                totalMissingPunches, unaccountedSchedules, ready));
        }

        // Chỉ tổng hợp bản ghi thuộc nhân sự đang hoạt động trong kỳ để tránh deadlock khóa tháng bởi nhân sự đã inactive.
        var activeStaffIdSet = filteredStaff.Select(s => s.StaffId).ToHashSet();
        var facilityTotals = facilities
            .Where(f => !filterFacilityId.HasValue || f.Id == filterFacilityId)
            .Select(f => {
                var facRecords = records.Where(r => activeStaffIdSet.Contains(r.StaffId) && r.FacilityId == f.Id && (!filterDeptId.HasValue || r.DepartmentId == filterDeptId)).ToArray();
                var facDuties = onCalls.Where(d => activeStaffIdSet.Contains(d.StaffId) && d.FacilityId == f.Id && (!filterDeptId.HasValue || d.DepartmentId == filterDeptId)).ToArray();
                var facPlans = plans.Where(p => activeStaffIdSet.Contains(p.StaffId) && p.FacilityId == f.Id && p.Date <= access.Today
                    && (!filterDeptId.HasValue || (staffMap.TryGetValue(p.StaffId, out var st) && st.DepartmentId == filterDeptId))).ToArray();
                var facStaffIds = facRecords.Select(r => r.StaffId).Concat(facDuties.Select(d => d.StaffId)).Concat(facPlans.Select(p => p.StaffId)).Distinct().ToArray();
                var mainDays = facRecords.Where(r => r.ValidationStatus == "confirmed" && r.ShiftType == "main").Select(r => (r.StaffId, r.WorkDate)).Distinct().Count();
                var noonDuties = facRecords.Where(r => r.ValidationStatus == "confirmed" && r.ShiftType == "noon").Select(r => (r.StaffId, r.WorkDate))
                    .Concat(facDuties.Where(d => d.Status == "confirmed" && d.ShiftCategory == "noon").Select(d => (d.StaffId, d.ShiftDate))).Distinct().Count();
                var eveningDuties = facRecords.Where(r => r.ValidationStatus == "confirmed" && r.ShiftType == "evening").Select(r => (r.StaffId, r.WorkDate))
                    .Concat(facDuties.Where(d => d.Status == "confirmed" && d.ShiftCategory == "evening").Select(d => (d.StaffId, d.ShiftDate))).Distinct().Count();
                var hours = Math.Round(facRecords.Where(r => r.ValidationStatus == "confirmed").Sum(r => r.ActualHours ?? 0m), 2, MidpointRounding.AwayFromZero);
                var flagged = facRecords.Count(r => r.ValidationStatus == "flagged");
                var unconfirmed = facRecords.Count(r => r.ValidationStatus is not ("confirmed" or "flagged")) + facDuties.Count(d => d.Status != "confirmed");
                var unaccounted = exceptions.Count(e => e.Category == "unaccounted_schedule" && e.FacilityId == f.Id);
                return new ScopeTotalItem(f.Id, f.Name, facStaffIds.Length, mainDays, noonDuties, eveningDuties, hours, 0m,
                    flagged, unconfirmed, unaccounted, flagged == 0 && unconfirmed == 0 && unaccounted == 0);
            }).ToArray();

        var departmentTotals = departments
            .Where(d => !filterDeptId.HasValue || d.DepartmentId == filterDeptId)
            .Select(d => {
                var deptStaff = staffSummaries.Where(s => s.DepartmentId == d.DepartmentId).ToArray();
                var flagged = deptStaff.Sum(s => s.FlaggedCount);
                var unconfirmed = deptStaff.Sum(s => s.UnconfirmedCount);
                var unaccounted = deptStaff.Sum(s => s.UnaccountedScheduleCount);
                return new ScopeTotalItem(
                    d.DepartmentId, d.Name, deptStaff.Length,
                    deptStaff.Sum(s => s.ConfirmedMainDays),
                    deptStaff.Sum(s => s.ConfirmedNoonDuties),
                    deptStaff.Sum(s => s.ConfirmedEveningDuties),
                    Math.Round(deptStaff.Sum(s => s.ConfirmedHours), 2, MidpointRounding.AwayFromZero),
                    deptStaff.Sum(s => s.PaidLeaveDays),
                    flagged, unconfirmed, unaccounted,
                    flagged == 0 && unconfirmed == 0 && unaccounted == 0);
            }).ToArray();

        var incompleteScopes = departmentTotals.Where(d => !d.Completed).Select(d => d.Name)
            .Concat(facilityTotals.Where(f => !f.Completed).Select(f => f.Name))
            .Distinct()
            .ToArray();

        var totals = new MonthlyTotalsSummary(
            TotalStaff: staffSummaries.Count,
            ConfirmedMainDays: staffSummaries.Sum(x => x.ConfirmedMainDays),
            ConfirmedNoonDuties: staffSummaries.Sum(x => x.ConfirmedNoonDuties),
            ConfirmedEveningDuties: staffSummaries.Sum(x => x.ConfirmedEveningDuties),
            ConfirmedHours: Math.Round(staffSummaries.Sum(x => x.ConfirmedHours), 2, MidpointRounding.AwayFromZero),
            OvertimeHours: Math.Round(staffSummaries.Sum(x => x.OvertimeHours), 2, MidpointRounding.AwayFromZero),
            PaidLeaveDays: staffSummaries.Sum(x => x.PaidLeaveDays),
            UnpaidLeaveDays: staffSummaries.Sum(x => x.UnpaidLeaveDays),
            MachineRecords: staffSummaries.Sum(x => x.MachineRecordCount),
            ManualRecords: staffSummaries.Sum(x => x.ManualRecordCount),
            ConfirmedRecords: records.Count(x => activeStaffIdSet.Contains(x.StaffId) && x.ValidationStatus == "confirmed" && (!filterDeptId.HasValue || x.DepartmentId == filterDeptId) && (!filterFacilityId.HasValue || x.FacilityId == filterFacilityId)),
            FlaggedRecords: staffSummaries.Sum(x => x.FlaggedCount),
            UnconfirmedRecords: records.Count(x => activeStaffIdSet.Contains(x.StaffId) && x.ValidationStatus is not ("confirmed" or "flagged") && (!filterDeptId.HasValue || x.DepartmentId == filterDeptId) && (!filterFacilityId.HasValue || x.FacilityId == filterFacilityId)),
            MissingPunchRecords: staffSummaries.Sum(x => x.MissingPunchCount),
            PendingOnCalls: onCalls.Count(x => activeStaffIdSet.Contains(x.StaffId) && x.Status != "confirmed" && (!filterDeptId.HasValue || x.DepartmentId == filterDeptId) && (!filterFacilityId.HasValue || x.FacilityId == filterFacilityId)),
            UnaccountedScheduledShifts: staffSummaries.Sum(x => x.UnaccountedScheduleCount)
        );

        var version = AttendanceRules.Version(new {
            month,
            timesheetStatus = timesheet?.Status ?? "draft",
            timesheetLockedAt = timesheet?.LockedAt,
            totals,
            exceptionIds = exceptions.Select(x => x.Id).OrderBy(x => x).ToArray()
        });

        var canLock = consolidationLockReason is null
            && !isCurrentlyLocked
            && exceptions.Count == 0
            && incompleteScopes.Length == 0;

        return new MonthlyConsolidationResult(
            PayMonth: month,
            Status: isCurrentlyLocked ? "locked" : (timesheet?.Status == "locked" ? "reopened" : (timesheet?.Status ?? "draft")),
            TimesheetId: timesheet?.TimesheetId,
            LockedBy: timesheet?.LockedBy,
            LockedByName: lockedByName,
            LockedAt: timesheet?.LockedAt,
            ConsolidationOpenDate: openDate,
            StandardLockDate: standardLockDate,
            CorrectionDeadline: correctionDeadline,
            WindowStatus: windowStatus,
            LockedReason: lockedReason,
            ConsolidationLockReason: consolidationLockReason,
            CanLock: canLock,
            Version: version,
            Totals: totals,
            FacilityTotals: facilityTotals,
            DepartmentTotals: departmentTotals,
            StaffSummaries: staffSummaries.ToArray(),
            Exceptions: exceptions.OrderBy(x => x.Date).ThenBy(x => x.StaffCode).ToArray(),
            IncompleteScopes: incompleteScopes
        );
    }

    private static void RequireHrStaffWithMsg38(ClaimsPrincipal user)
    {
        if (!user.IsInRole("hr_staff"))
            throw new AppException(403, "Bạn không có quyền truy cập chức năng hoặc thực hiện nghiệp vụ chấm công này.");
    }

    private async Task MarkTimesheetReopenedIfModified(string month, DateTime now, CancellationToken ct)
    {
        var ts = await db.MonthlyTimesheets.SingleOrDefaultAsync(x => x.PayMonth == month && x.Status == "locked", ct);
        if (ts is not null) {
            ts.Status = "reopened";
            ts.UpdatedAt = now;
        }
    }

    private static AttendanceTimePair[] ParsePairs(AttendanceRecord record)
        => record.TimePairsJson is null
            ? (record.CheckIn.HasValue || record.CheckOut.HasValue ? [new AttendanceTimePair(record.CheckIn, record.CheckOut)] : [])
            : (JsonSerializer.Deserialize<AttendanceTimePair[]>(record.TimePairsJson) ?? []);

    private static (object[] Discrepancies, string SuggestedClassification, bool SupervisorConfirmed, string? SupervisorEvidence) InspectDiscrepancies(
        AttendanceRecord record,
        AttendanceTimePair[] pairs,
        AttendanceTimePair[] machinePairs,
        AttendanceImportRow? importRow,
        (Guid Id, Guid StaffId, Guid FacilityId, DateOnly Date, string Shift)[] plans,
        IReadOnlyDictionary<Guid, ScheduleAssignment> liveAssignments,
        bool hasApprovedLeave,
        (string Category, string? SupervisorEvidence, string? Status)[] onCalls)
    {
        var list = new List<(string Code, string Label, string Severity)>();

        string? supervisorEvidence = onCalls.Select(x => x.SupervisorEvidence).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
            ?? liveAssignments.Values.Select(x => x.PatientEvidence).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        if (supervisorEvidence is null && record.ReconcileNote is not null) {
            var marker = "[Xác nhận quản lý:";
            var idx = record.ReconcileNote.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) {
                var endIdx = record.ReconcileNote.IndexOf(']', idx);
                supervisorEvidence = endIdx > idx
                    ? record.ReconcileNote[(idx + marker.Length)..endIdx].Trim()
                    : record.ReconcileNote[(idx + marker.Length)..].Trim();
            }
        }
        var supervisorConfirmed = !string.IsNullOrWhiteSpace(supervisorEvidence)
            || liveAssignments.Values.Any(x => x.PatientConfirmed);

        if (pairs.Length == 0 || pairs.Any(x => x.In is null || x.Out is null)) {
            list.Add(("missing_punch", "Thiếu lượt chấm công Vào hoặc Ra.", "error"));
        }
        if (hasApprovedLeave) {
            list.Add(("leave_conflict", "Ngày làm việc trùng với đơn nghỉ phép đã được duyệt.", "error"));
        }
        if (importRow?.ErrorCode == "repeated_time_pairs" || (machinePairs.Length > 1 && machinePairs.Distinct().Count() != machinePairs.Length)) {
            list.Add(("duplicate_shift", "Máy chấm công xuất lặp cặp giờ Vào/Ra giống nhau (chỉ tính thời lượng 1 lần).", "warning"));
        }
        if (importRow?.ReportedHours is decimal rep && record.ActualHours is decimal act && Math.Abs(rep - act) > 0.05m) {
            list.Add(("source_mismatch", $"Tổng giờ máy báo ({rep:0.##}h) khác thời lượng thực tế ({act:0.##}h).", "warning"));
        }

        var candidateShifts = (record.ShiftType ?? "main") == "main" ? new[] { "morning", "afternoon" } : [record.ShiftType!];
        var matchingPlans = plans.Where(x => candidateShifts.Contains(x.Shift)).ToArray();
        var completePairs = pairs.Where(x => x.In.HasValue && x.Out.HasValue).OrderBy(x => x.In).ToArray();
        var workedShifts = candidateShifts.Where(shift => {
            var (from, to) = ScheduleRules.Hours(record.WorkDate, shift);
            return completePairs.Any(pair => pair.In < record.WorkDate.ToDateTime(to) && pair.Out > record.WorkDate.ToDateTime(from));
        }).ToArray();

        if (plans.Length == 0) {
            list.Add(("source_mismatch", "Chưa có lịch phân công đã công bố cho nhân viên trong ngày này.", "warning"));
        } else if (matchingPlans.Length == 0 || (completePairs.Length > 0 && workedShifts.Any(ws => !matchingPlans.Any(p => p.Shift == ws)))) {
            list.Add(("source_mismatch", "Loại ca hoặc buổi chấm công chưa khớp với ca làm việc đã công bố trên lịch.", "warning"));
        } else if (record.FacilityId.HasValue && (matchingPlans.Where(p => workedShifts.Contains(p.Shift)).Any(x => x.FacilityId != record.FacilityId) || matchingPlans.All(x => x.FacilityId != record.FacilityId))) {
            list.Add(("source_mismatch", "Cơ sở ghi nhận chấm công khác với cơ sở phân công trên lịch.", "error"));
        }

        // Check missing session punch or seasonal late/early against scheduled clinic hours
        int computedLateMinutes = 0;
        int computedEarlyMinutes = 0;
        foreach (var plan in matchingPlans.Where(p => !record.FacilityId.HasValue || p.FacilityId == record.FacilityId)) {
            var (planStart, planEnd) = ScheduleRules.Hours(record.WorkDate, plan.Shift);
            var sessionPairs = completePairs
                .Where(p => p.In!.Value.TimeOfDay < planEnd.ToTimeSpan() && p.Out!.Value.TimeOfDay > planStart.ToTimeSpan())
                .ToArray();
            if (sessionPairs.Length == 0 && completePairs.Length > 0 && (record.ShiftType ?? "main") == "main") {
                list.Add(("missing_punch", $"Thiếu cặp giờ Vào/Ra cho ca {ScheduleRules.ShiftName(plan.Shift)} ({planStart:HH\\:mm}–{planEnd:HH\\:mm}) theo lịch phân công.", "error"));
            } else if (sessionPairs.Length > 0) {
                var firstIn = sessionPairs.Min(p => p.In!.Value.TimeOfDay);
                var lastOut = sessionPairs.Max(p => p.Out!.Value.TimeOfDay);
                if (firstIn > planStart.ToTimeSpan())
                    computedLateMinutes += (int)Math.Round((firstIn - planStart.ToTimeSpan()).TotalMinutes);
                if (lastOut < planEnd.ToTimeSpan() && !(record.ShiftType == "evening"))
                    computedEarlyMinutes += (int)Math.Round((planEnd.ToTimeSpan() - lastOut).TotalMinutes);
            }
        }

        var checkOut = pairs.Where(x => x.Out.HasValue).Select(x => x.Out!.Value).DefaultIfEmpty().Max();
        if (record.ShiftType == "evening" && checkOut != default) {
            var plannedEveningEnd = ScheduleRules.Hours(record.WorkDate, "evening").End.ToTimeSpan();
            if (checkOut.TimeOfDay < plannedEveningEnd) {
                if (!supervisorConfirmed)
                    list.Add(("early_evening_unconfirmed", "Ca tối kết thúc sớm trước 19:00 nhưng chưa có xác nhận của quản lý trực.", "error"));
                else
                    list.Add(("late_early", "Ca tối kết thúc sớm (đã có xác nhận của quản lý trực).", "info"));
            }
        }

        if ((importRow?.LateMinutes ?? 0m) > 0m || (importRow?.EarlyMinutes ?? 0m) > 0m) {
            list.Add(("late_early", $"Ghi nhận đi muộn {importRow?.LateMinutes ?? 0m:0} phút / về sớm {importRow?.EarlyMinutes ?? 0m:0} phút.", "warning"));
        } else if (computedLateMinutes > 0 || computedEarlyMinutes > 0) {
            list.Add(("late_early", $"Lệch giờ chuẩn phòng khám: đi muộn {computedLateMinutes} phút / về sớm {computedEarlyMinutes} phút.", "warning"));
        }

        var suggested = list.FirstOrDefault().Code ?? "matched";
        return (
            list.Select(x => (object)new { code = x.Code, label = x.Label, severity = x.Severity }).ToArray(),
            suggested,
            supervisorConfirmed,
            supervisorEvidence
        );
    }

    private static string ComputeRecordVersion(
        AttendanceRecord record,
        IEnumerable<(Guid Id, Guid StaffId, Guid FacilityId, DateOnly Date, string Shift)> plans,
        IEnumerable<ScheduleAssignment> liveAssignments,
        IEnumerable<Guid> leaveIds,
        IEnumerable<(Guid ShiftId, string? Status, string? SupervisorEvidence)> onCalls)
        => AttendanceRules.Version(new {
            record.AttendanceId,
            record.StaffId,
            record.FacilityId,
            record.WorkDate,
            record.ShiftType,
            record.CheckIn,
            record.CheckOut,
            record.ActualHours,
            record.Source,
            record.ValidationStatus,
            record.TimePairsJson,
            record.ReconciledBy,
            record.ReconciledAt,
            record.ReconcileNote,
            record.ConfirmedBy,
            record.ConfirmedAt,
            plans = plans.OrderBy(x => x.Id).Select(x => new { x.Id, x.FacilityId, x.Date, x.Shift }),
            live = liveAssignments.OrderBy(x => x.Id).Select(x => new { x.Id, x.Cancelled, x.PatientConfirmed, x.PatientEvidence, x.ActualEndAt }),
            leaves = leaveIds.OrderBy(x => x),
            onCalls = onCalls.OrderBy(x => x.ShiftId).Select(x => new { x.ShiftId, x.Status, x.SupervisorEvidence })
        });

    private static object RecordSnapshot(AttendanceRecord record, string? action = null) => new {
        record.AttendanceId,
        record.StaffId,
        record.DepartmentId,
        record.FacilityId,
        record.WorkDate,
        record.ShiftType,
        record.CheckIn,
        record.CheckOut,
        record.ActualHours,
        record.Source,
        status = record.ValidationStatus,
        record.Note,
        record.ReconcileNote,
        record.ReconciledBy,
        record.ReconciledAt,
        record.ConfirmedBy,
        record.ConfirmedAt,
        action,
        pairs = ParsePairs(record)
    };

    private void WriteAudit(ClaimsPrincipal user, string action, string entityType, Guid entityId, object? oldValue, object? newValue)
    {
        if (audit is not null) {
            audit.Log(action, entityType, entityId, oldValue, newValue);
            return;
        }
        var actorId = Guid.TryParse(user.FindFirstValue("sub"), out var parsed) ? parsed : (Guid?)null;
        var username = user.FindFirstValue("name") ?? user.Identity?.Name ?? actorId?.ToString();
        db.AuditLogs.Add(new AuditLog {
            LogId = Guid.NewGuid(),
            UserId = actorId,
            Username = username,
            Action = action,
            Module = entityType == "MonthlyTimesheet" ? "payroll" : "attendance",
            EntityType = entityType,
            EntityId = entityId,
            OldValue = oldValue is null ? null : JsonSerializer.Serialize(oldValue),
            NewValue = newValue is null ? null : JsonSerializer.Serialize(newValue),
            CreatedAt = access.Now.UtcDateTime
        });
    }
}
