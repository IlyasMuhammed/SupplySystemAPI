using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;

namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>
/// The product names an organization uses, and what each new catalog product may be called there. Two medicines can share a
/// name and still be different medicines (another strength, form or maker): the second gets those details added to its name
/// instead of being left out. The same medicine again, or a name taken by something that is not a medicine, is still refused.
/// </summary>
internal sealed class CatalogNameBook
{
    private const int MaxName = 200;

    private sealed record Identity(string Strength, string Form, string Maker)
    {
        public bool IsBlank => Strength.Length == 0 && Form.Length == 0 && Maker.Length == 0;
    }

    private readonly Dictionary<string, List<Identity?>> _names = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<CatalogNameBook> LoadAsync(InventoryDbContext db, Guid org, CancellationToken ct)
    {
        var rows = await db.Products.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.OrganizationId == org && p.IsActive)
            .Select(p => new
            {
                p.Name, p.Brand, IsMedicine = p.Pharma != null,
                Strength = p.Pharma != null ? p.Pharma.Strength : null, Form = p.Pharma != null ? p.Pharma.DosageForm : null
            }).ToListAsync(ct);
        var book = new CatalogNameBook();
        foreach (var r in rows) book.Record(r.Name.Trim(), r.IsMedicine ? Of(r.Strength, r.Form, r.Brand) : null);
        return book;
    }

    /// <summary>The name to give the product, now taken; null when the organization already has it.</summary>
    public string? Take(CatalogProduct product) => Find(product, reserve: true);

    /// <summary>Whether <see cref="Take"/> would find a name, without taking it.</summary>
    public bool CanTake(CatalogProduct product) => Find(product, reserve: false) is not null;

    private string? Find(CatalogProduct product, bool reserve)
    {
        var maker = product.Brand ?? product.Manufacturer;
        var identity = product.Pharma is null ? null : Of(product.Pharma.Strength, product.Pharma.DosageForm, maker);

        foreach (var name in Candidates(product.Name.Trim(), product.Pharma, maker))
        {
            if (!_names.TryGetValue(name, out var holders))
            {
                if (reserve) Record(name, identity);
                return name;
            }
            // Taken by the same medicine, by one nobody described, or by something else altogether: not ours to add again.
            if (identity is null || identity.IsBlank || holders.Any(h => h is null || h.IsBlank || h == identity)) return null;
        }
        return null;
    }

    /// <summary>"Panadol", "Panadol 250 mg", "Panadol 250 mg Syrup", "Panadol 250 mg Syrup (GSK)", leaving out what the name says already.</summary>
    private static IEnumerable<string> Candidates(string name, PharmaFields? pharma, string? maker)
    {
        yield return name;
        if (pharma is null) yield break;
        var longer = name;
        foreach (var part in new[] { pharma.Strength?.Trim(), pharma.DosageForm?.Trim(), string.IsNullOrWhiteSpace(maker) ? null : $"({maker.Trim()})" })
        {
            if (string.IsNullOrEmpty(part) || Squash(longer).Contains(Squash(part), StringComparison.Ordinal)) continue;
            longer = $"{longer} {part}";
            if (longer.Length > MaxName) yield break;
            yield return longer;
        }
    }

    private void Record(string name, Identity? identity)
    {
        if (!_names.TryGetValue(name, out var holders)) _names[name] = holders = [];
        holders.Add(identity);
    }

    private static Identity Of(string? strength, string? form, string? maker) => new(Squash(strength), Squash(form), Squash(maker));

    private static string Squash(string? value) =>
        new((value ?? "").Where(c => !char.IsWhiteSpace(c)).Select(char.ToLowerInvariant).ToArray());
}
