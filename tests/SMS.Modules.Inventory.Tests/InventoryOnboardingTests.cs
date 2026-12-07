using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.Onboarding;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Inventory.Tests;

/// <summary>A50 D-27 / D-70 / D-71 / D-28: the demo products, their cleanup, and the ADD_PRODUCT signal.</summary>
public sealed class InventoryOnboardingTests
{
    private readonly Guid _org = Guid.NewGuid();
    private readonly InventoryDbContext _db;
    private readonly Mock<IInventoryService> _inventory = new();
    private readonly Mock<IInventoryLedgerService> _ledger = new();
    private readonly Mock<IVariantReferenceChecker> _checker = new();

    public InventoryOnboardingTests()
    {
        _db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            new StaticTenantContext { OrganizationId = _org });

        // The real create path is the service's; the fake writes what it would, so the contributor can read the variants back.
        _inventory.Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<int>()))
            .ReturnsAsync((CreateProductRequest req, int _) =>
            {
                var p = NewProduct(req.Name, (req.Variants ?? []).Select(v => (v.VariantName, v.IsDefault, v.PurchasePrice)).ToArray());
                return (p.Id, p.Sku);
            });
        _inventory.Setup(s => s.SoftDeleteProductAsync(It.IsAny<int>())).ReturnsAsync(true);
        _checker.Setup(c => c.IsVariantReferencedAsync(It.IsAny<Guid>())).ReturnsAsync(false);
    }

    private Product NewProduct(string name, params (string Name, bool IsDefault, decimal Cost)[] variants)
    {
        var p = new Product { Uuid = Guid.NewGuid(), OrganizationId = _org, Sku = "SKU-" + Guid.NewGuid().ToString("N")[..8], Name = name,
            ProductType = ProductType.FinishedGood, Status = "ACTIVE", IsActive = true, CreatedBy = 1 };
        var n = 0;
        foreach (var v in variants.Length == 0 ? [("Default", true, 10m)] : variants)
            p.Variants.Add(new ProductVariant { Uuid = Guid.NewGuid(), OrganizationId = _org, Sku = $"{p.Sku}-{++n}", VariantName = v.Name,
                IsDefault = v.IsDefault, IsActive = true, PurchasePrice = v.Cost, CreatedBy = 1 });
        _db.Products.Add(p);
        _db.SaveChanges();
        return p;
    }

    private InventorySampleDataContributor Contributor() =>
        new(_db, _inventory.Object, _ledger.Object, [_checker.Object], importTargets: []);

    [Fact]
    public async Task Load_creates_twenty_products_and_their_variants_and_skips_opening_stock_without_its_rules()
    {
        var refs = await Contributor().CreateAsync([]);

        refs.Count(r => r.EntityType == InventorySampleDataContributor.ProductType).Should().Be(20);
        // Office Table and Office Chair have three variants each: 18 + 2 × 3.
        refs.Count(r => r.EntityType == InventorySampleDataContributor.VariantType).Should().Be(24);
        refs.Should().NotContain(r => r.EntityType == InventorySampleDataContributor.OpeningType);
        refs.Should().ContainSingle(r => r.EntityType == InventorySampleDataContributor.NoteType).Which.EntityRef.Should().StartWith("Opening stock is skipped");
        _inventory.Verify(s => s.CreateProductAsync(It.Is<CreateProductRequest>(r => r.Name.EndsWith(" (Demo)")), It.IsAny<int>()), Times.Exactly(20));

        var plan = await Contributor().PreviewAsync();
        plan.Counts[InventorySampleDataContributor.ProductType].Should().Be(20);
        plan.Counts[InventorySampleDataContributor.OpeningType].Should().Be(0);
    }

    [Fact]
    public void Opening_quantities_stay_between_10_and_200()
    {
        Enumerable.Range(0, InventorySampleDataContributor.Products.Count).Select(InventorySampleDataContributor.OpeningQty)
            .Should().OnlyContain(q => q >= 10 && q <= 200);
    }

    [Fact]
    public async Task Cleanup_keeps_a_product_a_purchase_order_uses_with_its_variants_and_deletes_the_rest()
    {
        var used = NewProduct("Office Table (Demo)", ("120 cm", true, 180m), ("150 cm", false, 216m));
        var free = NewProduct("Desk Lamp (Demo)");
        _checker.Setup(c => c.IsVariantReferencedAsync(used.Variants.Last().Uuid)).ReturnsAsync(true);

        var refs = new List<DemoRecordRef> { new("Product", used.Uuid.ToString()), new("Product", free.Uuid.ToString()) };
        refs.AddRange(used.Variants.Concat(free.Variants).Select(v => new DemoRecordRef("ProductVariant", v.Uuid.ToString())));

        var kept = await Contributor().DeleteAsync(refs);

        kept.Should().Contain(new DemoRecordRef("Product", used.Uuid.ToString()));
        kept.Where(r => r.EntityType == "ProductVariant").Select(r => r.EntityRef).Should().BeEquivalentTo(used.Variants.Select(v => v.Uuid.ToString()));
        kept.Should().Contain(r => r.EntityType == "Note" && r.EntityRef.Contains("purchase order"));
        _inventory.Verify(s => s.SoftDeleteProductAsync(free.Id), Times.Once);
        _inventory.Verify(s => s.SoftDeleteProductAsync(used.Id), Times.Never);
    }

    [Fact]
    public async Task Cleanup_keeps_a_product_with_real_stock_movements_but_not_its_demo_opening()
    {
        var moved = NewProduct("Bookshelf (Demo)");
        var opened = NewProduct("Footrest (Demo)");
        _db.InventoryLedgerEntries.AddRange(
            new InventoryLedgerEntry { LedgerId = Guid.NewGuid(), OrganizationId = _org, VariantId = moved.Variants.Single().Id, WarehouseId = 1,
                TransactionType = "SALE", QuantityOut = 1m, CreatedAt = DateTime.UtcNow },
            new InventoryLedgerEntry { LedgerId = Guid.NewGuid(), OrganizationId = _org, VariantId = opened.Variants.Single().Id, WarehouseId = 1,
                TransactionType = SMS.Modules.Inventory.Import.OpeningStockImportTarget.TransactionType, QuantityIn = 25m, CreatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var kept = await Contributor().DeleteAsync([new("Product", moved.Uuid.ToString()), new("Product", opened.Uuid.ToString())]);

        kept.Should().Contain(new DemoRecordRef("Product", moved.Uuid.ToString()));
        kept.Should().Contain(r => r.EntityType == "Note" && r.EntityRef.Contains("stock movements"));
        _inventory.Verify(s => s.SoftDeleteProductAsync(opened.Id), Times.Once);
    }

    [Fact]
    public async Task Signal_ignores_demo_and_inactive_products()
    {
        var demo = NewProduct("Demo");
        var inactive = NewProduct("Old");
        inactive.IsActive = false;
        await _db.SaveChangesAsync();
        var signal = new InventoryOnboardingSignal(_db);

        (await signal.CompletedAsync(new HashSet<Guid> { demo.Uuid })).Should().BeEmpty();

        NewProduct("Real");
        (await signal.CompletedAsync(new HashSet<Guid> { demo.Uuid })).Should().BeEquivalentTo([OnboardingStepCodes.AddProduct]);
    }
}
