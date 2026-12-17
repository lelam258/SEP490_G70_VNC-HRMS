using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.DTOs.Organization;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Controllers;

[ApiController, Authorize(Policy = "HRManager"), Route("api/departments")]
public sealed class DepartmentsController(IDepartmentService departments) : ControllerBase
{
    [HttpGet] public Task<DepartmentDto[]> List(CancellationToken ct) => departments.ListAsync(ct);
    [HttpGet("facilities")] public Task<FacilityOptionDto[]> ListFacilities(CancellationToken ct) => departments.ListFacilitiesAsync(ct);
    [HttpGet("manager-options")] public Task<DepartmentManagerOptionDto[]> ListManagerOptions(CancellationToken ct) => departments.ListManagerOptionsAsync(ct);
    [HttpGet("{id:guid}")] public Task<DepartmentDto> Get(Guid id, CancellationToken ct) => departments.GetAsync(id, ct);
    [HttpPut("{id:guid}")]
    public Task<DepartmentDto> Update(Guid id, UpdateDepartmentRequest request, CancellationToken ct) => departments.UpdateAsync(id, request, ct);
    [HttpPut("{id:guid}/facilities")]
    public Task<DepartmentDto> AssignFacilities(Guid id, AssignDepartmentFacilitiesRequest request, CancellationToken ct)
        => departments.AssignFacilitiesAsync(id, request, ct);
    [HttpPut("{id:guid}/manager")]
    public Task<DepartmentDto> AssignManager(Guid id, AssignDepartmentManagerRequest request, CancellationToken ct)
        => departments.AssignManagerAsync(id, request, ct);
    [HttpPatch("{id:guid}/status")]
    public Task<DepartmentDto> SetStatus(Guid id, DepartmentStatusRequest request, CancellationToken ct)
        => departments.SetStatusAsync(id, request.Status, ct);
    [HttpPost]
    public async Task<ActionResult<DepartmentDto>> Create(CreateDepartmentRequest request, CancellationToken ct)
    {
        var department = await departments.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = department.Id }, department);
    }

    [HttpGet("import/template")]
    public IActionResult DownloadImportTemplate()
    {
        var bytes = departments.GenerateImportTemplate();
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "Template_Import_KhoaPhong.xlsx");
    }

    [HttpPost("import/preview")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<DepartmentImportPreviewResponseDto> PreviewImport(
        IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            throw new Vnc.HRMS.Common.Exceptions.AppException(400, "Vui lòng chọn tệp Excel (.xlsx hoặc .xls).");
        }
        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        return await departments.PreviewImportAsync(ms.ToArray(), ct);
    }

    [HttpPost("import/confirm")]
    public Task<DepartmentImportConfirmResponseDto> ConfirmImport(
        [FromBody] DepartmentImportConfirmRequest request, CancellationToken ct)
        => departments.ConfirmImportAsync(request, ct);
}
