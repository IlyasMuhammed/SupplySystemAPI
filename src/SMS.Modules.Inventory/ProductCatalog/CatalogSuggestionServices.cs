using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using SMS.Shared.Pagination;

namespace SMS.Modules.Inventory.ProductCatalog;

public sealed record DuplicateCheckResult(bool HasMatch, int? MatchingCatalogProductId, string? MatchingProductName, double MatchConfidence);

public sealed record CatalogSuggestionDto
{
    public int Id { get; init; }
    public string SourceOrgName { get; init; } = "";
    public string ProductName { get; init; } = "";
    public string? ProductCode { get; init; }
    public string? IndustryCode { get; init; }
    public string? ProductDescription { get; init; }
    public string CategoryCode { get; init; } = "";
    public string? CategoryName { get; init; }
    public string? SubCategoryName { get; init; }
    public string UomCode { get; init; } = "";
    public string? Barcode { get; init; }
    public string? Brand { get; init; }
    public int? SuggestedCatalogCategoryId { get; init; }
    public string Status { get; init; } = "";
    public DateTime CreatedAt { get; init; }
    public string? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ReviewNote { get; init; }
    public int? ApprovedCatalogProductId { get; init; }
    public bool HasPotentialDuplicate { get; init; }
    public string? DuplicateMatchName { get; init; }
    public int? DuplicateMatchId { get; init; }
}

public sealed class ApproveSuggestionRequest
{
    public int CatalogCategoryId { get; set; }
    /// <summary>Needed when the tenant's product had no unit, or one longer than the catalog's 10 characters.</summary>
    public string? DefaultUomCode { get; set; }
    public string? ReviewNote { get; set; }
}

public sealed class ReviewSuggestionRequest
{
    public string? ReviewNote { get; set; }
}

public sealed class DuplicateSuggestionRequest
{
    public int ExistingCatalogProductId { get; set; }
}

public sealed class BulkSuggestionRequest
{
    public List<int> SuggestionIds { get; set; } = [];
    public int CatalogCategoryId { get; set; }
    public string? Reason { get; set; }
}

public sealed record SuggestedSubCategoryDto(string Name, int ProductCount);

/// <summary>A tenant category the catalog does not have yet, as the open suggestions use it.</summary>
public sealed record SuggestedCategoryDto
{
    public string? IndustryCode { get; init; }
    public string CategoryCode { get; init; } = "";
    public string CategoryName { get; init; } = "";
    public int ProductCount { get; init; }
    public int OrganizationCount { get; init; }
    public List<SuggestedSubCategoryDto> SubCategories { get; init; } = [];
    /// <summary>The code the catalog category would get: the tenant's, cleaned to letters, digits, - and _.</summary>
    public string ProposedCode { get; init; } = "";
    /// <summary>A catalog category of the same industry with this name already, to link to instead of creating.</summary>
    public int? MatchingCatalogCategoryId { get; init; }
    public string? MatchingCatalogCategoryName { get; init; }
    /// <summary>How alike the names are, 0.8 to 1; 1 means the same words.</summary>
    public double MatchScore { get; init; }
}

public sealed class ApproveSuggestedCategoryRequest
{
    public string? IndustryCode { get; set; }
    /// <summary>The tenant's category code, which identifies the group.</summary>
    public string CategoryCode { get; set; } = "";
    /// <summary>Link to this existing catalog category instead of creating one.</summary>
    public int? ExistingCatalogCategoryId { get; set; }
    public string? NewCategoryCode { get; set; }
    public string? NewCategoryName { get; set; }
    /// <summary>Also create the tenants' sub-categories as children of the category.</summary>
    public bool IncludeSubCategories { get; set; }
}

public sealed record ApproveSuggestedCategoryResult(int CatalogCategoryId, string CategoryCode, string CategoryName, bool Created,
    int SubCategoriesCreated, int SuggestionsLinked);

public sealed record BulkSuggestionResult(int Done, List<string> Failures);

public sealed record OrgSuggestionCount(string OrgName, int Count);

public sealed record SuggestionStatsDto(int Pending, int ApprovedThisMonth, int RejectedThisMonth, List<OrgSuggestionCount> TopContributors);

