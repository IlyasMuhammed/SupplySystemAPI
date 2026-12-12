using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using SMS.Modules.Inventory.Migrations;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.ModuleRegistry;
using SMS.Integration.Tests.Onboarding;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.ProductCatalog;

/// <summary>
/// A51 Product Catalog on the real host (LocalDB): who may call what, that the organization's industry and currency reach
/// the catalog through DI, and the whole round trip from catalog to tenant product to suggestion and back.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~ProductCatalog</c>.</para>
/// </summary>
public sealed class ProductCatalogE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Admin = "/api/system/product-catalog";
    private const string Mine = "/api/product-catalog";

    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public ProductCatalogE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A51C");
    }

    /// <summary>This host stamps Inventory's migrations as applied without running them, so the A51 seed is run here (its SQL is guarded).</summary>
    private async Task RunCatalogMigrationAsync()
    {
        var migration = new A51_ProductCatalog { ActiveProvider = "Microsoft.EntityFrameworkCore.SqlServer" };
        foreach (var operation in migration.UpOperations.OfType<SqlOperation>())
            await _f.QueryAsync(operation.Sql);
    }

    private const string ImportedCount = "SELECT COUNT(*) FROM inventory.Products WHERE OrganizationId = @o AND IsCatalogImport = 1";

    private Task<int> CatalogCountAsync(string industry) => _f.CountAsync(
        "SELECT COUNT(*) FROM inventory.CatalogProducts p JOIN inventory.CatalogCategories c ON c.Id = p.CatalogCategoryId " +
        "WHERE c.IndustryCode = @i AND c.IsActive = 1 AND p.Status = 'Active'", ("@i", industry));

    /// <summary>Choosing an industry in the setup wizard loads that industry's catalog products, and only those.</summary>
    [Fact]
    public async Task Setup_loads_the_products_of_the_chosen_industry()
    {
        await RunCatalogMigrationAsync();
        var makers = await _root.Ok(_root.Post($"{Admin}/categories",
            new { industryCode = "MANUFACTURING", categoryCode = $"M-{_root.Marker}", categoryName = $"Makers {_root.Marker}" }), "category");
        await _root.Ok(_root.Post($"{Admin}/products",
            new { catalogCategoryId = makers.I("id"), name = $"{_root.Marker} press brake", defaultUomCode = "PCS" }), "product");

        var org = await _root.OrgAsync("IND1");
        var applied = await org.K.ApplyOkAsync("PK", "TRADING");

        var expected = await CatalogCountAsync("TRADING");
        expected.Should().BeGreaterThanOrEqualTo(18);
        applied["PRODUCT_CATALOG"].S("status").Should().Be("Applied");
        applied["PRODUCT_CATALOG"].I("created").Should().Be(expected);
        (await _f.CountAsync(ImportedCount, ("@o", org.OrgId))).Should().Be(expected);
        (await _f.CountAsync(ImportedCount + " AND IndustryCode = 'TRADING'", ("@o", org.OrgId))).Should().Be(expected);
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.ProductVariants WHERE OrganizationId = @o AND SellingPrice = 25000", ("@o", org.OrgId)))
            .Should().Be(1, "the catalog's PKR price is copied to a PKR organization");
        (await _f.CountAsync("SELECT COUNT(*) FROM onboarding.TenantSetupLogs WHERE OrganizationId = @o AND DataCategory = 'PRODUCT_CATALOG' AND RecordsSeeded = " + expected,
            ("@o", org.OrgId))).Should().Be(1);

        // The background follow-up puts the imported products in the search index (run here, as the job would).
        var ids = (await org.K.Ok(org.K.Get("/api/products?pageSize=100"), "loaded products")).A("data").Select(p => p.I("id")).ToArray();
        ids.Select(i => i).Should().NotBeEmpty();
        using (var scope = _f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ICatalogImportFollowUp>().RunAsync(Guid.Parse(org.OrgId.ToString()!), ids);
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.ProductSearchIndex s JOIN inventory.Products p ON p.Id = s.ProductId WHERE p.OrganizationId = @o",
            ("@o", org.OrgId))).Should().BeGreaterThanOrEqualTo(ids.Length);

        var industries = await org.K.Ok(org.K.Get($"{Mine}/industries"), "industries");
        industries.S("defaultIndustryCode").Should().Be("TRADING");
        industries.A("industries").Select(i => i.S("code")).Should().Contain(["TRADING", "MANUFACTURING"]);

        // Running the setup again adds nothing, and does not bring back what the organization switched off.
        await _f.QueryAsync($"UPDATE TOP (1) inventory.Products SET IsActive = 0 WHERE OrganizationId = '{org.OrgId}' AND IsCatalogImport = 1");
        var again = await org.K.ApplyOkAsync("PK", "TRADING");
        again["PRODUCT_CATALOG"].I("created").Should().Be(0);
        (await _f.CountAsync(ImportedCount, ("@o", org.OrgId))).Should().Be(expected);
        (await _f.CountAsync(ImportedCount + " AND IsActive = 0", ("@o", org.OrgId))).Should().Be(1);

        // Another industry gets its own products.
        var maker = await _root.OrgAsync("IND2");
        await maker.K.ApplyOkAsync("PK", "MANUFACTURING");
        (await _f.CountAsync(ImportedCount, ("@o", maker.OrgId))).Should().Be(await CatalogCountAsync("MANUFACTURING"));
        (await _f.CountAsync(ImportedCount + " AND IndustryCode <> 'MANUFACTURING'", ("@o", maker.OrgId))).Should().Be(0);

        // The super admin's list filters by industry.
        var filtered = await _root.Ok(_root.Get($"{Admin}/products?industryCode=MANUFACTURING&pageSize=200"), "makers only");
        filtered.A("data").Select(p => p.S("name")).Should().Contain($"{_root.Marker} press brake").And.NotContain("Reception Desk");
    }

    /// <summary>An organization that never ran the wizard can still browse and import by hand.</summary>
    [Fact]
    public async Task Import_by_hand_without_the_setup()
    {
        await RunCatalogMigrationAsync();
        var existing = await _root.OrgAsync("WIZ2");
        var all = (await existing.K.Ok(existing.K.Get($"{Mine}/categories"), "browse without setup")).Items();
        var furniture = all.Single(c => c.S("categoryCode") == "OFF-FURN").I("id");
        var imported = (await existing.K.Ok(existing.K.Post($"{Mine}/import", new { catalogCategoryId = furniture }), "import")).I("imported");
        imported.Should().BeGreaterThanOrEqualTo(8);
        (await existing.K.Ok(existing.K.Get("/api/products?pageSize=50"), "products")).A("data").Should().HaveCount(imported);
    }

    /// <summary>Tasks 339 and 342: every endpoint answers with the right status, and the two long lists page.</summary>
    [Fact]
    public async Task Every_endpoint_status_and_paging()
    {
        await RunCatalogMigrationAsync();
        var marker = _root.Marker;

        async Task Is(Task<Api> call, HttpStatusCode status, string what) => (await call).Status.Should().Be(status, what);

        // ── Categories ──────────────────────────────────────────────────────
        var body = new { industryCode = "TRADING", categoryCode = $"S-{marker}", categoryName = $"Status {marker}" };
        var cat = (await _root.Ok(_root.Post($"{Admin}/categories", body), "create category")).I("id");
        await Is(_root.Post($"{Admin}/categories", body), HttpStatusCode.Conflict, "duplicate category");
        await Is(_root.Post($"{Admin}/categories", new { industryCode = "TRADING" }), HttpStatusCode.BadRequest, "category without a code");
        await _root.Ok(_root.Get($"{Admin}/categories?industryCode=TRADING"), "list categories");
        await _root.Ok(_root.Put($"{Admin}/categories/{cat}", body), "update category");
        await Is(_root.Put($"{Admin}/categories/999999", body), HttpStatusCode.NotFound, "update unknown category");
        await Is(_root.Delete($"{Admin}/categories/999999"), HttpStatusCode.NotFound, "delete unknown category");

        // ── Products ────────────────────────────────────────────────────────
        var one = (await _root.Ok(_root.Post($"{Admin}/products",
            new { catalogCategoryId = cat, name = $"{marker} anvil", defaultUomCode = "PCS" }), "create product")).I("id");
        await _root.Ok(_root.Post($"{Admin}/products/bulk", new object[]
        {
            new { catalogCategoryId = cat, name = $"{marker} bellows", defaultUomCode = "PCS" },
            new { catalogCategoryId = cat, name = $"{marker} chisel", defaultUomCode = "PCS" }
        }), "bulk create");
        await Is(_root.Post($"{Admin}/products/bulk", Array.Empty<object>()), HttpStatusCode.BadRequest, "empty bulk");
        await Is(_root.Post($"{Admin}/products", new { catalogCategoryId = cat, name = "No unit" }), HttpStatusCode.BadRequest, "product without a unit");
        await Is(_root.Post($"{Admin}/products", new { catalogCategoryId = cat, name = "Priced", defaultUomCode = "PCS", defaultSalePrice = 5 }),
            HttpStatusCode.BadRequest, "price without a currency");
        await _root.Ok(_root.Get($"{Admin}/products/{one}"), "get product");
        await Is(_root.Get($"{Admin}/products/999999"), HttpStatusCode.NotFound, "unknown product");
        await _root.Ok(_root.Put($"{Admin}/products/{one}", new { catalogCategoryId = cat, name = $"{marker} anvil", defaultUomCode = "KG" }), "update product");
        await Is(_root.Put($"{Admin}/products/999999", new { catalogCategoryId = cat, name = "x", defaultUomCode = "KG" }),
            HttpStatusCode.NotFound, "update unknown product");
        await Is(_root.Post($"{Admin}/products/{one}/restore"), HttpStatusCode.Conflict, "restore a product that is not deleted");
        await Is(_root.Delete($"{Admin}/categories/{cat}"), HttpStatusCode.Conflict, "delete a category with products");
        await _root.Ok(_root.Delete($"{Admin}/products/{one}"), "delete product");
        await _root.Ok(_root.Post($"{Admin}/products/{one}/restore"), "restore product");
        await Is(_root.Delete($"{Admin}/products/999999"), HttpStatusCode.NotFound, "delete unknown product");

        // ── Paging ──────────────────────────────────────────────────────────
        var first = await _root.Ok(_root.Get($"{Admin}/products?categoryId={cat}&page=1&pageSize=2"), "page 1");
        var second = await _root.Ok(_root.Get($"{Admin}/products?categoryId={cat}&page=2&pageSize=2"), "page 2");
        first.I("totalRecords").Should().Be(3);
        first.I("totalPages").Should().Be(2);
        first.A("data").Should().HaveCount(2);
        second.A("data").Should().HaveCount(1);
        first.A("data").Select(p => p.I("id")).Should().NotIntersectWith(second.A("data").Select(p => p.I("id")));

        var byName = await _root.Ok(_root.Get($"{Admin}/products?categoryId={cat}&sortBy=name&sortDesc=true"), "sorted");
        byName.A("data").Select(p => p.S("name")).Should().Equal($"{marker} chisel", $"{marker} bellows", $"{marker} anvil");

        // ── Excel ───────────────────────────────────────────────────────────
        using var export = await _root.Admin.GetAsync($"{Admin}/products/export?categoryId={cat}");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        var file = await export.Content.ReadAsByteArrayAsync();
        using var form = new MultipartFormDataContent { { new StringContent(cat.ToString()), "categoryId" }, { new ByteArrayContent(file), "file", "catalog.xlsx" } };
        using var imported = await _root.Admin.PostAsync($"{Admin}/products/import", form);
        imported.StatusCode.Should().Be(HttpStatusCode.OK, await imported.Content.ReadAsStringAsync());
        using var junk = new MultipartFormDataContent { { new StringContent(cat.ToString()), "categoryId" }, { new ByteArrayContent([1, 2, 3]), "file", "x.xlsx" } };
        using var refused = await _root.Admin.PostAsync($"{Admin}/products/import", junk);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await Is(_root.Get($"{Admin}/products/export?categoryId=999999"), HttpStatusCode.NotFound, "export unknown category");

        await _root.Ok(_root.Get($"{Admin}/stats"), "stats");
        var empty = (await _root.Ok(_root.Post($"{Admin}/categories",
            new { industryCode = "TRADING", categoryCode = $"E-{marker}", categoryName = $"Empty {marker}" }), "empty category")).I("id");
        await _root.Ok(_root.Delete($"{Admin}/categories/{empty}"), "delete empty category");

        // ── Organization endpoints ──────────────────────────────────────────
        var org = await _root.OrgAsync("STAT");
        await org.K.Ok(org.K.Get($"{Mine}/categories"), "categories");
        await org.K.Ok(org.K.Get($"{Mine}/categories/{cat}/products"), "preview");
        await org.K.Ok(org.K.Get($"{Mine}/categories/{cat}/status"), "status");
        await Is(org.K.Get($"{Mine}/categories/999999/products"), HttpStatusCode.NotFound, "preview unknown category");
        await Is(org.K.Get($"{Mine}/categories/999999/status"), HttpStatusCode.NotFound, "status unknown category");
        await Is(org.K.Post($"{Mine}/import", new { catalogCategoryId = cat, catalogProductIds = Array.Empty<int>() }), HttpStatusCode.BadRequest, "import nothing");
        await Is(org.K.Post($"{Mine}/import", new { catalogCategoryId = 999999 }), HttpStatusCode.NotFound, "import unknown category");
        await org.K.Ok(org.K.Post($"{Mine}/import", new { catalogCategoryId = cat, catalogProductIds = new[] { one } }), "import one");
        await org.K.Ok(org.K.Post($"{Mine}/import-all/{cat}"), "import all");
        await Is(org.K.Post($"{Mine}/import-all/999999"), HttpStatusCode.NotFound, "import all unknown");
        await org.K.Ok(org.K.Get($"{Mine}/import-history"), "history");
        await org.K.Ok(org.K.Get($"{Mine}/settings"), "settings");
        await org.K.Ok(org.K.Put($"{Mine}/settings", new { shareSuggestions = true }), "share");

        // ── Suggestions ─────────────────────────────────────────────────────
        foreach (var name in new[] { "dynamo", "easel", "funnel", "gimlet", "hammock", "inkwell" })
            await org.K.Ok(org.K.Post("/api/products", new { name = $"{marker} {name}", purchasePrice = 1, uomCode = "PCS" }), name);

        var inbox = await _root.Ok(_root.Get($"{Admin}/suggestions?status=Pending&page=1&pageSize=200"), "inbox");
        var ids = inbox.A("data").Where(s => s.S("productName").StartsWith(marker)).Select(s => s.I("id")).ToList();
        ids.Should().HaveCount(6);
        var page1 = await _root.Ok(_root.Get($"{Admin}/suggestions?status=Pending&page=1&pageSize=4"), "suggestions page 1");
        var page2 = await _root.Ok(_root.Get($"{Admin}/suggestions?status=Pending&page=2&pageSize=4"), "suggestions page 2");
        page1.A("data").Should().HaveCount(4);
        page1.A("data").Select(s => s.I("id")).Should().NotIntersectWith(page2.A("data").Select(s => s.I("id")));
        await _root.Ok(_root.Get($"{Admin}/suggestions/stats"), "suggestion stats");

        await _root.Ok(_root.Post($"{Admin}/suggestions/{ids[0]}/approve", new { catalogCategoryId = cat }), "approve");
        await Is(_root.Post($"{Admin}/suggestions/{ids[0]}/approve", new { catalogCategoryId = cat }), HttpStatusCode.Conflict, "approve twice");
        await Is(_root.Post($"{Admin}/suggestions/{ids[1]}/reject", new { reviewNote = "" }), HttpStatusCode.BadRequest, "reject without a reason");
        await _root.Ok(_root.Post($"{Admin}/suggestions/{ids[1]}/reject", new { reviewNote = "Not standard" }), "reject");
        await Is(_root.Post($"{Admin}/suggestions/{ids[2]}/duplicate", new { existingCatalogProductId = 999999 }), HttpStatusCode.NotFound, "duplicate of unknown");
        await _root.Ok(_root.Post($"{Admin}/suggestions/{ids[2]}/duplicate", new { existingCatalogProductId = one }), "duplicate");
        await _root.Ok(_root.Post($"{Admin}/suggestions/{ids[3]}/ignore"), "ignore");
        await Is(_root.Post($"{Admin}/suggestions/999999/ignore"), HttpStatusCode.NotFound, "unknown suggestion");
        await _root.Ok(_root.Post($"{Admin}/suggestions/bulk-approve", new { suggestionIds = new[] { ids[4] }, catalogCategoryId = cat }), "bulk approve");
        await _root.Ok(_root.Post($"{Admin}/suggestions/bulk-reject", new { suggestionIds = new[] { ids[5] }, reason = "Not standard" }), "bulk reject");
        await Is(_root.Post($"{Admin}/suggestions/bulk-reject", new { suggestionIds = Array.Empty<int>(), reason = "x" }),
            HttpStatusCode.BadRequest, "bulk reject nothing");
    }

    [Fact]
    public async Task Catalog_to_tenant_and_back()
    {
        await RunCatalogMigrationAsync();
        var org = await _root.OrgAsync("CAT1");
        await org.K.ApplyOkAsync("PK", "TRADING", skip: ["PRODUCT_CATALOG"]);
        (await _f.CountAsync(ImportedCount, ("@o", org.OrgId))).Should().Be(0, "the step was skipped, so the import below starts clean");

        // ── Super admin only ────────────────────────────────────────────────
        foreach (var url in new[] { "/categories", "/products", "/stats", "/suggestions", "/suggestions/stats" })
            (await org.K.Get(Admin + url)).Status.Should().Be(HttpStatusCode.Forbidden, url);
        (await org.K.Post($"{Admin}/categories", new { industryCode = "TRADING", categoryCode = "HACK", categoryName = "x" }))
            .Status.Should().Be(HttpStatusCode.Forbidden);

        var hidden = await _root.Ok(_root.Post($"{Admin}/categories",
            new { industryCode = "MANUFACTURING", categoryCode = "MFG-E2E", categoryName = "Only for makers" }), "manufacturing category");
        await _root.Ok(_root.Post($"{Admin}/products",
            new { catalogCategoryId = hidden.I("id"), name = "Lathe chuck", defaultUomCode = "PCS" }), "manufacturing product");

        // ── Browse: industry filter and currency come from the organization ─
        var categories = (await org.K.Ok(org.K.Get($"{Mine}/categories"), "my catalog")).Items();
        categories.Select(c => c.S("categoryCode")).Should().Contain(["OFF-FURN", "OFF-SUPP", "ELEC"]).And.NotContain("MFG-E2E");
        var furniture = categories.Single(c => c.S("categoryCode") == "OFF-FURN");
        var products = (await org.K.Ok(org.K.Get($"{Mine}/categories/{furniture.I("id")}/products"), "preview")).Items();
        products.Should().HaveCountGreaterThanOrEqualTo(8).And.OnlyContain(p => p.B("pricesWillBeCopied"));

        // ── Import ──────────────────────────────────────────────────────────
        var furnitureCount = products.Count();
        // Always includes the seeded desk whose price is checked below.
        var chosen = products.OrderByDescending(p => p.S("name") == "Reception Desk").Take(3).Select(p => p.I("catalogProductId")).ToArray();
        var first = await org.K.Ok(org.K.Post($"{Mine}/import", new { catalogCategoryId = furniture.I("id"), catalogProductIds = chosen }), "import 3");
        first.I("imported").Should().Be(3);
        var rest = await org.K.Ok(org.K.Post($"{Mine}/import-all/{furniture.I("id")}", new { }), "import all");
        rest.I("imported").Should().Be(furnitureCount - 3);
        rest.I("skipped").Should().Be(3);

        (await _f.CountAsync(ImportedCount, ("@o", org.OrgId))).Should().Be(furnitureCount);
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.ProductVariants WHERE OrganizationId = @o AND SellingPrice = 25000 AND IsAvailableForRetail = 1",
            ("@o", org.OrgId))).Should().Be(1);
        (await org.K.Ok(org.K.Get($"{Mine}/import-history"), "history")).Items().Should().HaveCount(furnitureCount);
        (await org.K.Ok(org.K.Get("/api/products?pageSize=50"), "my products")).A("data")
            .Count(p => p.B("isCatalogImport")).Should().Be(furnitureCount);

        // ── Another organization sees none of it ────────────────────────────
        var other = await _root.OrgAsync("CAT2");
        (await other.K.Ok(other.K.Get($"{Mine}/import-history"), "other history")).Items().Should().BeEmpty();

        // ── Suggestions: off by default, then on ────────────────────────────
        (await org.K.Ok(org.K.Get($"{Mine}/settings"), "settings")).B("shareSuggestions").Should().BeFalse();
        await org.K.Ok(org.K.Post("/api/products", new { name = "Kept to ourselves", purchasePrice = 10, uomCode = "PCS" }), "private product");
        await org.K.Ok(org.K.Put($"{Mine}/settings", new { shareSuggestions = true }), "share");
        await org.K.Ok(org.K.Post("/api/products", new { name = "Standing Desk Electric", purchasePrice = 900, sellingPrice = 1200, uomCode = "PCS" }), "shared product");

        var pending = (await _root.Ok(_root.Get($"{Admin}/suggestions?status=Pending"), "inbox")).A("data");
        pending.Select(s => s.S("productName")).Should().Contain("Standing Desk Electric").And.NotContain("Kept to ourselves");
        var suggestion = pending.Single(s => s.S("productName") == "Standing Desk Electric");
        suggestion.S("industryCode").Should().Be("TRADING", "a product without its own industry is suggested under the organization's");

        var added = await _root.Ok(_root.Post($"{Admin}/suggestions/{suggestion.I("id")}/approve", new { catalogCategoryId = furniture.I("id") }), "approve");
        added.S("name").Should().Be("Standing Desk Electric");

        var offered = (await other.K.Ok(other.K.Get($"{Mine}/categories/{furniture.I("id")}/products"), "other preview")).Items()
            .Single(p => p.S("name") == "Standing Desk Electric");
        offered.Has("sourceTenantName").Should().BeFalse("a tenant never learns who else uses a product");
        offered.Has("importCount").Should().BeFalse();

        // ── Removing it from the catalog leaves copies alone ────────────────
        await _root.Ok(_root.Delete($"{Admin}/products/{chosen[0]}"), "remove from catalog");
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.Products WHERE OrganizationId = @o AND IsCatalogImport = 1 AND IsActive = 1",
            ("@o", org.OrgId))).Should().Be(furnitureCount);
    }
}
