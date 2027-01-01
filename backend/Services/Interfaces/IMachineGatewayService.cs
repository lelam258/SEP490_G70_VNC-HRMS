using Vnc.HRMS.DTOs.Payroll;

namespace Vnc.HRMS.Services.Interfaces;

public interface IMachineGatewayService
{
    Task<SimulatorDashboardResponseDto> GetSimulatorDashboardAsync(
        Guid? facilityId,
        Guid? departmentId,
        bool includeApiKey = false,
        CancellationToken ct = default);

    Task<MachinePreCheckResultDto> PreCheckAsync(
        string machineApiKey,
        MachinePreCheckRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto> BindSlipAsync(
        string machineApiKey,
        MachineBindSlipRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto> StartSessionAsync(
        string machineApiKey,
        MachineStartSessionRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto> PauseSessionAsync(
        string machineApiKey,
        MachineSessionActionRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto> ResumeSessionAsync(
        string machineApiKey,
        MachineSessionActionRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto> ChangeTimeScaleAsync(
        string machineApiKey,
        MachineChangeTimeScaleRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto?> HeartbeatAsync(
        string machineApiKey,
        MachineHeartbeatRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto> CompleteSessionAsync(
        string machineApiKey,
        MachineCompleteSessionRequest request,
        CancellationToken ct);

    Task<ProcedureExecutionSessionSyncDto> AbortSessionAsync(
        string machineApiKey,
        MachineAbortSessionRequest request,
        CancellationToken ct);
}