/// <summary>A51 §4.4 — offers a tenant's new product to the catalog, when the organization shares (D-4).</summary>
public interface ICatalogSuggestionAutoService
{
    Task SuggestProductAsync(int productId, CancellationToken ct = default);
    /// <summary>Brings a suggestion still open for review up to date after the tenant edits the product.</summary>
    Task RefreshSuggestionAsync(int productId, CancellationToken ct = default);
    Task RefreshSuggestionForVariantAsync(Guid variantUuid, CancellationToken ct = default);
    Task<DuplicateCheckResult> CheckDuplicateAsync(string productName, string? categoryCode, string? industryCode = null, CancellationToken ct = default);
}

public interface ICatalogSuggestionService
{
    Task<PaginatedResponse<CatalogSuggestionDto>> ListAsync(string? status, string? categoryCode, int page, int pageSize, CancellationToken ct = default);
    Task<CatalogProductDto> ApproveAsync(int id, ApproveSuggestionRequest request, string user, CancellationToken ct = default);
    Task RejectAsync(int id, string? reviewNote, string user, CancellationToken ct = default);
    Task MarkDuplicateAsync(int id, int existingCatalogProductId, string user, CancellationToken ct = default);
    Task IgnoreAsync(int id, string user, CancellationToken ct = default);
    Task<BulkSuggestionResult> BulkApproveAsync(List<int> ids, int catalogCategoryId, string user, CancellationToken ct = default);
    Task<BulkSuggestionResult> BulkRejectAsync(List<int> ids, string? reason, string user, CancellationToken ct = default);
    Task<SuggestionStatsDto> GetStatsAsync(CancellationToken ct = default);
    Task<List<SuggestedCategoryDto>> ListSuggestedCategoriesAsync(CancellationToken ct = default);
    Task<ApproveSuggestedCategoryResult> ApproveSuggestedCategoryAsync(ApproveSuggestedCategoryRequest request, string user, CancellationToken ct = default);
}

internal sealed class CatalogSuggestionAutoService : ICatalogSuggestionAutoService
{
    private readonly InventoryDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IOrganizationNameLookup? _names;

    private readonly IOrganizationSetupSummaries? _setups;

    public CatalogSuggestionAutoService(InventoryDbContext db, ITenantContext tenant, IOrganizationNameLookup? names = null,
        IOrganizationSetupSummaries? setups = null)
    {
        _setups = setups;
        _db = db;
        _tenant = tenant;
        _names = names;
    }

