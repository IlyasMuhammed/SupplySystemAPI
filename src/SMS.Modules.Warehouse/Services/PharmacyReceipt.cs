using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Warehouse.Domain;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Warehouse.Services;

/// <summary>
/// Pharmacy module — medicines are received by batch: every medicine line that brings in stock needs a batch number and
/// an expiry date that has not passed. Does nothing for an organization without the module.
/// </summary>
internal static class PharmacyReceipt
{
    /// <summary>Which of these variants are medicines of a pharmacy organization.</summary>
    public static async Task<HashSet<Guid>> MedicineVariantsAsync(
        InventoryDbContext inv, IModuleGate? modules, Guid organizationId, IEnumerable<Guid?> variantUuids)
    {
        var wanted = variantUuids.Where(v => v.HasValue).Select(v => v!.Value).Distinct().ToList();
        if (modules is null || wanted.Count == 0 || !await modules.IsEnabledAsync(organizationId, ModuleCodes.Pharmacy))
            return [];

        var found = await inv.ProductVariants.AsNoTracking()
            .Where(v => wanted.Contains(v.Uuid) && v.Product.Pharma != null)
            .Select(v => v.Uuid)
            .ToListAsync();
        return found.ToHashSet();
    }

    /// <summary>Refuses the lines that bring in a medicine without batch or expiry, or already expired.</summary>
    public static void Require(IEnumerable<GrnLine> lines, IReadOnlySet<Guid> medicines, ExpiryCalendar calendar,
        Func<GrnLine, decimal> quantity)
    {
        var problems = new List<string>();
        foreach (var line in lines.Where(l => l.VariantUuid is { } v && medicines.Contains(v) && quantity(l) > 0m))
        {
            if (string.IsNullOrWhiteSpace(line.BatchNumber) || line.ExpiryDate is null)
                problems.Add($"'{line.ItemDescription}' needs a batch number and an expiry date");
            else if (calendar.IsExpired(line.ExpiryDate))
                problems.Add($"'{line.ItemDescription}' batch {line.BatchNumber} expired on {calendar.DayOf(line.ExpiryDate.Value):dd MMM yyyy}");
        }
        if (problems.Count > 0)
            throw new UnprocessableEntityException($"Medicines cannot be received: {string.Join("; ", problems)}.");
    }
}
