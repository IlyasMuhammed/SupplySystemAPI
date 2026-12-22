using System.Text.Json;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>What the super admin chose to send: a whole catalog category, narrowed by maker, search text or ticked products.</summary>
public sealed record CatalogSyncRequest
{
    public Guid OrganizationId { get; init; }
    public int CatalogCategoryId { get; init; }
    public string? Manufacturer { get; init; }
    public string? Search { get; init; }
    public List<int>? CatalogProductIds { get; init; }
}

public sealed record CatalogSyncSample(string Code, string Name, string Action, string? Note);

/// <summary>What a run would do, before anything is written.</summary>
public sealed record CatalogSyncPreview(
    int Total, int New, int Update, int Unchanged, int KeptOwnEdits, int Skipped, int PriceChanges,
    bool PricesWillBeCopied, List<CatalogSyncSample> Samples);

public sealed record CatalogSyncRunDto(
    int Id, Guid OrganizationId, int CatalogCategoryId, string CategoryName, string Status, int Total, int Processed,
    int Created, int Updated, int Unchanged, int Skipped, List<string> Messages, string RequestedBy, DateTime CreatedAt,
    DateTime? StartedAt, DateTime? FinishedAt);

public interface ICatalogTenantSyncService
{
    Task<List<string>> ManufacturersAsync(int catalogCategoryId, CancellationToken ct = default);
    Task<CatalogSyncPreview> PreviewAsync(CatalogSyncRequest request, CancellationToken ct = default);
    Task<CatalogSyncRunDto> StartAsync(CatalogSyncRequest request, int userId, string user, CancellationToken ct = default);
    Task<List<CatalogSyncRunDto>> RunsAsync(Guid? organizationId, CancellationToken ct = default);
    Task<CatalogSyncRunDto> RunAsync(int id, CancellationToken ct = default);
}

/// <summary>The background side of a run.</summary>
public interface ICatalogTenantSyncJob
{
    Task RunAsync(int runId);
}

internal enum SyncAction { New, Update, Unchanged, Skip }

/// <summary>One catalog product against one organization: what a sync would do with it.</summary>
internal sealed record SyncPlanItem(int CatalogProductId, string Code, string Name, SyncAction Action, string? Note,
    bool KeptOwnEdits, bool PriceChanged, int? TenantProductId);

internal static class CatalogSyncPlan
{
    public const string NameInUse = "The organization already has a product with this name.";
    public const string Removed = "The organization removed its copy.";

    /// <summary>The products the selection covers, narrowed in the database.</summary>
    public static IQueryable<CatalogProduct> Selected(InventoryDbContext db, CatalogSyncRequest request)
    {
        var products = db.CatalogProducts.AsNoTracking()
            .Where(p => p.CatalogCategoryId == request.CatalogCategoryId && p.Status == CatalogProductStatus.Active);
        if (!string.IsNullOrWhiteSpace(request.Manufacturer))
        {
            var maker = request.Manufacturer.Trim();
            products = products.Where(p => p.Manufacturer == maker);
        }
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            products = products.Where(p => p.Name.Contains(term) || p.Code.Contains(term)
                || (p.Pharma != null && p.Pharma.GenericName != null && p.Pharma.GenericName.Contains(term)));
        }
        if (request.CatalogProductIds is { Count: > 0 } ids) products = products.Where(p => ids.Contains(p.Id));
        return products;
    }

    /// <summary>Plans every given product. Reads only; every query names the organization.</summary>
    public static async Task<List<SyncPlanItem>> BuildAsync(InventoryDbContext db, Guid org, List<CatalogProduct> products,
        CancellationToken ct)
    {
        var ids = products.Select(p => p.Id).ToList();
        var links = await db.CatalogProductImports.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.OrganizationId == org && ids.Contains(i.CatalogProductId))
            .Select(i => new { i.CatalogProductId, i.TenantProductId, i.SyncedValues }).ToListAsync(ct);
        var tenantIds = links.Select(l => l.TenantProductId).ToList();
        var copies = await db.Products.IgnoreQueryFilters().AsNoTracking().Include(p => p.Pharma)
            .Where(p => p.OrganizationId == org && tenantIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        var names = await CatalogNameBook.LoadAsync(db, org, ct);

        var byCatalogId = links.ToDictionary(l => l.CatalogProductId);
        var items = new List<SyncPlanItem>(products.Count);
        foreach (var product in products)
        {
            if (!byCatalogId.TryGetValue(product.Id, out var link) || !copies.TryGetValue(link.TenantProductId, out var copy))
            {
                var name = names.Take(product);
                items.Add(new(product.Id, product.Code, product.Name, name is null ? SyncAction.Skip : SyncAction.New,
                    name is null ? NameInUse : name != product.Name.Trim() ? $"Another medicine has this name, so it is added as \"{name}\"." : null,
                    false, false, null));
                continue;
            }

            if (!copy.IsActive)
            {
                items.Add(new(product.Id, product.Code, product.Name, SyncAction.Skip, Removed, false, false, copy.Id));
                continue;
            }

            var last = CatalogCopyValues.FromJson(link.SyncedValues);
            var catalog = CatalogCopyValues.Of(product);
            var merge = CatalogCopyMerge.Merge(CatalogCopyValues.Of(copy), catalog, last);
            var priceChanged = last is not null && last.SalePrice != catalog.SalePrice;
            // Without a record yet, or with one behind the catalog, a run still has to write it.
            var write = merge.Changed || last is null || last with { SalePrice = catalog.SalePrice } != catalog;
            items.Add(new(product.Id, product.Code, product.Name, write ? SyncAction.Update : SyncAction.Unchanged,
                merge.KeptOwnEdits ? "Some values were changed by the organization and are kept." : null,
                merge.KeptOwnEdits, priceChanged, copy.Id));
        }
        return items;
    }
}