    public async Task SuggestProductAsync(int productId, CancellationToken ct = default)
    {
        var org = _tenant.OrganizationId;
        if (!await SharesAsync(org, ct)) return;

        var product = await LoadProductAsync(org, productId, ct);
        if (product is null || product.IsCatalogImport || product.SuggestedToCatalog) return;
        if (await _db.CatalogSuggestions.AnyAsync(s => s.SourceOrgId == org && s.SourceProductId == productId, ct)) return;

        var suggestion = new CatalogSuggestion
        {
            SourceOrgId     = org,
            SourceOrgName   = Cut(_names is null ? null : await _names.GetNameAsync(org, ct), 200) ?? "Unknown organization",
            SourceProductId = productId
        };
        await CopyAsync(suggestion, product, ct);
        _db.CatalogSuggestions.Add(suggestion);
        await _db.SaveChangesAsync(ct);

        // Directly in the database: the tenant's product has not changed in any way it should hear about.
        var now = DateTime.UtcNow;
        await _db.Products.IgnoreQueryFilters().Where(p => p.Id == productId && p.OrganizationId == org)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SuggestedToCatalog, true).SetProperty(p => p.SuggestedAt, now), ct);
    }

    public async Task RefreshSuggestionAsync(int productId, CancellationToken ct = default)
    {
        var org = _tenant.OrganizationId;
        if (!await SharesAsync(org, ct)) return;

        // Approved and rejected suggestions stay as reviewed: a later tenant edit must not reach the shared catalog.
        var suggestion = await _db.CatalogSuggestions.FirstOrDefaultAsync(s => s.SourceOrgId == org && s.SourceProductId == productId
            && s.Status != CatalogSuggestionStatus.Approved && s.Status != CatalogSuggestionStatus.Rejected, ct);
        if (suggestion is null) return;
        var product = await LoadProductAsync(org, productId, ct);
        if (product is null) return;

        await CopyAsync(suggestion, product, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task RefreshSuggestionForVariantAsync(Guid variantUuid, CancellationToken ct = default)
    {
        var org = _tenant.OrganizationId;
        var productId = await _db.ProductVariants.IgnoreQueryFilters()
            .Where(v => v.Uuid == variantUuid && v.Product.OrganizationId == org)
            .Select(v => (int?)v.ProductId).FirstOrDefaultAsync(ct);
        if (productId is { } id) await RefreshSuggestionAsync(id, ct);
    }

    private async Task<bool> SharesAsync(Guid org, CancellationToken ct) =>
        org != Guid.Empty
        && await _db.CatalogOrgSettings.IgnoreQueryFilters().AnyAsync(s => s.OrganizationId == org && s.ShareSuggestions, ct);

    private Task<Product?> LoadProductAsync(Guid org, int productId, CancellationToken ct) =>
        _db.Products.IgnoreQueryFilters().AsNoTracking()
            .Include(p => p.Category).Include(p => p.SubCategory).Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == productId && p.OrganizationId == org, ct);

    private async Task CopyAsync(CatalogSuggestion suggestion, Product product, CancellationToken ct)
    {
        var categoryCode = product.Category?.Code ?? "";
        var org = suggestion.SourceOrgId;
        var industry = product.IndustryCode
            ?? (_setups is not null && (await _setups.GetAsync([org], ct)).TryGetValue(org, out var setup)
                ? setup.IndustryType?.Trim().ToUpperInvariant() : null);

        suggestion.ProductName        = product.Name;
        suggestion.ProductCode        = product.Sku;
        suggestion.ProductDescription = Cut(product.Description, 500);
        var sameCategory = suggestion.CategoryCode == categoryCode && suggestion.IndustryCode == industry;
        suggestion.CategoryCode       = categoryCode;
        suggestion.CategoryName       = Cut(product.Category?.Name, 100);
        suggestion.SubCategoryName    = Cut(product.SubCategory?.Name, 100);
        suggestion.IndustryCode       = industry;
        // The catalog category the super admin's approval starts on: the same code in the same industry. A link made from
        // the inbox (a category approved there) stays while the tenant keeps the product in that category.
        // In order: the standard category the tenant made its own from, the same code, a category of nearly the same name.
        suggestion.SuggestedCatalogCategoryId = await LinkedStandardCategoryAsync(product.Category?.CatalogCategoryId, ct)
            ?? await _db.CatalogCategories.AsNoTracking()
                .Where(c => c.IndustryCode == industry && c.CategoryCode == categoryCode)
                .Select(c => (int?)c.Id).FirstOrDefaultAsync(ct)
            ?? await SameNameCategoryAsync(industry, suggestion.CategoryName, ct)
            ?? (sameCategory ? suggestion.SuggestedCatalogCategoryId : null);
        suggestion.UomCode            = product.UomCode ?? "";
        suggestion.Barcode            = Cut(product.Variants.FirstOrDefault(v => v.IsDefault)?.Barcode, 50);
        suggestion.Brand              = product.Brand;
        // No price is copied (D-5). A status the super admin chose is left alone.
        if (suggestion.ReviewedAt is null)
            suggestion.Status = (await CheckDuplicateAsync(product.Name, categoryCode, industry, ct)).HasMatch
                ? CatalogSuggestionStatus.Duplicate : CatalogSuggestionStatus.Pending;
    }

    private async Task<int?> LinkedStandardCategoryAsync(int? id, CancellationToken ct) =>
        id is null ? null : await _db.CatalogCategories.AsNoTracking().Where(c => c.Id == id && c.IsActive).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);

    private async Task<int?> SameNameCategoryAsync(string? industry, string? name, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(industry) || string.IsNullOrWhiteSpace(name)) return null;
        var candidates = await _db.CatalogCategories.AsNoTracking().Where(c => c.IndustryCode == industry && c.IsActive)
            .Select(c => new CatalogCategoryMatcher.Named(c.Id, c.CategoryName)).ToListAsync(ct);
        var (best, score) = CatalogCategoryMatcher.Best(candidates, name);
        return best is not null && score >= CatalogCategoryMatcher.Certain ? best.Id : null;
    }

    public async Task<DuplicateCheckResult> CheckDuplicateAsync(string productName, string? categoryCode, string? industryCode = null,
        CancellationToken ct = default)
    {
        var candidates = await CatalogCandidates.LoadAsync(_db, ct);
        return CatalogCandidates.Match(candidates, productName, categoryCode, industryCode);
    }

    private static string? Cut(string? value, int max) => value is { Length: var n } && n > max ? value[..max] : value;
}

