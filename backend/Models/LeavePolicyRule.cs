namespace Vnc.HRMS.Models;

/// <summary>
/// Phiên bản quy tắc chi tiết cho từng chế độ / sự kiện nghỉ phép (hỗ trợ EffectiveFrom - EffectiveTo khi Nhà nước sửa luật).
/// </summary>
public sealed class LeavePolicyRule
{
    public Guid RuleId { get; set; }
    /// <summary>Mã loại nghỉ gốc trong bảng leave_types: annual | personal_paid | sick | maternity | unpaid | other</summary>
    public string LeaveTypeCode { get; set; } = string.Empty;
    /// <summary>Mã sự kiện con duy nhất theo nghiệp vụ (VD: paternity_csection, marriage_self, bereavement_parent...)</summary>
    public string SubCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>employer | social_insurance | unpaid</summary>
    public string PayerType { get; set; } = "employer";
    /// <summary>Tỷ lệ hưởng (VD: 100%, 75%, 0%)</summary>
    public decimal BenefitRatePercent { get; set; } = 100m;
    /// <summary>Số ngày tối đa cho 1 lần xin nghỉ (null = kiểm tra theo quỹ phép năm hoặc không giới hạn cứng)</summary>
    public decimal? MaxDaysPerRequest { get; set; }
    /// <summary>Số ngày tối đa trong 1 năm dương lịch (VD: chăm con < 3 tuổi = 20 ngày/năm)</summary>
    public decimal? MaxDaysPerYear { get; set; }
    /// <summary>all | male | female (Giới tính được phép áp dụng chế độ nghỉ)</summary>
    public string ApplicableGender { get; set; } = "all";
    /// <summary>all | danh sách nhánh HĐ cách nhau bằng dấu phẩy: official_longterm, probation, part_time, intern</summary>
    public string ApplicableContractScopes { get; set; } = "all";
    /// <summary>working_days (T2–CN trừ Lễ Tết) | calendar_days (tính cả Lễ Tết như thai sản 6 tháng)</summary>
    public string CountingMode { get; set; } = "working_days";
    public bool AllowHalfDay { get; set; } = true;
    public bool RequireAttachment { get; set; }
    /// <summary>Cửa sổ thời gian được nghỉ tính từ ngày xảy ra sự kiện EventDate (VD: 60 ngày kể từ ngày vợ sinh)</summary>
    public int? ClaimWindowDays { get; set; }
    /// <summary>Số ngày tối đa cho phép nộp đơn bổ sung lùi ngày (VD: ốm cấp cứu / tang sự đột xuất = 5 ngày)</summary>
    public int AllowRetroactiveDays { get; set; }
    /// <summary>Nhãn gợi ý cho trường Ngày sự kiện (VD: "Ngày sinh của con", "Ngày kết hôn")</summary>
    public string? EventDateLabel { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public string? LegalReference { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
