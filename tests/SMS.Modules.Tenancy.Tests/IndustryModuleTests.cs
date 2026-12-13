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

/// <summary>Industry modules: what an industry licenses at creation and on a change, and what the plan and other tenants never get.</summary>
public sealed class IndustryModuleTests : IDisposable
{
    private const string Pharmacy = ModuleCodes.Pharmacy;
    private static readonly string[] PharmacyDefaults =
        ["MODULE_INVENTORY", "MODULE_WAREHOUSE", "MODULE_SUPPLIERS", "MODULE_DEMAND", "MODULE_FINANCE", "MODULE_CUSTOMERS", "MODULE_POS", "MODULE_REPORTS", "MODULE_HRM", "MODULE_PHARMACY"];

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<TenancyDbContext> _options;
    private readonly Mock<IIndustryCatalog> _industries = new();
    private readonly Mock<IOrganizationIndustryStore> _store = new();

    public IndustryModuleTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<TenancyDbContext>().UseSqlite(_connection).Options;
        using var db = new TenancyDbContext(_options);
        db.Database.EnsureCreated();
        Seed(db).GetAwaiter().GetResult();
        foreach (var pos in db.FeatureDefinitions.Where(f => f.FeatureCode == ModuleCodes.Pos || f.ParentModuleCode == ModuleCodes.Pos))
        {
            pos.Status = "Live"; // a new installation seeds POS as coming soon
            pos.IsVisible = true;
        }
        db.SaveChanges();
        Industry("PHARMACY", PharmacyDefaults);
        Industry("RETAIL", []);
    }

    public void Dispose() => _connection.Dispose();

    private static Task Seed(TenancyDbContext db) =>
        new TenancyDataSeeder(db, Mock.Of<IUserQueryService>(u => u.GetFirstSystemAdminUserIdAsync() == Task.FromResult<int?>(null))).SeedAsync();

    private void Industry(string code, IReadOnlyList<string> modules) =>
        _industries.Setup(i => i.GetDefaultModulesAsync(code, It.IsAny<CancellationToken>())).ReturnsAsync(modules);

    private TenancyService Service(TenancyDbContext db)
    {
        var provisioning = new Mock<IOrgUserProvisioningService>();
        var repo = new TenancyRepository(db, provisioning.Object, Mock.Of<IWorkflowSeedingService>());
        var countries = new Mock<ICountryLookup>();
        countries.Setup(c => c.FindByCodeAsync("PK", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CountryInfo("PK", "Pakistan", "Asia/Karachi", "PKR", true));
        return new TenancyService(repo, provisioning.Object, Mock.Of<ITenantSnapshotProvider>(), countries: countries.Object,
            industries: _industries.Object, industryStore: _store.Object);
    }

    private async Task<Guid> CreateAsync(string plan, string? industry, List<string>? modules = null)
    {
        await using var db = new TenancyDbContext(_options);
        var code = "I" + Guid.NewGuid().ToString("N")[..8];
        _industries.Setup(i => i.CheckAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(IndustryAvailability.Available);
        var req = new CreateOrganizationRequest
        {
            OrgCode = code, OrgName = code, Plan = plan, AdminFirstName = "A", AdminEmail = $"a@{code}.test", ModuleCodes = modules,
            CountryCode = industry is null ? null : "PK", IndustryType = industry
        };
        return (await Service(db).CreateOrganizationWithAdminAsync(req, 1)).OrganizationId;
    }

    private async Task<OrganizationFeature> RowAsync(Guid org, string code)
    {
        await using var db = new TenancyDbContext(_options);
        return await (from r in db.OrganizationFeatures
                      join d in db.FeatureDefinitions on r.FeatureDefinitionId equals d.Id
                      where r.OrganizationId == org && d.FeatureCode == code
                      select r).SingleAsync();
    }

    private async Task<bool> OnAsync(Guid org, string code) => await RowAsync(org, code) is { IsLicensed: true, IsEnabled: true };

    [Fact]
    public void Pharmacy_is_an_industry_module_in_no_plan_that_needs_inventory()
    {
        TenancyFeatureCatalog.Validate();
        TenancyFeatureCatalog.IsIndustryOnly(Pharmacy).Should().BeTrue();
        TenancyFeatureCatalog.LicensedByHandOnly.Should().Contain(Pharmacy);
        foreach (var plan in new[] { TenancyFeatureCatalog.PlanBasic, TenancyFeatureCatalog.PlanStandard, TenancyFeatureCatalog.PlanEnterprise })
            TenancyFeatureCatalog.GetDefaultEnabledCodes(plan).Should().NotContain(Pharmacy);
        TenancyFeatureCatalog.Dependencies.Should().Contain((Pharmacy, ModuleCodes.Inventory));
    }

    [Theory]
    [InlineData(TenancyFeatureCatalog.PlanBasic, false)]
    [InlineData(TenancyFeatureCatalog.PlanStandard, true)]
    public async Task A_new_pharmacy_gets_its_industry_modules_as_far_as_the_plan_allows(string plan, bool pos)
    {
        var org = await CreateAsync(plan, "PHARMACY");

        (await OnAsync(org, Pharmacy)).Should().BeTrue();
        (await OnAsync(org, ModuleCodes.Inventory)).Should().BeTrue();
        (await OnAsync(org, ModuleCodes.Pos)).Should().Be(pos);
        (await OnAsync(org, ModuleCodes.Hrm)).Should().BeFalse("HRM is in no plan; only the super admin licenses it");
        (await OnAsync(org, ModuleCodes.Suppliers)).Should().BeTrue("a pharmacy buys from suppliers");
        (await OnAsync(org, ModuleCodes.Demand)).Should().BeTrue("a pharmacy raises purchase orders");
        (await OnAsync(org, ModuleCodes.Warehouse)).Should().BeTrue("goods are received with their batch and expiry");
        (await OnAsync(org, ModuleCodes.Logistics)).Should().BeFalse("the industry does not list it");
    }

    [Fact]
    public async Task A_ticked_list_wins_over_the_industry()
    {
        var org = await CreateAsync(TenancyFeatureCatalog.PlanStandard, "PHARMACY", [ModuleCodes.Suppliers]);

        (await OnAsync(org, ModuleCodes.Suppliers)).Should().BeTrue();
        (await OnAsync(org, Pharmacy)).Should().BeFalse();
    }

    [Fact]
    public async Task An_industry_without_default_modules_gets_the_plan_and_no_industry_module()
    {
        var org = await CreateAsync(TenancyFeatureCatalog.PlanStandard, "RETAIL");

        (await OnAsync(org, ModuleCodes.Suppliers)).Should().BeTrue();
        (await OnAsync(org, ModuleCodes.Pos)).Should().BeTrue();
        (await OnAsync(org, Pharmacy)).Should().BeFalse();
    }

    [Fact]
    public async Task Startup_and_plan_reset_leave_industry_modules_as_they_are()
    {
        var retail = await CreateAsync(TenancyFeatureCatalog.PlanStandard, "RETAIL");
        var pharmacy = await CreateAsync(TenancyFeatureCatalog.PlanStandard, "PHARMACY");
        await using (var db = new TenancyDbContext(_options))
        {
            await Seed(db);
            await Service(db).ApplyPlanTemplateAsync(retail, 1);
        }
        await using (var db = new TenancyDbContext(_options))
            await Service(db).ApplyPlanTemplateAsync(pharmacy, 1);

        (await OnAsync(retail, Pharmacy)).Should().BeFalse();
        (await OnAsync(pharmacy, Pharmacy)).Should().BeTrue();
    }

    [Fact]
    public async Task Only_organizations_holding_an_industry_module_see_it()
    {
        var retail = await CreateAsync(TenancyFeatureCatalog.PlanStandard, "RETAIL");
        var pharmacy = await CreateAsync(TenancyFeatureCatalog.PlanStandard, "PHARMACY");
        await using var db = new TenancyDbContext(_options);
        var registry = new ModuleRegistryService(db, Mock.Of<ITenantSnapshotProvider>());

        (await registry.GetModulesAsync(retail)).Select(m => m.Code).Should().NotContain(Pharmacy);
        (await registry.GetModulesAsync(pharmacy)).Select(m => m.Code).Should().Contain(Pharmacy);
    }

    [Theory]
    [InlineData(TenancyFeatureCatalog.PlanBasic, false)]
    [InlineData(TenancyFeatureCatalog.PlanStandard, true)]
    public async Task Changing_the_industry_previews_first_then_adds_and_removes_nothing(string plan, bool pos)
    {
        var org = await CreateAsync(plan, null, [ModuleCodes.Suppliers]);

        await using (var db = new TenancyDbContext(_options))
        {
            var preview = (await Service(db).PreviewIndustryChangeAsync(org, "pharmacy"))!;
            preview.Added.Select(a => a.FeatureCode).Should().Contain(Pharmacy);
            preview.Added.Select(a => a.FeatureCode).Contains(ModuleCodes.Pos).Should().Be(pos);
        }
        (await OnAsync(org, Pharmacy)).Should().BeFalse("a preview writes nothing");
        _store.Verify(s => s.SetIndustryAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);

        await using (var db = new TenancyDbContext(_options))
        {
            var applied = (await Service(db).ChangeIndustryAsync(org, "PHARMACY", 5))!;
            if (!pos) applied.Skipped.Should().Contain(s => s.FeatureCode == ModuleCodes.Pos && s.Reason == "NotInPlan");
        }
        (await OnAsync(org, Pharmacy)).Should().BeTrue();
        (await OnAsync(org, ModuleCodes.Pos)).Should().Be(pos);
        (await OnAsync(org, ModuleCodes.Suppliers)).Should().BeTrue();
        _store.Verify(s => s.SetIndustryAsync(org, "PHARMACY", 5, It.IsAny<CancellationToken>()), Times.Once);

        await using (var db = new TenancyDbContext(_options))
            await Service(db).ChangeIndustryAsync(org, "RETAIL", 5);
        (await OnAsync(org, Pharmacy)).Should().BeTrue("moving away removes nothing");
    }

    [Fact]
    public async Task An_unknown_industry_is_refused()
    {
        var org = await CreateAsync(TenancyFeatureCatalog.PlanStandard, null);
        _industries.Setup(i => i.GetDefaultModulesAsync("NOPE", It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<string>?)null);
        await using var db = new TenancyDbContext(_options);

        var act = () => Service(db).ChangeIndustryAsync(org, "nope", 1);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task The_wizard_switches_on_only_what_is_licensed_and_was_never_switched_off()
    {
        var org = await CreateAsync(TenancyFeatureCatalog.PlanStandard, "RETAIL");
        await using (var db = new TenancyDbContext(_options))
        {
            var writer = await OrgFeatureWriter.LoadAsync(db, org, DateTime.UtcNow);
            writer.GrantLicenceOnly(Pharmacy, 1);                                                  // licensed, never switched
            writer.SwitchOff(ModuleCodes.Pos, 1, FeatureHistoryActions.Disabled, null, null);      // the admin's own choice
            await db.SaveChangesAsync();
        }

        await using (var db = new TenancyDbContext(_options))
        {
            var switched = await new IndustryModuleSwitch(db, Mock.Of<ITenantSnapshotProvider>())
                .SwitchOnLicensedAsync(org, [Pharmacy, ModuleCodes.Pos, ModuleCodes.Hrm], 1);
            switched.Should().Equal(Pharmacy);
        }
        (await OnAsync(org, Pharmacy)).Should().BeTrue();
        (await RowAsync(org, ModuleCodes.Pos)).IsEnabled.Should().BeFalse();
        (await RowAsync(org, ModuleCodes.Hrm)).IsLicensed.Should().BeFalse();
    }
}
