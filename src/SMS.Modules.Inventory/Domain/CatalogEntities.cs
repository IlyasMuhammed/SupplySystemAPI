using SMS.Shared.Common;

namespace SMS.Modules.Inventory.Domain;

// A51 Product Catalog (docs/product-catalog). Categories, products and suggestions are platform data with no
// organization (BR-51-001), so they carry no tenant filter; only the platform super admin writes them. Import records
// and the sharing setting belong to an organization.

internal static class CatalogProductStatus
{
    public const string Active = "Active", Draft = "Draft", Deprecated = "Deprecated", Deleted = "Deleted";
    public static readonly string[] All = [Active, Draft, Deprecated, Deleted];
}

internal static class CatalogSuggestionStatus
{
    public const string Pending = "Pending", Approved = "Approved", Rejected = "Rejected", Duplicate = "Duplicate", Ignored = "Ignored";
    public static readonly string[] All = [Pending, Approved, Rejected, Duplicate, Ignored];
}

internal class CatalogCategory
{
    public int Id { get; set; }
    public string IndustryCode { get; set; } = string.Empty;
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string? ParentCategoryCode { get; set; }
    public string? Description { get; set; }
    public string? IconName { get; set; }
    /// <summary>Products not Deleted; recalculated by the repository.</summary>
    public int ProductCount { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    /// <summary>D-39 — whether setting up an organization copies this category's products into it by itself. Off also covers its
    /// sub-categories. Organizations can still import them from the catalog.</summary>
    public bool AutoAddToNewOrganizations { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime? ModifiedAt { get; set; }

    public ICollection<CatalogProduct> Products { get; set; } = new List<CatalogProduct>();
}

internal class CatalogProduct
{
    public int Id { get; set; }
    public Guid Uuid { get; set; } = Guid.NewGuid();
    public int CatalogCategoryId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string DefaultUomCode { get; set; } = string.Empty;
    public decimal? DefaultSalePrice { get; set; }
    public decimal? DefaultCostPrice { get; set; }
    /// <summary>Maximum retail price printed on the pack, tax included. An organization with this currency gets it with the product.</summary>
    public decimal? Mrp { get; set; }
    /// <summary>D-6 — what the prices are in. Null when the product carries no price.</summary>
    public string? CurrencyCode { get; set; }
    public string? DefaultTaxCode { get; set; }
    public string? DefaultBarcode { get; set; }
    public string? Brand { get; set; }
    public string? Manufacturer { get; set; }
    public string? Tags { get; set; }
    public int? DefaultMinStock { get; set; }
    public int? DefaultReorderQty { get; set; }
    /// <summary>How many times any organization imported it; never reduced (D-12).</summary>
    public int ImportCount { get; set; }
    public int? SourceSuggestionId { get; set; }
    public string? SourceTenantName { get; set; }
    public string Status { get; set; } = CatalogProductStatus.Active;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime? ModifiedAt { get; set; }
    public string? ModifiedBy { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }

    public CatalogCategory Category { get; set; } = null!;
    public CatalogProductPharmaDetail? Pharma { get; set; }
}

internal class CatalogProductImport : ITenantScopedEntity
{
    public int Id { get; set; }
    public Guid OrganizationId { get; set; }
    public int CatalogProductId { get; set; }
    /// <summary>The organization's own copy (inventory.Products).</summary>
    public int TenantProductId { get; set; }
    public DateTime ImportedAt { get; set; } = DateTime.UtcNow;
    public string ImportedBy { get; set; } = string.Empty;
    /// <summary>The catalog's values as last given to the copy (JSON); null on copies made before syncing existed.</summary>
    public string? SyncedValues { get; set; }
    public DateTime? SyncedAt { get; set; }

    public CatalogProduct CatalogProduct { get; set; } = null!;
    public Product TenantProduct { get; set; } = null!;
}

/// <summary>A copy of a tenant's product offered to the catalog. Carries no price (D-5).</summary>
internal class CatalogSuggestion
{
    public int Id { get; set; }
    public Guid SourceOrgId { get; set; }
    public string SourceOrgName { get; set; } = string.Empty;
    public int SourceProductId { get; set; }
    /// <summary>The product's industry, else the organization's.</summary>
    public string? IndustryCode { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? ProductCode { get; set; }
    public string? ProductDescription { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
    /// <summary>The tenant's own category name, so a category the catalog lacks can be created from it.</summary>
    public string? CategoryName { get; set; }
    /// <summary>The tenant's sub-category name, when the product has one.</summary>
    public string? SubCategoryName { get; set; }
    public string UomCode { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string? Brand { get; set; }
    public int? SuggestedCatalogCategoryId { get; set; }
    public string Status { get; set; } = CatalogSuggestionStatus.Pending;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
    public string? ReviewNote { get; set; }
    public int? ApprovedCatalogProductId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public CatalogProduct? ApprovedCatalogProduct { get; set; }
}

/// <summary>D-4 — an organization shares new products with the catalog only after switching this on.</summary>
internal class CatalogOrgSettings : ITenantScopedEntity
{
    public int Id { get; set; }
    public Guid OrganizationId { get; set; }
    public bool ShareSuggestions { get; set; }
    public DateTime? ModifiedAt { get; set; }
    public string? ModifiedBy { get; set; }
}
