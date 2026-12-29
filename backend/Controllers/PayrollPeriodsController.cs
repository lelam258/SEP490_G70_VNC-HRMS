using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Services;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Authorize(Roles = "accountant")]
[Route("api/payroll/periods")]
public sealed class PayrollPeriodsController(IPayrollPeriodService periodService) : ControllerBase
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

    [HttpGet]
    public Task<List<PayrollPeriodDto>> ListPeriods(CancellationToken ct)
        => periodService.ListPeriodsAsync(ct);

    [HttpGet("{month}")]
    public Task<PayrollPeriodDetailDto> GetPeriodDetail(string month, CancellationToken ct)
        => periodService.GetPeriodDetailAsync(month, ct);

    [HttpGet("{month}/export-misa.xlsx")]
    public async Task<IActionResult> ExportMisa(string month, [FromQuery] string? siteCode, [FromServices] AppDbContext db,
        [FromServices] IAuditLogHelper audit, CancellationToken ct)
    {
        // Read a consistent snapshot even if another accountant reopens the period.
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var period = await db.PayrollLocks.AsNoTracking().SingleOrDefaultAsync(p => p.PayMonth == month, ct)
            ?? throw new AppException(404, "Không tìm thấy kỳ lương.");
        if (!PayrollPeriodRules.IsLockedStatus(period.Status))
            throw new AppException(400, "Chỉ xuất Excel MISA cho kỳ lương đã chốt và khóa sổ.");
        var normalizedSiteCode = string.IsNullOrWhiteSpace(siteCode) || string.Equals(siteCode.Trim(), "all", StringComparison.OrdinalIgnoreCase)
            ? null
            : siteCode.Trim().ToUpperInvariant();
        Guid? filterSiteId = null;
        if (normalizedSiteCode is not null)
        {
            var targetSite = await db.Sites.AsNoTracking().FirstOrDefaultAsync(s => s.SiteCode == normalizedSiteCode, ct)
                ?? throw new AppException(400, $"Không tìm thấy cơ sở '{normalizedSiteCode}'.");
            filterSiteId = targetSite.SiteId;
        }

        var payslipQuery = db.Payslips.AsNoTracking()
            // Keep earned income even when deductions reduce take-home pay to zero.
            .Where(p => p.PayMonth == month && p.GrossPay > 0m);
        if (filterSiteId.HasValue)
        {
            var siteStaffIds = db.Staff.AsNoTracking().Where(s => s.SiteId == filterSiteId.Value).Select(s => s.StaffId);
            payslipQuery = payslipQuery.Where(p => siteStaffIds.Contains(p.StaffId));
        }

        var payslips = await payslipQuery
            .OrderBy(p => p.StaffId)
            .ToListAsync(ct);
        if (payslips.Count == 0)
            throw new AppException(400, normalizedSiteCode is not null
                ? $"Cơ sở {normalizedSiteCode} không có nhân viên nào phát sinh lương > 0đ để xuất Excel MISA."
                : "Kỳ lương không có nhân viên nào phát sinh lương > 0đ để xuất Excel MISA.");
        var ids = payslips.Select(p => p.StaffId).ToArray();
        var staff = await db.Staff.AsNoTracking().Where(p => ids.Contains(p.StaffId)).ToDictionaryAsync(p => p.StaffId, ct);
        var positions = await db.Positions.AsNoTracking().ToDictionaryAsync(p => p.PositionId, p => p.Name, ct);
        var slipIds = payslips.Select(p => p.PayslipId).ToArray();
        var deductions = (await db.PayslipDeductions.AsNoTracking().Where(d => slipIds.Contains(d.PayslipId)).ToListAsync(ct))
            .ToLookup(d => d.PayslipId);
        var allowances = (await db.PayslipAllowances.AsNoTracking().Where(a => slipIds.Contains(a.PayslipId)).ToListAsync(ct))
            .ToLookup(a => a.PayslipId);
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<object?[]>();
        foreach (var p in payslips)
        {
            if (!staff.TryGetValue(p.StaffId, out var employee) || string.IsNullOrWhiteSpace(employee.StaffCode))
                throw new AppException(400, $"Phiếu lương {p.PayslipId} thiếu mã nhân viên.");
            var code = employee.StaffCode.Trim();
            if (!codes.Add(code)) throw new AppException(400, $"Mã nhân viên bị trùng: {code}.");
            var position = employee.PositionId is Guid id ? positions.GetValueOrDefault(id) : null;
            var split = PayrollPeriodRules.SplitPayslipAllowances(allowances[p.PayslipId], p.AllowanceTotal ?? 0m);
            rows.Add(PayrollMisaExport.Map(p, code, position, deductions[p.PayslipId].ToArray(), split.MaternityPay));
        }
        var bytes = PayrollMisaExport.Write(month, rows);
        audit.Log("export_misa", "PayrollLock", period.LockId, null, new {
            payMonth = month, siteCode = normalizedSiteCode ?? "ALL", employeeCount = payslips.Count,
            totalGross = payslips.Sum(p => p.GrossPay ?? 0m), totalNet = payslips.Sum(p => p.NetPay ?? 0m),
            templateVersion = "amis-fixed-23-v2",
            sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        var fileName = normalizedSiteCode is not null
            ? $"BangLuong_MISA_{normalizedSiteCode}_{month}.xlsx"
            : $"BangLuong_MISA_{month}.xlsx";
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    [HttpPost]
    public async Task<ActionResult<PayrollPeriodDto>> CreatePeriod(
        [FromBody] CreatePayrollPeriodRequest request, CancellationToken ct)
    {
        var result = await periodService.CreatePeriodAsync(GetCurrentUserId(), request, ct);
        return CreatedAtAction(nameof(GetPeriodDetail), new { month = result.PayMonth }, result);
    }

    [HttpPost("{month}/calculate")]
    public Task<PayrollPeriodDetailDto> CalculatePeriod(string month, CancellationToken ct)
        => periodService.CalculatePeriodAsync(GetCurrentUserId(), month, ct);

    [HttpGet("{month}/payslips/{payslipId:guid}")]
    public Task<PayslipDetailDto> GetPayslipDetail(string month, Guid payslipId, CancellationToken ct)
        => periodService.GetPayslipDetailAsync(month, payslipId, ct);

    [HttpPost("{month}/payslips/{payslipId:guid}/review")]
    public Task<PayslipDetailDto> ReviewPayslip(
        string month, Guid payslipId, [FromBody] ReviewPayslipRequest request, CancellationToken ct)
        => periodService.ReviewPayslipAsync(GetCurrentUserId(), month, payslipId, request, ct);

    [HttpPut("{month}/payslips/{payslipId:guid}")]
    public Task<PayrollPeriodDetailDto> UpdatePayslipInline(
        string month, Guid payslipId, [FromBody] UpdatePayslipInlineRequest request, CancellationToken ct)
        => periodService.UpdatePayslipInlineAsync(GetCurrentUserId(), month, payslipId, request, ct);

    [HttpPost("{month}/review-all")]
    public Task<PayrollPeriodDetailDto> ReviewAllValid(string month, CancellationToken ct)
        => periodService.ReviewAllValidAsync(GetCurrentUserId(), month, ct);

    [HttpPost("{month}/confirm")]
    public Task<PayrollPeriodDetailDto> ConfirmPeriod(
        string month, [FromBody] ConfirmPayrollPeriodRequest? request, CancellationToken ct)
        => periodService.ConfirmPeriodAsync(GetCurrentUserId(), month, request, ct);

    [HttpPost("{month}/finalize")]
    public Task<PayrollPeriodDetailDto> FinalizePeriod(
        string month, [FromBody] FinalizePayrollPeriodRequest request, CancellationToken ct)
        => periodService.FinalizePeriodAsync(GetCurrentUserId(), month, request, ct);

    [HttpPost("{month}/reopen")]
    public async Task<ActionResult<PayrollPeriodDetailDto>> ReopenPeriod(
        string month, [FromBody] ReopenPayrollPeriodRequest request, CancellationToken ct)
    {
        var result = await periodService.ReopenPeriodAsync(GetCurrentUserId(), month, request, ct);
        return Ok(result);
    }

    [HttpDelete("{month}")]
    public async Task<IActionResult> DeletePeriod(string month, CancellationToken ct)
    {
        await periodService.DeletePeriodAsync(GetCurrentUserId(), month, ct);
        return NoContent();
    }
}
