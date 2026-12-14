using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Demand.Data;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Warehouse.Data;
using SMS.Modules.Warehouse.Domain;
using SMS.Modules.Warehouse.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;
using InventoryWarehouse = SMS.Modules.Inventory.Domain.Warehouse;

namespace SMS.Modules.Warehouse.Tests;

/// <summary>Pharmacy module — every supplier return line that gives stock back is tied to a product and batch.</summary>
public class PharmacyReturnTests
{
    private sealed record Shop(
        InventoryDbContext Inv, WarehouseDbContext Wh, DemandDbContext Demand, Guid WarehouseUuid, Guid ProductUuid, Guid VariantUuid)
    {
        public Task<List<ReturnDeduction>> Plan(params SupplierReturnOrderLine[] lines) =>
            PharmacyReturn.PlanAsync(Inv, Wh, Demand, WarehouseUuid, lines);
    }

    private static async Task<Shop> NewShop(bool medicine = true)
    {
        var tenant = new StaticTenantContext { OrganizationId = Guid.NewGuid() };
        var name = Guid.NewGuid().ToString();
        var inv = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(name).Options, tenant);
        var wh = new WarehouseDbContext(new DbContextOptionsBuilder<WarehouseDbContext>().UseInMemoryDatabase(name + "w").Options, tenant);
        var demand = new DemandDbContext(new DbContextOptionsBuilder<DemandDbContext>().UseInMemoryDatabase(name + "d").Options, tenant);

        var warehouse = new InventoryWarehouse { Uuid = Guid.NewGuid(), OrganizationId = tenant.OrganizationId, Name = "Shop", Code = "SHOP" };
        var product = new Product
        {
            Uuid = Guid.NewGuid(), OrganizationId = tenant.OrganizationId, Name = "Paracetamol", Sku = "MED", IsActive = true, IsStockable = true,
            Pharma = medicine ? new ProductPharmaDetail { OrganizationId = tenant.OrganizationId, GenericName = "acetaminophen" } : null
        };
        product.Variants.Add(new ProductVariant
        {
            Uuid = Guid.NewGuid(), OrganizationId = tenant.OrganizationId, Sku = "MED-A", VariantName = "Default", IsDefault = true, IsActive = true
        });
        inv.Warehouses.Add(warehouse);
        inv.Products.Add(product);
        await inv.SaveChangesAsync();

        foreach (var (batch, qty) in new[] { ("NEW", 20m), ("OLD", 5m) })
            inv.InventoryItems.Add(new InventoryItem
            {
                OrganizationId = tenant.OrganizationId, VariantId = product.Variants.First().Id, WarehouseId = warehouse.Id,
                BatchNumber = batch, ExpiryDate = new DateTime(2025, 1, 1), QtyOnHand = qty
            });
        await inv.SaveChangesAsync();

        return new Shop(inv, wh, demand, warehouse.Uuid, product.Uuid, product.Variants.First().Uuid);
    }

    private static SupplierReturnOrderLine Line(decimal qty, Guid? product = null, string? batch = null, Guid? grnLine = null, int no = 1) =>
        new() { LineNo = no, ItemDescription = "Panadol", QtyToReturn = qty, ProductUuid = product, BatchNumber = batch, GrnLineUuid = grnLine };

    private static async Task<Guid> Received(Shop shop, string? batch, decimal accepted, decimal rejected = 0)
    {
        var line = new GrnLine
        {
            UUID = Guid.NewGuid(), VariantUuid = shop.VariantUuid, ItemDescription = "Panadol", BatchNumber = batch,
            QtyReceived = accepted + rejected, QtyAccepted = accepted, QtyRejected = rejected
        };
        shop.Wh.GrnLines.Add(line);
        await shop.Wh.SaveChangesAsync();
        return line.UUID;
    }

    private static Task<UnprocessableEntityException> Refused(Shop shop, params SupplierReturnOrderLine[] lines) =>
        FluentActions.Invoking(() => shop.Plan(lines)).Should().ThrowAsync<UnprocessableEntityException>()
            .ContinueWith(t => t.Result.Which);

    [Fact]
    public async Task A_hand_typed_line_needs_a_product_and_a_medicine_needs_its_batch()
    {
        var shop = await NewShop();

        (await Refused(shop, Line(1))).Message.Should().Contain("pick the product");
        (await Refused(shop, Line(1, shop.ProductUuid))).Message.Should().Contain("choose the batch");
        (await Refused(shop, Line(1, shop.ProductUuid, "NOPE"))).Message.Should().Contain("0 in this warehouse");

        var line = Line(5, shop.ProductUuid, "OLD");   // expired stock goes back to the supplier
        var taken = (await shop.Plan(line)).Should().ContainSingle().Subject;
        (taken.Item.BatchNumber, line.VariantUuid).Should().Be(("OLD", (Guid?)shop.VariantUuid));
    }

    [Fact]
    public async Task Two_lines_on_one_batch_cannot_take_more_than_it_holds()
    {
        var shop = await NewShop();

        (await Refused(shop, Line(3, shop.ProductUuid, "OLD"), Line(3, shop.ProductUuid, "OLD", no: 2)))
            .Message.Should().Contain("2 in this warehouse, 3 to return");
    }

    [Fact]
    public async Task A_goods_receipt_line_brings_its_product_and_batch_and_rejected_goods_take_nothing()
    {
        var shop = await NewShop();
        var accepted = await Received(shop, "OLD", accepted: 5);
        var rejected = await Received(shop, "BAD", accepted: 0, rejected: 4);

        var line = Line(2, batch: "NEW", grnLine: accepted);   // the receipt's batch counts, not the one sent with the line
        var taken = await shop.Plan(line, Line(4, grnLine: rejected, no: 2));

        taken.Should().ContainSingle().Which.Item.BatchNumber.Should().Be("OLD");
        line.ProductUuid.Should().Be(shop.ProductUuid);
    }

    [Fact]
    public async Task A_product_that_is_not_a_medicine_needs_no_batch()
    {
        var shop = await NewShop(medicine: false);

        var taken = await shop.Plan(Line(8, shop.ProductUuid));

        taken.Should().ContainSingle().Which.Item.BatchNumber.Should().Be("NEW", "the row holding the most is taken");
    }
}
