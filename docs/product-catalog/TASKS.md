# SMS — Task Register & Implementation Checklist

## Addendum 51: Product Catalog & Template Engine

| Property | Value |
|---|---|
| Document ID | SMS-TR-ADD-051 |
| FSD Reference | SMS-FSD-ADD-051 v1.1 |
| Date | 2026-12-08 |
| Phases | 4 (P1–P4) |
| Total Effort | 25 days (5 weeks) |
| Total Tasks | 348 |
| Depends On | A37 (Module Registry), A50 (Tenant Onboarding) |

> **Changed after completion (2026-12-08):** the wizard's optional import step (tasks 129, 278-280, 330-332) was replaced by automatic loading of the industry's products. See DECISIONS.md D-27 to D-32.

---

## Legend

- **Status:** ☐ Not Started · 🔄 In Progress · ✅ Done · ⛔ Blocked · ⏭️ Skipped
- **Priority:** 🔴 Critical · 🟡 Important · 🟢 Normal
- **Type:** 🗄️ Database · 🏗️ Entity/Model · 🔌 Repository · ⚙️ Service · 🌐 API · 🎨 UI · 🧪 Test · 📄 Documentation

---

## Phase P1 — Catalog Core: Entities, Super Admin CRUD, Tenant Import, A50 Integration (10 days)

### P1.1 — Database Migrations (Day 1–2)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 1 | Create migration M51_001: `core.CatalogCategories` table with all columns per DDL | 🗄️ | 🔴 | ✅ | BR-51-001 | No OrgId — system-wide master |
| 2 | Add unique constraint `UQ_CC_IndustryCategory` (IndustryCode, CategoryCode) | 🗄️ | 🔴 | ✅ | | Part of M51_001 |
| 3 | Add index `IX_CC_Industry` on IndustryCode | 🗄️ | 🟢 | ✅ | | Part of M51_001 |
| 4 | Create migration M51_002: `core.CatalogProducts` table with all columns per DDL | 🗄️ | 🔴 | ✅ | BR-51-001 | No OrgId — system-wide master |
| 5 | Add unique constraint `UQ_CP_Uuid` on Uuid column | 🗄️ | 🔴 | ✅ | | Part of M51_002 |
| 6 | Add unique constraint `UQ_CP_CategoryCode` on (CatalogCategoryId, Code) | 🗄️ | 🔴 | ✅ | | Part of M51_002 |
| 7 | Add check constraint `CK_CP_Status` for Status IN ('Active','Draft','Deprecated','Deleted') | 🗄️ | 🔴 | ✅ | | Part of M51_002 |
| 8 | Add FK from CatalogProducts.CatalogCategoryId → CatalogCategories.Id | 🗄️ | 🔴 | ✅ | | Part of M51_002 |
| 9 | Add indexes `IX_CP_Category`, `IX_CP_Name` on CatalogProducts | 🗄️ | 🟢 | ✅ | | Part of M51_002 |
| 10 | Create migration M51_003: `core.CatalogProductImports` table with all columns per DDL | 🗄️ | 🔴 | ✅ | BR-51-003 | Tracks imports per org |
| 11 | Add unique constraint `UQ_CPI_OrgCatalog` on (OrgId, CatalogProductId) | 🗄️ | 🔴 | ✅ | BR-51-003 | Idempotency constraint |
| 12 | Add indexes `IX_CPI_Org`, `IX_CPI_CatalogProduct` on CatalogProductImports | 🗄️ | 🟢 | ✅ | | Part of M51_003 |
| 13 | Create migration M51_005: ALTER TABLE `inventory.Products` — add CatalogProductId (INT NULL) | 🗄️ | 🔴 | ✅ | | Soft reference, NOT FK |
| 14 | Add IsCatalogImport (BIT NOT NULL DEFAULT 0) to inventory.Products | 🗄️ | 🔴 | ✅ | | Part of M51_005 |
| 15 | Add SuggestedToCatalog (BIT NOT NULL DEFAULT 0) to inventory.Products | 🗄️ | 🔴 | ✅ | | Part of M51_005 |
| 16 | Add SuggestedAt (DATETIME2 NULL) to inventory.Products | 🗄️ | 🟢 | ✅ | | Part of M51_005 |
| 17 | Verify all migrations run cleanly on empty and seeded databases | 🗄️ | 🔴 | ✅ | | Smoke test |
| 18 | Verify inventory.Products ALTER does not break existing product queries | 🗄️ | 🔴 | ✅ | | Regression check |

### P1.2 — Seed Data: Initial Trading Catalog (Day 2)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 19 | Create migration M51_006: Seed CatalogCategory "Office Furniture" (TRADING, OFF-FURN) | 🗄️ | 🟡 | ✅ | | Appendix A products |
| 20 | Seed 8 Office Furniture products (OFT-001 through OFT-008) with PKR prices | 🗄️ | 🟡 | ✅ | | As per Appendix A |
| 21 | Create CatalogCategory "Office Supplies" (TRADING, OFF-SUPP) | 🗄️ | 🟡 | ✅ | | |
| 22 | Seed 5 Office Supplies products (OFS-001 through OFS-005) with PKR prices | 🗄️ | 🟡 | ✅ | | |
| 23 | Create CatalogCategory "Electronics" (TRADING, ELEC) | 🗄️ | 🟡 | ✅ | | |
| 24 | Seed 5 Electronics products (ELE-001 through ELE-005) with PKR prices | 🗄️ | 🟡 | ✅ | | |
| 25 | Verify ProductCount is set correctly on each seeded CatalogCategory (8, 5, 5) | 🗄️ | 🟢 | ✅ | | Denormalized count |
| 26 | Verify UoM codes (PCS, BOX) match existing UoM reference data | 🗄️ | 🟢 | ✅ | | Cross-reference check |

