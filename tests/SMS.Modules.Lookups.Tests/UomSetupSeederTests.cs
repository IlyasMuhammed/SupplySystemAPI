using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Lookups.Data;
using SMS.Modules.Lookups.Domain;
using SMS.Modules.Lookups.Onboarding;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Lookups.Tests;

// A50 D-16 / D-55 — the UOM category seeder.
public class UomSetupSeederTests
{
    private static readonly Guid UomType = Guid.NewGuid();

    private static (UomSetupSeeder Seeder, LookupsDbContext Db, Guid Org, string Name) New(
        string? dbName = null, Guid? org = null, ILookupReferenceChecker? checker = null)
    {
        dbName ??= Guid.NewGuid().ToString();
        var o = org ?? Guid.NewGuid();
        var tenant = new StaticTenantContext { OrganizationId = o };
        var db = new LookupsDbContext(new DbContextOptionsBuilder<LookupsDbContext>().UseInMemoryDatabase(dbName).Options, tenant);
        if (!db.LookupTypes.Any())
        {
            db.LookupTypes.Add(new LookupType { Id = UomType, Name = "Unit of measure", Slug = "uom", IsActive = true });
            db.LookupValues.Add(new LookupValue { Id = Guid.NewGuid(), TypeId = UomType, DisplayName = "Kilogram (KG)", IsGlobal = true, IsActive = true });
            db.LookupValues.Add(new LookupValue { Id = Guid.NewGuid(), TypeId = UomType, DisplayName = "Piece (PCS)", IsGlobal = true, IsActive = true });
            db.SaveChanges();
        }
        return (new UomSetupSeeder(db, tenant, checker is null ? [] : [checker]), db, o, dbName);
    }

    private static JsonElement P(string json) => JsonDocument.Parse(json).RootElement;

    private static readonly JsonElement Pack = P("""
        { "groups": [
            { "name": "Weight", "units": [ { "code": "KG", "name": "Kilogram", "isBase": true }, { "code": "G", "name": "Gram", "conversionFactor": 0.001 } ] },
            { "name": "Count",  "units": [ { "code": "PCS", "name": "Piece", "isBase": true }, { "code": "DOZ", "name": "Dozen", "conversionFactor": 12 } ] }
        ] }
        """);

    private static SetupSeedContext Ctx(IReadOnlyList<SeededRecordRef>? s = null) => new() { AlreadySeeded = s ?? [] };

    private static List<LookupValue> Own(LookupsDbContext db, Guid org) =>
        db.LookupValues.IgnoreQueryFilters().Where(v => !v.IsGlobal && v.OrganizationId == org).ToList();

    [Fact]
    public async Task Global_units_with_the_same_code_are_reused_and_the_rest_become_org_units()
    {
        var (seeder, db, org, _) = New();

        var result = await seeder.ApplyAsync(Pack, Ctx());

        result.Created.Should().Be(2);
        result.Seeded.Where(s => s.Reused).Select(s => s.NaturalKey).Should().BeEquivalentTo(["KG", "PCS"]);
        var own = Own(db, org);
        own.Select(v => v.DisplayName).Should().BeEquivalentTo(["Gram (G)", "Dozen (DOZ)"]);
        own.Single(v => v.DisplayName == "Gram (G)").Notes.Should().Be("Weight", "the group goes in the value's free field");
        db.LookupValues.IgnoreQueryFilters().Count(v => v.DisplayName.EndsWith("(KG)")).Should().Be(1);
    }

    [Fact]
    public async Task A_second_apply_is_a_no_op()
    {
        var (seeder, db, org, _) = New();
        var first = await seeder.ApplyAsync(Pack, Ctx());
        var second = await seeder.ApplyAsync(Pack, Ctx(first.Seeded));

        second.Created.Should().Be(0);
        Own(db, org).Should().HaveCount(2);
        second.Seeded.Select(s => s.NaturalKey).Should().BeEquivalentTo(first.Seeded.Select(s => s.NaturalKey));
    }

