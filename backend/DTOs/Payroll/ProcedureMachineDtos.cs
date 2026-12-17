using System.ComponentModel.DataAnnotations;

namespace Vnc.HRMS.DTOs.Payroll;

public sealed record MachineTelemetryFieldDto(
    string Key,
    string Label,
    string Unit,
    decimal? Min = null,
    decimal? Max = null);

public sealed record ProcedureExecutionSessionSyncDto(
    Guid SessionId,
    Guid SlipId,
    string SlipNumber,
    Guid ServiceId,
    string ServiceName,
    Guid MachineId,
    string MachineCode,
    string MachineName,
    string? RoomName,
    Guid? OperatorStaffId,
    string? OperatorStaffCode,
    string? OperatorStaffName,
    string SlipStatus,
    string SessionStatus, // "ready" | "running" | "paused" | "machine_completed" | "aborted"
    DateTime? StartedAt,
    DateTime? SegmentStartedAtUtc,
    DateTime? PausedAt,
    DateTime? EndedAt,
    DateTime ServerNowUtc,
    int AccumulatedSimulatedSeconds,
    int CurrentElapsedSimulatedSeconds,
    int? ActualDurationMinutes,
    string? ActualStartTimeText,
    string? ActualEndTimeText,
    int? PlannedDurationMinutes,
    bool IsSimulated,
    int TimeScale,
    string? TelemetrySummaryJson,
    string? AbortReason,
    DateTime? LastHeartbeatAt,
    string EventType = "sync",
    string? EventMessage = null);

public sealed record ProcedureMachineListItemDto(
    Guid MachineId,
    string MachineCode,
    string MachineName,
    string MachineType,
    string? Model,
    string? SerialNumber,
    Guid? FacilityId,
    string? FacilityName,
    Guid? DepartmentId,
    string? DepartmentName,
    string? RoomName,
    DateOnly? CalibrationExpiryDate,
    bool IsCalibrationExpired,
    string Status,
    string RuntimeState, // "idle" | "ready" | "running" | "paused" | "maintenance" | "retired"
    bool IsOnline,
    DateTime? LastHeartbeatAt,
    IReadOnlyList<Guid> SupportedServiceIds,
    IReadOnlyList<string> SupportedServiceNames,
    IReadOnlyList<MachineTelemetryFieldDto> TelemetryFields,
    ProcedureExecutionSessionSyncDto? ActiveSession = null,
    string? MachineApiKey = null);

public sealed record SaveProcedureMachineRequest(
    [Required, StringLength(30)] string Code,
    [Required, StringLength(150)] string Name,
    [StringLength(50)] string? MachineType,
    [StringLength(100)] string? Model,
    [StringLength(100)] string? SerialNumber,
    Guid? FacilityId,
    Guid? DepartmentId,
    [StringLength(100)] string? RoomName,
    DateOnly? CalibrationExpiryDate,
    string? Status,
    IReadOnlyList<Guid>? SupportedServiceIds,
    IReadOnlyList<MachineTelemetryFieldDto>? TelemetryFields);

public sealed record ProcedureMachineStatusRequest(string Status);

public sealed record MachineBookingSlotDto(
    Guid SlipId,
    string SlipNumber,
    string ServiceName,
    string StartTime,
    string EndTime,
    string Status);

public sealed record ProcedureMachineAvailabilityDto(
    Guid MachineId,
    string MachineCode,
    string MachineName,
    string MachineType,
    string? RoomName,
    Guid? FacilityId,
    string? FacilityName,
    Guid? DepartmentId,
    string? DepartmentName,
    string Status,
    bool IsCalibrationExpired,
    bool SupportsService,
    bool IsBusyInRequestedTime,
    string? BusyReason,
    IReadOnlyList<MachineBookingSlotDto> BookingsToday);

// --- Gateway / Simulator DTOs ---

public sealed record MachinePreCheckRequest(Guid? SlipId = null);

public sealed record MachinePreCheckCheckItemDto(
    string Code,
    string Label,
    bool Passed,
    string Detail);

public sealed record MachinePreCheckResultDto(
    Guid MachineId,
    string MachineCode,
    string MachineName,
    bool AllPassed,
    IReadOnlyList<MachinePreCheckCheckItemDto> Checks);

public sealed record MachineBindSlipRequest(
    Guid SlipId,
    int TimeScale = 1,
    bool IsSimulated = true);

public sealed record MachineStartSessionRequest(
    Guid SessionId,
    [Required, StringLength(30)] string OperatorStaffCode,
    int? TimeScale = null);

public sealed record MachineSessionActionRequest(Guid SessionId);

public sealed record MachineChangeTimeScaleRequest(
    Guid SessionId,
    int TimeScale);

public sealed record MachineHeartbeatRequest(
    Guid? SessionId = null,
    string? TelemetryJson = null);

public sealed record MachineCompleteSessionRequest(
    Guid SessionId,
    string? TelemetrySummaryJson = null);

public sealed record MachineAbortSessionRequest(
    Guid SessionId,
    [Required, StringLength(500)] string Reason);

public sealed record SimulatorQueuedSlipDto(
    Guid SlipId,
    string SlipNumber,
    DateOnly ProcedureDate,
    string? PatientCode,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string ExecutionMode,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? FacilityId,
    string? FacilityName,
    Guid? AssignedMachineId,
    string? StartTime,
    string? EndTime,
    decimal? DurationHours,
    string? IndicatingStaffName,
    string? PerformingStaffCode,
    string? PerformingStaffName,
    IReadOnlyList<SimulatorSlipStaffDto> Crew,
    string Status);

public sealed record SimulatorSlipStaffDto(
    Guid StaffId,
    string StaffCode,
    string FullName,
    string Role);

public sealed record SimulatorDashboardResponseDto(
    DateTime ServerNowUtc,
    IReadOnlyList<ProcedureLookupFacilityDto> Facilities,
    IReadOnlyList<ProcedureLookupDepartmentDto> Departments,
    IReadOnlyList<ProcedureMachineListItemDto> Machines,
    IReadOnlyList<SimulatorQueuedSlipDto> VerifiedQueue);
