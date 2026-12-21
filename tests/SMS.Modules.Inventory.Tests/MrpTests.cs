using FluentAssertions;
using Hangfire;
using Moq;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Modules.Inventory.Repositories;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Modules.Inventory.Tests.ProductCatalog;
using Xunit;

namespace SMS.Modules.Inventory.Tests;

/// <summary>DRAP maximum retail price on a variant: the selling price may be at or below it, never above.</summary>
public sealed class MrpTests : IClassFixture<CatalogDatabase>
{
    private readonly CatalogDatabase _database;

    public MrpTests(CatalogDatabase database) => _database = database;

    [Theory]
    [InlineData(null, 100.0, null)]
    [InlineData(52.0, 52.0, 52.0)]
    [InlineData(52.0, 40.0, 52.0)]
    [InlineData(52.126, 10.0, 52.13)]
    public void A_price_at_or_below_the_mrp_is_kept(double? mrp, double price, double? stored) =>
        MrpRules.Check((decimal)price, mrp is null ? null : (decimal)mrp).Should().Be(stored is null ? null : (decimal)stored);

    [Fact]
    public void A_price_above_the_mrp_is_refused() =>
        FluentActions.Invoking(() => MrpRules.Check(60m, 52m)).Should().Throw<BadRequestException>().WithMessage("*60.00*MRP 52.00*");

    [Fact]
    public void A_price_with_no_mrp_or_no_price_is_never_refused()
    {
        MrpRules.Check(9999m, null).Should().BeNull();
        MrpRules.Check(null, 52m).Should().Be(52m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_zero_or_negative_mrp_is_refused(double mrp) =>
        FluentActions.Invoking(() => MrpRules.Check(1m, (decimal)mrp)).Should().Throw<BadRequestException>().WithMessage("*greater than zero*");

    private InventoryService Inventory(Guid org)
    {
        var db = _database.Harness!.NewContext(org);
        return new InventoryService(new InventoryRepository(db, Mock.Of<IInventoryLedgerService>()),
            Mock.Of<IProductSearchIndexService>(), Mock.Of<IBackgroundJobClient>(), [],
            tenantContext: new StaticTenantContext { OrganizationId = org }, modules: Mock.Of<IModuleGate>());
    }

    [SqlServerFact]
    public async Task Create_and_edit_keep_the_mrp_and_refuse_a_price_above_it()
    {
        var org = Guid.NewGuid();
        var refused = () => Inventory(org).CreateProductAsync(new CreateProductRequest { Name = "Over", UomCode = "PCS", PurchasePrice = 1m, SellingPrice = 60m, Mrp = 52m }, 1);
        await refused.Should().ThrowAsync<BadRequestException>().WithMessage("*above the MRP*");

        var (id, _) = await Inventory(org).CreateProductAsync(new CreateProductRequest { Name = "Panadol", UomCode = "PCS", PurchasePrice = 1m, SellingPrice = 52m, Mrp = 52m }, 1);
        var variant = (await Inventory(org).GetProductByIdAsync(id))!.Variants.Single();
        variant.Mrp.Should().Be(52m);

        var edit = (CreateProductVariantRequest)new() { VariantName = "Panadol", PurchasePrice = 1m, SellingPrice = 53m, Mrp = 52m, IsDefault = true };
        await FluentActions.Awaiting(() => Inventory(org).UpdateVariantAsync(variant.Uuid, edit)).Should().ThrowAsync<BadRequestException>();

        edit.SellingPrice = 50m; edit.Mrp = null;
        await Inventory(org).UpdateVariantAsync(variant.Uuid, edit);
        (await Inventory(org).GetProductByIdAsync(id))!.Variants.Single().Mrp.Should().BeNull();
    }
}
