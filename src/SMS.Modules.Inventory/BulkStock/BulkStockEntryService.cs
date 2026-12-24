using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Import;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Inventory.BulkStock;

public interface IBulkStockEntryService
{
    Task<BulkGridPage> GridAsync(BulkGridFilter filter, CancellationToken ct = default);
    Task<BulkGridFacets> FacetsAsync(CancellationToken ct = default);
    /// <summary>Newest first; <paramref name="userId"/> marks the entries that person started.</summary>
    Task<List<BulkEntryListItem>> ListAsync(string? status, int userId = 0, CancellationToken ct = default);
    Task<BulkEntryModel> GetAsync(Guid uuid, CancellationToken ct = default);
    /// <summary>Creates the draft (<paramref name="uuid"/> null) or replaces the lines of an existing one.</summary>
    Task<BulkEntryModel> SaveAsync(Guid? uuid, BulkSaveRequest request, int userId, CancellationToken ct = default);
    Task DiscardAsync(Guid uuid, CancellationToken ct = default);
    /// <summary>Puts the draft's stock in, in one transaction, and updates selling prices and reorder levels.</summary>
    Task<BulkPostResult> PostAsync(Guid uuid, int userId, CancellationToken ct = default);
}

/// <summary>
/// Bulk stock entry: catalog products synced into an organization arrive with no stock; this is the draft-and-post sheet
/// that gives many of them their first stock at once. It never touches the catalog sync — it only adds stock (and, if
/// given, the selling price and reorder level) to products the organization already has. Daily purchases still go through
/// a goods receipt.
/// </summary>
internal sealed partial class BulkStockEntryService : IBulkStockEntryService
{
    internal const string ReferenceType = "BULK_STOCK_ENTRY";
    private const int MaxLines = 20_000;
    private const int PostChunk = 200;
    private const string ChangedMeanwhile = "Someone else changed or posted this draft while you had it open. Open it again to see the latest version.";

    private readonly InventoryDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IInventoryLedgerService _ledger;
    private readonly IModuleGate? _modules;
    private readonly IOrganizationTimeZoneLookup? _zones;
    private readonly IProductLedgerService? _productLedger;
    private readonly ISupplierNameLookupService? _supplierNames;

    public BulkStockEntryService(
        InventoryDbContext db, ITenantContext tenant, IInventoryLedgerService ledger,
        IModuleGate? modules = null, IOrganizationTimeZoneLookup? zones = null, IProductLedgerService? productLedger = null,
        ISupplierNameLookupService? supplierNames = null)
    {
        _db = db; _tenant = tenant; _ledger = ledger; _modules = modules; _zones = zones; _productLedger = productLedger;
        _supplierNames = supplierNames;
    }

    private Guid Org => _tenant.OrganizationId;

    // ── Grid ────────────────────────────────────────────────────────────────────

