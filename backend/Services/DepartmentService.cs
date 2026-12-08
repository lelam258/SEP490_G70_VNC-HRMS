using System.Data;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Excel;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Organization;
using Vnc.HRMS.Models;
using Vnc.HRMS.Models.Organization;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories.Interfaces;
using Vnc.HRMS.Security;
using Vnc.HRMS.Services.Interfaces;
using Vnc.HRMS.Services.Rules;

namespace Vnc.HRMS.Services;

public sealed class DepartmentService(IDepartmentRepository departments, IUnitOfWork unitOfWork, AppDbContext db) : IDepartmentService
{
    public async Task<DepartmentDto> SetStatusAsync(Guid id, string status, CancellationToken ct)
    {
        if (status is not ("active" or "inactive")) throw new AppException(400, "Trạng thái khoa/phòng không hợp lệ.");
        var department = await departments.FindAsync(id, ct) ?? throw new AppException(404, "Không tìm thấy khoa/phòng.");
        department.Status = status;
        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public Task<DepartmentDto[]> ListAsync(CancellationToken ct) => departments.ListAsync(ct);
    public Task<FacilityOptionDto[]> ListFacilitiesAsync(CancellationToken ct) => departments.ListFacilitiesAsync(ct);
    public Task<SiteStaffCountDto[]> CountActiveStaffBySiteAsync(CancellationToken ct) => departments.CountActiveStaffBySiteAsync(ct);
    public Task<DepartmentManagerOptionDto[]> ListManagerOptionsAsync(CancellationToken ct) => departments.ListManagerOptionsAsync(ct);

    public async Task<DepartmentDto> GetAsync(Guid id, CancellationToken ct)
    {
        return await departments.GetDtoAsync(id, ct) ?? throw new AppException(404, "Không tìm thấy khoa/phòng.");
    }

    public async Task<DepartmentDto> CreateAsync(CreateDepartmentRequest request, CancellationToken ct)
    {
        var code = PayrollParameterRules.NormalizeCode(request.Code, 20);
        var name = PayrollParameterRules.RequireText(SimpleXlsxHelper.CollapseSpaces(request.Name), "Tên khoa/phòng", 100);
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var sameNameDept = await db.Departments
            .FirstOrDefaultAsync(d => d.Name == name, ct);

        if (sameNameDept is not null)
        {
            var codeUsedByOther = await db.Departments
                .AnyAsync(d => d.DepartmentId != sameNameDept.DepartmentId && d.DeptCode == code, ct);
            if (codeUsedByOther)
            {
                throw new AppException(409, $"Mã khoa/phòng '{code}' đã tồn tại ở một đơn vị khác.", "code");
            }

            var isInactive = string.Equals(sameNameDept.Status, "inactive", StringComparison.OrdinalIgnoreCase);
            if (isInactive)
            {
                sameNameDept.DeptCode = code;
                sameNameDept.Name = name;
                sameNameDept.Status = "active";
                sameNameDept.UpdatedAt = DateTime.UtcNow;
                await unitOfWork.SaveChangesAsync(ct);

                if (request.FacilityIds is { Count: > 0 })
                {
                    await departments.AssignFacilitiesAsync(sameNameDept.DepartmentId, name, request.FacilityIds, ct);
                    await unitOfWork.SaveChangesAsync(ct);
                }

                await tx.CommitAsync(ct);
                return await GetAsync(sameNameDept.DepartmentId, ct);
            }

            if (string.Equals(sameNameDept.DeptCode, code, StringComparison.OrdinalIgnoreCase))
            {
                throw new AppException(409, "Mã và tên khoa/phòng đã tồn tại.", "code");
            }

            var resolution = request.ActiveNameConflictResolution?.Trim().ToLowerInvariant();
            if (resolution is "use_new_code" or "keep_old_code")
            {
                if (resolution == "use_new_code")
                {
                    sameNameDept.DeptCode = code;
                }
                sameNameDept.Name = name;
                sameNameDept.UpdatedAt = DateTime.UtcNow;
                await unitOfWork.SaveChangesAsync(ct);

                if (request.FacilityIds is { Count: > 0 })
                {
                    await departments.AssignFacilitiesAsync(sameNameDept.DepartmentId, name, request.FacilityIds, ct);
                    await unitOfWork.SaveChangesAsync(ct);
                }

                await tx.CommitAsync(ct);
                return await GetAsync(sameNameDept.DepartmentId, ct);
            }

            throw new AppException(
                409,
                $"Khoa/phòng '{sameNameDept.Name}' đang hoạt động với mã '{sameNameDept.DeptCode}'. Vui lòng chọn giữ mã cũ '{sameNameDept.DeptCode}' hoặc đổi sang mã mới '{code}'.",
                "active_name_conflict");
        }

        await EnsureUniqueAsync(code, name, null, ct);
        var department = new Department { DepartmentId = Guid.NewGuid(), DeptCode = code, Name = name };
        departments.Add(department);
        await unitOfWork.SaveChangesAsync(ct);
        if (request.FacilityIds is { Count: > 0 })
        {
            await departments.AssignFacilitiesAsync(department.DepartmentId, name, request.FacilityIds, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return await GetAsync(department.DepartmentId, ct);
    }

    public async Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentRequest request, CancellationToken ct)
    {
        var code = PayrollParameterRules.NormalizeCode(request.Code, 20);
        var name = PayrollParameterRules.RequireText(request.Name, "Tên khoa/phòng", 100);
        if (request.Status is not ("active" or "inactive")) throw new AppException(400, "Trạng thái khoa/phòng không hợp lệ.", "status");
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var department = await departments.FindAsync(id, ct) ?? throw new AppException(404, "Không tìm thấy khoa/phòng.");
        await EnsureUniqueAsync(code, name, id, ct);
        department.DeptCode = code;
        department.Name = name;
        department.Status = request.Status;
        if (request.FacilityIds is { Count: > 0 })
        {
            await departments.AssignFacilitiesAsync(id, name, request.FacilityIds, ct);
        }
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<DepartmentDto> AssignFacilitiesAsync(Guid id, AssignDepartmentFacilitiesRequest request, CancellationToken ct)
    {
        var department = await departments.FindAsync(id, ct) ?? throw new AppException(404, "Không tìm thấy khoa/phòng.");
        await departments.AssignFacilitiesAsync(id, department.Name, request.FacilityIds ?? [], ct);
        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<DepartmentDto> AssignManagerAsync(Guid id, AssignDepartmentManagerRequest request, CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);
        var department = await departments.FindAsync(id, ct) ?? throw new AppException(404, "Không tìm thấy khoa/phòng.");
        var previousManagerId = department.ManagerId;

        if (request.ManagerId.HasValue)
        {
            if (!string.Equals(department.Status, "active", StringComparison.OrdinalIgnoreCase))
                throw new AppException(400, "Không thể bổ nhiệm trưởng khoa/phòng cho đơn vị đã ngừng hoạt động.");

            var staff = await departments.FindStaffAsync(request.ManagerId.Value, ct);
            if (staff is null || !string.Equals(staff.Status, "active", StringComparison.OrdinalIgnoreCase))
                throw new AppException(400, "Nhân viên được chọn không tồn tại hoặc đã ngừng làm việc.");

            if (staff.DepartmentId != id)
                throw new AppException(400, "Chỉ có thể bổ nhiệm nhân sự thuộc chính khoa/phòng này.");

            var otherDeptName = await departments.FindOtherManagedDepartmentNameAsync(request.ManagerId.Value, id, ct);
            if (!string.IsNullOrWhiteSpace(otherDeptName))
                throw new AppException(409, $"Nhân viên này hiện đang là trưởng khoa/phòng của {otherDeptName}. Vui lòng miễn nhiệm ở đơn vị cũ trước.");

            var newManagerUser = await departments.FindUserByStaffIdAsync(request.ManagerId.Value, ct)
                ?? throw new AppException(400, "Nhân viên được chọn chưa có tài khoản hợp lệ.");

            if (!newManagerUser.IsProvisioned ||
                !string.Equals(newManagerUser.AccountStatus, "active", StringComparison.OrdinalIgnoreCase))
                throw new AppException(400, "Tài khoản của nhân viên được chọn chưa được cấp hoặc đang ngừng hoạt động.");

            var currentRole = AccountRoles.Normalize(newManagerUser.Role);
            var isSameCurrentManager = previousManagerId == request.ManagerId.Value &&
                string.Equals(currentRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase);

            if (!isSameCurrentManager && !string.Equals(currentRole, AccountRoles.MedicalStaff, StringComparison.OrdinalIgnoreCase))
                throw new AppException(400, "Chỉ có thể bổ nhiệm nhân sự có vai trò Nhân viên y tế (Medical Staff) làm trưởng khoa/phòng.");

            if (!string.Equals(currentRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
            {
                newManagerUser.Role = AccountRoles.DepartmentManager;
                newManagerUser.SecurityVersion++;
                newManagerUser.UpdatedAt = DateTime.UtcNow;
            }
        }

        if (previousManagerId.HasValue && previousManagerId != request.ManagerId)
        {
            var stillManagesAnotherDept = await departments.FindOtherManagedDepartmentNameAsync(previousManagerId.Value, id, ct);
            if (string.IsNullOrWhiteSpace(stillManagesAnotherDept))
            {
                var oldManagerUser = await departments.FindUserByStaffIdAsync(previousManagerId.Value, ct);
                if (oldManagerUser is not null &&
                    string.Equals(AccountRoles.Normalize(oldManagerUser.Role), AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
                {
                    oldManagerUser.Role = AccountRoles.MedicalStaff;
                    oldManagerUser.SecurityVersion++;
                    oldManagerUser.UpdatedAt = DateTime.UtcNow;
                }
            }
        }

        department.ManagerId = request.ManagerId;
        department.UpdatedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task EnsureUniqueAsync(string code, string name, Guid? excludeId, CancellationToken ct)
    {
        if (await departments.CodeExistsAsync(code, excludeId, ct))
            throw new AppException(409, "Mã khoa/phòng đã tồn tại.", "code");
        if (await departments.NameExistsAsync(name, excludeId, ct))
            throw new AppException(409, "Tên khoa/phòng đã tồn tại.", "name");
    }

    public byte[] GenerateImportTemplate()
    {
        string[] headers = ["MaKhoa", "TenKhoa", "CoSo", "MaTruongKhoa", "TrangThai"];
        string[][] samples =
        [
            ["DA_LIEU", "Khoa Da liễu - Thẩm mỹ", "Cơ sở 1; Cơ sở 2", "", "active"],
            ["CDHA", "Khoa Chẩn đoán hình ảnh", "Cơ sở 1", "", "active"],
            ["NOI_SOI", "Khoa Nội soi tiêu hóa", "Cơ sở 1; Cơ sở 2", "", "active"],
        ];
        return SimpleXlsxHelper.BuildTemplateXlsx("KhoaPhong", headers, samples);
    }

    public async Task<DepartmentImportPreviewResponseDto> PreviewImportAsync(byte[] fileBytes, CancellationToken ct)
    {
        var rawRows = SimpleXlsxHelper.ReadFirstSheet(fileBytes);
        if (rawRows.Count < 2)
        {
            throw new AppException(400, "Tệp Excel cần có ít nhất 1 dòng tiêu đề và 1 dòng dữ liệu.");
        }

        var headerKeys = rawRows[0].Select(SimpleXlsxHelper.NormalizeKey).ToArray();
        int FindCol(params string[] aliases)
            => Array.FindIndex(headerKeys, k => aliases.Contains(k, StringComparer.Ordinal));

        var colCode = FindCol("makhoa", "makhoaphong", "deptcode", "code");
        var colName = FindCol("tenkhoa", "tenkhoaphong", "deptname", "name");
        var colFacilities = FindCol("cosophong", "phong", "coso", "facilities", "facility");
        var colManager = FindCol("matruongkhoa", "truongkhoa", "managercode", "manager");
        var colStatus = FindCol("trangthai", "status");

        if (colCode < 0 || colName < 0)
        {
            throw new AppException(400, "Thiếu cột bắt buộc 'MaKhoa' (Mã khoa) hoặc 'TenKhoa' (Tên khoa). Vui lòng dùng đúng file mẫu.");
        }

        var existingDepts = await db.Departments.AsNoTracking()
            .Select(d => new { d.DepartmentId, d.DeptCode, d.Name, d.Status, d.ManagerId })
            .ToListAsync(ct);
        var existingByCode = existingDepts
            .GroupBy(d => d.DeptCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var existingByName = existingDepts
            .GroupBy(d => SimpleXlsxHelper.CollapseSpaces(d.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var existingFacilities = await db.ScheduleFacilities.AsNoTracking()
            .Where(f => f.Status == "active")
            .ToListAsync(ct);
        var existingFacilityNames = existingFacilities
            .Select(f => SimpleXlsxHelper.CollapseSpaces(f.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var staffCandidates = await (
            from s in db.Staff.AsNoTracking()
            where s.Status == "active"
            join u in db.Users.AsNoTracking() on s.UserId equals u.UserId into uJoin
            from u in uJoin.DefaultIfEmpty()
            select new
            {
                s.StaffId,
                s.StaffCode,
                s.FullName,
                HasUser = u != null,
                IsProvisioned = u != null && u.IsProvisioned,
                AccountStatus = u != null ? u.AccountStatus : null,
                Role = u != null ? u.Role : null
            }).ToListAsync(ct);
        var activeStaffMap = staffCandidates
            .GroupBy(s => s.StaffCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var seenCodesInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenManagersInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var discoveredNewFacilities = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var inactiveItems = new List<DepartmentInactiveMatchDto>();
        var previewRows = new List<DepartmentImportPreviewRowDto>();

        string CellAt(string[] row, int idx) => idx >= 0 && idx < row.Length ? row[idx].Trim() : string.Empty;

        for (var i = 1; i < rawRows.Count; i++)
        {
            var row = rawRows[i];
            var rowNumber = i + 1;
            var errors = new List<string>();
            var warnings = new List<string>();

            var code = CellAt(row, colCode).ToUpperInvariant();
            var name = SimpleXlsxHelper.CollapseSpaces(CellAt(row, colName));
            var rawFacilities = CellAt(row, colFacilities);
            var rawManager = CellAt(row, colManager).ToUpperInvariant();
            var rawStatus = CellAt(row, colStatus);

            if (string.IsNullOrWhiteSpace(code))
            {
                errors.Add("Thiếu mã khoa.");
            }
            else if (code.Length > 20)
            {
                errors.Add("Mã khoa tối đa 20 ký tự.");
            }
            else if (!seenCodesInFile.Add(code))
            {
                errors.Add($"Mã khoa '{code}' bị lặp lại trong chính file Excel.");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add("Thiếu tên khoa.");
            }
            else if (name.Length > 100)
            {
                errors.Add("Tên khoa tối đa 100 ký tự.");
            }
            else if (!seenNamesInFile.Add(name))
            {
                errors.Add($"Tên khoa '{name}' bị lặp lại trong chính file Excel.");
            }

            var facilityNames = rawFacilities
                .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(SimpleXlsxHelper.CollapseSpaces)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (facilityNames.Count > 10)
            {
                errors.Add("Mỗi khoa chỉ liên kết tối đa 10 cơ sở (phòng máy cụ thể khai báo ở Danh mục Máy thủ thuật).");
            }

            var newFacilityNames = new List<string>();
            foreach (var fName in facilityNames)
            {
                if (fName.Length > 150)
                {
                    errors.Add($"Tên cơ sở '{fName}' vượt quá 150 ký tự.");
                    continue;
                }
                if (!existingFacilityNames.Contains(fName))
                {
                    newFacilityNames.Add(fName);
                    if (!discoveredNewFacilities.ContainsKey(fName))
                    {
                        discoveredNewFacilities[fName] = fName;
                    }
                }
            }

            if (newFacilityNames.Count > 0)
            {
                warnings.Add(
                    $"Cơ sở chưa có trong hệ thống: {string.Join(", ", newFacilityNames)} (chỉ nên điền tên Cơ sở như 'Cơ sở 1'; phòng máy cụ thể khai báo riêng ở Máy thủ thuật).");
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

            var targetExistingDept = (!string.IsNullOrEmpty(name) && existingByName.TryGetValue(name, out var nm))
                ? nm
                : (!string.IsNullOrEmpty(code) && existingByCode.TryGetValue(code, out var cm) ? cm : null);

            string? managerCode = string.IsNullOrWhiteSpace(rawManager) ? null : rawManager;
            string? managerName = null;
            if (managerCode is not null)
            {
                if (!seenManagersInFile.Add(managerCode))
                {
                    errors.Add($"Mã trưởng khoa '{managerCode}' bị gán trùng cho nhiều khoa trong cùng file Excel.");
                }
                else if (status == "inactive")
                {
                    errors.Add("Không thể bổ nhiệm trưởng khoa cho đơn vị có trạng thái ngừng hoạt động.");
                }
                else if (activeStaffMap.TryGetValue(managerCode, out var cand))
                {
                    managerName = cand.FullName;
                    if (!cand.HasUser || !cand.IsProvisioned ||
                        !string.Equals(cand.AccountStatus, "active", StringComparison.OrdinalIgnoreCase))
                    {
                        errors.Add($"Tài khoản của nhân viên '{managerCode}' chưa được cấp hoặc đang ngừng hoạt động.");
                    }
                    else
                    {
                        var normRole = AccountRoles.Normalize(cand.Role);
                        var isMedicalOrManager =
                            string.Equals(normRole, AccountRoles.MedicalStaff, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(normRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase);
                        if (!isMedicalOrManager)
                        {
                            errors.Add($"Chỉ nhân sự y tế (Medical Staff) mới được bổ nhiệm làm trưởng khoa (mã '{managerCode}' đang giữ vai trò '{normRole}').");
                        }
                        else
                        {
                            var otherManaged = existingDepts.FirstOrDefault(d =>
                                d.Status == "active" &&
                                d.ManagerId == cand.StaffId &&
                                (targetExistingDept == null || d.DepartmentId != targetExistingDept.DepartmentId));
                            if (otherManaged is not null)
                            {
                                errors.Add(
                                    $"Nhân viên '{managerCode}' hiện đang là trưởng khoa của '{otherManaged.Name}' ({otherManaged.DeptCode}).");
                            }
                        }
                    }
                }
                else
                {
                    errors.Add($"Không tìm thấy nhân viên đang hoạt động với mã '{managerCode}'.");
                }
            }

            var existsInDb = false;
            var existingIsInactive = false;
            string? existingCodeForSameName = null;
            string? existingStatusForSameName = null;

            var codeMatch = !string.IsNullOrEmpty(code) && existingByCode.TryGetValue(code, out var foundByCode) ? foundByCode : null;
            var nameMatch = !string.IsNullOrEmpty(name) && existingByName.TryGetValue(name, out var foundByName) ? foundByName : null;

            if (codeMatch is not null && nameMatch is not null && codeMatch.DepartmentId != nameMatch.DepartmentId)
            {
                errors.Add(
                    $"Xung đột chéo: Tên '{name}' thuộc mã '{nameMatch.DeptCode}', nhưng mã '{code}' lại đang thuộc '{codeMatch.Name}'.");
            }
            else if (nameMatch is not null && !string.Equals(nameMatch.DeptCode, code, StringComparison.OrdinalIgnoreCase))
            {
                existingCodeForSameName = nameMatch.DeptCode;
                var isInactive = string.Equals(nameMatch.Status, "inactive", StringComparison.OrdinalIgnoreCase);
                existingStatusForSameName = isInactive ? "inactive" : "active";
                existingIsInactive = isInactive;

                if (isInactive)
                {
                    warnings.Add(
                        $"Khoa '{name}' đang NGỪNG HOẠT ĐỘNG (mã cũ '{nameMatch.DeptCode}') — sẽ đổi trực tiếp sang mã mới '{code}'.");
                    if (errors.Count == 0)
                    {
                        inactiveItems.Add(new DepartmentInactiveMatchDto(nameMatch.DeptCode, code, nameMatch.Name));
                    }
                }
                else
                {
                    warnings.Add(
                        $"Trùng tên với khoa đang hoạt động (mã hiện tại '{nameMatch.DeptCode}', mã trong file '{code}').");
                }
            }
            else if (codeMatch is not null)
            {
                existsInDb = true;
                existingIsInactive = string.Equals(codeMatch.Status, "inactive", StringComparison.OrdinalIgnoreCase);
                if (existingIsInactive)
                {
                    warnings.Add(
                        $"Khoa '{codeMatch.DeptCode} - {codeMatch.Name}' hiện đang NGỪNG HOẠT ĐỘNG trên hệ thống.");
                    if (errors.Count == 0)
                    {
                        inactiveItems.Add(new DepartmentInactiveMatchDto(codeMatch.DeptCode, code, codeMatch.Name));
                    }
                }
                else
                {
                    warnings.Add($"Mã khoa '{code}' đã tồn tại trong hệ thống (Đang hoạt động).");
                }
            }

            var rowStatus = errors.Count > 0 ? "error" : warnings.Count > 0 ? "warning" : "valid";
            previewRows.Add(new DepartmentImportPreviewRowDto(
                rowNumber,
                code,
                name,
                facilityNames,
                newFacilityNames,
                managerCode,
                managerName,
                status,
                rowStatus,
                existsInDb,
                existingIsInactive,
                existingCodeForSameName,
                existingStatusForSameName,
                errors,
                warnings));
        }

        return new DepartmentImportPreviewResponseDto(
            previewRows.Count,
            previewRows.Count(r => r.RowStatus == "valid"),
            previewRows.Count(r => r.RowStatus == "warning"),
            previewRows.Count(r => r.RowStatus == "error"),
            previewRows.Count(r => r.ExistsInDb),
            previewRows.Count(r => r.RowStatus != "error" && r.ExistingStatusForSameName == "inactive"),
            previewRows.Count(r => r.RowStatus != "error" && r.ExistingStatusForSameName == "active"),
            inactiveItems,
            discoveredNewFacilities.Values.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList(),
            previewRows);
    }

    public async Task<DepartmentImportConfirmResponseDto> ConfirmImportAsync(
        DepartmentImportConfirmRequest request, CancellationToken ct)
    {
        if (request.Rows is null || request.Rows.Count == 0)
        {
            throw new AppException(400, "Không có dòng dữ liệu nào để import.");
        }

        var overwrite = string.Equals(request.DuplicateStrategy, "overwrite", StringComparison.OrdinalIgnoreCase);
        var useNewCodeForActive = string.Equals(request.ActiveNameConflictStrategy, "use_new_code", StringComparison.OrdinalIgnoreCase);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct, IsolationLevel.Serializable);

        var existingDepts = await db.Departments
            .ToDictionaryAsync(d => d.DeptCode, StringComparer.OrdinalIgnoreCase, ct);
        var existingDeptByName = existingDepts.Values
            .GroupBy(d => SimpleXlsxHelper.CollapseSpaces(d.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var existingFacilities = await db.ScheduleFacilities
            .ToListAsync(ct);
        var facilityMap = existingFacilities
            .GroupBy(f => SimpleXlsxHelper.CollapseSpaces(f.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var staffByCode = await db.Staff
            .Where(s => s.Status == "active")
            .ToDictionaryAsync(s => s.StaffCode, StringComparer.OrdinalIgnoreCase, ct);

        async Task ApplyImportedManagerAsync(Department targetDept, Vnc.HRMS.Models.Employees.Staff? newMgrStaff)
        {
            if (newMgrStaff is null || !string.Equals(targetDept.Status, "active", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var otherManaged = await departments.FindOtherManagedDepartmentNameAsync(
                newMgrStaff.StaffId, targetDept.DepartmentId, ct);
            if (!string.IsNullOrWhiteSpace(otherManaged))
            {
                throw new AppException(
                    409,
                    $"Nhân viên '{newMgrStaff.StaffCode}' hiện đang là trưởng khoa của '{otherManaged}'.");
            }

            var newMgrUser = await db.Users.SingleOrDefaultAsync(u => u.UserId == newMgrStaff.UserId, ct)
                ?? throw new AppException(400, $"Nhân viên '{newMgrStaff.StaffCode}' chưa có tài khoản hợp lệ.");

            if (!newMgrUser.IsProvisioned ||
                !string.Equals(newMgrUser.AccountStatus, "active", StringComparison.OrdinalIgnoreCase))
            {
                throw new AppException(400, $"Tài khoản của nhân viên '{newMgrStaff.StaffCode}' chưa kích hoạt.");
            }

            var normRole = AccountRoles.Normalize(newMgrUser.Role);
            if (!string.Equals(normRole, AccountRoles.MedicalStaff, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(normRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
            {
                throw new AppException(400, $"Chỉ nhân sự y tế mới được bổ nhiệm làm trưởng khoa ('{newMgrStaff.StaffCode}').");
            }

            var prevManagerId = targetDept.ManagerId;

            if (newMgrStaff.DepartmentId != targetDept.DepartmentId)
            {
                newMgrStaff.DepartmentId = targetDept.DepartmentId;
            }

            if (!string.Equals(normRole, AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
            {
                newMgrUser.Role = AccountRoles.DepartmentManager;
                newMgrUser.SecurityVersion++;
                newMgrUser.UpdatedAt = DateTime.UtcNow;
            }

            if (prevManagerId.HasValue && prevManagerId.Value != newMgrStaff.StaffId)
            {
                var stillManages = await departments.FindOtherManagedDepartmentNameAsync(
                    prevManagerId.Value, targetDept.DepartmentId, ct);
                if (string.IsNullOrWhiteSpace(stillManages))
                {
                    var oldUser = await departments.FindUserByStaffIdAsync(prevManagerId.Value, ct);
                    if (oldUser is not null &&
                        string.Equals(AccountRoles.Normalize(oldUser.Role), AccountRoles.DepartmentManager, StringComparison.OrdinalIgnoreCase))
                    {
                        oldUser.Role = AccountRoles.MedicalStaff;
                        oldUser.SecurityVersion++;
                        oldUser.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            targetDept.ManagerId = newMgrStaff.StaffId;
            targetDept.UpdatedAt = DateTime.UtcNow;
        }

        var createdFacilities = new List<string>();
        int createdCount = 0;
        int updatedCount = 0;
        int skippedCount = 0;
        int reactivatedCount = 0;

        // First ensure new facilities are created if AutoCreateFacilities is enabled
        if (request.AutoCreateFacilities)
        {
            foreach (var row in request.Rows)
            {
                if (row.FacilityNames is null) continue;
                foreach (var rawFac in row.FacilityNames)
                {
                    var cleanFac = SimpleXlsxHelper.CollapseSpaces(rawFac);
                    if (string.IsNullOrWhiteSpace(cleanFac)) continue;
                    if (!facilityMap.TryGetValue(cleanFac, out var existingFac))
                    {
                        var fac = new ScheduleFacility
                        {
                            Id = Guid.NewGuid(),
                            Name = cleanFac,
                            Status = "active"
                        };
                        db.ScheduleFacilities.Add(fac);
                        facilityMap[cleanFac] = fac;
                        createdFacilities.Add(cleanFac);
                    }
                    else if (!string.Equals(existingFac.Status, "active", StringComparison.OrdinalIgnoreCase))
                    {
                        existingFac.Status = "active";
                    }
                }
            }

            if (createdFacilities.Count > 0)
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
        }

        foreach (var row in request.Rows)
        {
            var code = PayrollParameterRules.NormalizeCode(row.DeptCode, 20);
            var name = PayrollParameterRules.RequireText(SimpleXlsxHelper.CollapseSpaces(row.DeptName), "Tên khoa/phòng", 100);
            var status = row.Status is "active" or "inactive" ? row.Status : "active";

            Vnc.HRMS.Models.Employees.Staff? managerStaff = null;
            if (!string.IsNullOrWhiteSpace(row.ManagerCode) &&
                staffByCode.TryGetValue(row.ManagerCode.Trim(), out var foundStaff))
            {
                managerStaff = foundStaff;
            }

            var resolvedFacilityIds = new List<Guid>();
            if (row.FacilityNames is { Count: > 0 })
            {
                foreach (var rawFac in row.FacilityNames)
                {
                    var cleanFac = SimpleXlsxHelper.CollapseSpaces(rawFac);
                    if (facilityMap.TryGetValue(cleanFac, out var fac) &&
                        string.Equals(fac.Status, "active", StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedFacilityIds.Add(fac.Id);
                    }
                }
            }

            if (resolvedFacilityIds.Count > 10)
            {
                throw new AppException(400, $"Khoa '{code}' vượt quá giới hạn tối đa 10 cơ sở hoạt động.");
            }

            var codeMatch = existingDepts.TryGetValue(code, out var byCode) ? byCode : null;
            var nameMatch = existingDeptByName.TryGetValue(name, out var byName) ? byName : null;

            if (codeMatch is not null && nameMatch is not null && codeMatch.DepartmentId != nameMatch.DepartmentId)
            {
                throw new AppException(
                    409,
                    $"Xung đột chéo: Tên '{name}' thuộc mã '{nameMatch.DeptCode}', nhưng mã '{code}' lại thuộc '{codeMatch.Name}'.");
            }

            if (nameMatch is not null && !string.Equals(nameMatch.DeptCode, code, StringComparison.OrdinalIgnoreCase))
            {
                var isInactive = string.Equals(nameMatch.Status, "inactive", StringComparison.OrdinalIgnoreCase);
                if (isInactive || useNewCodeForActive)
                {
                    existingDepts.Remove(nameMatch.DeptCode);
                    nameMatch.DeptCode = code;
                    existingDepts[code] = nameMatch;
                }

                var nextStatus = isInactive
                    ? (request.ReactivateInactive ? "active" : "inactive")
                    : status;
                if (isInactive && nextStatus == "active")
                {
                    reactivatedCount++;
                }

                nameMatch.Name = name;
                nameMatch.Status = nextStatus;
                nameMatch.UpdatedAt = DateTime.UtcNow;
                await unitOfWork.SaveChangesAsync(ct);

                await ApplyImportedManagerAsync(nameMatch, managerStaff);

                if (resolvedFacilityIds.Count > 0)
                {
                    await departments.AssignFacilitiesAsync(nameMatch.DepartmentId, name, resolvedFacilityIds, ct);
                }

                await unitOfWork.SaveChangesAsync(ct);
                updatedCount++;
            }
            else if (codeMatch is not null)
            {
                var wasInactive = string.Equals(codeMatch.Status, "inactive", StringComparison.OrdinalIgnoreCase);
                if (!overwrite && !(wasInactive && request.ReactivateInactive))
                {
                    skippedCount++;
                    continue;
                }

                var oldName = SimpleXlsxHelper.CollapseSpaces(codeMatch.Name);
                if (!string.Equals(oldName, name, StringComparison.OrdinalIgnoreCase))
                {
                    existingDeptByName.Remove(oldName);
                    existingDeptByName[name] = codeMatch;
                }

                var nextStatus = wasInactive
                    ? (request.ReactivateInactive ? "active" : "inactive")
                    : status;
                if (wasInactive && nextStatus == "active")
                {
                    reactivatedCount++;
                }

                codeMatch.Name = name;
                codeMatch.Status = nextStatus;
                codeMatch.UpdatedAt = DateTime.UtcNow;
                await unitOfWork.SaveChangesAsync(ct);

                await ApplyImportedManagerAsync(codeMatch, managerStaff);

                if (resolvedFacilityIds.Count > 0)
                {
                    await departments.AssignFacilitiesAsync(codeMatch.DepartmentId, name, resolvedFacilityIds, ct);
                }

                await unitOfWork.SaveChangesAsync(ct);
                updatedCount++;
            }
            else
            {
                var department = new Department
                {
                    DepartmentId = Guid.NewGuid(),
                    DeptCode = code,
                    Name = name,
                    Status = status
                };
                departments.Add(department);
                existingDepts[code] = department;
                existingDeptByName[name] = department;
                await unitOfWork.SaveChangesAsync(ct);

                await ApplyImportedManagerAsync(department, managerStaff);

                if (resolvedFacilityIds.Count > 0)
                {
                    await departments.AssignFacilitiesAsync(department.DepartmentId, name, resolvedFacilityIds, ct);
                }

                await unitOfWork.SaveChangesAsync(ct);
                createdCount++;
            }
        }

        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new DepartmentImportConfirmResponseDto(
            createdCount,
            updatedCount,
            skippedCount,
            createdFacilities.Count,
            createdFacilities,
            reactivatedCount);
    }
}
