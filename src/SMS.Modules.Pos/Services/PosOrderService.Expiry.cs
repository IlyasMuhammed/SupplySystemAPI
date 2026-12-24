using SMS.Modules.Pos.Domain;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Pos.Services;

internal sealed partial class PosOrderService
{
    private readonly IPosStockPoster? _stock;

    /// <summary>
    /// Pharmacy module — refuses a sale that could only be filled from expired stock: more of an item than its unexpired
    /// stock while expired batches of it are in the store. Stock levels carry batches only for a pharmacy, so this does
    /// nothing for anyone else. An item that was simply never received still sells (the usual below-zero rule).
    /// </summary>
    private async Task EnsureNotExpiredAsync(PosStore store, IEnumerable<(Guid VariantUuid, decimal Quantity, decimal Slack)> lines,
        IReadOnlyDictionary<Guid, PosCatalogVariant> variants, CancellationToken ct)
    {
        if (_stock is null) return;
        var wanted = lines.GroupBy(l => l.VariantUuid).ToDictionary(g => g.Key, g => (Quantity: g.Sum(l => l.Quantity), Slack: g.Max(l => l.Slack)));
        var levels = await _stock.GetLevelsAsync(Org, store.WarehouseUuid, wanted.Keys.ToList(), ct);
        var today = DateOnly.FromDateTime(ExpiryCalendar.At(_read.UtcNow, store.Timezone).Today);

        foreach (var level in levels)
        {
            if (level.Batches is null || !wanted.TryGetValue(level.VariantUuid, out var want)) continue;
            var expired = level.Batches.Where(b => b.ExpiryDate < today).ToList();
            if (expired.Count == 0) continue;

            var sellable = level.Undated + level.Batches.Where(b => b.ExpiryDate >= today).Sum(b => b.Quantity);
            if (want.Quantity <= sellable + want.Slack) continue; // within half a loose unit: only rounding

            var name = variants.TryGetValue(level.VariantUuid, out var v) ? Name(v) : "This item";
            var batches = string.Join(", ", expired.Select(b => $"batch {b.BatchNumber ?? "(none)"} expired {b.ExpiryDate:dd MMM yyyy}"));
            throw new BadRequestException(sellable > 0m
                ? $"{name}: only {sellable:0.####} can be sold. The rest of the stock is expired ({batches})."
                : $"{name} cannot be sold: the stock in this store is expired ({batches}).");
        }
    }
}
