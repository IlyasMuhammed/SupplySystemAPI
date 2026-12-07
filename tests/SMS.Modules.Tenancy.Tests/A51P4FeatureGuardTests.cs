using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using SMS.Modules.Tenancy.Data;
using SMS.Modules.Tenancy.Domain;
using SMS.Modules.Tenancy.Services;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Tenancy.Tests;

/// <summary>A51 P4 — the feature guard: Status / IsVisible / grandfather / the org's own licence, as the snapshot (403 at the
/// API), IFeatureGuard and the per-feature list of GET api/tenant/current all see them.</summary>
public sealed class A51P4FeatureGuardTests
{
    private const string Feature = "MODULE_CRM";

    private sealed record Bed(TenancyDbContext Db, Guid StandardOrg, Guid BasicOrg);

    private static async Task<Bed> NewAsync()
    {
        var db = new TenancyDbContext(new DbContextOptionsBuilder<TenancyDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var users = new Mock<IUserQueryService>();
        users.Setup(u => u.GetFirstSystemAdminUserIdAsync()).ReturnsAsync((int?)null);
        var seeder = new TenancyDataSeeder(db, users.Object);
        await seeder.SeedAsync();

        var standard = Guid.NewGuid();
        var basic = Guid.NewGuid();
        db.Organizations.Add(new Organization { Id = standard, OrgCode = "STD", OrgName = "Std", Plan = "ENTERPRISE", IsActive = true, CreatedDate = DateTime.UtcNow });
        db.Organizations.Add(new Organization { Id = basic, OrgCode = "BAS", OrgName = "Bas", Plan = "BASIC", IsActive = true, CreatedDate = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await seeder.SeedAsync();
        return new Bed(db, standard, basic);
    }

    private static FeatureGuard Guard(Bed b) => new(b.Db);

    private static async Task<TenantSnapshot> SnapshotAsync(Bed b, Guid org) =>
        (await new TenantSnapshotProvider(b.Db, new MemoryCache(new MemoryCacheOptions())).GetSnapshotAsync(org))!;

    private static async Task SetAsync(Bed b, string code, string? status = null, bool? visible = null)
    {
        var def = await b.Db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == code);
        if (status is not null) def.Status = status;
        if (visible is not null) def.IsVisible = visible.Value;
        await b.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_live_visible_licensed_feature_is_accessible_and_reported()
    {
        var b = await NewAsync();

        (await Guard(b).IsAccessibleAsync(b.StandardOrg, Feature)).Should().BeTrue();
        (await SnapshotAsync(b, b.StandardOrg)).EnabledFeatureCodes.Should().Contain(Feature);
        var state = (await Guard(b).GetStatesAsync(b.StandardOrg)).Single(s => s.Code == Feature);
        state.Should().Be(new FeatureState(Feature, "Live", true, true, true));
    }

    [Fact]
    public async Task ComingSoon_and_hidden_features_are_refused_by_the_snapshot_the_filter_reads_and_by_the_guard()
    {
        var b = await NewAsync();

        await SetAsync(b, Feature, status: "ComingSoon");
        (await Guard(b).IsAccessibleAsync(b.StandardOrg, Feature)).Should().BeFalse();
        var snapshot = await SnapshotAsync(b, b.StandardOrg);
        snapshot.EnabledFeatureCodes.Should().NotContain(Feature);
        FeatureAuthorizationFilter.Evaluate(snapshot, new[] { new RequiresFeatureAttribute(Feature) }, "GET", false, DateTime.UtcNow)
            .Should().NotBeNull("the filter answers 403 MODULE_NOT_LICENSED");
        (await Guard(b).GetStatesAsync(b.StandardOrg)).Single(s => s.Code == Feature)
            .Should().Be(new FeatureState(Feature, "ComingSoon", true, false, true), "visible + in plan + ComingSoon is the greyed menu item");

        await SetAsync(b, Feature, status: "Live", visible: false);
        (await Guard(b).IsAccessibleAsync(b.StandardOrg, Feature)).Should().BeFalse();
        (await Guard(b).GetStatesAsync(b.StandardOrg)).Single(s => s.Code == Feature).IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task A_grandfathered_organization_ignores_ComingSoon_and_hidden()
    {
        var b = await NewAsync();
        var id = (await b.Db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == Feature)).Id;
        (await b.Db.OrganizationFeatures.SingleAsync(r => r.OrganizationId == b.StandardOrg && r.FeatureDefinitionId == id)).IsGrandfathered = true;
        await b.Db.SaveChangesAsync();
        await SetAsync(b, Feature, status: "ComingSoon", visible: false);

        (await Guard(b).IsAccessibleAsync(b.StandardOrg, Feature)).Should().BeTrue();
        (await Guard(b).GetStatesAsync(b.StandardOrg)).Single(s => s.Code == Feature).Should().Be(new FeatureState(Feature, "ComingSoon", true, true, true));
        (await Guard(b).IsAccessibleAsync(b.BasicOrg, "MODULE_DEMAND")).Should().BeTrue("another organization of the same plan is not affected by the grandfather flag");
    }

    [Fact]
    public async Task Deprecated_stays_accessible_to_an_organization_that_holds_it()
    {
        var b = await NewAsync();
        await SetAsync(b, Feature, status: "Deprecated");

        (await Guard(b).IsAccessibleAsync(b.StandardOrg, Feature)).Should().BeTrue();
        (await Guard(b).GetStatesAsync(b.StandardOrg)).Single(s => s.Code == Feature).Status.Should().Be("Deprecated");
    }

    [Fact]
    public async Task A_feature_outside_the_plan_and_the_licences_is_neither_accessible_nor_in_plan_and_an_own_licence_wins_over_the_plan()
    {
        var b = await NewAsync();
        const string notInBasic = "MODULE_INTEGRATION";

        var before = (await Guard(b).GetStatesAsync(b.BasicOrg)).Single(s => s.Code == notInBasic);
        before.Usable.Should().BeFalse();
        before.IncludedInPlan.Should().BeFalse();
        (await Guard(b).IsAccessibleAsync(b.BasicOrg, notInBasic)).Should().BeFalse();

        // The super admin licenses it by hand (finance first: the dependency).
        foreach (var code in new[] { "MODULE_FINANCE", notInBasic })
        {
            var id = (await b.Db.FeatureDefinitions.SingleAsync(f => f.FeatureCode == code)).Id;
            var row = await b.Db.OrganizationFeatures.SingleOrDefaultAsync(r => r.OrganizationId == b.BasicOrg && r.FeatureDefinitionId == id);
            if (row is null) b.Db.OrganizationFeatures.Add(new OrganizationFeature { OrganizationId = b.BasicOrg, FeatureDefinitionId = id, IsLicensed = true, IsEnabled = true });
            else { row.IsLicensed = true; row.IsEnabled = true; }
        }
        await b.Db.SaveChangesAsync();

        (await Guard(b).IsAccessibleAsync(b.BasicOrg, notInBasic)).Should().BeTrue();
        (await Guard(b).GetStatesAsync(b.BasicOrg)).Single(s => s.Code == notInBasic).IncludedInPlan.Should().BeTrue("a licence row counts as the org's own entitlement");
    }

    [Fact]
    public async Task An_unknown_feature_is_not_accessible()
    {
        var b = await NewAsync();
        (await Guard(b).IsAccessibleAsync(b.StandardOrg, "NOT_A_FEATURE")).Should().BeFalse();
        (await Guard(b).IsAccessibleAsync(b.StandardOrg, "")).Should().BeFalse();
    }

    [Fact]
    public async Task Changing_a_status_expires_every_cached_snapshot()
    {
        var b = await NewAsync();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var provider = new TenantSnapshotProvider(b.Db, cache);
        (await provider.GetSnapshotAsync(b.StandardOrg))!.EnabledFeatureCodes.Should().Contain(Feature);

        await new FeatureAdminService(b.Db).SetStatusAsync(Feature, "ComingSoon", 1);

        (await provider.GetSnapshotAsync(b.StandardOrg))!.EnabledFeatureCodes.Should().NotContain(Feature);
    }
}
