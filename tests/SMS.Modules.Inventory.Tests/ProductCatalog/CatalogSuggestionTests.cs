using FluentAssertions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Modules.Inventory.Repositories;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Inventory.Tests.ProductCatalog;

public sealed class CatalogSimilarityTests
{
    [Theory]
    [InlineData("MS Round Bar 12mm", "MS Round Bar 12mm")]
    [InlineData("MS Round Bar 12 mm", "ms round bar 12mm")]
    public void Same_name_scores_one(string a, string b) => CatalogSimilarity.Score(a, b).Should().Be(1.0);

    [Fact]
    public void A_typo_is_still_a_match() =>
        CatalogSimilarity.Score("Executive Table 4x2.5 ft", "Exective Table 4x2.5 ft").Should().BeGreaterThanOrEqualTo(CatalogSimilarity.Threshold);

    [Theory]
    [InlineData("MS Round Bar 12mm", "MS Round Bar 16mm")]
    [InlineData("UPS 1000VA", "UPS 2000VA")]
    [InlineData("Standing Desk", "Webcam HD 1080p")]
    public void Another_size_or_another_thing_is_not_a_match(string a, string b) =>
        CatalogSimilarity.Score(a, b).Should().BeLessThan(CatalogSimilarity.Threshold);
}

/// <summary>A51 P2 on SQL Server, through the real <see cref="InventoryService"/> create path.</summary>
public sealed class CatalogSuggestionTests : IClassFixture<CatalogDatabase>
{
    private readonly CatalogDatabase _database;

    public CatalogSuggestionTests(CatalogDatabase database) => _database = database;

    private InventorySqlServerHarness Sql => _database.Harness!;

    private (InventoryService Service, InventoryDbContext Db) Tenant(Guid org, string name = "Northwind")
    {
        var db = Sql.NewContext(org);
        var names = new Mock<IOrganizationNameLookup>();
        names.Setup(n => n.GetNameAsync(org, It.IsAny<CancellationToken>())).ReturnsAsync(name);
        var auto = new CatalogSuggestionAutoService(db, new StaticTenantContext { OrganizationId = org }, names.Object);
        var service = new InventoryService(new InventoryRepository(db, Mock.Of<IInventoryLedgerService>()),
            new ProductSearchIndexService(db), Mock.Of<IBackgroundJobClient>(), [], catalogSuggestions: auto);
        return (service, db);
    }

    private (CatalogSuggestionService Service, CatalogService Catalog, InventoryDbContext Db) Admin()
    {
        var db = Sql.NewContext(Guid.Empty, superAdmin: true);
        var catalog = new CatalogService(db);
        return (new CatalogSuggestionService(db, catalog), catalog, db);
    }

    private Task ShareAsync(Guid org, bool share = true)
    {
        var tenant = new TenantCatalogService(Sql.NewContext(org), new StaticTenantContext { OrganizationId = org }, Mock.Of<IInventoryService>());
        return tenant.SaveSettingsAsync(share, "admin");
    }

    private async Task<int> CreateAsync(Guid org, string name, Action<CreateProductRequest>? change = null)
    {
        var request = new CreateProductRequest { Name = name, UomCode = "PCS", PurchasePrice = 111, SellingPrice = 222, Barcode = Guid.NewGuid().ToString("N")[..20] };
        change?.Invoke(request);
        return (await Tenant(org).Service.CreateProductAsync(request, 1)).id;
    }

    private async Task<int> SuggestionOfAsync(Guid org) =>
        (await Admin().Db.CatalogSuggestions.AsNoTracking().SingleAsync(s => s.SourceOrgId == org)).Id;

    private async Task SeedSuggestionsAsync(string industry, string code, string? name, params (string Product, string? Sub)[] items)
    {
        var db = Admin().Db;
        var org = Guid.NewGuid();
        foreach (var (product, sub) in items)
            db.CatalogSuggestions.Add(new SMS.Modules.Inventory.Domain.CatalogSuggestion
            {
                SourceOrgId = org, SourceOrgName = "Northwind", SourceProductId = Random.Shared.Next(1, int.MaxValue),
                IndustryCode = industry, ProductName = product, CategoryCode = code, CategoryName = name, SubCategoryName = sub, UomCode = "PCS"
            });
        await db.SaveChangesAsync();
    }

