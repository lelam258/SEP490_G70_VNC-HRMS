using System.Text.Json;
using Vnc.HRMS.DTOs.Attendance;
using Vnc.HRMS.Models;

namespace Vnc.HRMS.Services.Rules;

public static class OvertimeRules
{
    // GB-12: merge actual evidence before rounding; never turn a gap between punches into OT.
    // maxDailyHours defaults to 2h (17:00-19:00) for GB-12 backward compatibility; callers with LaborPolicyConfig may pass up to 4h.
    public static decimal Hours(DateOnly date, IEnumerable<AttendanceTimePair> pairs, bool nightOnCall, decimal maxDailyHours = 2m)
    {
        if (nightOnCall) return 0m;
        var cap = Math.Clamp(maxDailyHours, 0.5m, 6m);
        var start = date.ToDateTime(new TimeOnly(17, 0));
        var end = start.AddHours((double)cap);
        var intervals = pairs.Where(p => p.In.HasValue && p.Out.HasValue && p.Out > p.In
                && DateOnly.FromDateTime(p.In.Value) == date && DateOnly.FromDateTime(p.Out.Value) == date)
            .Select(p => (Start: p.In!.Value > start ? p.In.Value : start, End: p.Out!.Value < end ? p.Out.Value : end))
            .Where(p => p.End > p.Start).OrderBy(p => p.Start).ToArray();
        long ticks = 0;
        DateTime? from = null, to = null;
        foreach (var interval in intervals)
        {
            if (to.HasValue && interval.Start > to.Value)
            {
                ticks += (to.Value - from!.Value).Ticks;
                from = null;
            }
            from ??= interval.Start;
            if (!to.HasValue || interval.End > to.Value) to = interval.End;
        }
        if (from.HasValue) ticks += (to!.Value - from.Value).Ticks;
        return Math.Min(cap, ticks / TimeSpan.FromMinutes(30).Ticks * 0.5m);
    }

    public static AttendanceTimePair[] Pairs(AttendanceRecord record) => record.TimePairsJson is null
        ? [new(record.CheckIn, record.CheckOut)]
        : JsonSerializer.Deserialize<AttendanceTimePair[]>(record.TimePairsJson) ?? [];

    public static decimal ConfirmedHours(
        IEnumerable<AttendanceRecord> records,
        IEnumerable<OnCallShift> duties,
        IEnumerable<DateOnly>? scheduledNightDates = null,
        decimal maxDailyHours = 2m)
        => ConfirmedHoursByDate(records, duties, scheduledNightDates, maxDailyHours).Values.Sum();

    public static Dictionary<DateOnly, decimal> ConfirmedHoursByDate(IEnumerable<AttendanceRecord> records,
        IEnumerable<OnCallShift> duties, IEnumerable<DateOnly>? scheduledNightDates = null, decimal maxDailyHours = 2m)
    {
        var recordList = records.ToArray();
        var dutyList = duties.ToArray();
        var blocked = (scheduledNightDates ?? [])
            .Concat(recordList.Where(r => r.ShiftType == "evening").Select(r => r.WorkDate))
            .Concat(dutyList.Where(d => d.ShiftCategory == "evening" && d.Status is not ("cancelled" or "rejected")).Select(d => d.ShiftDate))
            .ToHashSet();
        var evidence = recordList
            .Where(r => r.ValidationStatus == "confirmed" && (r.ShiftType is "main" or "overtime" || string.IsNullOrEmpty(r.ShiftType)))
            .SelectMany(r => Pairs(r).Select(p => (Date: r.WorkDate, Pair: p)))
            .Concat(dutyList
                .Where(d => d.Status == "confirmed" && d.ShiftCategory == "overtime")
                .Select(d => (Date: d.ShiftDate, Pair: new AttendanceTimePair(d.ShiftStart, d.ShiftEnd))));
        return evidence.GroupBy(x => x.Date).ToDictionary(g => g.Key, g => Hours(g.Key, g.Select(x => x.Pair), blocked.Contains(g.Key), maxDailyHours));
    }

    public sealed record OvertimeBreakdown(
        decimal WeekdayHours,
        decimal HolidayHours)
    {
        public decimal TotalHours => WeekdayHours + HolidayHours;
    }

    public static OvertimeBreakdown ConfirmedBreakdown(
        IEnumerable<AttendanceRecord> records,
        IEnumerable<OnCallShift> duties,
        IEnumerable<DateOnly>? scheduledNightDates = null,
        IReadOnlySet<DateOnly>? holidayDates = null,
        decimal maxDailyHours = 2m)
    {
        var recordList = records.ToArray();
        var dutyList = duties.ToArray();
        var blocked = (scheduledNightDates ?? [])
            .Concat(recordList.Where(r => r.ShiftType == "evening").Select(r => r.WorkDate))
            .Concat(dutyList.Where(d => d.ShiftCategory == "evening" && d.Status is not ("cancelled" or "rejected")).Select(d => d.ShiftDate))
            .ToHashSet();

        var evidence = recordList
            .Where(r => r.ValidationStatus == "confirmed" && (r.ShiftType is "main" or "overtime" || string.IsNullOrEmpty(r.ShiftType)))
            .SelectMany(r => Pairs(r).Select(p => (Date: r.WorkDate, Pair: p)))
            .Concat(dutyList
                .Where(d => d.Status == "confirmed" && d.ShiftCategory == "overtime")
                .Select(d => (Date: d.ShiftDate, Pair: new AttendanceTimePair(d.ShiftStart, d.ShiftEnd))));

        decimal weekday = 0m, holiday = 0m;
        foreach (var g in evidence.GroupBy(x => x.Date))
        {
            var dayOt = Hours(g.Key, g.Select(x => x.Pair), blocked.Contains(g.Key), maxDailyHours);
            if (dayOt <= 0m) continue;

            if (holidayDates is not null && holidayDates.Contains(g.Key))
                holiday += dayOt;
            else
                weekday += dayOt;
        }

        return new OvertimeBreakdown(weekday, holiday);
    }

    public static decimal ConfirmedDaytimeHolidayHours(
        IEnumerable<AttendanceRecord> records,
        IReadOnlySet<DateOnly>? holidayDates)
    {
        if (holidayDates is null || holidayDates.Count == 0) return 0m;
        var confirmedMain = records
            .Where(r => r.ValidationStatus == "confirmed" && (string.IsNullOrEmpty(r.ShiftType) || r.ShiftType == "main"))
            .GroupBy(r => r.WorkDate);

        decimal holidayHours = 0m;

        foreach (var g in confirmedMain)
        {
            var rawHours = g.Sum(x => x.ActualHours ?? 8m);
            if (rawHours <= 0m) continue;

            // Khớp quy đổi công trong PayrollPeriodRules: <= 4.75h (gồm ca sáng mùa đông 4.58h) -> 0.5 công (4h), > 4.75h -> 1.0 công (8h)
            decimal daytimeHours = rawHours <= 4.75m ? 4m : 8m;

            if (holidayDates.Contains(g.Key))
                holidayHours += daytimeHours;
        }

        return holidayHours;
    }
}
