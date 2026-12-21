using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SMS.Modules.Inventory.BulkStock;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Pagination;
using P = SMS.Shared.Authorization.PermissionCodes;

namespace SMS.Modules.Inventory.Controllers;

/// <summary>The Excel side of the bulk stock sheet: a template pre-filled with the catalog, and an upload into a draft. Drafting rights; posting stays separate.</summary>
[ApiController]
[Route("api/bulk-stock-entries")]
[RequiresFeature("MODULE_INVENTORY")]
public sealed class BulkStockExcelController : ControllerBase
{
    private readonly IBulkStockExcelService _excel;

    public BulkStockExcelController(IBulkStockExcelService excel) => _excel = excel;

    /// <summary>The catalog (under the same filters as the grid) as an Excel sheet to fill in.</summary>
    [HttpGet("template")]
    [RequirePermission(P.STOCK_ADJUST, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Template([FromQuery] BulkGridFilter filter, CancellationToken ct)
    {
        var (content, name) = await _excel.ExportTemplateAsync(filter, ct);
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
    }

    [HttpPost("{uuid:guid}/import")]
    [RequirePermission(P.STOCK_ADJUST, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    [RequestSizeLimit(10_000_000)]
    public async Task<IActionResult> Import(Guid uuid, IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return BadRequest(ApiResponse.Fail("Choose an Excel (.xlsx) file."));
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(ApiResponse.Fail("Only Excel (.xlsx) files can be uploaded."));
        await using var stream = file.OpenReadStream();
        return Ok(ApiResponse<BulkImportResult>.Ok(await _excel.ImportAsync(uuid, stream, User.GetUserId(), ct)));
    }
}
