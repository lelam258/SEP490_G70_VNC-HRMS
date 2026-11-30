using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.DTOs.Organization;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Controllers;

/// <summary>Số liệu tổng quan cho trang chủ của mọi vai trò (chỉ số đếm, không lộ thông tin cá nhân).</summary>
[ApiController, Authorize, Route("api/dashboard")]
public sealed class DashboardController(IDepartmentService departments) : ControllerBase
{
    [HttpGet("site-staff")]
    public Task<SiteStaffCountDto[]> SiteStaff(CancellationToken ct) => departments.CountActiveStaffBySiteAsync(ct);
}
