using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Models;
using SMS.Modules.Onboarding.Services.Setup;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;
using static SMS.Modules.Onboarding.Tests.Core.CoreTestHost;

namespace SMS.Modules.Onboarding.Tests.Core;

/// <summary>A50 tasks 068, 069, 071, 072, 073–078 — the wizard orchestration over fake seeders (D-10, D-11, D-5).</summary>
public sealed class TenantSetupServiceTests
{
    private readonly CoreTestHost _host = new();
    private readonly Guid _org = Guid.NewGuid();
    private readonly FakeSeeder _currency, _tax, _roles;

    public TenantSetupServiceTests()
    {
        _currency = _host.AddSeeder(SetupCategories.Currency);
        _tax = _host.AddSeeder(SetupCategories.Tax, ModuleCodes.Finance);
        _roles = _host.AddSeeder(SetupCategories.Roles);
        _roles.NumericRefs = true;
    }

    private async Task PkTradingAsync()
    {
        await _host.AddDefaultAsync("PK", "GLOBAL", "CURRENCY", Items("PKR", "USD"));
        await _host.AddDefaultAsync("PK", "GLOBAL", "TAX", Items("GST18", "WHT_G", "INPUT18"));
        await _host.AddDefaultAsync("GLOBAL", "GLOBAL", "TAX", Items("NOTAX"));
        await _host.AddDefaultAsync("GLOBAL", "GLOBAL", "CURRENCY", Items("USD"));
        await _host.AddDefaultAsync("PK", "Trading", "ROLES", Items("SALES_MANAGER"));
        await _host.AddDefaultAsync("GLOBAL", "GLOBAL", "ROLES", Items("ORG_ADMIN"));
    }

    private static SetupApplyRequest PkRequest() => new() { CountryCode = "PK", IndustryType = "Trading" };

    // ── 068: full apply ──

    [Fact]
    public async Task Full_apply_seeds_every_category_in_order_logs_and_records_provenance()
    {
        await PkTradingAsync();
        var result = await _host.Setup(_org).ApplyAsync(PkRequest(), 7);

        result.Completed.Should().BeTrue();
        result.SetupStatus.Should().Be(SetupStatuses.Completed);
        result.Results.Select(r => r.Category).Should().Equal(SetupCategories.ApplyOrder, "every known category is reported in apply order");
        result.Results.Single(r => r.Category == "TAX").Should().Match<SetupCategoryResult>(r => r.Status == "Applied" && r.Created == 3 && r.Action == "Seed");
        result.Results.Single(r => r.Category == "COA").Status.Should().Be(SetupCategoryOutcomes.NoSeeder);
        _tax.Table.Keys.Should().BeEquivalentTo(["GST18", "WHT_G", "INPUT18"]);
        _currency.Contexts.Single().Should().Match<SetupSeedContext>(c => c.CountryCode == "PK" && c.IndustryType == "TRADING" && c.Version == 1 && c.UserId == 7);

        await using var db = _host.Db(_org);
        (await db.TenantSetupLogs.CountAsync()).Should().Be(3);
        (await db.TenantSetupLogs.SingleAsync(l => l.DataCategory == "TAX")).Should()
            .Match<TenantSetupLog>(l => l.ResolvedCountryCode == "PK" && l.ResolvedIndustryType == "GLOBAL" && l.RecordsSeeded == 3 && l.AppliedBy == 7);
        (await db.SeededRecords.CountAsync()).Should().Be(6);
        var setup = await db.OrganizationSetups.SingleAsync();
        (setup.CountryCode, setup.IndustryType, setup.CompletedBy).Should().Be(("PK", "TRADING", 7));
        setup.DefaultsSnapshotJson.Should().Contain("GST18");
        _host.Progress.Marked.Should().Contain(OnboardingStepCodes.CompleteSetup);
    }

    // ── 069: idempotent second apply ──