### P1.3 — Entity Models & DTOs (Day 2–3)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 27 | Create entity class `CatalogCategory` in core domain | 🏗️ | 🔴 | ✅ | BR-51-001 | No OrgId property |
| 28 | Add EF Core configuration for CatalogCategory (table mapping, indexes, constraints) | 🏗️ | 🔴 | ✅ | | Fluent API |
| 29 | Create entity class `CatalogProduct` in core domain | 🏗️ | 🔴 | ✅ | BR-51-001 | No OrgId property |
| 30 | Add EF Core configuration for CatalogProduct (table mapping, indexes, constraints, FK) | 🏗️ | 🔴 | ✅ | | Status check constraint |
| 31 | Add navigation property CatalogProduct.Category → CatalogCategory | 🏗️ | 🟢 | ✅ | | |
| 32 | Create entity class `CatalogProductImport` | 🏗️ | 🔴 | ✅ | | Multi-tenant (has OrgId) |
| 33 | Add EF Core configuration for CatalogProductImport (unique constraint, indexes) | 🏗️ | 🔴 | ✅ | BR-51-003 | UQ on (OrgId, CatalogProductId) |
| 34 | Extend existing `Product` entity with CatalogProductId, IsCatalogImport, SuggestedToCatalog, SuggestedAt | 🏗️ | 🔴 | ✅ | | Alter existing entity |
| 35 | Update Product EF configuration for new columns | 🏗️ | 🔴 | ✅ | | |
| 36 | Create `CatalogCategoryDto` record | 🏗️ | 🟡 | ✅ | | |
| 37 | Create `CreateCatalogCategoryRequest` record | 🏗️ | 🟡 | ✅ | | |
| 38 | Create `UpdateCatalogCategoryRequest` record | 🏗️ | 🟡 | ✅ | | |
| 39 | Create `CatalogProductDto` record (all fields per interface) | 🏗️ | 🟡 | ✅ | | |
| 40 | Create `CreateCatalogProductRequest` record | 🏗️ | 🟡 | ✅ | | |
| 41 | Create `UpdateCatalogProductRequest` record | 🏗️ | 🟡 | ✅ | | |
| 42 | Create `CatalogStatsDto` record | 🏗️ | 🟡 | ✅ | | |
| 43 | Create `CategoryStatDto` record | 🏗️ | 🟡 | ✅ | | |
| 44 | Create `CatalogProductPreviewDto` record (includes AlreadyImported flag) | 🏗️ | 🟡 | ✅ | | |
| 45 | Create `ImportResult` record (TotalSelected, Imported, Skipped, ImportedProductNames) | 🏗️ | 🟡 | ✅ | | |
| 46 | Create `CategoryImportStatus` record | 🏗️ | 🟡 | ✅ | | |
| 47 | Create `ImportHistoryDto` record | 🏗️ | 🟡 | ✅ | | |
| 48 | Create AutoMapper profile for CatalogCategory ↔ CatalogCategoryDto | 🏗️ | 🟢 | ⏭️ | | |
| 49 | Create AutoMapper profile for CatalogProduct ↔ CatalogProductDto | 🏗️ | 🟢 | ⏭️ | | |
| 50 | Create AutoMapper profile for CatalogProductImport ↔ ImportHistoryDto | 🏗️ | 🟢 | ⏭️ | | |

### P1.4 — Repository Layer (Day 3–4)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 51 | Create `ICatalogCategoryRepository` interface | 🔌 | 🔴 | ⏭️ | | CRUD + ListByIndustry |
| 52 | Implement `CatalogCategoryRepository` — GetAll, GetByIndustry | 🔌 | 🔴 | ⏭️ | | |
| 53 | Implement CatalogCategoryRepository — Create, Update, Delete | 🔌 | 🔴 | ⏭️ | | Delete only if ProductCount=0 |
| 54 | Implement CatalogCategoryRepository — UpdateProductCountAsync (denormalized count) | 🔌 | 🟡 | ⏭️ | | Recalculate from CatalogProducts where Status != 'Deleted' |
| 55 | Create `ICatalogProductRepository` interface | 🔌 | 🔴 | ⏭️ | | Paged list, search, CRUD |
| 56 | Implement `CatalogProductRepository` — ListAsync with pagination, filters (categoryId, search, status) | 🔌 | 🔴 | ⏭️ | | Exclude Status='Deleted' by default |
| 57 | Implement CatalogProductRepository — GetAsync(id), GetByUuidAsync | 🔌 | 🔴 | ⏭️ | | |
| 58 | Implement CatalogProductRepository — CreateAsync | 🔌 | 🔴 | ⏭️ | | |
| 59 | Implement CatalogProductRepository — UpdateAsync | 🔌 | 🔴 | ⏭️ | | |
| 60 | Implement CatalogProductRepository — Soft-delete (set Status=Deleted, DeletedAt, DeletedBy) | 🔌 | 🔴 | ⏭️ | BR-51-014, BR-51-017 | Never cascade |
| 61 | Implement CatalogProductRepository — RestoreAsync (set Status=Active, clear DeletedAt/By) | 🔌 | 🟡 | ⏭️ | | |
| 62 | Implement CatalogProductRepository — IncrementImportCountAsync | 🔌 | 🟡 | ⏭️ | | Atomic increment |
| 63 | Implement CatalogProductRepository — GetProductsAsync(categoryId, productIds) for import | 🔌 | 🔴 | ⏭️ | | |
| 64 | Create `ICatalogProductImportRepository` interface | 🔌 | 🔴 | ⏭️ | | |
| 65 | Implement `CatalogProductImportRepository` — ExistsAsync(orgId, catalogProductId) | 🔌 | 🔴 | ⏭️ | BR-51-003 | Idempotency check |
| 66 | Implement CatalogProductImportRepository — CreateAsync | 🔌 | 🔴 | ⏭️ | | |
| 67 | Implement CatalogProductImportRepository — DeleteAsync(orgId, catalogProductId) | 🔌 | 🟡 | ⏭️ | | For tenant product delete |
| 68 | Implement CatalogProductImportRepository — ListByOrgAsync (import history) | 🔌 | 🟡 | ⏭️ | | |
| 69 | Implement CatalogProductImportRepository — CountByProductAsync (for import count) | 🔌 | 🟢 | ⏭️ | | |
| 70 | Register all repositories in DI container (Startup/Program.cs) | 🔌 | 🔴 | ⏭️ | | |

### P1.5 — ICatalogService Implementation (Day 4–5)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 71 | Create `ICatalogService` interface per Section 4.1 | ⚙️ | 🔴 | ✅ | | |
| 72 | Implement `CatalogService.ListCategoriesAsync` — optional industryCode filter | ⚙️ | 🔴 | ✅ | | Returns active categories |
| 73 | Implement `CatalogService.CreateCategoryAsync` — validate uniqueness (IndustryCode+CategoryCode) | ⚙️ | 🔴 | ✅ | TS-51-001 | |
| 74 | Implement `CatalogService.UpdateCategoryAsync` | ⚙️ | 🟡 | ✅ | | |
| 75 | Implement `CatalogService.DeleteCategoryAsync` — guard: only if ProductCount=0 | ⚙️ | 🟡 | ✅ | | Throw if products exist |
| 76 | Implement `CatalogService.ListProductsAsync` — paged, filters (categoryId, search), exclude Deleted | ⚙️ | 🔴 | ✅ | TS-51-002 | |
| 77 | Implement `CatalogService.GetProductAsync` | ⚙️ | 🔴 | ✅ | | |
| 78 | Implement `CatalogService.CreateProductAsync` — validate Code uniqueness per category | ⚙️ | 🔴 | ✅ | BR-51-013, TS-51-002 | Update category ProductCount |
| 79 | Implement `CatalogService.UpdateProductAsync` | ⚙️ | 🔴 | ✅ | BR-51-016 | No reverse sync |
| 80 | Implement `CatalogService.DeleteProductAsync` — soft-delete, never cascade to tenants | ⚙️ | 🔴 | ✅ | BR-51-014, BR-51-017, TS-51-021, TS-51-022 | Update category ProductCount |
| 81 | Implement `CatalogService.RestoreProductAsync` — set Active, clear DeletedAt/By | ⚙️ | 🟡 | ✅ | TS-51-023 | Update category ProductCount |
| 82 | Implement `CatalogService.BulkCreateProductsAsync` — batch insert with code generation | ⚙️ | 🟡 | ✅ | TS-51-016 | |
| 83 | Implement `CatalogService.GetStatsAsync` — totals for categories, products, imports, pending suggestions | ⚙️ | 🟢 | ✅ | | |
| 84 | Register CatalogService in DI | ⚙️ | 🔴 | ✅ | | |

