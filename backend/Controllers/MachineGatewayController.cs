using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Security;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Route("api/machine-gateway")]
public sealed class MachineGatewayController(
    IMachineGatewayService gatewayService,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    private string GetMachineKey()
        => Request.Headers["X-Machine-Key"].ToString();

    [HttpGet("simulator-dashboard")]
    [Authorize]
    public Task<SimulatorDashboardResponseDto> GetSimulatorDashboard(
        [FromQuery] Guid? facilityId = null,
        [FromQuery] Guid? departmentId = null,
        CancellationToken ct = default)
    {
        var includeApiKey = User.IsInRole(AccountRoles.Administrator) || hostEnvironment.IsDevelopment();
        return gatewayService.GetSimulatorDashboardAsync(facilityId, departmentId, includeApiKey, ct);
    }

    [HttpPost("pre-check")]
    public Task<MachinePreCheckResultDto> PreCheck(
        [FromBody] MachinePreCheckRequest? request,
        CancellationToken ct)
        => gatewayService.PreCheckAsync(GetMachineKey(), request ?? new MachinePreCheckRequest(), ct);

    [HttpPost("sessions/bind")]
    public Task<ProcedureExecutionSessionSyncDto> BindSlip(
        [FromBody] MachineBindSlipRequest request,
        CancellationToken ct)
        => gatewayService.BindSlipAsync(GetMachineKey(), request, ct);

    [HttpPost("sessions/start")]
    public Task<ProcedureExecutionSessionSyncDto> StartSession(
        [FromBody] MachineStartSessionRequest request,
        CancellationToken ct)
        => gatewayService.StartSessionAsync(GetMachineKey(), request, ct);

    [HttpPost("sessions/pause")]
    public Task<ProcedureExecutionSessionSyncDto> PauseSession(
        [FromBody] MachineSessionActionRequest request,
        CancellationToken ct)
        => gatewayService.PauseSessionAsync(GetMachineKey(), request, ct);

    [HttpPost("sessions/resume")]
    public Task<ProcedureExecutionSessionSyncDto> ResumeSession(
        [FromBody] MachineSessionActionRequest request,
        CancellationToken ct)
        => gatewayService.ResumeSessionAsync(GetMachineKey(), request, ct);

    [HttpPost("sessions/time-scale")]
    public Task<ProcedureExecutionSessionSyncDto> ChangeTimeScale(
        [FromBody] MachineChangeTimeScaleRequest request,
        CancellationToken ct)
        => gatewayService.ChangeTimeScaleAsync(GetMachineKey(), request, ct);

    [HttpPost("sessions/heartbeat")]
    public Task<ProcedureExecutionSessionSyncDto?> Heartbeat(
        [FromBody] MachineHeartbeatRequest? request,
        CancellationToken ct)
        => gatewayService.HeartbeatAsync(GetMachineKey(), request ?? new MachineHeartbeatRequest(), ct);

    [HttpPost("sessions/complete")]
    public Task<ProcedureExecutionSessionSyncDto> CompleteSession(
        [FromBody] MachineCompleteSessionRequest request,
        CancellationToken ct)
        => gatewayService.CompleteSessionAsync(GetMachineKey(), request, ct);

    [HttpPost("sessions/abort")]
    public Task<ProcedureExecutionSessionSyncDto> AbortSession(
        [FromBody] MachineAbortSessionRequest request,
        CancellationToken ct)
        => gatewayService.AbortSessionAsync(GetMachineKey(), request, ct);
}
