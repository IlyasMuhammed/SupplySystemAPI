using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Hrm.Domain;
using SMS.Modules.Hrm.Onboarding;
using SMS.Modules.Hrm.Services;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Hrm.Tests;

/// <summary>
/// A50 D-30 / D-90 (task 058) — the HRM category: leave types, salary components and tax slabs as an ISetupCategorySeeder.
/// The PK pack is the HRM module's own first-use seed written down, and nothing here ever verifies statutory data (A49 G-21).
/// </summary>
public sealed class A50HrmSetupSeederTests
{
    private static readonly JsonElement Pack = LoadPack();

    private static JsonElement LoadPack()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "src", "SMS.Modules.Onboarding", "Packs", "PK_GLOBAL", "HRM.json");
            if (File.Exists(file)) return JsonDocument.Parse(File.ReadAllText(file)).RootElement.Clone();
        }
        // --artifacts-path builds live outside the tree: fall back to this source file's location.
        var here = Path.GetDirectoryName(SourceFile())!;
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(here, "..", "..", "src", "SMS.Modules.Onboarding", "Packs", "PK_GLOBAL", "HRM.json"))).RootElement.Clone();
    }

    private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    private static SetupSeedContext Ctx(IReadOnlyList<SeededRecordRef>? seeded = null) => new() { AlreadySeeded = seeded ?? [], UserId = 5 };

    private static HrmSetupSeeder SeederOf(HrmHarness h) => new(h.Db, new StaticTenantContext { OrganizationId = h.Org });

    // ── the pack is HRM's own seed ──────────────────────────────────────────────

    [Fact]
    public void The_pk_pack_says_what_HrmSeedData_seeds()
    {
        var org = Guid.NewGuid();
        var leaves = HrmSetupSeeder.Leaves(Pack);
        var seed = HrmSeedData.LeaveTypes(org);
        leaves.Select(l => l.Code).Should().Equal(seed.Select(s => s.Code));
        foreach (var (spec, row) in leaves.Zip(seed))
        {
            var policy = row.Policies.Single();
            (spec.Name, spec.IsPaid, spec.Cap, spec.AttachAfter, spec.Gender, spec.Days, spec.Accrual, spec.From)
                .Should().Be((row.Name, row.IsPaid, row.CarryForwardCap, row.AttachmentAfterDays, row.GenderRestriction, policy.Entitlement, policy.AccrualMethod, policy.EffectiveFrom), spec.Code);
        }

        var components = HrmSetupSeeder.Components(Pack);
        var seedComponents = HrmSeedData.Components(org);
        components.Select(c => c.Code).Should().Equal(seedComponents.Select(c => c.Code));
        foreach (var (spec, row) in components.Zip(seedComponents))
            (spec.Name, spec.Type, spec.Taxable, spec.InGross, spec.Calc, spec.Posting, spec.Expense, spec.Formula, spec.Sort)
                .Should().Be((row.Name, row.Type, row.IsTaxable, row.InGross, row.CalcMethod, row.PostingRole, row.ExpenseRole, row.Formula, row.SortOrder), spec.Code);

        var tax = HrmSetupSeeder.Taxes(Pack).Single();
        var seedTax = HrmSeedData.TaxTables(org).Single();
        (tax.Code, tax.Name, tax.Country, tax.From, tax.To, tax.Note).Should().Be((seedTax.Code, seedTax.Name, seedTax.CountryCode, seedTax.EffectiveFrom, seedTax.EffectiveTo, seedTax.SourceNote));
        tax.Slabs.Select(s => (s.From, s.To, s.Fixed, s.Rate)).Should().Equal(seedTax.Slabs.OrderBy(s => s.FromAmount).Select(s => (s.FromAmount, s.ToAmount, s.FixedAmount, s.RatePercent)));
    }

    [Fact]
    public void The_pack_is_valid_unverified_and_says_so()
    {
        var seeder = SeederOf(new HrmHarness());
        seeder.ValidatePayload(Pack).Should().BeEmpty();
        Pack.GetProperty("verified").GetBoolean().Should().BeFalse();
        seeder.Category.Should().Be(SetupCategories.Hrm);
        seeder.RequiresModule.Should().Be(ModuleCodes.Hrm);
    }

    // ── apply ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Apply_creates_the_rows_idempotently_and_never_verifies_anything()
    {
        var h = new HrmHarness();
        var seeder = SeederOf(h);

        var first = await seeder.ApplyAsync(Pack, Ctx());
        first.Created.Should().Be(26);
        first.Seeded.Should().HaveCount(26).And.OnlyContain(s => s.NaturalKey.Contains('/'));
        first.Warnings.Should().Contain(w => w.Contains("UNVERIFIED"));
        (await h.Db.LeaveTypes.IgnoreQueryFilters().CountAsync()).Should().Be(6);
        (await h.Db.SalaryComponents.IgnoreQueryFilters().CountAsync()).Should().Be(19);
        var table = await h.Db.TaxSlabTables.IgnoreQueryFilters().Include(t => t.Slabs).SingleAsync();
        table.IsVerified.Should().BeFalse();
        (table.VerifiedBy, table.VerifiedAt).Should().Be(((int?)null, (DateTime?)null));
        table.Slabs.Should().HaveCount(6);
        (await h.Db.LeaveTypes.IgnoreQueryFilters().Include(l => l.Policies).SingleAsync(l => l.Code == "ANNUAL")).Policies.Single().Entitlement.Should().Be(14m);
        (await h.Db.SalaryComponents.IgnoreQueryFilters().SingleAsync(c => c.Code == "ITAX")).Formula.Should().Be("SLAB(TAXABLE_INCOME)");

        var again = await seeder.ApplyAsync(Pack, Ctx(first.Seeded));
        again.Created.Should().Be(0);
        again.Skipped.Should().Be(26);
        (await h.Db.LeaveTypes.IgnoreQueryFilters().CountAsync()).Should().Be(6);
    }

    [Fact]
    public async Task A_payload_that_claims_verified_is_refused_and_the_seeder_never_writes_verification()
    {
        var seeder = SeederOf(new HrmHarness());
        var lie = J("""{ "verified": true, "taxSlabTables": [ { "code": "T", "name": "T", "effectiveFrom": "2026-07-01", "slabs": [ { "from": 0, "to": null, "fixedAmount": 0, "ratePercent": 0 } ] } ] }""");
        seeder.ValidatePayload(lie).Should().ContainSingle(e => e.StartsWith("verified"));
        seeder.ValidatePayload(J("""{ "leaveTypes": [ { "code": "A", "name": "A", "entitlementDays": 1, "isPaid": true } ] }""")).Should().ContainSingle(e => e.StartsWith("verified"));

        // Even a payload that slipped past validation cannot create a verified table.
        var h = new HrmHarness();
        await SeederOf(h).ApplyAsync(lie, Ctx());
        (await h.Db.TaxSlabTables.IgnoreQueryFilters().SingleAsync()).IsVerified.Should().BeFalse();
    }

    [Fact]
    public async Task Rows_that_HRM_seeded_itself_on_first_use_are_adopted_not_duplicated()
    {
        var h = new HrmHarness();
        await h.Seeder.EnsureAsync(h.Org);

        var result = await SeederOf(h).ApplyAsync(Pack, Ctx());

        result.Created.Should().Be(0, "every row already exists with the pack's values");
        result.Seeded.Should().HaveCount(26, "they are recorded as seeded so a reset can find them");
        (await h.Db.LeaveTypes.IgnoreQueryFilters().CountAsync()).Should().Be(6);
        (await h.Db.TaxSlabTables.IgnoreQueryFilters().CountAsync()).Should().Be(1);
        (await SeederOf(h).GetStatusAsync(Ctx(result.Seeded))).ModifiedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task HRMs_own_seed_still_fills_the_gaps_after_the_wizard_ran()
    {
        var h = new HrmHarness();
        await SeederOf(h).ApplyAsync(Pack, Ctx());

        await h.Seeder.EnsureAsync(h.Org);

        (await h.Db.LeaveTypes.IgnoreQueryFilters().CountAsync()).Should().Be(6, "no duplicates by code");
        (await h.Db.SalaryComponents.IgnoreQueryFilters().CountAsync()).Should().Be(19);
        (await h.Db.SalaryStructures.IgnoreQueryFilters().CountAsync()).Should().Be(1, "the standard structure and the statutory rates come from HRM itself");
    }

    [Fact]
    public async Task An_organizations_own_row_with_a_pack_code_is_left_alone_and_is_not_claimed()
    {
        var h = new HrmHarness();
        h.Db.LeaveTypes.Add(new LeaveType { OrganizationId = h.Org, Code = "ANNUAL", Name = "Our own annual leave", IsPaid = true });
        await h.Db.SaveChangesAsync();

        var result = await SeederOf(h).ApplyAsync(Pack, Ctx());

        result.Seeded.Should().NotContain(s => s.NaturalKey == "LEAVE/ANNUAL");
        (await h.Db.LeaveTypes.IgnoreQueryFilters().SingleAsync(l => l.Code == "ANNUAL")).Name.Should().Be("Our own annual leave");
        (await h.Db.LeaveTypes.IgnoreQueryFilters().CountAsync()).Should().Be(6);
    }

    [Fact]
    public async Task Another_organizations_rows_are_never_touched()
    {
        var a = new HrmHarness();
        var b = new HrmHarness(dbName: a.DbName);
        await SeederOf(a).ApplyAsync(Pack, Ctx());

        (await SeederOf(b).PreviewAsync(Pack, Ctx())).AlreadyPresent.Should().Be(0);
        (await SeederOf(b).ResetAsync(Pack, SetupResetMode.Full, Ctx())).Removed.Should().Be(0);
        (await a.Db.LeaveTypes.IgnoreQueryFilters().CountAsync(l => l.OrganizationId == a.Org)).Should().Be(6);
    }

    // ── preview / status ────────────────────────────────────────────────────────

    [Fact]
    public async Task Preview_counts_the_payload_and_what_is_already_there()
    {
        var h = new HrmHarness();
        var seeder = SeederOf(h);
        var before = await seeder.PreviewAsync(Pack, Ctx());
        (before.InPayload, before.AlreadyPresent).Should().Be((26, 0));
        before.Warnings.Should().Contain(w => w.Contains("UNVERIFIED"));
        await seeder.ApplyAsync(Pack, Ctx());
        (await seeder.PreviewAsync(Pack, Ctx())).AlreadyPresent.Should().Be(26);
    }

    [Fact]
    public async Task Status_reports_modified_and_missing_rows()
    {
        var h = new HrmHarness();
        var seeder = SeederOf(h);
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        (await h.Db.SalaryComponents.IgnoreQueryFilters().SingleAsync(c => c.Code == "BASIC")).Name = "Renamed";
        h.Db.LeaveTypes.Remove(await h.Db.LeaveTypes.IgnoreQueryFilters().SingleAsync(l => l.Code == "CASUAL"));
        await h.Db.SaveChangesAsync();

        var status = await seeder.GetStatusAsync(Ctx(applied.Seeded));

        status.ModifiedKeys.Should().Equal("COMPONENT/BASIC");
        status.MissingKeys.Should().Equal("LEAVE/CASUAL");
        status.SeededCount.Should().Be(26);
    }

    // ── reset ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Merge_keeps_an_edited_row_and_overwrite_restores_it()
    {
        var h = new HrmHarness();
        var seeder = SeederOf(h);
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        (await h.Db.SalaryComponents.IgnoreQueryFilters().SingleAsync(c => c.Code == "BASIC")).Name = "Renamed";
        await h.Db.SaveChangesAsync();

        (await seeder.ResetAsync(Pack, SetupResetMode.Merge, Ctx(applied.Seeded))).Created.Should().Be(0);
        (await h.Db.SalaryComponents.IgnoreQueryFilters().SingleAsync(c => c.Code == "BASIC")).Name.Should().Be("Renamed");

        var overwrite = await seeder.ResetAsync(Pack, SetupResetMode.Overwrite, Ctx(applied.Seeded));
        overwrite.Created.Should().Be(26, "every seeded row is restored from the pack");
        (await h.Db.SalaryComponents.IgnoreQueryFilters().SingleAsync(c => c.Code == "BASIC")).Name.Should().Be("Basic salary");
        (await seeder.GetStatusAsync(Ctx(overwrite.Seeded))).ModifiedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Overwrite_removes_a_seeded_row_the_pack_no_longer_has()
    {
        var h = new HrmHarness();
        var seeder = SeederOf(h);
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        var smaller = J("""{ "verified": false, "leaveTypes": [ { "code": "ANNUAL", "name": "Annual Leave", "entitlementDays": 14, "isPaid": true, "carryForwardCap": 14, "accrualMethod": "Annual", "effectiveFrom": "2026-01-01" } ] }""");

        var result = await seeder.ResetAsync(smaller, SetupResetMode.Overwrite, Ctx(applied.Seeded));

        (await h.Db.LeaveTypes.IgnoreQueryFilters().CountAsync()).Should().Be(1);
        (await h.Db.SalaryComponents.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await h.Db.TaxSlabTables.IgnoreQueryFilters().CountAsync()).Should().Be(0, "the tax table was never verified");
        result.Removed.Should().Be(25);
    }

    [Fact]
    public async Task Full_keeps_what_is_in_use_and_a_table_a_person_verified()
    {
        var h = new HrmHarness();
        var seeder = SeederOf(h);
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        var sick = await h.Db.LeaveTypes.IgnoreQueryFilters().SingleAsync(l => l.Code == "SICK");
        var basic = await h.Db.SalaryComponents.IgnoreQueryFilters().SingleAsync(c => c.Code == "BASIC");
        var table = await h.Db.TaxSlabTables.IgnoreQueryFilters().SingleAsync();
        h.Db.LeaveLedgerEntries.Add(new LeaveLedgerEntry { OrganizationId = h.Org, EmployeeId = 1, LeaveTypeId = sick.Id, Delta = 10m, Date = new DateOnly(2026, 1, 1), Year = 2026 });
        h.Db.SalaryAssignmentLines.Add(new SalaryAssignmentLine { OrganizationId = h.Org, AssignmentId = 1, ComponentId = basic.Id, Amount = 1m });
        table.IsVerified = true;   // a person did this in HR; the seeder must leave it exactly so
        await h.Db.SaveChangesAsync();

        var references = await seeder.CheckReferencesAsync(Ctx(applied.Seeded));
        references.ReferencedKeys.Should().BeEquivalentTo("LEAVE/SICK", "COMPONENT/BASIC", "TAX/PK-SALARIED-2026");

        var full = await seeder.ResetAsync(Pack, SetupResetMode.Full, Ctx(applied.Seeded));

        full.Warnings.Should().Contain(w => w.StartsWith("LEAVE/SICK")).And.Contain(w => w.StartsWith("COMPONENT/BASIC")).And.Contain(w => w.StartsWith("TAX/"));
        (await h.Db.LeaveTypes.IgnoreQueryFilters().CountAsync()).Should().Be(6, "the rest were removed and re-created");
        (await h.Db.TaxSlabTables.IgnoreQueryFilters().Include(t => t.Slabs).SingleAsync()).Should().Match<TaxSlabTable>(t => t.IsVerified && t.Slabs.Count == 6);
    }

    [Fact]
    public async Task Overwrite_never_rewrites_or_unverifies_a_verified_table()
    {
        var h = new HrmHarness();
        var seeder = SeederOf(h);
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        var table = await h.Db.TaxSlabTables.IgnoreQueryFilters().Include(t => t.Slabs).SingleAsync();
        table.IsVerified = true;
        table.VerifiedBy = 77;
        table.Slabs.Single(s => s.FromAmount == 0m).RatePercent = 3m;   // the reviewer corrected a rate
        await h.Db.SaveChangesAsync();

        var result = await seeder.ResetAsync(Pack, SetupResetMode.Overwrite, Ctx(applied.Seeded));

        result.Warnings.Should().Contain(w => w.StartsWith("TAX/") && w.Contains("verified"));
        var after = await h.Db.TaxSlabTables.IgnoreQueryFilters().Include(t => t.Slabs).AsNoTracking().SingleAsync();
        (after.IsVerified, after.VerifiedBy).Should().Be((true, (int?)77));
        after.Slabs.Single(s => s.FromAmount == 0m).RatePercent.Should().Be(3m, "the reviewer's figure is not overwritten");

    }

    [Fact]
    public async Task Full_removes_the_default_structures_line_with_the_component_when_nobody_uses_it()
    {
        var h = new HrmHarness();
        await h.Seeder.EnsureAsync(h.Org);   // creates STD_MONTHLY, which lists the components
        var seeder = SeederOf(h);
        var applied = await seeder.ApplyAsync(Pack, Ctx());
        (await seeder.CheckReferencesAsync(Ctx(applied.Seeded))).ReferencedCount.Should().Be(0);

        await seeder.ResetAsync(Pack, SetupResetMode.Full, Ctx(applied.Seeded));

        (await h.Db.SalaryComponents.IgnoreQueryFilters().CountAsync()).Should().Be(19, "removed and re-created");
        (await h.Db.SalaryStructureLines.IgnoreQueryFilters().CountAsync()).Should().BeLessThan(14, "the lines of the removed components went with them");
    }

    // ── validation ──────────────────────────────────────────────────────────────

    [Fact]
    public void Validation_names_what_is_wrong()
    {
        var seeder = SeederOf(new HrmHarness());
        var bad = J("""
            { "verified": false,
              "leaveTypes": [ { "code": "A", "name": "A", "entitlementDays": -1, "isPaid": true, "accrualMethod": "Weekly" }, { "code": "A", "name": "B", "entitlementDays": 1, "isPaid": true } ],
              "salaryComponents": [ { "code": "X", "name": "X", "type": "Bonus" }, { "code": "Y", "name": "Y", "type": "Earning", "calcMethod": "Formula" }, { "code": "Z", "name": "Z", "type": "Earning", "calcMethod": "Percent" } ],
              "taxSlabTables": [ { "code": "T", "name": "T", "effectiveFrom": "2026-07-01", "slabs": [ { "from": 10, "to": 20, "fixedAmount": 0, "ratePercent": 1 }, { "from": 25, "to": null, "fixedAmount": 0, "ratePercent": 150 } ] } ] }
            """);

        var errors = string.Join("\n", seeder.ValidatePayload(bad));

        errors.Should().Contain("entitlementDays cannot be negative").And.Contain("accrualMethod must be one of").And.Contain("'A' appears more than once")
            .And.Contain("type must be one of").And.Contain("needs a formula").And.Contain("needs a base component")
            .And.Contain("must start at 0").And.Contain("start where the previous one ends").And.Contain("rate must be 0-100");
        seeder.ValidatePayload(J("""{ "verified": false }""")).Should().Contain(e => e.Contains("no leave types"));
    }
}
