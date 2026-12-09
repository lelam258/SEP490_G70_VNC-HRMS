using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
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
    Vnc.HRMS.Persistence.AppDbContext? db = null) : ILeaveRequestService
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

    public async Task<decimal> CountMyLeaveDaysAsync(Guid userId, DateOnly startDate, DateOnly endDate, CancellationToken ct)
    {
        var staff = await repository.FindStaffByUserIdAsync(userId, ct)
            ?? throw new AppException(404, NotFoundStaffMessage);
        if (!staff.DepartmentId.HasValue)
        {
            throw new AppException(400, "Nhân viên chưa được phân bổ khoa/phòng để duyệt đơn.");
        }
        return await CountLeaveDaysAsync(staff.StaffId, staff.DepartmentId.Value, startDate, endDate, ct);
    }

    /// <summary>Số ngày nghỉ theo lịch đã công bố của nhân viên; tuần chưa có lịch tạm tính T2–T7.</summary>
    private async Task<decimal> CountLeaveDaysAsync(Guid staffId, Guid departmentId, DateOnly startDate, DateOnly endDate, CancellationToken ct)
    {
        LeaveRules.ValidateDates(startDate, endDate);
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

        if (!await repository.IsValidLeaveTypeAsync(input.LeaveType, ct))
        {
            throw new AppException(400, "Loại nghỉ phép không hợp lệ.");
        }

        var totalDays = await CountLeaveDaysAsync(staff.StaffId, staff.DepartmentId.Value, input.StartDate, input.EndDate, ct);
        var reason = LeaveRules.ValidateAndNormalizeReason(input.Reason);

        var hasOverlap = await repository.HasOverlappingLeaveAsync(staff.StaffId, input.StartDate, input.EndDate, null, ct);
        if (hasOverlap)
        {
            throw new AppException(409, "Bạn đã có đơn nghỉ phép trong khoảng thời gian này.");
        }

        var attachmentUrl = await UploadAttachmentAsync(input.Attachment, ct);

        var leaveRequest = new LeaveRequest
        {
            RequestId = Guid.NewGuid(),
            StaffId = staff.StaffId,
            DepartmentId = staff.DepartmentId.Value,
            LeaveType = input.LeaveType.Trim().ToLowerInvariant(),
            StartDate = input.StartDate,
            EndDate = input.EndDate,
            TotalDays = totalDays,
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

        // Same field rules as creating a request.
        if (!await repository.IsValidLeaveTypeAsync(input.LeaveType, ct))
        {
            throw new AppException(400, "Loại nghỉ phép không hợp lệ.");
        }
        var leaveType = input.LeaveType.Trim().ToLowerInvariant();
        var totalDays = await CountLeaveDaysAsync(staff.StaffId, staff.DepartmentId.Value, input.StartDate, input.EndDate, ct);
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

        var hasOverlap = await repository.HasOverlappingLeaveAsync(staff.StaffId, input.StartDate, input.EndDate, requestId, ct);
        if (hasOverlap)
        {
            throw new AppException(409, "Bạn đã có đơn nghỉ phép trong khoảng thời gian này.");
        }

        var attachmentUrl = input.Attachment is { Length: > 0 }
            ? await UploadAttachmentAsync(input.Attachment, ct)
            : input.RemoveAttachment ? null : leaveRequest.AttachmentUrl;

        var oldSnapshot = new
        {
            leaveRequest.LeaveType,
            leaveRequest.StartDate,
            leaveRequest.EndDate,
            leaveRequest.TotalDays,
            leaveRequest.Reason,
            leaveRequest.AttachmentUrl
        };

        var changed = leaveRequest.LeaveType != leaveType
            || leaveRequest.StartDate != input.StartDate
            || leaveRequest.EndDate != input.EndDate
            || leaveRequest.TotalDays != totalDays
            || leaveRequest.Reason != reason
            || leaveRequest.AttachmentUrl != attachmentUrl;

        if (changed)
        {
            leaveRequest.LeaveType = leaveType;
            leaveRequest.StartDate = input.StartDate;
            leaveRequest.EndDate = input.EndDate;
            leaveRequest.TotalDays = totalDays;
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
