using SMS.Modules.Pos.Domain;
using SMS.Modules.Pos.Models;
using Calc = SMS.Modules.Pos.Services.PosTotalsCalculator;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Pos.Services;

internal sealed partial class PosOrderService
{
    /// <summary>
    /// A medicine without a selling price (synced from a catalog that had none, or priced in another currency) is not sold for
    /// nothing. Medicine details reach POS only for a pharmacy, so other businesses may still have free items. An offline sale
    /// has already left the counter: it is kept and warned about.
    /// </summary>
    internal static void EnforcePriced(IReadOnlyList<PosSyncLineRequest> lines, IReadOnlyDictionary<Guid, PosCatalogVariant> variants,
        bool offline, List<string> warnings)
    {
        foreach (var l in lines)
        {
            if (l.UnitPrice > 0m || !variants.TryGetValue(l.VariantUuid, out var v)) continue;
            if (string.IsNullOrWhiteSpace(v.GenericName) && string.IsNullOrWhiteSpace(v.MatchKey)) continue;
            var message = $"{Name(v)} has no selling price. Set its price before selling it.";
            if (!offline) throw new BadRequestException(message);
            if (!warnings.Contains(message)) warnings.Add(message);
        }
    }

    /// <summary>
    /// Pakistan: DRAP prints a maximum retail price (MRP) on every medicine pack and nothing may be sold above it (a discount is fine,
    /// so the check is on the unit price BEFORE discounts). MRP is tax-inclusive. A store that prices tax-inclusive is compared as it
    /// is; a tax-exclusive store's unit price is grossed up by the tax percent first, so both sides are on the same (gross) basis.
    /// A loose line is compared against MRP / units-per-pack, rounded like the loose price itself (PosLoose.UnitPrice).
    /// Online the sale is refused; an offline order has already left the counter, so it is only flagged PRICE_ABOVE_MRP and warned about.
    /// </summary>
    internal static void EnforceMrp(IReadOnlyList<PosSyncLineRequest> lines, IReadOnlyDictionary<Guid, PosCatalogVariant> variants,
        decimal taxPercent, bool taxInclusive, bool offline, List<string> flags, List<string> warnings)
    {
        foreach (var l in lines)
        {
            if (!variants.TryGetValue(l.VariantUuid, out var v) || v.Mrp is not { } mrp) continue;
            var cap = l.UnitsPerPack is { } upp and > 1 ? Calc.Round(mrp / upp) : mrp;
            var gross = taxInclusive ? l.UnitPrice : Calc.Round(l.UnitPrice * (1m + taxPercent / 100m));
            if (gross <= cap) continue;
            var message = $"{Name(v)}: price {gross:0.00} is above MRP {cap:0.00}{(l.UnitsPerPack is null ? "" : " per unit")}.";
            if (!offline) throw new BadRequestException(message);
            if (!warnings.Contains(message)) warnings.Add(message);
            if (!flags.Contains(PosOrderFlag.PriceAboveMrp)) flags.Add(PosOrderFlag.PriceAboveMrp);
        }
    }
}