### P1.6 — ITenantCatalogImportService Implementation (Day 5–7)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 85 | Create `ITenantCatalogImportService` interface per Section 4.3 | ⚙️ | 🔴 | ✅ | | |
| 86 | Implement `GetAvailableCategoriesAsync` — filter by tenant's industry | ⚙️ | 🔴 | ✅ | BR-51-012, TS-51-003 | Trading tenant → Trading categories only |
| 87 | Resolve tenant's industry code from Organization → IndustryCode | ⚙️ | 🔴 | ✅ | | Lookup from org profile |
| 88 | Implement `PreviewCategoryProductsAsync` — list products with AlreadyImported flag | ⚙️ | 🔴 | ✅ | TS-51-004 | Left join to CatalogProductImports |
| 89 | Implement `ImportProductsAsync` — selective import with idempotency | ⚙️ | 🔴 | ✅ | BR-51-003, TS-51-005 | Core import logic |
| 90 | Implement idempotency check: skip already-imported products per org | ⚙️ | 🔴 | ✅ | BR-51-003, TS-51-006 | Check UQ_CPI_OrgCatalog |
| 91 | Implement tenant category resolution/creation during import | ⚙️ | 🔴 | ✅ | | Auto-create category if tenant doesn't have it |
| 92 | Implement `GenerateTenantProductCode` — unique code per org (not copied from catalog) | ⚙️ | 🔴 | ✅ | BR-51-004 | Auto-generated sequence |
| 93 | Set IsCatalogImport=true, CatalogProductId on imported products | ⚙️ | 🔴 | ✅ | | |
| 94 | Set Barcode=NULL on imported products (tenant enters own) | ⚙️ | 🟡 | ✅ | BR-51-006 | Never copy barcode |
| 95 | Increment CatalogProduct.ImportCount after each successful import | ⚙️ | 🟡 | ✅ | | Atomic update |
| 96 | Create CatalogProductImport record for each imported product | ⚙️ | 🔴 | ✅ | | Audit trail + idempotency |
| 97 | Implement `ImportAllForCategoryAsync` — pass null for catalogProductIds | ⚙️ | 🟡 | ✅ | | Convenience wrapper |
| 98 | Implement `GetCategoryImportStatusAsync` — count imported vs available | ⚙️ | 🟡 | ✅ | | |
| 99 | Implement `GetImportHistoryAsync` — list past imports for org | ⚙️ | 🟡 | ✅ | | |
| 100 | Register TenantCatalogImportService in DI | ⚙️ | 🔴 | ✅ | | |

### P1.7 — Tenant Product Delete: Catalog-Aware Logic (Day 7)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 101 | Modify existing product delete logic to handle imported products | ⚙️ | 🔴 | ✅ | BR-51-015 | |
| 102 | On tenant product delete: if IsCatalogImport, also delete CatalogProductImport record | ⚙️ | 🔴 | ✅ | TS-51-025 | Allows re-import later |
| 103 | Verify: deleting tenant product does NOT affect CatalogProduct | ⚙️ | 🔴 | ✅ | BR-51-015, TS-51-024 | No cascade up |
| 104 | Verify: deleting tenant product does NOT decrement ImportCount | ⚙️ | 🟡 | ✅ | | Historical count, not current |
| 105 | Verify: other tenants' imported copies unaffected | ⚙️ | 🔴 | ✅ | TS-51-024 | Multi-tenant isolation |

### P1.8 — API Controllers: Super Admin Catalog (Day 7–8)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 106 | Create `AdminCatalogController` with [Authorize(Roles="SuperAdmin")] | 🌐 | 🔴 | ✅ | | Route: /api/v1/admin/catalog |
| 107 | Endpoint #1: GET `/api/v1/admin/catalog/categories` — list all categories | 🌐 | 🔴 | ✅ | | Optional industryCode filter |
| 108 | Endpoint #2: POST `/api/v1/admin/catalog/categories` — create category | 🌐 | 🔴 | ✅ | | Validate required fields |
| 109 | Endpoint #3: PUT `/api/v1/admin/catalog/categories/{id}` — update category | 🌐 | 🟡 | ✅ | | |
| 110 | Endpoint #4: DELETE `/api/v1/admin/catalog/categories/{id}` — delete category | 🌐 | 🟡 | ✅ | | Guard: no products |
| 111 | Endpoint #5: GET `/api/v1/admin/catalog/products` — list products (paged, filtered) | 🌐 | 🔴 | ✅ | | Query params: categoryId, search, page, pageSize |
| 112 | Endpoint #6: GET `/api/v1/admin/catalog/products/{id}` — get product detail | 🌐 | 🔴 | ✅ | | |
| 113 | Endpoint #7: POST `/api/v1/admin/catalog/products` — create product | 🌐 | 🔴 | ✅ | | |
| 114 | Endpoint #8: PUT `/api/v1/admin/catalog/products/{id}` — update product | 🌐 | 🔴 | ✅ | | |
| 115 | Endpoint #9: DELETE `/api/v1/admin/catalog/products/{id}` — soft-delete product | 🌐 | 🔴 | ✅ | BR-51-014, BR-51-017 | Never cascade |
| 116 | Endpoint #9b: POST `/api/v1/admin/catalog/products/{id}/restore` — restore deleted product | 🌐 | 🟡 | ✅ | | |
| 117 | Endpoint #10: POST `/api/v1/admin/catalog/products/bulk` — bulk create products | 🌐 | 🟡 | ✅ | | |
| 118 | Endpoint #13: GET `/api/v1/admin/catalog/stats` — catalog statistics | 🌐 | 🟢 | ✅ | | |
| 119 | Add FluentValidation rules for CreateCatalogCategoryRequest | 🌐 | 🟡 | ⏭️ | | Required: IndustryCode, CategoryCode, CategoryName |
| 120 | Add FluentValidation rules for CreateCatalogProductRequest | 🌐 | 🟡 | ⏭️ | | Required: Code, Name, DefaultUoMCode |

### P1.9 — API Controllers: Tenant Catalog Import (Day 8–9)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 121 | Create `CatalogImportController` with [Authorize] — tenant context | 🌐 | 🔴 | ✅ | | Route: /api/v1/catalog |
| 122 | Endpoint #22: GET `/api/v1/catalog/categories` — browse available categories | 🌐 | 🔴 | ✅ | BR-51-012 | Filtered by tenant's industry |
| 123 | Endpoint #23: GET `/api/v1/catalog/categories/{id}/products` — preview before import | 🌐 | 🔴 | ✅ | | Shows AlreadyImported flag |
| 124 | Endpoint #24: GET `/api/v1/catalog/categories/{id}/status` — import status | 🌐 | 🟡 | ✅ | | Imported vs available count |
| 125 | Endpoint #25: POST `/api/v1/catalog/import` — import selected products | 🌐 | 🔴 | ✅ | | Body: { catalogCategoryId, catalogProductIds[] } |
| 126 | Endpoint #26: POST `/api/v1/catalog/import-all/{categoryId}` — import all | 🌐 | 🟡 | ✅ | | |
| 127 | Endpoint #27: GET `/api/v1/catalog/import-history` — import history | 🌐 | 🟡 | ✅ | | |
| 128 | Inject OrgId from authenticated user's claims into service calls | 🌐 | 🔴 | ✅ | | Multi-tenant context |

