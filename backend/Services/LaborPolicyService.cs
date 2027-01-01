using System.Data;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Common.Utils;
using Vnc.HRMS.DTOs.LaborPolicy;
using Vnc.HRMS.Models;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Services;

public sealed class LaborPolicyService(
    AppDbContext db,
    IUnitOfWork unitOfWork,
    IAuditLogHelper auditHelper) : ILaborPolicyService
{
    private static readonly DateOnly DefaultLawEffectiveDate = new(2025, 7, 1);

    private static string GetLeaveTypeName(string code) => code.ToLowerInvariant() switch
    {
        "annual" => "Nghỉ phép hằng năm",
        "personal_paid" => "Nghỉ chế độ có hưởng lương (Hiếu/Hỉ/Nghỉ bù)",
        "sick" => "Nghỉ ốm đau & Chăm con ốm (BHXH)",
        "maternity" => "Nghỉ thai sản (BHXH)",
        "unpaid" => "Nghỉ không hưởng lương",
        _ => "Khác"
    };

    public static string DefaultContractScopesForSubCode(string? subCode) => (subCode ?? "").Trim().ToLowerInvariant() switch
    {
        "annual_standard" => ContractRules.ScopeOfficialLongTerm,
        "marriage_self" or "marriage_child" => ContractRules.ScopeOfficialLongTerm,
        "bereavement_immediate" or "compensatory_duty" or "occupational_accident"
            => $"{ContractRules.ScopeOfficialLongTerm},{ContractRules.ScopeProbation}",
        "cme_training" => ContractRules.ScopeOfficialLongTerm,
        "sick_self" or "sick_child_under3" or "sick_child_3to7" or "sick_long_term" or "recovery_leave"
            => ContractRules.ScopeOfficialLongTerm,
        "prenatal_checkup" or "maternity_birth_standard" or "maternity_miscarriage"
            or "paternity_normal" or "paternity_csection" or "paternity_twins" or "paternity_twins_csection"
            => ContractRules.ScopeOfficialLongTerm,
        _ => ContractRules.ScopeAll
    };

    public static string? ValidateChildAgeForSickLeave(string? subCode, DateOnly startDate, DateOnly? childBirthDate)
    {
        var norm = (subCode ?? "").Trim().ToLowerInvariant();
        if (norm is not ("sick_child_under3" or "sick_child_3to7"))
            return null;

        if (!childBirthDate.HasValue)
            return "Vui lòng nhập 'Ngày sinh của con' để kiểm tra điều kiện độ tuổi hưởng chế độ chăm con ốm.";

        if (childBirthDate.Value > startDate)
            return "Ngày sinh của con không được lớn hơn ngày bắt đầu nghỉ.";

        if (norm == "sick_child_under3" && startDate >= childBirthDate.Value.AddYears(3))
            return "Chế độ chăm con ốm dưới 03 tuổi chỉ áp dụng khi con chưa đủ 03 tuổi tại ngày bắt đầu nghỉ.";

        if (norm == "sick_child_3to7" && (startDate < childBirthDate.Value.AddYears(3) || startDate >= childBirthDate.Value.AddYears(7)))
            return "Chế độ chăm con ốm từ đủ 03 đến dưới 07 tuổi chỉ áp dụng khi tuổi của con nằm trong khoảng này tại ngày bắt đầu nghỉ.";

        return null;
    }

    public static string? NormalizeStaffGender(string? rawGender)
    {
        if (string.IsNullOrWhiteSpace(rawGender)) return null;
        var g = rawGender.Trim().ToLowerInvariant();
        if (g is "male" or "nam" or "m") return "male";
        if (g is "female" or "nữ" or "nu" or "f") return "female";
        return null;
    }

    private static List<LeavePolicyRule> BuildExtraClinicRules(DateTime nowSeed) =>
    [
        new()
        {
            RuleId = Guid.NewGuid(),
            LeaveTypeCode = "personal_paid",
            SubCode = "occupational_accident",
            Name = "Tai nạn lao động / Bệnh nghề nghiệp & Phơi nhiễm y tế",
            Description = "Điều trị tai nạn lao động, phơi nhiễm máu/dịch tiết hoặc tia xạ trong ca làm việc: đơn vị trả 100% lương theo hợp đồng trong thời gian nghỉ điều trị.",
            PayerType = "employer",
            BenefitRatePercent = 100m,
            MaxDaysPerRequest = null,
            MaxDaysPerYear = null,
            ApplicableGender = "all",
            ApplicableContractScopes = DefaultContractScopesForSubCode("occupational_accident"),
            CountingMode = "working_days",
            AllowHalfDay = false,
            RequireAttachment = true,
            AllowRetroactiveDays = 10,
            EventDateLabel = "Ngày xảy ra tai nạn / phơi nhiễm",
            EffectiveFrom = DefaultLawEffectiveDate,
            EffectiveTo = null,
            LegalReference = "Điều 38 Luật An toàn, vệ sinh lao động",
            DisplayOrder = 24,
            IsActive = true,
            CreatedAt = nowSeed,
            UpdatedAt = nowSeed
        },
        new()
        {
            RuleId = Guid.NewGuid(),
            LeaveTypeCode = "personal_paid",
            SubCode = "cme_training",
            Name = "Nghỉ đi đào tạo / Hội thảo chuyên môn & CME",
            Description = "Tham gia khóa học nâng cao, tập huấn chuyên môn hoặc hội thảo cấp chứng chỉ CME theo cử đi của Phòng khám (hưởng 100% lương, không trừ phép năm).",
            PayerType = "employer",
            BenefitRatePercent = 100m,
            MaxDaysPerRequest = 10m,
            MaxDaysPerYear = 20m,
            ApplicableGender = "all",
            ApplicableContractScopes = DefaultContractScopesForSubCode("cme_training"),
            CountingMode = "working_days",
            AllowHalfDay = true,
            RequireAttachment = true,
            AllowRetroactiveDays = 2,
            EffectiveFrom = DefaultLawEffectiveDate,
            EffectiveTo = null,
            LegalReference = "Quy chế đào tạo liên tục CME & Luật Khám bệnh, chữa bệnh",
            DisplayOrder = 25,
            IsActive = true,
            CreatedAt = nowSeed,
            UpdatedAt = nowSeed
        },
        new()
        {
            RuleId = Guid.NewGuid(),
            LeaveTypeCode = "sick",
            SubCode = "sick_long_term",
            Name = "Nghỉ ốm đau bệnh cần chữa trị dài ngày (Danh mục BYT)",
            Description = "Áp dụng cho bệnh thuộc Danh mục bệnh cần chữa trị dài ngày của BYT: hưởng 75% trong hạn mức ngày làm việc/năm, sau đó hưởng tiếp 65%/55%/50% theo thời gian đóng BHXH.",
            PayerType = "social_insurance",
            BenefitRatePercent = 75m,
            MaxDaysPerRequest = 180m,
            MaxDaysPerYear = 180m,
            ApplicableGender = "all",
            ApplicableContractScopes = DefaultContractScopesForSubCode("sick_long_term"),
            CountingMode = "working_days",
            AllowHalfDay = false,
            RequireAttachment = true,
            AllowRetroactiveDays = 10,
            EffectiveFrom = DefaultLawEffectiveDate,
            EffectiveTo = null,
            LegalReference = "Điều 43 Luật BHXH 2024 & Thông tư 46/2016/TT-BYT",
            DisplayOrder = 33,
            IsActive = true,
            CreatedAt = nowSeed,
            UpdatedAt = nowSeed
        },
        new()
        {
            RuleId = Guid.NewGuid(),
            LeaveTypeCode = "maternity",
            SubCode = "maternity_miscarriage",
            Name = "Nghỉ sẩy thai, phá thai bệnh lý, thai chết lưu",
            Description = "Nghỉ từ 10 đến 50 ngày dương lịch tùy tuổi thai (10 ngày < 5 tuần; 20 ngày 5–13 tuần; 40 ngày 13–25 tuần; 50 ngày ≥ 25 tuần), hưởng 100% BHXH.",
            PayerType = "social_insurance",
            BenefitRatePercent = 100m,
            MaxDaysPerRequest = 50m,
            MaxDaysPerYear = 50m,
            ApplicableGender = "female",
            ApplicableContractScopes = DefaultContractScopesForSubCode("maternity_miscarriage"),
            CountingMode = "calendar_days",
            AllowHalfDay = false,
            RequireAttachment = true,
            AllowRetroactiveDays = 10,
            EventDateLabel = "Ngày chỉ định y tế / ra viện",
            EffectiveFrom = DefaultLawEffectiveDate,
            EffectiveTo = null,
            LegalReference = "Điều 52 Luật Bảo hiểm xã hội 2024",
            DisplayOrder = 46,
            IsActive = true,
            CreatedAt = nowSeed,
            UpdatedAt = nowSeed
        },
        new()
        {
            RuleId = Guid.NewGuid(),
            LeaveTypeCode = "sick",
            SubCode = "recovery_leave",
            Name = "Nghỉ dưỡng sức, phục hồi sức khỏe sau ốm đau / thai sản",
            Description = "Nghỉ từ 05 đến 10 ngày (tính cả ngày lễ, Tết, nghỉ hằng tuần) hưởng 30% mức tham chiếu từ Quỹ BHXH.",
            PayerType = "social_insurance",
            BenefitRatePercent = 30m,
            MaxDaysPerRequest = 10m,
            MaxDaysPerYear = 10m,
            ApplicableGender = "all",
            ApplicableContractScopes = DefaultContractScopesForSubCode("recovery_leave"),
            CountingMode = "calendar_days",
            AllowHalfDay = false,
            RequireAttachment = true,
            AllowRetroactiveDays = 5,
            EffectiveFrom = DefaultLawEffectiveDate,
            EffectiveTo = null,
            LegalReference = "Điều 46 & Điều 60 Luật Bảo hiểm xã hội 2024",
            DisplayOrder = 34,
            IsActive = true,
            CreatedAt = nowSeed,
            UpdatedAt = nowSeed
        },
        new()
        {
            RuleId = Guid.NewGuid(),
            LeaveTypeCode = "unpaid",
            SubCode = "sick_unpaid",
            Name = "Nghỉ ốm đau / Khám chữa bệnh không hưởng BHXH",
            Description = "Áp dụng cho nhân sự không thuộc diện đóng BHXH (thử việc, bán thời gian/CTV, thực tập sinh) hoặc nhân sự chính thức nghỉ ốm không có giấy hưởng BHXH C65-HD. Cho phép nộp bổ sung lùi tối đa 07 ngày.",
            PayerType = "unpaid",
            BenefitRatePercent = 0m,
            MaxDaysPerRequest = null,
            MaxDaysPerYear = null,
            ApplicableGender = "all",
            ApplicableContractScopes = ContractRules.ScopeAll,
            CountingMode = "working_days",
            AllowHalfDay = true,
            RequireAttachment = false,
            AllowRetroactiveDays = 7,
            EffectiveFrom = DefaultLawEffectiveDate,
            EffectiveTo = null,
            LegalReference = "Quy chế nội bộ phòng khám & Điều 115 BLLĐ 2019",
            DisplayOrder = 49,
            IsActive = true,
            CreatedAt = nowSeed,
            UpdatedAt = nowSeed
        },
        new()
        {
            RuleId = Guid.NewGuid(),
            LeaveTypeCode = "other",
            SubCode = "other_special",
            Name = "Nghỉ chế độ khác (Theo phê duyệt)",
            Description = "Áp dụng cho các trường hợp nghỉ đặc biệt khác không thuộc nhóm chuẩn.",
            PayerType = "unpaid",
            BenefitRatePercent = 0m,
            ApplicableGender = "all",
            ApplicableContractScopes = ContractRules.ScopeAll,
            CountingMode = "working_days",
            AllowHalfDay = true,
            RequireAttachment = false,
            AllowRetroactiveDays = 2,
            EffectiveFrom = DefaultLawEffectiveDate,
            EffectiveTo = null,
            LegalReference = "Quy chế nội bộ đơn vị",
            DisplayOrder = 90,
            IsActive = true,
            CreatedAt = nowSeed,
            UpdatedAt = nowSeed
        }
    ];

    public async Task EnsureSeededAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        // Always ensure all 6 standard leave_types exist (including "other")
        var existingLeaveTypes = await db.LeaveTypes.ToDictionaryAsync(t => t.Code.ToLowerInvariant(), ct);
        (string Code, string Name, string Desc, bool IsPaid)[] stdLeaveTypes =
        [
            ("annual", "Nghỉ phép năm", "Nghỉ phép hằng năm hưởng 100% lương đơn vị (Điều 113 BLLĐ 2019)", true),
            ("personal_paid", "Nghỉ việc riêng (hưởng lương)", "Nghỉ kết hôn, tang chế tứ thân phụ mẫu, nghỉ bù trực, TNLĐ/đào tạo hưởng 100% lương", true),
            ("sick", "Nghỉ ốm đau, chăm con ốm", "Nghỉ hưởng trợ cấp từ Quỹ BHXH (Luật BHXH 2024) — Đơn vị không trả trùng lương công", false),
            ("maternity", "Nghỉ thai sản", "Khám thai, sinh con, nam nghỉ khi vợ sinh hưởng 100% từ Quỹ BHXH (Luật BHXH 2024)", false),
            ("unpaid", "Nghỉ không lương", "Nghỉ việc riêng / nghỉ ốm không hưởng lương theo thông báo hoặc thỏa thuận (Điều 115 BLLĐ 2019)", false),
            ("other", "Nghỉ chế độ khác", "Các trường hợp nghỉ đặc biệt khác theo phê duyệt của Quản lý / Phòng khám", false)
        ];

        bool addedLeaveTypes = false;
        foreach (var lt in stdLeaveTypes)
        {
            if (!existingLeaveTypes.ContainsKey(lt.Code))
            {
                db.LeaveTypes.Add(new LeaveType
                {
                    LeaveTypeId = Guid.NewGuid(),
                    Code = lt.Code,
                    Name = lt.Name,
                    Description = lt.Desc,
                    IsPaid = lt.IsPaid,
                    Status = "active",
                    CreatedAt = now,
                    UpdatedAt = now
                });
                addedLeaveTypes = true;
            }
        }

        bool hasRules = await db.LeavePolicyRules.AsNoTracking().AnyAsync(ct);
        bool hasConfigs = await db.LaborPolicyConfigs.AsNoTracking().AnyAsync(ct);
        if (hasRules && hasConfigs)
        {
            bool changedExisting = addedLeaveTypes;

            // Backfill ApplicableGender & ApplicableContractScopes on previously seeded unedited rules
            var existingRules = await db.LeavePolicyRules.ToListAsync(ct);
            foreach (var r in existingRules)
            {
                if (r.ApplicableGender == "all" &&
                    (r.SubCode == "prenatal_checkup"
                     || r.SubCode == "maternity_birth_standard"
                     || r.SubCode == "maternity_miscarriage"
                     || r.SubCode.StartsWith("paternity_", StringComparison.OrdinalIgnoreCase)))
                {
                    r.ApplicableGender = r.SubCode.StartsWith("paternity_", StringComparison.OrdinalIgnoreCase)
                        ? "male"
                        : "female";
                    changedExisting = true;
                }

                // Only auto-assign default contract scopes if never manually edited by HR/Admin and still default "all"
                var defaultScope = DefaultContractScopesForSubCode(r.SubCode);
                if (r.UpdatedBy == null
                    && string.Equals(r.ApplicableContractScopes, ContractRules.ScopeAll, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(defaultScope, ContractRules.ScopeAll, StringComparison.OrdinalIgnoreCase))
                {
                    r.ApplicableContractScopes = defaultScope;
                    changedExisting = true;
                }

                // Refresh outdated statutory descriptions on untouched seeded rules
                if (r.UpdatedBy == null)
                {
                    if (string.Equals(r.SubCode, "annual_standard", StringComparison.OrdinalIgnoreCase)
                        && (r.Description?.Contains("Chủ nhật", StringComparison.OrdinalIgnoreCase) == true))
                    {
                        r.Description = "Hưởng 100% lương theo hợp đồng, trừ vào quỹ phép năm (12/14/16 ngày + thâm niên). Tự động trừ ngày nghỉ Lễ, Tết (phòng khám làm việc cả tuần T2–CN).";
                        changedExisting = true;
                    }
                    else if (string.Equals(r.SubCode, "prenatal_checkup", StringComparison.OrdinalIgnoreCase)
                        && (r.Description?.Contains("thông thường 01 ngày/lần", StringComparison.OrdinalIgnoreCase) == true))
                    {
                        r.Description = "Tối đa 05 lần khám thai, tối đa 02 ngày làm việc/lần hưởng 100% BHXH (Điều 51 Luật BHXH 2024).";
                        changedExisting = true;
                    }
                    else if (string.Equals(r.SubCode, "sick_long_term", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(r.CountingMode, "calendar_days", StringComparison.OrdinalIgnoreCase))
                    {
                        r.CountingMode = "working_days";
                        r.Description = "Áp dụng cho bệnh thuộc Danh mục bệnh cần chữa trị dài ngày của BYT: hưởng 75% trong hạn mức ngày làm việc/năm, sau đó hưởng tiếp 65%/55%/50% theo thời gian đóng BHXH.";
                        changedExisting = true;
                    }
                }
            }

            // Idempotently backfill additional clinic-specific & statutory rules for existing databases
            var existingSubCodes = existingRules
                .Select(r => r.SubCode)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var r in BuildExtraClinicRules(now))
            {
                if (!existingSubCodes.Contains(r.SubCode))
                {
                    db.LeavePolicyRules.Add(r);
                    changedExisting = true;
                }
            }

            if (changedExisting)
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
            return;
        }

        // 2. Seed statutory LeavePolicyRules (BLLĐ 2019 + NĐ 145/2020 + Luật BHXH 2024)
        if (!hasRules)
        {
            LeavePolicyRule Rule(
                int order,
                string leaveType,
                string subCode,
                string name,
                string desc,
                string payer,
                decimal rate,
                decimal? maxReq,
                decimal? maxYear,
                string counting,
                bool halfDay,
                bool reqAttach,
                int? windowDays,
                int retroDays,
                string? eventLabel,
                string legalRef) => new()
            {
                RuleId = Guid.NewGuid(),
                LeaveTypeCode = leaveType,
                SubCode = subCode,
                Name = name,
                Description = desc,
                PayerType = payer,
                BenefitRatePercent = rate,
                MaxDaysPerRequest = maxReq,
                MaxDaysPerYear = maxYear,
                CountingMode = counting,
                AllowHalfDay = halfDay,
                RequireAttachment = reqAttach,
                ClaimWindowDays = windowDays,
                AllowRetroactiveDays = retroDays,
                EventDateLabel = eventLabel,
                ApplicableGender = subCode.StartsWith("paternity_", StringComparison.OrdinalIgnoreCase)
                    ? "male"
                    : subCode is "prenatal_checkup" or "maternity_birth_standard" or "maternity_miscarriage"
                        ? "female"
                        : "all",
                ApplicableContractScopes = DefaultContractScopesForSubCode(subCode),
                EffectiveFrom = DefaultLawEffectiveDate,
                EffectiveTo = null,
                LegalReference = legalRef,
                DisplayOrder = order,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };

            db.LeavePolicyRules.AddRange(
                Rule(10, "annual", "annual_standard",
                    "Nghỉ phép hằng năm (Theo quỹ phép cá nhân)",
                    "Hưởng 100% lương theo hợp đồng, trừ vào quỹ phép năm (12/14/16 ngày + thâm niên). Tự động trừ ngày nghỉ Lễ, Tết (phòng khám làm việc cả tuần T2–CN).",
                    "employer", 100m, null, null, "working_days", true, false, null, 1, null,
                    "Điều 113, 114 BLLĐ 2019 & Điều 65–67 NĐ 145/2020/NĐ-CP"),

                Rule(20, "personal_paid", "marriage_self",
                    "Bản thân kết hôn",
                    "Nhân viên kết hôn được nghỉ tối đa 03 ngày làm việc hưởng nguyên lương.",
                    "employer", 100m, 3m, 3m, "working_days", false, true, 30, 3, "Ngày đăng ký kết hôn / lễ cưới",
                    "Khoản 1a Điều 115 Bộ luật Lao động 2019"),

                Rule(21, "personal_paid", "marriage_child",
                    "Con đẻ / con nuôi kết hôn",
                    "Con đẻ hoặc con nuôi kết hôn được nghỉ tối đa 01 ngày làm việc hưởng nguyên lương.",
                    "employer", 100m, 1m, 3m, "working_days", false, true, 15, 2, "Ngày cưới của con",
                    "Khoản 1b Điều 115 Bộ luật Lao động 2019"),

                Rule(22, "personal_paid", "bereavement_immediate",
                    "Tang chế tứ thân phụ mẫu, vợ/chồng, con",
                    "Cha đẻ, mẹ đẻ, cha nuôi, mẹ nuôi (của bản thân hoặc vợ/chồng); vợ/chồng; con đẻ, con nuôi mất: nghỉ tối đa 03 ngày hưởng nguyên lương theo hợp đồng.",
                    "employer", 100m, 3m, null, "working_days", false, true, 15, 7, "Ngày mất",
                    "Khoản 1c Điều 115 Bộ luật Lao động 2019"),

                Rule(23, "personal_paid", "compensatory_duty",
                    "Nghỉ bù sau ca trực y tế / làm thêm",
                    "Nghỉ bù hưởng nguyên lương sau ca trực chuyên môn hoặc hỗ trợ ngoài giờ theo phân công của Trưởng khoa.",
                    "employer", 100m, 2m, null, "working_days", true, false, null, 2, null,
                    "Quyết định 73/2011/QĐ-TTg & Điều 98, 111 BLLĐ 2019"),

                Rule(30, "sick", "sick_self",
                    "Bản thân ốm đau / tai nạn (Có giấy BHXH)",
                    "Quỹ BHXH chi trả 75% lương đóng BHXH theo hồ sơ C65-HD (không cộng vào lương công đơn vị). Hỗ trợ nghỉ ốm nửa ngày (0.5 ngày) theo Luật BHXH 2024.",
                    "social_insurance", 75m, null, 30m, "working_days", true, true, null, 7, null,
                    "Điều 42–45 Luật Bảo hiểm xã hội 2024"),

                Rule(31, "sick", "sick_child_under3",
                    "Nghỉ chăm con ốm dưới 03 tuổi",
                    "Tối đa 20 ngày làm việc/năm đối với con dưới 03 tuổi, hưởng 75% từ Quỹ BHXH.",
                    "social_insurance", 75m, 20m, 20m, "working_days", true, true, null, 7, "Ngày sinh của con",
                    "Khoản 1a Điều 44 Luật Bảo hiểm xã hội 2024"),

                Rule(32, "sick", "sick_child_3to7",
                    "Nghỉ chăm con ốm từ đủ 03 đến dưới 07 tuổi",
                    "Tối đa 15 ngày làm việc/năm đối với con từ đủ 03 đến dưới 07 tuổi, hưởng 75% từ Quỹ BHXH.",
                    "social_insurance", 75m, 15m, 15m, "working_days", true, true, null, 7, "Ngày sinh của con",
                    "Khoản 1b Điều 44 Luật Bảo hiểm xã hội 2024"),

                Rule(40, "maternity", "prenatal_checkup",
                    "Nghỉ đi khám thai",
                    "Tối đa 05 lần khám thai, tối đa 02 ngày làm việc/lần hưởng 100% BHXH (Điều 51 Luật BHXH 2024).",
                    "social_insurance", 100m, 2m, 10m, "working_days", true, true, null, 3, null,
                    "Điều 51 Luật Bảo hiểm xã hội 2024"),

                Rule(41, "maternity", "maternity_birth_standard",
                    "Lao động nữ nghỉ sinh con (06 tháng)",
                    "Nghỉ 06 tháng tính theo ngày dương lịch (bao gồm cả ngày Lễ, Tết); nghỉ trước sinh không quá 02 tháng.",
                    "social_insurance", 100m, 186m, 245m, "calendar_days", false, true, null, 10, "Ngày dự sinh / ngày sinh",
                    "Điều 139 BLLĐ 2019 & Điều 53 Luật BHXH 2024"),

                Rule(42, "maternity", "paternity_normal",
                    "Nam nghỉ khi vợ sinh thường",
                    "Lao động nam đang đóng BHXH được nghỉ 05 ngày làm việc trong vòng 60 ngày kể từ ngày vợ sinh.",
                    "social_insurance", 100m, 5m, 14m, "working_days", false, true, 60, 7, "Ngày sinh của con",
                    "Khoản 2a Điều 53 Luật Bảo hiểm xã hội 2024"),

                Rule(43, "maternity", "paternity_csection",
                    "Nam nghỉ khi vợ sinh phẫu thuật (sinh mổ) hoặc sinh dưới 32 tuần",
                    "Lao động nam đang đóng BHXH được nghỉ 07 ngày làm việc trong vòng 60 ngày kể từ ngày vợ sinh.",
                    "social_insurance", 100m, 7m, 14m, "working_days", false, true, 60, 7, "Ngày sinh của con",
                    "Khoản 2b Điều 53 Luật Bảo hiểm xã hội 2024"),

                Rule(44, "maternity", "paternity_twins",
                    "Nam nghỉ khi vợ sinh đôi (sinh thường)",
                    "Lao động nam đang đóng BHXH được nghỉ 10 ngày làm việc trong vòng 60 ngày kể từ ngày vợ sinh.",
                    "social_insurance", 100m, 10m, 14m, "working_days", false, true, 60, 7, "Ngày sinh của con",
                    "Khoản 2c Điều 53 Luật Bảo hiểm xã hội 2024"),

                Rule(45, "maternity", "paternity_twins_csection",
                    "Nam nghỉ khi vợ sinh đôi trở lên phải phẫu thuật",
                    "Lao động nam đang đóng BHXH được nghỉ 14 ngày làm việc trong vòng 60 ngày kể từ ngày vợ sinh.",
                    "social_insurance", 100m, 14m, 14m, "working_days", false, true, 60, 7, "Ngày sinh của con",
                    "Khoản 2d Điều 53 Luật Bảo hiểm xã hội 2024"),

                Rule(50, "unpaid", "bereavement_extended",
                    "Hiếu / Hỉ ông bà, anh chị em ruột (01 ngày không lương)",
                    "Ông bà nội/ngoại, anh chị em ruột mất; cha/mẹ hoặc anh chị em ruột kết hôn: nghỉ 01 ngày không hưởng lương.",
                    "unpaid", 0m, 1m, null, "working_days", false, false, 15, 5, "Ngày diễn ra sự kiện",
                    "Khoản 2 Điều 115 Bộ luật Lao động 2019"),

                Rule(51, "unpaid", "unpaid_agreed",
                    "Nghỉ không hưởng lương theo thỏa thuận",
                    "Nghỉ việc riêng không hưởng lương khi được Trưởng khoa / Nhân sự phê duyệt. Từ 14 ngày làm việc/tháng trở lên không đóng BHXH.",
                    "unpaid", 0m, null, null, "working_days", true, false, null, 2, null,
                    "Khoản 3 Điều 115 BLLĐ 2019 & Luật BHXH 2024")
            );
            db.LeavePolicyRules.AddRange(BuildExtraClinicRules(now));
        }

        // 3. Seed statutory LaborPolicyConfigs
        if (!hasConfigs)
        {
            LaborPolicyConfig Cfg(string cat, string key, string name, string desc, decimal val, string unit, string legalRef) => new()
            {
                ConfigId = Guid.NewGuid(),
                Category = cat,
                PolicyKey = key,
                DisplayName = name,
                Description = desc,
                NumericValue = val,
                Unit = unit,
                EffectiveFrom = DefaultLawEffectiveDate,
                EffectiveTo = null,
                LegalReference = legalRef,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };

            db.LaborPolicyConfigs.AddRange(
                Cfg("annual_quota", "annual_base_normal", "Phép năm chuẩn — Điều kiện bình thường",
                    "Số ngày phép năm hưởng nguyên lương khi làm đủ 12 tháng ở điều kiện bình thường.", 12m, "days",
                    "Khoản 1a Điều 113 BLLĐ 2019"),
                Cfg("annual_quota", "annual_base_hazardous", "Phép năm chuẩn — Nghề nặng nhọc, độc hại y tế",
                    "Áp dụng cho khoa lâm sàng/cận lâm sàng nặng nhọc, độc hại, nguy hiểm theo danh mục.", 14m, "days",
                    "Khoản 1b Điều 113 BLLĐ 2019 & TT 11/2020/TT-BLĐTBXH"),
                Cfg("annual_quota", "annual_base_special", "Phép năm chuẩn — Đặc biệt nặng nhọc, độc hại",
                    "Áp dụng cho các bộ phận đặc biệt nặng nhọc, độc hại, nguy hiểm.", 16m, "days",
                    "Khoản 1c Điều 113 BLLĐ 2019"),
                Cfg("annual_quota", "seniority_years_step", "Chu kỳ năm thâm niên cộng thêm phép",
                    "Cứ đủ X năm làm việc tại đơn vị thì được cộng thêm phép thâm niên.", 5m, "years",
                    "Điều 114 Bộ luật Lao động 2019"),
                Cfg("annual_quota", "seniority_bonus_days_per_step", "Số ngày phép cộng thêm mỗi chu kỳ thâm niên",
                    "Số ngày phép cộng thêm cho mỗi mốc thâm niên đủ điều kiện.", 1m, "days",
                    "Điều 114 Bộ luật Lao động 2019"),

                Cfg("working_hours", "standard_hours_per_day", "Giờ làm việc bình thường tối đa / ngày",
                    "Thời giờ làm việc bình thường trong 01 ngày.", 8m, "hours",
                    "Khoản 1 Điều 105 Bộ luật Lao động 2019"),
                Cfg("working_hours", "max_hours_per_week", "Giờ làm việc bình thường tối đa / tuần",
                    "Tổng thời giờ làm việc bình thường tối đa trong 01 tuần.", 48m, "hours",
                    "Điều 105 Bộ luật Lao động 2019"),
                Cfg("working_hours", "min_rest_hours_between_shifts", "Nghỉ chuyển ca tối thiểu giữa 2 ca",
                    "Người lao động làm việc theo ca được nghỉ ít nhất 12 giờ trước khi chuyển sang ca khác.", 12m, "hours",
                    "Điều 110 Bộ luật Lao động 2019"),
                Cfg("working_hours", "min_weekly_off_days_per_month", "Số ngày nghỉ hằng tuần tối thiểu / tháng",
                    "Bình quân 01 tháng phải nghỉ ít nhất 04 ngày nếu chu kỳ trực không nghỉ cố định hằng tuần.", 4m, "days",
                    "Khoản 1 Điều 111 Bộ luật Lao động 2019"),

                Cfg("overtime", "ot_cap_daily_hours", "Trần giờ làm thêm tối đa / ngày thường",
                    "Không quá 50% số giờ làm việc bình thường trong 01 ngày (tương ứng 4 giờ với ca 8 giờ).", 4m, "hours",
                    "Khoản 2b Điều 107 Bộ luật Lao động 2019"),
                Cfg("overtime", "ot_cap_monthly_hours", "Trần giờ làm thêm tối đa / tháng",
                    "Tổng số giờ làm thêm không quá 40 giờ trong 01 tháng.", 40m, "hours",
                    "Khoản 2b Điều 107 Bộ luật Lao động 2019"),
                Cfg("overtime", "ot_cap_yearly_hours", "Trần giờ làm thêm chuẩn / năm",
                    "Tổng số giờ làm thêm tiêu chuẩn không quá 200 giờ trong 01 năm.", 200m, "hours",
                    "Khoản 2c Điều 107 Bộ luật Lao động 2019"),
                Cfg("overtime", "ot_cap_yearly_special_hours", "Trần giờ làm thêm đặc thù chuyên môn cao / năm",
                    "Trần tối đa 300 giờ/năm cho công việc chuyên môn kỹ thuật cao y tế / cấp bách.", 300m, "hours",
                    "Khoản 3 Điều 107 Bộ luật Lao động 2019"),
                Cfg("overtime", "ot_rate_weekday_percent", "Hệ số lương làm thêm — Ngày thường",
                    "Tối thiểu bằng 150% đơn giá tiền lương giờ làm việc bình thường.", 150m, "percent",
                    "Khoản 1a Điều 98 Bộ luật Lao động 2019"),
                Cfg("overtime", "ot_rate_weekend_percent", "Hệ số lương làm thêm — Ngày nghỉ hằng tuần",
                    "Tối thiểu bằng 200% đơn giá tiền lương giờ làm việc bình thường.", 200m, "percent",
                    "Khoản 1b Điều 98 Bộ luật Lao động 2019"),
                Cfg("overtime", "ot_rate_holiday_percent", "Hệ số lương làm thêm — Ngày Lễ, Tết",
                    "Tối thiểu bằng 300% đơn giá tiền lương giờ làm việc bình thường.", 300m, "percent",
                    "Khoản 1c Điều 98 Bộ luật Lao động 2019"),
                Cfg("overtime", "ot_strict_monthly_block", "Chế độ kiểm soát vượt trần OT tháng",
                    "1 = Chặn cứng khi vượt trần 40h/tháng (trừ ca cấp cứu Điều 108); 0 = Cho phép lưu kèm lý do giải trình.", 1m, "boolean",
                    "Điều 107 & Điều 108 Bộ luật Lao động 2019"),

                Cfg("social_insurance", "bhxh_unpaid_days_threshold", "Ngưỡng ngày không lương / ốm miễn đóng BHXH tháng",
                    "Từ đủ 14 ngày làm việc không hưởng lương trở lên trong tháng thì không đóng BHXH tháng đó.", 14m, "days",
                    "Luật Bảo hiểm xã hội 2024"),
                Cfg("social_insurance", "pregnancy_no_ot_from_month", "Tháng mang thai bắt đầu miễn làm đêm / làm thêm giờ",
                    "Lao động nữ mang thai từ tháng thứ 7 không được bố trí làm đêm, làm thêm giờ.", 7m, "months",
                    "Khoản 1 Điều 137 Bộ luật Lao động 2019")
            );
        }

        // Bổ sung các tham số cấu hình phạt đi muộn / về sớm nếu chưa có (AT-05)
        var existingPenaltyKeys = (await db.LaborPolicyConfigs.AsNoTracking()
            .Where(c => c.Category == "attendance_penalty" && c.IsActive)
            .Select(c => c.PolicyKey)
            .ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var penaltyDefaults = new[]
        {
            ("penalty_tier1_max_minutes", "Ngưỡng tối đa mức phạt bậc 1 (phút)", "Đi muộn/về sớm từ sau mốc ân hạn đến mốc này áp dụng mức phạt bậc 1.", 10m, "minutes", "Quy chế chấm công phòng khám"),
            ("penalty_tier2_max_minutes", "Ngưỡng tối đa mức phạt bậc 2 (phút)", "Đi muộn/về sớm từ sau bậc 1 đến mốc này áp dụng mức phạt bậc 2; vượt quá áp dụng bậc 3.", 20m, "minutes", "Quy chế chấm công phòng khám"),
            ("penalty_doctor_tier1_vnd", "Mức phạt bậc 1 — Bác sĩ (VNĐ)", "Khấu trừ cố định bậc 1 đối với Bác sĩ / Ban Giám đốc.", 50_000m, "vnd", "Quy chế chấm công phòng khám"),
            ("penalty_staff_tier1_vnd", "Mức phạt bậc 1 — Nhân sự khác (VNĐ)", "Khấu trừ cố định bậc 1 đối với Điều dưỡng / KTV / Hành chính.", 20_000m, "vnd", "Quy chế chấm công phòng khám"),
            ("penalty_doctor_tier2_day_ratio", "Tỷ lệ phạt bậc 2 — Bác sĩ (ngày công)", "Tỷ lệ ngày công khấu trừ bậc 2 đối với Bác sĩ (VD 0.5 = nửa công).", 0.5m, "days", "Quy chế chấm công phòng khám"),
            ("penalty_staff_tier2_vnd", "Mức phạt bậc 2 — Nhân sự khác (VNĐ)", "Khấu trừ cố định bậc 2 đối với Điều dưỡng / KTV / Hành chính.", 50_000m, "vnd", "Quy chế chấm công phòng khám"),
            ("penalty_tier3_day_ratio", "Tỷ lệ phạt bậc 3 — Toàn viện (ngày công)", "Tỷ lệ ngày công khấu trừ khi vượt ngưỡng bậc 2 (mặc định 1.0 ngày công).", 1.0m, "days", "Quy chế chấm công phòng khám"),
            ("penalty_monthly_cap_days", "Trần tổng khấu trừ đi muộn / tháng (ngày công)", "0 = không đặt trần; > 0 giới hạn tổng tiền khấu trừ giờ giấc mỗi tháng không vượt quá số ngày công này.", 0m, "days", "Quy chế chấm công phòng khám")
        };
        foreach (var (pk, pName, pDesc, pVal, pUnit, pRef) in penaltyDefaults)
        {
            if (existingPenaltyKeys.Contains(pk)) continue;
            db.LaborPolicyConfigs.Add(new LaborPolicyConfig
            {
                ConfigId = Guid.NewGuid(),
                Category = "attendance_penalty",
                PolicyKey = pk,
                DisplayName = pName,
                Description = pDesc,
                NumericValue = pVal,
                Unit = pUnit,
                LegalReference = pRef,
                EffectiveFrom = new DateOnly(2025, 1, 1),
                EffectiveTo = null,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        await unitOfWork.SaveChangesAsync(ct);

        var currentYear = TimeHelper.TodayInVietnam().Year;
        if (!await db.PublicHolidays.AsNoTracking().AnyAsync(h => h.Year == currentYear, ct))
        {
            await SeedHolidaysInternalAsync(currentYear, ct);
        }
    }

    private async Task SeedHolidaysInternalAsync(int year, CancellationToken ct)
    {
        var existingDates = (await db.PublicHolidays.AsNoTracking()
            .Where(h => h.Year == year)
            .Select(h => h.HolidayDate)
            .ToListAsync(ct)).ToHashSet();

        var now = DateTime.UtcNow;
        var candidates = BuildDefaultVietnameseHolidays(year);
        foreach (var (date, name, isComp, note) in candidates)
        {
            if (existingDates.Contains(date)) continue;
            db.PublicHolidays.Add(new PublicHoliday
            {
                HolidayId = Guid.NewGuid(),
                HolidayDate = date,
                Year = year,
                Name = name,
                IsCompensatoryDay = isComp,
                Note = note,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        await unitOfWork.SaveChangesAsync(ct);
    }

    private static List<(DateOnly Date, string Name, bool IsComp, string Note)> BuildDefaultVietnameseHolidays(int year)
    {
        var list = new List<(DateOnly, string, bool, string)>
        {
            (new DateOnly(year, 1, 1), "Tết Dương lịch", false, "Điều 112 BLLĐ 2019 (01 ngày)"),
            (new DateOnly(year, 4, 30), "Ngày Chiến thắng 30/4", false, "Điều 112 BLLĐ 2019 (01 ngày)"),
            (new DateOnly(year, 5, 1), "Ngày Quốc tế Lao động 1/5", false, "Điều 112 BLLĐ 2019 (01 ngày)"),
            (new DateOnly(year, 9, 2), "Quốc khánh 2/9 (Ngày chính)", false, "Điều 112 BLLĐ 2019 (02 ngày)"),
            (new DateOnly(year, 9, 3), "Nghỉ Quốc khánh liền kề", false, "Điều 112 BLLĐ 2019 (02 ngày)")
        };

        // Add accurate Lunar New Year & Hung Kings Commemoration dates for 2025-2028 (Admin can adjust anytime)
        if (year == 2026)
        {
            list.AddRange([
                (new DateOnly(2026, 2, 16), "Nghỉ Tết Âm lịch Bính Ngọ (29 Tết)", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2026, 2, 17), "Mùng 1 Tết Âm lịch Bính Ngọ", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2026, 2, 18), "Mùng 2 Tết Âm lịch Bính Ngọ", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2026, 2, 19), "Mùng 3 Tết Âm lịch Bính Ngọ", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2026, 2, 20), "Mùng 4 Tết Âm lịch Bính Ngọ", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2026, 4, 26), "Giỗ Tổ Hùng Vương (10/3 ÂL)", false, "Điều 112 BLLĐ 2019 (01 ngày)"),
                (new DateOnly(2026, 4, 27), "Nghỉ bù Giỗ Tổ Hùng Vương", true, "Nghỉ bù do 10/3 ÂL trùng Chủ nhật (Khoản 3 Điều 111)")
            ]);
        }
        else if (year == 2027)
        {
            list.AddRange([
                (new DateOnly(2027, 2, 5), "Nghỉ Tết Âm lịch Đinh Mùi (29 Tết)", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2027, 2, 6), "Mùng 1 Tết Âm lịch Đinh Mùi", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2027, 2, 7), "Mùng 2 Tết Âm lịch Đinh Mùi", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2027, 2, 8), "Mùng 3 Tết Âm lịch Đinh Mùi", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2027, 2, 9), "Mùng 4 Tết Âm lịch Đinh Mùi", false, "05 ngày Tết Âm lịch"),
                (new DateOnly(2027, 4, 16), "Giỗ Tổ Hùng Vương (10/3 ÂL)", false, "Điều 112 BLLĐ 2019 (01 ngày)")
            ]);
        }

        return list;
    }

    private static LeavePolicyRuleDto MapRuleDto(LeavePolicyRule r, IReadOnlyDictionary<string, string> leaveTypeNames) => new(
        r.RuleId,
        r.LeaveTypeCode,
        leaveTypeNames.TryGetValue(r.LeaveTypeCode.ToLowerInvariant(), out var ltName) ? ltName : GetLeaveTypeName(r.LeaveTypeCode),
        r.SubCode,
        r.Name,
        r.Description,
        r.PayerType,
        r.BenefitRatePercent,
        r.MaxDaysPerRequest,
        r.MaxDaysPerYear,
        r.ApplicableGender,
        string.IsNullOrWhiteSpace(r.ApplicableContractScopes) ? ContractRules.ScopeAll : r.ApplicableContractScopes,
        r.CountingMode,
        r.AllowHalfDay,
        r.RequireAttachment,
        r.ClaimWindowDays,
        r.AllowRetroactiveDays,
        r.EventDateLabel,
        r.EffectiveFrom,
        r.EffectiveTo,
        r.LegalReference,
        r.DisplayOrder,
        r.IsActive);

    private static LaborPolicyConfigDto MapConfigDto(LaborPolicyConfig c) => new(
        c.ConfigId,
        c.Category,
        c.PolicyKey,
        c.DisplayName,
        c.Description,
        c.NumericValue,
        c.Unit,
        c.EffectiveFrom,
        c.EffectiveTo,
        c.LegalReference,
        c.IsActive);

    public async Task<LaborPolicyDashboardDto> GetDashboardAsync(int? year, CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        var today = TimeHelper.TodayInVietnam();
        var targetYear = year ?? today.Year;

        var leaveTypeNames = await db.LeaveTypes.AsNoTracking()
            .ToDictionaryAsync(t => t.Code.ToLowerInvariant(), t => t.Name, ct);

        var allRules = await db.LeavePolicyRules.AsNoTracking()
            .OrderBy(r => r.DisplayOrder)
            .ThenBy(r => r.SubCode)
            .ThenByDescending(r => r.EffectiveFrom)
            .ToListAsync(ct);

        // Phiên bản đang hiệu lực tại hôm nay (EffectiveFrom <= today <= EffectiveTo); không bị bản tương lai che mất (LV-01).
        var activeRuleIds = allRules
            .Where(r => r.EffectiveFrom <= today && (r.EffectiveTo == null || r.EffectiveTo >= today))
            .GroupBy(r => r.SubCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.EffectiveFrom).First().RuleId)
            .ToHashSet();
        // Nếu có sub_code mới chỉ có phiên bản tương lai chưa tới ngày hiệu lực thì vẫn hiển thị ở danh sách hiện hành để Admin quản lý.
        foreach (var g in allRules.GroupBy(r => r.SubCode, StringComparer.OrdinalIgnoreCase))
        {
            if (!g.Any(r => activeRuleIds.Contains(r.RuleId)))
            {
                var fallback = g.OrderByDescending(x => x.EffectiveFrom).First();
                activeRuleIds.Add(fallback.RuleId);
            }
        }

        var activeRules = allRules
            .Where(r => activeRuleIds.Contains(r.RuleId))
            .Select(r => MapRuleDto(r, leaveTypeNames))
            .ToList();

        var historicalRules = allRules
            .Where(r => !activeRuleIds.Contains(r.RuleId))
            .Select(r => MapRuleDto(r, leaveTypeNames))
            .ToList();

        var allConfigs = await db.LaborPolicyConfigs.AsNoTracking()
            .OrderBy(c => c.Category)
            .ThenBy(c => c.PolicyKey)
            .ThenByDescending(c => c.EffectiveFrom)
            .ToListAsync(ct);

        var activeConfigIds = allConfigs
            .Where(c => c.EffectiveFrom <= today && (c.EffectiveTo == null || c.EffectiveTo >= today))
            .GroupBy(c => c.PolicyKey, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.EffectiveFrom).First().ConfigId)
            .ToHashSet();
        foreach (var g in allConfigs.GroupBy(c => c.PolicyKey, StringComparer.OrdinalIgnoreCase))
        {
            if (!g.Any(c => activeConfigIds.Contains(c.ConfigId)))
            {
                activeConfigIds.Add(g.OrderByDescending(x => x.EffectiveFrom).First().ConfigId);
            }
        }

        var activeConfigs = allConfigs
            .Where(c => activeConfigIds.Contains(c.ConfigId))
            .Select(MapConfigDto)
            .ToList();

        var historicalConfigs = allConfigs
            .Where(c => !activeConfigIds.Contains(c.ConfigId))
            .Select(MapConfigDto)
            .ToList();

        var holidays = await db.PublicHolidays.AsNoTracking()
            .Where(h => h.Year == targetYear)
            .OrderBy(h => h.HolidayDate)
            .Select(h => new PublicHolidayDto(h.HolidayId, h.HolidayDate, h.Year, h.Name, h.IsCompensatoryDay, h.Note, h.IsActive))
            .ToListAsync(ct);

        var departments = await db.Departments.AsNoTracking()
            .OrderBy(d => d.Status == "active" ? 0 : 1)
            .ThenBy(d => d.DeptCode)
            .Select(d => new DepartmentHazardDto(d.DepartmentId, d.DeptCode, d.Name, d.HazardLevel, d.Status))
            .ToListAsync(ct);

        return new LaborPolicyDashboardDto(
            activeRules,
            historicalRules,
            activeConfigs,
            historicalConfigs,
            holidays,
            departments);
    }

    public async Task<IReadOnlyList<string>> ResolveStaffContractScopesInRangeAsync(
        Guid staffId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct)
    {
        var (scopes, _) = await ResolveStaffContractEligibilityInRangeAsync(staffId, startDate, endDate, ct);
        return scopes;
    }

    public async Task<(IReadOnlyList<string> Scopes, bool IsInsuranceEligible)> ResolveStaffContractEligibilityInRangeAsync(
        Guid staffId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct)
    {
        var overlapping = await db.Contracts.AsNoTracking()
            .Where(c => c.StaffId == staffId
                        && c.Status == "active"
                        && c.EffectiveFrom <= endDate
                        && (c.EffectiveTo == null || c.EffectiveTo >= startDate))
            .OrderBy(c => c.EffectiveFrom)
            .ToListAsync(ct);

        if (overlapping.Count == 0)
            return ([ContractRules.ScopeNone], false);

        var contractIds = overlapping.Select(c => c.ContractId).ToArray();
        var historiesByContract = (await db.ContractSalaryHistories.AsNoTracking()
            .Where(h => contractIds.Contains(h.ContractId))
            .ToListAsync(ct))
            .GroupBy(h => h.ContractId)
            .ToDictionary(g => g.Key, g => g.ToArray());

        var scopes = overlapping
            .Select(c => ContractRules.ResolveLeaveContractScope(c.EmploymentGroup, c.ContractType))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Detect uncovered gaps within [startDate, endDate] (e.g. contract expires mid-leave)
        var coveredThrough = startDate.AddDays(-1);
        bool allSegmentsInsured = true;
        foreach (var c in overlapping)
        {
            var segFrom = c.EffectiveFrom < startDate ? startDate : c.EffectiveFrom;
            var segTo = c.EffectiveTo.HasValue && c.EffectiveTo.Value < endDate ? c.EffectiveTo.Value : endDate;
            if (segFrom > coveredThrough.AddDays(1))
            {
                scopes.Add(ContractRules.ScopeNone);
                allSegmentsInsured = false;
                break;
            }
            var entryOnSeg = historiesByContract.TryGetValue(c.ContractId, out var hList)
                ? ContractSalaryRules.EntryOn(hList, segFrom)
                : null;
            if (!ContractSalaryRules.InsuranceBasis(c, entryOnSeg).HasValue)
            {
                allSegmentsInsured = false;
            }
            if (segTo > coveredThrough)
                coveredThrough = segTo;
            if (coveredThrough >= endDate)
                break;
        }

        if (coveredThrough < endDate)
        {
            if (!scopes.Contains(ContractRules.ScopeNone, StringComparer.OrdinalIgnoreCase))
            {
                scopes.Add(ContractRules.ScopeNone);
            }
            allSegmentsInsured = false;
        }

        return (scopes, allSegmentsInsured);
    }

    private static bool RuleMatchesGenderStrict(LeavePolicyRule r, string? normGender)
    {
        if (string.Equals(r.ApplicableGender, "all", StringComparison.OrdinalIgnoreCase))
            return true;
        return normGender is not null
            && string.Equals(r.ApplicableGender, normGender, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<LeavePolicyRuleDto>> GetApplicableLeaveRulesAsync(
        DateOnly asOfDate,
        string? staffGender,
        CancellationToken ct,
        Guid? staffId = null)
    {
        await EnsureSeededAsync(ct);

        var normGender = NormalizeStaffGender(staffGender);
        IReadOnlyList<string>? staffScopes = null;
        bool staffInsured = false;
        if (staffId.HasValue)
        {
            (staffScopes, staffInsured) = await ResolveStaffContractEligibilityInRangeAsync(staffId.Value, asOfDate, asOfDate, ct);
        }

        var leaveTypeNames = await db.LeaveTypes.AsNoTracking()
            .ToDictionaryAsync(t => t.Code.ToLowerInvariant(), t => t.Name, ct);

        var rules = await db.LeavePolicyRules.AsNoTracking()
            .Where(r => r.IsActive && r.EffectiveFrom <= asOfDate && (r.EffectiveTo == null || r.EffectiveTo >= asOfDate))
            .OrderBy(r => r.DisplayOrder)
            .ThenBy(r => r.Name)
            .ToListAsync(ct);

        // Deduplicate by SubCode taking the latest EffectiveFrom <= asOfDate, then filter by gender & contract scope
        return rules
            .GroupBy(r => r.SubCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.EffectiveFrom).First())
            .Where(r => RuleMatchesGenderStrict(r, normGender))
            .Where(r => staffScopes is null
                        || staffScopes.All(sc => ContractRules.RuleMatchesStaffContract(r.ApplicableContractScopes, r.PayerType, sc, staffInsured)))
            .OrderBy(r => r.DisplayOrder)
            .Select(r => MapRuleDto(r, leaveTypeNames))
            .ToList();
    }

    private static bool IsHalfStep(decimal value) => (value * 2m) % 1m == 0m;
    private static bool IsWholeNumber(decimal value) => value % 1m == 0m;

    private static void ValidateEffectiveYear(DateOnly date, string fieldLabel)
    {
        if (date.Year is < 2020 or > 2050)
            throw new AppException(400, $"{fieldLabel} phải nằm trong khoảng năm 2020–2050.");
    }

    private static void ValidateMaxLength(string? value, int maxLen, string fieldLabel)
    {
        if (!string.IsNullOrEmpty(value) && value.Length > maxLen)
            throw new AppException(400, $"{fieldLabel} không được vượt quá {maxLen} ký tự.");
    }

    public async Task<LeavePolicyRuleDto> SaveLeaveRuleVersionAsync(Guid actorUserId, SaveLeavePolicyRuleRequest request, CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        var subCode = request.SubCode?.Trim().ToLowerInvariant() ?? "";
        var name = request.Name?.Trim() ?? "";
        var leaveTypeCode = request.LeaveTypeCode?.Trim().ToLowerInvariant() ?? "";
        var description = request.Description?.Trim();
        var eventDateLabel = request.EventDateLabel?.Trim();
        var legalReference = request.LegalReference?.Trim();

        if (string.IsNullOrWhiteSpace(subCode) || string.IsNullOrWhiteSpace(name))
            throw new AppException(400, "Mã quy tắc và Tên chế độ nghỉ không được để trống.");

        ValidateMaxLength(subCode, 80, "Mã định danh quy tắc (SubCode)");
        if (!Regex.IsMatch(subCode, "^[a-z0-9_]+$"))
            throw new AppException(400, "Mã quy tắc (SubCode) chỉ được chứa chữ thường không dấu, chữ số và dấu gạch dưới (_).");

        ValidateMaxLength(name, 180, "Tên chế độ nghỉ");
        ValidateMaxLength(description, 600, "Mô tả hướng dẫn");
        ValidateMaxLength(eventDateLabel, 120, "Nhãn trường Ngày sự kiện");
        ValidateMaxLength(legalReference, 250, "Căn cứ văn bản pháp luật");
        ValidateEffectiveYear(request.EffectiveFrom, "Ngày áp dụng (EffectiveFrom)");

        LeaveRules.ValidateLeaveType(leaveTypeCode);

        var payer = (request.PayerType ?? "employer").Trim().ToLowerInvariant();
        if (payer is not ("employer" or "social_insurance" or "unpaid"))
            throw new AppException(400, "Nguồn chi trả không hợp lệ.");

        var counting = (request.CountingMode ?? "working_days").Trim().ToLowerInvariant();
        if (counting is not ("working_days" or "calendar_days"))
            throw new AppException(400, "Phương thức tính ngày không hợp lệ.");

        var applicableGender = string.IsNullOrWhiteSpace(request.ApplicableGender)
            ? "all"
            : request.ApplicableGender.Trim().ToLowerInvariant();
        if (applicableGender is not ("all" or "male" or "female"))
            throw new AppException(400, "Giới tính áp dụng không hợp lệ (all | male | female).");

        var applicableContractScopes = ContractRules.NormalizeLeaveContractScopes(request.ApplicableContractScopes);

        if (request.BenefitRatePercent is < 0m or > 300m)
            throw new AppException(400, "Tỷ lệ hưởng phải từ 0% đến 300%.");

        if (payer == "unpaid" && request.BenefitRatePercent != 0m)
            throw new AppException(400, "Chế độ không hưởng lương bắt buộc có tỷ lệ hưởng bằng 0%.");

        if (payer is "employer" or "social_insurance" && request.BenefitRatePercent <= 0m)
            throw new AppException(400, "Chế độ có hưởng lương hoặc BHXH chi trả phải có tỷ lệ hưởng lớn hơn 0%.");

        if (request.MaxDaysPerRequest.HasValue)
        {
            if (request.MaxDaysPerRequest.Value is <= 0m or > 366m)
                throw new AppException(400, "Số ngày tối đa mỗi lần phải lớn hơn 0 và không vượt quá 366 ngày.");
            if (!request.AllowHalfDay && !IsWholeNumber(request.MaxDaysPerRequest.Value))
                throw new AppException(400, "Chế độ chỉ cho nghỉ nguyên ngày nên Số ngày tối đa/lần phải là số nguyên.");
            if (request.AllowHalfDay && !IsHalfStep(request.MaxDaysPerRequest.Value))
                throw new AppException(400, "Số ngày tối đa/lần phải là bội số của 0.5 ngày.");
        }

        if (request.MaxDaysPerYear.HasValue)
        {
            if (request.MaxDaysPerYear.Value is <= 0m or > 366m)
                throw new AppException(400, "Trần tối đa mỗi năm phải lớn hơn 0 và không vượt quá 366 ngày.");
            if (!request.AllowHalfDay && !IsWholeNumber(request.MaxDaysPerYear.Value))
                throw new AppException(400, "Chế độ chỉ cho nghỉ nguyên ngày nên Trần tối đa/năm phải là số nguyên.");
            if (request.AllowHalfDay && !IsHalfStep(request.MaxDaysPerYear.Value))
                throw new AppException(400, "Trần tối đa/năm phải là bội số của 0.5 ngày.");
        }

        if (request.MaxDaysPerRequest.HasValue && request.MaxDaysPerYear.HasValue
            && request.MaxDaysPerRequest.Value > request.MaxDaysPerYear.Value)
        {
            throw new AppException(400, "Số ngày tối đa mỗi lần không được lớn hơn trần tối đa mỗi năm.");
        }

        if (request.ClaimWindowDays.HasValue)
        {
            if (request.ClaimWindowDays.Value is < 1 or > 730)
                throw new AppException(400, "Thời hạn hưởng từ ngày sự kiện phải từ 1 đến 730 ngày.");
            if (string.IsNullOrWhiteSpace(eventDateLabel))
                throw new AppException(400, "Khi thiết lập thời hạn hưởng từ ngày sự kiện, vui lòng nhập Nhãn trường Ngày sự kiện.");
        }

        if (request.AllowRetroactiveDays is < 0 or > 90)
            throw new AppException(400, "Số ngày cho phép nộp bổ sung lùi phải từ 0 đến 90 ngày.");

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var now = DateTime.UtcNow;

        var existingVersions = await db.LeavePolicyRules
            .Where(r => r.SubCode == subCode)
            .OrderByDescending(r => r.EffectiveFrom)
            .ToListAsync(ct);

        if (request.IsCreate && existingVersions.Count > 0)
            throw new AppException(400, $"Mã quy tắc '{subCode}' đã tồn tại. Vui lòng chọn mã khác hoặc cập nhật trực tiếp từ danh sách.");

        // If same EffectiveFrom already exists, update in-place; otherwise close open version before request.EffectiveFrom and create new version!
        var exactMatch = existingVersions.FirstOrDefault(r => r.EffectiveFrom == request.EffectiveFrom);
        LeavePolicyRule? inPlaceOldSnapshot = exactMatch is null
            ? null
            : new LeavePolicyRule
            {
                MaxDaysPerRequest = exactMatch.MaxDaysPerRequest,
                MaxDaysPerYear = exactMatch.MaxDaysPerYear,
                BenefitRatePercent = exactMatch.BenefitRatePercent,
                AllowRetroactiveDays = exactMatch.AllowRetroactiveDays,
                RequireAttachment = exactMatch.RequireAttachment,
                ApplicableContractScopes = exactMatch.ApplicableContractScopes
            };
        LeavePolicyRule saved;

        if (exactMatch is not null)
        {
            exactMatch.LeaveTypeCode = leaveTypeCode;
            exactMatch.Name = name;
            exactMatch.Description = request.Description?.Trim();
            exactMatch.PayerType = payer;
            exactMatch.BenefitRatePercent = request.BenefitRatePercent;
            exactMatch.MaxDaysPerRequest = request.MaxDaysPerRequest;
            exactMatch.MaxDaysPerYear = request.MaxDaysPerYear;
            exactMatch.ApplicableGender = applicableGender;
            exactMatch.ApplicableContractScopes = applicableContractScopes;
            exactMatch.CountingMode = counting;
            exactMatch.AllowHalfDay = request.AllowHalfDay;
            exactMatch.RequireAttachment = request.RequireAttachment;
            exactMatch.ClaimWindowDays = request.ClaimWindowDays;
            exactMatch.AllowRetroactiveDays = request.AllowRetroactiveDays;
            exactMatch.EventDateLabel = request.EventDateLabel?.Trim();
            exactMatch.LegalReference = request.LegalReference?.Trim();
            if (request.DisplayOrder > 0) exactMatch.DisplayOrder = request.DisplayOrder;
            exactMatch.IsActive = request.IsActive;
            exactMatch.UpdatedBy = actorUserId;
            exactMatch.UpdatedAt = now;
            saved = exactMatch;
        }
        else
        {
            foreach (var prev in existingVersions.Where(r => r.EffectiveFrom < request.EffectiveFrom && (r.EffectiveTo == null || r.EffectiveTo >= request.EffectiveFrom)))
            {
                prev.EffectiveTo = request.EffectiveFrom.AddDays(-1);
                prev.UpdatedBy = actorUserId;
                prev.UpdatedAt = now;
            }

            var nextFuture = existingVersions
                .Where(r => r.EffectiveFrom > request.EffectiveFrom)
                .OrderBy(r => r.EffectiveFrom)
                .FirstOrDefault();

            saved = new LeavePolicyRule
            {
                RuleId = Guid.NewGuid(),
                LeaveTypeCode = leaveTypeCode,
                SubCode = subCode,
                Name = name,
                Description = request.Description?.Trim(),
                PayerType = payer,
                BenefitRatePercent = request.BenefitRatePercent,
                MaxDaysPerRequest = request.MaxDaysPerRequest,
                MaxDaysPerYear = request.MaxDaysPerYear,
                ApplicableGender = applicableGender,
                ApplicableContractScopes = applicableContractScopes,
                CountingMode = counting,
                AllowHalfDay = request.AllowHalfDay,
                RequireAttachment = request.RequireAttachment,
                ClaimWindowDays = request.ClaimWindowDays,
                AllowRetroactiveDays = request.AllowRetroactiveDays,
                EventDateLabel = request.EventDateLabel?.Trim(),
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = nextFuture?.EffectiveFrom.AddDays(-1),
                LegalReference = request.LegalReference?.Trim(),
                DisplayOrder = request.DisplayOrder > 0 ? request.DisplayOrder : (existingVersions.FirstOrDefault()?.DisplayOrder ?? 99),
                IsActive = request.IsActive,
                UpdatedBy = actorUserId,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.LeavePolicyRules.Add(saved);
        }

        auditHelper.Log("save_leave_policy_rule", "LeavePolicyRule", saved.RuleId, null, new
        {
            saved.SubCode,
            saved.Name,
            saved.MaxDaysPerRequest,
            saved.EffectiveFrom,
            saved.LegalReference
        });

        if (request.NotifyEmployees)
        {
            var prevVer = inPlaceOldSnapshot ?? existingVersions.FirstOrDefault(r => r.RuleId != saved.RuleId);
            var diffText = prevVer is not null
                ? BuildLeaveRuleDiffSummary(prevVer, saved)
                : $"Chế độ mới: {(saved.MaxDaysPerRequest.HasValue ? $"tối đa {saved.MaxDaysPerRequest.Value:0.#} ngày/lần" : "theo quỹ phép/chứng từ")}, hưởng {saved.BenefitRatePercent:0.#}%";
            var refNote = string.IsNullOrWhiteSpace(saved.LegalReference) ? "" : $" ({saved.LegalReference})";
            await NotifyAffectedStaffAsync(
                title: $"Cập nhật chính sách nghỉ: {saved.Name}",
                body: $"{diffText}. Áp dụng từ {saved.EffectiveFrom:dd/MM/yyyy}{refNote}.",
                actionUrl: $"/me/policies?tab=leave_rules&highlight={Uri.EscapeDataString(saved.SubCode)}",
                entityType: "LeavePolicyRule",
                entityId: saved.RuleId,
                applicableGender: saved.ApplicableGender,
                departmentId: null,
                ct: ct,
                applicableContractScopes: saved.ApplicableContractScopes);
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var leaveTypeNames = await db.LeaveTypes.AsNoTracking()
            .ToDictionaryAsync(t => t.Code.ToLowerInvariant(), t => t.Name, ct);
        return MapRuleDto(saved, leaveTypeNames);
    }

    public async Task ToggleLeaveRuleActiveAsync(Guid actorUserId, Guid ruleId, bool isActive, CancellationToken ct)
    {
        var rule = await db.LeavePolicyRules.FirstOrDefaultAsync(r => r.RuleId == ruleId, ct)
            ?? throw new AppException(404, "Không tìm thấy quy tắc nghỉ phép.");
        rule.IsActive = isActive;
        rule.UpdatedBy = actorUserId;
        rule.UpdatedAt = DateTime.UtcNow;
        auditHelper.Log("toggle_leave_policy_rule", "LeavePolicyRule", rule.RuleId, null, new { rule.SubCode, isActive });
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task ValidateLaborConfigValueAsync(string key, decimal val, DateOnly effectiveFrom, CancellationToken ct)
    {
        if (val is < 0m or > 99999999.99m)
            throw new AppException(400, "Giá trị cấu hình phải nằm trong khoảng từ 0 đến 99,999,999.99.");

        switch (key)
        {
            case "annual_base_normal":
                if (val is < 12m or > 60m || !IsHalfStep(val))
                    throw new AppException(400, "Số ngày phép năm chuẩn (bình thường) theo Điều 113 BLLĐ 2019 phải từ 12 đến 60 ngày (bội số 0.5).");
                break;

            case "annual_base_hazardous":
                if (val is < 14m or > 60m || !IsHalfStep(val))
                    throw new AppException(400, "Số ngày phép năm công việc nặng nhọc/độc hại theo Điều 113 BLLĐ 2019 phải từ 14 đến 60 ngày (bội số 0.5).");
                break;

            case "annual_base_special":
                if (val is < 16m or > 60m || !IsHalfStep(val))
                    throw new AppException(400, "Số ngày phép năm đặc biệt nặng nhọc/độc hại theo Điều 113 BLLĐ 2019 phải từ 16 đến 60 ngày (bội số 0.5).");
                break;

            case "seniority_years_step":
                if (!IsWholeNumber(val) || val is < 1m or > 50m)
                    throw new AppException(400, "Chu kỳ năm thâm niên phải là số nguyên từ 1 đến 50 năm.");
                break;

            case "seniority_bonus_days_per_step":
                if (val is < 0m or > 30m || !IsHalfStep(val))
                    throw new AppException(400, "Số ngày phép cộng thêm mỗi chu kỳ thâm niên phải từ 0 đến 30 ngày (bội số 0.5).");
                break;

            case "standard_hours_per_day":
                if (val is <= 0m or > 12m || !IsHalfStep(val))
                    throw new AppException(400, "Giờ làm việc bình thường/ngày phải lớn hơn 0 và không vượt quá 12 giờ (bội số 0.5).");
                break;

            case "max_hours_per_week":
                if (val is <= 0m or > 72m || !IsHalfStep(val))
                    throw new AppException(400, "Giờ làm việc bình thường tối đa/tuần phải lớn hơn 0 và không vượt quá 72 giờ (bội số 0.5).");
                break;

            case "min_rest_hours_between_shifts":
                if (val is < 0m or > 48m || !IsHalfStep(val))
                    throw new AppException(400, "Thời gian nghỉ chuyển ca tối thiểu phải từ 0 đến 48 giờ (bội số 0.5).");
                break;

            case "min_weekly_off_days_per_month":
                if (!IsWholeNumber(val) || val is < 0m or > 15m)
                    throw new AppException(400, "Số ngày nghỉ hằng tuần tối thiểu/tháng phải là số nguyên từ 0 đến 15 ngày.");
                break;

            case "ot_cap_daily_hours":
                if (val is < 0m or > 12m || !IsHalfStep(val))
                    throw new AppException(400, "Trần giờ làm thêm/ngày phải từ 0 đến 12 giờ (bội số 0.5).");
                break;

            case "ot_cap_monthly_hours":
                if (val is < 0m or > 120m || !IsHalfStep(val))
                    throw new AppException(400, "Trần giờ làm thêm/tháng phải từ 0 đến 120 giờ (bội số 0.5).");
                break;

            case "ot_cap_yearly_hours":
            case "ot_cap_yearly_special_hours":
                if (val is < 0m or > 1000m || !IsHalfStep(val))
                    throw new AppException(400, "Trần giờ làm thêm/năm phải từ 0 đến 1000 giờ (bội số 0.5).");
                break;

            case "penalty_tier1_max_minutes":
            case "penalty_tier2_max_minutes":
                if (!IsWholeNumber(val) || val is < 1m or > 180m)
                    throw new AppException(400, "Ngưỡng phút phạt đi muộn/về sớm phải là số nguyên từ 1 đến 180 phút.");
                break;

            case "penalty_doctor_tier1_vnd":
            case "penalty_staff_tier1_vnd":
            case "penalty_staff_tier2_vnd":
                if (val is < 0m or > 5_000_000m)
                    throw new AppException(400, "Mức khấu trừ cố định phải từ 0 đến 5.000.000 VNĐ.");
                break;

            case "penalty_doctor_tier2_day_ratio":
            case "penalty_tier3_day_ratio":
                if (val is < 0m or > 1.0m)
                    throw new AppException(400, "Tỷ lệ ngày công khấu trừ mỗi ngày phải nằm trong khoảng 0 đến 1.0 ngày công.");
                break;

            case "penalty_monthly_cap_days":
                if (val is < 0m or > 10m || !IsHalfStep(val))
                    throw new AppException(400, "Trần tổng khấu trừ theo tháng phải từ 0 đến 10 ngày công (bội số 0.5).");
                break;

            case "ot_rate_weekday_percent":
            case "ot_rate_weekend_percent":
            case "ot_rate_holiday_percent":
                if (val is < 100m or > 500m)
                    throw new AppException(400, "Hệ số lương làm thêm giờ phải nằm trong khoảng 100% đến 500%.");
                break;

            case "ot_strict_monthly_block":
                if (val != 0m && val != 1m)
                    throw new AppException(400, "Chế độ kiểm soát vượt trần OT tháng chỉ chấp nhận 1 (Chặn cứng) hoặc 0 (Giải trình).");
                break;

            case "bhxh_unpaid_days_threshold":
                if (val is < 1m or > 31m || !IsHalfStep(val))
                    throw new AppException(400, "Ngưỡng ngày không lương miễn đóng BHXH phải từ 1 đến 31 ngày (bội số 0.5).");
                break;

            case "pregnancy_no_ot_from_month":
                if (!IsWholeNumber(val) || val is < 1m or > 9m)
                    throw new AppException(400, "Tháng mang thai bắt đầu miễn làm đêm/OT phải là số nguyên từ 1 đến 9.");
                break;
        }

        // Cross-field consistency checks against sibling parameters effective on the same date
        if (key is "standard_hours_per_day" or "ot_cap_daily_hours" or "max_hours_per_week")
        {
            var stdDay = key == "standard_hours_per_day" ? val : await GetConfigValueAsync("standard_hours_per_day", effectiveFrom, 8m, ct);
            var otDaily = key == "ot_cap_daily_hours" ? val : await GetConfigValueAsync("ot_cap_daily_hours", effectiveFrom, 4m, ct);
            var maxWeek = key == "max_hours_per_week" ? val : await GetConfigValueAsync("max_hours_per_week", effectiveFrom, 48m, ct);

            if (stdDay + otDaily > 24m)
                throw new AppException(400, $"Tổng giờ làm bình thường/ngày ({stdDay:0.#}h) và trần OT/ngày ({otDaily:0.#}h) không được vượt quá 24 giờ.");
            if (maxWeek < stdDay)
                throw new AppException(400, $"Giờ làm tối đa/tuần ({maxWeek:0.#}h) không được nhỏ hơn giờ làm bình thường/ngày ({stdDay:0.#}h).");
        }

        if (key is "ot_cap_daily_hours" or "ot_cap_monthly_hours" or "ot_cap_yearly_hours" or "ot_cap_yearly_special_hours")
        {
            var otDaily = key == "ot_cap_daily_hours" ? val : await GetConfigValueAsync("ot_cap_daily_hours", effectiveFrom, 4m, ct);
            var otMonthly = key == "ot_cap_monthly_hours" ? val : await GetConfigValueAsync("ot_cap_monthly_hours", effectiveFrom, 40m, ct);
            var otYearly = key == "ot_cap_yearly_hours" ? val : await GetConfigValueAsync("ot_cap_yearly_hours", effectiveFrom, 200m, ct);
            var otYearlySpecial = key == "ot_cap_yearly_special_hours" ? val : await GetConfigValueAsync("ot_cap_yearly_special_hours", effectiveFrom, 300m, ct);

            if (otDaily > otMonthly)
                throw new AppException(400, $"Trần OT/ngày ({otDaily:0.#}h) không được lớn hơn trần OT/tháng ({otMonthly:0.#}h).");
            if (otMonthly > otYearly)
                throw new AppException(400, $"Trần OT/tháng ({otMonthly:0.#}h) không được lớn hơn trần OT chuẩn/năm ({otYearly:0.#}h).");
            if (otYearly > otYearlySpecial)
                throw new AppException(400, $"Trần OT chuẩn/năm ({otYearly:0.#}h) không được lớn hơn trần OT đặc thù/năm ({otYearlySpecial:0.#}h).");
        }

        if (key is "ot_rate_weekday_percent" or "ot_rate_weekend_percent" or "ot_rate_holiday_percent")
        {
            var wd = key == "ot_rate_weekday_percent" ? val : await GetConfigValueAsync("ot_rate_weekday_percent", effectiveFrom, 150m, ct);
            var we = key == "ot_rate_weekend_percent" ? val : await GetConfigValueAsync("ot_rate_weekend_percent", effectiveFrom, 200m, ct);
            var hol = key == "ot_rate_holiday_percent" ? val : await GetConfigValueAsync("ot_rate_holiday_percent", effectiveFrom, 300m, ct);

            if (wd > we)
                throw new AppException(400, $"Hệ số OT ngày thường ({wd:0.#}%) không được lớn hơn hệ số OT ngày nghỉ hằng tuần ({we:0.#}%).");
            if (we > hol)
                throw new AppException(400, $"Hệ số OT ngày nghỉ hằng tuần ({we:0.#}%) không được lớn hơn hệ số OT ngày Lễ/Tết ({hol:0.#}%).");
        }

        if (key is "annual_base_normal" or "annual_base_hazardous" or "annual_base_special")
        {
            var normal = key == "annual_base_normal" ? val : await GetConfigValueAsync("annual_base_normal", effectiveFrom, 12m, ct);
            var hazardous = key == "annual_base_hazardous" ? val : await GetConfigValueAsync("annual_base_hazardous", effectiveFrom, 14m, ct);
            var special = key == "annual_base_special" ? val : await GetConfigValueAsync("annual_base_special", effectiveFrom, 16m, ct);

            if (normal > hazardous)
                throw new AppException(400, $"Phép năm điều kiện bình thường ({normal:0.#} ngày) không được lớn hơn mức nặng nhọc/độc hại ({hazardous:0.#} ngày).");
            if (hazardous > special)
                throw new AppException(400, $"Phép năm mức nặng nhọc/độc hại ({hazardous:0.#} ngày) không được lớn hơn mức đặc biệt độc hại ({special:0.#} ngày).");
        }
    }

    public async Task<LaborPolicyConfigDto> SaveConfigVersionAsync(Guid actorUserId, SaveLaborPolicyConfigRequest request, CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        var key = request.PolicyKey?.Trim().ToLowerInvariant() ?? "";
        var name = request.DisplayName?.Trim() ?? "";
        var description = request.Description?.Trim();
        var unit = request.Unit?.Trim();
        var legalReference = request.LegalReference?.Trim();

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(name))
            throw new AppException(400, "Mã cấu hình và Tên hiển thị không được để trống.");

        ValidateMaxLength(key, 80, "Mã cấu hình");
        ValidateMaxLength(name, 180, "Tên hiển thị");
        ValidateMaxLength(description, 600, "Mô tả");
        ValidateMaxLength(unit, 25, "Đơn vị tính");
        ValidateMaxLength(legalReference, 250, "Căn cứ pháp lý");
        ValidateEffectiveYear(request.EffectiveFrom, "Ngày áp dụng (EffectiveFrom)");

        await ValidateLaborConfigValueAsync(key, request.NumericValue, request.EffectiveFrom, ct);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var now = DateTime.UtcNow;

        var existingVersions = await db.LaborPolicyConfigs
            .Where(c => c.PolicyKey == key)
            .OrderByDescending(c => c.EffectiveFrom)
            .ToListAsync(ct);

        var exactMatch = existingVersions.FirstOrDefault(c => c.EffectiveFrom == request.EffectiveFrom);
        decimal? inPlaceOldValue = exactMatch?.NumericValue;
        LaborPolicyConfig saved;

        if (exactMatch is not null)
        {
            exactMatch.DisplayName = name;
            exactMatch.Description = request.Description?.Trim() ?? exactMatch.Description;
            exactMatch.NumericValue = request.NumericValue;
            exactMatch.Unit = string.IsNullOrWhiteSpace(request.Unit) ? exactMatch.Unit : request.Unit.Trim();
            exactMatch.LegalReference = request.LegalReference?.Trim();
            exactMatch.UpdatedBy = actorUserId;
            exactMatch.UpdatedAt = now;
            saved = exactMatch;
        }
        else
        {
            foreach (var prev in existingVersions.Where(c => c.EffectiveFrom < request.EffectiveFrom && (c.EffectiveTo == null || c.EffectiveTo >= request.EffectiveFrom)))
            {
                prev.EffectiveTo = request.EffectiveFrom.AddDays(-1);
                prev.UpdatedBy = actorUserId;
                prev.UpdatedAt = now;
            }

            var nextFuture = existingVersions
                .Where(c => c.EffectiveFrom > request.EffectiveFrom)
                .OrderBy(c => c.EffectiveFrom)
                .FirstOrDefault();

            saved = new LaborPolicyConfig
            {
                ConfigId = Guid.NewGuid(),
                Category = string.IsNullOrWhiteSpace(request.Category)
                    ? (existingVersions.FirstOrDefault()?.Category ?? "overtime")
                    : request.Category.Trim(),
                PolicyKey = key,
                DisplayName = name,
                Description = request.Description?.Trim() ?? existingVersions.FirstOrDefault()?.Description,
                NumericValue = request.NumericValue,
                Unit = string.IsNullOrWhiteSpace(request.Unit)
                    ? (existingVersions.FirstOrDefault()?.Unit ?? "days")
                    : request.Unit.Trim(),
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = nextFuture?.EffectiveFrom.AddDays(-1),
                LegalReference = request.LegalReference?.Trim(),
                IsActive = true,
                UpdatedBy = actorUserId,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.LaborPolicyConfigs.Add(saved);
        }

        auditHelper.Log("save_labor_policy_config", "LaborPolicyConfig", saved.ConfigId, null, new
        {
            saved.PolicyKey,
            saved.NumericValue,
            saved.EffectiveFrom,
            saved.LegalReference
        });

        if (request.NotifyEmployees)
        {
            var prevVer = existingVersions.FirstOrDefault(c => c.ConfigId != saved.ConfigId);
            var oldVal = inPlaceOldValue ?? prevVer?.NumericValue;
            var unitVi = GetUnitLabelVi(saved.Unit);
            var targetTab = saved.Category == "annual_quota" ? "annual_quota" : "overtime_bhxh";
            var changeSummary = oldVal.HasValue && oldVal.Value != saved.NumericValue
                ? $"Điều chỉnh từ {oldVal.Value:0.##} → {saved.NumericValue:0.##} {unitVi}"
                : $"Thiết lập mới: {saved.NumericValue:0.##} {unitVi}";
            var refNote = string.IsNullOrWhiteSpace(saved.LegalReference) ? "" : $" ({saved.LegalReference})";
            await NotifyAffectedStaffAsync(
                title: $"Cập nhật quy định: {saved.DisplayName}",
                body: $"{changeSummary}. Có hiệu lực từ {saved.EffectiveFrom:dd/MM/yyyy}{refNote}.",
                actionUrl: $"/me/policies?tab={targetTab}&highlight={Uri.EscapeDataString(saved.PolicyKey)}",
                entityType: "LaborPolicyConfig",
                entityId: saved.ConfigId,
                applicableGender: "all",
                departmentId: null,
                ct: ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return MapConfigDto(saved);
    }

    public async Task UpdateDepartmentHazardLevelAsync(Guid actorUserId, Guid departmentId, string hazardLevel, bool notifyEmployees, CancellationToken ct)
    {
        var norm = (hazardLevel ?? "").Trim().ToLowerInvariant();
        if (norm is not ("normal_12" or "hazardous_14" or "special_16"))
            throw new AppException(400, "Mức điều kiện lao động không hợp lệ (normal_12 | hazardous_14 | special_16).");

        var dept = await db.Departments.FirstOrDefaultAsync(d => d.DepartmentId == departmentId, ct)
            ?? throw new AppException(404, "Không tìm thấy Khoa / Phòng.");

        var old = dept.HazardLevel;
        dept.HazardLevel = norm;
        dept.UpdatedAt = DateTime.UtcNow;

        auditHelper.Log("update_department_hazard_level", "Department", dept.DepartmentId, new { hazardLevel = old }, new
        {
            hazardLevel = norm,
            updatedBy = actorUserId
        });

        if (notifyEmployees && !string.Equals(old, norm, StringComparison.OrdinalIgnoreCase))
        {
            await NotifyAffectedStaffAsync(
                title: $"Cập nhật mức phép năm Khoa/Phòng {dept.Name}",
                body: $"Điều kiện lao động tính phép năm của {dept.Name} đã được cập nhật từ {GetHazardLabelVi(old)} sang {GetHazardLabelVi(norm)}.",
                actionUrl: "/me/policies?tab=annual_quota",
                entityType: "Department",
                entityId: dept.DepartmentId,
                applicableGender: "all",
                departmentId: dept.DepartmentId,
                ct: ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<PublicHolidayDto> AddHolidayAsync(Guid actorUserId, SavePublicHolidayRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        var note = request.Note?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new AppException(400, "Tên ngày nghỉ Lễ, Tết không được để trống.");
        ValidateMaxLength(name, 180, "Tên ngày nghỉ Lễ, Tết");
        ValidateMaxLength(note, 300, "Ghi chú ngày nghỉ lễ");
        ValidateEffectiveYear(request.HolidayDate, "Ngày nghỉ Lễ, Tết");

        var existing = await db.PublicHolidays.FirstOrDefaultAsync(h => h.HolidayDate == request.HolidayDate, ct);
        var now = DateTime.UtcNow;

        if (existing is not null)
        {
            existing.Name = name;
            existing.IsCompensatoryDay = request.IsCompensatoryDay;
            existing.Note = note;
            existing.IsActive = true;
            existing.UpdatedAt = now;
            if (request.NotifyEmployees)
            {
                await NotifyAffectedStaffAsync(
                    title: $"Cập nhật lịch nghỉ Lễ, Tết: {name}",
                    body: $"Ngày {existing.HolidayDate:dd/MM/yyyy} ({name}) đã được cập nhật trong lịch nghỉ Lễ, Tết năm {existing.Year}.",
                    actionUrl: $"/me/policies?tab=holidays&year={existing.Year}&highlight={existing.HolidayDate:yyyy-MM-dd}",
                    entityType: "PublicHoliday",
                    entityId: existing.HolidayId,
                    applicableGender: "all",
                    departmentId: null,
                    ct: ct);
            }
            await unitOfWork.SaveChangesAsync(ct);
            return new PublicHolidayDto(existing.HolidayId, existing.HolidayDate, existing.Year, existing.Name, existing.IsCompensatoryDay, existing.Note, existing.IsActive);
        }

        var created = new PublicHoliday
        {
            HolidayId = Guid.NewGuid(),
            HolidayDate = request.HolidayDate,
            Year = request.HolidayDate.Year,
            Name = name,
            IsCompensatoryDay = request.IsCompensatoryDay,
            Note = note,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.PublicHolidays.Add(created);
        auditHelper.Log("add_public_holiday", "PublicHoliday", created.HolidayId, null, new { created.HolidayDate, created.Name });
        if (request.NotifyEmployees)
        {
            await NotifyAffectedStaffAsync(
                title: $"Bổ sung ngày nghỉ Lễ, Tết: {name}",
                body: $"Ngày {created.HolidayDate:dd/MM/yyyy} ({name}) đã được thêm vào lịch nghỉ Lễ, Tết năm {created.Year}.",
                actionUrl: $"/me/policies?tab=holidays&year={created.Year}&highlight={created.HolidayDate:yyyy-MM-dd}",
                entityType: "PublicHoliday",
                entityId: created.HolidayId,
                applicableGender: "all",
                departmentId: null,
                ct: ct);
        }
        await unitOfWork.SaveChangesAsync(ct);

        return new PublicHolidayDto(created.HolidayId, created.HolidayDate, created.Year, created.Name, created.IsCompensatoryDay, created.Note, created.IsActive);
    }

    public async Task DeleteHolidayAsync(Guid actorUserId, Guid holidayId, CancellationToken ct)
    {
        var holiday = await db.PublicHolidays.FirstOrDefaultAsync(h => h.HolidayId == holidayId, ct)
            ?? throw new AppException(404, "Không tìm thấy ngày nghỉ Lễ, Tết.");
        db.PublicHolidays.Remove(holiday);
        auditHelper.Log("delete_public_holiday", "PublicHoliday", holidayId, new { holiday.HolidayDate, holiday.Name }, null);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PublicHolidayDto>> SeedStandardHolidaysAsync(Guid actorUserId, int year, CancellationToken ct)
    {
        if (year is < 2020 or > 2050)
            throw new AppException(400, "Năm khởi tạo phải nằm trong khoảng 2020–2050.");

        await SeedHolidaysInternalAsync(year, ct);
        auditHelper.Log("seed_standard_holidays", "PublicHoliday", null, null, new { year, actorUserId });

        return await db.PublicHolidays.AsNoTracking()
            .Where(h => h.Year == year)
            .OrderBy(h => h.HolidayDate)
            .Select(h => new PublicHolidayDto(h.HolidayId, h.HolidayDate, h.Year, h.Name, h.IsCompensatoryDay, h.Note, h.IsActive))
            .ToListAsync(ct);
    }

    public async Task<decimal> GetConfigValueAsync(string policyKey, DateOnly asOfDate, decimal defaultValue, CancellationToken ct)
    {
        var row = await db.LaborPolicyConfigs.AsNoTracking()
            .Where(c => c.IsActive
                        && c.PolicyKey == policyKey
                        && c.EffectiveFrom <= asOfDate
                        && (c.EffectiveTo == null || c.EffectiveTo >= asOfDate))
            .OrderByDescending(c => c.EffectiveFrom)
            .FirstOrDefaultAsync(ct);

        return row?.NumericValue ?? defaultValue;
    }

    public async Task<IReadOnlySet<DateOnly>> GetHolidayDatesInRangeAsync(DateOnly startDate, DateOnly endDate, CancellationToken ct)
    {
        var dates = await db.PublicHolidays.AsNoTracking()
            .Where(h => h.IsActive && h.HolidayDate >= startDate && h.HolidayDate <= endDate)
            .Select(h => h.HolidayDate)
            .ToListAsync(ct);
        return dates.ToHashSet();
    }

    public async Task<StaffLeaveQuotaSummaryDto> GetStaffQuotaSummaryAsync(Guid staffId, int year, CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == staffId, ct)
            ?? throw new AppException(404, "Không tìm thấy hồ sơ nhân sự.");

        var dept = staff.DepartmentId.HasValue
            ? await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == staff.DepartmentId.Value, ct)
            : null;

        var ledger = await db.StaffAnnualLeaveLedgers.AsNoTracking()
            .FirstOrDefaultAsync(l => l.StaffId == staffId && l.Year == year, ct);

        var hazardLevel = !string.IsNullOrWhiteSpace(ledger?.HazardLevelOverride)
            ? ledger.HazardLevelOverride!
            : (dept?.HazardLevel ?? "normal_12");

        var refDate = new DateOnly(year, 12, 31);
        var today = TimeHelper.TodayInVietnam();
        var calcRefDate = year == today.Year ? today : refDate;

        var baseKey = hazardLevel switch
        {
            "hazardous_14" => "annual_base_hazardous",
            "special_16" => "annual_base_special",
            _ => "annual_base_normal"
        };
        var defaultBase = hazardLevel switch
        {
            "hazardous_14" => 14m,
            "special_16" => 16m,
            _ => 12m
        };

        var baseAnnualDays = await GetConfigValueAsync(baseKey, calcRefDate, defaultBase, ct);
        var seniorityStep = Math.Max(1, (int)await GetConfigValueAsync("seniority_years_step", calcRefDate, 5m, ct));
        var seniorityBonusPerStep = await GetConfigValueAsync("seniority_bonus_days_per_step", calcRefDate, 1m, ct);

        // Seniority years completed as of calculation reference date (Article 114 Labor Code 2019)
        int seniorityYears = 0;
        if (staff.DateJoined <= calcRefDate)
        {
            seniorityYears = calcRefDate.Year - staff.DateJoined.Year;
            if (staff.DateJoined > calcRefDate.AddYears(-seniorityYears))
            {
                seniorityYears = Math.Max(0, seniorityYears - 1);
            }
        }
        decimal seniorityBonusDays = (seniorityYears / seniorityStep) * seniorityBonusPerStep;

        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = new DateOnly(year, 12, 31);
        var scopesAtRef = await ResolveStaffContractScopesInRangeAsync(staffId, calcRefDate, calcRefDate, ct);
        var primaryScope = scopesAtRef.FirstOrDefault() ?? ContractRules.ScopeNone;
        if (primaryScope == ContractRules.ScopeNone)
        {
            var yearScopes = await ResolveStaffContractScopesInRangeAsync(staffId, yearStart, yearEnd, ct);
            primaryScope = yearScopes.FirstOrDefault() ?? ContractRules.ScopeNone;
        }

        bool isAnnualLeaveEligible = string.Equals(primaryScope, ContractRules.ScopeOfficialLongTerm, StringComparison.OrdinalIgnoreCase);
        string? ineligibleReason = primaryScope switch
        {
            ContractRules.ScopeProbation => "Hợp đồng thử việc chưa áp dụng sử dụng quỹ phép năm (chỉ mở khi chuyển sang hợp đồng chính thức dài hạn).",
            ContractRules.ScopePartTime => "Nhóm Bán thời gian / Chuyên gia / Hợp tác chuyên môn không áp dụng quỹ phép năm.",
            ContractRules.ScopeIntern => "Thực tập sinh không hưởng lương không áp dụng quỹ phép năm.",
            ContractRules.ScopeNone => "Chưa có hợp đồng chính thức dài hạn đang hiệu lực để áp dụng quỹ phép năm.",
            _ => null
        };

        // Pro-rate if joined during the target year or left during the target year (Article 66 Decree 145/2020)
        var effectiveStart = staff.DateJoined > yearStart ? staff.DateJoined : yearStart;
        var effectiveEnd = staff.DateLeft.HasValue && staff.DateLeft.Value < yearEnd ? staff.DateLeft.Value : yearEnd;

        decimal proratedBaseDays;
        if (!isAnnualLeaveEligible || effectiveEnd < effectiveStart)
        {
            proratedBaseDays = 0m;
            if (!isAnnualLeaveEligible)
            {
                seniorityBonusDays = 0m;
            }
        }
        else if (effectiveStart == yearStart && effectiveEnd == yearEnd)
        {
            proratedBaseDays = baseAnnualDays;
        }
        else
        {
            int activeMonths = 0;
            for (int m = 1; m <= 12; m++)
            {
                var mStart = new DateOnly(year, m, 1);
                var mEnd = mStart.AddMonths(1).AddDays(-1);
                var overlapStart = effectiveStart > mStart ? effectiveStart : mStart;
                var overlapEnd = effectiveEnd < mEnd ? effectiveEnd : mEnd;
                if (overlapEnd >= overlapStart)
                {
                    int daysEmployed = overlapEnd.DayNumber - overlapStart.DayNumber + 1;
                    int monthTotalDays = DateTime.DaysInMonth(year, m);
                    if (daysEmployed * 2 >= monthTotalDays) // >= 50% of month counts as 1 month
                    {
                        activeMonths++;
                    }
                }
            }
            var rawQuota = ((baseAnnualDays + seniorityBonusDays) / 12m) * activeMonths;
            // Round >= 0.5 up to 1 per Decree 145/2020 Article 66, then separate seniority bonus for display clarity
            var roundedTotal = Math.Floor(rawQuota) + ((rawQuota - Math.Floor(rawQuota)) >= 0.5m ? 1m : 0m);
            proratedBaseDays = Math.Max(0m, roundedTotal - seniorityBonusDays);
        }

        decimal carryOver = isAnnualLeaveEligible ? (ledger?.CarryOverDays ?? 0m) : 0m;
        decimal manualAdj = isAnnualLeaveEligible ? (ledger?.ManualAdjustmentDays ?? 0m) : 0m;
        decimal totalEntitlement = isAnnualLeaveEligible
            ? Math.Max(0m, proratedBaseDays + seniorityBonusDays + carryOver + manualAdj)
            : 0m;

        var annualLeavesInYear = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.StaffId == staffId
                        && l.LeaveType == "annual"
                        && (l.Status == "approved" || l.Status == "pending")
                        && l.StartDate <= yearEnd
                        && l.EndDate >= yearStart)
            .ToListAsync(ct);

        var holidaysInYear = await GetHolidayDatesInRangeAsync(yearStart, yearEnd, ct);

        decimal usedApproved = 0m;
        decimal pending = 0m;
        foreach (var lv in annualLeavesInYear)
        {
            decimal daysInThisYear;
            if (lv.StartDate >= yearStart && lv.EndDate <= yearEnd && lv.TotalDays.HasValue)
            {
                daysInThisYear = lv.TotalDays.Value;
            }
            else
            {
                var s = lv.StartDate < yearStart ? yearStart : lv.StartDate;
                var e = lv.EndDate > yearEnd ? yearEnd : lv.EndDate;
                daysInThisYear = CountLeaveDaysWithPolicy(s, e, "working_days", lv.HalfDaySession, holidaysInYear).Days;
            }

            if (string.Equals(lv.Status, "approved", StringComparison.OrdinalIgnoreCase))
                usedApproved += daysInThisYear;
            else if (string.Equals(lv.Status, "pending", StringComparison.OrdinalIgnoreCase))
                pending += daysInThisYear;
        }

        // Overtime summary for current month and year
        var targetMonthStart = year == today.Year ? new DateOnly(year, today.Month, 1) : new DateOnly(year, 12, 1);
        var targetMonthEnd = targetMonthStart.AddMonths(1).AddDays(-1);

        var yearRecords = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.StaffId == staffId && r.WorkDate >= yearStart && r.WorkDate <= yearEnd)
            .ToListAsync(ct);
        var yearOnCalls = await db.OnCallShifts.AsNoTracking()
            .Where(o => o.StaffId == staffId && o.ShiftDate >= yearStart && o.ShiftDate <= yearEnd)
            .ToListAsync(ct);
        var publishedNight = (await PublishedAttendancePlans.Load(db, yearStart, yearEnd, ct))
            .Where(p => p.StaffId == staffId && p.Shift == "evening")
            .Select(p => p.Date)
            .ToHashSet();

        var monthRecords = yearRecords.Where(r => r.WorkDate >= targetMonthStart && r.WorkDate <= targetMonthEnd);
        var monthOnCalls = yearOnCalls.Where(o => o.ShiftDate >= targetMonthStart && o.ShiftDate <= targetMonthEnd);
        var monthNight = publishedNight.Where(d => d >= targetMonthStart && d <= targetMonthEnd);

        var monthlyOt = OvertimeRules.ConfirmedHours(monthRecords, monthOnCalls, monthNight);
        var yearlyOt = OvertimeRules.ConfirmedHours(yearRecords, yearOnCalls, publishedNight);

        var monthlyOtCap = await GetConfigValueAsync("ot_cap_monthly_hours", calcRefDate, 40m, ct);
        var yearlyOtCap = await GetConfigValueAsync("ot_cap_yearly_hours", calcRefDate, 200m, ct);

        return new StaffLeaveQuotaSummaryDto(
            staff.StaffId,
            staff.StaffCode,
            staff.FullName,
            dept?.Name,
            year,
            hazardLevel,
            baseAnnualDays,
            proratedBaseDays,
            seniorityYears,
            seniorityBonusDays,
            carryOver,
            manualAdj,
            totalEntitlement,
            usedApproved,
            pending,
            isAnnualLeaveEligible ? totalEntitlement - usedApproved - pending : 0m,
            monthlyOt,
            monthlyOtCap,
            yearlyOt,
            yearlyOtCap,
            primaryScope,
            isAnnualLeaveEligible,
            ineligibleReason);
    }

    public async Task<Dictionary<Guid, StaffLeaveQuotaSummaryDto>> GetStaffQuotaSummariesBatchAsync(
        IReadOnlyCollection<Guid> staffIds,
        int year,
        CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        var distinctIds = staffIds.Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            return new Dictionary<Guid, StaffLeaveQuotaSummaryDto>();
        }

        var today = TimeHelper.TodayInVietnam();
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = new DateOnly(year, 12, 31);
        var calcRefDate = year == today.Year ? today : yearEnd;

        var baseNormal = await GetConfigValueAsync("annual_base_normal", calcRefDate, 12m, ct);
        var baseHazardous = await GetConfigValueAsync("annual_base_hazardous", calcRefDate, 14m, ct);
        var baseSpecial = await GetConfigValueAsync("annual_base_special", calcRefDate, 16m, ct);
        var seniorityStep = Math.Max(1, (int)await GetConfigValueAsync("seniority_years_step", calcRefDate, 5m, ct));
        var seniorityBonusPerStep = await GetConfigValueAsync("seniority_bonus_days_per_step", calcRefDate, 1m, ct);
        var monthlyOtCap = await GetConfigValueAsync("ot_cap_monthly_hours", calcRefDate, 40m, ct);
        var yearlyOtCap = await GetConfigValueAsync("ot_cap_yearly_hours", calcRefDate, 200m, ct);

        var staffRows = await db.Staff.AsNoTracking()
            .Where(s => distinctIds.Contains(s.StaffId))
            .ToListAsync(ct);

        var deptIds = staffRows.Where(s => s.DepartmentId.HasValue).Select(s => s.DepartmentId!.Value).Distinct().ToList();
        var deptMap = deptIds.Count > 0
            ? await db.Departments.AsNoTracking()
                .Where(d => deptIds.Contains(d.DepartmentId))
                .ToDictionaryAsync(d => d.DepartmentId, ct)
            : new Dictionary<Guid, Vnc.HRMS.Models.Organization.Department>();

        var ledgerMap = await db.StaffAnnualLeaveLedgers.AsNoTracking()
            .Where(l => l.Year == year && distinctIds.Contains(l.StaffId))
            .ToDictionaryAsync(l => l.StaffId, ct);

        var contractsByStaff = (await db.Contracts.AsNoTracking()
            .Where(c => distinctIds.Contains(c.StaffId)
                        && c.Status == "active"
                        && c.EffectiveFrom <= yearEnd
                        && (c.EffectiveTo == null || c.EffectiveTo >= yearStart))
            .OrderByDescending(c => c.EffectiveFrom)
            .Select(c => new { c.StaffId, c.EmploymentGroup, c.ContractType, c.EffectiveFrom, c.EffectiveTo })
            .ToListAsync(ct))
            .GroupBy(c => c.StaffId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var leavesByStaff = (await db.LeaveRequests.AsNoTracking()
            .Where(l => distinctIds.Contains(l.StaffId)
                        && l.LeaveType == "annual"
                        && (l.Status == "approved" || l.Status == "pending")
                        && l.StartDate <= yearEnd
                        && l.EndDate >= yearStart)
            .ToListAsync(ct))
            .GroupBy(l => l.StaffId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var holidaysInYear = await GetHolidayDatesInRangeAsync(yearStart, yearEnd, ct);

        var targetMonthStart = year == today.Year ? new DateOnly(year, today.Month, 1) : new DateOnly(year, 12, 1);
        var targetMonthEnd = targetMonthStart.AddMonths(1).AddDays(-1);

        var recordsByStaff = (await db.AttendanceRecords.AsNoTracking()
            .Where(r => distinctIds.Contains(r.StaffId) && r.WorkDate >= yearStart && r.WorkDate <= yearEnd)
            .ToListAsync(ct))
            .GroupBy(r => r.StaffId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var onCallsByStaff = (await db.OnCallShifts.AsNoTracking()
            .Where(o => distinctIds.Contains(o.StaffId) && o.ShiftDate >= yearStart && o.ShiftDate <= yearEnd)
            .ToListAsync(ct))
            .GroupBy(o => o.StaffId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var nightPlansByStaff = (await PublishedAttendancePlans.Load(db, yearStart, yearEnd, ct))
            .Where(p => distinctIds.Contains(p.StaffId) && p.Shift == "evening")
            .GroupBy(p => p.StaffId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Date).ToHashSet());

        var result = new Dictionary<Guid, StaffLeaveQuotaSummaryDto>(staffRows.Count);
        foreach (var staff in staffRows)
        {
            Vnc.HRMS.Models.Organization.Department? dept = staff.DepartmentId.HasValue && deptMap.TryGetValue(staff.DepartmentId.Value, out var d) ? d : null;
            ledgerMap.TryGetValue(staff.StaffId, out var ledger);

            var hazardLevel = !string.IsNullOrWhiteSpace(ledger?.HazardLevelOverride)
                ? ledger.HazardLevelOverride!
                : (dept?.HazardLevel ?? "normal_12");

            var baseAnnualDays = hazardLevel switch
            {
                "hazardous_14" => baseHazardous,
                "special_16" => baseSpecial,
                _ => baseNormal
            };

            int seniorityYears = 0;
            if (staff.DateJoined <= calcRefDate)
            {
                seniorityYears = calcRefDate.Year - staff.DateJoined.Year;
                if (staff.DateJoined > calcRefDate.AddYears(-seniorityYears))
                {
                    seniorityYears = Math.Max(0, seniorityYears - 1);
                }
            }
            decimal seniorityBonusDays = (seniorityYears / seniorityStep) * seniorityBonusPerStep;

            string primaryScope = ContractRules.ScopeNone;
            if (contractsByStaff.TryGetValue(staff.StaffId, out var staffContracts) && staffContracts.Count > 0)
            {
                var atRef = staffContracts.FirstOrDefault(c => c.EffectiveFrom <= calcRefDate && (c.EffectiveTo == null || c.EffectiveTo >= calcRefDate));
                var chosen = atRef ?? staffContracts[0];
                primaryScope = ContractRules.ResolveLeaveContractScope(chosen.EmploymentGroup, chosen.ContractType);
            }

            bool isAnnualLeaveEligible = string.Equals(primaryScope, ContractRules.ScopeOfficialLongTerm, StringComparison.OrdinalIgnoreCase);
            string? ineligibleReason = primaryScope switch
            {
                ContractRules.ScopeProbation => "Hợp đồng thử việc chưa áp dụng sử dụng quỹ phép năm (chỉ mở khi chuyển sang hợp đồng chính thức dài hạn).",
                ContractRules.ScopePartTime => "Nhóm Bán thời gian / Chuyên gia / Hợp tác chuyên môn không áp dụng quỹ phép năm.",
                ContractRules.ScopeIntern => "Thực tập sinh không hưởng lương không áp dụng quỹ phép năm.",
                ContractRules.ScopeNone => "Chưa có hợp đồng chính thức dài hạn đang hiệu lực để áp dụng quỹ phép năm.",
                _ => null
            };

            var effectiveStart = staff.DateJoined > yearStart ? staff.DateJoined : yearStart;
            var effectiveEnd = staff.DateLeft.HasValue && staff.DateLeft.Value < yearEnd ? staff.DateLeft.Value : yearEnd;

            decimal proratedBaseDays;
            if (!isAnnualLeaveEligible || effectiveEnd < effectiveStart)
            {
                proratedBaseDays = 0m;
                if (!isAnnualLeaveEligible) seniorityBonusDays = 0m;
            }
            else if (effectiveStart == yearStart && effectiveEnd == yearEnd)
            {
                proratedBaseDays = baseAnnualDays;
            }
            else
            {
                int activeMonths = 0;
                for (int m = 1; m <= 12; m++)
                {
                    var mStart = new DateOnly(year, m, 1);
                    var mEnd = mStart.AddMonths(1).AddDays(-1);
                    var overlapStart = effectiveStart > mStart ? effectiveStart : mStart;
                    var overlapEnd = effectiveEnd < mEnd ? effectiveEnd : mEnd;
                    if (overlapEnd >= overlapStart)
                    {
                        int daysEmployed = overlapEnd.DayNumber - overlapStart.DayNumber + 1;
                        int monthTotalDays = DateTime.DaysInMonth(year, m);
                        if (daysEmployed * 2 >= monthTotalDays) activeMonths++;
                    }
                }
                var rawQuota = ((baseAnnualDays + seniorityBonusDays) / 12m) * activeMonths;
                var roundedTotal = Math.Floor(rawQuota) + ((rawQuota - Math.Floor(rawQuota)) >= 0.5m ? 1m : 0m);
                proratedBaseDays = Math.Max(0m, roundedTotal - seniorityBonusDays);
            }

            decimal carryOver = isAnnualLeaveEligible ? (ledger?.CarryOverDays ?? 0m) : 0m;
            decimal manualAdj = isAnnualLeaveEligible ? (ledger?.ManualAdjustmentDays ?? 0m) : 0m;
            decimal totalEntitlement = isAnnualLeaveEligible
                ? Math.Max(0m, proratedBaseDays + seniorityBonusDays + carryOver + manualAdj)
                : 0m;

            decimal usedApproved = 0m;
            decimal pending = 0m;
            if (leavesByStaff.TryGetValue(staff.StaffId, out var annualLeavesInYear))
            {
                foreach (var lv in annualLeavesInYear)
                {
                    decimal daysInThisYear;
                    if (lv.StartDate >= yearStart && lv.EndDate <= yearEnd && lv.TotalDays.HasValue)
                    {
                        daysInThisYear = lv.TotalDays.Value;
                    }
                    else
                    {
                        var s = lv.StartDate < yearStart ? yearStart : lv.StartDate;
                        var e = lv.EndDate > yearEnd ? yearEnd : lv.EndDate;
                        daysInThisYear = CountLeaveDaysWithPolicy(s, e, "working_days", lv.HalfDaySession, holidaysInYear).Days;
                    }

                    if (string.Equals(lv.Status, "approved", StringComparison.OrdinalIgnoreCase))
                        usedApproved += daysInThisYear;
                    else if (string.Equals(lv.Status, "pending", StringComparison.OrdinalIgnoreCase))
                        pending += daysInThisYear;
                }
            }

            var yearRecords = recordsByStaff.TryGetValue(staff.StaffId, out var yrRec) ? yrRec : new List<AttendanceRecord>();
            var yearOnCalls = onCallsByStaff.TryGetValue(staff.StaffId, out var yrOc) ? yrOc : new List<OnCallShift>();
            var publishedNight = nightPlansByStaff.TryGetValue(staff.StaffId, out var np) ? np : new HashSet<DateOnly>();

            var monthRecords = yearRecords.Where(r => r.WorkDate >= targetMonthStart && r.WorkDate <= targetMonthEnd);
            var monthOnCalls = yearOnCalls.Where(o => o.ShiftDate >= targetMonthStart && o.ShiftDate <= targetMonthEnd);
            var monthNight = publishedNight.Where(d => d >= targetMonthStart && d <= targetMonthEnd);

            var monthlyOt = OvertimeRules.ConfirmedHours(monthRecords, monthOnCalls, monthNight);
            var yearlyOt = OvertimeRules.ConfirmedHours(yearRecords, yearOnCalls, publishedNight);

            result[staff.StaffId] = new StaffLeaveQuotaSummaryDto(
                staff.StaffId,
                staff.StaffCode,
                staff.FullName,
                dept?.Name,
                year,
                hazardLevel,
                baseAnnualDays,
                proratedBaseDays,
                seniorityYears,
                seniorityBonusDays,
                carryOver,
                manualAdj,
                totalEntitlement,
                usedApproved,
                pending,
                isAnnualLeaveEligible ? totalEntitlement - usedApproved - pending : 0m,
                monthlyOt,
                monthlyOtCap,
                yearlyOt,
                yearlyOtCap,
                primaryScope,
                isAnnualLeaveEligible,
                ineligibleReason);
        }

        return result;
    }

    public static (decimal Days, int ExcludedSundays, List<DateOnly> ExcludedHolidays) CountLeaveDaysWithPolicy(
        DateOnly startDate,
        DateOnly endDate,
        string countingMode,
        string? halfDaySession,
        IReadOnlySet<DateOnly> holidayDates)
    {
        var normHalf = (halfDaySession ?? "full").Trim().ToLowerInvariant();
        bool isHalfDay = normHalf is "morning" or "afternoon";

        if (string.Equals(countingMode, "calendar_days", StringComparison.OrdinalIgnoreCase))
        {
            int calDays = endDate.DayNumber - startDate.DayNumber + 1;
            return (isHalfDay && startDate == endDate ? 0.5m : Math.Max(0m, calDays), 0, []);
        }

        // Phòng khám làm việc cả tuần T2–CN nên Chủ nhật được tính là ngày làm việc bình thường; chỉ loại trừ ngày nghỉ Lễ, Tết.
        var excludedHols = new List<DateOnly>();
        decimal workingDays = 0m;

        for (var d = startDate; d <= endDate; d = d.AddDays(1))
        {
            if (holidayDates.Contains(d))
            {
                excludedHols.Add(d);
                continue;
            }
            workingDays += 1m;
        }

        if (isHalfDay && startDate == endDate && workingDays > 0m)
        {
            workingDays = 0.5m;
        }

        return (workingDays, 0, excludedHols);
    }

    public async Task<LeaveConflictPreviewDto> PreviewLeaveImpactAsync(
        Guid staffId,
        string leaveTypeCode,
        Guid? policyRuleId,
        DateOnly startDate,
        DateOnly endDate,
        string? halfDaySession,
        DateOnly? eventDate,
        Guid? excludeRequestId,
        CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        if (endDate < startDate)
            throw new AppException(400, "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == staffId, ct);
        var staffNormGender = NormalizeStaffGender(staff?.Gender);
        var (staffScopes, staffInsured) = await ResolveStaffContractEligibilityInRangeAsync(staffId, startDate, endDate, ct);
        var primaryContractScope = staffScopes.FirstOrDefault() ?? ContractRules.ScopeNone;

        LeavePolicyRule? rule = null;
        if (policyRuleId.HasValue)
        {
            rule = await db.LeavePolicyRules.AsNoTracking()
                .FirstOrDefaultAsync(r => r.RuleId == policyRuleId.Value, ct);
        }
        if (rule is null)
        {
            var applicable = await GetApplicableLeaveRulesAsync(startDate, staff?.Gender, ct, staffId);
            var matched = applicable.FirstOrDefault(r => string.Equals(r.LeaveTypeCode, leaveTypeCode, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                rule = await db.LeavePolicyRules.AsNoTracking().FirstOrDefaultAsync(r => r.RuleId == matched.RuleId, ct);
            }
        }

        var countingMode = rule?.CountingMode ?? (string.Equals(leaveTypeCode, "maternity", StringComparison.OrdinalIgnoreCase) ? "calendar_days" : "working_days");
        var payerType = rule?.PayerType ?? (leaveTypeCode.ToLowerInvariant() is "annual" or "personal_paid" ? "employer" : leaveTypeCode.ToLowerInvariant() is "sick" or "maternity" ? "social_insurance" : "unpaid");
        var benefitRate = rule?.BenefitRatePercent ?? (payerType == "employer" ? 100m : payerType == "social_insurance" && leaveTypeCode == "sick" ? 75m : payerType == "social_insurance" ? 100m : 0m);
        var requireAttach = rule?.RequireAttachment ?? false;

        var holidayRows = await db.PublicHolidays.AsNoTracking()
            .Where(h => h.IsActive && h.HolidayDate >= startDate && h.HolidayDate <= endDate)
            .OrderBy(h => h.HolidayDate)
            .ToListAsync(ct);
        var holidaySet = holidayRows.Select(h => h.HolidayDate).ToHashSet();

        var (calcDays, sundays, excludedHols) = CountLeaveDaysWithPolicy(startDate, endDate, countingMode, halfDaySession, holidaySet);
        var holidayLabels = holidayRows
            .Where(h => excludedHols.Contains(h.HolidayDate))
            .Select(h => $"{h.HolidayDate:dd/MM/yyyy} ({h.Name})")
            .ToList();

        bool quotaExceeded = false;
        string? quotaWarning = null;

        var mismatchedScope = rule is null
            ? null
            : staffScopes.FirstOrDefault(sc => !ContractRules.RuleMatchesStaffContract(rule.ApplicableContractScopes, rule.PayerType, sc, staffInsured));
        var childAgeErr = rule is null ? null : ValidateChildAgeForSickLeave(rule.SubCode, startDate, eventDate);

        if (mismatchedScope is not null)
        {
            quotaExceeded = true;
            quotaWarning = mismatchedScope == ContractRules.ScopeNone
                ? $"Bạn chưa có hợp đồng lao động đang hiệu lực trong khoảng thời gian xin nghỉ để áp dụng chế độ '{rule!.Name}'."
                : $"Chế độ '{rule!.Name}' không áp dụng cho nhóm hợp đồng '{ContractRules.ContractScopeLabelVi(mismatchedScope)}'.";
        }
        else if (rule is not null && !RuleMatchesGenderStrict(rule, staffNormGender))
        {
            quotaExceeded = true;
            quotaWarning = staffNormGender is null
                ? $"Vui lòng cập nhật Giới tính trong hồ sơ cá nhân để sử dụng chế độ '{rule.Name}'."
                : $"Chế độ '{rule.Name}' chỉ áp dụng cho nhân sự giới tính {(string.Equals(rule.ApplicableGender, "male", StringComparison.OrdinalIgnoreCase) ? "Nam" : "Nữ")}.";
        }
        else if (childAgeErr is not null)
        {
            quotaExceeded = true;
            quotaWarning = childAgeErr;
        }
        else if (rule?.MaxDaysPerRequest.HasValue == true && calcDays > rule.MaxDaysPerRequest.Value)
        {
            quotaExceeded = true;
            quotaWarning = $"Vượt định mức tối đa {rule.MaxDaysPerRequest.Value:0.#} ngày/lần của chế độ '{rule.Name}' ({rule.LegalReference}).";
        }
        else if (rule?.ClaimWindowDays.HasValue == true && eventDate.HasValue)
        {
            var latestAllowed = eventDate.Value.AddDays(rule.ClaimWindowDays.Value);
            if (endDate > latestAllowed || startDate < eventDate.Value)
            {
                quotaExceeded = true;
                quotaWarning = $"Thời gian nghỉ phải nằm trong vòng {rule.ClaimWindowDays.Value} ngày kể từ ngày sự kiện ({eventDate.Value:dd/MM/yyyy} – {latestAllowed:dd/MM/yyyy}).";
            }
        }
        else if (string.Equals(leaveTypeCode, "annual", StringComparison.OrdinalIgnoreCase))
        {
            LeaveRequest? prevSelf = excludeRequestId.HasValue
                ? await db.LeaveRequests.AsNoTracking().FirstOrDefaultAsync(x => x.RequestId == excludeRequestId.Value, ct)
                : null;

            for (int y = startDate.Year; y <= endDate.Year; y++)
            {
                var yStart = new DateOnly(y, 1, 1);
                var yEnd = new DateOnly(y, 12, 31);
                var segStart = startDate > yStart ? startDate : yStart;
                var segEnd = endDate < yEnd ? endDate : yEnd;
                var segDays = (startDate.Year == endDate.Year)
                    ? calcDays
                    : CountLeaveDaysWithPolicy(segStart, segEnd, "working_days", halfDaySession, holidaySet).Days;
                if (segDays <= 0m) continue;

                var quota = await GetStaffQuotaSummaryAsync(staffId, y, ct);
                decimal excludedExisting = 0m;
                if (prevSelf is not null && prevSelf.LeaveType == "annual" && prevSelf.Status is "pending" or "approved"
                    && prevSelf.StartDate <= yEnd && prevSelf.EndDate >= yStart)
                {
                    if (prevSelf.StartDate >= yStart && prevSelf.EndDate <= yEnd && prevSelf.TotalDays.HasValue)
                    {
                        excludedExisting = prevSelf.TotalDays.Value;
                    }
                    else
                    {
                        var ps = prevSelf.StartDate < yStart ? yStart : prevSelf.StartDate;
                        var pe = prevSelf.EndDate > yEnd ? yEnd : prevSelf.EndDate;
                        excludedExisting = CountLeaveDaysWithPolicy(ps, pe, "working_days", prevSelf.HalfDaySession, holidaySet).Days;
                    }
                }

                var available = quota.RemainingDays + excludedExisting;
                if (segDays > available)
                {
                    quotaExceeded = true;
                    quotaWarning = $"Số ngày xin nghỉ phép năm {y} ({segDays:0.#} ngày) vượt số dư phép năm còn lại ({Math.Max(0m, available):0.#} / {quota.TotalEntitlementDays:0.#} ngày). Bạn có thể tách phần vượt sang Nghỉ không lương.";
                    break;
                }
            }
        }
        else if (string.Equals(rule?.SubCode, "compensatory_duty", StringComparison.OrdinalIgnoreCase))
        {
            var (availComp, confirmedDuties, usedComp) = await GetCompensatoryBalanceAsync(staffId, startDate, excludeRequestId, ct);
            if (calcDays > availComp)
            {
                quotaExceeded = true;
                quotaWarning = $"Số ngày xin nghỉ bù ({calcDays:0.#} ngày) vượt số ca trực đã xác nhận khả dụng trong 60 ngày gần đây ({availComp:0.#} ngày; có {confirmedDuties} ca trực xác nhận, đã dùng/chờ duyệt {usedComp:0.#} ngày).";
            }
        }
        else if (rule?.MaxDaysPerYear.HasValue == true)
        {
            for (int y = startDate.Year; y <= endDate.Year; y++)
            {
                var yStart = new DateOnly(y, 1, 1);
                var yEnd = new DateOnly(y, 12, 31);
                var segStart = startDate > yStart ? startDate : yStart;
                var segEnd = endDate < yEnd ? endDate : yEnd;
                var segDays = (startDate.Year == endDate.Year)
                    ? calcDays
                    : CountLeaveDaysWithPolicy(segStart, segEnd, countingMode, halfDaySession, holidaySet).Days;
                if (segDays <= 0m) continue;

                var effectiveMaxPerYear = await ResolveEffectiveMaxDaysPerYearAsync(staffId, rule.SubCode, rule.MaxDaysPerYear, y, ct)
                    ?? rule.MaxDaysPerYear.Value;
                var yearHols = await GetHolidayDatesInRangeAsync(yStart, yEnd, ct);
                var existingSameRule = await db.LeaveRequests.AsNoTracking()
                    .Where(l => l.StaffId == staffId
                                && (excludeRequestId == null || l.RequestId != excludeRequestId.Value)
                                && l.PolicySubCode == rule.SubCode
                                && (l.Status == "approved" || l.Status == "pending")
                                && l.StartDate <= yEnd && l.EndDate >= yStart)
                    .ToListAsync(ct);

                decimal usedSameRule = 0m;
                foreach (var ex in existingSameRule)
                {
                    if (ex.StartDate >= yStart && ex.EndDate <= yEnd && ex.TotalDays.HasValue)
                        usedSameRule += ex.TotalDays.Value;
                    else
                    {
                        var es = ex.StartDate < yStart ? yStart : ex.StartDate;
                        var ee = ex.EndDate > yEnd ? yEnd : ex.EndDate;
                        usedSameRule += CountLeaveDaysWithPolicy(es, ee, countingMode, ex.HalfDaySession, yearHols).Days;
                    }
                }

                if (usedSameRule + segDays > effectiveMaxPerYear)
                {
                    quotaExceeded = true;
                    quotaWarning = $"Tổng số ngày nghỉ '{rule.Name}' trong năm {y} ({usedSameRule + segDays:0.#} ngày) vượt trần {effectiveMaxPerYear:0.#} ngày/năm ({rule.LegalReference}).";
                    break;
                }
            }
        }

        // Check conflicting published weekly shifts & procedure slips
        var publishedPlans = await PublishedAttendancePlans.Load(db, startDate, endDate, ct);
        var facMap = await db.ScheduleFacilities.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Name, ct);

        var normSession = (halfDaySession ?? "full").Trim().ToLowerInvariant();
        var conflictingShifts = publishedPlans
            .Where(p => p.StaffId == staffId && (normSession == "full" || string.Equals(p.Shift, normSession, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(p => p.Date)
            .Select(p => new ConflictingShiftItemDto(
                p.Date,
                ScheduleRules.ShiftName(p.Shift),
                facMap.GetValueOrDefault(p.FacilityId, "Cơ sở")))
            .ToList();

        var conflictingProcedures = await (
            from a in db.ProcedureAssignments.AsNoTracking()
            join s in db.ProcedureSlips.AsNoTracking() on a.SlipId equals s.SlipId
            join sv in db.ProcedureServices.AsNoTracking() on s.ServiceId equals sv.ServiceId
            where a.StaffId == staffId
                  && s.ProcedureDate >= startDate
                  && s.ProcedureDate <= endDate
                  && s.Status != "cancelled"
                  && s.Status != "rejected"
                  && s.Status != "completed"
            orderby s.ProcedureDate
            select new ConflictingProcedureItemDto(s.SlipNumber, s.ProcedureDate, sv.ServiceName, a.Role)
        ).ToListAsync(ct);

        var includesInternship = await db.Contracts.AsNoTracking().AnyAsync(c =>
            c.StaffId == staffId && c.Status == "active" && c.EmploymentGroup == ContractRules.Intern
            && c.EffectiveFrom <= endDate && (c.EffectiveTo == null || c.EffectiveTo >= startDate), ct);
        return new LeaveConflictPreviewDto(
            calcDays,
            countingMode,
            sundays,
            holidayLabels,
            payerType,
            benefitRate,
            requireAttach,
            quotaExceeded,
            quotaWarning,
            conflictingShifts,
            conflictingProcedures,
            includesInternship,
            primaryContractScope);
    }

    public async Task<decimal?> ResolveEffectiveMaxDaysPerYearAsync(
        Guid staffId,
        string subCode,
        decimal? ruleBaseMaxPerYear,
        int year,
        CancellationToken ct)
    {
        if (!ruleBaseMaxPerYear.HasValue) return null;

        // Per Luật BHXH 2024: hazardous / special hazardous healthcare staff receive +10 sick leave days/year
        if (string.Equals(subCode, "sick_self", StringComparison.OrdinalIgnoreCase))
        {
            var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == staffId, ct);
            var ledger = await db.StaffAnnualLeaveLedgers.AsNoTracking()
                .FirstOrDefaultAsync(l => l.StaffId == staffId && l.Year == year, ct);
            var deptHazard = staff?.DepartmentId.HasValue == true
                ? await db.Departments.AsNoTracking()
                    .Where(d => d.DepartmentId == staff.DepartmentId.Value)
                    .Select(d => d.HazardLevel)
                    .FirstOrDefaultAsync(ct)
                : "normal_12";

            var effectiveHazard = !string.IsNullOrWhiteSpace(ledger?.HazardLevelOverride)
                ? ledger.HazardLevelOverride!
                : (deptHazard ?? "normal_12");

            if (effectiveHazard is "hazardous_14" or "special_16")
            {
                return ruleBaseMaxPerYear.Value + 10m;
            }
        }

        return ruleBaseMaxPerYear;
    }

    public async Task<string?> GetPregnancyOrInfantProtectionReasonAsync(Guid staffId, DateOnly workDate, CancellationToken ct)
    {
        var cases = await db.MaternityCases.AsNoTracking()
            .Where(m => m.StaffId == staffId && m.Status != "rejected")
            .ToListAsync(ct);

        if (cases.Count == 0) return null;

        var startMonth = (int)await GetConfigValueAsync("pregnancy_no_ot_from_month", workDate, 7m, ct);
        // Full pregnancy is ~9 months; protection starting from month M (e.g. month 7) means ~(10 - M) * 30 days before ExpectedDueDate
        int protectedDaysBeforeDue = Math.Clamp((10 - startMonth) * 30, 30, 240);

        foreach (var mc in cases)
        {
            if (mc.ExpectedDueDate.HasValue)
            {
                var windowStart = mc.ExpectedDueDate.Value.AddDays(-protectedDaysBeforeDue);
                var windowEnd = mc.ActualBirthDate ?? mc.ExpectedDueDate.Value.AddDays(14);
                if (workDate >= windowStart && workDate <= windowEnd)
                {
                    return $"Nhân sự đang mang thai từ tháng thứ {startMonth} trở lên (dự sinh {mc.ExpectedDueDate.Value:dd/MM/yyyy}) — không được bố trí làm ca tối / làm thêm giờ (Điều 137 Bộ luật Lao động 2019).";
                }
            }

            if (mc.ActualBirthDate.HasValue)
            {
                var infantLimit = mc.ActualBirthDate.Value.AddMonths(12);
                if (workDate >= mc.ActualBirthDate.Value && workDate < infantLimit)
                {
                    return $"Nhân sự đang nuôi con nhỏ dưới 12 tháng tuổi (sinh ngày {mc.ActualBirthDate.Value:dd/MM/yyyy}) — không được bố trí làm ca tối / làm thêm giờ (Điều 137 Bộ luật Lao động 2019).";
                }
            }
        }

        return null;
    }

    public async Task<bool> HasInfantUnder12MonthsAsync(Guid staffId, DateOnly workDate, CancellationToken ct)
    {
        var birthDates = await db.MaternityCases.AsNoTracking()
            .Where(m => m.StaffId == staffId && m.Status != "rejected" && m.ActualBirthDate != null)
            .Select(m => m.ActualBirthDate!.Value)
            .ToListAsync(ct);

        return birthDates.Any(b => workDate >= b && workDate < b.AddMonths(12));
    }

    /// <summary>
    /// Điều 137 BLLĐ 2019:
    /// - Khoản 4: Lao động nữ nuôi con dưới 12 tháng tuổi được nghỉ 60 phút/ngày hưởng nguyên lương.
    /// - Khoản 2: Lao động nữ mang thai từ tháng thứ 7 làm nghề nặng nhọc/độc hại được giảm 01 giờ làm việc/ngày hưởng nguyên lương.
    /// </summary>
    public async Task<string?> GetArticle137HourReductionTagAsync(Guid staffId, DateOnly workDate, CancellationToken ct)
    {
        if (await HasInfantUnder12MonthsAsync(staffId, workDate, ct))
        {
            return "[Điều 137 BLLĐ: +60 phút nuôi con <12 tháng]";
        }

        var cases = await db.MaternityCases.AsNoTracking()
            .Where(m => m.StaffId == staffId && m.Status != "rejected" && m.ExpectedDueDate != null)
            .ToListAsync(ct);
        if (cases.Count == 0) return null;

        var startMonth = (int)await GetConfigValueAsync("pregnancy_no_ot_from_month", workDate, 7m, ct);
        int protectedDaysBeforeDue = Math.Clamp((10 - startMonth) * 30, 30, 240);
        bool isProtectedPregnancy = cases.Any(mc =>
        {
            var windowStart = mc.ExpectedDueDate!.Value.AddDays(-protectedDaysBeforeDue);
            var windowEnd = mc.ActualBirthDate ?? mc.ExpectedDueDate.Value.AddDays(14);
            return workDate >= windowStart && workDate <= windowEnd;
        });
        if (!isProtectedPregnancy) return null;

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == staffId, ct);
        string? deptHazard = null;
        if (staff?.DepartmentId is not null)
        {
            deptHazard = await db.Departments.AsNoTracking()
                .Where(d => d.DepartmentId == staff.DepartmentId.Value)
                .Select(d => d.HazardLevel)
                .FirstOrDefaultAsync(ct);
        }
        var ledger = await db.StaffAnnualLeaveLedgers.AsNoTracking()
            .FirstOrDefaultAsync(l => l.StaffId == staffId && l.Year == workDate.Year, ct);
        var effectiveHazard = !string.IsNullOrWhiteSpace(ledger?.HazardLevelOverride)
            ? ledger.HazardLevelOverride!
            : (deptHazard ?? "normal_12");

        return effectiveHazard is "hazardous_14" or "special_16"
            ? "[Điều 137 BLLĐ: giảm 1h làm việc nặng nhọc/độc hại]"
            : null;
    }

    public async Task<(decimal AvailableDays, int ConfirmedDutyCount, decimal UsedCompDays)> GetCompensatoryBalanceAsync(
        Guid staffId,
        DateOnly asOfDate,
        Guid? excludeRequestId,
        CancellationToken ct)
    {
        var windowStart = asOfDate.AddDays(-60);
        var windowEnd = asOfDate;

        var confirmedOnCalls = await db.OnCallShifts.AsNoTracking()
            .Where(o => o.StaffId == staffId
                        && o.Status == "confirmed"
                        && o.ShiftDate >= windowStart
                        && o.ShiftDate <= windowEnd)
            .Select(o => new { Date = o.ShiftDate, Cat = o.ShiftCategory })
            .ToListAsync(ct);

        var confirmedDutyAttendance = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.StaffId == staffId
                        && r.ValidationStatus == "confirmed"
                        && (r.ShiftType == "noon" || r.ShiftType == "evening")
                        && r.WorkDate >= windowStart
                        && r.WorkDate <= windowEnd)
            .Select(r => new { Date = r.WorkDate, Cat = r.ShiftType! })
            .ToListAsync(ct);

        int confirmedDutyCount = confirmedOnCalls
            .Concat(confirmedDutyAttendance)
            .Select(x => (x.Date, (x.Cat ?? "").Trim().ToLowerInvariant()))
            .Distinct()
            .Count();

        var usedCompDays = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.StaffId == staffId
                        && (excludeRequestId == null || l.RequestId != excludeRequestId.Value)
                        && l.PolicySubCode == "compensatory_duty"
                        && (l.Status == "approved" || l.Status == "pending")
                        && l.StartDate >= windowStart
                        && l.StartDate <= asOfDate.AddDays(30))
            .SumAsync(l => l.TotalDays ?? 0m, ct);

        return (Math.Max(0m, confirmedDutyCount - usedCompDays), confirmedDutyCount, usedCompDays);
    }

    public async Task<IReadOnlyList<StaffLeaveLedgerRowDto>> ListStaffLedgersAsync(int year, string? search, CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        var query = from s in db.Staff.AsNoTracking()
                    where s.Status == "active"
                    join d in db.Departments.AsNoTracking() on s.DepartmentId equals d.DepartmentId into dj
                    from d in dj.DefaultIfEmpty()
                    orderby s.StaffCode
                    select new
                    {
                        s.StaffId,
                        s.StaffCode,
                        s.FullName,
                        DepartmentName = d != null ? d.Name : null,
                        DepartmentHazardLevel = d != null ? d.HazardLevel : "normal_12"
                    };

        var staffList = await query.ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            staffList = staffList
                .Where(s => s.StaffCode.Contains(q, StringComparison.OrdinalIgnoreCase)
                            || s.FullName.Contains(q, StringComparison.OrdinalIgnoreCase)
                            || (s.DepartmentName != null && s.DepartmentName.Contains(q, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        var staffIds = staffList.Select(s => s.StaffId).ToList();
        var ledgers = await db.StaffAnnualLeaveLedgers.AsNoTracking()
            .Where(l => l.Year == year && staffIds.Contains(l.StaffId))
            .ToDictionaryAsync(l => l.StaffId, ct);
        var summariesByStaff = await GetStaffQuotaSummariesBatchAsync(staffIds, year, ct);

        var result = new List<StaffLeaveLedgerRowDto>(staffList.Count);
        foreach (var s in staffList)
        {
            ledgers.TryGetValue(s.StaffId, out var lg);
            var summary = summariesByStaff[s.StaffId];
            result.Add(new StaffLeaveLedgerRowDto(
                s.StaffId,
                s.StaffCode,
                s.FullName,
                s.DepartmentName,
                s.DepartmentHazardLevel ?? "normal_12",
                year,
                lg?.HazardLevelOverride,
                summary.HazardLevel,
                lg?.CarryOverDays ?? 0m,
                lg?.ManualAdjustmentDays ?? 0m,
                summary.TotalEntitlementDays,
                summary.UsedApprovedDays,
                summary.PendingDays,
                summary.RemainingDays,
                lg?.Note,
                summary.ContractScope,
                summary.IsAnnualLeaveEligible));
        }

        return result;
    }

    public async Task<StaffLeaveLedgerRowDto> SaveStaffLedgerAsync(
        Guid actorUserId,
        Guid staffId,
        SaveStaffLeaveLedgerRequest request,
        CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        if (request.Year is < 2020 or > 2050)
            throw new AppException(400, "Năm áp dụng không hợp lệ.");

        string? normOverride = null;
        if (!string.IsNullOrWhiteSpace(request.HazardLevelOverride))
        {
            normOverride = request.HazardLevelOverride.Trim().ToLowerInvariant();
            if (normOverride is not ("normal_12" or "hazardous_14" or "special_16"))
                throw new AppException(400, "Mức điều kiện lao động ghi đè không hợp lệ.");
        }

        if (request.CarryOverDays is < 0m or > 60m)
            throw new AppException(400, "Số ngày phép tồn bảo lưu phải từ 0 đến 60 ngày.");
        if (!IsHalfStep(request.CarryOverDays))
            throw new AppException(400, "Số ngày phép tồn bảo lưu phải là bội số của 0.5 ngày.");
        if (request.ManualAdjustmentDays is < -30m or > 60m)
            throw new AppException(400, "Số ngày điều chỉnh thủ công phải trong khoảng -30 đến +60 ngày.");
        if (!IsHalfStep(request.ManualAdjustmentDays))
            throw new AppException(400, "Số ngày điều chỉnh thủ công phải là bội số của 0.5 ngày.");
        var trimmedNote = request.Note?.Trim();
        if (request.ManualAdjustmentDays != 0m && (string.IsNullOrWhiteSpace(trimmedNote) || trimmedNote.Length < 5))
            throw new AppException(400, "Khi điều chỉnh thủ công số ngày phép năm, vui lòng nhập Lý do / Ghi chú (tối thiểu 5 ký tự).");
        ValidateMaxLength(trimmedNote, 300, "Lý do / Ghi chú điều chỉnh");

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == staffId, ct)
            ?? throw new AppException(404, "Không tìm thấy hồ sơ nhân sự.");

        var ledger = await db.StaffAnnualLeaveLedgers
            .FirstOrDefaultAsync(l => l.StaffId == staffId && l.Year == request.Year, ct);

        object? oldSnapshot = ledger is null
            ? null
            : new
            {
                ledger.HazardLevelOverride,
                ledger.CarryOverDays,
                ledger.ManualAdjustmentDays,
                ledger.Note
            };
        var prevCarryOver = ledger?.CarryOverDays ?? 0m;
        var prevManualAdj = ledger?.ManualAdjustmentDays ?? 0m;

        var now = DateTime.UtcNow;
        if (ledger is null)
        {
            ledger = new StaffAnnualLeaveLedger
            {
                LedgerId = Guid.NewGuid(),
                StaffId = staffId,
                Year = request.Year,
                HazardLevelOverride = normOverride,
                CarryOverDays = request.CarryOverDays,
                ManualAdjustmentDays = request.ManualAdjustmentDays,
                Note = trimmedNote,
                UpdatedBy = actorUserId,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.StaffAnnualLeaveLedgers.Add(ledger);
        }
        else
        {
            ledger.HazardLevelOverride = normOverride;
            ledger.CarryOverDays = request.CarryOverDays;
            ledger.ManualAdjustmentDays = request.ManualAdjustmentDays;
            ledger.Note = trimmedNote;
            ledger.UpdatedBy = actorUserId;
            ledger.UpdatedAt = now;
        }

        auditHelper.Log("save_staff_leave_ledger", "StaffAnnualLeaveLedger", ledger.LedgerId, oldSnapshot, new
        {
            staff.StaffCode,
            request.Year,
            normOverride,
            request.CarryOverDays,
            request.ManualAdjustmentDays,
            Note = trimmedNote
        });

        if (staff.UserId != Guid.Empty && (prevCarryOver != request.CarryOverDays || prevManualAdj != request.ManualAdjustmentDays))
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = staff.UserId,
                SenderService = "LaborPolicy",
                Type = "leave_ledger_adjusted",
                Title = $"Cập nhật quỹ phép năm {request.Year}",
                Body = $"Nhân sự đã cập nhật quỹ phép năm {request.Year} của bạn (Phép tồn: {request.CarryOverDays:0.#} ngày, Điều chỉnh: {request.ManualAdjustmentDays:+0.#;-0.#;0} ngày). Ghi chú: {trimmedNote ?? "Không có"}.",
                ActionUrl = $"/me/policies?tab=overview&year={request.Year}",
                EntityType = "StaffAnnualLeaveLedger",
                EntityId = ledger.LedgerId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = now
            });
        }

        await unitOfWork.SaveChangesAsync(ct);

        var dept = staff.DepartmentId.HasValue
            ? await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == staff.DepartmentId.Value, ct)
            : null;
        var summary = await GetStaffQuotaSummaryAsync(staffId, request.Year, ct);

        return new StaffLeaveLedgerRowDto(
            staff.StaffId,
            staff.StaffCode,
            staff.FullName,
            dept?.Name,
            dept?.HazardLevel ?? "normal_12",
            request.Year,
            ledger.HazardLevelOverride,
            summary.HazardLevel,
            ledger.CarryOverDays,
            ledger.ManualAdjustmentDays,
            summary.TotalEntitlementDays,
            summary.UsedApprovedDays,
            summary.PendingDays,
            summary.RemainingDays,
            ledger.Note,
            summary.ContractScope,
            summary.IsAnnualLeaveEligible);
    }

    private static string GetUnitLabelVi(string? unit) => (unit ?? "").Trim().ToLowerInvariant() switch
    {
        "days" => "ngày",
        "hours" => "giờ",
        "percent" => "%",
        "years" => "năm",
        "months" => "tháng",
        "boolean" => "(1=Chặn cứng, 0=Giải trình)",
        _ => unit ?? ""
    };

    private static string GetHazardLabelVi(string? hazardLevel) => (hazardLevel ?? "").Trim().ToLowerInvariant() switch
    {
        "special_16" => "Đặc biệt nặng nhọc/độc hại (16 ngày)",
        "hazardous_14" => "Nặng nhọc/độc hại y tế (14 ngày)",
        _ => "Điều kiện bình thường (12 ngày)"
    };

    private static string BuildLeaveRuleDiffSummary(LeavePolicyRule prev, LeavePolicyRule curr)
    {
        var parts = new List<string>();
        if (prev.MaxDaysPerRequest != curr.MaxDaysPerRequest)
        {
            var oldStr = prev.MaxDaysPerRequest.HasValue ? $"{prev.MaxDaysPerRequest.Value:0.#} ngày" : "không giới hạn";
            var newStr = curr.MaxDaysPerRequest.HasValue ? $"{curr.MaxDaysPerRequest.Value:0.#} ngày" : "không giới hạn";
            parts.Add($"Tối đa/lần: {oldStr} → {newStr}");
        }
        if (prev.MaxDaysPerYear != curr.MaxDaysPerYear)
        {
            var oldStr = prev.MaxDaysPerYear.HasValue ? $"{prev.MaxDaysPerYear.Value:0.#} ngày" : "không giới hạn";
            var newStr = curr.MaxDaysPerYear.HasValue ? $"{curr.MaxDaysPerYear.Value:0.#} ngày" : "không giới hạn";
            parts.Add($"Trần/năm: {oldStr} → {newStr}");
        }
        if (prev.BenefitRatePercent != curr.BenefitRatePercent)
        {
            parts.Add($"Tỷ lệ hưởng: {prev.BenefitRatePercent:0.#}% → {curr.BenefitRatePercent:0.#}%");
        }
        if (prev.AllowRetroactiveDays != curr.AllowRetroactiveDays)
        {
            parts.Add($"Nộp lùi: {prev.AllowRetroactiveDays} → {curr.AllowRetroactiveDays} ngày");
        }
        if (prev.RequireAttachment != curr.RequireAttachment)
        {
            parts.Add(curr.RequireAttachment ? "Bắt buộc chứng từ" : "Chứng từ tùy chọn");
        }
        if (!string.Equals(prev.ApplicableContractScopes, curr.ApplicableContractScopes, StringComparison.OrdinalIgnoreCase))
        {
            parts.Add("Cập nhật phạm vi loại hợp đồng áp dụng");
        }
        if (parts.Count == 0)
        {
            parts.Add("Cập nhật nội dung quy định");
        }
        return string.Join(" · ", parts);
    }

    private async Task NotifyAffectedStaffAsync(
        string title,
        string body,
        string actionUrl,
        string entityType,
        Guid entityId,
        string? applicableGender,
        Guid? departmentId,
        CancellationToken ct,
        string? applicableContractScopes = null)
    {
        var staffQuery = db.Staff.AsNoTracking()
            .Where(s => s.Status == "active" && s.UserId != Guid.Empty);

        if (departmentId.HasValue)
        {
            staffQuery = staffQuery.Where(s => s.DepartmentId == departmentId.Value);
        }

        var recipients = await staffQuery
            .Select(s => new { s.StaffId, s.UserId, s.Gender })
            .ToListAsync(ct);

        var normRuleGender = (applicableGender ?? "all").Trim().ToLowerInvariant();
        var normContractScopes = string.IsNullOrWhiteSpace(applicableContractScopes)
            ? ContractRules.ScopeAll
            : applicableContractScopes.Trim().ToLowerInvariant();

        Dictionary<Guid, string>? activeScopesByStaff = null;
        if (normContractScopes != ContractRules.ScopeAll && recipients.Count > 0)
        {
            var todayVn = TimeHelper.TodayInVietnam();
            var recStaffIds = recipients.Select(r => r.StaffId).ToList();
            var activeContracts = await db.Contracts.AsNoTracking()
                .Where(c => recStaffIds.Contains(c.StaffId)
                            && c.Status == "active"
                            && c.EffectiveFrom <= todayVn
                            && (c.EffectiveTo == null || c.EffectiveTo >= todayVn))
                .OrderByDescending(c => c.EffectiveFrom)
                .Select(c => new { c.StaffId, c.EmploymentGroup, c.ContractType })
                .ToListAsync(ct);

            activeScopesByStaff = activeContracts
                .GroupBy(c => c.StaffId)
                .ToDictionary(
                    g => g.Key,
                    g => ContractRules.ResolveLeaveContractScope(g.First().EmploymentGroup, g.First().ContractType));
        }

        var targetUserIds = recipients
            .Where(r => (normRuleGender == "all"
                         || (NormalizeStaffGender(r.Gender) is { } g
                             && string.Equals(g, normRuleGender, StringComparison.OrdinalIgnoreCase)))
                        && (activeScopesByStaff is null
                            || (activeScopesByStaff.TryGetValue(r.StaffId, out var sc)
                                && ContractRules.RuleMatchesContractScope(normContractScopes, sc))))
            .Select(r => r.UserId)
            .Distinct()
            .ToList();

        if (targetUserIds.Count == 0) return;

        var now = DateTime.UtcNow;
        var safeTitle = title.Length > 200 ? title[..200] : title;
        var safeBody = body.Length > 950 ? body[..950] : body;

        foreach (var uid in targetUserIds)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = uid,
                SenderService = "LaborPolicy",
                Type = "labor_policy_updated",
                Title = safeTitle,
                Body = safeBody,
                ActionUrl = actionUrl,
                EntityType = entityType,
                EntityId = entityId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = now
            });
        }
    }

    public async Task<EmployeeLaborPolicyOverviewDto> GetEmployeePolicyOverviewAsync(Guid userId, int? year, CancellationToken ct)
    {
        await EnsureSeededAsync(ct);

        var today = TimeHelper.TodayInVietnam();
        var targetYear = year ?? today.Year;
        var recentCutoff = today.AddDays(-30);

        var staff = await db.Staff.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);
        var normGender = NormalizeStaffGender(staff?.Gender);

        StaffLeaveQuotaSummaryDto? quotaSummary = null;
        if (staff is not null)
        {
            quotaSummary = await GetStaffQuotaSummaryAsync(staff.StaffId, targetYear, ct);
        }

        var leaveTypeNames = await db.LeaveTypes.AsNoTracking()
            .ToDictionaryAsync(t => t.Code.ToLowerInvariant(), t => t.Name, ct);

        var allRules = await db.LeavePolicyRules.AsNoTracking()
            .OrderBy(r => r.DisplayOrder)
            .ThenBy(r => r.SubCode)
            .ThenByDescending(r => r.EffectiveFrom)
            .ToListAsync(ct);

        IReadOnlyList<string>? staffScopes = null;
        bool staffInsured = false;
        if (staff is not null)
        {
            (staffScopes, staffInsured) = await ResolveStaffContractEligibilityInRangeAsync(staff.StaffId, today, today, ct);
        }

        bool MatchesStaff(LeavePolicyRule r) =>
            RuleMatchesGenderStrict(r, normGender)
            && (staffScopes is null || staffScopes.All(sc => ContractRules.RuleMatchesStaffContract(r.ApplicableContractScopes, r.PayerType, sc, staffInsured)));

        var visibleRules = allRules
            .Where(r => r.IsActive && r.EffectiveFrom <= today && (r.EffectiveTo == null || r.EffectiveTo >= today) && MatchesStaff(r))
            .GroupBy(r => r.SubCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.EffectiveFrom).First())
            .OrderBy(r => r.DisplayOrder)
            .ThenBy(r => r.Name)
            .Select(r => MapRuleDto(r, leaveTypeNames))
            .ToList();

        var allConfigs = await db.LaborPolicyConfigs.AsNoTracking()
            .OrderBy(c => c.Category)
            .ThenBy(c => c.PolicyKey)
            .ThenByDescending(c => c.EffectiveFrom)
            .ToListAsync(ct);

        var visibleConfigs = allConfigs
            .Where(c => c.IsActive && c.EffectiveFrom <= today && (c.EffectiveTo == null || c.EffectiveTo >= today))
            .GroupBy(c => c.PolicyKey, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.EffectiveFrom).First())
            .Select(MapConfigDto)
            .ToList();

        var holidays = await db.PublicHolidays.AsNoTracking()
            .Where(h => h.IsActive && h.Year == targetYear)
            .OrderBy(h => h.HolidayDate)
            .Select(h => new PublicHolidayDto(h.HolidayId, h.HolidayDate, h.Year, h.Name, h.IsCompensatoryDay, h.Note, h.IsActive))
            .ToListAsync(ct);

        // Build recent/upcoming policy changes (EffectiveFrom >= today - 30 days)
        var recentChanges = new List<PolicyChangeNoticeDto>();

        foreach (var grp in allRules.Where(MatchesStaff).GroupBy(r => r.SubCode, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = grp.OrderByDescending(x => x.EffectiveFrom).ToList();
            var latest = ordered.FirstOrDefault(x => x.IsActive && x.EffectiveTo == null);
            if (latest is null) continue;

            var prev = ordered.FirstOrDefault(x => x.RuleId != latest.RuleId && x.EffectiveFrom < latest.EffectiveFrom);
            bool isRecentOrUpcoming = latest.EffectiveFrom >= recentCutoff;
            if (!isRecentOrUpcoming) continue;

            var summary = prev is not null
                ? BuildLeaveRuleDiffSummary(prev, latest)
                : $"Chế độ mới: {(latest.MaxDaysPerRequest.HasValue ? $"tối đa {latest.MaxDaysPerRequest.Value:0.#} ngày/lần" : "theo quỹ phép")}, hưởng {latest.BenefitRatePercent:0.#}%";

            recentChanges.Add(new PolicyChangeNoticeDto(
                "leave_rule",
                latest.SubCode,
                latest.Name,
                summary,
                latest.EffectiveFrom,
                latest.LegalReference,
                latest.EffectiveFrom > today,
                "leave_rules"));
        }

        foreach (var grp in allConfigs.GroupBy(c => c.PolicyKey, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = grp.OrderByDescending(x => x.EffectiveFrom).ToList();
            var latest = ordered.FirstOrDefault(x => x.IsActive && x.EffectiveTo == null);
            if (latest is null) continue;

            var prev = ordered.FirstOrDefault(x => x.ConfigId != latest.ConfigId && x.EffectiveFrom < latest.EffectiveFrom);
            if (latest.EffectiveFrom < recentCutoff) continue;

            var unitVi = GetUnitLabelVi(latest.Unit);
            var summary = prev is not null && prev.NumericValue != latest.NumericValue
                ? $"{prev.NumericValue:0.##} → {latest.NumericValue:0.##} {unitVi}"
                : $"Áp dụng mức {latest.NumericValue:0.##} {unitVi}";

            recentChanges.Add(new PolicyChangeNoticeDto(
                "config",
                latest.PolicyKey,
                latest.DisplayName,
                summary,
                latest.EffectiveFrom,
                latest.LegalReference,
                latest.EffectiveFrom > today,
                latest.Category == "annual_quota" ? "annual_quota" : "overtime_bhxh"));
        }

        var sortedChanges = recentChanges
            .OrderByDescending(c => c.EffectiveFrom)
            .ThenBy(c => c.Title)
            .Take(12)
            .ToList();

        return new EmployeeLaborPolicyOverviewDto(
            targetYear,
            quotaSummary,
            visibleRules,
            visibleConfigs,
            holidays,
            sortedChanges);
    }
}
