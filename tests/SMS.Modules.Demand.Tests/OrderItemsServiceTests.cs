using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Demand.Data;
using SMS.Modules.Demand.Domain;
using SMS.Modules.Demand.Services;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Demand.Tests;

/// <summary>What the purchase order screen offers: items by name, salt or barcode with their stock, and what a supplier's items run low on.</summary>
public class OrderItemsServiceTests
{
    private static readonly Guid Acme = Guid.NewGuid();
    private readonly DemandDbContext _demand;
    private readonly InventoryDbContext _inv;
    private readonly OrderItemsService _service;

    public OrderItemsServiceTests()
    {
        var name = Guid.NewGuid().ToString();
        var tenant = new StaticTenantContext();
        _demand = new DemandDbContext(new DbContextOptionsBuilder<DemandDbContext>().UseInMemoryDatabase(name).Options, tenant);
        _inv = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(name).Options, tenant);
        _service = new OrderItemsService(_demand, _inv);
    }

    private ProductVariant Item(string name, decimal onHand, decimal? level, string? salt = null, Guid? supplier = null, string? barcode = null, string? variant = null)
    {
        var p = new Product { Name = name, Sku = name[..3].ToUpper(), UomCode = "PKT", IsActive = true, IsPurchasable = true, IsStockable = true, ReorderQty = 40m };
        if (salt is not null) p.Pharma = new ProductPharmaDetail { GenericName = salt, Strength = "500 mg", DosageForm = "Tablet", PackSize = "10 x 10's" };
        var v = new ProductVariant
        {
            Sku = name[..3].ToUpper() + "-1", VariantName = variant ?? name, IsDefault = variant is null, IsActive = true, Product = p, PurchasePrice = 90m, LastPurchasePrice = 100m,
            ReorderPoint = level, DefaultSupplierId = supplier, Barcode = barcode
        };
        p.Variants.Add(v);
        _inv.Products.Add(p);
        _inv.SaveChanges();
        // Two places: the order looks at all of them together.
        _inv.InventoryItems.AddRange(new InventoryItem { VariantId = v.Id, WarehouseId = 1, QtyOnHand = onHand - 1m }, new InventoryItem { VariantId = v.Id, WarehouseId = 2, QtyOnHand = 1m });
        _inv.SaveChanges();
        return v;
    }

    [Fact]
    public async Task An_item_is_found_by_name_salt_and_barcode_with_stock_and_last_price()
    {
        var v = Item("Panadol", 12m, 20m, "Paracetamol", barcode: "8964");
        foreach (var found in new[] { await _service.FindAsync("pana", null, null), await _service.FindAsync("paracet", null, null), await _service.FindAsync(null, "8964", null), await _service.FindAsync(null, null, [v.Uuid]) })
        {
            var item = found.Should().ContainSingle().Subject;
            (item.Name, item.OnHand, item.ReorderPoint, item.ReorderQty, item.LastPrice, item.Unit).Should().Be(("Panadol", 12m, 20m, 40m, 100m, "PKT"));
            item.Specification.Should().Be("Paracetamol 500 mg, Tablet, 10 x 10's");
        }
        (await _service.FindAsync(" ", null, null)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_variant_is_named_with_its_product_once()
    {
        Item("Panadol", 1m, null, variant: "Panadol Syrup");
        Item("Shoe", 1m, null, variant: "Red 42");
        (await _service.FindAsync("panadol", null, null))[0].Name.Should().Be("Panadol Syrup");
        (await _service.FindAsync("shoe", null, null))[0].Name.Should().Be("Shoe - Red 42");
    }

    [Fact]
    public async Task Low_stock_lists_what_comes_from_this_supplier_only()
    {
        Item("Usual", 5m, 10m, supplier: Acme);
        var bought = Item("Bought", 10m, 10m);
        Item("Plenty", 11m, 10m, supplier: Acme);
        Item("NoLevel", 1m, null, supplier: Acme);
        var other = Item("Other", 1m, 10m, supplier: Guid.NewGuid());
        void Order(Guid supplier, string status, ProductVariant v)
        {
            var po = new PurchaseOrder { UUID = Guid.NewGuid(), PoNumber = "PO", SupplierId = supplier, SupplierName = "x", Status = status };
            po.Lines.Add(new PurchaseOrderLine { UUID = Guid.NewGuid(), LineNo = 1, VariantUuid = v.Uuid, ItemDescription = "x", Quantity = 1m });
            _demand.PurchaseOrders.Add(po);
            _demand.SaveChanges();
        }
        Order(Acme, "RECEIVED", bought);
        Order(Acme, "CANCELLED", other);

        (await _service.LowStockAsync(Acme, null)).Select(i => i.Name).Should().Equal("Bought", "Usual");
        (await _service.LowStockAsync(Guid.NewGuid(), null)).Should().BeEmpty();
    }
}
