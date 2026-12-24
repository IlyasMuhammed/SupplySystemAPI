using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SMS.Modules.Warehouse.Models;
using SMS.Modules.Warehouse.Services;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Pagination;
using SMS.WorkflowEngine.Data;

namespace SMS.Modules.Warehouse.Controllers;

/// <summary>The Receive Stock screen: goods entered from the supplier's bill in one step.</summary>
[ApiController]
[Route("api/receive-stock")]
[Authorize]
[RequiresFeature("MODULE_WAREHOUSE")]
public class ReceiveStockController : ControllerBase
{
    private readonly IReceiveStockService _service;
    private readonly IWorkflowSwitch _audit;

    public ReceiveStockController(IReceiveStockService service, IWorkflowSwitch audit)
    {
        _service = service;
        _audit   = audit;
    }

    [HttpGet("settings")]
    [RequirePermission(PermissionCodes.GOODS_RECEIVE)]
    public async Task<IActionResult> Settings(CancellationToken ct) =>
        Ok(ApiResponse<ReceiveSettingsModel>.Ok(new ReceiveSettingsModel { AuditOn = await _audit.IsReceiptAuditOnAsync(ct) }));

    [HttpPut("settings/audit")]
    [RequirePermission(PermissionCodes.SYSTEM_CONFIGURE)]
    public async Task<IActionResult> SetAudit([FromBody] ReceiveAuditRequest req, CancellationToken ct)
    {
        await _audit.SetReceiptAuditAsync(req.On, ct);
        return Ok(ApiResponse<ReceiveSettingsModel>.Ok(new ReceiveSettingsModel { AuditOn = await _audit.IsReceiptAuditOnAsync(ct) }));
    }

    /// <summary>By name, salt or code; or exactly one scanned barcode.</summary>
    [HttpGet("items")]
    [RequirePermission(PermissionCodes.GOODS_RECEIVE)]
    public async Task<IActionResult> Items([FromQuery] string? search, [FromQuery] string? barcode, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ReceiveItemModel>>.Ok(await _service.FindItemsAsync(search, barcode, ct)));

    /// <summary>A pack with a barcode the item does not have yet: kept when the item has none, left alone when it has another.</summary>
    [HttpPut("items/{variantUuid:guid}/barcode")]
    [RequirePermission(PermissionCodes.GOODS_RECEIVE)]
    public async Task<IActionResult> LinkBarcode(Guid variantUuid, [FromBody] ReceiveBarcodeRequest req, CancellationToken ct) =>
        Ok(ApiResponse<bool>.Ok(await _service.LinkBarcodeAsync(variantUuid, req.Barcode, ct)));

    [HttpGet("orders")]
    [RequirePermission(PermissionCodes.GOODS_RECEIVE)]
    public async Task<IActionResult> Orders([FromQuery] Guid supplierId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ReceiveOrderModel>>.Ok(await _service.OpenOrdersAsync(supplierId, ct)));

    [HttpGet("{uuid:guid}")]
    [RequirePermission(PermissionCodes.GOODS_RECEIVE)]
    public async Task<IActionResult> Saved(Guid uuid, CancellationToken ct) =>
        Ok(ApiResponse<SavedReceiptModel>.Ok(await _service.GetSavedAsync(uuid, ct)));

    [HttpPost]
    [RequirePermission(PermissionCodes.GOODS_RECEIVE)]
    public async Task<IActionResult> Save([FromBody] ReceiveStockRequest req, CancellationToken ct) =>
        Ok(ApiResponse<ReceiveStockResult>.Ok(await _service.SaveAsync(req, User.GetUserId(), ct)));
}
