# SMS — Functional Specification Document

## Addendum 51: Product Catalog & Template Engine

| Property | Value |
|---|---|
| Document ID | SMS-FSD-ADD-051 |
| Version | 1.1 |
| Date | 2026-12-08 |
| Status | Draft |
| Depends On | A37 (Module Registry), A50 (Tenant Onboarding — Setup Defaults, Industry Templates) |
| Estimated Effort | 25 days (5 weeks) |

---

## 1. Purpose & Scope

### 1.1 Problem

When a new tenant selects a category (e.g., "Office Furniture" or "Raw Materials — Steel"), they get an empty product list. They must manually create every product — name, code, UoM, price, barcode — one by one. For a trading company with 500+ SKUs, this takes days.

Meanwhile, tenants across SMS are creating similar products in similar categories. A steel trader in Lahore and a steel trader in Dubai both create "MS Round Bar 12mm", "GI Pipe 1 inch", "MS Plate 4mm" — the same products with different prices. This knowledge is lost because each tenant starts from scratch.

### 1.2 Solution

Build a **Product Catalog & Template Engine** that:

1. **Super Admin maintains a master product catalog** organized by industry and category
2. **When a tenant selects a category**, the system asks: "Want to import standard products for this category?" — one click imports them
3. **Tenants add custom products** as they always do — these are their own data
4. **Custom products are surfaced to the Super Admin** as suggestions — the Super Admin reviews and adds the best ones to the master catalog
5. **Existing tenants can import at any time** — not just during setup
6. **Imported products are a starting point** — the tenant customizes names, prices, codes, and adds their own

### 1.3 Actors

| Actor | What They Do |
|---|---|
| **Super Admin** | Maintains the master product catalog. Reviews tenant-suggested products. Approves or rejects suggestions into the master catalog. |
| **Org Admin / User** | Imports products from the catalog into their org. Adds custom products. Can suggest products back to the catalog. |

### 1.4 Design Principles

| # | Principle |
|---|---|
| DP-1 | **Master catalog has NO OrgId.** It is a system-wide reference, like SetupDefaults. |
| DP-2 | **Imported products become the tenant's own data.** Once imported, the tenant owns them — full edit, delete, re-price. No sync back. |
| DP-3 | **Import is optional and on-demand.** Never forced. Tenant can import during setup, later from settings, or never. |
| DP-4 | **Suggestions are one-way.** Tenant products are suggested TO the catalog. The Super Admin decides whether to add them. The tenant's product is never modified. |
| DP-5 | **Category-driven.** Products are organized by category in the catalog. Import is per-category, not all-or-nothing. |
| DP-6 | **Idempotent import.** Importing the same category twice never creates duplicate products. The system checks by catalog reference. |

---

## 2. Architecture Overview

```
┌─────────────────────────────────────────────────────────────────────────┐
│                         SUPER ADMIN LAYER                               │
│                                                                         │
│  Master Product Catalog (NO OrgId)                                      │
│  ┌────────────────────────────────────────────────────────────────────┐ │
│  │  core.CatalogProducts                                              │ │
│  │  Organized by: IndustryCode + CategoryCode                         │ │
│  │                                                                    │ │
│  │  Office Furniture (TRADING)                                        │ │
│  │    ├── Executive Table 4x2.5 ft                                    │ │
│  │    ├── Office Chair — Mesh Back                                    │ │
│  │    ├── Computer Desk — L-Shape                                     │ │
│  │    └── Filing Cabinet — 4 Drawer                                   │ │
│  │                                                                    │ │
│  │  Raw Materials — Steel (TRADING)                                   │ │
│  │    ├── MS Round Bar 12mm                                           │ │
│  │    ├── GI Pipe 1 inch                                              │ │
│  │    ├── MS Plate 4mm                                                │ │
│  │    └── MS Angle 2x2 inch                                          │ │
│  └────────────────────────────────────────────────────────────────────┘ │
│                                                                         │
│  Suggestion Inbox (from tenants)                                        │
│  ┌────────────────────────────────────────────────────────────────────┐ │
│  │  "Northwind added 'Standing Desk — Electric' in Office Furniture"  │ │
│  │  "StarTrading added 'MS Flat Bar 25mm' in Steel"                   │ │
│  │  [Approve to Catalog]  [Reject]  [Ignore]                          │ │
│  └────────────────────────────────────────────────────────────────────┘ │
└──────────────────────────────────┬──────────────────────────────────────┘
                                   │
                        Import (copy into tenant)
                                   │
                                   ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                          TENANT LAYER                                   │
│                                                                         │
│  Tenant selects category "Office Furniture"                             │
│  ┌────────────────────────────────────────────────────────────────────┐ │
│  │  "4 standard products available for this category.                 │ │
│  │   Import them into your product list?"                             │ │
│  │                                                                    │ │
│  │   [✓] Executive Table 4x2.5 ft          PCS    $250               │ │
│  │   [✓] Office Chair — Mesh Back           PCS    $180               │ │
│  │   [ ] Computer Desk — L-Shape            PCS    $320               │ │
│  │   [✓] Filing Cabinet — 4 Drawer          PCS    $150               │ │
│  │                                                                    │ │
│  │   [Import Selected (3)]   [Skip — I'll add my own]                 │ │
│  └────────────────────────────────────────────────────────────────────┘ │
│                                                                         │
│  After import: tenant sees 3 products in their list                     │
│  They can rename, re-price, change UoM, add more products              │
│  New products they add are suggested to the catalog automatically       │
└─────────────────────────────────────────────────────────────────────────┘
```

