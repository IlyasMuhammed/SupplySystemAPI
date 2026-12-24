using FluentAssertions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.Repositories;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Inventory.Tests;

/// <summary>A medicine's variants (tablet, syrup): each with its own strength, form, pack and stock levels, sharing the product's salt.</summary>
public sealed class VariantMedicineTests
{
    private readonly string _name = Guid.NewGuid().ToString();

    private InventoryDbContext Db(Guid org) => new(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(_name)
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new StaticTenantContext { OrganizationId = org });

    private static Mock<IModuleGate> Gate(bool pharmacy)
    {
        var gate = new Mock<IModuleGate>();
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), ModuleCodes.Pharmacy, It.IsAny<CancellationToken>())).ReturnsAsync(pharmacy);
        return gate;
    }

    private InventoryService Inventory(Guid org, bool pharmacy) =>
        new(new InventoryRepository(Db(org), Mock.Of<IInventoryLedgerService>()),
            Mock.Of<IProductSearchIndexService>(), Mock.Of<IBackgroundJobClient>(), [],
            tenantContext: new StaticTenantContext { OrganizationId = org }, modules: Gate(pharmacy).Object);

    private static CreateProductRequest Product(string name, MedicineDetails? medicine) =>
        new() { Name = name, UomCode = "PCS", PurchasePrice = 1m, Medicine = medicine };

    private static CreateProductVariantRequest Variant(string name, MedicineDetails? medicine = null, bool isDefault = false) => new()
    {
        VariantName = name, PurchasePrice = 1m, IsDefault = isDefault, IsAvailableForPos = true, Medicine = medicine
    };

    [Fact]
    public async Task Each_variant_has_its_own_details_and_levels_and_they_share_the_salt()
    {
        var org = Guid.NewGuid();
        var name = $"Panadol {Guid.NewGuid():N}"[..14];
        var request = Product(name, new() { GenericName = "Paracetamol" });
        request.Variants =
        [
            Variant($"{name} 500mg", new() { Strength = " 500 mg ", DosageForm = "Tablet", PackSize = "10 x 20's", DrapRegNo = "000123" }, isDefault: true),
            Variant($"{name} Syrup", new() { Strength = "120 mg", DosageForm = "Syrup", PackSize = "120 ml" })
        ];
        request.Variants[1].ReorderPoint = 12m; request.Variants[1].ReorderQty = 24m; request.Variants[1].MinStockLevel = 5m; request.Variants[1].MaxStockLevel = 50m;
        var (id, _) = await Inventory(org, pharmacy: true).CreateProductAsync(request, 1);

        var saved = (await Inventory(org, pharmacy: true).GetProductByIdAsync(id))!;
        saved.Medicine!.GenericName.Should().Be("Paracetamol");
        saved.Variants[0].Medicine.Should().BeEquivalentTo(new MedicineDetails { Strength = "500 mg", DosageForm = "Tablet", PackSize = "10 x 20's", DrapRegNo = "000123" });
        saved.Variants[1].Should().BeEquivalentTo(new { ReorderPoint = 12m, ReorderQty = 24m, MinStockLevel = 5m, MaxStockLevel = 50m });

        var till = await new PosCatalogSource(Db(org), modules: Gate(true).Object).GetByProductUuidsAsync(org, [saved.Uuid]);
        till.Select(v => (v.ProductName, v.VariantName, v.GenericName, v.Strength, v.DosageForm)).Should().Equal(
            (name, "500mg", "Paracetamol", "500 mg", "Tablet"), (name, "Syrup", "Paracetamol", "120 mg", "Syrup"));
        till[0].MatchKey.Should().NotBeNull().And.NotBe(till[1].MatchKey, "a syrup does not stand in for a tablet");

        // Left out keeps the details; sent blank clears them.
        await Inventory(org, true).UpdateVariantAsync(saved.Variants[1].Uuid, Variant($"{name} Syrup"));
        (await Inventory(org, true).GetProductByIdAsync(id))!.Variants[1].Medicine!.Strength.Should().Be("120 mg");
        await Inventory(org, true).UpdateVariantAsync(saved.Variants[1].Uuid, Variant($"{name} Syrup", new()));
        (await Inventory(org, true).GetProductByIdAsync(id))!.Variants[1].Medicine.Should().BeNull();
    }

    [Fact]
    public async Task A_product_whose_variants_have_details_is_a_medicine_even_without_a_salt()
    {
        var org = Guid.NewGuid();
        var request = Product("Calpol", null);
        request.Variants = [Variant("Calpol Tablet", new() { DosageForm = "Tablet" }, isDefault: true), Variant("Calpol Syrup", new() { DosageForm = "Syrup" })];
        var (id, _) = await Inventory(org, true).CreateProductAsync(request, 1);
        Db(org).ProductPharmaDetails.Should().ContainSingle(d => d.ProductId == id && d.OrganizationId == org);

        await Inventory(org, true).PatchProductAsync(id, new PatchProductRequest { Medicine = new() });
        Db(org).ProductPharmaDetails.Should().ContainSingle(d => d.ProductId == id, "batch and expiry are still asked for it");

        request.Name = "Other"; request.Variants[0].Barcode = request.Variants[1].Barcode = "111";
        await FluentActions.Awaiting(() => Inventory(org, true).CreateProductAsync(request, 1)).Should().ThrowAsync<ConflictException>().WithMessage("*same barcode*");
    }

    [Fact]
    public async Task Variant_details_need_the_module_and_levels_must_make_sense()
    {
        var org = Guid.NewGuid();
        var request = Product("Gauze", null);
        request.Variants = [Variant("Gauze", new() { Strength = "5 cm" }, isDefault: true)];
        await FluentActions.Awaiting(() => Inventory(org, pharmacy: false).CreateProductAsync(request, 1)).Should().ThrowAsync<BadRequestException>().WithMessage("*Pharmacy module*");

        request.Variants = [Variant("Gauze", isDefault: true)];
        request.Variants[0].MinStockLevel = 10m; request.Variants[0].MaxStockLevel = 5m;
        await FluentActions.Awaiting(() => Inventory(org, pharmacy: false).CreateProductAsync(request, 1)).Should().ThrowAsync<BadRequestException>().WithMessage("*lowest stock*");
    }

    [Fact]
    public async Task Renaming_a_product_renames_the_variant_that_carries_its_name()
    {
        var org = Guid.NewGuid();
        var (id, _) = await Inventory(org, true).CreateProductAsync(Product("Risek", null), 1);
        await Inventory(org, true).PatchProductAsync(id, new PatchProductRequest { Name = "Risek 20mg" });
        (await Inventory(org, true).GetProductByIdAsync(id))!.Variants.Single().VariantName.Should().Be("Risek 20mg");
    }

    [Theory]
    [InlineData("Panadol", "Panadol 500mg", false, "Panadol 500mg")]
    [InlineData("Panadol", "Syrup", false, "Panadol - Syrup")]
    [InlineData("Panadol", "Old name", true, "Panadol")]
    [InlineData("Panadol", "Default", false, "Panadol")]
    public void A_name_is_shown_once(string product, string variant, bool alone, string shown) =>
        ItemSearch.DisplayName(product, variant, alone).Should().Be(shown);
}
