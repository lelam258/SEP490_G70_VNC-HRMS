using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Attendance;
using Vnc.HRMS.Services;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Authorize(Policy = "SelfService")]
[Route("api/me/attendance-excuses")]
public sealed class MyAttendanceExcusesController(AttendanceExcuseService service) : ControllerBase
{
    private Guid CurrentUserId()
    {
        var raw = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(raw, out var id))
            throw new AppException(401, "Phiên đăng nhập không hợp lệ.");
        return id;
    }

    [HttpGet]
    public Task<MyAttendanceExcuseOverviewDto> GetMyOverview([FromQuery] string? month, CancellationToken ct)
        => service.GetMyOverviewAsync(CurrentUserId(), month, ct);

    [HttpPost]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<ActionResult<AttendanceExcuseItemDto>> Create([FromForm] CreateAttendanceExcuseForm form, CancellationToken ct)
    {
        var created = await service.CreateMyExcuseAsync(CurrentUserId(), form, ct);
        return StatusCode(201, created);
    }
}