### 2.1 Data Flow

```
Super Admin creates catalog products
        │
        ▼
Tenant picks category → system shows available catalog products
        │
        ▼
Tenant selects which to import → system COPIES into tenant's inventory.Products
        │                        (with CatalogProductId reference for idempotency)
        ▼
Tenant uses products normally (edit, price, sell, buy)
        │
        ▼
Tenant creates NEW products (not from catalog)
        │
        ▼
System creates a CatalogSuggestion record (auto, in background)
        │
        ▼
Super Admin reviews suggestions → Approve (add to catalog) or Reject
```

---

## 3. Data Dictionary

### 3.1 CatalogCategory

Maps catalog products to industries and product categories. This links the master catalog to the existing `inventory.ProductCategories` structure.

```sql
CREATE TABLE core.CatalogCategories
(
    Id                  INT IDENTITY(1,1) PRIMARY KEY,
    IndustryCode        NVARCHAR(30) NOT NULL,           -- 'TRADING', 'MANUFACTURING'
    CategoryCode        NVARCHAR(30) NOT NULL,           -- matches ProductCategories.Code
    CategoryName        NVARCHAR(100) NOT NULL,           -- 'Office Furniture'
    ParentCategoryCode  NVARCHAR(30) NULL,                -- for sub-categories
    Description         NVARCHAR(200) NULL,
    IconName            NVARCHAR(50) NULL,
    ProductCount        INT NOT NULL DEFAULT 0,           -- denormalized count
    IsActive            BIT NOT NULL DEFAULT 1,
    SortOrder           INT NOT NULL DEFAULT 0,
    
    CreatedAt           DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CreatedBy           NVARCHAR(100) NOT NULL,
    ModifiedAt          DATETIME2 NULL,
    
    CONSTRAINT UQ_CC_IndustryCategory UNIQUE (IndustryCode, CategoryCode),
    INDEX IX_CC_Industry (IndustryCode)
);
```

### 3.2 CatalogProduct (Master — No OrgId)

```sql
CREATE TABLE core.CatalogProducts
(
    Id                  INT IDENTITY(1,1) PRIMARY KEY,
    Uuid                UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(),
    CatalogCategoryId   INT NOT NULL REFERENCES core.CatalogCategories(Id),
    
    -- Product identity
    Code                NVARCHAR(30) NOT NULL,            -- template code: 'OFT-001'
    Name                NVARCHAR(200) NOT NULL,           -- 'Executive Table 4x2.5 ft'
    Description         NVARCHAR(500) NULL,
    
    -- Defaults (tenant can override on import)
    DefaultUoMCode      NVARCHAR(10) NOT NULL,            -- 'PCS', 'KG', 'MTR'
    DefaultSalePrice    DECIMAL(18,2) NULL,               -- suggested retail price
    DefaultCostPrice    DECIMAL(18,2) NULL,               -- suggested cost
    DefaultTaxCode      NVARCHAR(10) NULL,                -- 'GST18'
    DefaultBarcode      NVARCHAR(50) NULL,
    
    -- Classification
    Brand               NVARCHAR(100) NULL,
    Manufacturer        NVARCHAR(100) NULL,
    Tags                NVARCHAR(500) NULL,               -- comma-separated tags
    
    -- Stock defaults
    DefaultMinStock     INT NULL,
    DefaultReorderQty   INT NULL,
    
    -- Tracking
    ImportCount         INT NOT NULL DEFAULT 0,           -- how many tenants imported this
    
    -- Source (if added from a tenant suggestion)
    SourceSuggestionId  INT NULL,                         -- FK to CatalogSuggestions
    SourceTenantName    NVARCHAR(100) NULL,               -- "Originally from Northwind"
    
    -- Status
    Status              NVARCHAR(20) NOT NULL DEFAULT 'Active',
    IsActive            BIT NOT NULL DEFAULT 1,
    
    CreatedAt           DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CreatedBy           NVARCHAR(100) NOT NULL,
    ModifiedAt          DATETIME2 NULL,
    ModifiedBy          NVARCHAR(100) NULL,
    
    CONSTRAINT UQ_CP_Uuid UNIQUE (Uuid),
    CONSTRAINT UQ_CP_CategoryCode UNIQUE (CatalogCategoryId, Code),
    CONSTRAINT CK_CP_Status CHECK (Status IN ('Active', 'Draft', 'Deprecated')),
    
    INDEX IX_CP_Category (CatalogCategoryId),
    INDEX IX_CP_Name (Name)
);
```

