using Vnc.HRMS.DTOs.Attendance;
using Vnc.HRMS.Models;

namespace Vnc.HRMS.Services.Rules;

/// <summary>
/// Pure rules for computing late-arrival / early-leave minutes and clinic attendance deductions.
/// Policy (Cách A — combined daily unexcused minutes):
/// - Grace period: &lt;= 5 minutes -&gt; 0 VND
/// - &gt; 5 to &lt;= 10 minutes: Doctor = 50,000 VND | Nurse/Other staff = 20,000 VND
/// - &gt; 10 to &lt;= 20 minutes: Doctor = 0.5 workday | Nurse/Other staff = 50,000 VND
/// - &gt; 20 minutes (all staff across both facilities): 1.0 workday
/// </summary>
public static class AttendancePenaltyRules
{
    public const int DefaultMonthlyExcuseLimit = 4;
    public const int DefaultGraceMinutes = 5;
    public const int Tier1MaxMinutes = 10;
    public const int Tier2MaxMinutes = 20;

    public const decimal DefaultDoctorTier1Vnd = 50_000m;
    public const decimal DefaultStaffTier1Vnd = 20_000m;
    public const decimal DefaultDoctorTier2DayRatio = 0.5m;
    public const decimal DefaultStaffTier2Vnd = 50_000m;
    public const decimal DefaultTier3DayRatio = 1.0m;

    public sealed record PenaltyPolicy(
        int GraceMinutes = DefaultGraceMinutes,
        decimal DoctorTier1Vnd = DefaultDoctorTier1Vnd,
        decimal StaffTier1Vnd = DefaultStaffTier1Vnd,
        decimal DoctorTier2DayRatio = DefaultDoctorTier2DayRatio,
        decimal StaffTier2Vnd = DefaultStaffTier2Vnd,
        decimal Tier3DayRatio = DefaultTier3DayRatio,
        int Tier1MaxMinutes = Tier1MaxMinutes,
        int Tier2MaxMinutes = Tier2MaxMinutes,
        decimal MonthlyCapDays = 0m);

    /// <summary>
    /// Điều 137 BLLĐ 2019: Lao động nữ nuôi con dưới 12 tháng tuổi / thai phụ tháng 7+ công việc nặng nhọc
    /// được nghỉ 60 phút/ngày hưởng nguyên lương — miễn giảm tối đa 60 phút về sớm/đi muộn trước khi tính phạt.
    /// </summary>
    public static (int EffectiveLate, int EffectiveEarly) ApplyArticle137Allowance(
        int lateMinutes,
        int earlyMinutes,
        bool hasArticle137Reduction)
    {
        int safeLate = Math.Max(0, lateMinutes);
        int safeEarly = Math.Max(0, earlyMinutes);
        if (!hasArticle137Reduction) return (safeLate, safeEarly);

        int remainingCredit = 60;
        int earlyReduced = Math.Min(safeEarly, remainingCredit);
        safeEarly -= earlyReduced;
        remainingCredit -= earlyReduced;

        int lateReduced = Math.Min(safeLate, remainingCredit);
        safeLate -= lateReduced;

        return (safeLate, safeEarly);
    }

    public sealed record DailyPenaltyResult(
        int LateMinutes,
        int EarlyMinutes,
        int UnexcusedLateMinutes,
        int UnexcusedEarlyMinutes,
        int TotalUnexcusedMinutes,
        bool ExcusedLate,
        bool ExcusedEarly,
        string TierCode,
        string Description,
        decimal Amount);

