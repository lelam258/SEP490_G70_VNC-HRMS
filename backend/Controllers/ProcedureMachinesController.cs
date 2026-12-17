using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Authorize(Roles = "admin,hr_manager,hr_staff,accountant,department_head,employee")]
[Route("api/procedure-machines")]
public sealed class ProcedureMachinesController(
    IProcedureMachineCatalogService machineService,
    IProcedureSlipService procedureSlipService) : ControllerBase
{
    private bool CanManageMachines()
    {
        var role = User.FindFirst("role")?.Value ?? User.FindFirst(ClaimTypes.Role)?.Value ?? "";
        return role is "admin" or "hr_manager" or "accountant" or "department_head";
    }

    [HttpGet]
    public Task<IReadOnlyList<ProcedureMachineListItemDto>> List(
        [FromQuery] Guid? facilityId = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? q = null,
        CancellationToken ct = default)
        => machineService.ListAsync(facilityId, departmentId, status, q, CanManageMachines(), ct);

    // Danh mục dịch vụ, cơ sở, khoa cho màn hình quản lý máy (Admin không có quyền gọi /procedure-slips/lookups).
    [HttpGet("lookups")]
    [Authorize(Roles = "admin,hr_manager,accountant,department_head")]
    public Task<ProcedureLookupsDto> GetLookups(CancellationToken ct)
    {
        var sub = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(sub, out var userId))
        {
            throw new AppException(401, "Chưa xác thực người dùng.");
        }

        return procedureSlipService.GetLookupsAsync(userId, ct);
    }

    [HttpGet("availability")]
    public Task<IReadOnlyList<ProcedureMachineAvailabilityDto>> GetAvailability(
        [FromQuery] DateOnly procedureDate,
        [FromQuery] Guid? serviceId = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] Guid? facilityId = null,
        [FromQuery] string? startTime = null,
        [FromQuery] string? endTime = null,
        [FromQuery] Guid? excludeSlipId = null,
        CancellationToken ct = default)
        => machineService.GetAvailabilityAsync(
            procedureDate, serviceId, departmentId, facilityId, startTime, endTime, excludeSlipId, ct);

    [HttpGet("{id:guid}")]
    public Task<ProcedureMachineListItemDto> GetById(Guid id, CancellationToken ct)
        => machineService.GetByIdAsync(id, CanManageMachines(), ct);

    [HttpPost]
    [Authorize(Roles = "admin,hr_manager,accountant,department_head")]
    public async Task<ActionResult<ProcedureMachineListItemDto>> Create(
        [FromBody] SaveProcedureMachineRequest request, CancellationToken ct)
    {
        var created = await machineService.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.MachineId }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "admin,hr_manager,accountant,department_head")]
    public Task<ProcedureMachineListItemDto> Update(
        Guid id, [FromBody] SaveProcedureMachineRequest request, CancellationToken ct)
        => machineService.UpdateAsync(id, request, ct);

    [HttpPatch("{id:guid}/status")]
    [Authorize(Roles = "admin,hr_manager,accountant,department_head")]
    public Task<ProcedureMachineListItemDto> SetStatus(
        Guid id, [FromBody] ProcedureMachineStatusRequest request, CancellationToken ct)
        => machineService.SetStatusAsync(id, request.Status, ct);

    [HttpPost("{id:guid}/regenerate-key")]
    [Authorize(Roles = "admin,hr_manager,accountant,department_head")]
    public Task<ProcedureMachineListItemDto> RegenerateKey(Guid id, CancellationToken ct)
        => machineService.RegenerateApiKeyAsync(id, ct);
}
