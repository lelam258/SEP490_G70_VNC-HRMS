namespace Vnc.HRMS.Models;

/// <summary>
/// Đơn xin phép đi muộn / về sớm (tối đa 4 lượt/tháng dương lịch, nộp đúng trong ngày, bắt buộc đính kèm ảnh minh chứng).
/// Không cần duyệt trước (trạng thái mặc định 'recorded' = miễn phạt tự động); Admin &amp; Kế toán hậu kiểm.
/// </summary>
public sealed class AttendanceExcuseRequest
{
    public Guid ExcuseId { get; set; }
    public Guid StaffId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? FacilityId { get; set; }
    public DateOnly ExcuseDate { get; set; }
    /// <summary>late | early | both</summary>
    public string ExcuseType { get; set; } = "late";
    /// <summary>morning | afternoon | full_day</summary>
    public string ShiftSession { get; set; } = "full_day";
    public string Reason { get; set; } = string.Empty;
    public string ProofImageUrl { get; set; } = string.Empty;
    /// <summary>recorded (Đã ghi nhận - Miễn phạt) | invalidated (Không hợp lệ - Vẫn tính phạt)</summary>
    public string Status { get; set; } = "recorded";
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
