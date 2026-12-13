using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Onboarding.Controllers;
using SMS.Modules.Onboarding.Data;
using SMS.Modules.Onboarding.Models;
using SMS.Modules.Onboarding.Services;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Industries;

/// <summary>A51 P1 — industries master: idempotent seeding, unique constraints, country filtering, super-admin gating.</summary>
public sealed class IndustryTests
{
    private static OnboardingDbContext NewDb() =>
        new(new DbContextOptionsBuilder<OnboardingDbContext>().UseInMemoryDatabase("ind-" + Guid.NewGuid().ToString("N")).Options,
            new StaticTenantContext { IsSuperAdmin = true });

    private static async Task<(OnboardingDbContext Db, IndustryService Svc)> SeededAsync()
    {
        var db = NewDb();
        await new IndustrySeeder(db).SeedAsync();
        return (db, new IndustryService(db));
    }

    [Fact]
    public async Task Seeding_creates_five_industries_and_nine_country_links_and_is_idempotent()
    {
        var db = NewDb();
        var seeder = new IndustrySeeder(db);
        (await seeder.SeedAsync()).Should().Be(5 + 9);
        (await seeder.SeedAsync()).Should().Be(0);
        (await new IndustrySeeder(db).SeedAsync()).Should().Be(0);

        (await db.Industries.CountAsync()).Should().Be(5);
        (await db.CountryIndustries.CountAsync()).Should().Be(9);
        db.Industries.Select(i => i.Code).Should().BeEquivalentTo("TRADING", "MANUFACTURING", "SERVICES", "RETAIL", "PHARMACY");
    }

    [Fact]
    public async Task Seeding_never_changes_an_edited_industry()
    {
        var (db, svc) = await SeededAsync();
        var trading = db.Industries.Single(i => i.Code == "TRADING");
        await svc.UpdateAsync(trading.Id, new SaveIndustryRequest { Name = "Wholesale trading", IsActive = false, SortOrder = 9 });

        await new IndustrySeeder(db).SeedAsync();
        var after = db.Industries.AsNoTracking().Single(i => i.Code == "TRADING");
        after.Name.Should().Be("Wholesale trading");
        after.IsActive.Should().BeFalse();
        after.SortOrder.Should().Be(9);
    }

    [Theory]
    [InlineData("PK", new[] { "TRADING", "MANUFACTURING", "SERVICES", "RETAIL", "PHARMACY" })]
    [InlineData("ae", new[] { "TRADING", "SERVICES" })]
    [InlineData("SA", new[] { "TRADING", "SERVICES" })]
    [InlineData("US", new string[0])]
    public async Task GetByCountry_returns_only_that_countrys_active_industries_in_sort_order(string country, string[] expected)
    {
        var (_, svc) = await SeededAsync();
        (await svc.GetByCountryAsync(country)).Select(i => i.Code).Should().Equal(expected);
    }

    [Fact]
    public async Task GetByCountry_hides_inactive_industries_and_inactive_assignments()
    {
        var (db, svc) = await SeededAsync();
        var retail = db.Industries.Single(i => i.Code == "RETAIL");
        await svc.UpdateAsync(retail.Id, new SaveIndustryRequest { Name = retail.Name, IsActive = false });
        (await svc.GetByCountryAsync("PK")).Select(i => i.Code).Should().NotContain("RETAIL");

        var link = db.CountryIndustries.Single(c => c.CountryCode == "PK" && c.IndustryCode == "SERVICES");
        link.IsActive = false;
        await db.SaveChangesAsync();
        (await svc.GetByCountryAsync("PK")).Select(i => i.Code).Should().Equal("TRADING", "MANUFACTURING", "PHARMACY");
    }

    [Fact]
    public async Task The_built_in_pharmacy_brings_the_pharmacy_module_and_the_catalog_reports_it()
    {
        var (db, _) = await SeededAsync();
        var catalog = new IndustryCatalog(db);

        (await catalog.GetDefaultModulesAsync(" pharmacy ")).Should().Contain(["MODULE_PHARMACY", "MODULE_POS", "MODULE_SUPPLIERS", "MODULE_DEMAND", "MODULE_WAREHOUSE", "MODULE_REPORTS"]);
        (await catalog.GetDefaultModulesAsync("RETAIL")).Should().BeEmpty();
        (await catalog.GetDefaultModulesAsync("NOPE")).Should().BeNull();
    }

    [Fact]
    public async Task A_pharmacy_the_super_admin_already_made_is_not_duplicated_or_rewritten()
    {
        var db = NewDb();
        db.Industries.Add(new SMS.Modules.Onboarding.Domain.Industry { Code = "CHEMIST", Name = "Pharmacy", DefaultModuleCodes = "MODULE_INVENTORY" });
        await db.SaveChangesAsync();

        await new IndustrySeeder(db).SeedAsync();

        db.Industries.Select(i => i.Code).Should().NotContain("PHARMACY");
        db.Industries.Single(i => i.Code == "CHEMIST").DefaultModuleCodes.Should().Be("MODULE_INVENTORY");
        db.CountryIndustries.Select(c => c.IndustryCode).Should().NotContain("PHARMACY");
    }

