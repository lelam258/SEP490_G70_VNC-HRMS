using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Common.Utils;
using Vnc.HRMS.DTOs.Attendance;
using Vnc.HRMS.Models;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Services;

public sealed class AttendanceExcuseService(
    AppDbContext db,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    IAuditLogHelper auditHelper,
    ILaborPolicyService? policyService = null)
{
    private const long MaxProofBytes = 10 * 1024 * 1024;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/jpg", "image/png", "image/webp" };

    private async Task<(string[] AvailableShifts, Guid? FacilityId, bool HasApprovedFullDayLeave)> GetTodayMainScheduleAsync(
        Guid staffId, DateOnly today, CancellationToken ct)
    {
        var approvedLeaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.StaffId == staffId && l.Status == "approved" && l.StartDate <= today && l.EndDate >= today)
            .Select(l => l.HalfDaySession)
            .ToListAsync(ct);

        bool hasFullDayLeave = approvedLeaves.Any(string.IsNullOrWhiteSpace);
        if (hasFullDayLeave)
        {
            return ([], null, true);
        }

        var leaveSessions = approvedLeaves
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var todayPlans = await PublishedAttendancePlans.Load(db, today, today, ct);
        var staffMainPlans = todayPlans
            .Where(p => p.StaffId == staffId && (p.Shift == "morning" || p.Shift == "afternoon"))
            .ToArray();

        var availableShifts = staffMainPlans
            .Select(p => p.Shift.ToLowerInvariant())
            .Where(shift => !leaveSessions.Contains(shift))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(shift => shift == "morning" ? 0 : 1)
            .ToArray();

        var firstFacility = staffMainPlans.FirstOrDefault().FacilityId;
        return (availableShifts, firstFacility != Guid.Empty ? firstFacility : null, false);
    }

    public async Task<int> GetMonthlyLimitAsync(DateOnly asOfDate, CancellationToken ct)
    {
        if (policyService is null) return AttendancePenaltyRules.DefaultMonthlyExcuseLimit;
        var val = await policyService.GetConfigValueAsync("monthly_late_early_excuse_limit", asOfDate, AttendancePenaltyRules.DefaultMonthlyExcuseLimit, ct);
        return Math.Clamp((int)val, 1, 31);
    }

    public async Task<MyAttendanceExcuseOverviewDto> GetMyOverviewAsync(Guid userId, string? rawMonth, CancellationToken ct)
    {
        var today = TimeHelper.TodayInVietnam();
        var month = string.IsNullOrWhiteSpace(rawMonth) ? today.ToString("yyyy-MM") : rawMonth.Trim();
        var (start, end) = AttendanceRules.Month(month);
        var limit = await GetMonthlyLimitAsync(end, ct);

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct)
            ?? throw new AppException(404, "Tài khoản chưa liên kết hồ sơ nhân viên.");

        var rows = await db.AttendanceExcuseRequests.AsNoTracking()
            .Where(x => x.StaffId == staff.StaffId && x.ExcuseDate >= start && x.ExcuseDate <= end)
            .OrderByDescending(x => x.ExcuseDate)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

        var usedCount = rows.Count(x => string.Equals(x.Status, "recorded", StringComparison.OrdinalIgnoreCase));
        var remaining = Math.Max(0, limit - usedCount);
        var todayRows = rows.Where(x => x.ExcuseDate == today && string.Equals(x.Status, "recorded", StringComparison.OrdinalIgnoreCase)).ToList();
        var todayTypes = todayRows.Select(x => x.ExcuseType).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        var payrollLocked = await IsMonthLockedAsync(today.ToString("yyyy-MM"), ct);
        var (todayShifts, _, hasFullDayLeave) = await GetTodayMainScheduleAsync(staff.StaffId, today, ct);
        var mapped = await MapItemsAsync(rows, start, end, limit, ct);

        return new MyAttendanceExcuseOverviewDto(
            Month: month,
            Today: today,
            MonthlyLimit: limit,
            UsedCount: usedCount,
            RemainingCount: remaining,
            HasSubmittedToday: todayRows.Count > 0,
            TodayExcuseTypes: todayTypes,
            PayrollLocked: payrollLocked,
            HasScheduleToday: todayShifts.Length > 0 && !hasFullDayLeave,
            TodayScheduledShifts: todayShifts,
            HasApprovedFullDayLeaveToday: hasFullDayLeave,
            Items: mapped);
    }

    public async Task<AttendanceExcuseItemDto> CreateMyExcuseAsync(Guid userId, CreateAttendanceExcuseForm form, CancellationToken ct)
    {
        var today = TimeHelper.TodayInVietnam();
        var targetDate = form.ExcuseDate ?? today;
        // Linh hoạt cho phép nộp trước 1 ngày, trong ngày hoặc nộp bù 1 ngày sau khi phát sinh sự cố.
        if (targetDate < today.AddDays(-1) || targetDate > today.AddDays(1))
        {
            throw new AppException(400, $"Đơn xin phép đi muộn / về sớm chỉ áp dụng trong khoảng từ {today.AddDays(-1):dd/MM/yyyy} đến {today.AddDays(1):dd/MM/yyyy}.");
        }

        var monthStr = targetDate.ToString("yyyy-MM");
        var monthStart = new DateOnly(targetDate.Year, targetDate.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var excuseType = (form.ExcuseType ?? "").Trim().ToLowerInvariant();
        if (excuseType is not ("late" or "early" or "both"))
        {
            throw new AppException(400, "Loại xin phép không hợp lệ (chọn Đi muộn, Về sớm hoặc Cả hai).");
        }

        var shiftSession = string.IsNullOrWhiteSpace(form.ShiftSession)
            ? (excuseType == "late" ? "morning" : excuseType == "early" ? "afternoon" : "full_day")
            : form.ShiftSession.Trim().ToLowerInvariant();
        if (shiftSession is not ("morning" or "afternoon" or "full_day"))
        {
            throw new AppException(400, "Buổi áp dụng không hợp lệ (morning | afternoon | full_day).");
        }

        var reason = (form.Reason ?? "").Trim();
        if (reason.Length < 5 || reason.Length > 500)
        {
            throw new AppException(400, "Vui lòng nhập lý do xin phép (từ 5 đến 500 ký tự).");
        }

        // Pre-validate staff & targetDate's published schedule before uploading proof image
        var preStaff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct)
            ?? throw new AppException(404, "Tài khoản chưa liên kết hồ sơ nhân viên.");

        var (dayShifts, scheduledFacilityId, hasFullDayLeave) = await GetTodayMainScheduleAsync(preStaff.StaffId, targetDate, ct);
        if (hasFullDayLeave)
        {
            throw new AppException(400, $"Ngày {targetDate:dd/MM/yyyy} bạn đang có đơn nghỉ phép cả ngày đã được duyệt, không cần nộp đơn xin đi muộn / về sớm.");
        }
        if (dayShifts.Length == 0)
        {
            throw new AppException(400, $"Ngày {targetDate:dd/MM/yyyy} bạn không có lịch làm việc ca chính đã công bố nên không thể nộp đơn xin phép đi muộn / về sớm.");
        }
        bool hasMorning = dayShifts.Contains("morning", StringComparer.OrdinalIgnoreCase);
        bool hasAfternoon = dayShifts.Contains("afternoon", StringComparer.OrdinalIgnoreCase);
        if (shiftSession == "morning" && !hasMorning)
        {
            throw new AppException(400, $"Ngày {targetDate:dd/MM/yyyy} bạn không có lịch làm việc Ca sáng.");
        }
        if (shiftSession == "afternoon" && !hasAfternoon)
        {
            throw new AppException(400, $"Ngày {targetDate:dd/MM/yyyy} bạn không có lịch làm việc Ca chiều.");
        }
        if (shiftSession == "full_day" && (!hasMorning || !hasAfternoon))
        {
            var onlyLabel = hasMorning ? "Ca sáng" : "Ca chiều";
            throw new AppException(400, $"Ngày {targetDate:dd/MM/yyyy} bạn chỉ có lịch làm việc {onlyLabel}, vui lòng chọn đúng ca áp dụng.");
        }

        var proofUrl = await UploadProofImageAsync(form.ProofImage, ct);
        var limit = await GetMonthlyLimitAsync(targetDate, ct);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct)
            ?? throw new AppException(404, "Tài khoản chưa liên kết hồ sơ nhân viên.");

        if (!string.Equals(staff.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, "Hồ sơ nhân viên đang ngừng hoạt động, không thể gửi đơn xin phép.");
        }

        if (targetDate < staff.DateJoined || (staff.DateLeft.HasValue && targetDate > staff.DateLeft.Value))
        {
            throw new AppException(400, "Ngày gửi đơn nằm ngoài thời gian công tác của nhân viên.");
        }

        if (await IsMonthLockedAsync(monthStr, ct))
        {
            throw new AppException(409, $"Bảng công / kỳ lương tháng {monthStr} đã chốt khóa sổ, không thể gửi thêm đơn xin phép.");
        }

        var existingInMonth = await db.AttendanceExcuseRequests.AsNoTracking()
            .Where(x => x.StaffId == staff.StaffId && x.ExcuseDate >= monthStart && x.ExcuseDate <= monthEnd && x.Status == "recorded")
            .ToListAsync(ct);

        if (existingInMonth.Count >= limit)
        {
            throw new AppException(400, $"Bạn đã sử dụng hết {limit}/{limit} lượt xin phép đi muộn / về sớm trong tháng {targetDate:MM/yyyy}. Hạn mức sẽ tự động làm mới vào ngày 01 tháng sau.");
        }

        var existingOnDate = existingInMonth.Where(x => x.ExcuseDate == targetDate).ToList();
        if (existingOnDate.Any(x => x.ExcuseType == "both" || excuseType == "both" || string.Equals(x.ExcuseType, excuseType, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AppException(409, $"Bạn đã gửi đơn xin phép đi muộn / về sớm loại này cho ngày {targetDate:dd/MM/yyyy}.");
        }

        Guid? facilityId = scheduledFacilityId;

        var now = DateTime.UtcNow;
        var entity = new AttendanceExcuseRequest
        {
            ExcuseId = Guid.NewGuid(),
            StaffId = staff.StaffId,
            DepartmentId = staff.DepartmentId,
            FacilityId = facilityId,
            ExcuseDate = targetDate,
            ExcuseType = excuseType,
            ShiftSession = shiftSession,
            Reason = reason,
            ProofImageUrl = proofUrl,
            Status = "recorded",
            CreatedAt = now,
            UpdatedAt = now
        };

        db.AttendanceExcuseRequests.Add(entity);
        auditHelper.Log("create_attendance_excuse", "AttendanceExcuseRequest", entity.ExcuseId, null, new
        {
            entity.StaffId,
            entity.ExcuseDate,
            entity.ExcuseType,
            entity.ShiftSession,
            entity.Reason,
            entity.ProofImageUrl,
            entity.Status
        });

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var mapped = await MapItemsAsync([entity], monthStart, monthEnd, limit, ct);
        return mapped[0];
    }

    public async Task<AttendanceExcuseListDto> ListAllAsync(AttendanceExcuseFilter filter, CancellationToken ct)
    {
        var today = TimeHelper.TodayInVietnam();
        var month = string.IsNullOrWhiteSpace(filter.Month) ? today.ToString("yyyy-MM") : filter.Month.Trim();
        var (start, end) = AttendanceRules.Month(month);
        var limit = await GetMonthlyLimitAsync(end, ct);

        var query = db.AttendanceExcuseRequests.AsNoTracking()
            .Where(x => x.ExcuseDate >= start && x.ExcuseDate <= end);

        if (filter.FacilityId.HasValue)
            query = query.Where(x => x.FacilityId == filter.FacilityId.Value);
        if (filter.DepartmentId.HasValue)
            query = query.Where(x => x.DepartmentId == filter.DepartmentId.Value);
        if (filter.StaffId.HasValue)
            query = query.Where(x => x.StaffId == filter.StaffId.Value);
        if (!string.IsNullOrWhiteSpace(filter.ExcuseType) && filter.ExcuseType != "all")
        {
            var t = filter.ExcuseType.Trim().ToLowerInvariant();
            query = query.Where(x => x.ExcuseType == t);
        }
        if (!string.IsNullOrWhiteSpace(filter.Status) && filter.Status != "all")
        {
            var s = filter.Status.Trim().ToLowerInvariant();
            query = query.Where(x => x.Status == s);
        }

        var allMatching = await query
            .OrderByDescending(x => x.ExcuseDate)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLowerInvariant();
            var matchedStaffIds = (await db.Staff.AsNoTracking()
                .Where(s => s.StaffCode.ToLower().Contains(term) || s.FullName.ToLower().Contains(term))
                .Select(s => s.StaffId)
                .ToListAsync(ct)).ToHashSet();

            allMatching = allMatching
                .Where(x => matchedStaffIds.Contains(x.StaffId)
                            || x.Reason.ToLowerInvariant().Contains(term))
                .ToList();
        }

        var recordedCount = allMatching.Count(x => x.Status == "recorded");
        var invalidatedCount = allMatching.Count(x => x.Status == "invalidated");
        var total = allMatching.Count;
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var page = Math.Clamp(filter.Page, 1, Math.Max(1, (total + pageSize - 1) / pageSize));
        var pageRows = allMatching.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        var items = await MapItemsAsync(pageRows, start, end, limit, ct);
        var monthLocked = await IsMonthLockedAsync(month, ct);
        var canReviewMonth = !monthLocked;
        string? reviewLockReason = monthLocked
            ? $"Bảng công / kỳ lương tháng {month} đã chốt khóa sổ, không thể thay đổi trạng thái đơn."
            : null;
        return new AttendanceExcuseListDto(month, limit, total, page, pageSize, recordedCount, invalidatedCount, items, canReviewMonth, reviewLockReason);
    }

    public async Task<Guid?> ResolveDepartmentManagerScopeAsync(Guid userId, CancellationToken ct)
    {
        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (staff is null) return null;
        var dept = await db.Departments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.ManagerId == staff.StaffId && d.Status == "active", ct);
        return dept?.DepartmentId;
    }

    public async Task<AttendanceExcuseItemDto> ReviewAsync(
        Guid actorUserId,
        Guid excuseId,
        ReviewAttendanceExcuseRequest request,
        CancellationToken ct)
    {
        var action = (request.Action ?? "").Trim().ToLowerInvariant();
        if (action is not ("invalidate" or "restore"))
        {
            throw new AppException(400, "Hành động không hợp lệ (chỉ hỗ trợ 'invalidate' hoặc 'restore').");
        }

        var note = request.Note?.Trim();
        if (action == "invalidate" && (string.IsNullOrWhiteSpace(note) || note.Length < 5))
        {
            throw new AppException(400, "Vui lòng nhập lý do đánh dấu không hợp lệ (tối thiểu 5 ký tự).");
        }

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var entity = await db.AttendanceExcuseRequests.FirstOrDefaultAsync(x => x.ExcuseId == excuseId, ct)
            ?? throw new AppException(404, "Không tìm thấy đơn xin phép đi muộn / về sớm.");

        var payMonth = entity.ExcuseDate.ToString("yyyy-MM");
        if (await IsMonthLockedAsync(payMonth, ct))
        {
            throw new AppException(409, $"Bảng công / kỳ lương tháng {payMonth} đã chốt khóa sổ, không thể thay đổi trạng thái đơn xin phép.");
        }

        var oldStatus = entity.Status;
        var targetStatus = action == "invalidate" ? "invalidated" : "recorded";
        if (string.Equals(oldStatus, targetStatus, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(409, targetStatus == "invalidated"
                ? "Đơn này đã ở trạng thái không hợp lệ."
                : "Đơn này đang ở trạng thái đã ghi nhận hợp lệ.");
        }

        var start = new DateOnly(entity.ExcuseDate.Year, entity.ExcuseDate.Month, 1);
        var end = start.AddMonths(1).AddDays(-1);
        var limit = await GetMonthlyLimitAsync(end, ct);

        if (targetStatus == "recorded")
        {
            var activeInMonth = await db.AttendanceExcuseRequests.AsNoTracking()
                .Where(x => x.StaffId == entity.StaffId && x.ExcuseId != entity.ExcuseId
                            && x.ExcuseDate >= start && x.ExcuseDate <= end && x.Status == "recorded")
                .ToListAsync(ct);

            if (activeInMonth.Count >= limit)
            {
                throw new AppException(400, $"Nhân sự đã sử dụng đủ {limit}/{limit} lượt hợp lệ trong tháng {entity.ExcuseDate:MM/yyyy}, không thể khôi phục thêm đơn này.");
            }

            if (activeInMonth.Any(x => x.ExcuseDate == entity.ExcuseDate
                    && (x.ExcuseType == "both" || entity.ExcuseType == "both" || string.Equals(x.ExcuseType, entity.ExcuseType, StringComparison.OrdinalIgnoreCase))))
            {
                throw new AppException(409, $"Nhân sự đã có một đơn hợp lệ khác cùng loại trong ngày {entity.ExcuseDate:dd/MM/yyyy}, không thể khôi phục đơn này.");
            }
        }

        var now = DateTime.UtcNow;
        entity.Status = targetStatus;
        entity.ReviewedBy = actorUserId;
        entity.ReviewedAt = now;
        entity.ReviewNote = note;
        entity.UpdatedAt = now;

        auditHelper.Log(
            action == "invalidate" ? "invalidate_attendance_excuse" : "restore_attendance_excuse",
            "AttendanceExcuseRequest",
            entity.ExcuseId,
            new { Status = oldStatus },
            new { entity.Status, entity.ReviewNote, entity.ReviewedBy });

        var staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffId == entity.StaffId, ct);
        if (staff is not null && staff.UserId != Guid.Empty)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = staff.UserId,
                SenderService = "AttendanceExcuse",
                Type = action == "invalidate" ? "excuse_invalidated" : "excuse_restored",
                Title = action == "invalidate"
                    ? "Đơn xin phép đi muộn / về sớm bị đánh dấu không hợp lệ"
                    : "Đơn xin phép đi muộn / về sớm đã được khôi phục hợp lệ",
                Body = action == "invalidate"
                    ? $"Đơn xin phép ngày {entity.ExcuseDate:dd/MM/yyyy} bị đánh dấu không hợp lệ (đã hoàn lại 1 lượt hạn mức trong tháng; sẽ áp dụng quy định khấu trừ giờ giấc nếu có). Lý do: {note}."
                    : $"Đơn xin phép ngày {entity.ExcuseDate:dd/MM/yyyy} đã được khôi phục trạng thái miễn khấu trừ.",
                ActionUrl = "/schedules",
                EntityType = "AttendanceExcuseRequest",
                EntityId = entity.ExcuseId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = now
            });
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var mapped = await MapItemsAsync([entity], start, end, limit, ct);
        return mapped[0];
    }

    private async Task<bool> IsMonthLockedAsync(string payMonth, CancellationToken ct)
    {
        var payrollLocked = await db.PayrollLocks.AsNoTracking()
            .AnyAsync(l => l.PayMonth == payMonth
                && (l.Status == "locked" || l.Status == "finalized" || l.Status == "exported" || l.Status == "paid"), ct);
        if (payrollLocked) return true;
        return await db.MonthlyTimesheets.AsNoTracking()
            .AnyAsync(t => t.PayMonth == payMonth && (t.Status == "locked" || t.Status == "confirmed"), ct);
    }

    private async Task<string> UploadProofImageAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            throw new AppException(400, "Bắt buộc đính kèm ảnh minh chứng đã xin phép (JPG, PNG hoặc WEBP).");
        if (file.Length > MaxProofBytes)
            throw new AppException(400, "Ảnh minh chứng không được vượt quá 10 MB.");

        var ext = Path.GetExtension(file.FileName ?? "");
        if (!AllowedExtensions.Contains(ext) || (!string.IsNullOrWhiteSpace(file.ContentType) && !AllowedContentTypes.Contains(file.ContentType)))
            throw new AppException(400, "Ảnh minh chứng chỉ chấp nhận định dạng JPG, PNG hoặc WEBP.");

        await using var stream = file.OpenReadStream();
        var uploaded = await fileService.UploadAsync(stream, file.FileName!, file.ContentType ?? "image/jpeg", file.Length, ct);
        return uploaded.Url;
    }

    private async Task<IReadOnlyList<AttendanceExcuseItemDto>> MapItemsAsync(
        IReadOnlyList<AttendanceExcuseRequest> rows,
        DateOnly monthStart,
        DateOnly monthEnd,
        int monthlyLimit,
        CancellationToken ct)
    {
        if (rows.Count == 0) return [];

        var staffIds = rows.Select(x => x.StaffId).Distinct().ToArray();
        var staffMap = await db.Staff.AsNoTracking()
            .Where(s => staffIds.Contains(s.StaffId))
            .ToDictionaryAsync(s => s.StaffId, ct);

        var deptIds = rows.Where(x => x.DepartmentId.HasValue).Select(x => x.DepartmentId!.Value)
            .Concat(staffMap.Values.Where(s => s.DepartmentId.HasValue).Select(s => s.DepartmentId!.Value))
            .Distinct().ToArray();
        var deptMap = deptIds.Length > 0
            ? await db.Departments.AsNoTracking().Where(d => deptIds.Contains(d.DepartmentId)).ToDictionaryAsync(d => d.DepartmentId, d => d.Name, ct)
            : new Dictionary<Guid, string>();

        var posIds = staffMap.Values.Where(s => s.PositionId.HasValue).Select(s => s.PositionId!.Value).Distinct().ToArray();
        var posMap = posIds.Length > 0
            ? await db.Positions.AsNoTracking().Where(p => posIds.Contains(p.PositionId)).ToDictionaryAsync(p => p.PositionId, p => p.Name, ct)
            : new Dictionary<Guid, string>();

        var facIds = rows.Where(x => x.FacilityId.HasValue).Select(x => x.FacilityId!.Value).Distinct().ToArray();
        var facMap = facIds.Length > 0
            ? await db.ScheduleFacilities.AsNoTracking().Where(f => facIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Name, ct)
            : new Dictionary<Guid, string>();

        var reviewerIds = rows.Where(x => x.ReviewedBy.HasValue).Select(x => x.ReviewedBy!.Value).Distinct().ToArray();
        var reviewerMap = reviewerIds.Length > 0
            ? await db.Users.AsNoTracking().Where(u => reviewerIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName ?? u.Username, ct)
            : new Dictionary<Guid, string>();

        var monthlyCounts = await db.AttendanceExcuseRequests.AsNoTracking()
            .Where(x => staffIds.Contains(x.StaffId) && x.ExcuseDate >= monthStart && x.ExcuseDate <= monthEnd && x.Status == "recorded")
            .GroupBy(x => x.StaffId)
            .Select(g => new { StaffId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.StaffId, x => x.Count, ct);

        var dates = rows.Select(x => x.ExcuseDate).Distinct().ToArray();
        var attendanceList = await db.AttendanceRecords.AsNoTracking()
            .Where(r => staffIds.Contains(r.StaffId) && dates.Contains(r.WorkDate) && (r.ShiftType == null || r.ShiftType == "" || r.ShiftType == "main"))
            .ToListAsync(ct);
        var attendanceMap = attendanceList
            .GroupBy(r => (r.StaffId, r.WorkDate))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.ValidationStatus == "confirmed").First());

        var result = new List<AttendanceExcuseItemDto>(rows.Count);
        foreach (var r in rows)
        {
            staffMap.TryGetValue(r.StaffId, out var st);
            var deptId = r.DepartmentId ?? st?.DepartmentId;
            var deptName = deptId.HasValue ? deptMap.GetValueOrDefault(deptId.Value) : null;
            var posName = st?.PositionId is Guid pid ? posMap.GetValueOrDefault(pid) : null;
            var facName = r.FacilityId.HasValue ? facMap.GetValueOrDefault(r.FacilityId.Value) : null;
            var used = monthlyCounts.GetValueOrDefault(r.StaffId, 0);
            attendanceMap.TryGetValue((r.StaffId, r.ExcuseDate), out var att);

            int? lateMin = att?.LateMinutes;
            int? earlyMin = att?.EarlyMinutes;
            if (att is not null && lateMin is null && earlyMin is null)
            {
                var pairs = OvertimeRules.Pairs(att);
                var (l, e) = AttendancePenaltyRules.ComputeLateEarlyMinutes(att.WorkDate, pairs);
                lateMin = l;
                earlyMin = e;
            }

            result.Add(new AttendanceExcuseItemDto(
                ExcuseId: r.ExcuseId,
                StaffId: r.StaffId,
                StaffCode: st?.StaffCode ?? "",
                StaffName: st?.FullName ?? "Nhân viên",
                DepartmentId: deptId,
                DepartmentName: deptName,
                PositionName: posName,
                FacilityId: r.FacilityId,
                FacilityName: facName,
                ExcuseDate: r.ExcuseDate,
                ExcuseType: r.ExcuseType,
                ShiftSession: r.ShiftSession,
                Reason: r.Reason,
                ProofImageUrl: r.ProofImageUrl,
                Status: r.Status,
                MonthlyUsedCount: used,
                MonthlyLimit: monthlyLimit,
                RemainingCountInMonth: Math.Max(0, monthlyLimit - used),
                AttendanceRecordId: att?.AttendanceId,
                ActualCheckIn: att?.CheckIn,
                ActualCheckOut: att?.CheckOut,
                LateMinutes: lateMin,
                EarlyMinutes: earlyMin,
                ReviewedByName: r.ReviewedBy.HasValue ? reviewerMap.GetValueOrDefault(r.ReviewedBy.Value) : null,
                ReviewedAt: r.ReviewedAt,
                ReviewNote: r.ReviewNote,
                CreatedAt: r.CreatedAt));
        }

        return result;
    }
}