internal sealed class CatalogTenantSyncService : ICatalogTenantSyncService
{
    private readonly InventoryDbContext _db;
    private readonly IBackgroundJobClient _jobs;
    private readonly IOrganizationDirectory _organizations;
    private readonly IModuleGate? _modules;
    private readonly ICustomerBalanceLookup? _currency;

    public CatalogTenantSyncService(InventoryDbContext db, IBackgroundJobClient jobs, IOrganizationDirectory organizations,
        IModuleGate? modules = null, ICustomerBalanceLookup? currency = null)
    {
        _db = db;
        _jobs = jobs;
        _organizations = organizations;
        _modules = modules;
        _currency = currency;
    }

    public async Task<List<string>> ManufacturersAsync(int catalogCategoryId, CancellationToken ct = default) =>
        await _db.CatalogProducts.AsNoTracking()
            .Where(p => p.CatalogCategoryId == catalogCategoryId && p.Status == CatalogProductStatus.Active
                        && p.Manufacturer != null && p.Manufacturer != "")
            .Select(p => p.Manufacturer!).Distinct().OrderBy(m => m).ToListAsync(ct);

    public async Task<CatalogSyncPreview> PreviewAsync(CatalogSyncRequest request, CancellationToken ct = default)
    {
        await CheckAsync(request, ct);
        var products = await CatalogSyncPlan.Selected(_db, request).Include(p => p.Pharma).OrderBy(p => p.Code).ToListAsync(ct);
        var plan = await CatalogSyncPlan.BuildAsync(_db, request.OrganizationId, products, ct);

        var currency = _currency is null ? null : await _currency.GetBaseCurrencyCodeAsync(request.OrganizationId, ct);
        var priced = products.FirstOrDefault(p => p.CurrencyCode is not null)?.CurrencyCode;

        // The ones needing a look first: skipped, then kept edits and price changes.
        var samples = plan
            .Where(i => i.Action != SyncAction.Unchanged || i.PriceChanged || i.KeptOwnEdits)
            .OrderBy(i => i.Action == SyncAction.Skip ? 0 : i.KeptOwnEdits || i.PriceChanged || i.Note is not null ? 1 : 2)
            .Take(50)
            .Select(i => new CatalogSyncSample(i.Code, i.Name, i.Action.ToString(),
                i.Note ?? (i.PriceChanged ? "The catalog price changed; the organization's price is not touched." : null)))
            .ToList();

        return new CatalogSyncPreview(plan.Count,
            plan.Count(i => i.Action == SyncAction.New), plan.Count(i => i.Action == SyncAction.Update),
            plan.Count(i => i.Action == SyncAction.Unchanged), plan.Count(i => i.KeptOwnEdits),
            plan.Count(i => i.Action == SyncAction.Skip), plan.Count(i => i.PriceChanged),
            priced is not null && currency is not null && priced.Equals(currency, StringComparison.OrdinalIgnoreCase),
            samples);
    }