### 3.3 CatalogProductImport (Tracks what was imported per tenant)

```sql
CREATE TABLE core.CatalogProductImports
(
    Id                  INT IDENTITY(1,1) PRIMARY KEY,
    OrgId               UNIQUEIDENTIFIER NOT NULL,
    CatalogProductId    INT NOT NULL REFERENCES core.CatalogProducts(Id),
    TenantProductId     INT NOT NULL,                     -- FK to inventory.Products (the tenant's copy)
    ImportedAt          DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    ImportedBy          NVARCHAR(100) NOT NULL,
    
    -- Idempotency: one import per catalog product per org
    CONSTRAINT UQ_CPI_OrgCatalog UNIQUE (OrgId, CatalogProductId),
    
    INDEX IX_CPI_Org (OrgId),
    INDEX IX_CPI_CatalogProduct (CatalogProductId)
);
```

### 3.4 CatalogSuggestion (Tenant products suggested to catalog)

```sql
CREATE TABLE core.CatalogSuggestions
(
    Id                  INT IDENTITY(1,1) PRIMARY KEY,
    
    -- Source: which tenant's product
    SourceOrgId         UNIQUEIDENTIFIER NOT NULL,
    SourceOrgName       NVARCHAR(200) NOT NULL,           -- denormalized for Super Admin display
    SourceProductId     INT NOT NULL,                      -- FK to inventory.Products in that org
    
    -- Product snapshot (copied from tenant's product at suggestion time)
    ProductName         NVARCHAR(200) NOT NULL,
    ProductCode         NVARCHAR(30) NULL,
    ProductDescription  NVARCHAR(500) NULL,
    CategoryCode        NVARCHAR(30) NOT NULL,
    UoMCode             NVARCHAR(10) NOT NULL,
    SalePrice           DECIMAL(18,2) NULL,
    CostPrice           DECIMAL(18,2) NULL,
    TaxCode             NVARCHAR(10) NULL,
    Barcode             NVARCHAR(50) NULL,
    
    -- Suggested into which catalog category
    SuggestedCatalogCategoryId INT NULL,                   -- NULL = needs Super Admin to assign
    
    -- Review workflow
    Status              NVARCHAR(20) NOT NULL DEFAULT 'Pending',
    ReviewedAt          DATETIME2 NULL,
    ReviewedBy          NVARCHAR(100) NULL,
    ReviewNote          NVARCHAR(500) NULL,
    
    -- If approved, link to the created catalog product
    ApprovedCatalogProductId INT NULL REFERENCES core.CatalogProducts(Id),
    
    CreatedAt           DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    
    CONSTRAINT CK_CS_Status CHECK (Status IN 
        ('Pending', 'Approved', 'Rejected', 'Duplicate', 'Ignored')),
    
    INDEX IX_CS_Status (Status, CreatedAt DESC),
    INDEX IX_CS_Category (CategoryCode),
    INDEX IX_CS_SourceOrg (SourceOrgId)
);
```

### 3.5 Tenant Product Table Extension

```sql
-- Add to existing inventory.Products table
ALTER TABLE inventory.Products ADD
    CatalogProductId    INT NULL,                          -- FK reference to catalog (NULL = custom product)
    IsCatalogImport     BIT NOT NULL DEFAULT 0,           -- true = imported from catalog
    SuggestedToCatalog  BIT NOT NULL DEFAULT 0,           -- true = already suggested
    SuggestedAt         DATETIME2 NULL;
```

---

## 4. Service Interfaces

### 4.1 ICatalogService (Super Admin)

```csharp
namespace SMS.Core.Services;

public interface ICatalogService
{
    // ─── Categories ───
    Task<List<CatalogCategoryDto>> ListCategoriesAsync(string industryCode = null);
    Task<CatalogCategoryDto> CreateCategoryAsync(CreateCatalogCategoryRequest request, string createdBy);
    Task<CatalogCategoryDto> UpdateCategoryAsync(int id, UpdateCatalogCategoryRequest request, string updatedBy);
    Task DeleteCategoryAsync(int id);
    
    // ─── Products ───
    Task<PagedResult<CatalogProductDto>> ListProductsAsync(
        int? categoryId = null, string search = null, int page = 1, int pageSize = 50);
    Task<CatalogProductDto> GetProductAsync(int id);
    Task<CatalogProductDto> CreateProductAsync(CreateCatalogProductRequest request, string createdBy);
    Task<CatalogProductDto> UpdateProductAsync(int id, UpdateCatalogProductRequest request, string updatedBy);
    Task DeleteProductAsync(int id);
    Task<int> BulkCreateProductsAsync(List<CreateCatalogProductRequest> products, string createdBy);
    
    // ─── Import/Export ───
    Task<byte[]> ExportCategoryProductsAsync(int categoryId);  // Excel download
    Task<int> ImportFromExcelAsync(int categoryId, Stream fileStream, string importedBy);
    
    // ─── Stats ───
    Task<CatalogStatsDto> GetStatsAsync();
}

public record CatalogProductDto
{
    public int Id { get; init; }
    public Guid Uuid { get; init; }
    public string Code { get; init; }
    public string Name { get; init; }
    public string Description { get; init; }
    public string CategoryName { get; init; }
    public string IndustryCode { get; init; }
    public string DefaultUoMCode { get; init; }
    public decimal? DefaultSalePrice { get; init; }
    public decimal? DefaultCostPrice { get; init; }
    public string DefaultTaxCode { get; init; }
    public string Brand { get; init; }
    public string Tags { get; init; }
    public int ImportCount { get; init; }         // how many tenants use this
    public string SourceTenantName { get; init; }  // if from a suggestion
    public string Status { get; init; }
}

public record CatalogStatsDto
{
    public int TotalCategories { get; init; }
    public int TotalProducts { get; init; }
    public int TotalImports { get; init; }         // across all tenants
    public int PendingSuggestions { get; init; }
    public List<CategoryStatDto> TopCategories { get; init; }
}
```