    [Fact]
    public async Task An_org_unit_that_already_exists_is_kept_as_custom()
    {
        var (seeder, db, org, _) = New();
        db.LookupValues.Add(new LookupValue { Id = Guid.NewGuid(), TypeId = UomType, DisplayName = "Grams (G)", IsGlobal = false, OrganizationId = org });
        db.SaveChanges();

        var result = await seeder.ApplyAsync(Pack, Ctx());

        Own(db, org).Count(v => v.DisplayName.EndsWith("(G)")).Should().Be(1);
        result.Seeded.Should().NotContain(s => s.NaturalKey == "G");
    }

    [Fact]
    public async Task Organizations_are_isolated()
    {
        var a = New();
        await a.Seeder.ApplyAsync(Pack, Ctx());
        var b = New(a.Name);
        var result = await b.Seeder.ApplyAsync(Pack, Ctx());

        result.Created.Should().Be(2, "org A's units are not org B's");
        Own(a.Db, a.Org).Should().HaveCount(2);
        Own(a.Db, b.Org).Should().HaveCount(2);
    }

    [Fact]
    public async Task Overwrite_restores_names_and_deactivates_seeded_units_the_pack_dropped()
    {
        var (seeder, db, org, _) = New();
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        Own(db, org).Single(v => v.DisplayName == "Gram (G)").DisplayName = "Gramme (G)";
        db.SaveChanges();
        (await seeder.GetStatusAsync(Ctx(applied.Seeded))).ModifiedKeys.Should().Equal("G");

        var smaller = P("""{ "groups": [ { "name": "Weight", "units": [ { "code": "G", "name": "Gram" } ] } ] }""");
        var reset = await seeder.ResetAsync(smaller, SetupResetMode.Overwrite, Ctx(applied.Seeded));

        var own = Own(db, org);
        own.Single(v => v.DisplayName.EndsWith("(G)")).DisplayName.Should().Be("Gram (G)");
        own.Single(v => v.DisplayName == "Dozen (DOZ)").IsActive.Should().BeFalse("reset never hard-deletes a unit");
        reset.RemovedKeys.Should().Contain("DOZ");
        db.LookupValues.IgnoreQueryFilters().Where(v => v.IsGlobal).Should().OnlyContain(v => v.IsActive, "global units are never touched");
    }

    [Fact]
    public async Task Full_reset_keeps_a_unit_another_module_reports_in_use()
    {
        var checker = new Mock<ILookupReferenceChecker>();
        var (seeder, db, org, _) = New(checker: checker.Object);
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        var dozen = Own(db, org).Single(v => v.DisplayName == "Dozen (DOZ)");
        checker.Setup(c => c.IsValueReferenced(dozen.Id)).Returns(true);

        (await seeder.CheckReferencesAsync(Ctx(applied.Seeded))).ReferencedKeys.Should().Equal("DOZ");
        var reset = await seeder.ResetAsync(P("""{ "groups": [] }"""), SetupResetMode.Full, Ctx(applied.Seeded));

        Own(db, org).Single(v => v.DisplayName == "Dozen (DOZ)").IsActive.Should().BeTrue();
        Own(db, org).Single(v => v.DisplayName == "Gram (G)").IsActive.Should().BeFalse();
        reset.Warnings.Should().Contain(w => w.StartsWith("DOZ"));
    }

    [Fact]
    public async Task Merge_after_a_full_reset_reactivates_the_seeded_unit_instead_of_duplicating_it()
    {
        var (seeder, db, org, _) = New();
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        var reset = await seeder.ResetAsync(Pack, SetupResetMode.Full, Ctx(applied.Seeded));

        Own(db, org).Should().HaveCount(2).And.OnlyContain(v => v.IsActive);
        reset.Seeded.Select(s => s.NaturalKey).Should().Contain(["G", "DOZ"]);
    }

    [Fact]
    public async Task Preview_and_validation()
    {
        var (seeder, _, _, _) = New();
        var preview = await seeder.PreviewAsync(Pack, Ctx());
        preview.InPayload.Should().Be(4);
        preview.AlreadyPresent.Should().Be(2);

        seeder.ValidatePayload(Pack).Should().BeEmpty();
        seeder.ValidatePayload(P("""{ "groups": [ { "name": "x", "units": [ { "code": "bad code!", "name": "" }, { "code": "A", "name": "A" }, { "code": "a", "name": "A" } ] } ] }"""))
            .Should().HaveCount(3);
        seeder.ValidatePayload(P("{}")).Should().ContainSingle();
    }
}
