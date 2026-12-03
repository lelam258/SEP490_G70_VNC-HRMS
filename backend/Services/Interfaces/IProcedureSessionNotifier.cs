using Vnc.HRMS.DTOs.Payroll;

namespace Vnc.HRMS.Services.Interfaces;

public interface IProcedureSessionNotifier
{
    Task BroadcastSessionUpdateAsync(ProcedureExecutionSessionSyncDto payload, CancellationToken ct = default);
    Task BroadcastSlipChangedAsync(Guid slipId, string status, string? message = null, CancellationToken ct = default);
}
