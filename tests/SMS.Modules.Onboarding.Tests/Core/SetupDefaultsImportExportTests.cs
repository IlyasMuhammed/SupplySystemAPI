using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Models;
using SMS.Modules.Onboarding.Services.Defaults;
using SMS.Shared.Exceptions;
using Xunit;
using static SMS.Modules.Onboarding.Tests.Core.CoreTestHost;

namespace SMS.Modules.Onboarding.Tests.Core;

/// <summary>
/// A51 P5 — industry codes are normalised to the Industries master's upper-case codes in code (never by collation), and the
/// Super Admin export / import: round trip, per-record result, invalid records never partially applied, dry run, size limit.
/// Uses the real embedded schemas (PRODUCT_CATEGORIES has no seeder, so the schema alone validates it).
/// </summary>
public sealed class SetupDefaultsImportExportTests
{
    private readonly CoreTestHost _host = new() { Catalog = new PackCatalog() };

    private const string Cats = """{ "categories": [ { "code": "A", "name": "Alpha" } ] }""";
    private const string CatsChanged = """{ "categories": [ { "code": "A", "name": "Alpha" }, { "code": "B", "name": "Beta" } ] }""";

    private static SetupDefaultsPackItem Item(string country, string industry, string payload, string? name = null, bool? active = null) =>
        new() { CountryCode = country, IndustryType = industry, DataCategory = "PRODUCT_CATEGORIES", DisplayName = name, IsActive = active, Payload = Json(payload) };

    private static SetupDefaultsPackFile Pack(params SetupDefaultsPackItem[] items) => new() { Defaults = [.. items] };

    // ── normalisation, both directions ──

    [Theory]
    [InlineData("Trading")]
    [InlineData("trading")]
    [InlineData("TRADING")]
    [InlineData(" Trading ")]
    public void The_key_is_normalised_to_the_masters_upper_case(string industry) =>
        SetupKey.Industry(industry).Should().Be("TRADING");

    [Fact]
    public void Global_and_empty_industries_normalise_to_GLOBAL() =>
        new[] { null, "", "  ", "global", "Global" }.Select(SetupKey.Industry).Should().OnlyContain(i => i == "GLOBAL");

    [Fact]
    public async Task A_row_created_with_any_case_is_stored_upper_case_and_found_by_any_case()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        var created = await svc.CreateAsync(new CreateSetupDefaultRequest
        {
            CountryCode = "pk", IndustryType = "Retail", DataCategory = "product_categories", DataPayload = Json(Cats)
        }, 1);

        created.IndustryType.Should().Be("RETAIL");
        db.SetupDefaults.AsNoTracking().Single().IndustryType.Should().Be("RETAIL", "stored upper-case");
        foreach (var asked in new[] { "RETAIL", "retail", "Retail" })
            (await svc.ResolveAsync("PK", asked, "PRODUCT_CATEGORIES"))!.Industry.Should().Be("RETAIL", asked);
        (await svc.ListAsync("PK", "rEtAiL", null, null)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_legacy_title_case_row_still_works_and_is_reported_in_the_masters_case()
    {
        // Rows written before A51 P5 (the built-in "PK_Trading" pack) hold "Trading"; nothing is rewritten.
        await _host.AddDefaultAsync("PK", "Trading", "PRODUCT_CATEGORIES", Cats);
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);

        foreach (var asked in new[] { "TRADING", "trading", "Trading" })
        {
            var hit = await svc.ResolveAsync("pk", asked, "product_categories");
            hit.Should().NotBeNull(asked);
            hit!.Industry.Should().Be("TRADING");
            hit.Row.IndustryType.Should().Be("Trading", "the stored value is untouched (no data loss, no backfill)");
        }
        (await svc.ListAsync(null, "TRADING", null, null)).Should().ContainSingle().Which.IndustryType.Should().Be("TRADING");
        (await svc.ExportAsync(null, null, null)).Defaults.Single().IndustryType.Should().Be("TRADING");
    }

    [Fact]
    public async Task Importing_the_master_case_updates_the_legacy_row_instead_of_adding_a_second_one()
    {
        await _host.AddDefaultAsync("PK", "Trading", "PRODUCT_CATEGORIES", Cats);
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);

        var result = await svc.ImportAsync(Pack(Item("PK", "TRADING", CatsChanged)), dryRun: false, SetupImportModes.Upsert, 1);

