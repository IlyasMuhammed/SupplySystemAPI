using Microsoft.AspNetCore.Mvc;
using SMS.Modules.Inventory.BulkStock;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Constants;
using SMS.Shared.Pagination;
using P = SMS.Shared.Authorization.PermissionCodes;

namespace SMS.Modules.Inventory.Controllers;

/// <summary>
/// Bulk stock entry: a draft sheet that gives many catalog products their first stock. Drafting (the grid, saving, the
/// Excel template and upload) is open to whoever adjusts or manages stock; posting moves the stock and needs its own
/// permission, held by owner / manager roles.
/// </summary>
[ApiController]
[Route("api/bulk-stock-entries")]
[RequiresFeature("MODULE_INVENTORY")]
public sealed class BulkStockEntriesController : ControllerBase
{
    private const string Drafting = P.STOCK_ADJUST;
    private readonly IBulkStockEntryService _service;

    public BulkStockEntriesController(IBulkStockEntryService service) => _service = service;

    [HttpGet("grid")]
    [RequirePermission(Drafting, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Grid([FromQuery] BulkGridFilter filter, CancellationToken ct) =>
        Ok(ApiResponse<BulkGridPage>.Ok(await _service.GridAsync(filter, ct)));

    [HttpGet("filters")]
    [RequirePermission(Drafting, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Filters(CancellationToken ct) =>
        Ok(ApiResponse<BulkGridFacets>.Ok(await _service.FacetsAsync(ct)));

    [HttpGet]
    [RequirePermission(Drafting, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken ct) =>
        Ok(ApiResponse<List<BulkEntryListItem>>.Ok(await _service.ListAsync(status, User.GetUserId(), ct)));

    [HttpGet("{uuid:guid}")]
    [RequirePermission(Drafting, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Get(Guid uuid, CancellationToken ct) =>
        Ok(ApiResponse<BulkEntryModel>.Ok(await _service.GetAsync(uuid, ct)));

    [HttpPost]
    [RequirePermission(Drafting, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Create([FromBody] BulkSaveRequest request, CancellationToken ct) =>
        Ok(ApiResponse<BulkEntryModel>.Ok(await _service.SaveAsync(null, request, User.GetUserId(), ct), StaticResponseMessage.recordCreatedSuccessfully));

    [HttpPut("{uuid:guid}")]
    [RequirePermission(Drafting, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Save(Guid uuid, [FromBody] BulkSaveRequest request, CancellationToken ct) =>
        Ok(ApiResponse<BulkEntryModel>.Ok(await _service.SaveAsync(uuid, request, User.GetUserId(), ct)));

    [HttpDelete("{uuid:guid}")]
    [RequirePermission(Drafting, P.STOCK_MANAGE, P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Discard(Guid uuid, CancellationToken ct)
    {
        await _service.DiscardAsync(uuid, ct);
        return Ok(ApiResponse.Ok("Draft discarded."));
    }

    /// <summary>Moves the stock. Only the post permission: saving a draft is not enough.</summary>
    [HttpPost("{uuid:guid}/post")]
    [RequirePermission(P.STOCK_BULK_ENTRY_POST)]
    public async Task<IActionResult> Post(Guid uuid, CancellationToken ct) =>
        Ok(ApiResponse<BulkPostResult>.Ok(await _service.PostAsync(uuid, User.GetUserId(), ct), "Stock entry posted."));
}