internal static class CatalogCandidates
{
    internal sealed record Candidate(int Id, string Name, string CategoryCode, string IndustryCode);

    public static Task<List<Candidate>> LoadAsync(InventoryDbContext db, CancellationToken ct) =>
        db.CatalogProducts.AsNoTracking().Where(p => p.Status != CatalogProductStatus.Deleted)
            .Select(p => new Candidate(p.Id, p.Name, p.Category.CategoryCode, p.Category.IndustryCode)).ToListAsync(ct);

    /// <summary>Only within the product's industry when it has one; there, within the same category code when the catalog has it.</summary>
    public static DuplicateCheckResult Match(List<Candidate> all, string name, string? categoryCode, string? industryCode)
    {
        if (!string.IsNullOrWhiteSpace(industryCode))
            all = all.Where(c => c.IndustryCode.Equals(industryCode, StringComparison.OrdinalIgnoreCase)).ToList();
        var inCategory = all.Where(c => c.CategoryCode.Equals(categoryCode ?? "", StringComparison.OrdinalIgnoreCase)).ToList();
        var best = (inCategory.Count > 0 ? inCategory : all)
            .Select(c => (Candidate: c, Score: CatalogSimilarity.Score(name, c.Name)))
            .OrderByDescending(x => x.Score).FirstOrDefault();

        return best.Candidate is not null && best.Score >= CatalogSimilarity.Threshold
            ? new DuplicateCheckResult(true, best.Candidate.Id, best.Candidate.Name, Math.Round(best.Score, 3))
            : new DuplicateCheckResult(false, null, null, Math.Round(best.Score, 3));
    }
}

/// <summary>A51 §4.2 — the super admin's review of suggestions. Nothing here touches the tenant's product (BR-51-010).</summary>
internal sealed class CatalogSuggestionService : ICatalogSuggestionService
{
    /// <summary>What can still be decided. An automatic Duplicate or an Ignored one can be reconsidered.</summary>
    private static readonly string[] Open = [CatalogSuggestionStatus.Pending, CatalogSuggestionStatus.Duplicate, CatalogSuggestionStatus.Ignored];

    private readonly InventoryDbContext _db;
    private readonly CatalogService _catalog;

    public CatalogSuggestionService(InventoryDbContext db, CatalogService catalog)
    {
        _db = db;
        _catalog = catalog;
    }

    public async Task<PaginatedResponse<CatalogSuggestionDto>> ListAsync(string? status, string? categoryCode, int page, int pageSize,
        CancellationToken ct = default)
    {
        var query = _db.CatalogSuggestions.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(s => s.Status == status);
        if (!string.IsNullOrWhiteSpace(categoryCode)) query = query.Where(s => s.CategoryCode == categoryCode);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var candidates = await CatalogCandidates.LoadAsync(_db, ct);

        return new PaginatedResponse<CatalogSuggestionDto>
        {
            Data = rows.Select(s =>
            {
                // An approved suggestion would only match the product made from it.
                var match = s.Status == CatalogSuggestionStatus.Approved
                    ? new DuplicateCheckResult(false, null, null, 0)
                    : CatalogCandidates.Match(candidates, s.ProductName, s.CategoryCode, s.IndustryCode);
                return new CatalogSuggestionDto
                {
                    Id = s.Id, SourceOrgName = s.SourceOrgName, ProductName = s.ProductName, ProductCode = s.ProductCode,
                    ProductDescription = s.ProductDescription, CategoryCode = s.CategoryCode, CategoryName = s.CategoryName,
                    SubCategoryName = s.SubCategoryName, IndustryCode = s.IndustryCode, UomCode = s.UomCode,
                    Barcode = s.Barcode, Brand = s.Brand, SuggestedCatalogCategoryId = s.SuggestedCatalogCategoryId,
                    Status = s.Status, CreatedAt = s.CreatedAt, ReviewedBy = s.ReviewedBy, ReviewedAt = s.ReviewedAt,
                    ReviewNote = s.ReviewNote, ApprovedCatalogProductId = s.ApprovedCatalogProductId,
                    HasPotentialDuplicate = match.HasMatch, DuplicateMatchName = match.MatchingProductName,
                    DuplicateMatchId = match.MatchingCatalogProductId
                };
            }).ToList(),
            TotalRecords = total,
            Page = page,
            PageSize = pageSize,
            TotalPages = (int)Math.Ceiling(total / (double)pageSize)
        };
    }

