using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Shared.Common;

namespace SMS.Modules.Inventory.Services;

internal sealed class BatchSerialService : IBatchSerialService
{
    private readonly InventoryDbContext           _db;
    private readonly IOrganizationTimeZoneLookup? _zones;

    public BatchSerialService(InventoryDbContext db, IOrganizationTimeZoneLookup? zones = null)
    {
        _db    = db;
        _zones = zones;
    }

    public async Task<AvailableBatchesResponse> GetAvailableBatchesAsync(Guid variantUuid, Guid? warehouseUuid = null)
    {
        var variant = await _db.ProductVariants
            .Include(v => v.Product)
            .FirstOrDefaultAsync(v => v.Uuid == variantUuid);

        if (variant is null)
            return new AvailableBatchesResponse { VariantUuid = variantUuid };

        var query = _db.InventoryItems
            .Where(i => i.VariantId == variant.Id && i.QtyOnHand > 0);

        if (warehouseUuid.HasValue)
            query = query.Where(i => i.Warehouse.Uuid == warehouseUuid.Value);

        // Expired stock cannot be issued, so it is not offered. The picker lists one organization's rows.
        var dated = await query.Where(i => i.ExpiryDate != null)
            .Select(i => new { i.Id, i.OrganizationId, i.ExpiryDate })
            .ToListAsync();
        if (dated.Count > 0)
        {
            var calendar = await ExpiryCalendar.ForOrganizationAsync(_zones, dated[0].OrganizationId);
            var expired  = dated.Where(d => calendar.IsExpired(d.ExpiryDate)).Select(d => d.Id).ToList();
            query = query.Where(i => !expired.Contains(i.Id));
        }

        // Batch/serial tracking is still decided at the parent product level (not per variant).
        var isBatchTracked  = variant.Product.IsBatchTracked;
        var isSerialTracked = variant.Product.IsSerialTracked;

        var response = new AvailableBatchesResponse
        {
            VariantUuid     = variantUuid,
            VariantSku      = variant.Sku,
            VariantName     = variant.VariantName,
            ProductName     = variant.Product.Name,
            IsBatchTracked  = isBatchTracked,
            IsSerialTracked = isSerialTracked
        };

        if (isSerialTracked)
        {
            // Serial-tracked: each row is one discrete unit (QtyOnHand should be ≤ 1)
            response.Serials = await query
                .Where(i => i.SerialNumber != null)
                .OrderBy(i => i.SerialNumber)
                .Select(i => new AvailableSerialRow
                {
                    InventoryItemId = i.Id,
                    SerialNumber    = i.SerialNumber!,
                    UnitCost        = i.UnitCost ?? 0m,
                    WarehouseId     = i.WarehouseId,
                    WarehouseName   = i.Warehouse.Name
                })
                .ToListAsync();
        }
        else if (isBatchTracked)
        {
            // Batch-tracked: FEFO — oldest expiry first, then by batch number
            response.Batches = await query
                .Where(i => i.BatchNumber != null)
                .OrderBy(i => i.ExpiryDate == null ? 1 : 0)  // nulls (no expiry) last
                .ThenBy(i => i.ExpiryDate)
                .ThenBy(i => i.BatchNumber)
                .Select(i => new AvailableBatchRow
                {
                    InventoryItemId = i.Id,
                    BatchNumber     = i.BatchNumber!,
                    ExpiryDate      = i.ExpiryDate,
                    QtyOnHand       = i.QtyOnHand,
                    QtyReserved     = i.QtyReserved,
                    QtyAvailable    = i.QtyOnHand - i.QtyReserved,
                    UnitCost        = i.UnitCost ?? 0m,
                    WarehouseId     = i.WarehouseId,
                    WarehouseName   = i.Warehouse.Name
                })
                .ToListAsync();
        }

        return response;
    }
}
