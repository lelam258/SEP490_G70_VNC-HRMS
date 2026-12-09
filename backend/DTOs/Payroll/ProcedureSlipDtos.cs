namespace Vnc.HRMS.DTOs.Payroll;

public sealed record ProcedureSlipListFilter(
    string? PeriodType = null,
    int? Year = null,
    int? Month = null,
    int? Quarter = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    Guid? DepartmentId = null,
    Guid? ServiceId = null,
    Guid? StaffId = null,
    string? Status = null,
    bool? IsAfterHours = null,
    string? Q = null,
    string? Scope = null,
    int Page = 1,
    int PageSize = 25);

public sealed record ProcedureAssignmentDto(
    Guid AssignmentId,
    Guid SlipId,
    Guid StaffId,
    string StaffCode,
    string StaffName,
    string? DepartmentName,
    string? PositionName,
    string Role,
    Guid? RuleId,
    string RuleSource,
    string? ValueType,
    decimal? RuleValue,
    decimal CommissionAmount,
    Guid? PayslipId,
    string Status);

public sealed record ProcedureSlipListItemDto(
    Guid SlipId,
    string SlipNumber,
    DateOnly ProcedureDate,
    string? PatientCode,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string? ServiceCategory,
    Guid? DepartmentId,
    string? DepartmentCode,
    string? DepartmentName,
    decimal ChargedAmount,
    decimal DirectCost,
    decimal NetRevenue,
    bool IsAfterHours,
    decimal? DurationHours,
    Guid? IndicatingStaffId,
    string? IndicatingStaffCode,
    string? IndicatingStaffName,
    Guid? PerformingStaffId,
    string? PerformingStaffCode,
    string? PerformingStaffName,
    int ParticipantCount,
    decimal TotalCommissionAmount,
    string Status,
    Guid? RecordedBy,
    string? RecordedByName,
    Guid? HrCheckedBy,
    string? HrCheckedByName,
    DateTime? HrCheckedAt,
    Guid? VerifiedBy,
    string? VerifiedByName,
    DateTime? VerifiedAt,
    string? RejectedReason,
    DateTime? CreatedAt,
    bool IsPeriodLocked,
    string? StartTime = null,
    string? EndTime = null,
    Guid? FacilityId = null,
    string? FacilityName = null,
    Guid? CompletedBy = null,
    string? CompletedByName = null,
    DateTime? CompletedAt = null,
    string? CompleteNote = null,
    bool CanStart = false,
    bool CanComplete = false,
    bool CanCancel = false,
    Guid? StartedBy = null,
    string? StartedByName = null,
    DateTime? StartedAt = null);

public sealed record ProcedureSlipAuditItemDto(
    Guid LogId,
    string Action,
    string? Username,
    string? ActorFullName,
    string? Detail,
    DateTime? CreatedAt);

public sealed record ProcedureSlipDetailDto(
    Guid SlipId,
    string SlipNumber,
    DateOnly ProcedureDate,
    string? PatientCode,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string? ServiceCategory,
    decimal? ServiceBasePrice,
    Guid? DepartmentId,
    string? DepartmentCode,
    string? DepartmentName,
    decimal ChargedAmount,
    decimal DirectCost,
    decimal NetRevenue,
    bool IsAfterHours,
    decimal? DurationHours,
    Guid? IndicatingStaffId,
    string? IndicatingStaffCode,
    string? IndicatingStaffName,
    Guid? PerformingStaffId,
    string? PerformingStaffCode,
    string? PerformingStaffName,
    int ParticipantCount,
    decimal TotalCommissionAmount,
    string Status,
    Guid? RecordedBy,
    string? RecordedByName,
    Guid? HrCheckedBy,
    string? HrCheckedByName,
    DateTime? HrCheckedAt,
    string? HrCheckNote,
    Guid? VerifiedBy,
    string? VerifiedByName,
    DateTime? VerifiedAt,
    string? VerifyNote,
    string? RejectedReason,
    DateTime? CreatedAt,
    bool IsPeriodLocked,
    bool CanEdit,
    bool CanHrCheck,
    bool CanAccountantVerify,
    bool CanComplete,
    bool CanCancel,
    IReadOnlyList<ProcedureAssignmentDto> Assignments,
    IReadOnlyList<ProcedureSlipAuditItemDto> AuditHistory,
    string? StartTime = null,
    string? EndTime = null,
    Guid? FacilityId = null,
    string? FacilityName = null,
    Guid? CompletedBy = null,
    string? CompletedByName = null,
    DateTime? CompletedAt = null,
    string? CompleteNote = null,
    bool CanStart = false,
    Guid? StartedBy = null,
    string? StartedByName = null,
    DateTime? StartedAt = null,
    Guid? AssignedMachineId = null,
    string? AssignedMachineCode = null,
    string? AssignedMachineName = null,
    string? AssignedMachineRoomName = null,
    string ServiceExecutionMode = "manual",
    ProcedureExecutionSessionSyncDto? ActiveOrLatestSession = null);

