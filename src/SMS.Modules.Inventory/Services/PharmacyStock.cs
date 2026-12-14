using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Shared.Common;

namespace SMS.Modules.Inventory.Services;

/// <summary>
/// Pharmacy module — the one answer to "is this stock a medicine?": a product with medicine details, in an organization that
/// has the module. Medicines are held by batch and expiry wherever stock is brought in or moved (goods receipt, opening
/// stock, adjustment, transfer). Nothing is a medicine for an organization without the module.
/// </summary>
internal static class PharmacyStock
{
    /// <summary>Which of these variants (by uuid) are medicines of a pharmacy organization.</summary>
    public static async Task<HashSet<Guid>> MedicineVariantsAsync(
        InventoryDbContext db, IModuleGate? modules, Guid organizationId, IEnumerable<Guid?> variantUuids, CancellationToken ct = default)
    {
        var wanted = variantUuids.Where(v => v.HasValue).Select(v => v!.Value).Distinct().ToList();
        if (wanted.Count == 0 || !await IsPharmacyAsync(modules, organizationId, ct))
            return [];

        var found = await db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.OrganizationId == organizationId && wanted.Contains(v.Uuid) && v.Product.Pharma != null)
            .Select(v => v.Uuid)
            .ToListAsync(ct);
        return found.ToHashSet();
    }

    /// <summary>Which of these variants (by id) are medicines of a pharmacy organization.</summary>
    public static async Task<HashSet<int>> MedicineVariantIdsAsync(
        InventoryDbContext db, IModuleGate? modules, Guid organizationId, IEnumerable<int> variantIds, CancellationToken ct = default)
    {
        var wanted = variantIds.Distinct().ToList();
        if (wanted.Count == 0 || !await IsPharmacyAsync(modules, organizationId, ct))
            return [];

        var found = new HashSet<int>();
        foreach (var chunk in wanted.Chunk(1000))
            found.UnionWith(await db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && chunk.Contains(v.Id) && v.Product.Pharma != null)
                .Select(v => v.Id)
                .ToListAsync(ct));
        return found;
    }

    private static async Task<bool> IsPharmacyAsync(IModuleGate? modules, Guid organizationId, CancellationToken ct) =>
        modules is not null && await modules.IsEnabledAsync(organizationId, ModuleCodes.Pharmacy, ct);
}
