using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.LaborPolicy;
using Vnc.HRMS.Security;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Route("api/labor-policies")]
[Authorize(Roles = $"{AccountRoles.Administrator},{AccountRoles.HrManager}")]
public sealed class LaborPoliciesController(ILaborPolicyService policyService) : ControllerBase
{
    private Guid RequireActorId()
    {
        var raw = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(raw, out var userId))
            throw new AppException(401, "Phiên đăng nhập không hợp lệ.");
        return userId;
    }

    [HttpGet("dashboard")]
    public Task<LaborPolicyDashboardDto> GetDashboard([FromQuery] int? year, CancellationToken ct)
        => policyService.GetDashboardAsync(year, ct);

    [HttpPost("leave-rules")]
    public Task<LeavePolicyRuleDto> SaveLeaveRuleVersion([FromBody] SaveLeavePolicyRuleRequest request, CancellationToken ct)
        => policyService.SaveLeaveRuleVersionAsync(RequireActorId(), request, ct);

    [HttpPatch("leave-rules/{ruleId:guid}/status")]
    public async Task<IActionResult> ToggleLeaveRuleStatus(
        Guid ruleId,
        [FromBody] ToggleLeaveRuleStatusRequest request,
        CancellationToken ct)
    {
        await policyService.ToggleLeaveRuleActiveAsync(RequireActorId(), ruleId, request.IsActive, ct);
        return NoContent();
    }

    [HttpPost("configs")]
    public Task<LaborPolicyConfigDto> SaveConfigVersion([FromBody] SaveLaborPolicyConfigRequest request, CancellationToken ct)
        => policyService.SaveConfigVersionAsync(RequireActorId(), request, ct);

    [HttpPatch("departments/{departmentId:guid}/hazard-level")]
    public async Task<IActionResult> UpdateDepartmentHazardLevel(
        Guid departmentId,
        [FromBody] UpdateDepartmentHazardRequest request,
        CancellationToken ct)
    {
        await policyService.UpdateDepartmentHazardLevelAsync(RequireActorId(), departmentId, request.HazardLevel, request.NotifyEmployees, ct);
        return NoContent();
    }

    [HttpPost("holidays")]
    public Task<PublicHolidayDto> AddHoliday([FromBody] SavePublicHolidayRequest request, CancellationToken ct)
        => policyService.AddHolidayAsync(RequireActorId(), request, ct);

    [HttpDelete("holidays/{holidayId:guid}")]
    public async Task<IActionResult> DeleteHoliday(Guid holidayId, CancellationToken ct)
    {
        await policyService.DeleteHolidayAsync(RequireActorId(), holidayId, ct);
        return NoContent();
    }

    [HttpPost("holidays/seed-standard/{year:int}")]
    public Task<IReadOnlyList<PublicHolidayDto>> SeedStandardHolidays(int year, CancellationToken ct)
        => policyService.SeedStandardHolidaysAsync(RequireActorId(), year, ct);

    [HttpGet("staff-ledgers")]
    public Task<IReadOnlyList<StaffLeaveLedgerRowDto>> ListStaffLedgers(
        [FromQuery] int? year,
        [FromQuery] string? search,
        CancellationToken ct)
        => policyService.ListStaffLedgersAsync(year ?? DateTime.UtcNow.AddHours(7).Year, search, ct);

    [HttpPut("staff-ledgers/{staffId:guid}")]
    public Task<StaffLeaveLedgerRowDto> SaveStaffLedger(
        Guid staffId,
        [FromBody] SaveStaffLeaveLedgerRequest request,
        CancellationToken ct)
        => policyService.SaveStaffLedgerAsync(RequireActorId(), staffId, request, ct);
}
