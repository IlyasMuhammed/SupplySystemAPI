using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SMS.Modules.Inventory.BulkStock;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Inventory.Tests;

/// <summary>Bulk stock entry: the line rules, the paged grid, the draft, the single-transaction post and the Excel round trip.</summary>
public class BulkStockEntryTests
{
    private const int User = 9;
    private static readonly DateTime Next = DateTime.UtcNow.Date.AddYears(1);
    private static readonly DateTime Past = DateTime.UtcNow.Date.AddDays(-3);

    // ── The rules, on their own ─────────────────────────────────────────────────

    private static readonly Guid MedUuid = Guid.NewGuid(), PlainUuid = Guid.NewGuid(), SerialUuid = Guid.NewGuid();

    private static Dictionary<Guid, BulkVariantInfo> Variants() => new()
    {
        [MedUuid]    = new(1, MedUuid, Guid.NewGuid(), "MED-1", "Paracetamol", true, true, false, false, true, Mrp: 50m),
        [PlainUuid]  = new(2, PlainUuid, Guid.NewGuid(), "GZ-1", "Gauze", true, true, false, false, false, Mrp: null),
        [SerialUuid] = new(3, SerialUuid, Guid.NewGuid(), "DEV-1", "Device", true, true, true, false, false, Mrp: null),
    };

    private static List<BulkIssue> Check(IReadOnlyCollection<BulkHeldBatch>? held = null, params BulkLineModel[] lines) =>
        BulkStockRules.Check(lines.Select((l, i) => (i + 1, l)).ToList(), Variants(), held ?? [], ExpiryCalendar.At(DateTime.UtcNow, null));

    private static BulkLineModel Line(Guid variant, decimal? qty = 10, string? batch = null, DateTime? expiry = null,
        decimal? cost = 5m, decimal? price = null, decimal? reorder = null) =>
        new() { VariantUuid = variant, Quantity = qty, BatchNumber = batch, ExpiryDate = expiry, UnitCost = cost, SellingPrice = price, ReorderLevel = reorder };

    [Fact]
    public void A_medicine_needs_batch_and_expiry()
    {
        var issues = Check(null, Line(MedUuid));
        issues.Select(i => (i.Field, i.Code)).Should().BeEquivalentTo(new[] { ("batchNumber", "REQUIRED"), ("expiryDate", "REQUIRED") });
    }

    [Fact]
    public void An_expired_date_is_refused_but_today_and_later_pass()
    {
        Check(null, Line(MedUuid, batch: "B1", expiry: Past)).Should().ContainSingle(i => i.Code == "EXPIRED");
        Check(null, Line(MedUuid, batch: "B1", expiry: DateTime.UtcNow.Date.AddDays(1))).Should().BeEmpty();
    }

    [Fact]
    public void A_batch_already_on_the_shelf_keeps_its_expiry()
    {
        var held = new[] { new BulkHeldBatch(1, "B1", Next) };
        Check(held, Line(MedUuid, batch: "b1", expiry: Next.AddDays(30))).Should().ContainSingle(i => i.Code == "EXPIRY_MISMATCH");
        Check(held, Line(MedUuid, batch: "B1", expiry: Next)).Should().BeEmpty();
    }

    [Fact]
    public void Stock_in_needs_a_cost_and_a_plain_product_takes_no_batch()
    {
        Check(null, Line(PlainUuid, cost: null)).Should().ContainSingle(i => i.Field == "unitCost" && i.Code == "REQUIRED");
        Check(null, Line(PlainUuid, batch: "X")).Should().ContainSingle(i => i.Code == "BATCH_NOT_TRACKED");
        Check(null, Line(PlainUuid)).Should().BeEmpty();
    }

    [Fact]
    public void A_price_only_line_is_fine_an_empty_line_is_not_and_the_price_may_not_pass_the_mrp()
    {
        Check(null, Line(PlainUuid, qty: null, cost: null, price: 12m, reorder: 5m)).Should().BeEmpty();
        Check(null, Line(PlainUuid, qty: null, cost: null)).Should().ContainSingle(i => i.Code == "EMPTY_LINE");
        Check(null, Line(MedUuid, qty: null, cost: null, price: 60m)).Should().ContainSingle(i => i.Code == "ABOVE_MRP");
        Check(null, Line(PlainUuid, qty: null, cost: 3m, price: 1m)).Should().ContainSingle(i => i.Code == "QUANTITY_REQUIRED");
    }

