using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnc.HRMS.DTOs.Payroll;
using Vnc.HRMS.Services.Interfaces;

namespace Vnc.HRMS.Controllers;

[ApiController]
[Authorize(Policy = "Accountant")]
[Route("api/procedure-services")]
public sealed class ProcedureServicesController(IProcedureServiceCatalogService service) : ControllerBase
{
    [HttpGet]
    public Task<ProcedureServiceListItemDto[]> List(
        [FromQuery] string? q = null,
        [FromQuery] string? category = null,
        [FromQuery] string? status = null,
        [FromQuery] string? executionMode = null,
        CancellationToken ct = default)
        => service.ListAsync(new ProcedureServiceListFilter(q, category, status, executionMode), ct);

    [HttpGet("categories")]
    public Task<string[]> ListCategories(CancellationToken ct)
        => service.ListCategoriesAsync(ct);

    [HttpPost("categories")]
    public Task<string[]> CreateCategory(
        [FromBody] CreateProcedureServiceCategoryRequest request, CancellationToken ct)
        => service.CreateCategoryAsync(request.Name, ct);

    [HttpGet("{id:guid}")]
    public Task<ProcedureServiceDetailDto> GetDetail(Guid id, CancellationToken ct)
        => service.GetDetailAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<ProcedureServiceListItemDto>> Create(
        [FromBody] CreateProcedureServiceRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetDetail), new { id = created.ServiceId }, created);
    }

    [HttpPut("{id:guid}")]
    public Task<ProcedureServiceListItemDto> Update(
        Guid id, [FromBody] UpdateProcedureServiceRequest request, CancellationToken ct)
        => service.UpdateAsync(id, request, ct);

    [HttpPatch("{id:guid}/status")]
    public Task<ProcedureServiceListItemDto> SetStatus(
        Guid id, [FromBody] ProcedureServiceStatusRequest request, CancellationToken ct)
        => service.SetStatusAsync(id, request.Status, ct);

    [HttpGet("import/template")]
    public IActionResult DownloadImportTemplate()
    {
        var bytes = service.GenerateImportTemplate();
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "Template_Import_DichVuThuThuat.xlsx");
    }

    [HttpPost("import/preview")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ProcedureServiceImportPreviewResponseDto> PreviewImport(
        IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            throw new Vnc.HRMS.Common.Exceptions.AppException(400, "Vui lòng chọn tệp Excel (.xlsx hoặc .xls).");
        }
        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        return await service.PreviewImportAsync(ms.ToArray(), ct);
    }

    [HttpPost("import/confirm")]
    public Task<ProcedureServiceImportConfirmResponseDto> ConfirmImport(
        [FromBody] ProcedureServiceImportConfirmRequest request, CancellationToken ct)
        => service.ConfirmImportAsync(request, ct);
}
