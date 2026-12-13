using FluentAssertions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Modules.Inventory.Repositories;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Inventory.Tests.ProductCatalog;

/// <summary>Medicine details (Pharmacy module) on catalog and organization products, over the migration's own tables.</summary>
public sealed class MedicineDetailsTests : IClassFixture<CatalogDatabase>
{
    private readonly CatalogDatabase _database;

    public MedicineDetailsTests(CatalogDatabase database) => _database = database;

    private InventorySqlServerHarness Sql => _database.Harness!;

    private static MedicineDetails Paracetamol() => new()
    {
        GenericName = " Paracetamol ", Strength = "500 mg", DosageForm = "Tablet", PackSize = "10 x 10", DrapRegNo = "000123"
    };

    private CatalogService Admin(IIndustryCatalog? industries = null) => new(Sql.NewContext(Guid.Empty, superAdmin: true), industries);

    private static Mock<IModuleGate> Gate(bool pharmacy)
    {
        var gate = new Mock<IModuleGate>();
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), ModuleCodes.Pharmacy, It.IsAny<CancellationToken>())).ReturnsAsync(pharmacy);
        return gate;
    }

    private InventoryService Inventory(Guid org, bool pharmacy)
    {
        var db = Sql.NewContext(org);
        return new InventoryService(new InventoryRepository(db, Mock.Of<IInventoryLedgerService>()),
            Mock.Of<IProductSearchIndexService>(), Mock.Of<IBackgroundJobClient>(), [],
            tenantContext: new StaticTenantContext { OrganizationId = org }, modules: Gate(pharmacy).Object);
    }

    private static CreateProductRequest Product(string name, MedicineDetails? medicine) =>
        new() { Name = name, UomCode = "PCS", PurchasePrice = 1m, Medicine = medicine };

    private async Task<(CatalogCategoryDto Category, CatalogProductDto Product)> CatalogMedicineAsync(string industry = "PHARMACY")
    {
        var admin = Admin();
        var code = $"M{Guid.NewGuid():N}"[..14].ToUpperInvariant();
        var category = await admin.CreateCategoryAsync(new() { IndustryCode = industry, CategoryCode = code, CategoryName = $"Cat {code}" }, "admin");
        var product = await admin.CreateProductAsync(new()
        {
            CatalogCategoryId = category.Id, Name = $"Panadol {code}", DefaultUomCode = "PCS", Medicine = Paracetamol()
        }, "admin");
        return (category, product);
    }

    [SqlServerFact]
    public async Task A_catalog_product_keeps_its_details_until_they_are_sent_blank()
    {
        var (category, product) = await CatalogMedicineAsync();
        product.Medicine!.GenericName.Should().Be("Paracetamol");
        CatalogProductRequest Edit(MedicineDetails? medicine) => new()
        {
            CatalogCategoryId = category.Id, Name = product.Name, DefaultUomCode = "PCS", Medicine = medicine
        };

        (await Admin().UpdateProductAsync(product.Id, Edit(null), "admin")).Medicine!.Strength.Should().Be("500 mg");
        (await Admin().ListProductsAsync(new() { CategoryId = category.Id, Search = "Paracet" })).Data.Should().ContainSingle();
        var changed = await Admin().UpdateProductAsync(product.Id, Edit(new() { GenericName = "Acetaminophen" }), "admin");
        changed.Medicine!.GenericName.Should().Be("Acetaminophen");
        changed.Medicine.Strength.Should().BeNull("the object replaces all five values");

        await Admin().UpdateProductAsync(product.Id, Edit(new()), "admin");
        (await Admin().GetProductAsync(product.Id)).Medicine.Should().BeNull();
        var tooLong = () => Admin().UpdateProductAsync(product.Id, Edit(new() { DrapRegNo = new string('1', 51) }), "admin");
        await tooLong.Should().ThrowAsync<BadRequestException>();
    }

    [SqlServerFact]
    public async Task A_category_says_whether_its_industry_is_a_pharmacy()
    {
        var industries = new Mock<IIndustryCatalog>();
        industries.Setup(i => i.GetDefaultModulesAsync("CHEMIST", It.IsAny<CancellationToken>())).ReturnsAsync([ModuleCodes.Pharmacy]);
        var (chemist, _) = await CatalogMedicineAsync("CHEMIST");
        var (retail, _) = await CatalogMedicineAsync("TRADING");

        var categories = await Admin(industries.Object).ListCategoriesAsync(null);

        categories.Single(c => c.Id == chemist.Id).HasMedicineFields.Should().BeTrue();
        categories.Single(c => c.Id == retail.Id).HasMedicineFields.Should().BeFalse();
    }

    [SqlServerFact]
    public async Task A_pharmacy_sheet_carries_the_details_out_and_back()
    {
        var (category, _) = await CatalogMedicineAsync();
        var excel = new CatalogExcelService(Sql.NewContext(Guid.Empty, superAdmin: true), Admin());
        var (content, _) = await excel.ExportAsync(category.Id);

        var (copy, _) = await CatalogMedicineAsync();
        var result = await new CatalogExcelService(Sql.NewContext(Guid.Empty, superAdmin: true), Admin())
            .ImportAsync(copy.Id, new MemoryStream(content), "admin");

        result.Imported.Should().Be(1, string.Join(" ", result.Errors));
        var added = (await Admin().ListProductsAsync(new() { CategoryId = copy.Id, SortBy = "code" })).Data;
        added.Should().HaveCount(2).And.OnlyContain(p => p.Medicine!.DrapRegNo == "000123");
    }

    [SqlServerFact]
    public async Task An_organization_writes_and_sees_details_only_with_the_module()
    {
        var org = Guid.NewGuid();
        var refused = () => Inventory(org, pharmacy: false).CreateProductAsync(Product("Refused", Paracetamol()), 1);
        await refused.Should().ThrowAsync<BadRequestException>().WithMessage("*Pharmacy module*");

        var (id, _) = await Inventory(org, pharmacy: true).CreateProductAsync(Product("Panadol", Paracetamol()), 1);
        (await Inventory(org, pharmacy: true).GetProductByIdAsync(id))!.Medicine!.GenericName.Should().Be("Paracetamol");
        (await Inventory(org, pharmacy: false).GetProductByIdAsync(id))!.Medicine.Should().BeNull();

        // Without the module an unrelated edit, even with a blank block, keeps what is stored.
        await Inventory(org, pharmacy: false).PatchProductAsync(id, new PatchProductRequest { Brand = "GSK", Medicine = new() });
        await Inventory(org, pharmacy: true).PatchProductAsync(id, new PatchProductRequest { Brand = "GSK2" });
        (await Inventory(org, pharmacy: true).GetProductByIdAsync(id))!.Medicine!.Strength.Should().Be("500 mg");

        await Inventory(org, pharmacy: true).PatchProductAsync(id, new PatchProductRequest { Medicine = new() { GenericName = "Ibuprofen" } });
        (await Inventory(org, pharmacy: true).GetProductByIdAsync(id))!.Medicine!.GenericName.Should().Be("Ibuprofen");
        await Inventory(org, pharmacy: true).PatchProductAsync(id, new PatchProductRequest { Medicine = new() });
        (await Sql.NewContext(org).ProductPharmaDetails.CountAsync()).Should().Be(0);
        (await Inventory(org, pharmacy: true).GetProductByIdAsync(id))!.Medicine!.GenericName.Should().BeNull("blank, ready to fill");
    }

    [SqlServerFact]
    public async Task A_catalog_copy_takes_the_details_and_the_preview_shows_them_with_the_module()
    {
        var (category, product) = await CatalogMedicineAsync("TRADING");
        var org = Guid.NewGuid();
        TenantCatalogService Tenant(bool pharmacy)
        {
            var setups = new Mock<IOrganizationSetupSummaries>();
            setups.Setup(s => s.GetAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<Guid, OrganizationSetupSummary> { [org] = new("PK", "TRADING", "Completed") });
            return new TenantCatalogService(Sql.NewContext(org), new StaticTenantContext { OrganizationId = org },
                Inventory(org, pharmacy), setups.Object, modules: Gate(pharmacy).Object);
        }

        (await Tenant(true).PreviewAsync(category.Id)).Items.Single().Medicine!.GenericName.Should().Be("Paracetamol");
        (await Tenant(false).PreviewAsync(category.Id)).Items.Single().Medicine.Should().BeNull();

        var result = await Tenant(true).ImportAsync(category.Id, [product.Id], 1, "u@x.test");

        result.Imported.Should().Be(1);
        var row = await Sql.NewContext(org).ProductPharmaDetails.SingleAsync();
        row.Should().Match<SMS.Modules.Inventory.Domain.ProductPharmaDetail>(d => d.OrganizationId == org && d.DrapRegNo == "000123");
    }
}
