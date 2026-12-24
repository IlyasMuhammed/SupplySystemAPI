using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Shared.Authorization;
using SMS.Shared.Exceptions;
using SMS.Shared.Pagination;

namespace SMS.Modules.Inventory.Controllers;

internal static class CatalogUser
{
    /// <summary>Who did it, as the catalog's CreatedBy / ImportedBy columns keep it.</summary>
    public static string Name(ClaimsPrincipal user)
    {
        var name = user.FindFirst(ClaimTypes.Email)?.Value ?? user.FindFirst("email")?.Value
                   ?? user.Identity?.Name ?? $"user:{user.GetUserId()}";
        return name.Length > 100 ? name[..100] : name;
    }
}

/// <summary>
/// A51 — the master product catalog. Platform super admin only: the permission code alone is carried by roles any
/// organization can hold, so [RequireSuperAdmin] checks the is_super_admin claim too.
/// </summary>
[ApiController]
[Route("api/system/product-catalog")]
[RequirePermission(PermissionCodes.PLATFORM_SUPER_ADMIN)]
[RequireSuperAdmin]
public sealed class ProductCatalogAdminController : ControllerBase
{
    private readonly ICatalogService _catalog;
    private readonly ICatalogExcelService _excel;

    public ProductCatalogAdminController(ICatalogService catalog, ICatalogExcelService excel)
    {
        _catalog = catalog;
        _excel = excel;
    }

    private string By => CatalogUser.Name(User);

    [HttpGet("categories")]
    public async Task<IActionResult> Categories([FromQuery] string? industryCode, CancellationToken ct) =>
        Ok(ApiResponse<List<CatalogCategoryDto>>.Ok(await _catalog.ListCategoriesAsync(industryCode, ct)));

    [HttpPost("categories")]
    public async Task<IActionResult> CreateCategory([FromBody] CatalogCategoryRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogCategoryDto>.Ok(await _catalog.CreateCategoryAsync(request, By, ct), "Category created."));

    [HttpPut("categories/{id:int}")]
    public async Task<IActionResult> UpdateCategory(int id, [FromBody] CatalogCategoryRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogCategoryDto>.Ok(await _catalog.UpdateCategoryAsync(id, request, By, ct), "Category saved."));

    [HttpDelete("categories/{id:int}")]
    public async Task<IActionResult> DeleteCategory(int id, CancellationToken ct)
    {
        await _catalog.DeleteCategoryAsync(id, ct);
        return Ok(ApiResponse.Ok("Category deleted."));
    }

    [HttpGet("products")]
    public async Task<IActionResult> Products([FromQuery] CatalogProductFilter filter, CancellationToken ct) =>
        Ok(ApiResponse<PaginatedResponse<CatalogProductDto>>.Ok(await _catalog.ListProductsAsync(filter, ct)));

    [HttpGet("products/{id:int}")]
    public async Task<IActionResult> Product(int id, CancellationToken ct) =>
        Ok(ApiResponse<CatalogProductDto>.Ok(await _catalog.GetProductAsync(id, ct)));

    [HttpPost("products")]
    public async Task<IActionResult> CreateProduct([FromBody] CatalogProductRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogProductDto>.Ok(await _catalog.CreateProductAsync(request, By, ct), "Product added to the catalog."));

    [HttpPost("products/bulk")]
    public async Task<IActionResult> BulkCreate([FromBody] List<CatalogProductRequest> products, CancellationToken ct)
    {
        var count = await _catalog.BulkCreateProductsAsync(products, By, ct);
        return Ok(ApiResponse<int>.Ok(count, $"{count} product(s) added."));
    }

    [HttpPut("products/{id:int}")]
    public async Task<IActionResult> UpdateProduct(int id, [FromBody] CatalogProductRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogProductDto>.Ok(await _catalog.UpdateProductAsync(id, request, By, ct), "Product saved."));

