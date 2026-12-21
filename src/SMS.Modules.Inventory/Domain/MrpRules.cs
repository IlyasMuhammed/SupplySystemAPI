using SMS.Shared.Exceptions;

namespace SMS.Modules.Inventory.Domain;

/// <summary>
/// Maximum retail price (MRP). In Pakistan DRAP prints an MRP on every medicine pack: a pharmacy may sell at or below it,
/// never above. MRP is tax-inclusive and is stored per variant beside SellingPrice (a variant is the priced, packed unit).
/// </summary>
internal static class MrpRules
{
    /// <summary>The MRP to store: null when blank, else rounded to 2 decimals; refuses zero/negative values.</summary>
    public static decimal? Normalize(decimal? mrp)
    {
        if (mrp is null) return null;
        if (mrp <= 0m) throw new BadRequestException("MRP must be greater than zero (leave it blank when the product has none).");
        return decimal.Round(mrp.Value, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>The MRP to store for a price: normalized, and refused when the selling price is above it.</summary>
    public static decimal? Check(decimal? sellingPrice, decimal? mrp)
    {
        var m = Normalize(mrp);
        EnsureWithin(sellingPrice, m);
        return m;
    }

    /// <summary>Refuses a selling price above the MRP. Both are compared as entered (the catalog price is the shelf price).</summary>
    public static void EnsureWithin(decimal? sellingPrice, decimal? mrp)
    {
        if (mrp is { } m && sellingPrice is { } p && p > m)
            throw new BadRequestException($"Selling price {p:0.00} is above the MRP {m:0.00}. A medicine cannot be sold above its maximum retail price.");
    }
}