        result.Updated.Should().Be(1);
        result.Created.Should().Be(0);
        (await db.SetupDefaults.AsNoTracking().ToListAsync()).Should().ContainSingle().Which.Version.Should().Be(2);
    }

    [Fact]
    public void Pack_folders_are_normalised_by_the_catalog_so_the_built_in_trading_pack_is_TRADING()
    {
        var packs = new PackCatalog().Packs;
        packs.Should().Contain(p => p.CountryCode == "PK" && p.IndustryType == "TRADING" && p.DataCategory == "COA");
        packs.Should().Contain(p => p.CountryCode == "PK" && p.IndustryType == "MANUFACTURING" && p.DataCategory == "COA");
        packs.Select(p => p.IndustryType).Should().OnlyContain(i => i == i.ToUpperInvariant());
    }

    [Fact]
    public async Task The_pack_seeder_does_not_add_a_second_row_for_an_existing_legacy_one()
    {
        await _host.AddDefaultAsync("PK", "Trading", "COA", "{}", systemPack: true);
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var catalog = new PackCatalog();
        var seeder = new SetupPackSeeder(db, catalog, new SetupPayloadValidator(catalog, []));

        await seeder.SeedAsync();
        (await seeder.SeedAsync()).Should().Be(0, "a second run adds nothing");

        (await db.SetupDefaults.AsNoTracking().CountAsync(r => r.CountryCode == "PK" && r.DataCategory == "COA" && r.IndustryType.ToUpper() == "TRADING"))
            .Should().Be(1, "the legacy 'Trading' row counts as the pack's key");
    }

    // ── import / export ──

    [Fact]
    public async Task Export_then_import_into_an_empty_store_round_trips_every_field()
    {
        await using (var db = _host.Db(Guid.Empty, superAdmin: true))
        {
            var svc = _host.Defaults(db);
            await svc.CreateAsync(new CreateSetupDefaultRequest { CountryCode = "PK", IndustryType = "RETAIL", DataCategory = "PRODUCT_CATEGORIES", DisplayName = "Retail cats", Notes = "n1", DataPayload = Json(Cats) }, 1);
            await svc.CreateAsync(new CreateSetupDefaultRequest { CountryCode = "GLOBAL", IndustryType = "GLOBAL", DataCategory = "PRODUCT_CATEGORIES", IsActive = false, DataPayload = Json(CatsChanged) }, 1);
        }
        SetupDefaultsPackFile exported;
        await using (var db = _host.Db(Guid.Empty, superAdmin: true)) exported = await _host.Defaults(db).ExportAsync(null, null, null);
        exported.Defaults.Should().HaveCount(2);
        exported.Defaults.Should().Contain(d => d.CountryCode == "PK" && d.IndustryType == "RETAIL" && d.DisplayName == "Retail cats" && d.Notes == "n1" && d.IsActive == true && d.Version == 1);
        exported.Defaults.Should().Contain(d => d.CountryCode == "GLOBAL" && d.IsActive == false);

        // Through the same JSON the controller writes and reads.
        var file = JsonSerializer.Serialize(exported, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var read = JsonSerializer.Deserialize<SetupDefaultsPackFile>(file, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var other = new CoreTestHost { Catalog = new PackCatalog() };
        await using (var db = other.Db(Guid.Empty, superAdmin: true))
        {
            var result = await other.Defaults(db).ImportAsync(read, dryRun: false, SetupImportModes.Upsert, 7);
            result.Created.Should().Be(2);
            result.Errors.Should().BeEmpty();
        }
        await using (var db = other.Db(Guid.Empty, superAdmin: true))
        {
            var rows = await db.SetupDefaults.AsNoTracking().ToListAsync();
            rows.Should().HaveCount(2);
            var retail = rows.Single(r => r.IndustryType == "RETAIL");
            (retail.DisplayName, retail.Notes, retail.IsActive, retail.CreatedBy).Should().Be(("Retail cats", "n1", true, 7));
            JsonCanonical.Write(retail.DataPayload).Should().Be(JsonCanonical.Write(Cats));
            rows.Single(r => r.CountryCode == "GLOBAL").IsActive.Should().BeFalse();
        }
        // The same file again: nothing changes.
        await using (var db = other.Db(Guid.Empty, superAdmin: true))
        {
            var again = await other.Defaults(db).ImportAsync(read, dryRun: false, SetupImportModes.Upsert, 7);
            (again.Created, again.Updated, again.Unchanged).Should().Be((0, 0, 2));
        }
    }

    [Fact]
    public async Task Updating_through_import_bumps_the_version_only_when_the_payload_changes()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        await svc.ImportAsync(Pack(Item("PK", "RETAIL", Cats)), false, SetupImportModes.Upsert, 1);

        var same = await svc.ImportAsync(Pack(Item("PK", "RETAIL", Cats, name: "Just a rename")), false, SetupImportModes.Upsert, 1);
        same.Items.Single().Action.Should().Be("Updated", "a display name change is an update");
        db.SetupDefaults.AsNoTracking().Single().Version.Should().Be(1, "the payload did not change");

        var changed = await svc.ImportAsync(Pack(Item("PK", "RETAIL", CatsChanged)), false, SetupImportModes.Upsert, 1);
        changed.Updated.Should().Be(1);
        db.SetupDefaults.AsNoTracking().Single().Version.Should().Be(2);

        var insertOnly = await svc.ImportAsync(Pack(Item("PK", "RETAIL", Cats)), false, SetupImportModes.InsertOnly, 1);
        (insertOnly.Updated, insertOnly.Unchanged).Should().Be((0, 1));
        db.SetupDefaults.AsNoTracking().Single().Version.Should().Be(2, "insert-only never updates");
    }

    [Fact]
    public async Task An_invalid_record_is_reported_by_index_and_nothing_at_all_is_applied()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        var pack = Pack(
            Item("PK", "RETAIL", Cats),
            Item("PK", "SERVICES", """{ "categories": [] }"""),                    // schema: minItems 1
            Item("ZZZ", "RETAIL", Cats),                                           // bad country
            new SetupDefaultsPackItem { CountryCode = "PK", IndustryType = "RETAIL", DataCategory = "NOPE", Payload = Json(Cats) },
            Item("PK", "RETAIL", CatsChanged));                                    // duplicate key in the file

        var result = await svc.ImportAsync(pack, dryRun: false, SetupImportModes.Upsert, 1);

        result.Errors.Select(e => e.Index).Should().Equal(1, 2, 3, 4);
        result.Invalid.Should().Be(4);
        result.Items.Select(i => i.Action).Should().Equal("Created", "Invalid", "Invalid", "Invalid", "Invalid");
        (await db.SetupDefaults.AsNoTracking().CountAsync()).Should().Be(0, "all or nothing: the valid record was not written either");
    }

    [Fact]
    public async Task Skip_invalid_writes_the_valid_records_whole_and_still_reports_the_invalid_ones()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);

        var result = await svc.ImportAsync(Pack(Item("PK", "RETAIL", Cats), Item("PK", "SERVICES", """{ "categories": 5 }""")),
            dryRun: false, SetupImportModes.Upsert, 1, skipInvalid: true);

        (result.Created, result.Invalid).Should().Be((1, 1));
        db.SetupDefaults.AsNoTracking().Single().IndustryType.Should().Be("RETAIL");
    }

    [Fact]
    public async Task A_dry_run_reports_what_would_happen_and_writes_nothing()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);
        await svc.ImportAsync(Pack(Item("PK", "RETAIL", Cats)), false, SetupImportModes.Upsert, 1);

        var dry = await svc.ImportAsync(Pack(Item("PK", "RETAIL", CatsChanged), Item("PK", "SERVICES", Cats)), dryRun: true, SetupImportModes.Upsert, 1);

        dry.DryRun.Should().BeTrue();
        (dry.Created, dry.Updated).Should().Be((1, 1));
        var rows = await db.SetupDefaults.AsNoTracking().ToListAsync();
        rows.Should().ContainSingle().Which.Version.Should().Be(1);
        JsonCanonical.Write(rows[0].DataPayload).Should().Be(JsonCanonical.Write(Cats));
    }

    [Fact]
    public async Task A_file_over_the_size_limit_or_with_an_unknown_format_is_refused()
    {
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var svc = _host.Defaults(db);

        var tooMany = Pack(Enumerable.Range(0, SetupDefaultsPackFormat.MaxItems + 1).Select(i => Item("PK", "I" + i, Cats)).ToArray());
        await svc.Invoking(s => s.ImportAsync(tooMany, false, SetupImportModes.Upsert, 1)).Should().ThrowAsync<BadRequestException>().WithMessage("*at most*");

        var wrong = Pack(Item("PK", "RETAIL", Cats));
        wrong.Format = "something-else";
        await svc.Invoking(s => s.ImportAsync(wrong, false, SetupImportModes.Upsert, 1)).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.ImportAsync(new SetupDefaultsPackFile(), false, SetupImportModes.Upsert, 1)).Should().ThrowAsync<BadRequestException>();
        (await db.SetupDefaults.AsNoTracking().CountAsync()).Should().Be(0);
    }
}
