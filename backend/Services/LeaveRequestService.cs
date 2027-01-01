using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Common.Utils;
using Vnc.HRMS.DTOs.SelfService;
using Vnc.HRMS.Models;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Services;

public sealed class LeaveRequestService(
    ISelfServiceRepository repository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    IAuditLogHelper auditHelper,
    Vnc.HRMS.Persistence.AppDbContext? db = null,
    ILaborPolicyService? policyService = null) : ILeaveRequestService
{
    private const string NotFoundStaffMessage = "Tài khoản chưa liên kết hồ sơ nhân viên. Vui lòng liên hệ bộ phận nhân sự.";
    private const string Msg14 = "Tệp đính kèm không hợp lệ. Vui lòng chọn tệp PDF, JPG hoặc PNG và dung lượng không vượt quá 10 MB.";

    public async Task<IReadOnlyList<LeaveTypeDto>> GetLeaveTypesAsync(CancellationToken ct)
        => await repository.GetActiveLeaveTypesAsync(ct);

    public async Task<List<LeaveRequestSummaryDto>> ListMyLeaveRequestsAsync(Guid userId, string? status, CancellationToken ct)
    {
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);

        return await repository.ListLeaveRequestsAsync(staff.StaffId, status, ct);
    }

    public async Task<LeaveRequestDetailDto> GetLeaveRequestDetailAsync(Guid userId, Guid requestId, CancellationToken ct)
    {
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);

        var leaveRequest = await repository.FindLeaveRequestByIdAsync(requestId, ct);
        if (leaveRequest is null || leaveRequest.StaffId != staff.StaffId)
        {
            throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");
        }

        var detail = await repository.GetLeaveRequestDetailAsync(requestId, ct);
        return detail ?? throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");
    }

    public async Task<LeaveDaysPreview> CountMyLeaveDaysAsync(Guid userId, DateOnly startDate, DateOnly endDate, CancellationToken ct)
    {
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);
        if (!staff.DepartmentId.HasValue)
        {
            throw new AppException(400, "Nhân viên chưa được phân bổ khoa/phòng để duyệt đơn.");
        }
        var days = await CountLeaveDaysAsync(staff.StaffId, staff.DepartmentId.Value, startDate, endDate, ct);
        var includesInternship = db is not null && await db.Contracts.AsNoTracking().AnyAsync(c =>
            c.StaffId == staff.StaffId && c.Status == "active" && c.EmploymentGroup == ContractRules.Intern
            && c.EffectiveFrom <= endDate && (c.EffectiveTo == null || c.EffectiveTo >= startDate), ct);
        return new LeaveDaysPreview(days, includesInternship);
    }

    /// <summary>Số ngày nghỉ đồng nhất với quy chế phép (T2–CN, loại trừ ngày nghỉ Lễ/Tết).</summary>
    private async Task<decimal> CountLeaveDaysAsync(Guid staffId, Guid departmentId, DateOnly startDate, DateOnly endDate, CancellationToken ct)
    {
        LeaveRules.ValidateDates(startDate, endDate);
        if (policyService is not null)
        {
            var holidays = await policyService.GetHolidayDatesInRangeAsync(startDate, endDate, ct);
            return LaborPolicyService.CountLeaveDaysWithPolicy(startDate, endDate, "working_days", "full", holidays).Days;
        }
        var (publishedWeeks, workDates) = await repository.GetPublishedWorkScheduleAsync(staffId, departmentId, startDate, endDate, ct);
        return LeaveRules.CountLeaveDays(startDate, endDate, publishedWeeks, workDates);
    }

    public async Task<LeaveRequestDetailDto> CreateLeaveRequestAsync(Guid userId, CreateLeaveRequestInput input, CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);

        // Requirement 5: Only active staff can create leave request
        if (!string.Equals(staff.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, "Nhân viên không ở trạng thái hoạt động nên không thể tạo đơn nghỉ phép.");
        }

        if (!staff.DepartmentId.HasValue)
        {
            throw new AppException(400, "Nhân viên chưa được phân bổ khoa/phòng để duyệt đơn.");
        }
        if (!await repository.IsActiveDepartmentAsync(staff.DepartmentId.Value, ct))
            throw new AppException(400, "Khoa/phòng của nhân viên đã ngừng hoạt động.");
        EmployeeRules.EnsureWorkingPeriod(input.StartDate, input.EndDate, staff.DateJoined, staff.DateLeft);

        if (policyService is not null)
        {
            await policyService.EnsureSeededAsync(ct);
        }

        if (!await repository.IsValidLeaveTypeAsync(input.LeaveType, ct))
        {
            throw new AppException(400, "Loại nghỉ phép không hợp lệ.");
        }

        var reason = LeaveRules.ValidateAndNormalizeReason(input.Reason);
        var attachmentUrl = await UploadAttachmentAsync(input.Attachment, ct);

        var resolved = await ValidateAndComputePolicyAsync(
            staff.StaffId,
            input.LeaveType,
            input.PolicyRuleId,
            input.StartDate,
            input.EndDate,
            input.HalfDaySession,
            input.EventDate,
            hasAttachment: !string.IsNullOrWhiteSpace(attachmentUrl),
            excludeRequestId: null,
            ct);

        await EnsureNoOverlappingLeaveSessionAsync(staff.StaffId, input.StartDate, input.EndDate, resolved.HalfDaySession, null, ct);

        var leaveRequest = new LeaveRequest
        {
            RequestId = Guid.NewGuid(),
            StaffId = staff.StaffId,
            DepartmentId = staff.DepartmentId.Value,
            LeaveType = resolved.LeaveTypeCode,
            PolicyRuleId = resolved.RuleId,
            PolicySubCode = resolved.SubCode,
            HalfDaySession = resolved.HalfDaySession,
            EventDate = input.EventDate,
            PayerTypeSnapshot = resolved.PayerType,
            StartDate = input.StartDate,
            EndDate = input.EndDate,
            TotalDays = resolved.TotalDays,
            Reason = reason,
            AttachmentUrl = attachmentUrl,
            Status = "pending",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        repository.AddLeaveRequest(leaveRequest);

        var newSnapshot = new
        {
            leaveRequest.RequestId,
            leaveRequest.StaffId,
            leaveRequest.DepartmentId,
            leaveRequest.LeaveType,
            leaveRequest.StartDate,
            leaveRequest.EndDate,
            leaveRequest.TotalDays,
            leaveRequest.Reason,
            leaveRequest.Status
        };
        auditHelper.Log("create", "LeaveRequest", leaveRequest.RequestId, null, newSnapshot);

        await SaveChangesWithDeadlockHandlingAsync(ct);

        if (db != null)
        {
            var dept = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == staff.DepartmentId.Value, ct);
            if (dept?.ManagerId != null)
            {
                var mgrStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == dept.ManagerId, ct);
                if (mgrStaff != null && mgrStaff.UserId != Guid.Empty)
                {
                    db.Notifications.Add(new Notification
                    {
                        NotificationId = Guid.NewGuid(),
                        RecipientId = mgrStaff.UserId,
                        SenderService = "LeaveRequest",
                        Type = "leave_submitted",
                        Title = "Có đơn xin nghỉ phép mới cần duyệt",
                        Body = $"Nhân viên {staff.FullName} ({staff.StaffCode}) vừa tạo đơn xin nghỉ phép từ ngày {leaveRequest.StartDate:dd/MM/yyyy} đến {leaveRequest.EndDate:dd/MM/yyyy}.",
                        ActionUrl = "/leave-approvals",
                        EntityType = "LeaveRequest",
                        EntityId = leaveRequest.RequestId,
                        Channel = "in_app",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            var hrUsers = await db.Users.AsNoTracking()
                .Where(u => u.Role == "hr_manager" && u.AccountStatus == "active")
                .ToListAsync(ct);
            foreach (var hr in hrUsers)
            {
                db.Notifications.Add(new Notification
                {
                    NotificationId = Guid.NewGuid(),
                    RecipientId = hr.UserId,
                    SenderService = "LeaveRequest",
                    Type = "leave_submitted",
                    Title = "Đơn xin nghỉ phép mới (Toàn viện)",
                    Body = $"Nhân viên {staff.FullName} ({staff.StaffCode}) vừa tạo đơn xin nghỉ phép từ ngày {leaveRequest.StartDate:dd/MM/yyyy} đến {leaveRequest.EndDate:dd/MM/yyyy}.",
                    ActionUrl = "/leave-approvals",
                    EntityType = "LeaveRequest",
                    EntityId = leaveRequest.RequestId,
                    Channel = "in_app",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                });
            }
            await db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);

        var result = await repository.GetLeaveRequestDetailAsync(leaveRequest.RequestId, ct);
        return result!;
    }

    public async Task<LeaveRequestDetailDto> UpdateLeaveRequestAsync(
        Guid userId, Guid requestId, UpdateLeaveRequestInput input, CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);

        if (!string.Equals(staff.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, "Nhân viên không ở trạng thái hoạt động nên không thể sửa đơn nghỉ phép.");
        }
        if (!staff.DepartmentId.HasValue || !await repository.IsActiveDepartmentAsync(staff.DepartmentId.Value, ct))
            throw new AppException(400, "Nhân viên cần được phân bổ khoa/phòng đang hoạt động để sửa đơn nghỉ phép.");
        EmployeeRules.EnsureWorkingPeriod(input.StartDate, input.EndDate, staff.DateJoined, staff.DateLeft);

        if (policyService is not null)
        {
            await policyService.EnsureSeededAsync(ct);
        }

        // Same field rules as creating a request.
        if (!await repository.IsValidLeaveTypeAsync(input.LeaveType, ct))
        {
            throw new AppException(400, "Loại nghỉ phép không hợp lệ.");
        }
        var reason = LeaveRules.ValidateAndNormalizeReason(input.Reason);

        var leaveRequest = await repository.FindLeaveRequestByIdAsync(requestId, ct);
        if (leaveRequest is null || leaveRequest.StaffId != staff.StaffId)
        {
            throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");
        }

        if (!string.Equals(leaveRequest.Status, "pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(409, "Chỉ có thể sửa đơn ở trạng thái chờ duyệt.");
        }

        var attachmentUrl = input.Attachment is { Length: > 0 }
            ? await UploadAttachmentAsync(input.Attachment, ct)
            : input.RemoveAttachment ? null : leaveRequest.AttachmentUrl;

        var resolved = await ValidateAndComputePolicyAsync(
            staff.StaffId,
            input.LeaveType,
            input.PolicyRuleId,
            input.StartDate,
            input.EndDate,
            input.HalfDaySession,
            input.EventDate,
            hasAttachment: !string.IsNullOrWhiteSpace(attachmentUrl),
            excludeRequestId: requestId,
            ct);

        await EnsureNoOverlappingLeaveSessionAsync(staff.StaffId, input.StartDate, input.EndDate, resolved.HalfDaySession, requestId, ct);

        var oldSnapshot = new
        {
            leaveRequest.LeaveType,
            leaveRequest.PolicyRuleId,
            leaveRequest.HalfDaySession,
            leaveRequest.EventDate,
            leaveRequest.StartDate,
            leaveRequest.EndDate,
            leaveRequest.TotalDays,
            leaveRequest.Reason,
            leaveRequest.AttachmentUrl
        };

        var changed = leaveRequest.LeaveType != resolved.LeaveTypeCode
            || leaveRequest.PolicyRuleId != resolved.RuleId
            || leaveRequest.HalfDaySession != resolved.HalfDaySession
            || leaveRequest.EventDate != input.EventDate
            || leaveRequest.StartDate != input.StartDate
            || leaveRequest.EndDate != input.EndDate
            || leaveRequest.TotalDays != resolved.TotalDays
            || leaveRequest.Reason != reason
            || leaveRequest.AttachmentUrl != attachmentUrl;

        if (changed)
        {
            leaveRequest.LeaveType = resolved.LeaveTypeCode;
            leaveRequest.PolicyRuleId = resolved.RuleId;
            leaveRequest.PolicySubCode = resolved.SubCode;
            leaveRequest.HalfDaySession = resolved.HalfDaySession;
            leaveRequest.EventDate = input.EventDate;
            leaveRequest.PayerTypeSnapshot = resolved.PayerType;
            leaveRequest.StartDate = input.StartDate;
            leaveRequest.EndDate = input.EndDate;
            leaveRequest.TotalDays = resolved.TotalDays;
            leaveRequest.Reason = reason;
            leaveRequest.AttachmentUrl = attachmentUrl;
            leaveRequest.UpdatedAt = DateTime.UtcNow;

            var newSnapshot = new
            {
                leaveRequest.LeaveType,
                leaveRequest.StartDate,
                leaveRequest.EndDate,
                leaveRequest.TotalDays,
                leaveRequest.Reason,
                leaveRequest.AttachmentUrl
            };
            auditHelper.Log("update", "LeaveRequest", leaveRequest.RequestId, oldSnapshot, newSnapshot);

            await SaveChangesWithDeadlockHandlingAsync(ct);
        }
        await tx.CommitAsync(ct);

        var result = await repository.GetLeaveRequestDetailAsync(requestId, ct);
        return result!;
    }

    public async Task<LeaveRequestDetailDto> WithdrawLeaveRequestAsync(Guid userId, Guid requestId, CancellationToken ct)
    {
        // Keep the pending check and withdrawal atomic with any future approval flow.
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);

        var leaveRequest = await repository.FindLeaveRequestByIdAsync(requestId, ct);
        if (leaveRequest is null || leaveRequest.StaffId != staff.StaffId)
        {
            throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");
        }

        if (!string.Equals(leaveRequest.Status, "pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(409, "Chỉ có thể thu hồi đơn ở trạng thái chờ duyệt.");
        }

        var oldSnapshot = new { leaveRequest.Status };
        leaveRequest.Status = "withdrawn";
        leaveRequest.UpdatedAt = DateTime.UtcNow;
        var newSnapshot = new { Status = "withdrawn" };

        auditHelper.Log("update", "LeaveRequest", leaveRequest.RequestId, oldSnapshot, newSnapshot);

        await SaveChangesWithDeadlockHandlingAsync(ct);

        await tx.CommitAsync(ct);

        var result = await repository.GetLeaveRequestDetailAsync(requestId, ct);
        return result!;
    }

    public async Task<LeaveRequestDetailDto> AttachDocumentAsync(Guid userId, Guid requestId, IFormFile attachment, CancellationToken ct)
    {
        if (attachment is null || attachment.Length == 0)
            throw new AppException(400, Msg14);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);

        var leaveRequest = await repository.FindLeaveRequestByIdAsync(requestId, ct);
        if (leaveRequest is null || leaveRequest.StaffId != staff.StaffId)
            throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");

        if (leaveRequest.Status is not ("pending" or "approved"))
            throw new AppException(409, "Chỉ có thể bổ sung chứng từ cho đơn đang chờ duyệt hoặc đã duyệt.");

        var attachmentUrl = await UploadAttachmentAsync(attachment, ct);
        var oldSnapshot = new { leaveRequest.AttachmentUrl };
        leaveRequest.AttachmentUrl = attachmentUrl;
        leaveRequest.UpdatedAt = DateTime.UtcNow;

        auditHelper.Log("attach_document", "LeaveRequest", leaveRequest.RequestId, oldSnapshot, new { leaveRequest.AttachmentUrl });
        await SaveChangesWithDeadlockHandlingAsync(ct);
        await tx.CommitAsync(ct);

        var result = await repository.GetLeaveRequestDetailAsync(requestId, ct);
        return result!;
    }

    public async Task<LeaveRequestDetailDto> CancelApprovedLeaveRequestAsync(Guid userId, Guid requestId, string? reason, CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);

        var leaveRequest = await repository.FindLeaveRequestByIdAsync(requestId, ct);
        if (leaveRequest is null || leaveRequest.StaffId != staff.StaffId)
            throw new AppException(404, "Không tìm thấy đơn nghỉ phép.");

        if (!string.Equals(leaveRequest.Status, "approved", StringComparison.OrdinalIgnoreCase))
            throw new AppException(409, "Chỉ có thể tự hủy đơn đang ở trạng thái Đã duyệt.");

        var todayVn = TimeHelper.TodayInVietnam();
        if (leaveRequest.StartDate <= todayVn)
            throw new AppException(409, "Chỉ có thể tự hủy đơn đã duyệt trước ngày bắt đầu nghỉ. Nếu đã qua hoặc đang trong ngày nghỉ, vui lòng liên hệ Trưởng khoa / Nhân sự để điều chỉnh.");

        await EnsureMonthsUnlockedForLeaveAsync(leaveRequest.StartDate, leaveRequest.EndDate, ct);

        var normReason = string.IsNullOrWhiteSpace(reason) ? "Nhân viên chủ động hủy kế hoạch nghỉ trước ngày bắt đầu." : reason.Trim();
        if (normReason.Length > 500)
            throw new AppException(400, "Lý do hủy đơn không được vượt quá 500 ký tự.");

        var oldSnapshot = new { leaveRequest.Status };
        leaveRequest.Status = "withdrawn";
        leaveRequest.RejectedReason = $"[Nhân viên tự hủy đơn đã duyệt] {normReason}";
        leaveRequest.UpdatedAt = DateTime.UtcNow;

        auditHelper.Log("self_cancel_approved_leave", "LeaveRequest", leaveRequest.RequestId, oldSnapshot, new { leaveRequest.Status, Reason = normReason });
        await SaveChangesWithDeadlockHandlingAsync(ct);

        if (db is not null)
        {
            var dept = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == leaveRequest.DepartmentId, ct);
            if (dept?.ManagerId != null)
            {
                var mgrStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == dept.ManagerId, ct);
                if (mgrStaff != null && mgrStaff.UserId != Guid.Empty && mgrStaff.UserId != userId)
                {
                    db.Notifications.Add(new Notification
                    {
                        NotificationId = Guid.NewGuid(),
                        RecipientId = mgrStaff.UserId,
                        SenderService = "LeaveRequest",
                        Type = "leave_cancelled",
                        Title = "Nhân viên đã hủy đơn nghỉ phép đã duyệt",
                        Body = $"{staff.FullName} ({staff.StaffCode}) đã hủy đơn nghỉ phép ({leaveRequest.StartDate:dd/MM/yyyy} – {leaveRequest.EndDate:dd/MM/yyyy}) trước ngày nghỉ. Lý do: {normReason}",
                        ActionUrl = "/leave-approvals",
                        EntityType = "LeaveRequest",
                        EntityId = leaveRequest.RequestId,
                        Channel = "in_app",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }
            await db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);
        var result = await repository.GetLeaveRequestDetailAsync(requestId, ct);
        return result!;
    }

    private async Task EnsureMonthsUnlockedForLeaveAsync(DateOnly startDate, DateOnly endDate, CancellationToken ct)
    {
        if (db is null) return;

        var months = new HashSet<string>();
        var cursor = new DateOnly(startDate.Year, startDate.Month, 1);
        var lastMonth = new DateOnly(endDate.Year, endDate.Month, 1);
        while (cursor <= lastMonth)
        {
            months.Add(cursor.ToString("yyyy-MM"));
            cursor = cursor.AddMonths(1);
        }

        var lockedPayroll = await db.PayrollLocks.AsNoTracking()
            .AnyAsync(l => months.Contains(l.PayMonth)
                           && (l.Status == "locked" || l.Status == "finalized" || l.Status == "exported" || l.Status == "paid"), ct);
        if (lockedPayroll)
        {
            throw new AppException(409, "Kỳ lương của khoảng thời gian xin nghỉ đã chốt khóa sổ, không thể tạo hoặc chỉnh sửa đơn nghỉ.");
        }

        var lockedTimesheet = await db.MonthlyTimesheets.AsNoTracking()
            .AnyAsync(t => months.Contains(t.PayMonth)
                           && (t.Status == "locked" || t.Status == "confirmed"), ct);
        if (lockedTimesheet)
        {
            throw new AppException(409, "Bảng công của khoảng thời gian xin nghỉ đã chốt, không thể tạo hoặc chỉnh sửa đơn nghỉ.");
        }
    }

    private static bool AllowsDeferredAttachment(string? subCode)
    {
        if (string.IsNullOrWhiteSpace(subCode)) return false;
        var s = subCode.Trim().ToLowerInvariant();
        return s.StartsWith("sick_")
            || s.StartsWith("bereavement_")
            || s is "occupational_accident" or "maternity_miscarriage";
    }

    private static int PreEventLeadDays(string? subCode)
    {
        if (string.IsNullOrWhiteSpace(subCode)) return 0;
        return subCode.Trim().ToLowerInvariant() switch
        {
            "marriage_self" or "marriage_child" or "bereavement_immediate" or "bereavement_extended" => 2,
            _ => 0
        };
    }

    /// <summary>Uploads an optional attachment and returns its URL; any invalid file is reported as MSG14.</summary>
    private async Task<string?> UploadAttachmentAsync(IFormFile? attachment, CancellationToken ct)
    {
        if (attachment is null || attachment.Length == 0) return null;

        // Requirement 7: Block > 10 MB or catch AppException from FileService and re-throw MSG14
        if (attachment.Length > 10 * 1024 * 1024)
        {
            throw new AppException(400, Msg14);
        }

        try
        {
            await using var stream = attachment.OpenReadStream();
            var uploadResult = await fileService.UploadAsync(
                stream, attachment.FileName, attachment.ContentType, attachment.Length, ct);
            return uploadResult.Url;
        }
        catch (AppException)
        {
            throw new AppException(400, Msg14);
        }
    }

    private sealed record ResolvedLeavePolicy(
        string LeaveTypeCode,
        Guid? RuleId,
        string? SubCode,
        string HalfDaySession,
        string PayerType,
        decimal TotalDays);

    private async Task<ResolvedLeavePolicy> ValidateAndComputePolicyAsync(
        Guid staffId,
        string rawLeaveType,
        Guid? policyRuleId,
        DateOnly startDate,
        DateOnly endDate,
        string? rawHalfDaySession,
        DateOnly? eventDate,
        bool hasAttachment,
        Guid? excludeRequestId,
        CancellationToken ct)
    {
        var leaveType = rawLeaveType.Trim().ToLowerInvariant();
        var normSession = string.IsNullOrWhiteSpace(rawHalfDaySession) ? "full" : rawHalfDaySession.Trim().ToLowerInvariant();
        if (normSession is not ("full" or "morning" or "afternoon"))
        {
            throw new AppException(400, "Ca nghỉ nửa ngày không hợp lệ (full | morning | afternoon).");
        }

        if (endDate < startDate)
        {
            throw new AppException(400, "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");
        }

        if (normSession != "full" && startDate != endDate)
        {
            throw new AppException(400, "Nghỉ nửa ngày (Sáng/Chiều) chỉ áp dụng khi xin nghỉ trong cùng 01 ngày.");
        }

        // Fallback when running in isolated unit tests without ILaborPolicyService
        if (db is null || policyService is null)
        {
            var fallbackDays = LeaveRules.CountWorkingDays(startDate, endDate);
            if (normSession != "full") fallbackDays = 0.5m;
            return new ResolvedLeavePolicy(leaveType, null, null, normSession, leaveType is "annual" or "personal_paid" ? "employer" : "unpaid", fallbackDays);
        }

        // Check payroll period lock & monthly timesheet lock across ALL spanned months
        await EnsureMonthsUnlockedForLeaveAsync(startDate, endDate, ct);

        var staffRow = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == staffId, ct);
        var staffNormGender = LaborPolicyService.NormalizeStaffGender(staffRow?.Gender);
        var (staffScopes, staffInsured) = await policyService.ResolveStaffContractEligibilityInRangeAsync(staffId, startDate, endDate, ct);

        LeavePolicyRule? rule = null;
        if (policyRuleId.HasValue)
        {
            rule = await db.LeavePolicyRules.AsNoTracking()
                .FirstOrDefaultAsync(r => r.RuleId == policyRuleId.Value, ct)
                ?? throw new AppException(400, "Chế độ nghỉ phép đã chọn không tồn tại.");

            if (!rule.IsActive || rule.EffectiveFrom > startDate || (rule.EffectiveTo.HasValue && rule.EffectiveTo.Value < startDate))
            {
                throw new AppException(400, $"Chế độ '{rule.Name}' không có hiệu lực tại ngày {startDate:dd/MM/yyyy}. Vui lòng chọn lại chế độ đang áp dụng.");
            }
            if (!string.Equals(rule.ApplicableGender, "all", StringComparison.OrdinalIgnoreCase))
            {
                if (staffNormGender is null)
                {
                    throw new AppException(400, $"Vui lòng cập nhật Giới tính trong hồ sơ cá nhân để sử dụng chế độ '{rule.Name}'.");
                }
                if (!string.Equals(rule.ApplicableGender, staffNormGender, StringComparison.OrdinalIgnoreCase))
                {
                    var targetGenderText = string.Equals(rule.ApplicableGender, "male", StringComparison.OrdinalIgnoreCase) ? "Nam" : "Nữ";
                    throw new AppException(400, $"Chế độ '{rule.Name}' chỉ áp dụng cho nhân sự giới tính {targetGenderText}.");
                }
            }
            var mismatchedScope = staffScopes.FirstOrDefault(sc => !ContractRules.RuleMatchesStaffContract(rule.ApplicableContractScopes, rule.PayerType, sc, staffInsured));
            if (mismatchedScope is not null)
            {
                if (mismatchedScope == ContractRules.ScopeNone)
                {
                    throw new AppException(400, $"Bạn chưa có hợp đồng lao động đang hiệu lực trong khoảng thời gian xin nghỉ để áp dụng chế độ '{rule.Name}'. Vui lòng chọn Nghỉ không hưởng lương hoặc liên hệ Nhân sự cập nhật hợp đồng.");
                }
                throw new AppException(400, $"Chế độ '{rule.Name}' không áp dụng cho nhóm hợp đồng '{ContractRules.ContractScopeLabelVi(mismatchedScope)}'.");
            }
            leaveType = rule.LeaveTypeCode.ToLowerInvariant();
        }
        else
        {
            var applicable = await policyService.GetApplicableLeaveRulesAsync(startDate, staffRow?.Gender, ct, staffId);
            var matched = applicable.FirstOrDefault(r => string.Equals(r.LeaveTypeCode, leaveType, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                rule = await db.LeavePolicyRules.AsNoTracking().FirstOrDefaultAsync(r => r.RuleId == matched.RuleId, ct);
            }
            else
            {
                var fallbackRule = await db.LeavePolicyRules.AsNoTracking()
                    .Where(r => r.IsActive
                                && r.LeaveTypeCode == leaveType
                                && r.EffectiveFrom <= startDate
                                && (r.EffectiveTo == null || r.EffectiveTo >= startDate))
                    .OrderBy(r => r.DisplayOrder)
                    .FirstOrDefaultAsync(ct);
                if (fallbackRule is not null)
                {
                    var mismatchedScope = staffScopes.FirstOrDefault(sc => !ContractRules.RuleMatchesStaffContract(fallbackRule.ApplicableContractScopes, fallbackRule.PayerType, sc, staffInsured));
                    if (mismatchedScope is not null)
                    {
                        throw new AppException(400, mismatchedScope == ContractRules.ScopeNone
                            ? $"Bạn chưa có hợp đồng đang hiệu lực trong khoảng thời gian xin nghỉ để áp dụng loại nghỉ này."
                            : $"Loại nghỉ '{fallbackRule.Name}' không áp dụng cho nhóm hợp đồng '{ContractRules.ContractScopeLabelVi(mismatchedScope)}'.");
                    }
                    if (!string.Equals(fallbackRule.ApplicableGender, "all", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new AppException(400, staffNormGender is null
                            ? $"Vui lòng cập nhật Giới tính trong hồ sơ cá nhân để sử dụng chế độ '{fallbackRule.Name}'."
                            : $"Chế độ '{fallbackRule.Name}' không áp dụng cho giới tính trên hồ sơ của bạn.");
                    }
                }
            }
        }

        if (rule is not null)
        {
            var childAgeError = LaborPolicyService.ValidateChildAgeForSickLeave(rule.SubCode, startDate, eventDate);
            if (childAgeError is not null)
            {
                throw new AppException(400, childAgeError);
            }
        }

        var todayVn = TimeHelper.TodayInVietnam();
        int allowRetroDays = rule?.AllowRetroactiveDays ?? 0;
        var earliestAllowedStart = todayVn.AddDays(-Math.Max(0, allowRetroDays));
        if (startDate < earliestAllowedStart)
        {
            if (allowRetroDays <= 0)
                throw new AppException(400, "Ngày bắt đầu nghỉ không được ở trong quá khứ.");
            throw new AppException(400, $"Chế độ '{rule!.Name}' chỉ cho phép nộp bổ sung lùi tối đa {allowRetroDays} ngày (từ {earliestAllowedStart:dd/MM/yyyy}).");
        }

        if (normSession != "full" && rule is not null && !rule.AllowHalfDay)
        {
            throw new AppException(400, $"Chế độ '{rule.Name}' không áp dụng hình thức nghỉ nửa ngày.");
        }

        if (rule?.RequireAttachment == true && !hasAttachment && !AllowsDeferredAttachment(rule.SubCode))
        {
            throw new AppException(400, $"Chế độ '{rule.Name}' bắt buộc đính kèm giấy tờ chứng minh hợp lệ (VD: Giấy chứng sinh, Giấy nghỉ hưởng BHXH, Giấy kết hôn/chứng tử).");
        }

        if (rule?.ClaimWindowDays.HasValue == true)
        {
            if (!eventDate.HasValue)
            {
                throw new AppException(400, $"Vui lòng nhập '{rule.EventDateLabel ?? "Ngày sự kiện"}' để kiểm tra thời hạn hưởng chế độ ({rule.ClaimWindowDays.Value} ngày).");
            }
            var leadDays = PreEventLeadDays(rule.SubCode);
            var earliestWindowStart = eventDate.Value.AddDays(-leadDays);
            var latestWindowEnd = eventDate.Value.AddDays(rule.ClaimWindowDays.Value);
            if (startDate < earliestWindowStart || endDate > latestWindowEnd)
            {
                throw new AppException(400, $"Theo {rule.LegalReference ?? "quy định"}, thời gian nghỉ phải nằm trong khoảng ({earliestWindowStart:dd/MM/yyyy} – {latestWindowEnd:dd/MM/yyyy}) xung quanh ngày sự kiện.");
            }
        }

        var countingMode = rule?.CountingMode ?? (leaveType == "maternity" ? "calendar_days" : "working_days");
        var holidaySet = await policyService.GetHolidayDatesInRangeAsync(startDate, endDate, ct);
        var (totalDays, _, _) = LaborPolicyService.CountLeaveDaysWithPolicy(startDate, endDate, countingMode, normSession, holidaySet);

        if (totalDays <= 0m)
        {
            throw new AppException(400, "Khoảng thời gian đã chọn trùng toàn bộ vào ngày nghỉ Lễ, Tết (không có ngày tính nghỉ).");
        }

        if (rule?.MaxDaysPerRequest.HasValue == true && totalDays > rule.MaxDaysPerRequest.Value)
        {
            throw new AppException(400, $"Số ngày nghỉ ({totalDays:0.#} ngày) vượt mức tối đa {rule.MaxDaysPerRequest.Value:0.#} ngày/lần của chế độ '{rule.Name}' ({rule.LegalReference}).");
        }

        if (string.Equals(rule?.SubCode, "compensatory_duty", StringComparison.OrdinalIgnoreCase))
        {
            var (availComp, confirmedDuties, usedComp) = await policyService.GetCompensatoryBalanceAsync(staffId, startDate, excludeRequestId, ct);
            if (totalDays > availComp)
            {
                throw new AppException(400, $"Số ngày xin nghỉ bù ({totalDays:0.#} ngày) vượt số ca trực đã xác nhận khả dụng trong 60 ngày gần đây ({availComp:0.#} ngày; có {confirmedDuties} ca trực xác nhận, đã dùng/chờ duyệt {usedComp:0.#} ngày).");
            }
        }

        if (rule?.MaxDaysPerYear.HasValue == true)
        {
            for (int y = startDate.Year; y <= endDate.Year; y++)
            {
                var yStart = new DateOnly(y, 1, 1);
                var yEnd = new DateOnly(y, 12, 31);
                var segStart = startDate > yStart ? startDate : yStart;
                var segEnd = endDate < yEnd ? endDate : yEnd;
                var segDays = (startDate.Year == endDate.Year)
                    ? totalDays
                    : LaborPolicyService.CountLeaveDaysWithPolicy(segStart, segEnd, countingMode, normSession, holidaySet).Days;
                if (segDays <= 0m) continue;

                var effectiveMaxPerYear = await policyService.ResolveEffectiveMaxDaysPerYearAsync(staffId, rule.SubCode, rule.MaxDaysPerYear, y, ct)
                    ?? rule.MaxDaysPerYear.Value;
                var yearHols = await policyService.GetHolidayDatesInRangeAsync(yStart, yEnd, ct);
                var existingSameSub = await db.LeaveRequests.AsNoTracking()
                    .Where(l => l.StaffId == staffId
                                && (excludeRequestId == null || l.RequestId != excludeRequestId.Value)
                                && l.PolicySubCode == rule.SubCode
                                && (l.Status == "approved" || l.Status == "pending")
                                && l.StartDate <= yEnd && l.EndDate >= yStart)
                    .ToListAsync(ct);

                decimal usedSameSub = 0m;
                foreach (var ex in existingSameSub)
                {
                    if (ex.StartDate >= yStart && ex.EndDate <= yEnd && ex.TotalDays.HasValue)
                        usedSameSub += ex.TotalDays.Value;
                    else
                    {
                        var es = ex.StartDate < yStart ? yStart : ex.StartDate;
                        var ee = ex.EndDate > yEnd ? yEnd : ex.EndDate;
                        usedSameSub += LaborPolicyService.CountLeaveDaysWithPolicy(es, ee, countingMode, ex.HalfDaySession, yearHols).Days;
                    }
                }

                if (usedSameSub + segDays > effectiveMaxPerYear)
                {
                    throw new AppException(400, $"Tổng số ngày nghỉ '{rule.Name}' trong năm {y} ({usedSameSub + segDays:0.#} ngày) vượt trần {effectiveMaxPerYear:0.#} ngày/năm ({rule.LegalReference}).");
                }
            }
        }

        if (leaveType == "annual")
        {
            LeaveRequest? prevSelf = excludeRequestId.HasValue
                ? await db.LeaveRequests.AsNoTracking().FirstOrDefaultAsync(x => x.RequestId == excludeRequestId.Value, ct)
                : null;

            for (int y = startDate.Year; y <= endDate.Year; y++)
            {
                var yStart = new DateOnly(y, 1, 1);
                var yEnd = new DateOnly(y, 12, 31);
                var segStart = startDate > yStart ? startDate : yStart;
                var segEnd = endDate < yEnd ? endDate : yEnd;
                var segDays = (startDate.Year == endDate.Year)
                    ? totalDays
                    : LaborPolicyService.CountLeaveDaysWithPolicy(segStart, segEnd, "working_days", normSession, holidaySet).Days;

                if (segDays <= 0m) continue;

                var quota = await policyService.GetStaffQuotaSummaryAsync(staffId, y, ct);
                decimal existingSelfDaysInYear = 0m;
                if (prevSelf is not null && prevSelf.LeaveType == "annual" && prevSelf.Status is "pending" or "approved"
                    && prevSelf.StartDate <= yEnd && prevSelf.EndDate >= yStart)
                {
                    if (prevSelf.StartDate >= yStart && prevSelf.EndDate <= yEnd && prevSelf.TotalDays.HasValue)
                    {
                        existingSelfDaysInYear = prevSelf.TotalDays.Value;
                    }
                    else
                    {
                        var ps = prevSelf.StartDate < yStart ? yStart : prevSelf.StartDate;
                        var pe = prevSelf.EndDate > yEnd ? yEnd : prevSelf.EndDate;
                        existingSelfDaysInYear = LaborPolicyService.CountLeaveDaysWithPolicy(ps, pe, "working_days", prevSelf.HalfDaySession, holidaySet).Days;
                    }
                }

                var available = quota.RemainingDays + existingSelfDaysInYear;
                if (segDays > available)
                {
                    throw new AppException(400, $"Số ngày xin nghỉ phép năm {y} ({segDays:0.#} ngày) vượt quỹ phép năm còn lại ({Math.Max(0m, available):0.#} / {quota.TotalEntitlementDays:0.#} ngày). Vui lòng giảm số ngày hoặc tách phần vượt sang Nghỉ không lương.");
                }
            }
        }

        var payer = rule?.PayerType ?? (leaveType is "annual" or "personal_paid" ? "employer" : leaveType is "sick" or "maternity" ? "social_insurance" : "unpaid");
        return new ResolvedLeavePolicy(leaveType, rule?.RuleId, rule?.SubCode, normSession, payer, totalDays);
    }

    private async Task EnsureNoOverlappingLeaveSessionAsync(
        Guid staffId,
        DateOnly startDate,
        DateOnly endDate,
        string halfDaySession,
        Guid? excludeRequestId,
        CancellationToken ct)
    {
        if (db is null)
        {
            if (await repository.HasOverlappingLeaveAsync(staffId, startDate, endDate, excludeRequestId, ct))
                throw new AppException(409, "Bạn đã có đơn nghỉ phép trong khoảng thời gian này.");
            return;
        }

        var overlappingRows = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.StaffId == staffId
                        && (excludeRequestId == null || x.RequestId != excludeRequestId.Value)
                        && (x.Status == "pending" || x.Status == "approved")
                        && startDate <= x.EndDate
                        && endDate >= x.StartDate)
            .ToListAsync(ct);

        foreach (var ex in overlappingRows)
        {
            var exSess = string.IsNullOrWhiteSpace(ex.HalfDaySession) ? "full" : ex.HalfDaySession.ToLowerInvariant();
            bool complementaryHalfDays =
                startDate == endDate
                && ex.StartDate == ex.EndDate
                && startDate == ex.StartDate
                && ((halfDaySession == "morning" && exSess == "afternoon") || (halfDaySession == "afternoon" && exSess == "morning"));

            if (!complementaryHalfDays)
            {
                throw new AppException(409, "Bạn đã có đơn nghỉ phép trùng ngày / buổi trong khoảng thời gian này.");
            }
        }
    }

    private async Task SaveChangesWithDeadlockHandlingAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && sql.Number == 1205)
        {
            throw new AppException(409, "Dữ liệu đang được cập nhật đồng thời. Vui lòng thử lại.");
        }
        catch (SqlException sql) when (sql.Number == 1205)
        {
            throw new AppException(409, "Dữ liệu đang được cập nhật đồng thời. Vui lòng thử lại.");
        }
    }
}
