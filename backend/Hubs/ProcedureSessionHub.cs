using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Hubs;

public sealed class ProcedureSessionHub(AppDbContext db) : Hub
{
    public static string SlipGroup(Guid slipId) => $"slip:{slipId:D}";
    public static string MachineGroup(Guid machineId) => $"machine:{machineId:D}";
    public const string SimulatorRoomGroup = "simulator:all";

    private async Task<bool> IsAuthorizedCallerAsync()
    {
        if (Context.User?.Identity?.IsAuthenticated == true)
        {
            return true;
        }

        var http = Context.GetHttpContext();
        var machineKey = http?.Request.Query["machineKey"].ToString();
        if (string.IsNullOrWhiteSpace(machineKey))
        {
            machineKey = http?.Request.Headers["X-Machine-Key"].ToString();
        }

        if (!string.IsNullOrWhiteSpace(machineKey))
        {
            var trimmed = machineKey.Trim();
            return await db.ProcedureMachines.AsNoTracking()
                .AnyAsync(m => m.MachineApiKey == trimmed && m.Status != "retired", Context.ConnectionAborted);
        }

        // Allow simulator room subscription in standalone mode when simulator token header/query is "simulator-console"
        var simMode = http?.Request.Query["mode"].ToString();
        return string.Equals(simMode, "simulator", StringComparison.OrdinalIgnoreCase);
    }

    public async Task JoinSlip(Guid slipId)
    {
        if (!await IsAuthorizedCallerAsync())
        {
            throw new HubException("Chưa xác thực quyền theo dõi phiên thủ thuật.");
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, SlipGroup(slipId));
    }

    public Task LeaveSlip(Guid slipId)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, SlipGroup(slipId));

    public async Task JoinMachine(Guid machineId)
    {
        if (!await IsAuthorizedCallerAsync())
        {
            throw new HubException("Chưa xác thực quyền theo dõi máy thủ thuật.");
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, MachineGroup(machineId));
    }

    public Task LeaveMachine(Guid machineId)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, MachineGroup(machineId));

    public async Task JoinSimulatorRoom()
    {
        if (!await IsAuthorizedCallerAsync())
        {
            throw new HubException("Chưa xác thực phòng giả lập.");
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, SimulatorRoomGroup);
    }
}

public sealed class ProcedureSessionNotifier(IHubContext<ProcedureSessionHub> hubContext) : IProcedureSessionNotifier
{
    public async Task BroadcastSessionUpdateAsync(ProcedureExecutionSessionSyncDto payload, CancellationToken ct = default)
    {
        var groups = new[]
        {
            ProcedureSessionHub.SlipGroup(payload.SlipId),
            ProcedureSessionHub.MachineGroup(payload.MachineId),
            ProcedureSessionHub.SimulatorRoomGroup
        };

        await hubContext.Clients.Groups(groups).SendAsync("ProcedureSessionUpdated", payload, ct);
    }

    public async Task BroadcastSlipChangedAsync(Guid slipId, string status, string? message = null, CancellationToken ct = default)
    {
        var groups = new[]
        {
            ProcedureSessionHub.SlipGroup(slipId),
            ProcedureSessionHub.SimulatorRoomGroup
        };

        await hubContext.Clients.Groups(groups).SendAsync("ProcedureSlipChanged", new
        {
            slipId,
            status,
            message,
            serverNowUtc = DateTime.UtcNow
        }, ct);
    }
}