public sealed record ProcedureDepartmentSummaryDto(
    Guid? DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int TotalSlips,
    int PendingCount,
    int HrCheckedCount,
    int VerifiedCount,
    int RejectedCount,
    decimal TotalChargedAmount,
    decimal TotalDirectCost,
    decimal TotalNetRevenue,
    decimal TotalCommissionAmount,
    decimal VerifiedCommissionAmount);

public sealed record ProcedurePeriodBreakdownDto(
    string PeriodKey,
    string PeriodLabel,
    int TotalSlips,
    int PendingCount,
    int HrCheckedCount,
    int VerifiedCount,
    int RejectedCount,
    decimal TotalChargedAmount,
    decimal TotalDirectCost,
    decimal TotalCommissionAmount,
    decimal VerifiedCommissionAmount);

public sealed record ProcedureSlipListResponseDto(
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<ProcedureSlipListItemDto> Items,
    int AllCount,
    int PendingCount,
    int HrCheckedCount,
    int VerifiedCount,
    int RejectedCount,
    decimal TotalChargedAmount,
    decimal TotalDirectCost,
    decimal TotalNetRevenue,
    decimal TotalCommissionAmount,
    decimal VerifiedCommissionAmount,
    IReadOnlyList<ProcedureDepartmentSummaryDto> ByDepartment,
    IReadOnlyList<ProcedurePeriodBreakdownDto> ByPeriod);

public sealed record SaveProcedureAssignmentInput(
    Guid StaffId,
    string Role,
    decimal? CustomCommissionAmount = null);

public sealed record SaveProcedureSlipRequest(
    Guid ServiceId,
    Guid? DepartmentId,
    string? SlipNumber,
    DateOnly ProcedureDate,
    string? PatientCode,
    decimal ChargedAmount,
    decimal DirectCost,
    bool IsAfterHours,
    decimal? DurationHours,
    Guid? IndicatingStaffId,
    IReadOnlyList<SaveProcedureAssignmentInput> Assignments,
    string? StartTime = null,
    string? EndTime = null,
    Guid? FacilityId = null,
    Guid? AssignedMachineId = null);

public sealed record StaffProcedureBookingDto(
    Guid SlipId,
    string SlipNumber,
    string ServiceName,
    string StartTime,
    string EndTime,
    string TimeRangeLabel,
    string Status = "pending",
    string? PlannedTimeRangeLabel = null);

public sealed record ProcedureStaffAvailabilityDto(
    Guid StaffId,
    string StaffCode,
    string FullName,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? PositionId,
    string? PositionName,
    bool IsWorkingToday,
    bool IsOnLeave,
    IReadOnlyList<string> ShiftsToday,
    string? OffReason,
    bool IsBusyInRequestedTime,
    string? BusyReason,
    IReadOnlyList<StaffProcedureBookingDto> BookingsToday,
    IReadOnlyList<string>? FreeTimeRangesUntil17h = null);

public sealed record ReviewProcedureSlipRequest(
    string Decision,
    string? Reason = null,
    string? Note = null);

public sealed record StartProcedureSlipRequest(
    string? Note = null);

public sealed record CompleteProcedureSlipRequest(
    string? Note = null,
    decimal? ActualDurationHours = null,
    int? ActualDurationMinutes = null,
    string? ActualStartTime = null,
    string? ActualEndTime = null);

public sealed record CancelProcedureSlipRequest(
    string Reason);

public sealed record PreviewProcedureCommissionRequest(
    Guid ServiceId,
    DateOnly ProcedureDate,
    decimal ChargedAmount,
    decimal DirectCost,
    bool IsAfterHours,
    decimal? DurationHours,
    IReadOnlyList<SaveProcedureAssignmentInput> Assignments);

public sealed record PreviewAssignmentCommissionDto(
    Guid StaffId,
    string StaffCode,
    string StaffName,
    string? PositionName,
    string Role,
    Guid? RuleId,
    string RuleSource,
    string? ValueType,
    decimal? RuleValue,
    decimal CommissionAmount);

public sealed record ProcedureLookupStaffDto(
    Guid StaffId,
    string StaffCode,
    string FullName,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? PositionId,
    string? PositionName);

public sealed record ProcedureLookupFacilityDto(
    Guid FacilityId,
    string Name,
    string Status);

