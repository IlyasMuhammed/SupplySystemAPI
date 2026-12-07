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
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Tenancy.Tests;

/// <summary>A51 P7 — the organization list and detail carry country code, industry and setup status (from Onboarding's contract); a country edit keeps the stored code in sync.</summary>
public sealed class A51P7OrganizationListTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly DbContextOptions<TenancyDbContext> _options;
    private readonly Mock<IOrganizationSetupSummaries> _summaries = new();
    private readonly Mock<ICountryLookup> _countries = new();
    private readonly Mock<IOrganizationDefaultsApplier> _applier = new();
    private readonly Guid _org = Guid.NewGuid();
    private readonly Guid _bare = Guid.NewGuid();

    public A51P7OrganizationListTests()
    {
        _conn.Open();
        _options = new DbContextOptionsBuilder<TenancyDbContext>().UseSqlite(_conn).Options;
        using var db = new TenancyDbContext(_options);
        db.Database.EnsureCreated();
        db.Organizations.Add(new Organization { Id = _org, OrgCode = "L1", OrgName = "Alpha", Plan = "BASIC", Country = "Pakistan", CreatedDate = DateTime.UtcNow });
        db.Organizations.Add(new Organization { Id = _bare, OrgCode = "L2", OrgName = "Beta", Plan = "BASIC", CreatedDate = DateTime.UtcNow });
        db.SaveChanges();

        _summaries.Setup(s => s.GetAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, OrganizationSetupSummary> { [_org] = new("PK", "TRADING", "Completed") });
        _countries.Setup(c => c.FindByNameAsync("Pakistan", It.IsAny<CancellationToken>())).ReturnsAsync(new CountryInfo("PK", "Pakistan", "Asia/Karachi", "PKR", true));
        _countries.Setup(c => c.FindByNameAsync("United Arab Emirates", It.IsAny<CancellationToken>())).ReturnsAsync(new CountryInfo("AE", "United Arab Emirates", "Asia/Dubai", "AED", true));
        _applier.Setup(a => a.PrefillAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new OrganizationDefaultsOutcome());
    }

    public void Dispose() => _conn.Dispose();

    private TenancyService Service(TenancyDbContext db, bool withSummaries = true)
    {
        var users = new Mock<IOrgUserProvisioningService>();
        return new TenancyService(new TenancyRepository(db, users.Object, Mock.Of<IWorkflowSeedingService>()), users.Object, Mock.Of<ITenantSnapshotProvider>(),
            countries: _countries.Object, defaults: _applier.Object, setupSummaries: withSummaries ? _summaries.Object : null);
    }

    [Fact]
    public async Task The_list_shows_country_industry_and_setup_status_and_leaves_them_null_for_an_org_without_a_setup_row()
    {
        await using var db = new TenancyDbContext(_options);

        var page = await Service(db).GetOrganizationsAsync(new OrganizationFilter { PageSize = 50 });

        var alpha = page.Data.Single(o => o.OrgCode == "L1");
        (alpha.CountryCode, alpha.IndustryType, alpha.SetupStatus).Should().Be(("PK", "TRADING", "Completed"));
        var beta = page.Data.Single(o => o.OrgCode == "L2");
        (beta.CountryCode, beta.IndustryType, beta.SetupStatus).Should().Be((null, null, null));
        _summaries.Verify(s => s.GetAsync(It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2), It.IsAny<CancellationToken>()), Times.Once, "one query for the whole page");
    }

    [Fact]
    public async Task The_detail_carries_the_same_fields_and_the_list_still_works_when_onboarding_cannot_be_read()
    {
        await using var db = new TenancyDbContext(_options);
        (await Service(db).GetOrganizationByIdAsync(_org))!.Should().Match<OrganizationDetailModel>(o => o.CountryCode == "PK" && o.IndustryType == "TRADING" && o.SetupStatus == "Completed");

        _summaries.Setup(s => s.GetAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("down"));
        var page = await Service(db).GetOrganizationsAsync(new OrganizationFilter { PageSize = 50 });
        page.Data.Should().HaveCount(2);
        page.Data.Should().OnlyContain(o => o.SetupStatus == null);
        (await Service(db, withSummaries: false).GetOrganizationByIdAsync(_org))!.SetupStatus.Should().BeNull();
    }

    [Fact]
    public async Task Editing_the_country_name_keeps_the_stored_code_in_sync_through_the_countries_master_and_never_reruns_defaults()
    {
        await using var db = new TenancyDbContext(_options);

        await Service(db).UpdateOrganizationAsync(_org, new UpdateOrganizationRequest { OrgName = "Alpha", Country = "United Arab Emirates", TimeZone = "Asia/Dubai" }, 1);

        _applier.Verify(a => a.PrefillAsync(_org, "AE", null, It.IsAny<CancellationToken>()), Times.Once);
        _applier.Verify(a => a.StartApplyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        _applier.Verify(a => a.ApplyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        (await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == _org)).Should().Match<Organization>(o => o.Country == "United Arab Emirates" && o.TimeZone == "Asia/Dubai");
    }

    [Fact]
    public async Task A_country_edit_that_does_not_change_the_code_or_names_no_known_country_leaves_the_stored_code_alone()
    {
        await using var db = new TenancyDbContext(_options);

        await Service(db).UpdateOrganizationAsync(_org, new UpdateOrganizationRequest { OrgName = "Alpha", Country = "Pakistan" }, 1);
        await Service(db).UpdateOrganizationAsync(_org, new UpdateOrganizationRequest { OrgName = "Alpha", Country = "Atlantis" }, 1);
        await Service(db).UpdateOrganizationAsync(_org, new UpdateOrganizationRequest { OrgName = "Alpha", Country = null }, 1);

        _applier.Verify(a => a.PrefillAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_failing_sync_never_fails_the_profile_edit()
    {
        _applier.Setup(a => a.PrefillAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("down"));
        await using var db = new TenancyDbContext(_options);

        (await Service(db).UpdateOrganizationAsync(_org, new UpdateOrganizationRequest { OrgName = "Alpha 2", Country = "United Arab Emirates" }, 1)).Should().BeTrue();
        (await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == _org)).OrgName.Should().Be("Alpha 2");
    }
}