### 4.2 ICatalogSuggestionService (Super Admin)

```csharp
public interface ICatalogSuggestionService
{
    // List suggestions for review
    Task<PagedResult<CatalogSuggestionDto>> ListSuggestionsAsync(
        string status = "Pending", string categoryCode = null, 
        int page = 1, int pageSize = 50);
    
    // Review actions
    Task<CatalogProductDto> ApproveSuggestionAsync(
        int suggestionId, int catalogCategoryId, string reviewedBy, string reviewNote = null);
    
    Task RejectSuggestionAsync(
        int suggestionId, string reviewedBy, string reviewNote);
    
    Task MarkDuplicateAsync(
        int suggestionId, int existingCatalogProductId, string reviewedBy);
    
    Task IgnoreSuggestionAsync(int suggestionId, string reviewedBy);
    
    // Bulk actions
    Task<int> BulkApproveAsync(List<int> suggestionIds, int catalogCategoryId, string reviewedBy);
    Task<int> BulkRejectAsync(List<int> suggestionIds, string reviewedBy, string reason);
    
    // Stats
    Task<SuggestionStatsDto> GetStatsAsync();
}

public record CatalogSuggestionDto
{
    public int Id { get; init; }
    public string SourceOrgName { get; init; }
    public string ProductName { get; init; }
    public string ProductCode { get; init; }
    public string CategoryCode { get; init; }
    public string UoMCode { get; init; }
    public decimal? SalePrice { get; init; }
    public string Status { get; init; }
    public DateTime CreatedAt { get; init; }
    
    // Does a similar product already exist in catalog?
    public bool HasPotentialDuplicate { get; init; }
    public string DuplicateMatchName { get; init; }
    public int? DuplicateMatchId { get; init; }
}

public record SuggestionStatsDto
{
    public int Pending { get; init; }
    public int ApprovedThisMonth { get; init; }
    public int RejectedThisMonth { get; init; }
    public List<OrgSuggestionCount> TopContributors { get; init; }
}
```

### 4.3 ITenantCatalogImportService (Org Admin / User)

```csharp
public interface ITenantCatalogImportService
{
    // Browse the catalog (what's available for my industry)
    Task<List<CatalogCategoryDto>> GetAvailableCategoriesAsync(Guid orgId);
    
    // Preview products in a category before importing
    Task<List<CatalogProductPreviewDto>> PreviewCategoryProductsAsync(
        Guid orgId, int catalogCategoryId);
    
    // Import selected products from a category
    Task<ImportResult> ImportProductsAsync(
        Guid orgId, int catalogCategoryId, 
        List<int> catalogProductIds,  // which ones to import (or null = all)
        string importedBy);
    
    // Import ALL products for a category (one-click)
    Task<ImportResult> ImportAllForCategoryAsync(
        Guid orgId, int catalogCategoryId, string importedBy);
    
    // Check what's already imported for a category
    Task<CategoryImportStatus> GetCategoryImportStatusAsync(
        Guid orgId, int catalogCategoryId);
    
    // Get import history
    Task<List<ImportHistoryDto>> GetImportHistoryAsync(Guid orgId);
}

public record CatalogProductPreviewDto
{
    public int CatalogProductId { get; init; }
    public string Code { get; init; }
    public string Name { get; init; }
    public string Description { get; init; }
    public string UoMCode { get; init; }
    public decimal? SuggestedSalePrice { get; init; }
    public decimal? SuggestedCostPrice { get; init; }
    public string TaxCode { get; init; }
    public bool AlreadyImported { get; init; }     // grayed out if already imported
    public int? TenantProductId { get; init; }      // null if not imported yet
}

public record ImportResult
{
    public int TotalSelected { get; init; }
    public int Imported { get; init; }
    public int Skipped { get; init; }              // already imported (idempotent)
    public List<string> ImportedProductNames { get; init; }
}

public record CategoryImportStatus
{
    public int TotalInCatalog { get; init; }
    public int AlreadyImported { get; init; }
    public int Available { get; init; }             // not yet imported
}
```

