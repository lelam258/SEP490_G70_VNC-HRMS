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

    // Canonical contract scopes used for LeavePolicyRule.ApplicableContractScopes
    public const string ScopeAll = "all";
    public const string ScopeOfficialLongTerm = "official_longterm";
    public const string ScopeProbation = "probation";
    public const string ScopePartTime = "part_time";
    public const string ScopeIntern = "intern";
    public const string ScopeNone = "none";

    public static readonly string[] ValidLeaveContractScopes =
    [
        ScopeOfficialLongTerm,
        ScopeProbation,
        ScopePartTime,
        ScopeIntern
    ];

    /// <summary>Maximum probation duration allowed under Labor Code 2019 Art. 25 (up to 180 days for enterprise managers).</summary>
    public const int MaxProbationDays = 180;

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

    public static void EnsureTypeAndGroup(string? group, string contractType)
    {
        if (group == Intern && IsIndefinite(contractType))
            throw new AppException(400, "Thực tập sinh không áp dụng hợp đồng vô thời hạn; vui lòng chọn hợp đồng có thời hạn.", "contractType");
        if (group == Intern && IsProbation(contractType))
            throw new AppException(400, "Thực tập không lương không áp dụng hợp đồng thử việc.", "contractType");
        if (group == PartTime && IsProbation(contractType))
            throw new AppException(400, "Nhóm bán thời gian / chuyên gia / hợp tác chuyên môn không áp dụng hợp đồng thử việc.", "contractType");
    }

    public static bool PaysContributions(string? group, string? contractType)
        => group == Official && !IsProbation(contractType);

    /// <summary>
    /// Cho phép cấu hình bật/tắt đóng BHXH bắt buộc:
    /// - Chính thức dài hạn: mặc định đóng (có thể tắt nếu là HĐLĐ thứ 2 đã đóng BHXH tại đơn vị khác).
    /// - Bán thời gian / CTV: mặc định không đóng (có thể bật theo Luật BHXH 2024 khi ký HĐLĐ từ 1 tháng trở lên).
    /// - Thử việc độc lập &amp; Thực tập không lương: không thuộc diện đóng BHXH bắt buộc.
    /// </summary>
    public static bool CanConfigureInsurance(string? group, string? contractType)
        => (group == Official && !IsProbation(contractType)) || group == PartTime;

    /// <summary>
    /// Cho phép cấu hình bật/tắt đóng đoàn phí công đoàn độc lập với BHXH (áp dụng cho chính thức dài hạn và bán thời gian).
    /// </summary>
    public static bool CanConfigureUnion(string? group, string? contractType)
        => (group == Official && !IsProbation(contractType)) || group == PartTime;

    public static bool ResolveInsuranceEligible(string? group, string? contractType, bool requested)
        => CanConfigureInsurance(group, contractType) && requested;

    public static bool ResolveUnionMember(string? group, string? contractType, bool requested)
        => CanConfigureUnion(group, contractType) && requested;

    /// <summary>
    /// Resolves a contract's canonical leave policy branch:
    /// official_longterm | probation | part_time | intern | none.
    /// </summary>
    public static string ResolveLeaveContractScope(string? employmentGroup, string? contractType)
    {
        if (string.IsNullOrWhiteSpace(employmentGroup) && string.IsNullOrWhiteSpace(contractType))
            return ScopeNone;

        var group = string.IsNullOrWhiteSpace(employmentGroup)
            ? DefaultGroup(contractType ?? string.Empty)
            : employmentGroup.Trim().ToLowerInvariant();

        if (group == Intern) return ScopeIntern;
        if (group == PartTime) return ScopePartTime;
        if (IsProbation(contractType)) return ScopeProbation;
        return ScopeOfficialLongTerm;
    }

    /// <summary>
    /// Auto-credited paid public holidays (Art. 112 Labor Code) apply to official staff (long-term and probation),
    /// not to part-time / collaborator / visiting experts paid strictly per worked day or unpaid interns.
    /// </summary>
    public static bool IsPaidHolidayEligible(string? employmentGroup, string? contractType)
    {
        var scope = ResolveLeaveContractScope(employmentGroup, contractType);
        return scope is ScopeOfficialLongTerm or ScopeProbation;
    }

    public static string ContractScopeLabelVi(string? scope) => (scope ?? ScopeNone).Trim().ToLowerInvariant() switch
    {
        ScopeOfficialLongTerm => "Chính thức dài hạn",
        ScopeProbation => "Hợp đồng thử việc",
        ScopePartTime => "Bán thời gian / Chuyên gia / CTV",
        ScopeIntern => "Thực tập sinh",
        ScopeAll => "Tất cả loại hợp đồng",
        _ => "Chưa có hợp đồng hiệu lực"
    };

    /// <summary>
    /// Validates and normalizes comma-separated contract scopes for LeavePolicyRule.
    /// Returns "all" when all 4 branches are selected or "all" is specified.
    /// </summary>
    public static string NormalizeLeaveContractScopes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ScopeAll;
        var tokens = raw
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .Distinct()
            .ToArray();

        if (tokens.Length == 0 || tokens.Contains(ScopeAll))
            return ScopeAll;

        var invalid = tokens.Where(t => !ValidLeaveContractScopes.Contains(t)).ToArray();
        if (invalid.Length > 0)
            throw new AppException(400, $"Nhóm hợp đồng áp dụng không hợp lệ: {string.Join(", ", invalid)}.");

        if (ValidLeaveContractScopes.All(v => tokens.Contains(v)))
            return ScopeAll;

        // Preserve canonical display order
        return string.Join(",", ValidLeaveContractScopes.Where(v => tokens.Contains(v)));
    }

    /// <summary>Checks whether a rule's ApplicableContractScopes permits a given staff contract scope.</summary>
    public static bool RuleMatchesContractScope(string? ruleScopes, string staffScope)
    {
        var normRule = string.IsNullOrWhiteSpace(ruleScopes) ? ScopeAll : ruleScopes.Trim().ToLowerInvariant();
        if (normRule == ScopeAll) return true;

        var normStaff = string.IsNullOrWhiteSpace(staffScope) ? ScopeNone : staffScope.Trim().ToLowerInvariant();
        if (normStaff == ScopeNone) return false;

        return normRule
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(normStaff, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Checks whether a leave policy rule applies to a staff member considering both contract scope
    /// and mandatory social insurance participation (e.g. part-time staff who opt into BHXH under Social Insurance Law 2024
    /// are also eligible for social_insurance-funded sick and maternity leave rules).
    /// </summary>
    public static bool RuleMatchesStaffContract(
        string? ruleScopes,
        string? rulePayerType,
        string staffScope,
        bool isInsuranceEligible)
    {
        if (RuleMatchesContractScope(ruleScopes, staffScope)) return true;

        if (isInsuranceEligible
            && string.Equals(staffScope, ScopePartTime, StringComparison.OrdinalIgnoreCase)
            && string.Equals(rulePayerType, "social_insurance", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Default PIT method on contract creation: probation (&lt; 3 months) and part-time / collaborator
    /// contracts default to 10% flat withholding; official long-term contracts use progressive brackets.
    /// Accountants can still override per contract in compensation settings (e.g. Form 08/CK-TNCN).
    /// </summary>
    public static string DefaultTaxMethod(string? group, string? contractType)
        => IsProbation(contractType) || group == PartTime ? "flat_10" : "progressive";

    public static decimal? ResolveProbationPercent(string? group, string type, decimal? percent, bool keepLegacy = false)
    {
        if (!IsProbation(type)) return null;
        if (group == Intern)
            throw new AppException(400, "Thực tập không lương không áp dụng hợp đồng thử việc.", "contractType");
        if (group == PartTime)
            throw new AppException(400, "Nhóm bán thời gian / chuyên gia / hợp tác chuyên môn không áp dụng hợp đồng thử việc.", "contractType");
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
        if (IsProbation(contractType) && to is { } end && (end.DayNumber - from.DayNumber + 1) > MaxProbationDays)
            throw new AppException(400, $"Thời hạn hợp đồng thử việc không được vượt quá {MaxProbationDays} ngày theo Bộ luật Lao động.", "effectiveTo");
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
