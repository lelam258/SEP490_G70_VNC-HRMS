using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Utils;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Models.Employees;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Models;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Repositories;

public sealed class PayrollPeriodRepository(AppDbContext db) : IPayrollPeriodRepository
{
    private static readonly string[] VerifiedProcedureStatuses = ["verified", "approved", "completed"];
    private static readonly string[] ClosedProcedureStatuses = ["verified", "approved", "completed", "rejected", "cancelled"];

    private static string NormalizeStatus(string? rawStatus)
    {
        if (string.IsNullOrWhiteSpace(rawStatus)) return "draft";
        var s = rawStatus.Trim().ToLowerInvariant();
        return s == "open" ? "draft" : s;
    }

    private static bool IsVerifiedSlipStatus(string? status)
        => !string.IsNullOrWhiteSpace(status) && VerifiedProcedureStatuses.Contains(status.Trim().ToLowerInvariant());

    private static bool IsClosedSlipStatus(string? status)
        => !string.IsNullOrWhiteSpace(status) && ClosedProcedureStatuses.Contains(status.Trim().ToLowerInvariant());

    public async Task<List<PayrollPeriodDto>> ListPeriodsAsync(CancellationToken ct)
    {
        var locks = await db.PayrollLocks.AsNoTracking()
            .OrderByDescending(x => x.PayMonth)
            .ToListAsync(ct);

        var payslipAggregates = await db.Payslips.AsNoTracking()
            .GroupBy(p => p.PayMonth)
            .Select(g => new
            {
                PayMonth = g.Key,
                Count = g.Count(),
                TotalGrossPay = g.Sum(x => x.GrossPay ?? 0m),
                TotalNetPay = g.Sum(x => x.NetPay ?? 0m)
            })
            .ToDictionaryAsync(x => x.PayMonth, ct);

        var lockedTimesheetMonths = (await db.MonthlyTimesheets.AsNoTracking()
            .Where(x => x.Status == "locked" || x.Status == "confirmed")
            .Select(x => x.PayMonth)
            .ToListAsync(ct))
            .ToHashSet();

        var reopenedLockIds = (await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == "PayrollLock" && a.Action == "reopen" && a.EntityId.HasValue)
            .Select(a => a.EntityId!.Value)
            .ToListAsync(ct))
            .ToHashSet();

        var unverifiedProcedureMonths = (await db.ProcedureSlips.AsNoTracking()
            .Where(p => p.Status == null || !ClosedProcedureStatuses.Contains(p.Status.ToLower()))
            .Select(p => new { p.ProcedureDate.Year, p.ProcedureDate.Month })
            .Distinct()
            .ToListAsync(ct))
            .Select(x => $"{x.Year:D4}-{x.Month:D2}")
            .ToHashSet();

        var today = TimeHelper.TodayInVietnam();

