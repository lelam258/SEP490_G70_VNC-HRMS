using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Vnc.HRMS.DTOs.Attendance;

public sealed class CreateAttendanceExcuseForm
{
    public DateOnly? ExcuseDate { get; set; }
    /// <summary>late | early | both</summary>
    [Required] public string ExcuseType { get; set; } = "late";
    /// <summary>morning | afternoon | full_day</summary>
    public string? ShiftSession { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; } = "";
    [Required] public IFormFile ProofImage { get; set; } = null!;
}

public sealed record ReviewAttendanceExcuseRequest(
    [Required] string Action,
    [StringLength(500)] string? Note);

public sealed record AttendanceExcuseItemDto(
    Guid ExcuseId,
    Guid StaffId,
    string StaffCode,
    string StaffName,
    Guid? DepartmentId,
    string? DepartmentName,
    string? PositionName,
    Guid? FacilityId,
    string? FacilityName,
    DateOnly ExcuseDate,
    string ExcuseType,
    string ShiftSession,
    string Reason,
    string ProofImageUrl,
    string Status,
    int MonthlyUsedCount,
    int MonthlyLimit,
    int RemainingCountInMonth,
    Guid? AttendanceRecordId,
    DateTime? ActualCheckIn,
    DateTime? ActualCheckOut,
    int? LateMinutes,
    int? EarlyMinutes,
    string? ReviewedByName,
    DateTime? ReviewedAt,
    string? ReviewNote,
    DateTime CreatedAt);

public sealed record MyAttendanceExcuseOverviewDto(
    string Month,
    DateOnly Today,
    int MonthlyLimit,
    int UsedCount,
    int RemainingCount,
    bool HasSubmittedToday,
    string[] TodayExcuseTypes,
    bool PayrollLocked,
    bool HasScheduleToday,
    string[] TodayScheduledShifts,
    bool HasApprovedFullDayLeaveToday,
    IReadOnlyList<AttendanceExcuseItemDto> Items);

public sealed class AttendanceExcuseFilter
{
    public string? Month { get; set; }
    public Guid? FacilityId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? StaffId { get; set; }
    public string? ExcuseType { get; set; }
    public string? Status { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed record AttendanceExcuseListDto(
    string Month,
    int MonthlyLimit,
    int Total,
    int Page,
    int PageSize,
    int RecordedCount,
    int InvalidatedCount,
    IReadOnlyList<AttendanceExcuseItemDto> Items,
    bool CanReviewMonth = true,
    string? ReviewLockReason = null);