    /// <summary>Hides the product from the catalog. Organizations keep their copies.</summary>
    [HttpDelete("products/{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id, CancellationToken ct)
    {
        await _catalog.DeleteProductAsync(id, By, ct);
        return Ok(ApiResponse.Ok("Product removed from the catalog."));
    }

    [HttpPost("products/{id:int}/restore")]
    public async Task<IActionResult> RestoreProduct(int id, CancellationToken ct) =>
        Ok(ApiResponse<CatalogProductDto>.Ok(await _catalog.RestoreProductAsync(id, By, ct), "Product restored."));

    [HttpGet("products/export")]
    public async Task<IActionResult> Export([FromQuery] int categoryId, CancellationToken ct)
    {
        var (content, fileName) = await _excel.ExportAsync(categoryId, ct);
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    [HttpPost("products/import")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> ImportExcel([FromForm] int categoryId, IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) throw new BadRequestException("Choose an .xlsx file.");
        await using var stream = file.OpenReadStream();
        var result = await _excel.ImportAsync(categoryId, stream, By, ct);
        return Ok(ApiResponse<CatalogExcelResult>.Ok(result, $"{result.Imported} added, {result.Skipped} skipped, {result.Errors.Count} with errors."));
    }

    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken ct) =>
        Ok(ApiResponse<CatalogStatsDto>.Ok(await _catalog.GetStatsAsync(ct)));
}

/// <summary>Pharmacy — the super admin copies catalog products into a chosen organization and keeps them current.</summary>
[ApiController]
[Route("api/system/product-catalog/sync")]
[RequirePermission(PermissionCodes.PLATFORM_SUPER_ADMIN)]
[RequireSuperAdmin]
public sealed class ProductCatalogSyncController : ControllerBase
{
    private readonly ICatalogTenantSyncService _sync;

    public ProductCatalogSyncController(ICatalogTenantSyncService sync) => _sync = sync;

    [HttpGet("manufacturers")]
    public async Task<IActionResult> Manufacturers([FromQuery] int categoryId, CancellationToken ct) =>
        Ok(ApiResponse<List<string>>.Ok(await _sync.ManufacturersAsync(categoryId, ct)));

    [HttpPost("preview")]
    public async Task<IActionResult> Preview([FromBody] CatalogSyncRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogSyncPreview>.Ok(await _sync.PreviewAsync(request, ct)));

    [HttpPost]
    public async Task<IActionResult> Start([FromBody] CatalogSyncRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogSyncRunDto>.Ok(
            await _sync.StartAsync(request, User.GetUserId(), CatalogUser.Name(User), ct), "Sync started."));

    [HttpGet("runs")]
    public async Task<IActionResult> Runs([FromQuery] Guid? organizationId, CancellationToken ct) =>
        Ok(ApiResponse<List<CatalogSyncRunDto>>.Ok(await _sync.RunsAsync(organizationId, ct)));

    [HttpGet("runs/{id:int}")]
    public async Task<IActionResult> Run(int id, CancellationToken ct) =>
        Ok(ApiResponse<CatalogSyncRunDto>.Ok(await _sync.RunAsync(id, ct)));
}

/// <summary>A51 — the super admin's inbox of products organizations offered.</summary>
[ApiController]
[Route("api/system/product-catalog/suggestions")]
[RequirePermission(PermissionCodes.PLATFORM_SUPER_ADMIN)]
[RequireSuperAdmin]
public sealed class ProductCatalogSuggestionsController : ControllerBase
{
    private readonly ICatalogSuggestionService _suggestions;

    public ProductCatalogSuggestionsController(ICatalogSuggestionService suggestions) => _suggestions = suggestions;

    private string By => CatalogUser.Name(User);

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? categoryCode,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        Ok(ApiResponse<PaginatedResponse<CatalogSuggestionDto>>.Ok(await _suggestions.ListAsync(status, categoryCode, page, pageSize, ct)));

    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken ct) =>
        Ok(ApiResponse<SuggestionStatsDto>.Ok(await _suggestions.GetStatsAsync(ct)));

    /// <summary>The tenants' categories the catalog does not have, with the products and sub-categories behind each.</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> SuggestedCategories(CancellationToken ct) =>
        Ok(ApiResponse<List<SuggestedCategoryDto>>.Ok(await _suggestions.ListSuggestedCategoriesAsync(ct)));

    [HttpPost("categories/approve")]
    public async Task<IActionResult> ApproveCategory([FromBody] ApproveSuggestedCategoryRequest request, CancellationToken ct)
    {
        var result = await _suggestions.ApproveSuggestedCategoryAsync(request, By, ct);
        return Ok(ApiResponse<ApproveSuggestedCategoryResult>.Ok(result,
            $"{(result.Created ? "Category created" : "Category linked")}; {result.SuggestionsLinked} suggestion(s) now point to it."));
    }

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, [FromBody] ApproveSuggestionRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogProductDto>.Ok(await _suggestions.ApproveAsync(id, request, By, ct), "Added to the catalog."));

    [HttpPost("{id:int}/reject")]
    public async Task<IActionResult> Reject(int id, [FromBody] ReviewSuggestionRequest request, CancellationToken ct)
    {
        await _suggestions.RejectAsync(id, request.ReviewNote, By, ct);
        return Ok(ApiResponse.Ok("Suggestion rejected."));
    }

