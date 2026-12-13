using SMS.Shared.Common;

namespace SMS.Modules.Inventory.Domain;

// Medicine details (the Pharmacy industry module). Kept beside the product, not on it: only medicines carry them. One
// shape for the platform catalog and for an organization's own products, so a catalog copy takes them as they are.

internal abstract class PharmaFields
{
    /// <summary>The salt / generic name, e.g. "Paracetamol".</summary>
    public string? GenericName { get; set; }
    public string? Strength { get; set; }
    public string? DosageForm { get; set; }
    public string? PackSize { get; set; }
    /// <summary>DRAP registration number. Not unique: packs of one medicine share it.</summary>
    public string? DrapRegNo { get; set; }
}

internal class ProductPharmaDetail : PharmaFields, ITenantScopedEntity
{
    public int ProductId { get; set; }
    public Guid OrganizationId { get; set; }
    /// <summary>Set on save (see <see cref="MedicineMatchKey"/>): products sharing it are alternatives.</summary>
    public string? MatchKey { get; set; }
}

internal class CatalogProductPharmaDetail : PharmaFields
{
    public int CatalogProductId { get; set; }
}
