using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Migrations;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Modules.Inventory.Repositories;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Inventory.Tests.ProductCatalog;

/// <summary>
/// A51 on SQL Server. The catalog tables and the new product columns are built by the migration's own SQL (run twice, so
/// its guards are tested too), not from the model, so a mismatch between the two fails here.
/// </summary>
public sealed class CatalogDatabase : IAsyncLifetime
{
    internal InventorySqlServerHarness? Harness { get; private set; }

    public async Task InitializeAsync()
    {
        if (!InventorySqlServerHarness.IsAvailable) return;
        Harness = await InventorySqlServerHarness.CreateAsync();
        await Harness.ExecuteAsync("""
            DROP TABLE [inventory].[CatalogSyncRuns];
            DROP TABLE [inventory].[CatalogSuggestions];
            DROP TABLE [inventory].[CatalogProductImports];
            DROP TABLE [inventory].[CatalogOrgSettings];
            DROP TABLE [inventory].[CatalogProductPharmaDetails];
            DROP TABLE [inventory].[ProductPharmaDetails];
            DROP TABLE [inventory].[CatalogProducts];
            DROP TABLE [inventory].[CatalogCategories];
            ALTER TABLE [inventory].[Products] DROP COLUMN [CatalogProductId], [IsCatalogImport], [SuggestedToCatalog], [SuggestedAt], [IndustryCode];
            """);
        var migration = new A51_ProductCatalog { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };
        await Harness.ApplyUpAsync(migration);
        await Harness.ApplyUpAsync(migration);
        var industry = new A51_ProductIndustry { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };
        await Harness.ApplyUpAsync(industry);
        await Harness.ApplyUpAsync(industry);
        var names = new A51_SuggestionCategoryNames { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };
        await Harness.ApplyUpAsync(names);
        await Harness.ApplyUpAsync(names);
        var autoAdd = new A51_CategoryAutoAdd { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };
        await Harness.ApplyUpAsync(autoAdd);
        await Harness.ApplyUpAsync(autoAdd);
        var medicine = new Pharmacy_MedicineDetails { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };
        await Harness.ApplyUpAsync(medicine);
        await Harness.ApplyUpAsync(medicine);
        var sync = new Pharmacy_CatalogSync { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };
        await Harness.ApplyUpAsync(sync);
        await Harness.ApplyUpAsync(sync);
    }

    public async Task DisposeAsync()
    {
        if (Harness is not null) await Harness.DisposeAsync();
    }
}

public sealed class ProductCatalogTests : IClassFixture<CatalogDatabase>
{
    private readonly CatalogDatabase _database;

    public ProductCatalogTests(CatalogDatabase database) => _database = database;

    private InventorySqlServerHarness Sql => _database.Harness!;

    // ── Helpers ──────────────────────────────────────────────────────────────

    private CatalogService Admin() => new(Sql.NewContext(Guid.Empty, superAdmin: true));