    [SqlServerFact]
    public async Task A_category_the_catalog_lacks_is_listed_and_approving_it_links_its_suggestions_and_sub_categories()
    {
        var industry = $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        await SeedSuggestionsAsync(industry, "baby care", "Baby Care", ("Diaper S", "Diapers"), ("Diaper M", "Diapers"), ("Baby Wipes", "Wipes"));
        var (service, _, db) = Admin();

        var listed = (await service.ListSuggestedCategoriesAsync()).Single(c => c.IndustryCode == industry);
        listed.CategoryName.Should().Be("Baby Care");
        listed.ProductCount.Should().Be(3);
        listed.SubCategories.Select(s => (s.Name, s.ProductCount)).Should().BeEquivalentTo([("Diapers", 2), ("Wipes", 1)]);
        listed.ProposedCode.Should().Be("BABY-CARE");

        var result = await service.ApproveSuggestedCategoryAsync(
            new ApproveSuggestedCategoryRequest { IndustryCode = industry, CategoryCode = "baby care", IncludeSubCategories = true }, "super");

        result.Created.Should().BeTrue();
        result.SubCategoriesCreated.Should().Be(2);
        result.SuggestionsLinked.Should().Be(3);
        var categories = await db.CatalogCategories.AsNoTracking().Where(c => c.IndustryCode == industry).ToListAsync();
        categories.Should().HaveCount(3);
        categories.Where(c => c.ParentCategoryCode == "BABY-CARE").Select(c => c.CategoryName).Should().BeEquivalentTo(["Diapers", "Wipes"]);
        var diaper = await db.CatalogSuggestions.AsNoTracking().SingleAsync(s => s.IndustryCode == industry && s.ProductName == "Diaper S");
        diaper.SuggestedCatalogCategoryId.Should().Be(categories.Single(c => c.CategoryName == "Diapers").Id);
        (await service.ListSuggestedCategoriesAsync()).Should().NotContain(c => c.IndustryCode == industry);
    }

    [SqlServerFact]
    public async Task A_category_can_be_linked_to_an_existing_catalog_category_instead_of_creating_one()
    {
        var industry = $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var (service, catalog, db) = Admin();
        var existing = await catalog.CreateCategoryAsync(new CatalogCategoryRequest { IndustryCode = industry, CategoryCode = "GROC", CategoryName = "Grocery" }, "super");
        await SeedSuggestionsAsync(industry, "FOOD1", "grocery", ("Rice", null));

        (await service.ListSuggestedCategoriesAsync()).Single(c => c.IndustryCode == industry).MatchingCatalogCategoryId.Should().Be(existing.Id);

        var result = await service.ApproveSuggestedCategoryAsync(
            new ApproveSuggestedCategoryRequest { IndustryCode = industry, CategoryCode = "FOOD1", ExistingCatalogCategoryId = existing.Id }, "super");

        result.Created.Should().BeFalse();
        (await db.CatalogCategories.CountAsync(c => c.IndustryCode == industry)).Should().Be(1);
        (await db.CatalogSuggestions.AsNoTracking().SingleAsync(s => s.IndustryCode == industry)).SuggestedCatalogCategoryId.Should().Be(existing.Id);
    }

