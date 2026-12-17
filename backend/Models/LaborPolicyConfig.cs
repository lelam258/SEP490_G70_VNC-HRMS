namespace Vnc.HRMS.Models;

/// <summary>
/// Tham số định lượng pháp luật lao động (Quỹ phép năm, Trần giờ làm thêm, Hệ số lương OT, Ngưỡng BHXH) có hiệu lực thời gian.
/// </summary>
public sealed class LaborPolicyConfig
{
    public Guid ConfigId { get; set; }
    /// <summary>annual_quota | overtime | working_hours | social_insurance</summary>
    public string Category { get; set; } = string.Empty;
    public string PolicyKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal NumericValue { get; set; }
    /// <summary>days | hours | percent | years | boolean</summary>
    public string Unit { get; set; } = "days";
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public string? LegalReference { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
