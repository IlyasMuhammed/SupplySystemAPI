using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Modules.Inventory.Repositories;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Inventory.Tests.ProductCatalog;

/// <summary>Pharmacy — the super admin's sync of catalog medicines into one organization.</summary>
public sealed class CatalogSyncTests : IClassFixture<CatalogDatabase>
{
    private readonly CatalogDatabase _database;

    public CatalogSyncTests(CatalogDatabase database) => _database = database;

    private InventorySqlServerHarness Sql => _database.Harness!;

    private CatalogService Admin() => new(Sql.NewContext(Guid.Empty, superAdmin: true));

    private static string Unique() => $"S{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private static MedicineDetails Medicine(string salt = "Paracetamol") => new()
    {
        GenericName = salt, Strength = "500 mg", DosageForm = "Oral Tablet", PackSize = "10's", DrapRegNo = "000123"
    };

    private async Task<(CatalogCategoryDto Category, List<CatalogProductDto> Products)> CatalogAsync(int products = 3)
    {
        var admin = Admin();
        var code = Unique();
        var category = await admin.CreateCategoryAsync(new() { IndustryCode = "PHARMACY", CategoryCode = code, CategoryName = $"Cat {code}" }, "admin");
        var made = new List<CatalogProductDto>();
        for (var i = 1; i <= products; i++)
            made.Add(await admin.CreateProductAsync(new()
            {
                CatalogCategoryId = category.Id, Name = $"{code} tablet {i}", DefaultUomCode = "PCS", Manufacturer = "Acme Labs",
                DefaultSalePrice = 10 * i, CurrencyCode = "PKR", Medicine = Medicine()
            }, "admin"));
        return (category, made);
    }

    private Task EditCatalogAsync(CatalogProductDto p, string? name = null, decimal? price = null, MedicineDetails? medicine = null) =>
        Admin().UpdateProductAsync(p.Id, new()
        {
            CatalogCategoryId = p.CatalogCategoryId, Code = p.Code, Name = name ?? p.Name, DefaultUomCode = p.DefaultUomCode,
            Manufacturer = p.Manufacturer, DefaultSalePrice = price ?? p.DefaultSalePrice, CurrencyCode = p.CurrencyCode, Medicine = medicine
        }, "admin");

    private InventoryService Inventory(InventoryDbContext db, Guid org) => new(
        new InventoryRepository(db, Mock.Of<IInventoryLedgerService>()), Mock.Of<IProductSearchIndexService>(),
        Mock.Of<IBackgroundJobClient>(), [], tenantContext: new StaticTenantContext { OrganizationId = org });

