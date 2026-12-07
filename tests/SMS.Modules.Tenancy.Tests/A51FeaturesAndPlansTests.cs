using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Tenancy.Controllers;
using SMS.Modules.Tenancy.Data;
using SMS.Modules.Tenancy.Domain;
using SMS.Modules.Tenancy.Models;
using SMS.Modules.Tenancy.Repositories;
using SMS.Modules.Tenancy.Services;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Tenancy.Tests;

/// <summary>A51 P2 — feature Status/IsVisible, the grandfather rule, plans + PlanFeatures as the single source of truth, gating.</summary>
public sealed class A51FeaturesAndPlansTests
{
    private sealed record Bed(TenancyDbContext Db, TenancyDataSeeder Seeder, PlanService Plans, FeatureAdminService Features,
        TenancyService Tenancy, Guid BasicOrgId);

    private static async Task<Bed> NewAsync()
    {
        var db = new TenancyDbContext(new DbContextOptionsBuilder<TenancyDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var users = new Mock<IUserQueryService>();
        users.Setup(u => u.GetFirstSystemAdminUserIdAsync()).ReturnsAsync((int?)null);
        var seeder = new TenancyDataSeeder(db, users.Object);
        await seeder.SeedAsync();

        var basicOrg = Guid.NewGuid();
        db.Organizations.Add(new Organization { Id = basicOrg, OrgCode = "BASIC-1", OrgName = "Basic one", Plan = "BASIC", IsActive = true, CreatedDate = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await seeder.SeedAsync(); // backfills the new organization's feature rows from its plan

        var provisioning = new Mock<IOrgUserProvisioningService>();
        var repo = new TenancyRepository(db, provisioning.Object, Mock.Of<IWorkflowSeedingService>());
        var tenancy = new TenancyService(repo, provisioning.Object, Mock.Of<ITenantSnapshotProvider>());
        return new Bed(db, seeder, new PlanService(db), new FeatureAdminService(db), tenancy, basicOrg);
    }

    private static FeatureDefinition Def(Bed b, string code) => b.Db.FeatureDefinitions.AsNoTracking().Single(f => f.FeatureCode == code);

    // ── Features: status / visibility ───────────────────────────────────────

    [Fact]
    public async Task New_installation_lists_HRM_and_POS_as_coming_soon_and_hidden_and_everything_else_live_and_visible()
    {
        var b = await NewAsync();

        foreach (var code in new[] { "MODULE_HRM", "MODULE_POS" })
            Def(b, code).Should().Match<FeatureDefinition>(f => f.Status == "ComingSoon" && !f.IsVisible);
        b.Db.FeatureDefinitions.Where(f => f.FeatureCode != "MODULE_HRM" && f.FeatureCode != "MODULE_POS")
            .Should().OnlyContain(f => f.Status == "Live" && f.IsVisible);
    }

    [Fact]
    public async Task Seeding_twice_changes_nothing_and_never_overwrites_a_super_admin_edit()
    {
        var b = await NewAsync();
        await b.Features.SetStatusAsync("MODULE_HRM", "Beta", 5);
        await b.Features.SetVisibilityAsync("MODULE_HRM", true, 5);
        await b.Features.SetStatusAsync("MODULE_CRM", "Deprecated", 5);
        var planFeatureCount = await b.Db.PlanFeatures.CountAsync();
        var plans = await b.Db.Plans.CountAsync();

        await b.Seeder.SeedAsync();
        await b.Seeder.SeedAsync();

        Def(b, "MODULE_HRM").Should().Match<FeatureDefinition>(f => f.Status == "Beta" && f.IsVisible);
        Def(b, "MODULE_CRM").Status.Should().Be("Deprecated");
        (await b.Db.PlanFeatures.CountAsync()).Should().Be(planFeatureCount);
        (await b.Db.Plans.CountAsync()).Should().Be(plans).And.Be(3);
    }

    [Theory]
    [InlineData("comingsoon", "ComingSoon")]
    [InlineData(" Live ", "Live")]
    [InlineData("BETA", "Beta")]
    [InlineData("Deprecated", "Deprecated")]
    public async Task Status_is_normalised_and_saved_immediately(string sent, string stored)
    {
        var b = await NewAsync();
        var model = await b.Features.SetStatusAsync("module_suppliers", sent, 9);

        model.Status.Should().Be(stored);
        Def(b, "MODULE_SUPPLIERS").Status.Should().Be(stored);
    }

    [Fact]
    public async Task An_unknown_status_or_feature_is_refused()
    {
        var b = await NewAsync();
        await FluentActions.Invoking(() => b.Features.SetStatusAsync("MODULE_SUPPLIERS", "Bogus", 1)).Should().ThrowAsync<BadRequestException>();
        await FluentActions.Invoking(() => b.Features.SetStatusAsync("NO_SUCH", "Live", 1)).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Invoking(() => b.Features.SetVisibilityAsync("NO_SUCH", true, 1)).Should().ThrowAsync<NotFoundException>();
        Def(b, "MODULE_SUPPLIERS").Status.Should().Be("Live");
    }

    [Fact]
    public async Task The_model_carries_the_status_check_constraint()
    {
        var b = await NewAsync();
        var entity = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions
            .GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>(b.Db).Model.FindEntityType(typeof(FeatureDefinition))!;
        entity.GetCheckConstraints().Should().ContainSingle(c => c.Name == "CK_FeatureDefinitions_Status")
            .Which.Sql.Should().Contain("'Live'").And.Contain("'Beta'").And.Contain("'ComingSoon'").And.Contain("'Deprecated'");
    }

    [Fact]
    public async Task Catalog_listing_returns_status_and_visibility()
    {
        var b = await NewAsync();
        var catalog = await b.Tenancy.GetFeatureCatalogAsync();

        catalog.Single(f => f.FeatureCode == "MODULE_POS").Should().Match<FeatureDefinitionModel>(f => f.Status == "ComingSoon" && !f.IsVisible);
        catalog.Single(f => f.FeatureCode == "MODULE_SUPPLIERS").Should().Match<FeatureDefinitionModel>(f => f.Status == "Live" && f.IsVisible);
    }

    // ── Grandfather rule ────────────────────────────────────────────────────

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    public void A_hidden_feature_is_visible_only_to_a_grandfathered_organization(bool visible, bool grandfathered, bool expected) =>
        FeatureStatusRules.IsVisibleTo(visible, grandfathered).Should().Be(expected);

    [Theory]
    [InlineData("ComingSoon", false, false)]
    [InlineData("ComingSoon", true, true)]
    [InlineData("Live", false, true)]
    [InlineData("Beta", false, true)]
    [InlineData("Deprecated", false, true)]
    public void Coming_soon_cannot_be_used_unless_grandfathered(string status, bool grandfathered, bool expected) =>
        FeatureStatusRules.IsUsableBy(status, grandfathered).Should().Be(expected);

    [Fact]
    public async Task A_grandfathered_organization_keeps_a_coming_soon_hidden_module_and_a_new_one_does_not()
    {
        var b = await NewAsync();
        var pos = Def(b, "MODULE_POS");
        var oldOrg = Guid.NewGuid();
        b.Db.Organizations.Add(new Organization { Id = oldOrg, OrgCode = "OLD-1", OrgName = "Old", Plan = "ENTERPRISE", IsActive = true, CreatedDate = DateTime.UtcNow });
        b.Db.OrganizationFeatures.Add(new OrganizationFeature
        {
            Id = Guid.NewGuid(), OrganizationId = oldOrg, FeatureDefinitionId = pos.Id, IsLicensed = true, IsEnabled = true, IsGrandfathered = true
        });
        await b.Db.SaveChangesAsync();

        var old = (await b.Plans.GetEffectiveFeatureStatusAsync(oldOrg)).Single(f => f.FeatureCode == "MODULE_POS");
        old.Should().Match<EffectiveFeatureStatusModel>(f => f.IsGrandfathered && f.EffectiveVisible && f.EffectiveUsable && f.Status == "ComingSoon" && !f.IsVisible);

        var fresh = (await b.Plans.GetEffectiveFeatureStatusAsync(b.BasicOrgId)).Single(f => f.FeatureCode == "MODULE_POS");
        fresh.Should().Match<EffectiveFeatureStatusModel>(f => !f.IsGrandfathered && !f.EffectiveVisible && !f.EffectiveUsable);

        // Nothing was deleted: the grandfathered organization's licence row is intact.
        (await b.Db.OrganizationFeatures.CountAsync(r => r.OrganizationId == oldOrg && r.IsLicensed && r.IsEnabled)).Should().Be(1);
    }

    // ── Plans ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Plans_are_seeded_from_the_existing_templates_and_basic_is_displayed_as_Default()
    {
        var b = await NewAsync();
        var plans = await b.Plans.ListPlansAsync();

        plans.Select(p => p.Code).Should().Equal("BASIC", "STANDARD", "ENTERPRISE");
        plans[0].Name.Should().Be("Default");
        plans.Should().OnlyContain(p => p.IsActive && p.MonthlyPrice == null);
        foreach (var plan in TenancyFeatureCatalog.AllPlans)
        {
            var expected = TenancyFeatureCatalog.GetDefaultEnabledCodes(plan);
            var detail = (await b.Plans.GetPlanWithFeaturesAsync(plan))!;
            detail.Features.Where(f => f.IsIncluded).Select(f => f.FeatureCode).Should().BeEquivalentTo(expected);
            detail.IncludedFeatureCount.Should().Be(expected.Count);
        }
        (await b.Db.PlanFeatures.CountAsync()).Should().Be(TenancyFeatureCatalog.Catalog.Count * 3);
    }

    [Fact]
    public async Task A_plan_edit_shows_in_HasFeature_and_GetTenantFeatures_at_once()
    {
        var b = await NewAsync();
        (await b.Plans.HasFeatureAsync(b.BasicOrgId, "MODULE_FINANCE")).Should().BeFalse();
        (await b.Plans.GetTenantFeaturesAsync(b.BasicOrgId)).Should().NotContain("MODULE_FINANCE");

        await b.Plans.UpdatePlanFeaturesAsync("BASIC", [new PlanFeatureChange { FeatureCode = "MODULE_FINANCE", IsIncluded = true }], 3);

        (await b.Plans.HasFeatureAsync(b.BasicOrgId, "MODULE_FINANCE")).Should().BeTrue();
        (await b.Plans.GetTenantFeaturesAsync(b.BasicOrgId)).Should().Contain("MODULE_FINANCE");
        (await b.Plans.ListPlansAsync()).Single(p => p.Code == "BASIC").IncludedFeatureCount.Should().Be(
            TenancyFeatureCatalog.GetDefaultEnabledCodes("BASIC").Count + 1);

        await b.Plans.UpdatePlanFeaturesAsync("BASIC", [new PlanFeatureChange { FeatureCode = "MODULE_FINANCE", IsIncluded = false }], 3);
        (await b.Plans.HasFeatureAsync(b.BasicOrgId, "MODULE_FINANCE")).Should().BeFalse();
        (await b.Plans.HasFeatureAsync(Guid.NewGuid(), "MODULE_FINANCE")).Should().BeFalse("an unknown organization has nothing");
    }

    [Fact]
    public async Task Apply_plan_template_reads_the_plan_features_table()
    {
        var b = await NewAsync();
        RowFor(b, "MODULE_FINANCE").IsLicensed.Should().BeFalse("Basic excludes Finance");

        await b.Plans.UpdatePlanFeaturesAsync("BASIC", [new PlanFeatureChange { FeatureCode = "MODULE_FINANCE", IsIncluded = true }], 3);
        (await b.Tenancy.ApplyPlanTemplateAsync(b.BasicOrgId, 3)).Should().BeTrue();
        RowFor(b, "MODULE_FINANCE").Should().Match<OrganizationFeature>(r => r.IsLicensed && r.IsEnabled);

        // Removing a feature the organization holds unlicenses it on the next apply (the legacy template mirror alone is not what it reads).
        await b.Plans.UpdatePlanFeaturesAsync("BASIC", [new PlanFeatureChange { FeatureCode = "MODULE_FINANCE", IsIncluded = false }], 3);
        await b.Tenancy.ApplyPlanTemplateAsync(b.BasicOrgId, 3);
        RowFor(b, "MODULE_FINANCE").IsLicensed.Should().BeFalse();
    }

    private static OrganizationFeature RowFor(Bed b, string code)
    {
        var def = Def(b, code);
        return b.Db.OrganizationFeatures.AsNoTracking().Single(r => r.OrganizationId == b.BasicOrgId && r.FeatureDefinitionId == def.Id);
    }

    [Fact]
    public async Task A_plan_edit_is_mirrored_to_the_legacy_templates_and_the_next_start_keeps_it()
    {
        var b = await NewAsync();
        await b.Plans.UpdatePlanFeaturesAsync("BASIC", [new PlanFeatureChange { FeatureCode = "MODULE_FINANCE", IsIncluded = true }], 3);

        (await b.Tenancy.GetPlanTemplatesAsync()).Single(t => t.Plan == "BASIC").Features
            .Single(f => f.FeatureCode == "MODULE_FINANCE").IsEnabledByDefault.Should().BeTrue();

        await b.Seeder.SeedAsync();
        (await b.Plans.HasFeatureAsync(b.BasicOrgId, "MODULE_FINANCE")).Should().BeTrue("the seeder is insert-only for plan content");
        var template = b.Db.PlanFeatureTemplates.Single(t => t.Plan == "BASIC" && t.FeatureDefinitionId == Def(b, "MODULE_FINANCE").Id);
        template.IsEnabledByDefault.Should().BeTrue();
    }

    [Fact]
    public async Task The_in_code_template_is_used_only_while_both_tables_are_empty()
    {
        var b = await NewAsync();
        b.Db.PlanFeatures.RemoveRange(b.Db.PlanFeatures);
        await b.Db.SaveChangesAsync();

        // PlanFeatures empty -> the legacy template table (still mirrored) answers.
        var b2 = (await PlanTemplateSource.LoadCodesAsync(b.Db, "STANDARD"));
        b2.Should().BeEquivalentTo(TenancyFeatureCatalog.GetDefaultEnabledCodes("STANDARD"));

        b.Db.PlanFeatureTemplates.RemoveRange(b.Db.PlanFeatureTemplates);
        await b.Db.SaveChangesAsync();
        (await PlanTemplateSource.LoadCodesAsync(b.Db, "ENTERPRISE")).Should().BeEquivalentTo(TenancyFeatureCatalog.GetDefaultEnabledCodes("ENTERPRISE"));
    }

    [Fact]
    public async Task Plan_fields_can_be_edited_and_the_price_is_display_only()
    {
        var b = await NewAsync();
        var saved = await b.Plans.UpdatePlanAsync("standard", new UpdatePlanRequest
        {
            Name = "  Standard Plus ", Description = "More", MonthlyPrice = 49.999m, IsActive = true, SortOrder = 25
        }, 3);

        saved.Should().Match<PlanModel>(p => p.Name == "Standard Plus" && p.MonthlyPrice == 50.00m && p.SortOrder == 25 && p.Code == "STANDARD");
        (await b.Db.Organizations.AsNoTracking().CountAsync(o => o.Plan == "STANDARD")).Should().Be(0);

        await FluentActions.Invoking(() => b.Plans.UpdatePlanAsync("STANDARD", new UpdatePlanRequest { Name = " " }, 3)).Should().ThrowAsync<BadRequestException>();
        await FluentActions.Invoking(() => b.Plans.UpdatePlanAsync("STANDARD", new UpdatePlanRequest { Name = "x", MonthlyPrice = -1 }, 3)).Should().ThrowAsync<BadRequestException>();
        await FluentActions.Invoking(() => b.Plans.UpdatePlanAsync("NOPE", new UpdatePlanRequest { Name = "x" }, 3)).Should().ThrowAsync<NotFoundException>();
        (await b.Plans.UpdatePlanAsync("STANDARD", new UpdatePlanRequest { Name = "Standard", MonthlyPrice = null }, 3)).MonthlyPrice.Should().BeNull();
    }

    [Fact]
    public async Task Plan_feature_edits_are_validated_and_all_or_nothing()
    {
        var b = await NewAsync();
        PlanFeatureChange Chg(string c, bool i) => new() { FeatureCode = c, IsIncluded = i };

        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("BASIC", [Chg("NO_SUCH", true)], 1)).Should().ThrowAsync<BadRequestException>();
        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("NOPE", [Chg("MODULE_FINANCE", true)], 1)).Should().ThrowAsync<NotFoundException>();
        // core, unavailable, licensed-by-hand, child-without-module, dependency
        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("BASIC", [Chg("MODULE_MASTER_DATA", false)], 1)).Should().ThrowAsync<UnprocessableEntityException>();
        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("BASIC", [Chg("MODULE_PROJECTS", true)], 1)).Should().ThrowAsync<UnprocessableEntityException>();
        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("STANDARD", [Chg("MODULE_HRM", true)], 1)).Should().ThrowAsync<UnprocessableEntityException>();
        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("BASIC", [Chg("FEATURE_POS_ORDERS", true)], 1)).Should().ThrowAsync<UnprocessableEntityException>();
        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("STANDARD", [Chg("MODULE_SUPPLIERS", false)], 1)).Should().ThrowAsync<UnprocessableEntityException>("Demand needs it");

        // a valid change beside an invalid one: nothing is written
        await FluentActions.Invoking(() => b.Plans.UpdatePlanFeaturesAsync("BASIC", [Chg("MODULE_FINANCE", true), Chg("MODULE_MASTER_DATA", false)], 1))
            .Should().ThrowAsync<UnprocessableEntityException>();
        (await b.Plans.HasFeatureAsync(b.BasicOrgId, "MODULE_FINANCE")).Should().BeFalse();
    }

    // ── Gating ──────────────────────────────────────────────────────────────

    private static AuthorizationFilterContext FilterContext(bool superAdmin)
    {
        var claims = new List<Claim>();
        if (superAdmin) claims.Add(new Claim("is_super_admin", "true"));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
    }

    [Theory]
    [InlineData(typeof(PlansController), "api/system/plans")]
    [InlineData(typeof(FeaturesController), "api/system/features")]
    public void The_plan_and_feature_controllers_are_super_admin_only_and_an_org_user_gets_403(Type controller, string route)
    {
        var attr = controller.GetCustomAttributes(typeof(RequireSuperAdminAttribute), true).Should().ContainSingle().Subject.As<RequireSuperAdminAttribute>();
        controller.GetCustomAttributes(typeof(RequirePermissionAttribute), true).Should().ContainSingle();
        controller.GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>().Single().Template.Should().Be(route);

        var orgUser = FilterContext(superAdmin: false);
        attr.OnAuthorization(orgUser);
        orgUser.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);

        var superAdmin = FilterContext(superAdmin: true);
        attr.OnAuthorization(superAdmin);
        superAdmin.Result.Should().BeNull();
    }

    [Fact]
    public void The_routes_are_the_documented_ones()
    {
        string Put(Type t, string method) => t.GetMethod(method)!.GetCustomAttributes(typeof(HttpPutAttribute), true).Cast<HttpPutAttribute>().Single().Template!;
        Put(typeof(FeaturesController), nameof(FeaturesController.SetStatus)).Should().Be("{code}/status");
        Put(typeof(FeaturesController), nameof(FeaturesController.SetVisibility)).Should().Be("{code}/visibility");
        Put(typeof(PlansController), nameof(PlansController.Update)).Should().Be("{code}");
        Put(typeof(PlansController), nameof(PlansController.UpdateFeatures)).Should().Be("{code}/features");
    }
}