    [SqlServerFact]
    public async Task A_category_made_from_a_standard_one_keeps_its_suggestions_on_it()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);
        var industry = $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var standard = await Admin().Catalog.CreateCategoryAsync(new CatalogCategoryRequest { IndustryCode = industry, CategoryCode = "STD", CategoryName = "Standard Stuff" }, "super");
        var tenant = Tenant(org);
        var repository = new InventoryRepository(tenant.Db, Mock.Of<IInventoryLedgerService>());
        // The tenant's own code and name share nothing with the standard category; only the link does.
        var category = await repository.CreateCategoryAsync(new CreateCategoryRequest
            { Code = $"X{Guid.NewGuid():N}"[..10], Name = "Totally different", CatalogCategoryId = standard.Id }, 1);
        (await tenant.Db.ProductCategories.SingleAsync(c => c.Id == category)).CatalogCategoryId.Should().Be(standard.Id);

        await CreateAsync(org, "Linked Widget Zeta", r => r.CategoryId = category);

        var row = (await Admin().Service.ListAsync(null, null, 1, 200)).Data.Single(s => s.ProductName == "Linked Widget Zeta");
        row.SuggestedCatalogCategoryId.Should().Be(standard.Id);
    }

    [SqlServerFact]
    public async Task A_link_to_a_category_that_does_not_exist_is_dropped()
    {
        var tenant = Tenant(Guid.NewGuid());
        var id = await new InventoryRepository(tenant.Db, Mock.Of<IInventoryLedgerService>())
            .CreateCategoryAsync(new CreateCategoryRequest { Code = $"X{Guid.NewGuid():N}"[..10], Name = "Orphan", CatalogCategoryId = 999999 }, 1);
        (await tenant.Db.ProductCategories.SingleAsync(c => c.Id == id)).CatalogCategoryId.Should().BeNull();
    }

    [SqlServerFact]
    public async Task A_category_of_nearly_the_same_name_is_proposed_in_the_new_categories_view()
    {
        var industry = $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var (service, catalog, _) = Admin();
        var grocery = await catalog.CreateCategoryAsync(new CatalogCategoryRequest { IndustryCode = industry, CategoryCode = "GROC", CategoryName = "Grocery & Staples" }, "super");
        await SeedSuggestionsAsync(industry, "G1", "Grocery", ("Rice", null));
        await SeedSuggestionsAsync(industry, "H1", "Hardware", ("Hammer", null));

        var listed = (await service.ListSuggestedCategoriesAsync()).Where(c => c.IndustryCode == industry).ToList();
        listed.Single(c => c.CategoryCode == "G1").MatchingCatalogCategoryId.Should().Be(grocery.Id);
        listed.Single(c => c.CategoryCode == "G1").MatchScore.Should().BeGreaterThanOrEqualTo(CatalogCategoryMatcher.Likely);
        listed.Single(c => c.CategoryCode == "H1").MatchingCatalogCategoryId.Should().BeNull();
    }

    [SqlServerFact]
    public async Task The_tenant_catalog_lists_a_parent_category_even_when_only_its_sub_category_has_products()
    {
        var industry = $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var (_, catalog, _) = Admin();
        await catalog.CreateCategoryAsync(new CatalogCategoryRequest { IndustryCode = industry, CategoryCode = "PAR", CategoryName = "Parent" }, "super");
        var child = await catalog.CreateCategoryAsync(new CatalogCategoryRequest { IndustryCode = industry, CategoryCode = "KID", CategoryName = "Kid", ParentCategoryCode = "PAR" }, "super");
        await catalog.CreateProductAsync(new CatalogProductRequest { CatalogCategoryId = child.Id, Name = "Kid thing", DefaultUomCode = "PCS" }, "super");

        var org = Guid.NewGuid();
        var tenant = new TenantCatalogService(Sql.NewContext(org), new StaticTenantContext { OrganizationId = org }, Mock.Of<IInventoryService>());
        // An organization without an industry sees every category.
        var seen = (await tenant.GetCategoriesAsync()).Where(c => c.IndustryCode == industry).ToList();
        seen.Select(c => c.CategoryCode).Should().BeEquivalentTo(["PAR", "KID"]);
        seen.Single(c => c.CategoryCode == "KID").ParentCategoryCode.Should().Be("PAR");
    }

    [Theory]
    [InlineData("Grocery", "Grocery & Staples", true)]
    [InlineData("Baby Care", "Baby care items", true)]
    [InlineData("Medicines", "Medicine", true)]
    [InlineData("Hardware", "Grocery & Staples", false)]
    [InlineData("Office Furniture", "Office Supplies", false)]
    public void Category_names_are_matched_by_their_words(string a, string b, bool likely) =>
        (CatalogCategoryMatcher.Score(a, b) >= CatalogCategoryMatcher.Likely).Should().Be(likely);

    [SqlServerFact]
    public async Task A_new_suggestion_carries_the_tenants_category_and_sub_category_names()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);
        var tenant = Tenant(org);
        var category = await new InventoryRepository(tenant.Db, Mock.Of<IInventoryLedgerService>())
            .CreateCategoryAsync(new CreateCategoryRequest { Code = $"C{Guid.NewGuid():N}"[..10], Name = "Stationery" }, 1);
        var sub = await new InventoryRepository(tenant.Db, Mock.Of<IInventoryLedgerService>())
            .CreateSubCategoryAsync(category, new CreateSubCategoryRequest { Code = $"S{Guid.NewGuid():N}"[..10], Name = "Pens" }, 1);

        await CreateAsync(org, "Gel Pen Blue Zeta", r => { r.CategoryId = category; r.SubCategoryId = sub; });

        var row = (await Admin().Service.ListAsync(null, null, 1, 200)).Data.Single(s => s.ProductName == "Gel Pen Blue Zeta");
        row.CategoryName.Should().Be("Stationery");
        row.SubCategoryName.Should().Be("Pens");
    }

    [SqlServerFact]
    public async Task Nothing_is_suggested_until_the_organization_shares()
    {
        var org = Guid.NewGuid();
        var id = await CreateAsync(org, "Private widget");

        (await Admin().Db.CatalogSuggestions.AnyAsync(s => s.SourceOrgId == org)).Should().BeFalse();
        (await Tenant(org).Db.Products.SingleAsync(p => p.Id == id)).SuggestedToCatalog.Should().BeFalse();
    }

    [SqlServerFact]
    public async Task A_new_product_of_a_sharing_organization_is_suggested_without_prices()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);

        var id = await CreateAsync(org, "Standing Desk Electric Zeta");

        var row = (await Admin().Service.ListAsync("Pending", null, 1, 200)).Data.Single(s => s.SourceOrgName == "Northwind" && s.ProductName == "Standing Desk Electric Zeta");
        row.UomCode.Should().Be("PCS");
        row.HasPotentialDuplicate.Should().BeFalse();
        typeof(CatalogSuggestionDto).GetProperties().Select(p => p.Name).Should().NotContain(n => n.Contains("Price"));
        var product = await Tenant(org).Db.Products.SingleAsync(p => p.Id == id);
        product.SuggestedToCatalog.Should().BeTrue();
        product.SuggestedAt.Should().NotBeNull();
    }

    [SqlServerFact]
    public async Task A_name_the_catalog_has_is_suggested_as_a_duplicate()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);

        await CreateAsync(org, "Reception Desk");

        var row = await Admin().Db.CatalogSuggestions.AsNoTracking().SingleAsync(s => s.SourceOrgId == org);
        row.Status.Should().Be("Duplicate");
        var listed = (await Admin().Service.ListAsync("Duplicate", null, 1, 200)).Data.Single(s => s.Id == row.Id);
        listed.DuplicateMatchName.Should().Be("Reception Desk");
    }

    [SqlServerFact]
    public async Task A_suggestion_carries_the_product_industry_and_is_compared_only_within_it()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);

        await CreateAsync(org, "Reception Desk", r => r.IndustryCode = " manufacturing ");

        var row = await Admin().Db.CatalogSuggestions.AsNoTracking().SingleAsync(s => s.SourceOrgId == org);
        row.IndustryCode.Should().Be("MANUFACTURING");
        row.Status.Should().Be("Pending", "the catalog's Reception Desk is a trading product");
    }

    [SqlServerFact]
    public async Task Demo_products_and_catalog_copies_are_never_suggested()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);

        await CreateAsync(org, "Demo thing (Demo)", r => r.SkipCatalogSuggestion = true);
        var catalogProduct = (await Admin().Db.CatalogProducts.AsNoTracking().FirstAsync()).Id;
        await CreateAsync(org, "A copy", r => r.CatalogImport = new CatalogImportOrigin(catalogProduct, "u"));

        (await Admin().Db.CatalogSuggestions.AnyAsync(s => s.SourceOrgId == org)).Should().BeFalse();
    }

    [SqlServerFact]
    public async Task Approving_adds_a_catalog_product_linked_both_ways()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);
        var productId = await CreateAsync(org, "Pallet Jack Omega");
        var category = await Admin().Catalog.CreateCategoryAsync(new() { IndustryCode = "TRADING", CategoryCode = "APPR" + Guid.NewGuid().ToString("N")[..8], CategoryName = "Approved" }, "admin");
        var suggestionId = await SuggestionOfAsync(org);

        var added = await Admin().Service.ApproveAsync(suggestionId, new() { CatalogCategoryId = category.Id, ReviewNote = "good" }, "admin");

        added.Name.Should().Be("Pallet Jack Omega");
        added.SourceTenantName.Should().Be("Northwind");
        added.DefaultSalePrice.Should().BeNull();
        added.DefaultCostPrice.Should().BeNull();
        var row = await Admin().Db.CatalogSuggestions.AsNoTracking().SingleAsync(s => s.Id == suggestionId);
        row.Status.Should().Be("Approved");
        row.ApprovedCatalogProductId.Should().Be(added.Id);
        (await Admin().Catalog.ListCategoriesAsync(null)).Single(c => c.Id == category.Id).ProductCount.Should().Be(1);
        (await Tenant(org).Db.Products.SingleAsync(p => p.Id == productId)).IsCatalogImport.Should().BeFalse();

        await Admin().Service.Invoking(s => s.ApproveAsync(suggestionId, new() { CatalogCategoryId = category.Id }, "admin"))
            .Should().ThrowAsync<ConflictException>();
    }

    [SqlServerFact]
    public async Task Rejecting_needs_a_reason_and_leaves_the_tenant_product_alone()
    {
        var org = Guid.NewGuid();
        await ShareAsync(org);
        var productId = await CreateAsync(org, "Hand Truck Sigma");
        var suggestionId = await SuggestionOfAsync(org);

        await Admin().Service.Invoking(s => s.RejectAsync(suggestionId, " ", "admin")).Should().ThrowAsync<BadRequestException>();
        await Admin().Service.RejectAsync(suggestionId, "Too specific", "admin");

        (await Admin().Db.CatalogSuggestions.AsNoTracking().SingleAsync(s => s.Id == suggestionId)).Status.Should().Be("Rejected");
        var product = await Tenant(org).Db.Products.SingleAsync(p => p.Id == productId);
        product.IsActive.Should().BeTrue();
        product.Name.Should().Be("Hand Truck Sigma");
    }

    [SqlServerFact]
    public async Task Bulk_actions_report_what_could_not_be_done()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        await ShareAsync(a);
        await ShareAsync(b);
        await CreateAsync(a, "Crate Opener Kappa");
        await CreateAsync(b, "Label Gun Lambda");
        var ids = new List<int> { await SuggestionOfAsync(a), await SuggestionOfAsync(b) };
        var category = await Admin().Catalog.CreateCategoryAsync(new() { IndustryCode = "TRADING", CategoryCode = "BULK" + Guid.NewGuid().ToString("N")[..8], CategoryName = "Bulk" }, "admin");

        var approved = await Admin().Service.BulkApproveAsync(ids, category.Id, "admin");
        approved.Done.Should().Be(2);

        var rejected = await Admin().Service.BulkRejectAsync(ids, "late", "admin");
        rejected.Done.Should().Be(0);
        rejected.Failures.Should().HaveCount(2);
        (await Admin().Service.GetStatsAsync()).ApprovedThisMonth.Should().BeGreaterThanOrEqualTo(2);
    }
}
