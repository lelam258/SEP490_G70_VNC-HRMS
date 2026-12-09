using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.DTOs.SelfService;
using Vnc.HRMS.Models;
using Vnc.HRMS.Models.Employees;
using Vnc.HRMS.Models.Users;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Repositories;

public sealed class SelfServiceRepository(AppDbContext db) : ISelfServiceRepository
{
    private static string GetLeaveTypeName(string code) => code.ToLowerInvariant() switch
    {
        "annual" => "Nghỉ phép năm",
        "personal_paid" => "Nghỉ việc riêng (hưởng lương)",
        "sick" => "Nghỉ ốm đau, tai nạn",
        "maternity" => "Nghỉ thai sản",
        "unpaid" => "Nghỉ không lương",
        _ => "Khác"
    };

    public async Task<IReadOnlyList<LeaveTypeDto>> GetActiveLeaveTypesAsync(CancellationToken ct)
    {
        var types = await db.LeaveTypes.AsNoTracking()
            .Where(t => t.Status == "active")
            .ToListAsync(ct);

        return types
            .OrderBy(t => t.Code switch
            {
                "annual" => 0,
                "personal_paid" => 1,
                "sick" => 2,
                "maternity" => 3,
                "unpaid" => 4,
                _ => 5
            })
            .ThenBy(t => t.Name)
            .Select(t => new LeaveTypeDto(t.Code, t.Name, t.Description, t.IsPaid))
            .ToList();
    }