    [Fact]
    public void A_negative_number_a_serial_product_an_unknown_product_and_a_repeated_batch_are_refused()
    {
        Check(null, Line(PlainUuid, qty: -1)).Should().ContainSingle(i => i.Field == "quantity" && i.Code == "OUT_OF_RANGE");
        Check(null, Line(SerialUuid)).Should().ContainSingle(i => i.Code == "SERIAL_TRACKED");
        Check(null, Line(Guid.NewGuid())).Should().ContainSingle(i => i.Code == "UNKNOWN_PRODUCT");
        Check(null, Line(MedUuid, batch: "B1", expiry: Next), Line(MedUuid, batch: "b1", expiry: Next))
            .Should().ContainSingle(i => i.Code == "DUPLICATE_IN_DRAFT" && i.Row == 2);
        Check(null, Line(MedUuid, batch: "B1", expiry: Next), Line(MedUuid, batch: "B2", expiry: Next)).Should().BeEmpty();
    }

    // ── The service ─────────────────────────────────────────────────────────────

    private static IModuleGate Gate(bool pharmacy = true)
    {
        var gate = new Mock<IModuleGate>();
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), ModuleCodes.Pharmacy, It.IsAny<CancellationToken>())).ReturnsAsync(pharmacy);
        return gate.Object;
    }

    internal sealed record Shop(
        InventoryDbContext Db, BulkStockEntryService Service, Mock<IProductLedgerService> ProductLedger, Guid Org,
        Guid MedUuid, Guid GauzeUuid, Guid OtherOrgUuid, Guid WarehouseUuid, int WarehouseId);

    internal static async Task<Shop> NewShop()
    {
        var tenant = new StaticTenantContext { OrganizationId = Guid.NewGuid() };
        var org = tenant.OrganizationId;
        var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, tenant);

        var category = new ProductCategory { OrganizationId = org, Name = "Tablets", Code = "TAB" };
        db.ProductCategories.Add(category);
        await db.SaveChangesAsync();

        Product Make(Guid orgId, string sku, string name, bool pharma, decimal? mrp = null)
        {
            var p = new Product
            {
                Uuid = Guid.NewGuid(), OrganizationId = orgId, Sku = sku, Name = name, IsActive = true, IsStockable = true,
                CategoryId = pharma ? category.Id : null, Brand = pharma ? "Getz" : null,
                Pharma = pharma ? new ProductPharmaDetail { OrganizationId = orgId, GenericName = "Paracetamol", DosageForm = "Tablet", Strength = "500mg" } : null
            };
            p.Variants.Add(new ProductVariant
            {
                Uuid = Guid.NewGuid(), OrganizationId = orgId, Sku = sku + "-A", VariantName = "Default", IsDefault = true, IsActive = true, Mrp = mrp
            });
            return p;
        }
        var med = Make(org, "MED-1", "Panadol 500mg", true, mrp: 50m);
        var gauze = Make(org, "GZ-1", "Gauze roll", false);
        var other = Make(Guid.NewGuid(), "MED-9", "Other pharmacy's Panadol", true);
        db.Products.AddRange(med, gauze, other);
        var warehouse = new Domain.Warehouse { Uuid = Guid.NewGuid(), OrganizationId = org, Name = "Shop", Code = "SHOP", IsActive = true };
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();

        var productLedger = new Mock<IProductLedgerService>();
        var service = new BulkStockEntryService(
            db, tenant, new InventoryLedgerService(db, NullLogger<InventoryLedgerService>.Instance), Gate(), null, productLedger.Object);
        return new Shop(db, service, productLedger, org, med.Variants.First().Uuid, gauze.Variants.First().Uuid,
            other.Variants.First().Uuid, warehouse.Uuid, warehouse.Id);
    }

    internal static BulkSaveRequest Draft(Shop s, params BulkLineModel[] lines) => new() { WarehouseUuid = s.WarehouseUuid, Lines = lines.ToList() };

    [Fact]
    public async Task The_grid_pages_searches_filters_and_stays_inside_the_organization()
    {
        var s = await NewShop();

        var all = await s.Service.GridAsync(new BulkGridFilter());
        all.Total.Should().Be(2, "the other organization's medicine is not listed");
        all.Items.Select(i => i.Sku).Should().BeEquivalentTo(["MED-1-A", "GZ-1-A"]);
        all.Items.Single(i => i.Sku == "MED-1-A").Should().Match<BulkGridRow>(r =>
            r.IsMedicine && r.BatchRequired && r.ExpiryRequired && r.GenericName == "Paracetamol" && r.Manufacturer == "Getz" && r.Mrp == 50m);
        all.Items.Single(i => i.Sku == "GZ-1-A").BatchRequired.Should().BeFalse();

        (await s.Service.GridAsync(new BulkGridFilter { Search = "Panadol" })).Items.Should().ContainSingle(i => i.Sku == "MED-1-A");
        (await s.Service.GridAsync(new BulkGridFilter { Search = "Paracetamol" })).Items.Should().ContainSingle(i => i.Sku == "MED-1-A");
        (await s.Service.GridAsync(new BulkGridFilter { Salt = "Paracetamol", Form = "Tablet", Manufacturer = "Getz" })).Total.Should().Be(1);
        (await s.Service.GridAsync(new BulkGridFilter { Form = "Syrup" })).Total.Should().Be(0);
        (await s.Service.GridAsync(new BulkGridFilter { PageSize = 1, Page = 2 })).Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task Zero_stock_only_hides_what_the_shelf_already_holds()
    {
        var s = await NewShop();
        var gauzeId = await s.Db.ProductVariants.Where(v => v.Uuid == s.GauzeUuid).Select(v => v.Id).SingleAsync();
        s.Db.InventoryItems.Add(new InventoryItem { OrganizationId = s.Org, VariantId = gauzeId, WarehouseId = s.WarehouseId, QtyOnHand = 4m });
        await s.Db.SaveChangesAsync();

        var zero = await s.Service.GridAsync(new BulkGridFilter { ZeroStockOnly = true, WarehouseUuid = s.WarehouseUuid });
        zero.Items.Select(i => i.Sku).Should().BeEquivalentTo(["MED-1-A"]);
        (await s.Service.GridAsync(new BulkGridFilter())).Items.Single(i => i.Sku == "GZ-1-A").OnHand.Should().Be(4m);

        var facets = await s.Service.FacetsAsync();
        facets.Salts.Should().BeEquivalentTo(["Paracetamol"]);
        facets.Categories.Should().ContainSingle(c => c.Name == "Tablets");
    }

    [Fact]
    public async Task A_draft_saves_reloads_and_lists_what_blocks_posting()
    {
        var s = await NewShop();
        var saved = await s.Service.SaveAsync(null, Draft(s,
            new BulkLineModel { VariantUuid = s.MedUuid, Quantity = 20, UnitCost = 4m },
            new BulkLineModel { VariantUuid = s.GauzeUuid, Quantity = 5, UnitCost = 2m }), User);

        saved.Status.Should().Be("DRAFT");
        saved.EntryNumber.Should().StartWith($"BSE-{DateTime.UtcNow.Year}-");
        saved.Lines.Should().HaveCount(2);
        saved.Issues.Should().Contain(i => i.Row == 1 && i.Field == "batchNumber").And.Contain(i => i.Row == 1 && i.Field == "expiryDate");
        saved.Issues.Should().NotContain(i => i.Row == 2);

        var again = await s.Service.SaveAsync(saved.Uuid, Draft(s, new BulkLineModel { VariantUuid = s.GauzeUuid, Quantity = 7, UnitCost = 2m }), User);
        again.Uuid.Should().Be(saved.Uuid);
        again.Lines.Should().ContainSingle().Which.Quantity.Should().Be(7);
        (await s.Service.ListAsync("DRAFT")).Should().ContainSingle(l => l.LineCount == 1);

        await FluentActions.Awaiting(() => s.Service.SaveAsync(null, Draft(s, new BulkLineModel { VariantUuid = s.OtherOrgUuid, Quantity = 1, UnitCost = 1m }), User))
            .Should().ThrowAsync<BadRequestException>("another organization's product is not in this catalog");
    }

    [Fact]
    public async Task Post_moves_the_stock_updates_price_and_reorder_level_and_cannot_run_twice()
    {
        var s = await NewShop();
        var draft = await s.Service.SaveAsync(null, Draft(s,
            new BulkLineModel { VariantUuid = s.MedUuid, Quantity = 20, BatchNumber = "B1", ExpiryDate = Next, UnitCost = 4m, SellingPrice = 9.5m, ReorderLevel = 12m },
            new BulkLineModel { VariantUuid = s.MedUuid, Quantity = 10, BatchNumber = "B2", ExpiryDate = Next.AddMonths(2), UnitCost = 5m },
            new BulkLineModel { VariantUuid = s.GauzeUuid, Quantity = null, SellingPrice = 3m, ReorderLevel = 2m }), User);
        draft.Issues.Should().BeEmpty();

        var result = await s.Service.PostAsync(draft.Uuid, User);
        result.StockLines.Should().Be(2);
        result.ProductsUpdated.Should().Be(2);

        var items = await s.Db.InventoryItems.AsNoTracking().OrderBy(i => i.BatchNumber).ToListAsync();
        items.Should().HaveCount(2);
        items.Select(i => (i.BatchNumber, i.QtyOnHand, i.UnitCost)).Should().Equal(("B1", 20m, 4m), ("B2", 10m, 5m));
        items[0].ExpiryDate.Should().Be(Next);

        var ledger = await s.Db.InventoryLedgerEntries.AsNoTracking().ToListAsync();
        ledger.Should().HaveCount(2).And.OnlyContain(e => e.TransactionType == InventoryTransactionType.BulkStockEntry && e.ReferenceNumber == draft.EntryNumber);
        s.ProductLedger.Verify(p => p.AppendEntryAsync(It.IsAny<ProductLedgerPosting>(), It.IsAny<System.Data.Common.DbTransaction?>()), Times.Exactly(2));

        var med = await s.Db.ProductVariants.AsNoTracking().SingleAsync(v => v.Uuid == s.MedUuid);
        (med.SellingPrice, med.ReorderPoint).Should().Be((9.5m, 12m));
        var gauze = await s.Db.ProductVariants.AsNoTracking().SingleAsync(v => v.Uuid == s.GauzeUuid);
        (gauze.SellingPrice, gauze.ReorderPoint).Should().Be((3m, 2m));
        (await s.Db.Products.AsNoTracking().SingleAsync(p => p.Sku == "MED-1")).IsBatchTracked.Should().BeTrue();

        (await s.Service.GetAsync(draft.Uuid)).Status.Should().Be("POSTED");
        await FluentActions.Awaiting(() => s.Service.PostAsync(draft.Uuid, User)).Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => s.Service.SaveAsync(draft.Uuid, Draft(s), User)).Should().ThrowAsync<ConflictException>();
        (await s.Db.InventoryLedgerEntries.CountAsync()).Should().Be(2, "the second post moved nothing");
    }

    [Fact]
    public async Task Stock_added_to_a_batch_already_held_is_averaged_and_a_draft_with_problems_is_not_posted()
    {
        var s = await NewShop();
        var medId = await s.Db.ProductVariants.Where(v => v.Uuid == s.MedUuid).Select(v => v.Id).SingleAsync();
        s.Db.InventoryItems.Add(new InventoryItem { OrganizationId = s.Org, VariantId = medId, WarehouseId = s.WarehouseId, BatchNumber = "B1", ExpiryDate = Next, QtyOnHand = 10m, UnitCost = 2m });
        await s.Db.SaveChangesAsync();

        var bad = await s.Service.SaveAsync(null, Draft(s, new BulkLineModel { VariantUuid = s.MedUuid, Quantity = 10, BatchNumber = "B1", ExpiryDate = Next.AddDays(40), UnitCost = 4m }), User);
        bad.Issues.Should().ContainSingle(i => i.Code == "EXPIRY_MISMATCH");
        await FluentActions.Awaiting(() => s.Service.PostAsync(bad.Uuid, User)).Should().ThrowAsync<BadRequestException>();
        (await s.Db.InventoryItems.AsNoTracking().SingleAsync()).QtyOnHand.Should().Be(10m);
        (await s.Service.GetAsync(bad.Uuid)).Status.Should().Be("DRAFT");

        var good = await s.Service.SaveAsync(bad.Uuid, Draft(s, new BulkLineModel { VariantUuid = s.MedUuid, Quantity = 10, BatchNumber = "B1", ExpiryDate = Next, UnitCost = 4m }), User);
        await s.Service.PostAsync(good.Uuid, User);
        var item = await s.Db.InventoryItems.AsNoTracking().SingleAsync();
        (item.QtyOnHand, item.UnitCost).Should().Be((20m, 3m));
    }

    [Fact]
    public async Task A_batch_keeps_one_expiry_across_warehouses()
    {
        var s = await NewShop();
        var medId = await s.Db.ProductVariants.Where(v => v.Uuid == s.MedUuid).Select(v => v.Id).SingleAsync();
        var branch = new Domain.Warehouse { Uuid = Guid.NewGuid(), OrganizationId = s.Org, Name = "Branch", Code = "BR", IsActive = true };
        s.Db.Warehouses.Add(branch);
        await s.Db.SaveChangesAsync();
        s.Db.InventoryItems.Add(new InventoryItem { OrganizationId = s.Org, VariantId = medId, WarehouseId = branch.Id, BatchNumber = "B1", ExpiryDate = Next, QtyOnHand = 3m });
        await s.Db.SaveChangesAsync();

        var draft = await s.Service.SaveAsync(null, Draft(s, new BulkLineModel { VariantUuid = s.MedUuid, Quantity = 10, BatchNumber = "B1", ExpiryDate = Next.AddDays(40), UnitCost = 4m }), User);
        draft.Issues.Should().ContainSingle(i => i.Code == "EXPIRY_MISMATCH");
    }

    [Fact]
    public async Task A_save_over_someone_elses_change_is_refused_and_a_draft_knows_whose_it_is()
    {
        var s = await NewShop();
        BulkLineModel Gauze(decimal qty) => new() { VariantUuid = s.GauzeUuid, Quantity = qty, UnitCost = 2m };
        var opened = await s.Service.SaveAsync(null, Draft(s, Gauze(1)), User);
        var theirs = Draft(s, Gauze(2)); theirs.Version = opened.Version;
        (await s.Service.SaveAsync(opened.Uuid, theirs, User + 1)).Version.Should().Be(opened.Version + 1);

        var mine = Draft(s, Gauze(3)); mine.Version = opened.Version;
        await FluentActions.Awaiting(() => s.Service.SaveAsync(opened.Uuid, mine, User)).Should().ThrowAsync<ConflictException>();
        (await s.Service.GetAsync(opened.Uuid)).Lines.Single().Quantity.Should().Be(2m);

        (await s.Service.ListAsync("DRAFT", User)).Single().IsMine.Should().BeTrue();
        (await s.Service.ListAsync("DRAFT", User + 1)).Single().IsMine.Should().BeFalse();
    }

    [Fact]
    public async Task A_sheet_longer_than_one_chunk_posts_every_line()
    {
        var s = await NewShop();
        var lines = Enumerable.Range(1, 450).Select(n => new BulkLineModel
            { VariantUuid = s.MedUuid, Quantity = 1, BatchNumber = $"L{n}", ExpiryDate = Next, UnitCost = 2m, SellingPrice = 9m }).ToArray();
        var draft = await s.Service.SaveAsync(null, Draft(s, lines), User);

        (await s.Service.PostAsync(draft.Uuid, User)).Should().Match<BulkPostResult>(r => r.StockLines == 450 && r.ProductsUpdated == 1);
        (await s.Db.InventoryItems.AsNoTracking().SumAsync(i => i.QtyOnHand)).Should().Be(450m);
        (await s.Db.ProductVariants.AsNoTracking().SingleAsync(v => v.Uuid == s.MedUuid)).SellingPrice.Should().Be(9m);
        (await s.Service.GetAsync(draft.Uuid)).Status.Should().Be("POSTED");
    }
}