### P1.10 — A50 Setup Wizard Integration (Day 9–10)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 129 | Identify A50 Setup Wizard step where categories are seeded | ⚙️ | 🔴 | ✅ | TS-51-014 | After Step 3 |
| 130 | Add new optional step "Import Standard Products" after category seeding | ⚙️ | 🔴 | ✅ | TS-51-014 | Only if catalog has products for selected industry |
| 131 | Service call: check if any CatalogCategories exist for this industry | ⚙️ | 🟡 | ✅ | | Skip step if no catalog data |
| 132 | Show categories with product counts + Preview/Import/Skip buttons | ⚙️ | 🟡 | ✅ | | UI display logic |
| 133 | Handle "Skip" — tenant starts with empty product list (existing behavior) | ⚙️ | 🟢 | ✅ | TS-51-015 | |
| 134 | Handle "Import Selected" — call ImportProductsAsync for chosen categories | ⚙️ | 🔴 | ✅ | | |
| 135 | Log import step in TenantSetupLog (A50) | ⚙️ | 🟢 | ✅ | | Audit trail |
| 136 | Verify existing tenants can still import later from Products page | ⚙️ | 🟡 | ✅ | TS-51-015 | Not locked to wizard |

### P1.11 — Multi-Tenant Isolation & Security (Day 10)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 137 | Verify: CatalogCategories and CatalogProducts have NO OrgId — global access | ⚙️ | 🔴 | ✅ | BR-51-001 | Super Admin only |
| 138 | Verify: CatalogProductImports scoped by OrgId — tenant sees own imports only | ⚙️ | 🔴 | ✅ | TS-51-018 | |
| 139 | Verify: Org A cannot see Org B's imported products or suggestions | ⚙️ | 🔴 | ✅ | BR-51-011, TS-51-018 | |
| 140 | Verify: tenant cannot see which other tenants imported a catalog product | ⚙️ | 🟡 | ✅ | BR-51-011 | ImportCount visible to Super Admin only |
| 141 | Verify: Super Admin endpoints require SuperAdmin role | ⚙️ | 🔴 | ✅ | | Authorization check |
| 142 | Verify: Tenant import endpoints respect OrgId from claims | ⚙️ | 🔴 | ✅ | | No org spoofing |

---

## Phase P2 — Suggestion Engine: Auto-Suggest, Inbox, Approve/Reject, Duplicate Detection (7 days)

### P2.1 — CatalogSuggestion Entity & Migration (Day 11)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 143 | Create migration M51_004: `core.CatalogSuggestions` table with all columns per DDL | 🗄️ | 🔴 | ✅ | | Deferred to P2 |
| 144 | Add check constraint `CK_CS_Status` for Status IN ('Pending','Approved','Rejected','Duplicate','Ignored') | 🗄️ | 🔴 | ✅ | BR-51-008 | |
| 145 | Add indexes `IX_CS_Status`, `IX_CS_Category`, `IX_CS_SourceOrg` | 🗄️ | 🟢 | ✅ | | |
| 146 | Add FK from CatalogSuggestions.ApprovedCatalogProductId → CatalogProducts.Id | 🗄️ | 🟡 | ✅ | | Nullable FK |
| 147 | Create entity class `CatalogSuggestion` in core domain | 🏗️ | 🔴 | ✅ | | |
| 148 | Add EF Core configuration for CatalogSuggestion | 🏗️ | 🔴 | ✅ | | |
| 149 | Create `CatalogSuggestionDto` record (all fields per Section 4.2) | 🏗️ | 🟡 | ✅ | | Includes HasPotentialDuplicate |
| 150 | Create `SuggestionStatsDto` record | 🏗️ | 🟢 | ✅ | | |
| 151 | Create `OrgSuggestionCount` record (for TopContributors) | 🏗️ | 🟢 | ✅ | | |

### P2.2 — Suggestion Repository (Day 11–12)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 152 | Create `ICatalogSuggestionRepository` interface | 🔌 | 🔴 | ⏭️ | | |
| 153 | Implement ListAsync — paged, filtered by status, categoryCode | 🔌 | 🔴 | ⏭️ | | |
| 154 | Implement GetAsync(id) | 🔌 | 🔴 | ⏭️ | | |
| 155 | Implement CreateAsync | 🔌 | 🔴 | ⏭️ | | |
| 156 | Implement UpdateAsync (status changes) | 🔌 | 🔴 | ⏭️ | | |
| 157 | Implement ExistsBySourceProductAsync(orgId, productId) — prevent duplicate suggestions | 🔌 | 🟡 | ✅ | | |
| 158 | Implement GetStatsAsync — counts by status, top contributors | 🔌 | 🟢 | ⏭️ | | |
| 159 | Register in DI | 🔌 | 🔴 | ⏭️ | | |

### P2.3 — Duplicate Detection Service (Day 12–13)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 160 | Create `ICatalogDuplicateDetectionService` interface | ⚙️ | 🟡 | ✅ | | |
| 161 | Implement `CheckDuplicateAsync(productName, categoryCode)` | ⚙️ | 🟡 | ✅ | BR-51-018, TS-51-013 | |
| 162 | Implement fuzzy name matching — Levenshtein distance algorithm | ⚙️ | 🟡 | ✅ | BR-51-018 | |
| 163 | Set match threshold (e.g., 0.80 confidence) | ⚙️ | 🟡 | ✅ | | Configurable |
| 164 | Return `DuplicateCheckResult` with HasMatch, MatchingCatalogProductId, MatchConfidence | ⚙️ | 🟡 | ✅ | | |
| 165 | Optimize: load category products for comparison (not full table scan) | ⚙️ | 🟢 | ✅ | | Filter by categoryCode first |
| 166 | Unit test: exact name match → confidence 1.0 | 🧪 | 🟡 | ✅ | | |
| 167 | Unit test: close match (e.g., "MS Round Bar 12 mm" vs "MS Round Bar 12mm") → high confidence | 🧪 | 🟡 | ✅ | | |
| 168 | Unit test: unrelated names → confidence < threshold | 🧪 | 🟡 | ✅ | | |

