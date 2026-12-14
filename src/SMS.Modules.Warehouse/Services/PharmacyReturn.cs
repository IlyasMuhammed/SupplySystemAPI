using Microsoft.EntityFrameworkCore;
using SMS.Modules.Demand.Data;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Warehouse.Data;
using SMS.Modules.Warehouse.Domain;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Warehouse.Services;

/// <summary>What one return line takes off the shelf when it is dispatched.</summary>
internal sealed record ReturnDeduction(SupplierReturnOrderLine Line, InventoryItem Item);

/// <summary>
/// Pharmacy module — a supplier return takes stock off a known product and batch. Every line that gives stock back must be
/// tied to a product (picked, or carried over from its goods receipt or purchase order line) and, for a medicine, to a batch
/// held in the return's warehouse. A line with nothing to take back (never accepted into stock, or a service) is left alone.
/// </summary>
internal static class PharmacyReturn
{
    /// <summary>
    /// Ties each line to what it will take, writing the product, variant and batch onto it, and refuses the whole return when
    /// a line cannot be tied or the shelf does not hold the quantity. Run when the return is raised and again at dispatch.
    /// </summary>
    public static async Task<List<ReturnDeduction>> PlanAsync(
        InventoryDbContext inv, WarehouseDbContext wh, DemandDbContext demand, Guid? warehouseUuid,
        IReadOnlyCollection<SupplierReturnOrderLine> lines)
    {
        var warehouseId = await inv.Warehouses.Where(w => w.Uuid == warehouseUuid).Select(w => (int?)w.Id).FirstOrDefaultAsync()
            ?? throw new UnprocessableEntityException("Choose the warehouse the goods are returned from.");

        var grnUuids = lines.Where(l => l.GrnLineUuid != null).Select(l => l.GrnLineUuid!.Value).ToList();
        var grnLines = await wh.GrnLines.Where(l => grnUuids.Contains(l.UUID)).ToDictionaryAsync(l => l.UUID);
        var poUuids = lines.Where(l => l.PoLineUuid != null).Select(l => l.PoLineUuid!.Value).ToList();
        var poVariants = await demand.PurchaseOrderLines.Where(l => poUuids.Contains(l.UUID))
            .ToDictionaryAsync(l => l.UUID, l => l.VariantUuid);

        var deductions = new List<ReturnDeduction>();
        var taken = new Dictionary<int, decimal>();   // by stock row: two lines may name the same batch
        var problems = new List<string>();

        foreach (var line in lines.Where(l => l.QtyToReturn > 0).OrderBy(l => l.LineNo))
        {
            var grnLine = line.GrnLineUuid is { } g ? grnLines.GetValueOrDefault(g) : null;
            if (grnLine is { PostedQty: <= 0m }) continue;   // rejected on arrival: it never came into stock

            var named = grnLine?.VariantUuid
                ?? (line.PoLineUuid is { } p ? poVariants.GetValueOrDefault(p) : null)
                ?? line.VariantUuid;
            var variant = named is { } uuid
                ? await inv.ProductVariants.Include(v => v.Product).ThenInclude(x => x.Pharma).FirstOrDefaultAsync(v => v.Uuid == uuid)
                : null;
            var productUuid = variant?.Product.Uuid ?? line.ProductUuid;
            var product = variant?.Product
                ?? (productUuid is { } id ? await inv.Products.Include(x => x.Pharma).FirstOrDefaultAsync(x => x.Uuid == id) : null);
            if (product is null)
            {
                problems.Add($"'{line.ItemDescription}': pick the product from the list, so its stock can be taken back");
                continue;
            }
            line.ProductUuid = product.Uuid;
            if (!product.IsStockable) continue;

            var batch = !string.IsNullOrWhiteSpace(grnLine?.BatchNumber) ? grnLine!.BatchNumber!.Trim()
                : string.IsNullOrWhiteSpace(line.BatchNumber) ? null : line.BatchNumber.Trim();
            if (product.Pharma is not null && batch is null)
            {
                problems.Add($"'{line.ItemDescription}' is a medicine: choose the batch being returned");
                continue;
            }

            var rows = inv.InventoryItems.Include(i => i.Variant)
                .Where(i => i.WarehouseId == warehouseId && i.Variant.ProductId == product.Id);
            if (variant is not null) rows = rows.Where(i => i.VariantId == variant.Id);
            if (batch is not null) rows = rows.Where(i => i.BatchNumber == batch);
            var item = await rows.OrderByDescending(i => i.Variant.IsDefault).ThenByDescending(i => i.QtyOnHand).FirstOrDefaultAsync();

            var already = item is null ? 0m : taken.GetValueOrDefault(item.Id);
            var onHand = (item?.QtyOnHand ?? 0m) - already;
            if (item is null || onHand < line.QtyToReturn)
            {
                problems.Add($"'{line.ItemDescription}'{(batch is null ? "" : $" batch {batch}")}: {Math.Max(0m, onHand):0.####} in this warehouse, "
                    + $"{line.QtyToReturn:0.####} to return");
                continue;
            }

            taken[item.Id] = already + line.QtyToReturn;
            line.VariantUuid = item.Variant.Uuid;
            line.BatchNumber = item.BatchNumber;
            deductions.Add(new ReturnDeduction(line, item));
        }

        return problems.Count == 0
            ? deductions
            : throw new UnprocessableEntityException($"This return cannot take its stock back: {string.Join("; ", problems)}.");
    }
}
