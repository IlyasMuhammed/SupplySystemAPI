# Product Catalog (Addendum 51): guide

A platform-wide list of standard products that organizations copy into their own inventory. See [DECISIONS.md](DECISIONS.md) for why it behaves as it does.

## Where it is

| Who | Screen | Route (`/portal/pages/â€¦`) |
|---|---|---|
| Super admin | System Administration > Product Catalog: Dashboard, Categories, Products, Suggestions | `system/product-catalog[/categories\|/products\|/suggestions]` |
| Organization | Inventory > Products > Import from Catalog (also a button on the product list) | `inventory/catalog` |
| Organization | Setup wizard: the industry's products are added at Launch | `onboarding/setup` |

## Industries

Every catalog category belongs to one industry, so every catalog product does too.

- When an organization is set up for an industry, all of that industry's active products are copied into its product list. Nothing is copied when setup is skipped, no industry is chosen or Inventory is off.
- Running setup again adds only missing products and never reactivates one the organization switched off.
- Organizations set up earlier are not changed. They can import from Inventory > Products > Import from Catalog.
- Products added to the catalog later do not appear in existing organizations by themselves.
- Both the catalog product form and the organization's product form ask for the industry.

## Adding a catalog for a new industry

No code or migration is needed.

1. Make sure the industry exists (System Administration > Industries). An organization sees the categories whose industry matches its own; one with no industry sees all of them.
2. Add a category (Product Catalog > Categories): industry, code (up to 20 characters: letters, digits, `-`, `_`; it becomes the organization's category code), name.
3. Add products one at a time, or press **Import from Excel** on Products, pick the industry and category, **Download template**, fill it and choose the file.

The three Trading categories shipped with the system are seeded by the migration `A51_ProductCatalog`.

## Excel format

First sheet, headers in row 1, one product per row, at most 2000 rows and 5 MB.

| Column | Required | Notes |
|---|---|---|
| Code | yes | Unique in the category. A code already there is skipped, never changed. |
| Name | yes | |
| UoM | yes | Unit code, such as `PCS`, `KG`, `BOX`. |
| Description | | |
| SalePrice, CostPrice | | Not negative. |
| Currency | with a price | Three letters. Prices reach only organizations with this base currency. |
| TaxCode | | Stored on the catalog product; not copied to organizations. |
| Brand, Manufacturer | | |
| Tags | | Comma-separated. |
| MinStock, ReorderQty | | Whole numbers, not negative. |
| Barcode | | Stored on the catalog product; not copied to organizations. |

Good rows are saved even when others fail; each failure is reported with its row number.

## API

Answers are `{ success, message, result }`. A success is 200. 400 invalid input, 403 not allowed, 404 unknown id, 409 conflict.

### Super admin: `api/system/product-catalog`

| Method and path | Does |
|---|---|
| GET `categories?industryCode=` | List categories |
| POST `categories` | Add a category (409 if the industry already has the code) |
| PUT `categories/{id}` | Change a category (industry and code stay) |
| DELETE `categories/{id}` | Delete an empty category (409 otherwise) |
| GET `products?industryCode=&categoryId=&search=&status=&sortBy=&sortDesc=&page=&pageSize=` | Paged list; `sortBy` is code, name, category, imports or status |
| GET `products/{id}` | One product |
| POST `products` | Add a product |
| POST `products/bulk` | Add up to 1000, all or nothing |
| PUT `products/{id}` | Change a product |
| DELETE `products/{id}` | Hide it; organizations keep their copies |
| POST `products/{id}/restore` | Bring it back |
| GET `products/export?categoryId=` | Excel file |
| POST `products/import` (form: `categoryId`, `file`) | Excel upload |
| GET `stats` | Dashboard figures |
| GET `suggestions?status=&categoryCode=&page=&pageSize=` | Paged inbox |
| GET `suggestions/stats` | Pending, approved and rejected this month, top contributors |
| POST `suggestions/{id}/approve` `{ catalogCategoryId, defaultUomCode?, reviewNote? }` | Add it to the catalog |
| POST `suggestions/{id}/reject` `{ reviewNote }` | Reject; the reason is required |
| POST `suggestions/{id}/duplicate` `{ existingCatalogProductId }` | Mark as the same as an existing product |
| POST `suggestions/{id}/ignore` | Set aside |
| POST `suggestions/bulk-approve` `{ suggestionIds, catalogCategoryId }` | |
| POST `suggestions/bulk-reject` `{ suggestionIds, reason }` | |
| GET `suggestions/categories` | Tenant categories the catalog lacks, with product and sub-category counts |
| POST `suggestions/categories/approve` `{ industryCode, categoryCode, existingCatalogCategoryId?, newCategoryCode?, newCategoryName?, includeSubCategories? }` | Create or link the catalog category and point the open suggestions to it |

### Organization: `api/product-catalog` (needs the Inventory module)

| Method and path | Permission | Does |
|---|---|---|
| GET `industries` | view inventory | Active industries and the organization's own |
| GET `categories` | view inventory | Categories for the organization's industry, with imported counts |
| GET `categories/{id}/products` | view inventory | Preview |
| GET `categories/{id}/status` | view inventory | Imported and available counts |
| POST `import` `{ catalogCategoryId, catalogProductIds? }` | manage stock | Import; no ids means the whole category |
| POST `import-all/{categoryId}` | manage stock | Import the whole category |
| GET `import-history` | view inventory | The latest 1000 imports |
| GET `settings` | view inventory | Whether new products are suggested |
| PUT `settings` `{ shareSuggestions }` | run setup wizard | Turn suggesting on or off |

## Business rules

Numbering follows the task register, which differs from the FSD from BR-51-013 on. Tests are in `SMS.Modules.Inventory.Tests/ProductCatalog` (unit) and `SMS.Integration.Tests/ProductCatalog` (E2E).

| Rule | Test |
|---|---|
| 001 Catalog has no organization | `Migration_seeds_the_trading_catalog_once`, E2E round trip |
| 002 An import is the organization's own product | `Editing_the_copy_or_deleting_the_catalog_product_changes_nothing_on_the_other_side` |
| 003 Importing twice adds one | `Importing_the_category_again_adds_only_what_is_missing` |
| 004 Codes are generated, 005 prices copied once, 006 barcode not copied | `Import_copies_the_selected_products_into_the_organization`, `Prices_stay_behind_when_the_currency_differs` |
| 007 Auto-suggest (**only after the organization opts in**, D-4) | `Nothing_is_suggested_until_the_organization_shares`, `A_new_product_of_a_sharing_organization_is_suggested_without_prices` |
| 008 Status flow, 009 approval creates a catalog product | `Approving_adds_a_catalog_product_linked_both_ways`, `Bulk_actions_report_what_could_not_be_done` |
| 010 Rejection leaves the tenant product | `Rejecting_needs_a_reason_and_leaves_the_tenant_product_alone` |
| 011 No organization sees who else uses a product | E2E round trip |
| 012 Filtered by industry | `A_tenant_sees_only_its_industry_and_all_of_them_without_one` |
| 013 Super admin can add | E2E status test |
| Setup loads one industry's products (D-27, D-29) | `Setup_loads_the_products_of_the_chosen_industry`, `The_automatic_load_takes_one_industry_and_never_brings_a_product_back` |
| 014, 016, 017 Catalog delete is soft and never reaches copies; no reverse sync | `Delete_hides_a_product_and_restore_brings_it_back_with_the_count`, `Editing_the_copy_or_â€¦` |
| 015 Deleting the copy allows a re-import | `Deleting_the_copy_allows_a_re_import_and_leaves_everyone_else_alone` |
| 018 Fuzzy duplicates | `A_typo_is_still_a_match`, `Another_size_or_another_thing_is_not_a_match`, `A_name_the_catalog_has_is_suggested_as_a_duplicate` |
| 019 Demo products are never suggested | `Demo_products_and_catalog_copies_are_never_suggested` |
