using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Onboarding;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Inventory.Tests.Onboarding;

internal static class SetupBed
{
    public static (InventoryDbContext Db, Guid Org, string Name) New(string? name = null, Guid? org = null)
    {
        name ??= Guid.NewGuid().ToString();
        var o = org ?? Guid.NewGuid();
        var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(name).Options,
            new StaticTenantContext { OrganizationId = o });
        return (db, o, name);
    }

    public static JsonElement P(string json) => JsonDocument.Parse(json).RootElement;

    public static SetupSeedContext Ctx(IReadOnlyList<SeededRecordRef>? s = null, JsonElement? input = null) =>
        new() { AlreadySeeded = s ?? [], WizardInput = input };
}

// A50 D-17 / D-56 — PRODUCT_CATEGORIES.
public class CategorySetupSeederTests
{
    private static readonly JsonElement Pack = SetupBed.P("""
        { "categories": [
            { "code": "RAW", "name": "Raw Materials", "children": [
                { "code": "MET", "name": "Metals", "children": [ { "code": "STEEL", "name": "Steel" } ] } ] },
            { "code": "FG", "name": "Finished Goods" }
        ] }
        """);

    private static CategorySetupSeeder Seeder(InventoryDbContext db, Guid org) => new(db, new StaticTenantContext { OrganizationId = org });

    [Fact]
    public async Task Seeds_two_levels_flattening_deeper_ones_and_is_idempotent()
    {
        var (db, org, _) = SetupBed.New();
        var first = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx());

        first.Created.Should().Be(4);
        first.Seeded.Select(s => s.NaturalKey).Should().BeEquivalentTo(["RAW", "FG", "RAW/MET", "RAW/STEEL"]);
        first.Warnings.Should().Contain(w => w.Contains("R-2"));
        var raw = db.ProductCategories.Single(c => c.Code == "RAW");
        db.ProductSubCategories.Where(s => s.CategoryId == raw.Id).Select(s => s.Code).Should().BeEquivalentTo(["MET", "STEEL"]);

        var second = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx(first.Seeded));
        second.Created.Should().Be(0);
        db.ProductCategories.Count().Should().Be(2);
        db.ProductSubCategories.Count().Should().Be(2);
    }

    [Fact]
    public async Task An_existing_category_matched_by_name_is_kept_as_custom()
    {
        var (db, org, _) = SetupBed.New();
        db.ProductCategories.Add(new ProductCategory { OrganizationId = org, Code = "RM", Name = "Raw Materials" });
        db.SaveChanges();

        var result = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx());

        db.ProductCategories.Select(c => c.Code).Should().BeEquivalentTo(["RM", "FG"]);
        result.Seeded.Should().NotContain(s => s.NaturalKey == "RAW");
        result.Seeded.Should().Contain(s => s.NaturalKey == "RAW/MET", "sub-categories go under the matched category");
    }

    [Fact]
    public async Task Organizations_are_isolated()
    {
        var a = SetupBed.New();
        await Seeder(a.Db, a.Org).ApplyAsync(Pack, SetupBed.Ctx());
        var b = SetupBed.New(a.Name);
        var result = await Seeder(b.Db, b.Org).ApplyAsync(Pack, SetupBed.Ctx());

        result.Created.Should().Be(4);
        a.Db.ProductCategories.IgnoreQueryFilters().Count().Should().Be(4);
    }

    [Fact]
    public async Task Full_reset_keeps_rows_products_use_and_reports_them()
    {
        var (db, org, _) = SetupBed.New();
        var applied = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx());
        var fg = db.ProductCategories.Single(c => c.Code == "FG");
        db.Products.Add(new Product { OrganizationId = org, Sku = "X", Name = "X", Status = "ACTIVE", CategoryId = fg.Id });
        db.SaveChanges();

        (await Seeder(db, org).CheckReferencesAsync(SetupBed.Ctx(applied.Seeded))).ReferencedKeys.Should().Equal("FG");
        var reset = await Seeder(db, org).ResetAsync(SetupBed.P("""{ "categories": [] }"""), SetupResetMode.Full, SetupBed.Ctx(applied.Seeded));

        db.ProductCategories.Select(c => c.Code).Should().Equal("FG");
        db.ProductSubCategories.Should().BeEmpty();
        reset.RemovedKeys.Should().BeEquivalentTo(["RAW", "RAW/MET", "RAW/STEEL"]);
        reset.Warnings.Should().Contain(w => w.StartsWith("FG"));
    }

    [Fact]
    public async Task Overwrite_restores_a_renamed_seeded_category()
    {
        var (db, org, _) = SetupBed.New();
        var applied = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx());
        db.ProductCategories.Single(c => c.Code == "FG").Name = "Products";
        db.SaveChanges();
        (await Seeder(db, org).GetStatusAsync(SetupBed.Ctx(applied.Seeded))).ModifiedKeys.Should().Equal("FG");

        await Seeder(db, org).ResetAsync(Pack, SetupResetMode.Overwrite, SetupBed.Ctx(applied.Seeded));

        db.ProductCategories.Single(c => c.Code == "FG").Name.Should().Be("Finished Goods");
    }

    [Fact]
    public void Validation()
    {
        var (db, org, _) = SetupBed.New();
        Seeder(db, org).ValidatePayload(Pack).Should().BeEmpty();
        Seeder(db, org).ValidatePayload(SetupBed.P("""{ "categories": [ { "code": "", "name": "x" }, { "code": "A", "name": "" }, { "code": "B", "name": "B" }, { "code": "b", "name": "B2" } ] }"""))
            .Should().HaveCount(3);
    }
}