    [Fact]
    public async Task Second_apply_creates_nothing_and_keeps_one_provenance_row_per_record()
    {
        await PkTradingAsync();
        await _host.Setup(_org).ApplyAsync(PkRequest(), 1);
        _tax.Table["GST18"] = (_tax.Table["GST18"].Ref, "Admin renamed it");

        var again = await _host.Setup(_org).ApplyAsync(PkRequest(), 1);

        again.Completed.Should().BeTrue();
        again.Results.Where(r => r.Status == "Applied").Should().OnlyContain(r => r.Created == 0);
        _tax.Table.Should().HaveCount(3);
        await using var db = _host.Db(_org);
        (await db.SeededRecords.CountAsync()).Should().Be(6);
        (await db.SeededRecords.SingleAsync(s => s.NaturalKey == "GST18")).Fingerprint.Should().Be("Name GST18", "a re-apply keeps the seeded fingerprint, so the edit still reads as modified");
        var dashboard = await _host.Setup(_org).GetCategoriesAsync();
        dashboard.Categories.Single(c => c.Category == "TAX").ModifiedKeys.Should().Equal("GST18");
    }

    // ── 071: modules filter ──

    [Fact]
    public async Task A_category_whose_module_is_off_is_skipped_and_logged_and_does_not_block_completion()
    {
        await PkTradingAsync();
        _host.Gate.Disabled.Add(ModuleCodes.Finance);

        var result = await _host.Setup(_org).ApplyAsync(PkRequest(), 1);

        result.Completed.Should().BeTrue();
        result.Results.Single(r => r.Category == "TAX").Should().Match<SetupCategoryResult>(r => r.Status == "ModuleDisabled" && r.Action == "Skipped" && r.Ok);
        _tax.Table.Should().BeEmpty();
        (await _host.Setup(_org).PreviewAsync(new SetupPreviewRequest { CountryCode = "PK", IndustryType = "Trading" }))
            .Single(p => p.Category == "TAX").Should().Match<SetupPreviewItem>(p => p.Status == "ModuleDisabled" && !p.ModuleEnabled);
        await FluentActions.Invoking(() => _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest(), 1)).Should().ThrowAsync<BadRequestException>();
    }

    // ── 072: skip → GLOBAL ──

    [Fact]
    public async Task Skip_applies_the_global_defaults_and_sets_skipped()
    {
        await PkTradingAsync();
        var result = await _host.Setup(_org).SkipAsync(3);

        result.SetupStatus.Should().Be(SetupStatuses.Skipped);
        _tax.Table.Keys.Should().Equal("NOTAX");
        _roles.Table.Keys.Should().Equal("ORG_ADMIN");
        _tax.Contexts.Single().CountryCode.Should().Be("GLOBAL");
        (await _host.Setup(_org).GetStatusAsync(true))!.SetupStatus.Should().Be(SetupStatuses.Skipped);

        await _host.Setup(_org).ApplyAsync(PkRequest(), 3);
        await FluentActions.Invoking(() => _host.Setup(_org).SkipAsync(3)).Should().ThrowAsync<BadRequestException>("a completed setup cannot be skipped");
    }

    // ── D-11: failure stops, skip list, overrides, invites ──

    [Fact]
    public async Task A_failing_category_stops_the_run_and_a_rerun_continues()
    {
        await PkTradingAsync();
        _tax.ThrowOnApply = true;

        var failed = await _host.Setup(_org).ApplyAsync(PkRequest(), 1);
        failed.Completed.Should().BeFalse();
        failed.SetupStatus.Should().Be(SetupStatuses.InProgress);
        failed.Results.Single(r => r.Category == "CURRENCY").Status.Should().Be("Applied");
        failed.Results.Single(r => r.Category == "TAX").Should().Match<SetupCategoryResult>(r => r.Status == "Failed" && r.Message!.Contains("exploded"));
        failed.Results.Single(r => r.Category == "ROLES").Status.Should().Be(SetupCategoryOutcomes.NotRun);
        _roles.Table.Should().BeEmpty();

        _tax.ThrowOnApply = false;
        var rerun = await _host.Setup(_org).ApplyAsync(PkRequest(), 1);
        rerun.Completed.Should().BeTrue();
        _currency.Table.Should().HaveCount(2);

        await using var db = _host.Db(_org);
        (await db.TenantSetupLogs.CountAsync(l => l.Action == SetupLogActions.Failed)).Should().Be(1);
    }

    [Fact]
    public async Task Skip_list_override_validation_wizard_input_and_invites()
    {
        await PkTradingAsync();
        var invalid = await _host.Setup(_org).ApplyAsync(new SetupApplyRequest
        {
            CountryCode = "PK", IndustryType = "Trading",
            PayloadOverrides = new() { ["tax"] = Json("""{"wrong":true}""") }
        }, 1);
        invalid.Results.Single(r => r.Category == "TAX").Status.Should().Be(SetupCategoryOutcomes.Invalid);
        _tax.Table.Should().BeEmpty();

        var result = await _host.Setup(_org).ApplyAsync(new SetupApplyRequest
        {
            CountryCode = "PK", IndustryType = "Trading",
            PayloadOverrides = new() { ["TAX"] = Json(Items("CUSTOM")) },
            WizardInputs = new() { ["ROLES"] = Json("""{"x":1}""") },
            SkipCategories = ["currency"],
            Invites = [new() { Email = "a@b.com", RoleRef = "SALES_MANAGER" }, new() { Email = "c@d.com", RoleRef = "12" }, new() { Email = "e@f.com", RoleRef = "NOPE" }]
        }, 1);

        result.Completed.Should().BeTrue();
        result.Results.Single(r => r.Category == "CURRENCY").Status.Should().Be(SetupCategoryOutcomes.Skipped);
        _currency.Contexts.Should().HaveCount(1, "the stopped first run applied CURRENCY; the re-run skipped it");
        _tax.Table.Keys.Should().Equal("CUSTOM");
        // REV50-8 — the seeder is told the payload is the admin's edit and gets the Super Admin default beside it, on apply and on reset.
        _tax.Contexts.Last().PayloadIsOverride.Should().BeTrue();
        _tax.Contexts.Last().DefaultPayload!.Value.GetRawText().Should().Contain("GST18");
        _roles.Contexts.Last().PayloadIsOverride.Should().BeFalse();
        await _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Merge }, 1);
        _tax.Contexts.Last().PayloadIsOverride.Should().BeTrue("the applied snapshot was an override");
        await _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Merge, Source = "latest" }, 1);
        _tax.Contexts.Last().PayloadIsOverride.Should().BeFalse();
        _roles.Contexts.Last().WizardInput!.Value.GetProperty("x").GetInt32().Should().Be(1);

        result.Invites.Select(i => i.Outcome).Should().Equal(SetupInviteOutcomes.Invited, SetupInviteOutcomes.Invited, SetupInviteOutcomes.Failed);
        // A pack role code resolves through ROLES provenance to its RoleID; digits are a RoleID as is.
        _host.Inviter.Calls.Select(c => c.RoleId).Should().Equal(int.Parse(_roles.Table["SALES_MANAGER"].Ref), 12);
        _host.Inviter.Calls.Should().OnlyContain(c => c.Org == _org);
    }

    // ── reset orchestration (073–077) ──

    [Fact]
    public async Task Reset_merge_overwrite_full_and_the_reference_guard()
    {
        await PkTradingAsync();
        await _host.Setup(_org).ApplyAsync(PkRequest(), 1);
        _tax.Table.Remove("WHT_G");
        _tax.Table["GST18"] = (_tax.Table["GST18"].Ref, "edited");
        _tax.Table["MINE"] = ("custom-ref", "custom");

        var merge = await _host.Setup(_org).ResetAsync("tax", new SetupResetRequest { Mode = SetupResetMode.Merge }, 1);
        merge.Should().Match<SetupCategoryResult>(r => r.Action == "Merge" && r.Created == 1);
        _tax.Table["GST18"].Name.Should().Be("edited", "Merge keeps the admin's changes");
        _tax.Table.Should().ContainKey("MINE");

        await FluentActions.Invoking(() => _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Overwrite }, 1))
            .Should().ThrowAsync<BadRequestException>("Overwrite needs confirm");

        var overwrite = await _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Overwrite, Confirm = true }, 1);
        overwrite.Action.Should().Be(SetupLogActions.Overwrite);
        _tax.Table["GST18"].Name.Should().Be("Name GST18");
        _tax.Table.Should().ContainKey("MINE", "Overwrite keeps custom records");

        await using (var db = _host.Db(_org))
        {
            var gst = await db.SeededRecords.SingleAsync(s => s.NaturalKey == "GST18");
            gst.ResetCount.Should().Be(1);
            gst.EntityRef.Should().Be(_tax.Table["GST18"].Ref);
        }

        _tax.Referenced.Add("INPUT18");
        var blocked = await FluentActions.Invoking(() => _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Full, Confirm = true }, 1))
            .Should().ThrowAsync<SetupResetBlockedException>();
        blocked.Which.Check.ReferencedKeys.Should().Equal("INPUT18");

        _tax.Referenced.Clear();
        var full = await _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Full, Confirm = true }, 1);
        full.Action.Should().Be(SetupLogActions.FullReset);
        _tax.Table.Keys.Should().BeEquivalentTo(["GST18", "WHT_G", "INPUT18"]);

        await using var check = _host.Db(_org);
        (await check.TenantSetupLogs.Where(l => l.DataCategory == "TAX").Select(l => l.Action).ToListAsync())
            .Should().BeEquivalentTo(["Seed", "Merge", "Overwrite", "FullReset"]);
        await FluentActions.Invoking(() => _host.Setup(_org).ResetAsync("COA", new SetupResetRequest(), 1)).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Reset_uses_the_applied_snapshot_unless_latest_is_asked_for()
    {
        await PkTradingAsync();
        await _host.Setup(_org).ApplyAsync(PkRequest(), 1);
        await using (var db = _host.Db(Guid.Empty, superAdmin: true))
        {
            var row = await db.SetupDefaults.SingleAsync(r => r.CountryCode == "PK" && r.DataCategory == "TAX");
            row.DataPayload = Items("GST18", "WHT_G", "INPUT18", "NEW_IN_V2");
            row.Version = 2;
            await db.SaveChangesAsync();
        }

        var dashboard = await _host.Setup(_org).GetCategoriesAsync();
        dashboard.Categories.Single(c => c.Category == "TAX").Should().Match<SetupCategoryStatusModel>(c => c.AppliedVersion == 1 && c.LatestVersion == 2 && c.UpdateAvailable);

        await _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Merge }, 1);
        _tax.Table.Should().NotContainKey("NEW_IN_V2", "BR-50-015: a later Super Admin edit does not reach the org by default");

        await _host.Setup(_org).ResetAsync("TAX", new SetupResetRequest { Mode = SetupResetMode.Merge, Source = "latest" }, 1);
        _tax.Table.Should().ContainKey("NEW_IN_V2");
    }

    // ── per-org isolation (BR-50-005) ──

    [Fact]
    public async Task Organizations_are_isolated()
    {
        await PkTradingAsync();
        var other = Guid.NewGuid();
        await _host.Setup(_org).ApplyAsync(PkRequest(), 1);

        var otherState = await _host.Setup(other).GetStateAsync();
        otherState.SetupStatus.Should().Be(SetupStatuses.NotStarted);
        (await _host.Setup(other).GetSeededAsync("TAX")).Should().BeEmpty();
        _tax.Org = other;
        _tax.Table.Should().BeEmpty();
        (await _host.Setup(other).GetCategoriesAsync()).Categories.Single(c => c.Category == "TAX").Should()
            .Match<SetupCategoryStatusModel>(c => c.SeededCount == 0 && c.LastAppliedAt == null);

        (await _host.Setup(_org).GetSeededAsync("TAX")).Should().HaveCount(3);
    }

    // ── state, lists ──

    [Fact]
    public async Task Saving_steps_is_resumable_and_moves_not_started_to_in_progress()
    {
        var svc = _host.Setup(_org);
        (await svc.GetStatusAsync(false))!.SetupStatus.Should().Be(SetupStatuses.NotStarted);
        await svc.SaveStepAsync(1, new SaveSetupStepRequest { Data = Json("""{"a":1}"""), CountryCode = "pk", IndustryType = "Trading" });
        var state = await _host.Setup(_org).SaveStepAsync(3, new SaveSetupStepRequest { Data = Json("""{"b":2}""") });

        state.SetupStatus.Should().Be(SetupStatuses.InProgress);
        state.SetupStep.Should().Be(3);
        state.CountryCode.Should().Be("PK");
        state.StepData.GetProperty("1").GetProperty("a").GetInt32().Should().Be(1);
        state.StepData.GetProperty("3").GetProperty("b").GetInt32().Should().Be(2);
        await FluentActions.Invoking(() => svc.SaveStepAsync(0, new SaveSetupStepRequest())).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Countries_and_industries_come_from_active_defaults_with_global_always_offered()
    {
        await PkTradingAsync();
        await _host.AddDefaultAsync("SA", "Retail", "TAX", Items("X"), active: false);
        var svc = _host.Setup(_org);

        var countries = await svc.GetCountriesAsync();
        countries.Select(c => c.Code).Should().Equal("PK", "GLOBAL");
        countries[0].Name.Should().Be("Pakistan");

        (await svc.GetIndustriesAsync("PK")).Select(i => i.Code).Should().Equal("TRADING", "GLOBAL");
        (await svc.GetIndustriesAsync("SA")).Select(i => i.Code).Should().Equal("GLOBAL");
    }

    [Fact]
    public async Task Provisioning_creates_not_started_once_and_the_startup_backfill_fills_gaps()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await using var db = _host.Db(Guid.Empty, superAdmin: true);
        var handler = new SetupProvisioningHandler(db);
        await handler.OnOrganizationProvisionedAsync(a);
        await handler.OnOrganizationProvisionedAsync(a);
        (await handler.EnsureMissingAsync([a, b])).Should().Be(1);

        var rows = await db.OrganizationSetups.IgnoreQueryFilters().ToListAsync();
        rows.Should().HaveCount(2).And.OnlyContain(r => r.SetupStatus == SetupStatuses.NotStarted);
    }

    private sealed class RecordingSwitch : SMS.Shared.Onboarding.IIndustryModuleSwitch
    {
        public List<string> Asked { get; } = new();
        public Task<IReadOnlyList<string>> SwitchOnLicensedAsync(Guid organizationId, IReadOnlyCollection<string> moduleCodes, int? userId,
            CancellationToken ct = default)
        {
            Asked.AddRange(moduleCodes);
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }

    [Fact]
    public async Task Applying_the_wizard_asks_to_switch_on_the_industrys_modules_and_skipping_does_not()
    {
        var modules = new RecordingSwitch();
        _host.ModuleSwitch = modules;
        await using (var db = _host.Db(Guid.Empty, superAdmin: true))
        {
            db.Industries.Add(new SMS.Modules.Onboarding.Domain.Industry { Code = "PHARMACY", Name = "Pharmacy", DefaultModuleCodes = "MODULE_PHARMACY,MODULE_POS" });
            await db.SaveChangesAsync();
        }

        await _host.Setup(Guid.NewGuid()).SkipAsync(1);
        modules.Asked.Should().BeEmpty();

        await _host.Setup(_org).ApplyAsync(new SetupApplyRequest { CountryCode = "PK", IndustryType = "pharmacy" }, 1);
        modules.Asked.Should().Equal("MODULE_PHARMACY", "MODULE_POS");
    }

}
