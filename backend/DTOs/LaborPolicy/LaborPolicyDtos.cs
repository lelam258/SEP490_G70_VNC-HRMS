namespace Vnc.HRMS.DTOs.LaborPolicy;

public sealed record LeavePolicyRuleDto(
    Guid RuleId,
    string LeaveTypeCode,
    string LeaveTypeName,
    string SubCode,
    string Name,
    string? Description,
    string PayerType,
    decimal BenefitRatePercent,
    decimal? MaxDaysPerRequest,
    decimal? MaxDaysPerYear,
    string ApplicableGender,
    string ApplicableContractScopes,
    string CountingMode,
    bool AllowHalfDay,
    bool RequireAttachment,
    int? ClaimWindowDays,
    int AllowRetroactiveDays,
    string? EventDateLabel,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string? LegalReference,
    int DisplayOrder,
    bool IsActive);

public sealed record SaveLeavePolicyRuleRequest(
    string LeaveTypeCode,
    string SubCode,
    string Name,
    string? Description,
    string PayerType,
    decimal BenefitRatePercent,
    decimal? MaxDaysPerRequest,
    decimal? MaxDaysPerYear,
    string? ApplicableGender,
    string? ApplicableContractScopes,
    string CountingMode,
    bool AllowHalfDay,
    bool RequireAttachment,
    int? ClaimWindowDays,
    int AllowRetroactiveDays,
    string? EventDateLabel,
    DateOnly EffectiveFrom,
    string? LegalReference,
    int DisplayOrder = 0,
    bool IsActive = true,
    bool IsCreate = false,
    bool NotifyEmployees = false);

public sealed record ToggleLeaveRuleStatusRequest(bool IsActive);

public sealed record LaborPolicyConfigDto(
    Guid ConfigId,
    string Category,
    string PolicyKey,
    string DisplayName,
    string? Description,
    decimal NumericValue,
    string Unit,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string? LegalReference,
    bool IsActive);

public sealed record SaveLaborPolicyConfigRequest(
    string Category,
    string PolicyKey,
    string DisplayName,
    string? Description,
    decimal NumericValue,
    string Unit,
    DateOnly EffectiveFrom,
    string? LegalReference,
    bool NotifyEmployees = false);

public sealed record PublicHolidayDto(
    Guid HolidayId,
    DateOnly HolidayDate,
    int Year,
    string Name,
    bool IsCompensatoryDay,
    string? Note,
    bool IsActive);

public sealed record SavePublicHolidayRequest(
    DateOnly HolidayDate,
    string Name,
    bool IsCompensatoryDay,
    string? Note,
    bool NotifyEmployees = false);

public sealed record DepartmentHazardDto(
    Guid DepartmentId,
    string DeptCode,
    string Name,
    string HazardLevel,
    string Status);

public sealed record UpdateDepartmentHazardRequest(string HazardLevel, bool NotifyEmployees = false);

public sealed record StaffLeaveQuotaSummaryDto(
    Guid StaffId,
    string StaffCode,
    string FullName,
    string? DepartmentName,
    int Year,
    string HazardLevel,
    decimal BaseAnnualDays,
    decimal ProratedBaseDays,
    int SeniorityYears,
    decimal SeniorityBonusDays,
    decimal CarryOverDays,
    decimal ManualAdjustmentDays,
    decimal TotalEntitlementDays,
    decimal UsedApprovedDays,
    decimal PendingDays,
    decimal RemainingDays,
    decimal MonthlyOvertimeHours,
    decimal MonthlyOvertimeCapHours,
    decimal YearlyOvertimeHours,
    decimal YearlyOvertimeCapHours,
    string? ContractScope = null,
    bool IsAnnualLeaveEligible = true,
    string? IneligibleReason = null);

public sealed record ConflictingShiftItemDto(
    DateOnly Date,
    string ShiftName,
    string FacilityName);

public sealed record ConflictingProcedureItemDto(
    string SlipNumber,
    DateOnly ProcedureDate,
    string ServiceName,
    string Role);

public sealed record LeaveConflictPreviewDto(
    decimal CalculatedDays,
    string CountingMode,
    int ExcludedSundays,
    IReadOnlyList<string> ExcludedHolidays,
    string PayerType,
    decimal BenefitRatePercent,
    bool RequireAttachment,
    bool QuotaExceeded,
    string? QuotaWarning,
    IReadOnlyList<ConflictingShiftItemDto> ConflictingShifts,
    IReadOnlyList<ConflictingProcedureItemDto> ConflictingProcedures,
    bool IncludesUnpaidInternship,
    string? ContractScope = null);

public sealed record StaffLeaveLedgerRowDto(
    Guid StaffId,
    string StaffCode,
    string FullName,
    string? DepartmentName,
    string DepartmentHazardLevel,
    int Year,
    string? HazardLevelOverride,
    string EffectiveHazardLevel,
    decimal CarryOverDays,
    decimal ManualAdjustmentDays,
    decimal TotalEntitlementDays,
    decimal UsedApprovedDays,
    decimal PendingDays,
    decimal RemainingDays,
    string? Note,
    string? ContractScope = null,
    bool IsAnnualLeaveEligible = true);

public sealed record SaveStaffLeaveLedgerRequest(
    int Year,
    string? HazardLevelOverride,
    decimal CarryOverDays,
    decimal ManualAdjustmentDays,
    string? Note);

public sealed record LaborPolicyDashboardDto(
    IReadOnlyList<LeavePolicyRuleDto> ActiveLeaveRules,
    IReadOnlyList<LeavePolicyRuleDto> HistoricalLeaveRules,
    IReadOnlyList<LaborPolicyConfigDto> ActiveConfigs,
    IReadOnlyList<LaborPolicyConfigDto> HistoricalConfigs,
    IReadOnlyList<PublicHolidayDto> Holidays,
    IReadOnlyList<DepartmentHazardDto> Departments);

public sealed record PolicyChangeNoticeDto(
    string ItemType,
    string Key,
    string Title,
    string Summary,
    DateOnly EffectiveFrom,
    string? LegalReference,
    bool IsUpcoming,
    string TargetTab);

public sealed record EmployeeLaborPolicyOverviewDto(
    int Year,
    StaffLeaveQuotaSummaryDto? QuotaSummary,
    IReadOnlyList<LeavePolicyRuleDto> LeaveRules,
    IReadOnlyList<LaborPolicyConfigDto> Configs,
    IReadOnlyList<PublicHolidayDto> Holidays,
    IReadOnlyList<PolicyChangeNoticeDto> RecentChanges);
