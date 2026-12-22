using System.Text.Json;
using SMS.Modules.Inventory.Domain;

namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>
/// The values of an organization's copy that the catalog owns. Kept on the import record as the catalog last gave them,
/// so a later sync can tell the organization's own edits (left alone) from values that are merely out of date. The price
/// is kept to report catalog price changes; a sync never writes it.
/// </summary>
internal sealed record CatalogCopyValues(
    string Name, string? Description, string? Brand,
    string? GenericName, string? Strength, string? DosageForm, string? PackSize, string? DrapRegNo,
    decimal? SalePrice, decimal? Mrp = null)
{
    public static CatalogCopyValues Of(CatalogProduct p) => new(
        p.Name.Trim(), p.Description,
        // A medicine is told apart by its maker, which the catalog keeps as the manufacturer.
        p.Brand ?? (p.Pharma is null ? null : p.Manufacturer),
        p.Pharma?.GenericName, p.Pharma?.Strength, p.Pharma?.DosageForm, p.Pharma?.PackSize, p.Pharma?.DrapRegNo,
        p.DefaultSalePrice, p.Mrp);

    public static CatalogCopyValues Of(Product p) => new(
        p.Name, p.Description, p.Brand,
        p.Pharma?.GenericName, p.Pharma?.Strength, p.Pharma?.DosageForm, p.Pharma?.PackSize, p.Pharma?.DrapRegNo,
        null);

    public string ToJson() => JsonSerializer.Serialize(this);

    public static CatalogCopyValues? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<CatalogCopyValues>(json); }
        catch (JsonException) { return null; }
    }
}

internal sealed record CatalogFieldMerge(CatalogCopyValues Result, bool Changed, bool KeptOwnEdits);

internal static class CatalogCopyMerge
{
    /// <summary>
    /// Field by field: the catalog's value goes in where the organization still has what the catalog last gave it, or,
    /// with no such record, where the organization has nothing. Anything else is the organization's own and stays.
    /// </summary>
    public static CatalogFieldMerge Merge(CatalogCopyValues current, CatalogCopyValues catalog, CatalogCopyValues? last)
    {
        var changed = false;
        var kept = false;

        string? Pick(string? mine, string? theirs, string? before)
        {
            if (Same(mine, theirs)) return mine;
            var untouched = last is null ? string.IsNullOrWhiteSpace(mine) : Same(mine, before);
            if (untouched) { changed = true; return theirs; }
            // Differing only because the organization edited it is worth reporting; a catalog that says nothing is not.
            if (!string.IsNullOrWhiteSpace(theirs) && (last is null || !Same(theirs, before))) kept = true;
            return mine;
        }

        var result = new CatalogCopyValues(
            Pick(current.Name, catalog.Name, last?.Name) ?? current.Name,
            Pick(current.Description, catalog.Description, last?.Description),
            Pick(current.Brand, catalog.Brand, last?.Brand),
            Pick(current.GenericName, catalog.GenericName, last?.GenericName),
            Pick(current.Strength, catalog.Strength, last?.Strength),
            Pick(current.DosageForm, catalog.DosageForm, last?.DosageForm),
            Pick(current.PackSize, catalog.PackSize, last?.PackSize),
            Pick(current.DrapRegNo, catalog.DrapRegNo, last?.DrapRegNo),
            null);
        return new CatalogFieldMerge(result, changed, kept);
    }

    private static bool Same(string? a, string? b) =>
        string.Equals(a?.Trim() ?? "", b?.Trim() ?? "", StringComparison.Ordinal);
}