### P2.4 — Auto-Suggestion Event Handler (Day 13–14)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 169 | Create `ProductCreatedEvent` domain event (if not existing) | ⚙️ | 🔴 | ⏭️ | | |
| 170 | Create `ProductCreatedEventHandler` implementing IEventHandler | ⚙️ | 🔴 | ⏭️ | BR-51-007 | Runs in background |
| 171 | Guard: skip if IsCatalogImport == true (already in catalog) | ⚙️ | 🔴 | ✅ | | Don't re-suggest imports |
| 172 | Guard: skip if SuggestedToCatalog == true (already suggested) | ⚙️ | 🟡 | ✅ | | Prevent duplicates |
| 173 | Guard: skip if IsDemo == true (demo data) | ⚙️ | 🔴 | ✅ | BR-51-019, TS-51-020 | |
| 174 | Call DuplicateDetectionService — if match found, set Status='Duplicate' | ⚙️ | 🟡 | ✅ | TS-51-013 | |
| 175 | Snapshot product data into CatalogSuggestion (name, code, description, UoM, prices, category) | ⚙️ | 🔴 | ✅ | | Point-in-time copy |
| 176 | Resolve and store SourceOrgName (denormalized for Super Admin display) | ⚙️ | 🟡 | ✅ | | |
| 177 | Set product.SuggestedToCatalog=true, SuggestedAt=UtcNow | ⚙️ | 🔴 | ✅ | | Mark as suggested |
| 178 | Register event handler in DI / event bus | ⚙️ | 🔴 | ⏭️ | | |
| 179 | Raise ProductCreatedEvent from existing product creation flow | ⚙️ | 🔴 | ✅ | TS-51-009 | Modify existing service |
| 180 | Verify: event handler does not block product creation (runs async/background) | ⚙️ | 🟡 | ✅ | | Should not slow down UI |

### P2.5 — ICatalogSuggestionService Implementation (Day 14–15)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 181 | Create `ICatalogSuggestionService` interface per Section 4.2 | ⚙️ | 🔴 | ✅ | | |
| 182 | Implement `ListSuggestionsAsync` — paged, filtered by status, category | ⚙️ | 🔴 | ✅ | TS-51-010 | |
| 183 | Enrich suggestions with HasPotentialDuplicate, DuplicateMatchName | ⚙️ | 🟡 | ✅ | | Real-time duplicate check |
| 184 | Implement `ApproveSuggestionAsync` — create CatalogProduct from suggestion | ⚙️ | 🔴 | ✅ | BR-51-009, TS-51-011 | |
| 185 | Generate catalog product Code on approval | ⚙️ | 🟡 | ✅ | | Auto-sequence per category |
| 186 | Link ApprovedCatalogProductId back to suggestion | ⚙️ | 🟡 | ✅ | | Bidirectional reference |
| 187 | Set SourceSuggestionId, SourceTenantName on created CatalogProduct | ⚙️ | 🟡 | ✅ | | Provenance tracking |
| 188 | Update category ProductCount after approval | ⚙️ | 🟡 | ✅ | | Denormalized count |
| 189 | Implement `RejectSuggestionAsync` — set status, reviewer, note | ⚙️ | 🔴 | ✅ | BR-51-010, TS-51-012 | Tenant product unaffected |
| 190 | Implement `MarkDuplicateAsync` — link to existing CatalogProduct | ⚙️ | 🟡 | ✅ | | |
| 191 | Implement `IgnoreSuggestionAsync` | ⚙️ | 🟢 | ✅ | | |
| 192 | Implement `BulkApproveAsync` — batch approval for multiple suggestions | ⚙️ | 🟡 | ✅ | | |
| 193 | Implement `BulkRejectAsync` — batch rejection with shared reason | ⚙️ | 🟡 | ✅ | | |
| 194 | Implement `GetStatsAsync` — pending, approved/rejected this month, top contributors | ⚙️ | 🟢 | ✅ | | |
| 195 | Register CatalogSuggestionService in DI | ⚙️ | 🔴 | ✅ | | |

### P2.6 — API Controllers: Suggestion Review (Day 15–16)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 196 | Add suggestion endpoints to `AdminCatalogController` (or separate controller) | 🌐 | 🔴 | ✅ | | SuperAdmin role required |
| 197 | Endpoint #14: GET `/api/v1/admin/catalog/suggestions` — list suggestions | 🌐 | 🔴 | ✅ | | Query: status, categoryCode, page |
| 198 | Endpoint #15: POST `/api/v1/admin/catalog/suggestions/{id}/approve` — approve | 🌐 | 🔴 | ✅ | | Body: { catalogCategoryId, reviewNote } |
| 199 | Endpoint #16: POST `/api/v1/admin/catalog/suggestions/{id}/reject` — reject | 🌐 | 🔴 | ✅ | | Body: { reviewNote } (required) |
| 200 | Endpoint #17: POST `/api/v1/admin/catalog/suggestions/{id}/duplicate` — mark duplicate | 🌐 | 🟡 | ✅ | | Body: { existingCatalogProductId } |
| 201 | Endpoint #18: POST `/api/v1/admin/catalog/suggestions/{id}/ignore` — ignore | 🌐 | 🟢 | ✅ | | |
| 202 | Endpoint #19: POST `/api/v1/admin/catalog/suggestions/bulk-approve` — bulk approve | 🌐 | 🟡 | ✅ | | Body: { suggestionIds[], catalogCategoryId } |
| 203 | Endpoint #20: POST `/api/v1/admin/catalog/suggestions/bulk-reject` — bulk reject | 🌐 | 🟡 | ✅ | | Body: { suggestionIds[], reason } |
| 204 | Endpoint #21: GET `/api/v1/admin/catalog/suggestions/stats` — suggestion stats | 🌐 | 🟢 | ✅ | | |

### P2.7 — ICatalogSuggestionAutoService (Day 16–17)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 205 | Create `ICatalogSuggestionAutoService` interface per Section 4.4 | ⚙️ | 🟡 | ✅ | | |
| 206 | Implement `SuggestProductAsync` — called from event handler | ⚙️ | 🟡 | ✅ | | Wrapper for event handler logic |
| 207 | Implement `CheckDuplicateAsync` — delegate to DuplicateDetectionService | ⚙️ | 🟡 | ✅ | | |
| 208 | Register in DI | ⚙️ | 🟡 | ✅ | | |

---

## Phase P3 — UI: Super Admin Screens + Tenant Screens (5 days)

### P3.1 — Super Admin: Catalog Dashboard (Day 18)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 209 | Create `CatalogDashboard` page component | 🎨 | 🟡 | ✅ | | Screen #1 |
| 210 | Stats tiles: Total Categories, Total Products, Total Imports, Pending Suggestions | 🎨 | 🟡 | ✅ | | API: GET /stats |
| 211 | Recent activity list (latest imports, latest suggestions) | 🎨 | 🟢 | ✅ | | |
| 212 | Top categories by import count | 🎨 | 🟢 | ✅ | | From CatalogStatsDto.TopCategories |
| 213 | Navigation links to Category Manager, Product Manager, Suggestion Inbox | 🎨 | 🟢 | ✅ | | |

### P3.2 — Super Admin: Category Manager (Day 18–19)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 214 | Create `CategoryManager` page component | 🎨 | 🔴 | ✅ | | Screen #2 |
| 215 | Data table: CategoryCode, CategoryName, Industry, ProductCount, IsActive, SortOrder | 🎨 | 🔴 | ✅ | | Filterable by industry |
| 216 | Industry filter dropdown (TRADING, MANUFACTURING, etc.) | 🎨 | 🟡 | ✅ | | |
| 217 | Add Category dialog/form — fields: IndustryCode, CategoryCode, CategoryName, Description, IconName | 🎨 | 🔴 | ✅ | | Validation |
| 218 | Edit Category inline or dialog | 🎨 | 🟡 | ✅ | | |
| 219 | Delete Category button — confirm dialog, guard: "Cannot delete with existing products" | 🎨 | 🟡 | ✅ | | |
| 220 | "View Products" action button → navigates to Product Manager filtered by category | 🎨 | 🟢 | ✅ | | |

