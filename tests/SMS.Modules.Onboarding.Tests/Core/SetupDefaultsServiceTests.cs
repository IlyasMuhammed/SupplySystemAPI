using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Models;
using SMS.Modules.Onboarding.Services.Defaults;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;
using static SMS.Modules.Onboarding.Tests.Core.CoreTestHost;

namespace SMS.Modules.Onboarding.Tests.Core;

/// <summary>A50 tasks 010, 011, 038, 039 — the Super Admin store: fallback chain, unique key, versions, delete guard, import.</summary>
public sealed class SetupDefaultsServiceTests
{
    private readonly CoreTestHost _host = new();

    public SetupDefaultsServiceTests() => _host.AddSeeder(SetupCategories.Tax);

    private static SetupDefault Row(string c, string i, string cat = "TAX", bool active = true) =>
        new() { CountryCode = c, IndustryType = i, DataCategory = cat, IsActive = active, DataPayload = "{}" };

    // ── 010: fallback chain at each level ──

    [Theory]
    [InlineData("PK", "Trading", "PK", "TRADING")]       // 1. exact (industry normalised to the master's upper-case code, A51 P5)
    [InlineData("PK", "Manufacturing", "PK", "GLOBAL")]  // 2. country + GLOBAL
    [InlineData("AE", "Trading", "GLOBAL", "TRADING")]   // 3. GLOBAL + industry
    [InlineData("AE", "Manufacturing", "GLOBAL", "GLOBAL")] // 4. GLOBAL + GLOBAL
    public void Fallback_chain_picks_the_most_specific_level(string country, string industry, string expectCountry, string expectIndustry)
    {
        var rows = new[] { Row("PK", "Trading"), Row("PK", "GLOBAL"), Row("GLOBAL", "Trading"), Row("GLOBAL", "GLOBAL") };
        var hit = SetupDefaultsService.Pick(rows, country, industry, "TAX");
        hit.Should().NotBeNull();
        (hit!.Country, hit.Industry).Should().Be((expectCountry, expectIndustry));
    }

    [Fact]
    public void Fallback_skips_inactive_rows_other_categories_and_returns_null_when_nothing_matches()
    {
        var rows = new[] { Row("PK", "Trading", active: false), Row("PK", "GLOBAL", "COA"), Row("GLOBAL", "GLOBAL") };
        SetupDefaultsService.Pick(rows, "PK", "Trading", "TAX")!.Country.Should().Be("GLOBAL");
        SetupDefaultsService.Pick(rows, "PK", "Trading", "UOM").Should().BeNull();
        SetupDefaultsService.Pick(rows, "pk", "trading", "tax")!.Country.Should().Be("GLOBAL", "the inactive exact row is still ignored, case-insensitively");
    }

    [Fact]
    public async Task ResolveAsync_reads_the_store_through_the_chain()
    {
        await _host.AddDefaultAsync("PK", "GLOBAL", "TAX", Items("A"));
        await _host.AddDefaultAsync("GLOBAL", "GLOBAL", "TAX", Items("B"));
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);

