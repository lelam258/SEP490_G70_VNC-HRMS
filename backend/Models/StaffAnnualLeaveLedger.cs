namespace Vnc.HRMS.Models;

/// <summary>
/// Sổ theo dõi điều chỉnh / bảo lưu quỹ phép năm và ghi đè điều kiện độc hại theo từng nhân viên theo năm.
/// </summary>
public sealed class StaffAnnualLeaveLedger
{
    public Guid LedgerId { get; set; }
    public Guid StaffId { get; set; }
    public int Year { get; set; }
    /// <summary>Ghi đè mức độc hại riêng cho nhân sự (null = kế thừa từ Khoa/Phòng): normal_12 | hazardous_14 | special_16</summary>
    public string? HazardLevelOverride { get; set; }
    /// <summary>Số ngày phép năm trước được phép bảo lưu sang đầu năm nay</summary>
    public decimal CarryOverDays { get; set; }
    /// <summary>Điều chỉnh cộng/trừ thủ công bởi HR/Admin (kèm ghi chú)</summary>
    public decimal ManualAdjustmentDays { get; set; }
    public string? Note { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
