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
        decimal basePay, decimal commission, decimal allowancesAndDuties, decimal maternityPay, decimal taxExemptOtPremium = 0m)
    {
        var gross = Math.Round(basePay + commission + allowancesAndDuties, 2, MidpointRounding.AwayFromZero);
        return (gross, Math.Max(0m, gross - maternityPay - taxExemptOtPremium));
    }

    public static (decimal InsuranceSalary, bool ChargeUnionFee) ContributionInputs(
        decimal? insuranceBasis, decimal taxableGrossPay, bool insuranceExempt, decimal unionFee, bool? isUnionMember = null)
    {
        if (taxableGrossPay <= 0m) return (0m, false);
        decimal insSalary = (insuranceBasis is > 0m && !insuranceExempt) ? insuranceBasis.Value : 0m;
        bool unionEligible = isUnionMember ?? (insuranceBasis is > 0m);
        return (insSalary, unionEligible && taxableGrossPay > unionFee);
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
    )
    {
        public IReadOnlyDictionary<DateOnly, decimal> PaidDays { get; init; } = new Dictionary<DateOnly, decimal>();
        public DateOnly[] NoonDates { get; init; } = [];
        public DateOnly[] EveningDates { get; init; } = [];
        public IReadOnlyDictionary<DateOnly, decimal> OvertimeByDate { get; init; } = new Dictionary<DateOnly, decimal>();
    }

    public static List<PayslipLeaveDto> PayslipLeaves(
        StaffAttendanceCalculationMetrics metrics,
        IEnumerable<LeaveType> types,
        string? contractScope = null,
        bool isInsuranceEligible = false)
    {
        var days = metrics.LeaveDaysByType ?? new Dictionary<string, decimal>();
        var catalog = types.ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
        var normScope = string.IsNullOrWhiteSpace(contractScope) ? null : contractScope.Trim().ToLowerInvariant();
        HashSet<string>? zeroDayVisibleCodes = normScope switch
        {
            ContractRules.ScopeProbation => new(StringComparer.OrdinalIgnoreCase) { "personal_paid", "holiday", "unpaid" },
            ContractRules.ScopePartTime when isInsuranceEligible => new(StringComparer.OrdinalIgnoreCase) { "sick", "maternity", "unpaid" },
            ContractRules.ScopePartTime or ContractRules.ScopeIntern => new(StringComparer.OrdinalIgnoreCase) { "unpaid" },
            ContractRules.ScopeOfficialLongTerm => new(StringComparer.OrdinalIgnoreCase) { "annual", "personal_paid", "holiday", "sick", "maternity", "unpaid" },
            _ => null
        };

        string[] preferred = ["annual", "personal_paid", "holiday", "sick", "maternity", "unpaid"];
        var rows = new List<PayslipLeaveDto>();
        foreach (var code in preferred.Concat(catalog.Keys).Concat(days.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            catalog.TryGetValue(code, out var type);
            var used = days.TryGetValue(code, out var count);
            var hasPositiveDays = used && count > 0m;

            if (code == "holiday" && used && type is null)
            {
                if (hasPositiveDays || zeroDayVisibleCodes is null || zeroDayVisibleCodes.Contains(code))
                    rows.Add(new(code, "Nghỉ lễ, Tết", true, count));
                continue;
            }
            if (!used && type?.Status != "active")
            {
                if (code == "holiday" && !catalog.ContainsKey("public_holiday") && !days.ContainsKey("public_holiday")
                    && (zeroDayVisibleCodes is null || zeroDayVisibleCodes.Contains(code)))
                    rows.Add(new(code, "Nghỉ lễ, Tết", null, null));
                continue;
            }
            if (!hasPositiveDays && zeroDayVisibleCodes is not null && !zeroDayVisibleCodes.Contains(code))
            {
                continue;
            }
            if (!hasPositiveDays && string.Equals(code, "other", StringComparison.OrdinalIgnoreCase))
            {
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
    public static bool IsInsuranceExemptMonth(StaffAttendanceCalculationMetrics metrics, decimal? policyThreshold = null)
        => metrics.LeaveDaysWithoutSalary >= (policyThreshold ?? InsuranceExemptLeaveDays)
            || (policyThreshold.HasValue && metrics.MaternityCalendarDays >= policyThreshold.Value);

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
        IEnumerable<DateOnly>? scheduledNightDates = null,
        IReadOnlySet<DateOnly>? holidayDates = null,
        IReadOnlySet<DateOnly>? internshipDates = null,
        bool includeAutoPaidHolidays = true,
        IReadOnlySet<DateOnly>? autoPaidHolidayDates = null,
        decimal maxDailyOtHours = 2m)
    {
        var recList = records as IReadOnlyList<AttendanceRecord> ?? records.ToArray();
        var shiftList = onCallShifts as IReadOnlyList<OnCallShift> ?? onCallShifts.ToArray();

        var confirmedMain = recList
            .Where(r => r.ValidationStatus == "confirmed" && (string.IsNullOrEmpty(r.ShiftType) || r.ShiftType == "main"))
            .ToArray();

        decimal mainWorkDays = 0m;
        var mainDayCredits = new Dictionary<DateOnly, decimal>();

        foreach (var dayGroup in confirmedMain.GroupBy(r => r.WorkDate))
        {
            var dayHours = dayGroup.Sum(x => x.ActualHours ?? 8m);
            // Ngưỡng nửa công <= 4.75h để bao trọn cả ca sáng mùa đông (07:10–11:45 = 4.58h)
            var credit = (dayHours > 0m && dayHours <= 4.75m) ? 0.5m : 1.0m;
            mainDayCredits[dayGroup.Key] = credit;
            mainWorkDays += credit;
        }

        var leaveDayCredits = new Dictionary<DateOnly, decimal>();
        var leaveSessions = new HashSet<(DateOnly Date, string Session)>();
        var maternityCalendarDates = new HashSet<DateOnly>();
        var maternityWorkingSessions = new HashSet<(DateOnly Date, string Session)>();
        decimal maternityWorkingDays = 0m;
        var daysByType = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (holidayDates is { Count: > 0 }) daysByType["holiday"] = 0m;
        var paidDays = new Dictionary<DateOnly, decimal>(mainDayCredits);
        decimal paidLeaveDays = 0m;
        decimal unpaidLeaveDays = 0m;
        decimal leaveDaysWithoutSalary = 0m;
        var approvedLeaveList = approvedLeaves as IReadOnlyList<LeaveRequest> ?? approvedLeaves.ToArray();
        static bool IsEmployerPaidLeave(LeaveRequest lv, IReadOnlyDictionary<string, bool> leaveTypesIsPaidMap)
            => !string.IsNullOrWhiteSpace(lv.PayerTypeSnapshot)
                ? string.Equals(lv.PayerTypeSnapshot, "employer", StringComparison.OrdinalIgnoreCase)
                : (leaveTypesIsPaidMap.TryGetValue(lv.LeaveType, out var paidFlag) && paidFlag);

        foreach (var lv in approvedLeaveList)
        {
            var isMaternity = string.Equals(lv.LeaveType, "maternity", StringComparison.OrdinalIgnoreCase);
            var isWorkingDayMaternity = isMaternity
                && !string.IsNullOrWhiteSpace(lv.PolicySubCode)
                && (lv.PolicySubCode.StartsWith("paternity_", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(lv.PolicySubCode, "prenatal_checkup", StringComparison.OrdinalIgnoreCase));
            // Ưu tiên PayerTypeSnapshot của đơn (khi tạo theo Policy Engine); fallback về leave_types.is_paid cho đơn cũ.
            var isPaid = IsEmployerPaidLeave(lv, leaveTypesIsPaid);
            var from = lv.StartDate < monthStart ? monthStart : lv.StartDate;
            var to = lv.EndDate > monthEnd ? monthEnd : lv.EndDate;
            var isHalfDay = lv.StartDate == lv.EndDate
                && ((lv.TotalDays.HasValue && lv.TotalDays.Value > 0m && lv.TotalDays.Value < 1m)
                    || lv.HalfDaySession is "morning" or "afternoon");
            // Đơn cũ chưa áp dụng lịch chính sách lưu số ngày theo lịch ca đã công bố.
            var useStoredDays = holidayDates is null && lv.TotalDays > 0m && string.IsNullOrEmpty(lv.PayerTypeSnapshot);
            var singleHalfDay = isHalfDay ? 0.5m : useStoredDays
                ? lv.TotalDays!.Value / (lv.EndDate.DayNumber - lv.StartDate.DayNumber + 1)
                : 1.0m;
            var sessionKey = isHalfDay
                ? (lv.HalfDaySession is "morning" or "afternoon" ? lv.HalfDaySession : "half")
                : "full";

            for (var d = from; d <= to; d = d.AddDays(1))
            {
                if (internshipDates?.Contains(d) == true) continue;
                bool isHoliday = holidayDates is not null && holidayDates.Contains(d);

                if (isMaternity)
                {
                    if (isWorkingDayMaternity)
                    {
                        if (!isHoliday && maternityWorkingSessions.Add((d, sessionKey)))
                        {
                            maternityWorkingDays += singleHalfDay;
                        }
                    }
                    else
                    {
                        maternityCalendarDates.Add(d);
                    }
                }

                // Phòng khám làm việc cả tuần T2–CN nên Chủ nhật được tính như ngày thường; chỉ loại trừ ngày nghỉ Lễ, Tết.
                if (isHoliday) continue;
                // Tránh cộng trùng cùng buổi/cả ngày, nhưng cho phép 2 đơn nửa ngày (Sáng + Chiều) trong cùng 1 ngày
                if (!leaveSessions.Add((d, sessionKey))) continue;
                if (sessionKey == "full" && (leaveSessions.Contains((d, "morning")) || leaveSessions.Contains((d, "afternoon"))))
                {
                    // Phần buổi còn lại sẽ được giới hạn bởi remainingCapacity bên dưới
                }

                var mainCredit = mainDayCredits.TryGetValue(d, out var mc) ? mc : 0m;
                var existingLeaveCredit = leaveDayCredits.TryGetValue(d, out var lc) ? lc : 0m;
                var remainingCapacity = Math.Max(0m, 1.0m - mainCredit - existingLeaveCredit);
                var effectiveLeave = Math.Min(singleHalfDay, remainingCapacity);
                if (effectiveLeave <= 0m) continue;

                leaveDayCredits[d] = existingLeaveCredit + effectiveLeave;

                // Nghỉ thai sản do BHXH chi trả, phòng khám không trả lương nên luôn tính là ngày không hưởng lương.
                if (!isPaid || isMaternity)
                {
                    leaveDaysWithoutSalary += effectiveLeave;
                }

                daysByType[lv.LeaveType] = daysByType.GetValueOrDefault(lv.LeaveType) + effectiveLeave;
                if (isPaid)
                {
                    paidLeaveDays += effectiveLeave;
                    paidDays[d] = paidDays.GetValueOrDefault(d) + effectiveLeave;
                }
                else unpaidLeaveDays += effectiveLeave;
            }
        }

        // Điều 112 BLLĐ 2019: Nghỉ Lễ, Tết hưởng nguyên lương (1.0 công/ngày) cho nhân sự chính thức (dài hạn & thử việc)
        // nếu có phát sinh công/phép có lương trong kỳ, không chấm công vào ngày Lễ đó và không đang trong kỳ nghỉ dài không lương / thai sản.
        // Chủ nhật được tính như ngày làm việc bình thường tại phòng khám.
        var effectiveAutoHolidays = autoPaidHolidayDates ?? (includeAutoPaidHolidays ? holidayDates : null);
        if (effectiveAutoHolidays is not null && effectiveAutoHolidays.Count > 0 && (mainWorkDays > 0m || paidLeaveDays > 0m))
        {
            foreach (var h in effectiveAutoHolidays)
            {
                if (h < monthStart || h > monthEnd || internshipDates?.Contains(h) == true) continue;
                if (mainDayCredits.ContainsKey(h)) continue;
                if (maternityCalendarDates.Contains(h)) continue;

                bool coveredByUnpaidLeave = approvedLeaveList.Any(l =>
                    l.StartDate <= h && l.EndDate >= h && !IsEmployerPaidLeave(l, leaveTypesIsPaid));
                if (coveredByUnpaidLeave) continue;

                daysByType["holiday"] = daysByType.GetValueOrDefault("holiday") + 1.0m;
                paidLeaveDays += 1.0m;
                paidDays[h] = 1m;
            }
        }

        int daysInMonth = DateTime.DaysInMonth(monthStart.Year, monthStart.Month);
        decimal maternityCalendarDays = maternityCalendarDates.Count + maternityWorkingDays;
        decimal calendarRatio = maternityCalendarDates.Count <= 0
            ? 0m
            : (maternityCalendarDates.Count >= daysInMonth ? 1m : (decimal)maternityCalendarDates.Count / daysInMonth);
        // Luật BHXH 2024: Nghỉ khám thai & nam nghỉ vợ sinh tính mức hưởng 1 ngày = 100% lương BHXH / 24 ngày
        decimal workingMaternityRatio = maternityWorkingDays <= 0m ? 0m : Math.Min(1m, maternityWorkingDays / 24m);
        decimal maternityMonthRatio = Math.Min(1m, calendarRatio + workingMaternityRatio);

        var noonDates = recList
            .Where(r => r.ValidationStatus == "confirmed" && r.ShiftType == "noon")
            .Select(r => r.WorkDate)
            .Concat(shiftList.Where(o => o.Status == "confirmed" && o.ShiftCategory == "noon").Select(o => o.ShiftDate))
            .Distinct().ToArray();

        var eveningDates = recList
            .Where(r => r.ValidationStatus == "confirmed" && r.ShiftType == "evening")
            .Select(r => r.WorkDate)
            .Concat(shiftList.Where(o => o.Status == "confirmed" && o.ShiftCategory == "evening").Select(o => o.ShiftDate))
            .Distinct().ToArray();

        var overtimeByDate = OvertimeRules.ConfirmedHoursByDate(recList, shiftList, scheduledNightDates, maxDailyOtHours);
        paidLeaveDays = Math.Round(paidLeaveDays, 2, MidpointRounding.AwayFromZero);
        decimal totalWorkDays = mainWorkDays + paidLeaveDays;
        decimal onCallDays = noonDates.Length + eveningDates.Length;
        bool hasUnconfirmed = recList.Any(r => r.ValidationStatus != "confirmed")
            || shiftList.Any(o => o.Status != "confirmed");

        return new StaffAttendanceCalculationMetrics(
            MainWorkDays: mainWorkDays,
            PaidLeaveDays: Math.Round(paidLeaveDays, 2, MidpointRounding.AwayFromZero),
            UnpaidLeaveDays: Math.Round(unpaidLeaveDays, 2, MidpointRounding.AwayFromZero),
            TotalWorkDays: totalWorkDays,
            NoonDutyCount: noonDates.Length,
            EveningDutyCount: eveningDates.Length,
            OvertimeHours: overtimeByDate.Values.Sum(),
            OnCallDays: onCallDays,
            HasUnconfirmedAttendance: hasUnconfirmed,
            MaternityCalendarDays: maternityCalendarDays,
            MaternityMonthRatio: maternityMonthRatio,
            LeaveDaysWithoutSalary: Math.Round(leaveDaysWithoutSalary, 2, MidpointRounding.AwayFromZero),
            LeaveDaysByType: daysByType
        ) { PaidDays = paidDays, NoonDates = noonDates, EveningDates = eveningDates, OvertimeByDate = overtimeByDate };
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
        decimal MaternityPay = 0m,
        List<PayslipAllowanceItemDto>? OvertimeItems = null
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
        var overtimeItems = new List<PayslipAllowanceItemDto>();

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
                overtimeItems.Add(new PayslipAllowanceItemDto(line.Id, line.AllowanceId, line.Name, line.Amount));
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
            noonPay, eveningPay, overtimePay, onCallPay, pureTotal, pureItems, noonCount, eveningCount, maternityPay, overtimeItems);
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
        IReadOnlyDictionary<string, bool> leaveTypesIsPaid,
        IReadOnlySet<DateOnly>? holidayDates = null,
        bool includeAutoPaidHolidays = true,
        IReadOnlySet<DateOnly>? autoPaidHolidayDates = null)
    {
        var recordList = records as IReadOnlyList<AttendanceRecord> ?? records.ToArray();
        var leaveList = approvedLeaves as IReadOnlyList<LeaveRequest> ?? approvedLeaves.ToArray();
        decimal total = 0m;
        foreach (var segment in segments)
        {
            var workDays = ComputeStaffAttendanceMetrics(
                segment.From, segment.To,
                recordList.Where(r => r.WorkDate >= segment.From && r.WorkDate <= segment.To),
                [], leaveList, leaveTypesIsPaid, holidayDates: holidayDates,
                includeAutoPaidHolidays: includeAutoPaidHolidays,
                autoPaidHolidayDates: autoPaidHolidayDates).TotalWorkDays;
            total += DailyRateOf(segment, clinicStandardDays) * workDays * ((segment.ProbationPercent ?? 100m) / 100m);
        }
        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Filters public holiday dates down to those falling inside contracts eligible for auto-credited paid holidays
    /// (official long-term and probation), handling mid-month transitions accurately.
    /// </summary>
    public static HashSet<DateOnly> EligibleAutoHolidayDates(
        IReadOnlySet<DateOnly>? monthHolidays,
        IEnumerable<Vnc.HRMS.Models.Employees.Contract> monthContracts)
    {
        var result = new HashSet<DateOnly>();
        if (monthHolidays is null || monthHolidays.Count == 0) return result;
        var eligibleContracts = monthContracts
            .Where(c => ContractRules.IsPaidHolidayEligible(c.EmploymentGroup, c.ContractType))
            .ToArray();
        if (eligibleContracts.Length == 0) return result;

        foreach (var h in monthHolidays)
        {
            if (eligibleContracts.Any(c => c.EffectiveFrom <= h && (c.EffectiveTo == null || c.EffectiveTo >= h)))
            {
                result.Add(h);
            }
        }
        return result;
    }

    // A monthly allowance shared across contracts follows paid days within its effective dates.
    public static decimal AllowanceFactor(IReadOnlyList<ContractSalarySegmentDto> segments,
        IReadOnlyDictionary<DateOnly, decimal> paidDays, DateOnly from, DateOnly? to)
    {
        if (!segments.Any(s => s.ProbationPercent.HasValue)) return 1m;
        decimal days = 0m, weightedDays = 0m, calendar = 0m, weightedCalendar = 0m;
        foreach (var segment in segments)
        {
            var start = segment.From < from ? from : segment.From;
            var end = to.HasValue && to.Value < segment.To ? to.Value : segment.To;
            if (start > end) continue;
            var factor = (segment.ProbationPercent ?? 100m) / 100m;
            var work = paidDays.Where(d => d.Key >= start && d.Key <= end).Sum(d => d.Value);
            var length = end.DayNumber - start.DayNumber + 1;
            days += work;
            weightedDays += work * factor;
            calendar += length;
            weightedCalendar += length * factor;
        }
        return days > 0m ? weightedDays / days : calendar > 0m ? weightedCalendar / calendar : 1m;
    }

    // Inline edits have totals and counts only. Keep the effective rate of the saved duty lines.
    public static decimal DutyRateForEdit(decimal pay, decimal count, decimal rate, decimal? percent)
        => count > 0m ? pay / count : rate * ((percent ?? 100m) / 100m);

    private static bool IsDoctor(Position position)
        => string.Equals(position.ScopeTag, "doctor", StringComparison.OrdinalIgnoreCase)
            || position.Name.Contains("Bác sĩ", StringComparison.OrdinalIgnoreCase)
            || position.Name.Contains("Bác sỹ", StringComparison.OrdinalIgnoreCase);

    public static bool IsDoctorPosition(Position? position)
        => position is not null && (IsDoctor(position)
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
                && IsDoctor(pos));
            if (byDoctorPos is not null) return byDoctorPos.Value;
            if (string.Equals(code, "duty_night", StringComparison.OrdinalIgnoreCase)) return 200_000m;
        }

        var globalConfig = matching.FirstOrDefault(r => r.StaffId == null && r.PositionId == null);
        return globalConfig?.Value ?? fallback;
    }
}