        (await svc.ResolveAsync("PK", "Trading", "TAX"))!.Country.Should().Be("PK");
        (await svc.ResolveAsync("SA", "Trading", "TAX"))!.Country.Should().Be("GLOBAL");
        (await svc.ResolveAllAsync("SA", null))["TAX"]!.Industry.Should().Be("GLOBAL");
    }

    // ── 011: unique key ──

    [Fact]
    public async Task Creating_a_duplicate_country_industry_category_is_refused()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        var request = new CreateSetupDefaultRequest { CountryCode = "AE", IndustryType = "Trading", DataCategory = "TAX", DataPayload = Json(Items("VAT5")) };

        var created = await svc.CreateAsync(request, 1);
        created.Version.Should().Be(1);
        created.RecordCount.Should().Be(1);

        var again = () => svc.CreateAsync(new CreateSetupDefaultRequest { CountryCode = "ae", IndustryType = "trading", DataCategory = "tax", DataPayload = Json(Items("X")) }, 1);
        await again.Should().ThrowAsync<ConflictException>();
        (await db.SetupDefaults.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Create_validates_key_and_payload()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        var bad = () => svc.CreateAsync(new CreateSetupDefaultRequest { CountryCode = "PAK", IndustryType = "Trad ing", DataCategory = "NOPE", DataPayload = Json("{}") }, 1);
        (await bad.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Contain("ISO alpha-2").And.Contain("Industry").And.Contain("Unknown data category");

        var badPayload = () => svc.CreateAsync(new CreateSetupDefaultRequest { CountryCode = "PK", IndustryType = "Trading", DataCategory = "TAX", DataPayload = Json("{}") }, 1);
        (await badPayload.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Contain("items is required");
    }

    // ── 038: version increment + delete guard ──

    [Fact]
    public async Task Version_increments_only_when_the_payload_really_changes()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        var row = await svc.CreateAsync(new CreateSetupDefaultRequest { CountryCode = "PK", IndustryType = "Trading", DataCategory = "TAX", DataPayload = Json("""{"items":[{"code":"A","name":"x"}],"b":1}""") }, 1);

        // Same content, other key order and whitespace: no new version.
        var same = await svc.UpdateAsync(row.Uuid, new UpdateSetupDefaultRequest { DataPayload = Json("""{ "b" : 1.0, "items":[ {"name":"x","code":"A"} ] }"""), Notes = "n" }, 1);
        same.Version.Should().Be(1);
        same.Notes.Should().Be("n");

        var changed = await svc.UpdateAsync(row.Uuid, new UpdateSetupDefaultRequest { DataPayload = Json(Items("A", "B")) }, 2);
        changed.Version.Should().Be(2);
        changed.RecordCount.Should().Be(2);

        var noPayload = await svc.UpdateAsync(row.Uuid, new UpdateSetupDefaultRequest { DisplayName = "Renamed" }, 2);
        noPayload.Version.Should().Be(2);
        noPayload.DisplayName.Should().Be("Renamed");
    }

    [Fact]
    public async Task Delete_is_refused_once_an_organization_applied_it_and_for_built_in_packs()
    {
        var applied = await _host.AddDefaultAsync("PK", "Trading", "TAX", Items("A"));
        var pack = await _host.AddDefaultAsync("AE", "Trading", "TAX", Items("A"), systemPack: true);
        var free = await _host.AddDefaultAsync("SA", "Trading", "TAX", Items("A"));
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        db.TenantSetupLogs.Add(new TenantSetupLog { OrganizationId = Guid.NewGuid(), DataCategory = "TAX", SetupDefaultId = applied.Id, DefaultsVersion = 1, Action = SetupLogActions.Seed });
        await db.SaveChangesAsync();
        var svc = _host.Defaults(db);

        await FluentActions.Invoking(() => svc.DeleteAsync(applied.Uuid)).Should().ThrowAsync<ConflictException>().WithMessage("*deactivate*");
        await FluentActions.Invoking(() => svc.DeleteAsync(pack.Uuid)).Should().ThrowAsync<ConflictException>().WithMessage("*built-in pack*");
        await svc.DeleteAsync(free.Uuid);

        (await db.SetupDefaults.Select(r => r.Uuid).ToListAsync()).Should().BeEquivalentTo([applied.Uuid, pack.Uuid]);
        (await svc.GetAsync(applied.Uuid)).AppliedCount.Should().Be(1);
        (await svc.SetActiveAsync(applied.Uuid, false, 1)).IsActive.Should().BeFalse();
    }

    // ── 039: import validates (all or nothing) ──

    [Fact]
    public async Task Import_is_all_or_nothing_and_upserts_with_version_bump()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        SetupDefaultsPackItem Item(string c, string payload) => new() { CountryCode = c, IndustryType = "Trading", DataCategory = "TAX", Payload = Json(payload) };

        var bad = await svc.ImportAsync(new SetupDefaultsPackFile { Defaults = [Item("PK", Items("A")), Item("AE", "{}")] }, false, SetupImportModes.Upsert, 1);
        bad.Errors.Should().ContainSingle(e => e.Index == 1 && e.Key == "AE/TRADING/TAX");
        (await db.SetupDefaults.CountAsync()).Should().Be(0, "one invalid item means nothing is written");

        var dry = await svc.ImportAsync(new SetupDefaultsPackFile { Defaults = [Item("PK", Items("A"))] }, true, SetupImportModes.Upsert, 1);
        dry.Created.Should().Be(1);
        (await db.SetupDefaults.CountAsync()).Should().Be(0, "a dry run saves nothing");

        var first = await svc.ImportAsync(new SetupDefaultsPackFile { Defaults = [Item("PK", Items("A")), Item("AE", Items("B"))] }, false, SetupImportModes.Upsert, 1);
        (first.Created, first.Updated).Should().Be((2, 0));

        var second = await svc.ImportAsync(new SetupDefaultsPackFile { Defaults = [Item("PK", Items("A", "C")), Item("AE", Items("B"))] }, false, SetupImportModes.Upsert, 1);
        (second.Created, second.Updated, second.Unchanged).Should().Be((0, 1, 1));
        (await db.SetupDefaults.AsNoTracking().SingleAsync(r => r.CountryCode == "PK")).Version.Should().Be(2);

        var insertOnly = await svc.ImportAsync(new SetupDefaultsPackFile { Defaults = [Item("PK", Items("Z"))] }, false, SetupImportModes.InsertOnly, 1);
        insertOnly.Unchanged.Should().Be(1);
        (await db.SetupDefaults.AsNoTracking().SingleAsync(r => r.CountryCode == "PK")).Version.Should().Be(2);

        var dup = await svc.ImportAsync(new SetupDefaultsPackFile { Defaults = [Item("SA", Items("A")), Item("sa", Items("B"))] }, false, SetupImportModes.Upsert, 1);
        dup.Errors.Should().ContainSingle().Which.Errors.Should().Contain(e => e.Contains("more than once"));
    }

    [Fact]
    public async Task Export_round_trips_through_import()
    {
        await _host.AddDefaultAsync("PK", "Trading", "TAX", Items("A", "B"));
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        var pack = await svc.ExportAsync(null, null, null);
        pack.Format.Should().Be(SetupDefaultsPackFormat.Name);
        pack.Defaults.Should().ContainSingle().Which.Version.Should().Be(1);

        var json = JsonSerializer.Serialize(pack, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var back = JsonSerializer.Deserialize<SetupDefaultsPackFile>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var result = await svc.ImportAsync(back, false, SetupImportModes.Upsert, 1);
        result.Unchanged.Should().Be(1);
    }

    // ── pack seeder (D-4, BR-50-015) ──

    [Fact]
    public async Task Pack_seeder_inserts_missing_keys_only_and_never_updates()
    {
        _host.Catalog = new PackCatalog([
            new PackFile("PK", "Trading", "TAX", Items("A")),
            new PackFile("GLOBAL", "GLOBAL", "TAX", Items("N")),
            new PackFile("PK", "Trading", "UNKNOWN", Items("A")),
            new PackFile("AE", "Trading", "TAX", "{}")
        ]);
        var edited = await _host.AddDefaultAsync("PK", "Trading", "TAX", Items("EDITED"));
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var seeder = new SetupPackSeeder(db, _host.Catalog, _host.Validator());

        (await seeder.SeedAsync()).Should().Be(1, "only GLOBAL/GLOBAL is missing and valid");
        (await seeder.SeedAsync()).Should().Be(0);
        var rows = await db.SetupDefaults.AsNoTracking().ToListAsync();
        rows.Should().HaveCount(2);
        rows.Single(r => r.Id == edited.Id).DataPayload.Should().Contain("EDITED");
        rows.Single(r => r.CountryCode == "GLOBAL").IsSystemPack.Should().BeTrue();
    }

    [Fact]
    public void Schema_subset_checks_types_required_refs_and_ranges()
    {
        var schema = Json("""
        { "type":"object", "required":["items"], "additionalProperties": false,
          "properties": { "items": { "type":"array", "minItems":1, "items": { "$ref":"#/$defs/item" } }, "notes": { "type":"string" } },
          "$defs": { "item": { "type":"object", "required":["code","rate"],
             "properties": { "code": { "type":"string", "pattern":"^[A-Z0-9_]+$", "maxLength": 5 }, "rate": { "type":"number", "minimum":0, "exclusiveMaximum":100 },
                             "usage": { "enum": ["SALES","PURCHASE"] } } } } }
        """);
        JsonSchemaLite.Validate(schema, Json("""{"items":[{"code":"GST18","rate":18,"usage":"SALES"}]}""")).Should().BeEmpty();
        var errors = JsonSchemaLite.Validate(schema, Json("""{"items":[{"code":"gst-18x","rate":100,"usage":"X"},{"rate":"a"}],"extra":1}"""));
        errors.Should().Contain(e => e.Contains("does not match"))
            .And.Contain(e => e.Contains("at most 5"))
            .And.Contain(e => e.Contains("must be < 100"))
            .And.Contain(e => e.Contains("must be one of"))
            .And.Contain(e => e.Contains("'code' is required"))
            .And.Contain(e => e.Contains("expected number"))
            .And.Contain(e => e.Contains("'extra' is not allowed"));
    }
}