// A50 D-21 / D-56 — WAREHOUSE.
public class WarehouseSetupSeederTests
{
    private static readonly JsonElement Pack = SetupBed.P("""
        { "zoneTypes": [
            { "code": "RECEIVING", "name": "Receiving", "default": true },
            { "code": "STORAGE", "name": "Storage", "default": true },
            { "code": "QUALITY_HOLD", "name": "Quality Hold" } ],
          "defaultWarehouse": { "code": "WH-MAIN", "name": "Main Warehouse" } }
        """);

    private static WarehouseSetupSeeder Seeder(InventoryDbContext db, Guid org) => new(db, new StaticTenantContext { OrganizationId = org });

    [Fact]
    public async Task Without_wizard_input_the_default_warehouse_gets_the_default_zones_once()
    {
        var (db, org, _) = SetupBed.New();
        var first = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx());

        var wh = db.Warehouses.Single();
        wh.Code.Should().Be("WH-MAIN");
        db.Zones.Select(z => z.Code).Should().BeEquivalentTo(["RECEIVING", "STORAGE"]);
        first.Seeded.Select(s => s.NaturalKey).Should().BeEquivalentTo(["WH-MAIN", "WH-MAIN/RECEIVING", "WH-MAIN/STORAGE"]);

        var second = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx(first.Seeded));
        second.Created.Should().Be(0);
        db.Zones.Count().Should().Be(2);
    }

    [Fact]
    public async Task Wizard_warehouses_take_their_own_zones_and_unknown_zone_types_are_reported()
    {
        var (db, org, _) = SetupBed.New();
        var input = SetupBed.P("""{ "warehouses": [ { "code": "LHR", "name": "Lahore", "city": "Lahore", "zones": ["QUALITY_HOLD", "BOGUS"] } ] }""");

        var result = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx(input: input));

        db.Warehouses.Single().City.Should().Be("Lahore");
        db.Zones.Select(z => z.Code).Should().Equal("QUALITY_HOLD");
        result.Warnings.Should().Contain(w => w.Contains("BOGUS"));
    }

    [Fact]
    public async Task An_existing_warehouse_is_matched_by_code_and_not_changed()
    {
        var (db, org, _) = SetupBed.New();
        db.Warehouses.Add(new SMS.Modules.Inventory.Domain.Warehouse { OrganizationId = org, Code = "WH-MAIN", Name = "Our main" });
        db.SaveChanges();

        var result = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx());

        db.Warehouses.Single().Name.Should().Be("Our main");
        db.Zones.Should().BeEmpty("default zones are not pushed into a warehouse the organization already had");
        result.Seeded.Should().BeEmpty();
    }

    [Fact]
    public async Task Full_reset_deactivates_the_warehouse_and_keeps_a_zone_with_bins()
    {
        var (db, org, _) = SetupBed.New();
        var applied = await Seeder(db, org).ApplyAsync(Pack, SetupBed.Ctx());
        var storage = db.Zones.Single(z => z.Code == "STORAGE");
        db.Bins.Add(new Bin { OrganizationId = org, ZoneId = storage.Id, Code = "B1" });
        db.SaveChanges();

        (await Seeder(db, org).CheckReferencesAsync(SetupBed.Ctx(applied.Seeded))).ReferencedKeys.Should().Equal("WH-MAIN/STORAGE");
        var empty = SetupBed.P("""{ "zoneTypes": [] }""");
        var reset = await Seeder(db, org).ResetAsync(empty, SetupResetMode.Full, SetupBed.Ctx(applied.Seeded));

        db.Warehouses.Single().IsActive.Should().BeFalse("a warehouse is never deleted by a reset");
        db.Zones.Select(z => z.Code).Should().Equal("STORAGE");
        db.Zones.Single().IsActive.Should().BeFalse();
        reset.RemovedKeys.Should().Equal("WH-MAIN/RECEIVING");
    }

    [Fact]
    public async Task Organizations_are_isolated()
    {
        var a = SetupBed.New();
        await Seeder(a.Db, a.Org).ApplyAsync(Pack, SetupBed.Ctx());
        var b = SetupBed.New(a.Name);
        var result = await Seeder(b.Db, b.Org).ApplyAsync(Pack, SetupBed.Ctx());

        result.Created.Should().Be(3);
        a.Db.Warehouses.IgnoreQueryFilters().Count(w => w.Code == "WH-MAIN").Should().Be(2);
    }

    [Fact]
    public void Requires_inventory_and_validates()
    {
        var (db, org, _) = SetupBed.New();
        Seeder(db, org).RequiresModule.Should().Be(ModuleCodes.Inventory);
        Seeder(db, org).ValidatePayload(Pack).Should().BeEmpty();
        Seeder(db, org).ValidatePayload(SetupBed.P("{}")).Should().ContainSingle();
    }
}
