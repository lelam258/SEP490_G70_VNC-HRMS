namespace Vnc.HRMS.DTOs.Organization;

public sealed record DepartmentInactiveMatchDto(
    string ExistingCode,
    string ImportedCode,
    string ExistingName);

public sealed record DepartmentImportPreviewRowDto(
    int RowNumber,
    string DeptCode,
    string DeptName,
    IReadOnlyList<string> FacilityNames,
    IReadOnlyList<string> NewFacilityNames,
    string? ManagerCode,
    string? ManagerName,
    string Status,
    string RowStatus, // "valid" | "warning" | "error"
    bool ExistsInDb,
    bool ExistingIsInactive,
    string? ExistingCodeForSameName,
    string? ExistingStatusForSameName, // "active" | "inactive" | null
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

public sealed record DepartmentImportPreviewResponseDto(
    int TotalRows,
    int ValidCount,
    int WarningCount,
    int ErrorCount,
    int ExistingCount,
    int InactiveNameMatchCount,
    int ActiveNameConflictCount,
    IReadOnlyList<DepartmentInactiveMatchDto> InactiveItems,
    IReadOnlyList<string> NewFacilities,
    IReadOnlyList<DepartmentImportPreviewRowDto> Rows);

public sealed record DepartmentImportConfirmRowInput(
    int RowNumber,
    string DeptCode,
    string DeptName,
    IReadOnlyList<string> FacilityNames,
    string? ManagerCode,
    string Status);

public sealed record DepartmentImportConfirmRequest(
    string DuplicateStrategy, // "skip" | "overwrite"
    string ActiveNameConflictStrategy, // "keep_old_code" | "use_new_code"
    bool AutoCreateFacilities,
    IReadOnlyList<DepartmentImportConfirmRowInput> Rows,
    bool ReactivateInactive = false);

public sealed record DepartmentImportConfirmResponseDto(
    int CreatedCount,
    int UpdatedCount,
    int SkippedCount,
    int CreatedFacilitiesCount,
    IReadOnlyList<string> CreatedFacilities,
    int ReactivatedCount = 0);