### 4.4 ICatalogSuggestionAutoService (Background)

```csharp
public interface ICatalogSuggestionAutoService
{
    // Called automatically when a tenant creates a NEW product (not from catalog import)
    // Runs in background via event handler — tenant never sees this
    Task SuggestProductAsync(Guid orgId, int productId);
    
    // Duplicate detection: check if a similar product exists in the catalog
    Task<DuplicateCheckResult> CheckDuplicateAsync(string productName, string categoryCode);
}

public record DuplicateCheckResult
{
    public bool HasMatch { get; init; }
    public int? MatchingCatalogProductId { get; init; }
    public string MatchingProductName { get; init; }
    public double MatchConfidence { get; init; }   // 0.0 to 1.0
}
```

---

## 5. Import Logic (Detailed)

### 5.1 How Products Are Copied to the Tenant

```csharp
public async Task<ImportResult> ImportProductsAsync(
    Guid orgId, int catalogCategoryId,
    List<int> catalogProductIds, string importedBy)
{
    var result = new ImportResult();
    var catalogProducts = await _catalogRepo.GetProductsAsync(
        catalogCategoryId, catalogProductIds);
    
    // Resolve the tenant's matching category
    var catalogCategory = await _catalogCategoryRepo.GetAsync(catalogCategoryId);
    var tenantCategory = await _tenantCategoryRepo.GetByCodeAsync(
        orgId, catalogCategory.CategoryCode);
    
    // If tenant doesn't have this category yet, create it
    if (tenantCategory == null)
    {
        tenantCategory = await _tenantCategoryRepo.CreateAsync(new ProductCategory
        {
            OrgId = orgId,
            Code = catalogCategory.CategoryCode,
            Name = catalogCategory.CategoryName,
            IsActive = true,
            IsSeeded = true
        });
    }
    
    foreach (var cp in catalogProducts)
    {
        // Idempotency check: already imported?
        var alreadyImported = await _importRepo.ExistsAsync(orgId, cp.Id);
        if (alreadyImported)
        {
            result.Skipped++;
            continue;
        }
        
        // Create a NEW product in the tenant's inventory
        var tenantProduct = new Product
        {
            OrgId = orgId,
            Code = GenerateTenantProductCode(orgId, cp.Code),
            Name = cp.Name,
            Description = cp.Description,
            CategoryId = tenantCategory.Id,
            UoMCode = cp.DefaultUoMCode,
            SalePrice = cp.DefaultSalePrice ?? 0,
            CostPrice = cp.DefaultCostPrice ?? 0,
            TaxCode = cp.DefaultTaxCode,
            Barcode = null,                     // tenant enters their own barcode
            MinStockLevel = cp.DefaultMinStock ?? 0,
            ReorderQty = cp.DefaultReorderQty ?? 0,
            Brand = cp.Brand,
            IsActive = true,
            
            // Catalog reference
            CatalogProductId = cp.Id,
            IsCatalogImport = true
        };
        
        var created = await _productRepo.CreateAsync(tenantProduct);
        
        // Record the import for idempotency
        await _importRepo.CreateAsync(new CatalogProductImport
        {
            OrgId = orgId,
            CatalogProductId = cp.Id,
            TenantProductId = created.Id,
            ImportedAt = DateTime.UtcNow,
            ImportedBy = importedBy
        });
        
        // Increment the catalog product's import count
        await _catalogRepo.IncrementImportCountAsync(cp.Id);
        
        result.Imported++;
        result.ImportedProductNames.Add(cp.Name);
    }
    
    result.TotalSelected = catalogProducts.Count;
    return result;
}
```

### 5.2 How Suggestions Are Auto-Created

When a tenant creates a product that is NOT from the catalog (`IsCatalogImport = false`), an event handler creates a suggestion automatically:

```csharp
// Event handler — runs in background, tenant never sees this
public class ProductCreatedEventHandler : IEventHandler<ProductCreatedEvent>
{
    public async Task HandleAsync(ProductCreatedEvent e)
    {
        var product = await _productRepo.GetAsync(e.OrgId, e.ProductId);
        
        // Skip if it's a catalog import (already in catalog)
        if (product.IsCatalogImport) return;
        
        // Skip if already suggested
        if (product.SuggestedToCatalog) return;
        
        // Skip demo data
        if (product.IsDemo) return;
        
        // Duplicate check against catalog
        var dupCheck = await _dupService.CheckDuplicateAsync(
            product.Name, product.Category?.Code);
        
        // Create suggestion
        var org = await _orgRepo.GetAsync(e.OrgId);
        
        await _suggestionRepo.CreateAsync(new CatalogSuggestion
        {
            SourceOrgId = e.OrgId,
            SourceOrgName = org.Name,
            SourceProductId = e.ProductId,
            ProductName = product.Name,
            ProductCode = product.Code,
            ProductDescription = product.Description,
            CategoryCode = product.Category?.Code,
            UoMCode = product.UoMCode,
            SalePrice = product.SalePrice,
            CostPrice = product.CostPrice,
            TaxCode = product.TaxCode,
            Barcode = product.Barcode,
            Status = dupCheck.HasMatch ? "Duplicate" : "Pending"
        });
        
        // Mark tenant product as suggested
        product.SuggestedToCatalog = true;
        product.SuggestedAt = DateTime.UtcNow;
        await _productRepo.UpdateAsync(product);
    }
}
```