    public async Task<CatalogSyncRunDto> StartAsync(CatalogSyncRequest request, int userId, string user, CancellationToken ct = default)
    {
        var category = await CheckAsync(request, ct);
        var total = await CatalogSyncPlan.Selected(_db, request).CountAsync(ct);
        if (total == 0) throw new BadRequestException("Nothing matches this selection.");

        const string busy = "A sync is already running for this organization. Wait for it to finish.";
        if (await _db.CatalogSyncRuns.AnyAsync(r => r.TargetOrganizationId == request.OrganizationId
                && (r.Status == CatalogSyncStatus.Queued || r.Status == CatalogSyncStatus.Running), ct))
            throw new ConflictException(busy);

        var run = new CatalogSyncRun
        {
            TargetOrganizationId = request.OrganizationId,
            CatalogCategoryId = category.Id,
            CategoryName = category.CategoryName,
            Selection = JsonSerializer.Serialize(request),
            Total = total,
            RequestedBy = user,
            RequestedByUserId = userId
        };
        _db.CatalogSyncRuns.Add(run);
        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { throw new ConflictException(busy); }

        try
        {
            _jobs.Enqueue<ICatalogTenantSyncJob>(j => j.RunAsync(run.Id));
        }
        catch (Exception)
        {
            run.Status = CatalogSyncStatus.Failed;
            run.Messages = JsonSerializer.Serialize(new[] { "The sync could not be queued." });
            await _db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        return ToDto(run);
    }

    public async Task<List<CatalogSyncRunDto>> RunsAsync(Guid? organizationId, CancellationToken ct = default)
    {
        var runs = _db.CatalogSyncRuns.AsNoTracking();
        if (organizationId is { } org) runs = runs.Where(r => r.TargetOrganizationId == org);
        return (await runs.OrderByDescending(r => r.Id).Take(50).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<CatalogSyncRunDto> RunAsync(int id, CancellationToken ct = default) =>
        ToDto(await _db.CatalogSyncRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct)
              ?? throw new NotFoundException("Sync run not found."));

    private async Task<CatalogCategory> CheckAsync(CatalogSyncRequest request, CancellationToken ct)
    {
        if (request.OrganizationId == Guid.Empty || !(await _organizations.GetOrganizationIdsAsync(ct)).Contains(request.OrganizationId))
            throw new BadRequestException("Choose an active organization.");
        if (_modules is not null && !await _modules.IsEnabledAsync(request.OrganizationId, ModuleCodes.Inventory, ct))
            throw new BadRequestException("The organization does not have the Inventory module.");
        return await _db.CatalogCategories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CatalogCategoryId, ct)
               ?? throw new NotFoundException("Catalog category not found.");
    }

    internal static CatalogSyncRunDto ToDto(CatalogSyncRun r) => new(
        r.Id, r.TargetOrganizationId, r.CatalogCategoryId, r.CategoryName, r.Status, r.Total, r.Processed, r.Created, r.Updated,
        r.Unchanged, r.Skipped,
        r.Messages is null ? [] : JsonSerializer.Deserialize<List<string>>(r.Messages) ?? [],
        r.RequestedBy, r.CreatedAt, r.StartedAt, r.FinishedAt);
}

/// <summary>
/// Works a run in batches, as the target organization (so nothing it writes can land elsewhere). Running it again is
/// safe: copies already made are found by their import record, so an interrupted run resumes where it stopped.
/// Selling and cost prices, stock, reorder levels, batches, SKU, category and status of existing copies are never written.
/// The printed MRP is, where the organization has none or still has the catalog's last one: it is a legal limit, not a price.
/// </summary>
internal sealed class CatalogTenantSyncJob : ICatalogTenantSyncJob
{
    internal const int BatchSize = 500;
    private const int MaxMessages = 50;

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CatalogTenantSyncJob> _logger;

