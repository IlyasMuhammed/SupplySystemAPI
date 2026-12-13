using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Shared.Common;

namespace SMS.Modules.Inventory.Services;

internal sealed class StockAvailabilityService : IStockAvailabilityService
{
    private readonly InventoryDbContext           _db;
    private readonly IOrganizationTimeZoneLookup? _zones;

    public StockAvailabilityService(InventoryDbContext db, IOrganizationTimeZoneLookup? zones = null)
    {
        _db    = db;
        _zones = zones;
    }

    /// <summary>What an expired row has free cannot be requested, so it is not offered as available.</summary>
    private async Task<List<StockAvailabilityDto>> WithoutExpiredAsync(List<StockAvailabilityDto> rows)
    {
        var ids = rows.Select(r => r.InventoryItemId).ToList();
        var dated = await _db.InventoryItems.AsNoTracking()
            .Where(i => ids.Contains(i.Id) && i.ExpiryDate != null)
            .Select(i => new { i.Id, i.OrganizationId, i.ExpiryDate })
            .ToListAsync();
        if (dated.Count == 0) return rows;

        var calendar = await ExpiryCalendar.ForOrganizationAsync(_zones, dated[0].OrganizationId);
        var expired  = dated.Where(d => calendar.IsExpired(d.ExpiryDate)).Select(d => d.Id).ToHashSet();
        foreach (var row in rows.Where(r => expired.Contains(r.InventoryItemId) && r.QtyAvailable > 0m))
            row.QtyAvailable = 0m;
        return rows;
    }

    public async Task<IReadOnlyList<StockAvailabilityDto>> GetAvailabilityAsync(
        Guid variantUuid, Guid? warehouseUuid = null)
    {
        var query = _db.InventoryItems
            .Where(i => i.Variant.Uuid == variantUuid);

        if (warehouseUuid.HasValue)
            query = query.Where(i => i.Warehouse.Uuid == warehouseUuid.Value);

        var rows = await query
            .Select(i => new StockAvailabilityDto
            {
                InventoryItemId = i.Id,
                VariantUuid     = i.Variant.Uuid,
                WarehouseId     = i.WarehouseId,
                WarehouseUuid   = i.Warehouse.Uuid,
                WarehouseName   = i.Warehouse.Name,
                QtyOnHand       = i.QtyOnHand,
                QtyReserved     = i.QtyReserved,
                QtyAvailable    = i.QtyOnHand - i.QtyReserved,
                ReorderPoint    = i.ReorderPoint
            })
            .ToListAsync();

        return await WithoutExpiredAsync(rows);
    }

    public async Task<IReadOnlyList<StockAvailabilityDto>> GetAvailabilityForVariantsAsync(
        IReadOnlyList<Guid> variantUuids, Guid? warehouseUuid = null)
    {
        var query = _db.InventoryItems
            .Where(i => variantUuids.Contains(i.Variant.Uuid));

        if (warehouseUuid.HasValue)
            query = query.Where(i => i.Warehouse.Uuid == warehouseUuid.Value);

        var rows = await query
            .Select(i => new StockAvailabilityDto
            {
                InventoryItemId = i.Id,
                VariantUuid     = i.Variant.Uuid,
                WarehouseId     = i.WarehouseId,
                WarehouseUuid   = i.Warehouse.Uuid,
                WarehouseName   = i.Warehouse.Name,
                QtyOnHand       = i.QtyOnHand,
                QtyReserved     = i.QtyReserved,
                QtyAvailable    = i.QtyOnHand - i.QtyReserved,
                ReorderPoint    = i.ReorderPoint
            })
            .ToListAsync();

        return await WithoutExpiredAsync(rows);
    }
}
