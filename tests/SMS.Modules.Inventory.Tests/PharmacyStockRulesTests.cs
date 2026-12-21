using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.Repositories;
using SMS.Modules.Inventory.Services;
using SMS.Modules.Inventory.Tests.Import;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;
using static SMS.Modules.Inventory.Tests.Import.ImportHarness;

namespace SMS.Modules.Inventory.Tests;

/// <summary>
/// Pharmacy module — a medicine keeps its batch and expiry date however stock comes in or moves: stock adjustment,
/// opening stock and warehouse transfer follow the goods receipt's rules.
/// </summary>
public class PharmacyStockRulesTests
{
    private const int User = 7;
    private static readonly DateTime Next = DateTime.UtcNow.Date.AddYears(1);
    private static readonly DateTime Past = DateTime.UtcNow.Date.AddDays(-3);

    private static IModuleGate Gate(bool pharmacy)
    {
        var gate = new Mock<IModuleGate>();
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), ModuleCodes.Pharmacy, It.IsAny<CancellationToken>())).ReturnsAsync(pharmacy);
        return gate.Object;
    }

    private sealed record Shop(InventoryDbContext Db, InventoryRepository Repo, int VariantId, Guid VariantUuid, int WarehouseId)
    {
        public Task<StockAdjustmentResult> Adjust(decimal quantity, string? batch = null, DateTime? expiry = null) =>
            Repo.CreateAdjustmentAsync(new CreateAdjustmentRequest
            {
                VariantId = VariantId, WarehouseId = WarehouseId, AdjType = "Count", QtyAdjusted = quantity,
                BatchNumber = batch, ExpiryDate = expiry
            }, User);

        public Task<List<InventoryItem>> Rows() => Db.InventoryItems.AsNoTracking().OrderBy(i => i.Id).ToListAsync();
    }

    private static async Task<Shop> NewShop(bool pharmacy = true)
    {
        var tenant = new StaticTenantContext { OrganizationId = Guid.NewGuid() };
        var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, tenant);

        var product = new Product
        {
            Uuid = Guid.NewGuid(), OrganizationId = tenant.OrganizationId, Name = "Paracetamol", Sku = "MED-1", IsActive = true,
            Pharma = new ProductPharmaDetail { OrganizationId = tenant.OrganizationId, GenericName = "acetaminophen" }
        };
        product.Variants.Add(new ProductVariant
        {
            Uuid = Guid.NewGuid(), OrganizationId = tenant.OrganizationId, Sku = "MED-1-A", VariantName = "Default",
            IsDefault = true, IsActive = true
        });
        db.Products.Add(product);
        var warehouse = new Domain.Warehouse
        {
            Uuid = Guid.NewGuid(), OrganizationId = tenant.OrganizationId, Name = "Shop", Code = "SHOP", IsActive = true
        };
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();

        var repo = new InventoryRepository(db, new InventoryLedgerService(db, NullLogger<InventoryLedgerService>.Instance), Gate(pharmacy));
        var variant = product.Variants.First();
        return new Shop(db, repo, variant.Id, variant.Uuid, warehouse.Id);
    }

    // ── Adjustments ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_medicine_is_brought_in_only_with_a_batch_and_an_unexpired_date()
    {
        var shop = await NewShop();

        foreach (var (batch, expiry) in new (string?, DateTime?)[] { (null, Next), ("B1", null), (null, null), ("B1", Past) })
            await shop.Invoking(s => s.Adjust(5, batch, expiry)).Should().ThrowAsync<UnprocessableEntityException>();
        (await shop.Rows()).Should().BeEmpty();

        await shop.Adjust(5, " B1 ", Next);
        await shop.Adjust(2, "B1");                 // a batch already held keeps its date
        var row = (await shop.Rows()).Should().ContainSingle().Subject;
        (row.BatchNumber, row.ExpiryDate, row.QtyOnHand).Should().Be(("B1", (DateTime?)Next, 7m));
        (await shop.Db.InventoryLedgerEntries.Select(e => e.BatchNumber).ToListAsync()).Should().Equal("B1", "B1");

        await shop.Invoking(s => s.Adjust(1, "B1", Next.AddDays(1))).Should().ThrowAsync<UnprocessableEntityException>()
            .WithMessage("*already in stock with expiry*");
    }

    [Fact]
    public async Task A_medicine_is_taken_off_the_batch_named_never_below_zero_and_expired_stock_can_be_written_off()
    {
        var shop = await NewShop();
        await shop.Adjust(5, "B1", Next);
        shop.Db.InventoryItems.Add(new InventoryItem
        {
            OrganizationId = (await shop.Rows())[0].OrganizationId, VariantId = shop.VariantId, WarehouseId = shop.WarehouseId,
            BatchNumber = "OLD", ExpiryDate = Past, QtyOnHand = 4
        });
        await shop.Db.SaveChangesAsync();

        await shop.Invoking(s => s.Adjust(-1)).Should().ThrowAsync<UnprocessableEntityException>().WithMessage("*give the batch number*");
        await shop.Invoking(s => s.Adjust(-1, "NONE")).Should().ThrowAsync<UnprocessableEntityException>();
        await shop.Invoking(s => s.Adjust(-6, "B1")).Should().ThrowAsync<UnprocessableEntityException>().WithMessage("Only 5*");

        await shop.Adjust(-4, "OLD");
        (await shop.Rows()).Select(r => (r.BatchNumber, r.QtyOnHand)).Should().Equal(("B1", 5m), ("OLD", 0m));
    }

    [Fact]
    public async Task A_waiting_adjustment_cannot_be_approved_after_its_batch_has_expired()
    {
        var shop = await NewShop();
        var raised = await shop.Adjust(500, "B1", Next);
        raised.Status.Should().Be("PENDING_APPROVAL");

        var row = await shop.Db.InventoryItems.SingleAsync();
        row.ExpiryDate = Past;
        await shop.Db.SaveChangesAsync();

        await shop.Invoking(s => s.Repo.ApproveAdjustmentAsync(raised.Uuid, User)).Should()
            .ThrowAsync<UnprocessableEntityException>().WithMessage("*expired*");
        (await shop.Rows()).Single().QtyOnHand.Should().Be(0m);
    }

    [Fact]
    public async Task A_business_without_the_pharmacy_module_adjusts_as_before_but_cannot_remove_more_than_is_available()
    {
        var shop = await NewShop(pharmacy: false);

        await shop.Adjust(5);
        var tooMuch = () => shop.Adjust(-8);
        await tooMuch.Should().ThrowAsync<BadRequestException>().WithMessage("*Only 5 available*");
        await shop.Adjust(-5);

        (await shop.Rows()).Should().ContainSingle().Which.QtyOnHand.Should().Be(0m);
    }

    // ── Transfers ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_medicine_with_no_batch_is_not_transferred(bool pharmacy)
    {
        var shop = await NewShop(pharmacy);
        var org = (await shop.Db.Products.FirstAsync()).OrganizationId;
        var branch = new Domain.Warehouse { Uuid = Guid.NewGuid(), OrganizationId = org, Name = "Branch", Code = "BR", IsActive = true };
        shop.Db.Warehouses.Add(branch);
        shop.Db.InventoryItems.Add(new InventoryItem { OrganizationId = org, VariantId = shop.VariantId, WarehouseId = shop.WarehouseId, QtyOnHand = 10 });
        await shop.Db.SaveChangesAsync();
        var from = (await shop.Db.Warehouses.SingleAsync(w => w.Code == "SHOP")).Uuid;

        var source = Guid.NewGuid();
        await new StockReservationService(shop.Db).ReserveAsync(
            ReservationSourceType.Delivery, source, [new ReservationRequest(shop.VariantUuid, from, 3m)], User);
        var poster = new GoodsIssuePoster(shop.Db, new InventoryLedgerService(shop.Db, NullLogger<InventoryLedgerService>.Instance),
            modules: Gate(pharmacy));
        var post = () => poster.PostAsync(ReservationSourceType.Delivery, source,
            new GoodsIssuePosting("DELIVERY", Guid.NewGuid(), "DLV-1", branch.Uuid, "Branch", null), User);

        if (pharmacy) await post.Should().ThrowAsync<ConflictException>().WithMessage("*no batch number or expiry date*");
        else (await post()).QuantityIn.Should().Be(3m);
    }

    // ── Opening stock ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Opening_stock_of_a_medicine_needs_a_batch_and_an_unexpired_date()
    {
        var h = new ImportHarness();
        var variant = await h.ProductAsync("MED");
        var product = await h.Db.Products.SingleAsync();
        product.Pharma = new ProductPharmaDetail { OrganizationId = h.Org, GenericName = "acetaminophen" };
        await h.WarehouseAsync();
        h.Db.InventoryItems.Add(new InventoryItem
        {
            OrganizationId = h.Org, VariantId = variant.Id, WarehouseId = h.Db.Warehouses.Single().Id,
            BatchNumber = "HELD", ExpiryDate = Next, QtyOnHand = 2
        });
        await h.Db.SaveChangesAsync();
        var target = new Inventory.Import.OpeningStockImportTarget(h.Db,
            new InventoryLedgerService(h.Db, NullLogger<InventoryLedgerService>.Instance), h.OpeningDate, h.ProductLedger, Gate(true));
        (string, string?)[] Line(string? batch, DateTime? expiry) =>
        [
            ("product_sku", "MED"), ("warehouse_code", "WH1"), ("quantity", "5"), ("unit_cost", "1"),
            ("batch_number", batch), ("expiry_date", expiry?.ToString("yyyy-MM-dd"))
        ];

        var checks = await target.ValidateAsync(h.Org,
        [
            Row(2, Line(null, Next)), Row(3, Line("B1", null)), Row(4, Line("B2", Past)), Row(5, Line("HELD", Next.AddDays(30))),
            Row(6, Line("B3", Next))
        ]);

        checks[0].Errors.Should().ContainSingle(e => e.Field == "batch_number");
        checks[1].Errors.Should().ContainSingle(e => e.Field == "expiry_date" && e.Message.Contains("required"));
        checks[2].Errors.Should().ContainSingle(e => e.Field == "expiry_date" && e.Message.Contains("expired"));
        checks[3].Errors.Should().ContainSingle(e => e.Field == "expiry_date" && e.Message.Contains("already in stock"));
        checks[4].Errors.Should().BeEmpty();

        await target.ApplyAsync(h.Org, User, [Create(6, Line("B3", Next))]);
        await using var db = h.NewContext();
        var row = await db.InventoryItems.IgnoreQueryFilters().SingleAsync(i => i.BatchNumber == "B3");
        (row.ExpiryDate, row.QtyOnHand).Should().Be(((DateTime?)Next, 5m));
        (await db.Products.IgnoreQueryFilters().SingleAsync()).IsBatchTracked.Should().BeTrue();
        (await db.InventoryLedgerEntries.IgnoreQueryFilters().SingleAsync()).BatchNumber.Should().Be("B3");
    }
}