### P3.3 — Super Admin: Product Manager (Day 19–20)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 221 | Create `ProductManager` page component | 🎨 | 🔴 | ✅ | | Screen #3 |
| 222 | Data table: Code, Name, Category, UoM, Sale Price, Cost Price, ImportCount, Status | 🎨 | 🔴 | ✅ | | Paged, sortable |
| 223 | Category filter dropdown | 🎨 | 🟡 | ✅ | | |
| 224 | Search box — filter by name, code | 🎨 | 🟡 | ✅ | | |
| 225 | Status filter: Active / Draft / Deprecated / Deleted | 🎨 | 🟡 | ✅ | | Show deleted with filter |
| 226 | "Add Product" button → opens ProductForm | 🎨 | 🔴 | ✅ | | |
| 227 | "Edit" action per row → opens ProductForm | 🎨 | 🔴 | ✅ | | |
| 228 | "Delete" action per row → confirm dialog with warning "Existing tenants keep their copies" | 🎨 | 🔴 | ✅ | BR-51-014 | |
| 229 | "Restore" action on deleted products | 🎨 | 🟡 | ✅ | | |
| 230 | "Bulk Import from Excel" button → file upload | 🎨 | 🟡 | ✅ | | |
| 231 | "Export to Excel" button per category | 🎨 | 🟡 | ✅ | | |
| 232 | Show import count badge on each product (how many tenants use it) | 🎨 | 🟢 | ✅ | | |
| 233 | Show source tenant badge if product originated from a suggestion | 🎨 | 🟢 | ✅ | | SourceTenantName |

### P3.4 — Super Admin: Product Form (Day 20)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 234 | Create `ProductForm` dialog/page component | 🎨 | 🔴 | ✅ | | Screen #4 |
| 235 | Fields: Category (dropdown), Code, Name, Description | 🎨 | 🔴 | ✅ | | Required fields |
| 236 | Fields: DefaultUoMCode (dropdown), DefaultSalePrice, DefaultCostPrice | 🎨 | 🔴 | ✅ | | |
| 237 | Fields: DefaultTaxCode, DefaultBarcode, Brand, Manufacturer | 🎨 | 🟡 | ✅ | | Optional |
| 238 | Fields: Tags (comma-separated or chip input) | 🎨 | 🟢 | ✅ | | |
| 239 | Fields: DefaultMinStock, DefaultReorderQty | 🎨 | 🟢 | ✅ | | |
| 240 | Form validation — Code unique per category, Name required | 🎨 | 🔴 | ✅ | | Server-side + client-side |
| 241 | Save button → POST or PUT depending on mode (create/edit) | 🎨 | 🔴 | ✅ | | |

### P3.5 — Super Admin: Suggestion Inbox (Day 20–21)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 242 | Create `SuggestionInbox` page component | 🎨 | 🔴 | ✅ | | Screen #5 |
| 243 | Data table: ProductName, SourceOrgName, CategoryCode, UoM, Price, Status, CreatedAt | 🎨 | 🔴 | ✅ | | Paged |
| 244 | Status filter tabs: Pending / Approved / Rejected / Duplicate / All | 🎨 | 🟡 | ✅ | | |
| 245 | Duplicate match indicator — warning badge if HasPotentialDuplicate | 🎨 | 🟡 | ✅ | | Shows matching product name |
| 246 | Action buttons per row: Approve, Reject, Mark Duplicate, Ignore | 🎨 | 🔴 | ✅ | | |
| 247 | Approve action: open dialog to select target CatalogCategory, optional reviewNote | 🎨 | 🔴 | ✅ | | Category selector |
| 248 | Reject action: open dialog requiring reviewNote (reason) | 🎨 | 🔴 | ✅ | | Note required |
| 249 | Mark Duplicate action: show matching catalog product, confirm | 🎨 | 🟡 | ✅ | | |
| 250 | Bulk select checkboxes + bulk Approve/Reject buttons | 🎨 | 🟡 | ✅ | | |
| 251 | Stats bar: Pending count, Approved this month, Rejected this month | 🎨 | 🟢 | ✅ | | |

### P3.6 — Super Admin: Suggestion Detail (Day 21)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 252 | Create `SuggestionDetail` dialog/side panel component | 🎨 | 🟡 | ✅ | | Screen #6 |
| 253 | Show full product details: Name, Code, Description, UoM, Prices, TaxCode, Barcode | 🎨 | 🟡 | ✅ | | |
| 254 | Show source tenant info (OrgName, date submitted) | 🎨 | 🟡 | ✅ | | |
| 255 | Show duplicate matches (if any) with side-by-side comparison | 🎨 | 🟢 | ✅ | | |
| 256 | Action buttons: Approve, Reject, Duplicate, Ignore | 🎨 | 🟡 | ✅ | | Same actions as inbox |

