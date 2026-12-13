# A51 Product Catalog: decisions

Spec: [FSD.md](FSD.md). Register and status: [TASKS.md](TASKS.md). "Addendum 51" was already used for the organization masters (`docs/onboarding/ADDENDUM-51-ANALYSIS.md`), so this work lives here.

Where the spec and the code differ, the code's conventions win. Where the FSD and the task register differ, the register wins (its BR-51-014..019 are numbered differently from the FSD's).

| # | Decision | Why |
|---|---|---|
| D-1 | The catalog lives in the Inventory module (`ProductCatalog/` folder), schema `inventory`. No `core` schema, no `SMS.Core`. | Inventory owns products; an import is one `SaveChanges`. |
| D-2 | Routes: `api/system/product-catalog` (super admin) and `api/product-catalog` (tenant). No `/api/v1`. | Matches existing routes. |
| D-3 | Super admin = `PLATFORM_SUPER_ADMIN` + `[RequireSuperAdmin]`. Tenant: `MODULE_INVENTORY`, `INVENTORY_VIEW` to browse, `STOCK_MANAGE` to import. No new permission or feature codes. | |
| D-4 | **Suggestions are opt-in per organization, off by default.** | Silent sharing of a tenant's products with the platform, and onward to competitors, is not acceptable as a default. |
| D-5 | **A suggestion never carries sale or cost price**, so `CatalogSuggestions` has no price columns. | Same. |
| D-6 | A catalog product has a `CurrencyCode`. Its prices are copied only into an organization with the same base currency; otherwise cost is 0 and sale price empty. | Rupee prices must not become dirhams. |
| D-7 | Tax code is stored on the catalog product but not imported. | Products have no tax code field. |
| D-8 | Prices and barcode go on the default variant. Imported variants are marked available for Retail. | Variants hold prices; an unmarked variant cannot be sold. |
| D-9 | An import whose name matches an active product of the organization is skipped and reported. | Active product names are unique. |
| D-10 | The tenant category is matched by code, then by name, else created. | Seeded category codes do not include the appendix categories. |
| D-11 | An organization with no industry sees every active catalog category. | Older organizations have no industry. |
| D-12 | Deleting an imported product removes its import record, so it can be imported again. `ImportCount` is not reduced. | Register tasks 102, 104. |
| D-13 | Catalog product delete is soft: `Status = Deleted`, `DeletedAt`, `DeletedBy`. Restore sets `Active`. | Register tasks 60, 61. |
| D-14 | No event bus exists. Suggestions come from a best-effort hook after product creation; a failure never fails the create. Demo loading (`SampleDataScope`) and catalog imports are excluded. | |
| D-15 | DTO mapping is hand-written, and validation is in the services (tasks 48-50, 119-120 skipped). | One place for each rule; no new libraries or profiles for a handful of shapes. |
| D-16 | No separate repository classes (tasks 51-70 skipped). The services use `InventoryDbContext` directly and carry that behaviour. | As the module's other newer services do. |
| D-17 | Catalog category codes are at most 20 characters, not 30. | They become tenant category codes, which are 20. |
| D-18 | Task 17: the Inventory migration history cannot be replayed on an empty database (older gap), so the A51 migration SQL is verified by running it twice against a LocalDB database built from the model with the A51 objects dropped. | |

D-4 and D-5 were not confirmed by the user; they are the safe default and easy to relax.

## Added while building P2 and Excel

- **D-19.** Suggestions come from products created one at a time. Rows loaded through Settings > Data Import are not suggested.
- **D-20.** Names whose numbers differ are never duplicates (12mm and 16mm bars are different products). The match threshold is 0.85, a constant, not a setting.
- **D-21.** Excel import adds new codes only; it never changes an existing catalog product. Bad rows are reported and the good ones are saved.
- **D-22.** Tasks 169, 170, 178 (domain event and handler) are replaced by the direct hook of D-14; tasks 152-159 (suggestion repository) by D-16.

## Added while building P3

- **D-23.** Superseded by D-27: there is no import step in the setup wizard.
- **D-24.** The suggestion screens show no price or tax code (tasks 243, 253): a suggestion has none (D-5).
- **D-25.** Task 347 skipped: the catalog is part of `MODULE_INVENTORY` (D-3), so the module registry has nothing new.
- **D-26.** The sharing switch is on the organization's catalog page, changeable by whoever may run the setup wizard.

## Industry correction (asked and answered 2026-12-08)

- **D-27.** Choosing an industry in setup loads **all** of that industry's active catalog products into the organization, with no extra step (the user's choice). It runs after the other categories, for the wizard and for the super admin's create-organization flow alike, and is written to the setup log as `PRODUCT_CATALOG`.
- **D-28.** Nothing is loaded when setup is skipped, when there is no industry (or it is Global), or when Inventory is off. A failure is reported in the results and does not stop the setup.
- **D-29.** Running setup again adds only what is missing. A product the organization deactivated is not brought back.
- **D-30.** Organizations set up before this change are not loaded retroactively.
- **D-31.** Both product forms ask the industry (the user's choice). The organization's form starts on its own industry and requires one; the catalog form asks it first and offers only that industry's categories. The API itself accepts a product without one, so imports and integrations keep working.
- **D-32.** A suggestion carries the product's industry (else the organization's) and is checked for duplicates only within it.
- **D-33.** A category's products are saved in one batch (one at a time only if the batch is refused). Their search index and QuickBooks hand-over run in one background job (`ICatalogImportFollowUp`), so a newly imported product can take a moment to appear in search.
- **D-34.** A suggestion still open for review (pending, duplicate or ignored) is refreshed when the tenant saves the product or its default variant. Approved and rejected suggestions stay as reviewed. Nothing is refreshed once the organization stops sharing. A status the super admin set is kept.
- **D-35.** A suggestion also carries the tenant's category name and sub-category name. The super admin's Suggestions page has a **New categories** view listing the tenant categories the catalog lacks (same industry, no catalog category with that code), with product, organization and sub-category counts. **Create** adds the catalog category (name and code editable; the tenant's code cleaned to letters, digits, - and _), **Link** points the suggestions to a catalog category of the same name. Ticking sub-categories creates them as children (ParentCategoryCode). Every open suggestion of that category then starts its approval on the chosen category. A suggestion with no industry cannot be grouped.
- **D-36.** Closest name (improves D-35): the New categories view proposes the catalog category of the same industry whose name is nearest, by its words ("Grocery" finds "Grocery and Staples"). 0.8 or more is shown as *Looks like*, with the percentage, and the super admin can still choose **Create a separate category instead**. A suggestion starts its approval on a category by itself only when the match is 0.9 or more; the order is the tenant's standard-category link, the same code, then the name. Nothing is approved without the super admin.
- **D-37.** Tree: catalog categories use their existing parent code. The super admin's Categories page and the organization's catalog browser list each category followed by its sub-categories; a sub-category whose parent is missing stays at the top, so none is hidden. The organization's catalog lists a parent category even when only its sub-category has products.
- **D-38.** Organizations can make a category from a standard one: Add Category has an optional *Use a standard category* list (their industry's, parents before children). It fills in name and code (both still editable) and stores the link (`ProductCategories.CatalogCategoryId`, no foreign key; an unknown or inactive id is dropped). The link is the first thing a suggestion's category match uses, so those products arrive on the right catalog category and never reach New categories. Existing categories have no link. Sub-categories are not linked.
- **D-39.** Narrows D-27: each catalog category has "add to new organizations automatically" (on by default, off for pharmacy Medicine, P123/PH123). Off also covers its sub-categories. Manual import from the catalog is unchanged.