    [Fact]
    public async Task Create_normalizes_the_code_and_refuses_duplicates_and_bad_codes()
    {
        var (_, svc) = await SeededAsync();
        var created = await svc.CreateAsync(new SaveIndustryRequest { Code = " health_care ", Name = "Healthcare", CountryCodes = ["pk", "AE"] });
        created.Code.Should().Be("HEALTH_CARE");
        created.CountryCodes.Should().Equal("AE", "PK");

        await svc.Invoking(s => s.CreateAsync(new SaveIndustryRequest { Code = "trading", Name = "Other name" })).Should().ThrowAsync<ConflictException>();
        await svc.Invoking(s => s.CreateAsync(new SaveIndustryRequest { Code = "NEW1", Name = "TRADING NAME".Replace("TRADING NAME", "trading") })).Should().ThrowAsync<ConflictException>("names are unique too");
        await svc.Invoking(s => s.CreateAsync(new SaveIndustryRequest { Code = "bad code!", Name = "X" })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.CreateAsync(new SaveIndustryRequest { Code = "", Name = "X" })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.CreateAsync(new SaveIndustryRequest { Code = "NONAME", Name = "  " })).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Update_cannot_change_the_code_and_syncs_countries_when_given()
    {
        var (db, svc) = await SeededAsync();
        var id = db.Industries.Single(i => i.Code == "SERVICES").Id;

        await svc.Invoking(s => s.UpdateAsync(id, new SaveIndustryRequest { Code = "OTHER", Name = "Services" })).Should().ThrowAsync<BadRequestException>();

        var untouched = await svc.UpdateAsync(id, new SaveIndustryRequest { Name = "Services", Description = "d" });
        untouched.CountryCodes.Should().Equal("AE", "PK", "SA");

        var synced = await svc.UpdateAsync(id, new SaveIndustryRequest { Name = "Services", CountryCodes = ["SA", "US"] });
        synced.CountryCodes.Should().Equal("SA", "US");
        db.CountryIndustries.Count(c => c.IndustryCode == "SERVICES").Should().Be(2);
    }

    [Fact]
    public async Task AssignToCountry_is_idempotent_reactivates_and_RemoveFromCountry_deletes()
    {
        var (db, svc) = await SeededAsync();
        var id = db.Industries.Single(i => i.Code == "RETAIL").Id;

        await svc.AssignToCountryAsync(id, "ae");
        await svc.AssignToCountryAsync(id, "AE");
        db.CountryIndustries.Count(c => c.CountryCode == "AE" && c.IndustryCode == "RETAIL").Should().Be(1);

        var link = db.CountryIndustries.Single(c => c.CountryCode == "AE" && c.IndustryCode == "RETAIL");
        link.IsActive = false;
        await db.SaveChangesAsync();
        (await svc.AssignToCountryAsync(id, "AE")).CountryCodes.Should().Contain("AE");

        (await svc.RemoveFromCountryAsync(id, "AE")).CountryCodes.Should().NotContain("AE");
        await svc.RemoveFromCountryAsync(id, "AE"); // removing twice is fine
        await svc.Invoking(s => s.AssignToCountryAsync(id, "1")).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.AssignToCountryAsync(9999, "PK")).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task The_relational_model_declares_the_two_unique_keys()
    {
        await using var db = NewDb();
        var industry = db.Model.FindEntityType(typeof(SMS.Modules.Onboarding.Domain.Industry))!;
        industry.GetIndexes().Should().ContainSingle(i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "Code" }));
        var link = db.Model.FindEntityType(typeof(SMS.Modules.Onboarding.Domain.CountryIndustry))!;
        link.GetIndexes().Should().ContainSingle(i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "CountryCode", "IndustryCode" }));
    }

    // ── gating ──────────────────────────────────────────────────────────────

    private static AuthorizationFilterContext FilterContext(bool superAdmin, bool authenticated = true)
    {
        var claims = new List<Claim>();
        if (superAdmin) claims.Add(new Claim("is_super_admin", "true"));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null)) };
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
    }

    [Fact]
    public void The_management_controller_is_super_admin_only_and_an_org_user_gets_403()
    {
        var type = typeof(IndustriesAdminController);
        var attr = type.GetCustomAttributes(typeof(RequireSuperAdminAttribute), true).Should().ContainSingle().Subject.As<RequireSuperAdminAttribute>();
        type.GetCustomAttributes(typeof(RequirePermissionAttribute), true).Should().ContainSingle();
        type.GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>().Single().Template.Should().Be("api/system/industries");

        var orgUser = FilterContext(superAdmin: false);
        attr.OnAuthorization(orgUser);
        orgUser.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);

        var superAdmin = FilterContext(superAdmin: true);
        attr.OnAuthorization(superAdmin);
        superAdmin.Result.Should().BeNull();
    }

    [Fact]
    public void The_read_controller_needs_no_super_admin_and_requires_a_country()
    {
        typeof(IndustriesController).GetCustomAttributes(typeof(RequireSuperAdminAttribute), true).Should().BeEmpty();
        typeof(IndustriesController).GetCustomAttributes(typeof(RequirePermissionAttribute), true).Should().BeEmpty();
        typeof(IndustriesController).GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>().Single().Template.Should().Be("api/industries");
    }

    [Fact]
    public async Task The_read_endpoint_returns_the_countrys_industries_and_refuses_a_missing_country()
    {
        var (_, svc) = await SeededAsync();
        var controller = new IndustriesController(svc);
        var ok = (await controller.List("AE", CancellationToken.None)).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().NotBeNull();
        (await svc.GetByCountryAsync("AE")).Should().HaveCount(2);
        await controller.Invoking(c => c.List(null, CancellationToken.None)).Should().ThrowAsync<BadRequestException>();
    }
}
