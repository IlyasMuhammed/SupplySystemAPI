using SMS.Shared.Pagination;

namespace SMS.Modules.Inventory.ProductCatalog;

// A51 Product Catalog — request and response shapes.

// ── Super admin ──────────────────────────────────────────────────────────────────────────────────────────────────

public sealed record CatalogCategoryDto
{
    public int Id { get; init; }
    public string IndustryCode { get; init; } = "";
    public string CategoryCode { get; init; } = "";
    public string CategoryName { get; init; } = "";
    public string? ParentCategoryCode { get; init; }
    public string? Description { get; init; }
    public string? IconName { get; init; }
    public int ProductCount { get; init; }
    public bool IsActive { get; init; }
    public int SortOrder { get; init; }
    public bool AutoAddToNewOrganizations { get; init; }
    /// <summary>The category belongs to a pharmacy industry: its products carry medicine details.</summary>
    public bool HasMedicineFields { get; init; }
}

public class CatalogCategoryRequest
{
    /// <summary>Set on create only; the (industry, code) key never changes.</summary>
    public string? IndustryCode { get; set; }
    public string? CategoryCode { get; set; }
    public string? CategoryName { get; set; }
    public string? ParentCategoryCode { get; set; }
    public string? Description { get; set; }
    public string? IconName { get; set; }
    public bool? IsActive { get; set; }
    public int? SortOrder { get; set; }
    /// <summary>D-39. Null on create means yes; null on update leaves it as it is.</summary>
    public bool? AutoAddToNewOrganizations { get; set; }
}

public sealed record CatalogProductDto
{
    public int Id { get; init; }
    public Guid Uuid { get; init; }
    public int CatalogCategoryId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    public string CategoryName { get; init; } = "";
    public string IndustryCode { get; init; } = "";
    public string DefaultUomCode { get; init; } = "";
    public decimal? DefaultSalePrice { get; init; }
    public decimal? DefaultCostPrice { get; init; }
    public decimal? Mrp { get; init; }
    public string? CurrencyCode { get; init; }
    public string? DefaultTaxCode { get; init; }
    public string? DefaultBarcode { get; init; }
    public string? Brand { get; init; }
    public string? Manufacturer { get; init; }
    public string? Tags { get; init; }
    public int? DefaultMinStock { get; init; }
    public int? DefaultReorderQty { get; init; }
    public int ImportCount { get; init; }
    public string? SourceTenantName { get; init; }
    public string Status { get; init; } = "";
    public SMS.Modules.Inventory.Models.MedicineDetails? Medicine { get; init; }
}

public class CatalogProductRequest
{
    public int CatalogCategoryId { get; set; }
    /// <summary>Generated from the category code when empty on create.</summary>
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? DefaultUomCode { get; set; }
    public decimal? DefaultSalePrice { get; set; }
    public decimal? DefaultCostPrice { get; set; }
    /// <summary>Printed maximum retail price, tax included.</summary>
    public decimal? Mrp { get; set; }
    public string? CurrencyCode { get; set; }
    public string? DefaultTaxCode { get; set; }
    public string? DefaultBarcode { get; set; }
    public string? Brand { get; set; }
    public string? Manufacturer { get; set; }
    public string? Tags { get; set; }
    public int? DefaultMinStock { get; set; }
    public int? DefaultReorderQty { get; set; }
    /// <summary>Active, Draft or Deprecated. Delete and restore have their own routes.</summary>
    public string? Status { get; set; }
    /// <summary>Medicine details. Left out on an update = unchanged; all blank removes them.</summary>
    public SMS.Modules.Inventory.Models.MedicineDetails? Medicine { get; set; }
}