    private IQueryable<ProductVariant> CatalogQuery(BulkGridFilter f, int? warehouseId)
    {
        var org = Org;
        var q = _db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.OrganizationId == org && v.IsActive && v.Product.OrganizationId == org
                     && v.Product.IsActive && v.Product.IsStockable && !v.Product.IsSerialTracked);

        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var s = f.Search.Trim();
            q = q.Where(v => v.Product.Name.Contains(s) || v.Sku.Contains(s) || v.Product.Sku.Contains(s)
                          || (v.Barcode != null && v.Barcode.Contains(s))
                          || (v.Product.Pharma != null && v.Product.Pharma.GenericName != null && v.Product.Pharma.GenericName.Contains(s)));
        }
        if (f.CategoryId is { } cat) q = q.Where(v => v.Product.CategoryId == cat);
        if (!string.IsNullOrWhiteSpace(f.Salt))
        {
            var salt = f.Salt.Trim();
            q = q.Where(v => v.Product.Pharma != null && v.Product.Pharma.GenericName == salt);
        }
        if (!string.IsNullOrWhiteSpace(f.Form))
        {
            var form = f.Form.Trim();
            q = q.Where(v => v.Product.Pharma != null && (v.DosageForm ?? v.Product.Pharma.DosageForm) == form);
        }
        if (!string.IsNullOrWhiteSpace(f.Manufacturer))
        {
            var maker = f.Manufacturer.Trim();
            q = q.Where(v => v.Product.Pharma != null && v.Product.Brand == maker);
        }
        if (!string.IsNullOrWhiteSpace(f.Brand))
        {
            var brand = f.Brand.Trim();
            q = q.Where(v => v.Product.Brand == brand);
        }
        if (f.SupplierUuid is { } sup)
            q = q.Where(v => v.DefaultSupplierId == sup
                || _db.VariantSuppliers.IgnoreQueryFilters().Any(r => r.OrganizationId == org && r.VariantId == v.Id && r.SupplierId == sup && r.IsActive));
        if (f.ZeroStockOnly)
            q = q.Where(v => !_db.InventoryItems.IgnoreQueryFilters().Any(i => i.OrganizationId == org && i.VariantId == v.Id
                                && i.QtyOnHand > 0m && (warehouseId == null || i.WarehouseId == warehouseId)));
        return q;
    }

    private async Task<int?> WarehouseIdAsync(Guid? uuid, CancellationToken ct) =>
        uuid is null ? null
            : await _db.Warehouses.IgnoreQueryFilters().AsNoTracking()
                .Where(w => w.OrganizationId == Org && w.Uuid == uuid).Select(w => (int?)w.Id).FirstOrDefaultAsync(ct);

    public async Task<BulkGridPage> GridAsync(BulkGridFilter filter, CancellationToken ct = default)
    {
        var page = Math.Max(filter.Page, 1);
        var size = Math.Clamp(filter.PageSize, 1, 200);
        var warehouseId = await WarehouseIdAsync(filter.WarehouseUuid, ct);
        var org = Org;

        var q = CatalogQuery(filter, warehouseId);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(v => v.Product.Name).ThenBy(v => v.Sku)
            .Skip((page - 1) * size).Take(size)
            .Select(v => new
            {
                v.Id, v.Uuid, ProductUuid = v.Product.Uuid, v.Sku, ProductName = v.Product.Name, v.VariantName,
                Alone = v.IsDefault && !v.Product.Variants.Any(o => o.Id != v.Id && o.IsActive),
                Category = v.Product.Category != null ? v.Product.Category.Name : null,
                Pharma = v.Product.Pharma != null,
                Generic = v.Product.Pharma != null ? v.Product.Pharma.GenericName : null,
                Strength = v.Strength ?? (v.Product.Pharma != null ? v.Product.Pharma.Strength : null),
                Form = v.DosageForm ?? (v.Product.Pharma != null ? v.Product.Pharma.DosageForm : null),
                Maker = v.Product.Pharma != null ? v.Product.Brand : null, Brand = v.Product.Brand,
                v.Product.IsBatchTracked, v.PurchasePrice, v.SellingPrice, v.Mrp, v.ReorderPoint,
                OnHand = _db.InventoryItems.IgnoreQueryFilters()
                    .Where(i => i.OrganizationId == org && i.VariantId == v.Id && (warehouseId == null || i.WarehouseId == warehouseId))
                    .Sum(i => (decimal?)i.QtyOnHand) ?? 0m
            })
            .ToListAsync(ct);

        var medicines = await PharmacyStock.MedicineVariantIdsAsync(_db, _modules, org, rows.Select(r => r.Id), ct);
        return new BulkGridPage
        {
            Total = total, Page = page, PageSize = size,
            Items = rows.Select(r =>
            {
                var medicine = medicines.Contains(r.Id);
                return new BulkGridRow
                {
                    VariantUuid = r.Uuid, ProductUuid = r.ProductUuid, Sku = r.Sku,
                    Name = ItemSearch.DisplayName(r.ProductName, r.VariantName, r.Alone),
                    CategoryName = r.Category, GenericName = r.Generic, Strength = r.Strength, DosageForm = r.Form, Manufacturer = r.Maker, Brand = r.Brand,
                    IsMedicine = medicine, BatchRequired = medicine || r.IsBatchTracked, ExpiryRequired = medicine,
                    OnHand = r.OnHand, PurchasePrice = r.PurchasePrice, SellingPrice = r.SellingPrice, Mrp = r.Mrp, ReorderLevel = r.ReorderPoint
                };
            }).ToList()
        };
    }

    public async Task<BulkGridFacets> FacetsAsync(CancellationToken ct = default)
    {
        var org = Org;
        var all = CatalogQuery(new BulkGridFilter(), null);
        var facets = new BulkGridFacets();

        var categoryIds = await all.Where(v => v.Product.CategoryId != null).Select(v => v.Product.CategoryId!.Value).Distinct().ToListAsync(ct);
        facets.Categories = (await _db.ProductCategories.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.OrganizationId == org && categoryIds.Contains(c.Id)).OrderBy(c => c.Name)
                .Select(c => new { c.Id, c.Name }).ToListAsync(ct))
            .Select(c => new BulkFacetCategory(c.Id, c.Name)).ToList();

        facets.Salts = await all.Where(v => v.Product.Pharma != null && v.Product.Pharma.GenericName != null)
            .Select(v => v.Product.Pharma!.GenericName!).Distinct().OrderBy(x => x).Take(500).ToListAsync(ct);
        facets.Forms = await all.Where(v => v.Product.Pharma != null && (v.DosageForm != null || v.Product.Pharma.DosageForm != null))
            .Select(v => v.DosageForm ?? v.Product.Pharma!.DosageForm!).Distinct().OrderBy(x => x).Take(200).ToListAsync(ct);
        facets.Manufacturers = await all.Where(v => v.Product.Pharma != null && v.Product.Brand != null)
            .Select(v => v.Product.Brand!).Distinct().OrderBy(x => x).Take(500).ToListAsync(ct);
        facets.Brands = await all.Where(v => v.Product.Brand != null && v.Product.Brand != "")
            .Select(v => v.Product.Brand!).Distinct().OrderBy(x => x).Take(500).ToListAsync(ct);

        var supplierIds = (await all.Where(v => v.DefaultSupplierId != null).Select(v => v.DefaultSupplierId!.Value).Distinct().ToListAsync(ct))
            .Union(await _db.VariantSuppliers.IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.OrganizationId == org && r.IsActive).Select(r => r.SupplierId).Distinct().ToListAsync(ct)).ToList();
        if (supplierIds.Count > 0 && _supplierNames is not null)
        {
            var names = await _supplierNames.GetNamesAsync(supplierIds);
            facets.Suppliers = names.Select(n => new BulkFacetSupplier(n.Key, n.Value)).OrderBy(x => x.Name).ToList();
        }
        return facets;
    }

    // ── Drafts ──────────────────────────────────────────────────────────────────

    public async Task<List<BulkEntryListItem>> ListAsync(string? status, int userId = 0, CancellationToken ct = default)
    {
        var org = Org;
        var q = _db.BulkStockEntries.IgnoreQueryFilters().AsNoTracking().Where(e => e.OrganizationId == org);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(e => e.Status == status);
        return await q.OrderByDescending(e => e.CreatedDate).Take(200)
            .Select(e => new BulkEntryListItem
            {
                Uuid = e.Uuid, EntryNumber = e.EntryNumber, WarehouseName = e.Warehouse.Name, Status = e.Status,
                LineCount = e.Lines.Count, IsMine = e.CreatedBy == userId, CreatedDate = e.CreatedDate, PostedAt = e.PostedAt
            }).ToListAsync(ct);
    }

    private async Task<BulkStockEntry> LoadAsync(Guid uuid, bool track, CancellationToken ct)
    {
        var org = Org;
        var q = _db.BulkStockEntries.IgnoreQueryFilters().Include(e => e.Warehouse).Include(e => e.Lines)
            .Where(e => e.OrganizationId == org && e.Uuid == uuid);
        if (!track) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(ct) ?? throw new NotFoundException("BulkStockEntry", uuid);
    }

    public async Task<BulkEntryModel> GetAsync(Guid uuid, CancellationToken ct = default)
    {
        var entry = await LoadAsync(uuid, track: false, ct);
        return await ToModelAsync(entry, ct);
    }

    public async Task<BulkEntryModel> SaveAsync(Guid? uuid, BulkSaveRequest request, int userId, CancellationToken ct = default)
    {
        var org = Org;
        if (request.Lines.Count > MaxLines) throw new BadRequestException($"A draft holds at most {MaxLines} lines.");

        var warehouse = await _db.Warehouses.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(w => w.OrganizationId == org && w.Uuid == request.WarehouseUuid, ct)
            ?? throw new BadRequestException("Choose the warehouse the stock goes into.");
        if (!warehouse.IsActive) throw new BadRequestException($"Warehouse '{warehouse.Name}' is inactive.");

        var variantIds = await ResolveVariantIdsAsync(request.Lines.Select(l => l.VariantUuid), ct);
        var unknown = request.Lines.FirstOrDefault(l => !variantIds.ContainsKey(l.VariantUuid));
        if (unknown is not null)
            throw new BadRequestException("A line names a product that is not in this organization's catalog.");

        BulkStockEntry entry;
        if (uuid is null)
        {
            entry = new BulkStockEntry
            {
                OrganizationId = org, CreatedBy = userId, Status = BulkStockStatus.Draft,
                EntryNumber = await NextNumberAsync(ct)
            };
            _db.BulkStockEntries.Add(entry);
        }
        else
        {
            entry = await LoadAsync(uuid.Value, track: true, ct);
            if (entry.Status != BulkStockStatus.Draft) throw new ConflictException("This entry is already posted and can no longer be changed.");
            if (request.Version is { } opened && opened != entry.Version) throw new ConflictException(ChangedMeanwhile);
            entry.Version++;   // a post that has already read the old lines now fails its own version check
            _db.BulkStockEntryLines.RemoveRange(entry.Lines);
            entry.Lines.Clear();
        }

        entry.WarehouseId = warehouse.Id;
        entry.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()[..Math.Min(request.Notes.Trim().Length, 500)];
        entry.ModifiedDate = DateTime.UtcNow;

        var no = 0;
        foreach (var l in request.Lines)
            entry.Lines.Add(new BulkStockEntryLine
            {
                VariantId = variantIds[l.VariantUuid], LineNo = ++no, Quantity = l.Quantity,
                BatchNumber = string.IsNullOrWhiteSpace(l.BatchNumber) ? null : l.BatchNumber.Trim(),
                ExpiryDate = l.ExpiryDate?.Date, UnitCost = l.UnitCost, SellingPrice = l.SellingPrice, ReorderLevel = l.ReorderLevel
            });

        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            throw new ConflictException(ChangedMeanwhile);
        }
        return await GetAsync(entry.Uuid, ct);
    }

    public async Task DiscardAsync(Guid uuid, CancellationToken ct = default)
    {
        var entry = await LoadAsync(uuid, track: true, ct);
        if (entry.Status != BulkStockStatus.Draft) throw new ConflictException("A posted entry cannot be discarded.");
        _db.BulkStockEntries.Remove(entry);
        await _db.SaveChangesAsync(ct);
    }

    private async Task<Dictionary<Guid, int>> ResolveVariantIdsAsync(IEnumerable<Guid> uuids, CancellationToken ct)
    {
        var org = Org;
        var result = new Dictionary<Guid, int>();
        foreach (var chunk in uuids.Distinct().Chunk(1000))
            foreach (var v in await _db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
                         .Where(v => v.OrganizationId == org && chunk.Contains(v.Uuid)).Select(v => new { v.Uuid, v.Id }).ToListAsync(ct))
                result[v.Uuid] = v.Id;
        return result;
    }

    private async Task<string> NextNumberAsync(CancellationToken ct)
    {
        var org = Org;
        var prefix = $"BSE-{DateTime.UtcNow.Year}-";
        var count = await _db.BulkStockEntries.IgnoreQueryFilters().CountAsync(e => e.OrganizationId == org && e.EntryNumber.StartsWith(prefix), ct);
        string candidate;
        do { candidate = $"{prefix}{++count:D5}"; }
        while (await _db.BulkStockEntries.IgnoreQueryFilters().AnyAsync(e => e.OrganizationId == org && e.EntryNumber == candidate, ct));
        return candidate;
    }

    // ── Checking ────────────────────────────────────────────────────────────────

    private async Task<Dictionary<Guid, BulkVariantInfo>> VariantInfoAsync(IEnumerable<Guid> uuids, CancellationToken ct)
    {
        var org = Org;
        var found = new List<(int Id, Guid Uuid, Guid ProductUuid, string Sku, string Name, bool Active, bool Stockable, bool Serial, bool Batch, decimal? Mrp)>();
        foreach (var chunk in uuids.Distinct().Chunk(1000))
            found.AddRange((await _db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
                    .Where(v => v.OrganizationId == org && chunk.Contains(v.Uuid))
                    .Select(v => new { v.Id, v.Uuid, ProductUuid = v.Product.Uuid, v.Sku, v.Product.Name, Active = v.IsActive && v.Product.IsActive,
                        v.Product.IsStockable, v.Product.IsSerialTracked, v.Product.IsBatchTracked, v.Mrp })
                    .ToListAsync(ct))
                .Select(v => (v.Id, v.Uuid, v.ProductUuid, v.Sku, v.Name, v.Active, v.IsStockable, v.IsSerialTracked, v.IsBatchTracked, v.Mrp)));

        var medicines = await PharmacyStock.MedicineVariantIdsAsync(_db, _modules, org, found.Select(f => f.Id), ct);
        return found.ToDictionary(f => f.Uuid, f => new BulkVariantInfo(
            f.Id, f.Uuid, f.ProductUuid, f.Sku, f.Name, f.Active, f.Stockable, f.Serial, f.Batch, medicines.Contains(f.Id), f.Mrp));
    }

    /// <summary>Batches held in any of the organization's warehouses: a batch has one expiry wherever it stands.</summary>
    private async Task<List<BulkHeldBatch>> HeldBatchesAsync(IEnumerable<BulkVariantInfo> medicines, CancellationToken ct)
    {
        var org = Org;
        var ids = medicines.Where(m => m.IsMedicine).Select(m => m.Id).Distinct().ToList();
        var held = new List<BulkHeldBatch>();
        foreach (var chunk in ids.Chunk(1000))
            held.AddRange((await _db.InventoryItems.IgnoreQueryFilters().AsNoTracking()
                    .Where(i => i.OrganizationId == org && chunk.Contains(i.VariantId)
                             && i.BatchNumber != null && i.ExpiryDate != null && i.QtyOnHand != 0m)
                    .Select(i => new { i.VariantId, i.BatchNumber, i.ExpiryDate }).ToListAsync(ct))
                .Select(i => new BulkHeldBatch(i.VariantId, i.BatchNumber!, i.ExpiryDate!.Value)));
        return held;
    }

    private async Task<List<BulkIssue>> CheckAsync(IReadOnlyList<(int Row, BulkLineModel Line)> lines, CancellationToken ct)
    {
        var variants = await VariantInfoAsync(lines.Select(l => l.Line.VariantUuid), ct);
        var held = await HeldBatchesAsync(variants.Values, ct);
        var calendar = await ExpiryCalendar.ForOrganizationAsync(_zones, Org, ct);
        return BulkStockRules.Check(lines, variants, held, calendar);
    }

    private async Task<BulkEntryModel> ToModelAsync(BulkStockEntry entry, CancellationToken ct)
    {
        var ids = entry.Lines.Select(l => l.VariantId).Distinct().ToList();
        var org = Org;
        var variantRows = new List<(int Id, Guid Uuid, string Sku, string Name)>();
        foreach (var chunk in ids.Chunk(1000))
            variantRows.AddRange((await _db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.OrganizationId == org && chunk.Contains(v.Id)).Select(v => new { v.Id, v.Uuid, v.Sku, v.Product.Name }).ToListAsync(ct))
                .Select(v => (v.Id, v.Uuid, v.Sku, v.Name)));
        var medicines = await PharmacyStock.MedicineVariantIdsAsync(_db, _modules, org, ids, ct);
        var byId = variantRows.ToDictionary(v => v.Id);

        var lines = entry.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var v = byId[l.VariantId];
            return new BulkLineModel
            {
                VariantUuid = v.Uuid, Sku = v.Sku, ProductName = v.Name, IsMedicine = medicines.Contains(l.VariantId),
                Quantity = l.Quantity, BatchNumber = l.BatchNumber, ExpiryDate = l.ExpiryDate, UnitCost = l.UnitCost,
                SellingPrice = l.SellingPrice, ReorderLevel = l.ReorderLevel
            };
        }).ToList();

        var model = new BulkEntryModel
        {
            Uuid = entry.Uuid, EntryNumber = entry.EntryNumber, WarehouseUuid = entry.Warehouse.Uuid, WarehouseName = entry.Warehouse.Name,
            Status = entry.Status, Notes = entry.Notes, CreatedDate = entry.CreatedDate, PostedAt = entry.PostedAt, Version = entry.Version, Lines = lines
        };
        if (entry.Status == BulkStockStatus.Draft)
            model.Issues = await CheckAsync(lines.Select((l, i) => (i + 1, l)).ToList(), ct);
        return model;
    }

    // ── Post ────────────────────────────────────────────────────────────────────

    public async Task<BulkPostResult> PostAsync(Guid uuid, int userId, CancellationToken ct = default)
    {
        var org = Org;
        return await ImportUnitOfWork.RunAsync(_db, async tx =>
        {
            var entry = await LoadAsync(uuid, track: true, ct);
            if (entry.Status != BulkStockStatus.Draft) throw new ConflictException("This entry is already posted.");
            if (entry.Lines.Count == 0) throw new BadRequestException("The draft has no lines.");
            if (!entry.Warehouse.IsActive) throw new BadRequestException($"Warehouse '{entry.Warehouse.Name}' is inactive.");

            var variants = await VariantInfoAsync(await VariantUuidsAsync(entry, ct), ct);
            var byId = variants.Values.ToDictionary(v => v.Id);
            var lines = entry.Lines.OrderBy(l => l.LineNo).Select((l, i) => (Row: i + 1, Line: ToModel(l, byId))).ToList();

            var held = await HeldBatchesAsync(variants.Values, ct);
            var issues = BulkStockRules.Check(lines, variants, held, await ExpiryCalendar.ForOrganizationAsync(_zones, org, ct));
            if (issues.Count > 0)
            {
                var first = issues.Take(3).Select(i => $"row {i.Row}: {i.Message}");
                throw new BadRequestException($"The draft has {issues.Count} problem(s) and was not posted — {string.Join("; ", first)}");
            }

            // Claim the draft first: of two simultaneous posts only one save passes the version check, the other rolls back whole.
            entry.Status = BulkStockStatus.Posted;
            entry.PostedBy = userId;
            entry.PostedAt = DateTime.UtcNow;
            entry.Version++;
            await _db.SaveChangesAsync(ct);

            var entryDate = DateTime.UtcNow;
            var stockLines = 0;
            var updated = new HashSet<int>();

            // Every save looks through all that is tracked, so with thousands of lines tracked a big sheet crawls. The entry is
            // saved: from here only the current chunk's stock and products are kept.
            var posting = entry.Lines.OrderBy(l => l.LineNo).ToList();
            _db.ChangeTracker.Clear();

            foreach (var (line, index) in posting.Select((l, i) => (l, i)))
            {
                if (index > 0 && index % PostChunk == 0)
                {
                    await _db.SaveChangesAsync(ct);
                    _db.ChangeTracker.Clear();
                }

                var info = byId[line.VariantId];
                var quantity = line.Quantity ?? 0m;
                if (quantity > 0m)
                {
                    await PutStockInAsync(entry, line, info, quantity, userId, entryDate, tx, ct);
                    stockLines++;
                }

                if (line.SellingPrice is not null || line.ReorderLevel is not null)
                {
                    var variant = await _db.ProductVariants.IgnoreQueryFilters().FirstAsync(v => v.OrganizationId == org && v.Id == line.VariantId, ct);
                    if (line.SellingPrice is { } price) variant.SellingPrice = price;
                    if (line.ReorderLevel is { } reorder) variant.ReorderPoint = reorder;
                    updated.Add(line.VariantId);
                }
            }
            await _db.SaveChangesAsync(ct);

            return new BulkPostResult { Uuid = entry.Uuid, EntryNumber = entry.EntryNumber, StockLines = stockLines, ProductsUpdated = updated.Count };
        }, ct);
    }

    private async Task<List<Guid>> VariantUuidsAsync(BulkStockEntry entry, CancellationToken ct)
    {
        var org = Org;
        var ids = entry.Lines.Select(l => l.VariantId).Distinct().ToList();
        var uuids = new List<Guid>();
        foreach (var chunk in ids.Chunk(1000))
            uuids.AddRange(await _db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.OrganizationId == org && chunk.Contains(v.Id)).Select(v => v.Uuid).ToListAsync(ct));
        return uuids;
    }

    private static BulkLineModel ToModel(BulkStockEntryLine l, IReadOnlyDictionary<int, BulkVariantInfo> byId) => new()
    {
        VariantUuid = byId.TryGetValue(l.VariantId, out var v) ? v.Uuid : Guid.Empty, Sku = v?.Sku,
        Quantity = l.Quantity, BatchNumber = l.BatchNumber, ExpiryDate = l.ExpiryDate, UnitCost = l.UnitCost,
        SellingPrice = l.SellingPrice, ReorderLevel = l.ReorderLevel
    };

    private async Task PutStockInAsync(
        BulkStockEntry entry, BulkStockEntryLine line, BulkVariantInfo info, decimal quantity, int userId, DateTime entryDate,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? tx, CancellationToken ct)
    {
        var org = Org;
        var batch = info.BatchRequired ? line.BatchNumber : null;
        var cost = line.UnitCost ?? 0m;

        if (info.IsMedicine)   // held by batch from now on, however the product was set up
        {
            var product = await _db.Products.IgnoreQueryFilters().FirstAsync(p => p.OrganizationId == org && p.Uuid == info.ProductUuid, ct);
            product.IsBatchTracked = true;
        }

        var item = batch is { } b
            ? _db.InventoryItems.Local.FirstOrDefault(i => i.VariantId == info.Id && i.WarehouseId == entry.WarehouseId && i.BatchNumber == b)
              ?? await _db.InventoryItems.IgnoreQueryFilters().FirstOrDefaultAsync(i =>
                    i.OrganizationId == org && i.VariantId == info.Id && i.WarehouseId == entry.WarehouseId && i.BatchNumber == b, ct)
            : _db.InventoryItems.Local.FirstOrDefault(i => i.VariantId == info.Id && i.WarehouseId == entry.WarehouseId && i.BatchNumber == null && i.SerialNumber == null)
              ?? await _db.InventoryItems.IgnoreQueryFilters().FirstOrDefaultAsync(i =>
                    i.OrganizationId == org && i.VariantId == info.Id && i.WarehouseId == entry.WarehouseId && i.BatchNumber == null && i.SerialNumber == null, ct);

        if (item is null)
        {
            _db.InventoryItems.Add(new InventoryItem
            {
                Uuid = Guid.NewGuid(), OrganizationId = org, VariantId = info.Id, WarehouseId = entry.WarehouseId,
                BatchNumber = batch, ExpiryDate = batch is null ? null : line.ExpiryDate, QtyOnHand = quantity, UnitCost = cost,
                LastUpdated = DateTime.UtcNow
            });
        }
        else
        {
            var total = item.QtyOnHand + quantity;
            item.UnitCost = item.UnitCost is { } old && item.QtyOnHand > 0m && total > 0m
                ? Math.Round((item.QtyOnHand * old + quantity * cost) / total, 4)
                : cost;
            item.QtyOnHand = total;
            if (line.ExpiryDate is { } e && batch is not null) item.ExpiryDate = e;
            item.LastUpdated = DateTime.UtcNow;
        }

        await _ledger.CreateEntryAsync(new LedgerEntryCommand
        {
            VariantId = info.Id, WarehouseId = entry.WarehouseId,
            TransactionType = InventoryTransactionType.BulkStockEntry, ReferenceType = ReferenceType,
            ReferenceId = entry.Uuid, ReferenceNumber = entry.EntryNumber,
            QuantityIn = quantity, UnitCost = cost, TransactionDate = entryDate,
            Notes = batch is null ? $"Bulk stock entry {entry.EntryNumber}" : $"Bulk stock entry {entry.EntryNumber}, batch {batch}",
            CreatedBy = userId, BatchNumber = batch, ExpiryDate = batch is null ? null : line.ExpiryDate,
            SourceType = "ADJUSTMENT", SourceName = "Bulk stock entry", DestinationType = "WAREHOUSE", DestinationName = entry.Warehouse.Name
        }, tx);
        foreach (var e in _db.ChangeTracker.Entries<InventoryLedgerEntry>())
            if (e.State == EntityState.Added && e.Entity.OrganizationId == Guid.Empty) e.Entity.OrganizationId = org;

        // Saved per entry: the ledger reads the running balance from the database.
        await _db.SaveChangesAsync(ct);

        if (_productLedger is not null)
            await _productLedger.AppendEntryAsync(new ProductLedgerPosting(
                info.Uuid, OpeningStockImportTarget.ProductLedgerEntryType, ProductLedgerDirections.In, quantity, cost,
                ReferenceType, entry.Uuid, entry.EntryNumber, userId, ProductUuid: info.ProductUuid,
                Narration: $"Bulk stock entry {entry.EntryNumber}, {entry.Warehouse.Name}", EntryDate: entryDate),
                tx?.GetDbTransaction());
    }
}
