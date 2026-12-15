using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Pagination;

namespace SMS.Modules.Inventory.Controllers;

/// <summary>Pharmacy module — stock that has expired or is about to, by batch.</summary>
[ApiController]
[RequiresFeature(ModuleCodes.Pharmacy)]
public class ExpiryStockController : ControllerBase
{
    private readonly IExpiryStockService _expiry;

    public ExpiryStockController(IExpiryStockService expiry) => _expiry = expiry;

    /// <param name="days">Include batches expiring within this many days (0 = expired only). Default 90.</param>
    [HttpGet("api/pharmacy/expiry-stock")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> Get([FromQuery] int? days, CancellationToken ct) =>
        Ok(ApiResponse<ExpiryStockReport>.Ok(await _expiry.GetAsync(days ?? 90, ct)));

    /// <summary>
    /// Which of these variants are medicines (they need a batch and an expiry date). Any signed-in user of a pharmacy: it is
    /// asked by the receiving and adjustment screens, whose own permissions guard the change itself.
    /// </summary>
    [HttpPost("api/pharmacy/medicine-variants")]
    [Authorize]
    public async Task<IActionResult> MedicineVariants([FromBody] List<Guid> variantUuids, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyCollection<Guid>>.Ok(await _expiry.MedicinesAmongAsync(variantUuids, ct)));

    /// <summary>
    /// The batches of one product on one warehouse's shelf, for a supplier return raised by hand. Stock levels, so the
    /// stock view, or the permissions that open the supplier return pages (warehouse/sro) that ask for it.
    /// </summary>
    [HttpGet("api/pharmacy/batches")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW, PermissionCodes.GOODS_RECEIVE, PermissionCodes.WAREHOUSE_TRANSFER)]
    public async Task<IActionResult> Batches([FromQuery] Guid productUuid, [FromQuery] Guid warehouseUuid, CancellationToken ct) =>
        Ok(ApiResponse<ShelfBatches>.Ok(await _expiry.BatchesAsync(productUuid, warehouseUuid, ct)));
}