    [HttpPost("{id:int}/duplicate")]
    public async Task<IActionResult> Duplicate(int id, [FromBody] DuplicateSuggestionRequest request, CancellationToken ct)
    {
        await _suggestions.MarkDuplicateAsync(id, request.ExistingCatalogProductId, By, ct);
        return Ok(ApiResponse.Ok("Marked as duplicate."));
    }

    [HttpPost("{id:int}/ignore")]
    public async Task<IActionResult> Ignore(int id, CancellationToken ct)
    {
        await _suggestions.IgnoreAsync(id, By, ct);
        return Ok(ApiResponse.Ok("Suggestion ignored."));
    }

    [HttpPost("bulk-approve")]
    public async Task<IActionResult> BulkApprove([FromBody] BulkSuggestionRequest request, CancellationToken ct) =>
        Ok(ApiResponse<BulkSuggestionResult>.Ok(await _suggestions.BulkApproveAsync(request.SuggestionIds, request.CatalogCategoryId, By, ct)));

    [HttpPost("bulk-reject")]
    public async Task<IActionResult> BulkReject([FromBody] BulkSuggestionRequest request, CancellationToken ct) =>
        Ok(ApiResponse<BulkSuggestionResult>.Ok(await _suggestions.BulkRejectAsync(request.SuggestionIds, request.Reason, By, ct)));
}

/// <summary>A51 — an organization browsing and copying from the catalog. The organization comes from the signed-in user.</summary>
[ApiController]
[Route("api/product-catalog")]
[RequiresFeature("MODULE_INVENTORY")]
public sealed class ProductCatalogController : ControllerBase
{
    private readonly ITenantCatalogService _catalog;

    public ProductCatalogController(ITenantCatalogService catalog) => _catalog = catalog;

    [HttpGet("categories")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> Categories(CancellationToken ct) =>
        Ok(ApiResponse<List<TenantCatalogCategoryDto>>.Ok(await _catalog.GetCategoriesAsync(ct)));

    [HttpGet("industries")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> Industries(CancellationToken ct) =>
        Ok(ApiResponse<CatalogIndustriesDto>.Ok(await _catalog.GetIndustriesAsync(ct)));

    [HttpGet("categories/{id:int}/products")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> Preview(int id, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 100,
        CancellationToken ct = default) =>
        Ok(ApiResponse<CatalogPreviewPage>.Ok(await _catalog.PreviewAsync(id, search, page, pageSize, ct)));

    [HttpGet("find")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> Find([FromQuery] string? search, CancellationToken ct) =>
        Ok(ApiResponse<List<CatalogFindResult>>.Ok(await _catalog.FindAsync(search, ct)));

    [HttpGet("categories/{id:int}/status")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> Status(int id, CancellationToken ct) =>
        Ok(ApiResponse<CategoryImportStatus>.Ok(await _catalog.GetStatusAsync(id, ct)));

    [HttpPost("import")]
    [RequirePermission(PermissionCodes.STOCK_MANAGE)]
    public async Task<IActionResult> Import([FromBody] ImportCatalogRequest request, CancellationToken ct) =>
        Result(await _catalog.ImportAsync(request.CatalogCategoryId, request.CatalogProductIds, User.GetUserId(), CatalogUser.Name(User), ct));

    [HttpPost("import-all/{categoryId:int}")]
    [RequirePermission(PermissionCodes.STOCK_MANAGE)]
    public async Task<IActionResult> ImportAll(int categoryId, CancellationToken ct) =>
        Result(await _catalog.ImportAsync(categoryId, null, User.GetUserId(), CatalogUser.Name(User), ct));

    [HttpGet("import-history")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> History(CancellationToken ct) =>
        Ok(ApiResponse<List<ImportHistoryDto>>.Ok(await _catalog.GetHistoryAsync(ct)));

    [HttpGet("settings")]
    [RequirePermission(PermissionCodes.INVENTORY_VIEW)]
    public async Task<IActionResult> Settings(CancellationToken ct) =>
        Ok(ApiResponse<CatalogSettingsDto>.Ok(await _catalog.GetSettingsAsync(ct)));

    /// <summary>D-4 — sharing new products with the catalog is an organization administrator's choice.</summary>
    [HttpPut("settings")]
    [RequirePermission(PermissionCodes.SETUP_WIZARD_RUN)]
    public async Task<IActionResult> SaveSettings([FromBody] CatalogSettingsDto request, CancellationToken ct) =>
        Ok(ApiResponse<CatalogSettingsDto>.Ok(await _catalog.SaveSettingsAsync(request.ShareSuggestions, CatalogUser.Name(User), ct), "Setting saved."));

    private IActionResult Result(CatalogImportResult result) =>
        Ok(ApiResponse<CatalogImportResult>.Ok(result, $"{result.Imported} imported, {result.Skipped} skipped."));
}
