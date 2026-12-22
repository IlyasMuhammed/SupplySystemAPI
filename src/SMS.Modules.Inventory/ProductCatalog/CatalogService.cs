using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using SMS.Shared.Exceptions;
using SMS.Shared.Pagination;

namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>
/// A51 — the platform super admin's side of the product catalog. Catalog rows carry no organization, so there is no
/// tenant filter here; the controller is what keeps tenants out. Nothing here ever touches a tenant's product.
/// </summary>
internal sealed partial class CatalogService : ICatalogService
{
    private readonly InventoryDbContext _db;

    private readonly IIndustryCatalog? _industries;

    public CatalogService(InventoryDbContext db, IIndustryCatalog? industries = null)
    {
        _db = db;
        _industries = industries;
    }

    /// <summary>The industry whose default modules include Pharmacy (the built-in one, or one the super admin set up).</summary>
    internal async Task<bool> IsPharmacyIndustryAsync(string industryCode, CancellationToken ct) =>
        industryCode.Equals("PHARMACY", StringComparison.OrdinalIgnoreCase)
        || (_industries is not null && (await _industries.GetDefaultModulesAsync(industryCode, ct))?.Contains(ModuleCodes.Pharmacy) == true);

    [GeneratedRegex("^[A-Z0-9_-]+$")]
    private static partial Regex CodePattern();

    // ── Categories ───────────────────────────────────────────────────────────

