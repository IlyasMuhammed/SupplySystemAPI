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

/// <summary>A51 P3 — the Create Organization request: country / industry / plan / timezone validation and the create + apply flow.</summary>
public class A51CreateOrganizationRegionTests
{
    private sealed class Bed : IDisposable
    {
        public SqliteConnection Connection { get; } = new("DataSource=:memory:");
        public DbContextOptions<TenancyDbContext> Options { get; }
        public Mock<ICountryLookup> Countries { get; } = new();
        public Mock<IIndustryCatalog> Industries { get; } = new();
        public Mock<IOrganizationDefaultsApplier> Applier { get; } = new();

        public Bed()
        {
            Connection.Open();
            Options = new DbContextOptionsBuilder<TenancyDbContext>().UseSqlite(Connection).Options;
            using (var db = new TenancyDbContext(Options)) db.Database.EnsureCreated();
            using (var db = new TenancyDbContext(Options))
                new TenancyDataSeeder(db, Mock.Of<IUserQueryService>(u => u.GetFirstSystemAdminUserIdAsync() == Task.FromResult<int?>(null))).SeedAsync().GetAwaiter().GetResult();

            Countries.Setup(c => c.FindByCodeAsync("PK", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CountryInfo("PK", "Pakistan", "Asia/Karachi", "PKR", true));
            Countries.Setup(c => c.FindByCodeAsync("AE", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CountryInfo("AE", "United Arab Emirates", "Asia/Dubai", "AED", true));
            Countries.Setup(c => c.FindByCodeAsync("XX", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CountryInfo("XX", "Retired Land", "UTC", null, false));
            Industries.Setup(i => i.CheckAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(IndustryAvailability.Available);
            Applier.Setup(a => a.StartApplyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, string c, string i, int? _, CancellationToken _) => new OrganizationDefaultsOutcome
                {
                    Attempted = true, Completed = true, SetupStatus = "Completed", CountryCode = c, IndustryType = i, PackLevel = OrganizationPackLevels.Country, FallbackUsed = true,
                    Categories = { new OrganizationDefaultsCategoryResult { Category = "TAX", Status = "Applied", Ok = true, Created = 3, PackLevel = OrganizationPackLevels.Country } }
                });
            Applier.Setup(a => a.PrefillAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OrganizationDefaultsOutcome { SetupStatus = "NotStarted" });
        }

        public TenancyService Service(TenancyDbContext db, bool withMasters = true, bool withApplier = true)
        {
            var users = new Mock<IOrgUserProvisioningService>();
            users.Setup(x => x.CreateOrgAdminUserAsync(It.IsAny<CreateOrgAdminUserRequest>(), It.IsAny<System.Data.Common.DbTransaction>())).ReturnsAsync(1);
            var workflows = new Mock<IWorkflowSeedingService>();
            workflows.Setup(x => x.SeedDefaultWorkflowsAsync(It.IsAny<Guid>(), It.IsAny<System.Data.Common.DbTransaction?>())).Returns(Task.CompletedTask);
            var repo = new TenancyRepository(db, users.Object, workflows.Object);
            return new TenancyService(repo, users.Object, Mock.Of<ITenantSnapshotProvider>(),
                countries: withMasters ? Countries.Object : null, industries: withMasters ? Industries.Object : null,
                defaults: withApplier ? Applier.Object : null, plans: new PlanService(db));
        }

        public void Dispose() => Connection.Dispose();
    }

    private static CreateOrganizationRequest Req(string code, Action<CreateOrganizationRequest>? edit = null)
    {
        var r = new CreateOrganizationRequest
        {
            OrgCode = code, OrgName = $"{code} Corp", Plan = "BASIC",
            AdminFirstName = "Jane", AdminLastName = "Doe", AdminEmail = $"jane@{code.ToLowerInvariant()}.test"
        };
        edit?.Invoke(r);
        return r;
    }

    private static async Task<Organization?> LoadAsync(Bed bed, string code)
    {
        await using var db = new TenancyDbContext(bed.Options);
        return await db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.OrgCode == code);
    }

    [Fact]
    public async Task An_organization_without_country_or_industry_is_created_exactly_as_before()
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);

        var result = await bed.Service(db).CreateOrganizationWithAdminAsync(Req("PLAIN"), 1);

        result.Defaults.Should().BeNull();
        result.CountryCode.Should().BeNull();
        bed.Applier.VerifyNoOtherCalls();
        var org = await LoadAsync(bed, "PLAIN");
        org!.Country.Should().BeNull();
        org.TimeZone.Should().BeNull();
        org.Plan.Should().Be("BASIC");
    }

