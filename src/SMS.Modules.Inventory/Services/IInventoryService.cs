using SMS.Modules.Inventory.Models;
using SMS.Shared.Pagination;

namespace SMS.Modules.Inventory.Services;

public interface IInventoryService
{
    // Categories
    Task<List<CategoryModel>> GetCategoriesAsync();
    Task<CategoryModel?> GetCategoryByIdAsync(int id);
    Task<int> CreateCategoryAsync(CreateCategoryRequest req, int userId);
    Task<bool> UpdateCategoryAsync(int id, UpdateCategoryRequest req);
    Task<CategoryDeleteResult> DeleteCategoryAsync(int id);
    Task<bool> DeactivateCategoryAsync(int id);
    Task<int> CreateSubCategoryAsync(int categoryId, CreateSubCategoryRequest req, int userId);
    Task<bool> UpdateSubCategoryAsync(int subId, UpdateSubCategoryRequest req);
    Task<SubCategoryDeleteResult> DeleteSubCategoryAsync(int subId);
    Task<bool> DeactivateSubCategoryAsync(int subId);
    Task<PaginatedResponse<SubCategoryListDto>> GetSubCategoriesAsync(SubCategoryListFilter filter);

    // Products
    Task<PaginatedResponse<ProductListItemModel>> GetProductsAsync(ProductListFilter filter);
    Task<ProductDetailModel?> GetProductByIdAsync(int id);
    Task<(int id, string sku)> CreateProductAsync(CreateProductRequest req, int userId);
    /// <summary>A51 — catalog copies in one save; the search index and QuickBooks follow in one background job.</summary>
    Task<List<(int id, string sku)>> CreateCatalogProductsAsync(IReadOnlyList<CreateProductRequest> requests, int userId);
    Task<bool> PatchProductAsync(int id, PatchProductRequest req);
    Task<bool> SetManufacturingConfigAsync(int id, ManufacturingConfigRequest req);
    Task<bool> SoftDeleteProductAsync(int id);
    Task<VariantLookupModel?> GetVariantByBarcodeAsync(string barcode);

    // PV-006 — full-text search + admin-triggered full search-index rebuild.
    Task<PaginatedResponse<ProductSearchResultItem>> SearchProductsAsync(ProductSearchFilter filter);
    Task RebuildSearchIndexAsync();

    // PV-007 — variant CRUD on an existing product.
    Task<CreateVariantResult?> CreateVariantAsync(int productId, CreateProductVariantRequest req, int userId);
    Task<bool> UpdateVariantAsync(Guid variantUuid, CreateProductVariantRequest req);
    Task<VariantDeleteResult> DeleteVariantAsync(Guid variantUuid);

    // Warehouses
    Task<List<WarehouseModel>> GetWarehousesAsync();
    Task<WarehouseModel?> GetWarehouseByIdAsync(int id);
    Task<int> CreateWarehouseAsync(CreateWarehouseRequest req, int userId);
    Task<bool> UpdateWarehouseAsync(int id, PatchWarehouseRequest req);
    Task<bool> DeleteWarehouseAsync(int id);

    // Structure
    Task<WarehouseStructureModel> GetWarehouseStructureAsync(int warehouseId);
    Task<int> CreateZoneAsync(int warehouseId, CreateZoneRequest req);
    Task<bool> UpdateZoneAsync(int id, UpdateZoneRequest req);
    Task<StructureDeactivateResult> DeactivateZoneAsync(int id);
    Task<List<RackModel>> GetRacksAsync(int zoneId);
    Task<int> CreateRackAsync(int zoneId, CreateRackRequest req);
    Task<bool> UpdateRackAsync(int id, UpdateRackRequest req);
    Task<StructureDeactivateResult> DeactivateRackAsync(int id);
    Task<List<ShelfModel>> GetShelvesAsync(int rackId);
    Task<int> CreateShelfAsync(int rackId, CreateShelfRequest req);
    Task<bool> UpdateShelfAsync(int id, UpdateShelfRequest req);
    Task<StructureDeactivateResult> DeactivateShelfAsync(int id);
    Task<int> CreateBinAsync(int zoneId, CreateBinRequest req);
    Task<int> CreateStructuredBinAsync(int shelfId, CreateBinRequest req);
    Task<bool> UpdateBinAsync(int id, UpdateBinRequest req);
    Task<StructureDeactivateResult> DeactivateBinAsync(int id);

    // Stock
    Task<PaginatedResponse<StockLevelModel>> GetWarehouseStockAsync(int warehouseId, StockLevelFilter filter);
    Task<List<ProductStockModel>> GetProductStockAsync(int productId);
    Task<List<VariantWarehouseStockModel>> GetVariantStockByWarehouseAsync(Guid variantUuid);
    Task<ProductStockSummaryModel?> GetProductStockSummaryAsync(int productId);
    Task<List<ReorderAlertModel>> GetReorderAlertsAsync();
    Task<bool> MoveBinAsync(int inventoryItemId, int binId);

    // Adjustments
    Task<PaginatedResponse<StockAdjustmentModel>> GetAdjustmentsAsync(AdjustmentListFilter filter);
    Task<StockAdjustmentResult> CreateAdjustmentAsync(CreateAdjustmentRequest req, int userId);
    Task<bool> ApproveAdjustmentAsync(Guid uuid, int reviewerId);
    Task<bool> RejectAdjustmentAsync(Guid uuid, string reason, int reviewerId);

    // Dynamic Attributes
    Task<List<AttributeDefinitionModel>> GetAttributesAsync();
    Task<Guid> CreateAttributeAsync(CreateAttributeDefinitionRequest req);
    Task<bool> UpdateAttributeAsync(Guid uuid, UpdateAttributeDefinitionRequest req);
    Task<AttributeDeleteResult> DeleteAttributeAsync(Guid uuid);
    Task<List<CategoryAttributeModel>> GetCategoryAttributesAsync(int categoryId);
    Task<bool> LinkCategoryAttributeAsync(int categoryId, CreateCategoryAttributeRequest req);
    Task<bool> UnlinkCategoryAttributeAsync(int categoryId, Guid attributeUuid);
    Task<List<CategoryAttributeModel>> SetCategoryAttributesAsync(int categoryId, SetCategoryAttributesRequest req);
    Task<List<VariantAttributeValueModel>> GetVariantAttributeValuesAsync(Guid variantUuid);
    Task<bool> SetVariantAttributeValuesAsync(Guid variantUuid, SetVariantAttributeValuesRequest req);
}