    public CatalogTenantSyncJob(IServiceScopeFactory scopes, ILogger<CatalogTenantSyncJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task RunAsync(int runId)
    {
        CatalogSyncRequest request;
        List<int> productIds;
        Guid org;
        int userId;
        string user;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var run = await db.CatalogSyncRuns.FirstOrDefaultAsync(r => r.Id == runId);
            if (run is null || run.Status == CatalogSyncStatus.Completed) return;
            request = JsonSerializer.Deserialize<CatalogSyncRequest>(run.Selection)!;
            (org, userId, user) = (run.TargetOrganizationId, run.RequestedByUserId, run.RequestedBy);
            productIds = await CatalogSyncPlan.Selected(db, request).OrderBy(p => p.Code).Select(p => p.Id).ToListAsync();

            run.Status = CatalogSyncStatus.Running;
            run.StartedAt ??= DateTime.UtcNow;
            run.Total = productIds.Count;
            run.Processed = run.Created = run.Updated = run.Unchanged = run.Skipped = 0;
            run.Messages = null;
            await db.SaveChangesAsync();
        }

        var messages = new List<string>();
        try
        {
            using var tenant = TenantOverrideScope.Begin(org);
            foreach (var batch in productIds.Chunk(BatchSize))
                await RunBatchAsync(runId, org, request.CatalogCategoryId, batch.ToList(), userId, user, messages);
            await FinishAsync(runId, CatalogSyncStatus.Completed, messages);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Catalog sync run {RunId} stopped.", runId);
            messages.Insert(0, "The sync stopped before the end. Run it again to carry on; nothing already copied is repeated.");
            await FinishAsync(runId, CatalogSyncStatus.Failed, messages);
        }
    }

    private async Task RunBatchAsync(int runId, Guid org, int categoryId, List<int> ids, int userId, string user, List<string> messages)
    {
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<InventoryDbContext>();

        var category = await db.CatalogCategories.AsNoTracking().FirstAsync(c => c.Id == categoryId);
        var products = await db.CatalogProducts.AsNoTracking().Include(p => p.Pharma)
            .Where(p => ids.Contains(p.Id)).OrderBy(p => p.Code).ToListAsync();
        var plan = await CatalogSyncPlan.BuildAsync(db, org, products, CancellationToken.None);

        var copier = (TenantCatalogService)services.GetRequiredService<ITenantCatalogService>();
        var currency = await copier.BaseCurrencyAsync(org, CancellationToken.None);
        var updated = await UpdateCopiesAsync(db, org, currency, messages, products, plan.Where(i => i.Action == SyncAction.Update).ToList());
        if (updated.Count > 0)
        {
            db.ChangeTracker.Clear();
            await services.GetRequiredService<IProductSearchIndexService>().RebuildForProductsAsync(updated);
        }

        var fresh = plan.Where(i => i.Action == SyncAction.New).Select(i => i.CatalogProductId).ToHashSet();
        var created = 0;
        var refused = 0;
        if (fresh.Count > 0)
        {
            db.ChangeTracker.Clear();
            var result = await copier.CopyAsync(category, products.Where(p => fresh.Contains(p.Id)).ToList(), userId, user);
            created = result.Imported;
            refused = result.Skipped;
            foreach (var item in result.SkippedItems)
                if (messages.Count < MaxMessages) messages.Add($"{item.Name}: {item.Reason}");
        }
        foreach (var item in plan.Where(i => i.Action == SyncAction.Skip))
            if (messages.Count < MaxMessages) messages.Add($"{item.Name}: {item.Note}");

        db.ChangeTracker.Clear();
        var run = await db.CatalogSyncRuns.FirstAsync(r => r.Id == runId);
        run.Processed += ids.Count;
        run.Created += created;
        run.Updated += updated.Count;
        run.Unchanged += plan.Count(i => i.Action == SyncAction.Unchanged);
        run.Skipped += refused + plan.Count(i => i.Action == SyncAction.Skip);
        run.Messages = messages.Count == 0 ? null : JsonSerializer.Serialize(messages);
        await db.SaveChangesAsync();
    }

