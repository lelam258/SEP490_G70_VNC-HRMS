using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Models;
using Vnc.HRMS.Models.Organization;

namespace Vnc.HRMS.Services.Rules;

/// <summary>
/// Business rules for payroll periods consolidation, calculation, review, locking, and reopening.
/// Implements GB-52 (Consolidation and lock schedule) and GB-26 (Controlled corrections / reopen).
/// </summary>
public static class PayrollPeriodRules
{
    // Duty and overtime lines are already included in the payslip allowance total.
    public static (decimal Gross, decimal TaxableGross) Income(
        decimal basePay, decimal commission, decimal allowancesAndDuties, decimal maternityPay)
    {
        var gross = Math.Round(basePay + commission + allowancesAndDuties, 2, MidpointRounding.AwayFromZero);
        return (gross, Math.Max(0m, gross - maternityPay));
    }

    public static (decimal InsuranceSalary, bool ChargeUnionFee) ContributionInputs(
        decimal? insuranceBasis, decimal taxableGrossPay, bool insuranceExempt, decimal unionFee)
    {
        if (insuranceBasis is null || taxableGrossPay <= 0m) return (0m, false);
        return (insuranceExempt ? 0m : insuranceBasis.Value, taxableGrossPay > unionFee);
    }

    public static readonly string[] ValidReviewStatuses =
    [
        "pending",
        "reviewed",
        "needs_hr",
        "needs_attendance",
        "needs_procedure"
    ];

    /// <summary>
    /// Kỳ lương đã khóa sổ (finalized/locked/exported) thì mọi dữ liệu tác động tới kỳ đều chỉ đọc.
    /// Kỳ "approved" (đã xác nhận, chưa chốt) vẫn được chỉnh sửa.
    /// </summary>
    public static readonly string[] LockedStatuses = ["locked", "finalized", "exported", "paid"];

    public static bool IsLockedStatus(string? status)
        => status is not null && LockedStatuses.Contains(status.Trim().ToLowerInvariant());

    /// <summary>Kỳ đã được kế toán xác nhận (approved) là phiếu lương đã phát hành cho nhân viên; kỳ đã chốt vẫn được xem.</summary>
    public static readonly string[] ReleasedStatuses = ["approved", "confirmed", "finalized", "locked", "paid", "exported"];

    public static bool IsReleasedStatus(string? status)
        => status is not null && ReleasedStatuses.Contains(status.Trim().ToLowerInvariant());

    /// <summary>Nhân viên chỉ gửi thắc mắc khi phiếu đã phát hành và kỳ chưa chốt (approved); chốt rồi thì không thắc mắc được nữa.</summary>
    public static bool IsOpenForInquiry(string? status)
        => status is not null && status.Trim().ToLowerInvariant() is "approved" or "confirmed";

    /// <summary>Công tính theo bước 0,5 (nửa công khi làm ≤ 4,5 giờ), không nhận số lẻ như 1,997.</summary>
    public static bool IsHalfDayStep(decimal days) => days * 2m == decimal.Truncate(days * 2m);

    /// <summary>Ca trực đếm theo từng ca nguyên.</summary>
    public static bool IsWholeCount(decimal count) => count == decimal.Truncate(count);

    public static (int Year, int Month) ParsePayMonth(string payMonth)
    {
        var parts = payMonth.Trim().Split('-');
        return (int.Parse(parts[0]), int.Parse(parts[1]));
    }

    /// <summary>
    /// GB-52: Consolidation opens 2 calendar days before month-end.
    /// E.g. For March (31 days), opens March 29.
    /// </summary>
    public static DateOnly GetConsolidationOpenDate(int year, int month)
    {
        var daysInMonth = DateTime.DaysInMonth(year, month);
        return new DateOnly(year, month, daysInMonth).AddDays(-2);
    }

