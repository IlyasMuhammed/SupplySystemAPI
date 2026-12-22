namespace SMS.Modules.Pos.Services;

/// <summary>
/// Loose-unit sales (a strip or a tablet out of a pack). A loose line counts units: Quantity = 3 with UnitsPerPack = 10 is
/// three tenths of a pack. Stock is always kept in packs, so the conversion happens in one place, once per variant.
/// </summary>
internal static class PosLoose
{
    public const int MaxUnitsPerPack = 1000;

    /// <summary>The per-unit price: the override when set, else the pack price / units per pack, 2 decimals. Null when not sold loose.</summary>
    public static decimal? UnitPrice(decimal packPrice, int? unitsPerPack, decimal? overridePrice) =>
        unitsPerPack is > 1 ? overridePrice ?? Math.Round(packPrice / unitsPerPack.Value, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>Packs for a total of loose units, rounded once to the stock column's 4 decimals.</summary>
    public static decimal Packs(decimal wholePacks, IEnumerable<(decimal Units, int UnitsPerPack)> loose)
    {
        var total = wholePacks;
        foreach (var g in loose.GroupBy(l => l.UnitsPerPack))
            total += Math.Round(g.Sum(l => l.Units) / g.Key, 4, MidpointRounding.AwayFromZero);
        return total;
    }

    /// <summary>Half a loose unit in packs: any smaller difference is rounding, since loose units are whole. 0 for whole packs.</summary>
    public static decimal Slack(int? unitsPerPack) => unitsPerPack is > 1 ? 0.5m / unitsPerPack.Value : 0m;

    /// <summary>The slack of a set of lines of one product: its smallest loose unit's, 0 when none is loose.</summary>
    public static decimal Slack(IEnumerable<int?> unitsPerPack) =>
        unitsPerPack.Where(u => u is > 1).Select(u => Slack(u)).DefaultIfEmpty(0m).Min();

    /// <summary>Stock quantity (in packs) of a set of sale quantities.</summary>
    public static decimal Packs(IEnumerable<(decimal Quantity, int? UnitsPerPack)> lines)
    {
        var list = lines.ToList();
        return Packs(list.Where(l => l.UnitsPerPack is null).Sum(l => l.Quantity),
            list.Where(l => l.UnitsPerPack is not null).Select(l => (l.Quantity, l.UnitsPerPack!.Value)));
    }
}