public sealed class CatalogProductFilter
{
    public string? IndustryCode { get; set; }
    public int? CategoryId { get; set; }
    public string? Search { get; set; }
    /// <summary>Empty = everything except Deleted.</summary>
    public string? Status { get; set; }
    /// <summary>code, name, category, imports or status; empty = category then code.</summary>
    public string? SortBy { get; set; }
    public bool SortDesc { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public sealed record CategoryStatDto(int CategoryId, string CategoryName, string IndustryCode, int ProductCount, int ImportCount);

public sealed record CatalogActivityDto(string Kind, string Text, DateTime At);

public sealed record CatalogStatsDto
{
    public int TotalCategories { get; init; }
    public int TotalProducts { get; init; }
    public int TotalImports { get; init; }
    public int PendingSuggestions { get; init; }
    public List<CategoryStatDto> TopCategories { get; init; } = [];
    public List<CatalogActivityDto> RecentActivity { get; init; } = [];
}

// ── Tenant ───────────────────────────────────────────────────────────────────────────────────────────────────────
// Nothing here says who else uses a catalog product (BR-51-011).

public sealed record TenantCatalogCategoryDto
{
    public int Id { get; init; }
    public string IndustryCode { get; init; } = "";
    public string CategoryCode { get; init; } = "";
    public string CategoryName { get; init; } = "";
    /// <summary>The category this one sits under; null for a top-level category.</summary>
    public string? ParentCategoryCode { get; init; }
    public string? Description { get; init; }
    public string? IconName { get; init; }
    public int ProductCount { get; init; }
    public int ImportedCount { get; init; }
}

/// <summary>One page of a category's preview, with the whole category's counts beside it.</summary>
public sealed record CatalogPreviewPage(List<CatalogProductPreviewDto> Items, int Total, int Page, int PageSize,
    int CategoryTotal, int ImportedTotal);

public sealed record CatalogProductPreviewDto
{
    public int CatalogProductId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    public string? Brand { get; init; }
    public string UomCode { get; init; } = "";
    public decimal? SuggestedSalePrice { get; init; }
    public decimal? SuggestedCostPrice { get; init; }
    public string? CurrencyCode { get; init; }
    /// <summary>D-6 — false when the catalog's currency is not the organization's.</summary>
    public bool PricesWillBeCopied { get; init; }
    public bool AlreadyImported { get; init; }
    public int? TenantProductId { get; init; }
    /// <summary>D-9 — an active product already has this name, so an import would skip it.</summary>
    public bool NameInUse { get; init; }
    /// <summary>Given only to an organization with the Pharmacy module.</summary>
    public SMS.Modules.Inventory.Models.MedicineDetails? Medicine { get; init; }
}

public sealed class ImportCatalogRequest
{
    public int CatalogCategoryId { get; set; }
    /// <summary>Null or absent = every active product of the category.</summary>
    public List<int>? CatalogProductIds { get; set; }
}

public sealed record ImportSkipDto(int CatalogProductId, string Name, string Reason);

public sealed class CatalogImportResult
{
    public int TotalSelected { get; set; }
    public int Imported { get; set; }
    public int Skipped => SkippedItems.Count;
    public List<string> ImportedProductNames { get; } = [];
    public List<ImportSkipDto> SkippedItems { get; } = [];
}

public sealed record CategoryImportStatus(int TotalInCatalog, int AlreadyImported, int Available);

public sealed record ImportHistoryDto(DateTime ImportedAt, string ImportedBy, string CategoryName, string ProductName, int TenantProductId, string TenantSku);

public sealed record CatalogSettingsDto(bool ShareSuggestions);

/// <summary>What the product form offers: the active industries and the organization's own.</summary>
public sealed record CatalogIndustriesDto(List<SMS.Shared.Onboarding.IndustryOption> Industries, string? DefaultIndustryCode);

// ── Contracts ────────────────────────────────────────────────────────────────────────────────────────────────────

public interface ICatalogService
{
    Task<List<CatalogCategoryDto>> ListCategoriesAsync(string? industryCode, CancellationToken ct = default);
    Task<CatalogCategoryDto> CreateCategoryAsync(CatalogCategoryRequest request, string user, CancellationToken ct = default);
    Task<CatalogCategoryDto> UpdateCategoryAsync(int id, CatalogCategoryRequest request, string user, CancellationToken ct = default);
    Task DeleteCategoryAsync(int id, CancellationToken ct = default);

    Task<PaginatedResponse<CatalogProductDto>> ListProductsAsync(CatalogProductFilter filter, CancellationToken ct = default);
    Task<CatalogProductDto> GetProductAsync(int id, CancellationToken ct = default);
    Task<CatalogProductDto> CreateProductAsync(CatalogProductRequest request, string user, CancellationToken ct = default);
    Task<CatalogProductDto> UpdateProductAsync(int id, CatalogProductRequest request, string user, CancellationToken ct = default);
    Task DeleteProductAsync(int id, string user, CancellationToken ct = default);
    Task<CatalogProductDto> RestoreProductAsync(int id, string user, CancellationToken ct = default);
    /// <summary>All or nothing.</summary>
    Task<int> BulkCreateProductsAsync(List<CatalogProductRequest> products, string user, CancellationToken ct = default);

    Task<CatalogStatsDto> GetStatsAsync(CancellationToken ct = default);
}

/// <summary>A catalog product whose details fill in the new product form. Nothing is copied by finding it.</summary>
public sealed record CatalogFindResult(int CatalogProductId, string Name, string? Description, string? Brand, string UomCode, decimal? Mrp, Models.MedicineDetails? Medicine);

public interface ITenantCatalogService
{
    Task<List<CatalogFindResult>> FindAsync(string? search, CancellationToken ct = default);
    Task<List<TenantCatalogCategoryDto>> GetCategoriesAsync(CancellationToken ct = default);
    Task<CatalogIndustriesDto> GetIndustriesAsync(CancellationToken ct = default);
    Task<CatalogPreviewPage> PreviewAsync(int catalogCategoryId, string? search = null, int page = 1, int pageSize = 100, CancellationToken ct = default);
    Task<CategoryImportStatus> GetStatusAsync(int catalogCategoryId, CancellationToken ct = default);
    Task<CatalogImportResult> ImportAsync(int catalogCategoryId, List<int>? catalogProductIds, int userId, string user, CancellationToken ct = default);
    Task<List<ImportHistoryDto>> GetHistoryAsync(CancellationToken ct = default);
    Task<CatalogSettingsDto> GetSettingsAsync(CancellationToken ct = default);
    Task<CatalogSettingsDto> SaveSettingsAsync(bool shareSuggestions, string user, CancellationToken ct = default);
}
