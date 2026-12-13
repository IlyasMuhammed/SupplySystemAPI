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
}