### 5.3 How Super Admin Approves a Suggestion

```csharp
public async Task<CatalogProductDto> ApproveSuggestionAsync(
    int suggestionId, int catalogCategoryId, string reviewedBy, string reviewNote)
{
    var suggestion = await _suggestionRepo.GetAsync(suggestionId);
    
    // Create a new catalog product from the suggestion
    var catalogProduct = new CatalogProduct
    {
        CatalogCategoryId = catalogCategoryId,
        Code = GenerateCatalogCode(catalogCategoryId),
        Name = suggestion.ProductName,
        Description = suggestion.ProductDescription,
        DefaultUoMCode = suggestion.UoMCode,
        DefaultSalePrice = suggestion.SalePrice,
        DefaultCostPrice = suggestion.CostPrice,
        DefaultTaxCode = suggestion.TaxCode,
        DefaultBarcode = suggestion.Barcode,
        SourceSuggestionId = suggestionId,
        SourceTenantName = suggestion.SourceOrgName,
        Status = "Active",
        IsActive = true,
        CreatedBy = reviewedBy
    };
    
    var created = await _catalogRepo.CreateAsync(catalogProduct);
    
    // Update suggestion status
    suggestion.Status = "Approved";
    suggestion.ReviewedAt = DateTime.UtcNow;
    suggestion.ReviewedBy = reviewedBy;
    suggestion.ReviewNote = reviewNote;
    suggestion.ApprovedCatalogProductId = created.Id;
    await _suggestionRepo.UpdateAsync(suggestion);
    
    // Update category product count
    await _catalogCategoryRepo.UpdateProductCountAsync(catalogCategoryId);
    
    return _mapper.Map(created);
}
```

---

## 6. Integration with A50 Setup Wizard

### 6.1 During Tenant Creation (A50 Step — After Category Seeding)

When a new tenant completes the Setup Wizard (A50) and categories are seeded:

```
Setup Wizard Step 3: Categories seeded (from A50 industry template)
        ↓
NEW Step (A51): "Import standard products?"
        ↓
System shows categories that have catalog products available:
  ┌─────────────────────────────────────────────────────────┐
  │  Standard Products Available                            │
  │                                                         │
  │  We have ready-made product lists for your categories.  │
  │  Select which ones to import:                           │
  │                                                         │
  │  [✓] Office Furniture (12 products)     [Preview]       │
  │  [✓] Raw Materials — Steel (25 products) [Preview]      │
  │  [ ] Packaging (8 products)              [Preview]      │
  │  [ ] Trading Goods (15 products)         [Preview]      │
  │                                                         │
  │  [Import Selected]   [Skip — I'll add my own]           │
  └─────────────────────────────────────────────────────────┘
```

### 6.2 For Existing Tenants (On-Demand)

Existing tenants can import at any time from:

```
Inventory → Products → [Import from Catalog]
        ↓
Shows the same category browser + product selector
```

---

## 7. API Endpoints

### 7.1 Super Admin — Catalog Management

| # | Method | Route | Description |
|---|---|---|---|
| 1 | GET | `/api/v1/admin/catalog/categories` | List all catalog categories |
| 2 | POST | `/api/v1/admin/catalog/categories` | Create category |
| 3 | PUT | `/api/v1/admin/catalog/categories/{id}` | Update category |
| 4 | DELETE | `/api/v1/admin/catalog/categories/{id}` | Delete category (if no products) |
| 5 | GET | `/api/v1/admin/catalog/products` | List products (with filters) |
| 6 | GET | `/api/v1/admin/catalog/products/{id}` | Get product detail |
| 7 | POST | `/api/v1/admin/catalog/products` | Create product |
| 8 | PUT | `/api/v1/admin/catalog/products/{id}` | Update product |
| 9 | DELETE | `/api/v1/admin/catalog/products/{id}` | Delete product |
| 10 | POST | `/api/v1/admin/catalog/products/bulk` | Bulk create products |
| 11 | GET | `/api/v1/admin/catalog/products/export?categoryId={id}` | Export category to Excel |
| 12 | POST | `/api/v1/admin/catalog/products/import` | Import from Excel |
| 13 | GET | `/api/v1/admin/catalog/stats` | Catalog statistics |

### 7.2 Super Admin — Suggestion Review