    /// <summary>
    /// GB-52: Routine editing locks at the end of day 5 of the following month.
    /// E.g. For March 2026, locks at end of April 5, 2026.
    /// </summary>
    public static DateOnly GetStandardLockDate(int year, int month)
    {
        var nextMonth = new DateOnly(year, month, 1).AddMonths(1);
        return new DateOnly(nextMonth.Year, nextMonth.Month, 5);
    }

    /// <summary>
    /// GB-26: Correction deadline is through the end of day 12 of the following month.
    /// E.g. For March 2026, correction deadline is April 12, 2026.
    /// </summary>
    public static DateOnly GetCorrectionDeadline(int year, int month)
    {
        var nextMonth = new DateOnly(year, month, 1).AddMonths(1);
        return new DateOnly(nextMonth.Year, nextMonth.Month, 12);
    }

    /// <summary>
    /// GB-26: Correction window is open from day 6 through end of day 12 of following month.
    /// </summary>
    public static bool IsWithinCorrectionWindow(int year, int month, DateOnly today)
    {
        var nextMonth = new DateOnly(year, month, 1).AddMonths(1);
        var day6 = new DateOnly(nextMonth.Year, nextMonth.Month, 6);
        var day12 = new DateOnly(nextMonth.Year, nextMonth.Month, 12);
        return today >= day6 && today <= day12;
    }

    /// <summary>
    /// GB-26 / MSG48: Returns true if the date is strictly past the correction deadline (day 12 of following month).
    /// </summary>
    public static bool IsAfterCorrectionDeadline(int year, int month, DateOnly today)
    {
        var deadline = GetCorrectionDeadline(year, month);
        return today > deadline;
    }

    /// <summary>
    /// Chỉ tạo kỳ lương trong thời gian tổng hợp của tháng: từ 2 ngày trước cuối tháng
    /// đến hạn điều chỉnh (ngày 12 tháng sau). Tháng cũ đã quá hạn hoặc tháng chưa tới đều bị chặn.
    /// </summary>
    public static void EnsureCanCreatePeriod(int year, int month, DateOnly today)
    {
        var openDate = GetConsolidationOpenDate(year, month);
        if (today < openDate)
            throw new AppException(400, $"Chưa đến thời gian tổng hợp lương tháng {month:00}/{year} (từ {openDate:dd/MM/yyyy}).");
        var deadline = GetCorrectionDeadline(year, month);
        if (today > deadline)
            throw new AppException(400, $"Tháng {month:00}/{year} đã quá hạn tổng hợp lương ({deadline:dd/MM/yyyy}), không thể tạo kỳ lương.");
    }

    /// <summary>
    /// Decodes per-payslip accountant review state stored in DeptApprovedAt / DeptRejectedReason.
    /// </summary>
    public static (string ReviewStatus, string? ReviewNote) ParseReviewState(
        string? payslipStatus,
        DateTime? deptApprovedAt,
        string? deptRejectedReason)
    {
        if (!string.IsNullOrWhiteSpace(deptRejectedReason))
        {
            var trimmed = deptRejectedReason.Trim();
            foreach (var status in ValidReviewStatuses)
            {
                var prefix = $"[{status}]";
                if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var note = trimmed[prefix.Length..].Trim();
                    return (status, string.IsNullOrWhiteSpace(note) ? null : note);
                }
            }
            return ("needs_hr", trimmed);
        }

        if (deptApprovedAt.HasValue)
        {
            return ("reviewed", null);
        }

        var norm = payslipStatus?.Trim().ToLowerInvariant();
        if (norm is "approved" or "finalized" or "locked")
        {
            return ("reviewed", null);
        }