    public async Task<CatalogProductDto> ApproveAsync(int id, ApproveSuggestionRequest request, string user, CancellationToken ct = default)
    {
        var suggestion = await FindOpenAsync(id, ct);
        var category = await _db.CatalogCategories.FirstOrDefaultAsync(c => c.Id == request.CatalogCategoryId, ct)
            ?? throw new NotFoundException("Catalog category not found.");
        var unit = string.IsNullOrWhiteSpace(request.DefaultUomCode) ? suggestion.UomCode : request.DefaultUomCode;
        if (string.IsNullOrWhiteSpace(unit) || unit.Trim().Length > 10)
            throw new BadRequestException("Choose a unit of measure of at most 10 characters for this product.");

        var product = await _catalog.BuildProductAsync(new CatalogProductRequest
        {
            CatalogCategoryId = category.Id,
            Name = suggestion.ProductName,
            Description = suggestion.ProductDescription,
            DefaultUomCode = unit,
            DefaultBarcode = suggestion.Barcode,
            Brand = suggestion.Brand
        }, category, user, new HashSet<string>(StringComparer.OrdinalIgnoreCase), ct);
        product.SourceSuggestionId = suggestion.Id;
        product.SourceTenantName = suggestion.SourceOrgName;

        _db.CatalogProducts.Add(product);
        Review(suggestion, CatalogSuggestionStatus.Approved, user, request.ReviewNote);
        suggestion.SuggestedCatalogCategoryId = category.Id;
        suggestion.ApprovedCatalogProduct = product;
        await _db.SaveChangesAsync(ct);
        await _catalog.RecountAsync(category.Id, ct);
        return await _catalog.GetProductAsync(product.Id, ct);
    }