    public async Task<List<CatalogCategoryDto>> ListCategoriesAsync(string? industryCode, CancellationToken ct = default)
    {
        var query = _db.CatalogCategories.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(industryCode))
        {
            var industry = industryCode.Trim().ToUpperInvariant();
            query = query.Where(c => c.IndustryCode == industry);
        }
        var rows = await query.OrderBy(c => c.IndustryCode).ThenBy(c => c.SortOrder).ThenBy(c => c.CategoryName).ToListAsync(ct);
        var pharmacy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var industry in rows.Select(r => r.IndustryCode).Distinct(StringComparer.OrdinalIgnoreCase))
            if (await IsPharmacyIndustryAsync(industry, ct)) pharmacy.Add(industry);
        return rows.Select(r => ToDto(r) with { HasMedicineFields = pharmacy.Contains(r.IndustryCode) }).ToList();
    }

    public async Task<CatalogCategoryDto> CreateCategoryAsync(CatalogCategoryRequest request, string user, CancellationToken ct = default)
    {
        var industry = Code(request.IndustryCode, "Industry code", 30);
        var code     = Code(request.CategoryCode, "Category code", 20);
        var name     = Required(request.CategoryName, "Category name", 100);

        if (await _db.CatalogCategories.AnyAsync(c => c.IndustryCode == industry && c.CategoryCode == code, ct))
            throw new ConflictException($"Category '{code}' already exists for {industry}.");

        var entity = new CatalogCategory
        {
            IndustryCode       = industry,
            CategoryCode       = code,
            CategoryName       = name,
            ParentCategoryCode = Optional(request.ParentCategoryCode, "Parent category code", 20)?.ToUpperInvariant(),
            Description        = Optional(request.Description, "Description", 200),
            IconName           = Optional(request.IconName, "Icon name", 50),
            IsActive           = request.IsActive ?? true,
            SortOrder          = request.SortOrder ?? 0,
            AutoAddToNewOrganizations = request.AutoAddToNewOrganizations ?? true,
            CreatedBy          = user
        };
        _db.CatalogCategories.Add(entity);
        await _db.SaveChangesAsync(ct);
        return ToDto(entity) with { HasMedicineFields = await IsPharmacyIndustryAsync(entity.IndustryCode, ct) };
    }

    public async Task<CatalogCategoryDto> UpdateCategoryAsync(int id, CatalogCategoryRequest request, string user, CancellationToken ct = default)
    {
        var entity = await FindCategoryAsync(id, ct);
        if (request.CategoryName is not null) entity.CategoryName = Required(request.CategoryName, "Category name", 100);
        if (request.ParentCategoryCode is not null) entity.ParentCategoryCode = Optional(request.ParentCategoryCode, "Parent category code", 20)?.ToUpperInvariant();
        if (request.Description is not null) entity.Description = Optional(request.Description, "Description", 200);
        if (request.IconName is not null) entity.IconName = Optional(request.IconName, "Icon name", 50);
        if (request.IsActive is { } active) entity.IsActive = active;
        if (request.SortOrder is { } sort) entity.SortOrder = sort;
        if (request.AutoAddToNewOrganizations is { } autoAdd) entity.AutoAddToNewOrganizations = autoAdd;
        entity.ModifiedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return ToDto(entity) with { HasMedicineFields = await IsPharmacyIndustryAsync(entity.IndustryCode, ct) };
    }

    public async Task DeleteCategoryAsync(int id, CancellationToken ct = default)
    {
        var entity = await FindCategoryAsync(id, ct);
        if (await _db.CatalogProducts.AnyAsync(p => p.CatalogCategoryId == id && p.Status != CatalogProductStatus.Deleted, ct))
            throw new ConflictException("Cannot delete a category with existing products.");
        // Deleted products are only hidden (D-13), and import records still point at them.
        if (await _db.CatalogProducts.AnyAsync(p => p.CatalogCategoryId == id, ct))
            throw new ConflictException("This category still holds deleted products. Make it inactive instead.");

        _db.CatalogCategories.Remove(entity);
        await _db.SaveChangesAsync(ct);
    }

    // ── Products ─────────────────────────────────────────────────────────────

    public async Task<PaginatedResponse<CatalogProductDto>> ListProductsAsync(CatalogProductFilter filter, CancellationToken ct = default)
    {
        var query = _db.CatalogProducts.AsNoTracking().Include(p => p.Category).Include(p => p.Pharma).AsQueryable();
        if (!string.IsNullOrWhiteSpace(filter.IndustryCode))
        {
            var industry = filter.IndustryCode.Trim().ToUpperInvariant();
            query = query.Where(p => p.Category.IndustryCode == industry);
        }
        if (filter.CategoryId is { } category) query = query.Where(p => p.CatalogCategoryId == category);
        query = string.IsNullOrWhiteSpace(filter.Status)
            ? query.Where(p => p.Status != CatalogProductStatus.Deleted)
            : query.Where(p => p.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(p => p.Name.Contains(term) || p.Code.Contains(term)
                || (p.Pharma != null && p.Pharma.GenericName != null && p.Pharma.GenericName.Contains(term)));
        }

        var page = Math.Max(1, filter.Page);
        var size = Math.Clamp(filter.PageSize, 1, 200);
        var total = await query.CountAsync(ct);
        var rows = await Sorted(query, filter.SortBy, filter.SortDesc)
            .Skip((page - 1) * size).Take(size).ToListAsync(ct);

        return new PaginatedResponse<CatalogProductDto>
        {
            Data = rows.Select(ToDto).ToList(),
            TotalRecords = total,
            Page = page,
            PageSize = size,
            TotalPages = (int)Math.Ceiling(total / (double)size)
        };
    }

    /// <summary>The id breaks ties, so a row never appears on two pages.</summary>
    private static IQueryable<CatalogProduct> Sorted(IQueryable<CatalogProduct> query, string? by, bool desc)
    {
        IOrderedQueryable<CatalogProduct> Order<T>(System.Linq.Expressions.Expression<Func<CatalogProduct, T>> key) =>
            desc ? query.OrderByDescending(key) : query.OrderBy(key);

        var ordered = by?.Trim().ToLowerInvariant() switch
        {
            "code" => Order(p => p.Code),
            "name" => Order(p => p.Name),
            "imports" => Order(p => p.ImportCount),
            "status" => Order(p => p.Status),
            "category" => Order(p => p.Category.CategoryName).ThenBy(p => p.Code),
            _ => query.OrderBy(p => p.Category.CategoryName).ThenBy(p => p.Code)
        };
        return ordered.ThenBy(p => p.Id);
    }

    public async Task<CatalogProductDto> GetProductAsync(int id, CancellationToken ct = default) =>
        ToDto(await FindProductAsync(id, ct));

    public async Task<CatalogProductDto> CreateProductAsync(CatalogProductRequest request, string user, CancellationToken ct = default)
    {
        var category = await FindCategoryAsync(request.CatalogCategoryId, ct);
        var entity = await BuildProductAsync(request, category, user, new HashSet<string>(StringComparer.OrdinalIgnoreCase), ct);
        _db.CatalogProducts.Add(entity);
        await _db.SaveChangesAsync(ct);
        await RecountAsync(category.Id, ct);
        return await GetProductAsync(entity.Id, ct);
    }

    public async Task<int> BulkCreateProductsAsync(List<CatalogProductRequest> products, string user, CancellationToken ct = default)
    {
        if (products is not { Count: > 0 }) throw new BadRequestException("No products were sent.");
        if (products.Count > 1000) throw new BadRequestException("At most 1000 products can be added at once.");

        var categoryIds = products.Select(p => p.CatalogCategoryId).Distinct().ToList();
        var categories = await _db.CatalogCategories.Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var taken = categoryIds.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        var errors = new List<string>();
        var built = new List<CatalogProduct>();

        for (var i = 0; i < products.Count; i++)
        {
            try
            {
                if (!categories.TryGetValue(products[i].CatalogCategoryId, out var category))
                    throw new BadRequestException("The category does not exist.");
                built.Add(await BuildProductAsync(products[i], category, user, taken[category.Id], ct));
            }
            catch (Exception ex) when (ex is BadRequestException or ConflictException)
            {
                errors.Add($"Item {i + 1}: {ex.Message}");
            }
        }

        if (errors.Count > 0)
            throw new BadRequestException($"Nothing was added. {string.Join(" ", errors.Take(20))}");

        _db.CatalogProducts.AddRange(built);
        await _db.SaveChangesAsync(ct);
        foreach (var id in categoryIds) await RecountAsync(id, ct);
        return built.Count;
    }

    public async Task<CatalogProductDto> UpdateProductAsync(int id, CatalogProductRequest request, string user, CancellationToken ct = default)
    {
        var entity = await FindProductAsync(id, ct);
        if (entity.Status == CatalogProductStatus.Deleted)
            throw new ConflictException("Restore the product before editing it.");

        var previousCategory = entity.CatalogCategoryId;
        var targetCategory = request.CatalogCategoryId > 0 ? request.CatalogCategoryId : previousCategory;
        var category = await FindCategoryAsync(targetCategory, ct);
        var code = string.IsNullOrWhiteSpace(request.Code) ? entity.Code : Code(request.Code, "Code", 30);
        if (await _db.CatalogProducts.AnyAsync(p => p.Id != id && p.CatalogCategoryId == targetCategory && p.Code == code, ct))
            throw new ConflictException($"Code '{code}' is already used in this category.");

        Apply(entity, request);
        entity.CatalogCategoryId = targetCategory;
        entity.Category = category;
        entity.Code = code;
        entity.ModifiedAt = DateTime.UtcNow;
        entity.ModifiedBy = user;
        await _db.SaveChangesAsync(ct);

        if (previousCategory != targetCategory)
        {
            await RecountAsync(previousCategory, ct);
            await RecountAsync(targetCategory, ct);
        }
        return ToDto(entity);
    }

    public async Task DeleteProductAsync(int id, string user, CancellationToken ct = default)
    {
        var entity = await FindProductAsync(id, ct);
        if (entity.Status == CatalogProductStatus.Deleted) return;

        entity.Status = CatalogProductStatus.Deleted;
        entity.IsActive = false;
        entity.DeletedAt = DateTime.UtcNow;
        entity.DeletedBy = user;
        await _db.SaveChangesAsync(ct);
        await RecountAsync(entity.CatalogCategoryId, ct);
    }

    public async Task<CatalogProductDto> RestoreProductAsync(int id, string user, CancellationToken ct = default)
    {
        var entity = await FindProductAsync(id, ct);
        if (entity.Status != CatalogProductStatus.Deleted)
            throw new ConflictException("The product is not deleted.");

        entity.Status = CatalogProductStatus.Active;
        entity.IsActive = true;
        entity.DeletedAt = null;
        entity.DeletedBy = null;
        entity.ModifiedAt = DateTime.UtcNow;
        entity.ModifiedBy = user;
        await _db.SaveChangesAsync(ct);
        await RecountAsync(entity.CatalogCategoryId, ct);
        return ToDto(entity);
    }

    // ── Stats ────────────────────────────────────────────────────────────────

    public async Task<CatalogStatsDto> GetStatsAsync(CancellationToken ct = default)
    {
        var imports = _db.CatalogProductImports.IgnoreQueryFilters().AsNoTracking();

        var top = await _db.CatalogCategories.AsNoTracking()
            .Select(c => new CategoryStatDto(c.Id, c.CategoryName, c.IndustryCode, c.ProductCount,
                c.Products.Sum(p => (int?)p.ImportCount) ?? 0))
            .ToListAsync(ct);

        var recentImports = await imports.OrderByDescending(i => i.ImportedAt).Take(10)
            .Select(i => new { i.CatalogProduct.Name, i.ImportedAt }).ToListAsync(ct);
        var recentSuggestions = await _db.CatalogSuggestions.AsNoTracking().OrderByDescending(s => s.CreatedAt).Take(10)
            .Select(s => new { s.ProductName, s.SourceOrgName, s.CreatedAt }).ToListAsync(ct);

        return new CatalogStatsDto
        {
            TotalCategories    = top.Count,
            TotalProducts      = await _db.CatalogProducts.CountAsync(p => p.Status != CatalogProductStatus.Deleted, ct),
            TotalImports       = await _db.CatalogProducts.SumAsync(p => (int?)p.ImportCount, ct) ?? 0,
            PendingSuggestions = await _db.CatalogSuggestions.CountAsync(s => s.Status == CatalogSuggestionStatus.Pending, ct),
            TopCategories      = top.OrderByDescending(c => c.ImportCount).ThenBy(c => c.CategoryName).Take(5).ToList(),
            RecentActivity     = recentImports.Select(i => new CatalogActivityDto("Import", $"{i.Name} was imported", i.ImportedAt))
                .Concat(recentSuggestions.Select(s => new CatalogActivityDto("Suggestion", $"{s.SourceOrgName} suggested {s.ProductName}", s.CreatedAt)))
                .OrderByDescending(a => a.At).Take(10).ToList()
        };
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    internal async Task<CatalogProduct> BuildProductAsync(CatalogProductRequest request, CatalogCategory category, string user,
        HashSet<string> codesTakenInBatch, CancellationToken ct)
    {
        var code = string.IsNullOrWhiteSpace(request.Code)
            ? await NextCodeAsync(category, codesTakenInBatch, ct)
            : Code(request.Code, "Code", 30);

        if (!codesTakenInBatch.Add(code) ||
            await _db.CatalogProducts.AnyAsync(p => p.CatalogCategoryId == category.Id && p.Code == code, ct))
            throw new ConflictException($"Code '{code}' is already used in this category.");

        var entity = new CatalogProduct { CatalogCategoryId = category.Id, Code = code, CreatedBy = user };
        Apply(entity, request);
        return entity;
    }

    /// <summary>"{category}-001", the first number the category does not use yet.</summary>
    internal async Task<string> NextCodeAsync(CatalogCategory category, HashSet<string> alsoTaken, CancellationToken ct)
    {
        var used = (await _db.CatalogProducts.Where(p => p.CatalogCategoryId == category.Id).Select(p => p.Code).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var n = used.Count + 1; ; n++)
        {
            var candidate = $"{category.CategoryCode}-{n:000}";
            if (!used.Contains(candidate) && !alsoTaken.Contains(candidate)) return candidate;
        }
    }

    private static void Apply(CatalogProduct entity, CatalogProductRequest request)
    {
        entity.Name           = Required(request.Name, "Name", 200);
        entity.Description    = Optional(request.Description, "Description", 500);
        entity.DefaultUomCode = Required(request.DefaultUomCode, "Unit of measure", 10).ToUpperInvariant();

        if (request.DefaultSalePrice < 0 || request.DefaultCostPrice < 0)
            throw new BadRequestException("Prices cannot be negative.");
        var currency = Optional(request.CurrencyCode, "Currency code", 3)?.ToUpperInvariant();
        if ((request.DefaultSalePrice is not null || request.DefaultCostPrice is not null || request.Mrp is not null) && currency is not { Length: 3 })
            throw new BadRequestException("Give a three-letter currency code with the prices.");
        entity.DefaultSalePrice = request.DefaultSalePrice;
        entity.DefaultCostPrice = request.DefaultCostPrice;
        entity.Mrp              = MrpRules.Check(request.DefaultSalePrice, request.Mrp);
        entity.CurrencyCode     = currency;

        if (request.DefaultMinStock < 0 || request.DefaultReorderQty < 0)
            throw new BadRequestException("Stock levels cannot be negative.");
        entity.DefaultTaxCode    = Optional(request.DefaultTaxCode, "Tax code", 10);
        entity.DefaultBarcode    = Optional(request.DefaultBarcode, "Barcode", 50);
        entity.Brand             = Optional(request.Brand, "Brand", 100);
        entity.Manufacturer      = Optional(request.Manufacturer, "Manufacturer", 100);
        entity.Tags              = Optional(request.Tags, "Tags", 500);
        entity.DefaultMinStock   = request.DefaultMinStock;
        entity.DefaultReorderQty = request.DefaultReorderQty;
        // Dropping the reference deletes the row: it cannot exist without its product.
        if (request.Medicine is not null) entity.Pharma = request.Medicine.ApplyTo(entity.Pharma);

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var status = new[] { CatalogProductStatus.Active, CatalogProductStatus.Draft, CatalogProductStatus.Deprecated }
                .FirstOrDefault(s => s.Equals(request.Status.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new BadRequestException("Status must be Active, Draft or Deprecated.");
            entity.Status = status;
        }
        entity.IsActive = entity.Status == CatalogProductStatus.Active;
    }

    internal async Task RecountAsync(int categoryId, CancellationToken ct)
    {
        var category = await _db.CatalogCategories.FirstOrDefaultAsync(c => c.Id == categoryId, ct);
        if (category is null) return;
        category.ProductCount = await _db.CatalogProducts
            .CountAsync(p => p.CatalogCategoryId == categoryId && p.Status != CatalogProductStatus.Deleted, ct);
        await _db.SaveChangesAsync(ct);
    }

    private async Task<CatalogCategory> FindCategoryAsync(int id, CancellationToken ct) =>
        await _db.CatalogCategories.FirstOrDefaultAsync(c => c.Id == id, ct)
        ?? throw new NotFoundException("Catalog category not found.");

    private async Task<CatalogProduct> FindProductAsync(int id, CancellationToken ct) =>
        await _db.CatalogProducts.Include(p => p.Category).Include(p => p.Pharma).FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw new NotFoundException("Catalog product not found.");

    private static string Required(string? value, string label, int max) =>
        Optional(value, label, max) ?? throw new BadRequestException($"{label} is required.");

    private static string? Optional(string? value, string label, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > max) throw new BadRequestException($"{label} can be at most {max} characters.");
        return text;
    }

    private static string Code(string? value, string label, int max)
    {
        var code = Required(value, label, max).ToUpperInvariant();
        return CodePattern().IsMatch(code) ? code
            : throw new BadRequestException($"{label} may contain letters, digits, '-' and '_' only.");
    }

    private static CatalogCategoryDto ToDto(CatalogCategory c) => new()
    {
        Id = c.Id, IndustryCode = c.IndustryCode, CategoryCode = c.CategoryCode, CategoryName = c.CategoryName,
        ParentCategoryCode = c.ParentCategoryCode, Description = c.Description, IconName = c.IconName,
        ProductCount = c.ProductCount, IsActive = c.IsActive, SortOrder = c.SortOrder,
        AutoAddToNewOrganizations = c.AutoAddToNewOrganizations
    };

    private static CatalogProductDto ToDto(CatalogProduct p) => new()
    {
        Id = p.Id, Uuid = p.Uuid, CatalogCategoryId = p.CatalogCategoryId, Code = p.Code, Name = p.Name,
        Description = p.Description, CategoryName = p.Category?.CategoryName ?? "", IndustryCode = p.Category?.IndustryCode ?? "",
        DefaultUomCode = p.DefaultUomCode, DefaultSalePrice = p.DefaultSalePrice, DefaultCostPrice = p.DefaultCostPrice, Mrp = p.Mrp,
        CurrencyCode = p.CurrencyCode, DefaultTaxCode = p.DefaultTaxCode, DefaultBarcode = p.DefaultBarcode, Brand = p.Brand,
        Manufacturer = p.Manufacturer, Tags = p.Tags, DefaultMinStock = p.DefaultMinStock, DefaultReorderQty = p.DefaultReorderQty,
        ImportCount = p.ImportCount, SourceTenantName = p.SourceTenantName, Status = p.Status,
        Medicine = MedicineDetails.Of(p.Pharma)
    };
}
