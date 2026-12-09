using System.Data;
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

public sealed class ProcedureServiceCatalogService(
    AppDbContext db,
    IUnitOfWork unitOfWork,
    IAuditLogHelper auditHelper) : IProcedureServiceCatalogService
{
    private static string NormalizeServiceStatus(string? status)
        => string.IsNullOrWhiteSpace(status) ? "active" : status.Trim().ToLowerInvariant();

    public static string NormalizeExecutionMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return "manual";
        var m = mode.Trim().ToLowerInvariant();
        return m switch
        {
            "manual" or "thu cong" or "thủ công" or "khong dung may" or "không dùng máy" => "manual",
            "machine_optional" or "optional" or "tuy chon may" or "tùy chọn máy" or "tùy chọn" => "machine_optional",
            "machine_required" or "required" or "bat buoc may" or "bắt buộc máy" or "bắt buộc" => "machine_required",
            _ => throw new AppException(400, "Hình thức thực hiện chỉ được là: Thủ công (manual), Tùy chọn máy (machine_optional) hoặc Bắt buộc máy (machine_required).", "executionMode")
        };
    }

    private static string SafeExecutionMode(string? mode)
        => mode is "manual" or "machine_optional" or "machine_required" ? mode : "manual";

    private static string NormalizeSlipStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return "pending";
        var s = status.Trim().ToLowerInvariant();
        return s switch
        {
            "approved" => "verified",
            "hr_approved" => "hr_checked",
            _ => s
        };
    }

    public async Task<ProcedureServiceListItemDto[]> ListAsync(ProcedureServiceListFilter filter, CancellationToken ct)
    {
        var query = db.ProcedureServices.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            var status = PayrollParameterRules.NormalizeStatus(filter.Status);
            if (status == "active")
            {
                query = query.Where(s => s.Status == "active" || s.Status == null);
            }
            else
            {
                query = query.Where(s => s.Status == status);
            }
        }

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            var cat = filter.Category.Trim();
            query = query.Where(s => s.Category == cat);
        }

        if (!string.IsNullOrWhiteSpace(filter.ExecutionMode))
        {
            var execMode = NormalizeExecutionMode(filter.ExecutionMode);
            if (execMode == "manual")
            {
                query = query.Where(s => s.ExecutionMode == "manual" || s.ExecutionMode == null || s.ExecutionMode == "");
            }
            else
            {
                query = query.Where(s => s.ExecutionMode == execMode);
            }
        }

        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var q = filter.Q.Trim();
            query = query.Where(s =>
                s.ServiceCode.Contains(q) ||
                s.ServiceName.Contains(q) ||
                (s.Category != null && s.Category.Contains(q)));
        }

        var services = await query
            .OrderBy(s => s.ServiceCode)
            .ToListAsync(ct);

        if (services.Count == 0)
        {
            return [];
        }

        var serviceIds = services.Select(s => s.ServiceId).ToList();

        var slipCounts = await db.ProcedureSlips.AsNoTracking()
            .Where(x => serviceIds.Contains(x.ServiceId))
            .GroupBy(x => x.ServiceId)
            .Select(g => new { ServiceId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ServiceId, x => x.Count, ct);

        var activeRuleCounts = await db.CommissionRules.AsNoTracking()
            .Where(r => r.ServiceId != null && serviceIds.Contains(r.ServiceId.Value) && (r.Status == "active" || r.Status == null))
            .GroupBy(r => r.ServiceId!.Value)
            .Select(g => new { ServiceId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ServiceId, x => x.Count, ct);

        return services
            .Select(s => new ProcedureServiceListItemDto(
                s.ServiceId,
                s.ServiceCode,
                s.ServiceName,
                s.Category,
                s.BasePrice,
                NormalizeServiceStatus(s.Status),
                slipCounts.GetValueOrDefault(s.ServiceId, 0),
                activeRuleCounts.GetValueOrDefault(s.ServiceId, 0),
                SafeExecutionMode(s.ExecutionMode)))
            .ToArray();
    }

    private const string CategoriesPolicyKey = "procedure_service_categories";

    private static List<string> ParseCustomCategories(string? policyValue)
    {
        if (string.IsNullOrWhiteSpace(policyValue)) return new List<string>();
        try
        {
            var items = JsonSerializer.Deserialize<List<string>>(policyValue);
            return items?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToList() ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }

    public async Task<string[]> ListCategoriesAsync(CancellationToken ct)
    {
        var serviceCategories = await db.ProcedureServices.AsNoTracking()
            .Where(s => s.Category != null && s.Category != "")
            .Select(s => s.Category!)
            .Distinct()
            .ToListAsync(ct);

        var ruleCategories = await db.CommissionRules.AsNoTracking()
            .Where(r => r.ServiceCategory != null && r.ServiceCategory != "")
            .Select(r => r.ServiceCategory!)
            .Distinct()
            .ToListAsync(ct);

        var policy = await db.SystemPolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PolicyKey == CategoriesPolicyKey, ct);
        var customCategories = ParseCustomCategories(policy?.PolicyValue);

        var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in serviceCategories.Concat(ruleCategories).Concat(customCategories))
        {
            var clean = c.Trim();
            if (!string.IsNullOrEmpty(clean) && !merged.ContainsKey(clean))
            {
                merged[clean] = clean;
            }
        }

        return merged.Values.OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public async Task<string[]> CreateCategoryAsync(string name, CancellationToken ct)
    {
        var clean = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(clean))
        {
            throw new AppException(400, "Tên nhóm dịch vụ không được để trống.");
        }
        if (clean.Length > 100)
        {
            throw new AppException(400, "Tên nhóm dịch vụ tối đa 100 ký tự.");
        }

        var existingAll = await ListCategoriesAsync(ct);
        if (existingAll.Any(c => string.Equals(c, clean, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AppException(409, $"Nhóm dịch vụ '{clean}' đã tồn tại.");
        }

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var policy = await db.SystemPolicies.FirstOrDefaultAsync(p => p.PolicyKey == CategoriesPolicyKey, ct);
        var customList = ParseCustomCategories(policy?.PolicyValue);
        if (!customList.Any(c => string.Equals(c, clean, StringComparison.OrdinalIgnoreCase)))
        {
            customList.Add(clean);
        }

        var serialized = JsonSerializer.Serialize(customList);
        if (policy is null)
        {
            db.SystemPolicies.Add(new SystemPolicy
            {
                PolicyId = Guid.NewGuid(),
                PolicyKey = CategoriesPolicyKey,
                PolicyValue = serialized,
                ValueType = "json",
                Description = "Danh sách nhóm dịch vụ thủ thuật tùy chỉnh",
                UpdatedAt = DateTime.UtcNow
            });
        }
        else
        {
            policy.PolicyValue = serialized;
            policy.UpdatedAt = DateTime.UtcNow;
        }

        auditHelper.Log("create_category", "ProcedureServiceCategory", null, null, new { name = clean });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await ListCategoriesAsync(ct);
    }

    public async Task<ProcedureServiceDetailDto> GetDetailAsync(Guid id, CancellationToken ct)
    {
        var service = await db.ProcedureServices.AsNoTracking()
            .FirstOrDefaultAsync(s => s.ServiceId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy danh mục thủ thuật.");

        var slipsQuery =
            from slip in db.ProcedureSlips.AsNoTracking()
            where slip.ServiceId == id
            join dept in db.Departments.AsNoTracking() on slip.DepartmentId equals dept.DepartmentId into deptJoin
            from dept in deptJoin.DefaultIfEmpty()
            orderby slip.ProcedureDate descending, slip.CreatedAt descending
            select new
            {
                slip.SlipId,
                slip.SlipNumber,
                slip.ProcedureDate,
                slip.PatientCode,
                DepartmentName = dept != null ? dept.Name : null,
                ChargedAmount = slip.ChargedAmount ?? 0m,
                DirectCost = slip.DirectCost ?? 0m,
                slip.IsAfterHours,
                slip.Status
            };

        var allSlips = await slipsQuery.ToListAsync(ct);
        var slipIds = allSlips.Select(x => x.SlipId).ToList();

        var commissionBySlip = slipIds.Count == 0
            ? new Dictionary<Guid, decimal>()
            : await db.ProcedureAssignments.AsNoTracking()
                .Where(a => slipIds.Contains(a.SlipId))
                .GroupBy(a => a.SlipId)
                .Select(g => new
                {
                    SlipId = g.Key,
                    TotalCommission = g.Sum(x => x.CommissionAmount ?? 0m)
                })
                .ToDictionaryAsync(x => x.SlipId, x => x.TotalCommission, ct);

        int pendingSlips = 0, hrCheckedSlips = 0, verifiedSlips = 0, rejectedSlips = 0;
        decimal totalChargedAmount = 0m, totalCommissionAmount = 0m;

        foreach (var s in allSlips)
        {
            var st = NormalizeSlipStatus(s.Status);
            switch (st)
            {
                case "pending": pendingSlips++; break;
                case "hr_checked": hrCheckedSlips++; break;
                case "verified":
                case "completed": verifiedSlips++; break;
                case "rejected": rejectedSlips++; break;
            }
            if (st != "rejected" && st != "cancelled")
            {
                totalChargedAmount += s.ChargedAmount;
                totalCommissionAmount += commissionBySlip.GetValueOrDefault(s.SlipId, 0m);
            }
        }

        var recentSlips = allSlips
            .Take(20)
            .Select(s => new ProcedureServiceSlipSummaryDto(
                s.SlipId,
                s.SlipNumber,
                s.ProcedureDate,
                s.PatientCode,
                s.DepartmentName,
                s.ChargedAmount,
                s.DirectCost,
                s.IsAfterHours,
                commissionBySlip.GetValueOrDefault(s.SlipId, 0m),
                NormalizeSlipStatus(s.Status)))
            .ToList();

        var category = service.Category;
        var rules = await (
            from r in db.CommissionRules.AsNoTracking()
            where r.ServiceId == id || (r.ServiceId == null && category != null && r.ServiceCategory == category)
            join p in db.Positions.AsNoTracking() on r.PositionId equals p.PositionId into posJoin
            from p in posJoin.DefaultIfEmpty()
            orderby r.ServiceId descending, r.Status, r.Role, r.EffectiveFrom descending
            select new ProcedureServiceRuleSummaryDto(
                r.RuleId,
                r.ServiceId == id,
                p != null ? p.Name : null,
                r.Role,
                r.TimeCondition,
                r.ValueType,
                r.CommissionValue,
                r.EffectiveFrom,
                r.EffectiveTo,
                r.Status ?? "active")
        ).ToListAsync(ct);

        var directRules = rules.Where(r => r.IsDirectRule).ToList();
        var activeDirectRuleCount = directRules.Count(r => r.Status == "active");
        var categoryRuleCount = rules.Count(r => !r.IsDirectRule);

        var overrides = await (
            from o in db.StaffCommissionOverrides.AsNoTracking()
            where o.ServiceId == id || (o.ServiceId == null && category != null && o.ServiceCategory == category)
            join st in db.Staff.AsNoTracking() on o.StaffId equals st.StaffId
            orderby o.ServiceId descending, o.Status, st.StaffCode, o.Role
            select new ProcedureServiceOverrideSummaryDto(
                o.OverrideId,
                o.StaffId,
                st.StaffCode,
                st.FullName,
                o.ServiceId == id,
                o.Role,
                o.TimeCondition,
                o.ValueType,
                o.CommissionValue,
                o.EffectiveFrom,
                o.EffectiveTo,
                o.Status ?? "active")
        ).ToListAsync(ct);

        var rawLogs = await (
            from log in db.AuditLogs.AsNoTracking()
            where log.EntityType == "ProcedureService" && log.EntityId == id
            join u in db.Users.AsNoTracking() on log.UserId equals u.UserId into uJoin
            from u in uJoin.DefaultIfEmpty()
            orderby log.CreatedAt descending
            select new
            {
                log.LogId,
                log.Action,
                log.Username,
                ActorFullName = u != null ? u.FullName : null,
                log.OldValue,
                log.NewValue,
                log.CreatedAt
            }
        ).Take(30).ToListAsync(ct);

        var auditHistory = rawLogs
            .Select(l => new ProcedureSlipAuditItemDto(
                l.LogId,
                l.Action,
                l.Username,
                l.ActorFullName ?? l.Username,
                FormatAuditDetail(l.Action, l.OldValue, l.NewValue),
                l.CreatedAt))
            .ToList();

        return new ProcedureServiceDetailDto(
            service.ServiceId,
            service.ServiceCode,
            service.ServiceName,
            service.Category,
            service.BasePrice,
            NormalizeServiceStatus(service.Status),
            allSlips.Count,
            pendingSlips,
            hrCheckedSlips,
            verifiedSlips,
            rejectedSlips,
            totalChargedAmount,
            totalCommissionAmount,
            directRules.Count,
            activeDirectRuleCount,
            categoryRuleCount,
            overrides.Count,
            recentSlips,
            rules,
            overrides,
            auditHistory,
            SafeExecutionMode(service.ExecutionMode));
    }

    public async Task<ProcedureServiceListItemDto> CreateAsync(CreateProcedureServiceRequest request, CancellationToken ct)
    {
        var code = PayrollParameterRules.NormalizeCode(request.Code, 30);
        var name = PayrollParameterRules.RequireText(request.Name, "Tên thủ thuật", 200);
        var category = string.IsNullOrWhiteSpace(request.Category)
            ? null
            : PayrollParameterRules.RequireText(request.Category, "Nhóm dịch vụ / chuyên khoa", 100);
        var status = PayrollParameterRules.NormalizeStatus(request.Status);
        var executionMode = NormalizeExecutionMode(request.ExecutionMode);

        if (request.BasePrice.HasValue)
        {
            PayrollParameterRules.EnsureMoney(request.BasePrice.Value, "Đơn giá niêm yết");
        }

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        if (await db.ProcedureServices.AnyAsync(s => s.ServiceCode == code, ct))
        {
            throw new AppException(409, $"Mã thủ thuật '{code}' đã tồn tại.", "code");
        }

        var entity = new ProcedureService
        {
            ServiceId = Guid.NewGuid(),
            ServiceCode = code,
            ServiceName = name,
            Category = category,
            BasePrice = request.BasePrice,
            ExecutionMode = executionMode,
            Status = status
        };

        db.ProcedureServices.Add(entity);

        auditHelper.Log("create", "ProcedureService", entity.ServiceId, null, new
        {
            entity.ServiceCode,
            entity.ServiceName,
            entity.Category,
            entity.BasePrice,
            entity.ExecutionMode,
            entity.Status
        });

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new ProcedureServiceListItemDto(
            entity.ServiceId,
            entity.ServiceCode,
            entity.ServiceName,
            entity.Category,
            entity.BasePrice,
            NormalizeServiceStatus(entity.Status),
            0,
            0,
            SafeExecutionMode(entity.ExecutionMode));
    }

    public async Task<ProcedureServiceListItemDto> UpdateAsync(Guid id, UpdateProcedureServiceRequest request, CancellationToken ct)
    {
        var code = PayrollParameterRules.NormalizeCode(request.Code, 30);
        var name = PayrollParameterRules.RequireText(request.Name, "Tên thủ thuật", 200);
        var category = string.IsNullOrWhiteSpace(request.Category)
            ? null
            : PayrollParameterRules.RequireText(request.Category, "Nhóm dịch vụ / chuyên khoa", 100);
        var status = PayrollParameterRules.NormalizeStatus(request.Status);

        if (request.BasePrice.HasValue)
        {
            PayrollParameterRules.EnsureMoney(request.BasePrice.Value, "Đơn giá niêm yết");
        }

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var entity = await db.ProcedureServices.FirstOrDefaultAsync(s => s.ServiceId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy danh mục thủ thuật.");

        var slipCount = await db.ProcedureSlips.CountAsync(s => s.ServiceId == id, ct);
        if (!string.Equals(entity.ServiceCode, code, StringComparison.OrdinalIgnoreCase) && slipCount > 0)
        {
            throw new AppException(409, "Không thể đổi mã thủ thuật đã phát sinh phiếu thủ thuật.", "code");
        }

        if (await db.ProcedureServices.AnyAsync(s => s.ServiceId != id && s.ServiceCode == code, ct))
        {
            throw new AppException(409, $"Mã thủ thuật '{code}' đã tồn tại.", "code");
        }

        var oldSnapshot = new
        {
            entity.ServiceCode,
            entity.ServiceName,
            entity.Category,
            entity.BasePrice,
            ExecutionMode = SafeExecutionMode(entity.ExecutionMode),
            Status = NormalizeServiceStatus(entity.Status)
        };

        var executionMode = request.ExecutionMode is null
            ? SafeExecutionMode(entity.ExecutionMode)
            : NormalizeExecutionMode(request.ExecutionMode);

        entity.ServiceCode = code;
        entity.ServiceName = name;
        entity.Category = category;
        entity.BasePrice = request.BasePrice;
        entity.ExecutionMode = executionMode;
        entity.Status = status;

        var newSnapshot = new
        {
            entity.ServiceCode,
            entity.ServiceName,
            entity.Category,
            entity.BasePrice,
            entity.ExecutionMode,
            entity.Status
        };

        auditHelper.Log("update", "ProcedureService", entity.ServiceId, oldSnapshot, newSnapshot);

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var activeRuleCount = await db.CommissionRules.AsNoTracking()
            .CountAsync(r => r.ServiceId == id && (r.Status == "active" || r.Status == null), ct);

        return new ProcedureServiceListItemDto(
            entity.ServiceId,
            entity.ServiceCode,
            entity.ServiceName,
            entity.Category,
            entity.BasePrice,
            NormalizeServiceStatus(entity.Status),
            slipCount,
            activeRuleCount,
            SafeExecutionMode(entity.ExecutionMode));
    }

    public async Task<ProcedureServiceListItemDto> SetStatusAsync(Guid id, string status, CancellationToken ct)
    {
        var normalizedStatus = PayrollParameterRules.NormalizeStatus(status);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var entity = await db.ProcedureServices.FirstOrDefaultAsync(s => s.ServiceId == id, ct)
            ?? throw new AppException(404, "Không tìm thấy danh mục thủ thuật.");

        var oldStatus = NormalizeServiceStatus(entity.Status);
        if (oldStatus != normalizedStatus)
        {
            entity.Status = normalizedStatus;
            auditHelper.Log(
                normalizedStatus == "inactive" ? "deactivate" : "activate",
                "ProcedureService",
                entity.ServiceId,
                new { Status = oldStatus },
                new { Status = normalizedStatus });

            await unitOfWork.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);

        var slipCount = await db.ProcedureSlips.AsNoTracking().CountAsync(s => s.ServiceId == id, ct);
        var activeRuleCount = await db.CommissionRules.AsNoTracking()
            .CountAsync(r => r.ServiceId == id && (r.Status == "active" || r.Status == null), ct);

        return new ProcedureServiceListItemDto(
            entity.ServiceId,
            entity.ServiceCode,
            entity.ServiceName,
            entity.Category,
            entity.BasePrice,
            NormalizeServiceStatus(entity.Status),
            slipCount,
            activeRuleCount,
            SafeExecutionMode(entity.ExecutionMode));
    }

    private static string? FormatAuditDetail(string action, string? oldJson, string? newJson)
    {
        try
        {
            return action switch
            {
                "create" => "Tạo mới danh mục thủ thuật",
                "deactivate" => "Vô hiệu hóa (ngừng sử dụng) thủ thuật",
                "activate" => "Kích hoạt lại thủ thuật",
                "update" => FormatUpdateDetail(oldJson, newJson),
                _ => null
            };
        }
        catch
        {
            return null;
        }
    }

    private static string FormatUpdateDetail(string? oldJson, string? newJson)
    {
        if (string.IsNullOrWhiteSpace(newJson)) return "Cập nhật thông tin thủ thuật";
        using var doc = JsonDocument.Parse(newJson);
        var root = doc.RootElement;
        var name = root.TryGetProperty("serviceName", out var n) ? n.GetString() : null;
        var price = root.TryGetProperty("basePrice", out var p) && p.ValueKind == JsonValueKind.Number
            ? $"{p.GetDecimal():N0} đ"
            : "Chưa đặt giá";
        return name is not null
            ? $"Cập nhật '{name}' (Đơn giá: {price})"
            : "Cập nhật thông tin thủ thuật";
    }

    public byte[] GenerateImportTemplate()
    {
        string[] headers = ["MaDichVu", "TenDichVu", "NhomDichVu", "DonGia", "HinhThucThucHien", "TrangThai"];
        string[][] samples =
        [
            ["TT_TIEM_01", "Tiêm bắp / Tiêm tĩnh mạch", "Điều dưỡng cơ bản", "50000", "manual", "active"],
            ["TT_THAYBANG", "Thay băng vết thương nhỏ", "Điều dưỡng cơ bản", "80000", "manual", "active"],
            ["TT_LASER_01", "Laser CO2 Fractional trị sẹo", "Da liễu - Thẩm mỹ", "1500000", "machine_required", "active"],
            ["TT_SA_4D", "Siêu âm Doppler màu 4D", "Chẩn đoán hình ảnh", "450000", "machine_required", "active"],
            ["TT_KHIDUNG", "Khí dung hô hấp", "Nội tổng quát", "120000", "machine_optional", "active"],
        ];
        return SimpleXlsxHelper.BuildTemplateXlsx("DichVuThuThuat", headers, samples);
    }

    public async Task<ProcedureServiceImportPreviewResponseDto> PreviewImportAsync(byte[] fileBytes, CancellationToken ct)
    {
        var rawRows = SimpleXlsxHelper.ReadFirstSheet(fileBytes);
        if (rawRows.Count < 2)
        {
            throw new AppException(400, "Tệp Excel cần có ít nhất 1 dòng tiêu đề và 1 dòng dữ liệu.");
        }

        var headerKeys = rawRows[0].Select(SimpleXlsxHelper.NormalizeKey).ToArray();
        int FindCol(params string[] aliases)
            => Array.FindIndex(headerKeys, k => aliases.Contains(k, StringComparer.Ordinal));

        var colCode = FindCol("madichvu", "mathuthuat", "servicecode", "code");
        var colName = FindCol("tendichvu", "tenthuthuat", "servicename", "name");
        var colCategory = FindCol("nhomdichvu", "chuyenkhoa", "category", "nhom");
        var colPrice = FindCol("dongia", "dongiacoban", "dongianiemyet", "baseprice", "price");
        var colMode = FindCol("hinhthucthuchien", "chedomay", "executionmode", "mode");
        var colStatus = FindCol("trangthai", "status");

        if (colCode < 0 || colName < 0)
        {
            throw new AppException(400, "Thiếu cột bắt buộc 'MaDichVu' (Mã dịch vụ) hoặc 'TenDichVu' (Tên dịch vụ). Vui lòng dùng đúng file mẫu.");
        }

        var existingServicesList = await db.ProcedureServices.AsNoTracking()
            .Select(s => new { s.ServiceCode, s.ServiceName, s.BasePrice, s.Status })
            .ToListAsync(ct);
        var existingByCode = existingServicesList
            .GroupBy(s => s.ServiceCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var existingCategories = (await ListCategoriesAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var seenCodesInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var discoveredNewCategories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var inactiveItems = new List<ProcedureServiceInactiveMatchDto>();
        var previewRows = new List<ProcedureServiceImportPreviewRowDto>();

        string CellAt(string[] row, int idx) => idx >= 0 && idx < row.Length ? row[idx].Trim() : string.Empty;

        for (var i = 1; i < rawRows.Count; i++)
        {
            var row = rawRows[i];
            var rowNumber = i + 1;
            var errors = new List<string>();
            var warnings = new List<string>();

            var rawCode = CellAt(row, colCode);
            var rawName = SimpleXlsxHelper.CollapseSpaces(CellAt(row, colName));
            var rawCategory = SimpleXlsxHelper.CollapseSpaces(CellAt(row, colCategory));
            var rawPrice = CellAt(row, colPrice);
            var rawMode = CellAt(row, colMode);
            var rawStatus = CellAt(row, colStatus);

            var code = rawCode.ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code))
            {
                errors.Add("Thiếu mã dịch vụ.");
            }
            else if (code.Length > 30)
            {
                errors.Add("Mã dịch vụ tối đa 30 ký tự.");
            }
            else if (!seenCodesInFile.Add(code))
            {
                errors.Add($"Mã dịch vụ '{code}' bị lặp lại trong chính file Excel.");
            }

            if (string.IsNullOrWhiteSpace(rawName))
            {
                errors.Add("Thiếu tên dịch vụ.");
            }
            else if (rawName.Length > 200)
            {
                errors.Add("Tên dịch vụ tối đa 200 ký tự.");
            }

            string? category = string.IsNullOrWhiteSpace(rawCategory) ? null : rawCategory;
            if (category is not null && category.Length > 100)
            {
                errors.Add("Nhóm dịch vụ tối đa 100 ký tự.");
            }

            decimal? basePrice = null;
            if (!string.IsNullOrWhiteSpace(rawPrice))
            {
                if (!SimpleXlsxHelper.TryParseMoney(rawPrice, out var parsed) || parsed < 0)
                {
                    errors.Add($"Đơn giá '{rawPrice}' không hợp lệ (phải là số >= 0).");
                }
                else
                {
                    basePrice = parsed;
                }
            }

            var executionMode = "manual";
            if (!string.IsNullOrWhiteSpace(rawMode))
            {
                try
                {
                    executionMode = NormalizeExecutionMode(rawMode);
                }
                catch (AppException ex)
                {
                    errors.Add(ex.Message);
                }
            }

            var status = "active";
            if (!string.IsNullOrWhiteSpace(rawStatus))
            {
                var st = rawStatus.Trim().ToLowerInvariant();
                status = st switch
                {
                    "active" or "hoat dong" or "hoạt động" or "1" => "active",
                    "inactive" or "ngung" or "ngừng" or "ngừng hoạt động" or "0" => "inactive",
                    _ => string.Empty
                };
                if (string.IsNullOrEmpty(status))
                {
                    errors.Add($"Trạng thái '{rawStatus}' không hợp lệ (chỉ nhận active / inactive).");
                    status = "active";
                }
            }

            var existsInDb = false;
            var existingIsInactive = false;
            if (!string.IsNullOrEmpty(code) && existingByCode.TryGetValue(code, out var foundExisting))
            {
                existsInDb = true;
                existingIsInactive = NormalizeServiceStatus(foundExisting.Status) == "inactive";
                if (existingIsInactive)
                {
                    warnings.Add(
                        $"Thủ thuật '{foundExisting.ServiceCode} - {foundExisting.ServiceName}' hiện đang NGỪNG HOẠT ĐỘNG trên hệ thống.");
                    if (errors.Count == 0)
                    {
                        inactiveItems.Add(new ProcedureServiceInactiveMatchDto(
                            foundExisting.ServiceCode,
                            foundExisting.ServiceName,
                            foundExisting.BasePrice,
                            basePrice));
                    }
                }
                else
                {
                    warnings.Add($"Mã '{code}' đã tồn tại trong hệ thống (Đang hoạt động).");
                }
            }

            var isNewCategory = false;
            if (category is not null && !existingCategories.Contains(category))
            {
                isNewCategory = true;
                if (!discoveredNewCategories.ContainsKey(category))
                {
                    discoveredNewCategories[category] = category;
                }
                warnings.Add($"Nhóm dịch vụ '{category}' chưa có — sẽ tự động tạo mới.");
            }

            var rowStatus = errors.Count > 0 ? "error" : warnings.Count > 0 ? "warning" : "valid";
            previewRows.Add(new ProcedureServiceImportPreviewRowDto(
                rowNumber,
                code,
                rawName,
                category,
                basePrice,
                executionMode,
                status,
                rowStatus,
                existsInDb,
                existingIsInactive,
                isNewCategory,
                errors,
                warnings));
        }

        return new ProcedureServiceImportPreviewResponseDto(
            previewRows.Count,
            previewRows.Count(r => r.RowStatus == "valid"),
            previewRows.Count(r => r.RowStatus == "warning"),
            previewRows.Count(r => r.RowStatus == "error"),
            previewRows.Count(r => r.ExistsInDb),
            inactiveItems,
            discoveredNewCategories.Values.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList(),
            previewRows);
    }

    public async Task<ProcedureServiceImportConfirmResponseDto> ConfirmImportAsync(
        ProcedureServiceImportConfirmRequest request, CancellationToken ct)
    {
        if (request.Rows is null || request.Rows.Count == 0)
        {
            throw new AppException(400, "Không có dòng dữ liệu nào để import.");
        }

        var overwrite = string.Equals(request.DuplicateStrategy, "overwrite", StringComparison.OrdinalIgnoreCase);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var existingServices = await db.ProcedureServices
            .ToDictionaryAsync(s => s.ServiceCode, StringComparer.OrdinalIgnoreCase, ct);

        var existingCategories = (await ListCategoriesAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var policy = await db.SystemPolicies.FirstOrDefaultAsync(p => p.PolicyKey == CategoriesPolicyKey, ct);
        var customCategories = ParseCustomCategories(policy?.PolicyValue);
        var createdCategories = new List<string>();

        int createdCount = 0;
        int updatedCount = 0;
        int skippedCount = 0;
        int reactivatedCount = 0;

        foreach (var row in request.Rows)
        {
            var code = PayrollParameterRules.NormalizeCode(row.ServiceCode, 30);
            var name = PayrollParameterRules.RequireText(row.ServiceName, "Tên thủ thuật", 200);
            var category = string.IsNullOrWhiteSpace(row.Category)
                ? null
                : PayrollParameterRules.RequireText(SimpleXlsxHelper.CollapseSpaces(row.Category), "Nhóm dịch vụ", 100);
            var status = PayrollParameterRules.NormalizeStatus(row.Status);
            var executionMode = NormalizeExecutionMode(row.ExecutionMode);

            if (row.BasePrice.HasValue)
            {
                PayrollParameterRules.EnsureMoney(row.BasePrice.Value, "Đơn giá niêm yết");
            }

            if (category is not null && !existingCategories.Contains(category))
            {
                existingCategories.Add(category);
                if (!customCategories.Any(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase)))
                {
                    customCategories.Add(category);
                }
                createdCategories.Add(category);
            }

            if (existingServices.TryGetValue(code, out var existing))
            {
                var wasInactive = NormalizeServiceStatus(existing.Status) == "inactive";

                if (!overwrite && !(wasInactive && request.ReactivateInactive))
                {
                    skippedCount++;
                    continue;
                }

                var oldSnap = new
                {
                    existing.ServiceCode,
                    existing.ServiceName,
                    existing.Category,
                    existing.BasePrice,
                    existing.ExecutionMode,
                    existing.Status
                };

                var nextStatus = wasInactive
                    ? (request.ReactivateInactive ? "active" : "inactive")
                    : status;

                existing.ServiceName = name;
                existing.Category = category;
                existing.BasePrice = row.BasePrice;
                existing.ExecutionMode = executionMode;
                existing.Status = nextStatus;

                if (wasInactive && nextStatus == "active")
                {
                    reactivatedCount++;
                }

                auditHelper.Log("update", "ProcedureService", existing.ServiceId, oldSnap, new
                {
                    existing.ServiceCode,
                    existing.ServiceName,
                    existing.Category,
                    existing.BasePrice,
                    existing.ExecutionMode,
                    existing.Status,
                    reactivated = wasInactive && nextStatus == "active",
                    source = "excel_import"
                });

                updatedCount++;
            }
            else
            {
                var entity = new ProcedureService
                {
                    ServiceId = Guid.NewGuid(),
                    ServiceCode = code,
                    ServiceName = name,
                    Category = category,
                    BasePrice = row.BasePrice,
                    ExecutionMode = executionMode,
                    Status = status
                };
                db.ProcedureServices.Add(entity);
                existingServices[code] = entity;

                auditHelper.Log("create", "ProcedureService", entity.ServiceId, null, new
                {
                    entity.ServiceCode,
                    entity.ServiceName,
                    entity.Category,
                    entity.BasePrice,
                    entity.ExecutionMode,
                    entity.Status,
                    source = "excel_import"
                });

                createdCount++;
            }
        }

        if (createdCategories.Count > 0)
        {
            var serialized = JsonSerializer.Serialize(customCategories);
            if (serialized.Length <= 500)
            {
                if (policy is null)
                {
                    db.SystemPolicies.Add(new SystemPolicy
                    {
                        PolicyKey = CategoriesPolicyKey,
                        PolicyValue = serialized,
                        Description = "Danh sách nhóm dịch vụ thủ thuật tùy chỉnh"
                    });
                }
                else
                {
                    policy.PolicyValue = serialized;
                }
            }
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new ProcedureServiceImportConfirmResponseDto(
            createdCount,
            updatedCount,
            skippedCount,
            createdCategories.Count,
            createdCategories,
            reactivatedCount);
    }
}