    /// <summary>The catalog-owned values of existing copies; returns the ids of the products whose values changed.</summary>
    private static async Task<List<int>> UpdateCopiesAsync(InventoryDbContext db, Guid org, string? currency, List<string> messages, List<CatalogProduct> products,
        List<SyncPlanItem> items)
    {
        if (items.Count == 0) return [];
        var catalog = products.ToDictionary(p => p.Id);
        var catalogIds = items.Select(i => i.CatalogProductId).ToList();
        var links = await db.CatalogProductImports.IgnoreQueryFilters()
            .Where(i => i.OrganizationId == org && catalogIds.Contains(i.CatalogProductId)).ToListAsync();
        var tenantIds = links.Select(l => l.TenantProductId).ToList();
        var copies = await db.Products.IgnoreQueryFilters().Include(p => p.Pharma).Include(p => p.Variants)
            .Where(p => p.OrganizationId == org && tenantIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var names = (await db.Products.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.OrganizationId == org && p.IsActive).Select(p => p.Name).ToListAsync())
            .Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var written = new List<int>();
        foreach (var link in links)
        {
            if (!copies.TryGetValue(link.TenantProductId, out var copy)) continue;
            var values = CatalogCopyValues.Of(catalog[link.CatalogProductId]);
            var last = CatalogCopyValues.FromJson(link.SyncedValues);
            var merge = CatalogCopyMerge.Merge(CatalogCopyValues.Of(copy), values, last);
            var next = merge.Result;

            if (merge.Changed)
            {
                // A new name another product already has is left for the organization to sort out.
                if (!string.Equals(next.Name, copy.Name, StringComparison.OrdinalIgnoreCase) && !names.Add(next.Name))
                    next = next with { Name = copy.Name };
                foreach (var variant in copy.Variants.Where(v => v.IsDefault && v.VariantName == copy.Name))
                    variant.VariantName = next.Name;
                copy.Name = next.Name;
                copy.Description = next.Description;
                copy.Brand = next.Brand;
                var hasMedicine = next.GenericName ?? next.Strength ?? next.DosageForm ?? next.PackSize ?? next.DrapRegNo;
                if (hasMedicine is null) copy.Pharma = null;
                else
                {
                    copy.Pharma ??= new ProductPharmaDetail { OrganizationId = org };
                    copy.Pharma.GenericName = next.GenericName;
                    copy.Pharma.Strength = next.Strength;
                    copy.Pharma.DosageForm = next.DosageForm;
                    copy.Pharma.PackSize = next.PackSize;
                    copy.Pharma.DrapRegNo = next.DrapRegNo;
                }
                copy.UpdatedDate = DateTime.UtcNow;
                written.Add(copy.Id);
            }

            var syncedMrp = values.Mrp;
            if (values.Mrp is { } mrp && TenantCatalogService.SameCurrency(catalog[link.CatalogProductId], currency)
                && copy.Variants.FirstOrDefault(v => v.IsDefault) is { } pack && pack.Mrp != mrp && (pack.Mrp is null || pack.Mrp == last?.Mrp))
            {
                if (pack.SellingPrice > mrp)
                {
                    // Setting it would stop the medicine being sold at its own price: the organization lowers the price first.
                    syncedMrp = last?.Mrp;
                    if (messages.Count < MaxMessages)
                        messages.Add($"{copy.Name}: the MRP {mrp:0.00} was not set, because its selling price {pack.SellingPrice:0.00} is higher. Lower the price, then sync again.");
                }
                else
                {
                    pack.Mrp = mrp;
                    copy.UpdatedDate = DateTime.UtcNow;
                    if (!written.Contains(copy.Id)) written.Add(copy.Id);
                }
            }

            // The price the organization was first given stays on record, so a catalog price change keeps being reported.
            link.SyncedValues = (values with { SalePrice = last is null ? values.SalePrice : last.SalePrice, Mrp = syncedMrp }).ToJson();
            link.SyncedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        return written;
    }

    private async Task FinishAsync(int runId, string status, List<string> messages)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var run = await db.CatalogSyncRuns.FirstAsync(r => r.Id == runId);
        run.Status = status;
        run.FinishedAt = DateTime.UtcNow;
        run.Messages = messages.Count == 0 ? null : JsonSerializer.Serialize(messages.Take(MaxMessages));
        await db.SaveChangesAsync();
    }
}