    /// <summary>The tenant service over the real repository, so imported products go through the normal create rules.</summary>
    private (TenantCatalogService Service, InventoryDbContext Db, InventoryRepository Repository) Tenant(
        Guid org, string? industry = "TRADING", string? currency = "PKR", Action<Mock<IInventoryService>>? change = null)
    {
        var db = Sql.NewContext(org);
        var repository = new InventoryRepository(db, Mock.Of<IInventoryLedgerService>());

        var inventory = new Mock<IInventoryService>();
        inventory.Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<int>()))
            .Returns((CreateProductRequest r, int u) => repository.CreateProductAsync(r, u));
        inventory.Setup(s => s.CreateCatalogProductsAsync(It.IsAny<IReadOnlyList<CreateProductRequest>>(), It.IsAny<int>()))
            .Returns((IReadOnlyList<CreateProductRequest> r, int u) => repository.CreateCatalogProductsAsync(r, u));
        inventory.Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<int>()))
            .Returns((CreateCategoryRequest r, int u) => repository.CreateCategoryAsync(r, u));

        change?.Invoke(inventory);

        var setups = new Mock<IOrganizationSetupSummaries>();
        setups.Setup(s => s.GetAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, OrganizationSetupSummary> { [org] = new("PK", industry, "Completed") });
        var balances = new Mock<ICustomerBalanceLookup>();
        balances.Setup(b => b.GetBaseCurrencyCodeAsync(org, It.IsAny<CancellationToken>())).ReturnsAsync(currency);

        return (new TenantCatalogService(db, new StaticTenantContext { OrganizationId = org }, inventory.Object,
            setups.Object, balances.Object), db, repository);
    }

    private static string Unique(string prefix) => $"{prefix}{Guid.NewGuid():N}"[..14].ToUpperInvariant();

    /// <summary>A category of its own with <paramref name="products"/> products, so tests do not see each other's.</summary>
    private async Task<(CatalogCategoryDto Category, List<CatalogProductDto> Products)> NewCategoryAsync(
        int products = 5, string industry = "TRADING")
    {
        var admin = Admin();
        var code = Unique("C");
        var category = await admin.CreateCategoryAsync(new() { IndustryCode = industry, CategoryCode = code, CategoryName = $"Cat {code}" }, "admin");
        var made = new List<CatalogProductDto>();
        for (var i = 1; i <= products; i++)
            made.Add(await admin.CreateProductAsync(new()
            {
                CatalogCategoryId = category.Id, Name = $"{code} item {i}", DefaultUomCode = "PCS",
                DefaultSalePrice = 100 * i, DefaultCostPrice = 70 * i, CurrencyCode = "PKR", DefaultBarcode = $"{code}-BAR-{i}"
            }, "admin"));
        return (category, made);
    }

    // ── Migration and seed ───────────────────────────────────────────────────

    [SqlServerFact]
    public async Task Migration_seeds_the_trading_catalog_once()
    {
        var categories = (await Admin().ListCategoriesAsync("TRADING"))
            .Where(c => c.CategoryCode is "OFF-FURN" or "OFF-SUPP" or "ELEC").ToDictionary(c => c.CategoryCode);

        categories["OFF-FURN"].ProductCount.Should().Be(8);
        categories["OFF-SUPP"].ProductCount.Should().Be(5);
        categories["ELEC"].ProductCount.Should().Be(5);

        var furniture = await Admin().ListProductsAsync(new() { CategoryId = categories["OFF-FURN"].Id });
        furniture.TotalRecords.Should().Be(8);
        furniture.Data.Should().OnlyContain(p => p.CurrencyCode == "PKR" && p.Status == "Active");
        furniture.Data.Single(p => p.Code == "OFT-002").Name.Should().Be("Office Chair — Mesh Back");
    }

    // ── Super admin ──────────────────────────────────────────────────────────

    [SqlServerFact]
    public async Task Category_key_is_unique_and_a_category_with_products_cannot_be_deleted()
    {
        var (category, products) = await NewCategoryAsync(1);

        await Admin().Invoking(a => a.CreateCategoryAsync(new() { IndustryCode = "trading", CategoryCode = category.CategoryCode, CategoryName = "x" }, "admin"))
            .Should().ThrowAsync<ConflictException>();
        await Admin().Invoking(a => a.DeleteCategoryAsync(category.Id)).Should().ThrowAsync<ConflictException>();

        var (empty, _) = await NewCategoryAsync(0);
        await Admin().DeleteCategoryAsync(empty.Id);
        (await Admin().ListCategoriesAsync(null)).Should().NotContain(c => c.Id == empty.Id);
        products.Should().HaveCount(1);
    }

    [SqlServerFact]
    public async Task Delete_hides_a_product_and_restore_brings_it_back_with_the_count()
    {
        var (category, products) = await NewCategoryAsync(2);
        var id = products[0].Id;

        await Admin().DeleteProductAsync(id, "admin");
        (await Admin().ListCategoriesAsync(null)).Single(c => c.Id == category.Id).ProductCount.Should().Be(1);
        (await Admin().ListProductsAsync(new() { CategoryId = category.Id })).Data.Should().NotContain(p => p.Id == id);
        (await Admin().ListProductsAsync(new() { CategoryId = category.Id, Status = "Deleted" })).Data.Should().ContainSingle(p => p.Id == id);

        (await Admin().RestoreProductAsync(id, "admin")).Status.Should().Be("Active");
        (await Admin().ListCategoriesAsync(null)).Single(c => c.Id == category.Id).ProductCount.Should().Be(2);
    }

    [SqlServerFact]
    public async Task Duplicate_code_is_refused_and_a_bad_bulk_adds_nothing()
    {
        var (category, products) = await NewCategoryAsync(1);

        await Admin().Invoking(a => a.CreateProductAsync(new()
            { CatalogCategoryId = category.Id, Code = products[0].Code, Name = "Other", DefaultUomCode = "PCS" }, "admin"))
            .Should().ThrowAsync<ConflictException>();

        await Admin().Invoking(a => a.BulkCreateProductsAsync(
        [
            new() { CatalogCategoryId = category.Id, Name = "Good", DefaultUomCode = "PCS" },
            new() { CatalogCategoryId = category.Id, Name = "", DefaultUomCode = "PCS" }
        ], "admin")).Should().ThrowAsync<BadRequestException>().WithMessage("*Item 2*");
        (await Admin().ListProductsAsync(new() { CategoryId = category.Id })).TotalRecords.Should().Be(1);

        var added = await Admin().BulkCreateProductsAsync(Enumerable.Range(1, 50)
            .Select(i => new CatalogProductRequest { CatalogCategoryId = category.Id, Name = $"Bulk {i}", DefaultUomCode = "pcs" }).ToList(), "admin");
        added.Should().Be(50);
        (await Admin().ListProductsAsync(new() { CategoryId = category.Id, PageSize = 200 })).Data
            .Select(p => p.Code).Should().OnlyHaveUniqueItems().And.HaveCount(51);
    }

    // ── Tenant browse ────────────────────────────────────────────────────────

    [SqlServerFact]
    public async Task A_tenant_sees_only_its_industry_and_all_of_them_without_one()
    {
        var (trading, _) = await NewCategoryAsync(1);
        var (manufacturing, _) = await NewCategoryAsync(1, "MANUFACTURING");

        var seen = await Tenant(Guid.NewGuid()).Service.GetCategoriesAsync();
        seen.Should().Contain(c => c.Id == trading.Id).And.NotContain(c => c.Id == manufacturing.Id);

        var unknown = await Tenant(Guid.NewGuid(), industry: null).Service.GetCategoriesAsync();
        unknown.Should().Contain(c => c.Id == trading.Id).And.Contain(c => c.Id == manufacturing.Id);

        await Tenant(Guid.NewGuid()).Service.Invoking(s => s.PreviewAsync(manufacturing.Id)).Should().ThrowAsync<NotFoundException>();
    }

    [SqlServerFact]
    public async Task The_automatic_load_takes_one_industry_and_never_brings_a_product_back()
    {
        var industry = Unique("I");
        var (_, mine) = await NewCategoryAsync(3, industry);
        await NewCategoryAsync(2, Unique("I"));
        var org = Guid.NewGuid();

        var first = await Tenant(org, industry).Service.LoadAsync(org, industry, 7, CancellationToken.None);

        first!.Imported.Should().Be(3);
        var db = Tenant(org, industry).Db;
        (await db.Products.Where(p => p.OrganizationId == org).Select(p => p.IndustryCode).ToListAsync())
            .Should().HaveCount(3).And.OnlyContain(c => c == industry);

        var gone = await db.Products.FirstAsync(p => p.OrganizationId == org && p.CatalogProductId == mine[0].Id);
        gone.IsActive = false;
        await db.SaveChangesAsync();

        (await Tenant(org, industry).Service.LoadAsync(org, industry, 7, CancellationToken.None))!.Imported.Should().Be(0);
        (await Tenant(org, industry).Db.Products.CountAsync(p => p.OrganizationId == org)).Should().Be(3);
        (await Tenant(org, industry).Service.LoadAsync(org, Unique("I"), 7, CancellationToken.None)).Should().BeNull("that industry has no catalog");
    }

    [SqlServerFact]
    public async Task The_automatic_load_leaves_out_a_manual_only_category_and_what_is_under_it()
    {
        var industry = Unique("I");
        var (automatic, _) = await NewCategoryAsync(2, industry);
        var (manual, manualProducts) = await NewCategoryAsync(3, industry);
        var (child, _) = await NewCategoryAsync(1, industry);
        await Admin().UpdateCategoryAsync(child.Id, new() { ParentCategoryCode = manual.CategoryCode }, "admin");
        (await Admin().UpdateCategoryAsync(manual.Id, new() { AutoAddToNewOrganizations = false }, "admin"))
            .AutoAddToNewOrganizations.Should().BeFalse();
        var org = Guid.NewGuid();

        var load = await Tenant(org, industry).Service.LoadAsync(org, industry, 7, CancellationToken.None);

        load!.Imported.Should().Be(2, "only the automatic category's products");
        (await Tenant(org, industry).Db.Products.CountAsync(p => p.OrganizationId == org)).Should().Be(2);
        var byHand = await Tenant(org, industry).Service.ImportAsync(manual.Id, [manualProducts[0].Id], 7, "user");
        byHand.Imported.Should().Be(1, "the organization can still pick from a manual-only category");
        automatic.AutoAddToNewOrganizations.Should().BeTrue("a new category is automatic unless said otherwise");
    }

    [SqlServerFact]
    public async Task An_industry_whose_categories_are_all_manual_only_loads_nothing_and_an_edit_keeps_the_choice()
    {
        var industry = Unique("I");
        var (category, _) = await NewCategoryAsync(2, industry);
        await Admin().UpdateCategoryAsync(category.Id, new() { AutoAddToNewOrganizations = false }, "admin");

        var renamed = await Admin().UpdateCategoryAsync(category.Id, new() { CategoryName = "Renamed" }, "admin");

        renamed.AutoAddToNewOrganizations.Should().BeFalse();
        var org = Guid.NewGuid();
        (await Tenant(org, industry).Service.LoadAsync(org, industry, 7, CancellationToken.None)).Should().BeNull();
        (await Tenant(org, industry).Db.Products.CountAsync(p => p.OrganizationId == org)).Should().Be(0);
    }

    [SqlServerFact]
    public async Task The_migration_switches_off_only_pharmacy_medicine_and_only_once()
    {
        await using var sql = await InventorySqlServerHarness.CreateAsync();
        var admin = new CatalogService(sql.NewContext(Guid.Empty, superAdmin: true));
        foreach (var (industry, code) in new[] { ("P123", "PH123"), ("P123", "SURGICAL"), ("TRADING", "PH123") })
            await admin.CreateCategoryAsync(new() { IndustryCode = industry, CategoryCode = code, CategoryName = code }, "admin");
        await sql.ExecuteAsync("ALTER TABLE [inventory].[CatalogCategories] DROP COLUMN [AutoAddToNewOrganizations];");
        var migration = new A51_CategoryAutoAdd { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };

        async Task<List<string>> ManualOnlyAsync() => await sql.NewContext(Guid.Empty, superAdmin: true).CatalogCategories
            .Where(c => !c.AutoAddToNewOrganizations).Select(c => c.IndustryCode + "/" + c.CategoryCode).ToListAsync();

        await sql.ApplyUpAsync(migration);
        (await ManualOnlyAsync()).Should().Equal("P123/PH123");

        await sql.ExecuteAsync("UPDATE [inventory].[CatalogCategories] SET [AutoAddToNewOrganizations] = 1;");
        await sql.ApplyUpAsync(migration);
        (await ManualOnlyAsync()).Should().BeEmpty("a later choice is not overwritten");
    }

    [SqlServerFact]
    public async Task A_category_is_saved_in_one_batch_and_one_at_a_time_only_if_the_batch_is_refused()
    {
        var (category, _) = await NewCategoryAsync(30);
        Mock<IInventoryService>? calls = null;

        var batched = await Tenant(Guid.NewGuid(), change: m => calls = m).Service.ImportAsync(category.Id, null, 7, "u");

        batched.Imported.Should().Be(30);
        calls!.Verify(s => s.CreateCatalogProductsAsync(It.IsAny<IReadOnlyList<CreateProductRequest>>(), 7), Times.Once);
        calls.Verify(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<int>()), Times.Never);

        var org = Guid.NewGuid();
        var (service, db, _) = Tenant(org, change: m => m
            .Setup(s => s.CreateCatalogProductsAsync(It.IsAny<IReadOnlyList<CreateProductRequest>>(), It.IsAny<int>()))
            .ThrowsAsync(new ConflictException("taken")));

        var oneByOne = await service.ImportAsync(category.Id, null, 7, "u");

        oneByOne.Imported.Should().Be(30);
        (await db.Products.CountAsync(p => p.OrganizationId == org)).Should().Be(30);
    }

    // ── Tenant import ────────────────────────────────────────────────────────

    [SqlServerFact]
    public async Task Import_copies_the_selected_products_into_the_organization()
    {
        var (category, products) = await NewCategoryAsync(5);
        var org = Guid.NewGuid();
        var (service, db, _) = Tenant(org);

        var result = await service.ImportAsync(category.Id, products.Take(3).Select(p => p.Id).ToList(), 7, "user@test");

        result.Imported.Should().Be(3);
        var mine = await db.Products.AsNoTracking().Include(p => p.Variants).Include(p => p.Category).ToListAsync();
        mine.Should().HaveCount(3).And.OnlyContain(p =>
            p.OrganizationId == org && p.IsCatalogImport && p.CatalogProductId != null && p.UomCode == "PCS" &&
            p.Sku.StartsWith("PRD-") && p.Category!.Code == category.CategoryCode);
        var first = mine.Single(p => p.CatalogProductId == products[0].Id).Variants.Single();
        first.SellingPrice.Should().Be(100);
        first.PurchasePrice.Should().Be(70);
        first.Barcode.Should().BeNull();
        first.IsAvailableForRetail.Should().BeTrue();

        (await Admin().GetProductAsync(products[0].Id)).ImportCount.Should().Be(1);
        (await service.GetStatusAsync(category.Id)).Should().Be(new CategoryImportStatus(5, 3, 2));
        (await service.GetHistoryAsync()).Should().HaveCount(3).And.OnlyContain(h => h.ImportedBy == "user@test");
    }

    [SqlServerFact]
    public async Task Importing_the_category_again_adds_only_what_is_missing()
    {
        var (category, products) = await NewCategoryAsync(5);
        var org = Guid.NewGuid();
        await Tenant(org).Service.ImportAsync(category.Id, products.Take(3).Select(p => p.Id).ToList(), 1, "u");

        var again = await Tenant(org).Service.ImportAsync(category.Id, null, 1, "u");

        again.Imported.Should().Be(2);
        again.Skipped.Should().Be(3);
        (await Tenant(org).Db.Products.CountAsync()).Should().Be(5);
        (await Tenant(org).Db.ProductCategories.CountAsync()).Should().Be(1);
    }

    [SqlServerFact]
    public async Task Prices_stay_behind_when_the_currency_differs()
    {
        var (category, products) = await NewCategoryAsync(1);
        var (service, db, _) = Tenant(Guid.NewGuid(), currency: "AED");

        (await service.PreviewAsync(category.Id)).Items.Single().PricesWillBeCopied.Should().BeFalse();
        await service.ImportAsync(category.Id, [products[0].Id], 1, "u");

        var variant = await db.ProductVariants.AsNoTracking().SingleAsync();
        variant.PurchasePrice.Should().Be(0);
        variant.SellingPrice.Should().BeNull();
    }

    [SqlServerFact]
    public async Task A_product_name_already_in_use_is_skipped_and_the_rest_still_import()
    {
        var (category, products) = await NewCategoryAsync(2);
        var org = Guid.NewGuid();
        var (service, db, repository) = Tenant(org);
        await repository.CreateProductAsync(new CreateProductRequest { Name = products[0].Name.ToUpperInvariant(), PurchasePrice = 1 }, 1);

        var result = await service.ImportAsync(category.Id, null, 1, "u");

        result.Imported.Should().Be(1);
        result.SkippedItems.Should().ContainSingle().Which.CatalogProductId.Should().Be(products[0].Id);
        (await db.Products.CountAsync()).Should().Be(2);
    }

    [SqlServerFact]
    public async Task Deleting_the_copy_allows_a_re_import_and_leaves_everyone_else_alone()
    {
        var (category, products) = await NewCategoryAsync(1);
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        await Tenant(a).Service.ImportAsync(category.Id, null, 1, "u");
        await Tenant(b).Service.ImportAsync(category.Id, null, 1, "u");

        var (_, db, repository) = Tenant(a);
        await repository.SoftDeleteProductAsync((await db.Products.SingleAsync()).Id);

        (await Admin().GetProductAsync(products[0].Id)).ImportCount.Should().Be(2);
        (await Admin().GetProductAsync(products[0].Id)).Status.Should().Be("Active");
        (await Tenant(b).Db.Products.SingleAsync()).IsActive.Should().BeTrue();
        (await Tenant(b).Service.GetStatusAsync(category.Id)).AlreadyImported.Should().Be(1);

        (await Tenant(a).Service.ImportAsync(category.Id, null, 1, "u")).Imported.Should().Be(1);
        (await Tenant(a).Db.Products.CountAsync(p => p.IsActive)).Should().Be(1);
    }

    [SqlServerFact]
    public async Task Editing_the_copy_or_deleting_the_catalog_product_changes_nothing_on_the_other_side()
    {
        var (category, products) = await NewCategoryAsync(2);
        var org = Guid.NewGuid();
        await Tenant(org).Service.ImportAsync(category.Id, [products[0].Id], 1, "u");

        var (_, db, repository) = Tenant(org);
        var copy = await db.Products.SingleAsync();
        await repository.PatchProductAsync(copy.Id, new PatchProductRequest { Name = "My own name" });
        (await Admin().GetProductAsync(products[0].Id)).Name.Should().Be(products[0].Name);

        await Admin().DeleteProductAsync(products[0].Id, "admin");

        var kept = await Tenant(org).Db.Products.SingleAsync();
        kept.Name.Should().Be("My own name");
        kept.IsActive.Should().BeTrue();
        (await Tenant(org).Service.PreviewAsync(category.Id)).Items.Should().ContainSingle().Which.CatalogProductId.Should().Be(products[1].Id);
        await Tenant(Guid.NewGuid()).Service.Invoking(s => s.ImportAsync(category.Id, [products[0].Id], 1, "u"))
            .Should().ThrowAsync<BadRequestException>();
    }

    [SqlServerFact]
    public async Task Excel_round_trip_adds_only_new_codes_and_reports_bad_rows()
    {
        var (category, _) = await NewCategoryAsync(3);
        var db = Sql.NewContext(Guid.Empty, superAdmin: true);
        var excel = new CatalogExcelService(db, new CatalogService(db));

        var (content, fileName) = await excel.ExportAsync(category.Id);
        fileName.Should().EndWith(".xlsx");

        using var book = new ClosedXML.Excel.XLWorkbook(new MemoryStream(content));
        var sheet = book.Worksheets.First();
        sheet.RowsUsed().Should().HaveCount(4);
        for (var i = 1; i <= 50; i++)
        {
            sheet.Cell(4 + i, 1).Value = $"NEW-{i}";
            sheet.Cell(4 + i, 2).Value = $"From excel {i}";
            sheet.Cell(4 + i, 4).Value = "PCS";
        }
        sheet.Cell(55, 1).Value = "BAD-1";
        sheet.Cell(55, 4).Value = "PCS";
        using var edited = new MemoryStream();
        book.SaveAs(edited);
        edited.Position = 0;

        var result = await excel.ImportAsync(category.Id, edited, "admin");

        result.Imported.Should().Be(50);
        result.Skipped.Should().Be(3);
        result.Errors.Should().ContainSingle().Which.Should().StartWith("Row 55:");
        (await Admin().ListCategoriesAsync(null)).Single(c => c.Id == category.Id).ProductCount.Should().Be(53);
        await excel.Invoking(e => e.ImportAsync(category.Id, new MemoryStream([1, 2, 3]), "admin")).Should().ThrowAsync<BadRequestException>();
    }

    [SqlServerFact]
    public async Task Sharing_is_off_until_the_organization_turns_it_on()
    {
        var org = Guid.NewGuid();
        (await Tenant(org).Service.GetSettingsAsync()).ShareSuggestions.Should().BeFalse();
        await Tenant(org).Service.SaveSettingsAsync(true, "admin");
        (await Tenant(org).Service.GetSettingsAsync()).ShareSuggestions.Should().BeTrue();
        (await Tenant(Guid.NewGuid()).Service.GetSettingsAsync()).ShareSuggestions.Should().BeFalse();
    }

    [SqlServerFact]
    public async Task An_open_suggestion_follows_the_tenants_edits_until_it_is_reviewed()
    {
        var org = Guid.NewGuid();
        var (service, db, repository) = Tenant(org);
        await service.SaveSettingsAsync(true, "admin");
        var category = await repository.CreateCategoryAsync(new CreateCategoryRequest { Code = Unique("S"), Name = Unique("N") }, 1);
        var name = Unique("OLD");
        var product = await repository.CreateProductAsync(new CreateProductRequest { Name = name, CategoryId = category, UomCode = "PCS", PurchasePrice = 10 }, 1);
        var auto = new CatalogSuggestionAutoService(db, new StaticTenantContext { OrganizationId = org });
        await auto.SuggestProductAsync(product.id);

        async Task RenameAndRefreshAsync(string to)
        {
            await db.Products.Where(p => p.Id == product.id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, to));
            await auto.RefreshSuggestionAsync(product.id);
        }

        Task<string> SuggestedNameAsync() => Sql.NewContext(Guid.Empty, superAdmin: true).CatalogSuggestions
            .Where(s => s.SourceOrgId == org).Select(s => s.ProductName).SingleAsync();

        var renamed = Unique("NEW");
        await RenameAndRefreshAsync(renamed);
        (await SuggestedNameAsync()).Should().Be(renamed);

        await db.CatalogSuggestions.Where(s => s.SourceOrgId == org)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Rejected"));
        db.ChangeTracker.Clear();
        await RenameAndRefreshAsync(Unique("LATE"));
        (await SuggestedNameAsync()).Should().Be(renamed);
    }
}