public sealed record ProcedureLookupDepartmentDto(
    Guid DepartmentId,
    string DeptCode,
    string Name,
    IReadOnlyList<Guid>? FacilityIds = null,
    string? FacilityLabel = null);

public sealed record ProcedureLookupsDto(
    IReadOnlyList<ProcedureServiceOptionDto> Services,
    IReadOnlyList<ProcedureLookupDepartmentDto> Departments,
    IReadOnlyList<ProcedureLookupStaffDto> Staff,
    Guid? CurrentUserStaffId = null,
    string? CurrentUserStaffCode = null,
    string? CurrentUserFullName = null,
    Guid? CurrentUserDepartmentId = null,
    IReadOnlyList<ProcedureLookupFacilityDto>? Facilities = null);

public sealed record CalculateMonthlyCommissionRequest(
    string PayMonth,
    Guid? DepartmentId = null);

public sealed record NoRuleWarningItemDto(
    string SlipNumber,
    string StaffCode,
    string StaffName,
    string ServiceName,
    string Role);

public sealed record StaffMonthlyCommissionItemDto(
    Guid StaffId,
    string StaffCode,
    string StaffName,
    Guid? DepartmentId,
    string? DepartmentName,
    int VerifiedSlipCount,
    int AssignmentCount,
    decimal TotalCommissionAmount,
    Guid? PayslipId,
    bool LinkedToPayslip,
    int NoRuleCount = 0);

public sealed record CalculateMonthlyCommissionResultDto(
    string PayMonth,
    int VerifiedSlipCount,
    int AssignmentCount,
    int StaffCount,
    decimal TotalChargedAmount,
    decimal TotalCommissionCalculated,
    int UpdatedPayslipCount,
    IReadOnlyList<StaffMonthlyCommissionItemDto> StaffSummaries,
    int ExcludedUncompletedCount = 0,
    IReadOnlyList<string>? ExcludedSlipNumbers = null,
    int NoRuleAssignmentCount = 0,
    IReadOnlyList<NoRuleWarningItemDto>? NoRuleWarnings = null);

public sealed record GetCommissionResultsFilter(
    string PayMonth,
    Guid? DepartmentId = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20);

public sealed record CommissionResultsSummaryDto(
    int TotalSlips,
    int TotalStaff,
    decimal TotalChargedAmount,
    decimal TotalCommissionAmount,
    int LinkedPayslipCount,
    bool IsPayrollLocked,
    int ExcludedUncompletedCount = 0,
    IReadOnlyList<string>? ExcludedSlipNumbers = null,
    int NoRuleAssignmentCount = 0,
    IReadOnlyList<NoRuleWarningItemDto>? NoRuleWarnings = null,
    bool IsStale = false,
    string? StaleReason = null);

public sealed record DepartmentCommissionBreakdownDto(
    Guid? DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int CompletedSlipCount,
    int StaffCount,
    decimal TotalChargedAmount,
    decimal TotalDirectCost,
    decimal TotalNetRevenue,
    decimal TotalCommissionAmount,
    decimal CommissionRatePercent);

public sealed record CommissionResultsResponseDto(
    string PayMonth,
    CommissionResultsSummaryDto Summary,
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<StaffMonthlyCommissionItemDto> Items,
    IReadOnlyList<DepartmentCommissionBreakdownDto>? DepartmentBreakdown = null);

public sealed record CommissionExportDetailRowDto(
    string SlipNumber,
    DateOnly ProcedureDate,
    string DepartmentName,
    string? PatientCode,
    string ServiceCode,
    string ServiceName,
    string StaffCode,
    string StaffName,
    string Role,
    bool IsAfterHours,
    decimal ChargedAmount,
    decimal DirectCost,
    decimal CommissionAmount);

public sealed record StaffProcedureCommissionDetailItemDto(
    Guid SlipId,
    string SlipNumber,
    DateOnly ProcedureDate,
    string? PatientCode,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string Role,
    decimal ChargedAmount,
    decimal DirectCost,
    bool IsAfterHours,
    decimal CommissionAmount,
    Guid? RuleId,
    string? RuleSource,
    string Status,
    DateTime? VerifiedAt);

public sealed record StaffCommissionDetailResponseDto(
    Guid StaffId,
    string StaffCode,
    string StaffName,
    Guid? DepartmentId,
    string? DepartmentName,
    string PayMonth,
    int TotalSlips,
    decimal TotalCommissionAmount,
    Guid? PayslipId,
    bool LinkedToPayslip,
    IReadOnlyList<StaffProcedureCommissionDetailItemDto> Procedures);
