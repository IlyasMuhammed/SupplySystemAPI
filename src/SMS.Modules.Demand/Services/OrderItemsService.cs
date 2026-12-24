using Microsoft.EntityFrameworkCore;
using SMS.Modules.Demand.Data;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Services;

namespace SMS.Modules.Demand.Services;

/// <summary>An item as the purchase order screen needs it: what is on the shelf and what it cost last time.</summary>
public class OrderItemModel
{
    public Guid     VariantUuid   { get; set; }
    public Guid     ProductUuid   { get; set; }
    public string   Name          { get; set; } = string.Empty;
    public string   Sku           { get; set; } = string.Empty;
    public string?  Barcode       { get; set; }
    public string?  Unit          { get; set; }
    public string?  PackSize      { get; set; }
    public string?  Specification { get; set; }
    public decimal  OnHand        { get; set; }
    public decimal? ReorderPoint  { get; set; }
    /// <summary>How many to order when it runs low.</summary>
    public decimal? ReorderQty    { get; set; }
    public decimal? LastPrice     { get; set; }
}

public interface IOrderItemsService
{
    /// <summary>By name, salt or code; or exactly one barcode; or these variants.</summary>
    Task<IReadOnlyList<OrderItemModel>> FindAsync(string? search, string? barcode, IReadOnlyCollection<Guid>? variants, CancellationToken ct = default);
    /// <summary>What is at or below its reorder level and comes from this supplier: its usual supplier, or bought from it before.</summary>
    Task<IReadOnlyList<OrderItemModel>> LowStockAsync(Guid supplierUuid, int? supplierId, CancellationToken ct = default);
}

internal sealed class OrderItemsService : IOrderItemsService
{
    private const int MostListed = 200;

    private readonly DemandDbContext _demand;
    private readonly InventoryDbContext _inv;

    public OrderItemsService(DemandDbContext demand, InventoryDbContext inv)
    {
        _demand = demand;
        _inv    = inv;
    }

    private IQueryable<ProductVariant> Orderable => _inv.ProductVariants.AsNoTracking().Where(v => v.IsActive && v.Product.IsActive && v.Product.IsPurchasable);

    public async Task<IReadOnlyList<OrderItemModel>> FindAsync(string? search, string? barcode, IReadOnlyCollection<Guid>? variants, CancellationToken ct = default)
    {
        if (variants is { Count: > 0 })
            return await ReadAsync(_inv.ProductVariants.AsNoTracking().Where(v => variants.Contains(v.Uuid)), MostListed, ct);
        if (!string.IsNullOrWhiteSpace(barcode)) return await ReadAsync(Orderable.WithCode(barcode), 5, ct);
        return string.IsNullOrWhiteSpace(search) ? [] : await ReadAsync(Orderable.Matching(search), 20, ct);
    }

    public async Task<IReadOnlyList<OrderItemModel>> LowStockAsync(Guid supplierUuid, int? supplierId, CancellationToken ct = default)
    {
        // Only among what runs low, so a long purchase history costs nothing.
        var low = await _inv.ProductVariants.AsNoTracking()
            .Where(v => v.IsActive && v.Product.IsActive && v.Product.IsPurchasable && v.Product.IsStockable)
            .Select(v => new
            {
                v.Id, v.Uuid, v.DefaultSupplierId, v.Product.PreferredSupplierId,
                Level  = v.ReorderPoint ?? v.InventoryItems.Max(i => i.ReorderPoint) ?? v.Product.ReorderPoint,
                OnHand = v.InventoryItems.Sum(i => (decimal?)i.QtyOnHand) ?? 0m
            })
            .Where(v => v.Level > 0m && v.OnHand <= v.Level).ToListAsync(ct);
        if (low.Count == 0) return [];

        var ids = low.Select(v => v.Id).ToList();
        var uuids = low.Select(v => (Guid?)v.Uuid).ToList();
        var priced = (await _inv.VariantSuppliers.AsNoTracking().Where(s => s.SupplierId == supplierUuid && s.IsActive && ids.Contains(s.VariantId))
            .Select(s => s.VariantId).ToListAsync(ct)).ToHashSet();
        var bought = (await _demand.PurchaseOrderLines.AsNoTracking()
            .Where(l => uuids.Contains(l.VariantUuid) && _demand.PurchaseOrders.Any(p => p.Id == l.PurchaseOrderId && !p.IsDelete && p.Status != "CANCELLED" && p.SupplierId == supplierUuid))
            .Select(l => l.VariantUuid).Distinct().ToListAsync(ct)).ToHashSet();

        var wanted = low.Where(v => v.DefaultSupplierId == supplierUuid || (supplierId is not null && v.PreferredSupplierId == supplierId) || priced.Contains(v.Id) || bought.Contains(v.Uuid))
            .Select(v => v.Id).ToList();
        return wanted.Count == 0 ? [] : await ReadAsync(_inv.ProductVariants.AsNoTracking().Where(v => wanted.Contains(v.Id)), MostListed, ct);
    }

    private static async Task<IReadOnlyList<OrderItemModel>> ReadAsync(IQueryable<ProductVariant> variants, int take, CancellationToken ct)
    {
        var rows = await variants.OrderBy(v => v.Product.Name).ThenBy(v => v.SortOrder).Take(take).Select(v => new
        {
            v.Uuid, ProductUuid = v.Product.Uuid, Product = v.Product.Name, v.VariantName, v.Sku, v.Barcode, v.Product.UomCode,
            Alone = v.IsDefault && !v.Product.Variants.Any(o => o.Id != v.Id && o.IsActive),
            Salt = v.Product.Pharma!.GenericName, Strength = v.Strength ?? v.Product.Pharma!.Strength, DosageForm = v.DosageForm ?? v.Product.Pharma!.DosageForm,
            PackSize = v.PackSize ?? v.Product.Pharma!.PackSize,
            v.LastPurchasePrice, v.PurchasePrice, ReorderQty = v.ReorderQty ?? v.Product.ReorderQty,
            Level  = v.ReorderPoint ?? v.InventoryItems.Max(i => i.ReorderPoint) ?? v.Product.ReorderPoint,
            OnHand = v.InventoryItems.Sum(i => (decimal?)i.QtyOnHand) ?? 0m
        }).ToListAsync(ct);
        return rows.Select(r => new OrderItemModel
        {
            VariantUuid = r.Uuid, ProductUuid = r.ProductUuid, Name = ItemSearch.DisplayName(r.Product, r.VariantName, r.Alone), Sku = r.Sku, Barcode = r.Barcode,
            Unit = r.UomCode, PackSize = r.PackSize,
            Specification = string.Join(", ", new[] { string.Join(' ', new[] { r.Salt, r.Strength }.Where(x => !string.IsNullOrWhiteSpace(x))), r.DosageForm, r.PackSize }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } s ? s : null,
            OnHand = r.OnHand, ReorderPoint = r.Level, ReorderQty = r.ReorderQty > 0m ? r.ReorderQty : null,
            LastPrice = r.LastPurchasePrice ?? (r.PurchasePrice > 0m ? r.PurchasePrice : null)
        }).ToList();
    }
}