| # | Method | Route | Description |
|---|---|---|---|
| 14 | GET | `/api/v1/admin/catalog/suggestions` | List suggestions (filtered by status) |
| 15 | POST | `/api/v1/admin/catalog/suggestions/{id}/approve` | Approve → add to catalog |
| 16 | POST | `/api/v1/admin/catalog/suggestions/{id}/reject` | Reject with reason |
| 17 | POST | `/api/v1/admin/catalog/suggestions/{id}/duplicate` | Mark as duplicate |
| 18 | POST | `/api/v1/admin/catalog/suggestions/{id}/ignore` | Ignore |
| 19 | POST | `/api/v1/admin/catalog/suggestions/bulk-approve` | Bulk approve |
| 20 | POST | `/api/v1/admin/catalog/suggestions/bulk-reject` | Bulk reject |
| 21 | GET | `/api/v1/admin/catalog/suggestions/stats` | Suggestion stats |

### 7.3 Tenant — Catalog Import

| # | Method | Route | Description |
|---|---|---|---|
| 22 | GET | `/api/v1/catalog/categories` | Browse available categories (for my industry) |
| 23 | GET | `/api/v1/catalog/categories/{id}/products` | Preview products before import |
| 24 | GET | `/api/v1/catalog/categories/{id}/status` | Import status (how many imported vs available) |
| 25 | POST | `/api/v1/catalog/import` | Import selected products from a category |
| 26 | POST | `/api/v1/catalog/import-all/{categoryId}` | Import all products for a category |
| 27 | GET | `/api/v1/catalog/import-history` | Import history for this org |

**Total: 27 API endpoints**

---

## 8. UI Screens

### 8.1 Super Admin Screens

| # | Screen | Description |
|---|---|---|
| 1 | **Catalog Dashboard** | Stats tiles (categories, products, imports, pending suggestions) + recent activity |
| 2 | **Category Manager** | CRUD table of catalog categories, filtered by industry |
| 3 | **Product Manager** | Product list by category, search, add/edit/delete, bulk import from Excel |
| 4 | **Product Form** | Add/edit a catalog product: name, code, UoM, prices, tax, brand, tags |
| 5 | **Suggestion Inbox** | List of pending suggestions with Approve/Reject/Duplicate actions, duplicate match indicator |
| 6 | **Suggestion Detail** | Full view of suggestion: product details, source tenant, duplicate matches |

### 8.2 Tenant Screens

| # | Screen | Description |
|---|---|---|
| 7 | **Catalog Browser** | Browse categories with product counts, "Import" button per category |
| 8 | **Product Import Selector** | Checkbox list of products in a category, preview details, "Import Selected" / "Import All" |
| 9 | **Import History** | List of past imports: date, category, products imported |

### 8.3 Existing Screen Modifications

| Screen | Modification |
|---|---|
| Products List | Add "Import from Catalog" button in toolbar |
| Products List | Show small "Catalog" badge on imported products |
| Setup Wizard (A50) | Add optional Step after categories: "Import standard products?" |

---

## 9. Business Rules

| ID | Rule |
|---|---|
| BR-51-001 | Catalog products have NO OrgId — they are system-wide master data |
| BR-51-002 | Imported products become the tenant's own data with full edit/delete rights |
| BR-51-003 | Import is idempotent — same catalog product imported twice per org creates only one tenant product |
| BR-51-004 | Tenant product codes are auto-generated during import (not copied from catalog) |
| BR-51-005 | Tenant prices may differ from catalog defaults — import copies the default, tenant changes it |
| BR-51-006 | Barcodes are NOT copied on import — tenant enters their own |
| BR-51-007 | Suggestions are created automatically when a tenant adds a non-catalog product |
| BR-51-008 | Suggestion status: Pending → Approved/Rejected/Duplicate/Ignored |
| BR-51-009 | Approved suggestions create a new CatalogProduct and link back to the suggestion |
| BR-51-010 | Rejecting a suggestion does NOT affect the tenant's product |
| BR-51-011 | A tenant cannot see which other tenants use a catalog product |
| BR-51-012 | The catalog is filtered by the tenant's industry — a Trading tenant doesn't see Manufacturing products |
| BR-51-013 | Deleted catalog products are soft-deleted (Status = Deprecated) — existing tenant copies are unaffected |
| BR-51-014 | Duplicate detection uses fuzzy name matching (Levenshtein distance or similar) |
| BR-51-015 | Demo products (IsDemo = 1) are never suggested to the catalog |

---

## 10. Test Scenarios