    [Fact]
    public async Task Pakistan_and_trading_store_the_country_name_fill_the_timezone_and_apply_the_defaults()
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);

        var result = await bed.Service(db).CreateOrganizationWithAdminAsync(Req("PKT", r => { r.CountryCode = "pk"; r.IndustryType = "trading"; }), createdBy: 9);

        result.Should().Match<CreateOrganizationResult>(r => r.CountryCode == "PK" && r.IndustryType == "TRADING" && r.Country == "Pakistan"
            && r.TimeZone == "Asia/Karachi" && r.TimeZoneFromCountry);
        result.Defaults!.Completed.Should().BeTrue();
        result.Defaults.PackLevel.Should().Be(OrganizationPackLevels.Country);
        bed.Applier.Verify(a => a.StartApplyAsync(result.OrganizationId, "PK", "TRADING", 9, It.IsAny<CancellationToken>()), Times.Once);
        var org = await LoadAsync(bed, "PKT");
        (org!.Country, org.TimeZone).Should().Be(("Pakistan", "Asia/Karachi"));
    }

    [Fact]
    public async Task An_explicit_timezone_wins_over_the_countrys_default()
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);

        var result = await bed.Service(db).CreateOrganizationWithAdminAsync(Req("TZ1", r => { r.CountryCode = "PK"; r.TimeZone = "Asia/Dubai"; }), 1);

        result.TimeZone.Should().Be("Asia/Dubai");
        result.TimeZoneFromCountry.Should().BeFalse();
        (await LoadAsync(bed, "TZ1"))!.TimeZone.Should().Be("Asia/Dubai");
    }

    [Fact]
    public async Task A_country_without_an_industry_only_prefills_the_wizard()
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);

        var result = await bed.Service(db).CreateOrganizationWithAdminAsync(Req("CONLY", r => r.CountryCode = "AE"), 1);

        bed.Applier.Verify(a => a.PrefillAsync(result.OrganizationId, "AE", null, It.IsAny<CancellationToken>()), Times.Once);
        bed.Applier.Verify(a => a.StartApplyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        result.Defaults!.SetupStatus.Should().Be("NotStarted");
    }

    [Theory]
    [InlineData("ZZ", null, "not in the countries list")]
    [InlineData("XX", null, "not active")]
    [InlineData(null, "TRADING", "Choose a country before")]
    public async Task An_invalid_country_is_a_400_and_no_organization_is_created(string? country, string? industry, string message)
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);
        bed.Countries.Setup(c => c.FindByCodeAsync("ZZ", It.IsAny<CancellationToken>())).ReturnsAsync((CountryInfo?)null);

        var act = () => bed.Service(db).CreateOrganizationWithAdminAsync(Req("BAD1", r => { r.CountryCode = country; r.IndustryType = industry; }), 1);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Contain(message);
        (await LoadAsync(bed, "BAD1")).Should().BeNull();
    }

    [Theory]
    [InlineData(IndustryAvailability.Unknown, "does not exist")]
    [InlineData(IndustryAvailability.Inactive, "is not active")]
    [InlineData(IndustryAvailability.NotOfferedInCountry, "is not offered in Pakistan")]
    public async Task An_industry_the_country_does_not_offer_is_a_400(IndustryAvailability availability, string message)
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);
        bed.Industries.Setup(i => i.CheckAsync("PK", "MINING", It.IsAny<CancellationToken>())).ReturnsAsync(availability);

        var act = () => bed.Service(db).CreateOrganizationWithAdminAsync(Req("BAD2", r => { r.CountryCode = "PK"; r.IndustryType = "mining"; }), 1);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Contain(message);
        (await LoadAsync(bed, "BAD2")).Should().BeNull();
        bed.Applier.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task An_unknown_timezone_is_a_400()
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);

        var act = () => bed.Service(db).CreateOrganizationWithAdminAsync(Req("BADTZ", r => r.TimeZone = "Mars/Olympus"), 1);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Contain("Mars/Olympus");
    }

    [Fact]
    public async Task A_host_without_the_masters_refuses_a_country_instead_of_ignoring_it()
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);

        var act = () => bed.Service(db, withMasters: false).CreateOrganizationWithAdminAsync(Req("NOM", r => r.CountryCode = "PK"), 1);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task When_the_apply_throws_the_organization_still_exists_and_the_result_says_so()
    {
        using var bed = new Bed();
        bed.Applier.Setup(a => a.StartApplyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("engine down"));
        await using var db = new TenancyDbContext(bed.Options);

        var result = await bed.Service(db).CreateOrganizationWithAdminAsync(Req("FAIL1", r => { r.CountryCode = "PK"; r.IndustryType = "TRADING"; }), 1);

        result.OrganizationId.Should().NotBeEmpty();
        result.Defaults.Should().Match<OrganizationDefaultsOutcome>(d => d.Attempted && !d.Completed && d.CountryCode == "PK");
        (await LoadAsync(bed, "FAIL1")).Should().NotBeNull();
    }

    [Fact]
    public async Task A_category_that_failed_inside_the_engine_is_reported_per_category_and_the_creation_succeeds()
    {
        using var bed = new Bed();
        bed.Applier.Setup(a => a.StartApplyAsync(It.IsAny<Guid>(), "PK", "MANUFACTURING", It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrganizationDefaultsOutcome
            {
                Attempted = true, SetupStatus = "InProgress", PackLevel = OrganizationPackLevels.Global, FallbackUsed = true,
                Categories =
                {
                    new OrganizationDefaultsCategoryResult { Category = "CURRENCY", Status = "Applied", Ok = true, Created = 2, PackLevel = OrganizationPackLevels.Country },
                    new OrganizationDefaultsCategoryResult { Category = "TAX", Status = "Failed", Ok = false, Message = "boom", PackLevel = OrganizationPackLevels.Global }
                }
            });
        await using var db = new TenancyDbContext(bed.Options);

        var result = await bed.Service(db).CreateOrganizationWithAdminAsync(Req("FAIL2", r => { r.CountryCode = "PK"; r.IndustryType = "MANUFACTURING"; }), 1);

        result.Defaults!.Categories.Select(c => c.Status).Should().Equal("Applied", "Failed");
        result.Defaults.SetupStatus.Should().Be("InProgress");
        (await LoadAsync(bed, "FAIL2")).Should().NotBeNull();
    }

    // ── plan validation through tenant.Plans ──

    [Fact]
    public async Task The_plan_code_alias_wins_and_is_stored_in_its_canonical_case()
    {
        using var bed = new Bed();
        await using var db = new TenancyDbContext(bed.Options);

        var result = await bed.Service(db).CreateOrganizationWithAdminAsync(Req("PLN1", r => r.PlanCode = "standard"), 1);

        result.Plan.Should().Be("STANDARD");
        (await LoadAsync(bed, "PLN1"))!.Plan.Should().Be("STANDARD");
    }

    [Fact]
    public async Task An_inactive_or_unknown_plan_is_refused_on_create_and_on_patch()
    {
        using var bed = new Bed();
        await using (var db = new TenancyDbContext(bed.Options))
        {
            (await db.Plans.SingleAsync(p => p.Code == "ENTERPRISE")).IsActive = false;
            await db.SaveChangesAsync();
        }
        await using var ctx = new TenancyDbContext(bed.Options);
        var svc = bed.Service(ctx);

        await FluentActions.Invoking(() => svc.CreateOrganizationWithAdminAsync(Req("PLN2", r => r.Plan = "ENTERPRISE"), 1)).Should().ThrowAsync<BadRequestException>();
        await FluentActions.Invoking(() => svc.CreateOrganizationWithAdminAsync(Req("PLN3", r => r.Plan = "GOLD"), 1)).Should().ThrowAsync<BadRequestException>();
        var created = await svc.CreateOrganizationWithAdminAsync(Req("PLN4"), 1);
        await FluentActions.Invoking(() => svc.PatchPlanAsync(created.OrganizationId, "ENTERPRISE", 1)).Should().ThrowAsync<BadRequestException>();
        (await svc.PatchPlanAsync(created.OrganizationId, "standard", 1)).Should().BeTrue();
        (await LoadAsync(bed, "PLN4"))!.Plan.Should().Be("STANDARD");
    }

    [Fact]
    public async Task An_empty_plans_table_falls_back_to_the_built_in_codes()
    {
        using var bed = new Bed();
        await using (var db = new TenancyDbContext(bed.Options))
        {
            db.Plans.RemoveRange(db.Plans);
            await db.SaveChangesAsync();
        }
        await using var ctx = new TenancyDbContext(bed.Options);

        var result = await bed.Service(ctx).CreateOrganizationWithAdminAsync(Req("PLN5", r => r.Plan = "Basic"), 1);

        result.Plan.Should().Be("BASIC");
    }
}
