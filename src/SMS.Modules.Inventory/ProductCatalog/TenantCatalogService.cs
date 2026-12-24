using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;

namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>
/// A51 — an organization's side of the catalog: browse, preview and copy products into its own inventory. A copy is an
/// ordinary product created through <see cref="IInventoryService"/>, so every product rule applies to it.
/// Every query on per-organization data names the organization: the tenant filter lets a super admin see all rows.
/// </summary>
internal sealed class TenantCatalogService : ITenantCatalogService, IIndustryProductLoader
{
    private readonly InventoryDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IInventoryService _inventory;
    private readonly IOrganizationSetupSummaries? _setups;
    private readonly ICustomerBalanceLookup? _currency;
    private readonly IIndustryOptions? _industries;
    /// <summary>The most one import request copies.</summary>
    internal const int MaxImportAtOnce = 2000;

    private readonly IModuleGate? _modules;

    public TenantCatalogService(InventoryDbContext db, ITenantContext tenant, IInventoryService inventory,
        IOrganizationSetupSummaries? setups = null, ICustomerBalanceLookup? currency = null,
        IIndustryOptions? industries = null, IModuleGate? modules = null)
    {
        _modules = modules;
        _industries = industries;
        _db = db;
        _tenant = tenant;
        _inventory = inventory;
        _setups = setups;
        _currency = currency;
    }

    private Guid Org => _tenant.OrganizationId != Guid.Empty
        ? _tenant.OrganizationId
        : throw new BadRequestException("Sign in to an organization to use the product catalog.");

    public async Task<List<TenantCatalogCategoryDto>> GetCategoriesAsync(CancellationToken ct = default)
    {
        var org = Org;
        var categories = await (await VisibleCategoriesAsync(org, ct))
            .OrderBy(c => c.SortOrder).ThenBy(c => c.CategoryName)
            .Select(c => new
            {
                Category = c,
                Products = c.Products.Count(p => p.Status == CatalogProductStatus.Active)
            })
            .ToListAsync(ct);
        // A category with products, and the parent of one, so a sub-category always has its place in the tree.
        var parents = categories.Where(x => x.Products > 0 && x.Category.ParentCategoryCode != null)
            .Select(x => x.Category.ParentCategoryCode!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        categories = categories.Where(x => x.Products > 0 || parents.Contains(x.Category.CategoryCode)).ToList();

        var imported = await _db.CatalogProductImports.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.OrganizationId == org && i.CatalogProduct.Status == CatalogProductStatus.Active)
            .GroupBy(i => i.CatalogProduct.CatalogCategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, ct);

        return categories.Select(x => new TenantCatalogCategoryDto
        {
            Id = x.Category.Id,
            IndustryCode = x.Category.IndustryCode,
            CategoryCode = x.Category.CategoryCode,
            CategoryName = x.Category.CategoryName,
            ParentCategoryCode = x.Category.ParentCategoryCode,
            Description = x.Category.Description,
            IconName = x.Category.IconName,
            ProductCount = x.Products,
            ImportedCount = imported.GetValueOrDefault(x.Category.Id)
        }).ToList();
    }

    public async Task<CatalogIndustriesDto> GetIndustriesAsync(CancellationToken ct = default)
    {
        var industries = _industries is null ? [] : await _industries.GetActiveAsync(ct);
        var own = await OwnIndustryAsync(Org, ct);
        return new CatalogIndustriesDto(industries, industries.FirstOrDefault(i => i.Code.Equals(own, StringComparison.OrdinalIgnoreCase))?.Code);
    }

    public async Task<CatalogPreviewPage> PreviewAsync(int catalogCategoryId, string? search = null, int page = 1, int pageSize = 100,
        CancellationToken ct = default)
    {
        var org = Org;
        await FindVisibleCategoryAsync(org, catalogCategoryId, ct);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);

        var all = _db.CatalogProducts.AsNoTracking()
            .Where(p => p.CatalogCategoryId == catalogCategoryId && p.Status == CatalogProductStatus.Active);
        var categoryTotal = await all.CountAsync(ct);
        var importedTotal = await _db.CatalogProductImports.IgnoreQueryFilters().CountAsync(i => i.OrganizationId == org
            && i.CatalogProduct.CatalogCategoryId == catalogCategoryId && i.CatalogProduct.Status == CatalogProductStatus.Active, ct);

