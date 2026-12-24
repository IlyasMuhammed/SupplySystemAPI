using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Shared.Common;

namespace SMS.Modules.Inventory.Services;

public sealed record ExpiryStockRow(
    int InventoryItemId, string Sku, string ProductName, Guid ProductUuid, string? GenericName, string? Strength,
    string WarehouseName, string? BatchNumber, DateOnly ExpiryDate, int DaysLeft, decimal Quantity, decimal Value,
    /// <summary>The goods receipt the batch last came in on, where a supplier return is raised from.</summary>
    string? GrnNumber, Guid? GrnUuid);

public sealed record ExpiryStockReport(
    int Days, int ExpiredCount, decimal ExpiredValue, int ExpiringCount, decimal ExpiringValue, IReadOnlyList<ExpiryStockRow> Rows);

public sealed record ShelfBatch(Guid VariantUuid, string Sku, string BatchNumber, DateOnly? ExpiryDate, decimal Quantity);

public sealed record ShelfBatches(bool IsMedicine, IReadOnlyList<ShelfBatch> Batches);

public interface IExpiryStockService
{
    /// <summary>The batches of a product on a warehouse's shelf, expired ones included: what a return can take back.</summary>
    Task<ShelfBatches> BatchesAsync(Guid productUuid, Guid warehouseUuid, CancellationToken ct = default);

    Task<ExpiryStockReport> GetAsync(int days, CancellationToken ct = default);

    /// <summary>Which of these variants are medicines, so a screen can ask for their batch and expiry up front.</summary>
    Task<IReadOnlyCollection<Guid>> MedicinesAmongAsync(IReadOnlyCollection<Guid> variantUuids, CancellationToken ct = default);
}

internal sealed class ExpiryStockService : IExpiryStockService
{
    private const string GrnReceipt = "GRN_RECEIPT";

    private readonly InventoryDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IOrganizationTimeZoneLookup? _zones;
    private readonly IModuleGate? _modules;

    public ExpiryStockService(InventoryDbContext db, ITenantContext tenant, IOrganizationTimeZoneLookup? zones = null,
        IModuleGate? modules = null)
    {
        _db = db;
        _tenant = tenant;
        _zones = zones;
        _modules = modules;
    }

    public async Task<ShelfBatches> BatchesAsync(Guid productUuid, Guid warehouseUuid, CancellationToken ct = default)
    {
        var medicine = await _db.ProductVariants.AsNoTracking()
            .Where(v => v.Product.Uuid == productUuid && v.Product.Pharma != null)
            .Select(v => v.Uuid).Take(1).ToListAsync(ct);
        var isMedicine = (await PharmacyStock.MedicineVariantsAsync(_db, _modules, _tenant.OrganizationId, medicine.Select(v => (Guid?)v), ct)).Count > 0;

        var calendar = await ExpiryCalendar.ForOrganizationAsync(_zones, _tenant.OrganizationId, ct);
        var rows = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.Variant.Product.Uuid == productUuid && i.Warehouse.Uuid == warehouseUuid && i.BatchNumber != null && i.QtyOnHand > 0)
            .Select(i => new { VariantUuid = i.Variant.Uuid, i.Variant.Sku, i.BatchNumber, i.ExpiryDate, i.QtyOnHand })
            .ToListAsync(ct);

        return new ShelfBatches(isMedicine, rows
            .Select(i => new ShelfBatch(i.VariantUuid, i.Sku, i.BatchNumber!, i.ExpiryDate is { } e ? calendar.DayOf(e) : null, i.QtyOnHand))
            .OrderBy(b => b.ExpiryDate).ThenBy(b => b.BatchNumber)
            .ToList());
    }

    public async Task<IReadOnlyCollection<Guid>> MedicinesAmongAsync(IReadOnlyCollection<Guid> variantUuids, CancellationToken ct = default) =>
        await PharmacyStock.MedicineVariantsAsync(_db, _modules, _tenant.OrganizationId, variantUuids.Take(1000).Select(v => (Guid?)v), ct);

    public async Task<ExpiryStockReport> GetAsync(int days, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 0, 3650);
        var calendar = await ExpiryCalendar.ForOrganizationAsync(_zones, _tenant.OrganizationId, ct);
        var today = DateOnly.FromDateTime(calendar.Today);
        var last = today.AddDays(days);
        // A stored date may carry a time, so ask for a day more than needed and judge each row by the calendar.
        var cutoff = calendar.Today.AddDays(days + 2);

        var items = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.ExpiryDate != null && i.ExpiryDate < cutoff && i.QtyOnHand > 0)
            .Select(i => new
            {
                i.Id, i.VariantId, i.BatchNumber, i.ExpiryDate, i.QtyOnHand, i.UnitCost, i.Variant.Sku,
                ProductName = i.Variant.Product.Name, ProductUuid = i.Variant.Product.Uuid,
                GenericName = i.Variant.Product.Pharma != null ? i.Variant.Product.Pharma.GenericName : null,
                Strength = i.Variant.Strength ?? (i.Variant.Product.Pharma != null ? i.Variant.Product.Pharma.Strength : null),
                Warehouse = i.Warehouse.Name
            })
            .ToListAsync(ct);

        var variantIds = items.Select(i => i.VariantId).Distinct().ToList();
        var receipts = variantIds.Count == 0 ? [] : (await _db.InventoryLedgerEntries.AsNoTracking()
                .Where(e => e.TransactionType == GrnReceipt && e.BatchNumber != null && variantIds.Contains(e.VariantId))
                .Select(e => new { e.VariantId, e.BatchNumber, e.ReferenceNumber, e.ReferenceId, e.TransactionDate })
                .ToListAsync(ct))
            .GroupBy(e => (e.VariantId, e.BatchNumber!))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.TransactionDate).First());

        var rows = items
            .Select(i => new { Item = i, Expiry = calendar.DayOf(i.ExpiryDate!.Value) })
            .Where(x => x.Expiry <= last)
            .Select(x =>
            {
                var i = x.Item;
                var receipt = i.BatchNumber is null ? null : receipts.GetValueOrDefault((i.VariantId, i.BatchNumber));
                return new ExpiryStockRow(i.Id, i.Sku, i.ProductName, i.ProductUuid, i.GenericName, i.Strength, i.Warehouse,
                    i.BatchNumber, x.Expiry, x.Expiry.DayNumber - today.DayNumber, i.QtyOnHand,
                    Math.Round(i.QtyOnHand * (i.UnitCost ?? 0m), 2), receipt?.ReferenceNumber, receipt?.ReferenceId);
            })
            .OrderBy(r => r.ExpiryDate).ThenBy(r => r.ProductName)
            .ToList();

        var expired = rows.Where(r => r.DaysLeft < 0).ToList();
        var expiring = rows.Where(r => r.DaysLeft >= 0).ToList();
        return new ExpiryStockReport(days, expired.Count, expired.Sum(r => r.Value), expiring.Count, expiring.Sum(r => r.Value), rows);
    }
}