        return ("pending", null);
    }

    public static string? EncodeReviewReason(string reviewStatus, string? note)
    {
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (reviewStatus == "reviewed")
        {
            return trimmed is null ? null : $"[reviewed] {trimmed}";
        }
        return trimmed is null ? $"[{reviewStatus}]" : $"[{reviewStatus}] {trimmed}";
    }

    public sealed record StaffAttendanceCalculationMetrics(
        decimal MainWorkDays,
        decimal PaidLeaveDays,
        decimal UnpaidLeaveDays,
        decimal TotalWorkDays,
        decimal NoonDutyCount,
        decimal EveningDutyCount,
        decimal OvertimeHours,
        decimal OnCallDays,
        bool HasUnconfirmedAttendance,
        decimal MaternityCalendarDays = 0m,
        decimal MaternityMonthRatio = 0m,
        decimal LeaveDaysWithoutSalary = 0m,
        IReadOnlyDictionary<string, decimal>? LeaveDaysByType = null
    );

    public static List<PayslipLeaveDto> PayslipLeaves(
        StaffAttendanceCalculationMetrics metrics, IEnumerable<LeaveType> types)
    {
        var days = metrics.LeaveDaysByType ?? new Dictionary<string, decimal>();
        var catalog = types.ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
        string[] preferred = ["annual", "personal_paid", "holiday", "sick", "maternity", "unpaid"];
        var rows = new List<PayslipLeaveDto>();
        foreach (var code in preferred.Concat(catalog.Keys).Concat(days.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            catalog.TryGetValue(code, out var type);
            var used = days.TryGetValue(code, out var count);
            if (!used && type?.Status != "active")
            {
                if (code == "holiday" && !catalog.ContainsKey("public_holiday") && !days.ContainsKey("public_holiday"))
                    rows.Add(new(code, "Nghỉ lễ, Tết", null, null));
                continue;
            }
            rows.Add(new(code, type?.Name ?? code, type?.IsPaid ?? false,
                Math.Round(count, 2, MidpointRounding.AwayFromZero)));
        }
        return rows;
    }

    /// <summary>Số ngày làm việc nghỉ không hưởng lương (kể cả nghỉ thai sản) từ mức này trở lên thì tháng đó không đóng bảo hiểm.</summary>
    public const decimal InsuranceExemptLeaveDays = 14m;

    /// <summary>
    /// Người lao động không làm việc và không hưởng lương từ 14 ngày làm việc trở lên trong tháng
    /// (nghỉ không lương, nghỉ ốm, nghỉ thai sản…) thì cả người lao động và phòng khám không đóng BHXH, BHYT, BHTN tháng đó.
    /// </summary>
    public static bool IsInsuranceExemptMonth(StaffAttendanceCalculationMetrics metrics)
        => metrics.LeaveDaysWithoutSalary >= InsuranceExemptLeaveDays;

    /// <summary>
    /// Aggregates confirmed workdays, duties, overtime hours, and approved leave for a single staff member in a month.
    /// Implements GB-09 / GB-16: only confirmed attendance/on-call records and approved leaves count toward payroll.
    /// </summary>
    public static StaffAttendanceCalculationMetrics ComputeStaffAttendanceMetrics(
        DateOnly monthStart,
        DateOnly monthEnd,
        IEnumerable<AttendanceRecord> records,
        IEnumerable<OnCallShift> onCallShifts,
        IEnumerable<LeaveRequest> approvedLeaves,
        IReadOnlyDictionary<string, bool> leaveTypesIsPaid,
        IEnumerable<DateOnly>? scheduledNightDates = null)
    {
        var recList = records as IReadOnlyList<AttendanceRecord> ?? records.ToArray();
        var shiftList = onCallShifts as IReadOnlyList<OnCallShift> ?? onCallShifts.ToArray();

        var confirmedMain = recList
            .Where(r => r.ValidationStatus == "confirmed" && (string.IsNullOrEmpty(r.ShiftType) || r.ShiftType == "main"))
            .ToArray();

        decimal mainWorkDays = 0m;
        var mainDates = new HashSet<DateOnly>();

        foreach (var dayGroup in confirmedMain.GroupBy(r => r.WorkDate))
        {
            mainDates.Add(dayGroup.Key);
            var dayHours = dayGroup.Sum(x => x.ActualHours ?? 8m);
            mainWorkDays += (dayHours > 0m && dayHours <= 4.5m) ? 0.5m : 1.0m;
        }

        var leaveDates = new HashSet<DateOnly>();
        var maternityDates = new HashSet<DateOnly>();
        var daysByType = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        decimal paidLeaveDays = 0m;
        decimal unpaidLeaveDays = 0m;
        decimal leaveDaysWithoutSalary = 0m;
        foreach (var lv in approvedLeaves)
        {
            var isMaternity = string.Equals(lv.LeaveType, "maternity", StringComparison.OrdinalIgnoreCase);
            // Phòng khám không trả lương ngày nghỉ: chỉ loại nghỉ được cấu hình is_paid = 1 mới tính công.
            // Mã loại nghỉ không có trong danh mục cũng coi là không lương.
            var isPaid = leaveTypesIsPaid.TryGetValue(lv.LeaveType, out var paidFlag) && paidFlag;
            if (isMaternity)
            {
                var mFrom = lv.StartDate < monthStart ? monthStart : lv.StartDate;
                var mTo = lv.EndDate > monthEnd ? monthEnd : lv.EndDate;
                for (var d = mFrom; d <= mTo; d = d.AddDays(1)) maternityDates.Add(d);
            }

            // Số ngày nghỉ lấy theo total_days đã đếm theo lịch lúc gửi đơn, phân bổ vào từng ngày của tháng.
            foreach (var (d, singleHalfDay) in LeaveRules.DailyShares(lv.StartDate, lv.EndDate, lv.TotalDays))
            {
                if (d < monthStart || d > monthEnd) continue;
                if (!leaveDates.Add(d)) continue;

                // Nghỉ thai sản do BHXH chi trả, phòng khám không trả lương nên luôn tính là ngày không hưởng lương.
                if (!isPaid || isMaternity)
                {
                    leaveDaysWithoutSalary += singleHalfDay;
                }

                // Count each share in exactly the same bucket used by the payslip totals.
                if (isPaid && mainDates.Contains(d)) continue;
                daysByType[lv.LeaveType] = daysByType.GetValueOrDefault(lv.LeaveType) + singleHalfDay;
                if (isPaid) paidLeaveDays += singleHalfDay;
                else unpaidLeaveDays += singleHalfDay;
            }
        }

        int daysInMonth = DateTime.DaysInMonth(monthStart.Year, monthStart.Month);
        decimal maternityCalendarDays = maternityDates.Count;
        decimal maternityMonthRatio = maternityCalendarDays <= 0m
            ? 0m
            : (maternityCalendarDays >= daysInMonth ? 1m : maternityCalendarDays / daysInMonth);

        var noonDates = recList
            .Where(r => r.ValidationStatus == "confirmed" && r.ShiftType == "noon")
            .Select(r => r.WorkDate)
            .Concat(shiftList.Where(o => o.Status == "confirmed" && o.ShiftCategory == "noon").Select(o => o.ShiftDate))
            .Distinct()
            .Count();

        var eveningDates = recList
            .Where(r => r.ValidationStatus == "confirmed" && r.ShiftType == "evening")
            .Select(r => r.WorkDate)
            .Concat(shiftList.Where(o => o.Status == "confirmed" && o.ShiftCategory == "evening").Select(o => o.ShiftDate))
            .Distinct()
            .Count();

        decimal totalOvertimeHours = OvertimeRules.ConfirmedHours(recList, shiftList, scheduledNightDates);
        paidLeaveDays = Math.Round(paidLeaveDays, 2, MidpointRounding.AwayFromZero);
        decimal totalWorkDays = mainWorkDays + paidLeaveDays;
        decimal onCallDays = noonDates + eveningDates;
        bool hasUnconfirmed = recList.Any(r => r.ValidationStatus != "confirmed")
            || shiftList.Any(o => o.Status != "confirmed");

        return new StaffAttendanceCalculationMetrics(
            MainWorkDays: mainWorkDays,
            PaidLeaveDays: Math.Round(paidLeaveDays, 2, MidpointRounding.AwayFromZero),
            UnpaidLeaveDays: Math.Round(unpaidLeaveDays, 2, MidpointRounding.AwayFromZero),
            TotalWorkDays: totalWorkDays,
            NoonDutyCount: noonDates,
            EveningDutyCount: eveningDates,
            OvertimeHours: totalOvertimeHours,
            OnCallDays: onCallDays,
            HasUnconfirmedAttendance: hasUnconfirmed,
            MaternityCalendarDays: maternityCalendarDays,
            MaternityMonthRatio: maternityMonthRatio,
            LeaveDaysWithoutSalary: Math.Round(leaveDaysWithoutSalary, 2, MidpointRounding.AwayFromZero),
            LeaveDaysByType: daysByType
        );
    }

    public sealed record AllowanceSplitResult(
        decimal NoonDutyPay,
        decimal EveningDutyPay,
        decimal OvertimePay,
        decimal OnCallPay,
        decimal PureAllowanceTotal,
        List<PayslipAllowanceItemDto> PureAllowances,
        decimal NoonDutyCount = 0m,
        decimal EveningDutyCount = 0m,
        decimal MaternityPay = 0m
    );

    public static decimal ParseDutyCountFromName(string lineName)
    {
        var openIdx = lineName.LastIndexOf('(');
        var closeIdx = lineName.LastIndexOf(')');
        if (openIdx < 0 || closeIdx <= openIdx) return 0m;

        var inner = lineName[(openIdx + 1)..closeIdx].Trim();
        var numPart = inner.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(numPart)) return 0m;

        return decimal.TryParse(
            numPart.Replace(',', '.'),
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out var count) && count >= 0m
            ? count
            : 0m;
    }

    public static AllowanceSplitResult SplitPayslipAllowances(
        IEnumerable<PayslipAllowance> lines,
        decimal storedAllowanceTotal)
    {
        decimal noonPay = 0m;
        decimal eveningPay = 0m;
        decimal overtimePay = 0m;
        decimal maternityPay = 0m;
        decimal noonCount = 0m;
        decimal eveningCount = 0m;
        var pureItems = new List<PayslipAllowanceItemDto>();

        foreach (var line in lines)
        {
            if (line.AllowanceId is null && line.Name.StartsWith("Tiền trực tối", StringComparison.OrdinalIgnoreCase))
            {
                eveningPay += line.Amount;
                eveningCount += ParseDutyCountFromName(line.Name);
            }
            else if (line.AllowanceId is null && line.Name.StartsWith("Tiền trực trưa", StringComparison.OrdinalIgnoreCase))
            {
                noonPay += line.Amount;
                noonCount += ParseDutyCountFromName(line.Name);
            }
            else if (line.AllowanceId is null
                && (line.Name.StartsWith("Tiền trực ngoài giờ", StringComparison.OrdinalIgnoreCase)
                    || line.Name.StartsWith("Tiền làm thêm giờ", StringComparison.OrdinalIgnoreCase)))
            {
                overtimePay += line.Amount;
            }
            else
            {
                if (line.AllowanceId is null
                    && line.Name.StartsWith("Trợ cấp thai sản", StringComparison.OrdinalIgnoreCase))
                {
                    maternityPay += line.Amount;
                }
                pureItems.Add(new PayslipAllowanceItemDto(line.Id, line.AllowanceId, line.Name, line.Amount));
            }
        }

        decimal onCallPay = noonPay + eveningPay;
        decimal pureTotal = pureItems.Count > 0
            ? pureItems.Sum(x => x.Amount)
            : Math.Max(0m, storedAllowanceTotal - onCallPay - overtimePay);

        return new AllowanceSplitResult(
            noonPay, eveningPay, overtimePay, onCallPay, pureTotal, pureItems, noonCount, eveningCount, maternityPay);
    }

    /// <summary>Đơn giá một ngày công của một đoạn lương (lương ngày, hoặc lương tháng chia ngày công chuẩn).</summary>
    public static decimal DailyRateOf(ContractSalarySegmentDto segment, decimal clinicStandardDays)
    {
        if (string.Equals(segment.SalaryType, "daily", StringComparison.OrdinalIgnoreCase)) return segment.DailyRate;
        var stdDays = segment.StandardWorkingDays is > 0m ? segment.StandardWorkingDays.Value : clinicStandardDays;
        return stdDays > 0m ? (segment.MonthlySalary ?? segment.DailyRate * stdDays) / stdDays : 0m;
    }

    /// <summary>
    /// Lương cơ bản theo lịch sử lương: mỗi đoạn lương trong tháng nhân với ngày công rơi vào đoạn đó.
    /// Ngày công ngoài thời hạn hợp đồng (không thuộc đoạn nào) không được trả lương.
    /// </summary>
    public static decimal BasePayBySegments(
        IReadOnlyList<ContractSalarySegmentDto> segments,
        decimal clinicStandardDays,
        IEnumerable<AttendanceRecord> records,
        IEnumerable<LeaveRequest> approvedLeaves,
        IReadOnlyDictionary<string, bool> leaveTypesIsPaid)
    {
        var recordList = records as IReadOnlyList<AttendanceRecord> ?? records.ToArray();
        var leaveList = approvedLeaves as IReadOnlyList<LeaveRequest> ?? approvedLeaves.ToArray();
        decimal total = 0m;
        foreach (var segment in segments)
        {
            var workDays = ComputeStaffAttendanceMetrics(
                segment.From, segment.To,
                recordList.Where(r => r.WorkDate >= segment.From && r.WorkDate <= segment.To),
                [], leaveList, leaveTypesIsPaid).TotalWorkDays;
            total += DailyRateOf(segment, clinicStandardDays) * workDays;
        }
        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    public static bool IsDoctorPosition(Position? position)
        => position is not null
            && (string.Equals(position.ScopeTag, "doctor", StringComparison.OrdinalIgnoreCase)
                || position.Name.Contains("Bác sĩ", StringComparison.OrdinalIgnoreCase)
                || position.Name.Contains("Giám đốc", StringComparison.OrdinalIgnoreCase));

    public static decimal ResolveRate(
        IReadOnlyList<PayrollRateConfig> configs,
        string code,
        Guid staffId,
        Guid? positionId,
        IReadOnlyDictionary<Guid, Position> positionsById,
        bool isDoctorPosition,
        decimal fallback)
    {
        var matching = configs
            .Where(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.EffectiveFrom)
            .ToArray();

        if (matching.Length == 0) return fallback;

        var byStaff = matching.FirstOrDefault(r => r.StaffId == staffId);
        if (byStaff is not null) return byStaff.Value;

        if (positionId.HasValue)
        {
            var byPos = matching.FirstOrDefault(r => r.StaffId == null && r.PositionId == positionId.Value);
            if (byPos is not null) return byPos.Value;
        }

        if (isDoctorPosition)
        {
            var byDoctorPos = matching.FirstOrDefault(r =>
                r.StaffId == null && r.PositionId.HasValue
                && positionsById.TryGetValue(r.PositionId.Value, out var pos)
                && (string.Equals(pos.ScopeTag, "doctor", StringComparison.OrdinalIgnoreCase)
                    || pos.Name.Contains("Bác sĩ", StringComparison.OrdinalIgnoreCase)));
            if (byDoctorPos is not null) return byDoctorPos.Value;
            if (string.Equals(code, "duty_night", StringComparison.OrdinalIgnoreCase)) return 200_000m;
        }

        var globalConfig = matching.FirstOrDefault(r => r.StaffId == null && r.PositionId == null);
        return globalConfig?.Value ?? fallback;
    }
}