    public Task<bool> IsValidLeaveTypeAsync(string code, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code)) return Task.FromResult(false);
        var normalized = code.Trim();
        return db.LeaveTypes.AnyAsync(t => t.Status == "active" && t.Code == normalized, ct);
    }

    public Task<Staff?> FindStaffByUserIdAsync(Guid userId, CancellationToken ct)
        => db.Staff.SingleOrDefaultAsync(x => x.UserId == userId, ct);

    public Task<bool> IsActiveDepartmentAsync(Guid departmentId, CancellationToken ct)
        => db.Departments.AnyAsync(x => x.DepartmentId == departmentId && x.Status == "active", ct);

    public Task<User?> FindUserByIdAsync(Guid userId, CancellationToken ct)
        => db.Users.SingleOrDefaultAsync(x => x.UserId == userId, ct);

    public Task<bool> IsIdCardInUseAsync(string idCardNumber, Guid excludeStaffId, CancellationToken ct)
        => db.Staff.AnyAsync(x => x.StaffId != excludeStaffId && x.IdCardNumber == idCardNumber, ct);

    public async Task<UserProfileDto?> GetProfileByUserIdAsync(Guid userId, CancellationToken ct)
    {
        var row = await (
            from s in db.Staff.AsNoTracking()
            where s.UserId == userId
            join d in db.Departments.AsNoTracking() on s.DepartmentId equals d.DepartmentId into depts
            from d in depts.DefaultIfEmpty()
            join p in db.Positions.AsNoTracking() on s.PositionId equals p.PositionId into pos
            from p in pos.DefaultIfEmpty()
            select new
            {
                Staff = s,
                DepartmentName = d != null ? d.Name : null,
                PositionName = p != null ? p.Name : null
            }
        ).SingleOrDefaultAsync(ct);

        if (row is null) return null;

        var sEntity = row.Staff;
        return new UserProfileDto(
            sEntity.StaffId,
            sEntity.StaffCode,
            sEntity.FullName,
            sEntity.DateOfBirth,
            sEntity.Gender,
            sEntity.Phone,
            sEntity.Email,
            sEntity.IdCardNumber,
            sEntity.AvatarUrl,
            row.DepartmentName,
            row.PositionName,
            sEntity.DateJoined,
            sEntity.ScopeOfPractice,
            sEntity.DependentCount,
            sEntity.Status);
    }

    public async Task<List<LeaveRequestSummaryDto>> ListLeaveRequestsAsync(Guid staffId, string? status, CancellationToken ct)
    {
        var query = db.LeaveRequests.AsNoTracking().Where(x => x.StaffId == staffId);

        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedStatus = status.Trim().ToLowerInvariant();
            query = query.Where(x => x.Status != null && x.Status.ToLower() == normalizedStatus);
        }

        var list = await query
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

        var leaveTypeMap = await db.LeaveTypes.AsNoTracking()
            .ToDictionaryAsync(t => t.Code, t => t.Name, StringComparer.OrdinalIgnoreCase, ct);

        var ruleIds = list.Where(x => x.PolicyRuleId.HasValue).Select(x => x.PolicyRuleId!.Value).Distinct().ToList();
        var ruleNameMap = ruleIds.Count > 0
            ? await db.LeavePolicyRules.AsNoTracking()
                .Where(r => ruleIds.Contains(r.RuleId))
                .ToDictionaryAsync(r => r.RuleId, r => r.Name, ct)
            : new Dictionary<Guid, string>();

        return list.Select(x =>
        {
            var baseName = leaveTypeMap.TryGetValue(x.LeaveType, out var typeName) ? typeName : GetLeaveTypeName(x.LeaveType);
            var ruleName = x.PolicyRuleId.HasValue && ruleNameMap.TryGetValue(x.PolicyRuleId.Value, out var rn) ? rn : null;
            return new LeaveRequestSummaryDto(
                x.RequestId,
                x.LeaveType,
                baseName,
                x.StartDate,
                x.EndDate,
                x.TotalDays ?? 0,
                x.Reason,
                x.AttachmentUrl,
                x.Status ?? "pending",
                x.CreatedAt,
                x.PolicyRuleId,
                x.PolicySubCode,
                ruleName,
                x.HalfDaySession,
                x.EventDate,
                x.PayerTypeSnapshot
            );
        }).ToList();
    }

    public Task<LeaveRequest?> FindLeaveRequestByIdAsync(Guid requestId, CancellationToken ct)
        => db.LeaveRequests.SingleOrDefaultAsync(x => x.RequestId == requestId, ct);

    public async Task<LeaveRequestDetailDto?> GetLeaveRequestDetailAsync(Guid requestId, CancellationToken ct)
    {
        var lr = await db.LeaveRequests.AsNoTracking().SingleOrDefaultAsync(x => x.RequestId == requestId, ct);
        if (lr is null) return null;

        var leaveTypeEntity = await db.LeaveTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Code == lr.LeaveType, ct);
        var leaveTypeName = leaveTypeEntity?.Name ?? GetLeaveTypeName(lr.LeaveType);
        var ruleName = lr.PolicyRuleId.HasValue
            ? await db.LeavePolicyRules.AsNoTracking().Where(r => r.RuleId == lr.PolicyRuleId.Value).Select(r => r.Name).FirstOrDefaultAsync(ct)
            : null;

        string? approverName = null;
        if (lr.ApprovedBy.HasValue)
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == lr.ApprovedBy.Value, ct);
            approverName = user?.FullName;
            if (approverName is null)
            {
                var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == lr.ApprovedBy.Value, ct);
                approverName = staff?.FullName;
            }
        }

        return new LeaveRequestDetailDto(
            lr.RequestId,
            lr.LeaveType,
            leaveTypeName,
            lr.StartDate,
            lr.EndDate,
            lr.TotalDays ?? 0,
            lr.Reason,
            lr.AttachmentUrl,
            lr.Status ?? "pending",
            approverName,
            lr.ApprovedAt,
            lr.RejectedReason,
            lr.CreatedAt,
            lr.UpdatedAt,
            lr.PolicyRuleId,
            lr.PolicySubCode,
            ruleName,
            lr.HalfDaySession,
            lr.EventDate,
            lr.PayerTypeSnapshot
        );
    }

    public async Task<(HashSet<DateOnly> PublishedWeekMondays, HashSet<DateOnly> ScheduledWorkDates)> GetPublishedWorkScheduleAsync(
        Guid staffId, Guid departmentId, DateOnly startDate, DateOnly endDate, CancellationToken ct)
    {
        var firstMonday = LeaveRules.MondayOf(startDate);
        var lastMonday = LeaveRules.MondayOf(endDate);
        // Tuần đang mở lại để chỉnh sửa vẫn dùng bản lịch đã công bố trước đó.
        var mondays = await db.ScheduleWeeks.AsNoTracking()
            .Where(w => w.DepartmentId == departmentId && w.Monday >= firstMonday && w.Monday <= lastMonday
                && (w.Published || w.PublishedSnapshot != null))
            .Select(w => w.Monday)
            .ToListAsync(ct);

        var plans = await Vnc.HRMS.Services.PublishedAttendancePlans.Load(db, startDate, endDate, ct);
        var workDates = plans
            .Where(p => p.StaffId == staffId && p.Shift is "morning" or "afternoon")
            .Select(p => p.Date)
            .ToHashSet();
        return (mondays.ToHashSet(), workDates);
    }

    public Task<bool> HasOverlappingLeaveAsync(
        Guid staffId, DateOnly startDate, DateOnly endDate, Guid? excludeRequestId, CancellationToken ct)
    {
        var query = db.LeaveRequests.Where(x =>
            x.StaffId == staffId &&
            (x.Status == "pending" || x.Status == "approved") &&
            startDate <= x.EndDate &&
            endDate >= x.StartDate);

        if (excludeRequestId.HasValue)
        {
            query = query.Where(x => x.RequestId != excludeRequestId.Value);
        }

        return query.AnyAsync(ct);
    }

    public void AddLeaveRequest(LeaveRequest leaveRequest)
        => db.LeaveRequests.Add(leaveRequest);
}