        return locks.Select(pl =>
        {
            payslipAggregates.TryGetValue(pl.PayMonth, out var agg);
            var (y, m) = PayrollPeriodRules.ParsePayMonth(pl.PayMonth);
            var openDate = PayrollPeriodRules.GetConsolidationOpenDate(y, m);
            var standardLockDate = PayrollPeriodRules.GetStandardLockDate(y, m);
            var correctionDeadline = PayrollPeriodRules.GetCorrectionDeadline(y, m);

            var normStatus = NormalizeStatus(pl.Status);
            var isReopened = reopenedLockIds.Contains(pl.LockId);
            var isLate = isReopened || (today > standardLockDate && normStatus != "locked" && normStatus != "finalized" && normStatus != "approved");

            var attendanceLocked = lockedTimesheetMonths.Contains(pl.PayMonth);
            var proceduresVerified = !unverifiedProcedureMonths.Contains(pl.PayMonth);

            return new PayrollPeriodDto(
                pl.LockId,
                pl.PayMonth,
                normStatus,
                agg?.Count ?? 0,
                agg?.TotalGrossPay ?? 0m,
                agg?.TotalNetPay ?? 0m,
                attendanceLocked,
                proceduresVerified,
                isLate,
                pl.LockedAt,
                pl.CreatedAt,
                openDate,
                standardLockDate,
                correctionDeadline
            );
        }).ToList();
    }

    public Task<PayrollLock?> FindByMonthAsync(string payMonth, CancellationToken ct)
        => db.PayrollLocks.SingleOrDefaultAsync(x => x.PayMonth == payMonth, ct);

    public async Task<bool> HasPaidPayslipsAsync(string payMonth, CancellationToken ct)
        => await db.Payslips.AsNoTracking().AnyAsync(x => x.PayMonth == payMonth && x.PaymentDate != null, ct);

    public async Task<bool> HasPayslipComplaintsAsync(string payMonth, CancellationToken ct)
        => await (
            from c in db.Complaints.AsNoTracking()
            join p in db.Payslips.AsNoTracking() on c.PayslipId equals p.PayslipId
            where p.PayMonth == payMonth
            select c.ComplaintId
        ).AnyAsync(ct);

    public async Task DeleteDraftPeriodCascadeAsync(PayrollLock period, CancellationToken ct)
    {
        var payslips = await db.Payslips
            .Where(x => x.PayMonth == period.PayMonth)
            .ToListAsync(ct);

        await RemovePayslipsAsync(payslips, ct);
        db.PayrollLocks.Remove(period);
    }

    public async Task RemoveUnpaidInternDraftsAsync(List<Payslip> slips, CancellationToken ct)
    {
        if (slips.Count == 0) return;
        var ids = slips.Select(p => p.PayslipId).ToArray();
        if (slips.Any(p => p.IsLocked == true || p.PaymentDate != null || p.Status != "draft")
            || await db.Complaints.AnyAsync(c => c.PayslipId.HasValue && ids.Contains(c.PayslipId.Value), ct))
            throw new AppException(409, "Có phiếu lương đã phát hành hoặc có thắc mắc. Hãy rà soát trước khi chuyển sang thực tập không lương.");
        await RemovePayslipsAsync(slips, ct);
    }

    private async Task RemovePayslipsAsync(List<Payslip> payslips, CancellationToken ct)
    {
        if (payslips.Count > 0)
        {
            var payslipIds = payslips.Select(x => x.PayslipId).ToList();

            // Gỡ liên kết phiếu thủ thuật (FK Restrict) trước khi xóa phiếu lương nháp
            var linkedAssignments = await db.ProcedureAssignments
                .Where(x => x.PayslipId.HasValue && payslipIds.Contains(x.PayslipId.Value))
                .ToListAsync(ct);
            foreach (var assignment in linkedAssignments)
            {
                assignment.PayslipId = null;
            }

            var allowances = await db.PayslipAllowances
                .Where(x => payslipIds.Contains(x.PayslipId))
                .ToListAsync(ct);
            if (allowances.Count > 0)
            {
                db.PayslipAllowances.RemoveRange(allowances);
            }

            var deductions = await db.PayslipDeductions
                .Where(x => payslipIds.Contains(x.PayslipId))
                .ToListAsync(ct);
            if (deductions.Count > 0)
            {
                db.PayslipDeductions.RemoveRange(deductions);
            }

            db.Payslips.RemoveRange(payslips);
        }
    }

    public Task<bool> HasPeriodBeenConfirmedOrFinalizedAsync(Guid lockId, CancellationToken ct)
        => db.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.EntityType == "PayrollLock"
            && a.EntityId == lockId
            && (a.Action == "confirm" || a.Action == "finalize"), ct);

    public async Task<Dictionary<Guid, Guid>> GetStaffUserIdsByStaffIdsAsync(IReadOnlyCollection<Guid> staffIds, CancellationToken ct)
    {
        if (staffIds.Count == 0) return new Dictionary<Guid, Guid>();
        return await db.Staff.AsNoTracking()
            .Where(s => staffIds.Contains(s.StaffId) && s.UserId != Guid.Empty)
            .ToDictionaryAsync(s => s.StaffId, s => s.UserId, ct);
    }

    public void AddNotifications(IEnumerable<Notification> notifications)
        => db.Notifications.AddRange(notifications);

    public Task<List<Payslip>> GetPayslipsByMonthAsync(string payMonth, CancellationToken ct)
        => db.Payslips.Where(x => x.PayMonth == payMonth).ToListAsync(ct);

    public Task<List<PayslipAllowance>> GetPayslipAllowancesAsync(Guid payslipId, CancellationToken ct)
        => db.PayslipAllowances.AsNoTracking().Where(x => x.PayslipId == payslipId).OrderBy(x => x.Name).ToListAsync(ct);

    public Task<Payslip?> FindPayslipAsync(string payMonth, Guid payslipId, CancellationToken ct)
        => db.Payslips.SingleOrDefaultAsync(x => x.PayMonth == payMonth && x.PayslipId == payslipId, ct);

    public Task<int> CountOpenInquiriesAsync(string payMonth, CancellationToken ct)
        => db.Complaints.AsNoTracking().CountAsync(c => c.PayMonth == payMonth
            && (c.Status == null || (c.Status.ToLower() != "resolved" && c.Status.ToLower() != "rejected")), ct);

    public async Task<(bool AttendanceLocked, bool ProceduresVerified)> GetPeriodReadinessAsync(string payMonth, CancellationToken ct)
    {
        var (y, m) = PayrollPeriodRules.ParsePayMonth(payMonth);
        var monthStart = new DateOnly(y, m, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var attendanceLocked = await db.MonthlyTimesheets.AsNoTracking()
            .AnyAsync(x => x.PayMonth == payMonth && (x.Status == "locked" || x.Status == "confirmed"), ct);

        var hasUnverifiedProcedures = await db.ProcedureSlips.AsNoTracking()
            .AnyAsync(p => p.ProcedureDate >= monthStart && p.ProcedureDate <= monthEnd
                && (p.Status == null || !ClosedProcedureStatuses.Contains(p.Status.ToLower())), ct);

        return (attendanceLocked, !hasUnverifiedProcedures);
    }

    public async Task<PayrollPeriodDetailDto?> GetPeriodDetailAsync(string payMonth, CancellationToken ct)
    {
        var pl = await db.PayrollLocks.AsNoTracking().SingleOrDefaultAsync(x => x.PayMonth == payMonth, ct);
        if (pl is null) return null;

        var (y, m) = PayrollPeriodRules.ParsePayMonth(payMonth);
        var monthStart = new DateOnly(y, m, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var openDate = PayrollPeriodRules.GetConsolidationOpenDate(y, m);
        var standardLockDate = PayrollPeriodRules.GetStandardLockDate(y, m);
        var correctionDeadline = PayrollPeriodRules.GetCorrectionDeadline(y, m);

        var (attendanceLocked, proceduresVerified) = await GetPeriodReadinessAsync(payMonth, ct);

        var reopenAudit = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == "PayrollLock" && a.EntityId == pl.LockId && a.Action == "reopen")
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(ct);

        string? reopenReason = null;
        if (reopenAudit?.NewValue is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(reopenAudit.NewValue);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        if (string.Equals(prop.Name, "reason", StringComparison.OrdinalIgnoreCase)
                            && prop.Value.ValueKind == JsonValueKind.String)
                        {
                            reopenReason = prop.Value.GetString();
                            break;
                        }
                    }
                }
            }
            catch
            {
                reopenReason = reopenAudit.NewValue;
            }
        }

        var today = TimeHelper.TodayInVietnam();
        var normStatus = NormalizeStatus(pl.Status);
        var isLate = reopenAudit is not null || (today > standardLockDate && normStatus != "locked" && normStatus != "finalized" && normStatus != "approved");

        var activeContractStaffIds = (await db.Contracts.AsNoTracking()
            .Where(c => c.Status == "active")
            .Select(c => c.StaffId)
            .ToListAsync(ct))
            .ToHashSet();

        var staffWithUnconfirmedAtt = (await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.WorkDate >= monthStart && r.WorkDate <= monthEnd && r.ValidationStatus != "confirmed")
            .Select(r => r.StaffId)
            .Distinct()
            .ToListAsync(ct))
            .Concat(await db.OnCallShifts.AsNoTracking()
                .Where(o => o.ShiftDate >= monthStart && o.ShiftDate <= monthEnd && o.Status != "confirmed")
                .Select(o => o.StaffId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var staffWithUnverifiedProc = (await (
            from pa in db.ProcedureAssignments.AsNoTracking()
            join psSlip in db.ProcedureSlips.AsNoTracking() on pa.SlipId equals psSlip.SlipId
            where psSlip.ProcedureDate >= monthStart && psSlip.ProcedureDate <= monthEnd
                && (psSlip.Status == null || !ClosedProcedureStatuses.Contains(psSlip.Status.ToLower()))
            select pa.StaffId
        ).Distinct().ToListAsync(ct)).ToHashSet();

        var payslipRows = await (
            from ps in db.Payslips.AsNoTracking()
            where ps.PayMonth == payMonth
            join s in db.Staff.AsNoTracking() on ps.StaffId equals s.StaffId into staffJoin
            from s in staffJoin.DefaultIfEmpty()
            join si in db.Sites.AsNoTracking() on s.SiteId equals si.SiteId into siteJoin
            from si in siteJoin.DefaultIfEmpty()
            join d in db.Departments.AsNoTracking() on ps.DepartmentId equals d.DepartmentId into deptJoin
            from d in deptJoin.DefaultIfEmpty()
            join c in db.Contracts.AsNoTracking() on ps.ContractId equals c.ContractId into contractJoin
            from c in contractJoin.DefaultIfEmpty()
            orderby si != null ? si.SiteCode : "", s != null ? s.StaffCode : "", ps.StaffName
            select new
            {
                ps.PayslipId,
                ps.StaffId,
                StaffCode = s != null ? s.StaffCode : null,
                StaffName = ps.StaffName ?? (s != null ? s.FullName : null),
                PositionId = s != null ? s.PositionId : (Guid?)null,
                DepartmentName = d != null ? d.Name : null,
                SiteId = s != null ? s.SiteId : (Guid?)null,
                SiteCode = si != null ? si.SiteCode : null,
                SiteName = si != null ? si.Name : null,
                WorkDays = ps.WorkDays ?? 0m,
                OnCallDays = ps.OnCallDays ?? 0m,
                BasePay = ps.BasePay ?? 0m,
                AllowanceTotal = ps.AllowanceTotal ?? 0m,
                CommissionTotal = ps.CommissionTotal ?? 0m,
                GrossPay = ps.GrossPay ?? 0m,
                InsuranceDeduction = ps.InsuranceDeduction ?? 0m,
                TaxDeduction = ps.TaxDeduction ?? 0m,
                OtherDeduction = ps.OtherDeduction ?? 0m,
                NetPay = ps.NetPay ?? 0m,
                ps.Status,
                ps.ContractType,
                ps.ContractId,
                ProbationPercent = c != null ? c.ProbationPercent : null,
                ps.DeptApprovedAt,
                ps.DeptRejectedReason
            }
        ).ToListAsync(ct);

        var payslipIds = payslipRows.Select(x => x.PayslipId).ToList();
        var allowancesByPayslip = (await db.PayslipAllowances.AsNoTracking()
            .Where(a => payslipIds.Contains(a.PayslipId))
            .ToListAsync(ct))
            .ToLookup(a => a.PayslipId);

        var confirmedDutyEntries = (await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.WorkDate >= monthStart && r.WorkDate <= monthEnd
                && r.ValidationStatus == "confirmed"
                && (r.ShiftType == "noon" || r.ShiftType == "evening"))
            .Select(r => new { r.StaffId, DutyType = r.ShiftType ?? string.Empty, Date = r.WorkDate })
            .ToListAsync(ct))
            .Concat(await db.OnCallShifts.AsNoTracking()
                .Where(o => o.ShiftDate >= monthStart && o.ShiftDate <= monthEnd
                    && o.Status == "confirmed"
                    && (o.ShiftCategory == "noon" || o.ShiftCategory == "evening"))
                .Select(o => new { o.StaffId, DutyType = o.ShiftCategory ?? string.Empty, Date = o.ShiftDate })
                .ToListAsync(ct));

        var dutyCountsByStaff = confirmedDutyEntries
            .GroupBy(x => x.StaffId)
            .ToDictionary(
                g => g.Key,
                g => (
                    NoonCount: (decimal)g.Where(x => x.DutyType == "noon").Select(x => x.Date).Distinct().Count(),
                    EveningCount: (decimal)g.Where(x => x.DutyType == "evening").Select(x => x.Date).Distinct().Count()
                ));

        var positionsById = await db.Positions.AsNoTracking()
            .ToDictionaryAsync(p => p.PositionId, ct);

        var activeRateConfigs = await db.PayrollRateConfigs.AsNoTracking()
            .Where(r => r.Status == "active" && r.EffectiveFrom <= monthEnd && (r.EffectiveTo == null || r.EffectiveTo >= monthStart))
            .ToListAsync(ct);

        var payslips = payslipRows.Select(p =>
        {
            var hasContract = p.ContractId.HasValue || activeContractStaffIds.Contains(p.StaffId);
            var attConfirmed = attendanceLocked && !staffWithUnconfirmedAtt.Contains(p.StaffId);
            var procConfirmed = !staffWithUnverifiedProc.Contains(p.StaffId);
            var split = PayrollPeriodRules.SplitPayslipAllowances(allowancesByPayslip[p.PayslipId], p.AllowanceTotal);
            var (reviewStatus, reviewNote) = PayrollPeriodRules.ParseReviewState(p.Status, p.DeptApprovedAt, p.DeptRejectedReason);
            dutyCountsByStaff.TryGetValue(p.StaffId, out var dutyCounts);

            var position = p.PositionId.HasValue ? positionsById.GetValueOrDefault(p.PositionId.Value) : null;
            bool isDoctorPos = PayrollPeriodRules.IsDoctorPosition(position);
            decimal noonDutyRate = PayrollPeriodRules.ResolveRate(
                activeRateConfigs, "duty_noon", p.StaffId, p.PositionId, positionsById, isDoctorPos, 50_000m);
            decimal eveningDutyRate = PayrollPeriodRules.ResolveRate(
                activeRateConfigs, "duty_night", p.StaffId, p.PositionId, positionsById, isDoctorPos,
                isDoctorPos ? 200_000m : 100_000m);

            decimal resolvedNoonCount;
            decimal resolvedEveningCount;
            if (p.OnCallDays <= 0m)
            {
                resolvedNoonCount = 0m;
                resolvedEveningCount = 0m;
            }
            else if (split.NoonDutyCount > 0m || split.EveningDutyCount > 0m)
            {
                resolvedNoonCount = split.NoonDutyCount;
                resolvedEveningCount = split.EveningDutyCount;
            }
            else
            {
                resolvedNoonCount = dutyCounts.NoonCount;
                resolvedEveningCount = dutyCounts.EveningCount;
            }

            return new PayslipSummaryItemDto(
                p.PayslipId,
                p.StaffId,
                p.StaffCode,
                p.StaffName,
                p.DepartmentName,
                p.WorkDays,
                p.OnCallDays,
                p.BasePay,
                split.PureAllowanceTotal,
                p.CommissionTotal,
                p.GrossPay,
                p.InsuranceDeduction,
                p.TaxDeduction,
                p.NetPay,
                p.Status,
                p.ContractType,
                hasContract,
                attConfirmed,
                procConfirmed,
                split.OnCallPay,
                split.OvertimePay,
                p.OtherDeduction,
                reviewStatus,
                reviewNote,
                p.DeptApprovedAt,
                resolvedNoonCount,
                resolvedEveningCount,
                PayrollPeriodRules.DutyRateForEdit(split.NoonDutyPay, split.NoonDutyCount, noonDutyRate, p.ProbationPercent),
                PayrollPeriodRules.DutyRateForEdit(split.EveningDutyPay, split.EveningDutyCount, eveningDutyRate, p.ProbationPercent),
                p.SiteId,
                p.SiteCode,
                p.SiteName
            );
        }).ToList();

        var employeeCount = payslips.Count;
        var totalGrossPay = payslips.Sum(x => x.GrossPay);
        var totalNetPay = payslips.Sum(x => x.NetPay);

        return new PayrollPeriodDetailDto(
            pl.LockId,
            pl.PayMonth,
            normStatus,
            employeeCount,
            totalGrossPay,
            totalNetPay,
            attendanceLocked,
            proceduresVerified,
            isLate,
            reopenReason,
            pl.LockedAt,
            pl.CreatedAt,
            openDate,
            standardLockDate,
            correctionDeadline,
            payslips
        );
    }

    public async Task<PayrollCalculationContext> LoadCalculationContextAsync(string payMonth, CancellationToken ct)
    {
        var (y, m) = PayrollPeriodRules.ParsePayMonth(payMonth);
        var monthStart = new DateOnly(y, m, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var (attendanceLocked, proceduresVerified) = await GetPeriodReadinessAsync(payMonth, ct);

        // Tài khoản quản trị hệ thống không phải nhân sự hưởng lương nên không đưa vào bảng lương.
        // Tổng hợp toàn bộ nhân sự đang làm việc trên tất cả cơ sở đang hoạt động (CS1, CS2, ...).
        var activeSiteIds = db.Sites.Where(si => si.Status == "active").Select(si => si.SiteId);
        var adminUserIds = db.Users.Where(u => u.Role == "admin").Select(u => u.UserId);
        var activeStaff = await db.Staff.AsNoTracking()
            .Where(s => s.Status == "active"
                && s.DateJoined <= monthEnd
                && (s.DateLeft == null || s.DateLeft >= monthStart)
                && (s.SiteId == null || activeSiteIds.Contains(s.SiteId.Value))
                && !adminUserIds.Contains(s.UserId))
            .OrderBy(s => s.StaffCode)
            .ToListAsync(ct);

        // Phiếu nháp cũ của tài khoản quản trị (nếu có) bị loại khi tính lại.
        var adminPayslips = await db.Payslips
            .Where(p => p.PayMonth == payMonth && db.Staff.Any(s => s.StaffId == p.StaffId && adminUserIds.Contains(s.UserId)))
            .ToListAsync(ct);
        if (adminPayslips.Count > 0)
        {
            var adminPayslipIds = adminPayslips.Select(p => p.PayslipId).ToArray();
            db.PayslipAllowances.RemoveRange(db.PayslipAllowances.Where(a => adminPayslipIds.Contains(a.PayslipId)));
            db.PayslipDeductions.RemoveRange(db.PayslipDeductions.Where(d => adminPayslipIds.Contains(d.PayslipId)));
            db.Payslips.RemoveRange(adminPayslips);
        }

        var staffIds = activeStaff.Select(s => s.StaffId).ToHashSet();

        var activeContracts = await db.Contracts.AsNoTracking()
            .Where(c => c.Status == "active" && staffIds.Contains(c.StaffId))
            .OrderByDescending(c => c.EffectiveFrom)
            .ThenByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        // Chỉ dùng hợp đồng có hiệu lực trong tháng lương; hợp đồng đã hết hạn hoặc chưa bắt đầu không được tính lương.
        var monthContracts = activeContracts
            .Where(c => c.EffectiveFrom <= monthEnd && (c.EffectiveTo == null || c.EffectiveTo >= monthStart)).ToArray();
        var paid = monthContracts.Where(c => c.EmploymentGroup != ContractRules.Intern).ToLookup(c => c.StaffId);
        var contractsByStaff = monthContracts.GroupBy(c => c.StaffId)
            .ToDictionary(g => g.Key, g => paid[g.Key].FirstOrDefault() ?? g.First());
        var internships = monthContracts.Where(c => c.EmploymentGroup == ContractRules.Intern).ToLookup(c => c.StaffId);
        var internshipDates = internships.ToDictionary(g => g.Key, g => InternshipDates(g, monthStart, monthEnd));
        bool IsInternDay(Guid id, DateOnly date) => internshipDates.TryGetValue(id, out var dates) && dates.Contains(date);

        var contractIds = monthContracts.Select(c => c.ContractId).ToArray();
        var salaryHistories = (await db.ContractSalaryHistories.AsNoTracking()
                .Where(h => contractIds.Contains(h.ContractId)
                    && h.EffectiveFrom <= monthEnd && (h.EffectiveTo == null || h.EffectiveTo >= monthStart))
                .ToListAsync(ct))
            .ToLookup(h => h.ContractId);

        var positionsById = await db.Positions.AsNoTracking()
            .ToDictionaryAsync(p => p.PositionId, ct);

        var departmentsById = await db.Departments.AsNoTracking()
            .ToDictionaryAsync(d => d.DepartmentId, ct);

        var allowanceRows = await (
            from sa in db.StaffAllowances.AsNoTracking()
            join at in db.AllowanceTypes.AsNoTracking() on sa.AllowanceId equals at.AllowanceId
            where staffIds.Contains(sa.StaffId)
                && sa.Status == "active"
                && (at.Status == null || at.Status == "active")
                && sa.EffectiveFrom <= monthEnd
                && (sa.EffectiveTo == null || sa.EffectiveTo >= monthStart)
            select new { sa, at }
        ).ToListAsync(ct);

        var allowancesByStaff = allowanceRows
            .Where(x => !internships.Contains(x.sa.StaffId) || paid[x.sa.StaffId].Any(c =>
                PayrollParameterRules.PeriodsOverlap(c.EffectiveFrom, c.EffectiveTo, x.sa.EffectiveFrom, x.sa.EffectiveTo)))
            .ToLookup(x => x.sa.StaffId, x => (x.sa, x.at));

        var monthAttendance = await db.AttendanceRecords.AsNoTracking()
            .Where(r => staffIds.Contains(r.StaffId) && r.WorkDate >= monthStart && r.WorkDate <= monthEnd)
            .ToListAsync(ct);

        var monthOnCall = await db.OnCallShifts.AsNoTracking()
            .Where(o => staffIds.Contains(o.StaffId) && o.ShiftDate >= monthStart && o.ShiftDate <= monthEnd)
            .ToListAsync(ct);

        var approvedLeaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => staffIds.Contains(l.StaffId) && l.Status == "approved" && l.StartDate <= monthEnd && l.EndDate >= monthStart)
            .ToListAsync(ct);

        monthAttendance.RemoveAll(r => IsInternDay(r.StaffId, r.WorkDate));
        monthOnCall.RemoveAll(r => IsInternDay(r.StaffId, r.ShiftDate));
        var leaveTypesIsPaid = await db.LeaveTypes.AsNoTracking()
            .ToDictionaryAsync(x => x.Code, x => x.IsPaid, ct);

        var procedureRows = await (
            from pa in db.ProcedureAssignments.AsNoTracking()
            join ps in db.ProcedureSlips.AsNoTracking() on pa.SlipId equals ps.SlipId
            where staffIds.Contains(pa.StaffId)
                && ps.ProcedureDate >= monthStart && ps.ProcedureDate <= monthEnd
            select new { pa.StaffId, ps.ProcedureDate, pa.CommissionAmount, pa.Status, SlipStatus = ps.Status }
        ).ToListAsync(ct);

        var commissionsByStaff = procedureRows
            .Where(x => !IsInternDay(x.StaffId, x.ProcedureDate))
            .Where(x => IsClosedSlipStatus(x.SlipStatus)
                ? IsVerifiedSlipStatus(x.SlipStatus)
                : true)
            .Where(x => !string.Equals(x.SlipStatus, "rejected", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(x.SlipStatus, "cancelled", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(x.Status, "rejected", StringComparison.OrdinalIgnoreCase))
            .ToLookup(
                x => x.StaffId,
                x => (x.CommissionAmount ?? 0m, string.Equals(x.SlipStatus, "completed", StringComparison.OrdinalIgnoreCase), x.ProcedureDate));

        var taxPolicy = await LoadTaxAndInsuranceParametersAsync(monthStart, monthEnd, ct);

        var rateConfigs = await db.PayrollRateConfigs.AsNoTracking()
            .Where(r => r.Status == "active" && r.EffectiveFrom <= monthEnd && (r.EffectiveTo == null || r.EffectiveTo >= monthStart))
            .ToListAsync(ct);

        var existingPayslips = await db.Payslips
            .Where(p => p.PayMonth == payMonth && staffIds.Contains(p.StaffId))
            .ToDictionaryAsync(p => p.StaffId, ct);

        var publishedPlans = await Vnc.HRMS.Services.PublishedAttendancePlans.Load(db, monthStart, monthEnd, ct);
        var scheduledNightDatesByStaff = publishedPlans
            .Where(x => x.Shift == "evening")
            .ToLookup(x => x.StaffId, x => x.Date);
        var scheduledMainShiftsByStaffDay = publishedPlans
            .Where(x => x.Shift is "morning" or "afternoon")
            .ToLookup(x => (x.StaffId, x.Date), x => x.Shift);
        var validExcuses = await db.AttendanceExcuseRequests.AsNoTracking()
            .Where(e => staffIds.Contains(e.StaffId)
                        && e.Status == "recorded"
                        && e.ExcuseDate >= monthStart
                        && e.ExcuseDate <= monthEnd)
            .ToListAsync(ct);
        var validExcusesByStaff = validExcuses.ToLookup(e => e.StaffId);

        return new PayrollCalculationContext(
            AttendanceLocked: attendanceLocked,
            ProceduresVerified: proceduresVerified,
            ActiveStaff: activeStaff,
            ActiveContractsByStaff: contractsByStaff,
            PositionsById: positionsById,
            DepartmentsById: departmentsById,
            AllowancesByStaff: allowancesByStaff,
            MonthAttendanceRecords: monthAttendance,
            MonthOnCallShifts: monthOnCall,
            ApprovedLeavesInMonth: approvedLeaves,
            LeaveTypesIsPaid: leaveTypesIsPaid,
            ProcedureCommissionsByStaff: commissionsByStaff,
            EmployeeInsuranceConfigs: taxPolicy.InsuranceConfigs,
            EmployeeInsuranceRatePercent: taxPolicy.EmployeeInsuranceRatePercent,
            ActiveRateConfigs: rateConfigs,
            ActiveTaxBrackets: taxPolicy.Brackets,
            PersonalDeduction: taxPolicy.PersonalDeduction,
            DependentDeduction: taxPolicy.DependentDeduction,
            FlatThreshold: taxPolicy.FlatThreshold,
            FlatRatePercent: taxPolicy.FlatRatePercent,
            RoundingUnit: taxPolicy.RoundingUnit,
            DeductInsuranceBeforeTax: taxPolicy.DeductInsuranceBeforeTax,
            DeductUnionFeeBeforeTax: taxPolicy.DeductUnionFeeBeforeTax,
            DeductOtherBeforeTax: taxPolicy.DeductOtherBeforeTax,
            FlatTaxBase: taxPolicy.FlatTaxBase,
            ExistingPayslipsByStaff: existingPayslips,
            ScheduledNightDatesByStaff: scheduledNightDatesByStaff,
            SalaryHistoriesByContract: salaryHistories,
            ValidExcusesByStaff: validExcusesByStaff,
            ScheduledMainShiftsByStaffDay: scheduledMainShiftsByStaffDay,
            PaidContractsByStaff: paid,
            InternshipDates: internshipDates
        );
    }

    // Exclude only the internship dates. Keep leave sessions and policy snapshots intact.
    private static HashSet<DateOnly> InternshipDates(IEnumerable<Contract> contracts, DateOnly start, DateOnly end)
    {
        var dates = new HashSet<DateOnly>();
        foreach (var c in contracts)
        {
            var from = c.EffectiveFrom > start ? c.EffectiveFrom : start;
            var to = c.EffectiveTo is { } last && last < end ? last : end;
            for (var day = from; day <= to; day = day.AddDays(1)) dates.Add(day);
        }
        return dates;
    }

    public async Task ReplacePayslipLinesAsync(
        Guid payslipId,
        IEnumerable<PayslipAllowance> allowances,
        IEnumerable<PayslipDeduction> deductions,
        CancellationToken ct)
    {
        var oldAllowances = await db.PayslipAllowances.Where(x => x.PayslipId == payslipId).ToListAsync(ct);
        if (oldAllowances.Count > 0)
        {
            db.PayslipAllowances.RemoveRange(oldAllowances);
        }

        var oldDeductions = await db.PayslipDeductions.Where(x => x.PayslipId == payslipId).ToListAsync(ct);
        if (oldDeductions.Count > 0)
        {
            db.PayslipDeductions.RemoveRange(oldDeductions);
        }

        db.PayslipAllowances.AddRange(allowances);
        db.PayslipDeductions.AddRange(deductions);
    }

    public void AddPayslip(Payslip payslip) => db.Payslips.Add(payslip);

    public async Task<PayslipDetailDto?> GetPayslipDetailAsync(string payMonth, Guid payslipId, CancellationToken ct)
    {
        var ps = await db.Payslips.AsNoTracking()
            .SingleOrDefaultAsync(x => x.PayslipId == payslipId && x.PayMonth == payMonth, ct);
        if (ps is null) return null;

        var (y, m) = PayrollPeriodRules.ParsePayMonth(payMonth);
        var monthStart = new DateOnly(y, m, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var staff = await db.Staff.AsNoTracking().SingleOrDefaultAsync(s => s.StaffId == ps.StaffId, ct);
        var site = staff?.SiteId is Guid sSiteId
            ? await db.Sites.AsNoTracking().SingleOrDefaultAsync(si => si.SiteId == sSiteId, ct)
            : null;
        var dept = ps.DepartmentId.HasValue
            ? await db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.DepartmentId == ps.DepartmentId.Value, ct)
            : (staff?.DepartmentId is Guid sDeptId
                ? await db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.DepartmentId == sDeptId, ct)
                : null);
        var position = staff?.PositionId is Guid posId
            ? await db.Positions.AsNoTracking().SingleOrDefaultAsync(p => p.PositionId == posId, ct)
            : null;
        var contract = ps.ContractId.HasValue
            ? await db.Contracts.AsNoTracking().SingleOrDefaultAsync(c => c.ContractId == ps.ContractId.Value, ct)
            : await db.Contracts.AsNoTracking()
                .Where(c => c.StaffId == ps.StaffId && c.Status == "active")
                .OrderByDescending(c => c.EffectiveFrom)
                .FirstOrDefaultAsync(ct);

        // Đơn giá trên phiếu lương lấy theo lịch sử lương của tháng này, không theo mức lương hiện tại của hợp đồng.
        var salaryTermsDate = contract?.EffectiveTo is { } contractEnd && contractEnd < monthEnd ? contractEnd : monthEnd;
        var salaryTerms = contract is null
            ? null
            : ContractSalaryRules.EntryOn(
                await db.ContractSalaryHistories.AsNoTracking().Where(h => h.ContractId == contract.ContractId).ToListAsync(ct),
                salaryTermsDate);
        string termsTaxMethod = salaryTerms?.TaxMethod ?? contract?.TaxMethod ?? "progressive";

        var periodLock = await db.PayrollLocks.AsNoTracking().SingleOrDefaultAsync(x => x.PayMonth == payMonth, ct);
        var attendanceLocked = await db.MonthlyTimesheets.AsNoTracking()
            .AnyAsync(x => x.PayMonth == payMonth && (x.Status == "locked" || x.Status == "confirmed"), ct);

        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.StaffId == ps.StaffId && r.WorkDate >= monthStart && r.WorkDate <= monthEnd)
            .ToListAsync(ct);
        var onCalls = await db.OnCallShifts.AsNoTracking()
            .Where(o => o.StaffId == ps.StaffId && o.ShiftDate >= monthStart && o.ShiftDate <= monthEnd)
            .ToListAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.StaffId == ps.StaffId && l.Status == "approved" && l.StartDate <= monthEnd && l.EndDate >= monthStart)
            .ToListAsync(ct);
        var monthContracts = await db.Contracts.AsNoTracking()
            .Where(c => c.StaffId == ps.StaffId && c.Status == "active"
                && c.EffectiveFrom <= monthEnd && (c.EffectiveTo == null || c.EffectiveTo >= monthStart))
            .OrderBy(c => c.EffectiveFrom)
            .ThenBy(c => c.ContractId)
            .ToListAsync(ct);
        var internships = monthContracts.Where(c => c.EmploymentGroup == ContractRules.Intern).ToList();
        var paidMonthContracts = monthContracts.Where(c => c.EmploymentGroup != ContractRules.Intern).ToList();
        var internshipDates = InternshipDates(internships, monthStart, monthEnd);
        records.RemoveAll(r => internshipDates.Contains(r.WorkDate));
        onCalls.RemoveAll(r => internshipDates.Contains(r.ShiftDate));
        var leaveTypes = await db.LeaveTypes.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct);
        var leaveTypesIsPaid = leaveTypes.ToDictionary(x => x.Code, x => x.IsPaid);
        var publishedPlans = await Vnc.HRMS.Services.PublishedAttendancePlans.Load(db, monthStart, monthEnd, ct);
        var scheduledNightDates = publishedPlans
            .Where(x => x.StaffId == ps.StaffId && x.Shift == "evening")
            .Select(x => x.Date);

        var holidayDates = await db.PublicHolidays.AsNoTracking()
            .Where(h => h.IsActive && h.HolidayDate.Year == monthStart.Year)
            .Select(h => h.HolidayDate).ToListAsync(ct);
        var holidaySet = holidayDates.ToHashSet();
        bool eligibleForAutoHolidays = contract is null || ContractRules.IsPaidHolidayEligible(contract.EmploymentGroup, contract.ContractType);
        IReadOnlySet<DateOnly>? autoPaidHolidays = paidMonthContracts.Count > 0
            ? PayrollPeriodRules.EligibleAutoHolidayDates(holidaySet, paidMonthContracts)
            : (contract is not null
                ? PayrollPeriodRules.EligibleAutoHolidayDates(holidaySet, [contract])
                : null);
        var attMetrics = PayrollPeriodRules.ComputeStaffAttendanceMetrics(
            monthStart, monthEnd, records, onCalls, leaves, leaveTypesIsPaid, scheduledNightDates,
            holidaySet, internshipDates, eligibleForAutoHolidays, autoPaidHolidays);

        string contractScope = contract is null
            ? ContractRules.ScopeNone
            : ContractRules.ResolveLeaveContractScope(contract.EmploymentGroup, contract.ContractType);
        string? contractTransitionNote = null;
        if (monthContracts.Count > 1)
        {
            var segmentsText = monthContracts.Select(c =>
            {
                var segFrom = c.EffectiveFrom < monthStart ? monthStart : c.EffectiveFrom;
                var segTo = c.EffectiveTo.HasValue && c.EffectiveTo.Value < monthEnd ? c.EffectiveTo.Value : monthEnd;
                var segScope = ContractRules.ResolveLeaveContractScope(c.EmploymentGroup, c.ContractType);
                var segLabel = segScope == ContractRules.ScopeProbation && c.ProbationPercent is decimal pct
                    ? $"{ContractRules.ContractScopeLabelVi(segScope)} ({pct:0.##}%)"
                    : ContractRules.ContractScopeLabelVi(segScope);
                return $"{segLabel} ({segFrom:dd/MM}–{segTo:dd/MM})";
            });
            contractTransitionNote = string.Join(" → ", segmentsText);
        }

        var hasUnverifiedProc = await (
            from pa in db.ProcedureAssignments.AsNoTracking()
            join slip in db.ProcedureSlips.AsNoTracking() on pa.SlipId equals slip.SlipId
            where pa.StaffId == ps.StaffId
                && slip.ProcedureDate >= monthStart && slip.ProcedureDate <= monthEnd
                && (slip.Status == null || !ClosedProcedureStatuses.Contains(slip.Status.ToLower()))
            select pa.AssignmentId
        ).AnyAsync(ct);

        var rawAllowances = await db.PayslipAllowances.AsNoTracking()
            .Where(a => a.PayslipId == payslipId)
            .OrderBy(a => a.Name)
            .ToListAsync(ct);
        var split = PayrollPeriodRules.SplitPayslipAllowances(rawAllowances, ps.AllowanceTotal ?? 0m);

        var rawDeductions = await db.PayslipDeductions.AsNoTracking()
            .Where(d => d.PayslipId == payslipId)
            .OrderBy(d => d.DeductionType)
            .ThenBy(d => d.DeductionName)
            .ToListAsync(ct);

        var deductions = rawDeductions.Select(d => new PayslipDeductionItemDto(
            d.PayslipDeductionId,
            d.DeductionType,
            d.DeductionName,
            d.CalculationBase,
            d.RatePercent,
            d.Amount,
            d.Notes
        )).ToList();

        decimal unionFeeDeduction = rawDeductions
            .Where(d => d.DeductionType == "union_fee")
            .Sum(d => d.Amount);
        if (rawDeductions.Count == 0 && (ps.OtherDeduction ?? 0m) > 0m)
        {
            unionFeeDeduction = ps.OtherDeduction ?? 0m;
        }

        if (deductions.Count == 0)
        {
            if ((ps.InsuranceDeduction ?? 0m) > 0m)
            {
                deductions.Add(new PayslipDeductionItemDto(
                    Guid.Empty, "insurance", "Bảo hiểm bắt buộc (BHXH 8% + BHYT 1.5% + BHTN 1%)",
                    ps.InsuranceSalaryBase ?? 0m, PayrollDefaults.EmployeeInsuranceRatePercent, ps.InsuranceDeduction ?? 0m));
            }
            if (unionFeeDeduction > 0m)
            {
                deductions.Add(new PayslipDeductionItemDto(
                    Guid.Empty, "union_fee", "Trừ quỹ Công đoàn", 1m, null, unionFeeDeduction));
            }
            if ((ps.TaxDeduction ?? 0m) > 0m)
            {
                deductions.Add(new PayslipDeductionItemDto(
                    Guid.Empty, "tax", "Thuế thu nhập cá nhân (TNCN)",
                    ps.TaxableIncome ?? 0m, null, ps.TaxDeduction ?? 0m));
            }
        }

        var taxPolicy = await LoadTaxAndInsuranceParametersAsync(monthStart, monthEnd, ct);
        decimal grossPay = ps.GrossPay ?? 0m;
        decimal insBase = ps.InsuranceSalaryBase ?? 0m;
        bool hasInsurance = (ps.InsuranceDeduction ?? 0m) > 0m && insBase > 0m;
        decimal effectivePersonal = (ps.PersonalDeduction ?? 0m) > 0m ? ps.PersonalDeduction!.Value : taxPolicy.PersonalDeduction;
        int depCount = ps.DependentCount ?? staff?.DependentCount ?? 0;
        decimal effectiveDependent = (ps.DependentDeduction ?? 0m) > 0m ? ps.DependentDeduction!.Value : depCount * taxPolicy.DependentDeduction;

        decimal taxableGrossPay = Math.Max(0m, grossPay - split.MaternityPay);
        // Nếu phiếu lương đã lưu TaxableIncome (đã trừ phần chênh OT / phụ trội CN, Lễ miễn thuế TNCN), dựng bảng chi tiết bậc thuế khớp 100% với TaxableIncome đó.
        if (ps.TaxableIncome.HasValue && string.Equals(termsTaxMethod, "progressive", StringComparison.OrdinalIgnoreCase))
        {
            decimal preTaxIns = taxPolicy.DeductInsuranceBeforeTax && hasInsurance ? (ps.InsuranceDeduction ?? 0m) : 0m;
            decimal preTaxUnion = taxPolicy.DeductUnionFeeBeforeTax && unionFeeDeduction > 0m ? unionFeeDeduction : 0m;
            taxableGrossPay = ps.TaxableIncome.Value + effectivePersonal + effectiveDependent + preTaxIns + preTaxUnion;
        }
        else if (ps.TaxableIncome.HasValue
            && string.Equals(termsTaxMethod, "flat_10", StringComparison.OrdinalIgnoreCase)
            && ps.TaxableIncome.Value > 0m)
        {
            decimal preTaxIns = taxPolicy.DeductInsuranceBeforeTax && hasInsurance ? (ps.InsuranceDeduction ?? 0m) : 0m;
            decimal preTaxUnion = taxPolicy.DeductUnionFeeBeforeTax && unionFeeDeduction > 0m ? unionFeeDeduction : 0m;
            decimal reconstructed = string.Equals(taxPolicy.FlatTaxBase, "after_deductions", StringComparison.OrdinalIgnoreCase)
                ? ps.TaxableIncome.Value + preTaxIns + preTaxUnion
                : ps.TaxableIncome.Value;
            if (reconstructed < taxableGrossPay)
            {
                taxableGrossPay = reconstructed;
            }
        }

        var formulaResult = PayrollFormula.Calculate(new PayrollFormulaInput(
            TotalIncome: taxableGrossPay,
            InsuranceSalary: hasInsurance ? insBase : 0m,
            IsUnionMember: unionFeeDeduction > 0m,
            DependentCount: depCount,
            TaxMethod: termsTaxMethod,
            OtherDeductions: 0m,
            InsuranceEmployeeRatePercent: taxPolicy.EmployeeInsuranceRatePercent,
            UnionFeeFixed: unionFeeDeduction > 0m ? unionFeeDeduction : 0m,
            PersonalDeduction: effectivePersonal,
            DependentDeduction: taxPolicy.DependentDeduction,
            FlatThreshold: taxPolicy.FlatThreshold,
            FlatRatePercent: taxPolicy.FlatRatePercent,
            RoundingUnit: taxPolicy.RoundingUnit,
            DeductInsuranceBeforeTax: taxPolicy.DeductInsuranceBeforeTax,
            DeductUnionFeeBeforeTax: taxPolicy.DeductUnionFeeBeforeTax,
            DeductOtherBeforeTax: taxPolicy.DeductOtherBeforeTax,
            FlatTaxBase: taxPolicy.FlatTaxBase,
            Brackets: taxPolicy.Brackets
        ));

        decimal? termsStdDays = salaryTerms is not null ? salaryTerms.StandardWorkingDays : contract?.StandardWorkingDays;
        decimal stdDays = termsStdDays is > 0m ? termsStdDays.Value : PayrollDefaults.StandardWorkingDays;
        string salaryType = salaryTerms?.SalaryType ?? contract?.SalaryType ?? "monthly";
        decimal? termsMonthlySalary = salaryTerms is not null ? salaryTerms.MonthlySalary : contract?.MonthlySalary;
        decimal termsDailyRate = salaryTerms?.DailyRate ?? contract?.DailyRate ?? 0m;
        decimal dailyRate = contract is null
            ? 0m
            : (string.Equals(salaryType, "daily", StringComparison.OrdinalIgnoreCase)
                ? termsDailyRate
                : (stdDays > 0m ? (termsMonthlySalary ?? (termsDailyRate * stdDays)) / stdDays : 0m));

        var (reviewStatus, reviewNote) = PayrollPeriodRules.ParseReviewState(ps.Status, ps.DeptApprovedAt, ps.DeptRejectedReason);
        bool isLocked = (ps.IsLocked ?? false)
            || PayrollPeriodRules.IsLockedStatus(periodLock?.Status);
        bool inquiryOpen = PayrollPeriodRules.IsOpenForInquiry(periodLock?.Status);
        var taxNoteParts = new[] { formulaResult.Step5_Note, formulaResult.Step4_Note }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct()
            .ToArray();
        string? taxCalculationNote = taxNoteParts.Length > 0 ? string.Join(" ", taxNoteParts) : null;
        var taxBrackets = (ps.TaxDeduction ?? 0m) > 0m
            ? formulaResult.Step5_BracketBreakdowns.ToList()
            : [];

        return new PayslipDetailDto(
            PayslipId: ps.PayslipId,
            StaffId: ps.StaffId,
            StaffCode: staff?.StaffCode,
            StaffName: ps.StaffName ?? staff?.FullName,
            DepartmentName: dept?.Name,
            PositionName: position?.Name,
            PayMonth: ps.PayMonth,
            Status: ps.Status,
            IsLocked: isLocked,
            ContractCode: contract?.ContractCode,
            ContractType: ps.ContractType ?? contract?.ContractType,
            SalaryType: salaryType,
            ProbationPercent: contract?.ProbationPercent,
            DailyRate: Math.Round(dailyRate, 2, MidpointRounding.AwayFromZero),
            MonthlySalary: termsMonthlySalary,
            StandardWorkingDays: stdDays,
            TaxMethod: termsTaxMethod,
            IsInsuranceEligible: hasInsurance,
            InsuranceSalaryBase: insBase,
            IsUnionMember: unionFeeDeduction > 0m,
            DependentCount: ps.DependentCount ?? staff?.DependentCount ?? 0,
            WorkDays: ps.WorkDays ?? attMetrics.TotalWorkDays,
            MainWorkDays: attMetrics.MainWorkDays,
            PaidLeaveDays: attMetrics.PaidLeaveDays,
            UnpaidLeaveDays: attMetrics.UnpaidLeaveDays,
            LeaveBreakdown: PayrollPeriodRules.PayslipLeaves(
                attMetrics,
                leaveTypes,
                contractScope,
                hasInsurance || ContractSalaryRules.InsuranceBasis(contract, salaryTerms).HasValue),
            NoonDutyCount: (ps.OnCallDays ?? attMetrics.OnCallDays) <= 0m
                ? 0m
                : (split.NoonDutyCount > 0m || split.EveningDutyCount > 0m ? split.NoonDutyCount : attMetrics.NoonDutyCount),
            EveningDutyCount: (ps.OnCallDays ?? attMetrics.OnCallDays) <= 0m
                ? 0m
                : (split.NoonDutyCount > 0m || split.EveningDutyCount > 0m ? split.EveningDutyCount : attMetrics.EveningDutyCount),
            OvertimeHours: attMetrics.OvertimeHours,
            OnCallDays: ps.OnCallDays ?? attMetrics.OnCallDays,
            BasePay: ps.BasePay ?? 0m,
            NoonDutyPay: split.NoonDutyPay,
            EveningDutyPay: split.EveningDutyPay,
            OvertimePay: split.OvertimePay,
            OnCallPay: split.OnCallPay,
            AllowanceTotal: split.PureAllowanceTotal,
            CommissionTotal: ps.CommissionTotal ?? 0m,
            GrossPay: grossPay,
            InsuranceDeduction: ps.InsuranceDeduction ?? 0m,
            UnionFeeDeduction: unionFeeDeduction,
            // The stored other-deduction total includes the union fee shown separately above.
            OtherDeduction: Math.Max(0m, (ps.OtherDeduction ?? 0m) - unionFeeDeduction),
            PersonalDeduction: ps.PersonalDeduction ?? formulaResult.Step4_PersonalDeductionAmount,
            DependentDeduction: ps.DependentDeduction ?? formulaResult.Step4_DependentDeductionAmount,
            TaxableIncome: ps.TaxableIncome ?? formulaResult.Step4_TaxableIncome,
            TaxDeduction: ps.TaxDeduction ?? 0m,
            NetPay: ps.NetPay ?? 0m,
            HasContract: contract is not null || ps.ContractId.HasValue,
            AttendanceConfirmed: attendanceLocked && !attMetrics.HasUnconfirmedAttendance,
            ProcedureConfirmed: !hasUnverifiedProc,
            ReviewStatus: reviewStatus,
            ReviewNote: reviewNote,
            ReviewedAt: ps.DeptApprovedAt,
            Allowances: split.PureAllowances,
            Deductions: deductions,
            TaxBrackets: taxBrackets,
            TaxCalculationNote: taxCalculationNote,
            OvertimeItems: split.OvertimeItems,
            SiteId: site?.SiteId,
            SiteCode: site?.SiteCode,
            SiteName: site?.Name,
            EmploymentGroup: contract?.EmploymentGroup,
            ContractScope: contractScope,
            ContractTransitionNote: contractTransitionNote,
            InquiryOpen: inquiryOpen
        );
    }

    public void AddPeriod(PayrollLock period)
        => db.PayrollLocks.Add(period);

    private async Task<(
        List<(string InsuranceType, decimal RatePercent)> InsuranceConfigs,
        decimal EmployeeInsuranceRatePercent,
        List<TaxBracketItem> Brackets,
        decimal PersonalDeduction,
        decimal DependentDeduction,
        decimal FlatThreshold,
        decimal FlatRatePercent,
        decimal RoundingUnit,
        bool DeductInsuranceBeforeTax,
        bool DeductUnionFeeBeforeTax,
        bool DeductOtherBeforeTax,
        string FlatTaxBase
    )> LoadTaxAndInsuranceParametersAsync(DateOnly monthStart, DateOnly monthEnd, CancellationToken ct)
    {
        var insConfigs = await db.PayrollInsuranceConfigs.AsNoTracking()
            .Where(i => i.Status == "active"
                && i.Payer == "employee"
                && i.EffectiveFrom <= monthEnd
                && (i.EffectiveTo == null || i.EffectiveTo >= monthStart))
            .OrderByDescending(i => i.EffectiveFrom)
            .Select(i => new { i.InsuranceType, i.RatePercent })
            .ToListAsync(ct);

        var insList = insConfigs
            .GroupBy(x => x.InsuranceType.ToLowerInvariant())
            .Select(g => (g.Key, g.First().RatePercent))
            .ToList();

        decimal empInsRate = insList.Count > 0
            ? insList.Sum(x => x.Item2)
            : PayrollDefaults.EmployeeInsuranceRatePercent;

        var rawBracketRows = await db.PayrollTaxBrackets.AsNoTracking()
            .Where(b => b.Status == "active"
                && b.EffectiveFrom <= monthEnd
                && (b.EffectiveTo == null || b.EffectiveTo >= monthStart))
            .ToListAsync(ct);

        // Nếu trong cùng tháng có 2 bảng biểu thuế hiệu lực chồng lấn, chỉ lấy bảng có EffectiveFrom mới nhất để tránh tính thuế trùng bậc.
        var bracketRows = rawBracketRows.Count > 0
            ? rawBracketRows
                .Where(b => b.EffectiveFrom == rawBracketRows.Max(x => x.EffectiveFrom))
                .OrderBy(b => b.IncomeFrom)
                .ToList()
            : [];

        var brackets = bracketRows.Count > 0
            ? bracketRows.Select((b, idx) => new TaxBracketItem(idx + 1, b.IncomeFrom, b.IncomeTo, b.TaxRatePercent)).ToList()
            : PayrollDefaults.TaxBrackets.ToList();

        var policies = (await db.SystemPolicies.AsNoTracking()
            .Select(p => new { p.PolicyKey, p.PolicyValue })
            .ToListAsync(ct))
            .GroupBy(p => p.PolicyKey)
            .ToDictionary(g => g.Key, g => g.First().PolicyValue);

        static decimal GetDec(Dictionary<string, string> p, string k, decimal fallback)
            => p.TryGetValue(k, out var raw) && decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var val)
                ? val
                : fallback;

        static bool GetBool(Dictionary<string, string> p, string k, bool fallback)
            => p.TryGetValue(k, out var raw) && bool.TryParse(raw, out var val) ? val : fallback;

        var flatBase = policies.TryGetValue("pit_flat_base", out var fb) && !string.IsNullOrWhiteSpace(fb)
            ? fb
            : PayrollDefaults.FlatTaxBase;

        return (
            insList,
            empInsRate,
            brackets,
            GetDec(policies, "tax_personal_deduction", PayrollDefaults.PersonalDeduction),
            GetDec(policies, "tax_dependent_deduction", PayrollDefaults.DependentDeduction),
            GetDec(policies, "tax_flat_threshold", PayrollDefaults.FlatTaxThreshold),
            GetDec(policies, "tax_flat_rate", PayrollDefaults.FlatTaxRatePercent),
            GetDec(policies, "payroll_rounding_unit", PayrollDefaults.RoundingUnit),
            GetBool(policies, "pit_deduct_insurance_before_tax", PayrollDefaults.DeductInsuranceBeforeTax),
            GetBool(policies, "pit_deduct_union_fee_before_tax", PayrollDefaults.DeductUnionFeeBeforeTax),
            GetBool(policies, "pit_deduct_other_before_tax", PayrollDefaults.DeductOtherBeforeTax),
            flatBase
        );
    }

    // Phiếu lương hiển thị cho nhân viên từ khi kế toán xác nhận (phát hành) đến sau khi chốt.
    private static readonly string[] ReleasedPeriodStatuses = PayrollPeriodRules.ReleasedStatuses;

    public async Task<Guid?> FindStaffIdByUserIdAsync(Guid userId, CancellationToken ct)
    {
        return await db.Staff.AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.StaffId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<MyPayslipSummaryDto>> ListFinalizedPayslipsByStaffAsync(
        Guid staffId, int? year, CancellationToken ct)
    {
        var yearPrefix = year.HasValue ? $"{year.Value:D4}-" : null;

        var rows = await (
            from ps in db.Payslips.AsNoTracking()
            join period in db.PayrollLocks.AsNoTracking() on ps.PayMonth equals period.PayMonth
            where ps.StaffId == staffId
                && period.Status != null
                && ReleasedPeriodStatuses.Contains(period.Status.ToLower())
                && (ps.IsLocked == true || (ps.Status != null && ReleasedPeriodStatuses.Contains(ps.Status.ToLower())))
                && (yearPrefix == null || ps.PayMonth.StartsWith(yearPrefix))
            orderby ps.PayMonth descending
            select new
            {
                ps.PayslipId,
                ps.PayMonth,
                FinalizedAt = ps.FinalizedAt ?? ps.LockedAt ?? period.LockedAt,
                WorkDays = ps.WorkDays ?? 0m,
                BasePay = ps.BasePay ?? 0m,
                AllowanceTotal = ps.AllowanceTotal ?? 0m,
                CommissionTotal = ps.CommissionTotal ?? 0m,
                GrossPay = ps.GrossPay ?? 0m,
                InsuranceDeduction = ps.InsuranceDeduction ?? 0m,
                TaxDeduction = ps.TaxDeduction ?? 0m,
                OtherDeduction = ps.OtherDeduction ?? 0m,
                NetPay = ps.NetPay ?? 0m,
                PeriodStatus = period.Status
            }
        ).ToListAsync(ct);

        return rows.Select(r => new MyPayslipSummaryDto(
            PayslipId: r.PayslipId,
            PayMonth: r.PayMonth,
            FinalizedAt: r.FinalizedAt,
            WorkDays: r.WorkDays,
            BasePay: r.BasePay,
            AllowanceTotal: r.AllowanceTotal,
            CommissionTotal: r.CommissionTotal,
            GrossPay: r.GrossPay,
            TotalDeductions: r.InsuranceDeduction + r.TaxDeduction + r.OtherDeduction,
            NetPay: r.NetPay,
            InquiryOpen: PayrollPeriodRules.IsOpenForInquiry(r.PeriodStatus)
        )).ToList();
    }

    public Task<Payslip?> FindPayslipByIdAsync(Guid payslipId, CancellationToken ct)
        => db.Payslips.AsNoTracking().SingleOrDefaultAsync(x => x.PayslipId == payslipId, ct);

    public Task<Payslip?> FindPayslipByMonthAndStaffAsync(string payMonth, Guid staffId, CancellationToken ct)
        => db.Payslips.AsNoTracking().SingleOrDefaultAsync(x => x.PayMonth == payMonth && x.StaffId == staffId, ct);

    public Task<List<PayslipDeduction>> GetPayslipDeductionsAsync(Guid payslipId, CancellationToken ct)
        => db.PayslipDeductions.AsNoTracking()
            .Where(d => d.PayslipId == payslipId)
            .OrderBy(d => d.DeductionType)
            .ThenBy(d => d.DeductionName)
            .ToListAsync(ct);

    public async Task<bool> IsUnpaidInternOnlyInMonthAsync(Guid staffId, string payMonth, CancellationToken ct)
    {
        var (y, m) = PayrollPeriodRules.ParsePayMonth(payMonth);
        var monthStart = new DateOnly(y, m, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var groups = await db.Contracts.AsNoTracking()
            .Where(c => c.StaffId == staffId
                && c.Status == "active"
                && c.EffectiveFrom <= monthEnd
                && (c.EffectiveTo == null || c.EffectiveTo >= monthStart))
            .Select(c => c.EmploymentGroup)
            .ToListAsync(ct);

        return groups.Count > 0 && groups.All(g => g == ContractRules.Intern);
    }
}
