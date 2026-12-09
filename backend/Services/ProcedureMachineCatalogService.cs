using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Excel;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Models;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Services.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Services;

public sealed class ProcedureMachineCatalogService(
    AppDbContext db,
    IUnitOfWork unitOfWork,
    IAuditLogHelper auditHelper) : IProcedureMachineCatalogService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static DateTime NowVn() => DateTime.UtcNow.AddHours(7);

    public static string GenerateApiKey()
        => "MK-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string NormalizeMachineStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return "active";
        var s = status.Trim().ToLowerInvariant();
        return s switch
        {
            "active" => "active",
            "maintenance" => "maintenance",
            "retired" or "inactive" => "retired",
            _ => throw new AppException(400, "Trạng thái máy chỉ được là: active (Hoạt động), maintenance (Bảo trì) hoặc retired (Ngừng sử dụng).", "status")
        };
    }

    public static string NormalizeMachineType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type)) return "other";
        var t = type.Trim().ToLowerInvariant();
        return t is "laser" or "ultrasound" or "endoscopy" or "xray" or "physiotherapy" or "other" ? t : "other";
    }

    public static IReadOnlyList<MachineTelemetryFieldDto> DefaultTelemetryFields(string machineType) => machineType switch
    {
        "laser" =>
        [
            new("power", "Công suất phát", "W", 10, 100),
            new("pulses", "Số xung tích lũy", "xung", 0, 5000),
            new("temp", "Nhiệt độ đầu chiếu", "°C", 20, 42)
        ],
        "ultrasound" =>
        [
            new("freq", "Tần số đầu dò", "MHz", 3, 12),
            new("depth", "Độ sâu khảo sát", "cm", 4, 24),
            new("gain", "Độ khuếch đại (Gain)", "%", 40, 95)
        ],
        "endoscopy" =>
        [
            new("light", "Cường độ sáng", "%", 50, 100),
            new("pressure", "Áp lực bơm hơi", "mmHg", 5, 20)
        ],
        "xray" =>
        [
            new("kvp", "Điện áp bóng (kVp)", "kV", 40, 125),
            new("mas", "Dòng - Thời gian (mAs)", "mAs", 1, 200)
        ],
        _ =>
        [
            new("power", "Mức công suất", "%", 20, 100),
            new("temp", "Nhiệt độ thiết bị", "°C", 25, 45)
        ]
    };

    public static IReadOnlyList<MachineTelemetryFieldDto> ParseTelemetrySchema(string? json, string machineType)
    {
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<MachineTelemetryFieldDto>>(json, JsonOpts);
                if (parsed is { Count: > 0 })
                {
                    return parsed;
                }
            }
            catch
            {
                // Fallback to default fields
            }
        }
        return DefaultTelemetryFields(machineType);
    }

    public static int ComputeCurrentElapsedSimulatedSeconds(ProcedureExecutionSession session, DateTime utcNow)
    {
        var baseSec = Math.Max(0, session.AccumulatedSimulatedSeconds);
        if (session.Status == "running" && session.SegmentStartedAtUtc.HasValue)
        {
            var deltaReal = Math.Max(0.0, (utcNow - session.SegmentStartedAtUtc.Value).TotalSeconds);
            var scale = Math.Clamp(session.TimeScale, 1, 120);
            baseSec += (int)Math.Round(deltaReal * scale, MidpointRounding.AwayFromZero);
        }
        return baseSec;
    }

    public async Task<IReadOnlyList<ProcedureMachineListItemDto>> ListAsync(
        Guid? facilityId,
        Guid? departmentId,
        string? status,
        string? q,
        bool includeApiKey,
        CancellationToken ct)
    {
        var query = db.ProcedureMachines.AsNoTracking().AsQueryable();

        if (facilityId.HasValue)
        {
            query = query.Where(m => m.FacilityId == facilityId.Value);
        }
        if (departmentId.HasValue)
        {
            query = query.Where(m => m.DepartmentId == departmentId.Value);
        }
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normStatus = NormalizeMachineStatus(status);
            query = query.Where(m => m.Status == normStatus);
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(m =>
                m.MachineCode.Contains(term) ||
                m.MachineName.Contains(term) ||
                (m.RoomName != null && m.RoomName.Contains(term)));
        }

        var machines = await query
            .OrderBy(m => m.Status == "active" ? 0 : m.Status == "maintenance" ? 1 : 2)
            .ThenBy(m => m.MachineCode)
            .ToListAsync(ct);

        if (machines.Count == 0) return [];

        return await HydrateMachinesAsync(machines, includeApiKey, ct);
    }

    public async Task<ProcedureMachineListItemDto> GetByIdAsync(Guid id, bool includeApiKey, CancellationToken ct)
    {
        var machine = await db.ProcedureMachines.AsNoTracking()
            .FirstOrDefaultAsync(m => m.MachineId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy máy thủ thuật.");

        var list = await HydrateMachinesAsync([machine], includeApiKey, ct);
        return list[0];
    }

    public async Task<ProcedureMachineListItemDto> CreateAsync(SaveProcedureMachineRequest request, CancellationToken ct)
    {
        var code = PayrollParameterRules.NormalizeCode(request.Code, 30);
        var name = PayrollParameterRules.RequireText(SimpleXlsxHelper.CollapseSpaces(request.Name), "Tên máy thủ thuật", 150);
        var machineType = NormalizeMachineType(request.MachineType);
        var status = NormalizeMachineStatus(request.Status);
        var roomName = string.IsNullOrWhiteSpace(request.RoomName)
            ? null
            : PayrollParameterRules.RequireText(SimpleXlsxHelper.CollapseSpaces(request.RoomName), "Tên phòng đặt máy", 100);
        var model = string.IsNullOrWhiteSpace(request.Model) ? null : request.Model.Trim();
        var serial = string.IsNullOrWhiteSpace(request.SerialNumber) ? null : request.SerialNumber.Trim();

        await ValidateLocationAndServicesAsync(request.FacilityId, request.DepartmentId, request.SupportedServiceIds, ct);

        var telemetryFields = request.TelemetryFields is { Count: > 0 }
            ? request.TelemetryFields
                .Where(f => !string.IsNullOrWhiteSpace(f.Key) && !string.IsNullOrWhiteSpace(f.Label))
                .Select(f => new MachineTelemetryFieldDto(f.Key.Trim(), f.Label.Trim(), f.Unit?.Trim() ?? "", f.Min, f.Max))
                .ToList()
            : DefaultTelemetryFields(machineType).ToList();

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        if (await db.ProcedureMachines.AnyAsync(m => m.MachineCode == code, ct))
        {
            throw new AppException(409, $"Mã máy thủ thuật '{code}' đã tồn tại.", "code");
        }

        var now = DateTime.UtcNow;
        var entity = new ProcedureMachine
        {
            MachineId = Guid.NewGuid(),
            MachineCode = code,
            MachineName = name,
            MachineType = machineType,
            Model = model,
            SerialNumber = serial,
            FacilityId = request.FacilityId,
            DepartmentId = request.DepartmentId,
            RoomName = roomName,
            TelemetrySchemaJson = JsonSerializer.Serialize(telemetryFields, JsonOpts),
            CalibrationExpiryDate = request.CalibrationExpiryDate,
            Status = status,
            MachineApiKey = GenerateApiKey(),
            CreatedAt = now,
            UpdatedAt = now
        };

        db.ProcedureMachines.Add(entity);
        await unitOfWork.SaveChangesAsync(ct);

        if (request.SupportedServiceIds is { Count: > 0 })
        {
            foreach (var svcId in request.SupportedServiceIds.Distinct())
            {
                db.ProcedureMachineServices.Add(new ProcedureMachineService
                {
                    MachineId = entity.MachineId,
                    ServiceId = svcId
                });
            }
            await unitOfWork.SaveChangesAsync(ct);
        }

        auditHelper.Log("create", "ProcedureMachine", entity.MachineId, null, new
        {
            entity.MachineCode,
            entity.MachineName,
            entity.MachineType,
            entity.FacilityId,
            entity.DepartmentId,
            entity.RoomName,
            entity.Status
        });

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetByIdAsync(entity.MachineId, includeApiKey: true, ct);
    }

    public async Task<ProcedureMachineListItemDto> UpdateAsync(Guid id, SaveProcedureMachineRequest request, CancellationToken ct)
    {
        var code = PayrollParameterRules.NormalizeCode(request.Code, 30);
        var name = PayrollParameterRules.RequireText(SimpleXlsxHelper.CollapseSpaces(request.Name), "Tên máy thủ thuật", 150);
        var machineType = NormalizeMachineType(request.MachineType);
        var status = NormalizeMachineStatus(request.Status);
        var roomName = string.IsNullOrWhiteSpace(request.RoomName)
            ? null
            : PayrollParameterRules.RequireText(SimpleXlsxHelper.CollapseSpaces(request.RoomName), "Tên phòng đặt máy", 100);

        await ValidateLocationAndServicesAsync(request.FacilityId, request.DepartmentId, request.SupportedServiceIds, ct);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var entity = await db.ProcedureMachines.FirstOrDefaultAsync(m => m.MachineId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy máy thủ thuật.");

        if (await db.ProcedureMachines.AnyAsync(m => m.MachineId != id && m.MachineCode == code, ct))
        {
            throw new AppException(409, $"Mã máy thủ thuật '{code}' đã tồn tại.", "code");
        }

        if (status != "active")
        {
            var hasActiveSession = await db.ProcedureExecutionSessions.AnyAsync(
                s => s.MachineId == id && (s.Status == "ready" || s.Status == "running" || s.Status == "paused"), ct);
            if (hasActiveSession)
            {
                throw new AppException(409, "Máy đang có phiên thực hiện chưa kết thúc, không thể chuyển sang bảo trì hoặc ngừng sử dụng.");
            }
        }

        var telemetryFields = request.TelemetryFields is { Count: > 0 }
            ? request.TelemetryFields
                .Where(f => !string.IsNullOrWhiteSpace(f.Key) && !string.IsNullOrWhiteSpace(f.Label))
                .Select(f => new MachineTelemetryFieldDto(f.Key.Trim(), f.Label.Trim(), f.Unit?.Trim() ?? "", f.Min, f.Max))
                .ToList()
            : ParseTelemetrySchema(entity.TelemetrySchemaJson, machineType).ToList();

        entity.MachineCode = code;
        entity.MachineName = name;
        entity.MachineType = machineType;
        entity.Model = string.IsNullOrWhiteSpace(request.Model) ? null : request.Model.Trim();
        entity.SerialNumber = string.IsNullOrWhiteSpace(request.SerialNumber) ? null : request.SerialNumber.Trim();
        entity.FacilityId = request.FacilityId;
        entity.DepartmentId = request.DepartmentId;
        entity.RoomName = roomName;
        entity.CalibrationExpiryDate = request.CalibrationExpiryDate;
        entity.TelemetrySchemaJson = JsonSerializer.Serialize(telemetryFields, JsonOpts);
        entity.Status = status;
        entity.UpdatedAt = DateTime.UtcNow;

        if (request.SupportedServiceIds is not null)
        {
            var existingLinks = await db.ProcedureMachineServices.Where(x => x.MachineId == id).ToListAsync(ct);
            db.ProcedureMachineServices.RemoveRange(existingLinks);
            foreach (var svcId in request.SupportedServiceIds.Distinct())
            {
                db.ProcedureMachineServices.Add(new ProcedureMachineService
                {
                    MachineId = id,
                    ServiceId = svcId
                });
            }
        }

        auditHelper.Log("update", "ProcedureMachine", entity.MachineId, null, new
        {
            entity.MachineCode,
            entity.MachineName,
            entity.MachineType,
            entity.RoomName,
            entity.Status
        });

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetByIdAsync(id, includeApiKey: true, ct);
    }

    public async Task<ProcedureMachineListItemDto> SetStatusAsync(Guid id, string status, CancellationToken ct)
    {
        var normStatus = NormalizeMachineStatus(status);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var entity = await db.ProcedureMachines.FirstOrDefaultAsync(m => m.MachineId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy máy thủ thuật.");

        if (normStatus != "active")
        {
            var hasActiveSession = await db.ProcedureExecutionSessions.AnyAsync(
                s => s.MachineId == id && (s.Status == "ready" || s.Status == "running" || s.Status == "paused"), ct);
            if (hasActiveSession)
            {
                throw new AppException(409, "Máy đang có phiên thực hiện chưa kết thúc, không thể chuyển trạng thái.");
            }
        }

        entity.Status = normStatus;
        entity.UpdatedAt = DateTime.UtcNow;

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetByIdAsync(id, includeApiKey: true, ct);
    }

    public async Task<ProcedureMachineListItemDto> RegenerateApiKeyAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var entity = await db.ProcedureMachines.FirstOrDefaultAsync(m => m.MachineId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy máy thủ thuật.");

        entity.MachineApiKey = GenerateApiKey();
        entity.UpdatedAt = DateTime.UtcNow;

        auditHelper.Log("regenerate_machine_key", "ProcedureMachine", entity.MachineId, null, new
        {
            entity.MachineCode
        });

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetByIdAsync(id, includeApiKey: true, ct);
    }

    public async Task<IReadOnlyList<ProcedureMachineAvailabilityDto>> GetAvailabilityAsync(
        DateOnly procedureDate,
        Guid? serviceId,
        Guid? departmentId,
        Guid? facilityId,
        string? startTime,
        string? endTime,
        Guid? excludeSlipId,
        CancellationToken ct)
    {
        var query = db.ProcedureMachines.AsNoTracking()
            .Where(m => m.Status != "retired");

        if (facilityId.HasValue)
        {
            query = query.Where(m => m.FacilityId == null || m.FacilityId == facilityId.Value);
        }
        if (departmentId.HasValue)
        {
            query = query.Where(m => m.DepartmentId == null || m.DepartmentId == departmentId.Value);
        }

        var machines = await query
            .OrderBy(m => m.Status == "active" ? 0 : 1)
            .ThenBy(m => m.MachineCode)
            .ToListAsync(ct);

        if (machines.Count == 0) return [];

        var machineIds = machines.Select(m => m.MachineId).ToList();

        var links = await db.ProcedureMachineServices.AsNoTracking()
            .Where(l => machineIds.Contains(l.MachineId))
            .ToListAsync(ct);
        var serviceIdsByMachine = links
            .GroupBy(l => l.MachineId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ServiceId).ToHashSet());

        var facilities = await db.ScheduleFacilities.AsNoTracking()
            .ToDictionaryAsync(f => f.Id, f => f.Name, ct);
        var departments = await db.Departments.AsNoTracking()
            .ToDictionaryAsync(d => d.DepartmentId, d => d.Name, ct);

        // Load slips booked on procedureDate assigned to these machines
        var bookedSlips = await (
            from slip in db.ProcedureSlips.AsNoTracking()
            where slip.ProcedureDate == procedureDate
                  && slip.AssignedMachineId != null
                  && machineIds.Contains(slip.AssignedMachineId.Value)
                  && (excludeSlipId == null || slip.SlipId != excludeSlipId.Value)
                  && slip.Status != "rejected" && slip.Status != "cancelled"
            join svc in db.ProcedureServices.AsNoTracking() on slip.ServiceId equals svc.ServiceId
            select new
            {
                slip.SlipId,
                slip.SlipNumber,
                slip.AssignedMachineId,
                slip.DurationHours,
                slip.Status,
                svc.ServiceName
            }).ToListAsync(ct);

        var bookedSlipIds = bookedSlips.Select(x => x.SlipId).ToList();
        var slipTimeMap = new Dictionary<Guid, (TimeOnly Start, TimeOnly End)>();

        if (bookedSlipIds.Count > 0)
        {
            var logs = await db.AuditLogs.AsNoTracking()
                .Where(l => l.EntityType == "ProcedureSlip"
                            && l.EntityId != null
                            && bookedSlipIds.Contains(l.EntityId.Value)
                            && (l.Action == "create" || l.Action == "update" || l.Action == "resubmit" || l.Action == "accountant_adjust_slip"))
                .OrderByDescending(l => l.CreatedAt)
                .ToListAsync(ct);

            foreach (var grp in logs.GroupBy(l => l.EntityId!.Value))
            {
                var latest = grp.First();
                if (TryExtractTimeWindow(latest.NewValue, out var s, out var e))
                {
                    slipTimeMap[grp.Key] = (s, e);
                }
            }
        }

        // Active live sessions if checking today
        var todayVn = DateOnly.FromDateTime(NowVn());
        var activeSessionsByMachine = procedureDate == todayVn
            ? (await db.ProcedureExecutionSessions.AsNoTracking()
                .Where(s => machineIds.Contains(s.MachineId)
                            && (s.Status == "ready" || s.Status == "running" || s.Status == "paused")
                            && (excludeSlipId == null || s.SlipId != excludeSlipId.Value))
                .ToListAsync(ct))
                .GroupBy(s => s.MachineId)
                .ToDictionary(g => g.Key, g => g.First())
            : new Dictionary<Guid, ProcedureExecutionSession>();

        TimeOnly reqEnd = default;
        var hasReqWindow = TryParseTimeOnly(startTime, out var reqStart)
                           && TryParseTimeOnly(endTime, out reqEnd)
                           && reqEnd > reqStart;

        var result = new List<ProcedureMachineAvailabilityDto>();
        foreach (var m in machines)
        {
            var isCalibExpired = m.CalibrationExpiryDate.HasValue && m.CalibrationExpiryDate.Value < procedureDate;
            var supportedSet = serviceIdsByMachine.GetValueOrDefault(m.MachineId);
            var supportsService = !serviceId.HasValue
                                  || supportedSet is null
                                  || supportedSet.Count == 0
                                  || supportedSet.Contains(serviceId.Value);

            var mBookings = new List<MachineBookingSlotDto>();
            string? busyReason = null;
            var isBusy = false;

            if (m.Status != "active")
            {
                isBusy = true;
                busyReason = "Máy đang trong chế độ bảo trì.";
            }
            else if (isCalibExpired)
            {
                isBusy = true;
                busyReason = $"Máy đã hết hạn kiểm định ({m.CalibrationExpiryDate:dd/MM/yyyy}).";
            }
            else if (!supportsService)
            {
                isBusy = true;
                busyReason = "Máy không hỗ trợ dịch vụ thủ thuật này.";
            }

            foreach (var b in bookedSlips.Where(x => x.AssignedMachineId == m.MachineId))
            {
                if (slipTimeMap.TryGetValue(b.SlipId, out var win))
                {
                    mBookings.Add(new MachineBookingSlotDto(
                        b.SlipId,
                        b.SlipNumber,
                        b.ServiceName,
                        win.Start.ToString("HH:mm"),
                        win.End.ToString("HH:mm"),
                        b.Status ?? "pending"));

                    if (!isBusy && hasReqWindow && reqStart < win.End && reqEnd > win.Start)
                    {
                        isBusy = true;
                        busyReason = $"Trùng lịch với phiếu {b.SlipNumber} ({win.Start:HH:mm}-{win.End:HH:mm}).";
                    }
                }
            }

            if (!isBusy && activeSessionsByMachine.TryGetValue(m.MachineId, out var liveSession) && !hasReqWindow)
            {
                isBusy = true;
                busyReason = "Máy đang chạy ca thủ thuật trực tiếp.";
            }

            result.Add(new ProcedureMachineAvailabilityDto(
                m.MachineId,
                m.MachineCode,
                m.MachineName,
                m.MachineType,
                m.RoomName,
                m.FacilityId,
                m.FacilityId.HasValue ? facilities.GetValueOrDefault(m.FacilityId.Value) : null,
                m.DepartmentId,
                m.DepartmentId.HasValue ? departments.GetValueOrDefault(m.DepartmentId.Value) : null,
                m.Status,
                isCalibExpired,
                supportsService,
                isBusy,
                busyReason,
                mBookings));
        }

        return result;
    }

    private async Task ValidateLocationAndServicesAsync(
        Guid? facilityId,
        Guid? departmentId,
        IReadOnlyList<Guid>? serviceIds,
        CancellationToken ct)
    {
        if (facilityId.HasValue)
        {
            var facExists = await db.ScheduleFacilities.AsNoTracking()
                .AnyAsync(f => f.Id == facilityId.Value && f.Status == "active", ct);
            if (!facExists)
            {
                throw new AppException(404, "Cơ sở được chọn không tồn tại hoặc đã ngừng hoạt động.");
            }
        }

        if (departmentId.HasValue)
        {
            var deptExists = await db.Departments.AsNoTracking()
                .AnyAsync(d => d.DepartmentId == departmentId.Value && d.Status == "active", ct);
            if (!deptExists)
            {
                throw new AppException(404, "Khoa/phòng được chọn không tồn tại hoặc đã ngừng hoạt động.");
            }
        }

        if (serviceIds is { Count: > 0 })
        {
            var distinct = serviceIds.Distinct().ToList();
            var validCount = await db.ProcedureServices.AsNoTracking()
                .CountAsync(s => distinct.Contains(s.ServiceId), ct);
            if (validCount != distinct.Count)
            {
                throw new AppException(400, "Một hoặc nhiều dịch vụ thủ thuật được chọn không tồn tại.");
            }
        }
    }

    private async Task<IReadOnlyList<ProcedureMachineListItemDto>> HydrateMachinesAsync(
        IReadOnlyList<ProcedureMachine> machines,
        bool includeApiKey,
        CancellationToken ct)
    {
        var machineIds = machines.Select(m => m.MachineId).ToList();
        var utcNow = DateTime.UtcNow;
        var todayVn = DateOnly.FromDateTime(NowVn());

        var facilities = await db.ScheduleFacilities.AsNoTracking()
            .ToDictionaryAsync(f => f.Id, f => f.Name, ct);
        var departments = await db.Departments.AsNoTracking()
            .ToDictionaryAsync(d => d.DepartmentId, d => d.Name, ct);

        var links = await (
            from l in db.ProcedureMachineServices.AsNoTracking()
            where machineIds.Contains(l.MachineId)
            join s in db.ProcedureServices.AsNoTracking() on l.ServiceId equals s.ServiceId
            orderby s.ServiceCode
            select new { l.MachineId, l.ServiceId, s.ServiceName }).ToListAsync(ct);

        var linksByMachine = links.GroupBy(x => x.MachineId).ToDictionary(g => g.Key, g => g.ToList());

        var activeSessions = await (
            from ses in db.ProcedureExecutionSessions.AsNoTracking()
            where machineIds.Contains(ses.MachineId)
                  && (ses.Status == "ready" || ses.Status == "running" || ses.Status == "paused")
            join slip in db.ProcedureSlips.AsNoTracking() on ses.SlipId equals slip.SlipId
            join svc in db.ProcedureServices.AsNoTracking() on slip.ServiceId equals svc.ServiceId
            join st in db.Staff.AsNoTracking() on ses.OperatorStaffId equals st.StaffId into stJoin
            from st in stJoin.DefaultIfEmpty()
            select new { ses, slip, svc, OperatorCode = st != null ? st.StaffCode : null, OperatorName = st != null ? st.FullName : null }
        ).ToListAsync(ct);

        var sessionMap = activeSessions
            .GroupBy(x => x.ses.MachineId)
            .ToDictionary(g => g.Key, g => g.First());

        return machines.Select(m =>
        {
            var mLinks = linksByMachine.GetValueOrDefault(m.MachineId) ?? [];
            var isCalibExpired = m.CalibrationExpiryDate.HasValue && m.CalibrationExpiryDate.Value < todayVn;
            var isOnline = m.LastHeartbeatAt.HasValue && (utcNow - m.LastHeartbeatAt.Value).TotalSeconds <= 90;

            ProcedureExecutionSessionSyncDto? activeDto = null;
            string runtimeState = m.Status switch
            {
                "maintenance" => "maintenance",
                "retired" => "retired",
                _ => "idle"
            };

            if (sessionMap.TryGetValue(m.MachineId, out var act))
            {
                runtimeState = act.ses.Status;
                var elapsed = ComputeCurrentElapsedSimulatedSeconds(act.ses, utcNow);
                var plannedMins = act.slip.DurationHours is > 0m
                    ? (int)Math.Round(act.slip.DurationHours.Value * 60m, MidpointRounding.AwayFromZero)
                    : (int?)null;

                activeDto = new ProcedureExecutionSessionSyncDto(
                    act.ses.SessionId,
                    act.ses.SlipId,
                    act.slip.SlipNumber,
                    act.svc.ServiceId,
                    act.svc.ServiceName,
                    m.MachineId,
                    m.MachineCode,
                    m.MachineName,
                    m.RoomName,
                    act.ses.OperatorStaffId,
                    act.OperatorCode,
                    act.OperatorName,
                    act.slip.Status ?? "in_progress",
                    act.ses.Status,
                    act.ses.StartedAt,
                    act.ses.SegmentStartedAtUtc,
                    act.ses.PausedAt,
                    act.ses.EndedAt,
                    utcNow,
                    act.ses.AccumulatedSimulatedSeconds,
                    elapsed,
                    act.ses.ActualDurationMinutes,
                    act.ses.ActualStartTimeText,
                    act.ses.ActualEndTimeText,
                    plannedMins,
                    act.ses.IsSimulated,
                    act.ses.TimeScale,
                    act.ses.TelemetrySummaryJson,
                    act.ses.AbortReason,
                    act.ses.LastHeartbeatAt);
            }

            return new ProcedureMachineListItemDto(
                m.MachineId,
                m.MachineCode,
                m.MachineName,
                m.MachineType,
                m.Model,
                m.SerialNumber,
                m.FacilityId,
                m.FacilityId.HasValue ? facilities.GetValueOrDefault(m.FacilityId.Value) : null,
                m.DepartmentId,
                m.DepartmentId.HasValue ? departments.GetValueOrDefault(m.DepartmentId.Value) : null,
                m.RoomName,
                m.CalibrationExpiryDate,
                isCalibExpired,
                m.Status,
                runtimeState,
                isOnline,
                m.LastHeartbeatAt,
                mLinks.Select(x => x.ServiceId).ToList(),
                mLinks.Select(x => x.ServiceName).ToList(),
                ParseTelemetrySchema(m.TelemetrySchemaJson, m.MachineType),
                activeDto,
                includeApiKey ? m.MachineApiKey : null);
        }).ToList();
    }

    public static bool TryParseTimeOnly(string? raw, out TimeOnly time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var clean = raw.Trim();
        var parts = clean.Split(':');
        if (parts.Length < 2) return false;
        if (!int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m)) return false;
        if (h < 0 || h > 23 || m < 0 || m > 59) return false;
        time = new TimeOnly(h, m);
        return true;
    }

    public static bool TryExtractTimeWindow(string? json, out TimeOnly start, out TimeOnly end)
    {
        start = default;
        end = default;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var sText = root.TryGetProperty("startTime", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() : null;
            var eText = root.TryGetProperty("endTime", out var ep) && ep.ValueKind == JsonValueKind.String ? ep.GetString() : null;
            return TryParseTimeOnly(sText, out start) && TryParseTimeOnly(eText, out end) && end > start;
        }
        catch
        {
            return false;
        }
    }
}
