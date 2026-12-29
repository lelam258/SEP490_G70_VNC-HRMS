using Vnc.HRMS.Common.Exceptions;

namespace Vnc.HRMS.Services.Rules;

/// <summary>Pure rules for the employment contract lifecycle shown to HR.</summary>
public static class ContractRules
{
    public const string Indefinite = "Hợp đồng không xác định thời hạn";
    public const string FixedTerm = "Hợp đồng xác định thời hạn";
    public const string Probation = "Hợp đồng thử việc";

    public const string Official = "official";
    public const string PartTime = "part_time";
    public const string Intern = "intern";

    // Older clients may still send the employment group as the contract type.
    public static string DefaultGroup(string contractType) => contractType.ToLowerInvariant() switch
    {
        PartTime or "hợp đồng bán thời gian / ctv" or "hợp đồng bán thời gian" or "hợp đồng hợp tác chuyên môn" => PartTime,
        Intern or "hợp đồng thực tập" or "hợp đồng thực tập sinh" => Intern,
        _ => Official
    };

    public static string ValidateGroup(string group) => group switch
    {
        Official or PartTime or Intern => group,
        _ => throw new AppException(400, "Nhóm nhân sự không hợp lệ.", "employmentGroup")
    };

    public static bool IsProbation(string? type)
        => string.Equals(type, Probation, StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "probation", StringComparison.OrdinalIgnoreCase);

    public static bool PaysContributions(string? group, string? contractType)
        => group == Official && !IsProbation(contractType);

    public static decimal? ResolveProbationPercent(string? group, string type, decimal? percent, bool keepLegacy = false)
    {
        if (!IsProbation(type)) return null;
        if (group == Intern)
            throw new AppException(400, "Thực tập không lương không áp dụng hợp đồng thử việc.", "contractType");
        // Older contracts stored the actual agreed pay. Never discount it again by default.
        if (keepLegacy && percent is null) return null;
        var value = percent ?? 85m;
        if (value is < 85m or > 100m || decimal.Round(value, 2) != value)
            throw new AppException(400, "Tỷ lệ thử việc từ 85% đến 100%, tối đa hai chữ số thập phân.", "probationPercent");
        return value;
    }

    /// <summary>Days before the end date at which a contract counts as expiring.</summary>
    public const int ExpiringWithinDays = 30;

    /// <summary>
    /// Status shown on screen, derived from the stored status and the contract dates:
    /// inactive, upcoming, expired, expiring or active.
    /// </summary>
    public static string DisplayStatus(string status, DateOnly from, DateOnly? to, DateOnly today)
    {
        if (!string.Equals(status, PayrollParameterRules.Active, StringComparison.OrdinalIgnoreCase)) return "inactive";
        if (from > today) return "upcoming";
        if (to is { } end && end < today) return "expired";
        if (to is { } soon && soon <= today.AddDays(ExpiringWithinDays)) return "expiring";
        return "active";
    }

    /// <summary>
    /// Hợp đồng đã hết hạn hoặc ngừng hiệu lực thì không được sửa lương hay gán/sửa phụ cấp.
    /// Hợp đồng sắp bắt đầu hoặc đang hiệu lực vẫn được thiết lập đãi ngộ.
    /// </summary>
    public static void EnsureCompensationEditable(string status, DateOnly from, DateOnly? to, DateOnly today)
    {
        var display = DisplayStatus(status, from, to, today);
        if (display == "expired")
            throw new AppException(400, $"Hợp đồng đã hết hạn từ {to:dd/MM/yyyy}, không thể thay đổi lương hoặc phụ cấp.");
        if (display == "inactive")
            throw new AppException(400, "Hợp đồng đã ngừng hiệu lực, không thể thay đổi lương hoặc phụ cấp.");
    }

    /// <summary>A contract without a fixed term ("không xác định thời hạn") never has an end date.</summary>
    public static bool IsIndefinite(string contractType)
        => contractType.Contains("không xác định", StringComparison.OrdinalIgnoreCase);

    /// <summary>Validates the contract term against its type.</summary>
    public static void EnsureTerm(string contractType, DateOnly from, DateOnly? to)
    {
        PayrollParameterRules.EnsureEffectiveRange(from, to);
        if (IsIndefinite(contractType) && to is not null)
            throw new AppException(400, "Hợp đồng vô thời hạn không có ngày kết thúc.", "effectiveTo");
        if (!IsIndefinite(contractType) && to is null)
            throw new AppException(400, "Hợp đồng có thời hạn phải có ngày kết thúc.", "effectiveTo");
    }

    /// <summary>Daily rate and monthly salary derived from the agreed base salary, as compensation settings do.</summary>
    public static (decimal DailyRate, decimal MonthlySalary) SalaryFromBase(string salaryType, decimal baseSalary, decimal standardWorkingDays, bool unpaidIntern = false)
    {
        if (unpaidIntern && baseSalary != 0m) throw new AppException(400, "Thực tập sinh không hưởng lương. Mức lương phải bằng 0.", "baseSalary");
        if (unpaidIntern) return (0m, 0m);
        if (baseSalary <= 0) throw new AppException(400, "Mức lương cơ bản phải lớn hơn 0.", "baseSalary");
        PayrollParameterRules.EnsureMoney(baseSalary, "Mức lương cơ bản");
        if (standardWorkingDays is <= 0 or > 31) throw new AppException(400, "Số ngày công chuẩn phải nằm trong khoảng từ 1 đến 31.", "standardWorkingDays");
        return salaryType == "daily"
            ? (baseSalary, baseSalary * standardWorkingDays)
            : (Math.Round(baseSalary / standardWorkingDays, 2), baseSalary);
    }
}
