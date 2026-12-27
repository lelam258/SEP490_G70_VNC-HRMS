using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Attendance;
using Vnc.HRMS.Security;
using Vnc.HRMS.Services;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Route("api/attendance/excuses")]
[Authorize(Roles = $"{AccountRoles.Administrator},{AccountRoles.Accountant},{AccountRoles.HrManager}")]
public sealed class AttendanceExcusesController(AttendanceExcuseService service) : ControllerBase
{
    private Guid CurrentUserId()
    {
        var raw = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(raw, out var id))
            throw new AppException(401, "Phiên đăng nhập không hợp lệ.");
        return id;
    }

    [HttpGet]
    public Task<AttendanceExcuseListDto> List([FromQuery] AttendanceExcuseFilter filter, CancellationToken ct)
        => service.ListAllAsync(filter, ct);

    [HttpPatch("{id:guid}/review")]
    [Authorize(Roles = $"{AccountRoles.Administrator},{AccountRoles.Accountant}")]
    public Task<AttendanceExcuseItemDto> Review(Guid id, [FromBody] ReviewAttendanceExcuseRequest request, CancellationToken ct)
        => service.ReviewAsync(CurrentUserId(), id, request, ct);
}