    public async Task RejectAsync(int id, string? reviewNote, string user, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reviewNote)) throw new BadRequestException("Give a reason for rejecting the suggestion.");
        Review(await FindOpenAsync(id, ct), CatalogSuggestionStatus.Rejected, user, reviewNote);
        await _db.SaveChangesAsync(ct);
    }

    public async Task MarkDuplicateAsync(int id, int existingCatalogProductId, string user, CancellationToken ct = default)
    {
        var suggestion = await FindOpenAsync(id, ct);
        var existing = await _db.CatalogProducts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == existingCatalogProductId, ct)
            ?? throw new NotFoundException("Catalog product not found.");
        Review(suggestion, CatalogSuggestionStatus.Duplicate, user, $"Duplicate of {existing.Code} {existing.Name}");
        await _db.SaveChangesAsync(ct);
    }

    public async Task IgnoreAsync(int id, string user, CancellationToken ct = default)
    {
        Review(await FindOpenAsync(id, ct), CatalogSuggestionStatus.Ignored, user, null);
        await _db.SaveChangesAsync(ct);
    }

    public Task<BulkSuggestionResult> BulkApproveAsync(List<int> ids, int catalogCategoryId, string user, CancellationToken ct = default) =>
        BulkAsync(ids, id => ApproveAsync(id, new ApproveSuggestionRequest { CatalogCategoryId = catalogCategoryId }, user, ct));

    public Task<BulkSuggestionResult> BulkRejectAsync(List<int> ids, string? reason, string user, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BadRequestException("Give a reason for rejecting the suggestions.");
        return BulkAsync(ids, id => RejectAsync(id, reason, user, ct));
    }

    public async Task<SuggestionStatsDto> GetStatsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var month = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var all = _db.CatalogSuggestions.AsNoTracking();
        var top = await all.GroupBy(s => s.SourceOrgName)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).Take(5).ToListAsync(ct);

        return new SuggestionStatsDto(
            await all.CountAsync(s => s.Status == CatalogSuggestionStatus.Pending, ct),
            await all.CountAsync(s => s.Status == CatalogSuggestionStatus.Approved && s.ReviewedAt >= month, ct),
            await all.CountAsync(s => s.Status == CatalogSuggestionStatus.Rejected && s.ReviewedAt >= month, ct),
            top.Select(x => new OrgSuggestionCount(x.Name, x.Count)).ToList());
    }

    public async Task<List<SuggestedCategoryDto>> ListSuggestedCategoriesAsync(CancellationToken ct = default)
    {
        var rows = await _db.CatalogSuggestions.AsNoTracking()
            .Where(s => Open.Contains(s.Status) && s.SuggestedCatalogCategoryId == null && s.CategoryCode != "")
            .Select(s => new { s.IndustryCode, s.CategoryCode, s.CategoryName, s.SubCategoryName, s.SourceOrgId }).ToListAsync(ct);
        var catalog = await _db.CatalogCategories.AsNoTracking().Select(c => new { c.Id, c.IndustryCode, c.CategoryName }).ToListAsync(ct);

        return rows.GroupBy(r => (Industry: r.IndustryCode ?? "", Code: r.CategoryCode))
            .Select(g =>
            {
                var name = g.Select(r => r.CategoryName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? g.Key.Code;
                var (best, score) = CatalogCategoryMatcher.Best(
                    catalog.Where(c => c.IndustryCode.Equals(g.Key.Industry, StringComparison.OrdinalIgnoreCase)).Select(c => new CatalogCategoryMatcher.Named(c.Id, c.CategoryName)), name);
                var match = best is not null && score >= CatalogCategoryMatcher.Likely ? best : null;
                return new SuggestedCategoryDto
                {
                    IndustryCode = g.Key.Industry == "" ? null : g.Key.Industry,
                    CategoryCode = g.Key.Code,
                    CategoryName = name,
                    ProductCount = g.Count(),
                    OrganizationCount = g.Select(r => r.SourceOrgId).Distinct().Count(),
                    SubCategories = g.Where(r => !string.IsNullOrWhiteSpace(r.SubCategoryName)).GroupBy(r => r.SubCategoryName!.Trim())
                        .Select(s => new SuggestedSubCategoryDto(s.Key, s.Count())).OrderByDescending(s => s.ProductCount).ToList(),
                    ProposedCode = CleanCode(g.Key.Code, 20),
                    MatchingCatalogCategoryId = match?.Id,
                    MatchingCatalogCategoryName = match?.Name,
                    MatchScore = match is null ? 0 : Math.Round(score, 2)
                };
            })
            .OrderByDescending(c => c.ProductCount).ThenBy(c => c.CategoryName).ToList();
    }

    public async Task<ApproveSuggestedCategoryResult> ApproveSuggestedCategoryAsync(ApproveSuggestedCategoryRequest request, string user,
        CancellationToken ct = default)
    {
        var industry = string.IsNullOrWhiteSpace(request.IndustryCode) ? null : request.IndustryCode.Trim().ToUpperInvariant();
        if (industry is null) throw new BadRequestException("These suggestions have no industry, so a catalog category cannot be created for them.");
        var open = await _db.CatalogSuggestions
            .Where(s => Open.Contains(s.Status) && s.SuggestedCatalogCategoryId == null && s.IndustryCode == industry && s.CategoryCode == request.CategoryCode)
            .ToListAsync(ct);
        if (open.Count == 0) throw new NotFoundException("No open suggestions use this category.");

        CatalogCategory parent;
        var created = false;
        if (request.ExistingCatalogCategoryId is { } existingId)
            parent = await _db.CatalogCategories.FirstOrDefaultAsync(c => c.Id == existingId && c.IndustryCode == industry, ct)
                ?? throw new NotFoundException("Catalog category not found in this industry.");
        else
        {
            var name = request.NewCategoryName?.Trim();
            if (string.IsNullOrEmpty(name)) name = open.Select(s => s.CategoryName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? request.CategoryCode;
            var code = string.IsNullOrWhiteSpace(request.NewCategoryCode) ? CleanCode(request.CategoryCode, 20) : request.NewCategoryCode;
            var dto = await _catalog.CreateCategoryAsync(new CatalogCategoryRequest
                { IndustryCode = industry, CategoryCode = code, CategoryName = name, IsActive = true }, user, ct);
            parent = await _db.CatalogCategories.FirstAsync(c => c.Id == dto.Id, ct);
            created = true;
        }

        var children = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var childrenCreated = 0;
        if (request.IncludeSubCategories)
        {
            var existing = await _db.CatalogCategories.AsNoTracking().Where(c => c.IndustryCode == industry).ToListAsync(ct);
            foreach (var sub in open.Select(s => s.SubCategoryName?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var found = existing.FirstOrDefault(c => c.ParentCategoryCode == parent.CategoryCode && Normalize(c.CategoryName) == Normalize(sub!));
                if (found is not null) { children[sub!] = found.Id; continue; }
                var code = ChildCode(parent.CategoryCode, sub!, existing.Select(c => c.CategoryCode));
                var dto = await _catalog.CreateCategoryAsync(new CatalogCategoryRequest
                    { IndustryCode = industry, CategoryCode = code, CategoryName = sub, ParentCategoryCode = parent.CategoryCode, IsActive = true }, user, ct);
                existing.Add(new CatalogCategory { Id = dto.Id, IndustryCode = industry, CategoryCode = code, CategoryName = sub! });
                children[sub!] = dto.Id;
                childrenCreated++;
            }
        }

        foreach (var s in open)
            s.SuggestedCatalogCategoryId = s.SubCategoryName is { } sn && children.TryGetValue(sn.Trim(), out var childId) ? childId : parent.Id;
        await _db.SaveChangesAsync(ct);
        return new ApproveSuggestedCategoryResult(parent.Id, parent.CategoryCode, parent.CategoryName, created, childrenCreated, open.Count);
    }

    private static string Normalize(string? value) =>
        new string((value ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private static string CleanCode(string value, int max)
    {
        var cleaned = new string(value.Trim().ToUpperInvariant().Select(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-').ToArray()).Trim('-');
        if (cleaned.Length == 0) cleaned = "CAT";
        return cleaned.Length > max ? cleaned[..max] : cleaned;
    }

    /// <summary>PARENT-SUB, cut to the 20 characters a code may have and made unique within the industry.</summary>
    private static string ChildCode(string parentCode, string subName, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        var baseCode = CleanCode($"{parentCode}-{CleanCode(subName, 20)}", 20);
        var candidate = baseCode;
        for (var n = 2; used.Contains(candidate); n++)
        {
            var suffix = $"-{n}";
            candidate = baseCode[..Math.Min(baseCode.Length, 20 - suffix.Length)] + suffix;
        }
        return candidate;
    }

    private async Task<BulkSuggestionResult> BulkAsync(List<int> ids, Func<int, Task> one)
    {
        if (ids is not { Count: > 0 }) throw new BadRequestException("Select at least one suggestion.");
        var done = 0;
        var failures = new List<string>();
        foreach (var id in ids.Distinct())
        {
            try
            {
                await one(id);
                done++;
            }
            catch (Exception ex) when (ex is NotFoundException or BadRequestException or ConflictException)
            {
                _db.ChangeTracker.Clear();
                failures.Add($"Suggestion {id}: {ex.Message}");
            }
        }
        return new BulkSuggestionResult(done, failures);
    }

    private async Task<CatalogSuggestion> FindOpenAsync(int id, CancellationToken ct)
    {
        var suggestion = await _db.CatalogSuggestions.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException("Suggestion not found.");
        return Open.Contains(suggestion.Status) ? suggestion
            : throw new ConflictException($"This suggestion was already {suggestion.Status.ToLowerInvariant()}.");
    }

    private static void Review(CatalogSuggestion suggestion, string status, string user, string? note)
    {
        suggestion.Status = status;
        suggestion.ReviewedAt = DateTime.UtcNow;
        suggestion.ReviewedBy = user;
        var text = note?.Trim();
        suggestion.ReviewNote = string.IsNullOrEmpty(text) ? null : text.Length > 500 ? text[..500] : text;
    }
}
