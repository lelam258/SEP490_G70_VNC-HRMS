using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Common.Utils;

namespace Vnc.HRMS.Services.Rules;

public static class LeaveRules
{
    private static readonly HashSet<string> ValidLeaveTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "annual",
        "personal_paid",
        "sick",
        "maternity",
        "unpaid",
        "other"
    };

    public static void ValidateLeaveType(string? leaveType)
    {
        if (string.IsNullOrWhiteSpace(leaveType) || !ValidLeaveTypes.Contains(leaveType.Trim()))
        {
            throw new AppException(400, "Loại nghỉ phép không hợp lệ.");
        }
    }

    public static void ValidateDates(DateOnly startDate, DateOnly endDate, DateOnly? today = null)
    {
        if (endDate < startDate)
        {
            throw new AppException(400, "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");
        }

        var todayVn = today ?? TimeHelper.TodayInVietnam();
        if (startDate < todayVn)
        {
            throw new AppException(400, "Ngày bắt đầu nghỉ không được ở trong quá khứ.");
        }
    }

    /// <summary>Đếm ngày nghỉ khi chưa có lịch công bố: phòng khám làm cả tuần nên mọi ngày T2–CN đều tính.</summary>
    public static decimal CountWorkingDays(DateOnly startDate, DateOnly endDate, DateOnly? today = null)
        => CountLeaveDays(startDate, endDate, new HashSet<DateOnly>(), new HashSet<DateOnly>(), today);

    /// <summary>Thứ Hai của tuần chứa ngày đã cho (tuần lịch làm việc T2–CN).</summary>
    public static DateOnly MondayOf(DateOnly date)
        => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>
    /// Ngày nào trong khoảng nghỉ được tính là ngày nghỉ:
    /// tuần đã công bố lịch thì chỉ tính ngày nhân viên có ca chính (sáng/chiều) theo lịch;
    /// tuần chưa có lịch thì tạm tính mọi ngày T2–CN (phòng khám làm cả tuần, nhân viên có thể có ca Chủ nhật).
    /// </summary>
    public static IReadOnlyList<DateOnly> LeaveDates(
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly> publishedWeekMondays,
        IReadOnlySet<DateOnly> scheduledWorkDates)
    {
        var dates = new List<DateOnly>();
        for (var d = startDate; d <= endDate; d = d.AddDays(1))
        {
            var counted = !publishedWeekMondays.Contains(MondayOf(d)) || scheduledWorkDates.Contains(d);
            if (counted) dates.Add(d);
        }
        return dates;
    }

    /// <summary>Số ngày nghỉ của đơn theo lịch đã công bố; không có ngày nào phải đi làm thì từ chối (400).</summary>
    public static decimal CountLeaveDays(
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly> publishedWeekMondays,
        IReadOnlySet<DateOnly> scheduledWorkDates,
        DateOnly? today = null)
    {
        ValidateDates(startDate, endDate, today);

        decimal days = LeaveDates(startDate, endDate, publishedWeekMondays, scheduledWorkDates).Count;
        if (days <= 0)
        {
            throw new AppException(400, "Khoảng thời gian đã chọn không có ngày làm việc.");
        }

        return days;
    }

    /// <summary>
    /// Phân bổ số ngày nghỉ đã chốt trên đơn (total_days, đếm theo lịch lúc gửi đơn) cho từng ngày trong khoảng nghỉ,
    /// để tính công/lương theo tháng mà không đếm lại theo lịch (ngày đã nghỉ thì lịch không còn ca).
    /// Số ngày được chia đều cho mọi ngày trong khoảng nghỉ; đơn cũ không có total_days thì mỗi ngày tính 1 ngày.
    /// </summary>
    public static IEnumerable<(DateOnly Date, decimal Days)> DailyShares(DateOnly startDate, DateOnly endDate, decimal? totalDays)
    {
        if (endDate < startDate) yield break;
        var calendarDays = endDate.DayNumber - startDate.DayNumber + 1;
        var share = totalDays is > 0m ? totalDays.Value / calendarDays : 1m;
        for (var d = startDate; d <= endDate; d = d.AddDays(1)) yield return (d, share);
    }

    public static string ValidateAndNormalizeReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length < 10 || trimmed.Length > 500)
        {
            throw new AppException(400, "Lý do nghỉ phép phải từ 10 đến 500 ký tự.");
        }
        return trimmed;
    }
}