| ID | Scenario | Expected |
|---|---|---|
| TS-51-001 | Super Admin creates category "Office Furniture" under TRADING | Category created with product count 0 |
| TS-51-002 | Super Admin adds 5 products to "Office Furniture" | Products created, category count = 5 |
| TS-51-003 | Trading tenant browses catalog → sees Trading categories only | Manufacturing categories hidden |
| TS-51-004 | Tenant previews "Office Furniture" → sees 5 products | All 5 shown with names, prices, UoM |
| TS-51-005 | Tenant imports 3 of 5 products | 3 products created in tenant's inventory, ImportCount incremented |
| TS-51-006 | Tenant imports same category again | 3 skipped (idempotent), 2 newly imported |
| TS-51-007 | Tenant edits imported product name and price | Name/price changed, catalog product unaffected |
| TS-51-008 | Tenant deletes imported product | Tenant product deleted, catalog product unaffected |
| TS-51-009 | Tenant creates custom product "Standing Desk" | Product created, suggestion auto-created (Pending) |
| TS-51-010 | Super Admin sees suggestion in inbox | Shows "Standing Desk" from that tenant |
| TS-51-011 | Super Admin approves suggestion | New CatalogProduct created, suggestion linked |
| TS-51-012 | Super Admin rejects suggestion | Suggestion marked Rejected, tenant product unaffected |
| TS-51-013 | Tenant creates product with similar name to existing catalog product | Suggestion auto-marked Duplicate with match |
| TS-51-014 | New tenant (setup wizard) → categories seeded → asked to import products | Import step appears with category list |
| TS-51-015 | Tenant skips import during setup → imports later from Products page | Works the same, all products available |
| TS-51-016 | Super Admin bulk imports 50 products from Excel into a category | 50 products created |
| TS-51-017 | Super Admin exports category to Excel | Downloadable Excel with all products |
| TS-51-018 | Org A cannot see Org B's products or suggestions | Multi-tenant isolation |
| TS-51-019 | Super Admin deprecates a catalog product | Tenant's imported copy unaffected |
| TS-51-020 | Demo product created by tenant → NOT suggested to catalog | SuggestedToCatalog stays false |

---

## 11. Database Migrations

| # | Migration | Description | Phase |
|---|---|---|---|
| M51_001 | CreateCatalogCategories | `core.CatalogCategories` table | P1 |
| M51_002 | CreateCatalogProducts | `core.CatalogProducts` table | P1 |
| M51_003 | CreateCatalogProductImports | `core.CatalogProductImports` table | P1 |
| M51_004 | CreateCatalogSuggestions | `core.CatalogSuggestions` table | P2 |
| M51_005 | AlterProducts | Add CatalogProductId, IsCatalogImport, SuggestedToCatalog to inventory.Products | P1 |
| M51_006 | SeedTradingCatalog | Seed initial products for Trading industry categories | P1 |

---

## 12. Development Phases & Effort

| Phase | Description | Effort |
|---|---|---|
| **P1** | Catalog core: entities, Super Admin CRUD, tenant import, A50 integration | 10 days |
| **P2** | Suggestion engine: auto-suggest, inbox, approve/reject, duplicate detection | 7 days |
| **P3** | UI: Super Admin screens (dashboard, categories, products, suggestions), Tenant screens (browser, selector, history) | 5 days |
| **P4** | Testing, bulk import/export, documentation | 3 days |
| **Total** | | **25 days** |

---

## 13. Appendix A: Initial Catalog — Trading Industry (Pakistan)

Seed these products as the starting catalog for PK + TRADING:

### Office Furniture

| Code | Name | UoM | Sale Price | Cost Price |
|---|---|---|---|---|
| OFT-001 | Executive Table 4x2.5 ft | PCS | 25000 | 18000 |
| OFT-002 | Office Chair — Mesh Back | PCS | 15000 | 10000 |
| OFT-003 | Computer Desk — L-Shape | PCS | 32000 | 22000 |
| OFT-004 | Filing Cabinet — 4 Drawer | PCS | 18000 | 12000 |
| OFT-005 | Bookshelf — 5 Tier | PCS | 12000 | 8000 |
| OFT-006 | Conference Table — 8 Seater | PCS | 45000 | 30000 |
| OFT-007 | Reception Desk | PCS | 35000 | 24000 |
| OFT-008 | Visitor Chair — Cushioned | PCS | 8000 | 5500 |

### Office Supplies

| Code | Name | UoM | Sale Price | Cost Price |
|---|---|---|---|---|
| OFS-001 | A4 Paper Ream (500 sheets) | PCS | 1200 | 900 |
| OFS-002 | Whiteboard Marker Set (4 colors) | PCS | 350 | 220 |
| OFS-003 | Stapler — Heavy Duty | PCS | 800 | 500 |
| OFS-004 | Paper Clip Box (100 pcs) | BOX | 150 | 90 |
| OFS-005 | Printer Toner — Universal | PCS | 4500 | 3200 |

### Electronics

| Code | Name | UoM | Sale Price | Cost Price |
|---|---|---|---|---|
| ELE-001 | LED Monitor 24 inch | PCS | 35000 | 26000 |
| ELE-002 | Wireless Keyboard + Mouse | PCS | 3500 | 2200 |
| ELE-003 | UPS 1000VA | PCS | 12000 | 8500 |
| ELE-004 | Network Switch 8-Port | PCS | 5500 | 3800 |
| ELE-005 | Webcam HD 1080p | PCS | 4000 | 2800 |

---

**End of FSD — Addendum 51**
