using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SMS.Modules.Inventory.BulkStock;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Inventory.Tests;

/// <summary>The brand and supplier filters of the bulk stock &amp; price sheet, and the lists that feed them.</summary>
public class BulkStockFilterTests
{
    [Fact]
    public async Task The_sheet_filters_by_brand_for_any_product_and_by_supplier_from_a_rate_card_or_the_default()
    {
        var s = await BulkStockEntryTests.NewShop();
        var supplier = Guid.NewGuid();
        var other = Guid.NewGuid();

        var gauze = await s.Db.ProductVariants.Include(v => v.Product).SingleAsync(v => v.Uuid == s.GauzeUuid);
        gauze.Product.Brand = "Medline";           // not a medicine: the brand still filters
        var med = await s.Db.ProductVariants.SingleAsync(v => v.Uuid == s.MedUuid);
        s.Db.VariantSuppliers.Add(new VariantSupplier { OrganizationId = s.Org, VariantId = med.Id, SupplierId = supplier, IsActive = true });
        gauze.DefaultSupplierId = other;
        await s.Db.SaveChangesAsync();

        (await s.Service.GridAsync(new BulkGridFilter { Brand = "Medline" })).Items.Select(i => i.Sku).Should().BeEquivalentTo(["GZ-1-A"]);
        (await s.Service.GridAsync(new BulkGridFilter { Brand = "Getz" })).Items.Select(i => i.Sku).Should().BeEquivalentTo(["MED-1-A"]);
        (await s.Service.GridAsync(new BulkGridFilter { SupplierUuid = supplier })).Items.Select(i => i.Sku).Should().BeEquivalentTo(["MED-1-A"]);
        (await s.Service.GridAsync(new BulkGridFilter { SupplierUuid = other })).Items.Select(i => i.Sku).Should().BeEquivalentTo(["GZ-1-A"]);
        (await s.Service.GridAsync(new BulkGridFilter { SupplierUuid = Guid.NewGuid() })).Total.Should().Be(0);
        (await s.Service.GridAsync(new BulkGridFilter { SupplierUuid = supplier, Brand = "Medline" })).Total.Should().Be(0);
        (await s.Service.GridAsync(new BulkGridFilter())).Items.Single(i => i.Sku == "GZ-1-A").Brand.Should().Be("Medline");

        // an inactive rate card no longer makes the supplier "theirs"
        s.Db.VariantSuppliers.Single(r => r.SupplierId == supplier).IsActive = false;
        await s.Db.SaveChangesAsync();
        (await s.Service.GridAsync(new BulkGridFilter { SupplierUuid = supplier })).Total.Should().Be(0);
    }

    [Fact]
    public async Task The_filter_lists_name_the_suppliers_and_brands_that_are_in_use()
    {
        var s = await BulkStockEntryTests.NewShop();
        var supplier = Guid.NewGuid();
        var gauze = await s.Db.ProductVariants.Include(v => v.Product).SingleAsync(v => v.Uuid == s.GauzeUuid);
        gauze.Product.Brand = "Medline";
        gauze.DefaultSupplierId = supplier;
        await s.Db.SaveChangesAsync();

        var names = new Mock<ISupplierNameLookupService>();
        names.Setup(n => n.GetNamesAsync(It.IsAny<IReadOnlyList<Guid>>()))
            .ReturnsAsync((IReadOnlyList<Guid> ids) => ids.ToDictionary(i => i, _ => "Getz Pharma Distributor") as IReadOnlyDictionary<Guid, string>);
        var tenant = new StaticTenantContext { OrganizationId = s.Org };
        var service = new BulkStockEntryService(
            s.Db, tenant, new InventoryLedgerService(s.Db, NullLogger<InventoryLedgerService>.Instance), null, null, null, names.Object);

        var facets = await service.FacetsAsync();
        facets.Brands.Should().BeEquivalentTo(["Getz", "Medline"]);
        facets.Suppliers.Should().ContainSingle().Which.Should().Be(new BulkFacetSupplier(supplier, "Getz Pharma Distributor"));
    }
}
