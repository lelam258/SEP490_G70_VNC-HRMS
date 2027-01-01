using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Common.Utils;
using Vnc.HRMS.DTOs.LaborPolicy;
using Vnc.HRMS.DTOs.SelfService;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Authorize(Policy = "SelfService")]
[Route("api/me/leave-requests")]
public sealed class MyLeaveRequestsController(
    ILeaveRequestService leaveService,
    ILaborPolicyService policyService,
    ISelfServiceRepository selfServiceRepo) : ControllerBase
{
    private Guid GetCurrentUserId()
    {
        var sub = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(sub, out var userId))
        {
            throw new AppException(401, "Chưa xác thực người dùng.");
        }
        return userId;
    }

    [HttpGet("/api/me/labor-policies")]
    public Task<EmployeeLaborPolicyOverviewDto> GetMyLaborPolicyOverview([FromQuery] int? year, CancellationToken ct)
        => policyService.GetEmployeePolicyOverviewAsync(GetCurrentUserId(), year, ct);

    [HttpGet("types")]
    public async Task<ActionResult<IReadOnlyList<LeaveTypeDto>>> GetLeaveTypes(CancellationToken ct)
    {
        await policyService.EnsureSeededAsync(ct);
        return Ok(await leaveService.GetLeaveTypesAsync(ct));
    }

    [HttpGet("policy-rules")]
    public async Task<IReadOnlyList<LeavePolicyRuleDto>> GetApplicablePolicyRules([FromQuery] DateOnly? asOfDate, CancellationToken ct)
    {
        var staff = await selfServiceRepo.FindStaffByUserIdAsync(GetCurrentUserId(), ct);
        return await policyService.GetApplicableLeaveRulesAsync(
            asOfDate ?? TimeHelper.TodayInVietnam(),
            staff?.Gender,
            ct,
            staff?.StaffId);
    }

    [HttpGet("quota-summary")]
    public async Task<StaffLeaveQuotaSummaryDto> GetMyQuotaSummary([FromQuery] int? year, CancellationToken ct)
    {
        var staff = await selfServiceRepo.FindStaffByUserIdAsync(GetCurrentUserId(), ct)
            ?? throw new AppException(404, "Tài khoản chưa liên kết hồ sơ nhân viên.");
        return await policyService.GetStaffQuotaSummaryAsync(staff.StaffId, year ?? TimeHelper.TodayInVietnam().Year, ct);
    }

    [HttpGet("preview-impact")]
    public async Task<LeaveConflictPreviewDto> PreviewImpact(
        [FromQuery] string leaveType,
        [FromQuery] Guid? policyRuleId,
        [FromQuery] DateOnly startDate,
        [FromQuery] DateOnly endDate,
        [FromQuery] string? halfDaySession,
        [FromQuery] DateOnly? eventDate,
        [FromQuery] Guid? excludeRequestId,
        CancellationToken ct)
    {
        var staff = await selfServiceRepo.FindStaffByUserIdAsync(GetCurrentUserId(), ct)
            ?? throw new AppException(404, "Tài khoản chưa liên kết hồ sơ nhân viên.");
        return await policyService.PreviewLeaveImpactAsync(
            staff.StaffId,
            leaveType,
            policyRuleId,
            startDate,
            endDate,
            halfDaySession,
            eventDate,
            excludeRequestId,
            ct);
    }

    [HttpGet]
    public Task<List<LeaveRequestSummaryDto>> ListMyLeaveRequests([FromQuery] string? status, CancellationToken ct)
        => leaveService.ListMyLeaveRequestsAsync(GetCurrentUserId(), status, ct);

    /// <summary>Xem trước số ngày nghỉ theo lịch đã công bố của chính nhân viên.</summary>
    [HttpGet("working-days")]
    public async Task<ActionResult<object>> CountWorkingDays(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate, CancellationToken ct)
        => Ok(await leaveService.CountMyLeaveDaysAsync(GetCurrentUserId(), startDate, endDate, ct));

    [HttpGet("{id:guid}")]
    public Task<LeaveRequestDetailDto> GetLeaveRequestDetail(Guid id, CancellationToken ct)
        => leaveService.GetLeaveRequestDetailAsync(GetCurrentUserId(), id, ct);

    [HttpPost]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public async Task<ActionResult<LeaveRequestDetailDto>> CreateLeaveRequest(
        [FromForm] CreateLeaveRequestInput input, CancellationToken ct)
    {
        var result = await leaveService.CreateLeaveRequestAsync(GetCurrentUserId(), input, ct);
        return CreatedAtAction(nameof(GetLeaveRequestDetail), new { id = result.RequestId }, result);
    }

    [HttpPut("{id:guid}")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public Task<LeaveRequestDetailDto> UpdateLeaveRequest(
        Guid id, [FromForm] UpdateLeaveRequestInput input, CancellationToken ct)
        => leaveService.UpdateLeaveRequestAsync(GetCurrentUserId(), id, input, ct);

    [HttpPost("{id:guid}/withdraw")]
    public Task<LeaveRequestDetailDto> WithdrawLeaveRequest(Guid id, CancellationToken ct)
        => leaveService.WithdrawLeaveRequestAsync(GetCurrentUserId(), id, ct);

    [HttpPost("{id:guid}/attachment")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public Task<LeaveRequestDetailDto> AttachDocument(Guid id, IFormFile attachment, CancellationToken ct)
        => leaveService.AttachDocumentAsync(GetCurrentUserId(), id, attachment, ct);

    public sealed record CancelApprovedLeaveInput(string? Reason);

    [HttpPost("{id:guid}/cancel-approved")]
    public Task<LeaveRequestDetailDto> CancelApprovedLeaveRequest(
        Guid id, [FromBody] CancelApprovedLeaveInput? input, CancellationToken ct)
        => leaveService.CancelApprovedLeaveRequestAsync(GetCurrentUserId(), id, input?.Reason, ct);
}
