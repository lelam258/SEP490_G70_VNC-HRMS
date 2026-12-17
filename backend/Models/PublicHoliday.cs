namespace Vnc.HRMS.Models;

/// <summary>
/// Danh mục ngày nghỉ Lễ, Tết hưởng nguyên lương theo từng năm (dùng để trừ khi tính ngày nghỉ phép và nhân hệ số OT 300%).
/// </summary>
public sealed class PublicHoliday
{
    public Guid HolidayId { get; set; }
    public DateOnly HolidayDate { get; set; }
    public int Year { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsCompensatoryDay { get; set; }
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
