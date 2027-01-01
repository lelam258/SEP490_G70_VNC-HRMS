using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Models;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Services;

public sealed class MachineGatewayService(
    AppDbContext db,
    IUnitOfWork unitOfWork,
    IAuditLogHelper auditHelper,
    IProcedureMachineCatalogService machineCatalog,
    IProcedureSessionNotifier notifier,
    IHostEnvironment? hostEnvironment = null) : IMachineGatewayService
{
    private static DateTime NowVn() => DateTime.UtcNow.AddHours(7);

    private static int NormalizeTimeScale(int scale)
        => scale switch
        {
            <= 1 => 1,
            <= 10 => 10,
            <= 60 => 60,
            _ => 120
        };

    private async Task<ProcedureMachine> RequireMachineByKeyAsync(string? apiKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new AppException(401, "Thiếu khóa xác thực thiết bị (X-Machine-Key).");
        }

        var trimmed = apiKey.Trim();
        var machine = await db.ProcedureMachines
            .FirstOrDefaultAsync(m => m.MachineApiKey == trimmed, ct)
            ?? throw new AppException(401, "Khóa xác thực máy thủ thuật không hợp lệ hoặc đã được cấp mới.");

        if (string.Equals(machine.Status, "retired", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(403, $"Máy '{machine.MachineCode}' đã ngừng sử dụng.");
        }

        return machine;
    }

    public async Task<SimulatorDashboardResponseDto> GetSimulatorDashboardAsync(
        Guid? facilityId,
        Guid? departmentId,
        bool includeApiKey = false,
        CancellationToken ct = default)
    {
        var utcNow = DateTime.UtcNow;
        var todayVn = DateOnly.FromDateTime(NowVn());

        var activeFacilities = await db.ScheduleFacilities.AsNoTracking()
            .Where(f => f.Status == "active")
            .OrderBy(f => f.Name)
            .ToListAsync(ct);

        var facilityDtos = activeFacilities
            .Select(f => new ProcedureLookupFacilityDto(f.Id, f.Name, f.Status))
            .ToList();

        var deptPolicies = await db.SystemPolicies.AsNoTracking()
            .Where(p => p.PolicyKey.StartsWith(DepartmentRepository.DeptFacilityPolicyPrefix))
            .ToListAsync(ct);

        var policyMap = new Dictionary<Guid, List<Guid>>();
        foreach (var p in deptPolicies)
        {
            var rawId = p.PolicyKey.Substring(DepartmentRepository.DeptFacilityPolicyPrefix.Length);
            if (Guid.TryParse(rawId, out var dId) && !string.IsNullOrWhiteSpace(p.PolicyValue))
            {
                try
                {
                    var ids = JsonSerializer.Deserialize<List<Guid>>(p.PolicyValue);
                    if (ids is { Count: > 0 }) policyMap[dId] = ids;
                }
                catch
                {
                    // Ignore malformed JSON
                }
            }
        }

        var allFacilityIds = activeFacilities.Select(f => f.Id).ToList();
        var facilityNameMap = activeFacilities.ToDictionary(f => f.Id, f => f.Name);

        var rawDepts = await db.Departments.AsNoTracking()
            .Where(d => d.Status == "active")
            .OrderBy(d => d.Name)
            .ToListAsync(ct);

        var deptDtos = rawDepts.Select(d =>
        {
            IReadOnlyList<Guid> assigned = policyMap.TryGetValue(d.DepartmentId, out var pIds)
                ? pIds.Where(facilityNameMap.ContainsKey).Distinct().ToList()
                : allFacilityIds;
            if (assigned.Count == 0) assigned = allFacilityIds;
            return new ProcedureLookupDepartmentDto(d.DepartmentId, d.DeptCode, d.Name, assigned);
        }).ToList();

        var machines = await machineCatalog.ListAsync(facilityId, departmentId, null, null, includeApiKey: includeApiKey, ct);

        // Slips ready to be loaded onto a machine: verified, not manual, date <= todayVn, and no active session yet
        var activeSessionSlipIds = (await db.ProcedureExecutionSessions.AsNoTracking()
            .Where(s => s.Status == "ready" || s.Status == "running" || s.Status == "paused" || s.Status == "machine_completed")
            .Select(s => s.SlipId)
            .ToListAsync(ct))
            .ToHashSet();

        var rawSlipsQuery = from slip in db.ProcedureSlips.AsNoTracking()
                            where (slip.Status == "verified" || slip.Status == "approved" || slip.Status == "in_progress")
                                  && slip.ProcedureDate <= todayVn
                            join svc in db.ProcedureServices.AsNoTracking() on slip.ServiceId equals svc.ServiceId
                            where svc.ExecutionMode == "machine_required" || svc.ExecutionMode == "machine_optional"
                            select new { slip, svc };

        if (departmentId.HasValue)
        {
            rawSlipsQuery = rawSlipsQuery.Where(x => x.slip.DepartmentId == departmentId.Value);
        }

        var rawSlips = await rawSlipsQuery
            .OrderByDescending(x => x.slip.ProcedureDate)
            .ThenByDescending(x => x.slip.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        var candidateSlips = rawSlips
            .Where(x => !activeSessionSlipIds.Contains(x.slip.SlipId))
            .ToList();

        var slipIds = candidateSlips.Select(x => x.slip.SlipId).ToList();

        var assignments = slipIds.Count > 0
            ? await (
                from a in db.ProcedureAssignments.AsNoTracking()
                where slipIds.Contains(a.SlipId)
                join st in db.Staff.AsNoTracking() on a.StaffId equals st.StaffId
                select new { a.SlipId, a.StaffId, st.StaffCode, st.FullName, a.Role }
            ).ToListAsync(ct)
            : [];

        var assignmentsBySlip = assignments.GroupBy(x => x.SlipId).ToDictionary(g => g.Key, g => g.ToList());

        var indicatingIds = candidateSlips
            .Where(x => x.slip.IndicatingStaffId.HasValue)
            .Select(x => x.slip.IndicatingStaffId!.Value)
            .Distinct()
            .ToList();

        var indicatingMap = indicatingIds.Count > 0
            ? await db.Staff.AsNoTracking()
                .Where(s => indicatingIds.Contains(s.StaffId))
                .ToDictionaryAsync(s => s.StaffId, s => s.FullName, ct)
            : new Dictionary<Guid, string>();

        var deptNameMap = rawDepts.ToDictionary(d => d.DepartmentId, d => d.Name);

        // Extract planned start/end/facility from latest save audit log
        var slipMetaMap = new Dictionary<Guid, (string? Start, string? End, Guid? FacId, string? FacName)>();
        if (slipIds.Count > 0)
        {
            var logs = await db.AuditLogs.AsNoTracking()
                .Where(l => l.EntityType == "ProcedureSlip"
                            && l.EntityId != null
                            && slipIds.Contains(l.EntityId.Value)
                            && (l.Action == "create" || l.Action == "update" || l.Action == "resubmit" || l.Action == "accountant_adjust_slip"))
                .OrderByDescending(l => l.CreatedAt)
                .ToListAsync(ct);

            foreach (var grp in logs.GroupBy(l => l.EntityId!.Value))
            {
                slipMetaMap[grp.Key] = ExtractSlipMeta(grp.First().NewValue);
            }
        }

        var queuedDtos = new List<SimulatorQueuedSlipDto>();
        foreach (var item in candidateSlips)
        {
            var meta = slipMetaMap.GetValueOrDefault(item.slip.SlipId);
            if (facilityId.HasValue && meta.FacId.HasValue && meta.FacId.Value != facilityId.Value)
            {
                continue;
            }

            var crewRows = assignmentsBySlip.GetValueOrDefault(item.slip.SlipId) ?? [];
            var perf = crewRows.FirstOrDefault(c => string.Equals(c.Role, "performing", StringComparison.OrdinalIgnoreCase))
                       ?? crewRows.FirstOrDefault();

            var indicatingName = item.slip.IndicatingStaffId.HasValue
                ? indicatingMap.GetValueOrDefault(item.slip.IndicatingStaffId.Value)
                : crewRows.FirstOrDefault(c => string.Equals(c.Role, "indicating", StringComparison.OrdinalIgnoreCase))?.FullName;

            queuedDtos.Add(new SimulatorQueuedSlipDto(
                item.slip.SlipId,
                item.slip.SlipNumber,
                item.slip.ProcedureDate,
                item.slip.PatientCode,
                item.svc.ServiceId,
                item.svc.ServiceCode,
                item.svc.ServiceName,
                item.svc.ExecutionMode ?? "manual",
                item.slip.DepartmentId,
                item.slip.DepartmentId.HasValue ? deptNameMap.GetValueOrDefault(item.slip.DepartmentId.Value) : null,
                meta.FacId,
                meta.FacName ?? (meta.FacId.HasValue ? facilityNameMap.GetValueOrDefault(meta.FacId.Value) : null),
                item.slip.AssignedMachineId,
                meta.Start,
                meta.End,
                item.slip.DurationHours,
                indicatingName,
                perf?.StaffCode,
                perf?.FullName,
                crewRows.Select(c => new SimulatorSlipStaffDto(c.StaffId, c.StaffCode, c.FullName, c.Role)).ToList(),
                string.Equals(item.slip.Status, "in_progress", StringComparison.OrdinalIgnoreCase) ? "in_progress" : "verified"));
        }

        return new SimulatorDashboardResponseDto(
            utcNow,
            facilityDtos,
            deptDtos,
            machines,
            queuedDtos);
    }

    public async Task<MachinePreCheckResultDto> PreCheckAsync(
        string machineApiKey,
        MachinePreCheckRequest request,
        CancellationToken ct)
    {
        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        machine.LastHeartbeatAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(ct);

        var todayVn = DateOnly.FromDateTime(NowVn());
        var checks = new List<MachinePreCheckCheckItemDto>();

        var isActive = string.Equals(machine.Status, "active", StringComparison.OrdinalIgnoreCase);
        checks.Add(new MachinePreCheckCheckItemDto(
            "machine_status",
            "Trạng thái vận hành thiết bị",
            isActive,
            isActive ? "Thiết bị đang sẵn sàng (Active)." : $"Thiết bị đang ở trạng thái '{machine.Status}'."));

        var calibOk = !machine.CalibrationExpiryDate.HasValue || machine.CalibrationExpiryDate.Value >= todayVn;
        checks.Add(new MachinePreCheckCheckItemDto(
            "calibration",
            "Hạn kiểm định an toàn y tế",
            calibOk,
            calibOk
                ? (machine.CalibrationExpiryDate.HasValue
                    ? $"Còn hạn kiểm định đến {machine.CalibrationExpiryDate:dd/MM/yyyy}."
                    : "Chưa giới hạn ngày hết hạn kiểm định.")
                : $"Đã hết hạn kiểm định từ {machine.CalibrationExpiryDate:dd/MM/yyyy}."));

        var activeSession = await db.ProcedureExecutionSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.MachineId == machine.MachineId
                                      && (s.Status == "ready" || s.Status == "running" || s.Status == "paused"), ct);
        var idleOk = activeSession is null;
        checks.Add(new MachinePreCheckCheckItemDto(
            "idle_slot",
            "Kênh phiên chạy trên máy",
            idleOk,
            idleOk ? "Máy đang rảnh, sẵn sàng nạp ca mới." : "Máy đang giữ một phiên thực hiện chưa hoàn tất."));

        if (request.SlipId.HasValue)
        {
            var slipInfo = await (
                from sl in db.ProcedureSlips.AsNoTracking()
                where sl.SlipId == request.SlipId.Value
                join sv in db.ProcedureServices.AsNoTracking() on sl.ServiceId equals sv.ServiceId
                select new { sl, sv }
            ).FirstOrDefaultAsync(ct);

            if (slipInfo is null)
            {
                checks.Add(new MachinePreCheckCheckItemDto(
                    "service_compat",
                    "Tương thích phiếu thủ thuật",
                    false,
                    "Không tìm thấy phiếu thủ thuật yêu cầu."));
            }
            else
            {
                var supportedIds = await db.ProcedureMachineServices.AsNoTracking()
                    .Where(x => x.MachineId == machine.MachineId)
                    .Select(x => x.ServiceId)
                    .ToListAsync(ct);

                var modeOk = slipInfo.sv.ExecutionMode is "machine_required" or "machine_optional";
                var svcOk = supportedIds.Count == 0 || supportedIds.Contains(slipInfo.sv.ServiceId);
                var slipReadyForMachine = slipInfo.sl.Status is "verified" or "approved" or "in_progress";
                var doctorStarted = string.Equals(slipInfo.sl.Status, "in_progress", StringComparison.OrdinalIgnoreCase);
                var allSlipOk = modeOk && svcOk && slipReadyForMachine;

                var detail = !slipReadyForMachine
                    ? $"Phiếu {slipInfo.sl.SlipNumber} chưa ở trạng thái Đã giao / Đang thực hiện (hiện tại: {slipInfo.sl.Status})."
                    : !modeOk
                        ? $"Dịch vụ '{slipInfo.sv.ServiceName}' là thủ thuật thủ công (không dùng máy)."
                        : !svcOk
                            ? $"Máy {machine.MachineCode} không được cấu hình hỗ trợ dịch vụ '{slipInfo.sv.ServiceName}'."
                            : $"Phiếu {slipInfo.sl.SlipNumber} ({slipInfo.sv.ServiceName}) tương thích hoàn toàn.";

                checks.Add(new MachinePreCheckCheckItemDto(
                    "service_compat",
                    "Tương thích phiếu & dịch vụ",
                    allSlipOk,
                    detail));

                checks.Add(new MachinePreCheckCheckItemDto(
                    "doctor_started",
                    "Xác nhận bắt đầu từ Bác sĩ / Kíp thực hiện",
                    doctorStarted,
                    doctorStarted
                        ? "Bác sĩ / Kíp thực hiện đã bấm 'Bắt đầu thực hiện' trên phiếu. Máy có quyền khởi chạy."
                        : "Bác sĩ / Kíp thực hiện CHƯA bấm 'Bắt đầu thực hiện' trên phiếu thủ thuật. Chưa có quyền chạy máy."));
            }
        }

        return new MachinePreCheckResultDto(
            machine.MachineId,
            machine.MachineCode,
            machine.MachineName,
            checks.All(c => c.Passed),
            checks);
    }

    public async Task<ProcedureExecutionSessionSyncDto> BindSlipAsync(
        string machineApiKey,
        MachineBindSlipRequest request,
        CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var todayVn = DateOnly.FromDateTime(NowVn());

        if (!string.Equals(machine.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, $"Máy '{machine.MachineCode}' đang ở trạng thái bảo trì/ngừng hoạt động, không thể nạp ca.");
        }

        if (machine.CalibrationExpiryDate.HasValue && machine.CalibrationExpiryDate.Value < todayVn)
        {
            throw new AppException(400, $"Máy '{machine.MachineCode}' đã hết hạn kiểm định ({machine.CalibrationExpiryDate:dd/MM/yyyy}), không được phép vận hành.");
        }

        var busyOnMachine = await db.ProcedureExecutionSessions
            .AnyAsync(s => s.MachineId == machine.MachineId
                           && (s.Status == "ready" || s.Status == "running" || s.Status == "paused"), ct);
        if (busyOnMachine)
        {
            throw new AppException(409, $"Máy '{machine.MachineCode}' đang bận giữ một phiên thủ thuật khác.");
        }

        var slip = await db.ProcedureSlips.FirstOrDefaultAsync(s => s.SlipId == request.SlipId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiếu thủ thuật.");

        if (slip.ProcedureDate > todayVn)
        {
            throw new AppException(400, $"Chưa đến ngày thực hiện ca thủ thuật ({slip.ProcedureDate:dd/MM/yyyy}).");
        }

        var payMonth = $"{slip.ProcedureDate.Year:0000}-{slip.ProcedureDate.Month:00}";
        var monthLocked = await db.PayrollLocks.AsNoTracking()
            .AnyAsync(l => l.PayMonth == payMonth && (l.Status == "locked" || l.Status == "finalized" || l.Status == "exported"), ct);
        if (monthLocked)
        {
            throw new AppException(409, $"Kỳ lương {payMonth} đã khóa sổ, không thể thực hiện ca.");
        }

        var normSlipStatus = (slip.Status ?? "pending").Trim().ToLowerInvariant();
        if (normSlipStatus is not ("verified" or "approved" or "in_progress"))
        {
            throw new AppException(409, $"Chỉ có thể nạp lên máy các phiếu ở trạng thái Đã giao hoặc Đang thực hiện (hiện tại: {slip.Status}).");
        }

        var existingSlipSession = await db.ProcedureExecutionSessions
            .AnyAsync(s => s.SlipId == slip.SlipId
                           && (s.Status == "ready" || s.Status == "running" || s.Status == "paused" || s.Status == "machine_completed"), ct);
        if (existingSlipSession)
        {
            throw new AppException(409, $"Phiếu {slip.SlipNumber} đã được nạp hoặc đã chạy xong trên máy.");
        }

        var service = await db.ProcedureServices.AsNoTracking()
            .FirstOrDefaultAsync(s => s.ServiceId == slip.ServiceId, ct)
            ?? throw new AppException(404, "Không tìm thấy dịch vụ thủ thuật.");

        if (string.Equals(service.ExecutionMode, "manual", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, $"Dịch vụ '{service.ServiceName}' thực hiện thủ công, không chạy qua máy thủ thuật.");
        }

        var supportedIds = await db.ProcedureMachineServices.AsNoTracking()
            .Where(x => x.MachineId == machine.MachineId)
            .Select(x => x.ServiceId)
            .ToListAsync(ct);

        if (supportedIds.Count > 0 && !supportedIds.Contains(service.ServiceId))
        {
            throw new AppException(400, $"Máy '{machine.MachineCode}' không hỗ trợ dịch vụ '{service.ServiceName}'.");
        }

        var utcNow = DateTime.UtcNow;
        machine.LastHeartbeatAt = utcNow;
        slip.AssignedMachineId = machine.MachineId;

        var session = new ProcedureExecutionSession
        {
            SessionId = Guid.NewGuid(),
            SlipId = slip.SlipId,
            MachineId = machine.MachineId,
            Status = "ready",
            IsSimulated = request.IsSimulated,
            TimeScale = NormalizeTimeScale(request.TimeScale),
            LastHeartbeatAt = utcNow,
            CreatedAt = utcNow
        };

        db.ProcedureExecutionSessions.Add(session);

        auditHelper.Log("bind_machine", "ProcedureSlip", slip.SlipId, null, new
        {
            session.SessionId,
            machine.MachineId,
            machine.MachineCode,
            machine.MachineName,
            machine.RoomName,
            note = $"Đã nạp phiếu lên máy {machine.MachineCode} ({machine.MachineName})."
        });

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var dto = await BuildSessionSyncDtoAsync(
            session, slip, service, machine, "bound",
            $"Đã nạp phiếu {slip.SlipNumber} vào {machine.MachineName}.", ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        return dto;
    }

    public async Task<ProcedureExecutionSessionSyncDto> StartSessionAsync(
        string machineApiKey,
        MachineStartSessionRequest request,
        CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var session = await db.ProcedureExecutionSessions
            .FirstOrDefaultAsync(s => s.SessionId == request.SessionId && s.MachineId == machine.MachineId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiên thực hiện trên máy này.");

        if (session.Status == "running")
        {
            throw new AppException(409, "Phiên thủ thuật này đang chạy.");
        }
        if (session.Status != "ready")
        {
            throw new AppException(409, $"Không thể bắt đầu phiên đang ở trạng thái '{session.Status}'.");
        }

        var slip = await db.ProcedureSlips.FirstOrDefaultAsync(s => s.SlipId == session.SlipId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiếu thủ thuật.");

        var normSlipStatus = (slip.Status ?? "").Trim().ToLowerInvariant();
        if (normSlipStatus != "in_progress")
        {
            throw new AppException(
                409,
                "Bác sĩ / Kíp thực hiện chưa bấm 'Bắt đầu thực hiện' trên phiếu thủ thuật. Vui lòng xác nhận bắt đầu trên HRMS trước khi bấm chạy máy.");
        }

        var staffCode = request.OperatorStaffCode?.Trim().ToUpperInvariant() ?? "";
        if (string.IsNullOrWhiteSpace(staffCode))
        {
            throw new AppException(400, "Vui lòng chọn hoặc nhập Mã nhân viên trong kíp thực hiện để vận hành máy.");
        }

        var operatorStaff = await db.Staff.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StaffCode == staffCode && s.Status == "active", ct)
            ?? throw new AppException(404, $"Không tìm thấy nhân sự đang hoạt động với mã '{staffCode}'.");

        var assignments = await db.ProcedureAssignments
            .Where(a => a.SlipId == slip.SlipId)
            .ToListAsync(ct);

        var inCrew = assignments.Any(a => a.StaffId == operatorStaff.StaffId);
        if (!inCrew)
        {
            throw new AppException(
                403,
                $"Nhân sự '{operatorStaff.StaffCode} - {operatorStaff.FullName}' không nằm trong kíp phân công của phiếu {slip.SlipNumber}.");
        }

        var utcNow = DateTime.UtcNow;
        var nowVn = NowVn();
        var todayVn = DateOnly.FromDateTime(nowVn);

        if (slip.ProcedureDate > todayVn)
        {
            throw new AppException(400, $"Chưa đến ngày thực hiện ca thủ thuật ({slip.ProcedureDate:dd/MM/yyyy}).");
        }

        // Extract planned start time to validate the 30-minute early start window
        var saveLogJson = await db.AuditLogs.AsNoTracking()
            .Where(l => l.EntityType == "ProcedureSlip"
                        && l.EntityId == slip.SlipId
                        && (l.Action == "create" || l.Action == "update" || l.Action == "resubmit" || l.Action == "accountant_adjust_slip"))
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => l.NewValue)
            .FirstOrDefaultAsync(ct);
        var (plannedStart, _, _, _) = ExtractSlipMeta(saveLogJson);

        var hasPlannedStart = ProcedureMachineCatalogService.TryParseTimeOnly(plannedStart, out var pStart);
        if (slip.ProcedureDate == todayVn && hasPlannedStart)
        {
            var nowTotalMin = nowVn.Hour * 60 + nowVn.Minute;
            var startTotalMin = pStart.Hour * 60 + pStart.Minute;
            var earliestAllowedMin = startTotalMin - 30;
            if (nowTotalMin < earliestAllowedMin)
            {
                var earliestTime = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Max(0, earliestAllowedMin)));
                throw new AppException(
                    400,
                    $"Chưa đến giờ thực hiện ca thủ thuật (lịch hẹn {pStart:HH:mm}, chỉ được bắt đầu sớm tối đa 30 phút từ {earliestTime:HH:mm}).");
            }
        }

        // On the scheduled procedure date (including within 30 minutes before planned start),
        // always count from the exact moment the machine Start button is pressed.
        // Only fall back to plannedStart when simulating a past-date slip.
        var resolvedStartText = (slip.ProcedureDate < todayVn && session.IsSimulated && hasPlannedStart)
            ? pStart.ToString("HH:mm")
            : TimeOnly.FromDateTime(nowVn).ToString("HH:mm");

        session.OperatorStaffId = operatorStaff.StaffId;
        session.Status = "running";
        session.StartedAt = utcNow;
        session.SegmentStartedAtUtc = utcNow;
        session.ActualStartTimeText = resolvedStartText;
        if (request.TimeScale.HasValue)
        {
            session.TimeScale = NormalizeTimeScale(request.TimeScale.Value);
        }
        session.LastHeartbeatAt = utcNow;
        machine.LastHeartbeatAt = utcNow;

        var oldSlipStatus = slip.Status;
        slip.Status = "in_progress";
        slip.AssignedMachineId = machine.MachineId;
        foreach (var a in assignments)
        {
            a.Status = "in_progress";
        }

        auditHelper.Log("start_procedure", "ProcedureSlip", slip.SlipId, new { status = oldSlipStatus }, new
        {
            status = slip.Status,
            startedByStaffCode = operatorStaff.StaffCode,
            startedByStaffName = operatorStaff.FullName,
            startedAt = utcNow,
            machineCode = machine.MachineCode,
            machineName = machine.MachineName,
            isSimulated = session.IsSimulated,
            timeScale = session.TimeScale,
            note = $"[Máy {machine.MachineCode}] Bắt đầu thực hiện ca bởi {operatorStaff.FullName} ({operatorStaff.StaffCode})."
        });

        // Notify Indicating/Recording staff if different from operator
        if (slip.RecordedBy.HasValue && slip.RecordedBy.Value != operatorStaff.UserId)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = slip.RecordedBy.Value,
                SenderService = "payroll",
                Type = "procedure_started",
                Title = $"Ca thủ thuật {slip.SlipNumber} đang chạy trên máy",
                Body = $"{operatorStaff.FullName} đã bắt đầu ca {slip.SlipNumber} trên {machine.MachineName} ({machine.MachineCode}).",
                ActionUrl = $"/procedures/{slip.SlipId}",
                EntityType = "ProcedureSlip",
                EntityId = slip.SlipId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = utcNow
            });
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var service = await db.ProcedureServices.AsNoTracking()
            .FirstAsync(s => s.ServiceId == slip.ServiceId, ct);

        var dto = await BuildSessionSyncDtoAsync(
            session, slip, service, machine, "started",
            $"Máy {machine.MachineCode} đã bắt đầu chạy ca {slip.SlipNumber} (Vận hành: {operatorStaff.FullName}).", ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        await notifier.BroadcastSlipChangedAsync(slip.SlipId, "in_progress", dto.EventMessage, ct);
        return dto;
    }

    public async Task<ProcedureExecutionSessionSyncDto> PauseSessionAsync(
        string machineApiKey,
        MachineSessionActionRequest request,
        CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var session = await db.ProcedureExecutionSessions
            .FirstOrDefaultAsync(s => s.SessionId == request.SessionId && s.MachineId == machine.MachineId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiên thực hiện.");

        if (session.Status != "running")
        {
            throw new AppException(409, "Chỉ có thể tạm dừng khi máy đang ở trạng thái Đang chạy.");
        }

        var utcNow = DateTime.UtcNow;
        session.AccumulatedSimulatedSeconds = ProcedureMachineCatalogService.ComputeCurrentElapsedSimulatedSeconds(session, utcNow);
        session.SegmentStartedAtUtc = null;
        session.PausedAt = utcNow;
        session.Status = "paused";
        session.LastHeartbeatAt = utcNow;
        machine.LastHeartbeatAt = utcNow;

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var slip = await db.ProcedureSlips.AsNoTracking().FirstAsync(s => s.SlipId == session.SlipId, ct);
        var service = await db.ProcedureServices.AsNoTracking().FirstAsync(s => s.ServiceId == slip.ServiceId, ct);

        var dto = await BuildSessionSyncDtoAsync(
            session, slip, service, machine, "paused",
            $"Đã tạm dừng máy {machine.MachineCode} tại mốc {session.AccumulatedSimulatedSeconds / 60} phút.", ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        return dto;
    }

    public async Task<ProcedureExecutionSessionSyncDto> ResumeSessionAsync(
        string machineApiKey,
        MachineSessionActionRequest request,
        CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var session = await db.ProcedureExecutionSessions
            .FirstOrDefaultAsync(s => s.SessionId == request.SessionId && s.MachineId == machine.MachineId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiên thực hiện.");

        if (session.Status != "paused")
        {
            throw new AppException(409, "Chỉ có thể tiếp tục khi máy đang ở trạng thái Tạm dừng.");
        }

        var utcNow = DateTime.UtcNow;
        if (session.PausedAt.HasValue)
        {
            session.AccumulatedPausedSeconds += Math.Max(0, (int)Math.Round((utcNow - session.PausedAt.Value).TotalSeconds));
        }

        session.PausedAt = null;
        session.SegmentStartedAtUtc = utcNow;
        session.Status = "running";
        session.LastHeartbeatAt = utcNow;
        machine.LastHeartbeatAt = utcNow;

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var slip = await db.ProcedureSlips.AsNoTracking().FirstAsync(s => s.SlipId == session.SlipId, ct);
        var service = await db.ProcedureServices.AsNoTracking().FirstAsync(s => s.ServiceId == slip.ServiceId, ct);

        var dto = await BuildSessionSyncDtoAsync(
            session, slip, service, machine, "resumed",
            $"Máy {machine.MachineCode} tiếp tục thực hiện ca {slip.SlipNumber}.", ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        return dto;
    }

    public async Task<ProcedureExecutionSessionSyncDto> ChangeTimeScaleAsync(
        string machineApiKey,
        MachineChangeTimeScaleRequest request,
        CancellationToken ct)
    {
        if (request.TimeScale > 1 && hostEnvironment is not null && !hostEnvironment.IsDevelopment())
        {
            throw new AppException(403, "Chỉ cho phép tăng tốc mô phỏng (TimeScale > 1x) trong môi trường thử nghiệm/phát triển.");
        }

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var session = await db.ProcedureExecutionSessions
            .FirstOrDefaultAsync(s => s.SessionId == request.SessionId && s.MachineId == machine.MachineId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiên thực hiện.");

        if (session.Status is "machine_completed" or "aborted")
        {
            throw new AppException(409, "Phiên đã kết thúc, không thể đổi tốc độ mô phỏng.");
        }

        var utcNow = DateTime.UtcNow;
        if (session.Status == "running")
        {
            session.AccumulatedSimulatedSeconds = ProcedureMachineCatalogService.ComputeCurrentElapsedSimulatedSeconds(session, utcNow);
            session.SegmentStartedAtUtc = utcNow;
        }

        session.TimeScale = NormalizeTimeScale(request.TimeScale);
        session.IsSimulated = true;
        session.LastHeartbeatAt = utcNow;
        machine.LastHeartbeatAt = utcNow;

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var slip = await db.ProcedureSlips.AsNoTracking().FirstAsync(s => s.SlipId == session.SlipId, ct);
        var service = await db.ProcedureServices.AsNoTracking().FirstAsync(s => s.ServiceId == slip.ServiceId, ct);

        var dto = await BuildSessionSyncDtoAsync(
            session, slip, service, machine, "timescale_changed",
            $"Đã chuyển tốc độ mô phỏng sang {session.TimeScale}x.", ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        return dto;
    }

    public async Task<ProcedureExecutionSessionSyncDto?> HeartbeatAsync(
        string machineApiKey,
        MachineHeartbeatRequest request,
        CancellationToken ct)
    {
        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var utcNow = DateTime.UtcNow;
        machine.LastHeartbeatAt = utcNow;

        ProcedureExecutionSession? session = null;
        if (request.SessionId.HasValue)
        {
            session = await db.ProcedureExecutionSessions
                .FirstOrDefaultAsync(s => s.SessionId == request.SessionId.Value && s.MachineId == machine.MachineId, ct);
            if (session is not null)
            {
                session.LastHeartbeatAt = utcNow;
                if (!string.IsNullOrWhiteSpace(request.TelemetryJson))
                {
                    session.TelemetrySummaryJson = request.TelemetryJson;
                }
            }
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (session is null) return null;

        var slip = await db.ProcedureSlips.AsNoTracking().FirstAsync(s => s.SlipId == session.SlipId, ct);
        var service = await db.ProcedureServices.AsNoTracking().FirstAsync(s => s.ServiceId == slip.ServiceId, ct);

        var dto = await BuildSessionSyncDtoAsync(session, slip, service, machine, "heartbeat", null, ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        return dto;
    }

    public async Task<ProcedureExecutionSessionSyncDto> CompleteSessionAsync(
        string machineApiKey,
        MachineCompleteSessionRequest request,
        CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var session = await db.ProcedureExecutionSessions
            .FirstOrDefaultAsync(s => s.SessionId == request.SessionId && s.MachineId == machine.MachineId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiên thực hiện.");

        if (session.Status == "machine_completed")
        {
            throw new AppException(409, "Phiên máy này đã được xác nhận hoàn tất trước đó.");
        }
        if (session.Status is not ("running" or "paused"))
        {
            throw new AppException(400, "Chỉ có thể hoàn tất khi phiên máy đã bắt đầu thực hiện.");
        }

        var utcNow = DateTime.UtcNow;
        var totalSimSeconds = Math.Max(60, ProcedureMachineCatalogService.ComputeCurrentElapsedSimulatedSeconds(session, utcNow));
        var actualMinutes = Math.Clamp((int)Math.Round(totalSimSeconds / 60.0, MidpointRounding.AwayFromZero), 1, 2880);

        var startText = session.ActualStartTimeText;
        if (!ProcedureMachineCatalogService.TryParseTimeOnly(startText, out var startPoint))
        {
            startPoint = TimeOnly.FromDateTime(NowVn());
            startText = startPoint.ToString("HH:mm");
        }

        var startMin = startPoint.Hour * 60 + startPoint.Minute;
        var endMin = Math.Min(23 * 60 + 59, startMin + actualMinutes);
        if (endMin <= startMin)
        {
            startMin = Math.Max(0, endMin - Math.Min(actualMinutes, 23 * 60 + 58));
            startPoint = new TimeOnly(startMin / 60, startMin % 60);
            startText = startPoint.ToString("HH:mm");
        }
        var endPoint = new TimeOnly(endMin / 60, endMin % 60);
        var endText = endPoint.ToString("HH:mm");

        session.AccumulatedSimulatedSeconds = totalSimSeconds;
        session.SegmentStartedAtUtc = null;
        session.PausedAt = null;
        session.EndedAt = utcNow;
        session.ActualDurationMinutes = actualMinutes;
        session.ActualStartTimeText = startText;
        session.ActualEndTimeText = endText;
        if (!string.IsNullOrWhiteSpace(request.TelemetrySummaryJson))
        {
            session.TelemetrySummaryJson = request.TelemetrySummaryJson;
        }
        session.Status = "machine_completed";
        session.LastHeartbeatAt = utcNow;
        machine.LastHeartbeatAt = utcNow;

        var slip = await db.ProcedureSlips.FirstAsync(s => s.SlipId == session.SlipId, ct);
        var service = await db.ProcedureServices.AsNoTracking().FirstAsync(s => s.ServiceId == slip.ServiceId, ct);

        auditHelper.Log("machine_complete_procedure", "ProcedureSlip", slip.SlipId, null, new
        {
            session.SessionId,
            machine.MachineCode,
            machine.MachineName,
            actualDurationMinutes = actualMinutes,
            actualStartTime = startText,
            actualEndTime = endText,
            isSimulated = session.IsSimulated,
            note = $"[Máy {machine.MachineCode}] Đã chạy xong ca thủ thuật ({actualMinutes} phút, {startText}-{endText}). Chờ Bác sĩ xác nhận hoàn thành."
        });

        // Notify performing staff and indicating/recording staff
        var notifyUserIds = new HashSet<Guid>();
        if (slip.RecordedBy.HasValue) notifyUserIds.Add(slip.RecordedBy.Value);

        var crewStaffIds = await db.ProcedureAssignments.AsNoTracking()
            .Where(a => a.SlipId == slip.SlipId)
            .Select(a => a.StaffId)
            .ToListAsync(ct);

        if (crewStaffIds.Count > 0)
        {
            var crewUsers = await db.Staff.AsNoTracking()
                .Where(s => crewStaffIds.Contains(s.StaffId) && s.UserId != Guid.Empty)
                .Select(s => s.UserId)
                .ToListAsync(ct);
            foreach (var uid in crewUsers) notifyUserIds.Add(uid);
        }

        foreach (var uid in notifyUserIds)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = uid,
                SenderService = "payroll",
                Type = "procedure_machine_completed",
                Title = $"Máy {machine.MachineCode} đã hoàn tất ca {slip.SlipNumber}",
                Body = $"Thời lượng máy ghi nhận: {actualMinutes} phút ({startText} - {endText}). Bác sĩ thực hiện vui lòng kiểm tra và bấm Xác nhận hoàn thành.",
                ActionUrl = $"/procedures/{slip.SlipId}",
                EntityType = "ProcedureSlip",
                EntityId = slip.SlipId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = utcNow
            });
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var dto = await BuildSessionSyncDtoAsync(
            session, slip, service, machine, "machine_completed",
            $"Máy {machine.MachineCode} đã hoàn tất ({actualMinutes} phút). Đã đồng bộ giờ sang phiếu chờ Bác sĩ chốt ca.", ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        await notifier.BroadcastSlipChangedAsync(slip.SlipId, slip.Status ?? "in_progress", dto.EventMessage, ct);
        return dto;
    }

    public async Task<ProcedureExecutionSessionSyncDto> AbortSessionAsync(
        string machineApiKey,
        MachineAbortSessionRequest request,
        CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length < 3)
        {
            throw new AppException(400, "Vui lòng nhập lý do dừng khẩn cấp / báo lỗi máy (tối thiểu 3 ký tự).");
        }

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var machine = await RequireMachineByKeyAsync(machineApiKey, ct);
        var session = await db.ProcedureExecutionSessions
            .FirstOrDefaultAsync(s => s.SessionId == request.SessionId && s.MachineId == machine.MachineId, ct)
            ?? throw new AppException(404, "Không tìm thấy phiên thực hiện.");

        if (session.Status is "machine_completed" or "aborted")
        {
            throw new AppException(409, "Phiên máy này đã kết thúc trước đó.");
        }

        var utcNow = DateTime.UtcNow;
        session.AccumulatedSimulatedSeconds = ProcedureMachineCatalogService.ComputeCurrentElapsedSimulatedSeconds(session, utcNow);
        session.SegmentStartedAtUtc = null;
        session.PausedAt = null;
        session.EndedAt = utcNow;
        session.AbortReason = reason;
        session.Status = "aborted";
        session.LastHeartbeatAt = utcNow;
        machine.LastHeartbeatAt = utcNow;

        var slip = await db.ProcedureSlips.FirstAsync(s => s.SlipId == session.SlipId, ct);
        var service = await db.ProcedureServices.AsNoTracking().FirstAsync(s => s.ServiceId == slip.ServiceId, ct);

        // Return slip back to 'verified' so it can be re-bound to another machine or cancelled cleanly
        if (string.Equals(slip.Status, "in_progress", StringComparison.OrdinalIgnoreCase))
        {
            slip.Status = "verified";
            var assignments = await db.ProcedureAssignments.Where(a => a.SlipId == slip.SlipId).ToListAsync(ct);
            foreach (var a in assignments)
            {
                a.Status = "verified";
            }
        }

        auditHelper.Log("machine_abort_procedure", "ProcedureSlip", slip.SlipId, null, new
        {
            session.SessionId,
            machine.MachineCode,
            machine.MachineName,
            reason,
            note = $"[Sự cố / Dừng máy {machine.MachineCode}] {reason} (Phiếu chuyển về trạng thái Đã giao để đổi máy hoặc xử lý)."
        });

        var notifyUserIds = new HashSet<Guid>();
        if (slip.RecordedBy.HasValue) notifyUserIds.Add(slip.RecordedBy.Value);
        var crewStaffIds = await db.ProcedureAssignments.AsNoTracking()
            .Where(a => a.SlipId == slip.SlipId)
            .Select(a => a.StaffId)
            .ToListAsync(ct);
        if (crewStaffIds.Count > 0)
        {
            var crewUsers = await db.Staff.AsNoTracking()
                .Where(s => crewStaffIds.Contains(s.StaffId) && s.UserId != Guid.Empty)
                .Select(s => s.UserId)
                .ToListAsync(ct);
            foreach (var uid in crewUsers) notifyUserIds.Add(uid);
        }

        foreach (var uid in notifyUserIds)
        {
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.NewGuid(),
                RecipientId = uid,
                SenderService = "payroll",
                Type = "procedure_machine_aborted",
                Title = $"Cảnh báo dừng máy {machine.MachineCode} (Ca {slip.SlipNumber})",
                Body = $"Phiên trên máy {machine.MachineName} đã dừng khẩn cấp: {reason}. Phiếu đã được mở khóa để chuyển máy khác hoặc hủy.",
                ActionUrl = $"/procedures/{slip.SlipId}",
                EntityType = "ProcedureSlip",
                EntityId = slip.SlipId,
                Channel = "in_app",
                IsRead = false,
                CreatedAt = utcNow
            });
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var dto = await BuildSessionSyncDtoAsync(
            session, slip, service, machine, "aborted",
            $"Dừng phiên trên {machine.MachineCode}: {reason}", ct);
        await notifier.BroadcastSessionUpdateAsync(dto, ct);
        await notifier.BroadcastSlipChangedAsync(slip.SlipId, slip.Status ?? "verified", dto.EventMessage, ct);
        return dto;
    }

    private async Task<ProcedureExecutionSessionSyncDto> BuildSessionSyncDtoAsync(
        ProcedureExecutionSession session,
        ProcedureSlip slip,
        ProcedureService service,
        ProcedureMachine machine,
        string eventType,
        string? eventMessage,
        CancellationToken ct)
    {
        var utcNow = DateTime.UtcNow;
        var elapsed = ProcedureMachineCatalogService.ComputeCurrentElapsedSimulatedSeconds(session, utcNow);
        var plannedMins = slip.DurationHours is > 0m
            ? (int)Math.Round(slip.DurationHours.Value * 60m, MidpointRounding.AwayFromZero)
            : (int?)null;

        string? opCode = null;
        string? opName = null;
        if (session.OperatorStaffId.HasValue)
        {
            var st = await db.Staff.AsNoTracking()
                .Where(x => x.StaffId == session.OperatorStaffId.Value)
                .Select(x => new { x.StaffCode, x.FullName })
                .FirstOrDefaultAsync(ct);
            opCode = st?.StaffCode;
            opName = st?.FullName;
        }

        return new ProcedureExecutionSessionSyncDto(
            session.SessionId,
            slip.SlipId,
            slip.SlipNumber,
            service.ServiceId,
            service.ServiceName,
            machine.MachineId,
            machine.MachineCode,
            machine.MachineName,
            machine.RoomName,
            session.OperatorStaffId,
            opCode,
            opName,
            slip.Status ?? "verified",
            session.Status,
            session.StartedAt,
            session.SegmentStartedAtUtc,
            session.PausedAt,
            session.EndedAt,
            utcNow,
            session.AccumulatedSimulatedSeconds,
            elapsed,
            session.ActualDurationMinutes,
            session.ActualStartTimeText,
            session.ActualEndTimeText,
            plannedMins,
            session.IsSimulated,
            session.TimeScale,
            session.TelemetrySummaryJson,
            session.AbortReason,
            session.LastHeartbeatAt,
            eventType,
            eventMessage);
    }

    private static (string? Start, string? End, Guid? FacilityId, string? FacilityName) ExtractSlipMeta(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return (null, null, null, null);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var s = root.TryGetProperty("startTime", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() : null;
            var e = root.TryGetProperty("endTime", out var ep) && ep.ValueKind == JsonValueKind.String ? ep.GetString() : null;
            Guid? facId = null;
            if (root.TryGetProperty("facilityId", out var fp) && fp.ValueKind == JsonValueKind.String && Guid.TryParse(fp.GetString(), out var g))
            {
                facId = g;
            }
            var facName = root.TryGetProperty("facilityName", out var fnp) && fnp.ValueKind == JsonValueKind.String ? fnp.GetString() : null;
            return (s, e, facId, facName);
        }
        catch
        {
            return (null, null, null, null);
        }
    }
}
