using SMS.Modules.Inventory.Domain;

namespace SMS.Modules.Inventory.Services;

/// <summary>How a screen finds an item to add to a document: what is typed, or the barcode that is scanned.</summary>
internal static class ItemSearch
{
    /// <summary>Exactly this barcode or code; the product's own code means its default variant.</summary>
    public static IQueryable<ProductVariant> WithCode(this IQueryable<ProductVariant> variants, string code)
    {
        var c = code.Trim();
        return variants.Where(v => v.Barcode == c || v.Sku == c || (v.IsDefault && v.Product.Sku == c));
    }

    /// <summary>Name, variant, code, barcode or salt contains the text.</summary>
    public static IQueryable<ProductVariant> Matching(this IQueryable<ProductVariant> variants, string text)
    {
        var term = text.Trim().ToLower();
        return variants.Where(v => v.Product.Name.ToLower().Contains(term) || v.VariantName.ToLower().Contains(term)
            || v.Sku.ToLower().Contains(term) || (v.Barcode != null && v.Barcode.Contains(term))
            || (v.Product.Pharma != null && v.Product.Pharma.GenericName != null && v.Product.Pharma.GenericName.ToLower().Contains(term)));
    }

    /// <summary>"Panadol", or "Panadol - Syrup" for one of its variants; a variant already named after the product is not named twice.</summary>
    public static string DisplayName(string product, string variant, bool isDefault) =>
        variant.StartsWith(product, StringComparison.OrdinalIgnoreCase) ? variant
        : isDefault || string.IsNullOrWhiteSpace(variant) ? product : $"{product} - {variant}";
}