### P3.7 — Tenant: Catalog Browser (Day 21–22)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 257 | Create `CatalogBrowser` page component | 🎨 | 🔴 | ✅ | | Screen #7 |
| 258 | Category cards/list: CategoryName, Description, ProductCount, "Import" button | 🎨 | 🔴 | ✅ | | |
| 259 | Show import status per category: "X of Y imported" progress indicator | 🎨 | 🟡 | ✅ | | |
| 260 | "Fully imported" badge on categories where all products are already imported | 🎨 | 🟢 | ✅ | | |
| 261 | Filter by industry (auto-filtered by tenant's industry) | 🎨 | 🟡 | ✅ | BR-51-012 | |
| 262 | "Import" button → navigates to Product Import Selector | 🎨 | 🔴 | ✅ | | |

### P3.8 — Tenant: Product Import Selector (Day 22)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 263 | Create `ProductImportSelector` page/dialog component | 🎨 | 🔴 | ✅ | | Screen #8 |
| 264 | Checkbox list of products: Name, Code, UoM, Suggested Price | 🎨 | 🔴 | ✅ | | |
| 265 | Already-imported products shown grayed out with checkmark icon | 🎨 | 🟡 | ✅ | | AlreadyImported flag |
| 266 | Select All / Deselect All toggle | 🎨 | 🟢 | ✅ | | |
| 267 | "Import Selected (N)" button — shows count of selected items | 🎨 | 🔴 | ✅ | | |
| 268 | "Import All" button — imports everything not yet imported | 🎨 | 🟡 | ✅ | | |
| 269 | "Skip — I'll add my own" button | 🎨 | 🟡 | ✅ | | |
| 270 | Import result summary: "X imported, Y skipped (already imported)" | 🎨 | 🟡 | ✅ | | |
| 271 | Redirect to Products list after import | 🎨 | 🟢 | ✅ | | |

### P3.9 — Tenant: Import History (Day 22)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 272 | Create `ImportHistory` page/tab component | 🎨 | 🟡 | ✅ | | Screen #9 |
| 273 | Table: Date, Category, Products Imported, Imported By | 🎨 | 🟡 | ✅ | | |
| 274 | Group by import batch (date + category) | 🎨 | 🟢 | ✅ | | |

### P3.10 — Existing Screen Modifications (Day 22–23)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 275 | Products List: Add "Import from Catalog" button in toolbar | 🎨 | 🔴 | ✅ | | Links to CatalogBrowser |
| 276 | Products List: Show "Catalog" badge on imported products (IsCatalogImport=true) | 🎨 | 🟡 | ✅ | | Small visual indicator |
| 277 | Products List: Show "Suggested" badge on products suggested to catalog | 🎨 | 🟢 | ✅ | | SuggestedToCatalog=true |
| 278 | Setup Wizard (A50): Add import step UI after category seeding | 🎨 | 🔴 | ✅ | TS-51-014 | Category cards with product counts |
| 279 | Setup Wizard: "Preview" button per category opens product list preview | 🎨 | 🟡 | ✅ | | |
| 280 | Setup Wizard: "Import Selected" and "Skip" buttons | 🎨 | 🔴 | ✅ | | |
| 281 | Super Admin sidebar: Add "Product Catalog" menu item (Dashboard, Categories, Products, Suggestions) | 🎨 | 🔴 | ✅ | | |
| 282 | Tenant sidebar: Add "Import from Catalog" under Inventory | 🎨 | 🟡 | ✅ | | Or as button on Products page |

---

## Phase P4 — Testing, Bulk Import/Export, Documentation (3 days)

### P4.1 — Excel Import/Export for Catalog (Day 23)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 283 | Implement `CatalogService.ExportCategoryProductsAsync` — generate Excel file | ⚙️ | 🟡 | ✅ | TS-51-017 | |
| 284 | Excel columns: Code, Name, Description, UoM, SalePrice, CostPrice, TaxCode, Brand, Tags | ⚙️ | 🟡 | ✅ | | Match entity fields |
| 285 | Add header row styling and auto-width columns | ⚙️ | 🟢 | ✅ | | |
| 286 | Implement `CatalogService.ImportFromExcelAsync` — parse and validate Excel | ⚙️ | 🟡 | ✅ | TS-51-016 | |
| 287 | Validate required columns in uploaded Excel (Code, Name, UoM) | ⚙️ | 🟡 | ✅ | | |
| 288 | Skip duplicate codes per category during Excel import | ⚙️ | 🟡 | ✅ | | |
| 289 | Return import summary: total rows, imported, skipped, errors | ⚙️ | 🟢 | ✅ | | |
| 290 | Endpoint #11: GET `/api/v1/admin/catalog/products/export?categoryId={id}` — Excel download | 🌐 | 🟡 | ✅ | | File download response |
| 291 | Endpoint #12: POST `/api/v1/admin/catalog/products/import` — Excel upload | 🌐 | 🟡 | ✅ | | Multipart file upload |

### P4.2 — Unit Tests: Catalog Core (Day 23–24)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 292 | Test: Create category → verify persisted with correct IndustryCode/CategoryCode | 🧪 | 🔴 | ✅ | TS-51-001 | |
| 293 | Test: Create duplicate category (same Industry+CategoryCode) → exception | 🧪 | 🔴 | ✅ | | Unique constraint |
| 294 | Test: Add products to category → ProductCount incremented | 🧪 | 🔴 | ✅ | TS-51-002 | |
| 295 | Test: Delete category with products → exception | 🧪 | 🟡 | ✅ | | Guard |
| 296 | Test: Delete empty category → succeeds | 🧪 | 🟡 | ✅ | | |
| 297 | Test: Soft-delete catalog product → Status=Deleted, DeletedAt set | 🧪 | 🔴 | ✅ | BR-51-014 | |
| 298 | Test: Soft-delete catalog product → category ProductCount decremented | 🧪 | 🟡 | ✅ | | |
| 299 | Test: Restore deleted product → Status=Active, DeletedAt cleared | 🧪 | 🟡 | ✅ | TS-51-023 | |
| 300 | Test: Create product with duplicate Code in same category → exception | 🧪 | 🟡 | ✅ | | UQ constraint |

### P4.3 — Unit Tests: Import Logic (Day 24)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 301 | Test: Trading tenant → sees only Trading categories | 🧪 | 🔴 | ✅ | TS-51-003, BR-51-012 | |
| 302 | Test: Preview category → shows all products with AlreadyImported flags | 🧪 | 🔴 | ✅ | TS-51-004 | |
| 303 | Test: Import 3 of 5 products → 3 created in tenant inventory | 🧪 | 🔴 | ✅ | TS-51-005 | |
| 304 | Test: Imported product has IsCatalogImport=true, CatalogProductId set | 🧪 | 🔴 | ✅ | | |
| 305 | Test: Imported product has auto-generated Code (not copied from catalog) | 🧪 | 🔴 | ✅ | BR-51-004 | |
| 306 | Test: Imported product has Barcode=NULL | 🧪 | 🟡 | ✅ | BR-51-006 | |
| 307 | Test: Import same category again → 3 skipped, 2 imported | 🧪 | 🔴 | ✅ | TS-51-006, BR-51-003 | Idempotency |
| 308 | Test: Tenant edits imported product → catalog product unaffected | 🧪 | 🔴 | ✅ | TS-51-007, BR-51-002 | |
| 309 | Test: Tenant deletes imported product → catalog unaffected | 🧪 | 🔴 | ✅ | TS-51-008, BR-51-015, TS-51-024 | |
| 310 | Test: Tenant deletes imported product → CatalogProductImport record removed | 🧪 | 🟡 | ✅ | TS-51-025 | |
| 311 | Test: After delete, tenant can re-import the same product | 🧪 | 🟡 | ✅ | TS-51-025 | |
| 312 | Test: Category auto-created if tenant doesn't have it during import | 🧪 | 🟡 | ✅ | | |

### P4.4 — Unit Tests: Suggestion Engine (Day 24)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 313 | Test: Tenant creates custom product → suggestion auto-created with Pending status | 🧪 | 🔴 | ✅ | TS-51-009, BR-51-007 | |
| 314 | Test: Tenant creates product from catalog import → NO suggestion created | 🧪 | 🔴 | ✅ | | Guard: IsCatalogImport |
| 315 | Test: Demo product → NO suggestion created | 🧪 | 🔴 | ✅ | TS-51-020, BR-51-019 | |
| 316 | Test: Product with similar name to catalog → suggestion marked Duplicate | 🧪 | 🟡 | ✅ | TS-51-013 | |
| 317 | Test: Super Admin sees suggestion in inbox | 🧪 | 🔴 | ✅ | TS-51-010 | |
| 318 | Test: Approve suggestion → CatalogProduct created, suggestion linked | 🧪 | 🔴 | ✅ | TS-51-011, BR-51-009 | |
| 319 | Test: Reject suggestion → tenant product unaffected | 🧪 | 🔴 | ✅ | TS-51-012, BR-51-010 | |
| 320 | Test: Bulk approve multiple suggestions | 🧪 | 🟡 | ✅ | | |
| 321 | Test: Bulk reject multiple suggestions | 🧪 | 🟡 | ✅ | | |

### P4.5 — Unit Tests: Delete Cascading & Isolation (Day 24–25)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 322 | Test: Super Admin deletes catalog product → tenant's imported copy unaffected | 🧪 | 🔴 | ✅ | TS-51-021, BR-51-017 | Critical: no cascade |
| 323 | Test: Super Admin deletes catalog product → product hidden from catalog browser | 🧪 | 🔴 | ✅ | TS-51-022 | New tenants can't import |
| 324 | Test: Super Admin restores deleted product → importable again | 🧪 | 🟡 | ✅ | TS-51-023 | |
| 325 | Test: Tenant has product from deleted catalog product → product works normally | 🧪 | 🔴 | ✅ | TS-51-027 | No errors, full functionality |
| 326 | Test: Super Admin adds 10 new products → all tenants see them available | 🧪 | 🟡 | ✅ | TS-51-026 | |
| 327 | Test: Org A's products invisible to Org B | 🧪 | 🔴 | ✅ | TS-51-018 | Multi-tenant isolation |
| 328 | Test: Super Admin deprecates catalog product → tenant copy unaffected | 🧪 | 🟡 | ✅ | TS-51-019 | |
| 329 | Test: ImportCount NOT decremented when tenant deletes imported product | 🧪 | 🟡 | ✅ | | Historical metric |

### P4.6 — Integration Tests: Setup Wizard + Catalog (Day 25)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 330 | Test: New tenant → setup wizard → categories seeded → import step appears | 🧪 | 🔴 | ✅ | TS-51-014 | |
| 331 | Test: Setup wizard → skip import → tenant starts empty → import later works | 🧪 | 🟡 | ✅ | TS-51-015 | |
| 332 | Test: Setup wizard → import products → products visible in tenant inventory | 🧪 | 🔴 | ✅ | | End-to-end |
| 333 | Test: Existing tenant (not via wizard) → catalog browser → import works | 🧪 | 🟡 | ✅ | TS-51-015 | |

### P4.7 — Integration Tests: Excel Import/Export (Day 25)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 334 | Test: Export category to Excel → file contains all active products | 🧪 | 🟡 | ✅ | TS-51-017 | |
| 335 | Test: Import 50 products from Excel → all created | 🧪 | 🟡 | ✅ | TS-51-016 | |
| 336 | Test: Import Excel with invalid data → error report | 🧪 | 🟡 | ✅ | | Validation |
| 337 | Test: Import Excel with duplicate codes → duplicates skipped | 🧪 | 🟢 | ✅ | | |
| 338 | Test: Roundtrip: export → edit → re-import → no duplicates | 🧪 | 🟢 | ✅ | | |

### P4.8 — API Contract Tests (Day 25)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 339 | Test: All 27 endpoints return correct HTTP status codes | 🧪 | 🟡 | ✅ | | 200/201/204/400/404 |
| 340 | Test: Unauthorized access to Super Admin endpoints → 403 | 🧪 | 🔴 | ✅ | | |
| 341 | Test: Tenant endpoint returns only industry-filtered data | 🧪 | 🔴 | ✅ | | |
| 342 | Test: Pagination works correctly on products and suggestions | 🧪 | 🟡 | ✅ | | |

### P4.9 — Documentation (Day 25)

| # | Task | Type | Priority | Status | BR/TS | Notes |
|---|---|---|---|---|---|---|
| 343 | Write API documentation for all 27 endpoints (Swagger annotations) | 📄 | 🟡 | ✅ | | XML comments on controllers |
| 344 | Document seed data format for adding new industry catalogs | 📄 | 🟡 | ✅ | | For Super Admin reference |
| 345 | Document Excel import template format (column names, required fields) | 📄 | 🟡 | ✅ | | |
| 346 | Update A50 documentation to reference A51 integration point | 📄 | 🟢 | ✅ | | Cross-reference |
| 347 | Update module registry (A37) to include Product Catalog module | 📄 | 🟢 | ⏭️ | | |
| 348 | Final review: verify all 19 business rules are implemented and tested | 📄 | 🔴 | ✅ | BR-51-001 to BR-51-019 | Traceability matrix |

---

## Summary

| Phase | Days | Tasks | Critical 🔴 | Important 🟡 | Normal 🟢 |
|---|---|---|---|---|---|
| **P1** — Catalog Core, Import, A50 Integration | 10 | 142 | 78 | 44 | 20 |
| **P2** — Suggestion Engine | 7 | 66 | 29 | 29 | 8 |
| **P3** — UI Screens | 5 | 74 | 26 | 32 | 16 |
| **P4** — Testing, Import/Export, Docs | 3 | 66 | 18 | 32 | 16 |
| **Total** | **25** | **348** | **151** | **137** | **60** |

---

## Business Rules Traceability

| Business Rule | Tasks Implementing | Tasks Testing |
|---|---|---|
| BR-51-001 (No OrgId on catalog) | 1, 4, 27, 29, 137 | 327 |
| BR-51-002 (Imported = tenant's data) | 89, 93 | 308 |
| BR-51-003 (Idempotent import) | 10, 11, 33, 65, 89, 90 | 307 |
| BR-51-004 (Auto-generated codes) | 92 | 305 |
| BR-51-005 (Tenant prices differ) | 89 | 308 |
| BR-51-006 (Barcodes not copied) | 94 | 306 |
| BR-51-007 (Auto-suggest) | 170, 179 | 313 |
| BR-51-008 (Suggestion status flow) | 144 | 318, 319 |
| BR-51-009 (Approved → CatalogProduct) | 184, 186 | 318 |
| BR-51-010 (Reject ≠ affect tenant) | 189 | 319 |
| BR-51-011 (Tenant can't see other tenants) | 139, 140 | 327 |
| BR-51-012 (Industry-filtered catalog) | 86, 261 | 301 |
| BR-51-013 (Super Admin can add) | 78, 226 | 294, 326 |
| BR-51-014 (Super Admin delete ≠ cascade) | 60, 80, 115, 228 | 297, 322, 323 |
| BR-51-015 (Tenant delete own copy) | 101, 102 | 309, 310 |
| BR-51-016 (No reverse sync) | 79 | 308 |
| BR-51-017 (Delete = soft-delete, no cascade) | 60, 80 | 322, 325 |
| BR-51-018 (Fuzzy duplicate detection) | 162 | 316 |
| BR-51-019 (Demo products not suggested) | 173 | 315 |

---

## Test Scenario Coverage

| Test Scenario | Task(s) |
|---|---|
| TS-51-001 | 292 |
| TS-51-002 | 294 |
| TS-51-003 | 301 |
| TS-51-004 | 302 |
| TS-51-005 | 303 |
| TS-51-006 | 307 |
| TS-51-007 | 308 |
| TS-51-008 | 309 |
| TS-51-009 | 313 |
| TS-51-010 | 317 |
| TS-51-011 | 318 |
| TS-51-012 | 319 |
| TS-51-013 | 316 |
| TS-51-014 | 330 |
| TS-51-015 | 331, 333 |
| TS-51-016 | 335 |
| TS-51-017 | 334 |
| TS-51-018 | 327 |
| TS-51-019 | 328 |
| TS-51-020 | 315 |
| TS-51-021 | 322 |
| TS-51-022 | 323 |
| TS-51-023 | 324 |
| TS-51-024 | 309 |
| TS-51-025 | 310, 311 |
| TS-51-026 | 326 |
| TS-51-027 | 325 |

---

**End of Task Register — Addendum 51**