    /// <summary>
    /// Computes late arrival and early leave minutes from actual attendance punches against seasonal clinic hours.
    /// Falls back to parsed machine late/early minutes only when valid time pairs are unavailable.
    /// </summary>
    public static (int LateMinutes, int EarlyMinutes) ComputeLateEarlyMinutes(
        DateOnly workDate,
        IReadOnlyList<AttendanceTimePair>? pairs,
        IReadOnlyCollection<string>? scheduledMainShifts = null,
        decimal? fallbackLateMinutes = null,
        decimal? fallbackEarlyMinutes = null)
    {
        var validPairs = (pairs ?? [])
            .Where(p => p.In.HasValue && p.Out.HasValue && p.Out.Value > p.In.Value
                        && DateOnly.FromDateTime(p.In.Value) == workDate
                        && DateOnly.FromDateTime(p.Out.Value) == workDate)
            .OrderBy(p => p.In!.Value)
            .ToArray();

        if (validPairs.Length == 0)
        {
            var fbLate = fallbackLateMinutes is > 0m ? (int)Math.Floor(fallbackLateMinutes.Value) : 0;
            var fbEarly = fallbackEarlyMinutes is > 0m ? (int)Math.Floor(fallbackEarlyMinutes.Value) : 0;
            return (fbLate, fbEarly);
        }

        var (morningStartTime, morningEndTime) = ScheduleRules.Hours(workDate, "morning");
        var (afternoonStartTime, afternoonEndTime) = ScheduleRules.Hours(workDate, "afternoon");
        var morningStart = workDate.ToDateTime(morningStartTime);
        var morningEnd = workDate.ToDateTime(morningEndTime);
        var afternoonStart = workDate.ToDateTime(afternoonStartTime);
        var afternoonEnd = workDate.ToDateTime(afternoonEndTime);

        var morningPairs = validPairs.Where(p => p.In!.Value < morningEnd && p.Out!.Value > morningStart).ToArray();
        var afternoonPairs = validPairs.Where(p => p.In!.Value < afternoonEnd && p.Out!.Value > afternoonStart).ToArray();

        bool hasMorning;
        bool hasAfternoon;
        if (scheduledMainShifts is { Count: > 0 })
        {
            hasMorning = scheduledMainShifts.Any(s => string.Equals(s, "morning", StringComparison.OrdinalIgnoreCase));
            hasAfternoon = scheduledMainShifts.Any(s => string.Equals(s, "afternoon", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            hasMorning = morningPairs.Length > 0;
            hasAfternoon = afternoonPairs.Length > 0;
        }

        int lateMinutes = 0;
        int earlyMinutes = 0;

        bool spansLunchContinuously = hasMorning && hasAfternoon
            && validPairs.Any(p => p.In!.Value < morningEnd && p.Out!.Value > afternoonStart);

        if (hasMorning && morningPairs.Length > 0)
        {
            var firstMorningIn = morningPairs.Min(p => p.In!.Value);
            if (firstMorningIn > morningStart)
                lateMinutes += Math.Max(0, (int)Math.Floor((firstMorningIn - morningStart).TotalMinutes));

            if (!spansLunchContinuously)
            {
                var lastMorningOut = morningPairs.Max(p => p.Out!.Value);
                if (lastMorningOut < morningEnd)
                    earlyMinutes += Math.Max(0, (int)Math.Floor((morningEnd - lastMorningOut).TotalMinutes));
            }
        }

        if (hasAfternoon && afternoonPairs.Length > 0)
        {
            if (!spansLunchContinuously)
            {
                var firstAfternoonIn = afternoonPairs.Min(p => p.In!.Value);
                if (firstAfternoonIn > afternoonStart)
                    lateMinutes += Math.Max(0, (int)Math.Floor((firstAfternoonIn - afternoonStart).TotalMinutes));
            }

            var lastAfternoonOut = afternoonPairs.Max(p => p.Out!.Value);
            if (lastAfternoonOut < afternoonEnd)
                earlyMinutes += Math.Max(0, (int)Math.Floor((afternoonEnd - lastAfternoonOut).TotalMinutes));
        }

        return (lateMinutes, earlyMinutes);
    }

    /// <summary>
    /// Evaluates the daily attendance penalty using Cách A (combined unexcused late + early minutes for the day).
    /// </summary>
    public static DailyPenaltyResult EvaluateDailyPenalty(
        int lateMinutes,
        int earlyMinutes,
        bool hasValidLateExcuse,
        bool hasValidEarlyExcuse,
        bool isDoctor,
        decimal dailyRate,
        PenaltyPolicy? policy = null)
    {
        var cfg = policy ?? new PenaltyPolicy();
        int safeLate = Math.Max(0, lateMinutes);
        int safeEarly = Math.Max(0, earlyMinutes);
        bool excusedLate = safeLate > 0 && hasValidLateExcuse;
        bool excusedEarly = safeEarly > 0 && hasValidEarlyExcuse;

        int unexcusedLate = hasValidLateExcuse ? 0 : safeLate;
        int unexcusedEarly = hasValidEarlyExcuse ? 0 : safeEarly;
        int totalUnexcused = unexcusedLate + unexcusedEarly;

        if (totalUnexcused <= cfg.GraceMinutes)
        {
            var rawTotal = safeLate + safeEarly;
            if (rawTotal > cfg.GraceMinutes && (excusedLate || excusedEarly))
            {
                return new DailyPenaltyResult(safeLate, safeEarly, unexcusedLate, unexcusedEarly, totalUnexcused,
                    excusedLate, excusedEarly, "excused", "Đã có đơn xin phép hợp lệ (miễn khấu trừ)", 0m);
            }
            return new DailyPenaltyResult(safeLate, safeEarly, unexcusedLate, unexcusedEarly, totalUnexcused,
                excusedLate, excusedEarly, "none",
                totalUnexcused > 0 ? $"Trong mốc ân hạn ≤ {cfg.GraceMinutes} phút" : "Đúng giờ", 0m);
        }

        decimal safeDailyRate = Math.Max(0m, dailyRate);
        decimal amount;
        string tierCode;
        string tierLabel;

        int tier1Max = Math.Max(cfg.GraceMinutes + 1, cfg.Tier1MaxMinutes);
        int tier2Max = Math.Max(tier1Max + 1, cfg.Tier2MaxMinutes);

        if (totalUnexcused <= tier1Max)
        {
            if (isDoctor)
            {
                amount = cfg.DoctorTier1Vnd;
                tierCode = "tier1_doctor";
                tierLabel = $"Bác sĩ ({cfg.GraceMinutes + 1}–{tier1Max} phút: {cfg.DoctorTier1Vnd:N0}đ)";
            }
            else
            {
                amount = cfg.StaffTier1Vnd;
                tierCode = "tier1_staff";
                tierLabel = $"Nhân sự ({cfg.GraceMinutes + 1}–{tier1Max} phút: {cfg.StaffTier1Vnd:N0}đ)";
            }
        }
        else if (totalUnexcused <= tier2Max)
        {
            if (isDoctor)
            {
                amount = Math.Round(safeDailyRate * cfg.DoctorTier2DayRatio, 0, MidpointRounding.AwayFromZero);
                tierCode = "tier2_doctor";
                tierLabel = $"Bác sĩ ({tier1Max + 1}–{tier2Max} phút: {cfg.DoctorTier2DayRatio:0.##} ngày công)";
            }
            else
            {
                amount = cfg.StaffTier2Vnd;
                tierCode = "tier2_staff";
                tierLabel = $"Nhân sự ({tier1Max + 1}–{tier2Max} phút: {cfg.StaffTier2Vnd:N0}đ)";
            }
        }
        else
        {
            amount = Math.Round(safeDailyRate * cfg.Tier3DayRatio, 0, MidpointRounding.AwayFromZero);
            tierCode = "tier3_all";
            tierLabel = $"Quá {tier2Max} phút ({cfg.Tier3DayRatio:0.##} ngày công)";
        }

        // Safety cap: daily penalty never exceeds 1 day's base rate when dailyRate is configured.
        if (safeDailyRate > 0m)
        {
            amount = Math.Min(amount, Math.Round(safeDailyRate, 0, MidpointRounding.AwayFromZero));
        }

        return new DailyPenaltyResult(
            safeLate,
            safeEarly,
            unexcusedLate,
            unexcusedEarly,
            totalUnexcused,
            excusedLate,
            excusedEarly,
            tierCode,
            tierLabel,
            amount);
    }

    public static (bool ExcusesLate, bool ExcusesEarly) MatchExcusesForDate(
        IEnumerable<AttendanceExcuseRequest> validExcusesOnDate,
        string? lateSession = null,
        string? earlySession = null)
    {
        static bool SessionMatches(string? excuseSession, string? targetSession)
        {
            if (string.IsNullOrWhiteSpace(targetSession)) return true;
            var normEx = (excuseSession ?? "full_day").Trim().ToLowerInvariant();
            if (normEx == "full_day") return true;
            return string.Equals(normEx, targetSession.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        bool excusesLate = false;
        bool excusesEarly = false;
        foreach (var ex in validExcusesOnDate)
        {
            if (!string.Equals(ex.Status, "recorded", StringComparison.OrdinalIgnoreCase)) continue;
            var type = (ex.ExcuseType ?? "").Trim().ToLowerInvariant();
            if (type is "late" or "both" && SessionMatches(ex.ShiftSession, lateSession)) excusesLate = true;
            if (type is "early" or "both" && SessionMatches(ex.ShiftSession, earlySession)) excusesEarly = true;
        }
        return (excusesLate, excusesEarly);
    }
}
