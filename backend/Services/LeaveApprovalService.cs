using System.Data;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Common.Utils;
using Vnc.HRMS.DTOs.LaborPolicy;
using Vnc.HRMS.DTOs.Leave;
using Vnc.HRMS.Models;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Security;
using Vnc.HRMS.Services.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Services;

public sealed class LeaveApprovalService(
    AppDbContext db,
    IAuditLogHelper auditHelper,
    ILaborPolicyService? policyService = null) : ILeaveApprovalService
{
    private static readonly Dictionary<string, string> LeaveTypeDisplayNames = new(StringComparer.OrdinalIgnoreCase)
    {
        { "annual", "Nghỉ phép năm" },
        { "personal_paid", "Nghỉ việc riêng (hưởng lương)" },
        { "sick", "Nghỉ ốm đau" },
        { "maternity", "Nghỉ thai sản" },
        { "unpaid", "Nghỉ không lương" },
        { "other", "Nghỉ chế độ khác" }
    };

    public async Task<IReadOnlyList<LeaveApprovalSummaryDto>> GetQueueAsync(
        Guid currentUserId,
        string currentUserRole,
        LeaveApprovalFilter filter,
        CancellationToken ct)
    {
        var managerDeptId = await ResolveManagerDepartmentIdAsync(currentUserId, currentUserRole, ct);

        // Department Head is restricted strictly to their own department (GB-41)
        if (string.Equals(currentUserRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
        {
            if (!managerDeptId.HasValue)
            {
                return Array.Empty<LeaveApprovalSummaryDto>();
            }
        }

        var query = db.LeaveRequests.AsNoTracking();

        // 1. Department Scope Filter
        if (string.Equals(currentUserRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(l => l.DepartmentId == managerDeptId.Value);
        }
        else if (filter.DepartmentId.HasValue)
        {
            query = query.Where(l => l.DepartmentId == filter.DepartmentId.Value);
        }

        // 2. Status Filter (default "pending" for queue, or "all", "approved", "rejected")
        var statusFilter = filter.Status?.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(statusFilter) && statusFilter != "all")
        {
            query = query.Where(l => l.Status == statusFilter);
        }

        // 3. Leave Type Filter
        if (!string.IsNullOrWhiteSpace(filter.LeaveType) && filter.LeaveType != "all")
        {
            var lt = filter.LeaveType.Trim().ToLowerInvariant();
            query = query.Where(l => l.LeaveType == lt);
        }

        // 4. Date Range Filter
        if (filter.FromDate.HasValue)
        {
            query = query.Where(l => l.EndDate >= filter.FromDate.Value);
        }
        if (filter.ToDate.HasValue)
        {
            query = query.Where(l => l.StartDate <= filter.ToDate.Value);
        }

        var rawList = await (
            from lr in query
            join s in db.Staff.AsNoTracking() on lr.StaffId equals s.StaffId
            join d in db.Departments.AsNoTracking() on lr.DepartmentId equals d.DepartmentId
            join p in db.Positions.AsNoTracking() on s.PositionId equals p.PositionId into posGroup
            from pos in posGroup.DefaultIfEmpty()
            join appStaff in db.Staff.AsNoTracking() on lr.ApprovedBy equals appStaff.StaffId into appGroup
            from approver in appGroup.DefaultIfEmpty()
            orderby lr.CreatedAt descending
            select new
            {
                lr.RequestId,
                lr.StaffId,
                s.StaffCode,
                s.FullName,
                lr.DepartmentId,
                DepartmentName = d.Name,
                PositionName = pos != null ? pos.Name : null,
                lr.LeaveType,
                lr.PolicyRuleId,
                lr.HalfDaySession,
                lr.StartDate,
                lr.EndDate,
                TotalDays = lr.TotalDays ?? 0m,
                lr.Reason,
                lr.AttachmentUrl,
                Status = lr.Status ?? "pending",
                lr.CreatedAt,
                ApprovedByName = approver != null ? approver.FullName : null,
                lr.ApprovedAt,
                lr.RejectedReason
            }
        ).ToListAsync(ct);

        // In-memory text search for staff name / staff code
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim().ToLowerInvariant();
            rawList = rawList.Where(x =>
                x.StaffCode.ToLowerInvariant().Contains(search) ||
                x.FullName.ToLowerInvariant().Contains(search)
            ).ToList();
        }

        if (rawList.Count == 0)
        {
            return Array.Empty<LeaveApprovalSummaryDto>();
        }

        var staffIds = rawList.Select(x => x.StaffId).Distinct().ToList();
        var minDate = rawList.Min(x => x.StartDate);
        var maxDate = rawList.Max(x => x.EndDate);

        // Pre-fetch shifts in the date window to detect shift conflicts (GB-46)
        var shifts = await db.OnCallShifts.AsNoTracking()
            .Where(s => staffIds.Contains(s.StaffId) &&
                        s.ShiftDate >= minDate &&
                        s.ShiftDate <= maxDate &&
                        s.Status != "rejected")
            .Select(s => new { s.StaffId, s.ShiftDate, s.ShiftCategory })
            .ToListAsync(ct);

        // Pre-fetch other approved leaves to detect overlap (GB-46, half-day aware)
        var approvedLeaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => staffIds.Contains(l.StaffId) &&
                        l.Status == "approved" &&
                        l.StartDate <= maxDate &&
                        l.EndDate >= minDate)
            .Select(l => new { l.RequestId, l.StaffId, l.StartDate, l.EndDate, l.HalfDaySession })
            .ToListAsync(ct);

        // Pre-fetch used annual leave for these staff in the current year (GB-17)
        var currentYear = DateTime.UtcNow.Year;
        var annualUsed = await db.LeaveRequests.AsNoTracking()
            .Where(l => staffIds.Contains(l.StaffId) &&
                        l.Status == "approved" &&
                        l.LeaveType == "annual" &&
                        l.StartDate.Year == currentYear)
            .GroupBy(l => l.StaffId)
            .Select(g => new { StaffId = g.Key, Used = g.Sum(x => x.TotalDays ?? 0m) })
            .ToDictionaryAsync(x => x.StaffId, x => x.Used, ct);

        // Batch-fetch quota summaries grouped by year to eliminate N+1 queries (LV-04)
        var quotaByStaffAndYear = new Dictionary<(Guid StaffId, int Year), StaffLeaveQuotaSummaryDto>();
        if (policyService is not null)
        {
            var annualItemsByYear = rawList
                .Where(x => string.Equals(x.LeaveType, "annual", StringComparison.OrdinalIgnoreCase))
                .GroupBy(x => x.StartDate.Year);
            foreach (var grp in annualItemsByYear)
            {
                var batchIds = grp.Select(x => x.StaffId).Distinct().ToList();
                var batch = await policyService.GetStaffQuotaSummariesBatchAsync(batchIds, grp.Key, ct);
                foreach (var kv in batch)
                {
                    quotaByStaffAndYear[(kv.Key, grp.Key)] = kv.Value;
                }
            }
        }

        var ruleIds = rawList.Where(x => x.PolicyRuleId.HasValue).Select(x => x.PolicyRuleId!.Value).Distinct().ToList();
        var ruleMap = ruleIds.Count > 0
            ? await db.LeavePolicyRules.AsNoTracking()
                .Where(r => ruleIds.Contains(r.RuleId))
                .ToDictionaryAsync(r => r.RuleId, r => r.Name, ct)
            : new Dictionary<Guid, string>();

        var publishedPlans = await PublishedAttendancePlans.Load(db, minDate, maxDate, ct);

        var result = new List<LeaveApprovalSummaryDto>(rawList.Count);
        foreach (var item in rawList)
        {
            var conflictOnCall = shifts.Where(s =>
                s.StaffId == item.StaffId &&
                s.ShiftDate >= item.StartDate &&
                s.ShiftDate <= item.EndDate).Count();

            var conflictRoster = publishedPlans.Count(p =>
                p.StaffId == item.StaffId &&
                p.Date >= item.StartDate &&
                p.Date <= item.EndDate);

            int totalShiftConflicts = conflictOnCall + conflictRoster;

            var itemSess = string.IsNullOrWhiteSpace(item.HalfDaySession) ? "full" : item.HalfDaySession.Trim().ToLowerInvariant();
            var conflictLeaves = approvedLeaves.Where(l =>
                l.StaffId == item.StaffId &&
                l.RequestId != item.RequestId &&
                l.StartDate <= item.EndDate &&
                l.EndDate >= item.StartDate &&
                !AreComplementaryHalfDayLeaves(item.StartDate, item.EndDate, itemSess, l.StartDate, l.EndDate, l.HalfDaySession)).ToList();

            decimal? annualBalance = null;
            if (string.Equals(item.LeaveType, "annual", StringComparison.OrdinalIgnoreCase))
            {
                if (policyService is not null && quotaByStaffAndYear.TryGetValue((item.StaffId, item.StartDate.Year), out var q))
                {
                    // Remaining before approving pending requests
                    annualBalance = q.TotalEntitlementDays - q.UsedApprovedDays;
                }
                else
                {
                    annualUsed.TryGetValue(item.StaffId, out var used);
                    var (_, _, rem) = LeaveApprovalRules.ComputeAnnualLeave(used);
                    annualBalance = rem;
                }
            }

            LeaveTypeDisplayNames.TryGetValue(item.LeaveType, out var typeDisplayName);
            typeDisplayName ??= item.LeaveType;
            if (item.PolicyRuleId.HasValue && ruleMap.TryGetValue(item.PolicyRuleId.Value, out var subName))
            {
                typeDisplayName = $"{typeDisplayName} · {subName}";
            }
            if (item.HalfDaySession is "morning") typeDisplayName += " (Ca sáng)";
            else if (item.HalfDaySession is "afternoon") typeDisplayName += " (Ca chiều)";

            result.Add(new LeaveApprovalSummaryDto(
                item.RequestId,
                item.StaffId,
                item.StaffCode,
                item.FullName,
                item.DepartmentId,
                item.DepartmentName,
                item.PositionName,
                item.LeaveType,
                typeDisplayName,
                item.StartDate,
                item.EndDate,
                item.TotalDays,
                item.Reason,
                item.AttachmentUrl,
                item.Status,
                item.CreatedAt,
                item.ApprovedByName,
                item.ApprovedAt,
                item.RejectedReason,
                annualBalance,
                totalShiftConflicts > 0,
                totalShiftConflicts,
                conflictLeaves.Count > 0
            ));
        }

        return result;
    }

    public async Task<LeaveApprovalDetailDto> GetDetailAsync(
        Guid currentUserId,
        string currentUserRole,
        Guid requestId,
        CancellationToken ct)
    {
        var managerDeptId = await ResolveManagerDepartmentIdAsync(currentUserId, currentUserRole, ct);

        var lr = await db.LeaveRequests.AsNoTracking().FirstOrDefaultAsync(x => x.RequestId == requestId, ct)
            ?? throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");

        LeaveApprovalRules.EnsureDepartmentAuthority(currentUserRole, managerDeptId, lr.DepartmentId);

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == lr.StaffId, ct)
            ?? throw new AppException(404, "Không tìm thấy thông tin nhân viên xin nghỉ.");

        var dept = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == lr.DepartmentId, ct);
        var position = staff.PositionId.HasValue
            ? await db.Positions.AsNoTracking().FirstOrDefaultAsync(p => p.PositionId == staff.PositionId.Value, ct)
            : null;

        string? approverName = null;
        if (lr.ApprovedBy.HasValue)
        {
            var appStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == lr.ApprovedBy.Value || s.UserId == lr.ApprovedBy.Value, ct);
            approverName = appStaff?.FullName;
        }

        // Shifts & Procedure conflicts
        var conflictingShifts = await db.OnCallShifts.AsNoTracking()
            .Where(s => s.StaffId == lr.StaffId &&
                        s.ShiftDate >= lr.StartDate &&
                        s.ShiftDate <= lr.EndDate &&
                        s.Status != "rejected" &&
                        s.Status != "cancelled")
            .OrderBy(s => s.ShiftDate)
            .Select(s => $"Ca trực {s.ShiftCategory} - {s.ShiftDate:dd/MM/yyyy}")
            .ToListAsync(ct);

        var rosterPlans = await PublishedAttendancePlans.Load(db, lr.StartDate, lr.EndDate, ct);
        foreach (var rp in rosterPlans.Where(p => p.StaffId == lr.StaffId).OrderBy(p => p.Date))
        {
            conflictingShifts.Add($"Lịch tuần đã chốt: Ca {ScheduleRules.ShiftName(rp.Shift)} ({rp.Date:dd/MM/yyyy})");
        }

        var procConflicts = await (
            from a in db.ProcedureAssignments.AsNoTracking()
            join sl in db.ProcedureSlips.AsNoTracking() on a.SlipId equals sl.SlipId
            join sv in db.ProcedureServices.AsNoTracking() on sl.ServiceId equals sv.ServiceId
            where a.StaffId == lr.StaffId
                  && sl.ProcedureDate >= lr.StartDate
                  && sl.ProcedureDate <= lr.EndDate
                  && sl.Status != "cancelled" && sl.Status != "rejected" && sl.Status != "completed"
            select $"Phiếu thủ thuật {sl.SlipNumber} - {sv.ServiceName} ({sl.ProcedureDate:dd/MM/yyyy})"
        ).ToListAsync(ct);
        conflictingShifts.AddRange(procConflicts);

        // Leave conflict
        var conflictingLeaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.StaffId == lr.StaffId &&
                        l.RequestId != lr.RequestId &&
                        l.Status == "approved" &&
                        l.StartDate <= lr.EndDate &&
                        l.EndDate >= lr.StartDate)
            .OrderBy(l => l.StartDate)
            .Select(l => $"Đơn {l.LeaveType} ({l.StartDate:dd/MM/yyyy} - {l.EndDate:dd/MM/yyyy})")
            .ToListAsync(ct);

        // Annual leave balance (dynamic quota with seniority & hazard tier)
        decimal entitlement;
        decimal used;
        decimal remaining;
        if (policyService is not null)
        {
            var quota = await policyService.GetStaffQuotaSummaryAsync(lr.StaffId, lr.StartDate.Year, ct);
            entitlement = quota.TotalEntitlementDays;
            used = quota.UsedApprovedDays;
            remaining = quota.TotalEntitlementDays - quota.UsedApprovedDays;
        }
        else
        {
            var currentYear = DateTime.UtcNow.Year;
            var usedDays = await db.LeaveRequests.AsNoTracking()
                .Where(l => l.StaffId == lr.StaffId &&
                            l.Status == "approved" &&
                            l.LeaveType == "annual" &&
                            l.StartDate.Year == currentYear)
                .SumAsync(l => l.TotalDays ?? 0m, ct);
            (entitlement, used, remaining) = LeaveApprovalRules.ComputeAnnualLeave(usedDays);
        }

        LeaveTypeDisplayNames.TryGetValue(lr.LeaveType, out var typeDisplayName);
        typeDisplayName ??= lr.LeaveType;
        if (lr.PolicyRuleId.HasValue)
        {
            var subName = await db.LeavePolicyRules.AsNoTracking()
                .Where(r => r.RuleId == lr.PolicyRuleId.Value)
                .Select(r => r.Name)
                .FirstOrDefaultAsync(ct);
            if (!string.IsNullOrWhiteSpace(subName))
            {
                typeDisplayName = $"{typeDisplayName} · {subName}";
            }
        }
        if (lr.HalfDaySession is "morning") typeDisplayName += " (Ca sáng)";
        else if (lr.HalfDaySession is "afternoon") typeDisplayName += " (Ca chiều)";

        return new LeaveApprovalDetailDto(
            lr.RequestId,
            lr.StaffId,
            staff.StaffCode,
            staff.FullName,
            staff.Email,
            staff.Phone,
            lr.DepartmentId,
            dept?.Name ?? "Khoa phòng",
            position?.Name,
            lr.LeaveType,
            typeDisplayName,
            lr.StartDate,
            lr.EndDate,
            lr.TotalDays ?? 0m,
            lr.Reason,
            lr.AttachmentUrl,
            lr.Status ?? "pending",
            lr.CreatedAt,
            approverName,
            lr.ApprovedAt,
            lr.RejectedReason,
            entitlement,
            used,
            remaining,
            conflictingShifts.Count > 0,
            conflictingShifts,
            conflictingLeaves.Count > 0,
            conflictingLeaves
        );
    }

    public async Task<LeaveApprovalDetailDto> ApproveAsync(
        Guid currentUserId,
        string currentUserRole,
        Guid requestId,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var managerDeptId = await ResolveManagerDepartmentIdAsync(currentUserId, currentUserRole, ct);

        var lr = await db.LeaveRequests.FirstOrDefaultAsync(x => x.RequestId == requestId, ct)
            ?? throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");

        var approverStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == currentUserId, ct);
        if (approverStaff is not null && approverStaff.StaffId == lr.StaffId)
            throw new AppException(403, "Bạn không thể tự phê duyệt đơn nghỉ phép của chính mình.");

        var allowHrSubstitute = await CanHrSubstituteApproveAsync(currentUserRole, lr.DepartmentId, lr.StaffId, ct);
        LeaveApprovalRules.EnsureApprovalAuthority(currentUserRole, managerDeptId, lr.DepartmentId, allowHrSubstitute);
        LeaveApprovalRules.EnsurePendingStatus(lr.Status);
        await EnsurePayrollMonthsUnlockedAsync(lr.StartDate, lr.EndDate, "phê duyệt", ct);

        var requesterStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == lr.StaffId, ct);
        if (requesterStaff is null || !string.Equals(requesterStaff.Status, "active", StringComparison.OrdinalIgnoreCase))
            throw new AppException(409, "Nhân sự không còn ở trạng thái đang làm việc (active), không thể phê duyệt đơn nghỉ.");

        // Re-check overlapping approved leaves inside the Serializable transaction (half-day aware)
        var existingApproved = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.StaffId == lr.StaffId
                        && l.RequestId != lr.RequestId
                        && l.Status == "approved"
                        && l.StartDate <= lr.EndDate
                        && l.EndDate >= lr.StartDate)
            .Select(l => new { l.StartDate, l.EndDate, l.HalfDaySession })
            .ToListAsync(ct);

        var lrSess = string.IsNullOrWhiteSpace(lr.HalfDaySession) ? "full" : lr.HalfDaySession.Trim().ToLowerInvariant();
        if (existingApproved.Any(ex => !AreComplementaryHalfDayLeaves(lr.StartDate, lr.EndDate, lrSess, ex.StartDate, ex.EndDate, ex.HalfDaySession)))
        {
            throw new AppException(409, "Nhân viên đã có đơn nghỉ phép đã duyệt trùng ngày / buổi trong khoảng thời gian này.");
        }

        if (policyService is not null)
        {
            if (lr.PolicyRuleId.HasValue)
            {
                var rule = await db.LeavePolicyRules.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.RuleId == lr.PolicyRuleId.Value, ct);
                if (rule is not null)
                {
                    var (scopes, isInsured) = await policyService.ResolveStaffContractEligibilityInRangeAsync(lr.StaffId, lr.StartDate, lr.EndDate, ct);
                    var mismatched = scopes.FirstOrDefault(sc => !ContractRules.RuleMatchesStaffContract(rule.ApplicableContractScopes, rule.PayerType, sc, isInsured));
                    if (mismatched is not null)
                    {
                        throw new AppException(400, mismatched == ContractRules.ScopeNone
                            ? $"Không thể duyệt đơn: nhân sự không có hợp đồng đang hiệu lực phủ toàn bộ khoảng nghỉ cho chế độ '{rule.Name}'."
                            : $"Không thể duyệt đơn: chế độ '{rule.Name}' không áp dụng cho nhóm hợp đồng '{ContractRules.ContractScopeLabelVi(mismatched)}'.");
                    }
                }
            }

            if (string.Equals(lr.LeaveType, "annual", StringComparison.OrdinalIgnoreCase))
            {
                var holidays = await policyService.GetHolidayDatesInRangeAsync(lr.StartDate, lr.EndDate, ct);
                for (int y = lr.StartDate.Year; y <= lr.EndDate.Year; y++)
                {
                    var segStart = lr.StartDate.Year == y ? lr.StartDate : new DateOnly(y, 1, 1);
                    var segEnd = lr.EndDate.Year == y ? lr.EndDate : new DateOnly(y, 12, 31);
                    var segDays = (lr.StartDate.Year == lr.EndDate.Year && lr.TotalDays.HasValue)
                        ? lr.TotalDays.Value
                        : LaborPolicyService.CountLeaveDaysWithPolicy(segStart, segEnd, "working_days", lr.HalfDaySession, holidays).Days;

                    var quota = await policyService.GetStaffQuotaSummaryAsync(lr.StaffId, y, ct);
                    if (!quota.IsAnnualLeaveEligible)
                    {
                        throw new AppException(400, $"Không thể duyệt đơn nghỉ phép năm: {quota.IneligibleReason ?? "hợp đồng hiện tại không áp dụng quỹ phép năm."}");
                    }
                    var availableBeforeThis = quota.TotalEntitlementDays - quota.UsedApprovedDays;
                    if (segDays > availableBeforeThis)
                    {
                        throw new AppException(400, $"Không thể duyệt đơn: số ngày nghỉ phép năm {y} ({segDays:0.#} ngày) vượt số dư phép còn lại ({Math.Max(0m, availableBeforeThis):0.#} / {quota.TotalEntitlementDays:0.#} ngày).");
                    }
                }
            }
        }

        var approverStaffId = approverStaff?.StaffId ?? currentUserId;

        lr.Status = "approved";
        lr.ApprovedBy = approverStaffId;
        lr.ApprovedAt = DateTime.UtcNow;
        lr.RejectedReason = null;
        lr.UpdatedAt = DateTime.UtcNow;

        var oldSnapshot = new { Status = "pending" };
        var newSnapshot = new
        {
            Status = "approved",
            ApprovedBy = approverStaffId,
            ApprovedAt = lr.ApprovedAt,
            ApprovedBySubstituteHr = allowHrSubstitute
        };

        auditHelper.Log("approve", "LeaveRequest", lr.RequestId, oldSnapshot, newSnapshot);

        // Notify HR Manager and Employee
        var hrUsers = await db.Users.AsNoTracking()
            .Where(u => u.Role == AccountRoles.HrManager && u.AccountStatus == "active")
            .ToListAsync(ct);

        var approverLabel = allowHrSubstitute ? "Quản lý nhân sự (duyệt thay)" : "Trưởng khoa";
        foreach (var hr in hrUsers)
        {
            if (hr.UserId == currentUserId) continue;
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = hr.UserId,
                SenderService = "LeaveApproval",
                Type = "leave_approved",
                Title = "Đơn nghỉ phép đã được phê duyệt",
                Body = $"{approverLabel} {approverStaff?.FullName ?? "quản lý"} đã duyệt đơn nghỉ phép của {requesterStaff.FullName} ({lr.StartDate:dd/MM/yyyy} - {lr.EndDate:dd/MM/yyyy}).",
                ActionUrl = "/leave-approvals",
                EntityType = "LeaveRequest",
                EntityId = lr.RequestId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        if (requesterStaff.UserId != Guid.Empty)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = requesterStaff.UserId,
                SenderService = "LeaveApproval",
                Type = "leave_approved",
                Title = "Đơn xin nghỉ phép đã được phê duyệt",
                Body = $"Đơn xin nghỉ phép từ ngày {lr.StartDate:dd/MM/yyyy} đến {lr.EndDate:dd/MM/yyyy} đã được {approverLabel} {approverStaff?.FullName ?? ""} phê duyệt.",
                ActionUrl = "/me/leave-requests",
                EntityType = "LeaveRequest",
                EntityId = lr.RequestId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetDetailAsync(currentUserId, currentUserRole, requestId, ct);
    }

    public async Task<LeaveApprovalDetailDto> RejectAsync(
        Guid currentUserId,
        string currentUserRole,
        Guid requestId,
        RejectLeaveRequestDto input,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var managerDeptId = await ResolveManagerDepartmentIdAsync(currentUserId, currentUserRole, ct);

        var lr = await db.LeaveRequests.FirstOrDefaultAsync(x => x.RequestId == requestId, ct)
            ?? throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");

        var approverStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == currentUserId, ct);
        if (approverStaff is not null && approverStaff.StaffId == lr.StaffId)
            throw new AppException(403, "Bạn không thể tự từ chối đơn nghỉ phép của chính mình.");

        var allowHrSubstitute = await CanHrSubstituteApproveAsync(currentUserRole, lr.DepartmentId, lr.StaffId, ct);
        LeaveApprovalRules.EnsureApprovalAuthority(currentUserRole, managerDeptId, lr.DepartmentId, allowHrSubstitute);
        LeaveApprovalRules.EnsurePendingStatus(lr.Status);
        await EnsurePayrollMonthsUnlockedAsync(lr.StartDate, lr.EndDate, "từ chối", ct);

        var reason = LeaveApprovalRules.ValidateAndNormalizeRejectReason(input.RejectedReason);

        var approverStaffId = approverStaff?.StaffId ?? currentUserId;

        lr.Status = "rejected";
        lr.ApprovedBy = approverStaffId;
        lr.ApprovedAt = DateTime.UtcNow;
        lr.RejectedReason = reason;
        lr.UpdatedAt = DateTime.UtcNow;

        var oldSnapshot = new { Status = "pending" };
        var newSnapshot = new
        {
            Status = "rejected",
            ApprovedBy = approverStaffId,
            ApprovedAt = lr.ApprovedAt,
            RejectedReason = reason,
            RejectedBySubstituteHr = allowHrSubstitute
        };

        auditHelper.Log("reject", "LeaveRequest", lr.RequestId, oldSnapshot, newSnapshot);

        // Notify HR Manager and Employee
        var requesterStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == lr.StaffId, ct);
        var hrUsers = await db.Users.AsNoTracking()
            .Where(u => u.Role == AccountRoles.HrManager && u.AccountStatus == "active")
            .ToListAsync(ct);

        var approverLabel = allowHrSubstitute ? "Quản lý nhân sự (xử lý thay)" : "Trưởng khoa";
        foreach (var hr in hrUsers)
        {
            if (hr.UserId == currentUserId) continue;
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = hr.UserId,
                SenderService = "LeaveApproval",
                Type = "leave_rejected",
                Title = "Đơn nghỉ phép đã bị từ chối",
                Body = $"{approverLabel} {approverStaff?.FullName ?? "quản lý"} đã từ chối đơn nghỉ phép của {requesterStaff?.FullName ?? "nhân viên"}. Lý do: {reason}",
                ActionUrl = "/leave-approvals",
                EntityType = "LeaveRequest",
                EntityId = lr.RequestId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        if (requesterStaff != null && requesterStaff.UserId != Guid.Empty)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = requesterStaff.UserId,
                SenderService = "LeaveApproval",
                Type = "leave_rejected",
                Title = "Đơn xin nghỉ phép của bạn đã bị từ chối",
                Body = $"Đơn xin nghỉ phép từ ngày {lr.StartDate:dd/MM/yyyy} đến {lr.EndDate:dd/MM/yyyy} đã bị từ chối. Lý do: {reason}",
                ActionUrl = "/me/leave-requests",
                EntityType = "LeaveRequest",
                EntityId = lr.RequestId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetDetailAsync(currentUserId, currentUserRole, requestId, ct);
    }

    public async Task<LeaveApprovalDetailDto> AdjustApprovedAsync(
        Guid currentUserId,
        string currentUserRole,
        Guid requestId,
        AdjustApprovedLeaveRequestDto input,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var managerDeptId = await ResolveManagerDepartmentIdAsync(currentUserId, currentUserRole, ct);
        var lr = await db.LeaveRequests.FirstOrDefaultAsync(x => x.RequestId == requestId, ct)
            ?? throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");

        var approverStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == currentUserId, ct);
        if (approverStaff is not null && approverStaff.StaffId == lr.StaffId)
            throw new AppException(403, "Bạn không thể tự điều chỉnh đơn nghỉ phép của chính mình ở màn hình phê duyệt.");

        LeaveApprovalRules.EnsureDepartmentAuthority(currentUserRole, managerDeptId, lr.DepartmentId);

        if (!string.Equals(lr.Status, "approved", StringComparison.OrdinalIgnoreCase))
            throw new AppException(409, "Chỉ có thể hủy hoặc rút ngắn đơn nghỉ phép đang ở trạng thái Đã duyệt.");

        var reason = input.Reason?.Trim() ?? "";
        if (reason.Length < 5 || reason.Length > 500)
            throw new AppException(400, "Vui lòng nhập lý do hủy/rút ngắn đơn (từ 5 đến 500 ký tự).");

        var action = (input.Action ?? "").Trim().ToLowerInvariant();
        if (action is not ("cancel" or "shorten"))
            throw new AppException(400, "Hành động không hợp lệ (chỉ hỗ trợ 'cancel' hoặc 'shorten').");

        await EnsurePayrollMonthsUnlockedAsync(lr.StartDate, lr.EndDate, action == "cancel" ? "hủy" : "rút ngắn", ct);

        var oldSnapshot = new { lr.Status, lr.StartDate, lr.EndDate, lr.TotalDays };

        if (action == "cancel")
        {
            lr.Status = "withdrawn";
            lr.RejectedReason = $"[Hủy đơn đã duyệt] {reason}";
            lr.UpdatedAt = DateTime.UtcNow;

            auditHelper.Log("cancel_approved_leave", "LeaveRequest", lr.RequestId, oldSnapshot, new
            {
                lr.Status,
                Reason = reason,
                AdjustedBy = currentUserId
            });
        }
        else
        {
            if (!input.NewEndDate.HasValue || input.NewEndDate.Value < lr.StartDate || input.NewEndDate.Value >= lr.EndDate)
                throw new AppException(400, $"Ngày kết thúc mới phải nằm từ {lr.StartDate:dd/MM/yyyy} đến trước {lr.EndDate:dd/MM/yyyy}.");

            string countingMode = "working_days";
            if (lr.PolicyRuleId.HasValue)
            {
                countingMode = await db.LeavePolicyRules.AsNoTracking()
                    .Where(r => r.RuleId == lr.PolicyRuleId.Value)
                    .Select(r => r.CountingMode)
                    .FirstOrDefaultAsync(ct) ?? "working_days";
            }
            else if (string.Equals(lr.LeaveType, "maternity", StringComparison.OrdinalIgnoreCase))
            {
                countingMode = "calendar_days";
            }

            IReadOnlySet<DateOnly> holidays = policyService is not null
                ? await policyService.GetHolidayDatesInRangeAsync(lr.StartDate, input.NewEndDate.Value, ct)
                : new HashSet<DateOnly>();

            var (newDays, _, _) = LaborPolicyService.CountLeaveDaysWithPolicy(
                lr.StartDate, input.NewEndDate.Value, countingMode, lr.HalfDaySession, holidays);
            if (newDays <= 0m)
                throw new AppException(400, "Khoảng ngày sau khi rút ngắn không còn ngày tính nghỉ hợp lệ. Hãy chọn Hủy toàn bộ đơn.");

            lr.EndDate = input.NewEndDate.Value;
            lr.TotalDays = newDays;
            lr.Reason = string.IsNullOrWhiteSpace(lr.Reason)
                ? $"[Rút ngắn đến {lr.EndDate:dd/MM/yyyy}] {reason}"
                : $"{lr.Reason} | [Rút ngắn đến {lr.EndDate:dd/MM/yyyy}: {reason}]";
            lr.UpdatedAt = DateTime.UtcNow;

            auditHelper.Log("shorten_approved_leave", "LeaveRequest", lr.RequestId, oldSnapshot, new
            {
                lr.EndDate,
                lr.TotalDays,
                Reason = reason,
                AdjustedBy = currentUserId
            });
        }

        var requesterStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == lr.StaffId, ct);
        if (requesterStaff != null && requesterStaff.UserId != Guid.Empty)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = requesterStaff.UserId,
                SenderService = "LeaveApproval",
                Type = action == "cancel" ? "leave_cancelled" : "leave_shortened",
                Title = action == "cancel" ? "Đơn nghỉ phép đã duyệt được hủy" : "Đơn nghỉ phép đã được rút ngắn",
                Body = action == "cancel"
                    ? $"Đơn nghỉ phép ({oldSnapshot.StartDate:dd/MM/yyyy} – {oldSnapshot.EndDate:dd/MM/yyyy}) đã được hủy để bạn quay lại làm việc. Lý do: {reason}."
                    : $"Đơn nghỉ phép của bạn đã được rút ngắn còn từ {lr.StartDate:dd/MM/yyyy} đến {lr.EndDate:dd/MM/yyyy} ({lr.TotalDays:0.#} ngày). Lý do: {reason}.",
                ActionUrl = "/me/leave-requests",
                EntityType = "LeaveRequest",
                EntityId = lr.RequestId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetDetailAsync(currentUserId, currentUserRole, requestId, ct);
    }

    private async Task<bool> CanHrSubstituteApproveAsync(string currentUserRole, Guid departmentId, Guid requesterStaffId, CancellationToken ct)
    {
        if (!string.Equals(currentUserRole, AccountRoles.HrManager, StringComparison.OrdinalIgnoreCase))
            return false;

        var dept = await db.Departments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.DepartmentId == departmentId, ct);
        if (dept is null || !dept.ManagerId.HasValue || dept.ManagerId.Value == requesterStaffId)
            return true;

        var todayVn = TimeHelper.TodayInVietnam();
        var managerOnLeave = await db.LeaveRequests.AsNoTracking()
            .AnyAsync(l => l.StaffId == dept.ManagerId.Value
                           && l.Status == "approved"
                           && l.StartDate <= todayVn
                           && l.EndDate >= todayVn, ct);
        return managerOnLeave;
    }

    private static bool AreComplementaryHalfDayLeaves(
        DateOnly startA, DateOnly endA, string? sessionA,
        DateOnly startB, DateOnly endB, string? sessionB)
    {
        var a = string.IsNullOrWhiteSpace(sessionA) ? "full" : sessionA.Trim().ToLowerInvariant();
        var b = string.IsNullOrWhiteSpace(sessionB) ? "full" : sessionB.Trim().ToLowerInvariant();
        return startA == endA
            && startB == endB
            && startA == startB
            && ((a == "morning" && b == "afternoon") || (a == "afternoon" && b == "morning"));
    }

    private async Task EnsurePayrollMonthsUnlockedAsync(DateOnly startDate, DateOnly endDate, string actionLabel, CancellationToken ct)
    {
        var months = new HashSet<string>();
        var cursor = new DateOnly(startDate.Year, startDate.Month, 1);
        var lastMonth = new DateOnly(endDate.Year, endDate.Month, 1);
        while (cursor <= lastMonth)
        {
            months.Add(cursor.ToString("yyyy-MM"));
            cursor = cursor.AddMonths(1);
        }

        var lockedMonth = await db.PayrollLocks.AsNoTracking()
            .Where(l => months.Contains(l.PayMonth)
                        && (l.Status == "locked" || l.Status == "finalized" || l.Status == "exported" || l.Status == "paid"))
            .Select(l => l.PayMonth)
            .FirstOrDefaultAsync(ct);

        if (lockedMonth is not null)
        {
            throw new AppException(409, $"Kỳ lương tháng {lockedMonth} đã chốt khóa sổ, không thể {actionLabel} đơn nghỉ phép thuộc kỳ lương này.");
        }

        var lockedTimesheetMonth = await db.MonthlyTimesheets.AsNoTracking()
            .Where(t => months.Contains(t.PayMonth)
                        && (t.Status == "locked" || t.Status == "confirmed"))
            .Select(t => t.PayMonth)
            .FirstOrDefaultAsync(ct);

        if (lockedTimesheetMonth is not null)
        {
            throw new AppException(409, $"Bảng công tháng {lockedTimesheetMonth} đã chốt, không thể {actionLabel} đơn nghỉ phép thuộc tháng này.");
        }
    }

    private async Task<Guid?> ResolveManagerDepartmentIdAsync(Guid currentUserId, string currentUserRole, CancellationToken ct)
    {
        if (!string.Equals(currentUserRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == currentUserId, ct);
        if (staff == null)
        {
            return null;
        }

        var managedDept = await db.Departments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.ManagerId == staff.StaffId && d.Status == "active", ct);

        return managedDept?.DepartmentId;
    }
}
