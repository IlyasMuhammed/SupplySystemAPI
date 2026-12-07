using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Tenancy.Data;
using SMS.Modules.Tenancy.Domain;
using SMS.Modules.Tenancy.Models;
using SMS.Modules.Tenancy.Repositories;
using SMS.Modules.Tenancy.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Tenancy.Tests;

/// <summary>
/// A51 P7 — pushing a plan to the organizations on it (addOnly / full / dry run), and ComingSoon / hidden features never being licensed to a
/// NEW organization (create, reset to plan defaults, apply to organizations). Existing licences are never touched by the Coming Soon rule.
/// </summary>
public sealed class A51P7PlanApplicationTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly DbContextOptions<TenancyDbContext> _options;
    private readonly Mock<IOrgUserProvisioningService> _users = new();

    public A51P7PlanApplicationTests()
    {
        _conn.Open();
        _options = new DbContextOptionsBuilder<TenancyDbContext>().UseSqlite(_conn).Options;
        using var db = new TenancyDbContext(_options);
        db.Database.EnsureCreated();
        new TenancyDataSeeder(db, Mock.Of<IUserQueryService>(u => u.GetFirstSystemAdminUserIdAsync() == Task.FromResult<int?>(null))).SeedAsync().GetAwaiter().GetResult();
        _users.Setup(x => x.CreateOrgAdminUserAsync(It.IsAny<CreateOrgAdminUserRequest>(), It.IsAny<System.Data.Common.DbTransaction>())).ReturnsAsync(1);
    }

    public void Dispose() => _conn.Dispose();

    private TenancyDbContext NewDb() => new(_options);

    private TenancyService Tenancy(TenancyDbContext db)
    {
        var workflows = new Mock<IWorkflowSeedingService>();
        workflows.Setup(x => x.SeedDefaultWorkflowsAsync(It.IsAny<Guid>(), It.IsAny<System.Data.Common.DbTransaction?>())).Returns(Task.CompletedTask);
        return new TenancyService(new TenancyRepository(db, _users.Object, workflows.Object), _users.Object, Mock.Of<ITenantSnapshotProvider>(), plans: new PlanService(db));
    }

    private async Task<Guid> CreateOrgAsync(string code, string plan, string? serial = null)
    {
        await using var db = NewDb();
        var result = await Tenancy(db).CreateOrganizationWithAdminAsync(new CreateOrganizationRequest
        {
            OrgCode = code, OrgName = $"{code} Corp", Plan = plan, AdminFirstName = "A", AdminLastName = "B", AdminEmail = $"a-{serial ?? code}@p7.test"
        }, 1);
        return result.OrganizationId;
    }

    private async Task SetStatusAsync(string code, string status, bool visible = true)
    {
        await using var db = NewDb();
        var def = await db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == code);
        def.Status = status;
        def.IsVisible = visible;
        await db.SaveChangesAsync();
    }

    private async Task<OrganizationFeature> RowAsync(Guid org, string code)
    {
        await using var db = NewDb();
        var def = await db.FeatureDefinitions.AsNoTracking().SingleAsync(f => f.FeatureCode == code);
        return await db.OrganizationFeatures.AsNoTracking().SingleAsync(r => r.OrganizationId == org && r.FeatureDefinitionId == def.Id);
    }

    private async Task<List<string>> HistoryAsync(Guid org, string code)
    {
        await using var db = NewDb();
        return await db.OrganizationFeatureHistory.AsNoTracking().Where(h => h.OrganizationId == org && h.FeatureCode == code)
            .OrderBy(h => h.PerformedAt).Select(h => h.Action).ToListAsync();
    }

    private async Task IncludeAsync(string plan, string code, bool included)
    {
        await using var db = NewDb();
        await new PlanService(db).UpdatePlanFeaturesAsync(plan, [new PlanFeatureChange { FeatureCode = code, IsIncluded = included }], 3);
    }

    private async Task<ApplyPlanToOrganizationsResult> ApplyAsync(string plan, string? mode = null, bool dryRun = false)
    {
        await using var db = NewDb();
        return await new PlanService(db).ApplyToOrganizationsAsync(plan, new ApplyPlanToOrganizationsRequest { Mode = mode, DryRun = dryRun }, 7);
    }

    // ── apply to organizations ───────────────────────────────────────────────

    [Fact]
    public async Task AddOnly_licenses_a_newly_included_feature_for_every_org_on_the_plan_and_writes_the_same_history_as_the_reset()
    {
        var a = await CreateOrgAsync("A1", "BASIC");
        var b = await CreateOrgAsync("B1", "BASIC");
        var other = await CreateOrgAsync("S1", "STANDARD");
        (await RowAsync(a, "MODULE_FINANCE")).IsLicensed.Should().BeFalse("Basic excludes Finance");
        await IncludeAsync("BASIC", "MODULE_FINANCE", true);

        var result = await ApplyAsync("BASIC");

        result.Mode.Should().Be("addOnly");
        result.OrganizationCount.Should().Be(2);
        result.Organizations.Should().OnlyContain(o => o.Added.Any(f => f.FeatureCode == "MODULE_FINANCE") && o.Removed.Count == 0);
        foreach (var org in new[] { a, b })
        {
            (await RowAsync(org, "MODULE_FINANCE")).Should().Match<OrganizationFeature>(r => r.IsLicensed && r.IsEnabled);
            (await HistoryAsync(org, "MODULE_FINANCE")).Should().Contain("LICENSED");
        }
        (await RowAsync(other, "MODULE_FINANCE")).Should().NotBeNull("the other plan's organization is not part of the run");
        result.Organizations.Select(o => o.OrganizationId).Should().BeEquivalentTo([a, b]);
    }

    [Fact]
    public async Task A_dry_run_reports_the_same_changes_and_writes_nothing()
    {
        var a = await CreateOrgAsync("DRY1", "BASIC");
        await IncludeAsync("BASIC", "MODULE_FINANCE", true);

        var preview = await ApplyAsync("BASIC", dryRun: true);

        preview.DryRun.Should().BeTrue();
        preview.TotalAdded.Should().BeGreaterThan(0);
        (await RowAsync(a, "MODULE_FINANCE")).IsLicensed.Should().BeFalse();
        (await HistoryAsync(a, "MODULE_FINANCE")).Should().NotContain("LICENSED");

        var real = await ApplyAsync("BASIC");
        real.TotalAdded.Should().Be(preview.TotalAdded, "the preview lists exactly what the real run does");
        (await ApplyAsync("BASIC")).TotalAdded.Should().Be(0, "a second run has nothing left to add");
    }

    [Fact]
    public async Task AddOnly_never_removes_and_full_does()
    {
        var a = await CreateOrgAsync("RM1", "BASIC");
        await IncludeAsync("BASIC", "MODULE_FINANCE", true);
        await ApplyAsync("BASIC");
        await IncludeAsync("BASIC", "MODULE_FINANCE", false);

        var addOnly = await ApplyAsync("BASIC");
        addOnly.TotalRemoved.Should().Be(0);
        (await RowAsync(a, "MODULE_FINANCE")).IsLicensed.Should().BeTrue("addOnly never removes anything");

        var full = await ApplyAsync("BASIC", "FULL", dryRun: true);
        full.Mode.Should().Be("full");
        full.Organizations.Single().Removed.Select(f => f.FeatureCode).Should().Contain("MODULE_FINANCE");
        (await RowAsync(a, "MODULE_FINANCE")).IsLicensed.Should().BeTrue("a dry run writes nothing");

        await ApplyAsync("BASIC", "full");
        (await RowAsync(a, "MODULE_FINANCE")).Should().Match<OrganizationFeature>(r => !r.IsLicensed && !r.IsEnabled);
        (await HistoryAsync(a, "MODULE_FINANCE")).Should().EndWith("UNLICENSED");
    }

    [Fact]
    public async Task Full_gives_the_same_result_as_the_organizations_own_reset_to_plan_defaults()
    {
        var viaPlan = await CreateOrgAsync("EQ1", "BASIC");
        var viaReset = await CreateOrgAsync("EQ2", "BASIC");
        foreach (var org in new[] { viaPlan, viaReset })
        {
            await using var db = NewDb();
            var def = await db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == "MODULE_FINANCE");
            var row = await db.OrganizationFeatures.SingleAsync(r => r.OrganizationId == org && r.FeatureDefinitionId == def.Id);
            row.IsLicensed = true; row.IsEnabled = true; // a manual extra licence both organizations hold
            await db.SaveChangesAsync();
        }
        await using (var db = NewDb()) (await Tenancy(db).ApplyPlanTemplateDetailedAsync(viaReset, 5))!.Removed.Select(f => f.FeatureCode).Should().Contain("MODULE_FINANCE");
        await ApplyAsync("BASIC", "full");

        var codes = new[] { "MODULE_FINANCE", "MODULE_INVENTORY", "MODULE_SUPPLIERS" };
        foreach (var code in codes)
            (await RowAsync(viaPlan, code)).Should().Match<OrganizationFeature>(r => r.IsLicensed == RowAsync(viaReset, code).Result.IsLicensed && r.IsEnabled == RowAsync(viaReset, code).Result.IsEnabled, code);
    }

    [Fact]
    public async Task Full_never_removes_core_grandfathered_or_hand_licensed_features_and_says_why()
    {
        var a = await CreateOrgAsync("GF1", "BASIC");
        await using (var db = NewDb())
        {
            // The organization holds CRM (not in Basic) as a grandfathered licence, and HRM by hand.
            foreach (var code in new[] { "MODULE_CRM", "MODULE_HRM" })
            {
                var def = await db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == code);
                var row = await db.OrganizationFeatures.SingleAsync(r => r.OrganizationId == a && r.FeatureDefinitionId == def.Id);
                row.IsLicensed = true; row.IsEnabled = true; row.IsGrandfathered = code == "MODULE_CRM";
            }
            await db.SaveChangesAsync();
        }

        var result = (await ApplyAsync("BASIC", "full")).Organizations.Single();

        result.Removed.Should().BeEmpty();
        result.Skipped.Should().Contain(s => s.FeatureCode == "MODULE_CRM" && s.Reason == "Grandfathered");
        result.Skipped.Should().Contain(s => s.FeatureCode == "MODULE_HRM" && s.Reason == "LicensedByHandOnly");
        (await RowAsync(a, "MODULE_CRM")).IsLicensed.Should().BeTrue();
        (await RowAsync(a, "MODULE_HRM")).IsLicensed.Should().BeTrue();
    }

    [Fact]
    public async Task AddOnly_leaves_what_the_organization_admin_switched_off_and_full_switches_it_back_on()
    {
        var a = await CreateOrgAsync("OFF1", "BASIC");
        await using (var db = NewDb())
        {
            var def = await db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == "MODULE_SUPPLIERS");
            var row = await db.OrganizationFeatures.SingleAsync(r => r.OrganizationId == a && r.FeatureDefinitionId == def.Id);
            row.IsEnabled = false; // licensed, switched off by its admin
            await db.SaveChangesAsync();
        }
        (await RowAsync(a, "MODULE_SUPPLIERS")).Should().Match<OrganizationFeature>(r => r.IsLicensed && !r.IsEnabled);

        (await ApplyAsync("BASIC")).Organizations.Single().Skipped.Should().Contain(s => s.FeatureCode == "MODULE_SUPPLIERS" && s.Reason == "SwitchedOffByOrganization");
        (await RowAsync(a, "MODULE_SUPPLIERS")).IsEnabled.Should().BeFalse();

        await ApplyAsync("BASIC", "full");
        (await RowAsync(a, "MODULE_SUPPLIERS")).IsEnabled.Should().BeTrue("the reset puts the licence and the switch back to the plan");
    }

    [Fact]
    public async Task An_unknown_plan_is_404_and_an_unknown_mode_is_400()
    {
        await using var db = NewDb();
        var plans = new PlanService(db);
        await FluentActions.Invoking(() => plans.ApplyToOrganizationsAsync("NOPE", new ApplyPlanToOrganizationsRequest(), 1)).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Invoking(() => plans.ApplyToOrganizationsAsync("BASIC", new ApplyPlanToOrganizationsRequest { Mode = "everything" }, 1)).Should().ThrowAsync<BadRequestException>();
    }

    // ── Coming soon ──────────────────────────────────────────────────────────

    [Fact]
    public async Task A_new_organization_is_not_licensed_for_a_coming_soon_module_nor_its_sub_features_and_the_result_lists_them()
    {
        TenancyFeatureCatalog.GetDefaultEnabledCodes("ENTERPRISE").Should().Contain("MODULE_CRM");
        await SetStatusAsync("MODULE_CRM", "ComingSoon");
        await using var db = NewDb();

        var created = await Tenancy(db).CreateOrganizationWithAdminAsync(new CreateOrganizationRequest
        {
            OrgCode = "CS1", OrgName = "Coming soon", Plan = "ENTERPRISE", AdminFirstName = "A", AdminLastName = "B", AdminEmail = "cs1@p7.test"
        }, 1);

        (await RowAsync(created.OrganizationId, "MODULE_CRM")).IsLicensed.Should().BeFalse();
        created.SkippedFeatures.Should().Contain(s => s.FeatureCode == "MODULE_CRM" && s.Reason == "ComingSoon");
        var crmChildren = TenancyFeatureCatalog.GetDefaultEnabledCodes("ENTERPRISE")
            .Where(c => TenancyFeatureCatalog.ByCode[c].Parent == "MODULE_CRM" && !TenancyFeatureCatalog.ByCode[c].IsCore).ToList();
        crmChildren.Should().NotBeEmpty();
        created.SkippedFeatures.Select(s => s.FeatureCode).Should().Contain(crmChildren, "the module's sub-features follow it");
        created.SkippedFeatures.Where(s => crmChildren.Contains(s.FeatureCode)).Should().OnlyContain(s => s.Reason == "ComingSoon");
        (await RowAsync(created.OrganizationId, "MODULE_INVENTORY")).IsLicensed.Should().BeTrue("Live modules are untouched");
    }

    [Fact]
    public async Task A51P8_an_explicitly_ticked_coming_soon_module_is_still_skipped_at_creation_and_can_be_licensed_by_hand_later()
    {
        await SetStatusAsync("MODULE_CRM", "ComingSoon");
        await using var db = NewDb();

        var created = await Tenancy(db).CreateOrganizationWithAdminAsync(new CreateOrganizationRequest
        {
            OrgCode = "CS2", OrgName = "Ticked", Plan = "ENTERPRISE", AdminFirstName = "A", AdminLastName = "B", AdminEmail = "cs2@p7.test",
            ModuleCodes = ["MODULE_CRM", "MODULE_INVENTORY"]
        }, 1);

        (await RowAsync(created.OrganizationId, "MODULE_CRM")).IsLicensed.Should().BeFalse("ticking it does not bypass Coming Soon");
        created.SkippedFeatures.Should().Contain(s => s.FeatureCode == "MODULE_CRM" && s.Reason == "ComingSoon");
        (await RowAsync(created.OrganizationId, "MODULE_INVENTORY")).IsLicensed.Should().BeTrue();
    }

    [Fact]
    public async Task A51P8_an_explicitly_ticked_hidden_module_is_skipped_as_NotVisible()
    {
        await SetStatusAsync("MODULE_CRM", "Live", visible: false);
        await using var db = NewDb();

        var created = await Tenancy(db).CreateOrganizationWithAdminAsync(new CreateOrganizationRequest
        {
            OrgCode = "HID2", OrgName = "Ticked hidden", Plan = "ENTERPRISE", AdminFirstName = "A", AdminLastName = "B", AdminEmail = "hid2@p7.test",
            ModuleCodes = ["MODULE_CRM"]
        }, 1);

        created.SkippedFeatures.Should().Contain(s => s.FeatureCode == "MODULE_CRM" && s.Reason == "NotVisible");
        (await RowAsync(created.OrganizationId, "MODULE_CRM")).IsLicensed.Should().BeFalse();
    }

    [Fact]
    public async Task A_hidden_feature_is_skipped_for_a_new_organization_with_the_NotVisible_reason()
    {
        await SetStatusAsync("MODULE_CRM", "Live", visible: false);
        await using var db = NewDb();

        var created = await Tenancy(db).CreateOrganizationWithAdminAsync(new CreateOrganizationRequest
        {
            OrgCode = "HID1", OrgName = "Hidden", Plan = "ENTERPRISE", AdminFirstName = "A", AdminLastName = "B", AdminEmail = "hid1@p7.test"
        }, 1);

        created.SkippedFeatures.Should().Contain(s => s.FeatureCode == "MODULE_CRM" && s.Reason == "NotVisible");
        (await RowAsync(created.OrganizationId, "MODULE_CRM")).IsLicensed.Should().BeFalse();
    }

    [Fact]
    public async Task Existing_organizations_keep_their_licences_when_a_feature_later_becomes_coming_soon_and_apply_only_skips_new_additions()
    {
        var existing = await CreateOrgAsync("EX1", "ENTERPRISE");
        (await RowAsync(existing, "MODULE_CRM")).IsLicensed.Should().BeTrue();
        await SetStatusAsync("MODULE_CRM", "ComingSoon");

        var addOnly = await ApplyAsync("ENTERPRISE");
        var full = await ApplyAsync("ENTERPRISE", "full");

        (await RowAsync(existing, "MODULE_CRM")).Should().Match<OrganizationFeature>(r => r.IsLicensed && r.IsEnabled, "nothing is taken away");
        addOnly.TotalRemoved.Should().Be(0);
        full.TotalRemoved.Should().Be(0);
    }

    [Fact]
    public async Task Reset_and_apply_skip_a_coming_soon_feature_for_an_org_that_has_no_licence_yet_unless_it_is_grandfathered()
    {
        var plain = await CreateOrgAsync("CSP", "BASIC");
        var grand = await CreateOrgAsync("CSG", "BASIC");
        await IncludeAsync("BASIC", "MODULE_FINANCE", true);
        await SetStatusAsync("MODULE_FINANCE", "ComingSoon");
        await using (var db = NewDb())
        {
            var def = await db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == "MODULE_FINANCE");
            var row = await db.OrganizationFeatures.SingleAsync(r => r.OrganizationId == grand && r.FeatureDefinitionId == def.Id);
            row.IsGrandfathered = true;
            await db.SaveChangesAsync();
        }

        var result = await ApplyAsync("BASIC");

        result.Organizations.Single(o => o.OrganizationId == plain).Skipped.Should().Contain(s => s.FeatureCode == "MODULE_FINANCE" && s.Reason == "ComingSoon");
        (await RowAsync(plain, "MODULE_FINANCE")).IsLicensed.Should().BeFalse();
        result.Organizations.Single(o => o.OrganizationId == grand).Added.Select(f => f.FeatureCode).Should().Contain("MODULE_FINANCE");
        (await RowAsync(grand, "MODULE_FINANCE")).IsLicensed.Should().BeTrue();

        await using var db2 = NewDb();
        (await Tenancy(db2).ApplyPlanTemplateDetailedAsync(plain, 5))!.Skipped.Should().Contain(s => s.FeatureCode == "MODULE_FINANCE" && s.Reason == "ComingSoon");
    }

    [Fact]
    public async Task A_sub_feature_whose_module_is_not_licensed_is_skipped_with_the_module_named()
    {
        var a = await CreateOrgAsync("NM1", "BASIC");
        await IncludeAsync("BASIC", "MODULE_FINANCE", true);
        await SetStatusAsync("MODULE_FINANCE", "ComingSoon");
        var sub = TenancyFeatureCatalog.ByCode.Values.First(e => e.Parent == "MODULE_FINANCE" && e.IsAvailable).Code;
        // Include the sub-feature in the plan table directly (the plan editor would demand the module first).
        await using (var db = NewDb())
        {
            var row = await db.PlanFeatures.SingleOrDefaultAsync(p => p.PlanCode == "BASIC" && p.FeatureCode == sub);
            if (row is null) db.PlanFeatures.Add(new PlanFeature { PlanCode = "BASIC", FeatureCode = sub, IsIncluded = true }); else row.IsIncluded = true;
            await db.SaveChangesAsync();
        }

        var result = (await ApplyAsync("BASIC")).Organizations.Single(o => o.OrganizationId == a);

        result.Added.Select(f => f.FeatureCode).Should().NotContain([sub, "MODULE_FINANCE"]);
        result.Skipped.Should().Contain(s => s.FeatureCode == sub && s.Detail!.Contains("Needs"));
    }
}