        var matching = all;
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
            matching = matching.Where(p => p.Name.Contains(term) || p.Code.Contains(term)
                || (p.Pharma != null && p.Pharma.GenericName != null && p.Pharma.GenericName.Contains(term)));
        var total = string.IsNullOrEmpty(term) ? categoryTotal : await matching.CountAsync(ct);
        var products = await matching.Include(p => p.Pharma).OrderBy(p => p.Code)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var imports = await ImportsOfAsync(org, products.Select(p => p.Id).ToList(), ct);
        var names = await CatalogNameBook.LoadAsync(_db, org, ct);
        var currency = await BaseCurrencyAsync(org, ct);
        var pharmacy = _modules is null || await _modules.IsEnabledAsync(org, ModuleCodes.Pharmacy, ct);

        var items = products.Select(p => new CatalogProductPreviewDto
        {
            CatalogProductId = p.Id,
            Code = p.Code,
            Name = p.Name,
            Description = p.Description,
            Brand = p.Brand,
            UomCode = p.DefaultUomCode,
            SuggestedSalePrice = p.DefaultSalePrice,
            SuggestedCostPrice = p.DefaultCostPrice,
            CurrencyCode = p.CurrencyCode,
            PricesWillBeCopied = SameCurrency(p, currency),
            AlreadyImported = imports.ContainsKey(p.Id),
            TenantProductId = imports.TryGetValue(p.Id, out var productId) ? productId : null,
            NameInUse = !imports.ContainsKey(p.Id) && !names.CanTake(p),
            Medicine = pharmacy ? MedicineDetails.Of(p.Pharma) : null
        }).ToList();
        return new CatalogPreviewPage(items, total, page, pageSize, categoryTotal, importedTotal);
    }

    private const int MostFound = 20;

    /// <summary>In every category the organization can see, the names that begin with the text first.</summary>
    public async Task<List<CatalogFindResult>> FindAsync(string? search, CancellationToken ct = default)
    {
        var term = search?.Trim();
        if (term is not { Length: >= 2 }) return [];
        var org = Org;
        var categories = await (await VisibleCategoriesAsync(org, ct)).Select(c => c.Id).ToListAsync(ct);
        var products = await _db.CatalogProducts.AsNoTracking().Include(p => p.Pharma)
            .Where(p => categories.Contains(p.CatalogCategoryId) && p.Status == CatalogProductStatus.Active)
            .Where(p => p.Name.Contains(term) || (p.Pharma != null && p.Pharma.GenericName != null && p.Pharma.GenericName.Contains(term)))
            .OrderBy(p => p.Name.StartsWith(term) ? 0 : 1).ThenBy(p => p.Name).Take(MostFound).ToListAsync(ct);
        if (products.Count == 0) return [];
        var pharmacy = _modules is null || await _modules.IsEnabledAsync(org, ModuleCodes.Pharmacy, ct);
        return products.Select(p => new CatalogFindResult(p.Id, p.Name, p.Description, p.Brand ?? p.Manufacturer, p.DefaultUomCode,
            pharmacy ? p.Mrp : null, pharmacy ? MedicineDetails.Of(p.Pharma) : null)).ToList();
    }

    public async Task<CategoryImportStatus> GetStatusAsync(int catalogCategoryId, CancellationToken ct = default)
    {
        var org = Org;
        await FindVisibleCategoryAsync(org, catalogCategoryId, ct);
        var products = await ActiveProductsAsync(catalogCategoryId, ct);
        var imported = (await ImportsOfAsync(org, products.Select(p => p.Id).ToList(), ct)).Count;
        return new CategoryImportStatus(products.Count, imported, products.Count - imported);
    }

    public async Task<CatalogImportResult> ImportAsync(int catalogCategoryId, List<int>? catalogProductIds, int userId, string user,
        CancellationToken ct = default)
    {
        var org = Org;
        var catalogCategory = await FindVisibleCategoryAsync(org, catalogCategoryId, ct);
        var products = await ActiveProductsAsync(catalogCategoryId, ct, catalogProductIds);

        if (catalogProductIds is not null)
        {
            var wanted = catalogProductIds.ToHashSet();
            if (wanted.Count == 0) throw new BadRequestException("Select at least one product.");
            products = products.Where(p => wanted.Contains(p.Id)).ToList();
            if (products.Count != wanted.Count)
                throw new BadRequestException("Some selected products are no longer available in this category. Refresh and try again.");
        }
        else if (products.Count > MaxImportAtOnce)
        {
            // One web request cannot copy thousands; the super admin's sync runs in the background.
            var have = await ImportsOfAsync(org, products.Select(p => p.Id).ToList(), ct);
            products = products.Where(p => !have.ContainsKey(p.Id)).ToList();
            if (products.Count > MaxImportAtOnce)
                throw new BadRequestException($"{products.Count:N0} products are still to import, too many at once. "
                    + $"Select up to {MaxImportAtOnce:N0}, or ask your platform administrator to sync the whole category to you.");
        }

        return await CopyAsync(catalogCategory, products, userId, user, ct);
    }

    /// <summary>
    /// Copies the products the organization does not have yet. Also what the super admin's sync uses, which may send a
    /// category of another industry than the organization's.
    /// </summary>
    internal async Task<CatalogImportResult> CopyAsync(CatalogCategory catalogCategory, List<CatalogProduct> products, int userId,
        string user, CancellationToken ct = default)
    {
        var org = Org;
        var result = new CatalogImportResult { TotalSelected = products.Count };
        var imports = await ImportsOfAsync(org, products.Select(p => p.Id).ToList(), ct);
        var names = await CatalogNameBook.LoadAsync(_db, org, ct);
        var currency = await BaseCurrencyAsync(org, ct);
        var pharmacy = _modules is not null && await _modules.IsEnabledAsync(org, ModuleCodes.Pharmacy, ct);
        int? tenantCategoryId = null;
        var pending = new List<(CatalogProduct Product, CreateProductRequest Request)>();

        foreach (var product in products)
        {
            if (imports.ContainsKey(product.Id))
            {
                result.SkippedItems.Add(new(product.Id, product.Name, "Already imported."));
                continue;
            }
            if (names.Take(product) is not { } name)
            {
                result.SkippedItems.Add(new(product.Id, product.Name, "You already have a product with this name."));
                continue;
            }

            tenantCategoryId ??= await ResolveTenantCategoryAsync(org, catalogCategory, userId, ct);
            var copyPrices = SameCurrency(product, currency);
            var values = CatalogCopyValues.Of(product);

            pending.Add((product, new CreateProductRequest
            {
                Name          = name,
                Description   = product.Description,
                CategoryId    = tenantCategoryId,
                Brand         = values.Brand,
                UomCode       = product.DefaultUomCode,
                IndustryCode  = catalogCategory.IndustryCode,
                ReorderQty    = product.DefaultReorderQty,
                MinStockLevel = product.DefaultMinStock,
                PurchasePrice = copyPrices ? product.DefaultCostPrice ?? 0m : 0m,
                SellingPrice  = copyPrices ? product.DefaultSalePrice : null,
                Mrp           = copyPrices ? product.Mrp : null,
                Barcode       = null, // BR-51-006
                Medicine      = MedicineDetails.Of(product.Pharma),
                IsBatchTracked = pharmacy && product.Pharma is not null,
                // A pharmacy's medicines go on the till too: nobody can switch thousands of them on by hand. Only on the
                // first copy; a later sync leaves the organization's own choice alone.
                CatalogImport = new CatalogImportOrigin(product.Id, user, values.ToJson(), SellAtTill: pharmacy && product.Pharma is not null)
            }));
        }

        var saved = await SaveAsync(pending, userId, result);
        if (saved.Count > 0)
        {
            var ids = saved.Select(p => p.Id).ToList();
            await _db.CatalogProducts.Where(p => ids.Contains(p.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ImportCount, p => p.ImportCount + 1), ct);
        }
        result.Imported = saved.Count;
        result.ImportedProductNames.AddRange(saved.Select(p => p.Name));
        return result;
    }

    /// <summary>
    /// All together (the usual case). If the batch is refused — someone else added one of them meanwhile — they are
    /// saved one at a time so that only the offending ones are skipped, each with its reason.
    /// </summary>
    private async Task<List<CatalogProduct>> SaveAsync(
        List<(CatalogProduct Product, CreateProductRequest Request)> pending, int userId, CatalogImportResult result)
    {
        if (pending.Count == 0) return [];
        try
        {
            await _inventory.CreateCatalogProductsAsync(pending.Select(p => p.Request).ToList(), userId);
            return pending.Select(p => p.Product).ToList();
        }
        catch (Exception ex) when (ex is ConflictException or BadRequestException or DbUpdateException)
        {
            // Drop whatever the failed save left tracked, or the next save would try to write it again.
            _db.ChangeTracker.Clear();
        }

        var saved = new List<CatalogProduct>();
        foreach (var (product, request) in pending)
        {
            try
            {
                // The product and its import record are written in one save (see InventoryRepository.CreateProductAsync).
                await _inventory.CreateProductAsync(request, userId);
                saved.Add(product);
            }
            catch (Exception ex) when (ex is ConflictException or BadRequestException or DbUpdateException)
            {
                _db.ChangeTracker.Clear();
                result.SkippedItems.Add(new(product.Id, product.Name,
                    ex is DbUpdateException ? "It could not be saved. Try again." : ex.Message));
            }
        }
        return saved;
    }

    /// <summary>
    /// Every active product of the industry's catalog, except those the organization already has a copy of, even a
    /// deactivated one: an automatic load never brings back something that was removed. Categories switched off for
    /// automatic adding (D-39), and everything under them, are left out.
    /// </summary>
    public async Task<IndustryProductLoad?> LoadAsync(Guid organizationId, string industryCode, int userId, CancellationToken ct = default)
    {
        if (Org != organizationId) throw new InvalidOperationException("Products can only be loaded into the current organization.");
        var code = industryCode.Trim().ToUpperInvariant();
        var manualOnly = await ManualOnlyCategoryIdsAsync(code, ct);
        var products = await _db.CatalogProducts.AsNoTracking()
            .Where(p => p.Status == CatalogProductStatus.Active && p.Category.IsActive && p.Category.IndustryCode == code
                        && !manualOnly.Contains(p.CatalogCategoryId))
            .OrderBy(p => p.Category.SortOrder).ThenBy(p => p.Code)
            .Select(p => new { p.Id, p.CatalogCategoryId }).ToListAsync(ct);
        if (products.Count == 0) return null;

        var had = (await _db.Products.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.OrganizationId == organizationId && p.CatalogProductId != null)
            .Select(p => p.CatalogProductId!.Value).ToListAsync(ct)).ToHashSet();

        var imported = 0;
        var skipped = products.Count(p => had.Contains(p.Id));
        var warnings = new List<string>();
        foreach (var category in products.Where(p => !had.Contains(p.Id)).GroupBy(p => p.CatalogCategoryId))
        {
            var result = await ImportAsync(category.Key, category.Select(p => p.Id).ToList(), userId, "Organization setup", ct);
            imported += result.Imported;
            skipped += result.Skipped;
            warnings.AddRange(result.SkippedItems.Select(s => $"{s.Name}: {s.Reason}"));
        }
        return new IndustryProductLoad(imported, skipped, warnings.Take(20).ToList());
    }

    public async Task<List<ImportHistoryDto>> GetHistoryAsync(CancellationToken ct = default)
    {
        var org = Org;
        return await _db.CatalogProductImports.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.OrganizationId == org)
            .OrderByDescending(i => i.ImportedAt).ThenByDescending(i => i.Id)
            .Take(1000)
            .Select(i => new ImportHistoryDto(i.ImportedAt, i.ImportedBy, i.CatalogProduct.Category.CategoryName,
                i.TenantProduct.Name, i.TenantProductId, i.TenantProduct.Sku))
            .ToListAsync(ct);
    }

    public async Task<CatalogSettingsDto> GetSettingsAsync(CancellationToken ct = default)
    {
        var org = Org;
        var share = await _db.CatalogOrgSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.OrganizationId == org).Select(s => s.ShareSuggestions).FirstOrDefaultAsync(ct);
        return new CatalogSettingsDto(share);
    }

    public async Task<CatalogSettingsDto> SaveSettingsAsync(bool shareSuggestions, string user, CancellationToken ct = default)
    {
        var org = Org;
        var row = await _db.CatalogOrgSettings.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.OrganizationId == org, ct);
        if (row is null)
        {
            row = new CatalogOrgSettings { OrganizationId = org };
            _db.CatalogOrgSettings.Add(row);
        }
        row.ShareSuggestions = shareSuggestions;
        row.ModifiedAt = DateTime.UtcNow;
        row.ModifiedBy = user;
        await _db.SaveChangesAsync(ct);
        return new CatalogSettingsDto(shareSuggestions);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>D-39 — the industry's categories that are not added automatically, themselves or through a parent.</summary>
    private async Task<List<int>> ManualOnlyCategoryIdsAsync(string industryCode, CancellationToken ct)
    {
        var categories = await _db.CatalogCategories.AsNoTracking().Where(c => c.IndustryCode == industryCode)
            .Select(c => new { c.Id, c.CategoryCode, c.ParentCategoryCode, c.AutoAddToNewOrganizations }).ToListAsync(ct);
        var byCode = categories.ToDictionary(c => c.CategoryCode, StringComparer.OrdinalIgnoreCase);

        return categories.Where(category =>
        {
            var seen = new HashSet<int>(); // parent codes are free text, so guard against a loop
            for (var c = category; c is not null && seen.Add(c.Id);
                 c = c.ParentCategoryCode is { } parent ? byCode.GetValueOrDefault(parent) : null)
                if (!c.AutoAddToNewOrganizations) return true;
            return false;
        }).Select(c => c.Id).ToList();
    }

    /// <summary>Active categories of the organization's industry; all of them when it has none (D-11).</summary>
    private async Task<IQueryable<CatalogCategory>> VisibleCategoriesAsync(Guid org, CancellationToken ct)
    {
        var industry = await OwnIndustryAsync(org, ct);

        var query = _db.CatalogCategories.AsNoTracking().Where(c => c.IsActive);
        if (!string.IsNullOrWhiteSpace(industry))
        {
            var code = industry.Trim().ToUpperInvariant();
            query = query.Where(c => c.IndustryCode == code);
        }
        return query;
    }

    private async Task<string?> OwnIndustryAsync(Guid org, CancellationToken ct) =>
        _setups is not null && (await _setups.GetAsync([org], ct)).TryGetValue(org, out var setup) ? setup.IndustryType : null;

    private async Task<CatalogCategory> FindVisibleCategoryAsync(Guid org, int id, CancellationToken ct) =>
        await (await VisibleCategoriesAsync(org, ct)).FirstOrDefaultAsync(c => c.Id == id, ct)
        ?? throw new NotFoundException("Catalog category not found.");

    private Task<List<CatalogProduct>> ActiveProductsAsync(int categoryId, CancellationToken ct, List<int>? only = null)
    {
        var products = _db.CatalogProducts.AsNoTracking().Include(p => p.Pharma)
            .Where(p => p.CatalogCategoryId == categoryId && p.Status == CatalogProductStatus.Active);
        if (only is not null) products = products.Where(p => only.Contains(p.Id));
        return products.OrderBy(p => p.Code).ToListAsync(ct);
    }

    /// <summary>Catalog product id → the organization's copy.</summary>
    private Task<Dictionary<int, int>> ImportsOfAsync(Guid org, List<int> catalogProductIds, CancellationToken ct) =>
        _db.CatalogProductImports.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.OrganizationId == org && catalogProductIds.Contains(i.CatalogProductId))
            .ToDictionaryAsync(i => i.CatalogProductId, i => i.TenantProductId, ct);

    internal async Task<string?> BaseCurrencyAsync(Guid org, CancellationToken ct) =>
        _currency is null ? null : await _currency.GetBaseCurrencyCodeAsync(org, ct);

    internal static bool SameCurrency(CatalogProduct product, string? organizationCurrency) =>
        product.CurrencyCode is not null && organizationCurrency is not null &&
        product.CurrencyCode.Equals(organizationCurrency, StringComparison.OrdinalIgnoreCase);

    /// <summary>D-10 — by code, then by name, else created.</summary>
    private async Task<int> ResolveTenantCategoryAsync(Guid org, CatalogCategory catalog, int userId, CancellationToken ct)
    {
        var mine = _db.ProductCategories.IgnoreQueryFilters().AsNoTracking().Where(c => c.OrganizationId == org);
        var found = await mine.Where(c => c.Code == catalog.CategoryCode).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct)
                    ?? await mine.Where(c => c.Name == catalog.CategoryName).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
        return found ?? await _inventory.CreateCategoryAsync(new CreateCategoryRequest
        {
            Code = catalog.CategoryCode,
            Name = catalog.CategoryName,
            Description = catalog.Description
        }, userId);
    }
}
