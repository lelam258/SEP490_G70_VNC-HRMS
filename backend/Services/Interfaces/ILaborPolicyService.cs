using Vnc.HRMS.DTOs.LaborPolicy;

namespace Vnc.HRMS.Services.Interfaces;

public interface ILaborPolicyService
{
    Task EnsureSeededAsync(CancellationToken ct);
    Task<LaborPolicyDashboardDto> GetDashboardAsync(int? year, CancellationToken ct);
    Task<EmployeeLaborPolicyOverviewDto> GetEmployeePolicyOverviewAsync(Guid userId, int? year, CancellationToken ct);
    Task<IReadOnlyList<LeavePolicyRuleDto>> GetApplicableLeaveRulesAsync(
        DateOnly asOfDate,
        string? staffGender,
        CancellationToken ct,
        Guid? staffId = null);
    Task<IReadOnlyList<string>> ResolveStaffContractScopesInRangeAsync(
        Guid staffId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct);
    Task<(IReadOnlyList<string> Scopes, bool IsInsuranceEligible)> ResolveStaffContractEligibilityInRangeAsync(
        Guid staffId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct);
    Task<IReadOnlyList<StaffLeaveLedgerRowDto>> ListStaffLedgersAsync(int year, string? search, CancellationToken ct);
    Task<StaffLeaveLedgerRowDto> SaveStaffLedgerAsync(Guid actorUserId, Guid staffId, SaveStaffLeaveLedgerRequest request, CancellationToken ct);
    Task<string?> GetPregnancyOrInfantProtectionReasonAsync(Guid staffId, DateOnly workDate, CancellationToken ct);
    Task<bool> HasInfantUnder12MonthsAsync(Guid staffId, DateOnly workDate, CancellationToken ct);
    Task<string?> GetArticle137HourReductionTagAsync(Guid staffId, DateOnly workDate, CancellationToken ct);
    Task<(decimal AvailableDays, int ConfirmedDutyCount, decimal UsedCompDays)> GetCompensatoryBalanceAsync(
        Guid staffId,
        DateOnly asOfDate,
        Guid? excludeRequestId,
        CancellationToken ct);
    Task<decimal?> ResolveEffectiveMaxDaysPerYearAsync(Guid staffId, string subCode, decimal? ruleBaseMaxPerYear, int year, CancellationToken ct);
    Task<LeavePolicyRuleDto> SaveLeaveRuleVersionAsync(Guid actorUserId, SaveLeavePolicyRuleRequest request, CancellationToken ct);
    Task ToggleLeaveRuleActiveAsync(Guid actorUserId, Guid ruleId, bool isActive, CancellationToken ct);
    Task<LaborPolicyConfigDto> SaveConfigVersionAsync(Guid actorUserId, SaveLaborPolicyConfigRequest request, CancellationToken ct);
    Task UpdateDepartmentHazardLevelAsync(Guid actorUserId, Guid departmentId, string hazardLevel, bool notifyEmployees, CancellationToken ct);
    Task<PublicHolidayDto> AddHolidayAsync(Guid actorUserId, SavePublicHolidayRequest request, CancellationToken ct);
    Task DeleteHolidayAsync(Guid actorUserId, Guid holidayId, CancellationToken ct);
    Task<IReadOnlyList<PublicHolidayDto>> SeedStandardHolidaysAsync(Guid actorUserId, int year, CancellationToken ct);
    Task<StaffLeaveQuotaSummaryDto> GetStaffQuotaSummaryAsync(Guid staffId, int year, CancellationToken ct);
    Task<Dictionary<Guid, StaffLeaveQuotaSummaryDto>> GetStaffQuotaSummariesBatchAsync(
        IReadOnlyCollection<Guid> staffIds,
        int year,
        CancellationToken ct);
    Task<LeaveConflictPreviewDto> PreviewLeaveImpactAsync(
        Guid staffId,
        string leaveTypeCode,
        Guid? policyRuleId,
        DateOnly startDate,
        DateOnly endDate,
        string? halfDaySession,
        DateOnly? eventDate,
        Guid? excludeRequestId,
        CancellationToken ct);
    Task<decimal> GetConfigValueAsync(string policyKey, DateOnly asOfDate, decimal defaultValue, CancellationToken ct);
    Task<IReadOnlySet<DateOnly>> GetHolidayDatesInRangeAsync(DateOnly startDate, DateOnly endDate, CancellationToken ct);
}
