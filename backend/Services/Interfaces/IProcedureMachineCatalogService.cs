using Vnc.HRMS.DTOs.Payroll;

namespace Vnc.HRMS.Services.Interfaces;

public interface IProcedureMachineCatalogService
{
    Task<IReadOnlyList<ProcedureMachineListItemDto>> ListAsync(
        Guid? facilityId,
        Guid? departmentId,
        string? status,
        string? q,
        bool includeApiKey,
        CancellationToken ct);

    Task<ProcedureMachineListItemDto> GetByIdAsync(Guid id, bool includeApiKey, CancellationToken ct);

    Task<ProcedureMachineListItemDto> CreateAsync(SaveProcedureMachineRequest request, CancellationToken ct);

    Task<ProcedureMachineListItemDto> UpdateAsync(Guid id, SaveProcedureMachineRequest request, CancellationToken ct);

    Task<ProcedureMachineListItemDto> SetStatusAsync(Guid id, string status, CancellationToken ct);

    Task<ProcedureMachineListItemDto> RegenerateApiKeyAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<ProcedureMachineAvailabilityDto>> GetAvailabilityAsync(
        DateOnly procedureDate,
        Guid? serviceId,
        Guid? departmentId,
        Guid? facilityId,
        string? startTime,
        string? endTime,
        Guid? excludeSlipId,
        CancellationToken ct);
}
