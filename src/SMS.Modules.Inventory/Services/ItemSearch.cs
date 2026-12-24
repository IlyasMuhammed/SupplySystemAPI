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

    /// <summary>What to show after the product's name: "500mg" for "Panadol 500mg" of Panadol, null when the name adds nothing.</summary>
    public static string? OwnName(string product, string? variant)
    {
        var name = variant?.Trim();
        var of = product.Trim();
        if (string.IsNullOrEmpty(name) || name.Equals("Default", StringComparison.OrdinalIgnoreCase) || name.Equals(of, StringComparison.OrdinalIgnoreCase)) return null;
        return name.StartsWith(of + " ", StringComparison.OrdinalIgnoreCase) ? name[of.Length..].Trim(' ', '-') : name;
    }

    /// <summary>"Panadol", or "Panadol - Syrup" for one of its variants; a variant already named after the product is not named twice.</summary>
    /// <param name="product">The product's name.</param>
    /// <param name="variant">The variant's.</param>
    /// <param name="alone">It is the product's only variant, so the product's name says enough.</param>
    public static string DisplayName(string product, string variant, bool alone) =>
        variant.StartsWith(product, StringComparison.OrdinalIgnoreCase) ? variant
        : alone || OwnName(product, variant) is null ? product : $"{product} - {variant}";
}