    private static ICustomerBalanceLookup Currency(string code)
    {
        var lookup = new Mock<ICustomerBalanceLookup>();
        lookup.Setup(l => l.GetBaseCurrencyCodeAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(code);
        return lookup.Object;
    }

    /// <summary>The services a job scope builds: each sees the organization the job is working as.</summary>
    private IServiceScopeFactory Scopes(string currency = "PKR", bool pharmacy = false)
    {
        var gate = new Mock<IModuleGate>();
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), ModuleCodes.Pharmacy, It.IsAny<CancellationToken>())).ReturnsAsync(pharmacy);
        var services = new ServiceCollection();
        services.AddScoped(_ => TenantOverrideScope.OrganizationId is { } org
            ? Sql.NewContext(org) : Sql.NewContext(Guid.Empty, superAdmin: true));
        services.AddScoped<IProductSearchIndexService>(p => new ProductSearchIndexService(p.GetRequiredService<InventoryDbContext>()));
        services.AddScoped<ITenantCatalogService>(p =>
        {
            var org = TenantOverrideScope.OrganizationId!.Value;
            var db = p.GetRequiredService<InventoryDbContext>();
            return new TenantCatalogService(db, new StaticTenantContext { OrganizationId = org }, Inventory(db, org),
                currency: Currency(currency), modules: gate.Object);
        });
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private CatalogTenantSyncService Service(Guid org, Mock<IBackgroundJobClient>? jobs = null)
    {
        var organizations = new Mock<IOrganizationDirectory>();
        organizations.Setup(o => o.GetOrganizationIdsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([org]);
        return new CatalogTenantSyncService(Sql.NewContext(Guid.Empty, superAdmin: true), (jobs ?? new()).Object, organizations.Object,
            currency: Currency("PKR"));
    }

    private async Task<CatalogSyncRunDto> SyncAsync(Guid org, int categoryId, string currency = "PKR", bool pharmacy = false)
    {
        var run = await Service(org).StartAsync(new() { OrganizationId = org, CatalogCategoryId = categoryId }, 1, "root@x.test");
        await new CatalogTenantSyncJob(Scopes(currency, pharmacy), NullLogger<CatalogTenantSyncJob>.Instance).RunAsync(run.Id);
        return await Service(org).RunAsync(run.Id);
    }

    private Task<List<Product>> CopiesAsync(Guid org) => Sql.NewContext(org).Products.AsNoTracking()
        .Include(p => p.Pharma).Include(p => p.Variants).Where(p => p.OrganizationId == org).OrderBy(p => p.Name).ToListAsync();

    [SqlServerFact]
    public async Task A_first_run_copies_everything_into_that_organization_only_and_a_second_changes_nothing()
    {
        var (category, _) = await CatalogAsync();
        var org = Guid.NewGuid();

        var preview = await Service(org).PreviewAsync(new() { OrganizationId = org, CatalogCategoryId = category.Id });
        preview.Should().Match<CatalogSyncPreview>(p => p.Total == 3 && p.New == 3 && p.PricesWillBeCopied);
        (await CopiesAsync(org)).Should().BeEmpty("a preview writes nothing");

        var run = await SyncAsync(org, category.Id);

        run.Should().Match<CatalogSyncRunDto>(r => r.Status == "Completed" && r.Created == 3 && r.Processed == 3, string.Join(" ", run.Messages));
        var copies = await CopiesAsync(org);
        copies.Should().HaveCount(3).And.OnlyContain(p => p.Brand == "Acme Labs" && p.Pharma!.OrganizationId == org
            && p.Pharma.MatchKey == "paracetamol=500mg|tablet");
        copies.Select(p => p.Variants.Single().SellingPrice).Should().Equal(10, 20, 30);
        (await Sql.NewContext(Guid.Empty, superAdmin: true).Products.CountAsync(p => p.CatalogProductId != null
            && p.Name.StartsWith(category.CategoryCode) && p.OrganizationId != org)).Should().Be(0);

        var again = await SyncAsync(org, category.Id);
        again.Should().Match<CatalogSyncRunDto>(r => r.Created == 0 && r.Updated == 0 && r.Unchanged == 3 && r.Skipped == 0);
        (await CopiesAsync(org)).Should().HaveCount(3);
    }

    [SqlServerFact]
    public async Task A_pharmacys_medicines_arrive_ready_for_the_till_and_for_batches()
    {
        var (category, _) = await CatalogAsync(1);
        var (pharmacy, other) = (Guid.NewGuid(), Guid.NewGuid());

        await SyncAsync(pharmacy, category.Id, pharmacy: true);
        await SyncAsync(other, category.Id);

        (await CopiesAsync(pharmacy)).Single().Should().Match<Product>(p => p.IsBatchTracked && p.Variants.Single().IsAvailableForPos);
        (await CopiesAsync(other)).Single().Should().Match<Product>(p => !p.IsBatchTracked && !p.Variants.Single().IsAvailableForPos);
    }

    [SqlServerFact]
    public async Task Catalog_changes_flow_in_but_the_organizations_own_edits_and_prices_stay()
    {
        var (category, products) = await CatalogAsync(2);
        var org = Guid.NewGuid();
        await SyncAsync(org, category.Id);

        var db = Sql.NewContext(org);
        var mine = await db.Products.Include(p => p.Pharma).Include(p => p.Variants)
            .Where(p => p.OrganizationId == org).OrderBy(p => p.Name).ToListAsync();
        mine[0].Name = "My own name";
        mine[0].Variants.Single().SellingPrice = 99;
        mine[0].ReorderPoint = 7;
        await db.SaveChangesAsync();

        foreach (var p in products) await EditCatalogAsync(p, name: p.Name + " (new)", price: 500, medicine: Medicine("Ibuprofen"));

        var preview = await Service(org).PreviewAsync(new() { OrganizationId = org, CatalogCategoryId = category.Id });
        preview.Should().Match<CatalogSyncPreview>(p => p.Update == 2 && p.KeptOwnEdits == 1 && p.PriceChanges == 2 && p.New == 0);

        var run = await SyncAsync(org, category.Id);

        run.Updated.Should().Be(2);
        var after = await CopiesAsync(org);
        var edited = after.Single(p => p.Name == "My own name");
        edited.Pharma!.GenericName.Should().Be("Ibuprofen");
        edited.Pharma.MatchKey.Should().Be("ibuprofen=500mg|tablet");
        edited.Variants.Single().SellingPrice.Should().Be(99);
        edited.ReorderPoint.Should().Be(7);
        var other = after.Single(p => p.Id != edited.Id);
        other.Name.Should().EndWith("(new)");
        other.Variants.Single().SellingPrice.Should().Be(20, "a sync never writes a price on an existing copy");
        (await Service(org).PreviewAsync(new() { OrganizationId = org, CatalogCategoryId = category.Id }))
            .PriceChanges.Should().Be(2, "the change stays listed for review");
    }

    [SqlServerFact]
    public async Task A_copy_from_before_syncing_only_has_its_blanks_filled()
    {
        var (category, products) = await CatalogAsync(1);
        var org = Guid.NewGuid();
        await SyncAsync(org, category.Id);
        var db = Sql.NewContext(org);
        var link = await db.CatalogProductImports.SingleAsync(i => i.OrganizationId == org);
        link.SyncedValues = null;
        var copy = await db.Products.Include(p => p.Pharma).SingleAsync(p => p.OrganizationId == org);
        copy.Brand = "Their brand";
        copy.Pharma = null;
        await db.SaveChangesAsync();

        await SyncAsync(org, category.Id);

        var after = (await CopiesAsync(org)).Single();
        after.Brand.Should().Be("Their brand");
        after.Pharma!.GenericName.Should().Be("Paracetamol");
    }

    [SqlServerFact]
    public async Task A_name_in_use_and_a_removed_copy_are_left_alone()
    {
        var (category, products) = await CatalogAsync(2);
        var org = Guid.NewGuid();
        var db = Sql.NewContext(org);
        await Inventory(db, org).CreateProductAsync(new() { Name = products[0].Name, UomCode = "PCS", PurchasePrice = 1 }, 1);

        var run = await SyncAsync(org, category.Id);
        run.Should().Match<CatalogSyncRunDto>(r => r.Created == 1 && r.Skipped == 1);
        run.Messages.Should().ContainSingle(m => m.Contains("already has a product with this name"));

        var copy = await db.Products.SingleAsync(p => p.OrganizationId == org && p.CatalogProductId != null);
        copy.IsActive = false;
        await db.SaveChangesAsync();
        (await SyncAsync(org, category.Id)).Should().Match<CatalogSyncRunDto>(r => r.Created == 0 && r.Updated == 0 && r.Skipped == 2);
    }

    [SqlServerFact]
    public async Task One_run_at_a_time_and_only_for_an_active_organization()
    {
        var (category, _) = await CatalogAsync(1);
        var org = Guid.NewGuid();
        var jobs = new Mock<IBackgroundJobClient>();
        CatalogSyncRequest request = new() { OrganizationId = org, CatalogCategoryId = category.Id };

        await Service(org, jobs).StartAsync(request, 1, "root@x.test");
        var second = () => Service(org).StartAsync(request, 1, "root@x.test");
        await second.Should().ThrowAsync<ConflictException>().WithMessage("*already running*");
        jobs.Verify(j => j.Create(It.IsAny<Job>(), It.IsAny<IState>()), Times.Once);

        var stranger = () => Service(org).PreviewAsync(request with { OrganizationId = Guid.NewGuid() });
        await stranger.Should().ThrowAsync<BadRequestException>();
    }

    [Theory]
    [InlineData("Paracetamol", "500 mg", "Tablet", "paracetamol", "500MG", "Oral Tablets", true)]
    [InlineData("amlodipine + valsartan", "5 MG + 80 MG", "Oral Tablet", "Valsartan + Amlodipine", "80mg + 5mg", "Tablet", true)]
    [InlineData("amlodipine + valsartan", "5 MG + 80 MG", "Tablet", "amlodipine + valsartan", "80 MG + 5 MG", "Tablet", false)]
    [InlineData("Paracetamol", "500 mg", "Tablet", "Paracetamol", "500 mg", "Injection", false)]
    [InlineData("Paracetamol", "500 mg", "Tablet", "Paracetamol", "250 mg", "Tablet", false)]
    [InlineData("Metformin", "500 mg", "Tablet", "Metformin", "500 mg", "Extended Release Oral Tablet", false)]
    public void Alternatives_need_the_same_salts_strengths_and_form(string saltA, string strengthA, string formA,
        string saltB, string strengthB, string formB, bool same)
    {
        var a = MedicineMatchKey.Of(saltA, strengthA, formA);
        var b = MedicineMatchKey.Of(saltB, strengthB, formB);
        a.Should().NotBeNull();
        (a == b).Should().Be(same);
    }

    [Theory]
    [InlineData(null, "500 mg", "Tablet")]
    [InlineData("Paracetamol", null, "Tablet")]
    [InlineData("Paracetamol", "500 mg", "Unknown")]
    [InlineData("a + b", "5 mg", "Tablet")]
    public void An_unsure_medicine_has_no_alternatives(string? salt, string? strength, string? form) =>
        MedicineMatchKey.Of(salt, strength, form).Should().BeNull();
}
